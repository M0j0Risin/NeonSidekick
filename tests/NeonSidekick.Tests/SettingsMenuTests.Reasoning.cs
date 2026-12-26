using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The reasoning pickers over the model's own levels (2026-12-25): the rows, the cursor, what a pick saves, a typed word it lacks.</summary>
public partial class SettingsMenuTests
{
    private static readonly ReasoningChoices Qwen4 = new TemplateEfforts(["low", "high", "xhigh"], ["medium"]).Choices()!.Named("Qwen4 35B A3B");

    [Fact]
    public async Task Reasoning_ListsTheModelsRowsAlone_OpeningOnTheOneInForce()
    {
        _settings.Update(d => d.LlmReasoning = "medium");
        _menu.ReasoningChoicesOf = (_, _) => Qwen4;
        Push(Keys.Down, Keys.Enter);   // medium is in force as high: the row under it is xhigh

        Assert.True(await _menu.PickReasoningAsync("", "medium", CancellationToken.None));

        Assert.Equal("xhigh", _settings.Current.LlmReasoning);
        Assert.DoesNotContain(ReasoningLevel.Describe("medium"), Output);
        Assert.Contains(ReasoningLevel.Describe("xhigh"), Output);
    }

    [Fact]
    public async Task Reasoning_TheRowInForce_KeepsTheSavedLevel_ForTheNextModel()
    {
        _settings.Update(d => d.LlmReasoning = "high");
        _menu.ReasoningChoicesOf = (_, _) => ReasoningChoices.OnOff;
        Push(Keys.Enter);

        await _menu.PickReasoningAsync("", "high", CancellationToken.None);

        Assert.Equal("high", _settings.Current.LlmReasoning);
    }

    [Fact]
    public async Task Reasoning_ATypedWordTheModelLacks_IsAnErrorNamingItsChoices()
    {
        _settings.Update(d => d.LlmReasoning = "low");
        _menu.ReasoningChoicesOf = (_, _) => Qwen4;

        Assert.False(await _menu.PickReasoningAsync("medium", "low", CancellationToken.None));

        Assert.Contains("  ✗ Qwen4 35B A3B takes none, low, high or xhigh.", Output);
        Assert.Equal("low", _settings.Current.LlmReasoning);
    }
}
