using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Skills;

namespace NeonSidekick.Tests;

public class ReflectionReasoningTests
{
    [Fact]
    public void Names_ArePinned_InMenuOrder_ProfileTheDefault()
    {
        // profile-default and the profile's level as the default until later on 2026-09-19 (the user's call: none, and the shorter word);
        // profile again from 2026-11-30 (the user's ask).
        Assert.Equal(new[] { "profile", "none", "low", "medium", "high", "xhigh" }, ReflectionReasoning.Names);
        Assert.Equal("profile", ReflectionReasoning.Default);
        Assert.Equal("profile", ReflectionReasoning.Profile);
        Assert.Equal(ReflectionReasoning.Default, new AppSettingsData().ReflectionReasoning);
        Assert.Equal(ReasoningLevel.Levels, ReflectionReasoning.Names.Skip(1));
    }

    [Theory]
    [InlineData("profile", null)]
    [InlineData("  Profile ", null)]
    [InlineData("none", ReasoningEffort.None)]
    [InlineData("low", ReasoningEffort.Low)]
    [InlineData("medium", ReasoningEffort.Medium)]
    [InlineData("HIGH", ReasoningEffort.High)]
    [InlineData("xhigh", ReasoningEffort.ExtraHigh)]
    public void TryParse_TrimsAndIgnoresCase_NullForTheProfilesLevel(string text, ReasoningEffort? expected)
    {
        Assert.True(ReflectionReasoning.TryParse(text, out var effort));
        Assert.Equal(expected, effort);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("default")]
    [InlineData("extra-high")]
    public void TryParse_RejectsAnythingElse(string? text)
    {
        Assert.False(ReflectionReasoning.TryParse(text, out var effort));
        Assert.Null(effort);
    }

    [Fact]
    public void EveryWord_HasAHint()
    {
        Assert.Equal("the profile's LLM reasoning level, or Profile's when one is set", ReflectionReasoning.Describe("profile"));   // the Reflection › Profile's since 2026-12-11
        Assert.Equal("thinking off", ReflectionReasoning.Describe("none"));
        Assert.Equal("maximum thinking, slowest", ReflectionReasoning.Describe("xhigh"));
        Assert.Equal("", ReflectionReasoning.Describe("default"));
        Assert.All(ReflectionReasoning.Names, n => Assert.NotEqual("", ReflectionReasoning.Describe(n)));
    }

    [Fact]
    public void Resolve_TheProfilesLevelUnderTheDefault_TheWordOtherwise()
    {
        Assert.Equal(ReasoningEffort.None, ReflectionReasoning.Resolve(new AppSettingsData()));   // a fresh profile's own level is none
        Assert.Equal(ReasoningEffort.High, ReflectionReasoning.Resolve(new AppSettingsData { LlmReasoning = "high" }));   // the default follows the profile's level (2026-11-30)
        Assert.Equal(ReasoningEffort.High, ReflectionReasoning.Resolve(new AppSettingsData { LlmReasoning = "high", ReflectionReasoning = "profile" }));
        Assert.Equal(ReasoningEffort.Low, ReflectionReasoning.Resolve(new AppSettingsData { LlmReasoning = "high", ReflectionReasoning = "low" }));
        Assert.Equal(ReasoningEffort.ExtraHigh, ReflectionReasoning.Resolve(new AppSettingsData { ReflectionReasoning = "xhigh" }));
    }

    [Fact]
    public void Resolve_UnknownSavedValue_WarnsAndUsesTheProfilesLevel()
    {
        var warnings = new List<DiagnosticEvent>();
        Action<DiagnosticEvent> capture = e => { if (e.Category == SkillCatalog.Category && e.Level == DiagnosticLevel.Warning) warnings.Add(e); };
        DiagnosticLog.Emitted += capture;
        try
        {
            Assert.Equal(ReasoningEffort.Medium, ReflectionReasoning.Resolve(new AppSettingsData { LlmReasoning = "medium", ReflectionReasoning = "lots" }));
        }
        finally
        {
            DiagnosticLog.Emitted -= capture;
        }

        var warning = Assert.Single(warnings);
        Assert.Equal("ReflectionReasoning='lots' is not one of profile, none, low, medium, high, xhigh. Using profile.", warning.Message);
    }
}
