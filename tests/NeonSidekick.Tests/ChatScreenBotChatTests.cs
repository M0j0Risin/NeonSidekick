using System.Net;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Skills;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/botchat</c> on the screen (2026-09-24): the profiles take turns, each request carrying the speaker's own
/// persona and no other bot's, every request on the starting profile's one client whatever the other profiles'
/// LLM settings say, ESC ending the chat, the chat stored as a session of its own, and the refusals.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>Each of <paramref name="parts"/> in <paramref name="text"/>, each after the one before (2026-12-31).</summary>
    private static void AssertInOrder(string text, params string[] parts)
    {
        int at = 0;
        foreach (string part in parts)
        {
            int found = text.IndexOf(part, at, StringComparison.Ordinal);
            Assert.True(found >= 0, $"'{part}' not found after {at} in:\n{text}");
            at = found + part.Length;
        }
    }

    private const string NeonMarker = "PERSONA-NEON-7Q";
    private const string AdaMarker = "PERSONA-ADA-3K";

    /// <summary>A second profile, <c>ada</c>, with its own persona and an LLM server and model of its own that must never be asked.</summary>
    private void BotChatFixture()
    {
        // No pause between replies (2026-09-26): the manual clock never moves on its own; the pause's own tests set it.
        // No memory: Botchat memory enabled is off by default since 2026-11-20 (it was set off here from 2026-10-04 while on by default);
        // the memory tests switch it on.
        _settings.Update(d => { d.TtsOutput = false; d.BotChatNonTtsDelaySeconds = 0; });
        File.WriteAllText(Path.Combine(_settings.ProfileDirectory, PersonaFile.FileName), "You are Neon. " + NeonMarker);
        Profiles.Create(_dir, "ada", new AppSettingsData { LlmUrl = "http://ada-only-server:9999", LlmModel = "ada-only-model", TtsVoice = "bm_george", ModelAvatar = "" });   // no avatar: the speaker lines here pin ◆ (🤖 the default since later on 2026-10-10)
        File.WriteAllText(Path.Combine(ProfileDir("ada"), PersonaFile.FileName), "You are Ada. " + AdaMarker);
    }

    private static string SystemText(IReadOnlyList<ChatMessage> request) => request.Single(m => m.Role == ChatRole.System).Text;

    /// <summary>
    /// ESC twice during the <paramref name="n"/>th request (1-based) — the chat's stop: the first cuts that bot short, the
    /// second is read as the next bot's turn starts, before its request, and ends the chat (the ESC ladder, 2026-09-25).
    /// </summary>
    private void EscDuringRequest(int n) =>
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == n && i == 1)
            {
                _console.Input.PushKey(Keys.Escape);
                _console.Input.PushKey(Keys.Escape);
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };

    [Fact]
    public async Task BotChat_TwoProfiles_TakeTurns_EachInItsOwnPersona_OnTheStartersClient_UntilEsc()
    {
        BotChatFixture();
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.EnqueueText("Neon ", "again");
        EscDuringRequest(3);
        PushLine("/botchat the best pizza");
        PushLine("/exit");

        string output = await RunAsync();

        // Three requests, all through the one client the starting profile connected: ada's own server is never asked.
        Assert.Equal(3, _chat.Requests.Count);
        Assert.DoesNotContain(_http.Requests, r => r.Uri.Host.Contains("ada-only", StringComparison.Ordinal));

        // With two bots the turns alternate, the starter first; each request carries its speaker's persona alone.
        Assert.Contains(NeonMarker, SystemText(_chat.Requests[0]));
        Assert.DoesNotContain(AdaMarker, SystemText(_chat.Requests[0]));
        Assert.Contains(AdaMarker, SystemText(_chat.Requests[1]));
        Assert.DoesNotContain(NeonMarker, SystemText(_chat.Requests[1]));
        Assert.Contains(NeonMarker, SystemText(_chat.Requests[2]));
        Assert.Contains(BotChat.Rules("ada", ["neon"], "the best pizza", BotChat.PronounsLine([("neon", BotGender.Female)])), SystemText(_chat.Requests[1]));

        // Each speaker is told the others' pronouns from their first voices (2026-09-25): ada's bm_ is male, neon's af_heart female.
        Assert.Contains("ada is a man (he/him)", SystemText(_chat.Requests[0]));
        Assert.DoesNotContain("neon is a", SystemText(_chat.Requests[0]));
        Assert.Contains("neon is a woman (she/her)", SystemText(_chat.Requests[1]));
        Assert.DoesNotContain("ada is a", SystemText(_chat.Requests[1]));

        // No tools, and each speaker sees the other's line signed and its own as the assistant's.
        Assert.Equal(BotChat.OpeningText(["ada"], "the best pizza"), _chat.Requests[0][^1].Text);
        Assert.Equal("neon: Hello from Neon.", _chat.Requests[1][^1].Text);
        Assert.Equal(ChatRole.Assistant, _chat.Requests[2][^2].Role);
        Assert.Equal("Hello from Neon.", _chat.Requests[2][^2].Text);
        Assert.Equal("ada: Hello from Ada.", _chat.Requests[2][^1].Text);

        // The heading (2026-12-31): the cast, the topic under it, each bot on this chat's own model whatever its profile names, then how to join in.
        string shown = ModelNames.Shown(_endpoints[0].ModelId, null);
        AssertInOrder(output, BotChat.HeadingTitle + "   neon and ada", "  \"the best pizza\"\n\n", "  ◆ neon   " + shown, "  ◆ ada    " + shown, "  " + BotChat.HowToLine + "\n", "Hello from Neon.");
        Assert.DoesNotContain("ada-only-model", output);
        // Each reply under its speaker's name (the spinner's frames may sit between the two in the raw output).
        int neon = output.IndexOf(TranscriptRenderer.SpeakerGlyph + "neon\n", StringComparison.Ordinal);
        int ada = output.IndexOf(TranscriptRenderer.SpeakerGlyph + "ada\n", StringComparison.Ordinal);
        Assert.True(neon >= 0 && ada > neon);
        Assert.InRange(output.IndexOf("● Hello from Neon.", StringComparison.Ordinal), neon, ada);
        Assert.True(output.IndexOf("● Hello from Ada.", StringComparison.Ordinal) > ada);
        // The first ESC cut neon short, the second ended the chat at ada's turn (the ESC ladder, 2026-09-25).
        Assert.Contains("  · " + BotChat.CutShortNotice("neon") + "\n", output);
        Assert.True(output.IndexOf(ChatScreen.CancelledNotice, StringComparison.Ordinal) > output.IndexOf(BotChat.CutShortNotice("neon"), StringComparison.Ordinal));
        Assert.Contains("  · " + BotChat.StoppedNotice(3) + "\n", output);

        // The main conversation is untouched: the bots' lines never reach its history.
        Assert.Empty(_session.History.Messages);
    }

    [Fact]
    public async Task BotChat_IsStoredAsASessionOfItsOwn()
    {
        BotChatFixture();
        _settings.Update(d => d.SessionLogging = true);
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");
        _chat.EnqueueText("never");
        EscDuringRequest(3);
        PushLine("/botchat");
        PushLine("/exit");

        await RunAsync();

        using var store = OpenSessions();
        var summary = Assert.Single(store.List(10));
        Assert.Equal(BotChat.SessionTitle(["neon", "ada"]), summary.Title);
        var record = store.Load(summary.Id)!;
        Assert.Equal(new[] { "neon: One.", "ada: Two." }, record.Turns.Take(2).Select(t => t.ReplyText));
        Assert.Contains("ada: Two.", record.HistoryJson, StringComparison.Ordinal);
        Assert.Null(summary.Cwd);   // a bot chat isn't the folder's work: no folder, no switch offered on a resume (2026-11-22, the review's #40)
    }

    /// <summary>
    /// The bots' tokens (2026-10-10, found comparing botchat with the advisors: counted nowhere, the rows 0 and 0): each reply's requests
    /// in the tally's own bucket, never this conversation's, and on its session row.
    /// </summary>
    [Fact]
    public async Task BotChat_TheBotsTokens_AreTheirOwnBucket_AndOnTheSessionRows()
    {
        BotChatFixture();
        _settings.Update(d => d.SessionLogging = true);
        _chat.Enqueue(FakeChatClient.Text("One."), FakeChatClient.Usage(100, 10));
        _chat.Enqueue(FakeChatClient.Text("Two."), FakeChatClient.Usage(200, 20));
        _chat.EnqueueText("never");
        EscDuringRequest(3);
        PushLine("/botchat");
        PushLine("/exit");

        await RunAsync();

        Assert.Equal(2, _session.Usage.BotRequests);
        Assert.Equal(300, _session.Usage.Bots.Input);
        Assert.True(_session.Usage.Session.IsEmpty);
        using var store = OpenSessions();
        var record = store.Load(Assert.Single(store.List(10)).Id)!;
        Assert.Equal(new long[] { 100, 200 }, record.Turns.Take(2).Select(t => t.InputTokens));
        Assert.Equal(new long[] { 10, 20 }, record.Turns.Take(2).Select(t => t.OutputTokens));
    }

    /// <summary>
    /// Botchat recent context (2026-10-10, the advisors' lesson: /advisor's advisor knew nothing of the conversation until it was sent the
    /// recent messages): on, every bot's system prompt carries the main chat's last messages as the chat began; off (the default), none.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BotChat_RecentContext_TellsEveryBotTheMainChatsLastMessages(bool on)
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatRecentContext = on);
        _chat.EnqueueText("Pineapple belongs on pizza.");
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Ada ", "answers.");
        EscDuringRequest(3);
        PushLine("is pineapple ok on pizza?");
        PushLine("/botchat what do you make of that?");
        PushLine("/exit");

        await RunAsync();

        // The main chat's history is the botchat's to read, never to change: what it held as the chat began, it holds now.
        var recent = Advisors.AdvisorRecent.Lines(_session.History.Messages);
        Assert.Equal("assistant: Pineapple belongs on pizza.", recent[^1]);
        Assert.Contains(recent, line => line.StartsWith("user: ", StringComparison.Ordinal) && line.Contains("is pineapple ok on pizza?", StringComparison.Ordinal));
        string section = BotChat.RecentSection(recent);
        foreach (var request in _chat.Requests.Skip(1))
        {
            if (on)
            {
                Assert.EndsWith(section, SystemText(request), StringComparison.Ordinal);
            }
            else
            {
                Assert.DoesNotContain("Before this chat began", SystemText(request), StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task BotChat_NamedProfiles_OnlyThoseJoin_AndACorruptOneSitsItOut()
    {
        BotChatFixture();
        Profiles.Create(_dir, "max", PreFlipDefaults.Data());
        Profiles.Create(_dir, "zed", PreFlipDefaults.Data());
        File.WriteAllText(Profiles.ProfileFile(_dir, "zed"), "{ not json");
        _chat.EnqueueText("One.");
        _chat.EnqueueText("never");
        EscDuringRequest(2);
        PushLine("/botchat ada zed hello there");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · (botchat: zed sits this one out: ", output);
        // Said under the heading, which names only those who talk (2026-12-31).
        AssertInOrder(output, BotChat.HeadingTitle + "   neon and ada", "\"hello there\"", BotChat.HowToLine, "(botchat: zed sits this one out: ");
        Assert.DoesNotContain("◆ zed", output);
        Assert.DoesNotContain("max", SystemText(_chat.Requests[0]));
    }

    /// <summary>
    /// A <c>/botchat</c> and a <c>/profile</c> typed under a reply, both queued (2026-09-28, code review): the chat's first
    /// interjection read took the <c>/profile</c> as the user's words — echoed, sent to the bots — and it never ran. Now it
    /// waits for the idle line and runs when the chat ends.
    /// </summary>
    [Fact]
    public async Task BotChat_ACommandQueuedBehindIt_RunsWhenTheChatEnds_NeverSentToTheBots()
    {
        BotChatFixture();
        WorkProfile();
        MidTurnFixture(_ => { });
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.EnqueueText("Neon ", "again.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == 1 && i == 1)
            {
                PushLine("/botchat ada the best pizza");
                PushLine("/profile work");
                // Both queued before the reply ends: a line still being typed then is typed under the chat, a path that was right.
                for (int wait = 0; wait < 1000 && !Output.Contains(ChatScreen.QueuedRulePart(2), StringComparison.Ordinal); wait++)
                {
                    await Task.Delay(10, CancellationToken.None);
                }
            }
            else if (_chat.Requests.Count == 4 && i == 1)
            {
                // The chat's stop, as EscDuringRequest's.
                _scripted!.Push(Keys.Escape, Keys.Escape);
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };

        string output = await RunAsync();

        Assert.Equal(4, _chat.Requests.Count);
        Assert.Equal(BotChat.OpeningText(["ada"], "the best pizza"), _chat.Requests[1][^1].Text);
        Assert.DoesNotContain(_chat.Requests.Skip(1), request => request.Any(m => m.Text.Contains("/profile", StringComparison.Ordinal)));
        Assert.True(output.IndexOf(BotChat.HeadingTitle, StringComparison.Ordinal)
            < output.IndexOf(SettingsMenu.SwitchedNotice("work"), StringComparison.Ordinal));
        Assert.Equal("work", _settings.ProfileName);
    }

    /// <summary>
    /// Speech on, the pane up: the first bot's reply is still being heard (its first sentence held in the synthesizer)
    /// when a line is sent. The user's report (later on 2026-09-24): it stayed type-ahead until ESC, then went to the main
    /// chat. Now it shows at once and the next bot answers it; the bot speaking was let finish.
    /// </summary>
    [Fact]
    public async Task BotChat_ALineSentWhileABotSpeaks_JoinsTheChat_BeforeTheNextReply()
    {
        BotChatFixture();
        _settings.Update(d => d.TtsOutput = true);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        bool sent = false;
        _synth.OnSynthesize = async (text, _) =>
        {
            if (!sent && text.Contains("Hello from Neon.", StringComparison.Ordinal))
            {
                sent = true;
                await Task.Delay(200);   // the reply's text has long ended: the chat is in the speech wait
                PushLine("hi bots");
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (!Output.Contains("› hi bots", StringComparison.Ordinal) && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(10);
                }
            }
        };
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Hello, user.");
        _chat.EnqueueText("never");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 0 && _chat.Requests.Count == 3)
            {
                PushLine("/exit");   // cancels the reply and the chat, then runs at the idle line
            }

            return Task.CompletedTask;
        };
        PushLine("/botchat");

        string output = await RunAsync();

        Assert.True(_chat.Requests.Count >= 2);
        Assert.Equal("User: hi bots", _chat.Requests[1][^1].Text.Split("\n\n")[^1]);
        Assert.Contains("neon: Hello from Neon.", _chat.Requests[1][^1].Text);
        Assert.True(output.IndexOf("› hi bots", StringComparison.Ordinal) < output.IndexOf(TranscriptRenderer.SpeakerGlyph + "ada\n", StringComparison.Ordinal));
        Assert.Empty(_session.History.Messages);   // never the main chat's
    }

    /// <summary>
    /// ESC while a bot's reply is still being heard (2026-09-25, the user's ask): its voice alone stops, the
    /// speech-stopped line under it, and the chat goes on to the next bot. The chat is ended by <c>/exit</c> sent
    /// under the second reply.
    /// </summary>
    [Fact]
    public async Task BotChat_EscWhileABotSpeaks_SkipsItsSpeech_AndTheChatGoesOn()
    {
        BotChatFixture();
        _settings.Update(d => d.TtsOutput = true);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _playback.HoldBytes = true;   // no reply finishes playing on its own; the second is ended by /exit
        bool pressed = false;
        _synth.OnSynthesize = async (text, _) =>
        {
            if (!pressed)
            {
                pressed = true;
                await Task.Delay(200);   // the text has ended: the chat is in the speech wait
                _console.Input.PushKey(Keys.Escape);   // the audio stays held: only the skip can end this wait
            }
        };
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 0 && _chat.Requests.Count == 2)
            {
                PushLine("/exit");   // cancels the second reply and the chat, then runs at the idle line
            }

            return Task.CompletedTask;
        };
        PushLine("/botchat");

        string output = await RunAsync();

        Assert.Equal(2, _chat.Requests.Count);
        Assert.Contains(AdaMarker, SystemText(_chat.Requests[1]));
        Assert.Contains("  · " + ChatScreen.SpeechStoppedNotice + "\n", output);
        Assert.True(output.IndexOf(ChatScreen.SpeechStoppedNotice, StringComparison.Ordinal) < output.IndexOf(TranscriptRenderer.SpeakerGlyph + "ada\n", StringComparison.Ordinal));
        Assert.DoesNotContain(BotChat.StoppedNotice(1), output);
        Assert.True(_playback.Stopped >= 1);
    }

    /// <summary>
    /// With no voice the next bot waits out <c>Botchat non-TTS delay</c> on the screen's clock (2026-09-26, the user's ask):
    /// not asked at 4 s, asked at 5.
    /// </summary>
    [Fact]
    public async Task BotChat_TtsOff_TheNextBotWaitsOutThePause()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatNonTtsDelaySeconds = 5);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Hello, user.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 0 && _chat.Requests.Count == 2)
            {
                PushLine("/exit");   // cancels the second reply and the chat, then runs at the idle line
            }

            return Task.CompletedTask;
        };
        int atFourSeconds = -1;
        var clock = Task.Run(async () =>
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!Output.Contains("Hello from Neon.", StringComparison.Ordinal) && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10);
            }

            await Task.Delay(300);   // the reply has ended: the chat is in the pause
            _time.Advance(TimeSpan.FromSeconds(4));
            await Task.Delay(300);
            atFourSeconds = _chat.Requests.Count;
            _time.Advance(TimeSpan.FromSeconds(1));
        });
        PushLine("/botchat");

        await RunAsync();
        await clock;

        Assert.Equal(1, atFourSeconds);
        Assert.Equal(2, _chat.Requests.Count);
    }

    /// <summary>
    /// A line sent during the pause ends it (2026-10-04, the user's ask; until then it joined the chat and the pause ran out
    /// first): echoed, and the next bot asked with it at once, the clock never moved.
    /// </summary>
    [Fact]
    public async Task BotChat_TtsOff_ALineSentDuringThePause_EndsIt_AndGoesToTheNextBot()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatNonTtsDelaySeconds = 5);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Hello, user.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 0 && _chat.Requests.Count == 2)
            {
                PushLine("/exit");
            }

            return Task.CompletedTask;
        };
        var type = Task.Run(async () =>
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!Output.Contains("Hello from Neon.", StringComparison.Ordinal) && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10);
            }

            await Task.Delay(300);   // the reply has ended: the chat is in the pause
            PushLine("hi bots");
        });
        PushLine("/botchat");

        string output = await RunAsync();
        await type;

        Assert.Contains("› hi bots", output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal("User: hi bots", _chat.Requests[1][^1].Text.Split("\n\n")[^1]);
    }

    /// <summary>
    /// A line queued under the reply, before the pause began, ends it too (later on 2026-10-04, the user's report: it waited
    /// the pause out, the reply's drain having used up its wake): echoed, and the next bot asked with it, the clock never moved.
    /// </summary>
    [Fact]
    public async Task BotChat_TtsOff_ALineQueuedUnderTheReply_SkipsThePause_AndGoesToTheNextBot()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatNonTtsDelaySeconds = 5);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("Hello ", "from Neon.");
        _chat.EnqueueText("Hello, user.");
        _chat.BeforeUpdate = async (i, _) =>
        {
            if (_chat.Requests.Count == 1 && i == 1)
            {
                PushLine("hi bots");
                // Queued before the reply ends, so the pause starts with the line already waiting.
                for (int wait = 0; wait < 1000 && !Output.Contains(ChatScreen.QueuedRulePart(1), StringComparison.Ordinal); wait++)
                {
                    await Task.Delay(10, CancellationToken.None);
                }
            }
            else if (_chat.Requests.Count == 2 && i == 0)
            {
                PushLine("/exit");
            }
        };
        PushLine("/botchat");

        string output = await RunAsync();

        Assert.Contains("› hi bots", output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal("User: hi bots", _chat.Requests[1][^1].Text.Split("\n\n")[^1]);
    }

    /// <summary>A long paste queued under the reply reaches the bots whole (2026-12-23), where its row shows the label alone.</summary>
    [Fact]
    public async Task BotChat_ALongPasteQueuedUnderTheReply_ReachesTheBotsWhole()
    {
        BotChatFixture();
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("Hello ", "from Neon.");
        _chat.EnqueueText("Hello, user.");
        _chat.BeforeUpdate = async (i, _) =>
        {
            if (_chat.Requests.Count == 1 && i == 1)
            {
                Scripted().PushPaste("row 1\nrow 2\nrow 3\nrow 4\nrow 5").Push(Keys.Enter);
                for (int wait = 0; wait < 1000 && !Output.Contains(ChatScreen.QueuedRulePart(1), StringComparison.Ordinal); wait++)
                {
                    await Task.Delay(10, CancellationToken.None);
                }
            }
            else if (_chat.Requests.Count == 2 && i == 0)
            {
                PushLine(Scripted(), "/exit");
            }
        };
        PushLine(Scripted(), "/botchat");

        string output = await RunAsync();

        Assert.Contains("› [📋 #1 +5 lines]", output);
        Assert.EndsWith("User: row 1\nrow 2\nrow 3\nrow 4\nrow 5", _chat.Requests[1][^1].Text, StringComparison.Ordinal);
    }

    /// <summary>ESC during the pause (2026-09-26) finds no voice to stop and nothing replying: the chat ends, no second request.</summary>
    [Fact]
    public async Task BotChat_TtsOff_EscDuringThePause_EndsTheChat()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatNonTtsDelaySeconds = 5);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("never");
        var press = Task.Run(async () =>
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!Output.Contains("Hello from Neon.", StringComparison.Ordinal) && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10);
            }

            await Task.Delay(300);   // the reply has ended: the chat is in the pause
            _console.Input.PushKey(Keys.Escape);
            PushLine("/exit");
        });
        PushLine("/botchat");

        string output = await RunAsync();
        await press;

        Assert.Single(_chat.Requests);
        Assert.Contains(BotChat.StoppedNotice(1), output);
    }

    /// <summary>ESC twice while a bot's reply is still being heard ends the chat, as one ESC did before (2026-09-25): no second request.</summary>
    [Fact]
    public async Task BotChat_EscTwiceWhileABotSpeaks_StopsTheChat()
    {
        BotChatFixture();
        _settings.Update(d => d.TtsOutput = true);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _playback.HoldBytes = true;   // the reply never finishes playing on its own
        bool pressed = false;
        _synth.OnSynthesize = async (text, _) =>
        {
            if (!pressed)
            {
                pressed = true;
                await Task.Delay(200);
                _console.Input.PushKey(Keys.Escape);
                _console.Input.PushKey(Keys.Escape);
                PushLine("/exit");
            }
        };
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("never");
        PushLine("/botchat");

        string output = await RunAsync();

        Assert.Single(_chat.Requests);
        Assert.Contains(BotChat.StoppedNotice(1), output);
        Assert.True(_playback.Stopped >= 1);
    }

    [Fact]
    public async Task BotChat_WithOneProfile_IsRefused()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(BotChat.TooFewError, output);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public void BotChatChoices_OfferTheOtherProfiles_AfterTheNamesTyped()
    {
        var sources = new ChatScreen.ArgumentSources(() => ["neon", "ada", "max"], "neon", [], _ => [], _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false), _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false));

        Assert.Equal(new[] { "ada", "max", BotChat.TurnsSwitch, BotChat.MinutesSwitch, BotChat.ResumeSwitch, BotChat.KillSwitch }, ChatScreen.BotChatChoices("", sources).Select(i => i.Text));   // --kill later on 2026-09-29; the limits 2026-12-05
        Assert.Equal(new[] { "ada max" }, ChatScreen.BotChatChoices("ada ", sources).Select(i => i.Text));   // --resume only first
        Assert.Empty(ChatScreen.BotChatChoices("pizza ", sources));
        Assert.Empty(ChatScreen.BotChatChoices("ada -- ", sources));   // after the separator the topic is free text

        // The limits (2026-12-05): a pair skipped before the profiles, the other switch still offered; a switch awaiting its number offers nothing.
        Assert.Equal(new[] { "--turns 20 ada", "--turns 20 max", "--turns 20 " + BotChat.MinutesSwitch }, ChatScreen.BotChatChoices("--turns 20 ", sources).Select(i => i.Text));
        Assert.Empty(ChatScreen.BotChatChoices("--turns ", sources));
        Assert.Equal(new[] { "--resume " + BotChat.TurnsSwitch, "--resume " + BotChat.MinutesSwitch }, ChatScreen.BotChatChoices("--resume ", sources).Select(i => i.Text));
        Assert.Empty(ChatScreen.BotChatChoices("--resume hello ", sources));
    }

    /// <summary>
    /// <c>/botchat --turns n</c> (2026-12-05, feature idea #38's limits): the chat ends after n replies with the limit's line before the stop's;
    /// a resume goes on for as many again (counted from each run), keeping the limit; the setting is the default; Esc before it says no limit.
    /// </summary>
    [Fact]
    public async Task BotChat_Turns_EndsAfterThatManyReplies_AndAResumeKeepsTheLimit()
    {
        BotChatFixture();
        for (int i = 0; i < 6; i++)
        {
            _chat.EnqueueText("Line " + i + ".");
        }

        PushLine("/botchat --turns 2 -- pizza");
        PushLine("/botchat --resume");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(4, _chat.Requests.Count);
        Assert.Equal(2, output.Split("  · " + BotChat.LimitNotice(2, null, lineWaiting: false) + "\n").Length - 1);
        Assert.Contains("  · " + BotChat.LimitNotice(2, null, false) + "\n  · " + BotChat.StoppedNotice(2) + "\n", output);
        Assert.Contains("  · " + BotChat.StoppedNotice(4) + "\n", output);
        Assert.Contains(BotChat.HeadingRight(2, 0) + "\n", output);   // the limit at the heading's edge (2026-12-31)
    }

    [Fact]
    public async Task BotChat_MaxTurns_IsTheDefault_AndEscBeforeItSaysNoLimit()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatMaxTurns = 3);
        for (int i = 0; i < 6; i++)
        {
            _chat.EnqueueText("Line ", i + ".");   // two chunks: Esc comes at the second
        }

        EscDuringRequest(5);
        PushLine("/botchat");
        PushLine("/botchat --turns 0");                         // 0: none, the setting overridden; Esc ends it
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(5, _chat.Requests.Count);
        Assert.Single(output.Split("(botchat: reached its limit of 3 replies)").Skip(1));
        Assert.Contains("  · " + BotChat.StoppedNotice(3) + "\n", output);
        Assert.Contains("  · " + BotChat.StoppedNotice(2) + "\n", output);
    }

    [Fact]
    public async Task BotChat_Minutes_TheReplyAtTheLimitFinishes_ThenTheChatEnds()
    {
        BotChatFixture();
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");
        _chat.EnqueueText("never");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (_chat.Requests.Count == 2 && i == 0)
            {
                _time.Advance(TimeSpan.FromMinutes(2));   // the minute passes during the second reply
            }

            return Task.CompletedTask;
        };
        PushLine("/botchat --minutes 1");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(2, _chat.Requests.Count);
        Assert.Contains("● Two.", output);
        Assert.Contains("  · " + BotChat.LimitNotice(null, 1, false) + "\n  · " + BotChat.StoppedNotice(2) + "\n", output);
    }

    [Fact]
    public async Task BotChat_Limits_BadNumbers_AndASwitchAfterThem_AreRefused()
    {
        BotChatFixture();
        PushLine("/botchat --turns x");
        PushLine("/botchat --minutes 1441");
        PushLine("/botchat --turns 5 --resume");
        PushLine("/botchat --turns 5 --kill");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(BotChat.LimitUsageError(BotChat.TurnsSwitch), output);
        Assert.Contains(BotChat.LimitUsageError(BotChat.MinutesSwitch), output);
        Assert.Contains(BotChat.ResumeFirstError, output);
        Assert.Contains(BotChat.KillUsageError, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>ESC twice during each of the <paramref name="requests"/>th requests (1-based): one stop per chat (<see cref="EscDuringRequest"/>).</summary>
    private void EscDuringRequests(params int[] requests) =>
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (requests.Contains(_chat.Requests.Count) && i == 1)
            {
                _console.Input.PushKey(Keys.Escape);
                _console.Input.PushKey(Keys.Escape);
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };

    [Fact]
    public async Task BotChat_Resume_CarriesOnTheLastChat_WhereItStopped()
    {
        BotChatFixture();
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");
        _chat.EnqueueText("Neon ", "again");     // cut by ESC: "Neon" is the chat's third line
        _chat.EnqueueText("Four.");
        _chat.EnqueueText("Five ", "more");
        EscDuringRequests(3, 5);
        PushLine("/botchat pizza");
        PushLine("/botchat --resume");
        PushLine("/exit");

        string output = await RunAsync();

        // The resumed chat's first speaker is ada (default spoke last), shown every line so far, on the saved topic.
        Assert.Equal(5, _chat.Requests.Count);
        Assert.Contains(AdaMarker, SystemText(_chat.Requests[3]));
        Assert.Contains(BotChat.Rules("ada", ["neon"], "pizza", BotChat.PronounsLine([("neon", BotGender.Female)])), SystemText(_chat.Requests[3]));
        Assert.Equal(ChatRole.Assistant, _chat.Requests[3][^2].Role);
        Assert.Equal("Two.", _chat.Requests[3][^2].Text);
        Assert.Equal("neon: Neon", _chat.Requests[3][^1].Text);
        Assert.Contains(NeonMarker, SystemText(_chat.Requests[4]));

        // Stopped, resumed with the replies so far, and the stop counts them all.
        int stopped = output.IndexOf(BotChat.StoppedNotice(3), StringComparison.Ordinal);
        int resumed = output.IndexOf(BotChat.HeadingRight(0, 0, 3), StringComparison.Ordinal);
        Assert.True(stopped >= 0 && resumed > stopped, $"stopped {stopped}, resumed {resumed}");
        Assert.True(output.IndexOf(BotChat.StoppedNotice(5), resumed, StringComparison.Ordinal) > resumed);
    }

    [Fact]
    public async Task BotChat_ResumeWithALine_TheLineJoinsAsTheUsers_InTheSameSession()
    {
        BotChatFixture();
        _settings.Update(d => d.SessionLogging = true);
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two ", "cut");
        _chat.EnqueueText("Three ", "cut");
        EscDuringRequests(2, 3);
        PushLine("/botchat");
        PushLine("/botchat --resume Talk about cats");
        PushLine("/exit");

        string output = await RunAsync();

        // default answers next: it sees ada's line and the user's, signed.
        Assert.Equal(3, _chat.Requests.Count);
        Assert.Contains(NeonMarker, SystemText(_chat.Requests[2]));
        Assert.Equal("ada: Two\n\n" + BotChat.UserName + ": Talk about cats", _chat.Requests[2][^1].Text);
        Assert.Contains("Talk about cats", output);

        // One session row holds the turns of both runs.
        using var store = OpenSessions();
        var summary = Assert.Single(store.List(10));
        Assert.Equal(new[] { "neon: One.", "ada: Two", "neon: Three" }, store.Load(summary.Id)!.Turns.Select(t => t.ReplyText));
    }

    [Fact]
    public async Task BotChat_Resume_WithNothingToResume_IsRefused()
    {
        BotChatFixture();
        PushLine("/botchat --resume");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(BotChat.NothingToResumeError, output);
        Assert.Empty(_chat.Requests);
    }

    // ── Ctrl+Alt+B (2026-10-11) ─────────────────────────────────────────────

    /// <summary>Waits (20 s at most) for <paramref name="text"/> in the screen's output from <paramref name="from"/> on; its index, or -1.</summary>
    private async Task<int> WaitForOutputAsync(string text, int from = 0)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        int at;
        while ((at = Output.IndexOf(text, Math.Min(from, Output.Length), StringComparison.Ordinal)) < 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        return at;
    }

    /// <summary>Ctrl+Alt+B while a bot replies (2026-10-11, the user's pick): the chat ends in one press, the bot never "cut short" first.</summary>
    [Fact]
    public async Task BotChat_CtrlAltB_WhileABotReplies_EndsTheChatInOnePress()
    {
        BotChatFixture();
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("Hello ", "from Neon.");
        _chat.EnqueueText("never");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == 1 && i == 1)
            {
                _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.B));
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }

                PushLine("/exit");
            }
        };
        PushLine("/botchat");

        string output = await RunAsync();

        Assert.Single(_chat.Requests);
        Assert.Contains("(botchat stopped after", output);
        Assert.DoesNotContain(BotChat.CutShortNotice("neon"), output);
    }

    /// <summary>
    /// Ctrl+Alt+B during the pause ends the chat (the wait woken, no second request); pressed again at the idle line it resumes the
    /// chat (<see cref="BotChat.ResumeNotice"/>), the hint strip's 👥 standing in between; a third press ends the resumed one.
    /// </summary>
    [Fact]
    public async Task BotChat_CtrlAltB_EndsThePausedChat_ThenResumesIt_AtTheIdleLine()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatNonTtsDelaySeconds = 5);   // the manual clock never ends the pause on its own
        UsePane();
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");
        _chat.EnqueueText("never");
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            // The idle reads: the chat started, resumed by the chord once the first stopped, the exit once the second did.
            if (step == 0)
            {
                step++;
                PushLine(input, "/botchat pizza");
            }
            else if (step == 1 && Output.Contains(BotChat.StoppedNotice(1), StringComparison.Ordinal))
            {
                step++;
                input.Push(Keys.CtrlAlt(ConsoleKey.B));
            }
            else if (step == 2 && Output.Contains(BotChat.StoppedNotice(2), StringComparison.Ordinal))
            {
                step++;
                PushLine(input, "/exit");
            }
        };
        // The presses under the chats, from the watchers' side: each once its bot's line is out and the chat sits in the pause.
        var press = Task.Run(async () =>
        {
            await WaitForOutputAsync("One.");
            await Task.Delay(300);
            input.Push(Keys.CtrlAlt(ConsoleKey.B));
            int resumed = await WaitForOutputAsync(BotChat.HeadingRight(0, 0, 1));
            await WaitForOutputAsync("Two.", Math.Max(resumed, 0));
            await Task.Delay(300);
            input.Push(Keys.CtrlAlt(ConsoleKey.B));
        });

        string output = await RunAsync(input);
        await press;

        Assert.Equal(2, _chat.Requests.Count);
        Assert.Contains(AdaMarker, SystemText(_chat.Requests[1]));   // the resumed chat goes on with ada
        int stopped = output.IndexOf(BotChat.StoppedNotice(1), StringComparison.Ordinal);
        int resumed = output.IndexOf(BotChat.HeadingRight(0, 0, 1), StringComparison.Ordinal);
        Assert.True(stopped >= 0 && resumed > stopped, $"stopped {stopped}, resumed {resumed}");
        Assert.InRange(output.IndexOf(BotChat.ResumeGlyph, stopped, StringComparison.Ordinal), stopped, resumed);
        Assert.True(output.IndexOf(BotChat.StoppedNotice(2), resumed, StringComparison.Ordinal) > resumed);
        Assert.DoesNotContain(BotChat.CutShortNotice("neon"), output);
    }

    /// <summary>Ctrl+Alt+B with no chat to resume says so, as the typed <c>/botchat --resume</c> does.</summary>
    [Fact]
    public async Task BotChat_CtrlAltB_WithNothingToResume_IsRefusedAsTyped()
    {
        BotChatFixture();
        var input = WhenIdle(i =>
        {
            i.Push(Keys.CtrlAlt(ConsoleKey.B));
            PushLine(i, "/exit");
        });

        string output = await RunAsync(input);

        Assert.Contains(BotChat.NothingToResumeError, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>A resumed chat's heading leads with what it had, then its own limits (2026-12-31).</summary>
    [Fact]
    public async Task BotChat_Resume_WithALimit_ShowsBothOnTheHeading()
    {
        BotChatFixture();
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");
        _chat.EnqueueText("Three.");
        PushLine("/botchat --turns 2 pizza");
        PushLine("/botchat --resume --turns 1");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal("resumed · 2 replies so far · 1 reply", BotChat.HeadingRight(1, 0, 2));
        AssertInOrder(output, BotChat.HeadingRight(2, 0) + "\n", "Two.", BotChat.HeadingRight(1, 0, 2) + "\n", "\"pizza\"", BotChat.HowToLine, "Three.");
    }

    /// <summary>The log opens with the whole topic and a line per bot, each with its server, which the screen leaves out (2026-12-31).</summary>
    [Fact]
    public async Task BotChat_Multi_TheLogNamesEachBotsServer()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatLlmMode = "multi");
        _http.Map("http://ada-only-server:9999/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("ada-only-model"));
        _chat.EnqueueText("Hello from Neon.");
        string topic = string.Join(' ', Enumerable.Range(1, 80).Select(i => "word" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        PushLine("/botchat --turns 1 " + topic);
        PushLine("/exit");
        var said = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { lock (said) { said.Add(e.Message); } };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        try
        {
            string output = await RunAsync();
            Assert.DoesNotContain("ada-only-server", output);
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        Assert.Contains(said, m => m.StartsWith(BotChat.HeadingPlain(["neon", "ada"], BotChat.HeadingRight(1, 0)), StringComparison.Ordinal) && m.EndsWith(topic + "\"", StringComparison.Ordinal));
        Assert.Contains(said, m => m.StartsWith("Botchat: ada on http://ada-only-server:9999/", StringComparison.Ordinal) && m.Contains("model=ada-only-model", StringComparison.Ordinal));
        Assert.Contains(said, m => m.StartsWith("Botchat: neon on http", StringComparison.Ordinal));
    }

    [Fact]
    public void BotChatStrip_PutsTheResumeGlyphFirst()
    {
        Assert.Equal("🔊", ChatScreen.BotChatStrip(false, "🔊"));
        Assert.Equal("", ChatScreen.BotChatStrip(false, ""));
        Assert.Equal(BotChat.ResumeGlyph, ChatScreen.BotChatStrip(true, ""));
        Assert.Equal(BotChat.ResumeGlyph + ChatScreen.GlyphSeparator + "🔊", ChatScreen.BotChatStrip(true, "🔊"));
        Assert.Equal(BotChat.ResumeLine, BotChat.GlyphLine(BotChat.ResumeGlyph));
        Assert.Null(BotChat.GlyphLine(BotChat.ExtrasGlyph));   // the lower rule's since 2026-11-25
        Assert.Null(BotChat.GlyphLine("🔊"));
        Assert.Equal((SlashCommand.BotChat, BotChat.ResumeSwitch), SlashCommands.Parse(BotChat.ResumeLine));
        Assert.Equal((SlashCommand.BotChat, BotChat.KillSwitch), SlashCommands.Parse(BotChat.KillLine));
    }

    // ── Botchat servers (Botchat LLM mode from 2026-09-25 until 2026-12-05) ──

    /// <summary>Multi: ada talks through her own server, model and reasoning, the starter through its own; the chat says where each bot talks.</summary>
    [Fact]
    public async Task BotChat_Multi_EachBotOnItsOwnProfilesLlm()
    {
        BotChatFixture();
        _settings.Update(d => { d.BotChatLlmMode = "multi"; d.SessionLogging = true; });
        Profiles.WriteProfileFile(Profiles.ProfileFile(_dir, "ada"), new AppSettingsData { LlmUrl = "http://ada-only-server:9999", LlmModel = "ada-only-model", LlmReasoning = "high", TtsVoice = "bm_george" });
        _http.Map("http://ada-only-server:9999/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("ada-only-model", "other"));
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.EnqueueText("never");
        EscDuringRequest(3);
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        var ada = Assert.Single(_endpoints, e => e.BaseUrl.Host == "ada-only-server");
        Assert.Equal("ada-only-model", ada.ModelId);
        Assert.Contains(_http.Requests, r => r.Uri.AbsoluteUri == "http://ada-only-server:9999/v1/models");
        Assert.Contains("ada   ada-only-model · high", output);
        Assert.DoesNotContain("ada-only-server", output);   // the address goes to the log alone (2026-12-31)
        // Ada's request asks for her reasoning effort; the starter's for its own (none).
        Assert.Contains(AdaMarker, SystemText(_chat.Requests[1]));
        Assert.Equal(ReasoningEffort.High, _chat.Options[1]?.Reasoning?.Effort);
        Assert.NotEqual(ReasoningEffort.High, _chat.Options[0]?.Reasoning?.Effort);
        // The session's row names both models, the starter's first (2026-10-10; the starter's alone until then).
        using var store = OpenSessions();
        Assert.Equal(_endpoints[0].ModelId + ", ada-only-model", Assert.Single(store.List(10)).Model);
    }

    /// <summary>A bot on its own linked server (2026-11-09): the window its too-long error names is not the session's.</summary>
    [Fact]
    public async Task BotChat_Multi_ALinkedBotsServerLimit_LeavesTheSessionsWindowAlone()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatLlmMode = "multi");
        _http.Map("http://ada-only-server:9999/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("ada-only-model"));
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("unused");
        _chat.EnqueueText("Neon ", "again");
        _chat.EnqueueText("never");
        EscDuringRequest(3);
        _chat.BeforeUpdateOf = TooLongAt(1);
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(AdaMarker, SystemText(_chat.Requests[1]));
        Assert.DoesNotContain(CompactionText.ServerLimitNotice(5_000), output);
        Assert.NotEqual(ContextLengthProbe.ServerLimitSource, _session.ContextLength?.Source);
    }

    /// <summary>A bot on the starter's own client (2026-11-09): its too-long error's window is the session's.</summary>
    [Fact]
    public async Task BotChat_AMainLinkBotsServerLimit_LowersTheSessionsWindow()
    {
        BotChatFixture();
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("unused");
        _chat.EnqueueText("Neon ", "again");
        _chat.EnqueueText("never");
        EscDuringRequest(3);
        _chat.BeforeUpdateOf = TooLongAt(1);
        PushLine("/botchat the best pizza");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(AdaMarker, SystemText(_chat.Requests[1]));
        Assert.Contains(CompactionText.ServerLimitNotice(5_000), output);
        Assert.Equal(new ContextLength(5_000, ContextLengthProbe.ServerLimitSource), _session.ContextLength);
    }

    /// <summary>Multi, a blank URL (the user's call): the bot borrows the starter's server with its own model, and nothing is scanned.</summary>
    [Fact]
    public async Task BotChat_Multi_ABlankUrl_BorrowsTheStartersServer_WithItsOwnModel()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatLlmMode = "multi");
        Profiles.WriteProfileFile(Profiles.ProfileFile(_dir, "ada"), new AppSettingsData { LlmUrl = "", LlmModel = "ada-model" });
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");
        _chat.EnqueueText("never");
        EscDuringRequest(3);
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        var borrowed = _endpoints[^1];
        Assert.Equal(_endpoints[0].BaseUrl, borrowed.BaseUrl);
        Assert.Equal("ada-model", borrowed.ModelId);
        Assert.Contains("ada   ada-model · none", output);
        // Ada spoke through it.
        Assert.Contains(_chat.Requests, r => SystemText(r).Contains(AdaMarker, StringComparison.Ordinal));
    }

    /// <summary>Multi, a server that does not answer (the user's call): that bot sits the chat out — here leaving too few to chat.</summary>
    [Fact]
    public async Task BotChat_Multi_AnUnreachableServer_SitsItsBotOut()
    {
        BotChatFixture();   // ada's server is mapped nowhere: it refuses
        _settings.Update(d => d.BotChatLlmMode = "multi");
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("(botchat: ada sits this one out: ", output);
        Assert.DoesNotContain(BotChat.HeadingTitle, output);   // a chat that never starts has no heading (2026-12-31)
        Assert.Contains(BotChat.TooFewError, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// Multi, a bot whose own server fails its reply (2026-10-10, the advisors' lesson: a failed advisor drops out and the panel goes on):
    /// it sits the rest out — never asked again, never named to the others — and the chat goes on with the two left.
    /// </summary>
    [Fact]
    public async Task BotChat_Multi_ABotWhoseServerFails_SitsTheRestOut_AndTheChatGoesOn()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatLlmMode = "multi");
        Profiles.WriteProfileFile(Profiles.ProfileFile(_dir, "ada"), new AppSettingsData { LlmUrl = "", LlmModel = "ada-model", TtsVoice = "bm_george", ModelAvatar = "" });
        Profiles.Create(_dir, "max", new AppSettingsData { LlmUrl = "", ModelAvatar = "" });
        _chat.EnqueueText("Ada, your turn.");   // neon names ada, so she answers next
        _chat.EnqueueText("never shown");       // ada's: her server fails before it
        _chat.EnqueueText("Carrying on.");
        _chat.EnqueueText("Still ", "here.");
        _chat.BeforeUpdateOf = (request, _, _) =>
            SystemText(_chat.Requests[request]).Contains(AdaMarker, StringComparison.Ordinal) ? throw new HttpRequestException("ada's server is down") : Task.CompletedTask;
        EscDuringRequest(4);
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(4, _chat.Requests.Count);
        Assert.Contains(AdaMarker, SystemText(_chat.Requests[1]));
        Assert.Contains("  · " + BotChat.FailedNotice("ada") + "\n", output);
        foreach (var request in _chat.Requests.Skip(2))
        {
            Assert.DoesNotContain(AdaMarker, SystemText(request));
            Assert.Matches("in a group chat with (neon|max) and the user", SystemText(request));
        }

        Assert.DoesNotContain(BotChat.TooFewLeftError, output);
    }

    /// <summary>Single, a failed reply still ends the chat (2026-10-10): every bot is on the one server, so the next would fail too.</summary>
    [Fact]
    public async Task BotChat_Single_AFailedReply_EndsTheChat()
    {
        BotChatFixture();
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("never shown");
        _chat.BeforeUpdateOf = (request, _, _) => request == 1 ? throw new HttpRequestException("the server is down") : Task.CompletedTask;
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(2, _chat.Requests.Count);
        Assert.DoesNotContain(BotChat.FailedNotice("ada"), output);
        Assert.Contains(BotChat.StoppedNotice(1), output);
    }

    /// <summary>Single (the default): ada's own LLM settings are never read, as before the setting.</summary>
    [Fact]
    public async Task BotChat_Single_NeverReachesABotsOwnServer()
    {
        BotChatFixture();
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");
        _chat.EnqueueText("never");
        EscDuringRequest(3);
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.DoesNotContain(_endpoints, e => e.BaseUrl.Host == "ada-only-server");
        Assert.DoesNotContain("model=ada-only-model", output);
    }

    /// <summary>
    /// The bots' skills (2026-09-27, the user's ask; Botchat limited skills alone since 2026-10-27, when Botchat skills enabled
    /// went): every bot sees the ticked skills among the main chat's — the starting profile's and the global ones — never its own
    /// profile's, even ticked by name, and is offered load_skill alone; the skill loads mid-reply.
    /// </summary>
    [Fact]
    public async Task BotChat_LimitedSkills_EveryBotSeesTheStartersAndTheGlobalSkills_NotItsOwn_WithLoadSkillAlone()
    {
        BotChatFixture();
        _settings.Update(d => d.BotChatLimitedSkills = ["haiku", "limerick", "ada-only-skill"]);   // the bot's own, ticked, still never read
        PutSkill(ProfileSkills, "haiku");
        PutSkill(GlobalSkills, "limerick", "Writes limericks.");
        PutSkill(Path.Combine(ProfileDir("ada"), SkillRoots.DirectoryName), "ada-only-skill", "Never listed.");
        _chat.Enqueue(FakeChatClient.Call("c1", LoadSkillTool.ToolName, new Dictionary<string, object?> { ["name"] = "haiku" }));
        _chat.EnqueueText("A haiku, then.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.EnqueueText("Neon ", "again");
        EscDuringRequest(4);
        PushLine("/botchat poems");
        PushLine("/exit");

        await RunAsync();

        Assert.Equal(4, _chat.Requests.Count);
        foreach (int i in new[] { 0, 2 })
        {
            Assert.Equal([LoadSkillTool.ToolName], _chat.Options[i]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToArray());
            string system = SystemText(_chat.Requests[i]);
            Assert.Contains(SkillsPrompt.LoadOnlyDirective, system);
            Assert.Contains("<name>haiku</name>", system);
            Assert.Contains("<name>limerick</name>", system);
            Assert.DoesNotContain("ada-only-skill", system);
            Assert.DoesNotContain(SkillEditorTool.ToolName, system);
        }

        // The skill's body came back to the bot that asked for it.
        Assert.Contains(_chat.Requests[1].SelectMany(m => m.Contents).OfType<FunctionResultContent>(), r => (r.Result?.ToString() ?? "").Contains("Five, seven, five.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BotChat_SkillsOff_TheDefault_NoToolAndNoSkillsBlock_WithSkillsInstalled()
    {
        BotChatFixture();
        PutSkill(ProfileSkills, "haiku");
        _chat.EnqueueText("One.");
        _chat.EnqueueText("never");
        EscDuringRequest(2);
        PushLine("/botchat poems");
        PushLine("/exit");

        await RunAsync();

        Assert.True(_chat.Options[0]?.Tools is null or { Count: 0 });
        Assert.DoesNotContain(SkillsPrompt.LoadOnlyDirective, SystemText(_chat.Requests[0]));
        Assert.DoesNotContain("<name>haiku</name>", SystemText(_chat.Requests[0]));
    }
}
