using System.ClientModel.Primitives;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;

namespace NeonSidekick.Llm.Hosted;

/// <summary>
/// The hosted wire's response repairs (2026-12-11, the hosted-providers plan's section 7): a per-call pipeline policy, outside the retry, that only
/// swaps a successful response's content for a repairing reader (<see cref="HostedRepairStream"/>), so the idle timeout and cancellation still reach
/// it. Table hosts only. Buffering is put back after the swap where the SDK wanted it (a whole reply), so the SDK reads the repaired body either way.
/// </summary>
public sealed class HostedRepairPolicy(HostedProvider row) : PipelinePolicy
{
    public override void Process(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex) =>
        ProcessAsync(message, pipeline, currentIndex).AsTask().GetAwaiter().GetResult();

    public override async ValueTask ProcessAsync(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex)
    {
        ArgumentNullException.ThrowIfNull(message);
        bool buffer = message.BufferResponse;
        message.BufferResponse = false;
        try
        {
            await ProcessNextAsync(message, pipeline, currentIndex).ConfigureAwait(false);
        }
        finally
        {
            message.BufferResponse = buffer;
        }

        if (message.Response is not { } response)
        {
            return;
        }

        if (response.Status is >= 200 and < 300 && response.ContentStream is { } content)
        {
            bool sse = response.Headers.TryGetValue("Content-Type", out string? type) && type?.Contains("event-stream", StringComparison.OrdinalIgnoreCase) == true;
            response.ContentStream = new HostedRepairStream(content, row.Id, sse);
        }

        if (buffer && response.ContentStream is not null)
        {
            await response.BufferContentAsync(message.CancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// A hosted provider's answer, repaired as it is read (the plan's section 7, each repair first proven needed): finish reasons the SDK knows
/// (<c>model_length</c> is <c>length</c>, an unknown word <c>stop</c>, logged; <c>error</c> never a stop but a <see cref="HostedApiException"/>);
/// an error inside a 200 raised; tool-call deltas indexed and named so calls never merge (a new id the next index, a missing or negative index the
/// last, an empty or another call's id the app's own; an id-less name at an index whose call's arguments are already a whole object a new call when
/// the name differs or arguments come with it, 2026-12-12 review #2) and a call with no argument text closed with <c>{}</c> before a <c>tool_calls</c> or
/// <c>stop</c> finish; a refusal's text as the reply's text, a filtered reply with none raised; the values the SDK throws on (a blank or unknown
/// role or call type, a null count) put right; only the last chunk's usage kept; a stream that ends with neither a finish nor <c>[DONE]</c> a cut
/// (<see cref="StreamCutMessage"/>). Keep-alive comments and blank lines pass through untouched.
/// </summary>
public sealed class HostedRepairStream : Stream
{
    /// <summary>What a cut stream raises (an <see cref="IOException"/>), as both native clients do. Pinned.</summary>
    public const string StreamCutMessage = "The hosted provider's stream ended before the reply did.";

    /// <summary>The text a filtered reply with no words raises. Pinned.</summary>
    public const string FilteredMessage = "the provider filtered the reply";

    private const string Category = "Llm";
    private readonly Stream _inner;
    private readonly StreamReader _reader;
    private readonly string _provider;
    private readonly bool _sse;
    private readonly MemoryStream _out = new();
    private bool _ended;

    // The stream's state across chunks.
    private readonly List<(string Id, bool HasArgs, int Raw)> _calls = [];
    // Each streamed call's name and argument text so far, by its assigned index (review #2: whether an id-less name opens another call).
    private readonly Dictionary<int, (string? Name, StringBuilder Args)> _streamed = [];
    private int _last = -1;
    private bool _finished;
    private bool _anyText;
    private string? _heldUsage;
    private int _ownIds;

    public HostedRepairStream(Stream inner, string provider, bool sse)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _reader = new StreamReader(inner, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: false);
        _provider = provider ?? "";
        _sse = sse;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        while (_out.Position >= _out.Length && !_ended)
        {
            _out.SetLength(0);
            _out.Position = 0;
            if (_sse)
            {
                await FillSseAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                string whole = await _reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
                Emit(RepairWhole(whole));
                _ended = true;
            }

            _out.Position = 0;
        }

        return _out.Read(buffer.Span);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <summary>Reads lines until some output is ready or the stream ends.</summary>
    private async Task FillSseAsync(CancellationToken cancellationToken)
    {
        while (_out.Length == 0)
        {
            string? line = await _reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                ReleaseUsage();
                _ended = true;
                if (!_finished)
                {
                    throw new IOException(StreamCutMessage);
                }

                return;
            }

            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                Emit(line + "\n");   // comments, event names and the blank lines between events
                continue;
            }

            string data = line[5..].TrimStart();
            if (data == "[DONE]")
            {
                _finished = true;
                ReleaseUsage();
                Emit(line + "\n");
                continue;
            }

            JsonNode? chunk;
            try
            {
                chunk = JsonNode.Parse(data);
            }
            catch (JsonException)
            {
                Emit(line + "\n");
                continue;
            }

            if (chunk is not JsonObject root)
            {
                Emit(line + "\n");
                continue;
            }

            RaiseErrors(root);
            RepairChoices(root, streamed: true);
            bool usage = root["usage"] is JsonObject;
            if (usage)
            {
                DropNulls(root["usage"]!.AsObject());
                // Only the last chunk's usage is kept: an earlier one held loses its usage when another follows.
                if (_heldUsage is { } held)
                {
                    var earlier = JsonNode.Parse(held)!.AsObject();
                    earlier.Remove("usage");
                    if (earlier["choices"] is JsonArray { Count: > 0 })
                    {
                        Emit("data: " + earlier.ToJsonString() + "\n\n");
                    }
                }

                _heldUsage = root.ToJsonString();
                continue;
            }

            ReleaseUsage();
            Emit("data: " + root.ToJsonString() + "\n");
        }
    }

    private void ReleaseUsage()
    {
        if (_heldUsage is { } held)
        {
            _heldUsage = null;
            Emit("data: " + held + "\n\n");
        }
    }

    /// <summary>A whole reply's repairs: its errors raised, its choice repaired as a stream's last chunk would be.</summary>
    private string RepairWhole(string whole)
    {
        string text = whole.TrimStart();
        if (text.Length == 0 || text[0] != '{')
        {
            // Keep-alive comments before the JSON: dropped so the SDK reads the object; anything else as it came.
            int brace = text.IndexOf('{', StringComparison.Ordinal);
            if (brace < 0)
            {
                return whole;
            }

            text = text[brace..];
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return whole;
        }

        if (node is not JsonObject root)
        {
            return whole;
        }

        if (root["error"] is not null && root["choices"] is not JsonArray)
        {
            throw Error(root["error"]);
        }

        RaiseErrors(root);
        RepairChoices(root, streamed: false);
        if (root["usage"] is JsonObject usage)
        {
            DropNulls(usage);
        }

        return root.ToJsonString();
    }

    private void RaiseErrors(JsonObject root)
    {
        if (root["error"] is { } error && error.GetValueKind() != JsonValueKind.Null)
        {
            throw Error(error);
        }

        if (root["choices"] is JsonArray { Count: > 0 } choices && choices[0] is JsonObject choice && choice["error"] is { } choiceError
            && choiceError.GetValueKind() != JsonValueKind.Null)
        {
            throw Error(choiceError);
        }
    }

    private void RepairChoices(JsonObject root, bool streamed)
    {
        if (root["choices"] is not JsonArray choices)
        {
            return;
        }

        foreach (var item in choices)
        {
            if (item is not JsonObject choice)
            {
                continue;
            }

            var body = (streamed ? choice["delta"] : choice["message"]) as JsonObject;
            if (body is not null)
            {
                RepairBody(body, streamed);
            }

            string? finish = choice["finish_reason"] is JsonValue value && value.TryGetValue(out string? word) ? word : null;
            if (finish is null)
            {
                continue;
            }

            _finished = true;
            switch (finish)
            {
                case "stop" or "length" or "tool_calls" or "function_call":
                    break;
                case "content_filter":
                    if (!_anyText)
                    {
                        throw new HostedApiException(_provider, 0, "content_filter", FilteredMessage);
                    }

                    break;
                case "model_length":
                    choice["finish_reason"] = "length";
                    finish = "length";
                    break;
                case "error":
                    throw Error(choice["error"]);
                default:
                    DiagnosticLog.Debug(Category, $"An unknown finish reason, {UntrustedWord(finish)}, read as stop.");
                    choice["finish_reason"] = "stop";
                    finish = "stop";
                    break;
            }

            if (finish is "tool_calls" or "stop")
            {
                CloseEmptyCalls(choice, streamed);
            }
        }
    }

    /// <summary>A delta's or a message's role, refusal and calls put right.</summary>
    private void RepairBody(JsonObject body, bool streamed)
    {
        if (body.ContainsKey("role"))
        {
            string? said = body["role"] is JsonValue r && r.TryGetValue(out string? s) ? s : null;
            if (said is not ("assistant" or "user" or "system" or "tool" or "developer"))
            {
                body["role"] = "assistant";
            }
        }

        if (body["refusal"] is JsonValue refusal && refusal.TryGetValue(out string? refused) && refused.Length > 0)
        {
            string content = body["content"] is JsonValue c && c.TryGetValue(out string? existing) ? existing : "";
            body["content"] = content + refused;
            body.Remove("refusal");
        }

        if (body["content"] is JsonValue text && text.TryGetValue(out string? words) && words.Length > 0)
        {
            _anyText = true;
        }

        if (body["tool_calls"] is not JsonArray calls)
        {
            return;
        }

        if (!streamed)
        {
            foreach (var item in calls)
            {
                if (item is not JsonObject call)
                {
                    continue;
                }

                FixType(call);
                if (call["id"] is not JsonValue id || !id.TryGetValue(out string? given) || string.IsNullOrEmpty(given) || _calls.Exists(c => c.Id == given))
                {
                    call["id"] = OwnId();
                }

                _calls.Add((call["id"]!.GetValue<string>(), true, -1));
                if (call["function"] is JsonObject function && (function["arguments"] is not JsonValue args || !args.TryGetValue(out string? a) || string.IsNullOrWhiteSpace(a)))
                {
                    function["arguments"] = "{}";
                }
            }

            return;
        }

        foreach (var item in calls)
        {
            if (item is not JsonObject call)
            {
                continue;
            }

            int? index = call["index"] is JsonValue i && i.TryGetValue(out int at) ? at : null;
            string? id = call["id"] is JsonValue v && v.TryGetValue(out string? s) ? s : null;
            int raw = index is { } said && said >= 0 ? said : -1;
            int assigned;
            bool startsCall = false;
            if (!string.IsNullOrEmpty(id))
            {
                int existing = _calls.FindIndex(c => c.Id == id);
                if (existing >= 0 && (existing == _last || (raw >= 0 && _calls[existing].Raw == raw)))
                {
                    assigned = existing;   // the same call's id said again
                }
                else
                {
                    assigned = _calls.Count;   // a new id: the next index (another call's id: the app's own)
                    _calls.Add((existing >= 0 ? OwnId() : id, false, raw));
                    startsCall = true;
                }
            }
            else if (raw >= 0 && _calls.FindLastIndex(c => c.Raw == raw) is var known && known >= 0 && !OpensAnother(call, known))
            {
                assigned = known;   // the latest call the provider gave this index: providers that send every call at 0 continue the last
            }
            else if (raw >= 0 && call["function"] is JsonObject { } named && named["name"] is JsonValue)
            {
                assigned = _calls.Count;   // a new call with no id: the app's own
                _calls.Add((OwnId(), false, raw));
                startsCall = true;
            }
            else if (_last >= 0)
            {
                assigned = _last;   // no usable index: the last call
            }
            else
            {
                assigned = _calls.Count;
                _calls.Add((OwnId(), false, raw));
                startsCall = true;
            }

            _last = assigned;
            call["index"] = assigned;
            if (startsCall)
            {
                call["id"] = _calls[assigned].Id;
                FixType(call);
            }
            else
            {
                call.Remove("id");
                call.Remove("type");
            }

            if (!_streamed.TryGetValue(assigned, out var sofar))
            {
                sofar = (NameOf(call), new StringBuilder());
                _streamed[assigned] = sofar;
            }
            else if (sofar.Name is null && NameOf(call) is { } lateName)
            {
                // A name that comes after the call's first chunk is its name (2026-12-14, review #10): kept null, the same name said again
                // later read as another tool and split one call in two, the second run with {}.
                sofar = (lateName, sofar.Args);
                _streamed[assigned] = sofar;
            }

            if (call["function"] is JsonObject function && function["arguments"] is JsonValue args && args.TryGetValue(out string? argumentText) && argumentText.Length > 0)
            {
                _calls[assigned] = _calls[assigned] with { HasArgs = true };
                sofar.Args.Append(argumentText);
            }
        }
    }

    /// <summary>
    /// Whether an id-less delta at <paramref name="known"/>'s index opens another call (2026-12-12 review #2): it names a tool, the known call's
    /// arguments so far are a whole JSON object, and the name differs or arguments come with it. Some providers repeat the name in every chunk of
    /// one call, so a name alone mid-arguments, or the same name with none, continues it.
    /// <para>Since 2026-12-13 (review #7): a name-less delta whose argument text starts a new object (<c>{</c>) after the known call's whole one opens
    /// another too, two calls of one tool at one index (name, <c>{"q":1}</c>, the same name, <c>{"q":2}</c>), which merged into one broken call. The
    /// known call's name is copied into it first, so it opens as a named call with the app's own id.</para>
    /// <para>Since 2026-12-13 (review #4) the cheap checks come first and the arguments so far are parsed only when they start with <c>{</c> and end
    /// with <c>}</c>: a long call streamed in id-less chunks parsed (and threw on) everything so far at each one. And (review #13) a delta that only
    /// says the known call's whole arguments again, with its name or none, opens nothing: its text is dropped, so <c>delete_file</c> never runs twice.</para>
    /// </summary>
    private bool OpensAnother(JsonObject call, int known)
    {
        // A different tool's name at the index opens another call even before the known one has arguments (2026-12-14, review #21: get_time
        // with "" then read_file with its arguments merged into one call, the wrong tool run with the other's arguments). A call's name never
        // changes; the same name said again still continues it.
        if (_streamed.TryGetValue(known, out var named) && named.Name is { } namedAs && NameOf(call) is { } deltaName
            && !string.Equals(namedAs, deltaName, StringComparison.Ordinal))
        {
            return true;
        }

        // A name for a known call that has none yet is that call's late name (2026-12-14, review #10 of the series over 906496a9^..ce6dae73): the
        // call's first chunk came with its id and arguments, {}, and no name; read as another tool's, the name opened a second call and the late-name
        // fix in the caller never ran. The two-calls-at-one-index rule below still needs a known name.
        // Only while the known call's arguments are unfinished, or the named delta brings no argument text (2026-12-15, review #2 of the series
        // over 3135cec9^..cf93067a): {} then a name with arguments of its own merged into {}{"path":"x"}, which parsed as nothing. That
        // delta falls through and opens a second call, as before review #10.
        if (_streamed.TryGetValue(known, out var unnamed) && unnamed.Name is null && NameOf(call) is not null
            && (WholeObject(unnamed.Args) is null || !CarriesArguments(call)))
        {
            return false;
        }

        if (!_calls[known].HasArgs || !_streamed.TryGetValue(known, out var streamed) || call["function"] is not JsonObject function)
        {
            return false;
        }

        string? text = function["arguments"] is JsonValue args && args.TryGetValue(out string? said) ? said : null;
        if (NameOf(call) is not { } name)
        {
            if (streamed.Name is not { Length: > 0 } knownName || text is null || !text.TrimStart().StartsWith('{') || WholeObject(streamed.Args) is not { } sofar)
            {
                return false;
            }

            if (SameArguments(text, sofar))
            {
                function["arguments"] = "";   // the whole arguments said again: nothing to add
                return false;
            }

            function["name"] = knownName;
            return true;
        }

        bool sameName = string.Equals(name, streamed.Name, StringComparison.Ordinal);
        if (text is not { Length: > 0 })
        {
            return !sameName && WholeObject(streamed.Args) is not null;   // the same name with no text continues the call
        }

        if (WholeObject(streamed.Args) is not { } whole)
        {
            return false;
        }

        if (sameName && SameArguments(text, whole))
        {
            function["arguments"] = "";
            return false;
        }

        return true;
    }

    private static bool CarriesArguments(JsonObject call) =>
        call["function"] is JsonObject function && function["arguments"] is JsonValue args && args.TryGetValue(out string? text) && text.Length > 0;

    private static string? NameOf(JsonObject call) =>
        call["function"] is JsonObject function && function["name"] is JsonValue value && value.TryGetValue(out string? name) && !string.IsNullOrEmpty(name) ? name : null;

    /// <summary>
    /// The arguments so far when they are one whole JSON object, else null; parsed only when their text starts with <c>{</c> and ends with
    /// <c>}</c> (review #4), so a call still streaming costs no parse and no copy.
    /// </summary>
    private static string? WholeObject(StringBuilder args)
    {
        int first = 0;
        while (first < args.Length && char.IsWhiteSpace(args[first]))
        {
            first++;
        }

        int last = args.Length - 1;
        while (last > first && char.IsWhiteSpace(args[last]))
        {
            last--;
        }

        if (last <= first || args[first] != '{' || args[last] != '}')
        {
            return null;
        }

        string text = args.ToString();
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object ? text : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Whether a delta's text is the call's whole arguments again: the same text, or the same JSON (review #13).
    private static bool SameArguments(string text, string whole)
    {
        string said = text.Trim();
        if (string.Equals(said, whole.Trim(), StringComparison.Ordinal))
        {
            return true;
        }

        try
        {
            return JsonNode.DeepEquals(JsonNode.Parse(said), JsonNode.Parse(whole));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Before a <c>tool_calls</c> or <c>stop</c> finish, every call with no argument text gets <c>{}</c>.</summary>
    private void CloseEmptyCalls(JsonObject choice, bool streamed)
    {
        if (!streamed)
        {
            return;   // a whole reply's were closed with its calls
        }

        var empty = Enumerable.Range(0, _calls.Count).Where(i => !_calls[i].HasArgs).ToList();
        if (empty.Count == 0)
        {
            return;
        }

        var delta = choice["delta"] as JsonObject ?? new JsonObject();
        choice["delta"] = delta;
        var calls = delta["tool_calls"] as JsonArray ?? new JsonArray();
        delta["tool_calls"] = calls;
        foreach (int i in empty)
        {
            calls.Add((JsonNode)new JsonObject { ["index"] = i, ["function"] = new JsonObject { ["arguments"] = "{}" } });
            _calls[i] = _calls[i] with { HasArgs = true };
        }
    }

    private static void FixType(JsonObject call)
    {
        if (call["type"] is not JsonValue type || !type.TryGetValue(out string? word) || word != "function")
        {
            call["type"] = "function";
        }
    }

    private string OwnId() => "call_neon_" + (++_ownIds).ToString(CultureInfo.InvariantCulture);

    /// <summary>A usage object without the null counts the SDK throws on, nested details too.</summary>
    private static void DropNulls(JsonObject usage)
    {
        foreach (string key in usage.Where(p => p.Value is null).Select(p => p.Key).ToList())
        {
            usage.Remove(key);
        }

        foreach (var nested in usage.Select(p => p.Value).OfType<JsonObject>().ToList())
        {
            DropNulls(nested);
        }
    }

    private HostedApiException Error(JsonNode? error)
    {
        var (status, type, message) = HostedErrors.Read(error);
        return new HostedApiException(_provider, status, type, message);
    }

    private static string UntrustedWord(string word) => Tools.UntrustedText.OneLine(word.Length > 40 ? TextCut.Safe(word, 40) : word);

    private void Emit(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        long at = _out.Position;
        _out.Seek(0, SeekOrigin.End);
        _out.Write(bytes);
        _out.Position = at;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _reader.Dispose();
            _inner.Dispose();
            _out.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>
/// A hosted provider's error object read once (2026-12-11, the plan's section 7): its status, its type and its words, OpenRouter's wrapped
/// "Provider returned error" unwrapped from <c>metadata.raw</c> (the provider's JSON, plain text, or text with JSON inside) with
/// <c>metadata.error_type</c> as the type. The account's <c>user_id</c> it may carry is never kept.
/// </summary>
public static class HostedErrors
{
    /// <summary>The status, type and words of <paramref name="error"/> (an <c>error</c> value: an object, or a plain string).</summary>
    public static (int Status, string? Type, string Message) Read(JsonNode? error)
    {
        if (error is JsonValue plain && plain.TryGetValue(out string? words))
        {
            return (0, null, words);
        }

        if (error is not JsonObject body)
        {
            return (0, null, "the provider failed the reply");
        }

        int status = body["code"] is JsonValue code && code.TryGetValue(out int number) ? number : 0;
        string? type = body["metadata"] is JsonObject metadata && metadata["error_type"] is JsonValue et && et.TryGetValue(out string? errorType) ? errorType : null;
        type ??= Str(body["type"]) ?? Str(body["code"]);
        string message = Str(body["message"]) ?? "the provider failed the reply";
        if (body["metadata"] is JsonObject meta && Str(meta["raw"]) is { Length: > 0 } raw && Unwrap(raw) is { } inner)
        {
            message = inner.Message ?? message;
            type ??= inner.Type;
        }

        return (status, type, message);
    }

    /// <summary>
    /// OpenRouter's <c>metadata.raw</c>: a provider's JSON error (its <c>error.message</c>, <c>type</c>, <c>code</c>), JSON inside text, or plain text
    /// (<c>Google: Requests ending with…</c>) as it is.
    /// </summary>
    public static (string? Message, string? Type)? Unwrap(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        string text = raw.Trim();
        int brace = text.IndexOf('{', StringComparison.Ordinal);
        if (brace >= 0 && ErrorBody.Parse(text[brace..]) is { } parsed && (parsed.Message is not null || parsed.Type is not null))
        {
            return (parsed.Message, parsed.Type ?? parsed.Code);
        }

        return text.Length > 0 ? (text, null) : null;
    }

    private static string? Str(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out string? text) && text.Length > 0 ? text : null;
}
