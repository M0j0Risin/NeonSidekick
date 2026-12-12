using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm.Anthropic;

namespace NeonSidekick.Llm.Hosted;

/// <summary>
/// The conversation as a strict hosted provider takes it (2026-12-11, the hosted-providers plan's section 6), on a copy, the history's own messages
/// never changed: every tool call answered in the next message (a missing result <see cref="AnthropicRequest.MissingResult"/>, a result with no call
/// as text, a blank one <see cref="AnthropicRequest.EmptyResult"/>), no assistant message with neither text nor calls, a trimmed history that starts
/// with the model's reply opened with <see cref="AnthropicRequest.ContinuedPlaceholder"/>, tool names as <see cref="AnthropicRequest.ToolName"/>
/// makes them, and call ids every provider takes (<see cref="CleanCallIds"/>).
/// </summary>
public static class HostedMessages
{
    /// <summary>A call id every provider takes: letters, digits, <c>_</c> and <c>-</c>, at most 40.</summary>
    private static readonly Regex CleanId = new("^[A-Za-z0-9_-]{1,40}$", RegexOptions.CultureInvariant);

    /// <summary>The prefix of a rewritten call id; the rest is a hash of the original, the same every time.</summary>
    public const string RewrittenIdPrefix = "call_";

    /// <summary>
    /// <paramref name="messages"/> shaped for the hosted wire (the class summary's rules), with the tool names <paramref name="renamed"/> holds
    /// (the wire name for each tool's own) applied to the calls.
    /// </summary>
    public static List<ChatMessage> Shape(IReadOnlyList<ChatMessage> messages, string modelId)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(modelId);
        var shaped = new List<ChatMessage>(messages.Count + 2);
        foreach (var message in CleanCallIds(messages, modelId))
        {
            if (message.Role == ChatRole.Assistant)
            {
                bool text = message.Contents.OfType<TextContent>().Any(t => !string.IsNullOrWhiteSpace(t.Text));
                bool calls = message.Contents.OfType<FunctionCallContent>().Any();
                if (!text && !calls)
                {
                    continue;   // neither text nor calls (a reply that was only thinking, or whitespace): not sent
                }

                if (calls && message.Contents.OfType<FunctionCallContent>().Any(c => AnthropicRequest.ToolName(c.Name) != c.Name))
                {
                    var clone = message.Clone();
                    clone.Contents = message.Contents
                        .Select(c => c is FunctionCallContent call && AnthropicRequest.ToolName(call.Name) != call.Name
                            ? new FunctionCallContent(call.CallId, AnthropicRequest.ToolName(call.Name), call.Arguments) { InformationalOnly = call.InformationalOnly, AdditionalProperties = call.AdditionalProperties }
                            : c)
                        .ToList();
                    clone.RawRepresentation = null;
                    shaped.Add(clone);
                    continue;
                }
            }

            shaped.Add(message);
        }

        PairResults(shaped);
        int first = shaped.FindIndex(m => m.Role != ChatRole.System);
        if (first >= 0 && shaped[first].Role == ChatRole.Assistant)
        {
            shaped.Insert(first, new ChatMessage(ChatRole.User, AnthropicRequest.ContinuedPlaceholder));
        }

        return shaped;
    }

    /// <summary>
    /// Every assistant call answered right after its message: the results that name it gathered there (a blank one <see cref="AnthropicRequest.EmptyResult"/>),
    /// a missing one <see cref="AnthropicRequest.MissingResult"/>, and a result with no call before it turned into a user's text.
    /// </summary>
    private static void PairResults(List<ChatMessage> shaped)
    {
        for (int i = 0; i < shaped.Count; i++)
        {
            var message = shaped[i];
            if (message.Role == ChatRole.Assistant)
            {
                var open = message.Contents.OfType<FunctionCallContent>().Select(c => c.CallId).ToList();
                if (open.Count == 0)
                {
                    continue;
                }

                // The results that follow, up to the next assistant message.
                var answered = new HashSet<string>(StringComparer.Ordinal);
                int j = i + 1;
                for (; j < shaped.Count && shaped[j].Role != ChatRole.Assistant; j++)
                {
                    foreach (var result in shaped[j].Contents.OfType<FunctionResultContent>())
                    {
                        answered.Add(result.CallId);
                    }
                }

                var missing = open.Where(id => !answered.Contains(id)).ToList();
                if (missing.Count > 0)
                {
                    shaped.Insert(i + 1, new ChatMessage(ChatRole.Tool, missing.Select(id => (AIContent)new FunctionResultContent(id, AnthropicRequest.MissingResult)).ToList()));
                }

                continue;
            }

            // A message holding results: each answers a call of the assistant message before it, else it goes as text; blank results say so.
            if (!message.Contents.OfType<FunctionResultContent>().Any())
            {
                continue;
            }

            int owner = shaped.FindLastIndex(i, m => m.Role == ChatRole.Assistant);
            var calls = owner >= 0 ? shaped[owner].Contents.OfType<FunctionCallContent>().Select(c => c.CallId).ToHashSet(StringComparer.Ordinal) : [];
            bool changed = false;
            var contents = new List<AIContent>(message.Contents.Count);
            var orphans = new List<AIContent>();
            foreach (var content in message.Contents)
            {
                if (content is FunctionResultContent result)
                {
                    if (!calls.Contains(result.CallId))
                    {
                        orphans.Add(new TextContent("Tool result: " + AnthropicRequest.ResultText(result)));
                        changed = true;
                        continue;
                    }

                    if (AnthropicRequest.ResultText(result) == AnthropicRequest.EmptyResult)
                    {
                        contents.Add(new FunctionResultContent(result.CallId, AnthropicRequest.EmptyResult));
                        changed = true;
                        continue;
                    }
                }

                contents.Add(content);
            }

            if (!changed)
            {
                continue;
            }

            if (contents.Count > 0)
            {
                var clone = message.Clone();
                clone.Contents = contents;
                clone.RawRepresentation = null;
                shaped[i] = clone;
            }
            else
            {
                shaped.RemoveAt(i);
                i--;
            }

            if (orphans.Count > 0)
            {
                shaped.Insert(i + 1, new ChatMessage(ChatRole.User, orphans));
                i++;
            }
        }
    }

    /// <summary>
    /// The call ids every provider takes (2026-12-11, the hosted-providers plan: a conversation carried across servers holds ids another provider
    /// made): an id with other characters than <c>[A-Za-z0-9_-]</c>, longer than 40, or already used by an earlier call is rewritten the same way
    /// each time (<see cref="RewrittenIdPrefix"/> and a hash), on its call and on the results that follow it. Never to a <c>moonshotai/</c> or
    /// <c>~moonshotai/</c> model (Kimi reads its own ids); a message that goes back with its own signed reasoning keeps its ids (an encrypted entry
    /// names its call by id). A clean id is never touched. The list as it came when nothing changed.
    /// </summary>
    public static IReadOnlyList<ChatMessage> CleanCallIds(IReadOnlyList<ChatMessage> messages, string modelId)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (modelId.StartsWith("moonshotai/", StringComparison.Ordinal) || modelId.StartsWith("~moonshotai/", StringComparison.Ordinal))
        {
            return messages;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        // An id's calls in order: two calls under one id are answered by its results in the same order.
        var renamed = new Dictionary<string, Queue<string>>(StringComparer.Ordinal);
        List<ChatMessage>? shaped = null;
        for (int i = 0; i < messages.Count; i++)
        {
            var message = messages[i];
            ChatMessage? clone = null;
            if (message.Role == ChatRole.Assistant && message.Contents.OfType<FunctionCallContent>().Any())
            {
                bool signed = message.Contents.OfType<TextReasoningContent>().Any(r => r.ProtectedData is { Length: > 0 });
                renamed.Clear();   // a new round: its results answer its calls
                var contents = new List<AIContent>(message.Contents.Count);
                bool changed = false;
                foreach (var content in message.Contents)
                {
                    if (content is FunctionCallContent call)
                    {
                        string id = call.CallId ?? "";
                        if (!signed && (!CleanId.IsMatch(id) || seen.Contains(id)))
                        {
                            string fresh = Rewritten(id, seen);
                            if (!renamed.TryGetValue(id, out var queue))
                            {
                                renamed[id] = queue = new Queue<string>();
                            }

                            queue.Enqueue(fresh);
                            id = fresh;
                            contents.Add(new FunctionCallContent(fresh, call.Name, call.Arguments) { InformationalOnly = call.InformationalOnly, AdditionalProperties = call.AdditionalProperties });
                            changed = true;
                        }
                        else
                        {
                            renamed.Remove(id);
                            contents.Add(call);
                        }


                        seen.Add(id);
                        continue;
                    }

                    contents.Add(content);
                }

                if (changed)
                {
                    clone = message.Clone();
                    clone.Contents = contents;
                    clone.RawRepresentation = null;
                }
            }
            else if (renamed.Count > 0 && message.Contents.OfType<FunctionResultContent>().Any(r => renamed.ContainsKey(r.CallId)))
            {
                clone = message.Clone();
                clone.Contents = message.Contents
                    .Select(c => c is FunctionResultContent result && renamed.TryGetValue(result.CallId, out var queue) && queue.Count > 0
                        ? new FunctionResultContent(queue.Count > 1 ? queue.Dequeue() : queue.Peek(), result.Result) { Exception = result.Exception, AdditionalProperties = result.AdditionalProperties }
                        : c)
                    .ToList();
                clone.RawRepresentation = null;
            }

            if (clone is not null)
            {
                shaped ??= messages.Take(i).ToList();
                shaped.Add(clone);
            }
            else
            {
                shaped?.Add(message);
            }
        }

        return shaped ?? messages;
    }

    /// <summary><see cref="RewrittenIdPrefix"/> and the id's hash; a second use of the same id counts up so it stays unique.</summary>
    private static string Rewritten(string id, HashSet<string> seen)
    {
        string fresh = RewrittenIdPrefix + Platform.Fnv1a.Hash(id).ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
        for (int n = 2; seen.Contains(fresh); n++)
        {
            fresh = RewrittenIdPrefix + Platform.Fnv1a.Hash(id + "#" + n.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
        }

        return fresh;
    }

    /// <summary>
    /// <paramref name="tools"/> as the wire names them: a tool whose name <see cref="AnthropicRequest.ToolName"/> changes goes out under the changed
    /// name (a delegating function, nothing else different); the map back from wire names to the tools' own, empty when none changed.
    /// </summary>
    public static (IList<AITool>? Tools, IReadOnlyDictionary<string, string> Back) WireTools(IList<AITool>? tools)
    {
        var back = new Dictionary<string, string>(StringComparer.Ordinal);
        if (tools is null || !tools.OfType<AIFunction>().Any(f => AnthropicRequest.ToolName(f.Name) != f.Name))
        {
            return (tools, back);
        }

        var wire = new List<AITool>(tools.Count);
        foreach (var tool in tools)
        {
            if (tool is AIFunction function && AnthropicRequest.ToolName(function.Name) is var name && name != function.Name)
            {
                back[name] = function.Name;
                wire.Add(new RenamedFunction(function, name));
            }
            else
            {
                wire.Add(tool);
            }
        }

        return (wire, back);
    }

    /// <summary>A tool under its wire name.</summary>
    private sealed class RenamedFunction(AIFunction inner, string name) : DelegatingAIFunction(inner)
    {
        public override string Name => name;
    }
}
