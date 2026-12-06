using NeonSidekick.App;
using NeonSidekick.CustomCommands;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The <c>Global commands</c> switch (2026-11-29, the user's ask, <c>Global skills</c>' shape): off, the home's <c>commands</c> folder is neither read
/// nor written. The scan, the editor, completion, the plain list and the pane's pure parts.
/// </summary>
public sealed class GlobalCommandsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-gcmds-" + Guid.NewGuid().ToString("N"));
    private readonly string _profile;
    private readonly string _global;

    public GlobalCommandsTests()
    {
        _profile = Path.Combine(_dir, "profile", "commands");
        _global = Path.Combine(_dir, "home", "commands");
        Directory.CreateDirectory(_profile);
        Directory.CreateDirectory(_global);
    }

    public void Dispose() => Junction.DeleteTree(_dir);

    private CustomCommandRoots Roots(bool globalOn) => new(_profile, _global, globalOn);

    private static string Write(string root, string name, string text)
    {
        string path = Path.Combine(root, name + ".md");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void Off_TheScanReadsNoGlobalFile_AndAProfileTwinRuns()
    {
        Write(_global, "triage", "Global triage.");
        Write(_global, "review", "Global review.");
        Write(_profile, "review", "Profile review.");

        var on = new CustomCommandCatalog(() => Roots(true)).Scan();
        Assert.Equal(["review", "triage"], on.Commands.Select(c => c.Name));
        Assert.Single(on.Shadowed);   // the global review, under the profile's

        var off = new CustomCommandCatalog(() => Roots(false)).Scan();
        var review = Assert.Single(off.Commands);
        Assert.Equal(CustomCommandScope.Profile, review.Scope);
        Assert.Empty(off.Shadowed);   // no shadow across the two
        Assert.Empty(off.Problems);
        Assert.Null(off.Find("triage"));
        Assert.False(off.Roots.GlobalOn);
    }

    /// <summary>A flip changes the roots record, so <see cref="CustomCommandCatalog.Recent"/> scans again inside its reuse window.</summary>
    [Fact]
    public void AFlip_ScansAgain_InsideTheReuseWindow()
    {
        Write(_global, "triage", "Global triage.");
        bool globalOn = true;
        var time = new ManualTimeProvider();
        var catalog = new CustomCommandCatalog(() => Roots(globalOn), time);
        Assert.Equal("triage", Assert.Single(catalog.Recent().Commands).Name);

        globalOn = false;
        Assert.Empty(catalog.Recent().Commands);
        globalOn = true;
        Assert.Single(catalog.Recent().Commands);
    }

    [Fact]
    public void Off_TheRootsWriteOnlyTheProfile()
    {
        Assert.Equal([CustomCommandScope.Profile, CustomCommandScope.Global], Roots(true).WritableScopes);
        Assert.Equal([CustomCommandScope.Profile], Roots(false).WritableScopes);
        Assert.True(Roots(false).Hides(CustomCommandScope.Global));
        Assert.False(Roots(false).Hides(CustomCommandScope.Profile));
        Assert.False(Roots(true).Hides(CustomCommandScope.Global));
        Assert.NotEqual(Roots(true), Roots(false));   // a record: the switch is part of what a scan is of
    }

    /// <summary>Every write into the home's folder is refused with <see cref="CustomCommandEditOutcome.GlobalOff"/>, nothing written.</summary>
    [Fact]
    public void Off_TheEditorRefusesEveryGlobalWrite()
    {
        var off = Roots(false);
        string file = Write(_global, "triage", "Global triage.");
        string mine = Write(_profile, "mine", "Mine.");
        string other = Path.Combine(_dir, "other", "commands");

        Assert.Equal(CustomCommandEditOutcome.GlobalOff, CustomCommandEditor.Create(off, CustomCommandScope.Global, "fresh").Outcome);
        Assert.Equal(CustomCommandEditOutcome.GlobalOff, CustomCommandEditor.Save(off, CustomCommandScope.Global, "saved", "Text.").Outcome);
        Assert.Equal(CustomCommandEditOutcome.GlobalOff, CustomCommandEditor.Rename(off, CustomCommandScope.Global, file, "renamed").Outcome);
        Assert.Equal(CustomCommandEditOutcome.GlobalOff, CustomCommandEditor.Move(off, CustomCommandScope.Global, file, CustomCommandScope.Profile).Outcome);
        Assert.Equal(CustomCommandEditOutcome.GlobalOff, CustomCommandEditor.Move(off, CustomCommandScope.Profile, mine, CustomCommandScope.Global).Outcome);
        Assert.Equal(CustomCommandEditOutcome.GlobalOff, CustomCommandEditor.MoveToProfile(off, CustomCommandScope.Global, file, other).Outcome);
        Assert.Equal(CustomCommandEditOutcome.GlobalOff, CustomCommandEditor.CopyToProfile(off, CustomCommandScope.Global, file, other).Outcome);
        Assert.Equal(CustomCommandEditOutcome.GlobalOff, CustomCommandEditor.Delete(off, CustomCommandScope.Global, file, bin: null).Outcome);

        Assert.Equal(["triage.md"], Directory.GetFiles(_global).Select(Path.GetFileName));
        Assert.True(File.Exists(mine));
        Assert.False(Directory.Exists(other));
        Assert.Equal(CustomCommandText.GlobalCommandsOff, CustomCommandsMenu.Refusal(new CustomCommandEditResult(CustomCommandEditOutcome.GlobalOff, "fresh", CustomCommandScope.Global)));

        // The profile's own writes go on as ever.
        Assert.Equal(CustomCommandEditOutcome.Created, CustomCommandEditor.Create(off, CustomCommandScope.Profile, "fresh").Outcome);
    }

    [Fact]
    public void Off_CompletionOffersNoGlobalSwitch()
    {
        Assert.Equal(["new triage --global"], CustomCommandsCommand.Complete("new triage -").Select(i => i.Text));
        Assert.Empty(CustomCommandsCommand.Complete("new triage -", globalOn: false));
        Assert.Empty(CustomCommandsCommand.Complete("save sum ", globalOn: false));
        Assert.Equal(["new", "save"], CustomCommandsCommand.Complete("", globalOn: false).Select(i => i.Text));
    }

    /// <summary>The "runs instead of the global one" note goes quiet while off, though a global file holds the name.</summary>
    [Fact]
    public void Off_OverrideNote_IsEmpty()
    {
        Write(_global, "review", "Global review.");

        Assert.NotEqual("", CustomCommandsMenu.OverrideNote(Roots(true), CustomCommandScope.Profile, "review"));
        Assert.Equal("", CustomCommandsMenu.OverrideNote(Roots(false), CustomCommandScope.Profile, "review"));
    }

    [Fact]
    public void Off_ThePlainList_SaysTheGlobalFolderIsOff_AndNewHasNoGlobal()
    {
        var on = CustomCommandText.Lines(new CustomCommandCatalog(() => Roots(true)).Scan());
        var off = CustomCommandText.Lines(new CustomCommandCatalog(() => Roots(false)).Scan());

        Assert.EndsWith(_global + " (global)", on[^2], StringComparison.Ordinal);
        Assert.Equal("New: /commands new <name> [--global]", on[^1]);
        Assert.EndsWith(_global + " (global: off)", off[^2], StringComparison.Ordinal);
        Assert.Equal("New: /commands new <name>", off[^1]);
    }

    /// <summary>
    /// The pane's sub-tabs come from the scan's roots: no global sub-tab while off, and since 2026-12-05 (the user's ask) no all either,
    /// profile alone, its rows untagged.
    /// </summary>
    [Fact]
    public void Off_ThePaneHasNoGlobalSubTab()
    {
        var on = new CustomCommandCatalog(() => Roots(true)).Scan();
        var off = new CustomCommandCatalog(() => Roots(false)).Scan();

        Assert.Equal(3, CustomCommandsMenu.Page(on, "", 0).Page.Tabs![0].SubTabs!.Count);
        var subs = CustomCommandsMenu.Page(off, "", 2).Page.Tabs![0];
        Assert.Equal(CustomCommandsMenu.SubTitlesFor(globalOn: false), subs.SubTabs!.Select(t => t.Title));
        Assert.Equal(["profile"], CustomCommandsMenu.SubTitlesFor(globalOn: false));
        Assert.Equal(["all", "profile", "global"], CustomCommandsMenu.SubTitlesFor(globalOn: true));
        Assert.Equal(0, subs.Sub);   // clamped to the strip
        Assert.Equal(CustomCommandScope.Profile, CustomCommandsMenu.ScopeOf(0, globalOn: false));
        Assert.Equal(CustomCommandText.ScopeName(CustomCommandScope.Global), CustomCommandsMenu.SubTitlesFor(globalOn: true)[^1]);
    }
}
