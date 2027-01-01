using NeonSidekick.App;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// Which slash commands the Web UI's page may run (later on 2026-10-14): every command classed, the never list, the forms that open a PC pane
/// refused with the form that works, the pick and list forms, the settings that gate them, and an unknown word's offers.
/// </summary>
public sealed class WebCommandsTests
{
    private static readonly WebCommandSettings On = new(Commands: true, FileTools: true, ObsidianTools: true);

    public static TheoryData<SlashCommand> Commands()
    {
        var data = new TheoryData<SlashCommand>();
        foreach (var command in Enum.GetValues<SlashCommand>())
        {
            data.Add(command);
        }

        return data;
    }

    private static string LineOf(SlashCommand command) => command switch
    {
        SlashCommand.None => "hello",
        SlashCommand.Unknown => "/nosuch",
        SlashCommand.Overloaded => "/about me",
        _ => SlashCommands.Completions.FirstOrDefault(c => SlashCommands.Parse(c.Text).Command == command)?.Text ?? "/" + command.ToString().ToLowerInvariant(),
    };

    /// <summary>The page's ghost text (2026-12-26) names nothing the page would refuse, and follows the settings as the check does.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheGhostsCommands_AreTheBasicOnesThePageRuns(bool files)
    {
        var settings = On with { FileTools = files };

        var pool = WebCommands.GhostPool(settings);

        Assert.All(pool, word => Assert.NotEqual(WebCommandKind.Refused, WebCommands.Check(word, settings).Kind));
        Assert.All(SlashCommands.BasicCommands.Except(pool), word => Assert.True(word == SlashCommands.ExportWord || WebCommands.Check(word, settings).Kind == WebCommandKind.Refused, word));
        Assert.Equal(pool.Order(StringComparer.Ordinal), pool);
        Assert.Contains("/model", pool);
        Assert.Contains("/queue", pool);   // opens on the page itself
        Assert.DoesNotContain("/settings", pool);
        Assert.DoesNotContain("/exit", pool);
        Assert.Empty(WebCommands.GhostPool(settings with { Commands = false }));
        Assert.All((string[])["/plan approve", "/plan cancel", "/plan ready"], line => Assert.True(WebCommands.Check(line, settings).Allowed, line));   // plan mode's own
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void EveryCommand_HasAVerdict_AndARefusalSaysWhy(SlashCommand command)
    {
        string line = LineOf(command);
        var verdict = WebCommands.Check(command, "", line, On);

        if (verdict.Allowed)
        {
            Assert.Null(verdict.Reason);
            Assert.True(command == SlashCommand.None || WebCommands.Offers(command), command + " runs from the page but the dropdown does not offer it");
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(verdict.Reason));
        }

        if (command == SlashCommand.YouTube)
        {
            Assert.Equal(WebUiText.YouTubeTabOff, verdict.Reason);   // the bare word is the saved list (2026-10-18): the tab's, here off
            Assert.False(WebCommands.Offers(command));
        }
        else if (WebCommands.Never.Contains(command))
        {
            Assert.Equal(WebUiText.PcOnly(WebCommands.Word(line)), verdict.Reason);
            Assert.False(WebCommands.Offers(command));
        }
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void WithCommandsOff_EveryCommandNamesTheSetting(SlashCommand command)
    {
        if (command == SlashCommand.None)
        {
            return;
        }

        var verdict = WebCommands.Check(command, "x", LineOf(command), On with { Commands = false });

        Assert.Equal(WebCommandKind.Refused, verdict.Kind);
        Assert.Equal(WebUiText.CommandsOff, verdict.Reason);
    }

    [Theory]
    // Runs
    [InlineData("/new", WebCommandKind.Run)]
    [InlineData("/clear", WebCommandKind.Run)]
    [InlineData("/compact focus keep the plan", WebCommandKind.Run)]   // focus's word since 2026-12-09 (Item #22)
    [InlineData("/compact auto 75", WebCommandKind.Run)]
    [InlineData("/compact auto", WebCommandKind.Refused)]   // its row opens at the PC
    [InlineData("/compact keep the plan", WebCommandKind.Run)]   // the usage error, said on the page
    [InlineData("/help keys", WebCommandKind.Run)]
    [InlineData("/comfy imagine a cat", WebCommandKind.Run)]
    [InlineData("/learn keep the steps", WebCommandKind.Run)]
    [InlineData("/bench grid", WebCommandKind.Run)]
    [InlineData("/bench export", WebCommandKind.Run)]   // 2026-12-29: the file lands on the PC
    [InlineData("/pdf notes.md", WebCommandKind.Run)]
    [InlineData("/pdf merge a.pdf b.pdf", WebCommandKind.Run)]
    [InlineData("/docx notes.md", WebCommandKind.Run)]   // 2026-10-30, review F99
    [InlineData("/docx reply", WebCommandKind.Run)]
    [InlineData("/print reply", WebCommandKind.Run)]
    [InlineData("/avatar model 🦊", WebCommandKind.Run)]
    [InlineData("/avatar model clear", WebCommandKind.Run)]
    [InlineData("/avatar user clear", WebCommandKind.Run)]
    [InlineData("/memory remember the cat is Tom", WebCommandKind.Run)]   // /remember until 2026-11-20
    [InlineData("/memory remember", WebCommandKind.Run)]                  // its usage error, said on the page
    [InlineData("/timer 10m tea", WebCommandKind.Run)]
    [InlineData("/rename Trip notes", WebCommandKind.Run)]
    [InlineData("/tts off", WebCommandKind.Run)]
    [InlineData("/ask on", WebCommandKind.Run)]    // 2026-11-29, as /tts
    [InlineData("/ask off", WebCommandKind.Run)]
    [InlineData("/stt on", WebCommandKind.Run)]
    [InlineData("/memory read-only", WebCommandKind.Run)]
    [InlineData("/memory disabled", WebCommandKind.Run)]   // off's retired word, as at the PC (2026-11-20, review #6)
    [InlineData("/cwd", WebCommandKind.Run)]
    [InlineData("/model qwen3", WebCommandKind.Run)]
    [InlineData("/reasoning high", WebCommandKind.Run)]
    [InlineData("/ha", WebCommandKind.Run)]
    [InlineData("/ha on den 40%", WebCommandKind.Run)]
    [InlineData("/ha say good night", WebCommandKind.Run)]
    [InlineData("/docker", WebCommandKind.Run)]
    [InlineData("/docker stop mysql_dev", WebCommandKind.Run)]
    [InlineData("/shopping add milk", WebCommandKind.Run)]
    [InlineData("/shopping clear all", WebCommandKind.Run)]
    [InlineData("/prompts 2", WebCommandKind.Run)]
    [InlineData("/prompts list", WebCommandKind.Run)]
    [InlineData("/prompts save hello", WebCommandKind.Run)]
    [InlineData("/browser save https://example.com Example", WebCommandKind.Run)]
    [InlineData("/browser unsave 2", WebCommandKind.Run)]
    [InlineData("/plan add the tests", WebCommandKind.Run)]
    [InlineData("/plan open old-plan", WebCommandKind.Run)]
    [InlineData("/claude hi", WebCommandKind.Run)]
    // Picks and lists
    [InlineData("/model", WebCommandKind.Pick)]
    [InlineData("/reasoning", WebCommandKind.Pick)]
    [InlineData("/rewind", WebCommandKind.Pick)]
    [InlineData("/rewind 2", WebCommandKind.Pick)]
    [InlineData("/ha states light", WebCommandKind.List)]
    [InlineData("/docker logs mysql_dev", WebCommandKind.List)]
    [InlineData("/plan open", WebCommandKind.Pick)]   // the plans picker since 2026-10-18, a list until then
    [InlineData("/plan open --chat", WebCommandKind.Pick)]
    [InlineData("/plan open x --chat", WebCommandKind.Run)]
    [InlineData("/plan template", WebCommandKind.Run)]                     // 2026-10-20
    [InlineData("/plan edit the steps to add tests", WebCommandKind.Run)]   // several words: detail or a requirement, as on the PC
    [InlineData("/print", WebCommandKind.List)]
    [InlineData("/print printers", WebCommandKind.List)]
    [InlineData("/camera list", WebCommandKind.List)]
    [InlineData("/screen list", WebCommandKind.List)]
    [InlineData("/monitors list", WebCommandKind.List)]   // 2026-10-23, the monitors plan: the list alone from the page
    [InlineData("/monitors use", WebCommandKind.List)]   // 2026-11-30, the saved setups: the reading forms print as a card
    [InlineData("/monitors profile", WebCommandKind.List)]
    [InlineData("/monitors use desk", WebCommandKind.Run)]   // a setup that would leave no screen asks on the page and the PC
    [InlineData("/monitors back", WebCommandKind.Run)]
    [InlineData("/monitors undo", WebCommandKind.Run)]
    [InlineData("/monitors save desk", WebCommandKind.Run)]
    [InlineData("/monitors delete desk", WebCommandKind.Run)]
    [InlineData("/tree", WebCommandKind.List)]
    [InlineData("/vault", WebCommandKind.List)]
    [InlineData("/process", WebCommandKind.List)]
    [InlineData("/comfy doctor", WebCommandKind.Run)]   // 2026-12-13: /comfy status's place, its report lines reach the page
    [InlineData("/comfy doctor --try", WebCommandKind.Refused)]   // a picture made on the PC
    [InlineData("/comfy status", WebCommandKind.Refused)]   // gone, no alias
    [InlineData("/comfy offered", WebCommandKind.List)]
    // Refused
    [InlineData("/help", WebCommandKind.Refused)]
    [InlineData("/avatar", WebCommandKind.Refused)]   // 2026-12-28: whose avatar must be said
    [InlineData("/avatar clear", WebCommandKind.Refused)]
    [InlineData("/avatar 🦊", WebCommandKind.Refused)]
    [InlineData("/avatar user", WebCommandKind.Refused)]   // the picker
    [InlineData("/avatar model cat", WebCommandKind.Refused)]
    [InlineData("/rename", WebCommandKind.Refused)]
    [InlineData("/tts", WebCommandKind.Refused)]
    [InlineData("/ask", WebCommandKind.Refused)]   // 2026-11-29: a flip from a phone is a guess, so the page says which
    [InlineData("/stt wake on", WebCommandKind.Refused)]
    [InlineData("/stt destination draft", WebCommandKind.Refused)]   // 2026-12-19
    [InlineData("/stt pttkey", WebCommandKind.Refused)]
    [InlineData("/memory", WebCommandKind.Refused)]
    [InlineData("/memory forget", WebCommandKind.Refused)]
    [InlineData("/memory on", WebCommandKind.Refused)]   // read-write's alias until 2026-11-20: the pane's pointer now, as any unknown word
    [InlineData("/cwd D:\\work", WebCommandKind.Refused)]
    [InlineData("/plan edit", WebCommandKind.Refused)]   // 2026-10-20: an editor on the PC
    [InlineData("/plan edit my-plan", WebCommandKind.Refused)]
    [InlineData("/learn sessions", WebCommandKind.Refused)]
    [InlineData("/shopping", WebCommandKind.Refused)]
    [InlineData("/shopping add", WebCommandKind.Refused)]
    [InlineData("/prompts", WebCommandKind.Page)]   // later on 2026-10-15: the page's own saved prompts sheet
    [InlineData("/prompts list --clear", WebCommandKind.Refused)]
    [InlineData("/browser", WebCommandKind.Refused)]
    [InlineData("/browser links", WebCommandKind.Refused)]
    [InlineData("/browser clear all", WebCommandKind.Refused)]
    [InlineData("/browser 2", WebCommandKind.Refused)]
    [InlineData("/browser https://example.com", WebCommandKind.Refused)]
    [InlineData("/camera", WebCommandKind.Refused)]
    [InlineData("/camera snap", WebCommandKind.Refused)]
    [InlineData("/screen", WebCommandKind.Refused)]
    [InlineData("/monitors", WebCommandKind.Refused)]
    [InlineData("/monitors 2 input hdmi-1", WebCommandKind.Refused)]
    [InlineData("/monitors extend", WebCommandKind.Refused)]
    [InlineData("/screen view", WebCommandKind.Refused)]
    [InlineData("/process abc", WebCommandKind.Refused)]
    [InlineData("/comfy view", WebCommandKind.Refused)]
    [InlineData("/comfy purge", WebCommandKind.Refused)]
    [InlineData("/comfy", WebCommandKind.Refused)]   // 2026-10-18: /tools comfy, a page on the PC
    [InlineData("/splash", WebCommandKind.Run)]
    [InlineData("/splash view", WebCommandKind.Refused)]   // 2026-10-18: a window or a question on the PC
    [InlineData("/splash purge", WebCommandKind.Refused)]
    [InlineData("/pasted view", WebCommandKind.Refused)]
    [InlineData("/pasted purge", WebCommandKind.Refused)]
    [InlineData("/downloads purge", WebCommandKind.Refused)]   // 2026-12-31
    [InlineData("/browser downloads", WebCommandKind.Refused)]
    [InlineData("/browser clear downloads", WebCommandKind.Refused)]
    [InlineData("/render view", WebCommandKind.Refused)]   // 2026-11-27: as /pasted's, a window or a question on the PC
    [InlineData("/render purge", WebCommandKind.Refused)]
    [InlineData("/ha stills purge", WebCommandKind.Refused)]   // 2026-10-27: the PC's yes before a delete
    [InlineData("/ha stills view", WebCommandKind.Refused)]
    [InlineData("/ha STILLS", WebCommandKind.Refused)]
    [InlineData("/ha camera", WebCommandKind.Refused)]   // 2026-11-13: a window at the PC; the page points at its own cameras
    [InlineData("/ha Camera Porch", WebCommandKind.Refused)]
    [InlineData("/camera purge", WebCommandKind.Refused)]
    [InlineData("/screen purge", WebCommandKind.Refused)]
    [InlineData("/settings", WebCommandKind.Refused)]
    [InlineData("/theme", WebCommandKind.Refused)]
    [InlineData("/theme edit mine", WebCommandKind.Refused)]   // 2026-11-16: the editor is a pane at the PC
    [InlineData("/view a.png", WebCommandKind.Refused)]
    [InlineData("/view", WebCommandKind.Refused)]   // the picture pane is the PC's (2026-12-19)
    [InlineData("/comfy browse", WebCommandKind.Refused)]
    [InlineData("/render browse", WebCommandKind.Refused)]
    [InlineData("/screen browse", WebCommandKind.Refused)]
    [InlineData("/camera browse", WebCommandKind.Refused)]
    [InlineData("/pasted browse", WebCommandKind.Refused)]
    [InlineData("/splash browse", WebCommandKind.Refused)]
    [InlineData("/ha stills browse", WebCommandKind.Refused)]
    [InlineData("/exit", WebCommandKind.Refused)]
    [InlineData("/webui", WebCommandKind.Refused)]
    [InlineData("/cmd dir", WebCommandKind.Refused)]
    [InlineData("/profile work", WebCommandKind.Refused)]
    [InlineData("/clear history", WebCommandKind.Run)]   // 2026-10-16: the page shares the message history, and may clear it
    [InlineData("/clear history all", WebCommandKind.Refused)]
    [InlineData("/sessions", WebCommandKind.Page)]   // 2026-11-16 (#40): the 🗂️ sheet's Sessions tab
    [InlineData("/sessions 12", WebCommandKind.Run)]
    [InlineData("/sessions #12", WebCommandKind.Run)]
    [InlineData("/sessions title Trip notes", WebCommandKind.Run)]
    [InlineData("/sessions title", WebCommandKind.Refused)]
    [InlineData("/sessions purge 3", WebCommandKind.Refused)]
    [InlineData("/sessions purge all", WebCommandKind.Refused)]
    [InlineData("/sessions export", WebCommandKind.Refused)]
    [InlineData("/sessions foo", WebCommandKind.Refused)]
    [InlineData("/usage sessions", WebCommandKind.Page)]   // 2026-12-04: /sessions' twin
    [InlineData("/usage sessions 12", WebCommandKind.Run)]
    [InlineData("/usage sessions purge 3", WebCommandKind.Refused)]
    [InlineData("/usage bench", WebCommandKind.Refused)]
    [InlineData("/usage database", WebCommandKind.Refused)]   // 2026-12-06: the Database tab, the pane's as /usage is
    [InlineData("/profile persona", WebCommandKind.Refused)]   // /sys's file forms, under /usage from 2026-12-12 and /profile since 2026-12-19; an editor on the PC
    [InlineData("/profile operata reset", WebCommandKind.Refused)]
    [InlineData("/sys persona", WebCommandKind.Refused)]   // unknown since 2026-12-12
    [InlineData("/skills", WebCommandKind.Refused)]
    [InlineData("/youtube", WebCommandKind.Refused)]
    [InlineData("/queue clear", WebCommandKind.Refused)]
    [InlineData("/queue", WebCommandKind.Page)]   // 2026-11-16 (#42): the 🗂️ sheet's Queue tab (a 📣 sheet's from 2026-11-21 to 2026-12-26)
    [InlineData("/queue send", WebCommandKind.Refused)]
    [InlineData("/queue mode manual", WebCommandKind.Refused)]
    [InlineData("/queue cancel hold", WebCommandKind.Refused)]
    [InlineData("/queue foo", WebCommandKind.Refused)]
    [InlineData("/botchat", WebCommandKind.Run)]   // 2026-11-12, the user's ask: every form, the chat shown on the page
    [InlineData("/botchat ada max -- pizza", WebCommandKind.Run)]
    [InlineData("/botchat --resume", WebCommandKind.Run)]
    [InlineData("/botchat --resume and now dessert", WebCommandKind.Run)]
    [InlineData("/botchat --kill", WebCommandKind.Run)]
    [InlineData("/loop 5m /botchat", WebCommandKind.Run)]   // the PC's "can't be looped"
    [InlineData("/midi", WebCommandKind.Refused)]   // the device is the PC's
    [InlineData("/loop 5m hi", WebCommandKind.Run)]   // later on 2026-10-15: the page's too
    [InlineData("/loop 3 hi", WebCommandKind.Run)]
    [InlineData("/loop infinite 5m check the queue", WebCommandKind.Run)]
    [InlineData("/loop 3 /comfy imagine a cat", WebCommandKind.Run)]
    [InlineData("/loop 3 /read notes.txt", WebCommandKind.Refused)]
    [InlineData("/loop", WebCommandKind.Run)]            // the PC's usage error lands on the page
    [InlineData("/loop many hi", WebCommandKind.Run)]
    [InlineData("/loop 3 /foo", WebCommandKind.Run)]     // the PC's unknown command
    [InlineData("/loop 3 /model", WebCommandKind.Run)]   // the PC's "can't be looped"
    [InlineData("/loop 3 /help", WebCommandKind.Run)]
    [InlineData("/update notes", WebCommandKind.Run)]   // 2026-11-04, self-update: it only reads
    [InlineData("/update notes x", WebCommandKind.Run)]   // the usage, not "PC only" (review P14-8)
    [InlineData("/update", WebCommandKind.Refused)]     // installing happens at the PC
    [InlineData("/update rollback", WebCommandKind.Refused)]
    [InlineData("/update cancel", WebCommandKind.Refused)]
    [InlineData("/server", WebCommandKind.Refused)]
    [InlineData("/catalog", WebCommandKind.Refused)]   // 2026-12-23
    [InlineData("/usage", WebCommandKind.Refused)]
    [InlineData("/sampling", WebCommandKind.Refused)]
    public void EachForm_HasItsVerdict(string line, WebCommandKind kind)
    {
        Assert.Equal(kind, WebCommands.Check(line, On).Kind);
    }

    /// <summary><c>/tangent</c> runs from the page (2026-12-20): its refusals and its notice land there.</summary>
    [Theory]
    [InlineData("/tangent")]
    [InlineData("/tangent Side trip")]
    public void Tangent_RunsFromThePage(string line)
    {
        Assert.Contains(SlashCommand.Tangent, WebCommands.Offered);
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check(line, On));
    }

    [Fact]
    public void APaneForm_NamesTheFormThatWorks()
    {
        Assert.Equal(WebUiText.OpensPane("/rename", "/rename <name>"), WebCommands.Check("/rename", On).Reason);
        Assert.Equal(WebUiText.OpensPane("/settings", null), WebCommands.Check("/settings", On).Reason);
        Assert.Equal(WebUiText.OpensPane("/ha stills", null), WebCommands.Check("/ha stills purge", On).Reason);   // never the bare /ha
        Assert.Equal("/ha stills opens a pane or a window at the PC, so it runs there.", WebCommands.Check("/ha stills view", On).Reason);
        Assert.Equal(WebCommandKind.Run, WebCommands.Check("/ha on den", On).Kind);
        Assert.Equal(WebUiText.UseShoppingPage, WebCommands.Check("/shopping", On).Reason);
        Assert.Equal(WebUiText.UseAboutPage, WebCommands.Check("/about", On).Reason);   // 2026-11-08: the page's own About card
        // The Shopping tab off (later on 2026-10-15): the setting that turns it on.
        Assert.Equal(WebUiText.ShoppingTabOff, WebCommands.Check("/shopping", On with { ShoppingTab = false }).Reason);
        // /ha camera (2026-11-13): the Home tab's cameras, or the setting that turns the tab on.
        Assert.Equal(WebUiText.UseHomeCamerasPage, WebCommands.Check("/ha camera", On with { HomeTab = true }).Reason);
        Assert.Equal(WebUiText.UseHomeCamerasPage, WebCommands.Check("/ha camera Porch", On with { HomeTab = true }).Reason);
        Assert.Equal(WebUiText.HomeTabOff, WebCommands.Check("/ha camera Porch", On).Reason);
        Assert.Equal(WebUiText.ShoppingTabOff, WebCommands.Check("/shopping add", On with { ShoppingTab = false }).Reason);
        Assert.Equal(WebCommandKind.Run, WebCommands.Check("/shopping add milk", On with { ShoppingTab = false }).Kind);   // adds from the chat whatever the tab
        Assert.Equal(WebUiText.PcOnly("/cwd <path>"), WebCommands.Check("/cwd D:\\work", On).Reason);

        // /advisor new (2026-11-22, the advisor templates) makes a profile under the home: the PC's. templates runs, and words after new that
        // name no template are still a question to an advisor.
        var advisorIds = new HashSet<string>(["qa"], StringComparer.OrdinalIgnoreCase);
        Assert.Equal(WebUiText.PcOnly("/advisor new"), WebCommands.Check("/advisor new qa", On with { AdvisorTemplateIds = advisorIds }).Reason);
        Assert.Equal(WebUiText.PcOnly("/advisor new"), WebCommands.Check("/advisor new QA reviewer", On with { AdvisorTemplateIds = advisorIds }).Reason);
        Assert.Equal(WebCommandKind.Run, WebCommands.Check("/advisor templates", On with { AdvisorTemplateIds = advisorIds }).Kind);
        Assert.Equal(WebCommandKind.Run, WebCommands.Check("/advisor new hires should start where?", On with { AdvisorTemplateIds = advisorIds }).Kind);
        Assert.Equal(WebCommandKind.Run, WebCommands.Check("/advisor dba Which index?", On with { AdvisorTemplateIds = advisorIds }).Kind);
        // /advisor list (2026-11-23) opens the Advisor list, a pane at the PC: refused, naming the bare /advisor, which lists here.
        Assert.Equal(WebUiText.OpensPane("/advisor list", "/advisor"), WebCommands.Check("/advisor list", On with { AdvisorTemplateIds = advisorIds }).Reason);
        Assert.Equal(WebUiText.OpensPane("/advisor list", "/advisor"), WebCommands.Check("/advisor LIST", On).Reason);
        Assert.Equal(WebCommandKind.Run, WebCommands.Check("/advisor list why?", On).Kind);
        Assert.Equal(WebCommandKind.Run, WebCommands.Check("/advisor", On).Kind);

        // /settings export|import (2026-11-14, the review's #49): the zip lives in the PC's Downloads, so the PC's only, as the docs' Never row says.
        Assert.Equal(WebUiText.PcOnly("/settings export"), WebCommands.Check("/settings export", On).Reason);
        Assert.Equal(WebUiText.PcOnly("/settings import"), WebCommands.Check("/settings import neon.zip", On).Reason);

        // /youtube list (later on 2026-10-16): the Video tab's saved list, or the setting while the tab is off; every other form the PC's.
        Assert.Equal(WebUiText.UseYouTubePage, WebCommands.Check("/youtube list", On with { YouTubeTab = true }).Reason);
        Assert.Equal(WebUiText.UseYouTubePage, WebCommands.Check("/youtube list --clear", On with { YouTubeTab = true }).Reason);
        Assert.Equal(WebUiText.YouTubeTabOff, WebCommands.Check("/youtube list", On).Reason);
        // The bare /youtube (2026-10-18): the saved list as list is, so the same pointer.
        Assert.Equal(WebUiText.UseYouTubePage, WebCommands.Check("/youtube", On with { YouTubeTab = true }).Reason);
        Assert.Equal(WebUiText.YouTubeTabOff, WebCommands.Check("/youtube", On).Reason);
        Assert.Equal(WebUiText.PcOnly("/youtube"), WebCommands.Check("/youtube status", On with { YouTubeTab = true }).Reason);
        Assert.Equal(WebUiText.PcOnly("/youtube"), WebCommands.Check("/youtube play aqz-KE-bpKQ", On with { YouTubeTab = true }).Reason);
        Assert.Contains(SlashCommand.YouTube, WebCommands.Never);
    }

    /// <summary>
    /// <c>/queue</c> from the page (2026-11-16, #42), classed by the PC's own parser: the bare word opens the Queue tab, send and the modes point
    /// at it, a clear-all is the PC's, and anything the PC calls a usage error (a clear with more words too) gets the usable form.
    /// </summary>
    [Fact]
    public void TheQueuesForms_PointAtTheQueueTab_OrThePc()
    {
        Assert.Equal(WebUiText.OpenQueue, WebCommands.Check("/queue", On).Open);
        Assert.Equal(WebUiText.UseQueueTab, WebCommands.Check("/queue send", On).Reason);
        Assert.Equal(WebUiText.UseQueueTab, WebCommands.Check("/queue mode off", On).Reason);
        Assert.Equal(WebUiText.UseQueueTab, WebCommands.Check("/queue cancel drain", On).Reason);
        Assert.Equal(WebUiText.PcOnly("/queue clear"), WebCommands.Check("/queue clear", On).Reason);
        Assert.Equal(WebUiText.OpensPane("/queue", "/queue"), WebCommands.Check("/queue clear all", On).Reason);
        Assert.Equal(WebUiText.OpensPane("/queue", "/queue"), WebCommands.Check("/queue mode bogus", On).Reason);
        Assert.Equal(WebUiText.CommandsOff, WebCommands.Check("/queue", On with { Commands = false }).Reason);
        Assert.True(WebCommands.Offers(SlashCommand.Queue));
        Assert.DoesNotContain(SlashCommand.Queue, WebCommands.Never);
    }

    /// <summary>
    /// <c>/sessions</c> from the page (2026-11-16, #40): the bare word opens the Sessions tab, a restore and a title run, the rename box is the
    /// PC's pane, a purge or an export only at the PC, and none of it with commands off.
    /// </summary>
    [Fact]
    public void TheSessionsForms_OpenTheSessionsTab_Run_OrStayAtThePc()
    {
        Assert.Equal(WebUiText.OpenSessions, WebCommands.Check("/sessions", On).Open);
        Assert.Equal(WebUiText.OpensPane("/sessions", "/rename <name>"), WebCommands.Check("/sessions title", On).Reason);
        Assert.Equal(WebUiText.PcOnly("/sessions purge"), WebCommands.Check("/sessions purge 3", On).Reason);
        Assert.Equal(WebUiText.PcOnly("/sessions export"), WebCommands.Check("/sessions export", On).Reason);
        Assert.Equal(WebUiText.PcOnly("/usage sessions purge"), WebCommands.Check("/usage sessions purge 3", On).Reason);   // named as typed (2026-12-04)
        Assert.Equal(WebUiText.OpenSessions, WebCommands.Check("/usage sessions", On).Open);
        Assert.Equal(WebUiText.OpensPane("/sessions", "/sessions <id>|title <text>"), WebCommands.Check("/sessions foo", On).Reason);
        Assert.Equal(WebUiText.CommandsOff, WebCommands.Check("/sessions 12", On with { Commands = false }).Reason);
        Assert.Equal(WebUiText.CommandsOff, WebCommands.Check("/sessions", On with { Commands = false }).Reason);
        Assert.True(WebCommands.Offers(SlashCommand.Session));
    }

    [Fact]
    public void ALoopedCommand_IsRefusedWithItsOwnReason_AndNeverAsText()
    {
        var read = WebCommands.Check("/loop 3 1s /read notes.txt", On);

        Assert.Equal(WebUiText.LoopRefused(WebCommands.Check("/read notes.txt", On).Reason!), read.Reason);
        Assert.False(read.AsText);
        Assert.Equal(WebUiText.CommandsOff, WebCommands.Check("/loop 3 hi", On with { Commands = false }).Reason);
        Assert.True(WebCommands.Offers(App.SlashCommand.Loop));
    }

    [Fact]
    public void TheTrees_FollowTheirToolSwitches()
    {
        Assert.Equal(WebUiText.Needs("/tree", "File tools"), WebCommands.Check("/tree", On with { FileTools = false }).Reason);
        Assert.Equal(WebUiText.Needs("/vault", "Obsidian tools"), WebCommands.Check("/vault", On with { ObsidianTools = false }).Reason);
    }

    [Fact]
    public void AnUnknownWord_MayGoAsAMessage_AndDoubleSlashesNameTheCommandMeant()
    {
        var path = WebCommands.Check("/home/me/notes", On);
        var typo = WebCommands.Check("//tools web", On);

        Assert.Equal((WebCommandKind.Refused, true, (string?)null), (path.Kind, path.AsText, path.Use));
        Assert.Equal(WebUiText.UnknownCommand("/home/me/notes"), path.Reason);
        Assert.True(typo.AsText);
        Assert.Equal("/tools web", typo.Use);
    }

    // Custom commands from the page (2026-10-30, the custom commands plan): run when the settings name them, never sent as text unexpanded.

    private static readonly WebCommandSettings WithReview = On with { CustomNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "review", "frontend:test" } };

    /// <summary>
    /// <c>/code</c> from the page (2026-12-14, the user's asks): the bare word and a path open an editor at the PC, refused naming the forms that run;
    /// <c>/code audit</c> and <c>/code init</c> run. <c>/clear pictures</c> is the PC's, named whole (<c>/clear</c> itself runs); <c>/comfy</c>'s hint
    /// names <c>/comfy imagine</c>.
    /// </summary>
    [Fact]
    public void Code_PointsAtAuditAndInit_AndClearPictures_IsNamedWhole()
    {
        var code = WebCommands.Check("/code", On);
        Assert.Equal(WebCommandKind.Refused, code.Kind);   // a pane at the PC
        Assert.Contains(NeonSidekick.Audits.AuditText.Word, code.Reason);
        Assert.Contains(NeonSidekick.ProjectInit.ProjectInitText.Word, code.Reason);
        Assert.Equal(WebCommandKind.Refused, WebCommands.Check("/code src", On).Kind);
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/code audit", On));
        Assert.Equal(WebCommandKind.List, WebCommands.Check("/code audit open", On).Kind);
        Assert.True(WebCommands.Offers(SlashCommand.Code));

        var pictures = WebCommands.Check("/clear pictures", On);
        Assert.Equal(WebCommandKind.Refused, pictures.Kind);
        Assert.Contains(SlashCommands.ClearPicturesWord, pictures.Reason);
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/clear", On));

        Assert.Contains(SlashCommands.ComfyImagineWord, WebCommands.Check("/comfy", On).Reason);
    }

    /// <summary>/code init runs from the page (2026-11-23, review #41): its questions and its Write pane are asked there too.</summary>
    [Fact]
    public void ProjectInit_Runs()
    {
        // /vault init (2026-12-18) runs as it does, under Obsidian tools alone.
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/vault init", On with { ObsidianTools = true }));
        Assert.False(WebCommands.Check("/vault init", On with { ObsidianTools = false }).Allowed);
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/code init", On));
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/code init build and test", On));
    }

    [Fact]
    public void ACustomCommand_TheSettingsName_Runs()
    {
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/review a.cs", WithReview));
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/Frontend:Test", WithReview));
        Assert.Equal((SlashCommand.Custom, "a.cs"), WebCommands.Parse("/review a.cs", WithReview));
        Assert.True(WebCommands.Offers(SlashCommand.Custom));
        Assert.True(WebCommands.Check("/review a.cs", On).AsText);   // not named: an unknown word, which may go as a message
    }

    [Fact]
    public void ACustomCommand_WithCommandsOff_IsRefused_NeverAsText()
    {
        var verdict = WebCommands.Check("/review a.cs", WithReview with { Commands = false });

        Assert.Equal((WebCommandKind.Refused, WebUiText.CommandsOff, false), (verdict.Kind, verdict.Reason, verdict.AsText));
    }

    [Fact]
    public void ACustomCommandsDoubleSlash_NamesIt_AndCommandsIsThePcs()
    {
        Assert.Equal("/review a.cs", WebCommands.Check("//review a.cs", WithReview).Use);
        Assert.Equal(WebUiText.PcOnly("/commands"), WebCommands.Check("/commands new x", WithReview).Reason);
        Assert.Contains(SlashCommand.Commands, WebCommands.Never);
    }

    /// <summary>
    /// A command that takes no words, a line break and text is refused, never run (2026-10-31, review P7-4's knock-on): /clear with words
    /// reads as overloaded.
    /// </summary>
    [Fact]
    public void ACommandWithNoWords_ThenALineBreakAndText_IsRefused()
    {
        var verdict = WebCommands.Check("/new\nand some text", On);
        Assert.Equal(WebCommandKind.Refused, verdict.Kind);
        Assert.Equal(ChatScreen.NoArgumentError("/new"), verdict.Reason);

        // /clear's own usage (2026-12-14, once it took history and pictures), as at the PC.
        verdict = WebCommands.Check("/clear\nand some text", On);
        Assert.Equal(WebCommandKind.Refused, verdict.Kind);
        Assert.Equal(SlashCommands.ClearUsageError, verdict.Reason);
    }

    /// <summary>
    /// <c>/shell</c> from the page (2026-12-01, the user's pick): the reports and a usage error run, their blocks reaching the page as the
    /// transcript's lines; bare <c>/shell</c> and the landings open a pane at the PC, pointed at the forms that work here; purge and the setting
    /// forms are the PC's alone, so a phone never loosens the shell's guards.
    /// </summary>
    [Fact]
    public void Shell_TheReportsRun_TheLandingsArePanes_AndTheGuardsArePcOnly()
    {
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/shell doctor", On));
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/shell check git status", On));
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/shell env", On));
        Assert.Equal(WebCommandVerdict.Run, WebCommands.Check("/shell bogus", On));   // the usage line, said on the page

        Assert.Equal((WebCommandKind.Refused, WebUiText.OpensPane("/shell", Shell.ShellText.WebWorks)), (WebCommands.Check("/shell", On).Kind, WebCommands.Check("/shell", On).Reason));
        Assert.Equal(WebUiText.OpensPane("/shell policy", Shell.ShellText.WebWorks), WebCommands.Check("/shell policy", On).Reason);
        Assert.Equal(WebUiText.OpensPane("/shell police", Shell.ShellText.WebWorks), WebCommands.Check("/shell police", On).Reason);
        Assert.Equal(WebUiText.OpensPane("/shell isolation", Shell.ShellText.WebWorks), WebCommands.Check("/shell isolation", On).Reason);
        // 2026-12-03, item #2; under isolation since 2026-12-20, so the page names isolation, the word after /shell.
        Assert.Equal(WebUiText.OpensPane("/shell isolation", Shell.ShellText.WebWorks), WebCommands.Check("/shell isolation folders", On).Reason);
        Assert.Equal(WebUiText.OpensPane("/shell isolation", Shell.ShellText.WebWorks), WebCommands.Check("/shell isolation hosts", On).Reason);   // 2026-12-24
        Assert.Equal(WebUiText.ShellGuardsPcOnly("/shell isolation"), WebCommands.Check("/shell isolation network hosts", On).Reason);
        Assert.Equal(WebUiText.ShellGuardsPcOnly("/shell isolation"), WebCommands.Check(@"/shell isolation folders C:\X", On).Reason);

        Assert.Equal(WebUiText.ShellGuardsPcOnly("/shell policy"), WebCommands.Check("/shell policy yolo", On).Reason);
        Assert.Equal(WebUiText.ShellGuardsPcOnly("/shell policy"), WebCommands.Check("/shell policy off", On).Reason);
        Assert.Equal(WebUiText.ShellGuardsPcOnly("/shell police"), WebCommands.Check("/shell police off", On).Reason);
        Assert.Equal(WebUiText.ShellGuardsPcOnly("/shell police"), WebCommands.Check("/shell police databases off", On).Reason);   // the jurisdiction (2026-12-04)
        var tried = WebCommands.Check("/shell doctor --try", On);   // it runs /cmd first (2026-12-04)
        Assert.Equal((WebCommandKind.Refused, WebUiText.ShellTryPcOnly), (tried.Kind, tried.Reason));
        Assert.Equal(WebUiText.ShellGuardsPcOnly("/shell isolation"), WebCommands.Check("/shell isolation on", On).Reason);
        // isolation network (2026-12-09, Item #1): the set refused as the other guards, the bare form a pane at the PC.
        Assert.Equal(WebUiText.ShellGuardsPcOnly("/shell isolation"), WebCommands.Check("/shell isolation network both", On).Reason);
        Assert.Equal(WebUiText.OpensPane("/shell isolation", Shell.ShellText.WebWorks), WebCommands.Check("/shell isolation network", On).Reason);
        var purge = WebCommands.Check("/shell isolation purge", On);
        Assert.Equal((WebCommandKind.Refused, WebUiText.ShellGuardsPcOnly("/shell isolation")), (purge.Kind, purge.Reason));
        Assert.False(purge.AsText);
        Assert.Equal(WebUiText.CommandsOff, WebCommands.Check("/shell doctor", On with { Commands = false }).Reason);
    }
}
