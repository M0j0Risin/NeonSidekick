using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage sysprompt</c>'s Markdown and words (2026-11-23, the user's ask): the system message and each tool word for word, a fence no text
/// inside can close; the file's name and the parse. Never the conversation (2026-12-15, the user's ask: <c>/usage sysprompt conversation</c> gone).
/// </summary>
public sealed class UsageExportTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 23, 19, 42, 7, 318, TimeSpan.Zero);

    private static UsageExportFacts Facts(string prompt = "You are Neon.\nBe brief.") =>
        new(At, "qwen3", "neon", 151_400, prompt, 9_800, [new EchoTool()], 120);

    [Fact]
    public void Markdown_HoldsThePrompt_AndTheTools()
    {
        string md = UsageExport.Markdown(Facts());

        Assert.StartsWith(UsageExport.PromptHeading + "\n\n- **Exported:** 2026-11-23 19:42:07\n- **Model:** `qwen3`\n- **Profile:** `neon`\n"
            + "- **Size:** ~9.9k of 151.4k tokens (7%): system message ~9.8k, tools ~120\n\n*" + UsageExport.AsSentLine + "*\n", md);
        Assert.Contains("*\n\n" + UsageExport.PromptContentsLine + "\n\n## System message\n", md);
        Assert.Equal("**Contents:** [System message](#system-message) · [Tools](#tools)", UsageExport.PromptContentsLine);
        Assert.Contains("## System message\n~9.8k tokens.\n```text\nYou are Neon.\nBe brief.\n```\n", md);
        Assert.Contains("## Tools\n1 tool, ~120 tokens.\n" + UsageExport.SchemaLine + "\n\n### echo\n```text\nEchoes the text back.\n```\n```json\n{\n  \"type\": \"object\",", md);
        Assert.EndsWith("```\n", md);   // the last tool's schema
        Assert.DoesNotContain("onversation", md);
        Assert.DoesNotContain("\r", md);
        Assert.Equal("(wrote the system prompt to a.md: the system message and 74 tools.)", UsageText.Exported("a.md", 74));
    }

    [Fact]
    public void Markdown_AFenceInsideATextGetsALongerFence()
    {
        string md = UsageExport.Markdown(Facts("look:\n```cs\nx\n```"));
        Assert.Contains("````text\nlook:\n```cs\nx\n```\n````\n", md);
    }

    [Fact]
    public void Markdown_NoModelYet_SaysSo()
    {
        string md = UsageExport.Markdown(Facts() with { Model = null, Window = null });
        Assert.Contains("- **Model:** " + UsageExport.NoModelYet + "\n", md);
        Assert.Contains("- **Size:** ~9.9k tokens: system message ~9.8k, tools ~120\n", md);
    }

    /// <summary>The header's facts one list item each (2026-11-23, the user's ask), the working folder among them, each name in code no backtick closes.</summary>
    [Fact]
    public void Markdown_TheHeader_NamesTheWorkingFolder_InCodeNoBacktickCloses()
    {
        string md = UsageExport.Markdown(Facts() with { Folder = @"C:\My Project2", Model = "odd`model" });
        Assert.Contains("- **Working folder:** `C:\\My Project2`\n", md);
        Assert.Contains("- **Model:** `` odd`model ``\n", md);
        Assert.DoesNotContain("Working folder", UsageExport.Markdown(Facts()));
    }

    [Fact]
    public void ExportFileName_IsStampedToTheMillisecond_ThenNumbered()
    {
        Assert.Equal("neon-sysprompt-20261123-194207-318.md", UsageText.ExportFileName(At, 1));
        Assert.Equal("neon-sysprompt-20261123-194207-318-2.md", UsageText.ExportFileName(At, 2));
    }

    [Theory]
    [InlineData("sysprompt", true, null, null)]
    [InlineData("SYSPROMPT to=x", true, "x", null)]
    [InlineData("sysprompt to=x/", true, "x/", null)]
    [InlineData("sysprompt \"to=my notes/c.md\"", true, "my notes/c.md", null)]
    [InlineData("sysprompt conversation", true, null, UsageText.SyspromptUsage)]   // gone since 2026-12-15, the user's ask
    [InlineData("sysprompt to=x conversation", true, null, UsageText.SyspromptUsage)]
    [InlineData("sysprompt foo", true, null, UsageText.SyspromptUsage)]
    [InlineData("sysprompt to=", true, null, UsageText.SyspromptUsage)]
    [InlineData("sysprompt to=a to=b", true, null, UsageText.SyspromptUsage)]
    [InlineData("prompt", false, null, null)]
    [InlineData("syspromptx", false, null, null)]
    [InlineData("", false, null, null)]
    public void ParseSysprompt_IsPinned(string args, bool isIt, string? to, string? error)
    {
        Assert.Equal((isIt, to, error), UsageText.ParseSysprompt(args));
        Assert.Equal(isIt, UsageText.IsSysprompt(args));
    }

    [Fact]
    public void ToAnotherDocumentType_IsRefused()
    {
        Assert.NotNull(OutputNames.Refusal("out.pdf", UsageText.ExportExtension, _ => false));
        Assert.Null(OutputNames.Refusal("ctx", UsageText.ExportExtension, _ => false));
    }
}
