using NeonSidekick.App;
using NeonSidekick.Plans;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The empty message box's ghost text (2026-12-26, the user's pick) in headless Edge: the lead and as many whole commands as its one line holds,
/// six at most, others after each send, in the theme's dim; and a private conversation's end leaves the box empty, one row high.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string GhostNow = "document.getElementById('draft').placeholder";

    private static readonly IReadOnlyList<string> GhostPool = WebCommands.GhostPool(new WebCommandSettings(Commands: true, FileTools: true, ObsidianTools: true));

    private static WebState Ghosted(IReadOnlyList<string>? commands = null, string lead = WebUiText.GhostLead) => State() with { Ghost = lead, GhostCommands = commands ?? GhostPool };

    private static string[] CommandsOf(string ghost) =>
        ghost.Contains(", or ", StringComparison.Ordinal) ? ghost[(ghost.IndexOf(", or ", StringComparison.Ordinal) + 5)..].Split(" · ") : [];

    [WindowsTheory]
    [InlineData(320)]
    [InlineData(390)]
    [InlineData(900)]
    public async Task TheGhost_NamesWholeCommands_OnOneRow_OthersAfterASend(int width)
    {
        _backend.Css = ":root { --dim: #010203; }\n";
        _backend.Snap = new WebSnapshot([], [], Ghosted(), WebUiText.Words);
        if (await SignedInAsync("/", width) is not { } page)
        {
            return;
        }

        await page.WaitAsync(GhostNow + " !== ''", "the ghost");
        string first = await page.TextAsync(GhostNow);
        Assert.StartsWith(WebUiText.GhostLead + ", or /", first, StringComparison.Ordinal);
        string[] shown = CommandsOf(first);
        Assert.All(shown, c => Assert.Contains(c, GhostPool));
        Assert.True(width == 900 ? shown.Length == 6 : shown.Length is >= 1 and < 6, first);
        const string OneRow = "document.getElementById('draft').offsetHeight <= 48 && document.getElementById('draft').scrollHeight <= document.getElementById('draft').clientHeight";
        Assert.True((await page.EvalAsync(OneRow)).GetBoolean(), first);
        Assert.Equal("rgb(1, 2, 3)|1", await page.TextAsync("(s => s.color + '|' + s.opacity)(getComputedStyle(" + Draft + ", '::placeholder'))"));

        // The same while it stands, whatever else the state says; the ones after it once a message went.
        Publish("state", Json(Ghosted() with { Title = "A name" }));
        await page.WaitAsync("document.getElementById('session-name').textContent === 'A name'", "the state");
        Assert.Equal(first, await page.TextAsync(GhostNow));
        await SetDraftAsync(page, "hello");
        await page.EvalAsync("document.getElementById('send').click()");
        await page.WaitAsync(Draft + ".value === ''", "the message sent");
        string[] next = CommandsOf(await page.TextAsync(GhostNow));
        int last = GhostPool.ToList().IndexOf(shown[^1]);
        Assert.Equal(GhostPool[(last + 1) % GhostPool.Count], next[0]);
        Assert.True((await page.EvalAsync(OneRow)).GetBoolean());
    }

    [WindowsFact]
    public async Task TheGhost_KeepsAShortListsOrder_CutsALeadTooWide_AndIsNothingWhenTheAppSendsNone()
    {
        _backend.Snap = new WebSnapshot([], [], Ghosted(["/plan approve", "/plan cancel"], PlanText.PlaceholderLead), WebUiText.Words);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return;
        }

        await page.WaitAsync(GhostNow + " === " + System.Text.Json.JsonSerializer.Serialize(PlanText.Placeholder), "plan mode's line, the terminal's own", show: GhostNow);
        await SetDraftAsync(page, "x");
        await SetDraftAsync(page, "");
        Assert.Equal(PlanText.Placeholder, await page.TextAsync(GhostNow));

        Publish("state", Json(Ghosted([])));
        await page.WaitAsync(GhostNow + " === " + System.Text.Json.JsonSerializer.Serialize(WebUiText.GhostLead), "the lead alone");

        Publish("state", Json(Ghosted([], string.Concat(Enumerable.Repeat("a very long lead ", 20)))));
        await page.WaitAsync(GhostNow + ".endsWith('…')", "a lead cut");
        Assert.True((await page.EvalAsync(Draft + ".scrollHeight <= " + Draft + ".clientHeight && " + Draft + ".offsetHeight <= 48")).GetBoolean(), "one row");

        Publish("state", Json(State()));
        await page.WaitAsync(GhostNow + " === ''", "none");
        Assert.Equal("Message", await page.TextAsync(Draft + ".getAttribute('aria-label')"));   // named all the same
    }

    [WindowsFact]
    public async Task APrivateConversationsEnd_LeavesTheBoxOneRowHigh_NoClear_WithItsGhost()
    {
        _backend.Snap = new WebSnapshot([], [], Ghosted() with { Private = "one" }, WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        await page.WaitAsync("sessionStorage.getItem('neon.private') === 'one'", "the private stretch");
        double bare = (await page.EvalAsync(Draft + ".offsetHeight")).GetDouble();
        await SetDraftAsync(page, "one\ntwo\nthree\nfour");
        Assert.True((await page.EvalAsync(Draft + ".offsetHeight")).GetDouble() > bare + 40);
        Publish("state", Json(Ghosted()));
        await page.WaitAsync(Draft + ".value === ''", "the draft dropped");
        Assert.Equal(bare, (await page.EvalAsync(Draft + ".offsetHeight")).GetDouble());
        Assert.True(await HiddenAsync(page, "clear-draft"));
        Assert.StartsWith(WebUiText.GhostLead, await page.TextAsync(GhostNow), StringComparison.Ordinal);
    }
}
