using NeonSidekick.CustomCommands;

namespace NeonSidekick.Tests;

/// <summary>
/// The placeholders as Claude Code reads them (code.claude.com/docs/en/slash-commands, read 2026-10-30): 0-based words, shell-style quoting,
/// named arguments read whole, the one-backslash escape, one pass, and the <c>ARGUMENTS:</c> line when nothing took the text.
/// </summary>
public class CustomCommandTemplateTests
{
    private static string Expand(string body, string args, params string[] names) => CustomCommandTemplate.Expand(body, args, names);

    /// <summary>A dropped name's slot keeps the next name on its own word (2026-11-02, review P4-1): <c>$style</c> is the second word.</summary>
    [Fact]
    public void ANameAfterADroppedOne_BindsItsOwnWord()
    {
        var names = CustomCommandFile.Read("---\narguments: [file-name, style]\n---\nx").Arguments;
        Assert.Equal("style=formal", CustomCommandTemplate.Expand("style=$style", "report.txt formal", names));
    }

    [Fact]
    public void Arguments_IsTheTypedText_Trimmed()
    {
        Assert.Equal("Fix issue 123 high", Expand("Fix issue $ARGUMENTS", "  123 high "));
    }

    [Fact]
    public void IndexedPlaceholders_AreZeroBased()
    {
        Assert.Equal("first=a second=b", Expand("first=$0 second=$1", "a b"));
        Assert.Equal("first=a second=b", Expand("first=$ARGUMENTS[0] second=$ARGUMENTS[1]", "a b"));
    }

    [Fact]
    public void Quotes_GroupWords_AndAreTakenOff()
    {
        Assert.Equal(["hello world", "second"], CustomCommandTemplate.SplitWords("\"hello world\" second"));
        Assert.Equal(["single quoted", "x"], CustomCommandTemplate.SplitWords("'single quoted' x"));
        Assert.Equal(["don't", "stop"], CustomCommandTemplate.SplitWords("don't stop"));   // a quote mid-word opens nothing
        Assert.Equal(["\"open"], CustomCommandTemplate.SplitWords("\"open"));            // no match: kept as typed
        Assert.Equal("[hello world]", Expand("[$0]", "\"hello world\" second"));
    }

    /// <summary>
    /// A quote groups only when the next same quote ends a word (2026-10-31, review P6-2, P6-4): English apostrophes stay, a quote inside a
    /// word groups with its match.
    /// </summary>
    [Fact]
    public void AQuote_GroupsOnlyWhenItsMatchEndsAWord()
    {
        Assert.Equal(["'cause", "it's", "broken"], CustomCommandTemplate.SplitWords("'cause it's broken"));
        Assert.Equal(["--title=two words", "v2"], CustomCommandTemplate.SplitWords("--title=\"two words\" v2"));
        Assert.Equal(["don't", "stop", "here"], CustomCommandTemplate.SplitWords("don't stop 'here'"));
    }

    /// <summary>An attachment label is one word (2026-10-31, review P3-1), so <c>$0</c> names the picture whole.</summary>
    [Fact]
    public void AnAttachmentLabel_IsOneWord()
    {
        Assert.Equal(["[Image #1]", "playful"], CustomCommandTemplate.SplitWords("[Image #1] playful"));
        Assert.Equal(["[PDF #2 my report.pdf]", "x"], CustomCommandTemplate.SplitWords("[PDF #2 my report.pdf] x"));
        Assert.Equal("Describe [Image #1], playful", Expand("Describe $0, $1", "[Image #1] playful"));
    }

    [Fact]
    public void AMissingIndexedWord_StaysAsWritten()
    {
        Assert.Equal("a and $2", Expand("$0 and $2", "a b"));
        Assert.Equal("$ARGUMENTS[5] then a", Expand("$ARGUMENTS[5] then $0", "a"));
    }

    [Fact]
    public void ManyDigits_AreOneIndex()
    {
        var words = string.Join(' ', Enumerable.Range(0, 11).Select(i => "w" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal("w10", Expand("$10", words));
    }

    [Fact]
    public void NamedArguments_TakeTheWordsInOrder_AndAMissingOneIsEmpty()
    {
        Assert.Equal("issue 42 on main", Expand("issue $issue on $branch", "42 main", "issue", "branch"));
        Assert.Equal("issue 42 on .", Expand("issue $issue on $branch.", "42", "issue", "branch"));
    }

    [Fact]
    public void ANamedArgument_IsReadWhole()
    {
        // $pathname is never $path + "name"; a $word that is no declared name (a tool mention) is left alone.
        Assert.Equal("$pathname and x.cs", Expand("$pathname and $path", "x.cs", "path"));
        Assert.Equal("use $web_search for x", Expand("use $web_search for $0", "x"));
    }

    [Fact]
    public void OneBackslash_MakesAPlaceholderLiteral()
    {
        Assert.Equal("costs $1.00 for a", Expand("costs \\$1.00 for $0", "a"));
        Assert.Equal("\\\\a", Expand("\\\\$0", "a"));       // two backslashes: both kept, and it still expands
        Assert.Equal("\\$x a", Expand("\\$x $0", "a"));      // before any other $: left as it is
    }

    [Fact]
    public void ATypedValue_IsNeverExpandedAgain()
    {
        Assert.Equal("got $1 and $ARGUMENTS", Expand("got $0", "\"$1 and $ARGUMENTS\""));
    }

    [Fact]
    public void ArgumentsLine_IsAddedOnlyWhenNothingTookTheText()
    {
        Assert.Equal("Review the code.\n\nARGUMENTS: src/x.cs", Expand("Review the code.\n", "src/x.cs"));
        Assert.Equal("Review the code.", Expand("Review the code.", "  "));                       // nothing typed: nothing added
        Assert.Equal("Look at .", Expand("Look at $focus.", "", "focus"));                        // a named one counts even when empty
        Assert.Equal("Look at .", Expand("Look at $focus.", "", "focus"));
        Assert.Equal("Fix $3\n\nARGUMENTS: a", Expand("Fix $3", "a"));                           // an indexed one left as written doesn't
        Assert.Equal("a", Expand("$0", "a"));                                                    // filled: no line
    }

    [Fact]
    public void PictureLabels_AreKeptAsTheirText()
    {
        Assert.Equal("Describe [Image #1] please", Expand("Describe $ARGUMENTS please", "[Image #1]"));
    }

    [Fact]
    public void Escape_WritesTextBackAsItWasSent()
    {
        string text = "costs $5, all of $ARGUMENTS, $web_search stays";
        string escaped = CustomCommandTemplate.Escape(text, out bool may);
        Assert.False(may);
        Assert.Equal("costs \\$5, all of \\$ARGUMENTS, $web_search stays", escaped);
        Assert.Equal(text, Expand(escaped, ""));

        CustomCommandTemplate.Escape("already \\$1", out may);
        Assert.True(may);   // \\$1 still expands: the notice says it may read differently
    }

    // ── LivePlaceholders and Unescape (2026-11-28, Item #14 of the /usage cleanup) ─────────────

    [Fact]
    public void LivePlaceholders_AreWhatExpandFills()
    {
        Assert.Equal(["$ARGUMENTS", "$1", "$name"], CustomCommandTemplate.LivePlaceholders("Do $ARGUMENTS, then $1 and $name; $ARGUMENTS again, $other stays.", ["name"]));
        Assert.Empty(CustomCommandTemplate.LivePlaceholders("An escaped \\$1 is text.", []));
        Assert.Equal(["$0"], CustomCommandTemplate.LivePlaceholders("Two slashes \\\\$0 still expand.", []));   // $0 the first word
        Assert.Equal("Two slashes \\\\x still expand.", CustomCommandTemplate.Expand("Two slashes \\\\$0 still expand.", "x", []));
    }

    [Fact]
    public void Unescape_UndoesEscape_AndLeavesTheRest()
    {
        const string text = "Send $1 and $ARGUMENTS and $ARGUMENTS[2] as written; $name and a \\ alone stay.";
        Assert.Equal(text, CustomCommandTemplate.Unescape(CustomCommandTemplate.Escape(text, out bool may)));
        Assert.False(may);
        Assert.Equal("keep \\\\$1", CustomCommandTemplate.Unescape("keep \\\\$1"));
        Assert.Equal("plain $1", CustomCommandTemplate.Unescape("plain \\$1"));
    }

    /// <summary>With the file's declared names (2026-11-29, the review of 48472034's #19): a <c>\$name</c> loses its backslash too; an undeclared one keeps it.</summary>
    [Fact]
    public void Unescape_WithTheDeclaredNames_TakesTheirBackslashToo()
    {
        Assert.Equal("Send $name and $1; \\$other stays.", CustomCommandTemplate.Unescape("Send \\$name and \\$1; \\$other stays.", ["name"]));
        Assert.Equal("Send \\$name and $1", CustomCommandTemplate.Unescape("Send \\$name and \\$1"));
    }

    /// <summary>
    /// The argument editor's counts (2026-12-12): each declared name's live uses, the whole identifier read (<c>$subjects</c> is no use of
    /// <c>subject</c>) and an escaped <c>\$subject</c> left out, as <see cref="CustomCommandTemplate.Expand"/> would fill them.
    /// </summary>
    [Fact]
    public void NamedUses_CountsEachDeclaredNamesLiveUses()
    {
        var uses = CustomCommandTemplate.NamedUses("Write about $subject, then $subject again; \\$subject stays, $subjects is another, $style.", ["subject", "style", "mood", ""]);

        Assert.Equal(2, uses["subject"]);
        Assert.Equal(1, uses["style"]);
        Assert.Equal(0, uses["mood"]);
        Assert.False(uses.ContainsKey(""));
    }
}
