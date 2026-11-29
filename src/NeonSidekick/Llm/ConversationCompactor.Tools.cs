using System.Buffers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace NeonSidekick.Llm;

// ── A tool's weight on the wire (2026-11-01, the /usage Context tab; here since 2026-11-28) ─────────────────────────────────────────────
// Moved from ChatScreen on 2026-11-28 (Item #2 of the /usage cleanup): the Assistant measures each request's tools by the same rule the
// Context tab measures them, so the tab's scale (the server's count over the estimate) compares like with like.

public static partial class ConversationCompactor
{
    /// <summary>
    /// The characters the wire wraps around one tool's name, description and schema in a request's <c>tools</c> list:
    /// <c>{"type":"function","function":{"name":"","description":"","parameters":}}</c>. A tool's weight is its three parts plus these,
    /// over <see cref="CharsPerToken"/>.
    /// </summary>
    internal const int ToolWrapperChars = 73;

    /// <summary>A tool's estimated tokens as the wire sends it: name, description and schema plus <see cref="ToolWrapperChars"/>.</summary>
    internal static long ToolTokens(AIFunction tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        long chars = tool.Name.Length + (tool.Description?.Length ?? 0) + SchemaChars(tool.JsonSchema) + ToolWrapperChars;
        return chars / CharsPerToken;
    }

    /// <summary>What a tool with no schema object sends in its place, as the request writers do.</summary>
    internal const string EmptySchema = """{"type":"object"}""";

    /// <summary>
    /// A schema's characters as the wire sends it (2026-11-02, the review: the raw text kept a literal's indentation and read 15–25% high):
    /// written minified, as the request writers write it; <see cref="EmptySchema"/> for anything but an object.
    /// </summary>
    internal static int SchemaChars(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return EmptySchema.Length;
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            schema.WriteTo(writer);
        }

        return Encoding.UTF8.GetCharCount(buffer.WrittenSpan);
    }

    /// <summary>
    /// A request's frame as estimated tokens (2026-11-28, Item #2 of the /usage cleanup): its system prompt's characters over
    /// <see cref="CharsPerToken"/> plus each tool it offers (<see cref="ToolTokens"/>). With the history's estimate, what the Context tab
    /// compares the server's count against.
    /// </summary>
    internal static long FrameTokens(string? systemPrompt, IEnumerable<AIFunction> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);
        return FrameTokens(systemPrompt, tools.Sum(ToolTokens));
    }

    /// <summary><see cref="FrameTokens(string?, IEnumerable{AIFunction})"/> with the tools' tokens already summed (2026-11-29, once a turn).</summary>
    internal static long FrameTokens(string? systemPrompt, long toolTokens) => (systemPrompt?.Length ?? 0) / CharsPerToken + toolTokens;
}
