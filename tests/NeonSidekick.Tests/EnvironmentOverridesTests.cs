using NeonSidekick.Settings;
using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

public class EnvironmentOverridesTests
{
    private static EnvironmentOverrides With(params (string Name, string? Value)[] pairs)
    {
        var map = pairs.ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
        return new EnvironmentOverrides(name => map.TryGetValue(name, out var v) ? v : null);
    }

    [Fact]
    public void Empty_SeesNothing()
    {
        Assert.Null(EnvironmentOverrides.Empty.LlmUrl);
        Assert.Empty(EnvironmentOverrides.Empty.ActiveVariables());
    }

    [Fact]
    public void ApplyTo_VariableOutranksSavedSetting()
    {
        var saved = new AppSettingsData { LlmUrl = "http://saved:1234/v1", LlmModel = "saved-model" };
        var env = With((EnvironmentOverrides.LlmUrlVariable, "http://env:8000/v1"));

        var effective = env.ApplyTo(saved);

        Assert.Equal("http://env:8000/v1", effective.LlmUrl);
        Assert.Equal("saved-model", effective.LlmModel);
        Assert.Equal("http://saved:1234/v1", saved.LlmUrl); // input untouched
    }

    [Fact]
    public void ApplyTo_CoversEveryOverridableField()
    {
        var env = With(
            (EnvironmentOverrides.LlmUrlVariable, "u"),
            (EnvironmentOverrides.LlmModelVariable, "m"),
            (EnvironmentOverrides.LlmApiKeyVariable, "k"),
            (EnvironmentOverrides.RequestTimeoutVariable, "10"),
            (EnvironmentOverrides.TurnTimeoutVariable, "20.5"),
            (EnvironmentOverrides.TtsUrlVariable, "t"),
            (EnvironmentOverrides.TtsVoiceVariable, "v"),
            (EnvironmentOverrides.TtsSpeedVariable, "1.5"),
            (EnvironmentOverrides.WhisperModelVariable, "ggml-tiny.en.bin"),
            (EnvironmentOverrides.LlmReasoningVariable, " High "),
            (EnvironmentOverrides.TtsVoice2Variable, " af_sky "),
            (EnvironmentOverrides.TtsMixVariable, "70"),
            (EnvironmentOverrides.InterruptEchoVariable, "80"),
            (EnvironmentOverrides.InterruptConfirmVariable, "600"),
            (EnvironmentOverrides.LlmContextVariable, "32768"),
            (EnvironmentOverrides.SearxngUrlVariable, " http://box:8080 "),
            (EnvironmentOverrides.CommandPolicyVariable, " YOLO "),
            (EnvironmentOverrides.ShellPoliceVariable, " OFF "),
            (EnvironmentOverrides.ShellNativeVariable, "no"),
            (EnvironmentOverrides.ObsidianVaultVariable, @" D:\Notes "),
            (EnvironmentOverrides.ComfyUrlVariable, " http://gpu-box:8188 "),
            (EnvironmentOverrides.ClaudeCodeExeVariable, @" D:\bin\claude.exe "),
            (EnvironmentOverrides.ClaudeCodePermissionsVariable, " Read-Write "),
            (EnvironmentOverrides.AnthropicApiVariable, " on "),
            (EnvironmentOverrides.AnthropicApiKeyVariable, " sk-ant-env "),
            (EnvironmentOverrides.LlmSamplingVariable, " {\"temperature\":0.3} "),
            (EnvironmentOverrides.HomeAssistantUrlVariable, " http://localhost:8123 "),
            (EnvironmentOverrides.HomeAssistantTokenVariable, " ha-token "),
            (EnvironmentOverrides.EmbeddedBackendVariable, OperatingSystem.IsMacOS() ? " Metal " : " Vulkan "),   // each machine's own names (2026-10-07)
            (EnvironmentOverrides.EmbeddedContextVariable, "16384"),
            (EnvironmentOverrides.ClaudeCodeServerVariable, " ON "),
            (EnvironmentOverrides.DockerPipeVariable, " npipe:////./pipe/dockerDesktopLinuxEngine "),
            (EnvironmentOverrides.OpenAIApiVariable, " Yes "),
            (EnvironmentOverrides.OpenAIApiKeyVariable, " sk-openai-env "),
            (EnvironmentOverrides.YouTubeApiKeyVariable, " AIza-yt-env "),
            (EnvironmentOverrides.AdvisorsVariable, " on "),
            (EnvironmentOverrides.BraveApiKeyVariable, " BSA-env "),
            (EnvironmentOverrides.PrivateVariable, " Yes "),   // 2026-11-25, the private-conversations plan
            (EnvironmentOverrides.ShellIsolationVariable, "on"),   // 2026-11-30, the shell sandboxing plan: read only where a backend exists
            (EnvironmentOverrides.ShellWatchVariable, "on"),
            (EnvironmentOverrides.HuggingFaceKeyVariable, " hf_env "),   // 2026-12-05
            (EnvironmentOverrides.GeminiApiVariable, " on "),   // 2026-12-11, the hosted-providers plan
            (EnvironmentOverrides.GeminiApiKeyVariable, " gm-env "),
            (EnvironmentOverrides.OpenRouterApiVariable, "off"),
            (EnvironmentOverrides.OpenRouterApiKeyVariable, " sk-or-env "));

        var e = env.ApplyTo(new AppSettingsData());

        Assert.Equal("u", e.LlmUrl);
        Assert.Equal("m", e.LlmModel);
        Assert.Equal("k", e.LlmApiKey);
        Assert.Equal(10, e.LlmRequestTimeoutSeconds);
        Assert.Equal(20.5, e.LlmTurnTimeoutSeconds);
        Assert.Equal("t", e.TtsHttpUrl);
        Assert.Equal("v", e.TtsVoice);
        Assert.Equal(1.5, e.TtsSpeed);
        Assert.Equal("ggml-tiny.en.bin", e.SttWhisperModel);
        Assert.Equal("high", e.LlmReasoning);   // normalised to the wire word
        Assert.Equal("af_sky", e.TtsVoice2);   // trimmed
        Assert.Equal(70, e.TtsVoiceMix);
        Assert.Equal(80, e.SttInterruptEchoGuard);
        Assert.Equal(600, e.SttInterruptConfirmMs);
        Assert.Equal(32_768, e.LlmContextLength);
        Assert.Equal("http://box:8080", e.WebSearxngUrl);   // trimmed
        Assert.Equal("yolo", e.ShellCommandPolicy);   // normalised to the saved word (2026-09-21)
        Assert.Equal(@"D:\Notes", e.ObsidianVault);   // trimmed (2026-09-22)
        Assert.Equal("http://gpu-box:8188", e.ComfyUrl);   // trimmed (2026-09-24)
        Assert.False(e.ShellPolice);   // any case, trimmed (2026-09-26)
        Assert.False(e.ShellPreferNative);   // the police's switch words (later on 2026-09-26)
        Assert.Equal(@"D:\bin\claude.exe", e.ClaudeCodeExecutable);   // trimmed (2026-09-27)
        Assert.Equal("read-write", e.ClaudeCodePermissions);   // normalised to the saved word (2026-09-27)
        Assert.True(e.AnthropicApi);   // a switch word (2026-09-27)
        Assert.Equal("sk-ant-env", e.AnthropicApiKey);   // trimmed (2026-09-27)
        Assert.Equal(0.3, e.LlmSampling!["*"].Temperature);   // laid over every model (2026-09-28)
        Assert.Equal("http://localhost:8123", e.HomeAssistantUrl);   // trimmed (2026-09-28)
        Assert.Equal("ha-token", e.HomeAssistantToken);   // trimmed (2026-09-28)
        Assert.Equal(OperatingSystem.IsMacOS() ? "metal" : "vulkan", e.EmbeddedBackend);   // any case, trimmed, the saved word (2026-09-29)
        Assert.Equal(16_384, e.EmbeddedContextSize);   // (2026-09-29)
        Assert.True(e.ClaudeCodeServer);   // a switch word, any case, trimmed (2026-09-30)
        Assert.Equal("npipe:////./pipe/dockerDesktopLinuxEngine", e.DockerEnginePipe);   // trimmed, kept as given; the pipe's bare name is read where it is used (2026-10-02)
        Assert.True(e.OpenAIApi);   // a switch word (2026-10-03)
        Assert.Equal("sk-openai-env", e.OpenAIApiKey);   // trimmed (2026-10-03)
        Assert.Equal("AIza-yt-env", e.YouTubeApiKey);   // trimmed (2026-10-05)
        Assert.Equal("BSA-env", e.WebMetasearchBraveApiKey);   // trimmed (2026-11-07)
        Assert.Equal("hf_env", e.HuggingFaceApiKey);   // trimmed (2026-12-05)
        Assert.Equal(new HostedApiEntry(true, "gm-env"), HostedApis.Get(e.HostedApis, "gemini"));   // a switch word and a trimmed key (2026-12-11)
        Assert.Equal(new HostedApiEntry(false, "sk-or-env"), HostedApis.Get(e.HostedApis, "openrouter"));
        Assert.True(e.Advisors);   // a switch word (2026-10-10)
        Assert.True(e.PrivateAtStart);   // a switch word (2026-11-25)
        bool watchHere = Shell.ShellBackends.Here.HasFlag(Shell.ShellBackends.Watch);
        bool isolationHere = Shell.ShellBackends.Here.HasFlag(Shell.ShellBackends.Isolation);
        Assert.Equal(watchHere, e.ShellPoliceWatch);
        Assert.Equal(isolationHere, e.ShellIsolation);
        // Everything but HOME and PROFILE, less the shell switches this machine has no backend for (2026-11-30).
        Assert.Equal(EnvironmentOverrides.AllVariables.Length - 2 - (watchHere ? 0 : 1) - (isolationHere ? 0 : 1), env.ActiveVariables().Count);
    }

    /// <summary>A Mac (2026-11-30): the watch's switch is never read or listed there, isolation's is; a system with neither reads neither.</summary>
    [Fact]
    public void TheShellSwitches_FollowTheBackends()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [EnvironmentOverrides.ShellIsolationVariable] = "on",
            [EnvironmentOverrides.ShellWatchVariable] = "on",
        };
        var mac = new EnvironmentOverrides(name => values.GetValueOrDefault(name)) { Backends = Shell.ShellBackends.Isolation };
        Assert.Null(mac.ShellWatch);
        Assert.True(mac.ShellIsolation);
        Assert.Equal([EnvironmentOverrides.ShellIsolationVariable], mac.ActiveVariables());
        Assert.False(mac.ApplyTo(new AppSettingsData()).ShellPoliceWatch);

        var none = new EnvironmentOverrides(name => values.GetValueOrDefault(name)) { Backends = Shell.ShellBackends.None };
        Assert.Empty(none.ActiveVariables());
        Assert.False(none.ApplyTo(new AppSettingsData()).ShellIsolation);

        var windows = new EnvironmentOverrides(name => values.GetValueOrDefault(name)) { Backends = Shell.ShellBackends.Watch | Shell.ShellBackends.Isolation };
        Assert.Equal(2, windows.ActiveVariables().Count);
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("TRUE", true)]
    [InlineData("1", true)]
    [InlineData("Yes", true)]
    [InlineData("off", false)]
    [InlineData("False", false)]
    [InlineData("0", false)]
    [InlineData("no", false)]
    public void ShellPolice_ReadsTheSwitchWords_EitherWay(string raw, bool expected)
    {
        var env = With((EnvironmentOverrides.ShellPoliceVariable, raw));

        Assert.Equal(expected, env.ShellPolice);
        Assert.Equal(expected, env.ApplyTo(new AppSettingsData { ShellPolice = !expected }).ShellPolice);
        Assert.Contains(EnvironmentOverrides.ShellPoliceVariable, env.ActiveVariables());
    }

    [Theory]
    [InlineData("maybe")]
    [InlineData("")]
    public void ShellPolice_AnythingElse_IsIgnored_AndTheSavedValueStands(string raw)
    {
        var env = With((EnvironmentOverrides.ShellPoliceVariable, raw));

        Assert.Null(env.ShellPolice);
        Assert.False(env.ApplyTo(new AppSettingsData { ShellPolice = false }).ShellPolice);
        Assert.DoesNotContain(EnvironmentOverrides.ShellPoliceVariable, env.ActiveVariables());
    }

    [Fact]
    public void Profile_IsReadTrimmedAndLoggedButNeverApplied()
    {
        var env = With((EnvironmentOverrides.ProfileVariable, " work "));

        Assert.Equal("work", env.Profile);
        Assert.Contains(EnvironmentOverrides.ProfileVariable, env.ActiveVariables());
        Assert.Equal("NEONSIDEKICK_PROFILE=work", env.Describe());
        Assert.Null(With((EnvironmentOverrides.ProfileVariable, "  ")).Profile);   // blank is unset
    }

    [Theory]
    [InlineData("maybe")]
    [InlineData("1")]
    [InlineData("")]
    public void CommandPolicy_IgnoresAnythingButTheThreeWords(string raw)
    {
        var env = With((EnvironmentOverrides.CommandPolicyVariable, raw));
        Assert.Null(env.ShellCommandPolicy);
        Assert.Equal("off", env.ApplyTo(new AppSettingsData()).ShellCommandPolicy);   // the saved default stands ("ask" until 2026-09-29)
        Assert.DoesNotContain(EnvironmentOverrides.CommandPolicyVariable, env.ActiveVariables());
    }

    [Fact]
    public void System_ReadsAnyVariableThroughTheSameDoor()
    {
        var env = With(("PATH", @" C:\Tools;D:\Bin "), ("PATHEXT", ""));
        Assert.Equal(@"C:\Tools;D:\Bin", env.System("PATH"));   // trimmed
        Assert.Null(env.System("PATHEXT"));   // blank is unset
        Assert.Null(env.System("NOPE"));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-4096")]
    [InlineData("32k")]
    [InlineData("4096.5")]
    public void BadContextLength_IsIgnoredNotClamped(string value)
    {
        var env = With((EnvironmentOverrides.LlmContextVariable, value));
        Assert.Null(env.LlmContextLength);
        Assert.Equal(8_192, env.ApplyTo(new AppSettingsData { LlmContextLength = 8_192 }).LlmContextLength);   // the saved value stands
        Assert.DoesNotContain(EnvironmentOverrides.LlmContextVariable, env.ActiveVariables());
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData(" 151427 ", 151_427)]
    [InlineData("+4096", 4_096)]
    public void ContextLength_AcceptsAnyPositiveWholeNumber(string value, int expected)
    {
        var env = With((EnvironmentOverrides.LlmContextVariable, value));
        Assert.Equal(expected, env.LlmContextLength);
        Assert.Equal(expected, env.ApplyTo(new AppSettingsData { LlmContextLength = 8_192 }).LlmContextLength);
        Assert.Contains(EnvironmentOverrides.LlmContextVariable, env.ActiveVariables());
        Assert.Equal("NEONSIDEKICK_LLM_CONTEXT", EnvironmentOverrides.LlmContextVariable);
    }

    /// <summary>The embedded context's range: up to 1,048,576 since 2026-12-30 (262,144 until then); past it ignored, not clamped.</summary>
    [Theory]
    [InlineData("0", 0)]
    [InlineData("524288", 524_288)]
    [InlineData("1048576", 1_048_576)]
    [InlineData("1048577", null)]
    [InlineData("511", null)]
    public void EmbeddedContext_AcceptsItsRange(string value, int? expected)
    {
        var env = With((EnvironmentOverrides.EmbeddedContextVariable, value));
        Assert.Equal(expected, env.EmbeddedContextSize);
        Assert.Equal(expected ?? 8_192, env.ApplyTo(new AppSettingsData { EmbeddedContextSize = 8_192 }).EmbeddedContextSize);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("101")]
    [InlineData("1.5")]
    [InlineData("70 %")]
    public void BadMix_IsIgnoredNotClamped(string value)
    {
        var env = With((EnvironmentOverrides.TtsMixVariable, value));
        Assert.Null(env.TtsVoiceMix);
        Assert.Equal(60, env.ApplyTo(new AppSettingsData { TtsVoiceMix = 60 }).TtsVoiceMix);   // the saved value stands
        Assert.DoesNotContain(EnvironmentOverrides.TtsMixVariable, env.ActiveVariables());
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData(" 100 ", 100)]
    [InlineData("+35", 35)]
    public void Mix_AcceptsTheWholeRange(string value, int expected)
    {
        var env = With((EnvironmentOverrides.TtsMixVariable, value));
        Assert.Equal(expected, env.TtsVoiceMix);
        Assert.Equal(expected, env.ApplyTo(new AppSettingsData { TtsVoiceMix = 60 }).TtsVoiceMix);
        Assert.Contains(EnvironmentOverrides.TtsMixVariable, env.ActiveVariables());
    }

    [Fact]
    public void BlankVoice2_IsUnset_SoASavedSecondaryVoiceStands()
    {
        var env = With((EnvironmentOverrides.TtsVoice2Variable, "  "));
        Assert.Null(env.TtsVoice2);
        Assert.Equal("af_sky", env.ApplyTo(new AppSettingsData { TtsVoice2 = "af_sky" }).TtsVoice2);
        Assert.DoesNotContain(EnvironmentOverrides.TtsVoice2Variable, env.ActiveVariables());
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("49")]
    [InlineData("101")]
    [InlineData("65.5")]
    [InlineData("65 %")]
    public void BadInterruptEcho_IsIgnoredNotClamped(string value)
    {
        var env = With((EnvironmentOverrides.InterruptEchoVariable, value));
        Assert.Null(env.SttInterruptEchoGuard);
        Assert.Equal(90, env.ApplyTo(new AppSettingsData { SttInterruptEchoGuard = 90 }).SttInterruptEchoGuard);   // the saved value stands
        Assert.DoesNotContain(EnvironmentOverrides.InterruptEchoVariable, env.ActiveVariables());
    }

    [Theory]
    [InlineData("50", 50)]
    [InlineData(" 100 ", 100)]
    [InlineData("+65", 65)]
    public void InterruptEcho_AcceptsTheWholeRange(string value, int expected)
    {
        var env = With((EnvironmentOverrides.InterruptEchoVariable, value));
        Assert.Equal(expected, env.SttInterruptEchoGuard);
        Assert.Equal(expected, env.ApplyTo(new AppSettingsData { SttInterruptEchoGuard = 90 }).SttInterruptEchoGuard);
        Assert.Contains(EnvironmentOverrides.InterruptEchoVariable, env.ActiveVariables());
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("2001")]
    [InlineData("0.5")]
    public void BadInterruptConfirm_IsIgnoredNotClamped(string value)
    {
        var env = With((EnvironmentOverrides.InterruptConfirmVariable, value));
        Assert.Null(env.SttInterruptConfirmMs);
        Assert.Equal(400, env.ApplyTo(new AppSettingsData { SttInterruptConfirmMs = 400 }).SttInterruptConfirmMs);
        Assert.DoesNotContain(EnvironmentOverrides.InterruptConfirmVariable, env.ActiveVariables());
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData(" 2000 ", 2000)]
    [InlineData("+150", 150)]
    public void InterruptConfirm_AcceptsTheWholeRange(string value, int expected)
    {
        var env = With((EnvironmentOverrides.InterruptConfirmVariable, value));
        Assert.Equal(expected, env.SttInterruptConfirmMs);
        Assert.Equal(expected, env.ApplyTo(new AppSettingsData { SttInterruptConfirmMs = 400 }).SttInterruptConfirmMs);
        Assert.Contains(EnvironmentOverrides.InterruptConfirmVariable, env.ActiveVariables());
    }

    [Theory]
    [InlineData("turbo")]
    [InlineData("very high")]
    [InlineData("1")]
    public void BadReasoning_IsIgnored(string value)
    {
        var env = With((EnvironmentOverrides.LlmReasoningVariable, value));
        Assert.Null(env.LlmReasoning);
        Assert.Equal("none", env.ApplyTo(new AppSettingsData { LlmReasoning = "none" }).LlmReasoning);
        Assert.DoesNotContain(EnvironmentOverrides.LlmReasoningVariable, env.ActiveVariables());
    }

    [Fact]
    public void Reasoning_KeepsTheSavedLevel_WhenTheVariableIsBad()
    {
        var env = With((EnvironmentOverrides.LlmReasoningVariable, "turbo"));
        Assert.Equal("medium", env.ApplyTo(new AppSettingsData { LlmReasoning = "medium" }).LlmReasoning);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0.4")]
    [InlineData("2.1")]
    [InlineData("1,5")]
    [InlineData("NaN")]
    public void BadSpeed_IsIgnoredNotClamped(string value)
    {
        var env = With((EnvironmentOverrides.TtsSpeedVariable, value));
        Assert.Null(env.TtsSpeed);
        Assert.Equal(1.2, env.ApplyTo(new AppSettingsData()).TtsSpeed);   // the compiled default (1.0 until 2026-09-18)
        Assert.DoesNotContain(EnvironmentOverrides.TtsSpeedVariable, env.ActiveVariables());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankVariable_IsUnset(string value)
    {
        var env = With((EnvironmentOverrides.LlmModelVariable, value));
        Assert.Null(env.LlmModel);
        Assert.Empty(env.ActiveVariables());
    }

    [Fact]
    public void Values_AreTrimmed()
    {
        var env = With((EnvironmentOverrides.TtsVoiceVariable, "  af_sky  "));
        Assert.Equal("af_sky", env.TtsVoice);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("3601")]
    [InlineData("NaN")]
    [InlineData("1,5")]
    public void BadTimeout_IsIgnoredNotClamped(string value)
    {
        var env = With((EnvironmentOverrides.RequestTimeoutVariable, value));
        Assert.Null(env.LlmRequestTimeoutSeconds);
        var effective = env.ApplyTo(new AppSettingsData());
        Assert.Equal(3600, effective.LlmRequestTimeoutSeconds);
        Assert.DoesNotContain(EnvironmentOverrides.RequestTimeoutVariable, env.ActiveVariables());
    }

    [Theory]
    [InlineData("3601", 3601.0)]      // over the request ceiling, under the turn's
    [InlineData("21600", 21600.0)]
    [InlineData("21601", null)]
    public void TurnTimeout_HasItsOwnCeiling(string value, double? expected)
    {
        var env = With((EnvironmentOverrides.TurnTimeoutVariable, value));
        Assert.Equal(expected, env.LlmTurnTimeoutSeconds);
        var effective = env.ApplyTo(new AppSettingsData());
        Assert.Equal(expected ?? 21600, effective.LlmTurnTimeoutSeconds);
        Assert.Equal(expected is not null, env.ActiveVariables().Contains(EnvironmentOverrides.TurnTimeoutVariable));
    }

    [Fact]
    public void Timeout_ParsesInvariantDecimal()
    {
        var env = With((EnvironmentOverrides.TurnTimeoutVariable, "1.5"));
        Assert.Equal(1.5, env.LlmTurnTimeoutSeconds);
    }

    [Fact]
    public void ActiveVariables_ListsOnlyWhatIsSet()
    {
        var env = With(
            (EnvironmentOverrides.HomeVariable, "C:/x"),
            (EnvironmentOverrides.LlmReasoningVariable, "xhigh"),
            (EnvironmentOverrides.TtsUrlVariable, "http://t"));
        Assert.Equal(new[] { EnvironmentOverrides.HomeVariable, EnvironmentOverrides.TtsUrlVariable, EnvironmentOverrides.LlmReasoningVariable }, env.ActiveVariables());   // declaration order, the newest last
    }
    [Fact]
    public void Describe_ListsTheVariablesInForce_TheKeyAsSet_NullForNone()
    {
        Assert.Null(With().Describe());
        Assert.Null(With((EnvironmentOverrides.TtsSpeedVariable, "fast")).Describe());   // an unusable value is not in force

        string? line = With((EnvironmentOverrides.LlmUrlVariable, "http://h:1/v1"), (EnvironmentOverrides.LlmApiKeyVariable, "sk-secret"), (EnvironmentOverrides.TtsSpeedVariable, "1.3")).Describe();

        Assert.Equal("NEONSIDEKICK_LLM_URL=http://h:1/v1, NEONSIDEKICK_LLM_API_KEY=(set), NEONSIDEKICK_TTS_SPEED=1.3", line);
        Assert.Equal("(set)", EnvironmentOverrides.SecretSet);

        // The Hugging Face token is masked too (2026-12-05): never printed in clear.
        string? hf = With((EnvironmentOverrides.HuggingFaceKeyVariable, "hf_secret_value")).Describe();
        Assert.Equal("NEONSIDEKICK_HF_TOKEN=(set)", hf);
        Assert.Equal("Environment", EnvironmentOverrides.Category);
    }

    /// <summary>
    /// Windows Terminal (WT_SESSION) and VS Code's terminal own a link's Ctrl+click (2026-11-01, clickable links and paths), under a pseudo
    /// console only (2026-11-02, review P1-10: a moved pin, the new argument; a conhost window opened from a WT tab inherits WT_SESSION).
    /// </summary>
    [Fact]
    public void TerminalOpensLinks_InWindowsTerminal_AndVsCode_NotElsewhere()
    {
        var wt = With((EnvironmentOverrides.WindowsTerminalSessionVariable, "1d4b3c2a-0000-0000-0000-000000000000"));
        var code = With((EnvironmentOverrides.TerminalProgramVariable, "vscode"));
        Assert.False(EnvironmentOverrides.Empty.TerminalOpensLinks(underPseudoConsole: true));
        Assert.True(wt.TerminalOpensLinks(underPseudoConsole: true));
        Assert.False(With((EnvironmentOverrides.WindowsTerminalSessionVariable, "")).TerminalOpensLinks(underPseudoConsole: true));
        Assert.True(code.TerminalOpensLinks(underPseudoConsole: true));
        Assert.False(With((EnvironmentOverrides.TerminalProgramVariable, "iTerm.app")).TerminalOpensLinks(underPseudoConsole: true));
        Assert.False(wt.TerminalOpensLinks(underPseudoConsole: false));   // WT_SESSION inherited into a conhost window
        Assert.False(code.TerminalOpensLinks(underPseudoConsole: false));
    }

    /// <summary>The watch makes the police detective, so on it turns the police on too (2026-12-03, the review's #8), unless SHELL_POLICE says otherwise.</summary>
    [Fact]
    public void TheWatchOn_TurnsThePoliceOn_UnlessThePoliceVariableSays()
    {
        var watch = new EnvironmentOverrides(name => name == EnvironmentOverrides.ShellWatchVariable ? "on" : null) { Backends = Shell.ShellBackends.For(windows: true) };
        var on = watch.ApplyTo(new AppSettingsData { ShellPolice = false });
        Assert.True(on.ShellPolice);
        Assert.True(on.ShellPoliceWatch);

        var both = new EnvironmentOverrides(name => name == EnvironmentOverrides.ShellWatchVariable ? "on" : name == EnvironmentOverrides.ShellPoliceVariable ? "off" : null)
        {
            Backends = Shell.ShellBackends.For(windows: true),
        };
        Assert.False(both.ApplyTo(new AppSettingsData()).ShellPolice);
    }
}
