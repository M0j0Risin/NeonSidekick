using NeonSidekick.Tests.Fakes;
using System.Globalization;
using NeonSidekick.App;
using NeonSidekick.HomeAssistant;
using NeonSidekick.UI;
using NeonSidekick.UI.Markdown;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

public partial class ScreenPaneTests : IDisposable
{
    private readonly TestConsole _console = new TestConsole().Interactive();
    private readonly ManualTimeProvider _time = new();
    private int? _cursorRow;
    private int? _cursorTop;

    public ScreenPaneTests()
    {
        _console.Profile.Width = 40;
        _console.Profile.Height = 10;
    }

    public void Dispose() => _console.Dispose();

    private ScreenPane Pane(bool geometry = true) =>
        new(_console, geometry ? new ScreenGeometry(() => _cursorRow, () => _cursorTop) : null, _time);

    private static string Rule(int width) => new(ScreenPane.RuleGlyph, width);

    private string Output => MenuLayout.Rows(_console.Output);

    /// <summary>How many times the pane was drawn: two rules per draw.</summary>
    private int Draws => Count(Output, Rule(40)) / 2;

    // ── Disabled ────────────────────────────────────────────────────────────

    [Fact]
    public void WithoutGeometry_IsAPassThrough()
    {
        using var pane = Pane(geometry: false);
        Assert.False(pane.Enabled);

        pane.Show();
        pane.Write(new Markup("hello\n"));
        pane.BeginInput();
        pane.ShowInput("ab", 2);
        pane.CommitInput("ab");
        using (pane.BeginBusy("thinking"))
        {
        }

        Assert.Equal("hello\n› ab› ab\n", Output);
        Assert.Equal(0, _time.TimerCount);
    }

    [Fact]
    public void WithoutMenus_IsAPassThrough_EvenWithGeometry()
    {
        using var plain = new TestConsole();
        plain.Profile.Capabilities.Interactive = false;
        using var pane = new ScreenPane(plain, new ScreenGeometry(() => 0), _time);
        Assert.False(pane.Enabled);
    }

    // ── Geometry ────────────────────────────────────────────────────────────

    [Fact]
    public void Show_PadsTheTranscriptDownToTheLastFourRows()
    {
        using var pane = Pane();
        pane.Show();

        // 10 rows, the flow at row 0: six empty rows, then rule / input / rule / hint.
        Assert.Equal(6, pane.Padding);
        Assert.Equal(new string('\n', 6) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    // ── The upper rule's title ──────────────────────────────────────────────

    /// <summary>The session's name at the right edge of the rule above the input row (2026-09-18, the user's picture): a space either side, one glyph at the edge, the title cut ahead of the eight glyphs on the left.</summary>
    [Fact]
    public void RuleWithTitle_IsPinned()
    {
        Assert.Equal(8, ScreenPane.RuleTitleMinRule);
        Assert.Equal(Rule(40), ScreenPane.RuleWithTitle("", 40));
        Assert.Equal(Rule(32) + " notes ─", ScreenPane.RuleWithTitle("notes", 40));
        Assert.Equal(Rule(14) + " settings-layout-reorder ─", ScreenPane.RuleWithTitle("settings-layout-reorder", 40));
        Assert.Equal(Rule(8) + " a-title-longer-than-the-rule… ─", ScreenPane.RuleWithTitle("a-title-longer-than-the-rule-can-hold", 40));   // cut ahead of the eight glyphs
        Assert.Equal(Rule(8) + " 日本 ─", ScreenPane.RuleWithTitle("日本", 15));   // two-cell characters count as cells
        Assert.Equal(Rule(11), ScreenPane.RuleWithTitle("notes", 11));            // eight glyphs, a space, a cell, a space, a glyph = twelve: no room, the bare rule
        Assert.Equal(Rule(8) + " … ─", ScreenPane.RuleWithTitle("notes", 12));   // one cell of room: the ellipsis
        Assert.Equal("", ScreenPane.RuleWithTitle("notes", 0));
        Assert.Equal(40, TextCells.Width(ScreenPane.RuleWithTitle("a-title-longer-than-the-rule-can-hold", 40)));
    }

    /// <summary>
    /// The picture strip's rule (2026-09-28, the user's layout): the close × at the right with a space cell either side; too
    /// narrow, the bare rule. The viewer's button at its left went on 2026-11-25 (one 🎞️, the upper rule's).
    /// </summary>
    [Fact]
    public void StripRule_IsPinned()
    {
        var parts = ScreenPane.StripRule(40);
        Assert.Equal(Rule(36) + " × ─", parts.Text);
        Assert.Equal(40, TextCells.Width(parts.Text));
        Assert.Equal(("×", 37), (parts.Close, parts.CloseColumn));
        Assert.EndsWith(" ", parts.Fill);        // a space either side of the ×
        Assert.StartsWith(" ", parts.Tail);

        Assert.Equal("─ × ─", ScreenPane.StripRule(5).Text);
        var bare = ScreenPane.StripRule(4);
        Assert.Equal((Rule(4), -1), (bare.Text, bare.CloseColumn));
    }

    [Fact]
    public void RuleTitle_IsDrawnOnTheUpperRule_AndFollowsOnTheTick()
    {
        string title = "";
        using var pane = Pane();
        pane.RuleTitle = () => title;
        pane.Show();
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);

        // The name lands (from the pool, in the app): the tick repaints the pane, the upper rule titled, the lower one bare.
        title = "notes";
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(ScreenPane.RuleWithTitle("notes", 40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output[mark..]);

        // The same title again: nothing redrawn.
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal("", Output[mark..]);

        // Gone (a /clear in the app): the bare rule again.
        title = "";
        _time.Advance(ScreenPane.Tick);
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    /// <summary>
    /// The lower rule's title (2026-10-12, the user's ask: the running processes' count, <c>⚡ 3</c>, at the right of the rule
    /// under the draft line): drawn there and nowhere else, repainted on the tick when it moves, bare again when it empties; it
    /// takes a click on its cells and the space either side, not under an overlay.
    /// </summary>
    [Fact]
    public void LowerRuleTitle_IsDrawnOnTheLowerRule_FollowsOnTheTick_AndTakesAClick()
    {
        _cursorTop = 100;   // the upper rule at 99, the lower one at 101
        string title = "";
        using var pane = Pane();
        pane.LowerRuleItems = Items(() => "", () => title);
        pane.Show();
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
        Assert.False(HitsProcesses(pane, 36, 101));   // none drawn

        title = NeonSidekick.Viewer.ProcessWindowText.RuleTitle(3);
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(Rule(33) + " ⚡ 3 ─", ScreenPane.RuleWithTitle(title, 40));   // ⚡ 3 with its space (2026-11-27)
        Assert.Contains(Rule(33) + " ⚡ 3 ─", Output[mark..]);   // the lower rule's row alone, repainted (2026-11-27)
        Assert.DoesNotContain(Rule(40), Output[mark..]);          // the upper rule isn't drawn again
        foreach (int x in new[] { 33, 34, 37, 38 })
        {
            Assert.True(HitsProcesses(pane, x, 101));
        }

        Assert.False(HitsProcesses(pane, 32, 101));
        Assert.False(HitsProcesses(pane, 39, 101));
        Assert.False(HitsProcesses(pane, 36, 99));    // the upper rule's row
        Assert.False(pane.TryHitRuleTitle(36, 99));
        Assert.False(HitsProcesses(pane, 36, 100));

        // The same count again: nothing redrawn.
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal("", Output[mark..]);

        pane.ShowOverlay(new Markup("a"), "Esc closes");
        Assert.False(HitsProcesses(pane, 36, 101));
        pane.CloseOverlay();
        Assert.True(HitsProcesses(pane, 36, 101));

        // The last one ended: the bare rule again (its row alone, 2026-11-27), no click.
        title = NeonSidekick.Viewer.ProcessWindowText.RuleTitle(0);
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.EndsWith(Rule(40), Output);
        Assert.DoesNotContain(ScreenPane.RuleGlyph + " ⚡", Output[mark..]);
        Assert.False(HitsProcesses(pane, 36, 101));
    }

    /// <summary>The update's marker left of the process count (2026-11-04, self-update), each with its own click area, following on the tick.</summary>
    [Fact]
    public void LowerRuleMarker_StandsBesideTheTitle_FollowsOnTheTick_AndHasItsOwnClickArea()
    {
        _cursorTop = 100;
        string marker = "";
        string title = NeonSidekick.Viewer.ProcessWindowText.RuleTitle(3);
        using var pane = Pane();
        pane.LowerRuleItems = Items(() => marker, () => title);
        pane.Show();
        Assert.False(HitsUpdate(pane, 20, 101));
        Assert.True(HitsProcesses(pane, 36, 101));

        marker = "📦 0.5.7 at quit";
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(Rule(13) + " 📦 0.5.7 at quit ── ⚡ 3 ─", Output[mark..]);

        // 📦 0.5.7 at quit at columns 14–29, ⚡ 3 at 34–37, the space either side of each included.
        Assert.False(HitsUpdate(pane, 12, 101));
        foreach (int x in new[] { 13, 14, 29, 30 })
        {
            Assert.True(HitsUpdate(pane, x, 101));
            Assert.False(HitsProcesses(pane, x, 101));
        }

        Assert.False(HitsUpdate(pane, 31, 101));
        Assert.False(HitsProcesses(pane, 32, 101));
        foreach (int x in new[] { 33, 34, 37, 38 })
        {
            Assert.True(HitsProcesses(pane, x, 101));
            Assert.False(HitsUpdate(pane, x, 101));
        }

        // A percentage's change redraws; the same text again doesn't.
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal("", Output[mark..]);
        marker = "📦 0.5.7 42%";
        _time.Advance(ScreenPane.Tick);
        Assert.Contains("📦 0.5.7 42% ── ⚡ 3 ─", Output[mark..]);

        pane.ShowOverlay(new Markup("a"), "Esc closes");
        Assert.False(HitsUpdate(pane, 20, 101));
        pane.CloseOverlay();

        marker = "";
        _time.Advance(ScreenPane.Tick);
        Assert.False(HitsUpdate(pane, 20, 101));
        Assert.True(HitsProcesses(pane, 36, 101));
    }

    [Fact]
    public void LowerRuleMarker_Alone_SitsAtTheRightEdge()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.LowerRuleItems = Items(() => "📦 0.5.7", () => "");
        pane.Show();
        Assert.Contains(Rule(29) + " 📦 0.5.7 ─\n", Output);
        Assert.True(HitsUpdate(pane, 30, 101));
        Assert.True(HitsUpdate(pane, 38, 101));
        Assert.False(HitsProcesses(pane, 30, 101));
    }

    /// <summary>A narrow window drops the marker first, whole, so <c>▶ n</c> stays readable and clickable.</summary>
    [Fact]
    public void LowerRuleMarker_NarrowWindow_DropsTheMarkerFirst_Whole()
    {
        const string marker = "📦 0.5.7 at quit";
        const string title = "▶ 3";
        Assert.Equal((2, 14), Fit(marker, title, 40));
        Assert.Equal((2, 8), Fit(marker, title, 34));
        Assert.Equal(1, Fit(marker, title, 33).Kept);   // the title alone
        Assert.Equal((1, 8), Fit(marker, "", 27));
        Assert.Equal(0, Fit(marker, "", 26).Kept);
        Assert.Equal(1, Fit("", title, 200).Kept);

        _cursorTop = 100;
        _console.Profile.Width = 30;
        using var pane = Pane();
        pane.LowerRuleItems = Items(() => marker, () => title);
        pane.Show();
        Assert.DoesNotContain(NeonSidekick.Updates.UpdateText.MarkerGlyph, Output);
        Assert.Contains(Rule(24) + " ▶ 3 ─\n", Output);
        Assert.True(HitsProcesses(pane, 26, 101));
        Assert.False(HitsUpdate(pane, 10, 101));
    }

    // The update's marker and the processes' count as the lower rule's items (2026-11-23, the jobs group; a provider each until then).
    private static bool HitsProcesses(ScreenPane pane, int x, int y) => pane.LowerRuleItemAt(x, y) == LowerRuleKind.Processes;

    private static bool HitsUpdate(ScreenPane pane, int x, int y) => pane.LowerRuleItemAt(x, y) == LowerRuleKind.Update;

    private static Func<IReadOnlyList<LowerRuleItem>> Items(Func<string> marker, Func<string> title) =>
        () => [new(LowerRuleKind.Update, marker()), new(LowerRuleKind.Processes, title())];

    private static (int Kept, int Left) Fit(string marker, string title, int width)
    {
        var (kept, left) = ScreenPane.LowerRuleFit([new(LowerRuleKind.Update, marker), new(LowerRuleKind.Processes, title)], width);
        return (kept.Count, left);
    }

    /// <summary>
    /// The jobs group (2026-11-23, the user's ask): every item kept with room, then a narrow window drops the update's marker, the download
    /// and the loop in that order, each whole; <c>⚡ n</c> is never dropped, only cut alone as <see cref="ScreenPane.RuleWithTitle"/> cuts it.
    /// The pictures left the group on 2026-11-27 (pinned left: <see cref="LowerRuleFit_ThePicturesTimer_StaysLongest_BesideTheCameraItGoes_AloneItIsCut"/>).
    /// </summary>
    [Fact]
    public void LowerRuleFit_DropsTheUpdateThenTheDownloadThenTheLoop_NeverTheProcesses()
    {
        LowerRuleItem update = new(LowerRuleKind.Update, "📦 0.5.9 at quit");
        LowerRuleItem loop = new(LowerRuleKind.Loop, "🔁 step 2/5 · pass 3");
        LowerRuleItem download = new(LowerRuleKind.Download, "⠋ 📥 42%");
        LowerRuleItem processes = new(LowerRuleKind.Processes, "▶ 1");
        LowerRuleItem[] all = [update, loop, download, processes];
        static int Room(params LowerRuleItem[] kept) =>
            kept.Sum(i => TextCells.Width(i.Text)) + ((kept.Length - 1) * (ScreenPane.LowerRuleGap + 2)) + 3 + ScreenPane.RuleTitleMinRule;

        Assert.Equal(all, ScreenPane.LowerRuleFit(all, Room(all)).Kept);
        Assert.Equal(ScreenPane.RuleTitleMinRule, ScreenPane.LowerRuleFit(all, Room(all)).Left);
        Assert.Equal(new[] { loop, download, processes }, ScreenPane.LowerRuleFit(all, Room(all) - 1).Kept);
        Assert.Equal(new[] { loop, processes }, ScreenPane.LowerRuleFit(all, Room(loop, download, processes) - 1).Kept);
        Assert.Equal(new[] { processes }, ScreenPane.LowerRuleFit(all, Room(loop, processes) - 1).Kept);
        Assert.Equal(new[] { processes }, ScreenPane.LowerRuleFit(all, Room(processes)).Kept);
        Assert.Equal(ScreenPane.RuleWithTitle("▶ 1", 12), new string('─', ScreenPane.LowerRuleFit(all, 12).Left) + " " + ScreenPane.LowerRuleFit(all, 12).Kept.Single().Text + " ─");
        Assert.Empty(ScreenPane.LowerRuleFit(all, 11).Kept);
        Assert.Empty(ScreenPane.LowerRuleFit([new(LowerRuleKind.Loop, ""), new(LowerRuleKind.Processes, "")], 80).Kept);
        // With no processes running, the loop is the last to go, whole.
        Assert.Empty(ScreenPane.LowerRuleFit([update, loop], Room(loop) - 1).Kept);

        // The seed (2026-12-30) goes before anything else: it stands all the time and only reminds.
        LowerRuleItem seed = new(LowerRuleKind.Seed, "🌱 313");
        LowerRuleItem[] seeded = [update, loop, download, seed, processes];
        Assert.Equal(seeded, ScreenPane.LowerRuleFit(seeded, Room(seeded)).Kept);
        Assert.Equal(all, ScreenPane.LowerRuleFit(seeded, Room(seeded) - 1).Kept);

        // The embedded model's last minute (2026-12-30) goes after the update's marker and before the pin beside it.
        LowerRuleItem asleep = new(LowerRuleKind.IdleUnload, "💤 00:57");
        LowerRuleItem pin = new(LowerRuleKind.Pinned, "📌 pets 12");
        LowerRuleItem brain = new(LowerRuleKind.Learning, "🧠");
        LowerRuleItem[] resting = [update, brain, asleep, pin, processes];
        Assert.Equal([brain, asleep, pin, processes], ScreenPane.LowerRuleFit(resting, Room(resting) - 1).Kept);
        Assert.Equal([brain, pin, processes], ScreenPane.LowerRuleFit(resting, Room(brain, asleep, pin, processes) - 1).Kept);
        Assert.Equal([brain, processes], ScreenPane.LowerRuleFit(resting, Room(brain, pin, processes) - 1).Kept);
    }

    /// <summary>
    /// The status bar's jobs on the lower rule (2026-11-25, the user's ask; the pictures pinned left since 2026-11-27): in the rule's order they drop the update, the brain, the speech
    /// and voice setups, the MCP wave, the download, the loop and the extras, each whole; ⚡ n goes only once 📷 alone stays with it and the two don't
    /// fit, 📷 never — either left alone is cut to fit.
    /// </summary>
    [Fact]
    public void LowerRuleFit_DropsTheStatusBarsJobsInOrder_TheProcessesBesideTheCamera_TheCameraNever()
    {
        LowerRuleItem update = new(LowerRuleKind.Update, "📦 0.5.9 at quit");
        LowerRuleItem loop = new(LowerRuleKind.Loop, "🔁 step 2/5 · pass 3");
        LowerRuleItem download = new(LowerRuleKind.Download, "⠋ 📥 42%");
        LowerRuleItem mcp = new(LowerRuleKind.Mcp, "🔌 1/3");
        LowerRuleItem voice = new(LowerRuleKind.Voice, "🎙️ 42%");
        LowerRuleItem speech = new(LowerRuleKind.Speech, "🔈");
        LowerRuleItem brain = new(LowerRuleKind.Learning, "🧠");
        LowerRuleItem extras = new(LowerRuleKind.Extras, "🧟");
        LowerRuleItem camera = new(LowerRuleKind.Camera, "📷");
        LowerRuleItem processes = new(LowerRuleKind.Processes, "⚡ 1");
        LowerRuleItem[] all = [update, loop, download, mcp, voice, speech, brain, extras, camera, processes];
        static int Room(params LowerRuleItem[] kept) =>
            kept.Sum(i => TextCells.Width(i.Text)) + ((kept.Length - 1) * (ScreenPane.LowerRuleGap + 2)) + 3 + ScreenPane.RuleTitleMinRule;

        Assert.Equal(all, ScreenPane.LowerRuleFit(all, Room(all)).Kept);
        var order = new[] { update, brain, speech, voice, mcp, download, loop, extras };
        var kept = all.ToList();
        foreach (var next in order)
        {
            int width = Room([.. kept]) - 1;
            kept.Remove(next);
            Assert.Equal(kept, ScreenPane.LowerRuleFit(all, width).Kept);
        }

        Assert.Equal(new[] { camera, processes }, kept);
        Assert.Equal(new[] { camera }, ScreenPane.LowerRuleFit(all, Room(camera, processes) - 1).Kept);   // ⚡ n goes, 📷 stays
        Assert.Equal(ScreenPane.RuleWithTitle("📷", 12), new string('─', ScreenPane.LowerRuleFit([camera, processes], 12).Left) + " " + ScreenPane.LowerRuleFit([camera, processes], 12).Kept.Single().Text + " ─");
        Assert.Equal(new[] { processes }, ScreenPane.LowerRuleFit([brain, processes], Room(brain, processes) - 1).Kept);   // ⚡ n stays while anything else can go
        Assert.Equal(LowerRuleKind.Processes, Assert.Single(ScreenPane.LowerRuleFit([processes], 11 + TextCells.Width(processes.Text)).Kept).Kind);   // ⚡ n alone is cut, never dropped
        Assert.Null(ScreenPane.LowerRuleDropRank(LowerRuleKind.Camera));
    }

    /// <summary>
    /// Under a drawn pane an off-pane click names the lower rule's item (2026-12-18, the user's ask), never the rule beside it; its pairing key is its
    /// kind's, so a percent that moves the item between two clicks doesn't part them. The guarded test still refuses there.
    /// </summary>
    [Fact]
    public void LowerRuleItems_UnderAPane_AreNamedByAnOffPaneClick_PairedWhileTheyMove()
    {
        _cursorTop = 100;
        string download = "📥 9%";
        using var pane = Pane();
        pane.LowerRuleItems = () => [new(LowerRuleKind.Download, download), new(LowerRuleKind.Processes, "⚡ 1")];
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "keys", close: true);   // rows 100–101, the lower rule 102

        int At(LowerRuleKind kind) => Enumerable.Range(0, 40).First(x => pane.OffPaneHitAt(x, 102)?.LowerRule == kind);
        int first = At(LowerRuleKind.Download);
        var hit = pane.OffPaneHitAt(first, 102);
        Assert.Equal(new ScreenPane.OffPaneHit(null, null, LowerRuleKind.Download), hit);
        Assert.Null(pane.OffPaneHitAt(1, 102));            // the line itself
        Assert.Null(pane.LowerRuleItemAt(first, 102));

        download = "📥 100%";
        _time.Advance(ScreenPane.Tick);
        int moved = At(LowerRuleKind.Download);
        Assert.True(moved < first);
        Assert.Equal(ScreenPane.OutsideKeyOf(hit), ScreenPane.OutsideKeyOf(pane.OffPaneHitAt(moved, 102)));
        Assert.NotEqual(ScreenPane.OutsideKeyOf(hit), ScreenPane.OutsideKeyOf(pane.OffPaneHitAt(At(LowerRuleKind.Processes), 102)));
        Assert.NotEqual(ScreenPane.OutsideKeyOf(hit), ScreenPane.OutsideKeyOf(null));   // the transcript's
    }

    /// <summary>Each item takes a click on its cells and the space either side (2026-11-23), never on the rule glyphs between two; the pair keys stay apart.</summary>
    [Fact]
    public void LowerRuleItems_EachHasItsOwnClickArea_NoneOnTheGlyphsBetween()
    {
        _cursorTop = 100;
        string loop = "⟳ 3/10";
        using var pane = Pane();
        pane.LowerRuleItems = () => [new(LowerRuleKind.Loop, loop), new(LowerRuleKind.Processes, "▶ 1")];
        pane.Show();
        Assert.Equal(1, TextCells.Width(LoopText.Glyph));
        Assert.Contains(Rule(24) + " ⟳ 3/10 ── ▶ 1 ─\n", Output);
        foreach (int x in new[] { 24, 25, 30, 31 })
        {
            Assert.Equal(LowerRuleKind.Loop, pane.LowerRuleItemAt(x, 101));
        }

        Assert.Null(pane.LowerRuleItemAt(32, 101));
        Assert.Null(pane.LowerRuleItemAt(33, 101));
        Assert.Null(pane.LowerRuleItemAt(23, 101));
        foreach (int x in new[] { 34, 35, 37, 38 })
        {
            Assert.Equal(LowerRuleKind.Processes, pane.LowerRuleItemAt(x, 101));
        }

        // The ending tail redraws on the tick.
        int mark = Output.Length;
        loop = "⟳ 3/10" + LoopText.EndingTail;
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(" ⟳ 3/10 · ending ── ▶ 1 ─", Output[mark..]);
        Assert.Equal(
            new[] { -600_001, -600_002, -600_003, -600_004, -600_005, -600_006, -600_007, -600_008, -600_009, -600_010, -600_011, -600_012, -600_013, -600_014, -600_017, -600_018 },
            new[] { LowerRuleKind.Processes, LowerRuleKind.Update, LowerRuleKind.Loop, LowerRuleKind.Download, LowerRuleKind.Pictures, LowerRuleKind.Mcp, LowerRuleKind.Voice, LowerRuleKind.Speech, LowerRuleKind.Learning, LowerRuleKind.Extras, LowerRuleKind.Camera, LowerRuleKind.Queued, LowerRuleKind.Pinned, LowerRuleKind.Timers, LowerRuleKind.Seed, LowerRuleKind.IdleUnload }.Select(InputLine.LowerRulePairKey));
    }

    /// <summary>
    /// Every double-click pair key of the hint pairing's space is its own (2026-11-24, the last-7 review's #18): the fixed keys, the toolbar's
    /// and the strip's columns over a 500-cell window, the hint row's zones on and off the pane, every lower rule item and the first pictures.
    /// </summary>
    [Fact]
    public void PairKeys_AreEachTheirOwn()
    {
        var keys = new List<(string Part, int Key)>
        {
            ("outside", InputLine.OutsidePairKey),
            ("rule title", InputLine.RuleTitlePairKey),
            ("toolbar model", ScreenPane.ToolbarModelKey),
            ("toolbar mark", ScreenPane.ToolbarMarkKey),
            ("hint path", ScreenPane.HintPathKey),
            ("hint timers", ScreenPane.HintTimersKey),   // retired on 2026-11-29 (the timers went to the lower rule), still taken
            ("toolbar path", InputLine.ToolbarPairKey(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Path, "", 0))),
            ("toolbar row", InputLine.ToolbarPairKey(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Row, "", 0))),
            ("performance bar", InputLine.ToolbarPairKey(ScreenPane.PerfBarHit)),   // 2026-12-18, each bar its own
            ("home bar", InputLine.ToolbarPairKey(ScreenPane.HomeBarHit)),
            ("toolbar kv", InputLine.ToolbarPairKey(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Kv, "", 0))),   // 2026-12-05, review #25
            ("toolbar unloaded", InputLine.ToolbarPairKey(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Unloaded, "", 0))),   // 2026-12-31
        };
        for (int column = 0; column <= 500; column++)
        {
            keys.Add(("toolbar glyph " + column, -5 - column));
            keys.Add(("strip glyph " + column, InputLine.HintPairKey(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "", column))));
            keys.Add(("off-pane strip glyph " + column, ScreenPane.OutsideKeyOf(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "", column), null))));
        }

        foreach (var zone in Enum.GetValues<ScreenPane.HintZone>().Where(z => z is not (ScreenPane.HintZone.Strip or ScreenPane.HintZone.Path)))
        {
            keys.Add(("hint " + zone, InputLine.HintPairKey(new ScreenPane.HintHit(zone, "", 0))));
            keys.Add(("off-pane hint " + zone, ScreenPane.OutsideKeyOf(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(zone, "", 0), null))));
        }

        keys.AddRange(Enum.GetValues<LowerRuleKind>().Select(kind => ("lower rule " + kind, InputLine.LowerRulePairKey(kind))));
        keys.AddRange(Enumerable.Range(0, 100).Select(id => ("picture " + id, InputLine.PicturePairKey(id))));
        keys.Add(("draft gutter", InputLine.DraftGutterPairKey));

        Assert.Empty(keys.GroupBy(k => k.Key).Where(g => g.Count() > 1).Select(g => string.Join(" = ", g.Select(k => k.Part))));
        Assert.Equal(ScreenPane.HintPathKey, InputLine.HintPairKey(new ScreenPane.HintHit(ScreenPane.HintZone.Path, "", 0)));
    }

    /// <summary>The lower rule's title in ⤡'s colour, the rule around it in the rule's own (later on 2026-10-12, the user's ask).</summary>
    [Fact]
    public void LowerRuleTitle_IsDrawnInTheFoldButtonsColour()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.LowerRuleItems = Items(() => "", () => NeonSidekick.Viewer.ProcessWindowText.RuleTitle(3));
        pane.Show();

        Color secondary = Theme.AccentSecondary.Foreground;
        Assert.Equal(Theme.Secondary, secondary);
        Assert.Matches(@"38;2;" + secondary.R + ";" + secondary.G + ";" + secondary.B + "m⚡ 3\e", Output);
        Assert.DoesNotMatch(@"38;2;" + secondary.R + ";" + secondary.G + ";" + secondary.B + "m─", Output);
    }

    /// <summary>
    /// <c>/mark</c> (2026-10-18): the rules' glyphs in the mark's color, the session's name on a slab of it in the page's ground (2026-12-07,
    /// the user's ask) and the lower rule's title in its own style, null the theme's rule again, and a change picked up on the tick. Unmarked,
    /// the glyphs shade along the quiet gradient (2026-11-01, Gradient rules): the first in its first color, not deep.
    /// </summary>
    [Fact]
    public void RuleMark_ColorsTheRuleGlyphs_SlabsTheName_KeepsTheLowerTitle_AndRedrawsOnTheTick()
    {
        using var scope = new ThemeScope();
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.RuleTitle = () => "my-session";
        pane.LowerRuleItems = Items(() => "", () => NeonSidekick.Viewer.ProcessWindowText.RuleTitle(3));
        pane.Show();
        Color rule = Theme.PaneRule.Foreground;
        Color first = Theme.QuietGradient![0];
        Color green = RuleMarks.ColorOf("green");
        Assert.Contains(Fg(first) + "─", Output);
        Assert.DoesNotContain(Fg(rule) + "─", Output);
        Assert.Contains(Fg(rule) + " my-session ", Output);   // the name keeps the theme's rule style
        Assert.DoesNotContain(Fg(green), Output);

        int mark = Output.Length;
        pane.RuleMark = "green";
        _time.Advance(ScreenPane.Tick);
        string marked = Output[mark..];
        Assert.Contains(Fg(green) + "─", marked);
        Assert.Contains(FgBg(Theme.PageGround, green) + " my-session ", marked);   // the name on a green slab in the page's ground
        Assert.DoesNotContain(Fg(rule) + " my-session ", marked);
        Color secondary = Theme.AccentSecondary.Foreground;
        Assert.Contains(Fg(secondary) + "⚡ 3", marked);       // the lower rule's title keeps its own
        Assert.Equal("green", pane.RuleMark);

        // Unchanged: nothing redrawn.
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal("", Output[mark..]);

        // Taken off: the theme's gradient again.
        pane.RuleMark = null;
        _time.Advance(ScreenPane.Tick);
        string plain = Output[mark..];
        Assert.Contains(Fg(first) + "─", plain);
        Assert.DoesNotContain(Fg(green), plain);
        Assert.Contains(Fg(rule) + " my-session ", plain);   // the name back in the theme's rule style, no slab
        Assert.DoesNotContain(Bg(green), plain);

        // Gradient rules flipped off: redrawn on the tick, flat in deep.
        mark = Output.Length;
        Theme.UseRuleGradient(false);
        _time.Advance(ScreenPane.Tick);
        string flat = Output[mark..];
        Assert.Contains(Fg(rule) + "─", flat);
        Assert.DoesNotContain(Fg(first) + "─", flat);
    }

    /// <summary>Gradient rules off (2026-11-01): every rule around the input line, the strip's too, is flat in deep, one color.</summary>
    [Fact]
    public void RuleGradient_Off_IsFlat()
    {
        using var scope = new ThemeScope();
        Theme.UseRuleGradient(false);
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.RuleTitle = () => "my-session";
        pane.Show();
        Color rule = Theme.PaneRule.Foreground;
        Assert.Contains(Fg(rule) + "─", Output);
        Assert.All(Theme.QuietGradient!.Where(c => !c.Equals(rule)), c => Assert.DoesNotContain(Fg(c) + "─", Output));
    }

    /// <summary>A truecolor foreground's parameters and their end, however Spectre opens the sequence.</summary>
    private static string Fg(Color color) => $"38;2;{color.R};{color.G};{color.B}m";

    /// <summary>A truecolor background's parameters and their end.</summary>
    private static string Bg(Color color) => $"48;2;{color.R};{color.G};{color.B}m";

    /// <summary>A truecolor foreground and background in one sequence, as Spectre writes them: the foreground first.</summary>
    private static string FgBg(Color fore, Color back) => $"38;2;{fore.R};{fore.G};{fore.B};48;2;{back.R};{back.G};{back.B}m";

    /// <summary>
    /// The upper rule's ⤡ (2026-09-29, the user's glyph, in place of the ↘️↖️ pair): after the rule's first glyph with a
    /// space either side, then the titled rule over the rest; without folds, or too narrow to keep the title's least rule
    /// after it, the rule as before.
    /// </summary>
    [Fact]
    public void UpperRule_IsPinned()
    {
        Assert.Equal("⤡", ScreenPane.FoldGlyph);
        Assert.Equal(1, TextCells.Width(ScreenPane.FoldGlyph));
        var parts = ScreenPane.UpperRule("", folds: true, 40);
        Assert.Equal("─ ⤡ " + Rule(36), parts.Text);
        Assert.Equal(40, TextCells.Width(parts.Text));
        Assert.Equal(("─ ", "⤡ "), (parts.Lead, parts.Button));
        Assert.Equal(2, parts.FoldColumn);

        Assert.Equal("─ ⤡ " + ScreenPane.RuleWithTitle("notes", 36), ScreenPane.UpperRule("notes", folds: true, 40).Text);

        var plain = ScreenPane.UpperRule("notes", folds: false, 40);
        Assert.Equal((ScreenPane.RuleWithTitle("notes", 40), -1), (plain.Text, plain.FoldColumn));

        Assert.Equal("─ ⤡ " + Rule(ScreenPane.RuleTitleMinRule), ScreenPane.UpperRule("", folds: true, 4 + ScreenPane.RuleTitleMinRule).Text);
        var narrow = ScreenPane.UpperRule("", folds: true, 3 + ScreenPane.RuleTitleMinRule);   // the button goes
        Assert.Equal((Rule(3 + ScreenPane.RuleTitleMinRule), -1), (narrow.Text, narrow.FoldColumn));
    }

    /// <summary>
    /// The picture strip's 🎞️ on the upper rule (2026-10-03, the user's ask): right of ⤡ with a space after it, or in
    /// ⤡'s place without folds; the title keeps to the right edge; a narrow rule drops the 🎞️ first, then ⤡; an empty label is none.
    /// </summary>
    [Fact]
    public void UpperRule_CarriesTheStripsToggle_RightOfTheFold()
    {
        string film = NeonSidekick.Viewer.ViewerText.StripButton;
        Assert.Equal(2, TextCells.Width(film));

        var both = ScreenPane.UpperRule("", folds: true, 40, film);
        Assert.Equal("─ ⤡ " + film + " " + Rule(33), both.Text);
        Assert.Equal(40, TextCells.Width(both.Text));
        Assert.Equal(("⤡ ", film + " ", 2, 4), (both.Button, both.Strip, both.FoldColumn, both.StripColumn));

        var alone = ScreenPane.UpperRule("", folds: false, 40, film);
        Assert.Equal("─ " + film + " " + Rule(35), alone.Text);
        Assert.Equal(("", -1, 2), (alone.Button, alone.FoldColumn, alone.StripColumn));

        var titled = ScreenPane.UpperRule("notes", folds: true, 40, film);
        Assert.Equal("─ ⤡ " + film + " " + ScreenPane.RuleWithTitle("notes", 33), titled.Text);
        Assert.Equal((33, 5), (titled.TitleColumn, titled.TitleCells));

        Assert.Equal(4, ScreenPane.UpperRule("", folds: true, 7 + ScreenPane.RuleTitleMinRule, film).StripColumn);
        var tight = ScreenPane.UpperRule("", folds: true, 6 + ScreenPane.RuleTitleMinRule, film);   // the 🎞️ goes, ⤡ stays
        Assert.Equal(("─ ⤡ " + Rule(2 + ScreenPane.RuleTitleMinRule), 2, -1), (tight.Text, tight.FoldColumn, tight.StripColumn));
        var bare = ScreenPane.UpperRule("", folds: false, 4 + ScreenPane.RuleTitleMinRule, film);   // no room for the 🎞️ alone
        Assert.Equal((Rule(4 + ScreenPane.RuleTitleMinRule), -1), (bare.Text, bare.StripColumn));

        Assert.Equal(ScreenPane.UpperRule("notes", folds: false, 40), ScreenPane.UpperRule("notes", folds: false, 40, ""));
    }

    /// <summary>
    /// Where the upper rule's title lands (2026-09-28, for the double-click that renames the session): the column after
    /// <see cref="ScreenPane.RuleWithTitle"/>'s space, the same with the fold buttons or without (the title keeps to the
    /// right edge), the cut title's cells; none for an empty title or a width with no room for one.
    /// </summary>
    [Fact]
    public void UpperRule_PlacesTheTitle()
    {
        var plain = ScreenPane.UpperRule("notes", folds: false, 40);
        Assert.Equal((33, 5), (plain.TitleColumn, plain.TitleCells));
        Assert.Equal("notes", plain.Text.Substring(plain.TitleColumn, plain.TitleCells));

        var folded = ScreenPane.UpperRule("notes", folds: true, 40);
        Assert.Equal((33, 5), (folded.TitleColumn, folded.TitleCells));

        var cut = ScreenPane.UpperRule("a-title-longer-than-the-rule-can-hold", folds: false, 40);
        Assert.Equal((ScreenPane.RuleTitleMinRule + 1, 29), (cut.TitleColumn, cut.TitleCells));

        var wide = ScreenPane.UpperRule("日本", folds: false, 15);   // two-cell characters count as cells
        Assert.Equal((ScreenPane.RuleTitleMinRule + 1, 4), (wide.TitleColumn, wide.TitleCells));

        Assert.Equal((-1, 0), (ScreenPane.UpperRule("", folds: false, 40).TitleColumn, ScreenPane.UpperRule("", folds: false, 40).TitleCells));
        Assert.Equal(-1, ScreenPane.UpperRule("", folds: true, 40).TitleColumn);
        Assert.Equal(-1, ScreenPane.UpperRule("notes", folds: false, 11).TitleColumn);   // the bare rule: no room
    }

    /// <summary>
    /// The Status icons' 🕶️ takes a click (2026-12-03, off the upper rule, where it did since 2026-12-01): a strip glyph with its U+FE0F, so the hit
    /// names <see cref="PrivateText.Glyph"/> on its two cells and the next glyph after the separator; it pairs by column, as every strip glyph.
    /// </summary>
    [Fact]
    public void ThePrivateMark_AmongTheStatusIcons_TakesAClick_OnItsCells()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Strip = () => ChatScreen.PrivateStrip(true, "🔊");
        pane.Trailer = () => "";
        pane.HintLayout = () => [ScreenPane.HintSlot.Strip];
        pane.Show();
        pane.ShowInput("", 0);

        foreach (int x in new[] { 0, 1 })
        {
            Assert.True(pane.TryHitHint(x, 102, out var hit));
            Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, PrivateText.Glyph, 0), hit);
        }

        Assert.True(pane.TryHitHint(3, 102, out var next));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 3), next);
        Assert.Equal(8, InputLine.HintPairKey(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, PrivateText.Glyph, 0)));
    }

    /// <summary>
    /// The session's name on the upper rule takes a click (2026-09-28): on its cells and the space either side, nothing
    /// past them or on another row; nothing with no title drawn, and nothing under an overlay.
    /// </summary>
    [Fact]
    public void RuleTitle_TakesAClick_OnItsCellsAndTheSpaceEitherSide()
    {
        _cursorTop = 100;   // the upper rule at 99
        string title = "";
        using var pane = Pane();
        pane.RuleTitle = () => title;
        pane.Show();
        Assert.False(pane.TryHitRuleTitle(35, 99));   // no title yet

        title = "notes";   // columns 33..37 at 40 wide
        _time.Advance(ScreenPane.Tick);
        foreach (int x in new[] { 32, 33, 37, 38 })
        {
            Assert.True(pane.TryHitRuleTitle(x, 99));
        }

        Assert.False(pane.TryHitRuleTitle(31, 99));
        Assert.False(pane.TryHitRuleTitle(39, 99));
        Assert.False(pane.TryHitRuleTitle(35, 98));
        Assert.False(pane.TryHitRuleTitle(35, 100));

        pane.ShowOverlay(new Markup("a"), "Esc closes");
        Assert.False(pane.TryHitRuleTitle(35, 99));
        pane.CloseOverlay();
        Assert.True(pane.TryHitRuleTitle(35, 99));

        title = "";   // gone (a /clear in the app)
        _time.Advance(ScreenPane.Tick);
        Assert.False(pane.TryHitRuleTitle(35, 99));
    }

    /// <summary>
    /// The upper rule's ⤡ (2026-09-28 as ↘️↖️, one button since 2026-09-29): drawn once a run folds, not before; it takes a
    /// click on itself and the space either side; under an overlay it goes, and it comes back when it closes.
    /// </summary>
    [Fact]
    public void FoldButton_ShowsOnceARunFolds_AndTakesAClickOnItselfAndItsSpaces()
    {
        _cursorTop = 100;   // the upper rule at 99
        using var pane = Pane();
        pane.Show();
        Assert.False(pane.TryHitFoldButton(1, 99));   // nothing folds yet
        pane.BeginToolGroup(1);
        pane.SetToolGroupSummary(new Markup("S"), new Markup("E"));
        pane.WriteToolLine(new Markup("m1\n"));
        Assert.False(pane.TryHitFoldButton(1, 99));   // one line: under the keep, drawn as it is

        int mark = Output.Length;
        pane.WriteToolLine(new Markup("m2\n"));   // past the keep: the run folds, and the rule shows it (the redraw, or the tick)
        pane.EndToolGroup();
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(ScreenPane.UpperRule("", folds: true, 40).Text + "\n" + InputLine.PromptGlyph, Output[mark..]);

        foreach (int x in new[] { 1, 2, 3 })   // the space, ⤡, the space
        {
            Assert.True(pane.TryHitFoldButton(x, 99));
        }

        Assert.False(pane.TryHitFoldButton(0, 99));
        Assert.False(pane.TryHitFoldButton(4, 99));
        Assert.False(pane.TryHitFoldButton(2, 98));

        // Unchanged: the tick leaves the rule alone.
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal("", Output[mark..]);

        pane.ShowOverlay(new Markup("a"), "Esc closes");
        Assert.False(pane.TryHitFoldButton(2, 99));
        pane.CloseOverlay();
        Assert.True(pane.TryHitFoldButton(2, 99));
    }

    [Fact]
    public void ALine_MovesTheFlowDown_AndShrinksThePadding()
    {
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("hello" + Environment.NewLine));

        Assert.Equal(1, pane.FlowRow);
        Assert.Equal(0, pane.FlowColumn);
        Assert.Equal(5, pane.Padding);
        Assert.EndsWith("hello\n" + new string('\n', 5) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void AMidRowWrite_KeepsItsRow_AndThePaneStartsUnderIt()
    {
        using var pane = Pane();
        pane.Show();
        pane.Write(new RawText("abc"));

        Assert.Equal(0, pane.FlowRow);
        Assert.Equal(3, pane.FlowColumn);
        // The flow row is occupied: the pane starts on the next row, so one padding row less.
        Assert.Equal(5, pane.Padding);
        Assert.EndsWith("abc\n" + new string('\n', 5) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void ARowFilledExactly_WaitsForTheNextCharacterToWrap()
    {
        using var pane = Pane();
        pane.Show();
        pane.Write(new RawText(new string('x', 40)));

        // The terminal's cursor sits on the last cell with the wrap pending: still row 0.
        Assert.Equal(0, pane.FlowRow);
        Assert.Equal(40, pane.FlowColumn);

        pane.Write(new RawText("y"));
        Assert.Equal(1, pane.FlowRow);
        Assert.Equal(1, pane.FlowColumn);
        Assert.Equal(4, pane.Padding);
    }

    [Fact]
    public void ALongToken_WrapsByCells_WideCharactersWhole()
    {
        _console.Profile.Width = 5;
        using var pane = Pane();
        pane.Show();

        // 4 cells, then a 2-cell character that does not fit on the row: it starts the next one.
        pane.Write(new RawText("abcd日"));
        Assert.Equal(1, pane.FlowRow);
        Assert.Equal(2, pane.FlowColumn);
    }

    [Fact]
    public void WhenTheTranscriptReachesThePane_ThePaddingIsZero_AndTheFlowRowStops()
    {
        using var pane = Pane();
        pane.Show();
        for (int i = 0; i < 20; i++)
        {
            pane.Write(new Markup($"line {i}" + Environment.NewLine));
        }

        // Rows 0–5 belong to the flow, the pane holds 6–9; every further line scrolls the screen.
        Assert.Equal(0, pane.Padding);
        Assert.Equal(6, pane.FlowRow);
        Assert.EndsWith("line 19\n" + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void TheConsolesCursorRow_CorrectsTheCount()
    {
        using var pane = Pane();
        pane.Show();
        _cursorRow = 4;   // the terminal wrapped something the count did not see
        pane.Write(new Markup("x" + Environment.NewLine));

        Assert.Equal(4, pane.FlowRow);
        Assert.Equal(2, pane.Padding);
    }

    [Fact]
    public void Clear_StartsTheFlowAtTheTop()
    {
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a" + Environment.NewLine + "b" + Environment.NewLine));
        Assert.Equal(2, pane.FlowRow);

        using (pane.Batch())
        {
            pane.Clear(home: true);
            pane.Write(new Markup("banner" + Environment.NewLine));
        }

        Assert.Equal(1, pane.FlowRow);
        Assert.Equal(5, pane.Padding);
        Assert.EndsWith("banner\n" + new string('\n', 5) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void Batch_DrawsThePaneOnce()
    {
        using var pane = Pane();
        pane.Show();
        int before = Draws;
        using (pane.Batch())
        {
            pane.Write(new Markup("a" + Environment.NewLine));
            pane.Write(new Markup("b" + Environment.NewLine));
            Assert.Equal(before, Draws);
        }

        Assert.Equal(before + 1, Draws);
        Assert.Equal(2, pane.FlowRow);
    }

    // ── Sequences ───────────────────────────────────────────────────────────

    [Fact]
    public void AFlowWrite_LiftsThePane_WritesAtTheFlowCursor_AndDrawsItAgain()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Show();

        // Row 0, two padding rows, the pane on rows 2–5; the cursor back up over the lower rule onto the input row, after the glyph.
        string shown = Output;
        Assert.Contains("\e[?25l", shown);
        Assert.Contains("\n\n" + Rule(20) + "\n", Strip(shown));
        Assert.EndsWith("\e[K\e[2A\e[20D\e[2C\e[?25h", shown);

        int mark = Output.Length;
        pane.Write(new Markup("hi" + Environment.NewLine));
        string written = Output[mark..];

        // Synchronized: up over the padding and the rule (3 rows), column 0, erase down, the line, the pane again.
        Assert.StartsWith("\e[?2026h\e[?25l\e[3A\e[20D\e[J", written);
        Assert.Contains("hi\n\n" + Rule(20) + "\n", Strip(written));
        Assert.EndsWith("\e[?25h\e[?2026l", written);
    }

    [WindowsFact]
    public void ALiveTick_PaintsOverTheOldFrame_NeverErasingItFirst()
    {
        // 2026-09-26, the user's report: the pane flickered under streaming thinking — each tick
        // erased from the flow's end down, then drew. Now each row clears its own end, and the one
        // erase down comes after the pane's last row.
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 12;
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.SetLive(new ThinkingBlock("t1\nt2\nt3\nt4\nt5\nt6\nt7"));
        _time.Advance(ScreenPane.Tick);

        int mark = Output.Length;
        pane.SetLive(new ThinkingBlock("t1\nt2\nt3\nt4\nt5\nt6\nt7\nt8"));
        _time.Advance(ScreenPane.Tick);
        string written = Output[mark..];

        Assert.StartsWith("\e[?2026h\e[?25l", written);
        Assert.Contains("    t8", Strip(written));
        Assert.DoesNotContain("    t3", Strip(written));
        int erase = written.IndexOf("\e[J", StringComparison.Ordinal);
        Assert.True(erase > written.LastIndexOf(Rule(20), StringComparison.Ordinal), written);
        Assert.Matches(@"t8(\e\[[0-9;]*m)*\e\[K\r\n", written);
        Assert.True(written.IndexOf("\e[J", StringComparison.Ordinal) > written.IndexOf("t8", StringComparison.Ordinal));
        Assert.EndsWith("\e[?25h\e[?2026l", written);

        // A flow write still lifts with the erase.
        mark = Output.Length;
        pane.Write(new Markup("b\n"));
        Assert.Contains("\e[J", Output[mark..][..Output[mark..].IndexOf('b', StringComparison.Ordinal)]);
    }

    /// <summary>The Unix twin of <see cref="ALiveTick_PaintsOverTheOldFrame_NeverErasingItFirst"/> (2026-10-06, the macOS build): a newline is <c>\n</c> there, the terminal returning the carriage itself.</summary>
    [UnixFact]
    public void ALiveTick_PaintsOverTheOldFrame_NeverErasingItFirst_Unix()
    {
        // 2026-09-26, the user's report: the pane flickered under streaming thinking — each tick
        // erased from the flow's end down, then drew. Now each row clears its own end, and the one
        // erase down comes after the pane's last row.
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 12;
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.SetLive(new ThinkingBlock("t1\nt2\nt3\nt4\nt5\nt6\nt7"));
        _time.Advance(ScreenPane.Tick);

        int mark = Output.Length;
        pane.SetLive(new ThinkingBlock("t1\nt2\nt3\nt4\nt5\nt6\nt7\nt8"));
        _time.Advance(ScreenPane.Tick);
        string written = Output[mark..];

        Assert.StartsWith("\e[?2026h\e[?25l", written);
        Assert.Contains("    t8", Strip(written));
        Assert.DoesNotContain("    t3", Strip(written));
        int erase = written.IndexOf("\e[J", StringComparison.Ordinal);
        Assert.True(erase > written.LastIndexOf(Rule(20), StringComparison.Ordinal), written);
        Assert.Matches(@"t8(\e\[[0-9;]*m)*\e\[K\n", written);
        Assert.True(written.IndexOf("\e[J", StringComparison.Ordinal) > written.IndexOf("t8", StringComparison.Ordinal));
        Assert.EndsWith("\e[?25h\e[?2026l", written);

        // A flow write still lifts with the erase.
        mark = Output.Length;
        pane.Write(new Markup("b\n"));
        Assert.Contains("\e[J", Output[mark..][..Output[mark..].IndexOf('b', StringComparison.Ordinal)]);
    }

    [Fact]
    public void AMidRowContinuation_ReturnsToItsColumn()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Show();
        pane.Write(new RawText("abc"));
        int mark = Output.Length;

        pane.Write(new RawText("def"));

        // Padding 1 + the rule + the occupied flow row = 3 up, then 3 right, then erase from there.
        Assert.StartsWith("\e[?2026h\e[?25l\e[3A\e[20D\e[3C\e[J", Output[mark..]);
        Assert.Equal(6, pane.FlowColumn);
    }

    // ── Input row ───────────────────────────────────────────────────────────

    [Fact]
    public void CommitInput_PutsTheLineInTheFlow_AndEmptiesTheRow()
    {
        using var pane = Pane();
        pane.Show();
        pane.BeginInput();
        pane.ShowInput("hello", 5);
        pane.CommitInput("hello");

        Assert.Equal(1, pane.FlowRow);
        Assert.EndsWith(InputLine.PromptGlyph + "hello\n" + new string('\n', 5) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void CommitInput_WithAPreview_WritesItUnderTheLine_InTheSameFlowWrite()
    {
        using var pane = Pane();
        pane.Show();
        pane.BeginInput();
        pane.ShowInput("hello", 5);
        pane.CommitInput("hello", "one\ntwo");

        Assert.Equal(3, pane.FlowRow);
        Assert.EndsWith(InputLine.PromptGlyph + "hello\n  one\n  two\n" + new string('\n', 3) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void CommitInput_WithAPreview_Disabled_WritesItUnderTheLine()
    {
        using var pane = Pane(geometry: false);
        pane.Show();
        pane.BeginInput();
        pane.ShowInput("ab", 2);
        pane.CommitInput("ab", "one\ntwo");

        Assert.Equal("› ab› ab\n  one\n  two\n", Output);
    }

    [Fact]
    public void ClearInput_BlanksTheRow_AndLeavesNothingInTheFlow()
    {
        using var pane = Pane();
        pane.Show();
        pane.BeginInput();
        pane.ShowInput("draft", 5);
        pane.ClearInput();

        Assert.Equal(0, pane.FlowRow);
        Assert.EndsWith("draft" + new string(' ', 5), Output);
    }

    [Fact]
    public void PreviewInput_ShowsTypedAheadText_OnTheRow()
    {
        using var pane = Pane();
        pane.Show();
        pane.PreviewInput("queued");

        Assert.EndsWith("queued", Output);
        pane.Write(new Markup("reply" + Environment.NewLine));
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + "queued\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void ANarrowerWindow_WrapsTheRow()
    {
        using var pane = Pane();
        pane.Show();
        pane.PreviewInput(new string('a', 30));
        Assert.Equal(1, pane.InputRows);
        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);

        // 17 cells per row at width 20: the word breaks by cells.
        Assert.Equal(2, pane.InputRows);
        Assert.EndsWith(Rule(20) + "\n" + InputLine.PromptGlyph + new string('a', 17) + "\n" + InputLine.ContinuationIndent + new string('a', 13) + "\n" + Rule(20) + "\n", Output);
    }

    // ── Wrapped input ───────────────────────────────────────────────────────

    // 49 characters: on 37 cells the last space that fits is after "the".
    private const string Long = "the quick brown fox jumps over the lazy dog again";
    private const string Row0 = "the quick brown fox jumps over the";
    private const string Row1 = "lazy dog again";

    private static string TwoRows(int width) =>
        Rule(width) + "\n" + InputLine.PromptGlyph + Row0 + "\n" + InputLine.ContinuationIndent + Row1 + "\n" + Rule(width) + "\n";

    [Fact]
    public void ALongDraft_WrapsOntoASecondRow_AndThePaneGrows()
    {
        using var pane = Pane();
        pane.Show();
        pane.BeginInput();
        pane.ShowInput(Long, Long.Length);

        Assert.Equal(2, pane.InputRows);
        Assert.Equal(5, pane.Padding);
        Assert.Equal(0, pane.FlowRow);
        Assert.EndsWith(TwoRows(40), Output);
    }

    [Fact]
    public void AShorterDraft_ShrinksThePaneAgain()
    {
        using var pane = Pane();
        pane.Show();
        pane.ShowInput(Long, Long.Length);
        pane.ShowInput("short", 5);

        Assert.Equal(1, pane.InputRows);
        Assert.Equal(6, pane.Padding);
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + "short\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void AKeyThatKeepsTheRowCount_RewritesTheRowsInPlace()
    {
        using var pane = Pane();
        pane.Show();
        pane.ShowInput(Long, Long.Length);
        int draws = Draws;

        pane.ShowInput(Long + "!", Long.Length + 1);

        Assert.Equal(draws, Draws);
        Assert.EndsWith(Row0 + "\n" + InputLine.ContinuationIndent + Row1 + "!", Output);

        // Shorter on the second row: the stale cell is blanked.
        pane.ShowInput(Long, Long.Length);
        Assert.Equal(draws, Draws);
        Assert.EndsWith(Row0 + "\n" + InputLine.ContinuationIndent + Row1 + " ", Output);
    }

    [Fact]
    public void TheCursor_IsPutOnItsRow_AndMovedBetweenRowsInPlace()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Show();

        // 17 cells per row: "aaaa bbbb cccc" / "dddd"; the cursor at the end is on row 1, cell 4.
        string text = "aaaa bbbb cccc dddd";
        pane.ShowInput(text, text.Length);
        Assert.Equal(2, pane.InputRows);
        Assert.EndsWith("\e[K\e[2A\e[20D\e[6C\e[?25h\e[?2026l", Output);

        // Home: the same rows rewritten from the first, the cursor left on row 0 after the glyph.
        int mark = Output.Length;
        int draws = Draws;
        pane.ShowInput(text, 0);
        string written = Output[mark..];
        Assert.Equal(draws, Draws);
        Assert.StartsWith("\e[?2026h\e[?25l\e[1A\e[4D", written);
        Assert.Equal("aaaa bbbb cccc\n  dddd", Strip(written));
        Assert.EndsWith("\e[1A\e[20D\e[2C\e[?25h\e[?2026l", written);

        // End again: the cursor ends the last row, so no move at all.
        mark = Output.Length;
        pane.ShowInput(text, text.Length);
        written = Output[mark..];
        Assert.Equal("aaaa bbbb cccc\n  dddd", Strip(written));
        Assert.DoesNotContain("\e[1A", written);
        Assert.EndsWith("\e[?25h\e[?2026l", written);
    }

    [Fact]
    public void WhenThePaddingIsZero_AGrowingDraft_ScrollsTheFlowUp()
    {
        using var pane = Pane();
        pane.Show();
        for (int i = 0; i < 20; i++)
        {
            pane.Write(new Markup($"line {i}" + Environment.NewLine));
        }

        Assert.Equal(0, pane.Padding);
        Assert.Equal(6, pane.FlowRow);

        pane.ShowInput(Long, Long.Length);

        Assert.Equal(2, pane.InputRows);
        Assert.Equal(0, pane.Padding);
        Assert.Equal(5, pane.FlowRow);
        Assert.EndsWith(TwoRows(40), Output);
    }

    [Theory]
    [InlineData(10, 5)]
    [InlineData(24, 12)]
    [InlineData(6, 2)]
    [InlineData(5, 1)]
    [InlineData(1, 1)]
    public void MaxInputRows_IsPinned(int height, int rows) => Assert.Equal(rows, ScreenPane.MaxInputRows(height));

    [Fact]
    public void TheArea_IsCapped_AndTheViewportFollowsTheCursor()
    {
        using var pane = Pane();
        pane.Show();
        var words = Enumerable.Range(0, 6).Select(i => new string((char)('a' + i), 30)).ToArray();
        string text = string.Join(" ", words);   // six rows: no two words share 37 cells

        pane.ShowInput(text, text.Length);

        // Five of the six rows (half of ten), the first scrolled off: an indent row leads.
        Assert.Equal(5, pane.InputRows);
        Assert.Equal(2, pane.Padding);
        string tail = string.Concat(words.Skip(1).Select(w => InputLine.ContinuationIndent + w + "\n"));
        Assert.EndsWith(Rule(40) + "\n" + tail + Rule(40) + "\n", Output);

        // Home: the viewport moves back to the first row, glyph and all.
        pane.ShowInput(text, 0);
        Assert.Equal(5, pane.InputRows);
        string head = InputLine.PromptGlyph + words[0] + "\n" + string.Concat(words.Skip(1).Take(4).Select(w => InputLine.ContinuationIndent + w + "\n"));
        Assert.EndsWith(Rule(40) + "\n" + head + Rule(40) + "\n", Output);
    }

    [Fact]
    public void TheHint_IsRedrawnFromALowerRow()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        string hint = "one";
        using var pane = Pane();
        pane.Hint = () => hint;
        pane.Show();
        string text = "aaaa bbbb cccc dddd";
        pane.ShowInput(text, text.Length);
        int mark = Output.Length;

        hint = "two";
        _time.Advance(ScreenPane.Tick);

        // Down over the lower rule only (the cursor is on the last row), and back to its cell.
        string written = Output[mark..];
        Assert.StartsWith("\e[?2026h\e[?25l\e[2B\e[20D", written);   // the row's rewrite one synchronized frame (2026-09-29)
        Assert.Equal("two", Strip(written));
        Assert.EndsWith("\e[K\e[2A\e[20D\e[6C\e[?25h\e[?2026l", written);
    }

    [Fact]
    public void DraftEmpty_FollowsTheDraftThePaneDraws()
    {
        using var pane = Pane();
        pane.Show();
        Assert.True(pane.DraftEmpty);

        pane.ShowInput("x", 1);
        Assert.False(pane.DraftEmpty);
        pane.ShowInput("", 0);
        Assert.True(pane.DraftEmpty);

        pane.ShowInput("send me", 7);
        Assert.False(pane.DraftEmpty);
        pane.CommitInput("send me");
        Assert.True(pane.DraftEmpty);

        pane.ShowInput("gone", 4);
        pane.ClearInput();
        Assert.True(pane.DraftEmpty);
    }

    [Fact]
    public void DraftEmpty_DisabledPane_IsAlwaysTrue()
    {
        using var pane = Pane(geometry: false);
        pane.BeginInput();
        pane.ShowInput("ab", 2);
        Assert.True(pane.DraftEmpty);
    }

    [Fact]
    public void ShowInput_RedrawsTheHintRow_OnTheKey_WhenTheHintReadsTheDraft()
    {
        // A hint that reads the draft (the splash hint, 2026-09-20) follows it on the key that
        // fills or empties the draft — no tick between.
        using var pane = Pane();
        pane.Hint = () => pane.DraftEmpty ? "← → slideshow" : "";
        pane.Show();
        Assert.EndsWith(InputLine.PromptGlyph + "\n" + Rule(40) + "\n← → slideshow", Output);

        int mark = Output.Length;
        pane.ShowInput("x", 1);
        Assert.Contains("x", Output[mark..]);
        Assert.DoesNotContain("← → slideshow", Output[mark..]);   // the row rewritten blank: the draft on the input row alone

        mark = Output.Length;
        pane.ShowInput("", 0);
        Assert.EndsWith("← → slideshow", Output);                  // Backspace to nothing brings it back on the same key

        mark = Output.Length;
        pane.ShowInput("", 0);
        Assert.DoesNotContain("← → slideshow", Output[mark..]);    // unchanged: the row is not drawn again
    }

    [Fact]
    public void ShowInput_UnderASpinner_LeavesTheBusyRowAlone_WhateverTheHintSays()
    {
        using var pane = Pane();
        pane.Hint = () => pane.DraftEmpty ? "← → slideshow" : "";
        pane.Show();

        using (pane.BeginBusy("thinking"))
        {
            int mark = Output.Length;
            pane.PreviewInput("x");
            Assert.DoesNotContain("← → slideshow", Output[mark..]);
            Assert.DoesNotContain("thinking", Output[mark..]);   // the busy row is not redrawn by the key
        }
    }

    [Fact]
    public void ShowInput_InsideABatch_IsRemembered_AndDrawnWhenItEnds()
    {
        using var pane = Pane();
        pane.Show();
        int draws = Draws;
        using (pane.Batch())
        {
            pane.ShowInput(Long, Long.Length);
            Assert.Equal(draws, Draws);
        }

        Assert.Equal(2, pane.InputRows);
        Assert.EndsWith(TwoRows(40), Output);
    }

    [Fact]
    public void PreviewInput_WrapsALongLine()
    {
        using var pane = Pane();
        pane.Show();
        pane.PreviewInput(Long);

        Assert.Equal(2, pane.InputRows);
        Assert.EndsWith(TwoRows(40), Output);

        // A flow write keeps the preview, on its two rows.
        pane.Write(new Markup("reply" + Environment.NewLine));
        Assert.EndsWith("reply\n" + new string('\n', 4) + TwoRows(40), Output);
    }

    [Fact]
    public void CommitInput_OfAWrappedDraft_LiftsOverTheWholeArea()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Show();
        string text = "aaaa bbbb cccc ddd";   // 18 > 17 cells: "aaaa bbbb cccc" / "ddd"; committed, exactly the 20 cells of one flow row
        pane.ShowInput(text, text.Length);
        Assert.Equal(1, pane.Padding);
        int mark = Output.Length;

        pane.CommitInput(text);
        string written = Output[mark..];

        // From the second input row: over the first, the rule and one padding row.
        Assert.StartsWith("\e[?2026h\e[?25l\e[3A\e[20D\e[J", written);
        Assert.Contains(InputLine.PromptGlyph + text + "\n\n" + Rule(20) + "\n" + InputLine.PromptGlyph + "\n" + Rule(20) + "\n", Strip(written));
        Assert.Equal(1, pane.FlowRow);
        Assert.Equal(1, pane.InputRows);
        Assert.Equal(1, pane.Padding);
    }

    [WindowsFact]
    public void AnOverlay_OverAWrappedDraft_ComesBackToIt()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.ShowInput(Long, Long.Length);
        pane.ShowOverlay(new Markup("a\nb"), "hint");
        Assert.Equal(2, pane.OverlayRows);

        // Edited under the overlay: remembered only.
        int mark = Output.Length;
        pane.ShowInput(Long + "!", Long.Length + 1);
        Assert.Equal(mark, Output.Length);

        pane.CloseOverlay();
        Assert.Equal(2, pane.InputRows);
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + Row0 + "\n" + InputLine.ContinuationIndent + Row1 + "!\n" + Rule(40) + "\n", Strip(Output));

        // Close from the second row: over the lower rule to the hint row.
        mark = Output.Length;
        pane.Close();
        Assert.Equal("\e[2B\r\n", Output[mark..]);
    }

    /// <summary>The Unix twin of <see cref="AnOverlay_OverAWrappedDraft_ComesBackToIt"/> (2026-10-06, the macOS build): a newline is <c>\n</c> there, the terminal returning the carriage itself.</summary>
    [UnixFact]
    public void AnOverlay_OverAWrappedDraft_ComesBackToIt_Unix()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.ShowInput(Long, Long.Length);
        pane.ShowOverlay(new Markup("a\nb"), "hint");
        Assert.Equal(2, pane.OverlayRows);

        // Edited under the overlay: remembered only.
        int mark = Output.Length;
        pane.ShowInput(Long + "!", Long.Length + 1);
        Assert.Equal(mark, Output.Length);

        pane.CloseOverlay();
        Assert.Equal(2, pane.InputRows);
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + Row0 + "\n" + InputLine.ContinuationIndent + Row1 + "!\n" + Rule(40) + "\n", Strip(Output));

        // Close from the second row: over the lower rule to the hint row.
        mark = Output.Length;
        pane.Close();
        Assert.Equal("\e[2B\n", Output[mark..]);
    }

    [WindowsFact]
    public void Close_FromTheFirstOfTwoRows_StepsUnderTheHint()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.ShowInput(Long, 0);
        int mark = Output.Length;

        pane.Close();

        Assert.Equal("\e[3B\r\n", Output[mark..]);
    }

    /// <summary>The Unix twin of <see cref="Close_FromTheFirstOfTwoRows_StepsUnderTheHint"/> (2026-10-06, the macOS build): a newline is <c>\n</c> there, the terminal returning the carriage itself.</summary>
    [UnixFact]
    public void Close_FromTheFirstOfTwoRows_StepsUnderTheHint_Unix()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.ShowInput(Long, 0);
        int mark = Output.Length;

        pane.Close();

        Assert.Equal("\e[3B\n", Output[mark..]);
    }

    // ── Hint row ────────────────────────────────────────────────────────────

    [Fact]
    public void TheHint_IsDrawnUnderTheRow_AndRedrawnWhenItChanges()
    {
        string hint = "Esc clears";
        using var pane = Pane();
        pane.Hint = () => hint;
        pane.Show();
        Assert.EndsWith(InputLine.PromptGlyph + "\n" + Rule(40) + "\nEsc clears", Output);

        hint = "⏰ tea 09:00";
        _time.Advance(ScreenPane.Tick);
        Assert.EndsWith("⏰ tea 09:00", Output);

        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(mark, Output.Length);   // unchanged: nothing drawn
    }

    [Fact]
    public void Busy_ShowsASpinnerWithTheLabel_ThenTheHintAgain()
    {
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();

        var busy = pane.BeginBusy("thinking");
        using (busy)
        {
            Assert.EndsWith(Theme.SpinnerFrames[0] + " thinking 00:00", Output);
            _time.Advance(ScreenPane.Tick);
            Assert.EndsWith(Theme.SpinnerFrames[1] + " thinking 00:00", Output);
            busy.SetLabel("transcribing");
            Assert.EndsWith(Theme.SpinnerFrames[1] + " transcribing 00:00", Output);
        }

        Assert.EndsWith("idle", Output);
        busy.SetLabel("late");
        Assert.EndsWith("idle", Output);
        busy.Dispose();   // a second end is nothing
        Assert.EndsWith("idle", Output);
    }

    [Fact]
    public void AlertHint_StandsInForTheHintAndTheSpinner_UntilItLapsesOrIsTakenBack()
    {
        // The kill switch's first press (2026-10-01): the alert is seen under a spinner too, and goes by itself on the tick.
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();

        pane.SetAlertHint("press again", TimeSpan.FromSeconds(2));
        Assert.EndsWith("press again", Output);
        using (pane.BeginBusy("thinking"))
        {
            Assert.EndsWith("press again", Output);   // the busy row gives way while it stands
            int mark = Output.Length;
            _time.Advance(TimeSpan.FromSeconds(2));
            Assert.Null(pane.AlertHint);
            Assert.Contains(" thinking ", Output[mark..]);
        }

        Assert.EndsWith("idle", Output);
        pane.SetAlertHint("again", TimeSpan.FromSeconds(2));
        Assert.EndsWith("again", Output);
        pane.SetAlertHint(null, TimeSpan.Zero);   // taken back at once
        Assert.Null(pane.AlertHint);
        Assert.EndsWith("idle", Output);
    }

    [Fact]
    public void Busy_NestedScopes_TheOuterLabelChangesUnderTheInner_AndShowsWhenTheInnerEnds()
    {
        // A turn's stage changes (writing → read_file) while /settings' voice listing sits on
        // top: the menu's label stays, and the turn's new one is what comes back after it.
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();

        using (var turn = pane.BeginBusy("thinking"))
        {
            using (var menu = pane.BeginBusy("listing voices"))
            {
                turn.SetLabel("read_file");
                Assert.EndsWith(" listing voices 00:00", Output);
                menu.SetLabel("listing models");
                Assert.EndsWith(" listing models 00:00", Output);
            }

            Assert.EndsWith(" read_file 00:00", Output);
        }

        Assert.EndsWith("idle", Output);
    }

    [Fact]
    public void Busy_DisabledPane_HandsOutANoOpScope()
    {
        using var pane = Pane(geometry: false);
        var busy = pane.BeginBusy("thinking");
        Assert.Same(ScreenPane.BusyScope.None, busy);
        busy.SetLabel("writing");
        busy.Dispose();
        Assert.Equal("", Output);
    }

    [Fact]
    public void Busy_NestedScopes_TheInnerLabelShows_ThenTheOuterAgain_OnOneCount()
    {
        // A menu's spinner (listing voices) under a running turn's: the outer scope's label comes
        // back when the inner ends, and the count is the outer's throughout.
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();

        using (var turn = pane.BeginBusy("thinking"))
        {
            for (int i = 0; i < 10; i++)
            {
                _time.Advance(ScreenPane.Tick);
            }

            Assert.EndsWith(" thinking 00:01", Output);
            using (pane.BeginBusy("listing voices"))
            {
                Assert.EndsWith(" listing voices 00:01", Output);
                _time.Advance(TimeSpan.FromSeconds(1));
                Assert.EndsWith(" listing voices 00:02", Output);
            }

            Assert.EndsWith(" thinking 00:02", Output);
            turn.SetLabel("snarflegrooving");
            Assert.EndsWith(" snarflegrooving 00:02", Output);
        }

        Assert.EndsWith("idle", Output);
    }

    [Fact]
    public void Busy_OverAnOverlay_TheRowCarriesTheOverlaysHint()
    {
        // /help opened mid-turn: the spinner and its count, then the pane's own keys — ESC closes
        // the pane there, not the turn — behind the separator; the bare row again once it closes.
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();

        using (pane.BeginBusy("thinking"))
        {
            pane.ShowOverlay(new Markup("a"), "Esc closes");
            Assert.EndsWith(Theme.SpinnerFrames[0] + " thinking 00:00 · Esc closes", Output);
            _time.Advance(ScreenPane.Tick);
            Assert.EndsWith(Theme.SpinnerFrames[1] + " thinking 00:00 · Esc closes", Output);
            pane.CloseOverlay();
            Assert.EndsWith(" thinking 00:00", Output);
        }

        Assert.EndsWith("idle", Output);
    }

    [Fact]
    public void BusyRow_IsPinned()
    {
        Assert.Equal("thinking 00:12", ScreenPane.BusyRow("thinking", TimeSpan.FromSeconds(12), ""));
        Assert.Equal("thinking 00:12 · Esc closes · ←/→ = tabs · ↑/↓ scroll", ScreenPane.BusyRow("thinking", TimeSpan.FromSeconds(12), "Esc closes · ←/→ = tabs · ↑/↓ scroll"));
        // The queued part between the label and the overlay's hint (2026-09-18); empty, the row as before.
        Assert.Equal("thinking 00:12 · ⏳ 2 queued", ScreenPane.BusyRow("thinking", TimeSpan.FromSeconds(12), "", "⏳ 2 queued"));
        Assert.Equal("thinking 00:12 · ⏳ 2 queued · Esc closes", ScreenPane.BusyRow("thinking", TimeSpan.FromSeconds(12), "Esc closes", "⏳ 2 queued"));
        Assert.Equal(ScreenPane.BusyRow("thinking", TimeSpan.FromSeconds(12), "Esc closes"), ScreenPane.BusyRow("thinking", TimeSpan.FromSeconds(12), "Esc closes", ""));
        // The tally right after the label (2026-09-25), ahead of the queued part; empty, the row as before.
        Assert.Equal("thinking 00:12 · ~1.7k / 4.1k · ~42% · ⏳ 2 queued · Esc closes", ScreenPane.BusyRow("thinking", TimeSpan.FromSeconds(12), "Esc closes", "⏳ 2 queued", "~1.7k / 4.1k · ~42%"));
        Assert.Equal(ScreenPane.BusyRow("thinking", TimeSpan.FromSeconds(12), "Esc closes", "⏳ 2 queued"), ScreenPane.BusyRow("thinking", TimeSpan.FromSeconds(12), "Esc closes", "⏳ 2 queued", ""));
    }

    /// <summary>
    /// A tool run (2026-09-22): its lines past the keep fold under the summary on the screen (the flow
    /// rebuilt from the store), a click on the summary's row unfolds it and another folds it again;
    /// a click on any other row does nothing.
    /// </summary>
    [Fact]
    public void ToolRun_FoldsOnTheScreen_AndAClickOnItsSummaryToggles()
    {
        _cursorTop = 100;   // rule 99 over the input row: the region's six rows are 93–98
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.BeginToolGroup(1);
        pane.SetToolGroupSummary(new Markup("S"), new Markup("E"));
        pane.WriteToolLine(new Markup("m1\n"));
        pane.WriteToolLine(new Markup("m2\n"));
        Assert.Equal(3, pane.StoredRows);   // live: a, the summary, the last line
        int mark = Output.Length;
        pane.WriteToolLine(new Markup("m3\n"));
        Assert.Contains("a\nS\nm3\n", Output[mark..]);   // the flow written again from the store
        pane.EndToolGroup();
        Assert.Equal(2, pane.StoredRows);
        Assert.False(pane.ToolGroupOpen);

        Assert.False(pane.TryToggleToolGroupAt(0, 93));   // "a"
        Assert.False(pane.TryToggleToolGroupAt(0, 95));   // under the flow
        mark = Output.Length;
        Assert.True(pane.TryToggleToolGroupAt(3, 94));    // the summary
        Assert.Equal(5, pane.StoredRows);
        Assert.Contains("a\nE\nm1\nm2\nm3\n", Output[mark..]);
        Assert.True(pane.TryToggleToolGroupAt(0, 94));
        Assert.Equal(2, pane.StoredRows);

        // The pane-wide state: every run, and the ones to come.
        pane.SetToolGroupsExpanded(true);
        Assert.True(pane.ToolGroupsExpanded);
        Assert.Equal(5, pane.StoredRows);
        pane.ToggleToolGroups();
        Assert.False(pane.ToolGroupsExpanded);
        Assert.Equal(2, pane.StoredRows);
    }

    /// <summary>
    /// The thinking block (2026-09-26): drawn live under its header, folded to its summary the moment
    /// the slot commits it, and a click on the summary's row unfolds it and folds it again, as a tool
    /// run's does; Ctrl+O's pane-wide state takes it too.
    /// </summary>
    [Fact]
    public void Thinking_FoldsWhenCommitted_AndAClickOnItsSummaryToggles()
    {
        _cursorTop = 100;   // rule 99 over the input row: the region's six rows are 93–98
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.SetLive(new ThinkingBlock("t1\nt2"));
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(ThinkingFoldText.LiveHeader + "\n    t1\n    t2\n", Output);

        int mark = Output.Length;
        pane.SetLive(new ThinkingBlock("t1\nt2", TimeSpan.FromSeconds(4.2)));
        pane.CommitLive();
        string folded = ThinkingFoldText.Summary(TimeSpan.FromSeconds(4.2), expanded: false, "t1\nt2");
        Assert.Equal("  ▸ 💭 thought for 4.2s — t1", folded);
        Assert.Contains("a\n" + folded + "\n", Output[mark..]);
        Assert.Equal(2, pane.StoredRows);

        mark = Output.Length;
        Assert.True(pane.TryToggleToolGroupAt(3, 94));
        Assert.Equal(4, pane.StoredRows);
        Assert.Contains(ThinkingFoldText.Summary(TimeSpan.FromSeconds(4.2), expanded: true, "t1\nt2") + "\n    t1\n    t2\n", Output[mark..]);
        Assert.True(pane.TryToggleToolGroupAt(3, 94));
        Assert.Equal(2, pane.StoredRows);

        pane.SetToolGroupsExpanded(true);
        Assert.Equal(4, pane.StoredRows);
        pane.SetToolGroupsExpanded(false);
        Assert.Equal(2, pane.StoredRows);
    }

    private static string ThinkingLines(int from, int to) =>
        string.Join("\n", Enumerable.Range(from, to - from + 1).Select(i => "t" + i.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// The streaming thinking block shows its header and its last five rows (2026-09-26), scrolling as
    /// it grows, and commits nothing while it streams; folded, it went into the transcript whole.
    /// </summary>
    [Fact]
    public void Thinking_Streaming_ShowsOnlyItsLastFiveRows_AndFoldsWhole()
    {
        _cursorTop = 100;   // rule 99 over the input row: the region's six rows are 93–98
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        int mark = Output.Length;
        pane.SetLive(new ThinkingBlock(ThinkingLines(1, 12)));
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(ThinkingFoldText.LiveHeader + "\n    t8\n    t9\n    t10\n    t11\n    t12\n", Output[mark..]);
        Assert.DoesNotContain("    t7\n", Output[mark..]);
        Assert.Equal(0, pane.LiveCommitted);
        Assert.Equal(6, pane.LiveRows);

        mark = Output.Length;
        pane.SetLive(new ThinkingBlock(ThinkingLines(1, 13)));
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(ThinkingFoldText.LiveHeader + "\n    t9\n    t10\n    t11\n    t12\n    t13\n", Output[mark..]);
        Assert.Equal(0, pane.LiveCommitted);

        pane.SetLive(new ThinkingBlock(ThinkingLines(1, 13), TimeSpan.FromSeconds(75)));
        pane.CommitLive();
        Assert.Equal(2, pane.StoredRows);

        mark = Output.Length;
        Assert.True(pane.TryToggleToolGroupAt(3, 94));
        Assert.Equal(15, pane.StoredRows);
        pane.SetToolGroupsExpanded(true);
        Assert.Equal(15, pane.StoredRows);
        pane.SetToolGroupsExpanded(false);
        Assert.Equal(2, pane.StoredRows);
    }

    [Fact]
    public void Thinking_Streaming_ATailRowIsALaidOutRow()
    {
        // A wrapped line is several of the five: t3 and t4, then the long line's three rows.
        using var pane = Pane();
        pane.Show();
        int mark = Output.Length;
        pane.SetLive(new ThinkingBlock("t1\nt2\nt3\nt4\n" + new string('w', 80)));
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(ThinkingFoldText.LiveHeader + "\n    t3\n    t4\n    w", Output[mark..]);
        Assert.DoesNotContain("    t2\n", Output[mark..]);
        Assert.Equal(6, pane.LiveRows);
    }

    [Fact]
    public void Thinking_Streaming_OnARegionUnderTheTail_CommitsNothing_AndStillFoldsWhole()
    {
        _console.Profile.Height = 8;
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new ThinkingBlock(ThinkingLines(1, 12)));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(0, pane.LiveCommitted);
        Assert.True(pane.LiveRows < 6);

        pane.SetLive(new ThinkingBlock(ThinkingLines(1, 12), TimeSpan.FromSeconds(4)));
        pane.CommitLive();
        pane.Write(new Markup("answer\n"));
        Assert.Equal(2, pane.StoredRows);
        pane.SetToolGroupsExpanded(true);
        Assert.Equal(14, pane.StoredRows);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("blank")]
    [InlineData("wrapped")]
    [InlineData("indented")]
    [InlineData("short")]
    public void ThinkingLiveView_TailsAsTheWholeBlockDoes(string kind)
    {
        string body = kind switch
        {
            "plain" => ThinkingLines(1, 200),
            "blank" => ThinkingLines(1, 50) + "\n\n\nx\n\ny",
            "wrapped" => ThinkingLines(1, 50) + "\n" + new string('w', 90) + "\nz",
            "indented" => ThinkingLines(1, 50) + "\n    a\n  b\nc\nd\ne",
            _ => "only\n  two",
        };
        static string Rows(List<SegmentLine> lines) =>
            string.Join("\n", lines.Select(l => string.Concat(l.Select(s => s.Text))));

        var block = new ThinkingBlock(body);
        var whole = ThinkingBlock.Tail(ScreenPane.RenderLines(block, _console, 40), 20);
        var view = ThinkingBlock.Tail(ScreenPane.RenderLines(block.LiveView(), _console, 40), 20);
        Assert.Equal(Rows(whole), Rows(view));
        Assert.True(block.LiveView().Text.Split('\n').Length <= ThinkingBlock.LiveTailRows);
    }

    [Fact]
    public void ThinkingTail_KeepsTheHeaderAndTheLastRows()
    {
        static List<SegmentLine> Lines(int n) =>
            Enumerable.Range(0, n).Select(i => new SegmentLine { new Segment(i.ToString(CultureInfo.InvariantCulture)) }).ToList();
        static string Texts(List<SegmentLine> lines) => string.Join(",", lines.Select(l => l[0].Text));

        Assert.Equal("0,1,2", Texts(ThinkingBlock.Tail(Lines(3), 20)));
        Assert.Equal("0,5,6,7,8,9", Texts(ThinkingBlock.Tail(Lines(10), 20)));
        Assert.Equal("0,8,9", Texts(ThinkingBlock.Tail(Lines(10), 3)));
        Assert.Equal("9", Texts(ThinkingBlock.Tail(Lines(10), 1)));
        Assert.Empty(ThinkingBlock.Tail(Lines(10), 0));
        Assert.Empty(ThinkingBlock.Tail(Lines(0), 20));
    }

    [Fact]
    public void ToolRun_WithoutThePane_IsThePlainWrite()
    {
        using var pane = Pane(geometry: false);
        pane.BeginToolGroup(1);
        pane.WriteToolLine(new Markup("m1\n"));
        pane.WriteToolLine(new Markup("m2\n"));
        pane.EndToolGroup();

        Assert.Contains("m1\nm2\n", Output);
        Assert.False(pane.TryToggleToolGroupAt(0, 0));
    }

    /// <summary>
    /// The queued count on the lower rule (2026-11-26, the user's ask; the hint row's from 2026-09-18): pinned at the left end, <c>─ ⏳ 2 queued </c>,
    /// the fill after it and the jobs at the right; its click area its cells and the space either side; never on the standing or the busy hint row.
    /// Alone, the fill runs to the end.
    /// </summary>
    [Fact]
    public void Queued_IsPinnedAtTheLowerRulesLeft_TheJobsAtItsRight_NeverOnTheHintRow()
    {
        _cursorTop = 100;
        string queued = "⏳ 2 queued";
        bool processes = true;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Strip = () => "🔊";
        pane.LowerRuleItems = () => processes ? [new(LowerRuleKind.Queued, queued), new(LowerRuleKind.Processes, "▶ 1")] : [new(LowerRuleKind.Queued, queued)];
        pane.Show();
        pane.ShowInput("abc", 3);   // rule 99, row 100, rule 101, hint 102

        // 40 cells: "─ " (2), the count (11), " ", 20 glyphs of fill, " ▶ 1 ─" (6).
        Assert.Contains("\n" + Rule(1) + " ⏳ 2 queued " + Rule(20) + " ▶ 1 ─\n", Output);
        Assert.Contains("\n🔊 · idle", Output);
        Assert.Null(pane.LowerRuleItemAt(0, 101));
        foreach (int x in new[] { 1, 2, 12, 13 })
        {
            Assert.Equal(LowerRuleKind.Queued, pane.LowerRuleItemAt(x, 101));
        }

        Assert.Null(pane.LowerRuleItemAt(14, 101));
        Assert.Equal(LowerRuleKind.Processes, pane.LowerRuleItemAt(35, 101));
        Assert.True(pane.TryHitHint(6, 102, out var hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);

        // Busy: the row is the spinner's alone, the count stays on the rule.
        using (pane.BeginBusy("thinking"))
        {
            int mark = Output.Length;
            _time.Advance(ScreenPane.Tick);
            pane.RefreshHint();
            Assert.Contains("🔊 · " + Theme.SpinnerFrames[0] + " thinking 00:00", Output);
            Assert.DoesNotContain("00:00 · ⏳", Output);
            Assert.Equal(LowerRuleKind.Queued, pane.LowerRuleItemAt(2, 101));
        }

        // Alone: the fill runs to the end, 26 glyphs after "─ ⏳ 1 queued ".
        processes = false;
        queued = "⏳ 1 queued";
        int after = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(Rule(1) + " ⏳ 1 queued " + Rule(26), Output[after..]);
        Assert.Equal(LowerRuleKind.Queued, pane.LowerRuleItemAt(13, 101));
        Assert.Null(pane.LowerRuleItemAt(14, 101));
    }

    /// <summary>
    /// The queued count in the lower rule's fit (2026-11-26): it drops after the botchat's extras and before ⚡ n, which still goes only beside 📷;
    /// alone it is cut to fit, never dropped (as ⚡ n and 📷 are). Its width is the left end's, <c>─ </c> before and a space after.
    /// </summary>
    [Fact]
    public void LowerRuleFit_TheQueuedCount_DropsAfterTheExtras_BeforeTheProcesses_AloneIsCut()
    {
        LowerRuleItem queued = new(LowerRuleKind.Queued, "⏳ 2 queued");
        LowerRuleItem extras = new(LowerRuleKind.Extras, "🧟");
        LowerRuleItem camera = new(LowerRuleKind.Camera, "📷");
        LowerRuleItem processes = new(LowerRuleKind.Processes, "⚡ 1");
        static int RoomWithCount(LowerRuleItem count, params LowerRuleItem[] rest) =>
            TextCells.Width(count.Text) + 3
            + (rest.Length == 0 ? 0 : rest.Sum(i => TextCells.Width(i.Text)) + ((rest.Length - 1) * (ScreenPane.LowerRuleGap + 2)) + 3)
            + ScreenPane.RuleTitleMinRule;

        LowerRuleItem[] all = [queued, extras, camera, processes];
        Assert.Equal(all, ScreenPane.LowerRuleFit(all, RoomWithCount(queued, extras, camera, processes)).Kept);
        Assert.Equal(ScreenPane.RuleTitleMinRule, ScreenPane.LowerRuleFit(all, RoomWithCount(queued, extras, camera, processes)).Left);
        Assert.Equal(new[] { queued, camera, processes }, ScreenPane.LowerRuleFit(all, RoomWithCount(queued, extras, camera, processes) - 1).Kept);
        Assert.Equal(new[] { queued, camera, processes }, ScreenPane.LowerRuleFit(all, RoomWithCount(queued, camera, processes)).Kept);
        Assert.Equal(new[] { camera, processes }, ScreenPane.LowerRuleFit(all, RoomWithCount(queued, camera, processes) - 1).Kept);
        Assert.Equal(new[] { processes }, ScreenPane.LowerRuleFit([queued, processes], RoomWithCount(queued, processes) - 1).Kept);   // ⚡ n stays beside the count

        // Alone: kept whole with room, cut by one cell less, the bare rule once not even a cut count fits.
        Assert.Equal(new[] { queued }, ScreenPane.LowerRuleFit([queued], RoomWithCount(queued)).Kept);
        Assert.Equal(ScreenPane.RuleTitleMinRule, ScreenPane.LowerRuleFit([queued], RoomWithCount(queued)).Left);
        var cut = Assert.Single(ScreenPane.LowerRuleFit([queued], RoomWithCount(queued) - 1).Kept);
        Assert.Equal(LowerRuleKind.Queued, cut.Kind);
        Assert.NotEqual(queued.Text, cut.Text);
        Assert.Empty(ScreenPane.LowerRuleFit([queued], 11).Kept);

        // Its rank lies between the extras' and the processes', so a missed arm (never dropped) can't slip by.
        Assert.True(ScreenPane.LowerRuleDropRank(LowerRuleKind.Extras) < ScreenPane.LowerRuleDropRank(LowerRuleKind.Queued));
        Assert.True(ScreenPane.LowerRuleDropRank(LowerRuleKind.Queued) < ScreenPane.LowerRuleDropRank(LowerRuleKind.Processes));
        Assert.Equal(-600_012, InputLine.LowerRulePairKey(LowerRuleKind.Queued));
    }

    [Fact]
    public void HintHitAt_TheQueuedZone_SitsBetweenTheStripAndTheTrailer()
    {
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), ScreenPane.HintHitAt("🔊", 30, 5, 11, 1));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🔊", 30, 5, 11, 4));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Queued, "", 5), ScreenPane.HintHitAt("🔊", 30, 5, 11, 5));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Queued, "", 5), ScreenPane.HintHitAt("🔊", 30, 5, 11, 15));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🔊", 30, 5, 11, 16));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 30), ScreenPane.HintHitAt("🔊", 30, 5, 11, 30));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🔊", 30, -1, 0, 5));
        Assert.Equal(ScreenPane.HintHitAt("🔊 🎤", 30, 3), ScreenPane.HintHitAt("🔊 🎤", 30, -1, 0, 3));
    }

    [Fact]
    public void Busy_TheCountRunsFromTheScopesStart_AndALabelChangeKeepsIt()
    {
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        _time.Advance(TimeSpan.FromMinutes(5));   // time before the scope is not counted

        using (var busy = pane.BeginBusy("listening"))
        {
            Assert.EndsWith(" listening 00:00", Output);
            for (int i = 0; i < 10; i++)
            {
                _time.Advance(ScreenPane.Tick);
            }

            Assert.EndsWith(" listening 00:01", Output);
            busy.SetLabel("transcribing");
            Assert.EndsWith(" transcribing 00:01", Output);
            _time.Advance(TimeSpan.FromSeconds(61));
            Assert.EndsWith(" transcribing 01:02", Output);
            _time.Advance(TimeSpan.FromHours(1));
            Assert.EndsWith(" transcribing 01:01:02", Output);
        }

        Assert.EndsWith("idle", Output);

        // A new scope starts its own count.
        using (pane.BeginBusy("thinking"))
        {
            Assert.EndsWith(" thinking 00:00", Output);
        }
    }

    [Theory]
    [InlineData("thinking", 0, "thinking 00:00")]
    [InlineData("thinking", 12, "thinking 00:12")]
    [InlineData("compacting", 62, "compacting 01:02")]
    [InlineData("listening", 3661, "listening 01:01:01")]
    public void BusyText_IsPinned(string label, int seconds, string expected) =>
        Assert.Equal(expected, ScreenPane.BusyText(label, TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void TheHint_IsCutToTheRow()
    {
        _console.Profile.Width = 12;
        using var pane = Pane();
        pane.Hint = () => "a very long hint indeed";
        pane.Show();

        Assert.EndsWith("a very lon…", Output);
    }

    // ── The strip ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData("", "idle", "idle")]
    [InlineData("🔊", "idle", "🔊 · idle")]
    [InlineData("🔊", "", "🔊")]
    [InlineData("", "", "")]
    public void HintRow_IsPinned(string lead, string rest, string expected) => Assert.Equal(expected, ScreenPane.HintRow(lead, rest));

    [Theory]
    [InlineData("", "")]
    [InlineData("🔊", "🔊 · ")]
    public void StripPrefix_IsPinned(string strip, string expected) => Assert.Equal(expected, ScreenPane.StripPrefix(strip));

    [Fact]
    public void TheStrip_StartsTheRow_InEveryState()
    {
        using var pane = Pane();
        pane.Strip = () => "🔊 🎤";
        pane.Hint = () => "idle";
        pane.Show();
        Assert.EndsWith("\n🔊 🎤 · idle", Output);

        // Ahead of the spinner, never taken away by it.
        using (pane.BeginBusy("thinking"))
        {
            Assert.EndsWith("🔊 🎤 · " + Theme.SpinnerFrames[0] + " thinking 00:00", Output);
            _time.Advance(ScreenPane.Tick);
            Assert.EndsWith("🔊 🎤 · " + Theme.SpinnerFrames[1] + " thinking 00:00", Output);
        }

        Assert.EndsWith("🔊 🎤 · idle", Output);

        // Under an overlay's own hint too.
        pane.ShowOverlay(new Markup("a"), "Enter = save");
        Assert.EndsWith("🔊 🎤 · Enter = save", Output);
        pane.CloseOverlay();
        Assert.EndsWith("🔊 🎤 · idle", Output);

        // Nothing else on the row: the strip alone, no separator (the in-place redraw follows the last row without a newline).
        pane.Hint = () => "";
        pane.RefreshHint();
        Assert.EndsWith("🔊 🎤 · idle🔊 🎤", Output);
    }

    [Fact]
    public void TheStrip_ChangeIsPickedUpOnTheTick()
    {
        string strip = "🔊";
        using var pane = Pane();
        pane.Strip = () => strip;
        pane.Hint = () => "idle";
        pane.Show();
        Assert.EndsWith("🔊 · idle", Output);

        strip = "🔊 🎤";
        _time.Advance(ScreenPane.Tick);
        Assert.EndsWith("🔊 🎤 · idle", Output);

        // RefreshHint sees the same change without waiting for the tick (an in-place redraw: no newline ahead of it).
        strip = "";
        pane.RefreshHint();
        Assert.EndsWith("🔊 🎤 · idleidle", Output);
    }

    [Fact]
    public void TheStrip_IsCutAheadOfTheLabel()
    {
        // 17 usable cells: the lead ("🔊 🎤 · ", the glyphs two cells each) is 8 of them.
        _console.Profile.Width = 18;
        using var pane = Pane();
        pane.Strip = () => "🔊 🎤";
        pane.Hint = () => "a longer hint";
        pane.Show();
        Assert.EndsWith("🔊 🎤 · a longer…", Output);

        // Under the spinner the lead is fitted first (whole here) and the label gets what is left.
        using (pane.BeginBusy("thinking"))
        {
            Assert.EndsWith("🔊 🎤 · " + Theme.SpinnerFrames[0] + " thinki…", Output);
        }

        // A row too narrow for the strip cuts the strip itself, never splitting a glyph.
        _console.Profile.Width = 14;
        pane.Strip = () => "🔊 🎤 👂 ✋";
        pane.RefreshHint();
        Assert.EndsWith("🔊 🎤 👂 ✋ …", Output);
        using (pane.BeginBusy("thinking"))
        {
            Assert.EndsWith("🔊 🎤 👂 ✋…" + Theme.SpinnerFrames[0], Output);
        }
    }

    // ── The trailer ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("idle", "", 20, "idle")]                                   // no trailer: the row as before
    [InlineData("a very long hint indeed", "", 10, "a very lo…")]
    [InlineData("idle", "llama", 20, "idle           llama")]              // 20 cells: the trailer on the last
    [InlineData("", "llama", 10, "     llama")]
    [InlineData("work · idle", "llama", 20, "work · idle    llama")]
    [InlineData("work · a longer hint", "llama", 20, "work · a longer hint")] // no room left: the trailer collapses (later on 2026-10-12), the left whole
    [InlineData("idle", "qwen3-30b-a3b-instruct", 20, "idle      qwen3-30b…")] // the trailer at most half the row
    [InlineData("🔊 🎤", "llama", 12, "🔊 🎤  llama")]                        // two-cell glyphs counted as such
    [InlineData("idle", "llama", 1, "…")]
    [InlineData("idle", "qwen3-30b-a3b-instruct-q8", 40, "idle                qwen3-30b-a3b-instr…")] // a short left: the half, as before
    [InlineData("work · a longer hint", "qwen3-30b-a3b-instruct-q8", 40, "work · a longer hint  qwen3-30b-a3b-ins…")] // the name gives way to a left that fits
    [InlineData("Enter = edit · Esc = close", "qwen3-30b-a3b-instruct-q8", 40, "Enter = edit · Esc = close  qwen3-30b-a…")] // the name in what the left leaves, the left whole
    [InlineData("Enter = edit · Esc = close · more", "qwen3-30b-a3b-instruct-q8", 40, "Enter = edit · Esc = close · more")] // under TrailerMinCells: the name gone
    public void PinRight_IsPinned(string left, string trailer, int cells, string expected) =>
        Assert.Equal(expected, ScreenPane.PinRight(left, trailer, cells));

    [Theory]
    [InlineData("idle", "llama", "", 20, "idle           llama")]            // no mark: the three-argument row
    [InlineData("idle", "llama", "◕", 20, "idle         llama ◕")]           // the mark on the last cell, a blank ahead of it
    [InlineData("idle", "qwen3-30b-a3b-instruct", "◕", 20, "idle      qwen3-3… ◕")] // half the row = 10: the text cut to 8, the mark whole
    [InlineData("", "", "◕", 10, "         ◕")]                              // a mark alone
    [InlineData("idle", "llama", "◕", 5, "idle")]                            // no room: the name and its mark gone, the left whole
    [InlineData("work · a longer hint", "qwen3-30b-a3b-instruct-q8", "◕", 40, "work · a longer hint  qwen3-30b-a3b-i… ◕")] // the name gives way, the left whole
    [InlineData("Enter = edit · Esc = close", "qwen3-30b-a3b-instruct-q8", "◕", 40, "Enter = edit · Esc = close  qwen3-30b… ◕")] // the name in what the left and the mark leave
    [InlineData("Enter = edit · Esc = close · more", "qwen3-30b-a3b-instruct-q8", "◕", 40, "Enter = edit · Esc = close · more")] // the name collapses, its mark with it
    public void PinRight_WithAMark_IsPinned(string left, string trailer, string mark, int cells, string expected) =>
        Assert.Equal(expected, ScreenPane.PinRight(left, trailer, mark, cells));

    [Theory]
    [InlineData("llama", "", 20, "llama")]
    [InlineData("llama", "◕", 20, "llama ◕")]
    [InlineData("qwen3-30b-a3b-instruct", "", 20, "qwen3-30b…")]
    [InlineData("qwen3-30b-a3b-instruct", "◕", 20, "qwen3-3… ◕")]
    [InlineData("qwen3-30b-a3b-instruct", "◕", 6, "")]                       // half = 3: under TrailerMinCells, the name and its mark gone
    [InlineData("qwen3-30b-a3b-instruct", "◕", 5, "")]
    [InlineData("llama", "◕", 16, "llama ◕")]                                // half = 8: a short name fits whole
    [InlineData("", "◕", 20, "◕")]
    [InlineData("", "", 20, "")]
    public void Trail_IsPinned(string trailer, string mark, int cells, string expected) =>
        Assert.Equal(expected, ScreenPane.Trail(trailer, mark, cells));

    [Theory]
    [InlineData("qwen3-30b-a3b-instruct-q8", "", 40, 0, "qwen3-30b-a3b-instr…")]    // nothing on the left: the half
    [InlineData("qwen3-30b-a3b-instruct-q8", "", 40, 4, "qwen3-30b-a3b-instr…")]    // a short left: still the half
    [InlineData("qwen3-30b-a3b-instruct-q8", "", 40, 20, "qwen3-30b-a3b-ins…")]     // 40 − 20 − the gap = 18: the name gives way
    [InlineData("qwen3-30b-a3b-instruct-q8", "", 40, 30, "qwen3-3…")]               // 40 − 30 − the gap = 8: TrailerMinCells
    [InlineData("qwen3-30b-a3b-instruct-q8", "", 40, 31, "")]                       // 7: the name collapses (later on 2026-10-12)
    [InlineData("qwen3-30b-a3b-instruct-q8", "◕", 40, 20, "qwen3-30b-a3b-i… ◕")]   // the mark and its blank come off too
    [InlineData("llama", "", 40, 33, "llama")]                                       // a short name fits whole in 5
    [InlineData("llama", "", 40, 38, "")]                                            // and goes with no room
    [InlineData("qwen3-30b-a3b-instruct", "", 20, 30, "")]                          // a left wider than the row: nothing
    [InlineData("qwen3-30b-a3b-instruct", "◕", 20, 30, "")]
    public void Trail_GivesWayToTheLeft_IsPinned(string trailer, string mark, int cells, int leftCells, string expected) =>
        Assert.Equal(expected, ScreenPane.Trail(trailer, mark, cells, leftCells));

    [Theory]
    [InlineData("llama", "◕", "llama ◕")]
    [InlineData("llama", "", "llama")]
    [InlineData("", "◕", "◕")]
    [InlineData("", "", "")]
    public void TrailerText_IsPinned(string trailer, string mark, string expected) =>
        Assert.Equal(expected, ScreenPane.TrailerText(trailer, mark));

    [Fact]
    public void TheTrailer_IsAtTheRightEdge_InEveryState()
    {
        // 40 columns: 39 cells to the row, the trailer's mark on the last of them.
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Trailer = () => "llama";
        pane.TrailerMark = () => "◕";
        pane.Show();
        Assert.EndsWith("idle" + new string(' ', 28) + "llama ◕", Output);

        using (pane.BeginBusy("thinking"))
        {
            Assert.EndsWith(Theme.SpinnerFrames[0] + " thinking 00:00" + new string(' ', 16) + "llama ◕", Output);
            _time.Advance(ScreenPane.Tick);
            Assert.EndsWith(Theme.SpinnerFrames[1] + " thinking 00:00" + new string(' ', 16) + "llama ◕", Output);
        }

        Assert.EndsWith("idle" + new string(' ', 28) + "llama ◕", Output);

        pane.ShowOverlay(new Markup("a"), "Enter = save");
        Assert.EndsWith("Enter = save" + new string(' ', 20) + "llama ◕", Output);
        pane.CloseOverlay();
        Assert.EndsWith("idle" + new string(' ', 28) + "llama ◕", Output);
    }

    [Fact]
    public void ALongTrailer_GivesWayToTheLeft_InEveryState()
    {
        // 80 columns: 79 cells, the half-row cap 39 — 37 for the name ahead of the mark (the user's picture, 2026-09-28).
        _console.Profile.Width = 80;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Trailer = () => "Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF-Q8";
        pane.TrailerMark = () => "◕";
        pane.Show();
        Assert.EndsWith("idle" + new string(' ', 36) + "Qwen3.8-27B-Uncensored-HauhauCS-Aggr… ◕", Output);

        // A 50-cell overlay hint stays whole; the name takes the 25 left after the gap and the mark.
        pane.ShowOverlay(new Markup("a"), "Enter = move, rename, edit or delete · Esc = close");
        Assert.EndsWith("Enter = move, rename, edit or delete · Esc = close  Qwen3.8-27B-Uncensored-H… ◕", Output);
        pane.CloseOverlay();

        // So does a 50-cell spinner row.
        using (pane.BeginBusy("reading every file in the repository first"))
        {
            Assert.EndsWith(Theme.SpinnerFrames[0] + " reading every file in the repository first 00:00  Qwen3.8-27B-Uncensored-H… ◕", Output);
        }
    }

    [Fact]
    public void TheTrailerMark_IsDrawnInItsOwnStyle_IdleAndBusy()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Trailer = () => "llama";
        pane.TrailerMark = () => "◕";
        pane.Show();

        // The name rides the hint's colour; the mark opens its own right before the glyph.
        string mark = Sgr(Theme.Tertiary);
        string hint = Sgr(Theme.Dim);
        Assert.Contains(mark + "◕", Output);
        Assert.DoesNotContain(mark + "llama", Output);
        Assert.Contains(hint + "idle", Output);

        int at = Output.Length;
        using (pane.BeginBusy("thinking"))
        {
            Assert.Contains(mark + "◕", Output[at..]);
            Assert.DoesNotContain(mark + "llama", Output[at..]);
        }
    }

    /// <summary>The truecolor foreground sequence Spectre writes for <paramref name="color"/>.</summary>
    private static string Sgr(Color color) => $"\e[38;2;{color.R};{color.G};{color.B}m";

    [Fact]
    public void TheTrailerMark_ChangeIsPickedUpOnTheTick()
    {
        string mark = "";
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Trailer = () => "llama";
        pane.TrailerMark = () => mark;
        pane.Show();
        Assert.EndsWith("idle" + new string(' ', 30) + "llama", Output);

        mark = "◕";
        _time.Advance(ScreenPane.Tick);
        Assert.EndsWith("idle" + new string(' ', 28) + "llama ◕", Output);

        int length = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(length, Output.Length);

        mark = "";
        _time.Advance(ScreenPane.Tick);
        Assert.EndsWith("idle" + new string(' ', 30) + "llama", Output);
    }

    [Fact]
    public void TheTrailerAndItsMark_CollapseForTheHint_OnANarrowRow()
    {
        _console.Profile.Width = 12;
        using var pane = Pane();
        pane.Hint = () => "a very long hint";
        pane.Trailer = () => "qwen3-30b-a3b";
        pane.TrailerMark = () => "◕";
        pane.Show();

        // 11 cells and a 16-cell hint (later on 2026-10-12): the name collapses with its mark, the hint cut alone.
        Assert.EndsWith("a very lon…", Output);

        using (pane.BeginBusy("thinking"))
        {
            Assert.EndsWith(Theme.SpinnerFrames[0] + " thinking…", Output);   // " thinking 00:00" cut alone, no name beside it
        }

        // Room for both: the name whole and its mark.
        _console.Profile.Width = 40;
        pane.RefreshHint();
        Assert.EndsWith("a very long hint" + new string(' ', 8) + "qwen3-30b-a3b ◕", Output);
    }

    [Fact]
    public void TheTrailer_ChangeIsPickedUpOnTheTick()
    {
        string trailer = "llama (none)";
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Trailer = () => trailer;
        pane.Show();
        Assert.EndsWith("idle" + new string(' ', 23) + "llama (none)", Output);

        trailer = "llama (high)";
        _time.Advance(ScreenPane.Tick);
        Assert.EndsWith("idle" + new string(' ', 23) + "llama (high)", Output);

        // Nothing drawn on an unchanged tick.
        int length = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(length, Output.Length);

        // And gone with the trailer (the row redrawn in place: no padding after the hint).
        trailer = "";
        pane.RefreshHint();
        Assert.EndsWith("llama (high)idle", Output);
    }

    [Fact]
    public void TheTrailer_IsCutToHalfTheRow_AndCollapsesForTheHint()
    {
        _console.Profile.Width = 12;
        using var pane = Pane();
        pane.Hint = () => "a very long hint";
        pane.Trailer = () => "qwen3-30b-a3b (high)";
        pane.Show();

        // 11 cells (later on 2026-10-12): no room for the name after the hint, so it goes, and the hint is cut alone.
        Assert.EndsWith("a very lon…", Output);

        using (pane.BeginBusy("thinking"))
        {
            Assert.EndsWith(Theme.SpinnerFrames[0] + " thinking…", Output);   // " thinking 00:00" cut alone, no name beside it
        }

        // 39 cells: the name at most half, 19.
        _console.Profile.Width = 40;
        pane.RefreshHint();
        Assert.EndsWith("a very long hint" + new string(' ', 4) + "qwen3-30b-a3b (high)"[..18] + "…", Output);
    }

    // ── Resize ──────────────────────────────────────────────────────────────

    [Fact]
    public void ATallerWindow_RepadsOnTheNextTick()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("hello" + Environment.NewLine));
        Assert.Equal(5, pane.Padding);

        _console.Profile.Height = 14;
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);

        Assert.Equal(9, pane.Padding);
        // The lift, then the climb to the top row and one erase (2026-11-02, review P8-7: a moved pin, the lift erased first too).
        Assert.StartsWith("\e[?2026h\e[?25l\e[6A\e[40D\e[14A\e[40D\e[J", Output[mark..]);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(Output[mark..], @"\e\[J"));
        Assert.Contains(new string('\n', 9) + Rule(40) + "\n", Strip(Output[mark..]));
    }

    [Fact]
    public void AShorterWindow_ClampsTheFlowRow()
    {
        using var pane = Pane();
        pane.Show();
        for (int i = 0; i < 8; i++)
        {
            pane.Write(new Markup("x" + Environment.NewLine));
        }

        Assert.Equal(6, pane.FlowRow);
        _console.Profile.Height = 5;
        _time.Advance(ScreenPane.Tick);

        Assert.Equal(1, pane.FlowRow);
        Assert.Equal(0, pane.Padding);
    }

    /// <summary>
    /// A draw at the new size before the tick (2026-10-29, the user's report: after a resize the banner and the transcript stayed
    /// as the terminal left them): a flow write, or a key that grows the input, lands after the window changed but before the
    /// tick saw it. The tick still erases from the top and writes the store's tail back, and its log names the size the
    /// screen was built at.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AResize_DrawnFirst_IsStillRebuiltOnTheTick(bool key)
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.BeginInput();
        pane.Write(new Markup("hello" + Environment.NewLine));
        pane.Write(new Markup("world" + Environment.NewLine));

        _console.Profile.Width = 30;
        if (key)
        {
            pane.ShowInput(new string('x', 40), 40);   // two input rows at 30 wide: a draw at the new size
        }
        else
        {
            pane.Write(new Markup("again" + Environment.NewLine));   // a flow write draws the pane at 30 wide
        }

        var lines = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { if (e.Message.StartsWith("Resized ", StringComparison.Ordinal)) lines.Add(e.Message); };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        int mark = Output.Length;
        try
        {
            _time.Advance(ScreenPane.Tick);
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        Assert.Equal([ScreenPane.ResizedLogLine(40, 10, 30, 10)], lines);
        Assert.Contains("\e[10A\e[30D\e[J", Output[mark..]);   // climbed to the top row, then erased (2026-11-02, review P8-4: a bare \e[J was the lift's own)
        Assert.Contains("hello\nworld\n" + (key ? "" : "again\n"), Strip(Output[mark..]));        // the store's tail written back

        // Rebuilt once: the next tick at the same size leaves the screen alone.
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(mark, Output.Length);
    }

    /// <summary>What the store may render again (2026-10-29): Spectre's pure widgets and containers, and the types marked <see cref="IReflowable"/> — nothing else.</summary>
    [Fact]
    public void Reflowable_IsSpectresPureWidgets_AndTheMarkedTypes()
    {
        IRenderable[] yes =
        [
            new Markup("x"), new Text("x"), new Paragraph("x"), new Spectre.Console.Rule(), new Grid(), new Table(), new Panel("x"),
            new Rows(new Text("x")), new Padder(new Text("x")), new WidthMarkup(_ => "x"), new SentLineView("x", ""),
        ];
        Assert.All(yes, renderable => Assert.True(ScreenPane.Reflowable(renderable), renderable.GetType().Name));
        Assert.False(ScreenPane.Reflowable(new ReplyBlock("x", glyph: true)));
        Assert.False(ScreenPane.Reflowable(new CenteredPicture(new ImageThumbnail(1, 1, [Color.Red]), 1)));
        Assert.False(ScreenPane.Reflowable(new ThinkingBlock("x")));
    }

    /// <summary>The store's rows as text (<see cref="ScreenPane.TranscriptRows"/>), each without its trailing blanks.</summary>
    private static string[] RowTexts(ScreenPane pane) => pane.TranscriptRows().Select(row => TextFind.LineText(row).TrimEnd()).ToArray();

    /// <summary>
    /// A width-fitted line (<see cref="WidthMarkup"/>: the banner's rule, the <c>/new</c> divider; 2026-10-29) spans the window after
    /// a resize, narrower with no stub on a row of its own, wider to the new edge — on the screen the tick rebuilds and in the store.
    /// </summary>
    [Fact]
    public void AWidthFittedLine_SpansTheNewWidth_AfterAResize_BothWays()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new WidthMarkup(width => new string('=', width)));
        pane.Write(new Markup("after" + Environment.NewLine));

        _console.Profile.Width = 30;
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(new string('=', 30) + "\nafter\n", Strip(Output[mark..]));
        Assert.Equal([new string('=', 30), "after"], RowTexts(pane));

        _console.Profile.Width = 50;
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Contains(new string('=', 50) + "\nafter\n", Strip(Output[mark..]));
        Assert.Equal([new string('=', 50), "after"], RowTexts(pane));
    }

    /// <summary>
    /// A <c>MarkupLine</c> notice and a sent line are laid out again at a narrower width (2026-10-29): every word whole on a row —
    /// the old cut by the character broke <c>charlie</c> at 20 cells.
    /// </summary>
    [Fact]
    public void ANoticeAndASentLine_WrapAtWords_AfterANarrowerResize()
    {
        const string words = "alphabet bravo charlie delta echo foxtrot";
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.MarkupLine(words);
        pane.BeginInput();
        pane.CommitInput(words);

        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);
        var rows = RowTexts(pane);
        Assert.True(rows.Length >= 6, string.Join("|", rows));
        Assert.All(words.Split(' '), word => Assert.Equal(2, rows.Count(row => row.Split(' ').Contains(word))));
        Assert.All(rows, row => Assert.True(TextCells.Width(row) <= 20, row));
    }

    /// <summary>Twelve lines of 32 cells: one row each at 40 cells, two at 20 (<c>line 05 aaaa bbbb</c> over <c>cccc dddd eeee</c>).</summary>
    private ScreenPane LongLines()
    {
        var pane = Pane();
        pane.Open();
        pane.Show();
        for (int i = 1; i <= 12; i++)
        {
            pane.Write(new Markup($"line {i:00} aaaa bbbb cccc dddd eeee" + Environment.NewLine));
        }

        return pane;
    }

    /// <summary>A resize while scrolled keeps the same text at the region's top (2026-10-29): the anchor follows its line's rows.</summary>
    [Fact]
    public void AResize_WhileScrolled_KeepsTheSameTextAtTheTop()
    {
        _console.EmitAnsiSequences();
        using var pane = LongLines();
        pane.ScrollBy(-100);
        pane.ScrollBy(4);
        Assert.Equal(4, pane.ScrollTop);   // line 05

        _console.Profile.Width = 20;
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(8, pane.ScrollTop);   // lines 01–04 take two rows each now
        Assert.StartsWith("line 05", RowTexts(pane)[pane.ScrollTop]);
        Assert.Contains("line 05 aaaa bbbb \ncccc dddd eeee\nline 06", Strip(Output[mark..]));   // Spectre's wrap keeps the space it broke at
    }

    /// <summary>A flow write is the first call at the new width, before the tick (2026-10-29): the store moves the anchor itself (Relaid).</summary>
    [Fact]
    public void AFlowWrite_AtTheNewWidth_BeforeTheTick_StillMovesTheAnchor()
    {
        using var pane = LongLines();
        pane.ScrollBy(-100);
        pane.ScrollBy(4);

        _console.Profile.Width = 20;
        pane.Write(new Markup("new" + Environment.NewLine));
        Assert.Equal(8, pane.ScrollTop);
        Assert.StartsWith("line 05", RowTexts(pane)[pane.ScrollTop]);
    }

    /// <summary>
    /// The find's match moves to an earlier row of its own line on a wider window (2026-10-29): the find is on it still, by the row and
    /// the character it starts at now.
    /// </summary>
    [Fact]
    public void AFindMatch_ThatMovesUpItsLine_OnAWiderWindow_IsStillTheOneMarked()
    {
        _console.Profile.Width = 20;
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new Markup("first" + Environment.NewLine));
        pane.Write(new Markup("aaaa bbbb cccc dddd target" + Environment.NewLine));
        Assert.Equal(["first", "aaaa bbbb cccc dddd", "target"], RowTexts(pane));
        pane.TranscriptRows(out int version, out _);
        pane.ShowFind("target", 2, 0, version);

        _console.Profile.Width = 40;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(["first", "aaaa bbbb cccc dddd target"], RowTexts(pane));
        Assert.Equal(new TextFind.Hit(1, 20), pane.FindPlace);
    }

    /// <summary>The open last line joined after a resize (2026-10-29): it was cut exactly, so the screen and the store agree once the next write joins it.</summary>
    [Fact]
    public void AnOpenLine_JoinedAfterAResize_MatchesTheStore()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new Markup("first" + Environment.NewLine));
        pane.Write(new Markup("abc"));

        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);
        pane.Write(new Markup("def" + Environment.NewLine));
        Assert.Equal(["first", "abcdef"], RowTexts(pane));
        Assert.Equal(2, pane.FlowRow);
    }

    /// <summary>Throws narrower than 30 cells: a write that cannot be laid out at a small width.</summary>
    private sealed class Fussy : IRenderable, IReflowable
    {
        public Measurement Measure(RenderOptions options, int maxWidth) => new(1, maxWidth);

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) =>
            maxWidth < 30 ? throw new InvalidOperationException("too narrow") : [new Segment(maxWidth > 50 ? "fussy wide" : "fussy line"), Segment.LineBreak];
    }

    /// <summary>A re-render that throws on the tick is logged and its write wraps its own segments from then on (2026-10-29): nothing escapes the timer.</summary>
    [Fact]
    public void ARenderThatThrows_OnAResize_IsLogged_AndTheLineWrapsItsOwn()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new Fussy());

        var lines = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { if (e.Category == ScreenPane.Category) lines.Add(e.Message); };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        try
        {
            _console.Profile.Width = 20;
            _time.Advance(ScreenPane.Tick);
            _console.Profile.Width = 60;
            _time.Advance(ScreenPane.Tick);
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        Assert.Contains(ScreenPane.RenderFailedLogLine(20, "InvalidOperationException: too narrow"), lines);
        Assert.Contains(lines, line => line.StartsWith("Relaid at 20 cells: 0 writes rendered again in ", StringComparison.Ordinal));
        Assert.Equal(["fussy line"], RowTexts(pane));   // dropped for good: at 60 a render would say "fussy wide" (the resize review, R67)
    }

    /// <summary>
    /// A long reply streaming through a narrower and then a wider resize (2026-10-29, the user's pick): its top rows were committed
    /// at one width and counted against a layout at another — narrower repeated lines, wider lost them. Since the resize review the
    /// reply keeps the width of its first commit: every word shows exactly once and in order, and the blank row between two paragraphs is kept.
    /// </summary>
    [Fact]
    public void ALongReply_StreamingThroughResizes_LosesNothing_RepeatsNothing()
    {
        static string Paragraph(int p) => string.Join(" ", Enumerable.Range(1, 12).Select(w => $"p{p}w{w:00}"));
        static string Reply(int paragraphs) => string.Join("\n\n", Enumerable.Range(1, paragraphs).Select(Paragraph));

        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.SetLive(new ReplyBlock(Reply(3), glyph: true));
        _time.Advance(ScreenPane.Tick);
        Assert.True(pane.LiveCommitted > 0);

        _console.Profile.Width = 30;
        pane.SetLive(new ReplyBlock(Reply(5), glyph: true));
        _time.Advance(ScreenPane.Tick);
        _console.Profile.Width = 55;
        pane.SetLive(new ReplyBlock(Reply(7), glyph: true));
        _time.Advance(ScreenPane.Tick);
        pane.SetLive(new ReplyBlock(Reply(8), glyph: true));
        pane.CommitLive();

        var rows = RowTexts(pane);
        var words = rows.SelectMany(row => row.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(word => word.StartsWith('p')).ToList();
        var expected = Enumerable.Range(1, 8).SelectMany(p => Paragraph(p).Split(' ')).ToList();
        Assert.Equal(expected, words);   // each once, in order
        for (int p = 1; p < 8; p++)
        {
            int last = Array.FindLastIndex(rows, row => row.Contains($"p{p}w12", StringComparison.Ordinal));
            int next = Array.FindIndex(rows, row => row.Contains($"p{p + 1}w01", StringComparison.Ordinal));
            Assert.True(next > last + 1 && rows[(last + 1)..next].Any(row => row.Length == 0), string.Join("|", rows));
        }
    }

    // ── The resize review (2026-10-29) ──────────────────────────────────────

    /// <summary>Built at A, drawn at B before the tick, back at A (R1): the screen holds B's rows, so the tick still rebuilds.</summary>
    [Fact]
    public void AResize_AndBack_BeforeTheTick_IsStillRebuilt()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("hello" + Environment.NewLine));
        _console.Profile.Width = 30;
        pane.Write(new Markup("world" + Environment.NewLine));   // drawn at 30
        _console.Profile.Width = 40;
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Contains("\e[10A\e[40D\e[J", Output[mark..]);   // climbed to the top row, then erased (2026-11-02, review P8-4)
        Assert.Contains("hello\nworld\n", Strip(Output[mark..]));
    }

    /// <summary>One long write scrolled into its middle (R22): its text stays at the region's top narrower and wider, by its anchor.</summary>
    [Fact]
    public void AResize_InTheMiddleOfALongWrite_KeepsItsTextAtTheTop()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new Markup(string.Join("\n", Enumerable.Range(1, 30).Select(i => $"row {i:00} aaaa bbbb cccc dddd eeee")) + Environment.NewLine));
        pane.ScrollBy(-100);
        pane.ScrollBy(15);
        Assert.StartsWith("row 16", RowTexts(pane)[pane.ScrollTop]);

        foreach (int width in (int[])[20, 33, 40])
        {
            _console.Profile.Width = width;
            _time.Advance(ScreenPane.Tick);
            Assert.StartsWith("row 16", RowTexts(pane)[pane.ScrollTop]);
        }
    }

    /// <summary>A find near the region's foot pushed out of it by a narrowing (R63): the region follows it.</summary>
    [Fact]
    public void AFind_PushedOutOfTheRegion_ByANarrowing_IsShownAgain()
    {
        using var pane = LongLines();
        pane.TranscriptRows(out int version, out _);
        pane.ShowFind("line 12", 11, 0, version);
        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);
        var place = pane.FindPlace;
        Assert.StartsWith("line 12", RowTexts(pane)[place.Line]);
        Assert.Equal(0, place.Start);
        Assert.InRange(place.Line - pane.ScrollTop, 0, 5);
    }

    /// <summary>Rows read before a re-layout (R64): the find they name is refused, the pane's own place kept, and rows read after are shown.</summary>
    [Fact]
    public void ShowFind_WithAStaleVersion_IsRefused_AndTheFreshOneIsShown()
    {
        using var pane = LongLines();
        pane.TranscriptRows(out int version, out _);
        pane.ShowFind("line 06", 5, 0, version);
        var stale = pane.TranscriptRows(out version, out var place);
        Assert.Equal(new TextFind.Hit(5, 0), place);

        _console.Profile.Width = 20;
        Assert.False(pane.ShowFind("line 05", 4, 0, version));
        Assert.Equal(new TextFind.Hit(10, 0), pane.FindPlace);   // "line 06" where it is now, two rows a line

        var rows = pane.TranscriptRows(out version, out place);
        Assert.Equal(new TextFind.Hit(10, 0), place);
        Assert.True(pane.ShowFind("line 05", 8, 0, version));
        Assert.StartsWith("line 05", TextFind.LineText(rows[pane.FindPlace.Line]));
        Assert.NotEqual(stale.Count, rows.Count);
    }

    /// <summary>
    /// Writes a re-layout left wrapped for want of time (R4, R25): rendered at the new width on the ticks after, at least one each,
    /// with the pane's own clock never running the budget out by itself.
    /// </summary>
    [Fact]
    public void Writes_PastTheRenderBudget_AreRenderedOnTheTicksAfter()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new WidthMarkup(width => new string('=', width)));
        pane.Write(new WidthMarkup(width => new string('+', width)));
        pane.RenderBudget = TimeSpan.Zero;

        _console.Profile.Width = 30;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal([new string('=', 30), new string('=', 10), new string('+', 30), new string('+', 10)], RowTexts(pane));
        _time.Advance(ScreenPane.Tick);
        _time.Advance(ScreenPane.Tick);
        Assert.Equal([new string('=', 30), new string('+', 30)], RowTexts(pane));
    }

    /// <summary>A container written under one palette (R10): not rendered again under another, wrapped meanwhile, and rendered once it is back.</summary>
    [Fact]
    public void AContainer_UnderAnotherPalette_IsRenderedAgain_OnceItsPaletteIsBack()
    {
        using var theme = new ThemeScope();
        using var pane = Pane();
        pane.Open();
        pane.Show();
        var grid = new Grid().AddColumn().AddColumn();
        grid.AddRow(new Text("left"), new Text("one two three four five six"));
        pane.Write(grid);

        Theme.Use(ShippedThemes.Netrunner);
        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);
        _time.Advance(ScreenPane.Tick);
        var wrapped = pane.TranscriptRows().Select(TextFind.LineText).ToArray();
        Assert.False(wrapped[1].StartsWith(' '), string.Join("|", wrapped));   // the written row cut at its words

        Theme.Use(ShippedThemes.Synthwave);
        _time.Advance(ScreenPane.Tick);
        var rendered = pane.TranscriptRows().Select(TextFind.LineText).ToArray();
        Assert.True(rendered[1].StartsWith(' '), string.Join("|", rendered));   // the grid's own layout: under its second column
    }

    /// <summary>A picture's open last row laid out narrower than written (R32): text written next starts a row of its own, on the screen and in the store.</summary>
    [Fact]
    public void Text_AfterANarrowedPicturesOpenRow_StartsARowOfItsOwn()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        var picture = new CenteredPicture(new ImageThumbnail(4, 4, Enumerable.Repeat(Color.Red, 16).ToArray()), 9);
        pane.WritePictures(picture);
        int pictureRows = RowTexts(pane).Length;

        _console.Profile.Width = 5;   // the picture's centered rows narrowed; "after" fits
        _time.Advance(ScreenPane.Tick);
        pane.Write(new Markup("after" + Environment.NewLine));
        var rows = RowTexts(pane);
        Assert.Equal("after", rows[^1]);
        Assert.Equal(pictureRows + 1, rows.Length);
    }

    /// <summary>The splash's refit puts lines back write by write with the width each was written at (R2, R20): narrower, they wrap as written.</summary>
    [Fact]
    public void Rewrite_PutsEachWriteBack_WithItsWidth()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        var mark = pane.StoreMark;
        pane.MarkupLine("alpha bravo charlie delta echo foxtrot golf");
        pane.Write(new Markup("plain" + Environment.NewLine));
        var copied = pane.LinesSince(mark)!;
        Assert.Equal([40, 40], copied.Chunks.Select(chunk => chunk.Born));

        pane.Clear(home: true);
        pane.Rewrite(copied);
        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);
        var rows = RowTexts(pane);
        Assert.All(rows, row => Assert.True(row.Length <= 20, row));
        Assert.Equal("plain", rows[^1]);
    }

    // ── The welcome splash fitted again on a resize (2026-12-26) ────────────

    /// <summary>A drag is told once, when the size holds; one a draw took ahead of the tick is told too; a batch or an overlay holds it back.</summary>
    [Fact]
    public void WindowSettled_IsToldOnce_WhenTheSizeHolds_AndNothingHoldsThePane()
    {
        using var pane = Pane();
        int told = 0;
        pane.WindowSettled = () => told++;
        pane.Open();
        pane.Show();
        _time.Advance(ScreenPane.Tick * 3);
        Assert.Equal(0, told);

        for (int width = 39; width >= 35; width--)
        {
            _console.Profile.Width = width;
            _time.Advance(ScreenPane.Tick);
        }

        Assert.Equal(0, told);   // the drag still moves
        _time.Advance(ScreenPane.Tick * 5);
        Assert.Equal(1, told);

        _console.Profile.Width = 30;
        pane.Clear(home: true);   // built at the new size before any tick saw it
        pane.Show();
        _time.Advance(ScreenPane.Tick * 3);
        Assert.Equal(2, told);

        _console.Profile.Width = 32;
        using (pane.Batch())
        {
            _time.Advance(ScreenPane.Tick * 3);
            Assert.Equal(2, told);
        }

        _time.Advance(ScreenPane.Tick);
        Assert.Equal(3, told);
    }

    /// <summary>The splash's blank rows hold no picture, the rows under them do, and its last row is ended: the next line is its own.</summary>
    [Fact]
    public void ACenteredPicture_WithRowsAbove_TagsOnlyItsOwn_AndEndsItsLastRow()
    {
        var store = new Scrollback();
        var picture = new CenteredPicture(new ImageThumbnail(4, 4, Enumerable.Repeat(Color.Red, 16).ToArray()), 9, above: 2, closed: true);
        var segments = ((IRenderable)picture).Render(RenderOptions.Create(_console, _console.Profile.Capabilities), 40).ToList();
        store.Append(segments, 40, member: false, picture.Spans);
        int rows = store.Rows(40).Count;
        Assert.False(store.LastLineOpen);
        Assert.Equal(rows, picture.Spans.Count);
        Assert.Equal([null, null], new[] { store.PictureAt(0, 20), store.PictureAt(1, 20) });
        Assert.All(Enumerable.Range(2, rows - 2), row => Assert.Equal(9, store.PictureAt(row, 20)));
    }

    /// <summary>The lines around a picture are copied apart; one with a copy of its own (the shell doctor's) refuses, as it would lose it.</summary>
    [Fact]
    public void TryCopyAround_CopiesBothSides_AndRefusesALineWithItsOwnCopy()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new Markup("above" + Environment.NewLine));
        var start = pane.StoreMark;
        pane.WritePictures(new CenteredPicture(new ImageThumbnail(4, 4, Enumerable.Repeat(Color.Red, 16).ToArray()), 9, above: 1, closed: true));
        var end = pane.StoreMark;
        Assert.True(pane.TryCopyAround(start, end, out var above, out var under));
        Assert.Equal(1, above!.Rows);
        Assert.Null(under);

        pane.Write(new Markup("under" + Environment.NewLine));
        Assert.True(pane.TryCopyAround(start, end, out _, out under));
        Assert.Equal(1, under!.Rows);
        pane.MarkLastLineRowCopy("under");
        Assert.False(pane.TryCopyAround(start, end, out _, out _));
        Assert.False(pane.TryCopyAround(end, end, out _, out _));   // a picture above
    }

    // ── The review of 2026-10-30 ────────────────────────────────────────────

    /// <summary>
    /// The flow rows the plain output since <paramref name="mark"/> draws at <paramref name="width"/>, by the terminal's deferred wrap, on from
    /// <paramref name="lead"/> (the text already on the cursor's row), up to the pane's rule, the padding's blank rows left off: what the
    /// screen shows of a write, held against the store's rows (2026-10-30, review F24/F25/F109/F112).
    /// </summary>
    private List<string> Drawn(int mark, int width, string lead = "")
    {
        var rows = new List<string>();
        var row = new System.Text.StringBuilder(lead);
        int col = TextCells.Width(lead);
        bool full = col >= width;
        string text = Strip(Output[mark..]);
        for (int i = 0; i < text.Length;)
        {
            if (text[i] is '\n' or '\r')
            {
                if (text[i] == '\n')
                {
                    rows.Add(row.ToString());
                    row.Clear();
                    col = 0;
                    full = false;
                }

                i++;
                continue;
            }

            int cells = TextCells.ElementWidth(text, i, out int length);
            length = Math.Max(1, length);
            if (full || col + cells > width)
            {
                rows.Add(row.ToString());
                row.Clear();
                col = 0;
            }

            row.Append(text, i, length);
            col += cells;
            full = col >= width;
            i += length;
        }

        rows.Add(row.ToString());
        int rule = rows.FindIndex(r => r.StartsWith(new string(ScreenPane.RuleGlyph, 3), StringComparison.Ordinal));
        if (rule >= 0)
        {
            rows.RemoveRange(rule, rows.Count - rule);
        }

        while (rows.Count > 0 && rows[^1].Trim().Length == 0)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        return rows.Select(r => r.TrimEnd()).ToList();
    }

    /// <summary>A 4×4 red picture, centered: two rows.</summary>
    private static CenteredPicture Red(int id) => new(new ImageThumbnail(4, 4, Enumerable.Repeat(Color.Red, 16).ToArray()), id);

    /// <summary>A picture that narrows the window while it renders: a resize between a write's render and its emit (F25).</summary>
    private sealed class NarrowingPicture(CenteredPicture inner, Action narrow) : IRenderable, IPictureLayout
    {
        public IReadOnlyList<IReadOnlyList<PictureSpan>> Spans => inner.Spans;

        public Measurement Measure(RenderOptions options, int maxWidth) => inner.Measure(options, maxWidth);

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
        {
            var segments = inner.Render(options, maxWidth).ToList();
            narrow();
            return segments;
        }
    }

    /// <summary>A write the window narrowed under while it rendered (F25): a picture, drawn as the store lays it out, one row a line.</summary>
    [Fact]
    public void APicture_TheWindowNarrowedUnderAsItRendered_IsDrawnAsTheStoreLaysItOut()
    {
        _console.Profile.Capabilities.Unicode = true;
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new Markup("first" + Environment.NewLine));
        int mark = Output.Length;
        pane.WritePictures(new NarrowingPicture(Red(9), () => _console.Profile.Width = 20));

        var drawn = Drawn(mark, 20);
        Assert.Equal(2, drawn.Count);
        Assert.Equal(RowTexts(pane)[^2..], drawn);
    }

    /// <summary>
    /// A picture after a narrowed picture's open row (F109): the break that ends that row carries none of the new picture's spans, so each
    /// picture's rows still name it.
    /// </summary>
    [Fact]
    public void APicture_AfterANarrowedPicturesOpenRow_LeavesThatRowItsOwn()
    {
        _console.Profile.Capabilities.Unicode = true;
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.WritePictures(Red(9));
        _console.Profile.Width = 8;
        _time.Advance(ScreenPane.Tick);
        pane.WritePictures(Red(7));

        var ids = Enumerable.Range(0, 120).Select(y => pane.PictureAt(2, y)).Where(id => id is not null).ToList();
        Assert.Equal([9, 9, 7, 7], ids);
    }

    /// <summary>A write whose head row folds once its run is over (an edit's diff's shape).</summary>
    private sealed class Folding(string text) : IRenderable, IFoldLayout
    {
        public FoldLayout? Fold => new(0, 1, 3, new Markup("folded"), new Markup("unfolded"));

        public Measurement Measure(RenderOptions options, int maxWidth) => new(1, maxWidth);

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => ((IRenderable)new Markup(text)).Render(options, maxWidth);
    }

    /// <summary>A diff after a narrowed picture's open row is one diff (F109): the break that ends the row is no fold of its own.</summary>
    [Fact]
    public void ADiff_AfterANarrowedPicturesOpenRow_IsOneDiff()
    {
        _console.Profile.Capabilities.Unicode = true;
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.WritePictures(Red(9));
        _console.Profile.Width = 8;
        _time.Advance(ScreenPane.Tick);
        pane.Write(new Folding("d1\nd2\nd3\n"));
        pane.Write(new Markup("after" + Environment.NewLine));

        Assert.Single(RowTexts(pane), row => row == "folded");
        Assert.Equal("after", RowTexts(pane)[^1]);
    }

    /// <summary>
    /// An open line written wider, closed after a narrowing (F112/F24): a head within one row is joined where it stands, drawn as the store
    /// lays it out, with no redraw.
    /// </summary>
    [Fact]
    public void AnOpenLine_ClosedAfterANarrowing_JoinsWhereItStands_WhenItsHeadFitsARow()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new Markup("abc"));
        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);

        int mark = Output.Length;
        pane.Write(new RawText(" def ghi jkl mnopqr stu\n"));   // raw: a Markup would wrap itself at the window first
        Assert.Equal(["abc def ghi jkl", "mnopqr stu"], RowTexts(pane));
        Assert.Equal(RowTexts(pane), Drawn(mark, 20, "abc"));
        Assert.DoesNotContain("abc", Strip(Output[mark..]));   // the head stays as drawn
    }

    /// <summary>
    /// An open line whose head took two rows, closed after a narrowing (F112): the narrower rule cuts the head elsewhere, so the flow is
    /// written again from the store once, and the screen reads as the store.
    /// </summary>
    [Fact]
    public void AnOpenLine_ClosedAfterANarrowing_IsWrittenAgain_WhenItsHeadIsCutElsewhere()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new Markup("aaaa " + new string('b', 18)));
        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);

        int mark = Output.Length;
        pane.Write(new Markup(" cc" + Environment.NewLine));
        var rows = RowTexts(pane);
        Assert.Equal(["aaaa", new string('b', 18), "cc"], rows);
        Assert.Contains(string.Join("\n", rows) + "\n", Strip(Output[mark..]));
    }

    /// <summary>A line narrowed at startup is copied for the splash's refit with its width (F26), and put back as the store lays it out.</summary>
    [Fact]
    public void LinesSince_ANarrowedLine_IsPutBackAsTheStoreLaysItOut()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        var mark = pane.StoreMark;
        pane.Write(new RawText("alpha bravo charlie delta echo foxtrot golf\n"));
        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);
        var copied = Assert.IsType<Scrollback.Copied>(pane.LinesSince(mark));
        Assert.Equal([40], copied.Chunks.Select(chunk => chunk.Born));
        var stored = RowTexts(pane);

        pane.Clear(home: true);
        int at = Output.Length;
        pane.Rewrite(copied);
        Assert.Equal(stored, RowTexts(pane));
        Assert.Equal(stored, Drawn(at, 20));
    }

    /// <summary>A write rendered again at a width is, run for run, what a first write of it there is (F19): the console's options and pipeline.</summary>
    [Fact]
    public void AWriteRenderedAgain_IsRunForRunAFirstWriteThere()
    {
        const string markup = "[red]ab[/][red]cd[/] ef";
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new Markup(markup + Environment.NewLine));
        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);

        using var other = new TestConsole().Interactive();
        other.Profile.Width = 20;
        other.Profile.Height = 10;
        using var fresh = new ScreenPane(other, new ScreenGeometry(() => null, () => null), _time);
        fresh.Open();
        fresh.Show();
        fresh.Write(new Markup(markup + Environment.NewLine));

        static string Runs(IReadOnlyList<SegmentLine> rows) => string.Join("|", rows.SelectMany(row => row.Select(s => s.Text + "@" + s.Style.Foreground.ToMarkup())));
        Assert.Equal(Runs(fresh.TranscriptRows()), Runs(pane.TranscriptRows()));
    }

    /// <summary>A titled overlay's held height taken at another height (F29): built at 10, drawn at 40, built at 10 again — the hold starts afresh.</summary>
    [Fact]
    public void TheHeldHeight_TakenAtAnotherHeight_StartsAfresh_WhenBuiltAgain()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.ShowOverlay(TallOverlay(), "hint", close: true);
        _console.Profile.Height = 40;
        pane.Write(new Markup("drawn at 40" + Environment.NewLine));
        Assert.True(pane.HeldFloor > 10, pane.HeldFloor.ToString(CultureInfo.InvariantCulture));

        _console.Profile.Height = 10;
        _time.Advance(ScreenPane.Tick);
        Assert.InRange(pane.HeldFloor, 0, 10);
    }

    /// <summary>
    /// A find in a store a narrowing doubles past the cap (F113's case; a moved pin since 2026-11-02, review P7-2): the cap counts rows where
    /// a line is not narrowed, so the narrowing drops no line, and the match stays on its text. A match whose line a trim did take is no
    /// current match (F113: never row 0) — <see cref="AnAppendThatTrimsTheFront_MovesTheFindsMatch"/> holds the trim's side.
    /// </summary>
    [Fact]
    public void AFind_InAStoreANarrowingDoubles_KeepsItsLine()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new RawText(string.Concat(Enumerable.Range(0, 6000).Select(i => "row " + i.ToString("0000", CultureInfo.InvariantCulture) + " aaaa bbbb cccc dddd eeee\n"))));
        var rows = pane.TranscriptRows(out int version, out _);
        Assert.Equal(6000, rows.Count);
        Assert.True(pane.ShowFind("row 0000", 0, 0, version));

        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);
        rows = pane.TranscriptRows(out _, out var place);
        Assert.True(rows.Count > Scrollback.MaxRows);   // the rows past the cap while narrow, every line kept
        Assert.Equal(new TextFind.Hit(0, 0), place);
        Assert.StartsWith("row 0000", TextFind.LineText(rows[0]), StringComparison.Ordinal);

        _console.Profile.Width = 40;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(6000, pane.TranscriptRows().Count);   // wider again: nothing went
    }

    /// <summary>A write rendered again above the screen's rows (F32): laid out at the new width with no draw.</summary>
    [Fact]
    public void AWriteRenderedAgain_AboveTheScreen_IsNotDrawn()
    {
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Write(new WidthMarkup(width => new string('=', width)));
        for (int i = 1; i <= 12; i++)
        {
            pane.Write(new RawText("line " + i.ToString(CultureInfo.InvariantCulture) + "\n"));
        }

        pane.RenderBudget = TimeSpan.Zero;
        _console.Profile.Width = 30;
        _time.Advance(ScreenPane.Tick);   // rebuilt, the rule wrapped for want of time
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);   // rendered again, far above the screen
        Assert.Equal(new string('=', 30), RowTexts(pane)[0]);
        Assert.Equal(mark, Output.Length);
    }

    /// <summary>A width-fitted line parses its markup once for a measure and a render (F71), and a new text at the same width is the one rendered.</summary>
    [Fact]
    public void AWidthFittedLine_ParsesOncePerText()
    {
        char fill = '=';
        var line = new WidthMarkup(width => new string(fill, width));
        var options = RenderOptions.Create(_console, _console.Profile.Capabilities);
        ((IRenderable)line).Measure(options, 10);
        ((IRenderable)line).Render(options, 10).ToList();
        Assert.Equal(1, line.Parses);

        fill = '+';
        var text = string.Concat(((IRenderable)line).Render(options, 10).Where(s => !s.IsLineBreak).Select(s => s.Text));
        Assert.Equal(new string('+', 10), text);
        Assert.Equal(2, line.Parses);
    }

    // ── The alternate buffer and the scroll ─────────────────────────────────

    [WindowsFact]
    public void Open_EntersTheAlternateBuffer_Close_LeavesIt_Once()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Open();
        Assert.Equal("\e[?1049h\e[?1007l", Output);
        pane.Open();
        Assert.Equal("\e[?1049h\e[?1007l", Output);   // already in it

        pane.Show();
        int mark = Output.Length;
        pane.Close();
        Assert.EndsWith("\e[?1007h\e[?1049l", Output);
        Assert.Contains("\r\n", Output[mark..]);       // the cursor under the pane first, as before

        mark = Output.Length;
        pane.Close();
        pane.Dispose();
        Assert.Equal(mark, Output.Length);              // left once
    }

    /// <summary>The Unix twin of <see cref="Open_EntersTheAlternateBuffer_Close_LeavesIt_Once"/> (2026-10-06, the macOS build): a newline is <c>\n</c> there, the terminal returning the carriage itself.</summary>
    [UnixFact]
    public void Open_EntersTheAlternateBuffer_Close_LeavesIt_Once_Unix()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Open();
        Assert.Equal("\e[?1049h\e[?1007l", Output);
        pane.Open();
        Assert.Equal("\e[?1049h\e[?1007l", Output);   // already in it

        pane.Show();
        int mark = Output.Length;
        pane.Close();
        Assert.EndsWith("\e[?1007h\e[?1049l", Output);
        Assert.Contains("\n", Output[mark..]);       // the cursor under the pane first, as before

        mark = Output.Length;
        pane.Close();
        pane.Dispose();
        Assert.Equal(mark, Output.Length);              // left once
    }

    [Fact]
    public void Dispose_WithoutAClose_LeavesTheAlternateBuffer()
    {
        _console.EmitAnsiSequences();
        var pane = Pane();
        pane.Open();
        pane.Dispose();
        Assert.EndsWith("\e[?1007h\e[?1049l", Output);
    }

    /// <summary>
    /// Themed background (2026-10-03): the page's colour set (OSC 11) as the buffer is entered, again on a frame only when
    /// the answer changes, given back (OSC 111) on a null and before the buffer is left.
    /// </summary>
    [Fact]
    public void PageBackground_IsSetOnOpen_FollowsAChange_AndIsGivenBackOnClose()
    {
        _console.EmitAnsiSequences();
        Color? page = new Color(0x0D, 0x02, 0x21);
        using var pane = Pane();
        pane.PageBackground = () => page;
        pane.Open();
        Assert.Equal("\e[?1049h\e[?1007l\e]11;rgb:0d/02/21\e\\", Output);

        pane.Show();
        Assert.Equal(1, Count(Output, "\e]11;"));   // a frame with the same answer writes nothing

        page = new Color(0xFF, 0xFF, 0xFF);
        pane.WriteLine("x");
        Assert.Contains("\e[?2026h\e]11;rgb:ff/ff/ff\e\\", Output);

        page = null;
        pane.WriteLine("x");
        Assert.Equal(1, Count(Output, ScreenPane.PageBackgroundResetSequence));

        page = new Color(0x10, 0x20, 0x30);
        pane.WriteLine("x");
        pane.Close();
        Assert.EndsWith(ScreenPane.PageBackgroundResetSequence + "\e[?1007h\e[?1049l", Output);
        Assert.Equal(2, Count(Output, ScreenPane.PageBackgroundResetSequence));
    }

    /// <summary>
    /// The text and cursor colour (2026-11-16, the daylight themes): set after the page's (OSC 10 and 12) while the screen answers one, given
    /// back (OSC 110 and 112) when it turns null — a switch to a dark theme — and before the background's as the buffer is left.
    /// </summary>
    [Fact]
    public void PageText_IsSetAfterTheBackground_GivenBackOnNull_AndBeforeTheBackgroundOnClose()
    {
        _console.EmitAnsiSequences();
        Color? text = new Color(0x20, 0x10, 0x30);
        using var pane = Pane();
        pane.PageBackground = () => new Color(0xF8, 0xF4, 0xFF);
        pane.PageText = () => text;
        pane.Open();
        Assert.Equal("\e[?1049h\e[?1007l\e]11;rgb:f8/f4/ff\e\\\e]10;rgb:20/10/30\e\\\e]12;rgb:20/10/30\e\\", Output);
        Assert.Equal("\e]10;rgb:20/10/30\e\\\e]12;rgb:20/10/30\e\\", ScreenPane.PageTextSequence(new Color(0x20, 0x10, 0x30)));
        Assert.Equal("\e]110\e\\\e]112\e\\", ScreenPane.PageTextResetSequence);

        pane.Show();
        Assert.Equal(1, Count(Output, "\e]10;"));   // the same answer writes nothing

        text = null;
        pane.WriteLine("x");
        Assert.Equal(1, Count(Output, ScreenPane.PageTextResetSequence));

        text = new Color(1, 2, 3);
        pane.WriteLine("x");
        pane.Close();
        Assert.EndsWith(ScreenPane.PageTextResetSequence + ScreenPane.PageBackgroundResetSequence + "\e[?1007h\e[?1049l", Output);
    }

    /// <summary>A dark theme's screen answers no text colour, so only the page's is written (2026-11-16).</summary>
    [Fact]
    public void PageText_Null_WritesOnlyTheBackground()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.PageBackground = () => new Color(1, 2, 3);
        pane.Open();
        pane.Show();
        pane.Close();
        Assert.Contains("\e]11;", Output);
        Assert.DoesNotContain("\e]10;", Output);
        Assert.DoesNotContain("\e]12;", Output);
        Assert.DoesNotContain("\e]110", Output);
    }

    [Fact]
    public void PageBackground_Null_WritesNoCode()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Open();
        pane.Show();
        pane.Close();
        Assert.DoesNotContain("\e]11", Output);
        Assert.DoesNotContain("\e]111", Output);
    }

    [Fact]
    public void PageBackground_IsGivenBack_OnADisposeWithoutAClose()
    {
        _console.EmitAnsiSequences();
        var pane = Pane();
        pane.PageBackground = () => new Color(1, 2, 3);
        pane.Open();
        pane.Dispose();
        Assert.EndsWith(ScreenPane.PageBackgroundResetSequence + "\e[?1007h\e[?1049l", Output);
    }

    [Fact]
    public void Disabled_Open_WritesNothing()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane(geometry: false);
        pane.Open();
        pane.Close();
        Assert.Equal("", Output);
    }

    [Fact]
    public void Open_StartsTheFlowAtTheTop()
    {
        _cursorRow = 4;
        using var pane = Pane();
        Assert.Equal(4, pane.FlowRow);
        pane.Open();
        Assert.Equal(0, pane.FlowRow);
        _cursorRow = null;
        pane.Show();
        Assert.Equal(6, pane.Padding);
    }

    /// <summary>Twelve lines on a ten-row window: the flow at the bottom, six of them on the screen over the pane.</summary>
    private ScreenPane Scrollable(int lines = 12)
    {
        var pane = Pane();
        pane.Open();
        pane.Show();
        for (int i = 1; i <= lines; i++)
        {
            pane.Write(new Markup(Line(i) + Environment.NewLine));
        }

        return pane;
    }

    private static string Line(int i) => "L" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture);

    private static string Lines(int from, int to) => string.Concat(Enumerable.Range(from, to - from + 1).Select(i => Line(i) + "\n"));

    /// <summary>The pane over an empty row, with <paramref name="hint"/> on the hint row (compared after a TrimEnd: an empty hint ends at the rule).</summary>
    private static string PaneRows(string hint) => Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + (hint.Length == 0 ? "" : "\n" + hint);

    /// <summary>The scroll's row as the 40-column pane draws it: cut to the row with an ellipsis, so no blank to center it (the wording and the centering are pinned apart).</summary>
    private static string ScrolledRow(int below, int fresh = 0) => ScreenPane.ScrolledRow(below, 39, fresh);

    /// <summary>The pane while scrolled (2026-10-01): the scroll's row over the upper rule, the hint row the screen's own — empty here.</summary>
    private static string ScrolledPane(int below) => ScrolledRow(below) + "\n" + PaneRows("");

    [Fact]
    public void ScrollPage_ShowsTheStoresEarlierRows_ThePanePinned_TheHintCounting()
    {
        _console.EmitAnsiSequences();
        using var pane = Scrollable();
        Assert.Equal(12, pane.StoredRows);
        Assert.Equal(6, pane.FlowRow);
        Assert.False(pane.Scrolled);
        Assert.Equal(0, pane.RowsBelow);

        // Scrolled, the pane has the scroll's row over its upper rule (2026-10-01): the region is five rows, a page four —
        // from the bottom window (L07..L12) to L04..L08.
        int mark = Output.Length;
        pane.ScrollPage(-1);
        Assert.True(pane.Scrolled);
        Assert.Equal(3, pane.ScrollTop);
        Assert.Equal(4, pane.RowsBelow);
        Assert.Equal(0, pane.Padding);
        // Lifted from the bottom shape, then the screen erased from the top row, then the window and the pane.
        Assert.StartsWith("\e[?2026h\e[?25l\e[1A\e[40D\e[J\e[?25l\e[6A\e[40D\e[J", Output[mark..]);
        Assert.EndsWith(Lines(4, 8) + ScrolledPane(4), Strip(Output[mark..]).TrimEnd());

        // Up again: the top, clamped.
        pane.ScrollPage(-1);
        Assert.Equal(0, pane.ScrollTop);
        Assert.Equal(7, pane.RowsBelow);
        mark = Output.Length;
        pane.ScrollPage(-1);
        Assert.Equal(mark, Output.Length);   // nothing to do
        Assert.EndsWith(Lines(1, 5) + ScrolledPane(7), Strip(Output).TrimEnd());

        // Down a page, then two rows: one row still below — singular.
        mark = Output.Length;
        pane.ScrollPage(1);
        Assert.Equal(4, pane.ScrollTop);
        Assert.Equal(3, pane.RowsBelow);
        Assert.StartsWith("\e[?2026h\e[?25l\e[7A\e[40D\e[J", Output[mark..]);   // the scrolled lift: from the cursor's row to the top
        Assert.EndsWith(Lines(5, 9) + ScrolledPane(3), Strip(Output[mark..]).TrimEnd());
        pane.ScrollBy(2);
        Assert.Equal(6, pane.ScrollTop);
        Assert.Equal(1, pane.RowsBelow);
        Assert.EndsWith(Lines(7, 11) + ScrolledPane(1), Strip(Output).TrimEnd());

        // Down again: the bottom — the flow's tail written back, counted, the standing hint again.
        mark = Output.Length;
        pane.ScrollPage(1);
        Assert.False(pane.Scrolled);
        Assert.Equal(-1, pane.ScrollTop);
        Assert.Equal(6, pane.FlowRow);
        Assert.Equal(0, pane.FlowColumn);
        Assert.Equal(0, pane.Padding);
        Assert.EndsWith(Lines(7, 12) + PaneRows(""), Strip(Output[mark..]).TrimEnd());
    }

    [Fact]
    public void ScrolledHint_Wording()
    {
        Assert.Equal("⇡ 5 rows below · PgUp/PgDn scroll · Ctrl+End bottom", ScreenPane.ScrolledHint(5));
        Assert.Equal("⇡ 1 row below · PgUp/PgDn scroll · Ctrl+End bottom", ScreenPane.ScrolledHint(1));
        Assert.Equal("⇡ 0 rows below · PgUp/PgDn scroll · Ctrl+End bottom", ScreenPane.ScrolledHint(0));
    }

    /// <summary>The scroll's row (2026-10-01, the user's pick of centered): the hint centered by blanks at its left, the odd one at its right; cut with an ellipsis when it does not fit.</summary>
    [Fact]
    public void ScrolledRow_CentersTheHint_AndCutsItWhenItDoesNotFit()
    {
        string hint = ScreenPane.ScrolledHint(5);   // 51 cells
        Assert.Equal(new string(' ', 14) + hint, ScreenPane.ScrolledRow(5, 79));
        Assert.Equal(new string(' ', 14) + hint, ScreenPane.ScrolledRow(5, 80));   // the odd blank at the right
        Assert.Equal(hint, ScreenPane.ScrolledRow(5, 51));
        Assert.Equal(ScreenPane.Fit(hint, 39), ScreenPane.ScrolledRow(5, 39));
        Assert.Equal(new string(' ', 14) + ScreenPane.ScrolledHint(1), ScreenPane.ScrolledRow(1, 78));   // "1 row", a cell shorter
    }

    /// <summary>Ctrl+Home's ScrollToTop (2026-09-18): the first window from wherever the view is; nothing at the top already, nothing on a transcript that fits; Ctrl+End the bottom again.</summary>
    [Fact]
    public void ScrollToTop_ShowsTheFirstRows_FromTheBottomOrMidway_AndIsNothingAtTheTop()
    {
        using var pane = Scrollable();
        pane.ScrollToTop();
        Assert.True(pane.Scrolled);
        Assert.Equal(0, pane.ScrollTop);
        Assert.Equal(7, pane.RowsBelow);
        Assert.EndsWith(Lines(1, 5) + ScrolledPane(7), Strip(Output).TrimEnd());

        int mark = Output.Length;
        pane.ScrollToTop();
        Assert.Equal(mark, Output.Length);   // at the top already: nothing to do

        pane.ScrollToEnd();
        Assert.False(pane.Scrolled);
        pane.ScrollBy(-2);
        Assert.Equal(5, pane.ScrollTop);   // the scrolled region is five rows: the last window's top is L08's
        pane.ScrollToTop();
        Assert.Equal(0, pane.ScrollTop);

        using var fits = Scrollable(lines: 4);
        mark = Output.Length;
        fits.ScrollToTop();
        Assert.False(fits.Scrolled);
        Assert.Equal(mark, Output.Length);
    }

    [Fact]
    public void AShortTranscript_NeverScrolls()
    {
        using var pane = Scrollable(lines: 3);
        int mark = Output.Length;
        pane.ScrollPage(-1);
        pane.ScrollBy(-100);
        Assert.False(pane.Scrolled);
        Assert.Equal(mark, Output.Length);

        // Exactly the region: nothing above the window either — though the scrolled region, a row shorter, would not hold it (2026-10-01).
        using var full = Scrollable(lines: 6);
        full.ScrollPage(-1);
        full.ScrollBy(-1);
        full.ScrollWheel(1);
        full.ScrollToTop();
        Assert.False(full.Scrolled);

        // A row more: the top window is five rows, two below.
        using var more = Scrollable(lines: 7);
        more.ScrollPage(-1);
        Assert.Equal(0, more.ScrollTop);
        Assert.Equal(2, more.RowsBelow);
    }

    /// <summary>A pane as tall as the window allows (six content rows over one transcript row): /tools, /skills.</summary>
    private static Markup TallOverlay() => new(string.Join('\n', Enumerable.Range(1, 30).Select(i => "line " + i)));

    /// <summary>
    /// A tall pane pushed a short transcript off the top, and closing it wrote nothing back: the store fit the region, so PgUp
    /// and the wheel had nothing to scroll (2026-10-09, the user's report). The close writes the store's rows back now.
    /// </summary>
    [Fact]
    public void ATallOverlay_Closed_WritesAShortTranscriptBack()
    {
        _console.EmitAnsiSequences();
        using var pane = Scrollable(lines: 3);
        pane.ShowOverlay(TallOverlay(), "menu");
        Assert.Equal(1, pane.FlowRow);   // two of the three rows went off the top

        int mark = Output.Length;
        pane.CloseOverlay();
        Assert.EndsWith(Lines(1, 3) + "\n\n\n" + PaneRows(""), Strip(Output[mark..]).TrimEnd());
        Assert.Equal(3, pane.FlowRow);
        Assert.Equal(3, pane.Padding);

        // Whole on the screen again, so still nothing to scroll; a second draw writes nothing back.
        mark = Output.Length;
        pane.ScrollPage(-1);
        Assert.False(pane.Scrolled);
        Assert.Equal(mark, Output.Length);
        pane.Write(new Markup("L04" + Environment.NewLine));
        Assert.DoesNotContain("L01", Strip(Output[mark..]));
    }

    /// <summary>The long transcript's case of the same: the region's last rows written back at once, paging as before.</summary>
    [Fact]
    public void ATallOverlay_Closed_WritesALongTranscriptsTailBack()
    {
        using var pane = Scrollable();
        pane.ShowOverlay(TallOverlay(), "menu");

        int mark = Output.Length;
        pane.CloseOverlay();
        Assert.EndsWith(Lines(7, 12) + PaneRows(""), Strip(Output[mark..]).TrimEnd());
        Assert.Equal(6, pane.FlowRow);
        Assert.Equal(0, pane.Padding);

        pane.ScrollPage(-1);
        Assert.Equal(3, pane.ScrollTop);
    }

    /// <summary>A pane that never pushed the flow off closes without writing the flow again (no full rewrite for a small menu).</summary>
    [Fact]
    public void AnOverlayThatFits_Closed_DoesNotRewriteTheFlow()
    {
        using var pane = Scrollable(lines: 3);
        pane.ShowOverlay(new Markup("a"), "menu");

        int mark = Output.Length;
        pane.CloseOverlay();
        Assert.DoesNotContain("L0", Output[mark..]);
        Assert.Equal(3, pane.FlowRow);
    }

    [Fact]
    public void ScrollBy_MovesByRows_AndAnOpenLastLine_IsARow()
    {
        using var pane = Scrollable();
        pane.Write(new RawText("tail"));   // an open row: 13 rows now
        Assert.Equal(13, pane.StoredRows);

        pane.ScrollBy(-2);
        Assert.Equal(6, pane.ScrollTop);
        Assert.Equal(2, pane.RowsBelow);
        Assert.EndsWith(Lines(7, 11) + ScrolledPane(2), Strip(Output).TrimEnd());

        // Back: the open row comes back as the flow's row and column (five closed rows over it).
        pane.ScrollBy(2);
        Assert.False(pane.Scrolled);
        Assert.Equal(5, pane.FlowRow);
        Assert.Equal(4, pane.FlowColumn);
        Assert.EndsWith(Lines(8, 12) + "tail\n" + PaneRows(""), Strip(Output).TrimEnd());
    }

    [Fact]
    public void WhileScrolled_AWrite_GoesToTheStore_AndOnlyTheHintIsRedrawn()
    {
        using var pane = Scrollable();
        pane.ScrollPage(-1);
        int draws = Draws;
        int mark = Output.Length;

        pane.Write(new Markup("L13" + Environment.NewLine));

        Assert.Equal(13, pane.StoredRows);
        Assert.Equal(3, pane.ScrollTop);      // the anchor stays: what is read does not move
        Assert.Equal(5, pane.RowsBelow);
        Assert.Equal(draws, Draws);
        Assert.DoesNotContain("L13", Output[mark..]);
        Assert.Equal(ScrolledRow(5, fresh: 1).Trim(), Output[mark..].Trim());   // the scroll's row alone, in place (2026-10-01: not the hint row); the new row counted since 2026-11-01

        // Back at the bottom the new line is on the screen.
        pane.ScrollToEnd();
        Assert.False(pane.Scrolled);
        Assert.EndsWith(Lines(8, 13) + PaneRows(""), Strip(Output).TrimEnd());
        Assert.Equal(6, pane.FlowRow);
    }

    [Fact]
    public void WhileScrolled_TheLiveBlock_IsNotDrawn_ButCounts()
    {
        using var pane = Scrollable();
        pane.ScrollPage(-1);
        int mark = Output.Length;

        pane.SetLive(new Markup("live1\nlive2"));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(6, pane.RowsBelow);   // 4 stored rows below, the block's 2
        Assert.DoesNotContain("live1", Output[mark..]);
        Assert.Equal(ScrolledRow(6, fresh: 2).Trim(), Output[mark..].Trim());   // the scroll's row alone: no spinner, so no hint row; the block's rows new (2026-11-01)
        Assert.Equal(0, pane.LiveRows);

        // Committed while scrolled: stored, the count the same; the tick draws nothing more.
        int draws = Draws;
        pane.CommitLive();
        Assert.Equal(14, pane.StoredRows);
        Assert.Equal(6, pane.RowsBelow);
        Assert.Equal(draws, Draws);
        Assert.DoesNotContain("live1", Output[mark..]);

        // The bottom: the block's lines are the flow's tail.
        pane.ScrollToEnd();
        Assert.EndsWith(Lines(9, 12) + "live1\nlive2\n" + PaneRows(""), Strip(Output).TrimEnd());
    }

    [Fact]
    public void WhileScrolled_ADiscardedLiveBlock_LeavesTheCount()
    {
        using var pane = Scrollable();
        pane.ScrollPage(-1);
        pane.SetLive(new Markup("live"));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(5, pane.RowsBelow);

        pane.DiscardLive();
        Assert.Equal(4, pane.RowsBelow);
        Assert.EndsWith(ScrolledRow(4), Output.TrimEnd());
    }

    [Fact]
    public void CommitInput_WhileScrolled_IsTheBottomAgain_ThenTheLine()
    {
        using var pane = Scrollable();
        pane.ScrollPage(-1);
        int mark = Output.Length;

        pane.CommitInput("hi");

        Assert.False(pane.Scrolled);
        // The tail written back with the pane, then the line as any flow write (the stream keeps both draws).
        Assert.Contains(Lines(7, 12) + PaneRows(""), Strip(Output[mark..]));
        Assert.EndsWith(InputLine.PromptGlyph + "hi\n" + PaneRows(""), Strip(Output).TrimEnd());
        Assert.Equal(6, pane.FlowRow);
    }

    [Fact]
    public void AResize_WhileScrolled_RebuildsTheWindow_AtTheBottom_TheTail()
    {
        _console.EmitAnsiSequences();
        using var pane = Scrollable();
        pane.ScrollPage(-1);
        Assert.Equal(3, pane.ScrollTop);

        // Taller: the region is 7 rows now (the scroll's row in the pane), the anchor stays, the window L04..L10.
        _console.Profile.Height = 12;
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.True(pane.Scrolled);
        Assert.Equal(3, pane.ScrollTop);
        Assert.Equal(2, pane.RowsBelow);
        Assert.Contains("\e[12A\e[40D\e[J", Output[mark..]);   // to the top whatever the old height, the screen erased
        Assert.EndsWith(Lines(4, 10) + ScrolledPane(2), Strip(Output[mark..]).TrimEnd());

        // Taller still: the anchor is past the last window — the bottom, the tail written back.
        _console.Profile.Height = 20;
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.False(pane.Scrolled);
        Assert.Equal(12, pane.FlowRow);
        Assert.Equal(4, pane.Padding);
        Assert.EndsWith(Lines(1, 12) + new string('\n', 4) + PaneRows(""), Strip(Output[mark..]).TrimEnd());
    }

    [Fact]
    public void AnOverlay_WhileScrolled_TakesFromTheRegion()
    {
        using var pane = Scrollable();
        pane.ScrollBy(-100);
        Assert.Equal(0, pane.ScrollTop);

        // Three overlay rows: the pane is 7 rows with the scroll's, the region 3 — L01..L03 over it.
        pane.ShowOverlay(new Markup("a\nb\nc"), "menu");
        Assert.Equal(0, pane.ScrollTop);
        Assert.Equal(9, pane.RowsBelow);
        Assert.EndsWith(Lines(1, 3) + ScrolledRow(9) + "\n" + Rule(40) + "\na\nb\nc\n" + Rule(40) + "\nmenu", Strip(Output).TrimEnd());

        pane.CloseOverlay();
        Assert.Equal(7, pane.RowsBelow);
        Assert.EndsWith(Lines(1, 5) + ScrolledPane(7), Strip(Output).TrimEnd());
    }

    [Fact]
    public void ScrollPage_UnderABatch_OnlyMovesTheAnchor_TheBatchDrawsIt()
    {
        using var pane = Scrollable();
        int draws;
        using (pane.Batch())
        {
            draws = Draws;
            pane.ScrollPage(-1);
            Assert.True(pane.Scrolled);
            Assert.Equal(draws, Draws);
        }

        Assert.Equal(draws + 1, Draws);
        Assert.EndsWith(Lines(4, 8) + ScrolledPane(4), Strip(Output).TrimEnd());
    }

    [Fact]
    public void Clear_WhileScrolled_ForgetsTheStore_AndIsTheBottom()
    {
        using var pane = Scrollable();
        pane.ScrollPage(-1);

        pane.Clear(home: true);
        Assert.False(pane.Scrolled);
        Assert.Equal(0, pane.StoredRows);
        pane.Show();
        Assert.Equal(6, pane.Padding);
    }

    /// <summary>Under a spinner the count keeps its own row over the upper rule (2026-10-01; it rode the busy row until then), the busy row its label and nothing after it.</summary>
    [Fact]
    public void WhileScrolled_UnderASpinner_TheCountKeepsItsOwnRow()
    {
        _console.Profile.Width = 80;   // room for the whole row
        using var pane = Scrollable();
        using var busy = pane.BeginBusy("thinking");
        int mark = Output.Length;
        pane.ScrollPage(-1);

        string frame = Strip(Output[mark..]);
        Assert.Contains(ScreenPane.ScrolledRow(4, 79) + "\n" + Rule(80), frame);
        Assert.EndsWith("thinking 00:00", frame.TrimEnd());
    }

    /// <summary>Scrolled, the hint row stays the screen's own (2026-10-01, the user's ask): its hint, where the scroll's took the whole row until then.</summary>
    [Fact]
    public void WhileScrolled_TheHintRow_KeepsTheScreensHint()
    {
        using var pane = Scrollable();
        pane.Hint = () => "idle";
        int mark = Output.Length;
        pane.ScrollPage(-1);

        Assert.EndsWith(Lines(4, 8) + ScrolledRow(4) + "\n" + PaneRows("idle"), Strip(Output[mark..]).TrimEnd());
        Assert.DoesNotContain("rows below", Strip(Output[mark..])[Strip(Output[mark..]).LastIndexOf(ScreenPane.RuleGlyph)..]);
    }

    // ── Modal ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Modal_LiftsThePane_LetsTheWorkDraw_AndDrawsItAgain()
    {
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("before" + Environment.NewLine));
        int draws = Draws;

        int result = await pane.ModalAsync(() =>
        {
            pane.Write(new Markup("menu" + Environment.NewLine));
            Assert.Equal(draws, Draws);
            return Task.FromResult(42);
        });

        Assert.Equal(42, result);
        Assert.Equal(1, pane.FlowRow);   // the menu's rows were not counted: it erases itself
        Assert.Equal(draws + 1, Draws);
    }

    [Fact]
    public async Task ModalAsync_Static_FindsThePaneBehindAConsoleWithInput()
    {
        using var pane = Pane();
        pane.Show();
        var wrapped = new ConsoleWithInput(pane, _console.Input);
        int draws = Draws;

        await ScreenPane.ModalAsync(wrapped, () => Task.FromResult(0));
        Assert.Equal(draws + 1, Draws);

        using var plain = new TestConsole();
        Assert.Equal(1, await ScreenPane.ModalAsync(plain, () => Task.FromResult(1)));
    }

    // ── Overlay ─────────────────────────────────────────────────────────────

    [Fact]
    public void ShowOverlay_LiftsThePane_DrawsRuleContentAndHint_HidesTheCursor()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        int mark = Output.Length;

        pane.ShowOverlay(new Markup("a\nb"), "hint");
        string written = Output[mark..];

        // Up over the padding and the rule (3 rows), erase down; one padding row now, the rule,
        // the content, the lower rule, the overlay's hint; the cursor left hidden on the first content row.
        Assert.StartsWith("\e[?2026h\e[?25l\e[3A\e[20D\e[J", written);
        Assert.Contains("\n" + Rule(20) + "\na\nb\n" + Rule(20) + "\nhint", Strip(written));
        Assert.EndsWith("\e[K\e[3A\e[20D\e[?2026l", written);
        Assert.DoesNotContain("\e[?25h", written);
        Assert.True(pane.OverlayOpen);
        Assert.Equal(2, pane.OverlayRows);
        Assert.Equal(1, pane.Padding);
    }

    [Fact]
    public void ShowOverlay_ClampsToTheWindow_KeepingOneTranscriptRow()
    {
        using var pane = Pane();
        pane.Show();

        pane.ShowOverlay(new Markup(string.Join('\n', Enumerable.Range(1, 30).Select(i => "line " + i))), "hint");

        // 10 rows: one for the transcript, the rule, 6 content rows, the lower rule, the hint.
        Assert.Equal(6, pane.OverlayRows);
        Assert.Equal(1, pane.Padding);
        Assert.Contains("line 6\n" + Rule(40) + "\nhint", Output);
        Assert.DoesNotContain("line 7", Output);
    }

    [Fact]
    public void ShowOverlay_Again_ReplacesTheContent()
    {
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(new Markup("first"), "hint");
        int mark = Output.Length;

        pane.ShowOverlay(new Markup("second\nrow"), "hint");

        string written = Output[mark..];
        Assert.Contains(Rule(40) + "\nsecond\nrow\n" + Rule(40) + "\nhint", written);
        Assert.DoesNotContain("first", written);
        Assert.Equal(2, pane.OverlayRows);
    }

    [Fact]
    public void CloseOverlay_DrawsTheInputRowAgain_AndShowsTheCursor()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint");
        int mark = Output.Length;

        pane.CloseOverlay();
        string written = Output[mark..];

        // Up over one padding row and the rule from the first content row; the normal pane again.
        Assert.StartsWith("\e[?2026h\e[?25l\e[2A\e[20D\e[J", written);
        Assert.Contains("\n\n" + Rule(20) + "\n› \n" + Rule(20) + "\nidle", Strip(written));
        Assert.EndsWith("\e[K\e[2A\e[20D\e[2C\e[?25h\e[?2026l", written);
        Assert.False(pane.OverlayOpen);
        Assert.Equal(0, pane.OverlayRows);
        Assert.Equal(2, pane.Padding);

        // A second close is nothing.
        mark = Output.Length;
        pane.CloseOverlay();
        Assert.Equal(mark, Output.Length);
    }

    [Fact]
    public void AFlowWrite_WhileTheOverlayIsOpen_KeepsIt()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint");
        int mark = Output.Length;

        pane.Write(new Markup("hi" + Environment.NewLine));
        string written = Output[mark..];

        Assert.StartsWith("\e[?2026h\e[?25l\e[2A\e[20D\e[J", written);
        Assert.Contains("hi\n" + Rule(20) + "\na\nb\n" + Rule(20) + "\nhint", Strip(written));
        Assert.EndsWith("\e[K\e[3A\e[20D\e[?2026l", written);
        Assert.DoesNotContain("\e[?25h", written);
        Assert.Equal(1, pane.FlowRow);
        Assert.Equal(0, pane.Padding);
    }

    [Fact]
    public void ATallerWindow_WhileOpen_LaysTheOverlayOutAgain()
    {
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(new Markup(string.Join('\n', Enumerable.Range(1, 30).Select(i => "line " + i))), "hint");
        Assert.Equal(6, pane.OverlayRows);

        _console.Profile.Height = 14;
        _time.Advance(ScreenPane.Tick);

        Assert.Equal(10, pane.OverlayRows);
        Assert.Contains("line 10\n" + Rule(40) + "\nhint", Output);
    }

    [Fact]
    public void TheTick_LeavesTheOverlayAlone()
    {
        string hint = "idle";
        using var pane = Pane();
        pane.Hint = () => hint;
        pane.Show();
        pane.ShowOverlay(new Markup("a"), "pane hint");
        int mark = Output.Length;

        // The standing hint changed, but the overlay's hint is on the screen: nothing is redrawn.
        hint = "changed";
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(mark, Output.Length);

        pane.RefreshHint();
        Assert.Equal(mark, Output.Length);

        // Closed, the standing hint comes back as it is now.
        pane.CloseOverlay();
        Assert.EndsWith("› \n" + Rule(40) + "\nchanged", Output);
    }

    [Fact]
    public void TheInputRow_WhileOpen_IsRememberedNotDrawn()
    {
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        pane.ShowOverlay(new Markup("a"), "hint");
        int mark = Output.Length;

        pane.PreviewInput("typed");
        pane.ShowInput("ab", 2);
        pane.ClearInput();
        pane.ShowInput("cd", 1);
        Assert.Equal(mark, Output.Length);

        pane.CloseOverlay();
        Assert.EndsWith("› cd\n" + Rule(40) + "\nidle", Output);
    }

    [Fact]
    public void ShowOverlay_InsideABatch_DrawsWhenTheBatchEnds()
    {
        using var pane = Pane();
        pane.Show();
        int draws = Draws;

        using (pane.Batch())
        {
            pane.ShowOverlay(new Markup("a"), "hint");
            Assert.Equal(draws, Draws);
        }

        Assert.Equal(draws + 1, Draws);
        Assert.Equal(1, pane.OverlayRows);
    }

    [WindowsFact]
    public void Close_WhileOpen_StepsUnderTheHint_AndShowsTheCursor()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint");
        int mark = Output.Length;

        pane.Close();

        // Over the two content rows and the lower rule to the hint row.
        Assert.Equal("\e[3B\r\n\e[?25h", Output[mark..]);
        Assert.False(pane.OverlayOpen);
    }

    /// <summary>The Unix twin of <see cref="Close_WhileOpen_StepsUnderTheHint_AndShowsTheCursor"/> (2026-10-06, the macOS build): a newline is <c>\n</c> there, the terminal returning the carriage itself.</summary>
    [UnixFact]
    public void Close_WhileOpen_StepsUnderTheHint_AndShowsTheCursor_Unix()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint");
        int mark = Output.Length;

        pane.Close();

        // Over the two content rows and the lower rule to the hint row.
        Assert.Equal("\e[3B\n\e[?25h", Output[mark..]);
        Assert.False(pane.OverlayOpen);
    }

    [Fact]
    public void ShowOverlay_Disabled_IsNothing()
    {
        using var pane = Pane(geometry: false);
        pane.ShowOverlay(new Markup("a"), "hint");
        pane.CloseOverlay();
        Assert.Equal("", Output);
        Assert.False(pane.OverlayOpen);
    }

    // ── Close ───────────────────────────────────────────────────────────────

    [WindowsFact]
    public void Close_LeavesThePane_AndPutsTheCursorUnderIt()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        int mark = Output.Length;
        pane.Close();

        // Over the lower rule to the hint row, then under it.
        Assert.Equal("\e[2B\r\n", Output[mark..]);
    }

    /// <summary>The Unix twin of <see cref="Close_LeavesThePane_AndPutsTheCursorUnderIt"/> (2026-10-06, the macOS build): a newline is <c>\n</c> there, the terminal returning the carriage itself.</summary>
    [UnixFact]
    public void Close_LeavesThePane_AndPutsTheCursorUnderIt_Unix()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        int mark = Output.Length;
        pane.Close();

        // Over the lower rule to the hint row, then under it.
        Assert.Equal("\e[2B\n", Output[mark..]);
    }

    // ── Mouse ───────────────────────────────────────────────────────────────

    /// <summary>The two-row draft on the screen with the terminal's cursor reported at buffer row <paramref name="cursorTop"/>.</summary>
    private ScreenPane PaneWithDraft(int cursorTop, string text, int cursor)
    {
        var pane = Pane();
        pane.Show();
        pane.ShowInput(text, cursor);
        _cursorTop = cursorTop;
        return pane;
    }

    /// <summary>
    /// The draft row's emoji button (2026-10-11, the user's ask): ☺ in column 38 of 40 on the first input row, one blank before it and the
    /// last column empty; the draft wraps two cells narrower (35 cells, not 37) while it shows; off, the row is as it was.
    /// </summary>
    [Fact]
    public void EmojiButton_On_EndsTheFirstRow_AndTheWrapIsTwoCellsNarrower()
    {
        bool on = true;
        using var pane = Pane();
        pane.EmojiButton = () => on;
        pane.Show();
        Assert.Contains(InputLine.PromptGlyph + new string(' ', 36) + ScreenPane.EmojiGlyph + "\n", Output);   // the empty row: its 35 cells and the blank

        string fits = new('x', 36);   // one row without the button (37 cells), two with it
        pane.ShowInput(fits, fits.Length);
        Assert.Contains(InputLine.PromptGlyph + new string('x', 35) + " " + ScreenPane.EmojiGlyph + "\n" + InputLine.ContinuationIndent + "x\n", Output);

        on = false;
        int mark = Output.Length;
        pane.ShowInput(fits + "y", fits.Length + 1);
        Assert.Contains(InputLine.PromptGlyph + fits + "y\n", Output[mark..]);
        Assert.DoesNotContain(ScreenPane.EmojiGlyph, Output[mark..]);
    }

    /// <summary>Typing under the emoji button rewrites the row in place, its pad short of the button's cells: no redraw, the ☺ not written again.</summary>
    [Fact]
    public void EmojiButton_StandsThroughAnInPlaceRewrite()
    {
        using var pane = Pane();
        pane.EmojiButton = () => true;
        pane.Show();
        pane.ShowInput("hi", 2);
        int draws = Draws;
        int mark = Output.Length;

        pane.ShowInput("hi there", 8);
        pane.ShowInput("hi", 2);

        Assert.Equal(draws, Draws);
        Assert.DoesNotContain(ScreenPane.EmojiGlyph, Output[mark..]);
        Assert.Contains("hi there", Output[mark..]);
    }

    /// <summary>A click on the ☺ or the cell either side hits the emoji button; the draft's own cells, another row and a pane without it miss; a spinner hides it.</summary>
    [Fact]
    public void TryHitEmojiButton_OnTheGlyphAndItsNeighbours_NotWhileBusy()
    {
        bool on = true;
        using var pane = PaneWithDraft(100, "hi", 2);
        pane.EmojiButton = () => on;
        pane.ShowInput("hi!", 3);   // laid out again with the button

        Assert.True(pane.TryHitEmojiButton(38, 100));
        Assert.True(pane.TryHitEmojiButton(37, 100));
        Assert.True(pane.TryHitEmojiButton(39, 100));
        Assert.False(pane.TryHitEmojiButton(36, 100));
        Assert.False(pane.TryHitEmojiButton(38, 101));   // the rule under the row
        Assert.True(pane.TryHitInput(3, 100, out int at));
        Assert.Equal(1, at);

        using (pane.BeginBusy("thinking"))
        {
            Assert.False(pane.TryHitEmojiButton(38, 100));   // no live row (LiveRow false): a slash command's wait, no dead button (a reply's live row shows it since 2026-12-05)
        }

        Assert.True(pane.TryHitEmojiButton(38, 100));
        on = false;
        pane.ShowInput("hi", 2);
        Assert.False(pane.TryHitEmojiButton(38, 100));
    }

    [Fact]
    public void TryHitInput_MapsAClickToTheDraft()
    {
        // The cursor at the end of the draft is on the second row (area rows 100 and 101 in the buffer).
        using var pane = PaneWithDraft(101, Long, Long.Length);

        Assert.True(pane.TryHitInput(2, 100, out int at));      // first cell of row 0, after the glyph
        Assert.Equal(0, at);
        Assert.True(pane.TryHitInput(6, 100, out at));          // between "the " and "quick"
        Assert.Equal(4, at);
        Assert.True(pane.TryHitInput(0, 100, out at));          // on the glyph: the start
        Assert.Equal(0, at);
        Assert.True(pane.TryHitInput(2 + 5, 101, out at));      // row 1: "lazy " | "dog"
        Assert.Equal(Long.IndexOf("dog", StringComparison.Ordinal), at);
        Assert.True(pane.TryHitInput(39, 100, out at));         // past row 0's end: the dropped space's slot
        Assert.Equal(Row0.Length, at);
        Assert.True(pane.TryHitInput(39, 101, out at));         // past the draft's end
        Assert.Equal(Long.Length, at);

        // The element under the pointer (later on 2026-09-30, the double-click's word): the character itself, and past a row's
        // end its last character, never the space the wrap dropped.
        Assert.True(pane.TryHitInput(6, 100, out at, out int under));
        Assert.Equal((4, 4), (at, under));
        Assert.True(pane.TryHitInput(39, 100, out at, out under));
        Assert.Equal((Row0.Length, Row0.Length - 1), (at, under));
        Assert.True(pane.TryHitInput(39, 101, out _, out under));
        Assert.Equal(Long.Length - 1, under);
    }

    [Fact]
    public void TryHitInput_OutsideTheArea_IsFalse()
    {
        using var pane = PaneWithDraft(101, Long, Long.Length);

        Assert.False(pane.TryHitInput(5, 99, out _));    // the upper rule
        Assert.False(pane.TryHitInput(5, 102, out _));   // the lower rule
        Assert.False(pane.TryHitInput(5, 50, out _));    // the transcript
        _cursorTop = null;
        Assert.False(pane.TryHitInput(5, 100, out _));   // the console cannot say where the cursor is
    }

    [Fact]
    public void TryHitInput_FollowsTheCursorRow()
    {
        // Home: the cursor is on row 0, so the area starts at the reported row itself.
        using var pane = PaneWithDraft(100, Long, 0);
        Assert.True(pane.TryHitInput(4, 101, out int at));
        Assert.Equal(Row0.Length + 1 + 2, at);
    }

    [Fact]
    public void TryHitInput_OnAWideCharacter_LandsBeforeIt_AndACellsBreakKeepsTheRow()
    {
        _console.Profile.Width = 20;   // 17 cells per row
        using var pane = PaneWithDraft(100, "ab日本", 0);
        Assert.True(pane.TryHitInput(2 + 2, 100, out int at));   // the left half of 日
        Assert.Equal(2, at);
        Assert.True(pane.TryHitInput(2 + 3, 100, out at));       // its right half: still before it
        Assert.Equal(2, at);
        Assert.True(pane.TryHitInput(2 + 4, 100, out at));       // 本
        Assert.Equal(3, at);

        // 30 letters break by cells at 17: a click past row 0's end stays on row 0, before its last letter.
        pane.ShowInput(new string('a', 30), 0);
        Assert.Equal(2, pane.InputRows);
        Assert.True(pane.TryHitInput(19, 100, out at));
        Assert.Equal(16, at);
        Assert.True(pane.TryHitInput(2 + 16, 100, out at));      // the last cell of row 0 itself
        Assert.Equal(16, at);
        Assert.True(pane.TryHitInput(2, 101, out at));           // row 1's first cell
        Assert.Equal(17, at);
    }

    [Fact]
    public void TryHitInput_WithTheViewportScrolled_UsesTheShownRows()
    {
        var words = Enumerable.Range(0, 6).Select(i => new string((char)('a' + i), 30)).ToArray();
        string text = string.Join(" ", words);
        using var pane = PaneWithDraft(104, text, text.Length);   // 5 rows shown (b..f), cursor on the last
        Assert.Equal(5, pane.InputRows);

        Assert.True(pane.TryHitInput(2, 100, out int at));   // the first shown row is "b…"
        Assert.Equal(31, at);
        Assert.True(pane.TryHitInput(2 + 3, 102, out at));   // "d…" + 3
        Assert.Equal(93 + 3, at);
    }

    [Fact]
    public void TryHitInput_UnderAnOverlay_OrLifted_OrDisabled_IsFalse()
    {
        using var pane = PaneWithDraft(101, Long, Long.Length);
        pane.ShowOverlay(new Markup("a"), "hint");
        Assert.False(pane.TryHitInput(2, 100, out _));
        pane.CloseOverlay();
        Assert.True(pane.TryHitInput(2, 100, out _));

        using (pane.Batch())
        {
            Assert.False(pane.TryHitInput(2, 100, out _));
        }

        using var plain = Pane(geometry: false);
        Assert.False(plain.TryHitInput(2, 0, out _));
    }

    [Fact]
    public void Touch_WritesSomething_ThatDrawsNothingNew()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        int mark = Output.Length;

        pane.Touch();

        // The hint row again, in place, and the cursor back.
        Assert.Equal("idle", Strip(Output[mark..]));
        Assert.EndsWith("\e[K\e[2A\e[20D\e[2C\e[?25h\e[?2026l", Output);   // one synchronized frame (2026-09-29)

        // Under an overlay: the hint row again, the cursor left hidden on the overlay's first row.
        pane.ShowOverlay(new Markup("a"), "hint");
        mark = Output.Length;
        pane.Touch();
        Assert.Equal("hint", Strip(Output[mark..]));
        Assert.EndsWith("\e[K\e[2A\e[20D\e[?2026l", Output);
        Assert.DoesNotContain("\e[?25h", Output[mark..]);

        using var plain = Pane(geometry: false);
        mark = Output.Length;
        plain.Touch();
        Assert.Equal(mark, Output.Length);
    }

    [Fact]
    public void Input_IsNotForReading_WhenThePaneIsOn()
    {
        using var pane = Pane();
        Assert.Throws<InvalidOperationException>(() => pane.Input);
        using var plain = Pane(geometry: false);
        Assert.Same(_console.Input, plain.Input);
    }

    // ── Statics ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("hello", 10, "hello")]
    [InlineData("hello", 5, "hello")]
    [InlineData("hello", 4, "hel…")]
    [InlineData("hello", 1, "…")]
    [InlineData("hello", 0, "")]
    [InlineData("日本語", 4, "日…")]
    public void Fit_IsPinned(string text, int cells, string expected) => Assert.Equal(expected, ScreenPane.Fit(text, cells));

    [Theory]
    [InlineData("hello", 10, "hello")]
    [InlineData("hello", 5, "hello")]
    [InlineData("hello", 4, "…llo")]
    [InlineData("hello", 1, "…")]
    [InlineData("hello", 0, "")]
    [InlineData("日本語", 4, "…語")]
    [InlineData("日本語", 3, "…語")]
    [InlineData("日本語", 2, "…")]
    [InlineData("xa😀b", 4, "…😀b")]
    [InlineData("xa😀b", 3, "…b")]     // the wide glyph does not fit the two cells left
    [InlineData(@"D:\Repo\NeonSidekick\src", 17, @"…NeonSidekick\src")]
    [InlineData(@"D:\Repo\NeonSidekick\src", 19,@"…o\NeonSidekick\src")]
    public void FitTail_KeepsTheEnd_IsPinned(string text, int cells, string expected) => Assert.Equal(expected, ScreenPane.FitTail(text, cells));

    [Fact]
    public void MeasureRows_CountsTheRowsARenderableTakes()
    {
        Assert.Equal(1, ScreenPane.MeasureRows(new Markup("one"), _console, 40));
        Assert.Equal(3, ScreenPane.MeasureRows(new Markup("a\nb\nc"), _console, 40));
        Assert.Equal(2, ScreenPane.MeasureRows(new Text(new string('x', 50)), _console, 40));
    }

    // ── Overlay with an input slot ──────────────────────────────────────────

    [Fact]
    public void ShowOverlay_WithInput_KeepsTheInputRowUnderTheContent_AndTheCursorOnIt()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 8;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        int mark = Output.Length;

        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        string written = Output[mark..];

        // Rule, the two content rows, the input row, the lower rule, the hint; the cursor back on
        // the input row after the glyph, shown.
        Assert.Contains("\n" + Rule(20) + "\na\nb\n› \n" + Rule(20) + "\nhint", Strip(written));
        Assert.EndsWith("\e[K\e[2A\e[20D\e[2C\e[?25h\e[?2026l", written);
        Assert.True(pane.OverlayOpen);
        Assert.True(pane.OverlayHasInput);
        Assert.Equal(2, pane.OverlayRows);
        Assert.Equal(1, pane.InputRows);
        Assert.Equal(2, pane.Padding);
    }

    [Fact]
    public void ShowOverlay_WithInput_LeavesRoomForTheInputRows()
    {
        using var pane = Pane();
        pane.Show();
        pane.ShowInput(string.Join(' ', Enumerable.Repeat("word", 12)), 0);   // two rows at width 40

        pane.ShowOverlay(new Markup(string.Join('\n', Enumerable.Range(1, 30).Select(i => "line " + i))), "hint", input: true);

        // 10 rows: one for the transcript, the rule, 4 content rows, 2 input rows, the lower rule, the hint.
        Assert.Equal(2, pane.InputRows);
        Assert.Equal(4, pane.OverlayRows);
        Assert.Contains("line 4\n› word", Output);
        Assert.DoesNotContain("line 5", Output);
    }

    // A shape change lifts from where the LAST draw left the cursor (the drawn state), never from
    // where the new shape will put it: a slot-to-list switch must clear the old top rule and title.
    [Fact]
    public void ShowOverlay_SlotThenNoSlot_LiftsFromTheInputRow()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 8;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        Assert.Equal(2, pane.Padding);
        int mark = Output.Length;

        pane.ShowOverlay(new Markup("a\nb"), "hint");
        string written = Output[mark..];

        // From the input row: over the two content rows, the rule and the two padding rows = 5.
        Assert.StartsWith("\e[?2026h\e[?25l\e[5A\e[20D\e[J", written);
        Assert.Contains("\n\n\n" + Rule(20) + "\na\nb\n" + Rule(20) + "\nhint", Strip(written));
        Assert.EndsWith("\e[K\e[3A\e[20D\e[?2026l", written);
        Assert.False(pane.OverlayHasInput);
        Assert.Equal(3, pane.Padding);
    }

    [Fact]
    public void ShowOverlay_NoSlotThenSlot_LiftsFromTheFirstContentRow()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 8;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint");
        Assert.Equal(3, pane.Padding);
        int mark = Output.Length;

        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        string written = Output[mark..];

        // From the first content row: the rule and the three padding rows = 4, not a row more.
        Assert.StartsWith("\e[?2026h\e[?25l\e[4A\e[20D\e[J", written);
        Assert.Contains("\n\n" + Rule(20) + "\na\nb\n› \n" + Rule(20) + "\nhint", Strip(written));
        Assert.EndsWith("\e[K\e[2A\e[20D\e[2C\e[?25h\e[?2026l", written);
        Assert.True(pane.OverlayHasInput);
    }

    [Fact]
    public void CloseOverlay_FromASlot_LiftsFromTheInputRow()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 8;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        pane.ShowInput("xy", 2);
        int mark = Output.Length;

        pane.CloseOverlay();
        string written = Output[mark..];

        Assert.StartsWith("\e[?2026h\e[?25l\e[5A\e[20D\e[J", written);
        Assert.Contains("\n\n\n\n" + Rule(20) + "\n› xy\n" + Rule(20) + "\nidle", Strip(written));
        Assert.EndsWith("\e[K\e[2A\e[20D\e[4C\e[?25h\e[?2026l", written);
        Assert.False(pane.OverlayOpen);
    }

    [Fact]
    public void MaxOverlayRows_IsPinned()
    {
        Assert.Equal(6, ScreenPane.MaxOverlayRows(10, 0));
        Assert.Equal(5, ScreenPane.MaxOverlayRows(10, 1));
        Assert.Equal(20, ScreenPane.MaxOverlayRows(24, 0));
        Assert.Equal(0, ScreenPane.MaxOverlayRows(4, 0));
        Assert.Equal(0, ScreenPane.MaxOverlayRows(3, 2));
    }

    [Fact]
    public void ShowInput_UnderAnOverlayWithInput_RewritesTheRowInPlace()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 8;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        int mark = Output.Length;

        pane.ShowInput("cd", 2);

        // In place: no lift, no rule; the text after the glyph and the cursor after it.
        string written = Output[mark..];
        Assert.DoesNotContain(Rule(20), Strip(written));
        Assert.Equal("cd", Strip(written));
        Assert.True(pane.OverlayHasInput);

        // A second row lifts and draws again with the overlay above it.
        mark = Output.Length;
        pane.ShowInput("one two three four five", 23);
        Assert.Contains(Rule(20) + "\na\nb\n› one two three\n  four five\n" + Rule(20) + "\nhint", Strip(Output[mark..]));
        Assert.Equal(2, pane.InputRows);
    }

    [Fact]
    public void CommitInput_UnderAnOverlayWithInput_WritesNothingIntoTheFlow_AndEmptiesTheSlot()
    {
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        pane.ShowOverlay(new Markup("a"), "hint", input: true);
        pane.ShowInput("value", 5);
        int flowRow = pane.FlowRow;
        int mark = Output.Length;

        pane.CommitInput("value");

        Assert.DoesNotContain("› value", Output[mark..]);
        Assert.Equal(flowRow, pane.FlowRow);
        Assert.True(pane.OverlayOpen);
        Assert.True(pane.OverlayHasInput);

        // Closed, the input row comes back empty: nothing of the value survives.
        pane.CloseOverlay();
        Assert.EndsWith("› \n" + Rule(40) + "\nidle", Output);
    }

    [Fact]
    public void TryHitInput_UnderAnOverlayWithInput_MapsTheSlotRow()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint");
        pane.ShowInput("abc", 3);
        Assert.False(pane.TryHitInput(3, 100, out _));

        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        pane.ShowInput("abc", 3);

        // The terminal's cursor is on the input row (buffer row 100): the click's column past the glyph.
        Assert.True(pane.TryHitInput(3, 100, out int index));
        Assert.Equal(1, index);
        Assert.False(pane.TryHitInput(3, 99, out _));   // the content row above it
    }

    /// <summary>The hint row is the pane's last: under the lower rule, wherever the draft's rows put it, any column; nothing else answers (2026-09-18).</summary>
    [Fact]
    public void TryHitHint_IsThePanesLastRow_AnyColumn()
    {
        // A two-row draft, the cursor at its end (row 1 = buffer 101): rule 99, rows 100–101, rule 102, hint 103.
        using var pane = PaneWithDraft(101, Long, Long.Length);

        Assert.True(pane.TryHitHint(0, 103));
        Assert.True(pane.TryHitHint(39, 103));
        Assert.False(pane.TryHitHint(5, 102));    // the lower rule
        Assert.False(pane.TryHitHint(5, 101));    // the draft
        Assert.False(pane.TryHitHint(5, 99));     // the upper rule
        Assert.False(pane.TryHitHint(5, 104));    // under the pane
        Assert.False(pane.TryHitHint(5, 50));     // the transcript

        // Home: the cursor on row 0 (buffer 100), the hint two rows further down.
        pane.ShowInput(Long, 0);
        _cursorTop = 100;
        Assert.True(pane.TryHitHint(0, 103));
        Assert.False(pane.TryHitHint(0, 102));

        // A one-row draft: rule 99, row 100, rule 101, hint 102.
        pane.ShowInput("abc", 3);
        Assert.True(pane.TryHitHint(7, 102));
        Assert.False(pane.TryHitHint(7, 103));

        _cursorTop = null;
        Assert.False(pane.TryHitHint(0, 102));    // the console cannot say where the cursor is
    }

    /// <summary>
    /// A selector glyph at the Status bar's end takes a click on both cells it is painted over on a Mac's terminals (2026-12-16, the user's
    /// report: the private chat's 🕶️, alone there, answered on its left half only), and no further; a zone drawn after it keeps its own cells.
    /// </summary>
    [Fact]
    public void HintHitAt_TheStripsLastSelectorGlyph_TakesBothCellsItIsPaintedOver()
    {
        bool was = TextCells.NarrowSelectorSequences;
        try
        {
            TextCells.NarrowSelectorSequences = true;
            Assert.Equal(1, TextCells.Width("🕶️"));
            foreach (string strip in new[] { "🕶️", "🔊 🕶️" })
            {
                int first = TextCells.Width(strip) - 1;
                Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🕶️", first), ScreenPane.HintHitAt(strip, 30, first));
                Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🕶️", first), ScreenPane.HintHitAt(strip, 30, first + 1));
                Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt(strip, 30, first + 2));
                Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", first + 1), ScreenPane.HintHitAt(strip, first + 1, first + 1));
            }

            TextCells.NarrowSelectorSequences = false;   // Windows: two cells of its own, and the one after is the row's
            Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🕶️", 0), ScreenPane.HintHitAt("🕶️", 30, 1));
            Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🕶️", 30, 2));
        }
        finally
        {
            TextCells.NarrowSelectorSequences = was;
        }
    }

    /// <summary>The zones of the standing row (2026-09-18): each strip glyph over its two cells (the separator between them is the row), the trailer from its first cell to the edge, the row elsewhere; pinned through HintHitAt and read through the drawn row.</summary>
    [Fact]
    public void TryHitHint_NamesTheStripGlyph_TheTrailer_OrTheRow()
    {
        // Pure: "🔊 🎤" at 0–1, 2 (a blank), 3–4; the trailer from column 30.
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), ScreenPane.HintHitAt("🔊 🎤", 30, 0));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), ScreenPane.HintHitAt("🔊 🎤", 30, 1));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🔊 🎤", 30, 2));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🎤", 3), ScreenPane.HintHitAt("🔊 🎤", 30, 3));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🎤", 3), ScreenPane.HintHitAt("🔊 🎤", 30, 4));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🔊 🎤", 30, 5));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🔊 🎤", 30, 29));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 30), ScreenPane.HintHitAt("🔊 🎤", 30, 30));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 30), ScreenPane.HintHitAt("🔊 🎤", 30, 38));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("", -1, 0));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🔊", -1, 38));

        // Drawn: a 40-cell pane, the row at 39 cells, the trailer "llama ◕" (7 cells) from column 32.
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Strip = () => "🔊 🎤";
        pane.Trailer = () => "llama";
        pane.TrailerMark = () => "◕";
        pane.Show();
        pane.ShowInput("abc", 3);
        Assert.True(pane.TryHitHint(0, 102, out var hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), hit);
        Assert.True(pane.TryHitHint(4, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🎤", 3), hit);
        Assert.True(pane.TryHitHint(8, 102, out hit));   // "idle"
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.True(pane.TryHitHint(31, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.True(pane.TryHitHint(32, 102, out hit));  // the l of llama
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 32), hit);
        Assert.True(pane.TryHitHint(37, 102, out hit));  // the separator before the mark: the name's zone still
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 32), hit);
        Assert.True(pane.TryHitHint(38, 102, out hit));  // the mark: its own zone since 2026-09-21 (/reasoning)
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Mark, "", 38), hit);
        Assert.False(pane.TryHitHint(32, 101, out _));

        // Without a mark (no reasoning glyph drawn) the trailer runs to the edge.
        pane.TrailerMark = () => "";
        pane.RefreshHint();
        Assert.True(pane.TryHitHint(38, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 34), hit);
        pane.TrailerMark = () => "◕";

        // No model: the right edge is the row.
        pane.Trailer = () => "";
        pane.TrailerMark = () => "";
        pane.RefreshHint();
        Assert.True(pane.TryHitHint(38, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
    }

    /// <summary>The usage zone (2026-09-21): the cells the tally takes on the drawn standing row, behind the trailer and the queued part; nowhere when the hint does not carry it (the timers in its place) or when it is cut.</summary>
    [Fact]
    public void HintHitAt_TheUsageZone_IsTheTallysCells()
    {
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Usage, "", 5), ScreenPane.HintHitAt("🔊", 30, -1, 0, 5, 11, 5));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Usage, "", 5), ScreenPane.HintHitAt("🔊", 30, -1, 0, 5, 11, 15));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🔊", 30, -1, 0, 5, 11, 16));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🔊", 30, -1, 0, 5, 11, 4));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), ScreenPane.HintHitAt("🔊", 30, -1, 0, 5, 11, 1));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 30), ScreenPane.HintHitAt("🔊", 30, -1, 0, 5, 11, 30));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Queued, "", 3), ScreenPane.HintHitAt("🔊", 30, 3, 8, 5, 11, 6));   // the queued part first
        Assert.Equal(ScreenPane.HintHitAt("🔊", 30, 5, 11, 15), ScreenPane.HintHitAt("🔊", 30, 5, 11, -1, 0, 15));
    }

    /// <summary>The mark zone (2026-09-21): from the mark's column to the row's end, ahead of the trailer, which is then the name and the separator; −1 for none.</summary>
    [Fact]
    public void HintHitAt_TheMarkZone_IsTheRowsLastCells()
    {
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Mark, "", 38), ScreenPane.HintHitAt("🔊", 30, 38, -1, 0, -1, 0, 38));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Mark, "", 38), ScreenPane.HintHitAt("🔊", 30, 38, -1, 0, -1, 0, 39));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 30), ScreenPane.HintHitAt("🔊", 30, 38, -1, 0, -1, 0, 37));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 30), ScreenPane.HintHitAt("🔊", 30, 38, -1, 0, -1, 0, 30));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), ScreenPane.HintHitAt("🔊", 30, 38, -1, 0, -1, 0, 29));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 30), ScreenPane.HintHitAt("🔊", 30, -1, -1, 0, -1, 0, 38));   // no mark: the trailer to the edge
        Assert.Equal(ScreenPane.HintHitAt("🔊", 30, 5, 11, -1, 0, 15), ScreenPane.HintHitAt("🔊", 30, -1, 5, 11, -1, 0, 15));
    }

    /// <summary>The drawn rows: the tally the Usage delegate names is its zone where HintText put it; the timers in its place, or an empty tally, leave the row; the busy row's spinner and label are the zone too, the rest of that row the row.</summary>
    [Fact]
    public void TryHitHint_NamesUsage_OnTheTally_AndOnTheBusyRowsSpinner()
    {
        _cursorTop = 100;
        using var pane = Pane();
        string usage = "1.2k / 4.1k · 30%";
        pane.Hint = () => usage;
        pane.Usage = () => usage;
        pane.Strip = () => "🔊";
        pane.Trailer = () => "llama";
        pane.Show();
        pane.ShowInput("abc", 3);
        Assert.True(pane.TryHitHint(0, 102, out var hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), hit);
        Assert.True(pane.TryHitHint(4, 102, out hit));    // the separator
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.True(pane.TryHitHint(5, 102, out hit));    // the 1 of 1.2k: "🔊 · " is five cells
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Usage, "", 5), hit);
        Assert.True(pane.TryHitHint(21, 102, out hit));   // the %
        Assert.Equal(ScreenPane.HintZone.Usage, hit.Zone);
        Assert.True(pane.TryHitHint(22, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.True(pane.TryHitHint(34, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Trailer, hit.Zone);

        // The timers took the tally's place: no zone.
        pane.Hint = () => "⏳ tea 04:59";
        pane.RefreshHint();
        Assert.True(pane.TryHitHint(6, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);

        // Nothing counted yet: no zone.
        pane.Hint = () => "";
        pane.Usage = () => "";
        pane.RefreshHint();
        Assert.True(pane.TryHitHint(6, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);

        // The busy row: "🔊 · " then the frame and " thinking 00:00" (sixteen cells) are the zone, the blank after them the row.
        pane.Hint = () => usage;
        pane.Usage = () => usage;
        using (pane.BeginBusy("thinking"))
        {
            Assert.True(pane.TryHitHint(0, 102, out hit));
            Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), hit);   // the busy row's strip keeps its glyphs (2026-09-24: the brain's mid-turn cancel)
            Assert.True(pane.TryHitHint(4, 102, out hit));    // the separator
            Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
            Assert.True(pane.TryHitHint(5, 102, out hit));
            Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Usage, "", 5), hit);
            Assert.True(pane.TryHitHint(20, 102, out hit));
            Assert.Equal(ScreenPane.HintZone.Usage, hit.Zone);
            Assert.True(pane.TryHitHint(21, 102, out hit));
            Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        }

        // The standing row again after the turn.
        Assert.True(pane.TryHitHint(5, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Usage, "", 5), hit);
    }

    /// <summary>
    /// The embedded model's load (2026-10-01, the review's finding: a double-click on the tally beside the load's spinner
    /// cancelled the load): a label <see cref="ScreenPane.LabelZone"/> takes stays ahead of the tally, and its zone is the
    /// frame, its blank and the label with its time; the tally after it stays Usage.
    /// </summary>
    [Fact]
    public void TryHitHint_NamesLabel_OnTheSpinnerAndALabelZoneTakes_TheTallyStaysUsage()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Strip = () => "🔊";
        pane.BusyUsage = () => "1.2k";
        pane.LabelZone = label => label == "🦙 x";
        pane.Show();
        pane.ShowInput("", 0);

        // "🔊 · " (five cells), the frame at 5, a blank, "🦙 x 00:00" from 7 (ten cells), " · ", then "1.2k" from 20.
        using (pane.BeginBusy("🦙 x"))
        {
            Assert.True(pane.TryHitHint(5, 102, out var hit));
            Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Label, "", 5), hit);
            Assert.True(pane.TryHitHint(16, 102, out hit));   // the time's last digit
            Assert.Equal(ScreenPane.HintZone.Label, hit.Zone);
            Assert.True(pane.TryHitHint(20, 102, out hit));
            Assert.Equal(ScreenPane.HintZone.Usage, hit.Zone);
            Assert.True(pane.TryHitHint(23, 102, out hit));
            Assert.Equal(ScreenPane.HintZone.Usage, hit.Zone);
        }

        // Any other label is no Label zone: the spinner is Usage again.
        using (pane.BeginBusy("thinking"))
        {
            Assert.True(pane.TryHitHint(5, 102, out var hit));
            Assert.Equal(ScreenPane.HintZone.Usage, hit.Zone);
        }
    }

    /// <summary>
    /// A label <see cref="ScreenPane.HideLabel"/> takes (2026-11-27, the ComfyUI generation's: its time is on the lower rule) leaves the busy
    /// row, its clock with it: the spinner and the tally alone, and no Label zone; any other label is drawn as before.
    /// </summary>
    [Fact]
    public void AHiddenLabel_LeavesTheBusyRow_TheSpinnerAndTheTallyStay()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.BusyUsage = () => "1.2k";
        pane.HideLabel = label => label == "🎨";
        pane.Show();
        pane.ShowInput("", 0);

        int mark = Output.Length;
        using (pane.BeginBusy("🎨"))
        {
            string drawn = Output[mark..];
            Assert.Contains("1.2k", drawn);
            Assert.DoesNotContain("🎨", drawn);
            Assert.DoesNotContain("00:00", drawn);
            Assert.True(pane.TryHitHint(2, 102, out var hit));
            Assert.Equal(ScreenPane.HintZone.Usage, hit.Zone);
        }

        mark = Output.Length;
        using (pane.BeginBusy("thinking"))
        {
            Assert.Contains("thinking 00:00", Output[mark..]);
        }

        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Label, "", 9), ScreenPane.HintHitAt("", -1, -1, -1, 0, 5, 12, 9, 4, 10));
        Assert.Equal(ScreenPane.HintZone.Usage, ScreenPane.HintHitAt("", -1, -1, -1, 0, 5, 12, 9, 4, 8).Zone);
    }

    /// <summary>The busy row's strip (2026-09-24): a zone only when drawn whole — a strip the fit cut is no button.</summary>
    [Fact]
    public void TryHitHint_OnTheBusyRow_AStripCutByTheFit_IsNoZone()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "";
        pane.Strip = () => "🧠 🔊 🎤";
        pane.Show();
        pane.ShowInput("abc", 3);
        using (pane.BeginBusy("thinking"))
        {
            Assert.True(pane.TryHitHint(0, 102, out var hit));
            Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🧠", 0), hit);   // whole at 40 columns
        }

        _console.Profile.Width = 9;   // "🧠 🔊 🎤 · " is eleven cells; the frame and the fit leave six
        pane.RefreshHint();
        using (pane.BeginBusy("thinking"))
        {
            Assert.True(pane.TryHitHint(0, 102, out var hit));
            Assert.NotEqual(ScreenPane.HintZone.Strip, hit.Zone);
        }
    }

    [Fact]
    public void HintZone_Scrolled_KeepsItsNumber()
    {
        // The zone's number sits under every strip key (InputLine.HintPairKey: 8 + column). Since 2026-10-01 the zone is
        // the scroll's own row over the upper rule, never the hint row's (the scrolled flag of HintHitAt went with it).
        Assert.Equal(4, (int)ScreenPane.HintZone.Scrolled);
    }

    [Fact]
    public void TryHitHint_NamesScrolled_WhileScrolled_AndRowAgainAtTheBottom_UnderTheBusyRowToo()
    {
        _cursorTop = 100;
        using var pane = Scrollable();
        pane.Hint = () => "idle";
        pane.Strip = () => "🔊";
        pane.Trailer = () => "llama";
        pane.ShowInput("abc", 3);
        Assert.True(pane.TryHitHint(8, 102, out var hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.False(pane.TryHitHint(8, 98, out _));   // the transcript's last row at the bottom

        // Scrolled (2026-10-01): the scroll's row, over the upper rule (99), is Scrolled at any column; the hint row keeps
        // its zones — the row, the glyph, the model name — and the region's rows above are no hint.
        pane.ScrollPage(-1);
        Assert.True(pane.Scrolled);
        Assert.True(pane.TryHitHint(8, 98, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Scrolled, "", -1), hit);
        Assert.True(pane.TryHitHint(0, 98, out hit));
        Assert.Equal(ScreenPane.HintZone.Scrolled, hit.Zone);
        Assert.False(pane.TryHitHint(8, 97, out _));
        Assert.False(pane.TryHitHint(8, 99, out _));
        Assert.True(pane.TryHitHint(8, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.True(pane.TryHitHint(0, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), hit);
        Assert.True(pane.TryHitHint(38, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Trailer, hit.Zone);

        // Under the busy row the same: the spinner and its label are Usage while scrolled too, the scroll's row Scrolled.
        using (pane.BeginBusy("thinking"))
        {
            Assert.True(pane.TryHitHint(0, 102, out hit));
            Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), hit);
            Assert.True(pane.TryHitHint(8, 102, out hit));
            Assert.Equal(ScreenPane.HintZone.Usage, hit.Zone);
            Assert.True(pane.TryHitHint(30, 102, out hit));
            Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
            Assert.True(pane.TryHitHint(8, 98, out hit));
            Assert.Equal(ScreenPane.HintZone.Scrolled, hit.Zone);
            pane.ScrollToEnd();
            Assert.False(pane.TryHitHint(8, 98, out _));
            Assert.True(pane.TryHitHint(8, 102, out hit));
            Assert.Equal(ScreenPane.HintZone.Usage, hit.Zone);
        }

        pane.ScrollPage(-1);
        Assert.True(pane.TryHitHint(8, 98, out hit));
        Assert.Equal(ScreenPane.HintZone.Scrolled, hit.Zone);
        pane.ScrollToEnd();
        Assert.False(pane.Scrolled);
        Assert.False(pane.TryHitHint(8, 98, out _));
        Assert.True(pane.TryHitHint(8, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
    }

    /// <summary>Under an overlay the hint row is the overlay's (its reader takes the click); lifted, or with no pane, nothing.</summary>
    [Fact]
    public void TryHitHint_IsFalse_UnderAnOverlay_WhileLifted_OrWithoutThePane()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.ShowInput("abc", 3);
        Assert.True(pane.TryHitHint(0, 102));

        pane.ShowOverlay(new Markup("a\nb\nc"), "hint");
        Assert.False(pane.TryHitHint(0, 102));
        Assert.False(pane.TryHitHint(0, 104));    // where the overlay's hint row is
        pane.CloseOverlay();
        Assert.True(pane.TryHitHint(0, 102));

        using (pane.Batch())
        {
            Assert.False(pane.TryHitHint(0, 102));
        }

        Assert.True(pane.TryHitHint(0, 102));

        using var plain = Pane(geometry: false);
        Assert.False(plain.TryHitHint(0, 102));
    }

    /// <summary>An overlay shown with close ends its first row in the × glyph at column width − 2 (2026-09-18); one shown without, or with the glyph switched off, or too wide for the gap, does not.</summary>
    [Fact]
    public void ShowOverlay_WithClose_PutsTheCloseGlyphAtTheFirstRowsRightEdge()
    {
        _console.Profile.Width = 20;
        _console.Profile.Height = 8;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();

        pane.ShowOverlay(new Markup("Title" + "\n" + "b"), "hint", close: true);
        Assert.Contains("\n" + Rule(20) + "\nTitle             " + ScreenPane.CloseGlyph + "\nb\n" + Rule(20), Output);
        Assert.Equal(19, TextCells.Width("Title             " + ScreenPane.CloseGlyph));

        // Without close (the input line's completion list): the row as given.
        int mark = Output.Length;
        pane.ShowOverlay(new Markup("Title" + "\n" + "b"), "hint");
        Assert.Contains("\nTitle\nb\n", Output[mark..]);
        Assert.DoesNotContain(ScreenPane.CloseGlyph, Output[mark..]);

        // A first row that leaves less than the gap and the glyph before the last column goes without.
        mark = Output.Length;
        pane.ShowOverlay(new Markup("1234567890123456" + "\n" + "b"), "hint", close: true);   // 16 cells: 16 + 2 + 1 = 19 fits
        Assert.Contains("\n1234567890123456  " + ScreenPane.CloseGlyph + "\n", Output[mark..]);
        mark = Output.Length;
        pane.ShowOverlay(new Markup("12345678901234567" + "\n" + "b"), "hint", close: true);  // 17: no room
        Assert.Contains("\n12345678901234567\nb\n", Output[mark..]);
        Assert.DoesNotContain(ScreenPane.CloseGlyph, Output[mark..]);
    }

    /// <summary>TryHitClose: the glyph's cell, the gap cell before it and the last column, on the overlay's first row alone; nothing when no glyph was drawn.</summary>
    [Fact]
    public void TryHitClose_IsTheGlyphAndItsNeighbours_OnTheFirstRow()
    {
        _console.Profile.Width = 20;
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        Assert.False(pane.TryHitClose(18, 100));   // no overlay

        pane.ShowOverlay(new Markup("a" + "\n" + "b" + "\n" + "c"), "hint", close: true);
        Assert.True(pane.TryHitClose(18, 100));    // the glyph (column width − 2)
        Assert.True(pane.TryHitClose(17, 100));    // the gap cell before it
        Assert.True(pane.TryHitClose(19, 100));    // the last column
        Assert.False(pane.TryHitClose(16, 100));
        Assert.False(pane.TryHitClose(0, 100));
        Assert.False(pane.TryHitClose(18, 101));   // the second content row
        Assert.False(pane.TryHitClose(18, 99));    // the upper rule
        Assert.True(pane.TryHitOverlay(18, 100, out int row) && row == 0);   // the row itself still answers

        using (pane.Batch())
        {
            Assert.False(pane.TryHitClose(18, 100));
        }

        // With a slot the first row is the overlay's rows plus the input row above the cursor.
        pane.ShowOverlay(new Markup("a" + "\n" + "b"), "hint", input: true, close: true);
        pane.ShowInput("abc", 3);
        Assert.True(pane.TryHitClose(18, 98));
        Assert.False(pane.TryHitClose(18, 100));

        // No glyph drawn: no hit.
        pane.ShowOverlay(new Markup("a" + "\n" + "b"), "hint");
        Assert.False(pane.TryHitClose(18, 100));

        _cursorTop = null;
        pane.ShowOverlay(new Markup("a" + "\n" + "b"), "hint", close: true);
        Assert.False(pane.TryHitClose(18, 100));
    }
    /// <summary>TryHitOutside (2026-09-18): the transcript, either rule and the hint row while a close-overlay is drawn; never its rows or its slot, never the input line's completion list (no close), nothing lifted, batched or without a cursor.</summary>
    [Fact]
    public void TryHitOutside_IsTheTranscriptTheRulesAndTheHintRow_NotTheOverlayItsSlotOrTheCompletionList()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        Assert.False(pane.TryHitOutside(0, 50));    // no overlay

        pane.ShowOverlay(new Markup("a\nb\nc"), "hint", close: true);
        Assert.True(pane.TryHitOutside(5, 50));     // the transcript
        Assert.True(pane.TryHitOutside(0, 99));     // the upper rule
        Assert.False(pane.TryHitOutside(0, 100));   // the rows
        Assert.False(pane.TryHitOutside(39, 102));
        Assert.True(pane.TryHitOutside(0, 103));    // the lower rule
        Assert.True(pane.TryHitOutside(0, 104));    // the hint row
        Assert.True(pane.TryHitOutside(0, 200));    // below the screen: off the pane still

        using (pane.Batch())
        {
            Assert.False(pane.TryHitOutside(0, 99));
        }

        // With a slot: the overlay's rows and the input row under them are the pane, the rules either side are not.
        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true, close: true);
        pane.ShowInput("abc", 3);
        Assert.True(pane.TryHitOutside(0, 97));
        Assert.False(pane.TryHitOutside(0, 98));
        Assert.False(pane.TryHitOutside(0, 99));
        Assert.False(pane.TryHitOutside(0, 100));   // the slot
        Assert.True(pane.TryHitOutside(0, 101));
        Assert.True(pane.TryHitOutside(0, 102));

        // The line's own completion list is shown without close: a double-click on the transcript never closes it.
        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        Assert.False(pane.TryHitOutside(0, 50));
        Assert.False(pane.TryHitOutside(0, 102));

        pane.CloseOverlay();
        Assert.False(pane.TryHitOutside(0, 50));

        _cursorTop = null;
        pane.ShowOverlay(new Markup("a\nb"), "hint", close: true);
        Assert.False(pane.TryHitOutside(0, 50));

        using var plain = Pane(geometry: false);
        Assert.False(plain.TryHitOutside(0, 50));
    }

    /// <summary>Dismiss sets Dismissed only while an overlay is drawn; CloseOverlay clears it (the top host's close), Close too.</summary>
    [Fact]
    public void Dismiss_SetsOnlyUnderAnOverlay_AndCloseOverlayClearsIt()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.Dismiss();
        Assert.False(pane.Dismissed);

        pane.ShowOverlay(new Markup("a\nb"), "hint", close: true);
        pane.Dismiss();
        Assert.True(pane.Dismissed);
        pane.ShowOverlay(new Markup("c"), "hint", close: true);   // a nested page drawn: the signal stands
        Assert.True(pane.Dismissed);
        pane.CloseOverlay();
        Assert.False(pane.Dismissed);

        pane.ShowOverlay(new Markup("a\nb"), "hint", close: true);
        pane.Dismiss();
        pane.Close();
        Assert.False(pane.Dismissed);

        using var plain = Pane(geometry: false);
        plain.Dismiss();
        Assert.False(plain.Dismissed);
    }

    /// <summary>Without a slot the hidden cursor rests on the overlay's first row, so that row IS the cursor's buffer row.</summary>
    [Fact]
    public void TryHitOverlay_WithoutASlot_MapsTheContentRows_FromTheCursorsRow()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        Assert.False(pane.TryHitOverlay(0, 100, out _));   // no overlay drawn

        pane.ShowOverlay(new Markup("a\nb\nc"), "hint");
        Assert.Equal(3, pane.OverlayRows);

        Assert.True(pane.TryHitOverlay(0, 100, out int row));
        Assert.Equal(0, row);
        Assert.True(pane.TryHitOverlay(39, 102, out row));   // any column
        Assert.Equal(2, row);
        Assert.False(pane.TryHitOverlay(0, 99, out _));     // the upper rule
        Assert.False(pane.TryHitOverlay(0, 103, out _));    // the lower rule

        pane.CloseOverlay();
        Assert.False(pane.TryHitOverlay(0, 100, out _));
    }

    /// <summary>With a slot the cursor is on its input row under the content, so the content starts that many rows above.</summary>
    [Fact]
    public void TryHitOverlay_WithASlot_CountsUpFromTheInputRow()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        pane.ShowInput("abc", 3);

        Assert.True(pane.TryHitOverlay(0, 98, out int row));
        Assert.Equal(0, row);
        Assert.True(pane.TryHitOverlay(0, 99, out row));
        Assert.Equal(1, row);
        Assert.False(pane.TryHitOverlay(0, 100, out _));   // the slot: TryHitInput's
        Assert.True(pane.TryHitInput(3, 100, out _));
    }

    [Fact]
    public void TryHitOverlay_IsFalse_WhileLifted_OrWithoutACursorRow()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint");
        Assert.True(pane.TryHitOverlay(0, 101, out _));

        using (pane.Batch())
        {
            Assert.False(pane.TryHitOverlay(0, 101, out _));
        }

        Assert.True(pane.TryHitOverlay(0, 101, out _));
        _cursorTop = null;
        Assert.False(pane.TryHitOverlay(0, 101, out _));
    }

    [Fact]
    public void BeginBusy_UnderAnOverlay_ShowsTheSpinnerInTheHintRow()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 8;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "hint");
        int mark = Output.Length;

        using (pane.BeginBusy("listing voices"))
        {
            // Down over the two content rows and the lower rule, the spinner row, back up; the cursor stays hidden.
            string written = Output[mark..];
            Assert.StartsWith("\e[?2026h\e[?25l\e[3B\e[20D", written);
            Assert.Contains(Theme.SpinnerFrames[0] + " listing voices", Strip(written));
            Assert.EndsWith("\e[K\e[3A\e[20D\e[?2026l", written);
            Assert.DoesNotContain("\e[?25h", written);

            _time.Advance(ScreenPane.Tick);
            Assert.Contains(Theme.SpinnerFrames[1] + " listing voices", Strip(Output[mark..]));
        }

        // The overlay's hint again, and the overlay untouched.
        Assert.EndsWith("hint\e[0m\e[K\e[3A\e[20D\e[?2026l", Output);
        Assert.True(pane.OverlayOpen);

        // With an input slot the cursor comes back to its cell, shown.
        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        pane.ShowInput("xy", 2);
        mark = Output.Length;
        using (pane.BeginBusy("listing"))
        {
            Assert.EndsWith("\e[K\e[2A\e[20D\e[4C\e[?25h\e[?2026l", Output);
        }
    }

    /// <summary>Without the escape sequences and with plain line breaks (an ANSI-emitting <see cref="TestConsole"/> writes <c>Environment.NewLine</c>).</summary>
    // ── The selection ───────────────────────────────────────────────────────

    [Theory]
    [InlineData("abcdef", 0, 2, 5, "ab|cde|f", "U,S,U")]         // inside the row
    [InlineData("abcdef", 0, 0, 6, "abcdef", "S")]               // the whole row
    [InlineData("abcdef", 0, 0, 3, "abc|def", "S,U")]            // from the start
    [InlineData("abcdef", 0, 4, 6, "abcd|ef", "U,S")]            // to the end
    [InlineData("abcdef", 0, 4, 4, "abcdef", "U")]               // empty: nothing selected
    [InlineData("abcdef", 0, -1, -1, "abcdef", "U")]             // none
    [InlineData("abcdef", 10, 2, 5, "abcdef", "U")]              // before the row (row starts at 10)
    [InlineData("abcdef", 10, 20, 25, "abcdef", "U")]            // after the row
    [InlineData("abcdef", 10, 5, 12, "ab|cdef", "S,U")]          // across the row's start (the wrap)
    [InlineData("abcdef", 10, 14, 30, "abcd|ef", "U,S")]         // across the row's end
    [InlineData("abcdef", 10, 0, 100, "abcdef", "S")]            // everything
    [InlineData("", 0, -1, -1, "", "U")]                         // an empty row is one empty run
    public void RowRuns_Selection_IsPinned(string row, int rowStart, int start, int end, string texts, string styles)
    {
        var runs = ScreenPane.RowRuns(row, rowStart, start, end, Array.Empty<(int, int)>());
        Assert.Equal(texts, string.Join('|', runs.Select(r => r.Text)));
        Assert.Equal(styles, string.Join(',', runs.Select(r => StyleName(r.Style))));
    }

    [Theory]
    [InlineData("abcdef", 0, -1, -1, "1:3", "a|bcd|ef", "U,P,U")]          // a label inside the row
    [InlineData("abcdef", 0, -1, -1, "0:6", "abcdef", "P")]                // the whole row is a label
    [InlineData("abcdef", 10, -1, -1, "8:4", "ab|cdef", "P,U")]            // a label wrapped in from the row before
    [InlineData("abcdef", 10, -1, -1, "14:10", "abcd|ef", "U,P")]          // a label wrapping out
    [InlineData("abcdef", 0, -1, -1, "0:2,4:2", "ab|cd|ef", "P,U,P")]      // two labels
    [InlineData("abcdef", 0, 2, 4, "1:4", "a|b|cd|e|f", "U,P,S,P,U")]      // the selection wins over a label
    [InlineData("abcdef", 0, 0, 6, "1:4", "abcdef", "S")]                  // selected whole: one run
    public void RowRuns_Labels_ArePinned(string row, int rowStart, int start, int end, string labels, string texts, string styles)
    {
        var ranges = labels.Split(',').Select(l => l.Split(':')).Select(l => (int.Parse(l[0]), int.Parse(l[1]))).ToList();
        var runs = ScreenPane.RowRuns(row, rowStart, start, end, ranges);
        Assert.Equal(texts, string.Join('|', runs.Select(r => r.Text)));
        Assert.Equal(styles, string.Join(',', runs.Select(r => StyleName(r.Style))));
    }

    private static string StyleName(Style style) =>
        style.Equals(Theme.SelectedText) ? "S" : style.Equals(Theme.PasteLabel) ? "P" : style.Equals(Theme.User) ? "U" : "?";

    [Fact]
    public void APasteLabel_IsDrawnInItsOwnStyle_AndTheSelectionCoversIt()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();

        int mark = Output.Length;
        pane.ShowInput("ab[📋 #1 +5 lines]c", 1, -1, new[] { (2, "[📋 #1 +5 lines]".Length) });
        string written = Output[mark..];
        Assert.Equal("ab[📋 #1 +5 lines]c", Strip(written).TrimEnd());
        Assert.Matches(@"ab(\e\[[0-9;]*m)+\[📋 #1 \+5 lines\](\e\[[0-9;]*m)+c", written);

        mark = Output.Length;
        pane.ShowInput("ab[📋 #1 +5 lines]c", "ab[📋 #1 +5 lines]c".Length, 0, new[] { (2, "[📋 #1 +5 lines]".Length) });
        written = Output[mark..];
        // Everything selected: one run, no label style in it.
        Assert.Contains("ab[📋 #1 +5 lines]c", written);
    }

    [Fact]
    public void ASelection_IsDrawnAsItsOwnRun_AndWithoutOneTheRowIsAsBefore()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();

        int mark = Output.Length;
        pane.ShowInput("abcde", 5, 2);
        string written = Output[mark..];
        Assert.Equal("abcde", Strip(written).TrimEnd());
        // "ab" in the user's style, then a new style for "cde": the two never share a run.
        Assert.Matches(@"ab(\e\[[0-9;]*m)+cde", written);
        Assert.DoesNotContain("abcde", written);

        // The anchor at the cursor is no selection; −1 is none: one run, as it always was.
        mark = Output.Length;
        pane.ShowInput("abcde", 5, 5);
        Assert.Contains("abcde", Output[mark..]);
        mark = Output.Length;
        pane.ShowInput("abcde", 5);
        Assert.Contains("abcde", Output[mark..]);

        // Anchored after the cursor, drawn across a redraw (the row count changes): the same split.
        mark = Output.Length;
        pane.ShowInput(Long, 0, 4);
        written = Output[mark..];
        Assert.Matches(Long[..4] + @"(\e\[[0-9;]*m)+" + System.Text.RegularExpressions.Regex.Escape(Long[4..Row0.Length]), written);
    }

    [Fact]
    public void ASelectionAcrossTheWrap_HighlightsTheTailOfOneRow_AndTheHeadOfTheNext()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();

        // From two characters before the break to two characters into the second row.
        int breakAt = Row0.Length;
        int mark = Output.Length;
        pane.ShowInput(Long, breakAt + 3, breakAt - 2);
        string written = Output[mark..];
        string tail = Row0[^2..];
        string head = Row1[..2];
        Assert.Matches(System.Text.RegularExpressions.Regex.Escape(Row0[..^2]) + @"(\e\[[0-9;]*m)+" + System.Text.RegularExpressions.Regex.Escape(tail), written);
        Assert.Matches(@"(\e\[[0-9;]*m)+" + System.Text.RegularExpressions.Regex.Escape(head) + @"(\e\[[0-9;]*m)+" + System.Text.RegularExpressions.Regex.Escape(Row1[2..]), written);
        Assert.Equal(InputLine.PromptGlyph + Row0 + "\n" + InputLine.ContinuationIndent + Row1, Strip(written).Split(Rule(40))[1].Trim('\n'));
    }

    [Fact]
    public void CommitAndClear_ForgetTheSelection()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.ShowInput("abcde", 5, 2);
        pane.ClearInput();

        int mark = Output.Length;
        pane.ShowInput("abcde", 5);
        Assert.Contains("abcde", Output[mark..]);
    }

    // ── Placeholder ─────────────────────────────────────────────────────────

    private const string Ghost = "Type a message or /help for more info";   // 37 cells: the row at width 40 exactly

    [Fact]
    public void Placeholder_Default_IsEmpty_AndDrawsNothing()
    {
        using var pane = Pane();
        Assert.Equal("", pane.Placeholder);
        Assert.Throws<ArgumentNullException>(() => pane.Placeholder = null!);
        pane.Show();
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Theory]
    [InlineData(40, "Type a message or /help for more info")]
    [InlineData(30, "Type a message or /help fo…")]
    [InlineData(3, "…")]
    public void PlaceholderRow_IsPinned(int width, string expected) =>
        Assert.Equal(expected, ScreenPane.PlaceholderRow(Ghost, width));

    [Fact]
    public void Placeholder_IsDrawnOnTheEmptyRow_AndTheCursorStaysAfterTheGlyph()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Placeholder = Ghost;
        pane.Show();

        // The ghost after the glyph; the cursor placed from the hint row as ever: up, column 0, past the glyph.
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + Ghost + "\n" + Rule(40) + "\n", Strip(Output));
        Assert.EndsWith("\e[K\e[2A\e[40D\e[2C\e[?25h", Output);
        Assert.Equal(1, pane.InputRows);
    }

    [Fact]
    public void Placeholder_IsCutToTheRow_AtANarrowWindow()
    {
        _console.Profile.Width = 30;
        using var pane = Pane();
        pane.Placeholder = Ghost;
        pane.Show();

        Assert.EndsWith(Rule(30) + "\n" + InputLine.PromptGlyph + "Type a message or /help fo…\n" + Rule(30) + "\n", Output);
    }

    /// <summary><c>Interface › Input ghost</c> off (2026-12-14, the user's ask): the empty row stays clean, and on again the ghost is back at the next draw.</summary>
    [Fact]
    public void Placeholder_GhostShownOff_LeavesTheRowClean_AndOnBringsItBack()
    {
        bool shown = false;
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Placeholder = Ghost;
        pane.GhostShown = () => shown;
        Assert.Throws<ArgumentNullException>(() => pane.GhostShown = null!);
        pane.Show();
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Strip(Output));
        pane.ShowInput("a", 1);
        pane.ShowInput("", 0);
        Assert.DoesNotContain(Ghost, Strip(Output));

        // On again: the next empty draft shows it.
        shown = true;
        int mark = Output.Length;
        pane.ShowInput("a", 1);
        pane.ShowInput("", 0);
        Assert.EndsWith(Ghost, Strip(Output[mark..]));
    }

    [Fact]
    public void Placeholder_TheFirstKey_BlanksIt_InPlace_AndAnEmptyDraftBringsItBack()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Placeholder = Ghost;
        pane.Show();
        int draws = Draws;

        int mark = Output.Length;
        pane.ShowInput("a", 1);
        // One cell of draft, the 36 the ghost still held blanked, the cursor back over the blanks.
        Assert.Equal(draws, Draws);
        Assert.EndsWith("a" + new string(' ', 36), Strip(Output[mark..]));
        Assert.EndsWith("\e[36D", Output[mark..]);

        mark = Output.Length;
        pane.ShowInput("", 0);
        // The ghost over the draft's one cell, wider than it: no blanks, the cursor back to the glyph.
        Assert.Equal(draws, Draws);
        Assert.EndsWith(Ghost, Strip(Output[mark..]));
        Assert.EndsWith("\e[37D", Output[mark..]);

        mark = Output.Length;
        pane.ClearInput();
        Assert.Equal(draws, Draws);
        Assert.EndsWith(Ghost, Strip(Output[mark..]));
        Assert.EndsWith("\e[37D", Output[mark..]);
    }

    [Fact]
    public void Placeholder_IsNotDrawn_UnderTheSpinner_AndComesBackAfter()
    {
        using var pane = Pane();
        pane.Placeholder = Ghost;
        pane.Show();
        int draws = Draws;

        int mark = Output.Length;
        var busy = pane.BeginBusy("thinking");
        // The hint row again, then the row's 37 cells blanked in place.
        Assert.Equal(draws, Draws);
        Assert.Contains("thinking", Output[mark..]);
        Assert.EndsWith(new string(' ', 37), Output[mark..]);

        pane.PreviewInput("q");
        Assert.EndsWith("q", Output);

        mark = Output.Length;
        busy.Dispose();
        // The draft typed ahead stays; nothing but the hint row is redrawn.
        Assert.DoesNotContain(Ghost, Output[mark..]);

        pane.ShowInput("", 0);
        Assert.EndsWith(Ghost, Output);

        mark = Output.Length;
        using (pane.BeginBusy("thinking"))
        {
            Assert.EndsWith(new string(' ', 37), Output[mark..]);
            mark = Output.Length;
        }

        Assert.EndsWith(Ghost, Output[mark..]);
        Assert.Equal(draws, Draws);
    }

    [Fact]
    public void Placeholder_IsNotDrawn_InAnOverlaySlot_AndReturnsWhenItCloses()
    {
        using var pane = Pane();
        pane.Placeholder = Ghost;
        pane.Show();

        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        Assert.Contains("\na\nb\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\nhint", Output);
        Assert.DoesNotContain(Ghost, Output[Output.LastIndexOf("\na\nb\n", StringComparison.Ordinal)..]);

        pane.ShowInput("x", 1);
        pane.CommitInput("x");
        Assert.DoesNotContain(Ghost, Output[Output.LastIndexOf("\na\nb\n", StringComparison.Ordinal)..]);

        pane.CloseOverlay();
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + Ghost + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void Placeholder_ComesBack_AfterACommit_AndFollowsAResize()
    {
        using var pane = Pane();
        pane.Placeholder = Ghost;
        pane.Show();
        pane.ShowInput("hello", 5);
        pane.CommitInput("hello");

        Assert.EndsWith(InputLine.PromptGlyph + "hello\n" + new string('\n', 5) + Rule(40) + "\n" + InputLine.PromptGlyph + Ghost + "\n" + Rule(40) + "\n", Output);

        _console.Profile.Width = 30;
        _time.Advance(ScreenPane.Tick);
        Assert.EndsWith(Rule(30) + "\n" + InputLine.PromptGlyph + "Type a message or /help fo…\n" + Rule(30) + "\n", Output);
    }

    // ── The ghost's rotating tail (2026-12-12, the user's ask) ──────────────

    private static readonly string[] Tail = ["/a1", "/b22", "/c333", "/d4444"];

    /// <summary>The width whose input row has <paramref name="room"/> cells.</summary>
    private static int WidthFor(int room) => Enumerable.Range(1, 400).First(w => InputLine.AvailableCells(w) == room);

    /// <summary>
    /// The lead, then whole entries while they fit, at most three, from the start on and wrapping; the emoji button's room left; a lead too
    /// wide cut as before, with no tail; never an entry cut.
    /// </summary>
    [Fact]
    public void PlaceholderRow_WithATail_WholeEntries_AtMostThree_Wrapping()
    {
        const string Lead = "Lead";
        const string Three = "Lead · /a1 · /b22 · /c333";   // 25 cells
        Assert.Equal(Three, ScreenPane.PlaceholderRow(Lead, Tail, 0, WidthFor(25), emojiButton: false));
        Assert.Equal("Lead · /a1 · /b22", ScreenPane.PlaceholderRow(Lead, Tail, 0, WidthFor(24), emojiButton: false));   // one cell short: whole ones only
        Assert.Equal(Three, ScreenPane.PlaceholderRow(Lead, Tail, 0, 200, emojiButton: false));                            // never a fourth
        Assert.Equal("Lead · /d4444 · /a1 · /b22", ScreenPane.PlaceholderRow(Lead, Tail, 3, 200, emojiButton: false));    // wraps
        Assert.Equal(Three, ScreenPane.PlaceholderRow(Lead, Tail, 4, 200, emojiButton: false));
        Assert.Equal(Three, ScreenPane.PlaceholderRow(Lead, Tail, 0, WidthFor(25 + ScreenPane.EmojiButtonCells), emojiButton: true));
        Assert.Equal("Lead · /a1 · /b22", ScreenPane.PlaceholderRow(Lead, Tail, 0, WidthFor(24 + ScreenPane.EmojiButtonCells), emojiButton: true));
        Assert.Equal("Lead", ScreenPane.PlaceholderRow(Lead, Tail, 0, WidthFor(9), emojiButton: false));                  // no room for "/a1"
        Assert.Equal("Lead", ScreenPane.PlaceholderRow(Lead, [], 0, 200, emojiButton: false));
        Assert.Equal("Type a message or /help fo…", ScreenPane.PlaceholderRow(Ghost, Tail, 0, 30, emojiButton: false));    // the narrow cut, as today
    }

    /// <summary>The pool: /help's Basic list less the lead's five and /exit, A to Z (35 commands since /catalog joined it, 2026-12-23).</summary>
    [Fact]
    public void ThePlaceholderPool_IsTheBasicListLessTheLeadAndExit()
    {
        var pool = NeonSidekick.App.ChatScreen.PlaceholderPool;
        Assert.Equal(35, pool.Count);   // /catalog joined the basic list 2026-12-23; /hf joined the basic list 2026-12-20; /msgclear left it 2026-12-14 (/clear history)
        Assert.Equal(pool.Order(StringComparer.Ordinal), pool);
        foreach (string lead in new[] { "/help", "/settings", "/tools", "/usage", "/about" })
        {
            Assert.Contains(lead, NeonSidekick.App.ChatScreen.InputPlaceholder);
            Assert.DoesNotContain(lead, pool);
        }

        Assert.DoesNotContain("/exit", pool);
        Assert.DoesNotContain("/export", pool);   // 2026-12-23: the row shows most often with nothing to export yet

        Assert.All(pool, command => Assert.Contains(command, NeonSidekick.App.SlashCommands.BasicCommands));
    }

    /// <summary>
    /// Each showing of the ghost starts where the last stopped (a key then a Backspace to nothing, the spinner's end, an overlay's close); a
    /// tick and a resize redraw from the same start, never advancing it.
    /// </summary>
    [Fact]
    public void PlaceholderTail_AdvancesOncePerShowing_NotPerRedrawOrResize()
    {
        using var pane = Pane();
        pane.Placeholder = "L";
        pane.PlaceholderTail = ["/a", "/b", "/c", "/d", "/e"];
        pane.GhostStart = _ => 0;
        pane.Show();
        Assert.EndsWith(InputLine.PromptGlyph + "L · /a · /b · /c\n" + Rule(40) + "\n", Output);   // the first showing at 0

        _time.Advance(ScreenPane.Tick);
        _console.Profile.Width = 60;
        _time.Advance(ScreenPane.Tick);   // a resize: the same start
        Assert.EndsWith(InputLine.PromptGlyph + "L · /a · /b · /c\n" + Rule(60) + "\n", Output);

        pane.ShowInput("x", 1);
        pane.ShowInput("", 0);            // a Backspace to nothing: the next three
        Assert.EndsWith("L · /d · /e · /a", Output);

        int mark = Output.Length;
        using (pane.BeginBusy("thinking"))
        {
            mark = Output.Length;
        }

        Assert.EndsWith("L · /b · /c · /d", Output[mark..]);   // the spinner's end

        pane.ShowOverlay(new Markup("a\nb"), "hint", input: true);
        pane.CloseOverlay();
        Assert.EndsWith(InputLine.PromptGlyph + "L · /e · /a · /b\n" + Rule(60) + "\n", Output);   // an overlay's close
        _console.Profile.Width = 40;
        _time.Advance(ScreenPane.Tick);
        Assert.EndsWith(InputLine.PromptGlyph + "L · /e · /a · /b\n" + Rule(40) + "\n", Output);   // both draws, one showing
    }

    // ── The live slot ───────────────────────────────────────────────────────

    private static RawText LinesOf(int count, string prefix = "l") =>
        new(string.Join("\n", Enumerable.Range(1, count).Select(i => prefix + i)));

    [Fact]
    public void SetLive_DrawsNothingUntilTheTick_ThenTheBlockAboveThePadding()
    {
        using var pane = Pane();
        pane.Show();
        int draws = Draws;

        pane.SetLive(new RawText("one\ntwo"));
        Assert.True(pane.LiveOpen);
        Assert.Equal(draws, Draws);
        Assert.Equal(0, pane.LiveRows);

        _time.Advance(ScreenPane.Tick);

        // The flow still at row 0: the two live rows, then four padding rows, then the pane.
        Assert.Equal(draws + 1, Draws);
        Assert.Equal(2, pane.LiveRows);
        Assert.Equal(4, pane.Padding);
        Assert.Equal(0, pane.FlowRow);
        Assert.EndsWith("one\ntwo\n" + new string('\n', 4) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);

        // Nothing changed: the next tick redraws nothing.
        draws = Draws;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(draws, Draws);
    }

    [WindowsFact]
    public void SetLive_Again_LiftsOverTheLiveRows_AndLaysTheBlockOutAgain()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new RawText("a"));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(1, pane.LiveRows);
        Assert.Equal(1, pane.Padding);

        pane.SetLive(new RawText("a\nb"));
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        string written = Output[mark..];

        // Up over the padding row, the rule and the live row (3), both rows painted over the old frame
        // (each clearing its end, 2026-09-26), no padding, the pane.
        Assert.StartsWith("\e[?2026h\e[?25l\e[3A\e[20D\e[?25la\e[K\r\nb\e[K\r\n", written);
        Assert.Contains("a\nb\n" + Rule(20) + "\n", Strip(written));
        Assert.Equal(2, pane.LiveRows);
        Assert.Equal(0, pane.Padding);
        Assert.Equal(0, pane.FlowRow);
    }

    /// <summary>
    /// A full row painted over the old frame clears nothing (2026-11-07): the cursor waits at the edge, where an erase wipes the row's last cell, as
    /// Windows Terminal showed on a pane's rows. A shorter row still clears the old frame's rest.
    /// </summary>
    [Fact]
    public void Overpaint_ALiveRowFillingTheWidth_KeepsItsLastCell()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 8;
        using var pane = Pane();
        pane.Show();
        string full = new('x', 20);
        pane.SetLive(new RawText(full));
        _time.Advance(ScreenPane.Tick);

        pane.SetLive(new RawText(full + "\nshort"));
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        string written = Output[mark..];

        Assert.Matches(full + @"(\e\[[0-9;]*m)*\r?\n", written);
        Assert.Matches(@"short(\e\[[0-9;]*m)*\e\[K\r?\n", written);
    }

    /// <summary>A pane open while a reply grows under it (2026-11-07): the same for its rows.</summary>
    [Fact]
    public void Overpaint_AnOverlayRowFillingTheWidth_KeepsItsLastCell()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 12;
        using var pane = Pane();
        pane.Show();
        string full = new('y', 20);
        pane.ShowOverlay(new Rows(new Text(full), new Text("short")), "hint");
        pane.SetLive(new RawText("a"));
        _time.Advance(ScreenPane.Tick);

        pane.SetLive(new RawText("a\nb"));
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        string written = Output[mark..];

        Assert.Matches(full + @"(\e\[[0-9;]*m)*\r?\n", written);
        Assert.Matches(@"short(\e\[[0-9;]*m)*\e\[K\r?\n", written);
    }

    /// <summary>The Unix twin of <see cref="SetLive_Again_LiftsOverTheLiveRows_AndLaysTheBlockOutAgain"/> (2026-10-06, the macOS build): a newline is <c>\n</c> there, the terminal returning the carriage itself.</summary>
    [UnixFact]
    public void SetLive_Again_LiftsOverTheLiveRows_AndLaysTheBlockOutAgain_Unix()
    {
        _console.EmitAnsiSequences();
        _console.Profile.Width = 20;
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new RawText("a"));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(1, pane.LiveRows);
        Assert.Equal(1, pane.Padding);

        pane.SetLive(new RawText("a\nb"));
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        string written = Output[mark..];

        // Up over the padding row, the rule and the live row (3), both rows painted over the old frame
        // (each clearing its end, 2026-09-26), no padding, the pane.
        Assert.StartsWith("\e[?2026h\e[?25l\e[3A\e[20D\e[?25la\e[K\nb\e[K\n", written);
        Assert.Contains("a\nb\n" + Rule(20) + "\n", Strip(written));
        Assert.Equal(2, pane.LiveRows);
        Assert.Equal(0, pane.Padding);
        Assert.Equal(0, pane.FlowRow);
    }

    [Fact]
    public void CommitLive_WritesTheLinesIntoTheFlow_AndEmptiesTheSlot()
    {
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new RawText("one\ntwo"));
        _time.Advance(ScreenPane.Tick);
        int mark = Output.Length;

        pane.CommitLive();

        Assert.False(pane.LiveOpen);
        Assert.Equal(0, pane.LiveRows);
        Assert.Equal(2, pane.FlowRow);
        Assert.Equal(4, pane.Padding);
        Assert.Equal(1, Count(Output[mark..], "one\ntwo\n"));

        // A flow write lands under them.
        pane.Write(new Markup("three" + Environment.NewLine));
        Assert.Equal(3, pane.FlowRow);
        Assert.EndsWith("three\n" + new string('\n', 3) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void CommitLive_BeforeAnyTick_StillWritesTheLines()
    {
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new RawText("one"));

        pane.CommitLive();

        Assert.Equal(1, pane.FlowRow);
        Assert.EndsWith("one\n" + new string('\n', 5) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void AFlowWrite_WhileTheSlotIsOpen_CommitsItFirst()
    {
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new RawText("one"));
        _time.Advance(ScreenPane.Tick);
        int mark = Output.Length;

        pane.Write(new Markup("after" + Environment.NewLine));

        Assert.False(pane.LiveOpen);
        Assert.Contains("one\nafter\n", Output[mark..]);
        Assert.Equal(2, pane.FlowRow);
    }

    [Fact]
    public void AMidRowFlow_IsEndedBeforeTheBlockIsCommitted()
    {
        using var pane = Pane();
        pane.Show();
        pane.Write(new RawText("abc"));
        pane.SetLive(new RawText("one"));

        pane.CommitLive();

        Assert.Equal(2, pane.FlowRow);
        Assert.Equal(0, pane.FlowColumn);
        Assert.EndsWith("one\n" + new string('\n', 4) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void ATallLiveBlock_CommitsItsTopLines_AndTheRestStaysLive()
    {
        using var pane = Pane();
        pane.Show();

        // 10 rows less the pane's 4: six live rows at most; the first two of eight go into the flow.
        pane.SetLive(LinesOf(8));
        _time.Advance(ScreenPane.Tick);
        // The committed rows scrolled off the top as the block and the pane were drawn: the flow is row 0 again.
        Assert.Equal(2, pane.LiveCommitted);
        Assert.Equal(6, pane.LiveRows);
        Assert.Equal(0, pane.FlowRow);
        Assert.Equal(0, pane.Padding);

        // One more line: one more committed, the tail still six rows.
        pane.SetLive(LinesOf(9));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(3, pane.LiveCommitted);
        Assert.Equal(6, pane.LiveRows);
        Assert.Equal(0, pane.FlowRow);

        int mark = Output.Length;
        pane.CommitLive();

        // The six remaining lines once, under the committed three; the flow six rows down, the pane under it.
        Assert.False(pane.LiveOpen);
        Assert.Equal(0, pane.LiveCommitted);
        Assert.Equal(6, pane.FlowRow);
        Assert.Equal(0, pane.Padding);
        Assert.Equal(1, Count(Output[mark..], "l4\nl5\nl6\nl7\nl8\nl9\n"));
        Assert.DoesNotContain("l3", Output[mark..]);
    }

    private static string CodeLines(int from, int to) =>
        string.Join("\n", Enumerable.Range(from, to - from + 1).Select(i => "c" + i.ToString(CultureInfo.InvariantCulture)));

    [Fact]
    public void AStreamingCodeBlock_ShowsItsLabelAndLastKeepRows_AndFoldsWhole()
    {
        // 2026-09-27 (the user's ask: a long block scrolled and flickered as it streamed): twelve lines,
        // a keep of 3 — the slot shows the label and c10–c12, nothing is committed while the fence is
        // open; the whole block goes in at the commit, folded to its label, "after" under it.
        using var pane = Pane();
        pane.Show();
        int mark = Output.Length;
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 12), glyph: false, codeKeep: 3));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(0, pane.LiveCommitted);
        Assert.Equal(4, pane.LiveRows);
        Assert.Contains("  " + MarkdownView.CodeHeading("text") + "\n    c10\n    c11\n    c12\n", Output[mark..]);   // a block with no glyph keeps the reply's two cells (2026-10-04)
        Assert.DoesNotContain("  c9\n", Output[mark..]);
        Assert.DoesNotContain(CodeFoldText.Summary("text", 12, expanded: false), Output);

        // One line more: the window moves, still nothing committed.
        mark = Output.Length;
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 13), glyph: false, codeKeep: 3));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(0, pane.LiveCommitted);
        Assert.Contains("  " + MarkdownView.CodeHeading("text") + "\n    c11\n    c12\n    c13\n", Output[mark..]);   // a block with no glyph keeps the reply's two cells (2026-10-04)

        mark = Output.Length;
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 13) + "\n```\n\nafter", glyph: false, codeKeep: 3));
        pane.CommitLive();

        string tail = Output[mark..];
        int summary = tail.LastIndexOf(CodeFoldText.Summary("text", 13, expanded: false), StringComparison.Ordinal);
        Assert.True(summary >= 0, tail);
        Assert.Contains("after", tail[summary..]);
        Assert.DoesNotContain("  c", tail[summary..]);

        // Unfolded, every line is there.
        pane.SetToolGroupsExpanded(true);
        Assert.True(pane.StoredRows >= 15);
    }

    [Fact]
    public void AClosedCodeBlockPastItsKeep_FoldsOnTheTickItCloses()
    {
        // The fence closed and nothing after it yet: the block goes in whole on the tick, folded — not
        // drawn at full height until the reply speaks again.
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 12), glyph: false, codeKeep: 3));
        _time.Advance(ScreenPane.Tick);

        int mark = Output.Length;
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 12) + "\n```", glyph: false, codeKeep: 3));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(13, pane.LiveCommitted);
        Assert.Equal(0, pane.LiveRows);
        Assert.Equal(1, pane.StoredRows);
        Assert.Contains(CodeFoldText.Summary("text", 12, expanded: false), Output[mark..]);

        // The reply goes on under it; the block stays one row.
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 12) + "\n```\n\nafter", glyph: false, codeKeep: 3));
        _time.Advance(ScreenPane.Tick);
        pane.CommitLive();
        Assert.Equal(3, pane.StoredRows);
    }

    [Fact]
    public void TextAboveAStreamingCodeBlock_CommitsUpToItsLabel()
    {
        // Eight lines of prose, then an open block: the prose that does not fit goes into the flow, the
        // label never does while the block streams — the slot keeps it over the window.
        using var pane = Pane();
        pane.Show();
        string prose = string.Join("\n\n", Enumerable.Range(1, 8).Select(i => "p" + i.ToString(CultureInfo.InvariantCulture)));
        string text = prose + "\n\n```text\n" + CodeLines(1, 12);
        pane.SetLive(new ReplyBlock(text, glyph: false, codeKeep: 3));
        _time.Advance(ScreenPane.Tick);

        // p1..p8 with their spacers are 15 rows, the spacer 1, the label at row 16: 20 rows in the
        // window's view, the six the region holds are p8's spacer rows, the label and c10–c12.
        Assert.Equal(14, pane.LiveCommitted);
        Assert.Equal(6, pane.LiveRows);

        // Growing, the prose above goes in up to the label, never the label itself.
        var tall = _console.Profile.Height;
        _console.Profile.Height = 7;
        pane.SetLive(new ReplyBlock(text + "\nc13", glyph: false, codeKeep: 3));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(16, pane.LiveCommitted);
        _console.Profile.Height = tall;

        pane.CommitLive();
        pane.Write(new Markup("next\n"));
        Assert.Contains(CodeFoldText.Summary("text", 13, expanded: false), Output);
    }

    /// <summary>
    /// A table streaming as the reply's last block is held back from the flow (2026-11-02, the review's P7-1): the grid that fits now turns
    /// into cards once a wide row arrives, so no grid row may be committed before the table ends; the reply's end commits it whole.
    /// </summary>
    [Fact]
    public void AStreamingTable_IsHeldBack_SoAGridThatTurnsIntoCards_CommitsNoGridRows()
    {
        using var pane = Pane();
        pane.Show();
        string table = "| a | b | c | d | e | f | g |\n|---|---|---|---|---|---|---|\n" + string.Concat(Enumerable.Range(1, 8).Select(i => "| " + i.ToString(CultureInfo.InvariantCulture) + " | 2 | 3 | 4 | 5 | 6 | 7 |\n"));
        pane.SetLive(new ReplyBlock("intro\n\n" + table, glyph: false));
        _time.Advance(ScreenPane.Tick);
        Assert.True(pane.LiveCommitted <= 2, pane.LiveCommitted.ToString(CultureInfo.InvariantCulture));   // "intro" and its spacer at most
        Assert.Equal(6, pane.LiveRows);   // the grid's last rows in the region

        pane.SetLive(new ReplyBlock("intro\n\n" + table + "| " + new string('x', 30) + " | 2 | 3 | 4 | 5 | 6 | 7 |\n", glyph: false));
        _time.Advance(ScreenPane.Tick);
        pane.CommitLive();

        Assert.DoesNotContain(pane.TranscriptRows(), row => string.Concat(row.Select(s => s.Text)).Contains('╭'));
        Assert.Contains(pane.TranscriptRows(), row => string.Concat(row.Select(s => s.Text)).Trim() == "a  " + new string('x', 30));
    }

    [Fact]
    public void AStreamingCodeBlock_OnARegionUnderItsWindow_KeepsTheLabel()
    {
        _console.Profile.Height = 7;   // three region rows over the pane's four
        using var pane = Pane();
        pane.Show();
        int mark = Output.Length;
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 12), glyph: false, codeKeep: 5));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(0, pane.LiveCommitted);
        Assert.Equal(3, pane.LiveRows);
        Assert.Contains("  " + MarkdownView.CodeHeading("text") + "\n    c11\n    c12\n", Output[mark..]);   // a block with no glyph keeps the reply's two cells (2026-10-04)
    }

    [Fact]
    public void AStreamingCodeBlock_WithinItsKeep_IsItsWholeRows()
    {
        using var pane = Pane();
        pane.Show();
        int mark = Output.Length;
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 3), glyph: false, codeKeep: 5));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(4, pane.LiveRows);
        Assert.Contains("  " + MarkdownView.CodeHeading("text") + "\n    c1\n    c2\n    c3\n", Output[mark..]);   // a block with no glyph keeps the reply's two cells (2026-10-04)
    }

    /// <summary>
    /// With no keep the open block still draws at the region's full height, its label held in the slot over the block's last rows until it
    /// closes (2026-11-02, review P1-2: the pin moved from 7 rows committed, which sent the label to the store without its ⧉); closed, it commits whole.
    /// </summary>
    [Fact]
    public void AStreamingCodeBlock_WithoutACodeKeep_StreamsAtFullHeight()
    {
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 12), glyph: false));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(0, pane.LiveCommitted);
        Assert.Equal(6, pane.LiveRows);

        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 12) + "\n```\n\nafter", glyph: false));
        _time.Advance(ScreenPane.Tick);
        Assert.True(pane.LiveCommitted > 0);   // closed, the rows past the region go, the label first
        Assert.Equal(6, pane.LiveRows);
    }

    /// <summary>
    /// A block whose group stays open over several commits is one number (2026-11-02, the copy-code findings: its text is set again each
    /// commit, and the store's one walk counts the line once); the floor leaves the earlier reply's block out.
    /// </summary>
    [Fact]
    public void ABlockCommittedOverSeveralTicks_IsOneCopyText_FromTheFloorOn()
    {
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new ReplyBlock("```text\nearlier\n```\n\ndone", glyph: false, codeKeep: 3));
        _time.Advance(ScreenPane.Tick);
        pane.CommitLive();

        pane.MarkCopyFloor();
        string reply = "```text\n" + CodeLines(1, 12) + "\n```\n\nafter";
        foreach (string more in new[] { "", " one", " one two" })
        {
            pane.SetLive(new ReplyBlock(reply + more, glyph: false, codeKeep: 3));
            _time.Advance(ScreenPane.Tick);
        }

        pane.CommitLive();

        Assert.Equal([CodeLines(1, 12)], pane.CopyTextsOfLastReply());
    }

    [Fact]
    public void AReplyEndingMidFence_FoldsTheWholeBlock()
    {
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 12), glyph: false, codeKeep: 3));
        _time.Advance(ScreenPane.Tick);
        pane.CommitLive();
        pane.Write(new Markup("next\n"));
        Assert.Equal(2, pane.StoredRows);
        pane.SetToolGroupsExpanded(true);
        Assert.Equal(14, pane.StoredRows);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplyLiveView_TailsAsTheWholeReplyDoes(bool glyph)
    {
        static string Rows(List<SegmentLine> lines) =>
            string.Join("\n", lines.Select(l => string.Concat(l.Select(s => s.Text))));

        string text = "Some **prose** here.\n\n```text\n" + CodeLines(1, 40) + "\n" + new string('w', 90) + "\nz";
        var reply = new ReplyBlock(text, glyph, codeKeep: 4);
        var options = RenderOptions.Create(_console, _console.Profile.Capabilities);
        var wholeLines = ScreenPane.RenderLines(reply, _console, 40);
        var wholeOpen = reply.CodeSpans(options, 40)[^1];
        var view = reply.LiveView();
        var viewLines = ScreenPane.RenderLines(view, _console, 40);
        var viewOpen = view.OpenCodeSpan(options, 40, viewLines.Count)!;

        Assert.True(wholeOpen.Open);
        Assert.Equal(wholeOpen.LabelRow, viewOpen.LabelRow);
        Assert.Equal(Rows(ReplyBlock.Tail(wholeLines, wholeOpen, 4)), Rows(ReplyBlock.Tail(viewLines, viewOpen, 4)));
        Assert.Equal(4, view.OpenCode!.Lines.Count);
    }

    [Fact]
    public void ReplyOpenCode_OnlyAnUnclosedFence_WithAKeep()
    {
        Assert.NotNull(new ReplyBlock("```cs\nx", glyph: false, codeKeep: 3).OpenCode);
        Assert.Null(new ReplyBlock("```cs\nx", glyph: false).OpenCode);
        Assert.Null(new ReplyBlock("```cs\nx\n```", glyph: false, codeKeep: 3).OpenCode);
        Assert.Null(new ReplyBlock("text\n\n    indented", glyph: false, codeKeep: 3).OpenCode);
        Assert.Null(new ReplyBlock("```cs\nx\n```\n\nafter", glyph: false, codeKeep: 3).OpenCode);
        var block = new ReplyBlock("```cs\nx\n```\n\n```cs\n" + CodeLines(1, 5) + "\n```", glyph: false, codeKeep: 3);
        Assert.Equal(1, block.FoldingCode);
        Assert.Same(block, block.LiveView());
    }

    [Fact]
    public void ACodeBlock_WithoutACodeKeep_IsPlainRows()
    {
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new ReplyBlock("```text\na\nb\nc\nd\n```\n\nafter", glyph: false));
        pane.CommitLive();

        Assert.Contains("text" + CodeFoldText.CopyTail + "\n    a\n    b\n    c\n    d\n", Output);   // the label's ⧉ (2026-11-01)
        Assert.DoesNotContain(ToolGroupText.CollapsedGlyph, Output);
    }

    [Fact]
    public void ANarrowerWindow_ReLaysTheLiveBlock_OnTheTick()
    {
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new Text("one two three four five six seven"));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(1, pane.LiveRows);

        _console.Profile.Width = 20;
        _time.Advance(ScreenPane.Tick);

        Assert.Equal(2, pane.LiveRows);
        Assert.Contains("one two three four \nfive six seven\n", Output);
    }

    [Fact]
    public void AnOverlay_OverALiveBlock_CommitsWhatNoLongerFits()
    {
        using var pane = Pane();
        pane.Show();
        pane.SetLive(LinesOf(6));
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(6, pane.LiveRows);
        Assert.Equal(0, pane.LiveCommitted);

        // Two overlay rows make the pane five rows: one live line goes into the flow.
        pane.ShowOverlay(new Markup("a\nb"), "hint");

        Assert.Equal(1, pane.LiveCommitted);
        Assert.Equal(5, pane.LiveRows);
        Assert.Equal(0, pane.FlowRow);   // scrolled off with the draw
        Assert.True(pane.OverlayOpen);
    }

    [Fact]
    public void DiscardLive_ErasesTheRows_AndWritesNothing()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new RawText("one"));
        _time.Advance(ScreenPane.Tick);
        int mark = Output.Length;

        pane.DiscardLive();

        Assert.False(pane.LiveOpen);
        Assert.Equal(0, pane.LiveRows);
        Assert.Equal(0, pane.FlowRow);
        Assert.DoesNotContain("one", Output[mark..]);
        Assert.StartsWith("\e[?2026h\e[?25l\e[7A", Output[mark..]);   // 5 padding rows + the rule + the live row
    }

    [Fact]
    public void Clear_DropsTheSlot()
    {
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new RawText("one"));
        _time.Advance(ScreenPane.Tick);

        pane.Clear(true);

        Assert.False(pane.LiveOpen);
        Assert.Equal(0, pane.LiveRows);
    }

    [Fact]
    public void SetLive_Disabled_IsNothing()
    {
        using var pane = Pane(geometry: false);
        pane.SetLive(new RawText("one"));
        pane.CommitLive();
        pane.DiscardLive();

        Assert.False(pane.LiveOpen);
        Assert.Equal("", Output);
    }

    [Fact]
    public void SetLive_InsideABatch_IsDrawnWhenItEnds()
    {
        using var pane = Pane();
        pane.Show();
        using (pane.Batch())
        {
            pane.SetLive(new RawText("one"));
            _time.Advance(ScreenPane.Tick);
            Assert.Equal(0, pane.LiveRows);
        }

        Assert.Equal(1, pane.LiveRows);
        Assert.EndsWith("one\n" + new string('\n', 5) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n", Output);
    }

    [Fact]
    public void Busy_TheTickThatRepaintsTheBlock_AdvancesTheSpinnerToo()
    {
        using var pane = Pane();
        pane.Show();
        using var busy = pane.BeginBusy("writing");
        pane.SetLive(new RawText("one"));
        int draws = Draws;

        _time.Advance(ScreenPane.Tick);

        Assert.Equal(draws + 1, Draws);
        Assert.Equal(1, pane.LiveRows);
        Assert.Contains(Theme.SpinnerFrames[1], Output);
    }

    private static string Strip(string ansi) => System.Text.RegularExpressions.Regex.Replace(ansi, "\e\\[[0-9;?]*[A-Za-z]", "").Replace("\r\n", "\n");

    private static int Count(string text, string part)
    {
        int count = 0;
        for (int i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
    [Fact]
    public void ScreenLogLines_ArePinned()
    {
        Assert.Equal("Alternate buffer entered (240×60)", ScreenPane.AlternateEnteredLogLine(240, 60));
        Assert.Equal("Alternate buffer left", ScreenPane.AlternateLeftLogLine);
        Assert.Equal("Resized 240×60 → 200×50", ScreenPane.ResizedLogLine(240, 60, 200, 50));
        Assert.Equal("Relaid at 120 cells: 14 writes rendered again in 3.2 ms", ScreenPane.RelaidLogLine(120, 14, 3.24));
        Assert.Equal("Relaid at 80 cells: 1 write rendered again in 0.0 ms", ScreenPane.RelaidLogLine(80, 1, 0));
        Assert.Equal("Re-render at 12 cells failed: too narrow", ScreenPane.RenderFailedLogLine(12, "too narrow"));
    }

    // ── The toolbar (2026-09-21) ────────────────────────────────────────────

    /// <summary>The toolbar's text: the strip at column 0, the path ending on the last cell and cut from the front to the room between, gone under eight cells; the strip alone without one, the glyphs that fit the row.</summary>
    [Fact]
    public void ToolbarRow_IsPinned()
    {
        Assert.Equal(2, ScreenPane.ToolbarGap);
        Assert.Equal(8, ScreenPane.ToolbarPathMinCells);
        const string strip = "🔧 🎓";   // five cells
        const string path = @"D:\Repo\NeonSidekick";   // twenty
        Assert.Equal(strip + new string(' ', 14) + path, ScreenPane.ToolbarRow(strip, path, 39));
        Assert.Equal(39, TextCells.Width(ScreenPane.ToolbarRow(strip, path, 39)));
        Assert.Equal(strip + "  …NeonSidekick", ScreenPane.ToolbarRow(strip, path, 20));   // thirteen cells of room: the tail
        Assert.Equal(strip + "  …idekick", ScreenPane.ToolbarRow(strip, path, 15));        // eight: the least
        Assert.Equal(strip, ScreenPane.ToolbarRow(strip, path, 14));                        // seven: no path
        Assert.Equal(strip, ScreenPane.ToolbarRow(strip, "", 39));
        Assert.Equal(new string(' ', 19) + path, ScreenPane.ToolbarRow("", path, 39));
        Assert.Equal("🔧", ScreenPane.ToolbarRow(strip, path, 4));      // the glyphs that fit, the rest gone (a … cut until later on 2026-10-13)
        Assert.Equal("", ScreenPane.ToolbarRow(strip, path, 1));
        Assert.Equal("", ScreenPane.ToolbarRow(strip, path, 0));
    }

    /// <summary>The toolbar's zones: each strip glyph with its first column — a variation selector with its glyph (later on 2026-09-21) — the path's cells at the right edge the path, the separators and the blanks the row.</summary>
    [Fact]
    public void ToolbarHitAt_IsPinned()
    {
        const string strip = "⚙️ 🛠️ 🧰";   // a one-cell gear with the selector, a pair with it, a bare pair: two cells each
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "⚙️", 0), ScreenPane.ToolbarHitAt(strip, 35, 4, 0));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "⚙️", 0), ScreenPane.ToolbarHitAt(strip, 35, 4, 1));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Row, "", -1), ScreenPane.ToolbarHitAt(strip, 35, 4, 2));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🛠️", 3), ScreenPane.ToolbarHitAt(strip, 35, 4, 3));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🛠️", 3), ScreenPane.ToolbarHitAt(strip, 35, 4, 4));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🧰", 6), ScreenPane.ToolbarHitAt(strip, 35, 4, 7));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Row, "", -1), ScreenPane.ToolbarHitAt(strip, 35, 4, 8));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Row, "", -1), ScreenPane.ToolbarHitAt(strip, 35, 4, 34));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Path, "", 35), ScreenPane.ToolbarHitAt(strip, 35, 4, 35));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Path, "", 35), ScreenPane.ToolbarHitAt(strip, 35, 4, 38));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Row, "", -1), ScreenPane.ToolbarHitAt(strip, 35, 4, 39));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Row, "", -1), ScreenPane.ToolbarHitAt(strip, -1, 0, 36));   // no path drawn
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Row, "", -1), ScreenPane.ToolbarHitAt("", -1, 0, 0));
        // The hint row's walk is the same one: the tag keeps its selector, the glyph after it its column.
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🏷️", 0), ScreenPane.HintHitAt("🏷️ 🔊", -1, 1));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 3), ScreenPane.HintHitAt("🏷️ 🔊", -1, 3));
    }

    /// <summary>
    /// The toolbar's off slab (2026-10-03, the user's ask): each glyph the parts name off a run of its own, its selector with
    /// it, the separators and the rest plain; the cut's ellipsis never on the slab.
    /// </summary>
    [Fact]
    public void ToolbarStripRuns_IsPinned()
    {
        const string strip = "⚙️ 🌐 🐳";
        Assert.Equal(new (string, bool)[] { (strip, false) }, ScreenPane.ToolbarStripRuns(strip, null));
        Assert.Equal(new (string, bool)[] { (strip, false) }, ScreenPane.ToolbarStripRuns(strip, []));
        Assert.Empty(ScreenPane.ToolbarStripRuns("", null));
        Assert.Equal(new (string, bool)[] { ("⚙️ ", false), ("🌐", true), (" 🐳", false) }, ScreenPane.ToolbarStripRuns(strip, [1]));
        Assert.Equal(new (string, bool)[] { ("⚙️", true), (" 🌐 ", false), ("🐳", true) }, ScreenPane.ToolbarStripRuns(strip, [0, 2]));
        Assert.Equal(new (string, bool)[] { ("⚙️ 🌐 …", false) }, ScreenPane.ToolbarStripRuns("⚙️ 🌐 …", [2]));
        Assert.Equal(new (string, bool)[] { ("⚙️ 🌐 +12", false) }, ScreenPane.ToolbarStripRuns("⚙️ 🌐 +12", [2, 3, 4]));   // nor the count (2026-10-04)
    }

    /// <summary>
    /// An off glyph is drawn on <see cref="Theme.ToolbarOff"/>'s fill (2026-10-03), and a flip that leaves the row's text as it
    /// was still draws the row again on the tick.
    /// </summary>
    [Fact]
    public void Toolbar_AnOffGlyph_IsOnTheSlab_AndAFlipIsRedrawnOnTheTick()
    {
        _console.EmitAnsiSequences();
        IReadOnlyList<int> off = [1];
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧 🌐", "", off);
        pane.Show();

        var fill = Theme.ToolbarOff.Background;
        string slab = $"48;2;{fill.R};{fill.G};{fill.B}m";
        Assert.Contains(slab + "🌐", Output);
        Assert.DoesNotContain(slab + "🔧", Output);

        int mark = Output.Length;
        off = [];
        _time.Advance(ScreenPane.Tick);
        Assert.Contains("🌐", Output[mark..]);
        Assert.DoesNotContain(slab, Output[mark..]);

        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.DoesNotContain("🌐", Output[mark..]);   // the same again: nothing
    }

    /// <summary>The row under the hint row while the provider answers: the pane one row taller (the padding one less), the path rewritten in place on the tick, the whole pane again when the row goes or comes.</summary>
    [Fact]
    public void Toolbar_IsDrawnUnderTheHintRow_AndFollowsOnTheTick()
    {
        string path = @"D:\x";
        bool shown = true;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => shown ? new ScreenPane.ToolbarParts("🔧", path) : null;
        pane.Show();

        // 10 rows, the flow at row 0: five empty rows, then rule / input / rule / hint / toolbar — the toolbar at 39 cells, the path ending on the last.
        Assert.Equal(5, pane.Padding);
        Assert.Equal(1, pane.ToolbarRows);
        Assert.Equal(9, pane.LayoutHeight);
        string toolbar = "🔧" + new string(' ', 33) + @"D:\x";
        Assert.Equal(new string('\n', 5) + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\nidle\n" + toolbar, Output);
        Assert.Equal(1, Draws);

        // The working directory changed: the row again in place, nothing else.
        path = @"D:\Repo";
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal("🔧" + new string(' ', 30) + @"D:\Repo", Output[mark..]);
        Assert.Equal(1, Draws);

        // The same again: nothing.
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal("", Output[mark..]);

        // The switch off: the pane's shape changed, so the whole pane again — the hint row its last.
        shown = false;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(2, Draws);
        Assert.Equal(0, pane.ToolbarRows);
        Assert.Equal(10, pane.LayoutHeight);
        Assert.Equal(6, pane.Padding);
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\nidle", Output);

        // And on again.
        shown = true;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(3, Draws);
        Assert.Equal(5, pane.Padding);
        Assert.EndsWith("\nidle\n🔧" + new string(' ', 30) + @"D:\Repo", Output);
    }

    /// <summary>A window too short for a transcript row over the smallest pane and the toolbar draws none: the pane as before.</summary>
    [Fact]
    public void Toolbar_IsDroppedInAWindowUnderSixRows()
    {
        _console.Profile.Height = 5;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", @"D:\x");
        pane.Show();
        Assert.Equal(0, pane.ToolbarRows);
        Assert.Equal(5, pane.LayoutHeight);
        Assert.Equal(1, pane.Padding);
        Assert.EndsWith(Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\nidle", Output);

        _console.Profile.Height = 6;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(1, pane.ToolbarRows);
        Assert.EndsWith("\nidle\n🔧" + new string(' ', 33) + @"D:\x", Output);
    }

    /// <summary>The overlay and the draft are capped over the rows the toolbar leaves: one transcript row, the rule, the content, the rule, the hint, the toolbar.</summary>
    [Fact]
    public void Toolbar_ShortensTheOverlaysRoom()
    {
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", @"D:\x");
        pane.Show();

        pane.ShowOverlay(new Markup(string.Join('\n', Enumerable.Range(1, 30).Select(i => "line " + i))), "hint");

        // 10 rows: one for the transcript, the rule, 5 content rows, the lower rule, the hint, the toolbar.
        Assert.Equal(5, pane.OverlayRows);
        Assert.Equal(1, pane.Padding);
        Assert.Contains("line 5\n" + Rule(40) + "\nhint\n🔧", Output);
        Assert.DoesNotContain("line 6", Output);
        Assert.False(pane.TryHitToolbar(0, 103, out _));   // under an overlay the row is the overlay's dismiss
    }

    /// <summary>
    /// The performance bar (2026-09-29): the pane's last row, under the toolbar — the toolbar one row up, its clicks with it —
    /// rewritten in place when its text changes on the tick, the whole pane again when it comes or goes.
    /// </summary>
    [Fact]
    public void PerfBar_IsTheLastRow_UnderTheToolbar_AndFollowsOnTheTick()
    {
        _cursorTop = 100;
        string text = "CPU 5%";
        bool shown = true;
        int asked = 0;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", @"D:\x");
        pane.Perf = cells =>
        {
            asked = cells;
            return shown ? new PerfRow([new PerfSegment("CPU ", Theme.DimText), new PerfSegment(text[4..], Theme.DimText)]) : null;
        };
        pane.Show();
        pane.ShowInput("abc", 3);

        // Rule / input / rule / hint / toolbar / the bar: the input row at 100, the toolbar at 103, the bar at 104.
        Assert.Equal((1, 1), (pane.ToolbarRows, pane.PerfRows));
        Assert.Equal(8, pane.LayoutHeight);
        Assert.Equal(39, asked);   // the row's cells: the last column left empty, as every row leaves it
        Assert.Contains("\nidle\n🔧" + new string(' ', 33) + @"D:\x" + "\nCPU 5%", Output);
        Assert.True(pane.TryHitToolbar(1, 103, out var tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 0), tool);
        Assert.True(pane.TryHitToolbar(1, 104, out tool));   // the bar is one part anywhere on it (2026-09-29): its own page since 2026-12-18
        Assert.Equal(ScreenPane.PerfBarHit, tool);
        Assert.True(pane.TryHitToolbar(30, 104, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Perf, "", -1), tool);
        Assert.Equal(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 0)), pane.OffPaneHitAt(1, 103));
        Assert.Equal(new ScreenPane.OffPaneHit(null, ScreenPane.PerfBarHit), pane.OffPaneHitAt(1, 104));
        Assert.Equal(-500_009, ScreenPane.OutsideKeyOf(pane.OffPaneHitAt(1, 104)));   // its own (the toolbar's blanks' until 2026-12-18)
        Assert.False(pane.TryHitToolbar(1, 105, out _));
        int draws = Draws;

        // A new reading: the row again in place, nothing else; the same again: nothing.
        text = "CPU 42%";
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal("CPU 42%", Output[mark..]);
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal("", Output[mark..]);
        Assert.Equal(draws, Draws);

        // Off: the pane's shape changed, the whole pane again, the toolbar its last row.
        shown = false;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(draws + 1, Draws);
        Assert.Equal((1, 0), (pane.ToolbarRows, pane.PerfRows));
        Assert.Equal(9, pane.LayoutHeight);
        Assert.EndsWith("\nidle\n🔧" + new string(' ', 33) + @"D:\x", Output);

        // On again, without the toolbar: the bar under the hint row.
        shown = true;
        pane.Toolbar = static () => null;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal((0, 1), (pane.ToolbarRows, pane.PerfRows));
        Assert.EndsWith("\nidle\nCPU 42%", Output);
        Assert.True(pane.TryHitToolbar(1, 103, out tool));   // the bar alone, the last row at 103 now, answers too
        Assert.Equal(ScreenPane.PerfBarHit, tool);
        Assert.False(pane.TryHitToolbar(1, 102, out _));     // the hint row is the hint row's
    }

    /// <summary>
    /// The home bar (2026-10-12): the pane's last row, under the performance bar — the bars above keep their clicks one row up —
    /// its chips hit by their spans, centred (later that day: 9 cells of chip in the row, 15 blanks first, no ⌂), its blanks
    /// the toolbar's, rewritten in place when only a colour changes, the whole pane again when it goes.
    /// </summary>
    [Fact]
    public void HomeBar_IsTheLastRow_UnderThePerfBar_ItsSpansHit_AndAColourAloneRedrawsIt()
    {
        _cursorTop = 100;
        var slab = new Style(Color.White, new Color(255, 0, 0));
        bool shown = true;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", @"D:\x");
        pane.Perf = _ => new PerfRow([new PerfSegment("CPU 5%", Theme.DimText)]);
        pane.Home = cells => shown
            ? HomeBar.Render([new HomeChip("entity:light.desk", HomeChips.LightGlyph, "Desk", "Desk", "", slab, HomeChipAction.Call, null, "")], cells)
            : null;
        pane.Show();
        pane.ShowInput("abc", 3);

        // Rule / input / rule / hint / toolbar / perf / home: the toolbar at 103, the performance bar at 104, the home bar at 105.
        Assert.Equal((1, 1, 1), (pane.ToolbarRows, pane.PerfRows, pane.HomeRows));
        Assert.Equal(3, pane.BarRowsDrawn);
        string desk = new string(' ', 16) + "💡 Desk";   // 7 cells centred in 39 (the chips' edge blanks went later still on 2026-10-13)
        Assert.Contains("\nidle\n🔧" + new string(' ', 33) + @"D:\x" + "\nCPU 5%\n" + desk, Output);
        Assert.True(pane.TryHitToolbar(1, 103, out var tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 0), tool);
        Assert.True(pane.TryHitToolbar(1, 104, out tool));
        Assert.Equal(ScreenPane.PerfBarHit, tool);
        Assert.Equal(new ScreenPane.OffPaneHit(null, ScreenPane.PerfBarHit), pane.OffPaneHitAt(1, 104));
        Assert.False(pane.TryHitToolbar(18, 105, out _));   // a chip is not the toolbar's
        Assert.False(pane.TryHitHomeBar(0, 105, out _));   // the run ahead of the chips is a blank (the ⌂ was there until it went)
        Assert.True(pane.TryHitHomeBar(18, 105, out var hit));
        Assert.Equal((HomeTarget.Chip, 0), (hit.Target, hit.Index));
        Assert.False(pane.TryHitHomeBar(30, 105, out _));   // a blank: the toolbar's readers have it since 2026-10-12, its own page since 2026-12-18
        Assert.True(pane.TryHitToolbar(30, 105, out tool));
        Assert.Equal(ScreenPane.HomeBarHit, tool);
        Assert.Equal(new ScreenPane.OffPaneHit(null, ScreenPane.HomeBarHit), pane.OffPaneHitAt(30, 105));
        Assert.Equal(new ScreenPane.OffPaneHit(null, ScreenPane.PerfBarHit), pane.OffPaneHitAt(4, 104));   // the perf bar's, not a chip's
        Assert.False(pane.TryHitHomeBar(4, 104, out _));
        int draws = Draws;

        // A colour alone: the row again in place, nothing else.
        slab = new Style(Color.White, new Color(0, 0, 255));
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(desk, Output[mark..]);
        Assert.Equal(draws, Draws);

        // Gone: the whole pane again, the performance bar its last row and its clicks there.
        shown = false;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(draws + 1, Draws);
        Assert.Equal((1, 0), (pane.PerfRows, pane.HomeRows));
        Assert.EndsWith("\nCPU 5%", Output);
        Assert.True(pane.TryHitToolbar(1, 104, out tool));
        Assert.Equal(ScreenPane.PerfBarHit, tool);
        Assert.False(pane.TryHitHomeBar(18, 105, out _));
    }

    /// <summary>
    /// Toolbar order (2026-10-12, the user's ask: the hint bar under the performance bar, for one): the rows under the lower
    /// rule in <see cref="ScreenPane.BarOrder"/>'s order, each one's clicks on its own row; an order changed on the tick draws
    /// the whole pane again; a list with a repeat or a gap is mended (each bar once, a missing one at the end).
    /// </summary>
    [Fact]
    public void BarOrder_DrawsTheRowsInItsOrder_TheirClicksFollow_AChangeRedrawsThePane()
    {
        _cursorTop = 100;
        IReadOnlyList<PaneBar> order = [PaneBar.Toolbar, PaneBar.Perf, PaneBar.Status, PaneBar.Home];
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", @"D:\x");
        pane.Perf = _ => new PerfRow([new PerfSegment("CPU 5%", Theme.DimText)]);
        pane.Home = cells => HomeBar.Render([new HomeChip("entity:light.desk", HomeChips.LightGlyph, "Desk", "Desk", "", Theme.DimText, HomeChipAction.Call, null, "")], cells);
        pane.BarOrder = () => order;
        pane.Show();
        pane.ShowInput("abc", 3);

        // Rule / input / rule / toolbar / perf / hint / home: the toolbar at 102, the performance bar at 103, the hint at 104, the home bar at 105.
        string desk = new string(' ', 16) + "💡 Desk";   // 7 cells centred in 39 (the chips' edge blanks went later still on 2026-10-13)
        Assert.Contains("\n🔧" + new string(' ', 33) + @"D:\x" + "\nCPU 5%\nidle\n" + desk, Output);
        Assert.True(pane.TryHitToolbar(1, 102, out var tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 0), tool);
        Assert.True(pane.TryHitToolbar(1, 103, out tool));
        Assert.Equal(ScreenPane.PerfBarHit, tool);
        Assert.False(pane.TryHitToolbar(1, 104, out _));   // the hint row's
        Assert.True(pane.TryHitHint(30, 104, out _));
        Assert.False(pane.TryHitHint(30, 102, out _));
        Assert.True(pane.TryHitHomeBar(18, 105, out var hit));
        Assert.Equal((HomeTarget.Chip, 0), (hit.Target, hit.Index));
        int draws = Draws;

        // The same order on the tick: nothing drawn.
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal("", Output[mark..]);

        // The hint row last, the home bar over it, a repeat and a gap mended: the whole pane again.
        order = [PaneBar.Home, PaneBar.Home, PaneBar.Toolbar, PaneBar.Perf];
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(draws + 1, Draws);
        Assert.Contains("\n" + desk, Output[mark..]);
        Assert.EndsWith("\n🔧" + new string(' ', 33) + @"D:\x" + "\nCPU 5%\nidle", Output);
        Assert.True(pane.TryHitHomeBar(18, 102, out hit));
        Assert.True(pane.TryHitHint(30, 105, out _));
        Assert.True(pane.TryHitToolbar(1, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 0), tool);
    }

    /// <summary>
    /// A batch while drawn (2026-09-29, the user's report: the hint row, the toolbar and the performance bar flickered at
    /// every turn's end — the reply's commit is a batch): one synchronized frame from the lift's erase to the pane's last
    /// row, held on <see cref="ScreenPane.Frames"/> and let go once; a row rewritten inside it opens no second frame.
    /// </summary>
    [Fact]
    public void Batch_WhileDrawn_IsOneSynchronizedFrame_HeldAndLetGo()
    {
        _console.EmitAnsiSequences();
        var frames = new CountingFrames();
        using var pane = Pane();
        pane.Frames = frames;
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", @"D:\x");
        pane.Perf = _ => new PerfRow([new PerfSegment("CPU 5%", Theme.DimText)]);
        pane.Show();
        int mark = Output.Length;

        using (pane.Batch())
        {
            pane.MarkupLine("a reply");
            Assert.Equal(1, frames.Open);
        }

        string written = Output[mark..];
        Assert.StartsWith("\e[?2026h", written);
        Assert.True(written.IndexOf("\e[J", StringComparison.Ordinal) > 0);
        Assert.EndsWith("\e[?2026l", written);
        Assert.Equal(1, Count(written, "\e[?2026h"));
        Assert.Contains("CPU 5%", written[..written.LastIndexOf("\e[?2026l", StringComparison.Ordinal)]);
        Assert.Equal((0, 1), (frames.Open, frames.Released));

        // Every frame after it balanced too: the tick's row rewrites, a redraw.
        _time.Advance(ScreenPane.Tick);
        pane.Touch();
        Assert.Equal(0, frames.Open);
    }

    /// <summary>A frame a draw left open (it threw) is closed on the next tick with no batch or modal running (2026-09-29).</summary>
    [Fact]
    public void AFrameLeftOpen_IsClosed_OnTheTick()
    {
        var frames = new CountingFrames();
        bool fail = false;
        using var pane = Pane();
        pane.Frames = frames;
        pane.Hint = () => fail ? throw new InvalidOperationException("boom") : "idle";
        pane.Show();
        var batch = pane.Batch();
        Assert.Equal(1, frames.Open);
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(1, frames.Open);   // a batch's frame stays while it runs

        fail = true;
        Assert.Throws<InvalidOperationException>(batch.Dispose);   // the closing draw throws: the frame is left open
        Assert.Equal(1, frames.Open);
        fail = false;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(0, frames.Open);
    }

    /// <summary>
    /// A held frame goes out before the console is asked where its cursor is (2026-09-29, the user's report: /clear left
    /// the pane under the banner — the console, not yet sent the clear, answered with the old bottom row, and the flow row
    /// was "corrected" to it). Here the console answers stale until the frame is settled.
    /// </summary>
    [Fact]
    public void AHeldFrame_IsSettled_BeforeTheConsoleIsAsked_SoAClearKeepsThePaneAtTheBottom()
    {
        var frames = new CountingFrames();
        using var pane = Pane();
        pane.Frames = frames;
        pane.Hint = () => "idle";
        pane.Show();
        _cursorRow = _console.Profile.Height - 3;   // the old input row: what the console says until the held output reaches it
        frames.Settled = () => _cursorRow = null;

        using (pane.Batch())
        {
            pane.Clear(home: true);
            pane.MarkupLine("banner");
        }

        Assert.True(frames.Settles > 0);
        Assert.True(pane.Padding > 0);   // at the bottom, the rows between the banner and the pane padded
        Assert.Equal(0, frames.Open);
    }

    private sealed class CountingFrames : IFrameHold
    {
        public int Open { get; private set; }

        public int Released { get; private set; }

        public int Settles { get; private set; }

        public Action? Settled { get; set; }

        public void Settle()
        {
            Settles++;
            Settled?.Invoke();
        }

        public void Hold() => Open++;

        public void Release()
        {
            Open--;
            if (Open == 0)
            {
                Released++;
            }
        }
    }

    /// <summary>A window with no transcript row to spare over the smallest pane, the toolbar and the bar draws no bar; one row more draws it.</summary>
    [Fact]
    public void PerfBar_IsDroppedWhereTheWindowHasNoRowForIt()
    {
        _console.Profile.Height = 6;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", @"D:\x");
        pane.Perf = _ => new PerfRow([new PerfSegment("RAM 7%", Theme.DimText)]);
        pane.Show();
        Assert.Equal((1, 0), (pane.ToolbarRows, pane.PerfRows));
        Assert.DoesNotContain("RAM 7%", Output);

        _console.Profile.Height = 7;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal((1, 1), (pane.ToolbarRows, pane.PerfRows));
        Assert.EndsWith("\nRAM 7%", Output);
    }

    /// <summary>
    /// The off-pane parts under an overlay (later on 2026-09-21): the toolbar's glyph, path and
    /// blanks, the hint row's model name, mark and blanks — each with its own outside key, the
    /// transcript and the rules the readers' −2; nothing lifted or under the busy row.
    /// </summary>
    [Fact]
    public void OffPaneHitAt_AndOutsideKey_NameThePartUnderAnOverlay()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Strip = () => "🔊";
        pane.Trailer = () => "llama";
        pane.TrailerMark = () => "◕";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧 🎓", @"D:\x");
        pane.Show();
        pane.ShowOverlay(new Markup("a\nb"), "keys", close: true);   // rows 100–101, the rule 102, the hint row 103, the toolbar 104

        Assert.Equal(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 0)), pane.OffPaneHitAt(1, 104));
        Assert.Equal(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🎓", 3)), pane.OffPaneHitAt(3, 104));
        Assert.Equal(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Row, "", -1)), pane.OffPaneHitAt(10, 104));
        Assert.Equal(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Path, "", 35)), pane.OffPaneHitAt(37, 104));
        Assert.Equal(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 32), null), pane.OffPaneHitAt(33, 103));
        Assert.Equal(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Mark, "", 38), null), pane.OffPaneHitAt(38, 103));
        Assert.Equal(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), null), pane.OffPaneHitAt(0, 103));
        Assert.Equal(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Row, "", -1), null), pane.OffPaneHitAt(10, 103));
        Assert.Null(pane.OffPaneHitAt(5, 50));     // the transcript
        Assert.Null(pane.OffPaneHitAt(5, 99));     // the upper rule
        Assert.Null(pane.OffPaneHitAt(5, 102));    // the lower rule
        Assert.Null(pane.OffPaneHitAt(0, 100));    // the overlay's row

        // The bars' blanks and the lower rule's items have keys of their own (2026-12-18); an item's goes by its kind, wherever a percent moves it.
        Assert.Equal(InputLine.ToolbarPairKey(ScreenPane.PerfBarHit), ScreenPane.OutsideKeyOf(new ScreenPane.OffPaneHit(null, ScreenPane.PerfBarHit)));
        Assert.Equal(InputLine.ToolbarPairKey(ScreenPane.HomeBarHit), ScreenPane.OutsideKeyOf(new ScreenPane.OffPaneHit(null, ScreenPane.HomeBarHit)));
        Assert.Equal(InputLine.LowerRulePairKey(LowerRuleKind.Download), ScreenPane.OutsideKeyOf(new ScreenPane.OffPaneHit(null, null, LowerRuleKind.Download)));
        Assert.False(pane.TryHitToolbar(1, 104, out _));   // the guarded test still refuses under the overlay
        Assert.False(pane.TryHitHint(33, 103, out _));

        // The keys: one per part, −2 elsewhere, none the pairing's −1.
        Assert.Equal(-5, pane.OutsideKey(1, 104));
        Assert.Equal(-8, pane.OutsideKey(3, 104));
        Assert.Equal(-4, pane.OutsideKey(10, 104));
        Assert.Equal(-3, pane.OutsideKey(37, 104));
        Assert.Equal(-300_002, pane.OutsideKey(33, 103));   // the hint keys -300_000 and -400_000 down since 2026-11-24 (#18)
        Assert.Equal(-300_006, pane.OutsideKey(38, 103));
        Assert.Equal(-400_000, pane.OutsideKey(0, 103));
        Assert.Equal(-300_000, pane.OutsideKey(10, 103));
        Assert.Equal(MenuPane.OutsideRow, pane.OutsideKey(5, 50));
        Assert.Equal(MenuPane.OutsideRow, ScreenPane.OutsideKeyOf(null));

        // The dismiss keeps the part, once; a Dismiss() without a click keeps nothing; a new overlay forgets it.
        pane.Dismiss(3, 104);
        Assert.True(pane.Dismissed);
        Assert.Equal(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🎓", 3)), pane.TakeDismissHit());
        Assert.Null(pane.TakeDismissHit());
        pane.Dismiss(5, 50);
        Assert.Null(pane.TakeDismissHit());
        pane.Dismiss(3, 104);
        pane.ShowOverlay(new Markup("a\nb"), "keys", close: true);
        Assert.Null(pane.TakeDismissHit());
        pane.Dismiss(3, 104);
        pane.CloseOverlay();
        Assert.Equal(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🎓", 3)), pane.TakeDismissHit());   // the close keeps it for the host's caller

        // Lifted: nothing.
        using (pane.Batch())
        {
            Assert.Null(pane.OffPaneHitAt(1, 104));
        }

        // The busy row names nothing on the hint row; the toolbar still answers.
        pane.ShowOverlay(new Markup("a\nb"), "keys", close: true);
        using (pane.BeginBusy("thinking"))
        {
            Assert.Null(pane.OffPaneHitAt(33, 103));
            Assert.Equal(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 0)), pane.OffPaneHitAt(0, 104));
        }
    }

    /// <summary>The drawn row's zones from the cursor's row: the hint row still two under it, the toolbar three; the glyphs and the path answer under the busy row too, the blanks are the row.</summary>
    [Fact]
    public void TryHitToolbar_NamesTheGlyphsAndThePath_TheHintRowStaysAbove()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Strip = () => "🔊";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧 🎓", @"D:\x");
        pane.Show();
        pane.ShowInput("abc", 3);

        Assert.True(pane.TryHitHint(0, 102, out var hint));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 0), hint);
        Assert.False(pane.TryHitToolbar(0, 102, out _));
        Assert.False(pane.TryHitHint(0, 103, out _));
        Assert.True(pane.TryHitToolbar(1, 103, out var tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 0), tool);
        Assert.True(pane.TryHitToolbar(3, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🎓", 3), tool);
        Assert.True(pane.TryHitToolbar(20, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Row, tool.Zone);
        Assert.True(pane.TryHitToolbar(34, 103, out tool));   // the blank before the path
        Assert.Equal(ScreenPane.ToolbarZone.Row, tool.Zone);
        Assert.True(pane.TryHitToolbar(35, 103, out tool));   // D:\x on the last four cells
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Path, "", 35), tool);
        Assert.True(pane.TryHitToolbar(38, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Path, tool.Zone);

        using (pane.BeginBusy("thinking"))
        {
            Assert.True(pane.TryHitToolbar(0, 103, out tool));
            Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 0), tool);
            Assert.True(pane.TryHitToolbar(36, 103, out tool));
            Assert.Equal(ScreenPane.ToolbarZone.Path, tool.Zone);
        }

        // A path the row has no room for: no zone there.
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧 🎓", new string('p', 60));
        _time.Advance(ScreenPane.Tick);
        Assert.True(pane.TryHitToolbar(38, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Path, tool.Zone);   // cut from the front, still the path
        pane.Toolbar = () => new ScreenPane.ToolbarParts(new string('s', 35), @"D:\x");
        _time.Advance(ScreenPane.Tick);
        Assert.True(pane.TryHitToolbar(38, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Row, tool.Zone);    // two cells of room: no path
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧 🎓", @"D:\x");
        _time.Advance(ScreenPane.Tick);

        // A two-row draft: the cursor's row is the first input row, the hint row three under it, the toolbar four.
        pane.ShowInput(new string('x', 50), 3);
        Assert.Equal(2, pane.InputRows);
        Assert.True(pane.TryHitHint(0, 103, out _));
        Assert.True(pane.TryHitToolbar(0, 104, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Glyph, tool.Zone);

        // No toolbar: nothing.
        pane.Toolbar = static () => null;
        _time.Advance(ScreenPane.Tick);
        Assert.False(pane.TryHitToolbar(0, 104, out _));
        Assert.False(pane.TryHitToolbar(0, 103, out _));
    }

    /// <summary>Scrolled, the toolbar stays the screen's last row and the region is a row shorter — two with the scroll's row (2026-10-01).</summary>
    [Fact]
    public void Toolbar_StaysUnderTheScrolledWindow()
    {
        using var pane = Pane();
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", @"D:\x");
        pane.Open();
        pane.Show();
        for (int i = 1; i <= 12; i++)
        {
            pane.Write(new Markup(Line(i) + Environment.NewLine));
        }

        // The region is four rows (10 − the six-row pane, the scroll's row in it): a page is three.
        pane.ScrollPage(-1);
        Assert.True(pane.Scrolled);
        Assert.Equal(5, pane.ScrollTop);
        Assert.EndsWith(Lines(6, 9) + ScrolledRow(3) + "\n" + Rule(40) + "\n" + InputLine.PromptGlyph + "\n" + Rule(40) + "\n\n🔧" + new string(' ', 33) + @"D:\x", Strip(Output).TrimEnd());

        pane.ScrollToEnd();
        Assert.False(pane.Scrolled);
        Assert.EndsWith("\n🔧" + new string(' ', 33) + @"D:\x", Strip(Output).TrimEnd());
    }

    /// <summary>Pictures on the screen (later on 2026-09-24): a click on a tile's cell names its picture; the text above, the gap and the rows under the flow name none; without the pane nothing does.</summary>
    [Fact]
    public void Pictures_OnTheScreen_AClickNamesWhichOne()
    {
        _cursorTop = 100;   // rule 99 over the input row: the region's six rows are 93–98
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        static ImageThumbnail Tile(int width) => new(width, 2, Enumerable.Repeat(Color.Red, width * 2).ToArray());
        pane.WritePictures(new ImageStrip([Tile(4), Tile(3)], [5, 6]));

        Assert.Null(pane.PictureAt(0, 93));        // "a"
        Assert.Null(pane.PictureAt(1, 94));        // the strip's margin (2026-10-03): the tiles stand two cells in
        Assert.Equal(5, pane.PictureAt(2, 94));
        Assert.Equal(5, pane.PictureAt(5, 94));
        Assert.Null(pane.PictureAt(6, 94));        // the gap
        Assert.Equal(6, pane.PictureAt(8, 94));
        Assert.Null(pane.PictureAt(3, 95));        // under the flow

        using var plain = Pane(geometry: false);
        plain.WritePictures(new CenteredPicture(Tile(4), 1));
        Assert.Null(plain.PictureAt(0, 0));
    }

    /// <summary>A centred picture (/view, /comfy imagine, the splash): every one of its rows names it across its columns, centred as Spectre centres it — (40 − 4) / 2 = 18.</summary>
    [Fact]
    public void Pictures_ACenteredOne_IsFoundOnEachOfItsRows()
    {
        _cursorTop = 100;   // the region's six rows are 93–98
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.WritePictures(new CenteredPicture(new ImageThumbnail(4, 4, Enumerable.Repeat(Color.Red, 16).ToArray()), 9));

        Assert.Equal([null, 9, 9, null], new[] { 93, 94, 95, 96 }.Select(y => pane.PictureAt(19, y)));   // a 4×4 picture is two rows
        Assert.Equal([null, 9, 9, null], new[] { 17, 18, 21, 22 }.Select(x => pane.PictureAt(x, 94)));
    }

    /// <summary>The busy row's step clock (2026-10-04, the UI review): the step's own time first once the label changed, the turn's after it.</summary>
    [Fact]
    public void BusyText_WithAStep_ShowsBothClocks()
    {
        Assert.Equal("🛠️ read_file 00:03 · 00:12", ScreenPane.BusyText("🛠️ read_file", TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(3)));
        Assert.Equal("thinking 00:12", ScreenPane.BusyText("thinking", TimeSpan.FromSeconds(12), null));
        Assert.Equal("Esc to stop", ScreenPane.StopHint);
        Assert.Equal(TimeSpan.FromSeconds(2), ScreenPane.FlashLasts);
    }

    /// <summary>
    /// A cut toolbar strip: as many whole glyphs as fit and nothing after them (a +N for the rest from 2026-10-04 until later on
    /// 2026-10-13, the user's call: what a narrow row leaves off simply goes); whole when it fits; empty where not one fits.
    /// </summary>
    [Fact]
    public void FitStrip_KeepsTheGlyphsThatFit_TheRestGo()
    {
        const string strip = "⚙️ 🌐 🐳 🐚 📁";   // five glyphs, fourteen cells
        Assert.Equal(strip, ScreenPane.FitStrip(strip, 14));
        Assert.Equal("⚙️ 🌐 🐳 🐚", ScreenPane.FitStrip(strip, 13));
        Assert.Equal("⚙️ 🌐", ScreenPane.FitStrip(strip, 5));
        Assert.Equal("⚙️", ScreenPane.FitStrip(strip, 4));
        Assert.Equal("", ScreenPane.FitStrip(strip, 1));
        Assert.Equal("", ScreenPane.FitStrip(strip, 0));
    }

    /// <summary>The profile folder as ~ (2026-10-04, the UI review): under it, it alone, any case; outside it, a longer name beside it, or no home, as it is.</summary>
    [Fact]
    public void HomeTilde_ShowsTheProfileAsTilde()
    {
        Assert.Equal(@"~\Repo\app", ScreenPane.HomeTilde(@"C:\Users\neo\Repo\app", @"C:\Users\neo"));
        Assert.Equal(@"~\Repo", ScreenPane.HomeTilde(@"c:\users\NEO\Repo", @"C:\Users\neo\"));
        Assert.Equal("~", ScreenPane.HomeTilde(@"C:\Users\neo", @"C:\Users\neo"));
        Assert.Equal(@"C:\Users\neon\x", ScreenPane.HomeTilde(@"C:\Users\neon\x", @"C:\Users\neo"));
        Assert.Equal(@"D:\Repo", ScreenPane.HomeTilde(@"D:\Repo", @"C:\Users\neo"));
        Assert.Equal(@"D:\Repo", ScreenPane.HomeTilde(@"D:\Repo", null));
        Assert.Equal(@"D:\Repo", ScreenPane.HomeTilde(@"D:\Repo", ""));
    }

    // ── The Hint bar's order and the toolbar's model name (2026-10-12) ─────

    /// <summary>
    /// <see cref="ScreenPane.HintLayout"/> (2026-10-12, the user's ask: the Hint bar's sections in any order): the row is its parts in
    /// order behind the separator, the screen's own hint left out; the strip, the tally and a model in the flow each
    /// a zone where they landed, the mark its own; nothing at the right edge.
    /// </summary>
    [Fact]
    public void HintLayout_DrawsThePartsInOrder_EachZoneWhereItLanded()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Strip = () => "🔊";
        pane.Usage = () => "1k";
        pane.Trailer = () => "llama";
        pane.TrailerMark = () => "◕";
        pane.HintLayout = () => [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Strip, ScreenPane.HintSlot.Model, ScreenPane.HintSlot.Of("tail")];
        pane.Show();
        pane.ShowInput("abc", 3);

        // "1k" 0–1, " · ", 🔊 5–6, " · ", "llama ◕" 10–16 (the mark at 16), " · ", "tail" from 20 (the queued part there until 2026-11-26).
        Assert.Contains("\n1k · 🔊 · llama ◕ · tail", Output);
        Assert.DoesNotContain("idle", Output);
        Assert.True(pane.TryHitHint(0, 102, out var hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Usage, "", 0), hit);
        Assert.True(pane.TryHitHint(6, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 5), hit);
        Assert.True(pane.TryHitHint(10, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 10), hit);
        Assert.True(pane.TryHitHint(16, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Mark, "", 16), hit);
        Assert.True(pane.TryHitHint(18, 102, out hit));   // the separator after the mark
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.True(pane.TryHitHint(21, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.True(pane.TryHitHint(38, 102, out hit));   // the right edge: blank, no model there
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);

        // No model slot: the model keeps the right edge as always, the parts in their order ahead of it.
        pane.HintLayout = () => [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Strip];
        int mark = Output.Length;
        pane.RefreshHint();
        Assert.Contains(ScreenPane.PinRight("1k · 🔊", "llama", "◕", 39), Output[mark..]);
        Assert.True(pane.TryHitHint(38, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Mark, "", 38), hit);
        Assert.True(pane.TryHitHint(5, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Strip, "🔊", 5), hit);
    }

    /// <summary>The model in the flow keeps its mark's own colour (2026-10-12), as at the right edge.</summary>
    [Fact]
    public void HintLayout_TheModelInTheFlow_KeepsTheMarksStyle()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Trailer = () => "llama";
        pane.TrailerMark = () => "◕";
        pane.HintLayout = () => [ScreenPane.HintSlot.Model, ScreenPane.HintSlot.Of("idle")];
        pane.Show();

        Assert.Contains(Sgr(Theme.Tertiary) + "◕", Output);
        Assert.DoesNotContain(Sgr(Theme.Tertiary) + "llama", Output);
        Assert.Contains("llama ", Output);
    }

    /// <summary>
    /// The toolbar's model name at the right edge (2026-10-12, the user's ask: Model name after the path by default): the path ahead of
    /// it behind the separator, the name alone without a path, the name cut to half the row; a zone of its own.
    /// </summary>
    [Fact]
    public void TheToolbarsModelName_AtTheRight_AfterThePath()
    {
        Assert.Equal("🔧" + new string(' ', 25) + @"D:\x · llama", ScreenPane.ToolbarRow("🔧", @"D:\x", "llama", 39));
        Assert.Equal("🔧" + new string(' ', 32) + "llama", ScreenPane.ToolbarRow("🔧", "", "llama", 39));
        Assert.Equal(ScreenPane.ToolbarRow("🔧", @"D:\x", 39), ScreenPane.ToolbarRow("🔧", @"D:\x", "", 39));
        Assert.Equal("🔧" + new string(' ', 8) + new string('m', 9) + "…", ScreenPane.ToolbarRow("🔧", @"D:\x", new string('m', 30), 20));   // cut to half the row; no room left for the path

        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", @"D:\x", null, "llama");
        pane.Show();
        pane.ShowInput("abc", 3);
        Assert.Contains("\n" + ScreenPane.ToolbarRow("🔧", @"D:\x", "llama", 39), Output);
        Assert.True(pane.TryHitToolbar(34, 103, out var tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Model, "", 34), tool);
        Assert.True(pane.TryHitToolbar(38, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Model, tool.Zone);
        Assert.True(pane.TryHitToolbar(27, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Path, "", 27), tool);
        Assert.True(pane.TryHitToolbar(32, 103, out tool));   // the separator
        Assert.Equal(ScreenPane.ToolbarZone.Row, tool.Zone);
        Assert.Equal(ScreenPane.ToolbarModelKey, ScreenPane.OutsideKeyOf(new ScreenPane.OffPaneHit(null, tool with { Zone = ScreenPane.ToolbarZone.Model })));
        Assert.Equal(ScreenPane.ToolbarModelKey, InputLine.ToolbarPairKey(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Model, "", 34)));
    }

    /// <summary>
    /// The model's name moved among the toolbar's glyphs (2026-10-12, the user's ask: it moves freely): drawn before the glyph it
    /// stands ahead of, a blank either side; the glyphs after it keep their zones and their slabs, counted on past it.
    /// </summary>
    [Fact]
    public void TheToolbarsModelName_AmongTheGlyphs_TheGlyphsAfterItKeepTheirZones()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧 🎓 🌐", @"D:\x", null, "llama", 1);
        pane.Show();
        pane.ShowInput("abc", 3);

        // "🔧" 0–1, " llama" 3–7, " 🎓" 9–10, " 🌐" 12–13, the path on the last four cells.
        Assert.Contains("\n🔧 llama 🎓 🌐" + new string(' ', 21) + @"D:\x", Output);
        Assert.True(pane.TryHitToolbar(0, 103, out var tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 0), tool);
        Assert.True(pane.TryHitToolbar(3, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Model, "", 3), tool);
        Assert.True(pane.TryHitToolbar(7, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Model, tool.Zone);
        Assert.True(pane.TryHitToolbar(8, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Row, tool.Zone);
        Assert.True(pane.TryHitToolbar(10, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🎓", 9), tool);
        Assert.True(pane.TryHitToolbar(12, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🌐", 12), tool);
        Assert.True(pane.TryHitToolbar(36, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Path, tool.Zone);

        // At the strip's start: the name first, every glyph after it.
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧 🎓", "", null, "llama", 0);
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        Assert.StartsWith("llama 🔧 🎓", Output[mark..]);
        Assert.True(pane.TryHitToolbar(0, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Model, "", 0), tool);
        Assert.True(pane.TryHitToolbar(6, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🔧", 6), tool);
    }

    [Fact]
    public void TheToolbarsModelName_AmongTheGlyphs_AnOffGlyphAfterItIsStillOnTheSlab()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧 🎓 🌐", "", [2], "llama", 1);
        pane.Show();

        var fill = Theme.ToolbarOff.Background;
        string slab = $"48;2;{fill.R};{fill.G};{fill.B}m";
        Assert.Contains(slab + "🌐", Output);
        Assert.DoesNotContain(slab + "🎓", Output);
        Assert.Contains("llama", Output);
    }


    /// <summary>
    /// The right edge's slots (later on 2026-10-12, Hint bar's Working directory): the model and the working directory in their order
    /// behind the separator, each a zone, the path cut from the front to what is left and gone under eight cells; a path in the flow is
    /// a zone where it landed; with no model slot the model keeps the edge ahead of a right path.
    /// </summary>
    [Fact]
    public void HintLayout_TheRightEdge_HoldsTheModelAndTheWorkingDirectory_InTheirOrder()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Trailer = () => "llama";
        pane.TrailerMark = () => "◕";
        IReadOnlyList<ScreenPane.HintSlot> layout = [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Model.AtRight(), ScreenPane.HintSlot.Path(@"D:\x").AtRight()];
        pane.HintLayout = () => layout;
        pane.Show();
        pane.ShowInput("abc", 3);

        // "llama ◕" 25–31 (the mark at 31), " · ", "D:\x" 35–38.
        Assert.Contains("\n1k" + new string(' ', 23) + @"llama ◕ · D:\x", Output);
        Assert.True(pane.TryHitHint(25, 102, out var hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 25), hit);
        Assert.True(pane.TryHitHint(31, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Mark, "", 31), hit);
        Assert.True(pane.TryHitHint(33, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.True(pane.TryHitHint(36, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Path, "", 35), hit);
        Assert.Equal(ScreenPane.HintPathKey, InputLine.HintPairKey(hit));
        Assert.Equal(ScreenPane.HintPathKey, ScreenPane.OutsideKeyOf(new ScreenPane.OffPaneHit(hit, null)));

        // The path first: "D:\x" 25–28, the model to the edge.
        layout = [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Path(@"D:\x").AtRight(), ScreenPane.HintSlot.Model.AtRight()];
        int mark = Output.Length;
        pane.RefreshHint();
        Assert.Contains("1k" + new string(' ', 23) + @"D:\x · llama ◕", Output[mark..]);
        Assert.True(pane.TryHitHint(26, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Path, "", 25), hit);
        Assert.True(pane.TryHitHint(38, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Mark, "", 38), hit);

        // A long path is cut from the front to what is left; with no room it goes.
        layout = [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Model.AtRight(), ScreenPane.HintSlot.Path(new string('p', 60)).AtRight()];
        mark = Output.Length;
        pane.RefreshHint();
        Assert.Contains("1k  llama ◕ · " + ScreenPane.FitTail(new string('p', 60), 25), Output[mark..]);
        layout = [ScreenPane.HintSlot.Of(new string('x', 26)), ScreenPane.HintSlot.Model.AtRight(), ScreenPane.HintSlot.Path(@"D:\x").AtRight()];
        mark = Output.Length;
        pane.RefreshHint();
        Assert.Contains(ScreenPane.PinRight(new string('x', 26), "llama", "◕", 39), Output[mark..]);

        // In the flow: a zone where it landed, the model at the edge as always (no model slot).
        layout = [ScreenPane.HintSlot.Path(@"D:\x"), ScreenPane.HintSlot.Of("1k")];
        mark = Output.Length;
        pane.RefreshHint();
        Assert.Contains(ScreenPane.PinRight(@"D:\x · 1k", "llama", "◕", 39), Output[mark..]);
        Assert.True(pane.TryHitHint(1, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Path, "", 0), hit);

        // No model slot and a path at the right: the model ahead of it.
        layout = [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Path(@"D:\x").AtRight()];
        mark = Output.Length;
        pane.RefreshHint();
        Assert.Contains("1k" + new string(' ', 23) + @"llama ◕ · D:\x", Output[mark..]);
    }

    /// <summary>The toolbar's model name with its reasoning mark (later on 2026-10-12, the user's ask): after the name, its own zone, in the mark's colour.</summary>
    [Fact]
    public void TheToolbarsModelName_CarriesItsMark_AZoneOfItsOwn()
    {
        Assert.Equal("🔧" + new string(' ', 23) + @"D:\x · llama ◕", ScreenPane.ToolbarRow("🔧", @"D:\x", "llama", "◕", 39));
        Assert.Equal(ScreenPane.ToolbarRow("🔧", @"D:\x", "llama", 39), ScreenPane.ToolbarRow("🔧", @"D:\x", "llama", "", 39));

        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", @"D:\x", null, "llama", -1, "◕");
        pane.Show();
        pane.ShowInput("abc", 3);
        Assert.True(pane.TryHitToolbar(38, 103, out var tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Mark, "", 38), tool);
        Assert.True(pane.TryHitToolbar(33, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Model, "", 32), tool);
        Assert.Equal(ScreenPane.ToolbarMarkKey, InputLine.ToolbarPairKey(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Mark, "", 38)));
        Assert.Equal(ScreenPane.ToolbarMarkKey, ScreenPane.OutsideKeyOf(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Mark, "", 38))));

        // Among the glyphs: "🔧" 0–1, " llama ◕" 3–9 (the mark at 9), " 🎓" 11–12.
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧 🎓", "", null, "llama", 1, "◕");
        _time.Advance(ScreenPane.Tick);
        Assert.True(pane.TryHitToolbar(9, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Mark, "", 9), tool);
        Assert.True(pane.TryHitToolbar(5, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Model, "", 3), tool);
        Assert.True(pane.TryHitToolbar(11, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, "🎓", 11), tool);
    }

    [Fact]
    public void TheToolbarsModelMark_IsDrawnInItsOwnStyle()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts("🔧", "", null, "llama", -1, "◕");
        pane.Show();

        Assert.Contains(Sgr(Theme.Tertiary) + "◕", Output);
        Assert.DoesNotContain(Sgr(Theme.Tertiary) + "llama", Output);
    }

    /// <summary>
    /// The KV cache item (2026-12-05, the user's ask: an item of its own on both bars, <c>8-bit · llama ◕</c> by default; the precision led
    /// the model's name under <i>Show KV on tool bars</i> from 2026-12-04 until then): on both bars a zone of its own cells, the separator
    /// the row's, the name and the mark their own as ever; under an open pane too.
    /// </summary>
    [Fact]
    public void TheKvItem_IsAZoneOfItsOwn_OnBothBars()
    {
        Assert.Equal(ScreenPane.HintZone.Kv, ScreenPane.HintHitAt("", 0, 32, int.MaxValue, 38, int.MaxValue, -1, 0, -1, 0, -1, 0, -1, 0, 26, 24, 5).Zone);
        Assert.Equal(ScreenPane.HintZone.Row, ScreenPane.HintHitAt("", 0, 32, int.MaxValue, 38, int.MaxValue, -1, 0, -1, 0, -1, 0, -1, 0, 26).Zone);
        Assert.Equal(ScreenPane.HintZone.Row, ScreenPane.HintHitAt("", 0, 32, int.MaxValue, 38, int.MaxValue, -1, 0, -1, 0, -1, 0, -1, 0, 30, 24, 5).Zone);

        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Trailer = () => "llama";
        pane.TrailerMark = () => "◕";
        pane.StatusKv = () => "8-bit";
        IReadOnlyList<ScreenPane.HintSlot> layout = [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Kv.AtRight(), ScreenPane.HintSlot.Model.AtRight()];
        pane.HintLayout = () => layout;
        pane.Toolbar = () => new ScreenPane.ToolbarParts([ScreenPane.ToolbarItem.GlyphOf("🔧")], [ScreenPane.ToolbarItem.KvOf("8-bit"), ScreenPane.ToolbarItem.ModelOf("llama", "◕")]);
        pane.Show();
        pane.ShowInput("abc", 3);

        // "8-bit" 24–28, " · " 29–31, "llama" 32–36, "◕" 38, on the hint row (102) and the toolbar (103) alike.
        Assert.Contains("\n1k" + new string(' ', 22) + "8-bit · llama ◕", Output);
        Assert.True(pane.TryHitHint(26, 102, out var hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Kv, "", 24), hit);
        Assert.Equal(ChatScreen.ServerKvLine, ChatScreen.OffPaneLine(new ScreenPane.OffPaneHit(hit, null)));
        Assert.Equal(ScreenPane.HintKvKey, InputLine.HintPairKey(hit));
        Assert.True(pane.TryHitHint(30, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.True(pane.TryHitHint(34, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 32), hit);
        Assert.True(pane.TryHitHint(38, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Mark, hit.Zone);

        Assert.True(pane.TryHitToolbar(26, 103, out var tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Kv, "", 24), tool);
        Assert.Equal(ScreenPane.ToolbarKvKey, InputLine.ToolbarPairKey(tool));
        Assert.Equal(ScreenPane.ToolbarKvKey, ScreenPane.OutsideKeyOf(new ScreenPane.OffPaneHit(null, tool)));
        Assert.Equal(ChatScreen.ServerKvLine, ChatScreen.OffPaneLine(new ScreenPane.OffPaneHit(null, tool)));
        Assert.True(pane.TryHitToolbar(30, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Row, tool.Zone);
        Assert.True(pane.TryHitToolbar(34, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Model, "", 32), tool);
        Assert.True(pane.TryHitToolbar(38, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Mark, tool.Zone);

        // An empty KV cache (another server) draws nothing, nor a separator for it, and the name's cells are the name's.
        pane.StatusKv = () => "";
        pane.Toolbar = () => new ScreenPane.ToolbarParts([ScreenPane.ToolbarItem.GlyphOf("🔧")], [ScreenPane.ToolbarItem.ModelOf("llama", "◕")]);
        _time.Advance(ScreenPane.Tick);
        pane.RefreshHint();
        Assert.True(pane.TryHitHint(26, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.Row, hit.Zone);
        Assert.True(pane.TryHitHint(34, 102, out hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Trailer, "", 32), hit);
        Assert.True(pane.TryHitToolbar(26, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Row, tool.Zone);
        Assert.True(pane.TryHitToolbar(34, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Model, tool.Zone);

        // Under an open pane (rows 100–101, the rule 102, the hint row 103, the toolbar 104) the word still answers on both bars.
        pane.StatusKv = () => "8-bit";
        pane.Toolbar = () => new ScreenPane.ToolbarParts([ScreenPane.ToolbarItem.GlyphOf("🔧")], [ScreenPane.ToolbarItem.KvOf("8-bit"), ScreenPane.ToolbarItem.ModelOf("llama", "◕")]);
        pane.ShowOverlay(new Markup("a\nb"), "keys", close: true);
        Assert.Equal(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Kv, "", 24), null), pane.OffPaneHitAt(26, 103));
        Assert.Equal(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Kv, "", 24)), pane.OffPaneHitAt(26, 104));
    }

    /// <summary>💤 at the mark's end is a zone of its own on both bars (2026-12-31), under an open pane too; the icon and the blank after it stay the icon's.</summary>
    [Fact]
    public void TheUnloadedMark_IsAZoneOfItsOwn_OnBothBars()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Trailer = () => "llama";
        pane.TrailerMark = () => "◕ 💤";
        IReadOnlyList<ScreenPane.HintSlot> layout = [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Model.AtRight()];
        pane.HintLayout = () => layout;
        pane.Toolbar = () => new ScreenPane.ToolbarParts([ScreenPane.ToolbarItem.GlyphOf("🔧")], [ScreenPane.ToolbarItem.ModelOf("llama", "◕ 💤")]);
        pane.Show();
        pane.ShowInput("abc", 3);

        // "llama" 29–33, "◕" 35, 💤 37–38, on both rows.
        (int X, ScreenPane.HintZone Hint, ScreenPane.ToolbarZone Tool, int Column)[] cells =
        [
            (30, ScreenPane.HintZone.Trailer, ScreenPane.ToolbarZone.Model, 29), (35, ScreenPane.HintZone.Mark, ScreenPane.ToolbarZone.Mark, 35),
            (36, ScreenPane.HintZone.Mark, ScreenPane.ToolbarZone.Mark, 35), (37, ScreenPane.HintZone.Unloaded, ScreenPane.ToolbarZone.Unloaded, 37),
            (38, ScreenPane.HintZone.Unloaded, ScreenPane.ToolbarZone.Unloaded, 37),
        ];
        foreach (var (x, zone, toolZone, column) in cells)
        {
            Assert.True(pane.TryHitHint(x, 102, out var hit));
            Assert.Equal(new ScreenPane.HintHit(zone, "", column), hit);
            Assert.True(pane.TryHitToolbar(x, 103, out var tool));
            Assert.Equal(new ScreenPane.ToolbarHit(toolZone, "", column), tool);
        }

        pane.ShowOverlay(new Markup("a\nb"), "keys", close: true);
        Assert.Equal(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Unloaded, "", 37), null), pane.OffPaneHitAt(38, 103));
        Assert.Equal(new ScreenPane.OffPaneHit(null, new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Unloaded, "", 37)), pane.OffPaneHitAt(38, 104));
        Assert.Equal(new ScreenPane.OffPaneHit(new ScreenPane.HintHit(ScreenPane.HintZone.Mark, "", 35), null), pane.OffPaneHitAt(35, 103));
    }

    /// <summary>
    /// A KV cache item is never cut (2026-12-05; the precision leading the name stayed whole from 2026-12-04): on a narrow row the name is
    /// cut first, then the word goes whole; never <c>bit</c>.
    /// </summary>
    [Fact]
    public void AKvItem_IsNeverCut_TheNameGivesWayFirst()
    {
        _cursorTop = 100;
        using var pane = Pane();
        string name = "qwen3.8-27b-nvfp4-very-high-" + new string('x', 20);
        pane.Hint = () => "idle";
        pane.Trailer = () => name;
        pane.TrailerMark = () => "◕";
        pane.StatusKv = () => "8-bit";
        IReadOnlyList<ScreenPane.HintSlot> layout = [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Kv.AtRight(), ScreenPane.HintSlot.Model.AtRight()];
        pane.HintLayout = () => layout;
        pane.Toolbar = () => new ScreenPane.ToolbarParts([ScreenPane.ToolbarItem.GlyphOf("🔧")], [ScreenPane.ToolbarItem.KvOf("8-bit"), ScreenPane.ToolbarItem.ModelOf(name, "◕")]);
        pane.Show();

        // The name is cut (…), the word whole beside it on both bars.
        Assert.Contains("8-bit · qwen3.8", Output);
        Assert.Contains("…", Output);

        // With no room left on the right the name goes, then the word goes whole: never cut to "bit".
        IReadOnlyList<ScreenPane.HintSlot> crowded = [ScreenPane.HintSlot.Of("a long text on the left that fills the row"), ScreenPane.HintSlot.Kv.AtRight(), ScreenPane.HintSlot.Model.AtRight()];
        pane.HintLayout = () => crowded;
        pane.Toolbar = () => new ScreenPane.ToolbarParts([.. Enumerable.Repeat(ScreenPane.ToolbarItem.GlyphOf("🔧"), 18)], [ScreenPane.ToolbarItem.KvOf("8-bit"), ScreenPane.ToolbarItem.ModelOf(name, "◕")]);
        _time.Advance(ScreenPane.Tick);
        pane.RefreshHint();
        Assert.DoesNotMatch("(?<!8-)bit", Output);
    }

    /// <summary>A KV item pinned left (2026-12-05, review #11) is whole or gone, never cut: with room it shows, crowded it goes whole.</summary>
    [Fact]
    public void AKvItemPinnedLeft_IsNeverCut()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.StatusKv = () => "8-bit";
        IReadOnlyList<ScreenPane.HintSlot> roomy = [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Kv];
        pane.HintLayout = () => roomy;
        pane.Show();
        Assert.Contains("1k · 8-bit", Output);

        IReadOnlyList<ScreenPane.HintSlot> crowded = [ScreenPane.HintSlot.Of("a long text on the left that fill"), ScreenPane.HintSlot.Kv];
        pane.HintLayout = () => crowded;
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        pane.RefreshHint();
        Assert.Contains("a long text", Output[mark..]);
        Assert.DoesNotContain("· 8", Output[mark..]);
    }

    /// <summary>The KV cache item in the name's style, not the mark's (2026-12-04, the user's ask; an item of its own since 2026-12-05).</summary>
    [Fact]
    public void TheKvItem_IsDrawnInTheNamesStyle()
    {
        _console.EmitAnsiSequences();
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts([ScreenPane.ToolbarItem.GlyphOf("🔧")], [ScreenPane.ToolbarItem.KvOf("8-bit"), ScreenPane.ToolbarItem.ModelOf("llama", "◕")]);
        pane.Show();

        Assert.Contains(Sgr(Theme.Tertiary) + "◕", Output);
        Assert.Contains("8-bit", Output);
        Assert.Contains("llama", Output);
        Assert.DoesNotContain(Sgr(Theme.Tertiary) + "8-bit", Output);
    }

    /// <summary>
    /// The toolbar's model name and working directory collapse for its glyphs (later on 2026-10-12, the user's ask): whole when they
    /// fit, cut to their least cells, else gone — the name with its mark, the path first — and a short path stays whole in less.
    /// </summary>
    [Fact]
    public void TheToolbarsModelAndPath_CollapseForTheGlyphs()
    {
        string strip = string.Join(' ', Enumerable.Repeat("🔧", 10));   // 29 cells
        // 39 cells: 8 left after the strip and the gap — the long name's 6 after its mark are too few, the path takes the 8.
        Assert.Equal(strip + new string(' ', 6) + @"D:\x", ScreenPane.ToolbarRow(strip, @"D:\x", "qwen3-30b-a3b", "◕", 39));
        Assert.Equal(strip + new string(' ', 3) + "llama ◕", ScreenPane.ToolbarRow(strip, "", "llama", "◕", 39));   // a short one fits whole
        // 34 cells: 3 left — the name gone, a one-cell path whole.
        Assert.Equal(strip + new string(' ', 4) + "~", ScreenPane.ToolbarRow(strip, "~", "llama", "◕", 34));
        Assert.Equal(strip, ScreenPane.ToolbarRow(strip, @"D:\Repo\NeonCompanion", "llama", "◕", 34));   // a long path in 3: gone
        Assert.Equal("qwen3-3…", ScreenPane.FitName("qwen3-30b-a3b", ScreenPane.TrailerMinCells));
        Assert.Equal("", ScreenPane.FitName("qwen3-30b-a3b", ScreenPane.TrailerMinCells - 1));
        Assert.Equal("…Companion", ScreenPane.FitPath(@"D:\Repo\NeonCompanion", 10));
        Assert.Equal("", ScreenPane.FitPath(@"D:\Repo\NeonCompanion", ScreenPane.ToolbarPathMinCells - 1));
    }

    /// <summary>The model's name among the glyphs gives way to the glyphs after it (later on 2026-10-12): with no room between them it goes, and every glyph stays.</summary>
    [Fact]
    public void TheToolbarsModelAmongTheGlyphs_CollapsesForTheGlyphsAfterIt()
    {
        _cursorTop = 100;
        string strip = string.Join(' ', Enumerable.Repeat("🔧", 10));
        _console.Profile.Width = 30;   // 29 cells: the strip alone
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts(strip, "", null, "qwen3-30b-a3b", 5, "◕");
        pane.Show();
        pane.ShowInput("abc", 3);
        Assert.Contains(strip, Output);
        Assert.DoesNotContain("qwen", Output);
        Assert.False(pane.TryHitToolbar(12, 103, out var tool) && tool.Zone == ScreenPane.ToolbarZone.Model);

        // 49 cells: 14 + 1 ahead, 1 + 14 after, 19 between — the name whole between the fifth glyph and the sixth.
        _console.Profile.Width = 50;
        int mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        string half = string.Join(' ', Enumerable.Repeat("🔧", 5));
        Assert.Contains(half + " qwen3-30b-a3b ◕ " + half, Output[mark..]);
    }

    /// <summary>The hint row's working directory and model in the flow collapse for the rest of it (later on 2026-10-12): the path first, then the model.</summary>
    [Fact]
    public void TheHintRowsPathAndModelInTheFlow_CollapseForTheRest()
    {
        _cursorTop = 100;
        _console.Profile.Width = 30;   // 29 cells
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Trailer = () => "qwen3-30b-a3b";
        pane.TrailerMark = () => "◕";
        IReadOnlyList<ScreenPane.HintSlot> layout = [ScreenPane.HintSlot.Model, ScreenPane.HintSlot.Of("usage 1,234 tokens"), ScreenPane.HintSlot.Path(@"D:\Repo\NeonCompanion")];
        pane.HintLayout = () => layout;
        pane.Show();
        pane.ShowInput("abc", 3);

        // 15 + 3 + 18 + 3 + 21 cells: the path goes, then the model, and the tally stands whole.
        Assert.Contains("\nusage 1,234 tokens", Output);
        Assert.DoesNotContain("qwen", Output);
        Assert.DoesNotContain("NeonCompanion", Output);

        // 61 cells: all of it.
        _console.Profile.Width = 62;
        int mark = Output.Length;
        pane.RefreshHint();
        Assert.Contains(@"qwen3-30b-a3b ◕ · usage 1,234 tokens · D:\Repo\NeonCompanion", Output[mark..]);

        // 45 cells: the path alone goes.
        _console.Profile.Width = 46;
        mark = Output.Length;
        pane.RefreshHint();
        Assert.Contains("qwen3-30b-a3b ◕ · usage 1,234 tokens", Output[mark..]);
        Assert.DoesNotContain("NeonCompanion", Output[mark..]);
    }

    // ── The pictures' timer, pinned left (2026-11-27, the user's call) ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// The pictures' timer drops last of all, after the queued count and <c>⚡ n</c>; beside 📷, which never goes, it goes; alone it is cut,
    /// never dropped. Its width is the left end's, and one more cell between it and the queued count.
    /// </summary>
    [Fact]
    public void LowerRuleFit_ThePicturesTimer_StaysLongest_BesideTheCameraItGoes_AloneItIsCut()
    {
        LowerRuleItem pictures = new(LowerRuleKind.Pictures, "🖼️  2 · 00:12");
        LowerRuleItem queued = new(LowerRuleKind.Queued, "⏳ 2 queued");
        LowerRuleItem brain = new(LowerRuleKind.Learning, "🧠");
        LowerRuleItem processes = new(LowerRuleKind.Processes, "⚡ 1");
        LowerRuleItem camera = new(LowerRuleKind.Camera, "📷");
        static int W(LowerRuleItem item) => TextCells.Width(item.Text);
        static int Room(LowerRuleItem[] left, LowerRuleItem[] right) =>
            left.Sum(i => W(i) + 3) + (Math.Max(0, left.Length - 1) * (ScreenPane.LowerRuleGap - 1))
            + (right.Length == 0 ? 0 : right.Sum(W) + ((right.Length - 1) * (ScreenPane.LowerRuleGap + 2)) + 3)
            + ScreenPane.RuleTitleMinRule;

        LowerRuleItem[] all = [pictures, queued, brain, processes];
        Assert.Equal(all, ScreenPane.LowerRuleFit(all, Room([pictures, queued], [brain, processes])).Kept);
        Assert.Equal(new[] { pictures, queued, processes }, ScreenPane.LowerRuleFit(all, Room([pictures, queued], [brain, processes]) - 1).Kept);
        Assert.Equal(new[] { pictures, processes }, ScreenPane.LowerRuleFit(all, Room([pictures, queued], [processes]) - 1).Kept);
        Assert.Equal(new[] { pictures }, ScreenPane.LowerRuleFit(all, Room([pictures], [processes]) - 1).Kept);
        Assert.Equal(new[] { camera }, ScreenPane.LowerRuleFit([pictures, camera], Room([pictures], [camera]) - 1).Kept);

        var cut = Assert.Single(ScreenPane.LowerRuleFit([pictures], Room([pictures], []) - 1).Kept);
        Assert.Equal(LowerRuleKind.Pictures, cut.Kind);
        Assert.NotEqual(pictures.Text, cut.Text);
    }

    /// <summary>
    /// The pictures' timer and the queued count drawn at the left end, in that order, the jobs at the right: the row is exactly the window's
    /// width, and each left item takes its own click.
    /// </summary>
    [Fact]
    public void TheLowerRule_DrawsThePicturesThenTheQueuedCountAtTheLeft_TheJobsRight()
    {
        _cursorTop = 100;
        LowerRuleItem pictures = new(LowerRuleKind.Pictures, "🖼️  00:12");
        LowerRuleItem queued = new(LowerRuleKind.Queued, "⏳ 2 queued");
        LowerRuleItem processes = new(LowerRuleKind.Processes, "⚡ 1");
        _console.Profile.Width = 60;
        using var pane = Pane();
        pane.LowerRuleItems = () => [pictures, queued, processes];
        pane.Show();

        int fill = 60 - (TextCells.Width(pictures.Text) + 3 + TextCells.Width(queued.Text) + 3 + (ScreenPane.LowerRuleGap - 1) + TextCells.Width(processes.Text) + 3);
        string row = Output.Split('\n').Last(l => l.Contains(queued.Text, StringComparison.Ordinal));
        Assert.Equal("─ " + pictures.Text + " ── " + queued.Text + " " + Rule(fill) + " " + processes.Text + " ─", row);
        Assert.Equal(LowerRuleKind.Pictures, pane.LowerRuleItemAt(3, 101));
        Assert.Equal(LowerRuleKind.Queued, pane.LowerRuleItemAt(2 + TextCells.Width(pictures.Text) + 5, 101));
    }

    /// <summary>The timer's clock moving repaints the lower rule's row alone, not the whole pane (2026-11-27): one row a second.</summary>
    [Fact]
    public void ThePicturesClock_RepaintsTheLowerRuleAlone()
    {
        _cursorTop = 100;
        string text = "🖼️  00:01";
        using var pane = Pane();
        pane.LowerRuleItems = () => [new(LowerRuleKind.Pictures, text)];
        pane.Show();
        pane.ShowInput("", 0);

        int mark = Output.Length;
        text = "🖼️  00:02";
        _time.Advance(ScreenPane.Tick);
        string drawn = Output[mark..];
        Assert.Contains("─ 🖼️  00:02 ", drawn);
        Assert.DoesNotContain(Rule(40), drawn);   // the upper rule isn't drawn again
    }
}
