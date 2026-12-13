using NeonSidekick.CustomCommands;

namespace NeonSidekick.Tests;

/// <summary>A command file's frontmatter read leniently, Claude Code's way: only from line 1, unknown keys ignored, a bad block a warning.</summary>
public class CustomCommandFileTests
{
    [Fact]
    public void NoFrontmatter_TheWholeFileIsTheBody()
    {
        var file = CustomCommandFile.Read("\n\nReview the code.\n\n");
        Assert.Equal("Review the code.", file.Body);
        Assert.Null(file.Description);
        Assert.Null(file.FrontmatterWarning);
        Assert.True(file.UserInvocable);
    }

    [Fact]
    public void AFenceNotOnLineOne_IsBodyText()
    {
        var file = CustomCommandFile.Read("Intro\n---\ndescription: x\n---\nmore");
        Assert.Null(file.Description);
        Assert.Equal("Intro\n---\ndescription: x\n---\nmore", file.Body);
    }

    [Fact]
    public void TheFourKeys_AreRead_AndOthersIgnored()
    {
        var file = CustomCommandFile.Read("---\ndescription: Review a pull request\nargument-hint: [pr-number] [focus]\narguments: [pr, focus]\nuser-invocable: true\nallowed-tools: Bash(git *)\nmodel: opus\n---\nReview PR $pr for $focus.\n");
        Assert.Equal("Review a pull request", file.Description);
        Assert.Equal("[pr-number] [focus]", file.ArgumentHint);   // read as text, never a flow list
        Assert.Equal(["pr", "focus"], file.Arguments);
        Assert.True(file.UserInvocable);
        Assert.Null(file.FrontmatterWarning);
        Assert.Equal("Review PR $pr for $focus.", file.Body);
        Assert.Equal(["allowed-tools", "model"], file.IgnoredKeys);   // named, not honored (2026-11-02, review P12-6)
    }

    /// <summary>A name that isn't one, or repeats, keeps its place as an empty slot (2026-11-02, review P4-1), so the names after it keep their words.</summary>
    [Fact]
    public void ADroppedArgumentName_KeepsItsPlace()
    {
        var file = CustomCommandFile.Read("---\narguments: [file-name, style, style, tone]\n---\nbody");
        Assert.Equal(["", "style", "", "tone"], file.Arguments);
        Assert.True(file.ArgumentDropped);
        Assert.False(CustomCommandFile.Read("---\narguments: [a, b]\n---\nbody").ArgumentDropped);
        Assert.Empty(CustomCommandFile.Read("---\ndescription: x\n---\nbody").IgnoredKeys!);
    }

    [Theory]
    [InlineData("arguments: [issue, branch]")]
    [InlineData("arguments: issue branch")]
    [InlineData("arguments:\n  - issue\n  - branch")]
    [InlineData("arguments:\n- issue\n- branch")]
    public void Arguments_ReadEveryWay(string line)
    {
        Assert.Equal(["issue", "branch"], CustomCommandFile.Read("---\n" + line + "\n---\nbody").Arguments);
    }

    [Fact]
    public void AColumnZeroListUnderAnUnknownKey_KeepsTheOtherFields()
    {
        var file = CustomCommandFile.Read("---\nallowed-tools:\n- Bash(git add:*)\n- Bash(git status:*)\ndescription: Create a git commit\n---\nCommit it.");
        Assert.Equal("Create a git commit", file.Description);
        Assert.Null(file.FrontmatterWarning);
    }

    [Fact]
    public void ThreeDots_CloseTheFrontmatter()
    {
        var file = CustomCommandFile.Read("---\ndescription: dotted\n...\nthe body");
        Assert.Equal("dotted", file.Description);
        Assert.Equal("the body", file.Body);
    }

    [Fact]
    public void APlainValue_IsCutAtAComment_AndAQuotedOneKeptWhole()
    {
        Assert.Equal("Review PR", CustomCommandFile.Read("---\ndescription: Review PR #42\n---\nx").Description);
        Assert.Equal("Review PR #42", CustomCommandFile.Read("---\ndescription: \"Review PR #42\"\n---\nx").Description);
    }

    [Fact]
    public void FrontmatterThatDoesNotRead_LoadsWithAWarning()
    {
        var file = CustomCommandFile.Read("---\ndescription: fine\nthis line is no pair\n---\nThe body.");
        Assert.Null(file.Description);
        Assert.StartsWith("the frontmatter didn't read", file.FrontmatterWarning);
        Assert.Equal("The body.", file.Body);
    }

    /// <summary>
    /// The front matter's other lines (2026-12-08, the user's ask: <c>/commands</c>' view draws them as <c>/skills</c>' does): every entry's lines but
    /// <c>description</c>'s, verbatim, a multi-line description block left out whole; null with no front matter, no closing fence or a bad block.
    /// </summary>
    [Fact]
    public void OtherLines_HoldEveryKeyButTheDescription_Verbatim()
    {
        var file = CustomCommandFile.Read("---\ndescription: Review a pull request\nargument-hint: [pr-number]\nallowed-tools: Bash(git *)\n---\nBody.\n");
        Assert.Equal(["argument-hint: [pr-number]", "allowed-tools: Bash(git *)"], file.OtherLines);
        Assert.Equal("Review a pull request", file.Description);   // the other fields as before
        Assert.Equal("[pr-number]", file.ArgumentHint);
        Assert.Equal("Body.", file.Body);

        var block = CustomCommandFile.Read("---\nDescription: |\n  Two lines\n  of it\nmodel: opus\n---\nBody.\n");
        Assert.Equal(["model: opus"], block.OtherLines);   // the whole block left out, its key in any case

        Assert.Null(CustomCommandFile.Read("Just a body.").OtherLines);
        Assert.Null(CustomCommandFile.Read("---\ndescription: open\nSay hello.").OtherLines);
        Assert.Null(CustomCommandFile.Read("---\ndescription: x\nnot a pair\n---\nThe body.").OtherLines);
    }

    [Fact]
    public void AnUnclosedFence_MakesTheRestTheBody_WithAWarning()
    {
        var file = CustomCommandFile.Read("---\ndescription: open\nSay hello.");
        Assert.Equal(CustomCommandText.UnclosedFrontmatterWarning, file.FrontmatterWarning);
        Assert.Equal("description: open\nSay hello.", file.Body);
    }

    [Fact]
    public void ABomAndCrlf_AreFolded()
    {
        var file = CustomCommandFile.Read("﻿---\r\ndescription: crlf\r\n---\r\nline one\r\nline two\r\n");
        Assert.Equal("crlf", file.Description);
        Assert.Equal("line one\nline two", file.Body);
    }

    [Fact]
    public void UserInvocableFalse_IsRead()
    {
        Assert.False(CustomCommandFile.Read("---\nuser-invocable: false\n---\nx").UserInvocable);
    }

    [Fact]
    public void TheFallbackDescription_IsTheFirstLine_ItsHeadingMarkOff()
    {
        Assert.Equal("Review the diff", CustomCommandFile.FallbackDescription("\n## Review the diff\nthen more"));
        Assert.Null(CustomCommandFile.FallbackDescription("\n\n"));
    }

    [Theory]
    [InlineData("Diff: !`gh pr diff`", true)]
    [InlineData("!`git status`", true)]
    [InlineData("```!\ngh pr view\n```", true)]
    [InlineData("KEY=!`x`", false)]
    [InlineData("Say it! `quoted`", false)]
    public void ShellLines_AreFound_AsClaudeReadsThem(string body, bool shell)
    {
        Assert.Equal(shell, CustomCommandFile.HasShellLine(body));
    }

    [Fact]
    public void TheTemplate_ReadsBackAsACommand_WithNoPlaceholderInItsBody()
    {
        var file = CustomCommandFile.Read(CustomCommandText.Template("triage"));
        Assert.Null(file.FrontmatterWarning);
        Assert.Equal(CustomCommandText.TemplateBody("triage"), file.Body);
        Assert.Equal("say what /triage does (shown in the / list and /help)", file.Description);
        Assert.Equal("<what to type after it>", file.ArgumentHint);
        Assert.DoesNotContain("$", file.Body);
        Assert.Equal(CustomCommandText.TemplateBody("triage"), CustomCommandTemplate.Expand(file.Body, "", file.Arguments));
    }

    /// <summary>
    /// The raw names (2026-12-12, the argument editor's rows): split as <see cref="CustomCommandFile.ArgumentNames"/> splits them, a bad name and
    /// a repeat kept as written, while <see cref="CustomCommandFile.ArgumentNames"/> still gives each an empty slot.
    /// </summary>
    [Fact]
    public void RawArgumentNames_KeepABadNamesText_WhereArgumentNamesKeepsAnEmptySlot()
    {
        Assert.Equal(["file-name", "style", "style"], CustomCommandFile.RawArgumentNames("[file-name, style, style]", null));
        Assert.Equal(["", "style", ""], CustomCommandFile.ArgumentNames("[file-name, style, style]", null));
        Assert.Equal(["a", "b"], CustomCommandFile.RawArgumentNames("  a   b ", null));
        Assert.Equal(["x-y", "z"], CustomCommandFile.RawArgumentNames("", ["x-y", "z"]));

        var file = CustomCommandFile.Read("---\narguments: [file-name, style]\n---\nBody\n");
        Assert.Equal(["file-name", "style"], file.RawArguments);
        Assert.Equal(["", "style"], file.Arguments);
        Assert.Empty(CustomCommandFile.Read("Body only.").RawArguments);

        // An empty last piece is no name (2026-12-13, review #13): [] and [ ] declare none, [a, b,] two; a middle empty slot keeps its place.
        Assert.Empty(CustomCommandFile.RawArgumentNames("[]", null));
        Assert.Empty(CustomCommandFile.RawArgumentNames("[ ]", null));
        Assert.Equal(["a", "b"], CustomCommandFile.RawArgumentNames("[a, b,]", null));
        Assert.Equal(["a", "", "b"], CustomCommandFile.RawArgumentNames("[a,,b]", null));
        Assert.Equal(["a", "b"], CustomCommandFile.RawArgumentNames("[\"a\", 'b' ]", null));
        Assert.False(CustomCommandFile.Read("---\narguments: []\n---\nbody").ArgumentDropped);
        Assert.False(CustomCommandFile.Read("---\narguments: [a, b,]\n---\nbody").ArgumentDropped);
    }
}
