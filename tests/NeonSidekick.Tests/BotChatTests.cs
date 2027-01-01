using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The block a <c>/botchat</c> opens with (2026-12-31): the heading, the topic, a line per bot, how to join in.</summary>
public class BotChatHeadingTests
{
    private static string Plain(string markup) => Spectre.Console.Markup.Remove(markup);

    [Fact]
    public void TheHeading_CastLeft_LimitsAtTheEdge_ThenDropped_ThenTheCastCut()
    {
        Assert.Equal("  B O T C H A T", BotChat.HeadingTitle);
        Assert.Equal("", BotChat.HeadingRight(0, 0));
        Assert.Equal("1 reply", BotChat.HeadingRight(1, 0));
        Assert.Equal("10 replies · 5 minutes", BotChat.HeadingRight(10, 5));
        Assert.Equal("resumed · 3 replies so far · 1 minute", BotChat.HeadingRight(0, 1, 3));
        Assert.Equal("resumed · 0 replies so far", BotChat.HeadingRight(0, 0, 0));

        var at = BotChat.HeadingAt(["neon", "ada", "max"], "10 replies · 5 minutes");
        string wide = Plain(at(100));
        Assert.StartsWith(BotChat.HeadingTitle + "   neon, ada and max ", wide);
        Assert.EndsWith(" 10 replies · 5 minutes", wide);
        Assert.Equal(100, TextCells.Width(wide));
        Assert.Equal(BotChat.HeadingTitle + "   neon, ada and max", Plain(at(45)));
        string narrow = Plain(at(28));
        Assert.Contains("…", narrow);
        Assert.True(TextCells.Width(narrow) <= 28);
        Assert.Equal("👥 Botchat · neon and ada", BotChat.HeadingPlain(["neon", "ada"], ""));
        Assert.Equal("👥 Botchat · neon and ada · 10 replies", BotChat.HeadingPlain(["neon", "ada"], "10 replies"));
    }

    [Fact]
    public void TheTopic_IsQuoted_WrappedAtWords_AtMostThreeRows()
    {
        Assert.Empty(BotChat.TopicLines("  ", 80));
        Assert.Equal(["\"the best pizza\""], BotChat.TopicLines("the best pizza", 80));
        Assert.Equal(["\"one two three\""], BotChat.TopicLines("one\r\ntwo\t \n three", 80));   // line breaks as spaces
        Assert.Equal(["\"aaaa bbbb", "cccc dddd", "eeee\""], BotChat.TopicLines("aaaa bbbb cccc dddd eeee", 14));   // three rows exactly: whole
        var cut = BotChat.TopicLines("aaaa bbbb cccc dddd eeee ffff gggg", 15);
        Assert.Equal(["\"aaaa bbbb", "cccc dddd"], cut.Take(2));
        Assert.Equal("eeee ffff…\"", cut[2]);
        foreach (int width in (int[])[10, 14, 20, 33])
        {
            foreach (string topic in (string[])[new string('x', 400), string.Join(' ', Enumerable.Repeat("寿司 の話", 60))])
            {
                var rows = BotChat.TopicLines(topic, width);
                Assert.Equal(BotChat.TopicRows, rows.Count);
                Assert.EndsWith("…\"", rows[^1]);
                Assert.All(rows, row => Assert.True(TextCells.Width(row) <= width - 4, row));
            }
        }

        Assert.Equal("  \"[red] pizza\"", Plain(BotChat.TopicAt("[red] pizza")(80)));   // escaped
        Assert.Equal(2, BotChat.TopicAt("aaaa bbbb cccc dddd")(14).Split('\n').Length);
    }

    [Fact]
    public void TheBotLines_KeepTheModelsInAColumn_WhateverTheNamesAndAvatars()
    {
        BotChat.BotLine Bot(string name, string avatar, string other = "") => new(name, Spectre.Console.Color.Red, avatar, "qwen3", "high", new Uri("http://h:1/v1"), other);
        string[] Lines(params BotChat.BotLine[] bots) => [.. bots.Select((_, i) => Plain(BotChat.BotLineAt(bots, i)(80)))];

        Assert.Equal(["  ◆ neon   qwen3 · high", "  ◆ ada    qwen3 · high"], Lines(Bot("neon", ""), Bot("ada", "")));
        Assert.Equal(["  🤖 neon   qwen3 · high", "   ◆ ada    qwen3 · high"], Lines(Bot("neon", "🤖", "🤖"), Bot("ada", "", "🤖")));
        Assert.Equal(["  🤖 neon   qwen3 · high", "  🦊 ada    qwen3 · high"], Lines(Bot("neon", "🤖", "🤖"), Bot("ada", "🦊", "🤖")));
        var wide = Lines(Bot("寿司", ""), Bot("ada", ""));
        Assert.Single(wide.Select(line => TextCells.Width(line[..line.IndexOf("qwen3", StringComparison.Ordinal)])).Distinct());

        var bot = Bot("neon", "🤖");
        Assert.Equal("🤖 neon · qwen3 · high", BotChat.BotLinePlain(bot));
        Assert.Equal("Botchat: neon on http://h:1/v1 model=qwen3 reasoning=high", BotChat.BotLogLine(bot));
        Assert.Equal("  ◆ neon   qwen3", Plain(BotChat.BotLineAt([Bot("neon", "") with { Reasoning = "" }], 0)(80)));
        Assert.True(TextCells.Width(Plain(BotChat.BotLineAt([Bot("neon", "")], 0)(18))) <= 18);
        Assert.Equal("  " + BotChat.HowToLine, Plain(BotChat.HowToAt()(119)));
        Assert.All(Plain(BotChat.HowToAt()(40)).Split('\n'), row => Assert.True(TextCells.Width(row) <= 40));
    }
}

/// <summary><c>/botchat</c>'s limits (2026-12-05, feature idea #38's first part): the leading switches and their words.</summary>
public class BotChatLimitsTests
{
    [Fact]
    public void ParseLimits_TakesTheLeadingSwitches_AndLeavesTheRest()
    {
        Assert.Equal((20, (int?)null, "ada", (string?)null), BotChat.ParseLimits("--turns 20 ada"));
        Assert.Equal((3, 5, "-- x", (string?)null), BotChat.ParseLimits(" --MINUTES 5  --turns 3 -- x"));
        Assert.Equal((0, (int?)null, "", (string?)null), BotChat.ParseLimits("--turns 0"));
        Assert.Equal(((int?)null, (int?)null, "ada --turns 5", (string?)null), BotChat.ParseLimits("ada --turns 5"));   // they lead only
        Assert.Equal(((int?)null, (int?)null, "", (string?)null), BotChat.ParseLimits(""));
        Assert.Equal(BotChat.LimitUsageError("--turns"), BotChat.ParseLimits("--turns").Error);
        Assert.Equal(BotChat.LimitUsageError("--turns"), BotChat.ParseLimits("--turns x ada").Error);
        Assert.Equal(BotChat.LimitUsageError("--turns"), BotChat.ParseLimits("--turns -1").Error);
        Assert.Equal(BotChat.LimitUsageError("--turns"), BotChat.ParseLimits("--turns 1001").Error);
        Assert.Equal(BotChat.LimitUsageError("--minutes"), BotChat.ParseLimits("--minutes 1441").Error);
        Assert.Null(BotChat.ParseLimits("--minutes 1440").Error);
        var (resume, line) = BotChat.ParseResume("--resume --turns 10 hi");
        Assert.True(resume);
        Assert.Equal((10, (int?)null, "hi", (string?)null), BotChat.ParseLimits(line));
    }

    [Fact]
    public void TheLimitsWords_ArePinned()
    {
        Assert.Equal("--turns", BotChat.TurnsSwitch);
        Assert.Equal("--minutes", BotChat.MinutesSwitch);
        Assert.Equal("end after this many replies", BotChat.TurnsNote);
        Assert.Equal("end after this many minutes", BotChat.MinutesNote);
        Assert.Equal("--turns needs a whole number, 0 for none", BotChat.LimitUsageError("--turns"));
        Assert.Equal("Put --resume first: /botchat --resume --turns 5", BotChat.ResumeFirstError);
        Assert.Equal("(botchat: reached its limit of 1 reply)", BotChat.LimitNotice(1, null, false));
        Assert.Equal("(botchat: reached its limit of 20 replies)", BotChat.LimitNotice(20, null, false));
        Assert.Equal("(botchat: reached its limit of 1 minute)", BotChat.LimitNotice(null, 1, false));
        Assert.Equal("(botchat: reached its limit of 30 minutes)", BotChat.LimitNotice(null, 30, false));
        Assert.Equal("(botchat: reached its limit of 20 replies; /botchat --resume answers your line)", BotChat.LimitNotice(20, null, true));
        Assert.Equal("must be 0 (none) or 1 to 1000", SettingsMenu.BotChatMaxTurnsRangeError);
        Assert.Equal("none", SettingsMenu.BotChatNoLimitLabel);
        Assert.Equal(0, new Settings.AppSettingsData().BotChatMaxTurns);
    }
}

/// <summary><c>/botchat</c>'s pure half (2026-09-24): the cast and topic, the next speaker, each speaker's view and prompt.</summary>
public class BotChatTests
{
    private static readonly string[] Home = ["default", "ada", "max"];

    [Theory]
    [InlineData("", "default,ada,max", "")]                          // no names: everyone, the starter first
    [InlineData("ada", "default,ada", "")]
    [InlineData("ADA max", "default,ada,max", "")]                   // names ignore case and take the listed spelling
    [InlineData("ada the best pizza", "default,ada", "the best pizza")]
    [InlineData("pizza with ada", "default,ada,max", "pizza with ada")]   // a word that is no profile ends the names
    [InlineData("ada ada", "default,ada", "")]
    [InlineData("default ada", "default,ada", "")]
    [InlineData("ada -- max speed", "default,ada", "max speed")]     // after --, a profile's name is the topic's (later on 2026-09-24)
    [InlineData("-- max speed", "default,ada,max", "max speed")]     // -- with no names: everyone
    [InlineData("ada --", "default,ada", "")]                        // -- with nothing after it: no topic
    [InlineData("ada max--x", "default,ada", "max--x")]             // only a whole word is the separator
    public void ParseArgs_SplitsTheCastFromTheTopic(string args, string cast, string topic)
    {
        var (names, parsedTopic) = BotChat.ParseArgs(args, Home, "default");

        Assert.Equal(cast.Split(','), names);
        Assert.Equal(topic, parsedTopic);
    }

    [Theory]
    [InlineData("--resume", true, "")]
    [InlineData("  --RESUME   Talk about cats  ", true, "Talk about cats")]
    [InlineData("--resume\tcats", true, "cats")]
    [InlineData("ada --resume", false, "")]          // only as the first word
    [InlineData("--resumed", false, "")]             // a whole word
    [InlineData("-- resume", false, "")]             // the topic separator, then a topic
    [InlineData("", false, "")]
    public void ParseResume_IsTheFirstWord_TheRestTheUsersLine(string args, bool resume, string line)
    {
        Assert.Equal((resume, line), BotChat.ParseResume(args));
    }

    [Theory]
    [InlineData("--kill", true, "")]
    [InlineData("  --KILL  ", true, "")]
    [InlineData("--kill now", true, "now")]           // the usage error's
    [InlineData("ada --kill", false, "")]             // only as the first word
    [InlineData("--killer", false, "")]               // a whole word
    [InlineData("", false, "")]
    public void ParseKill_IsTheFirstWord(string args, bool kill, string after)
    {
        // Later on 2026-09-29 (the user's ask): /botchat --kill stops a multi-server botchat's extra embedded servers.
        Assert.Equal((kill, after), BotChat.ParseKill(args));
    }

    [Fact]
    public void TheEmbeddedBotsWording_IsPinned()
    {
        Assert.Equal("--kill", BotChat.KillSwitch);
        Assert.Equal("stop the extra embedded servers of multi-server botchats", BotChat.KillNote);
        Assert.Equal("Usage: /botchat --kill, alone: it stops the extra embedded servers a multi-server botchat left running.", BotChat.KillUsageError);
        Assert.Equal("(botchat: bob wanted Gemma 4 E4B QAT, but one embedded server runs Gemma 4 E2B, so bob uses it; Botchat embedded mode multi-server gives it its own)",
            BotChat.SharedEmbeddedWarning("bob", "Gemma 4 E4B QAT", "Gemma 4 E2B"));
        Assert.Equal("(botchat: stopped 1 extra embedded server: Gemma 4 E2B)", BotChat.ExtrasStoppedNotice(["Gemma 4 E2B"]));
        Assert.Equal("(botchat: stopped 2 extra embedded servers: Gemma 4 E2B and Gemma 4 E4B QAT)", BotChat.ExtrasStoppedNotice(["Gemma 4 E2B", "Gemma 4 E4B QAT"]));
        Assert.Equal("(botchat: no extra embedded server is running)", BotChat.NoExtrasNotice);
        Assert.Equal("parent-server", BotChatMultiEmbedded.Default);
        Assert.Equal(["parent-server", "multi-server"], BotChatMultiEmbedded.Names);
        Assert.Equal(BotEmbeddedMode.MultiServer, BotChatMultiEmbedded.Resolve(new Settings.AppSettingsData { BotChatMultiEmbedded = " Multi-Server " }));
        Assert.Equal(BotEmbeddedMode.ParentServer, BotChatMultiEmbedded.Resolve(new Settings.AppSettingsData { BotChatMultiEmbedded = "both" }));   // warns, the default
        Assert.Equal("one embedded server: a bot naming another embedded model uses the one running, with a warning", BotChatMultiEmbedded.Describe("parent-server"));
        Assert.Equal("an extra llama-server for each other embedded model the bots name; the running one is kept (more VRAM)", BotChatMultiEmbedded.Describe("multi-server"));
        var data = new Settings.AppSettingsData();
        Assert.Equal(("parent-server", true), (data.BotChatMultiEmbedded, data.BotChatMultiEmbeddedKill));
        var copy = Settings.AppSettings.Copy(new Settings.AppSettingsData { BotChatMultiEmbedded = "multi-server", BotChatMultiEmbeddedKill = false });
        Assert.Equal(("multi-server", false), (copy.BotChatMultiEmbedded, copy.BotChatMultiEmbeddedKill));
    }

    [Fact]
    public void ParseArgs_NamingOnlyTheStarter_LeavesACastOfOne()
    {
        Assert.Equal(new[] { "ada" }, BotChat.ParseArgs("ada", Home, "ada").Names);
    }

    [Fact]
    public void NextSpeaker_NeverRepeats_AndReachesEveryoneElse()
    {
        var random = new Random(42);
        int last = 0;
        var seen = new HashSet<int>();
        for (int i = 0; i < 1000; i++)
        {
            int next = BotChat.NextSpeaker(4, last, random);
            Assert.NotEqual(last, next);
            Assert.InRange(next, 0, 3);
            seen.Add(next);
            last = next;
        }

        Assert.Equal(4, seen.Count);
    }

    private static readonly string[] Cast = ["default", "ada", "max"];

    [Theory]
    [InlineData("What do you think, Ada?", "1")]
    [InlineData("ada and MAX, over to you", "1,2")]
    [InlineData("Adam agrees", "")]
    [InlineData("ada_x and max-y", "")]
    [InlineData("@ada's point stands", "1")]
    [InlineData("I set it by default.", "0")]   // a profile named with a common word is named by chance (the known limit)
    [InlineData("no names here", "")]
    public void Mentioned_FindsWholeNames_IgnoringCase(string text, string expected)
    {
        var want = expected.Length == 0 ? [] : expected.Split(',').Select(int.Parse).ToArray();
        Assert.Equal(want, BotChat.Mentioned(text, Cast));
    }

    [Fact]
    public void NextSpeaker_WithMentions_PicksOnlyAMentionedBot()
    {
        var random = new Random(7);
        var seen = new HashSet<int>();
        for (int i = 0; i < 1000; i++)
        {
            int next = BotChat.NextSpeaker(4, 0, random, [2, 3]);
            Assert.Contains(next, new[] { 2, 3 });
            seen.Add(next);
        }

        Assert.Equal(new[] { 2, 3 }, seen.Order());
    }

    [Fact]
    public void NextSpeaker_AMentionOfTheLastSpeakerAlone_OrNone_FallsBackToRandom()
    {
        var random = new Random(3);
        var seen = new HashSet<int>();
        for (int i = 0; i < 300; i++)
        {
            seen.Add(BotChat.NextSpeaker(3, 0, random, [0]));
            seen.Add(BotChat.NextSpeaker(3, 0, random, []));
        }

        Assert.Equal(new[] { 1, 2 }, seen.Order());
    }

    [Fact]
    public void Addressed_TheUsersLinesFirst_ThenTheLastReply()
    {
        BotChatLine reply = new("default", "Max, you tell them.");
        Assert.Equal(new[] { 2 }, BotChat.Addressed([reply], Cast));
        Assert.Equal(new[] { 1 }, BotChat.Addressed([reply, new("User", "No, ada first.", IsUser: true)], Cast));
        Assert.Equal(new[] { 2 }, BotChat.Addressed([reply, new("User", "I agree.", IsUser: true)], Cast));   // the user named nobody: the reply's word stands
        Assert.Empty(BotChat.Addressed([new("default", "Nice weather.")], Cast));
        Assert.Empty(BotChat.Addressed([], Cast));
    }

    [Fact]
    public void NextSpeaker_WithTwo_Alternates()
    {
        var random = new Random(1);
        Assert.Equal(1, BotChat.NextSpeaker(2, 0, random));
        Assert.Equal(0, BotChat.NextSpeaker(2, 1, random));
    }

    [Fact]
    public void BuildView_OwnLinesAreTheAssistants_OthersSignedAndMerged()
    {
        BotChatLine[] lines =
        [
            new("default", "Hi."),
            new("ada", "Hello."),
            new("User", "Talk about cats.", IsUser: true),
        ];

        var (prior, text) = BotChat.BuildView("default", lines, ["ada"], "");

        Assert.Equal(new[] { ChatRole.User, ChatRole.Assistant }, prior.Select(m => m.Role));
        Assert.Equal(BotChat.OpeningText(["ada"], ""), prior[0].Text);
        Assert.Equal("Hi.", prior[1].Text);
        Assert.Equal("ada: Hello.\n\nUser: Talk about cats.", text);
    }

    [Fact]
    public void BuildView_FirstTurn_IsTheOpening_AndAnotherSpeakerSeesItAll()
    {
        var (prior, text) = BotChat.BuildView("default", [], ["ada"], "pizza");
        Assert.Empty(prior);
        Assert.Equal(BotChat.OpeningText(["ada"], "pizza"), text);

        var (adaPrior, adaText) = BotChat.BuildView("ada", [new("default", "Hi.")], ["default"], "pizza");
        Assert.Empty(adaPrior);
        Assert.Equal("default: Hi.", adaText);
    }

    [Fact]
    public void BuildView_KeepsTheLatestLinesOnly()
    {
        var lines = Enumerable.Range(1, 10).Select(i => new BotChatLine(i % 2 == 0 ? "ada" : "default", "line " + i)).ToList();

        var (prior, text) = BotChat.BuildView("default", lines, ["ada"], "", maxLines: 3);

        // Lines 8, 9, 10 kept: ada's 8, default's own 9, ada's 10 — opening inserted ahead of none (it starts on a user line).
        Assert.Equal(new[] { "ada: line 8", "line 9" }, prior.Select(m => m.Text));
        Assert.Equal("ada: line 10", text);
    }

    [Fact]
    public void StoredHistory_EndsOnEverythingSaid()
    {
        BotChatLine[] lines = [new("default", "Hi."), new("ada", "Hello.")];

        var stored = BotChat.StoredHistory("default", lines, ["default", "ada"], "");

        Assert.Equal(new[] { ChatRole.User, ChatRole.Assistant, ChatRole.User }, stored.Select(m => m.Role));
        Assert.Equal("ada: Hello.", stored[^1].Text);
    }

    [Fact]
    public void SystemPrompt_IsThePersona_ThenTheRules_WithNoToolRules()
    {
        string prompt = BotChat.SystemPrompt("You are Ada, a pirate.", "ada", ["default"], "ships", speechOutput: false, voiceDirective: null, markdown: false);

        Assert.StartsWith("You are Ada, a pirate.", prompt, StringComparison.Ordinal);
        Assert.EndsWith(BotChat.Rules("ada", ["default"], "ships"), prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(Assistant.DefaultPersona, prompt, StringComparison.Ordinal);
        string fallback = BotChat.SystemPrompt(null, "neon", ["ada"], "", false, null, false);
        Assert.StartsWith(Assistant.DefaultPersona[Assistant.DefaultIdentity.Length..].TrimStart('\n'), fallback, StringComparison.Ordinal);
        Assert.DoesNotContain("You are Neon", fallback, StringComparison.Ordinal);
    }

    [Fact]
    public void BotPersona_CutsTheDefaultIdentityLine_Only()
    {
        string seeded = Assistant.DefaultIdentity + "\n\nTalk like a sailor.\nKeep it short.";

        Assert.Equal("Talk like a sailor.\nKeep it short.", BotChat.BotPersona(seeded));
        Assert.Equal("You are Ada, a pirate.", BotChat.BotPersona("You are Ada, a pirate."));
        // Under the bot's own profile's name too (2026-12-18), and no other (2026-12-19): a name the user chose, or any line of their own, stays.
        Assert.Equal(BotChat.BotPersona(null), BotChat.BotPersona(Assistant.DefaultPersonaFor("zack"), "zack"));
        Assert.Equal("Talk.", BotChat.BotPersona("You are Mary-ann" + Assistant.IdentityTail + "\r\n\r\nTalk.", "mary-ann"));
        string chosen = "You are Jarvis" + Assistant.IdentityTail + "\n\nTalk.";
        Assert.Equal(chosen, BotChat.BotPersona(chosen, "zack"));
        Assert.StartsWith(chosen, BotChat.SystemPrompt(chosen, "zack", ["ada"], "", speechOutput: false, voiceDirective: null, markdown: false), StringComparison.Ordinal);
        string own = "You are Bob, the grumpy" + Assistant.IdentityTail;
        Assert.Equal(own, BotChat.BotPersona(own));
        Assert.Equal(BotChat.BotPersona(null), BotChat.BotPersona(Assistant.DefaultIdentity));
        Assert.Equal(BotChat.BotPersona(null), BotChat.BotPersona("  "));
        Assert.DoesNotContain(Assistant.DefaultIdentity, BotChat.BotPersona(null), StringComparison.Ordinal);
        string longer = Assistant.DefaultIdentity + " Also a poet.";
        Assert.Equal(longer, BotChat.BotPersona(longer));
    }

    [Fact]
    public void SystemPrompt_WithSkills_PutsTheLoadOnlyBlock_BetweenThePersonaAndTheRules()
    {
        var haiku = new Skills.Skill("haiku", "Writes haiku.", Skills.SkillScope.Global, @"D:\home\skills\haiku");
        string plain = BotChat.SystemPrompt("You are Ada.", "ada", ["default"], "ships", false, null, false);
        string prompt = BotChat.SystemPrompt("You are Ada.", "ada", ["default"], "ships", false, null, false, skills: [haiku]);

        Assert.Equal(plain, BotChat.SystemPrompt("You are Ada.", "ada", ["default"], "ships", false, null, false, skills: []));
        Assert.DoesNotContain(Skills.SkillsPrompt.LoadOnlyDirective, plain, StringComparison.Ordinal);
        Assert.EndsWith("\n\n" + Skills.SkillsPrompt.LoadOnlySection([haiku]) + "\n\n" + BotChat.Rules("ada", ["default"], "ships"), prompt, StringComparison.Ordinal);
        Assert.StartsWith("You are Ada.", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(Llm.Tools.SkillEditorTool.ToolName, prompt, StringComparison.Ordinal);
    }

    private static IReadOnlyList<Files.ImageAttachment> Pics(int n) =>
        Enumerable.Range(0, n).Select(i => new Files.ImageAttachment("p" + i + ".png", [(byte)i], "image/png", 1, 1)).ToList();

    [Fact]
    public void PicturesFor_TheNewerOnes_LessTheSpeakersOwnDrawn_TheNewestFourPictures()
    {
        BotPicture[] log =
        [
            new(1, "ada", Drawn: false, Pics(1)),     // seen already
            new(2, "neon", Drawn: true, Pics(1)),     // neon drew it: neon saw it then
            new(3, "neon", Drawn: false, Pics(1)),    // the app's picture of neon's reply: neon never saw it
            new(4, "max", Drawn: true, Pics(2)),
            new(5, "ada", Drawn: false, Pics(2)),
        ];

        var shown = BotChat.PicturesFor("NEON", log, seen: 1);
        Assert.Equal([4, 5], shown.Select(p => p.Seq));   // four pictures: 3 no longer fits
        Assert.Equal([3, 4, 5], BotChat.PicturesFor("neon", log, seen: 1, max: 5).Select(p => p.Seq));
        var cut = BotChat.PicturesFor("neon", log, seen: 1, max: 3);
        Assert.Equal([4, 5], cut.Select(p => p.Seq));
        Assert.Equal([log[3].Images[1]], cut[0].Images);   // the entry over the cap keeps its newest
        Assert.Equal([2, 3, 4, 5], BotChat.PicturesFor("ada", log, seen: 1, max: 10).Select(p => p.Seq));
        Assert.Empty(BotChat.PicturesFor("ada", log, seen: 5));
    }

    [Fact]
    public void PicturesCaption_IsPinned()
    {
        BotPicture[] shown = [new(3, "neon", false, Pics(1)), new(4, "max", true, Pics(2)), new(5, "ada", false, Pics(1)), new(6, "neon", true, Pics(1))];

        Assert.Equal("(Attached, oldest first: the pictures shown in the chat since you last spoke — the picture of your reply, max's 2 pictures, the picture of ada's reply, neon's picture.)",
            BotChat.PicturesCaption("neon", shown));
    }

    /// <summary>Prompt text is pinned (the test pin policy): the words the models are told.</summary>
    [Fact]
    public void Rules_ArePinned()
    {
        Assert.Equal(
            "You are ada, in a group chat with default and max and the user, who may join in at any time. "
            + "The others' lines reach you as \"Name: text\". Speak only as yourself, in your own voice and personality; never write lines for anyone else and never start your reply with your name. "
            + "Keep each reply short: a few sentences. Keep the conversation going: react to what was just said, disagree when you see it differently, ask questions, and bring up something new when a thread runs dry. Never say goodbye or try to end the chat. "
            + "The topic: ships",
            BotChat.Rules("ada", ["default", "max"], "ships"));
        Assert.Equal("(The group chat with ada begins. Open it on any subject you like.)", BotChat.OpeningText(["ada"], ""));
    }

    [Theory]
    [InlineData("am_eric", BotGender.Male)]
    [InlineData("bm_george", BotGender.Male)]
    [InlineData(" AM_Adam ", BotGender.Male)]
    [InlineData("jm_kumo", BotGender.Male)]
    [InlineData("af_heart", BotGender.Female)]
    [InlineData("bf_emma", BotGender.Female)]
    [InlineData("jf_alpha", BotGender.Female)]
    [InlineData("", BotGender.Female)]          // unknown is female: the user's call (2026-09-25)
    [InlineData(null, BotGender.Female)]
    [InlineData("alloy", BotGender.Female)]
    [InlineData("mm", BotGender.Female)]
    [InlineData("_m_x", BotGender.Female)]
    public void GenderOf_ReadsTheKokoroPrefix_FemaleByDefault(string? voice, BotGender expected)
    {
        Assert.Equal(expected, BotChat.GenderOf(voice));
    }

    /// <summary>Prompt text is pinned: the pronouns sentence, and where it sits in the rules.</summary>
    [Fact]
    public void PronounsLine_IsPinned_AndFollowsTheFirstSentence()
    {
        string line = BotChat.PronounsLine([("ada", BotGender.Female), ("max", BotGender.Male)]);
        Assert.Equal("Use these pronouns for the others: ada is a woman (she/her); max is a man (he/him).", line);

        string rules = BotChat.Rules("neon", ["ada", "max"], "", line);
        Assert.StartsWith("You are neon, in a group chat with ada and max and the user, who may join in at any time. " + line + " The others' lines", rules, StringComparison.Ordinal);
        Assert.Equal(BotChat.Rules("neon", ["ada", "max"], ""), rules.Replace(line + " ", "", StringComparison.Ordinal));
    }

    [Fact]
    public void JoinNames_ReadsAsAList()
    {
        Assert.Equal("", BotChat.JoinNames([]));
        Assert.Equal("ada", BotChat.JoinNames(["ada"]));
        Assert.Equal("ada and max", BotChat.JoinNames(["ada", "max"]));
        Assert.Equal("ada, max and neon", BotChat.JoinNames(["ada", "max", "neon"]));
    }

    /// <summary>With neither tools nor memories (2026-10-04) the prompt is the tool-free one, byte for byte as before.</summary>
    [Fact]
    public void SystemPrompt_WithoutToolsOrMemories_IsAsBefore()
    {
        string expected = Assistant.SystemPrompt(false, null, "You are Ada.", tools: false, files: false, timers: false) + "\n\n" + BotChat.Rules("ada", ["max"], "pizza");

        Assert.Equal(expected, BotChat.SystemPrompt("You are Ada.", "ada", ["max"], "pizza", false, null, false));
    }

    /// <summary>
    /// With tools (2026-10-04) the default rules carry the offered tools' sentences, as the main chat's would; with memories the
    /// listed section follows them, then the skills, then the rules with the memory rule last.
    /// </summary>
    [Fact]
    public void SystemPrompt_WithToolsAndMemories_TheRulesTheListAndTheMemoryRule_InOrder()
    {
        var skill = new Skills.Skill("haiku", "Writes haiku.", Skills.SkillScope.Profile, "haiku");
        string prompt = BotChat.SystemPrompt("You are Ada.", "ada", ["max"], "", false, null, false, skills: [skill], tools: new TurnRules(Web: true, Timers: true), memories: ["The user likes pizza."]);

        string rules = Assistant.DefaultRules(false, tools: true, files: false, web: true);
        string memory = Memory.MemoryPrompt.ListedSection(["The user likes pizza."], save: true);
        Assert.StartsWith("You are Ada.\n\n" + rules + "\n\n" + memory + "\n\n" + Skills.SkillsPrompt.LoadOnlySection([skill]), prompt);
        Assert.EndsWith(" " + BotChat.MemoryRule, prompt);
        Assert.DoesNotContain(BotChat.MemoryRule, BotChat.SystemPrompt("You are Ada.", "ada", ["max"], "", false, null, false));
    }

    [Theory]
    [InlineData(null, false, false, false, 1)]
    [InlineData(null, true, false, false, 3)]
    [InlineData(null, false, true, false, 3)]
    [InlineData(null, true, true, false, 5)]
    [InlineData(null, false, false, true, 2)]
    [InlineData(10000, false, false, false, 10000)]
    [InlineData(2, true, true, true, 6)]   // never fewer than the botchat's own
    public void ToolIterations_TheBotchatsFew_OrTheMainChatsCap(int? mainCap, bool image, bool skill, bool memory, int expected)
    {
        Assert.Equal(expected, BotChat.ToolIterations(mainCap, image, skill, memory));
    }

    private sealed class NamedTool(string name) : AIFunction
    {
        public override string Name => name;

        protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) => new("ok");
    }

    /// <summary>
    /// The checklist's groups (2026-10-22, the user's ask): a group whose every tool a bot may have is kept as it came, one with any
    /// other tool (or none) is left out whole.
    /// </summary>
    [Fact]
    public void LimitedGroups_KeepTheGroupsABotMayHave_Whole()
    {
        ToolGroup Group(string label, params string[] tools) => new($"{label} ({tools.Length})", "", tools.Select(t => (AIFunction)new NamedTool(t)).ToList(), true) { Label = label };
        var clock = Group("Clock", "get_current_time");
        var web = Group("Web", "web_search", "web_fetch");
        ToolGroup[] groups = [clock, Group("Files", "read_file"), Group("Mixed", "get_current_time", "read_file"), Group("Empty"), web];

        var kept = BotChat.LimitedGroups(groups, new HashSet<string>(["get_current_time", "web_search", "web_fetch"], StringComparer.Ordinal));

        Assert.Equal(2, kept.Count);
        Assert.Same(clock, kept[0]);
        Assert.Same(web, kept[1]);
    }

    [Fact]
    public void TurnTools_TheGeneralTools_Memory_ThePicture_ThenTheSkill()
    {
        var tools = BotChat.TurnTools([new NamedTool("get_current_time")], [new NamedTool("save_memory"), new NamedTool("recall_memory")], new NamedTool("generate_image"), new NamedTool("load_skill"));

        Assert.Equal(["get_current_time", "save_memory", "recall_memory", "generate_image", "load_skill"], tools.Select(t => t.Name));
        Assert.Empty(BotChat.TurnTools([], [], null, null));
        Assert.Equal(["generate_image", "load_skill", "recall_memory", "save_memory"], BotChat.CaughtWrittenCalls.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void UnseenToolPictures_VisionOff_AreThePictureTools_VisionOn_None()
    {
        Assert.Equal(["camera_capture", "favorite_pictures", "generate_image", "image_edit", "render_chart", "render_collage", "render_picture", "screen_capture", "view_image"], BotChat.UnseenToolPictures(vision: false).Order(StringComparer.Ordinal));
        Assert.Empty(BotChat.UnseenToolPictures(vision: true));
    }

    [Fact]
    public void TurnTools_ANameTheMainChatShares_IsBotchatsOwn_AndEachNameOnce()
    {
        var botImage = new NamedTool("generate_image");
        var botSkill = new NamedTool("load_skill");
        var botMemory = new NamedTool("save_memory");
        var tools = BotChat.TurnTools(
            [new NamedTool("generate_image"), new NamedTool("get_current_time"), new NamedTool("save_memory"), new NamedTool("load_skill"), new NamedTool("get_current_time")],
            [botMemory],
            botImage,
            botSkill);

        Assert.Equal(["get_current_time", "save_memory", "generate_image", "load_skill"], tools.Select(t => t.Name));
        Assert.Same(botMemory, tools[1]);
        Assert.Same(botImage, tools[2]);
        Assert.Same(botSkill, tools[3]);
    }

    [Fact]
    public void PromptSpinner_LeadsWithTheTwoCellSparkles()
    {
        // Windows Terminal draws ✨ (U+2728, East Asian Wide) two cells wide; the busy row's arithmetic must agree.
        Assert.StartsWith("✨ ", BotChat.PromptSpinner("Nova"), StringComparison.Ordinal);
        Assert.Equal(2, TextCells.Width("✨"));
        Assert.Equal(7, TextCells.Width(BotChat.PromptSpinner("Nova")));
    }

    /// <summary>The session's model (2026-10-10): every model once, in cast order, blanks dropped.</summary>
    [Fact]
    public void SessionModel_NamesEveryModelOnce_InCastOrder()
    {
        Assert.Equal("gemma, qwen3", BotChat.SessionModel(["gemma", null, " qwen3 ", "Gemma", ""]));
        Assert.Equal("", BotChat.SessionModel([null]));
    }

    /// <summary>A bot away (2026-10-10, its server failed it) is never picked, named or not; with none away the draws are as before.</summary>
    [Fact]
    public void NextSpeaker_NeverPicksABotAway()
    {
        var random = new Random(7);
        for (int i = 0; i < 50; i++)
        {
            Assert.Equal(2, BotChat.NextSpeaker(3, 0, random, [1], new HashSet<int> { 1 }));
            Assert.NotEqual(1, BotChat.NextSpeaker(3, null, random, null, new HashSet<int> { 1 }));
        }

        var before = new Random(11);
        var after = new Random(11);
        for (int i = 0; i < 50; i++)
        {
            int? last = i % 4;
            Assert.Equal(BotChat.NextSpeaker(4, last, before), BotChat.NextSpeaker(4, last, after, null, new HashSet<int>()));
        }

        Assert.Throws<ArgumentException>(() => BotChat.NextSpeaker(2, 0, random, null, new HashSet<int> { 1 }));
    }

    [Fact]
    public void ClaudeCodeTextOnlyNotice_NamesTheBots()
    {
        Assert.Equal("(botchat: ada answers through Claude Code one request at a time: text only, no tools)", BotChat.ClaudeCodeTextOnlyNotice(["ada"]));
        Assert.Equal("(botchat: neon and ada answer through Claude Code one request at a time: text only, no tools)", BotChat.ClaudeCodeTextOnlyNotice(["neon", "ada"]));
    }
}
