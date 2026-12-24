using NeonSidekick.App;
using NeonSidekick.CustomCommands;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The <c>/commands</c> pane's rows, footer band and move targets (2026-10-30, the custom commands plan). Pure parts.</summary>
public class CustomCommandsMenuTests
{
    private static readonly CustomCommandRoots Roots = new(Path.Combine("p", "commands"), Path.Combine("h", "commands"));

    private static CustomCommand Command(string name, CustomCommandScope scope, string body = "Body.", string? hint = null, string? warning = null) =>
        new(name, scope, Path.Combine(scope == CustomCommandScope.Profile ? Roots.Profile : Roots.Global, name + ".md"), "does " + name, hint, [], warning, body);

    [Fact]
    public void MoveTargets_TheOtherScopeFirst_ThenTheOtherProfiles()
    {
        Assert.Equal([CustomCommandText.ToGlobal, "to profile work", "to profile home"],
            CustomCommandsMenu.MoveTargets(CustomCommandScope.Profile, sameFolder: false, otherScope: true, ["work", "home"]).Select(t => t.Label));
        Assert.Equal([CustomCommandText.ToThisProfile], CustomCommandsMenu.MoveTargets(CustomCommandScope.Global, false, true, []).Select(t => t.Label));
        Assert.Equal(["to profile work"], CustomCommandsMenu.MoveTargets(CustomCommandScope.Profile, sameFolder: true, otherScope: true, ["work"]).Select(t => t.Label));
        Assert.Equal(["to profile work"], CustomCommandsMenu.MoveTargets(CustomCommandScope.Global, false, otherScope: false, ["work"]).Select(t => t.Label));   // a hidden global row
    }

    [Fact]
    public void Rows_NewFirst_ThenCommands_ThenShadowedAndSkipped()
    {
        var review = Command("review", CustomCommandScope.Profile, hint: "[file]");
        var hidden = Command("review", CustomCommandScope.Global);
        var clear = Command("clear", CustomCommandScope.Global);
        var scan = new CustomCommandScan([review], [new(hidden, null, review), new(clear, "/clear", null)], [new(Path.Combine(Roots.Profile, "bad name.md"), CustomCommandScope.Profile, "not a command name")]);

        var rows = CustomCommandsMenu.Rows(scan with { Roots = Roots }, "", null);

        Assert.Equal(CommandsRowKind.New, rows[0].Kind);
        Assert.Equal(CommandsRowKind.Command, rows[3].Kind);   // after the gap and the Commands heading (2026-12-08)
        Assert.Contains("[[file]]", rows[3].Markup);   // a hint is escaped: [issue] is Spectre markup otherwise
        Assert.Equal(2, rows.Count(r => r.Kind == CommandsRowKind.Shadow));
        Assert.Single(rows, r => r.Kind == CommandsRowKind.Problem);
        Assert.Equal(3, rows.Count(r => r.Heading));   // Commands, Shadowed, Skipped
        Assert.Equal(["review", "clear"], rows.Where(r => r.Kind == CommandsRowKind.Shadow).Select(r => r.Shadow!.Command.Name));
    }

    [Fact]
    public void Rows_AFilter_KeepsNewFirst_AndShowsTheNoMatchRowUnderIt()
    {
        var scan = new CustomCommandScan([Command("review", CustomCommandScope.Profile), Command("triage", CustomCommandScope.Global)], [], []);

        var kept = CustomCommandsMenu.Rows(scan with { Roots = Roots }, "tri", null);
        Assert.Equal([CommandsRowKind.New, CommandsRowKind.Other, CommandsRowKind.Other, CommandsRowKind.Command], kept.Select(r => r.Kind));
        Assert.Equal(SectionRule.Markup(CustomCommandText.CommandsHeading, "1"), kept[2].Markup);   // the heading counts what the filter keeps
        Assert.Equal("triage", kept[3].Command!.Name);

        var none = CustomCommandsMenu.Rows(scan with { Roots = Roots }, "zzz", null);
        Assert.Equal(CommandsRowKind.New, none[0].Kind);
        Assert.Equal(MenuFilter.NoMatchRow("zzz"), none[1].Markup);

        var (page, _) = CustomCommandsMenu.Page(scan with { Roots = Roots }, "tri", 0);
        Assert.Equal(MenuFilter.CaptionOrNull("tri", 1, 2), page.Tabs![0].SubTabs![0].Caption);   // + New command… is never counted
    }

    /// <summary>The review series' #10: a typed filter puts the cursor on the first command, shadowed or skipped row, on every scope's tab; the new row when nothing matches.</summary>
    [Fact]
    public void FirstMatchRow_IsTheFirstCommandShadowedOrSkippedRow_ElseTheNewRow()
    {
        var hidden = Command("clear", CustomCommandScope.Global);
        var scan = new CustomCommandScan([Command("review", CustomCommandScope.Profile), Command("triage", CustomCommandScope.Global)], [new(hidden, "/clear", null)], []) with { Roots = Roots };

        var kept = CustomCommandsMenu.Rows(scan, "tri", null, modelWrites: true);   // two new rows over it
        Assert.Equal("triage", kept[CustomCommandsMenu.FirstMatchRow(kept)].Command!.Name);
        Assert.Equal(0, CustomCommandsMenu.FirstMatchRow(CustomCommandsMenu.Rows(scan, "zzz", null)));
        var shadowed = CustomCommandsMenu.Rows(scan, "clear", null);
        Assert.Equal(CommandsRowKind.Shadow, shadowed[CustomCommandsMenu.FirstMatchRow(shadowed)].Kind);

        Assert.Equal(kept.Count - 1, CustomCommandsMenu.Page(scan, "tri", 0, modelWrites: true).Page.Tabs![0].SubTabs![2].StartRow);   // global's tab
        Assert.Null(CustomCommandsMenu.Page(scan, "", 0).Page.Tabs![0].SubTabs![2].StartRow);   // the pane still opens on + New command…
    }

    [Fact]
    public void Rows_AScopedSubTab_ShowsItsScopeAlone()
    {
        var scan = new CustomCommandScan([Command("review", CustomCommandScope.Profile), Command("triage", CustomCommandScope.Global)], [], []);
        Assert.Equal(["triage"], CustomCommandsMenu.Rows(scan with { Roots = Roots }, "", CustomCommandScope.Global).Where(r => r.Command is not null).Select(r => r.Command!.Name));
        Assert.Equal(CustomCommandScope.Global, CustomCommandsMenu.ScopeOf(2, globalOn: true));
        Assert.Equal(CustomCommandScope.Profile, CustomCommandsMenu.ScopeOf(1, globalOn: true));
        Assert.Null(CustomCommandsMenu.ScopeOf(0, globalOn: true));
        Assert.Equal(CustomCommandScope.Profile, CustomCommandsMenu.ScopeOf(0, globalOn: false));   // profile alone while global is off (2026-12-05)
    }

    [Fact]
    public void Footer_IsPlainText_ControlsCleaned()
    {
        var command = Command("review", CustomCommandScope.Profile, body: "Look at [x]\n\tindented\n\u001b[31mred", warning: "still the template: edit it");
        var footer = CustomCommandsMenu.Footer(new CommandsRow("", CommandsRowKind.Command, Command: command))!;

        Assert.Equal(command.FilePath + "\nLook at [x]\n    indented\n·[31mred", footer.Text);
        Assert.Equal("Note: still the template: edit it", footer.Last);
        Assert.True(footer.KeepLines);
        Assert.Equal(CustomCommandText.NewCommandFooter, CustomCommandsMenu.Footer(new CommandsRow("", CommandsRowKind.New))!.Text);   // 2026-12-08: what its Enter does
        Assert.Null(CustomCommandsMenu.Footer(new CommandsRow("", CommandsRowKind.New))!.Last);
        Assert.Equal("Note: two folders", CustomCommandsMenu.Footer(new CommandsRow("", CommandsRowKind.New), "two folders")!.Last);   // the scan's note kept under it
        Assert.Null(CustomCommandsMenu.Footer(new CommandsRow("", CommandsRowKind.Other)));
    }

    [Fact]
    public void AnEmptyList_SaysHowToMakeOne()
    {
        var rows = CustomCommandsMenu.Rows(CustomCommandScan.Empty, "", null);
        Assert.Equal(2, rows.Count);
        Assert.Equal(Theme.DimMarkup(CustomCommandText.EmptyRow), rows[1].Markup);
    }

    [Fact]
    public void TheHint_FitsItsRow()
    {
        Assert.True(TextCells.Width(MenuFilter.Hint(CustomCommandsMenu.Keys, "x")) <= 119);
        Assert.True(TextCells.Width(CustomCommandsMenu.Keys) <= 119);
    }

    // ── The argument editor's pure parts (2026-12-12, the user's ask) ──────

    [Fact]
    public void TheArgumentRows_LineUp_AndMarkANameTheAppCantUse()
    {
        var rows = CustomCommandsMenu.ArgumentRows([new("subject", true, ArgumentKind.Quoted), new("words", true), new("style", Kind: ArgumentKind.Quoted), new("count", Kind: ArgumentKind.Numeric)]);
        Assert.Equal(4, rows.Count);
        Assert.StartsWith(Spectre.Console.Markup.Escape("1  subject  <\"subject\">  "), rows[0]);
        Assert.Contains("required · quoted", rows[0]);
        Assert.StartsWith(Spectre.Console.Markup.Escape("2  words    <words>      "), rows[1]);
        Assert.Contains("optional · quoted", rows[2]);
        Assert.Contains("[#count]", rows[3]);   // numeric (2026-12-13)
        Assert.Contains("optional · numeric", rows[3]);
        Assert.DoesNotContain("·", Spectre.Console.Markup.Remove(rows[1]));   // open: nothing after required

        var bad = CustomCommandsMenu.ArgumentRows([new("file-name"), new("style")]);
        Assert.Contains("⚠ file-name", bad[0]);
        Assert.Contains(CustomCommandText.NotANameRow, bad[0]);
    }

    [Fact]
    public void TheArgumentBand_SaysTheWord_TheUses_TheQuoting_AndTheOrder()
    {
        IReadOnlyList<CommandArgument> list = [new("a"), new("b", Required: true, Kind: ArgumentKind.Quoted), new("n", Kind: ArgumentKind.Numeric)];
        const string Body = "Use $b and $b, not \\$b or $bb.";

        Assert.Equal("$a gets the 1st word typed · not used in the body yet: add $a where it goes", CustomCommandsMenu.ArgumentBand("/r", list, 0, Body)!.Text);
        Assert.Equal(
            "$b gets the 2nd word typed · used 2× in the body\n" + CustomCommandText.QuotedBand("/r") + "\n" + CustomCommandText.OrderBand,
            CustomCommandsMenu.ArgumentBand("/r", list, 1, Body)!.Text);
        Assert.Equal(CustomCommandText.UnusableBand(1), CustomCommandsMenu.ArgumentBand("/r", [new("file-name"), new("b")], 0, Body)!.Text);
        Assert.Equal("$n gets the 3rd word typed · not used in the body yet: add $n where it goes\n" + CustomCommandText.NumericBand("/r"), CustomCommandsMenu.ArgumentBand("/r", list, 2, Body)!.Text);
        Assert.Null(CustomCommandsMenu.ArgumentBand("/r", list, 3, Body));
        Assert.Equal("1st 2nd 3rd 4th 11th 12th 13th 21st 22nd 101st", string.Join(' ', new[] { 1, 2, 3, 4, 11, 12, 13, 21, 22, 101 }.Select(CustomCommandText.Ordinal)));
    }

    [Fact]
    public void TheArgumentsPage_TheUsage_TheOldHint_AndTheEmptyRow()
    {
        var page = CustomCommandsMenu.ArgumentsPage("/r", [new("subject", Required: true)], "free words", "Body", unsaved: true);
        Assert.Equal("🪄 Commands › /r › Arguments ●", page.Title);
        Assert.Equal("/r <subject>\n" + CustomCommandText.ArgumentsHintMismatch("free words"), page.Caption);
        Assert.Equal(CustomCommandText.ArgumentsKeys, page.Hint);
        Assert.True(page.Moves);
        Assert.True(page.SpaceToggles);

        var empty = CustomCommandsMenu.ArgumentsPage("/r", [], null, "Body", unsaved: false);
        Assert.Equal("🪄 Commands › /r › Arguments", empty.Title);
        Assert.Equal("/r", empty.Caption);
        Assert.Equal(CustomCommandText.ArgumentsEmptyKeys, empty.Hint);
        Assert.Contains(Spectre.Console.Markup.Escape(CustomCommandText.NoArgumentsRow("/r")), empty.Rows[0]);
        Assert.False(empty.Moves);
    }
}
