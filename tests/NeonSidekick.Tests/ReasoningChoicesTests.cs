using System.Net;
using Microsoft.Extensions.AI;
using NeonSidekick.Advisors;
using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.Gemini;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.Llm.OpenAIPlatform;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The reasoning levels a model really has (2026-12-25, the user's ask: "an honest picker"): from llama.cpp's <c>/props</c>, from vLLM's and SGLang's
/// <c>/tokenize</c>, and from the hosted rules; what a pick saves; and the embedded models' file.
/// </summary>
public class ReasoningChoicesTests
{
    private static string Props(string levels, string rejected, string template) =>
        "{\"chat_template\":\"" + template + "\",\"chat_template_caps\":{\"reasoning_effort_levels\":[" + levels + "],\"reasoning_effort_rejected\":[" + rejected + "]}}";

    private static string Words(ReasoningChoices? choices) => choices is null ? "?" : string.Join(' ', choices.Rows.Select(r => r.Word));

    /// <summary>What llama.cpp b13146's level probe says of the real templates (replayed 2026-12-25), and the choices it makes.</summary>
    [Theory]
    [InlineData("", "", "{% if enable_thinking %}", "none on")]                                                                    // Gemma 4, Qwen3.6
    [InlineData("\"low\",\"medium\",\"xhigh\"", "", "enable_thinking reasoning_effort", "none low medium xhigh")]                  // Qwen3.8
    [InlineData("\"low\",\"high\",\"xhigh\"", "\"minimal\",\"medium\",\"max\"", "enable_thinking", "none low high xhigh")]         // Qwen4
    [InlineData("\"minimal\",\"low\",\"medium\",\"high\",\"max\"", "", "reasoning_effort", "none low medium high xhigh")]          // Inkling 2 Mini: max is xhigh
    [InlineData("\"low\",\"medium\",\"high\",\"xhigh\"", "", "reasoning_effort", "none low medium high xhigh")]                    // Muse Glimmer
    [InlineData("", "", "{{ messages }}", "none")]                                                                                  // never mentions thinking
    [InlineData("", "", "<think>", "?")]                                                                                            // thinks, with no switch the app knows
    public void LlamaCpp_TheChoices_AreWhatTheTemplateTakes(string levels, string rejected, string template, string expected) =>
        Assert.Equal(expected, Words(TemplateEfforts.Parse(Props(levels, rejected, template))!.Choices()));

    [Fact]
    public void LlamaCpp_WithNoTemplateText_AndNoLevels_IsNotKnown() =>
        Assert.Null(TemplateEfforts.Parse("""{"chat_template_caps":{"reasoning_effort_levels":[]}}""")!.Choices());

    /// <summary>The picker, the icon and the request agree: every saved level goes out as the row it is in force as.</summary>
    [Fact]
    public void TheRowInForce_IsTheLevelSent()
    {
        foreach (var facts in (TemplateEfforts[])[new(["low", "medium", "xhigh"], []), new(["low", "high", "xhigh"], ["medium"]), new(["max", "low"], [])])
        {
            foreach (var effort in (ReasoningEffort[])[ReasoningEffort.Low, ReasoningEffort.Medium, ReasoningEffort.High, ReasoningEffort.ExtraHigh])
            {
                Assert.Equal(TemplateEfforts.Word(facts.Snap(effort)), facts.Choices()!.InForce(ReasoningLevel.Name(effort)).Word);
            }
        }

        Assert.Equal(ReasoningEffort.ExtraHigh, new TemplateEfforts(["low", "medium", "xhigh"], []).Snap(ReasoningEffort.High));   // neither listed nor rejected: Qwen3.8's high
        Assert.Equal(ReasoningEffort.None, new TemplateEfforts([], [], TemplateThinking.Never).Snap(ReasoningEffort.High));       // a model that never thinks is sent none
    }

    [Fact]
    public void Hosted_TheChoices_AreTheRulesTheRequestsGoBy()
    {
        Assert.Equal("none", Words(ReasoningChoices.Of(OpenAIModelRules.For("gpt-4.1"))));
        Assert.Equal("minimal low medium high", Words(ReasoningChoices.Of(OpenAIModelRules.For("gpt-5"))));
        Assert.Equal("low medium high xhigh", Words(ReasoningChoices.Of(ClaudeModelRules.For("claude-opus-5-5"))));
        foreach (string id in (string[])["gpt-5", "gpt-5.2", "o3", "gpt-4.1"])
        {
            var rules = OpenAIModelRules.For(id);
            Assert.All(ReasoningLevel.Levels, level =>
            {
                Assert.True(ReasoningLevel.TryParse(level, out var effort));
                Assert.Equal(rules.EffortWord(effort) ?? "none", ReasoningChoices.Of(rules).InForce(level).Word);
            });
        }

        Assert.NotNull(ReasoningChoices.ForHosted(GeminiEndpointUrl, "gemini-2.5-flash", null));
        Assert.Null(ReasoningChoices.OfOpenRouter(null));                                          // its list said nothing: not known
        Assert.Null(ReasoningChoices.ForHosted(new Uri("http://127.0.0.1:1234/v1"), "llama", null));   // a server the app doesn't recognize
    }

    private static Uri GeminiEndpointUrl => HostedProviders.All.First(p => p.Wire == HostedWire.Gemini).BaseUrl;

    /// <summary>The row in force keeps the level saved, so a level survives a visit to a model without it; another row saves its own.</summary>
    [Fact]
    public void APick_KeepsTheSavedLevel_WhenItsRowIsInForce()
    {
        var gemma = ReasoningChoices.OnOff;
        Assert.Equal("on", gemma.InForce("medium").Word);
        Assert.Equal("high", gemma.LevelFor(gemma.Rows[1], "high"));
        Assert.Equal("medium", gemma.LevelFor(gemma.Rows[1], "none"));
        Assert.Equal("none", gemma.LevelFor(gemma.Rows[0], "xhigh"));
        Assert.Equal((0, 1), (gemma.CursorOf("none"), gemma.CursorOf("low")));

        var gpt5 = ReasoningChoices.Of(OpenAIModelRules.For("gpt-5"));
        Assert.Equal("none", gpt5.Rows[0].Saves);   // minimal, where none leads there
        var both = ReasoningChoices.From(e => e switch { ReasoningEffort.None => null, ReasoningEffort.Low => "minimal", _ => "high" });
        Assert.Equal(["none", "low", "high"], both.Rows.Select(r => r.Saves));   // minimal beside a real none

        Assert.Equal(ReasoningLevel.Default, ReasoningChoices.All.InForce("nonsense").Word);
        Assert.Equal("Qwen4 35B A3B takes none, low, high or xhigh.", ReasoningChoices.From(e => e switch
        {
            ReasoningEffort.None => null,
            ReasoningEffort.Low => "low",
            ReasoningEffort.ExtraHigh => "xhigh",
            _ => "high",
        }).Named("Qwen4 35B A3B").TypedError);
        Assert.Equal("none or on", gemma.Words);
        Assert.Equal("on", gemma.Find(" ON ")!.Word);
        Assert.Null(gemma.Find("medium"));
    }

    /// <summary>The sampling's mode goes by the level in force: a model that can't stop thinking thinks under <c>none</c>, one that never thinks doesn't under <c>high</c>.</summary>
    [Fact]
    public void EffortInForce_SaysWhetherTheModelThinks()
    {
        Assert.Equal(ReasoningEffort.Low, ReasoningChoices.Of(OpenAIModelRules.For("gpt-5")).EffortInForce(ReasoningEffort.None));
        Assert.Equal(ReasoningEffort.None, ReasoningChoices.NoneOnly.EffortInForce(ReasoningEffort.High));
        Assert.Equal(ReasoningEffort.High, ReasoningChoices.OnOff.EffortInForce(ReasoningEffort.High));
        Assert.Null(ReasoningChoices.All.EffortInForce(null));
    }

    /// <summary>An advisor's icon and a reflection's row name the level in force on their own model.</summary>
    [Fact]
    public void AnAdvisor_AndAReflection_NameTheLevelInForce()
    {
        var saved = new AppSettingsData { LlmUrl = "embedded", LlmModel = "gemma-4-e2b", LlmReasoning = "high" };
        Assert.Equal("on", AdvisorServer.Of(saved, choices: _ => ReasoningChoices.OnOff).Reasoning);
        Assert.Equal("high", AdvisorServer.Of(saved, choices: _ => null).Reasoning);
        Assert.Equal("ada's: on", ReflectionProfile.ReasoningNote("ada", saved, ReasoningChoices.OnOff));
    }

    /// <summary>A model that always thinks keeps the Thinking values under <c>none</c>; one that never does takes No thinking's under <c>high</c>.</summary>
    [Fact]
    public async Task TheSampling_GoesByTheLevelInForce()
    {
        var sampling = new LlmSampling { Temperature = 0.9, WhenNoThinking = new LlmSampling { Temperature = 0.1 } };
        async Task<float?> SentAsync(ReasoningChoices? choices, ReasoningEffort effort)
        {
            var client = new FakeChatClient { ReasoningChoices = choices }.EnqueueText("ok");
            var assistant = new Assistant(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)), reasoning: effort) { Sampling = sampling };
            await foreach (var _ in assistant.RunTurnAsync("go"))
            {
            }

            return client.Options[0]!.Temperature;
        }

        Assert.Equal(0.9f, await SentAsync(ReasoningChoices.Of(OpenAIModelRules.For("gpt-5")), ReasoningEffort.None));
        Assert.Equal(0.1f, await SentAsync(ReasoningChoices.NoneOnly, ReasoningEffort.High));
        Assert.Equal(0.1f, await SentAsync(null, ReasoningEffort.None));
    }

    // ── vLLM and SGLang, by /tokenize ───────────────────────────────────────

    private static TokenizedEfforts.Answer Said(params int[] tokens) =>
        TokenizedEfforts.Read(new NativeRequest.NativeReply("{\"tokens\":[" + string.Join(',', tokens) + "],\"count\":" + tokens.Length + "}", 200, null));

    private static readonly TokenizedEfforts.Answer Refused = TokenizedEfforts.Read(new NativeRequest.NativeReply(null, 400, null));

    /// <summary>The user's servers' answers (2026-12-25), the token ids shortened: Qwen3.8 on SGLang refuses <c>high</c>; Qwen3.6 on vLLM renders every level alike.</summary>
    [Fact]
    public void Tokenized_TheLiveAnswers_MakeTheChoices()
    {
        var sglang = TokenizedEfforts.Efforts(Said(1, 5), Said(1, 2), null, Said(1, 5), [Said(1, 3), Said(1, 4), Refused, Said(1, 5)])!;
        Assert.Equal("none low medium xhigh", Words(sglang.Choices()));
        Assert.Equal(ReasoningEffort.ExtraHigh, sglang.Snap(ReasoningEffort.High));
        Assert.False(sglang.OffWithoutWord || sglang.OnNeedsSwitch);

        var vllm = TokenizedEfforts.Efforts(Said(1, 5), Said(1, 2), null, Said(1, 5), [Said(1, 5), Said(1, 5), Said(1, 5), Said(1, 5)])!;
        Assert.Equal("none on", Words(vllm.Choices()));
    }

    /// <summary>Gemma 4's template (untested on either server): thinking off by default, so a level needs the switch and is asked with it; a template refusing the word <c>none</c> goes off without it.</summary>
    [Fact]
    public void Tokenized_OffByDefault_NeedsTheSwitch_AndARefusedNone_GoesWithoutTheWord()
    {
        var gemma = TokenizedEfforts.Efforts(Said(1), Said(1), null, Said(1, 9), [Said(1, 9), Said(1, 9), Said(1, 9), Said(1, 9)])!;
        Assert.Equal("none on", Words(gemma.Choices()));
        Assert.True(gemma.OnNeedsSwitch);
        Assert.Null(gemma.OffIs);   // off is the plain prompt, and still off

        var qwen4 = TokenizedEfforts.Efforts(Said(1, 5), Refused, Said(1, 2), Said(1, 5), [Said(1, 3), Refused, Said(1, 4), Said(1, 5)])!;
        Assert.True(qwen4.OffWithoutWord);
        Assert.Equal("none low high xhigh", Words(qwen4.Choices()));
    }

    [Fact]
    public void Tokenized_WhatCantBeTold_IsNotKnown()
    {
        Assert.Null(TokenizedEfforts.Efforts(Said(1), Said(1), null, Said(1), [Said(1), Said(1), Said(1), Said(1)]));            // off included: never thinks, or always
        Assert.Null(TokenizedEfforts.Efforts(Refused, Said(1), null, Said(1), [Said(1), Said(1), Said(1), Said(1)]));            // the plain request refused
        var silent = TokenizedEfforts.Read(new NativeRequest.NativeReply(null, null, null));
        Assert.Null(TokenizedEfforts.Efforts(Said(1, 5), Said(1), null, Said(1, 5), [Said(1, 3), silent, Said(1, 4), Said(1, 5)]));   // one unanswered
        Assert.Null(TokenizedEfforts.Efforts(Said(1), Said(1), null, silent, [Said(1, 3), Said(1, 4), Said(1, 5), Said(1, 6)]));      // whether the switch is needed (2026-12-26)
        Assert.Null(TokenizedEfforts.Efforts(Said(1), Said(1), null, Said(1, 9), [Said(1), Said(1), Said(1), Said(1)]));              // every level still off, the switch beside it
        Assert.Null(TokenizedEfforts.Efforts(Said(1), Said(1), null, Said(1), [Said(1), Said(1), Said(1), Refused]));               // one refused beside them says no more (the last-10 review's #96)
    }

    /// <summary>Thinking that can't be switched off (2026-12-26, the review's #7): off renders as on and as a level do, so none is that level in the picker and on the wire.</summary>
    [Fact]
    public void Tokenized_ThinkingThatCantBeSwitchedOff_HasNoNone()
    {
        var efforts = TokenizedEfforts.Efforts(Said(1, 4), Said(1, 4), null, Said(1, 4), [Said(1, 3), Said(1, 4), Said(1, 5), Said(1, 5)])!;
        Assert.Equal("low medium xhigh", Words(efforts.Choices()));
        Assert.Equal("medium", efforts.Choices()!.InForce("none").Word);
        Assert.Equal(ReasoningEffort.Medium, efforts.Snap(ReasoningEffort.None));

        // Off the same as the plain prompt alone proves nothing: this one doesn't think unless told to.
        var plain = TokenizedEfforts.Efforts(Said(1), Said(1), null, Said(1, 4), [Said(1, 3), Said(1, 4), Said(1, 5), Said(1, 5)])!;
        Assert.Equal("none low medium xhigh", Words(plain.Choices()));
        Assert.Equal(ReasoningEffort.None, plain.Snap(ReasoningEffort.None));
    }

    // ── The embedded models' file ───────────────────────────────────────────

    /// <summary>
    /// A file another program holds is no empty one (2026-12-26, the review's #8): a load meanwhile leaves it alone, its levels are there all the same,
    /// and the next load, though it says nothing new, puts both in.
    /// </summary>
    [Fact]
    public void EmbeddedLevels_AHeldFile_IsNeverWrittenOver_AndTheNextLoadSaves()
    {
        string home = Path.Combine(Path.GetTempPath(), "neon-levels-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (first, second) = (EmbeddedModelCatalog.Models[0], EmbeddedModelCatalog.Models[1]);
            string path = EmbeddedReasoningLevels.PathFor(home);
            new EmbeddedReasoningLevels(home).Save(first, new TemplateEfforts(["low", "high"], [], TemplateThinking.Switch));
            string before = File.ReadAllText(path);

            var levels = new EmbeddedReasoningLevels(home);
            var facts = new TemplateEfforts([], [], TemplateThinking.Switch);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.False(levels.Loaded(first));   // can't be told now
                levels.Save(second, facts);
                Assert.True(levels.Loaded(second));
            }

            Assert.Equal(before, File.ReadAllText(path));

            levels.Save(second, facts);
            Assert.True(levels.Loaded(first));
            var read = new EmbeddedReasoningLevels(home);
            Assert.Equal("none low high", Words(read.Get(first)!.Choices()));
            Assert.Equal("none on", Words(read.Get(second)!.Choices()));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }

    [Fact]
    public void EmbeddedLevels_RoundTrip_AcrossCopies_AndAreForgotten()
    {
        string home = Path.Combine(Path.GetTempPath(), "neon-levels-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (first, second) = (EmbeddedModelCatalog.Models[0], EmbeddedModelCatalog.Models[1]);
            var one = new EmbeddedReasoningLevels(home);
            var two = new EmbeddedReasoningLevels(home);   // a second copy of the app, or another profile
            Assert.False(two.Loaded(first));
            one.Save(first, new TemplateEfforts(["low", "high"], ["medium"], TemplateThinking.Switch));
            two.Save(second, null);                        // an older llama.cpp said nothing: loaded, not known

            var read = new EmbeddedReasoningLevels(home);
            Assert.True(read.Loaded(first) && read.Loaded(second));
            Assert.Equal("none low high", Words(read.Get(first)!.Choices()));
            Assert.Null(read.Get(second));

            var changed = first with { Model = first.Model with { Sha256 = new string('a', 64) } };
            Assert.False(read.Loaded(changed));            // other weights are learned afresh
            read.Save(changed, new TemplateEfforts([], [], TemplateThinking.Switch));
            Assert.False(new EmbeddedReasoningLevels(home).Loaded(first));   // and replace the old

            read.Forget(first.Id);
            Assert.False(new EmbeddedReasoningLevels(home).Loaded(changed));
            Assert.True(new EmbeddedReasoningLevels(home).Loaded(second));

            File.WriteAllText(EmbeddedReasoningLevels.PathFor(home), "{ damaged");
            var damaged = new EmbeddedReasoningLevels(home);
            Assert.False(damaged.Loaded(second));
            damaged.Save(second, null);
            Assert.True(new EmbeddedReasoningLevels(home).Loaded(second));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }
}
