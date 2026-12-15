using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Audits;
using NeonSidekick.Llm;

namespace NeonSidekick.App;

/// <summary>
/// What <c>/usage sysprompt</c> writes (2026-11-23, the user's ask): the next request's system message and tools as the app would send them,
/// read as the Context tab reads them; the token figures are the Context tab's estimates. The conversation is never in it (2026-12-15, the
/// user's ask: <c>/usage sysprompt conversation</c> and its section gone).
/// </summary>
public sealed record UsageExportFacts(
    DateTimeOffset At,
    string? Model,
    string Profile,
    long? Window,
    string SystemPrompt,
    long SystemTokens,
    IReadOnlyList<AIFunction> Tools,
    long ToolTokens,
    string? Folder = null);

/// <summary>
/// <c>/usage sysprompt</c>'s Markdown (2026-11-23, the user's ask): the system message and every tool offered (name, description, schema), each
/// text word for word in a fence longer than any run of backticks inside it (<see cref="AuditReport.FenceFor"/>). It is the app's request, not
/// one API's JSON: each client and chat template format it again. Pure, so tests need no screen.
/// </summary>
public static class UsageExport
{
    /// <summary>The file's heading. Pinned.</summary>
    public const string PromptHeading = "# Neon Sidekick system prompt";

    /// <summary>The line under the heading's facts. Pinned.</summary>
    public const string AsSentLine = "As the app sends it; the server's API and chat template format it for the model.";

    /// <summary>The line under the Tools heading. Pinned.</summary>
    public const string SchemaLine = "Each schema is indented here for reading; the request sends it minified.";

    /// <summary>The first section's heading. Pinned: <see cref="PromptContentsLine"/> links to its anchor.</summary>
    public const string SystemSection = "System message";

    /// <summary>The second section's heading. Pinned.</summary>
    public const string ToolsSection = "Tools";

    /// <summary>
    /// The contents line under the header (2026-11-23, the user's ask: the tools run to thousands of lines), a link to each section by the
    /// anchor GitHub and VS Code make from its bare heading. Pinned.
    /// </summary>
    public const string PromptContentsLine = "**Contents:** [" + SystemSection + "](#system-message) · [" + ToolsSection + "](#tools)";

    // The labels the sections and the header are built from (2026-11-24, the last-7 review's #12: inline until then). Pinned by UsageExportTests' files.
    public const string TokensEnd = " tokens.";
    public const string ToolWord = "tool";
    public const string ToolsWord = "tools";
    public const string ExportedLabel = "- **Exported:** ";
    public const string ModelLabel = "- **Model:** ";
    public const string ProfileLabel = "- **Profile:** ";
    public const string FolderLabel = "- **Working folder:** ";
    public const string SizeLabel = "- **Size:** ~";
    public const string SystemPart = ": system message ~";
    public const string ToolsPart = ", tools ~";

    /// <summary>The model's fact while no model is known yet. Pinned.</summary>
    public const string NoModelYet = "not known yet";

    /// <summary>The Markdown for <paramref name="facts"/>, LF line endings.</summary>
    public static string Markdown(UsageExportFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var md = new StringBuilder();
        md.Append(PromptHeading).Append("\n\n");
        Header(md, facts);
        md.Append('\n').Append('*').Append(AsSentLine).Append("*\n");
        md.Append('\n').Append(PromptContentsLine).Append('\n');

        // The sections' headings are bare, so their anchors (#system-message, #tools) hold whatever the counts are: the counts go on the line
        // under each (2026-11-23, the user's ask for a contents line).
        md.Append("\n## ").Append(SystemSection).Append("\n~").Append(UsageText.CompactNumber(facts.SystemTokens)).Append(TokensEnd).Append('\n');
        Block(md, facts.SystemPrompt, "text");

        md.Append("\n## ").Append(ToolsSection).Append('\n').Append(UsageText.Plural(facts.Tools.Count, ToolWord, ToolsWord)).Append(", ~")
            .Append(UsageText.CompactNumber(facts.ToolTokens)).Append(TokensEnd).Append('\n');
        if (facts.Tools.Count > 0)
        {
            md.Append(SchemaLine).Append('\n');
        }

        foreach (var tool in facts.Tools)
        {
            md.Append("\n### ").Append(tool.Name).Append('\n');
            Block(md, tool.Description ?? "", "text");
            Block(md, IndentedSchema(tool.JsonSchema), "json");
        }

        return md.ToString();
    }

    /// <summary>
    /// The facts under the heading (2026-11-23, the user's ask: one run-on paragraph read badly in a preview), one labeled list item each, so
    /// every viewer keeps them apart: when, the model, the profile, the working folder, and the size with its two parts.
    /// </summary>
    private static void Header(StringBuilder md, UsageExportFacts facts)
    {
        long total = facts.SystemTokens + facts.ToolTokens;
        md.Append(ExportedLabel).Append(facts.At.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append('\n');
        md.Append(ModelLabel).Append(facts.Model is { Length: > 0 } model ? Code(model) : NoModelYet).Append('\n');
        md.Append(ProfileLabel).Append(Code(facts.Profile)).Append('\n');
        if (facts.Folder is { Length: > 0 } folder)
        {
            md.Append(FolderLabel).Append(Code(folder)).Append('\n');
        }

        md.Append(SizeLabel).Append(UsageText.CompactNumber(total));
        if (facts.Window is long window and > 0)
        {
            long percent = (long)Math.Round(total * 100.0 / window, MidpointRounding.AwayFromZero);
            md.Append(" of ").Append(UsageText.CompactNumber(window)).Append(" tokens (").Append(percent.ToString(CultureInfo.InvariantCulture)).Append("%)");
        }
        else
        {
            md.Append(" tokens");
        }

        md.Append(SystemPart).Append(UsageText.CompactNumber(facts.SystemTokens))
            .Append(ToolsPart).Append(UsageText.CompactNumber(facts.ToolTokens)).Append('\n');
    }

    // Inline code no backtick inside can close: a run of backticks one longer than the longest inside, padded when it starts or ends with one.
    private static string Code(string text)
    {
        int longest = 0;
        int run = 0;
        foreach (char c in text)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        string ticks = new('`', longest + 1);
        string pad = longest > 0 ? " " : "";
        return ticks + pad + text + pad + ticks;
    }

    // A fenced block whose fence no run of backticks inside can close.
    private static void Block(StringBuilder md, string text, string info)
    {
        string fence = AuditReport.FenceFor(text);
        md.Append(fence).Append(info).Append('\n').Append(text.Replace("\r\n", "\n", StringComparison.Ordinal));
        if (!text.EndsWith('\n'))
        {
            md.Append('\n');
        }

        md.Append(fence).Append('\n');
    }

    // A schema indented for reading; an empty one as the request sends it (ConversationCompactor.EmptySchema).
    private static string IndentedSchema(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object ? Indented(schema) : ConversationCompactor.EmptySchema;

    private static string Indented(JsonElement element)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            element.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan).Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
