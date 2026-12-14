using NeonSidekick.App;
using NeonSidekick.Platform;

namespace NeonSidekick.Tests;

/// <summary>
/// <see cref="Asides"/> (2026-12-14, the user's ask): a few unknown words drawn as a reply of their own. The tests never spell a real
/// word: the table's entry is taken by position, and a word of the tests' own is added through <see cref="Asides.With"/>.
/// </summary>
public class AsidesTests
{
    internal static Aside TestAside(params AsideBeat[] beats) => new(Fnv1a.Hash("/testaside"), _ => beats);

    [Fact]
    public void TheTablesEntry_FillsTheProfilesName_AfterOnePause()
    {
        var beats = Asides.All[0].Beats("work");

        Assert.Equal(2, beats.Count);
        Assert.Equal(TimeSpan.Zero, beats[0].Before);
        Assert.Contains('\n', beats[0].Text);
        Assert.Equal(TimeSpan.FromSeconds(1), beats[1].Before);
        Assert.StartsWith("\n\n", beats[1].Text, StringComparison.Ordinal);
        Assert.Contains("Property of work.", beats[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Find_AnOrdinaryWord_IsNull_AndATestWord_IsCaseBlind_UntilDisposed()
    {
        Assert.Null(Asides.Find("/bogus"));
        var aside = TestAside(new AsideBeat(TimeSpan.Zero, "hi"));
        using (Asides.With(aside))
        {
            Assert.Same(aside, Asides.Find("/testaside"));
            Assert.Same(aside, Asides.Find("/TestAside"));
            Assert.Null(Asides.Find("testaside"));   // the slash is part of the mark
        }

        Assert.Null(Asides.Find("/testaside"));
    }

    /// <summary>The log stays truthful (the user's ask): such a word notes <c>(egg)</c>, every other unknown word <c>(unknown)</c>.</summary>
    [Fact]
    public void CommandLogLine_NotesAnAside_AsAnEgg()
    {
        using (Asides.With(TestAside(new AsideBeat(TimeSpan.Zero, "hi"))))
        {
            Assert.Equal("Command /testaside (egg)", ChatScreen.CommandLogLine(SlashCommand.Unknown, "/testaside"));
            Assert.Equal("Command /TestAside (egg): now", ChatScreen.CommandLogLine(SlashCommand.Unknown, "/TestAside now"));
            Assert.Equal("Command /bogus (unknown)", ChatScreen.CommandLogLine(SlashCommand.Unknown, "/bogus"));
        }

        Assert.Equal(" (egg)", Asides.LogNote);
    }
}
