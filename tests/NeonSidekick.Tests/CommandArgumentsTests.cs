using NeonSidekick.CustomCommands;

namespace NeonSidekick.Tests;

/// <summary>
/// A custom command's arguments as one list (2026-12-12, the user's ask: the <c>/commands</c> argument editor): the hint read against the names
/// by position, the hint written from the list, and the names the app can use.
/// </summary>
public sealed class CommandArgumentsTests
{
    [Fact]
    public void AMatchingHint_GivesEachItsMarks_AndWritesBackTheSame()
    {
        const string Hint = "<\"subject\"> <words> [\"style\"]";
        var read = CommandArguments.Read(["subject", "words", "style"], Hint);

        Assert.True(read.HintMatched);
        Assert.Equal([new("subject", true, ArgumentKind.Quoted), new("words", true), new CommandArgument("style", false, ArgumentKind.Quoted)], read.Arguments);
        Assert.Equal(Hint, CommandArguments.Hint(read.Arguments));
    }

    [Theory]
    [InlineData("<a>")]                          // a count that doesn't match
    [InlineData("<b> <a>")]                      // the names in another order
    [InlineData("<what to type after it>")]      // the new command's template: free text
    [InlineData("[a] [b] [more]")]               // words past the names
    public void AHintThatDoesntMatch_StartsEveryArgumentOptionalAndUnquoted(string hint)
    {
        var read = CommandArguments.Read(["a", "b"], hint);

        Assert.False(read.HintMatched);
        Assert.Equal([new("a"), new CommandArgument("b")], read.Arguments);
    }

    [Fact]
    public void NoHint_HasNothingToReplace_AndNoNames_NoArguments()
    {
        var unhinted = CommandArguments.Read(["a"], null);
        Assert.True(unhinted.HintMatched);
        Assert.Equal([new CommandArgument("a")], unhinted.Arguments);

        var none = CommandArguments.Read([], null);
        Assert.True(none.HintMatched);
        Assert.Empty(none.Arguments);
        Assert.Null(CommandArguments.Hint([]));
    }

    [Fact]
    public void BadNamesAndRepeats_AreKept_AsRowsTheAppCantUse()
    {
        var read = CommandArguments.Read(["file-name", "style", "style"], "[file-name] [style] [style]");

        Assert.False(read.HintMatched);   // "file-name" is no name, so the hint reads as free text
        Assert.Equal(["file-name", "style", "style"], read.Arguments.Select(a => a.Name));
        Assert.False(CommandArguments.Usable(read.Arguments, 0));
        Assert.True(CommandArguments.Usable(read.Arguments, 1));
        Assert.False(CommandArguments.Usable(read.Arguments, 2));   // a repeat
        Assert.Equal("file-name", CommandArguments.FirstUnusable(read.Arguments)?.Name);
        Assert.Null(CommandArguments.FirstUnusable([new("a"), new CommandArgument("b")]));
    }

    [Fact]
    public void TheTokens_AndTheirQuotingRules()
    {
        Assert.Equal("<x>", new CommandArgument("x", Required: true).Token);
        Assert.Equal("[x]", new CommandArgument("x").Token);
        Assert.Equal("<\"x\">", new CommandArgument("x", Required: true, Kind: ArgumentKind.Quoted).Token);
        Assert.Equal("[\"x\"]", new CommandArgument("x", Kind: ArgumentKind.Quoted).Token);
        Assert.Equal("<#x>", new CommandArgument("x", Required: true, Kind: ArgumentKind.Numeric).Token);   // numeric (2026-12-13)
        Assert.Equal("[#x]", new CommandArgument("x", Kind: ArgumentKind.Numeric).Token);
        Assert.Equal([new CommandArgument("a", true, ArgumentKind.Quoted), new CommandArgument("b"), new CommandArgument("n", false, ArgumentKind.Numeric)], CommandArguments.Tokens("<\"a\">   [b] [#n]"));
        Assert.Null(CommandArguments.Tokens("[#\"x\"]"));    // never numeric and quoted at once
        Assert.Null(CommandArguments.Tokens("[\"#x\"]"));
        Assert.Null(CommandArguments.Tokens("[#]"));        // a mark with no name
        Assert.Null(CommandArguments.Tokens("<\"a>"));      // an unclosed quote is no name
        Assert.Null(CommandArguments.Tokens("<a]"));        // marks that don't pair
        Assert.Null(CommandArguments.Tokens("[1st]"));      // a name never starts with a digit
    }

    [Fact]
    public void ANameRefusal_SaysWhy_AndTheOrderWarning_FollowsAnOptionalArgument()
    {
        IReadOnlyList<CommandArgument> list = [new("a"), new("b", Required: true)];
        Assert.Equal(CustomCommandText.ArgumentNotANameError("x-y"), CommandArguments.NameRefusal(list, "x-y", -1));
        Assert.Equal(CustomCommandText.ArgumentRepeatError("a"), CommandArguments.NameRefusal(list, "a", -1));
        Assert.Null(CommandArguments.NameRefusal(list, "a", 0));   // a row keeps its own name
        Assert.Null(CommandArguments.NameRefusal(list, "c", -1));
        Assert.False(CommandArguments.AfterOptional(list, 0));
        Assert.True(CommandArguments.AfterOptional(list, 1));
        Assert.False(CommandArguments.AfterOptional([new("a", Required: true), new("b", Required: true)], 1));
    }
}
