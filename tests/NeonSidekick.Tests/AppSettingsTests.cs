using System.Text.Json;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Images;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

public class AppSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));

    /// <summary>
    /// A retired picture-folder setting that named another folder is said once at the load (2026-12-14, review #11), the file written back
    /// without it; the fixed name, or no key, says nothing.
    /// </summary>
    [Fact]
    public void ARetiredPictureFolder_ElsewhereIsSaidOnce()
    {
        string file = Profiles.ProfileFile(_dir, Profiles.DefaultName);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{ "CameraOutputFolder": "photos", "ScreenOutputFolder": "screen", "PastedImagesFolder": "" }""");

        using (var settings = new AppSettings(_dir))
        {
            Assert.Equal(
                [ImageText.RetiredPictureFolder(Profiles.DefaultName, ImageText.RetiredCameraWhat, "photos", "camera"),
                 ImageText.RetiredPictureFolder(Profiles.DefaultName, ImageText.RetiredPastedWhat, "", "pasted")],
                settings.TakeUpgradeNotices());
        }

        Assert.DoesNotContain("CameraOutputFolder", File.ReadAllText(file), StringComparison.Ordinal);
        using var again = new AppSettings(_dir);
        Assert.Empty(again.TakeUpgradeNotices());
        Assert.Empty(PictureFoldersRetired.Notices("not json", "p"));
        Assert.Contains("the images folder itself", ImageText.RetiredPictureFolder("p", ImageText.RetiredPastedWhat, "", "pasted"), StringComparison.Ordinal);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    /// <summary>
    /// Every field set to a non-default value. If a field is added to AppSettingsData but not to
    /// AppSettings.Copy, this object stops surviving Update → Current and the test fails.
    /// </summary>
    /// <summary>The sampling map flattened for a comparison: each key with its set fields and its extra body's JSON.</summary>
    private static string Sampling(Dictionary<string, LlmSamplingEntry>? map) =>
        map is null ? "null" : string.Join(";", map.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p =>
            p.Key + "=" + string.Join(",", NeonSidekick.Llm.SamplingField.All.Select(f => f.Wire + ":" + f.Get(p.Value))) + SamplingText.ExtraJson(p.Value.Extra)));

    /// <summary>The saved monitor setups flattened for a comparison (2026-11-30): a record's input list compares by reference.</summary>
    private static string Setups(List<NeonSidekick.Monitors.MonitorSetup>? setups) =>
        setups is null ? "null" : string.Join(";", setups.Select(s => s.Name + "=" + s.Layout + ":" + string.Join(",", s.Inputs)));

    private static AppSettingsData FullyNonDefault() => new()
    {
        SchemaVersion = 7,
        MonitorSetups = [new("desk", new("extend", Primary: "gsm7768-uid4353"), [new("ausaa34-uid4355", "XG27UQDMS", "0f")]), new("couch", null, [])],   // 2026-11-30
        MonitorProfileSetup = "desk",
        ShortcutOffered = true,
        ModelAvatar = "🦊",
        UserAvatar = "🦉",
        EmbeddedBackend = "vulkan",
        EmbeddedContextSize = 8192,
        EmbeddedGpuLayers = "20",
        EmbeddedVramBudget = 93,
        EmbeddedHfDownloadType = "single",
        EmbeddedVision = false,
        EmbeddedLlmServer = true,
        EmbeddedDrafter = false,
        CommandTypoIntercept = false,
        KeepMessageHistory = false,
        DraftEditor = "code --wait",
        HideExitAutocomplete = false,
        EmojiPicker = true,   // on by default from later on 2026-10-11, off by default since 2026-12-05
        ClearButton = false,   // 2026-12-05, on by default
        InputGhost = false,   // 2026-12-14, on by default
        TranscriptThumbnails = "large",
        Theme = "noir",
        BotChatLlmMode = "multi",
        LlmMidTurnUsage = "last-known",   // estimate is the default again since 2026-11-30 (last-known from later on 2026-09-25 until then)
        BotChatLimitedComfyWorkflows = ["flux", "flux-edit"],
        BotChatImageMode = "automatic",   // autonomous is the default since 2026-11-20
        BotChatImg2ImgMode = "chat-history",
        BotChatImageAsync = false,
        BotChatNonTtsDelaySeconds = 12,
        BotChatLimitedTools = ["web_search", "read_file"],
        BotChatLimitedSkills = ["pony-prompts", "haiku"],
        BotChatMemory = true,   // off is the default since 2026-11-20
        BotChatMemoryMode = "independent",
        BotChatVision = false,   // on is the default since 2026-11-21
        MemoryMode = "read-write",   // read-only is the default since 2026-11-20
        PastePreviewLines = 7,
        QueueCancelMode = "drain",
        QueueMode = "manual",
        TranscriptMarkdown = false,
        WelcomeSplashMode = "robot",
        MenuMaxHeight = "half",
        ShowWorkingDirectory = false,
        ShowHeader = false,
        ToolbarItems = ["usage", "path"],
        ToolbarLastItems = ["tools"],
        PerformanceBarItems = ["cpu", "netdown"],
        PerformanceBarLastItems = ["gpu"],
        BotChatMultiEmbedded = "multi-server",
        BotChatMultiEmbeddedKill = false,
        PerformanceBarLook = "led",
        ThemedBackground = false,
        ThemedExternalWindows = false,
        ViewerLeft = -1200,
        ViewerTop = 140,
        LogWindowLeft = 300,
        LogWindowTop = -20,
        VideoWindowLeft = 640,
        VideoWindowTop = 90,
        WorkingDirectory = @"D:\elsewhere\files",
        // The single key stays the placeholder: a saved one moves onto its server's entry as the file loads (2026-12-09, Item #6). The key rides on a
        // saved server instead, stored encrypted (a plain key is encrypted as the file loads, 2026-09-28, so the round trip would not be exact).
        LlmServers = [new SelfHostedServer("http://192.168.1.101:1234/v1", "gaming PC", "dpapi:c2stdGVzdA=="), new SelfHostedServer("docker:vllm", ApiKey: "dpapi:ZG9ja2Vy")],
        LlmServersPendingKey = "dpapi:cGVuZGluZw==",
        LlmAutoCompactPercent = 65,
        LlmMaxTurns = 40,
        LlmCompactKeepRecent = 4,
        LlmCompactShowSummary = true,
        GitLibEmail = "me@example.invalid",
        GitLibName = "Some User",
        ShellPolice = false,
        ShellPoliceForbiddenStrings = ["rm -rf", "Format"],
        ShellPreferNative = false,
        ShellPoliceWatch = true,
        ShellPoliceStrings = false,
        ShellPoliceDatabases = false,
        ShellPoliceAdmin = false,
        ShellPoliceProjectFile = false,
        ShellIsolation = true,
        ShellIsolationNetwork = "internet",
        ShellIsolationHosts = ["192.168.1.20:5432 NAS"],
        ShellIsolationHostsInternet = true,
        ShellIsolationReadFolders = ["D:/tools"],
        LlmCompactType = "prune",
        LlmContextLength = 32_768,
        LlmMaxToolIterations = 22,
        LlmModel = "qwen3",
        LlmReasoning = "high",
        LlmRequestTimeoutSeconds = 12.5,
        LlmToolCompactType = "stop",
        LlmOfferTools = false,
        LlmOneLocalModel = false,
        DockerServerOneAtATime = false,
        LlmTurnTimeoutSeconds = 40,
        LlmUrl = "http://box:8000/v1",
        LlmUseFunVerbs = true,
        LlmShowThinking = true,
        TranscriptCommandOutput = true,
        LlmPreserveThinking = true,
        LlmSampling = new()
        {
            ["qwen3"] = new() { Temperature = 0.6, TopK = 20, RepetitionPenalty = 1.05, Seed = 313, Extra = new() { ["typical_p"] = JsonDocument.Parse("0.9").RootElement.Clone() } },
            ["*"] = new() { MinP = 0.05, PresencePenalty = -0.5 },
        },
        TtsHttpUrl = "http://box:8880/v1",
        TtsOutput = true,
        TtsSource = "http",
        TtsSpeed = 1.4,
        TtsVoice = "bm_george",
        TtsVoice2 = "af_sky",
        TtsVoiceMix = 70,
        TtsVoicePreview = false,
        SttInput = true,
        SttDestination = "draft",   // chat is the default (2026-10-02)
        SttInterrupt = true,
        SttInterruptConfirmMs = 600,
        SttInterruptEchoGuard = 80,
        SttPushToTalkKey = "F8",
        SttVoskModel = "vosk-model-en-us-0.22-lgraph",
        SttWake = true,
        SttWakePhrase = "computer",
        SttWhisperModel = "ggml-small.en.bin",
        ToolsDisabled = ["read_file", "web_search"],
        ToolsDollarMention = false,
        AskMaxChoices = 15,
        AskMaxQuestions = 3,
        AskUser = false,
        FileTools = true,   // off by default since 2026-09-29
        FileMentionFolderMode = "apply",
        FileTreeMaxLength = 750,
        FileTreeShowSizes = false,
        FileViewImageMaxPerCall = 25,
        ImageEditQuality = 42,
        ImageEditMetadata = "basic",
        ImageEditOutputFolder = "thumbs",
        WebSearxngUrl = "http://localhost:8080",
        WebMetasearchEngines = ["bing", "wikipedia"],
        WebMetasearchSafeSearch = "strict",
        WebBrowserMode = "browser",
        WebBrowserNetworkMode = "both",
        WebBrowserPath = @"C:\tools\chrome.exe",
        WebBrowserBotcheckWindow = "automatic",   // ask by default since 2026-10-13
        WebSearchMaxResults = 5,
        WebSearchMethod = "searxng",
        WebTools = true,   // off by default since 2026-09-29
        AgentSkills = false,
        GlobalSkills = false,   // the non-default, so a field Copy misses shows (2026-10-13)
        ExternalSkills = true,
        ProjectFile = false,
        ReflectionAutoLearn = false,
        ReflectionCooldownMinutes = 90,
        ReflectionCooldownMode = "all-skills",
        ReflectionIncludesSessions = false,
        ReflectionMaxRequests = 9,
        ReflectionMinToolCalls = 7,
        ReflectionReasoning = "high",
        ReflectionWindow = 5,
        ReflectionYieldsToTurns = false,
        ReflectionEditsSupportingFiles = true,
        ReflectionMode = "update-only",
        DiffMaxLines = 33,
        DiffCollapseCount = 7,
        SkillCompactMode = "unprotected",
        SkillHashMention = false,
        SessionLogging = false,
        SessionNamingMode = "first-line",
        SessionRetentionDays = 45,
        SessionSearchMaxResults = 3,
        SessionShowName = "none",
        SessionTabTitle = "session",
        SessionTool = false,
        SessionSaveThinking = true,
        McpConnectTimeoutSeconds = 45,
        McpServers = true,
        McpServersDisabled = ["docker"],
        WebUi = true,
        WebUiPort = 9100,
        WebUiReach = "lan",   // off its default: local since 2026-11-08
        WebUiCommands = true,
        WebUiConnectionDetails = true,
        WebUiHomeControls = true,
        WebUiChatControls = false,
        WebUiVoice = true,
        WebUiShoppingControls = true,
        WebUiYouTubeControls = true,
        WebUiProfileTheme = false,
        WebUiToken = "dpapi:token",
    };

    private static void AssertSame(AppSettingsData expected, AppSettingsData actual)
    {
        Assert.Equal(
            (expected.WebUi, expected.WebUiPort, expected.WebUiReach, expected.WebUiCommands, expected.WebUiConnectionDetails, expected.WebUiHomeControls, expected.WebUiProfileTheme, expected.WebUiToken),
            (actual.WebUi, actual.WebUiPort, actual.WebUiReach, actual.WebUiCommands, actual.WebUiConnectionDetails, actual.WebUiHomeControls, actual.WebUiProfileTheme, actual.WebUiToken));
        Assert.Equal((expected.WebUiChatControls, expected.WebUiShoppingControls, expected.WebUiYouTubeControls), (actual.WebUiChatControls, actual.WebUiShoppingControls, actual.WebUiYouTubeControls));
        Assert.Equal(expected.SchemaVersion, actual.SchemaVersion);
        Assert.Equal(Setups(expected.MonitorSetups), Setups(actual.MonitorSetups));
        Assert.Equal(expected.MonitorProfileSetup, actual.MonitorProfileSetup);
        Assert.Equal(expected.ModelAvatar, actual.ModelAvatar);
        Assert.Equal(expected.UserAvatar, actual.UserAvatar);
        Assert.Equal(expected.CommandTypoIntercept, actual.CommandTypoIntercept);
        Assert.Equal(expected.KeepMessageHistory, actual.KeepMessageHistory);
        Assert.Equal(expected.DraftEditor, actual.DraftEditor);
        Assert.Equal(expected.HideExitAutocomplete, actual.HideExitAutocomplete);
        Assert.Equal(expected.EmojiPicker, actual.EmojiPicker);
        Assert.Equal(expected.ClearButton, actual.ClearButton);
        Assert.Equal(expected.InputGhost, actual.InputGhost);
        Assert.Equal(expected.TranscriptThumbnails, actual.TranscriptThumbnails);
        Assert.Equal(expected.Theme, actual.Theme);
        Assert.Equal(expected.MemoryMode, actual.MemoryMode);
        Assert.Equal(expected.PastePreviewLines, actual.PastePreviewLines);
        Assert.Equal(expected.QueueCancelMode, actual.QueueCancelMode);
        Assert.Equal(expected.QueueMode, actual.QueueMode);
        Assert.Equal(expected.TranscriptMarkdown, actual.TranscriptMarkdown);
        Assert.Equal(expected.WelcomeSplashMode, actual.WelcomeSplashMode);
        Assert.Equal(expected.MenuMaxHeight, actual.MenuMaxHeight);
        Assert.Equal(expected.ShowWorkingDirectory, actual.ShowWorkingDirectory);
        Assert.Equal(expected.ShowHeader, actual.ShowHeader);
        Assert.Equal(expected.ToolbarItems, actual.ToolbarItems);
        Assert.Equal(expected.ToolbarLastItems, actual.ToolbarLastItems);
        Assert.Equal(expected.PerformanceBarItems, actual.PerformanceBarItems);
        Assert.Equal(expected.PerformanceBarLastItems, actual.PerformanceBarLastItems);
        Assert.Equal(expected.BotChatMultiEmbedded, actual.BotChatMultiEmbedded);
        Assert.Equal(expected.BotChatMultiEmbeddedKill, actual.BotChatMultiEmbeddedKill);
        Assert.Equal(expected.PerformanceBarLook, actual.PerformanceBarLook);
        Assert.Equal(expected.ThemedBackground, actual.ThemedBackground);
        Assert.Equal(expected.ThemedExternalWindows, actual.ThemedExternalWindows);
        Assert.Equal(expected.ViewerLeft, actual.ViewerLeft);
        Assert.Equal(expected.ViewerTop, actual.ViewerTop);
        Assert.Equal(expected.LogWindowLeft, actual.LogWindowLeft);
        Assert.Equal(expected.LogWindowTop, actual.LogWindowTop);
        Assert.Equal(expected.VideoWindowLeft, actual.VideoWindowLeft);
        Assert.Equal(expected.VideoWindowTop, actual.VideoWindowTop);
        Assert.Equal(expected.WorkingDirectory, actual.WorkingDirectory);
        Assert.Equal(expected.LlmApiKey, actual.LlmApiKey);
        Assert.Equal(expected.LlmAutoCompactPercent, actual.LlmAutoCompactPercent);
        Assert.Equal(expected.LlmMaxTurns, actual.LlmMaxTurns);
        Assert.Equal(expected.LlmCompactKeepRecent, actual.LlmCompactKeepRecent);
        Assert.Equal(expected.LlmCompactShowSummary, actual.LlmCompactShowSummary);
        Assert.Equal(expected.GitLibEmail, actual.GitLibEmail);
        Assert.Equal(expected.GitLibName, actual.GitLibName);
        Assert.Equal(expected.ShellPolice, actual.ShellPolice);
        Assert.Equal(expected.ShellPoliceForbiddenStrings, actual.ShellPoliceForbiddenStrings);
        Assert.Equal(expected.ShellPreferNative, actual.ShellPreferNative);
        Assert.Equal(expected.ShellPoliceWatch, actual.ShellPoliceWatch);
        Assert.Equal(expected.ShellPoliceStrings, actual.ShellPoliceStrings);
        Assert.Equal(expected.ShellPoliceDatabases, actual.ShellPoliceDatabases);
        Assert.Equal(expected.ShellPoliceAdmin, actual.ShellPoliceAdmin);
        Assert.Equal(expected.ShellPoliceProjectFile, actual.ShellPoliceProjectFile);
        Assert.Equal(expected.ShellIsolation, actual.ShellIsolation);
        Assert.Equal(expected.ShellIsolationNetwork, actual.ShellIsolationNetwork);
        Assert.Equal(expected.ShellIsolationHosts, actual.ShellIsolationHosts);
        Assert.Equal(expected.ShellIsolationHostsInternet, actual.ShellIsolationHostsInternet);
        Assert.Equal(expected.ShellIsolationReadFolders, actual.ShellIsolationReadFolders);
        Assert.Equal(expected.LlmCompactType, actual.LlmCompactType);
        Assert.Equal(expected.LlmContextLength, actual.LlmContextLength);
        Assert.Equal(expected.LlmMaxToolIterations, actual.LlmMaxToolIterations);
        Assert.Equal(expected.LlmModel, actual.LlmModel);
        Assert.Equal(expected.LlmReasoning, actual.LlmReasoning);
        Assert.Equal(expected.LlmRequestTimeoutSeconds, actual.LlmRequestTimeoutSeconds);
        Assert.Equal(expected.LlmToolCompactType, actual.LlmToolCompactType);
        Assert.Equal(expected.LlmOfferTools, actual.LlmOfferTools);
        Assert.Equal(expected.LlmOneLocalModel, actual.LlmOneLocalModel);   // a saved false survives (2026-11-10)
        Assert.Equal(expected.DockerServerOneAtATime, actual.DockerServerOneAtATime);   // and its Docker twin's (2026-11-11, the review)
        Assert.Equal(expected.LlmTurnTimeoutSeconds, actual.LlmTurnTimeoutSeconds);
        Assert.Equal(expected.LlmUrl, actual.LlmUrl);
        Assert.Equal(expected.LlmUseFunVerbs, actual.LlmUseFunVerbs);
        Assert.Equal(expected.LlmShowThinking, actual.LlmShowThinking);
        Assert.Equal(expected.TranscriptCommandOutput, actual.TranscriptCommandOutput);
        Assert.Equal(expected.LlmPreserveThinking, actual.LlmPreserveThinking);
        Assert.Equal(Sampling(expected.LlmSampling), Sampling(actual.LlmSampling));
        Assert.Equal(expected.TtsHttpUrl, actual.TtsHttpUrl);
        Assert.Equal(expected.TtsOutput, actual.TtsOutput);
        Assert.Equal(expected.TtsSource, actual.TtsSource);
        Assert.Equal(expected.TtsSpeed, actual.TtsSpeed);
        Assert.Equal(expected.TtsVoice, actual.TtsVoice);
        Assert.Equal(expected.TtsVoice2, actual.TtsVoice2);
        Assert.Equal(expected.TtsVoiceMix, actual.TtsVoiceMix);
        Assert.Equal(expected.TtsVoicePreview, actual.TtsVoicePreview);
        Assert.Equal(expected.SttInput, actual.SttInput);
        Assert.Equal(expected.SttInterrupt, actual.SttInterrupt);
        Assert.Equal(expected.SttInterruptConfirmMs, actual.SttInterruptConfirmMs);
        Assert.Equal(expected.SttInterruptEchoGuard, actual.SttInterruptEchoGuard);
        Assert.Equal(expected.SttPushToTalkKey, actual.SttPushToTalkKey);
        Assert.Equal(expected.SttVoskModel, actual.SttVoskModel);
        Assert.Equal(expected.SttWake, actual.SttWake);
        Assert.Equal(expected.SttWakePhrase, actual.SttWakePhrase);
        Assert.Equal(expected.SttWhisperModel, actual.SttWhisperModel);
        Assert.Equal(expected.ToolsDisabled, actual.ToolsDisabled);
        Assert.Equal(expected.ToolsDollarMention, actual.ToolsDollarMention);
        Assert.Equal(expected.McpConnectTimeoutSeconds, actual.McpConnectTimeoutSeconds);
        Assert.Equal(expected.McpServers, actual.McpServers);
        Assert.Equal(expected.McpServersDisabled, actual.McpServersDisabled);
        Assert.Equal(expected.AskMaxChoices, actual.AskMaxChoices);
        Assert.Equal(expected.AskMaxQuestions, actual.AskMaxQuestions);
        Assert.Equal(expected.AskUser, actual.AskUser);
        Assert.Equal(expected.FileTools, actual.FileTools);
        Assert.Equal(expected.FileMentionFolderMode, actual.FileMentionFolderMode);
        Assert.Equal(expected.FileTreeMaxLength, actual.FileTreeMaxLength);
        Assert.Equal(expected.FileTreeShowSizes, actual.FileTreeShowSizes);
        Assert.Equal(expected.FileViewImageMaxPerCall, actual.FileViewImageMaxPerCall);
        Assert.Equal(expected.ImageEditQuality, actual.ImageEditQuality);
        Assert.Equal(expected.ImageEditMetadata, actual.ImageEditMetadata);
        Assert.Equal(expected.ImageEditOutputFolder, actual.ImageEditOutputFolder);
        Assert.Equal(expected.WebSearxngUrl, actual.WebSearxngUrl);
        Assert.Equal(expected.WebMetasearchEngines, actual.WebMetasearchEngines);
        Assert.Equal(expected.WebMetasearchSafeSearch, actual.WebMetasearchSafeSearch);
        Assert.Equal(expected.WebBrowserMode, actual.WebBrowserMode);
        Assert.Equal(expected.WebBrowserNetworkMode, actual.WebBrowserNetworkMode);
        Assert.Equal(expected.WebBrowserPath, actual.WebBrowserPath);
        Assert.Equal(expected.WebSearchMaxResults, actual.WebSearchMaxResults);
        Assert.Equal(expected.WebSearchMethod, actual.WebSearchMethod);
        Assert.Equal(expected.WebTools, actual.WebTools);
        Assert.Equal(expected.AgentSkills, actual.AgentSkills);
        Assert.Equal(expected.GlobalSkills, actual.GlobalSkills);
        Assert.Equal(expected.ExternalSkills, actual.ExternalSkills);
        Assert.Equal(expected.ProjectFile, actual.ProjectFile);
        Assert.Equal(expected.ReflectionAutoLearn, actual.ReflectionAutoLearn);
        Assert.Equal(expected.ReflectionCooldownMinutes, actual.ReflectionCooldownMinutes);
        Assert.Equal(expected.ReflectionCooldownMode, actual.ReflectionCooldownMode);
        Assert.Equal(expected.ReflectionIncludesSessions, actual.ReflectionIncludesSessions);
        Assert.Equal(expected.ReflectionMaxRequests, actual.ReflectionMaxRequests);
        Assert.Equal(expected.ReflectionMinToolCalls, actual.ReflectionMinToolCalls);
        Assert.Equal(expected.ReflectionReasoning, actual.ReflectionReasoning);
        Assert.Equal(expected.ReflectionWindow, actual.ReflectionWindow);
        Assert.Equal(expected.ReflectionYieldsToTurns, actual.ReflectionYieldsToTurns);
        Assert.Equal(expected.ReflectionEditsSupportingFiles, actual.ReflectionEditsSupportingFiles);
        Assert.Equal(expected.ReflectionMode, actual.ReflectionMode);
        Assert.Equal(expected.DiffMaxLines, actual.DiffMaxLines);
        Assert.Equal(expected.DiffCollapseCount, actual.DiffCollapseCount);
        Assert.Equal(expected.SkillCompactMode, actual.SkillCompactMode);
        Assert.Equal(expected.SkillHashMention, actual.SkillHashMention);
        Assert.Equal(expected.SessionLogging, actual.SessionLogging);
        Assert.Equal(expected.SessionNamingMode, actual.SessionNamingMode);
        Assert.Equal(expected.SessionRetentionDays, actual.SessionRetentionDays);
        Assert.Equal(expected.SessionSearchMaxResults, actual.SessionSearchMaxResults);
        Assert.Equal(expected.SessionShowName, actual.SessionShowName);
        Assert.Equal(expected.SessionTabTitle, actual.SessionTabTitle);
        Assert.Equal(expected.SessionTool, actual.SessionTool);
        Assert.Equal(expected.SessionSaveThinking, actual.SessionSaveThinking);
        Assert.Equal(expected.EmbeddedBackend, actual.EmbeddedBackend);
        Assert.Equal(expected.EmbeddedContextSize, actual.EmbeddedContextSize);
        Assert.Equal(expected.EmbeddedGpuLayers, actual.EmbeddedGpuLayers);
        Assert.Equal(expected.EmbeddedVramBudget, actual.EmbeddedVramBudget);
        Assert.Equal(expected.EmbeddedHfDownloadType, actual.EmbeddedHfDownloadType);
        Assert.Equal(expected.EmbeddedVision, actual.EmbeddedVision);
        Assert.Equal(expected.EmbeddedLlmServer, actual.EmbeddedLlmServer);
        Assert.Equal(expected.EmbeddedDrafter, actual.EmbeddedDrafter);
    }

    /// <summary>
    /// Every property the profile's JSON holds survives the hand-written copy (later on 2026-10-14, the Web UI review: a new setting left out of
    /// <see cref="AppSettings.Copy"/> was lost on the next save): each one set to something other than its default, by its type, through the
    /// source-generated contract, then the copy's JSON compared with the original's whole.
    /// </summary>
    [Fact]
    public void WindowPlaces_Forget_ClearsEveryWindowsPlace_AndCanKeepTheBrowsers()
    {
        // /window reset (2026-12-20): every int? …Left/…Top of the profile is a window's place, so one added later can't be missed by the reset.
        var places = ChatScreenTests.WindowPlaceProperties();
        Assert.Equal(16, places.Length);
        var data = new AppSettingsData();
        foreach (var place in places)
        {
            place.SetValue(data, 9);
        }

        WindowPlaces.Forget(data, keepBrowser: true);
        Assert.All(places, place => Assert.Equal(place.Name.StartsWith("BrowserWindow", StringComparison.Ordinal) ? 9 : null, (int?)place.GetValue(data)));
        WindowPlaces.Forget(data);
        Assert.All(places, place => Assert.Null(place.GetValue(data)));
    }

    [Fact]
    public void EveryProperty_SetOffItsDefault_SurvivesCopy()
    {
        var info = SettingsJsonContext.Default.AppSettingsData;
        var data = new AppSettingsData();
        var skipped = new List<string>();
        foreach (var property in info.Properties)
        {
            if (property.Set is null || property.Get is null)
            {
                continue;
            }

            object? current = property.Get(data);
            object? other = property.PropertyType switch
            {
                var t when t == typeof(bool) => !(bool)current!,
                var t when t == typeof(bool?) => current is true ? false : true,
                var t when t == typeof(int) => (int)current! + 7,
                var t when t == typeof(int?) => ((int?)current ?? 0) + 7,
                var t when t == typeof(long) => (long)current! + 7,
                var t when t == typeof(double) => (double)current! + 0.5,
                var t when t == typeof(double?) => ((double?)current ?? 0) + 0.5,
                var t when t == typeof(string) => "x-" + property.Name,
                var t when t == typeof(List<string>) => new List<string> { "x-" + property.Name },
                _ => null,
            };
            if (other is null)
            {
                skipped.Add(property.Name);
                continue;
            }

            property.Set(data, other);
        }

        string original = System.Text.Json.JsonSerializer.Serialize(data, info);
        string copied = System.Text.Json.JsonSerializer.Serialize(AppSettings.Copy(data), info);

        Assert.Equal(original, copied);
        Assert.True(skipped.Count < 20, "Too many settings of a type this test cannot set: " + string.Join(", ", skipped));
    }

    [Fact]
    public void EveryField_SurvivesCopy()
    {
        var full = FullyNonDefault();
        AssertSame(full, AppSettings.Copy(full));
    }

    [Fact]
    public void EveryField_SurvivesUpdateAndCurrent()
    {
        using var settings = new AppSettings(_dir);
        var full = FullyNonDefault();
        settings.Update(d =>
        {
            d.SchemaVersion = full.SchemaVersion;
            d.MonitorSetups = full.MonitorSetups;   // 2026-11-30
            d.MonitorProfileSetup = full.MonitorProfileSetup;
            d.ShortcutOffered = full.ShortcutOffered;
            d.ModelAvatar = full.ModelAvatar;
            d.UserAvatar = full.UserAvatar;
            d.EmbeddedBackend = full.EmbeddedBackend;
            d.EmbeddedContextSize = full.EmbeddedContextSize;
            d.EmbeddedGpuLayers = full.EmbeddedGpuLayers;
            d.EmbeddedVramBudget = full.EmbeddedVramBudget;
            d.EmbeddedHfDownloadType = full.EmbeddedHfDownloadType;
            d.EmbeddedVision = full.EmbeddedVision;
            d.EmbeddedLlmServer = full.EmbeddedLlmServer;
            d.EmbeddedDrafter = full.EmbeddedDrafter;
            d.CommandTypoIntercept = full.CommandTypoIntercept;
            d.KeepMessageHistory = full.KeepMessageHistory;
            d.DraftEditor = full.DraftEditor;
            d.HideExitAutocomplete = full.HideExitAutocomplete;
            d.EmojiPicker = full.EmojiPicker;
            d.ClearButton = full.ClearButton;
            d.InputGhost = full.InputGhost;
            d.TranscriptThumbnails = full.TranscriptThumbnails;
            d.Theme = full.Theme;
            d.MemoryMode = full.MemoryMode;
            d.PastePreviewLines = full.PastePreviewLines;
            d.QueueCancelMode = full.QueueCancelMode;
            d.QueueMode = full.QueueMode;
            d.TranscriptMarkdown = full.TranscriptMarkdown;
            d.WelcomeSplashMode = full.WelcomeSplashMode;
            d.MenuMaxHeight = full.MenuMaxHeight;
            d.ShowWorkingDirectory = full.ShowWorkingDirectory;
            d.ShowHeader = full.ShowHeader;
            d.ToolbarItems = full.ToolbarItems;
            d.ToolbarLastItems = full.ToolbarLastItems;
            d.PerformanceBarItems = full.PerformanceBarItems;
            d.PerformanceBarLastItems = full.PerformanceBarLastItems;
            d.BotChatMultiEmbedded = full.BotChatMultiEmbedded;
            d.BotChatMultiEmbeddedKill = full.BotChatMultiEmbeddedKill;
            d.PerformanceBarLook = full.PerformanceBarLook;
            d.ThemedBackground = full.ThemedBackground;
            d.ThemedExternalWindows = full.ThemedExternalWindows;
            d.ViewerLeft = full.ViewerLeft;
            d.ViewerTop = full.ViewerTop;
            d.LogWindowLeft = full.LogWindowLeft;
            d.LogWindowTop = full.LogWindowTop;
            d.VideoWindowLeft = full.VideoWindowLeft;
            d.VideoWindowTop = full.VideoWindowTop;
            d.WorkingDirectory = full.WorkingDirectory;
            d.LlmApiKey = full.LlmApiKey;
            d.LlmAutoCompactPercent = full.LlmAutoCompactPercent;
            d.LlmMaxTurns = full.LlmMaxTurns;
            d.LlmCompactKeepRecent = full.LlmCompactKeepRecent;
            d.LlmCompactShowSummary = full.LlmCompactShowSummary;
            d.GitLibEmail = full.GitLibEmail;
            d.GitLibName = full.GitLibName;
            d.ShellPolice = full.ShellPolice;
            d.ShellPoliceForbiddenStrings = [.. full.ShellPoliceForbiddenStrings];
            d.ShellPreferNative = full.ShellPreferNative;
            d.ShellPoliceWatch = full.ShellPoliceWatch;
            d.ShellPoliceStrings = full.ShellPoliceStrings;
            d.ShellPoliceDatabases = full.ShellPoliceDatabases;
            d.ShellPoliceAdmin = full.ShellPoliceAdmin;
            d.ShellPoliceProjectFile = full.ShellPoliceProjectFile;
            d.ShellIsolation = full.ShellIsolation;
            d.ShellIsolationNetwork = full.ShellIsolationNetwork;
            d.ShellIsolationHosts = [.. full.ShellIsolationHosts];
            d.ShellIsolationHostsInternet = full.ShellIsolationHostsInternet;
            d.ShellIsolationReadFolders = [.. full.ShellIsolationReadFolders];
            d.LlmCompactType = full.LlmCompactType;
            d.LlmContextLength = full.LlmContextLength;
            d.LlmMaxToolIterations = full.LlmMaxToolIterations;
            d.LlmModel = full.LlmModel;
            d.LlmReasoning = full.LlmReasoning;
            d.LlmRequestTimeoutSeconds = full.LlmRequestTimeoutSeconds;
            d.LlmToolCompactType = full.LlmToolCompactType;
            d.LlmOfferTools = full.LlmOfferTools;
            d.LlmOneLocalModel = full.LlmOneLocalModel;
            d.DockerServerOneAtATime = full.DockerServerOneAtATime;
            d.LlmTurnTimeoutSeconds = full.LlmTurnTimeoutSeconds;
            d.LlmUrl = full.LlmUrl;
            d.LlmUseFunVerbs = full.LlmUseFunVerbs; d.LlmShowThinking = full.LlmShowThinking; d.TranscriptCommandOutput = full.TranscriptCommandOutput; d.LlmPreserveThinking = full.LlmPreserveThinking; d.LlmSampling = LlmSamplingEntry.CopyAll(full.LlmSampling);
            d.TtsHttpUrl = full.TtsHttpUrl;
            d.TtsOutput = full.TtsOutput;
            d.TtsSource = full.TtsSource;
            d.TtsSpeed = full.TtsSpeed;
            d.TtsVoice = full.TtsVoice;
            d.TtsVoice2 = full.TtsVoice2;
            d.TtsVoiceMix = full.TtsVoiceMix;
            d.TtsVoicePreview = full.TtsVoicePreview;
            d.SttInput = full.SttInput;
            d.SttDestination = full.SttDestination;
            d.SttInterrupt = full.SttInterrupt;
            d.SttInterruptConfirmMs = full.SttInterruptConfirmMs;
            d.SttInterruptEchoGuard = full.SttInterruptEchoGuard;
            d.SttPushToTalkKey = full.SttPushToTalkKey;
            d.SttVoskModel = full.SttVoskModel;
            d.SttWake = full.SttWake;
            d.SttWakePhrase = full.SttWakePhrase;
            d.SttWhisperModel = full.SttWhisperModel;
            d.ToolsDisabled = full.ToolsDisabled;
            d.ToolsDollarMention = full.ToolsDollarMention;
            d.McpConnectTimeoutSeconds = full.McpConnectTimeoutSeconds;
            d.McpServers = full.McpServers;
            d.McpServersDisabled = full.McpServersDisabled;
            d.AskMaxChoices = full.AskMaxChoices;
            d.AskMaxQuestions = full.AskMaxQuestions;
            d.AskUser = full.AskUser;
            d.FileTools = full.FileTools;
            d.FileMentionFolderMode = full.FileMentionFolderMode;
            d.FileTreeMaxLength = full.FileTreeMaxLength;
            d.FileTreeShowSizes = full.FileTreeShowSizes;
            d.FileViewImageMaxPerCall = full.FileViewImageMaxPerCall;
            d.ImageEditQuality = full.ImageEditQuality;
            d.ImageEditMetadata = full.ImageEditMetadata;
            d.ImageEditOutputFolder = full.ImageEditOutputFolder;
            d.WebSearxngUrl = full.WebSearxngUrl;
            d.WebMetasearchEngines = full.WebMetasearchEngines;
            d.WebMetasearchSafeSearch = full.WebMetasearchSafeSearch;
            d.WebBrowserMode = full.WebBrowserMode;
            d.WebBrowserNetworkMode = full.WebBrowserNetworkMode;
            d.WebBrowserPath = full.WebBrowserPath;
            d.WebSearchMaxResults = full.WebSearchMaxResults;
            d.WebSearchMethod = full.WebSearchMethod;
            d.WebTools = full.WebTools;
            d.AgentSkills = full.AgentSkills;
            d.GlobalSkills = full.GlobalSkills;
            d.ExternalSkills = full.ExternalSkills;
            d.ProjectFile = full.ProjectFile;
            d.ReflectionAutoLearn = full.ReflectionAutoLearn;
            d.ReflectionCooldownMinutes = full.ReflectionCooldownMinutes;
            d.ReflectionCooldownMode = full.ReflectionCooldownMode;
            d.ReflectionIncludesSessions = full.ReflectionIncludesSessions;
            d.ReflectionMaxRequests = full.ReflectionMaxRequests;
            d.ReflectionMinToolCalls = full.ReflectionMinToolCalls;
            d.ReflectionReasoning = full.ReflectionReasoning;
            d.ReflectionWindow = full.ReflectionWindow;
            d.ReflectionYieldsToTurns = full.ReflectionYieldsToTurns;
            d.ReflectionEditsSupportingFiles = full.ReflectionEditsSupportingFiles;
            d.ReflectionMode = full.ReflectionMode;
            d.DiffMaxLines = full.DiffMaxLines;
            d.DiffCollapseCount = full.DiffCollapseCount;
            d.SkillCompactMode = full.SkillCompactMode;
            d.SkillHashMention = full.SkillHashMention;
            d.SessionLogging = full.SessionLogging;
            d.SessionNamingMode = full.SessionNamingMode;
            d.SessionRetentionDays = full.SessionRetentionDays;
            d.SessionSearchMaxResults = full.SessionSearchMaxResults;
            d.SessionShowName = full.SessionShowName;
            d.SessionTabTitle = full.SessionTabTitle;
            d.SessionTool = full.SessionTool;
            d.SessionSaveThinking = full.SessionSaveThinking;
            d.WebUi = full.WebUi;
            d.WebUiPort = full.WebUiPort;
            d.WebUiReach = full.WebUiReach;
            d.WebUiCommands = full.WebUiCommands;
            d.WebUiConnectionDetails = full.WebUiConnectionDetails;
            d.WebUiHomeControls = full.WebUiHomeControls;
            d.WebUiChatControls = full.WebUiChatControls;
            d.WebUiShoppingControls = full.WebUiShoppingControls;
            d.WebUiYouTubeControls = full.WebUiYouTubeControls;
            d.WebUiProfileTheme = full.WebUiProfileTheme;
            d.WebUiToken = full.WebUiToken;
            d.LlmServers = full.LlmServers;
            d.LlmServersPendingKey = full.LlmServersPendingKey;
        });

        AssertSame(full, settings.Current);
    }

    [Fact]
    public async Task EveryField_SurvivesARoundTripThroughTheFile()
    {
        var full = FullyNonDefault();
        using (var settings = new AppSettings(_dir))
        {
            settings.Update(d =>
            {
                d.SchemaVersion = full.SchemaVersion;
                d.MonitorSetups = full.MonitorSetups;   // 2026-11-30
                d.MonitorProfileSetup = full.MonitorProfileSetup;
                d.ShortcutOffered = full.ShortcutOffered;
                d.ModelAvatar = full.ModelAvatar;
                d.UserAvatar = full.UserAvatar;
                d.EmbeddedBackend = full.EmbeddedBackend;
                d.EmbeddedContextSize = full.EmbeddedContextSize;
                d.EmbeddedGpuLayers = full.EmbeddedGpuLayers;
                d.EmbeddedVramBudget = full.EmbeddedVramBudget;
                d.EmbeddedHfDownloadType = full.EmbeddedHfDownloadType;
                d.EmbeddedVision = full.EmbeddedVision;
                d.EmbeddedLlmServer = full.EmbeddedLlmServer;
                d.EmbeddedDrafter = full.EmbeddedDrafter;
                d.CommandTypoIntercept = full.CommandTypoIntercept;
                d.KeepMessageHistory = full.KeepMessageHistory;
                d.DraftEditor = full.DraftEditor;
                d.HideExitAutocomplete = full.HideExitAutocomplete;
                d.EmojiPicker = full.EmojiPicker;
                d.ClearButton = full.ClearButton;
                d.InputGhost = full.InputGhost;
                d.TranscriptThumbnails = full.TranscriptThumbnails;
                d.Theme = full.Theme;
                d.MemoryMode = full.MemoryMode;
                d.PastePreviewLines = full.PastePreviewLines;
                d.QueueCancelMode = full.QueueCancelMode;
                d.QueueMode = full.QueueMode;
                d.TranscriptMarkdown = full.TranscriptMarkdown;
                d.WelcomeSplashMode = full.WelcomeSplashMode;
                d.MenuMaxHeight = full.MenuMaxHeight;
                d.ShowWorkingDirectory = full.ShowWorkingDirectory;
                d.ShowHeader = full.ShowHeader;
                d.ToolbarItems = full.ToolbarItems;
                d.ToolbarLastItems = full.ToolbarLastItems;
                d.PerformanceBarItems = full.PerformanceBarItems;
                d.PerformanceBarLastItems = full.PerformanceBarLastItems;
                d.BotChatMultiEmbedded = full.BotChatMultiEmbedded;
                d.BotChatMultiEmbeddedKill = full.BotChatMultiEmbeddedKill;
                d.PerformanceBarLook = full.PerformanceBarLook;
                d.ThemedBackground = full.ThemedBackground;
                d.ThemedExternalWindows = full.ThemedExternalWindows;
                d.ViewerLeft = full.ViewerLeft;
                d.ViewerTop = full.ViewerTop;
                d.LogWindowLeft = full.LogWindowLeft;
                d.LogWindowTop = full.LogWindowTop;
                d.VideoWindowLeft = full.VideoWindowLeft;
                d.VideoWindowTop = full.VideoWindowTop;
                d.WorkingDirectory = full.WorkingDirectory;
                d.LlmApiKey = full.LlmApiKey;
                d.LlmAutoCompactPercent = full.LlmAutoCompactPercent;
                d.LlmMaxTurns = full.LlmMaxTurns;
                d.LlmCompactKeepRecent = full.LlmCompactKeepRecent;
                d.LlmCompactShowSummary = full.LlmCompactShowSummary;
                d.GitLibEmail = full.GitLibEmail;
                d.GitLibName = full.GitLibName;
                d.ShellPolice = full.ShellPolice;
                d.ShellPoliceForbiddenStrings = [.. full.ShellPoliceForbiddenStrings];
                d.ShellPreferNative = full.ShellPreferNative;
                d.ShellPoliceWatch = full.ShellPoliceWatch;
                d.ShellPoliceStrings = full.ShellPoliceStrings;
                d.ShellPoliceDatabases = full.ShellPoliceDatabases;
                d.ShellPoliceAdmin = full.ShellPoliceAdmin;
                d.ShellPoliceProjectFile = full.ShellPoliceProjectFile;
                d.ShellIsolation = full.ShellIsolation;
                d.ShellIsolationNetwork = full.ShellIsolationNetwork;
                d.ShellIsolationHosts = [.. full.ShellIsolationHosts];
            d.ShellIsolationHostsInternet = full.ShellIsolationHostsInternet;
                d.ShellIsolationReadFolders = [.. full.ShellIsolationReadFolders];
                d.LlmCompactType = full.LlmCompactType;
                d.LlmContextLength = full.LlmContextLength;
                d.LlmMaxToolIterations = full.LlmMaxToolIterations;
                d.LlmModel = full.LlmModel;
                d.LlmReasoning = full.LlmReasoning;
                d.LlmRequestTimeoutSeconds = full.LlmRequestTimeoutSeconds;
                d.LlmToolCompactType = full.LlmToolCompactType;
                d.LlmOfferTools = full.LlmOfferTools;
                d.LlmOneLocalModel = full.LlmOneLocalModel;
                d.DockerServerOneAtATime = full.DockerServerOneAtATime;
                d.LlmTurnTimeoutSeconds = full.LlmTurnTimeoutSeconds;
                d.LlmUrl = full.LlmUrl;
                d.LlmUseFunVerbs = full.LlmUseFunVerbs; d.LlmShowThinking = full.LlmShowThinking; d.TranscriptCommandOutput = full.TranscriptCommandOutput; d.LlmPreserveThinking = full.LlmPreserveThinking; d.LlmSampling = LlmSamplingEntry.CopyAll(full.LlmSampling);
                d.TtsHttpUrl = full.TtsHttpUrl;
                d.TtsOutput = full.TtsOutput;
                d.TtsSource = full.TtsSource;
                d.TtsSpeed = full.TtsSpeed;
                d.TtsVoice = full.TtsVoice;
                d.TtsVoice2 = full.TtsVoice2;
                d.TtsVoiceMix = full.TtsVoiceMix;
                d.TtsVoicePreview = full.TtsVoicePreview;
                d.SttInput = full.SttInput;
                d.SttDestination = full.SttDestination;
                d.SttInterrupt = full.SttInterrupt;
                d.SttInterruptConfirmMs = full.SttInterruptConfirmMs;
                d.SttInterruptEchoGuard = full.SttInterruptEchoGuard;
                d.SttPushToTalkKey = full.SttPushToTalkKey;
                d.SttVoskModel = full.SttVoskModel;
                d.SttWake = full.SttWake;
                d.SttWakePhrase = full.SttWakePhrase;
                d.SttWhisperModel = full.SttWhisperModel;
                d.ToolsDisabled = full.ToolsDisabled;
                d.ToolsDollarMention = full.ToolsDollarMention;
                d.McpConnectTimeoutSeconds = full.McpConnectTimeoutSeconds;
                d.McpServers = full.McpServers;
                d.McpServersDisabled = full.McpServersDisabled;
                d.AskMaxChoices = full.AskMaxChoices;
                d.AskMaxQuestions = full.AskMaxQuestions;
                d.AskUser = full.AskUser;
                d.FileTools = full.FileTools;
                d.FileMentionFolderMode = full.FileMentionFolderMode;
                d.FileTreeMaxLength = full.FileTreeMaxLength;
                d.FileTreeShowSizes = full.FileTreeShowSizes;
                d.FileViewImageMaxPerCall = full.FileViewImageMaxPerCall;
                d.ImageEditQuality = full.ImageEditQuality;
                d.ImageEditMetadata = full.ImageEditMetadata;
                d.ImageEditOutputFolder = full.ImageEditOutputFolder;
                d.WebSearxngUrl = full.WebSearxngUrl;
                d.WebMetasearchEngines = full.WebMetasearchEngines;
                d.WebMetasearchSafeSearch = full.WebMetasearchSafeSearch;
                d.WebBrowserMode = full.WebBrowserMode;
                d.WebBrowserNetworkMode = full.WebBrowserNetworkMode;
                d.WebBrowserPath = full.WebBrowserPath;
                d.WebSearchMaxResults = full.WebSearchMaxResults;
                d.WebSearchMethod = full.WebSearchMethod;
                d.WebTools = full.WebTools;
                d.AgentSkills = full.AgentSkills;
                d.GlobalSkills = full.GlobalSkills;
                d.ExternalSkills = full.ExternalSkills;
                d.ProjectFile = full.ProjectFile;
                d.ReflectionAutoLearn = full.ReflectionAutoLearn;
                d.ReflectionCooldownMinutes = full.ReflectionCooldownMinutes;
                d.ReflectionCooldownMode = full.ReflectionCooldownMode;
                d.ReflectionIncludesSessions = full.ReflectionIncludesSessions;
                d.ReflectionMaxRequests = full.ReflectionMaxRequests;
                d.ReflectionMinToolCalls = full.ReflectionMinToolCalls;
                d.ReflectionReasoning = full.ReflectionReasoning;
                d.ReflectionWindow = full.ReflectionWindow;
                d.ReflectionYieldsToTurns = full.ReflectionYieldsToTurns;
                d.ReflectionEditsSupportingFiles = full.ReflectionEditsSupportingFiles;
                d.ReflectionMode = full.ReflectionMode;
                d.DiffMaxLines = full.DiffMaxLines;
                d.DiffCollapseCount = full.DiffCollapseCount;
                d.SkillCompactMode = full.SkillCompactMode;
                d.SkillHashMention = full.SkillHashMention;
                d.SessionLogging = full.SessionLogging;
                d.SessionNamingMode = full.SessionNamingMode;
                d.SessionRetentionDays = full.SessionRetentionDays;
                d.SessionSearchMaxResults = full.SessionSearchMaxResults;
                d.SessionShowName = full.SessionShowName;
                d.SessionTabTitle = full.SessionTabTitle;
                d.SessionTool = full.SessionTool;
                d.SessionSaveThinking = full.SessionSaveThinking;
                d.WebUi = full.WebUi;
                d.WebUiPort = full.WebUiPort;
                d.WebUiReach = full.WebUiReach;
                d.WebUiCommands = full.WebUiCommands;
                d.WebUiConnectionDetails = full.WebUiConnectionDetails;
                d.WebUiHomeControls = full.WebUiHomeControls;
                d.WebUiChatControls = full.WebUiChatControls;
                d.WebUiShoppingControls = full.WebUiShoppingControls;
                d.WebUiYouTubeControls = full.WebUiYouTubeControls;
                d.WebUiProfileTheme = full.WebUiProfileTheme;
                d.WebUiToken = full.WebUiToken;
                d.LlmServers = full.LlmServers;
                d.LlmServersPendingKey = full.LlmServersPendingKey;
            });
            await settings.FlushAsync();
        }

        Assert.True(File.Exists(Profiles.ProfileFile(_dir, Profiles.DefaultName)));
        using var reloaded = new AppSettings(_dir);
        AssertSame(full, reloaded.Current);
        Assert.Equal(Profiles.ProfileFile(_dir, Profiles.DefaultName), reloaded.FilePath);
        Assert.Equal(Profiles.Directory(_dir, Profiles.DefaultName), reloaded.ProfileDirectory);
    }

    /// <summary><c>SQL connections offered</c> (later on 2026-09-23): not narrowed (null), none ([]) and a list each survive a save and a reload as themselves.</summary>
    [Fact]
    public async Task SqlConnectionsOffered_KeepsNullEmptyAndAList_ApartAcrossAReload()
    {
        foreach (var offered in new List<string>?[] { null, [], ["aw", "prod"] })
        {
            using (var settings = new AppSettings(_dir))
            {
                settings.Update(d => d.SqlConnectionsOffered = offered is null ? null : [.. offered]);
                await settings.FlushAsync();
            }

            using var reloaded = new AppSettings(_dir);
            Assert.Equal(offered, reloaded.Current.SqlConnectionsOffered);
        }

        Assert.Null(new AppSettingsData().SqlConnectionsOffered);   // every profile starts not narrowed
    }

    /// <summary><c>Timer tools</c> off by default since 2026-11-07 (the user's call, no migration): a profile that saved it on keeps it on, and one from before the key reads off.</summary>
    [Theory]
    [InlineData("\"TimerTools\": true, ", true)]
    [InlineData("\"TimerTools\": false, ", false)]
    [InlineData("", false)]
    public void TimerTools_ASavedValueStands_AndNoKeyReadsOff(string entry, bool expected)
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        File.WriteAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName), "{ " + entry + "\"SchemaVersion\": 2 }");

        using var settings = new AppSettings(_dir);

        Assert.Equal(expected, settings.Current.TimerTools);
    }

    /// <summary>
    /// The five picture-folder settings went (2026-12-13, Item #2: fixed names): a profile that still holds their keys loads, and its next
    /// save leaves them out.
    /// </summary>
    [Fact]
    public async Task ThePictureFolderKeys_StillLoad_AndTheNextSaveDropsThem()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        string file = Profiles.ProfileFile(_dir, Profiles.DefaultName);
        File.WriteAllText(file, """{ "ComfyOutputFolder": "x", "PastedImagesFolder": "x", "RenderOutputFolder": "x", "CameraOutputFolder": "x", "ScreenOutputFolder": "x", "TimerTools": true, "SchemaVersion": 2 }""");

        using (var settings = new AppSettings(_dir))
        {
            Assert.True(settings.Current.TimerTools);
            settings.Update(d => d.TimerTools = false);
            await settings.FlushAsync();
        }

        string saved = File.ReadAllText(file);
        foreach (string key in new[] { "ComfyOutputFolder", "PastedImagesFolder", "RenderOutputFolder", "CameraOutputFolder", "ScreenOutputFolder" })
        {
            Assert.DoesNotContain(key, saved, StringComparison.Ordinal);
        }
    }

    /// <summary><c>Web › Metasearch engines</c>: every engine (null), none ([]) and a list each survive a save and a reload as themselves.</summary>
    [Fact]
    public async Task WebMetasearchEngines_KeepsNullEmptyAndAList_ApartAcrossAReload()
    {
        foreach (var engines in new List<string>?[] { null, [], ["bing", "wikipedia"] })
        {
            using (var settings = new AppSettings(_dir))
            {
                settings.Update(d => d.WebMetasearchEngines = engines is null ? null : [.. engines]);
                await settings.FlushAsync();
            }

            using var reloaded = new AppSettings(_dir);
            Assert.Equal(engines, reloaded.Current.WebMetasearchEngines);
        }

        Assert.Null(new AppSettingsData().WebMetasearchEngines);   // every profile starts with all of them on
    }

    /// <summary><c>Show toolbar</c> (2026-09-29, a checklist): every item (null), none ([]) and a list each survive a save and a reload as themselves.</summary>
    [Fact]
    public async Task ToolbarItems_KeepsNullEmptyAndAList_ApartAcrossAReload()
    {
        foreach (var items in new List<string>?[] { null, [], ["usage", "path"] })
        {
            using (var settings = new AppSettings(_dir))
            {
                settings.Update(d => d.ToolbarItems = items is null ? null : [.. items]);
                await settings.FlushAsync();
            }

            using var reloaded = new AppSettings(_dir);
            Assert.Equal(items, reloaded.Current.ToolbarItems);
        }
    }

    [Fact]
    public void Current_IsASnapshot_NotTheLiveObject()
    {
        using var settings = new AppSettings(_dir);
        var a = settings.Current;
        a.LlmModel = "mutated-locally";
        a.ToolsDisabled.Add("read_file");
        Assert.Equal("", settings.Current.LlmModel);
        Assert.Equal(["gitlib_delete", "unc_delete", "docker_remove", "docker_prune", "ha_todo", "service_start_type"], settings.Current.ToolsDisabled);   // ha_todo since 2026-10-07; the default: gitlib_delete since 2026-09-20, zip and unzip from 2026-09-21 until 2026-10-26, unc_delete since 2026-09-30, docker_remove and docker_prune since 2026-10-02 (delete was here until later that day, gitlib_discard until 2026-09-23); the local Add never reached the store
    }

    [Fact]
    public void Copy_DeepCopiesTheDisabledToolsList()
    {
        var full = FullyNonDefault();
        var copy = AppSettings.Copy(full);
        copy.ToolsDisabled.Add("zip");
        Assert.Equal(["read_file", "web_search"], full.ToolsDisabled);
        copy.McpServersDisabled.Add("chrome");
        Assert.Equal(["docker"], full.McpServersDisabled);   // the second list (2026-09-20), deep-copied like the first
    }

    [Fact]
    public void Update_RaisesChangedWithTheNewSnapshot()
    {
        using var settings = new AppSettings(_dir);
        AppSettingsData? seen = null;
        settings.Changed += d => seen = d;
        settings.Update(d => d.TtsVoice = "af_bella");
        Assert.NotNull(seen);
        Assert.Equal("af_bella", seen.TtsVoice);
    }

    [Fact]
    public void Update_ThrowingSubscriberDoesNotPropagate()
    {
        using var settings = new AppSettings(_dir);
        settings.Changed += _ => throw new Exception("subscriber");
        var caught = Record.Exception(() => settings.Update(d => d.TtsVoice = "af_bella"));
        Assert.Null(caught);
        Assert.Equal("af_bella", settings.Current.TtsVoice);
    }

    [WindowsFact]
    public void ProfileFile_MissingFields_LoadWithDefaults()
    {
        // A literal, not a round trip of the current type: round-tripping proves nothing about
        // files written by an older build.
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        File.WriteAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName),
            "{ \"SchemaVersion\": 1, \"LlmUrl\": \"http://old:1234/v1\" }");

        using var settings = new AppSettings(_dir);
        AssertOldShapeLoaded(settings.Current);
    }

    /// <summary>
    /// The Unix side of <see cref="ProfileFile_MissingFields_LoadWithDefaults"/> (2026-10-06, the macOS build): an old profile with no
    /// shell loads the platform's default, zsh. The rest of that test's defaults are not OS-worded and are pinned there.
    /// </summary>
    [UnixFact]
    public void ProfileFile_MissingFields_LoadTheMacsShellDefault()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        File.WriteAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName), "{ \"SchemaVersion\": 1, \"LlmUrl\": \"http://old:1234/v1\" }");

        using var settings = new AppSettings(_dir);
        Assert.Equal("zsh", settings.Current.ShellDefault);
        Assert.Equal(NeonSidekick.Shell.ShellKinds.PlatformDefault, settings.Current.ShellDefault);
        Assert.Equal("http://old:1234/v1", settings.Current.LlmUrl);
    }

    /// <summary>
    /// A JSON null in a list or a string that is never null in code is its default again (the second 2026-10-04 review: the copy
    /// threw; the third: every such field, LlmModel's .Trim() at /settings among them); a nullable one still reads null.
    /// </summary>
    [Fact]
    public void ProfileFile_NullLists_LoadAsTheirDefaults_AndAnUpdateCopies()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        string path = Profiles.ProfileFile(_dir, Profiles.DefaultName);
        File.WriteAllText(path,
            "{ \"SchemaVersion\": 2, \"ToolsDisabled\": null, \"ShellCommandAllowed\": null, \"ShellPoliceForbiddenStrings\": null, \"ShellCodeLanguages\": null, \"McpServersDisabled\": null, \"LlmModel\": null, \"LlmUrl\": null, \"ToolbarItems\": null }");
        var defaults = new AppSettingsData();

        using (var settings = new AppSettings(_dir))
        {
            Assert.Equal(defaults.LlmModel, settings.Current.LlmModel);
            Assert.Equal(defaults.LlmUrl, settings.Current.LlmUrl);
            Assert.Null(settings.Current.ToolbarItems);
            Assert.Equal(defaults.ToolsDisabled, settings.Current.ToolsDisabled);
            Assert.Empty(settings.Current.ShellCommandAllowed);
            Assert.Equal(defaults.ShellPoliceForbiddenStrings, settings.Current.ShellPoliceForbiddenStrings);
            Assert.Equal(defaults.ShellCodeLanguages, settings.Current.ShellCodeLanguages);
            Assert.Empty(settings.Current.McpServersDisabled);
            settings.Update(d => d.TtsSpeed = 1.2);
            Assert.Null(Shell.ForbiddenStrings.Find("rm -rf /", settings.Current.ShellPoliceForbiddenStrings));
        }

        Assert.Equal(defaults.ShellPoliceForbiddenStrings, Profiles.ReadProfileFile(path).ShellPoliceForbiddenStrings);
    }

    /// <summary>
    /// The forbidden strings' defaults (2026-10-08) are a fresh profile's alone: a profile saved before, its list empty, keeps
    /// it empty (the fresh <c>ToolsDisabled</c>'s way); one saved without the field gets the defaults.
    /// </summary>
    [Fact]
    public void ProfileFile_ASavedEmptyForbiddenList_StaysEmpty_AMissingOneGetsTheDefaults()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        string path = Profiles.ProfileFile(_dir, Profiles.DefaultName);
        File.WriteAllText(path, "{ \"SchemaVersion\": 2, \"ShellPoliceForbiddenStrings\": [] }");
        using (var settings = new AppSettings(_dir))
        {
            Assert.Empty(settings.Current.ShellPoliceForbiddenStrings);
        }

        File.WriteAllText(path, "{ \"SchemaVersion\": 2 }");
        using (var settings = new AppSettings(_dir))
        {
            Assert.Equal(Shell.ForbiddenStrings.Defaults, settings.Current.ShellPoliceForbiddenStrings);
        }
    }

    /// <summary>
    /// The user avatar's default (2026-10-13, the user's call: 🙊; none until then; 🧿 from 2026-10-18; 🙊 again since 2026-11-01): a profile saved before then holds
    /// an explicit null and reads as 🙊, one that cleared it holds an empty string and keeps none, and one with no key at all reads as 🙊.
    /// </summary>
    [Theory]
    [InlineData("\"UserAvatar\": null, ", "🙊")]
    [InlineData("\"UserAvatar\": \"\", ", "")]
    [InlineData("\"UserAvatar\": \"🦉\", ", "🦉")]
    [InlineData("", "🙊")]
    public void ProfileFile_UserAvatar_NullIsTheDefault_EmptyIsNone(string entry, string expected)
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        File.WriteAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName), "{ " + entry + "\"SchemaVersion\": 1 }");

        using var settings = new AppSettings(_dir);
        Assert.Equal(expected, settings.Current.UserAvatar);
    }

    [Fact]
    public void ProfileFile_WithARetiredOrRenamedField_LoadsAndKeepsTheOthers()
    {
        // Show profile name went with the hint row's profile corner (2026-09-15); a profile.json
        // written before then still carries it, and the reader skips what it does not know. The
        // same for a key renamed since (2026-09-17: ThinkingFunVerbs is LlmUseFunVerbs now): no
        // migration, the user's call — the old key is skipped and the default stands. The same
        // again on 2026-09-18: CopyUserText is CopyUserPrompt, and the on/off WebBrowserAllowLan
        // became the WebBrowserNetworkMode picker (a LAN user re-picks once); later that day
        // SkillSlashCommands went with its feature, so the key is a retired one too. On 2026-09-19 the
        // row LLM tools became Model › Offer tools and the key followed (LlmOfferTools): a profile that had
        // it off comes back on once, the user's call over a migration.
        // Later still on 2026-09-19 the Files and Web rows took their tab's prefix (File /tree max length,
        // Web › SearXNG URL, …) and six keys followed: TreeMaxLength, TreeShowSizes, MentionFolderMode,
        // FileStaleGuard, ViewImageMaxPerCall and SearxngUrl are old spellings now, skipped the same way.
        // Later still that day Reflection verbose went altogether: a retired key, skipped like ShowProfileName.
        // Later still on 2026-09-19 FileStaleLineNumberGuard went with edit_lines (the eight file tools folded into four): retired, skipped the same way.
        // On 2026-09-24 the on/off WelcomeSplash became the WelcomeSplashMode pick: no migration (the user's call), so an old off is fullsize again (image since 2026-10-20).
        // On 2026-09-28 ComfyPictureStripSync went (the user's call: the strip and the viewer always follow each other): retired, skipped the same way.
        // On 2026-10-04 BotChatPreloadedSkills became BotChatLimitedSkills (no migration) and BotChatSkillMode went: both skipped the same way.
        // Later on 2026-10-04 BotChatImages, BotChatTxt2ImgWorkflow and BotChatImg2ImgWorkflow went for BotChatComfy and
        // BotChatLimitedComfyWorkflows (the user's call, no migration): retired, skipped the same way.
        // On 2026-09-30 the five GitNative* keys became GitLib* (the rows' new labels): old spellings, skipped the same way.
        // On 2026-10-05 SqliteProtectionMode became SqliteMode and ShellPoliceOutsidePaths became ShellPolice (the user's calls, no migration).
        // On 2026-10-10 claude_code_advisor was retired with its six ClaudeCodeAdvisor* keys (the user's call): skipped the same way.
        // On 2026-10-23 the tool bridge went with ShellToolBridge and ShellCodeMaxToolCalls (the user's call, no migration): skipped the same way.
        // On 2026-10-27 BotChatComfy and BotChatSkills went (the user's ask: the limited lists alone say, no migration): skipped the same way.
        // On 2026-11-16 WebUiVideoFilesOverFunnel went (the user's call, 2026-11-14: video files play over Funnel always): skipped the same way.
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        File.WriteAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName),
            "{ \"SchemaVersion\": 1, \"WebUiVideoFilesOverFunnel\": true, \"WebUiProfileTheme\": false, \"BotChatImages\": true, \"BotChatTxt2ImgWorkflow\": \"flux\", \"BotChatImg2ImgWorkflow\": \"edit\", \"LlmUrl\": \"http://old:1234/v1\", \"ShowProfileName\": false, \"ThinkingFunVerbs\": true, \"LlmUseFunVerbs\": true, \"SpeechOutputEnabled\": true, \"CopyUserText\": false, \"WebBrowserAllowLan\": true, \"SkillSlashCommands\": false, \"LlmTools\": false, \"FileLineNumbers\": true, \"FileStaleLineNumberGuard\": true, \"TreeMaxLength\": 750, \"SearxngUrl\": \"http://old:8080\", \"ReflectionVerbose\": false, \"WelcomeSplash\": false, \"ComfyPictureStripSync\": \"disabled\", \"GitNativeTools\": true, \"GitNativeEmail\": \"me@example.com\", \"GitNativeLogMaxCommits\": 50, \"BotChatPreloadedSkills\": [\"haiku\"], \"BotChatSkillMode\": \"prompt-writer-only\", \"SqliteProtectionMode\": \"read-write\", \"ShellPoliceOutsidePaths\": false, \"ClaudeCodeAdvisor\": true, \"ClaudeCodeAdvisorContext\": \"recent\", \"ClaudeCodeAdvisorCallsPerTurn\": 5, \"ClaudeCodeAdvisorModel\": \"opus\", \"ClaudeCodeAdvisorEffort\": \"high\", \"ClaudeCodeAdvisorConfirm\": true, \"ShellToolBridge\": true, \"ShellCodeMaxToolCalls\": 7, \"ShellCodeTimeoutSeconds\": 42, \"BotChatComfy\": true, \"BotChatSkills\": true }");

        using var settings = new AppSettings(_dir);
        Assert.Equal("http://old:1234/v1", settings.Current.LlmUrl);
        Assert.True(settings.Current.LlmUseFunVerbs);
        Assert.False(settings.Current.TtsOutput);   // the old key, skipped
        Assert.Equal("internet", settings.Current.WebBrowserNetworkMode);   // the retired switch, skipped
        Assert.Equal("off", settings.Current.WelcomeSplashMode);   // the retired switch, skipped (2026-09-24); image since 2026-10-20, off (the default) since 2026-10-21
        Assert.True(settings.Current.ComfyPictureStrip);   // its neighbour untouched by the retired ComfyPictureStripSync key (2026-09-28)
        Assert.True(settings.Current.SkillHashMention);   // its neighbour untouched by the retired SkillSlashCommands key
        Assert.Null(settings.Current.BotChatLimitedSkills);   // the renamed BotChatPreloadedSkills is not carried over (2026-10-04), nor the retired BotChatSkills (2026-10-27)
        Assert.Null(settings.Current.BotChatLimitedComfyWorkflows);   // nor the retired BotChatImages and two workflow pickers (later on 2026-10-04), nor BotChatComfy (2026-10-27)
        Assert.True(settings.Current.LlmOfferTools);   // the renamed key, skipped; the default stands
        Assert.Equal(["gitlib_delete", "unc_delete", "docker_remove", "docker_prune", "ha_todo", "service_start_type"], settings.Current.ToolsDisabled);   // ha_todo since 2026-10-07; no ToolsDisabled key in the old file: the default fills it (a saved [] or ["delete"] would stand)
        Assert.Equal(WorkingDirectory.DefaultTreeLength, settings.Current.FileTreeMaxLength);   // the old TreeMaxLength key, skipped
        Assert.Equal("", settings.Current.WebSearxngUrl);   // the old SearxngUrl key, skipped
        // On 2026-09-30 the Git native rows became GitLib and their keys followed (the user's pick: no migration).
        Assert.False(settings.Current.GitLibTools);   // the old GitNativeTools key, skipped
        Assert.Equal("", settings.Current.GitLibEmail);
        Assert.Equal(AppSettingsData.DefaultGitLibLogMaxCommits, settings.Current.GitLibLogMaxCommits);
        Assert.Equal("read-only", settings.Current.SqliteMode);   // the old SqliteProtectionMode key, skipped (2026-10-05)
        Assert.True(settings.Current.ShellPolice);   // the old ShellPoliceOutsidePaths key, skipped: the police reads on (2026-10-05)
        Assert.Equal(42, settings.Current.ShellCodeTimeoutSeconds);   // the retired bridge keys beside it skipped, their neighbour read (2026-10-23)
        Assert.Equal("brief", settings.Current.AdvisorContext);   // the retired ClaudeCodeAdvisorContext is not the profile advisors' (2026-10-10)
        Assert.False(settings.Current.AdvisorConfirm);   // nor ClaudeCodeAdvisorConfirm
        Assert.Equal("", settings.Current.ClaudeCodeModel);   // nor is ClaudeCodeAdvisorModel read as /claude's model
        Assert.False(settings.Current.WebUiProfileTheme);   // read as written beside the retired WebUiVideoFilesOverFunnel (2026-11-16)
        Assert.Equal(1, settings.Current.SchemaVersion);   // read as written; the compiled default is 2
        Assert.Equal(2, new AppSettingsData().SchemaVersion);
    }

    [Fact]
    public void ProfileFile_WithTheInterruptOnAndTheWakeWordOff_LoadsWithTheInterruptOff()
    {
        // The interrupt needs the wake word (2026-09-13); a profile saved before that rule is
        // normalised on load, and the file only follows at the next save.
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        File.WriteAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName),
            "{ \"SchemaVersion\": 1, \"SttWake\": false, \"SttInterrupt\": true, \"SttInput\": true }");

        using var settings = new AppSettings(_dir);

        Assert.False(settings.Current.SttInterrupt);
        Assert.False(settings.Current.SttWake);
        Assert.True(settings.Current.SttInput);
        Assert.Contains("\"SttInterrupt\": true", File.ReadAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName)));   // untouched until a save
    }

    // ── the keys encrypted on load (2026-09-28) ─────────────────────────────

    [Fact]
    public void ProfileFile_WithPlainKeys_IsEncryptedOnLoad_AndWrittenBack()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        string path = Profiles.ProfileFile(_dir, Profiles.DefaultName);
        File.WriteAllText(path, "{ \"SchemaVersion\": 2, \"LlmUrl\": \"http://192.168.1.101:1234\", \"LlmApiKey\": \"sk-llm\", \"AnthropicApiKey\": \"sk-ant-x\", \"HomeAssistantToken\": \"ha-y\" }");

        using (var settings = new AppSettings(_dir))
        {
            var current = settings.Current;
            // The single key moved onto the URL's entry (2026-12-09, Item #6: the migration), encrypted there.
            Assert.Equal(NeonSidekick.Llm.LlmEndpoint.DefaultApiKey, current.LlmApiKey);
            var entry = Assert.Single(current.LlmServers!);
            Assert.Equal("http://192.168.1.101:1234/v1", entry.Url);
            Assert.True(NeonSidekick.Sql.WindowsCredentials.IsProtected(entry.ApiKey!));
            Assert.True(NeonSidekick.Sql.WindowsCredentials.IsProtected(current.AnthropicApiKey));
            Assert.True(NeonSidekick.Sql.WindowsCredentials.IsProtected(current.HomeAssistantToken));
            Assert.Equal("sk-llm", SettingsSecrets.Reveal(entry.ApiKey));
            Assert.Equal("sk-ant-x", SettingsSecrets.Reveal(current.AnthropicApiKey));
            Assert.Equal("ha-y", SettingsSecrets.Reveal(current.HomeAssistantToken));
        }

        // Written back at once, not at the next save: the plain values are gone from the file.
        string json = File.ReadAllText(path);
        Assert.DoesNotContain("sk-llm", json);
        Assert.DoesNotContain("sk-ant-x", json);
        Assert.DoesNotContain("ha-y", json);

        // A second load has nothing to encrypt and leaves the file alone.
        using (new AppSettings(_dir))
        {
        }

        Assert.Equal(json, File.ReadAllText(path));
    }

    [Fact]
    public void ProfileFile_WithThePlaceholderKey_IsLeftAlone()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        string path = Profiles.ProfileFile(_dir, Profiles.DefaultName);
        const string Json = "{ \"SchemaVersion\": 2, \"LlmApiKey\": \"empty\", \"AnthropicApiKey\": \"\" }";
        File.WriteAllText(path, Json);

        using var settings = new AppSettings(_dir);

        Assert.Equal(NeonSidekick.Llm.LlmEndpoint.DefaultApiKey, settings.Current.LlmApiKey);
        Assert.Equal(Json, File.ReadAllText(path));   // nothing to encrypt: never rewritten
    }

    /// <summary>The home's root file, as the app before 2026-10-16 wrote it: the pointer and the home-wide shortcut flag.</summary>
    private const string LeftoverRootJson = "{ \"SchemaVersion\": 2, \"Profile\": \"work\", \"ShortcutOffered\": true }";

    private string RootFile => Path.Combine(_dir, "settings.json");

    [Fact]
    public async Task SwitchProfile_FlushesTheOldOne_LoadsTheOther_AndRaisesChanged()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model" });
        using var settings = new AppSettings(_dir);
        settings.Update(d => d.LlmModel = "default-model");   // pending in the debounce
        AppSettingsData? seen = null;
        settings.Changed += d => seen = d;

        await settings.SwitchProfileAsync("work");

        Assert.Equal("work", settings.ProfileName);
        Assert.Equal("work-model", settings.Current.LlmModel);
        Assert.Equal("work-model", seen?.LlmModel);
        // The debounced edit landed in the old profile's file, not the new one.
        Assert.Contains("default-model", File.ReadAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName)));
        Assert.DoesNotContain("default-model", File.ReadAllText(Profiles.ProfileFile(_dir, "work")));

        // And an edit after the switch goes to the new profile.
        settings.Update(d => d.LlmModel = "work-2");
        await settings.FlushAsync();
        Assert.Contains("work-2", File.ReadAllText(Profiles.ProfileFile(_dir, "work")));
        Assert.DoesNotContain("work-2", File.ReadAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName)));
    }

    /// <summary>Every launch opens <c>neon</c> (2026-10-16, the user's call): a switch lasts for its run only.</summary>
    [Fact]
    public async Task APlainLaunch_AfterASwitch_OpensNeon()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model" });
        using (var settings = new AppSettings(_dir))
        {
            await settings.SwitchProfileAsync("work");
            Assert.Equal("work", settings.ProfileName);
        }

        using var relaunched = new AppSettings(_dir);
        Assert.Equal(Profiles.DefaultName, relaunched.ProfileName);
        Assert.Equal("work-model", Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work")).LlmModel);   // the profile itself is kept
    }

    /// <summary>A root <c>settings.json</c> left from before 2026-10-16 is never read, nor touched (the user's pick: left on disk, ignored).</summary>
    [Fact]
    public async Task ALeftoverRootFile_IsIgnored_AndLeftByteForByte()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        Directory.CreateDirectory(_dir);
        File.WriteAllText(RootFile, LeftoverRootJson);

        using (var settings = new AppSettings(_dir))
        {
            Assert.Equal(Profiles.DefaultName, settings.ProfileName);
            Assert.False(settings.ShortcutOffered);   // the home-wide flag is not carried over
            await settings.MarkShortcutOfferedAsync();
            await settings.SwitchProfileAsync("work");
        }

        Assert.Equal(LeftoverRootJson, File.ReadAllText(RootFile));
    }

    /// <summary>Nothing writes a root <c>settings.json</c> any more: a fresh home, a switch, a mark.</summary>
    [Fact]
    public async Task NoRootFile_IsEverCreated()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        using (var settings = new AppSettings(_dir))
        {
            await settings.MarkShortcutOfferedAsync();
            await settings.SwitchProfileAsync("work");
            settings.Update(d => d.LlmModel = "x");
            await settings.FlushAsync();
        }

        using (new AppSettings(_dir, "work"))
        {
        }

        Assert.False(File.Exists(RootFile));
    }

    /// <summary>
    /// The shortcut offer's flag is each profile's (2026-10-16): false until marked, marking <c>neon</c> leaves <c>work</c> unasked,
    /// and a relaunch on <c>neon</c> keeps it, written at once (no debounce).
    /// </summary>
    [Fact]
    public async Task ShortcutOffered_IsPerProfile_AndKeptAcrossALaunch()
    {
        Profiles.Create(_dir, "work", new AppSettingsData());
        using (var settings = new AppSettings(_dir))
        {
            Assert.False(settings.ShortcutOffered);
            await settings.MarkShortcutOfferedAsync();
            Assert.True(settings.ShortcutOffered);
            Assert.Contains("\"ShortcutOffered\": true", File.ReadAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName)));

            await settings.SwitchProfileAsync("work");
            Assert.False(settings.ShortcutOffered);
        }

        using var relaunched = new AppSettings(_dir);
        Assert.True(relaunched.ShortcutOffered);
        using var work = new AppSettings(_dir, "work");
        Assert.False(work.ShortcutOffered);
    }

    /// <summary>A hand-written <c>null</c> is "not asked yet", and the rest of the file still loads.</summary>
    [Fact]
    public void ShortcutOffered_NullInTheFile_LoadsAsUnasked()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        File.WriteAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName), "{ \"SchemaVersion\": 2, \"LlmModel\": \"kept\", \"ShortcutOffered\": null }");

        using var settings = new AppSettings(_dir);

        Assert.False(settings.ShortcutOffered);
        Assert.Equal("kept", settings.Current.LlmModel);
    }

    /// <summary>A plain reset keeps the flag (the profile was asked); <c>reset all</c> clears it, so the profile is asked again.</summary>
    [Fact]
    public async Task ShortcutOffered_KeptByAPlainReset_ClearedByResetAll()
    {
        using var settings = new AppSettings(_dir);
        await settings.MarkShortcutOfferedAsync();

        await settings.ResetProfileAsync(Profiles.DefaultName);
        Assert.True(settings.ShortcutOffered);

        await settings.ResetProfileAsync(Profiles.DefaultName, all: true);
        Assert.False(settings.ShortcutOffered);
    }

    /// <summary>
    /// <c>--profile</c> / <c>NEONSIDEKICK_PROFILE</c> (2026-09-26): the named profile loads in its listed spelling, and the
    /// launch's log names it.
    /// </summary>
    [Fact]
    public async Task ProfileOverride_LoadsThatProfile_InItsListedSpelling()
    {
        Profiles.Create(_dir, "Work", new AppSettingsData { LlmModel = "work-model" });
        var notes = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { if (e.Category == "Settings") notes.Add(e.Message); };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        try
        {
            using var settings = new AppSettings(_dir, "WORK");
            Assert.Equal("Work", settings.ProfileName);
            Assert.Equal("work-model", settings.Current.LlmModel);
            Assert.EndsWith(Path.Combine("profiles", "Work", Profiles.FileName), settings.FilePath);

            settings.Update(d => d.LlmModel = "work-2");
            await settings.FlushAsync();
            Assert.Contains("work-2", File.ReadAllText(Profiles.ProfileFile(_dir, "Work")));
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        Assert.Contains(AppSettings.LoadedProfileNotice("Work"), notes);
        Assert.Equal("Loading profile \"Work\" for this launch.", AppSettings.LoadedProfileNotice("Work"));
    }

    [Fact]
    public void ProfileOverride_Default_OnAFreshHome_Loads()
    {
        Assert.True(Profiles.Exists(_dir, Profiles.DefaultName));

        using var settings = new AppSettings(_dir, Profiles.DefaultName);

        Assert.Equal(Profiles.DefaultName, settings.ProfileName);
    }

    /// <summary>A temporary profile named on purpose loads.</summary>
    [Fact]
    public void ProfileOverride_LoadsATemporaryProfile()
    {
        Profiles.Create(_dir, "_test", new AppSettingsData { LlmModel = "test-model" });

        using var settings = new AppSettings(_dir, "_test");

        Assert.Equal("_test", settings.ProfileName);
        Assert.Equal("test-model", settings.Current.LlmModel);
    }

    [Theory]
    [InlineData("ghost")]
    [InlineData("..")]
    public void ProfileOverride_Unknown_Throws_NamingTheProfilesThere(string name)
    {
        Profiles.Create(_dir, "work", new AppSettingsData());

        var ex = Assert.Throws<ArgumentException>(() => new AppSettings(_dir, name));

        Assert.StartsWith(AppSettings.UnknownProfileMessage(name, Profiles.List(_dir)), ex.Message);
        Assert.Contains("neon, work", ex.Message);
    }

    [Fact]
    public async Task SwitchProfile_ToADirectoryWithoutAFile_LoadsDefaults()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, "empty"));
        using var settings = new AppSettings(_dir);
        settings.Update(d => d.LlmModel = "default-model");

        await settings.SwitchProfileAsync("empty");

        AssertSame(new AppSettingsData(), settings.Current);
    }

    [Fact]
    public void Constructor_CreatesTheGlobalAndTheProfilesSkillsFolders()
    {
        // 2026-09-18, the user's call: both roots exist from the first start, so a skill can be
        // dropped in without making the folder first.
        using var settings = new AppSettings(_dir);

        Assert.True(Directory.Exists(settings.GlobalSkillsDirectory));
        Assert.True(Directory.Exists(settings.ProfileSkillsDirectory));
        Assert.Equal(Path.Combine(_dir, "skills"), settings.GlobalSkillsDirectory);
        Assert.Equal(Path.Combine(Profiles.Directory(_dir, Profiles.DefaultName), "skills"), settings.ProfileSkillsDirectory);
    }

    [Fact]
    public async Task SwitchProfile_CreatesTheNewProfilesSkillsFolder_NeverAnothers()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, "work"));
        Directory.CreateDirectory(Profiles.Directory(_dir, "other"));
        using var settings = new AppSettings(_dir);
        Assert.False(Directory.Exists(Path.Combine(Profiles.Directory(_dir, "work"), "skills")));

        await settings.SwitchProfileAsync("work");

        Assert.True(Directory.Exists(settings.ProfileSkillsDirectory));
        Assert.EndsWith(Path.Combine("work", "skills"), settings.ProfileSkillsDirectory);
        Assert.False(Directory.Exists(Path.Combine(Profiles.Directory(_dir, "other"), "skills")));   // nothing is created for a look
    }

    [Fact]
    public async Task ResetProfile_TheLoadedOne_KeepsItsSkillsFolder()
    {
        using var settings = new AppSettings(_dir);
        Directory.Delete(settings.ProfileSkillsDirectory);

        await settings.ResetProfileAsync(Profiles.DefaultName);

        Assert.True(Directory.Exists(settings.ProfileSkillsDirectory));
    }

    [Fact]
    public void SkillsFolderWarning_IsPinned()
    {
        Assert.Equal(@"Could not create the skills folder C:\x\skills: denied", AppSettings.SkillsFolderWarning(@"C:\x\skills", "denied"));
    }

    /// <summary>Both custom commands folders are made on a load (2026-10-30, the custom commands plan), so a file can be dropped in at once.</summary>
    [Fact]
    public void Constructor_CreatesBothCustomCommandsFolders()
    {
        using var settings = new AppSettings(_dir);

        Assert.Equal(Path.Combine(Profiles.Directory(_dir, Profiles.DefaultName), "commands"), settings.ProfileCustomCommandsDirectory);
        Assert.Equal(Path.Combine(_dir, "commands"), settings.GlobalCustomCommandsDirectory);
        Assert.True(Directory.Exists(settings.ProfileCustomCommandsDirectory));
        Assert.True(Directory.Exists(settings.GlobalCustomCommandsDirectory));
    }

    [Fact]
    public void Constructor_CreatesTheProfilesSplashFolder()
    {
        // 2026-09-22, the user's ask: nothing created it before, so using a profile's own splash
        // pictures meant making the folder by hand. Empty, it is no splash at all — SplashImages
        // reads a folder with no picture as none and the embedded set stands. Under the images folder as splash since
        // 2026-10-10 (the user's call), so a load makes the images folder too.
        using var settings = new AppSettings(_dir);

        Assert.True(Directory.Exists(settings.ProfileSplashDirectory));
        Assert.Equal(Path.Combine(Profiles.Directory(_dir, Profiles.DefaultName), "images", "splash"), settings.ProfileSplashDirectory);
        Assert.Equal(settings.ProfileImagesDirectory, Path.GetDirectoryName(settings.ProfileSplashDirectory));
        Assert.False(Directory.Exists(Path.Combine(Profiles.Directory(_dir, Profiles.DefaultName), "splash")));   // the old place is never made
        Assert.Equal(SplashImages.ProfileFolderName, Path.GetFileName(settings.ProfileSplashDirectory));
        Assert.Null(SplashImages.FromDirectory(settings.ProfileSplashDirectory));   // made, but empty: the embedded set is still in force
    }

    /// <summary>
    /// The ComfyUI workflows in each configs folder (2026-11-23, the user's call, no migration): the profile's made at a load, the old
    /// top-level comfy folders neither made nor read.
    /// </summary>
    [Fact]
    public void ComfyFolders_SitInEachConfigsFolder()
    {
        using var settings = new AppSettings(_dir);
        string profile = Profiles.Directory(_dir, Profiles.DefaultName);

        Assert.Equal(Path.Combine(profile, "configs", "comfy"), settings.ProfileComfyDirectory);
        Assert.Equal(Path.Combine(_dir, "configs", "comfy"), settings.GlobalComfyDirectory);
        Assert.True(Directory.Exists(settings.ProfileComfyDirectory));
        Assert.False(Directory.Exists(Path.Combine(profile, "comfy")));
        Assert.Equal(settings.ProfileComfyDirectory, AppSettings.ProfileComfyDirectoryOf(profile));
        Assert.Equal(settings.GlobalComfyDirectory, AppSettings.GlobalComfyDirectoryOf(_dir));

        Directory.CreateDirectory(Path.Combine(_dir, "comfy"));
        File.WriteAllText(Path.Combine(_dir, "comfy", "old.json"), "{\"1\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"{{prompt}}\"}}}");
        Assert.Empty(new NeonSidekick.Comfy.ComfyWorkflowCatalog(() => [settings.ProfileComfyDirectory, settings.GlobalComfyDirectory]).Workflows);
    }

    [Fact]
    public async Task SwitchProfile_CreatesTheNewProfilesSplashFolder_NeverAnothers()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, "work"));
        Directory.CreateDirectory(Profiles.Directory(_dir, "other"));
        using var settings = new AppSettings(_dir);
        Assert.False(Directory.Exists(Path.Combine(Profiles.Directory(_dir, "work"), "images")));

        await settings.SwitchProfileAsync("work");

        Assert.True(Directory.Exists(settings.ProfileSplashDirectory));
        Assert.EndsWith(Path.Combine("work", "images", "splash"), settings.ProfileSplashDirectory);
        Assert.False(Directory.Exists(Path.Combine(Profiles.Directory(_dir, "other"), "images")));   // nothing is created for a look
    }

    [Fact]
    public async Task ResetProfile_TheLoadedOne_KeepsItsSplashFolder()
    {
        using var settings = new AppSettings(_dir);
        Directory.Delete(settings.ProfileSplashDirectory);

        await settings.ResetProfileAsync(Profiles.DefaultName);

        Assert.True(Directory.Exists(settings.ProfileSplashDirectory));
    }

    [Fact]
    public async Task CopyProfileSettings_IntoTheLoadedOne_ReplacesTheData_AndNoPendingSaveLandsAfter()
    {
        // /profile pull (2026-09-28): the loaded profile's pending save is flushed first, so it cannot bring the old values back.
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model", WorkingDirectory = @"C:\work-sandbox" });
        using var settings = new AppSettings(_dir);
        settings.Update(d => { d.LlmModel = "mine"; d.WorkingDirectory = @"C:\mine"; });
        AppSettingsData? raised = null;
        settings.Changed += data => raised = data;

        await settings.CopyProfileSettingsAsync("work", Profiles.DefaultName);
        await Task.Delay(400);   // past the debounce: a save scheduled by the Update would have landed by now

        Assert.Equal("work-model", settings.Current.LlmModel);
        Assert.Equal(@"C:\mine", settings.Current.WorkingDirectory);   // the loaded profile's own, kept
        Assert.Equal("work-model", raised?.LlmModel);
        var file = Profiles.ReadProfileFile(settings.FilePath);
        Assert.Equal("work-model", file.LlmModel);
        Assert.Equal(@"C:\mine", file.WorkingDirectory);
        Assert.Equal(Profiles.DefaultName, settings.ProfileName);
    }

    /// <summary>A pull into the loaded profile keeps its session retention (2026-12-07, review #29).</summary>
    [Fact]
    public async Task CopyProfileSettings_IntoTheLoadedOne_KeepsItsSessionRetention()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model", SessionRetentionDays = 30 });
        using var settings = new AppSettings(_dir);
        settings.Update(d => d.SessionRetentionDays = 0);

        await settings.CopyProfileSettingsAsync("work", Profiles.DefaultName);

        Assert.Equal("work-model", settings.Current.LlmModel);
        Assert.Equal(0, settings.Current.SessionRetentionDays);
        Assert.Equal(0, Profiles.ReadProfileFile(settings.FilePath).SessionRetentionDays);
    }

    [Fact]
    public async Task CopyProfileSettings_FromTheLoadedOne_TakesItsUnsavedValues_AndLeavesItAlone()
    {
        // /profile push (2026-09-28): an edit still inside its debounce goes along.
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model" });
        using var settings = new AppSettings(_dir);
        settings.Update(d => d.LlmModel = "mine");
        bool raised = false;
        settings.Changed += _ => raised = true;

        await settings.CopyProfileSettingsAsync(Profiles.DefaultName, "work");

        Assert.Equal("mine", Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work")).LlmModel);
        Assert.Equal("mine", settings.Current.LlmModel);
        Assert.False(raised);
    }

    [Fact]
    public async Task CopyProfileSettings_AnUnknownName_Throws()
    {
        using var settings = new AppSettings(_dir);

        await Assert.ThrowsAsync<ArgumentException>(() => settings.CopyProfileSettingsAsync("ghost", Profiles.DefaultName));
        await Assert.ThrowsAsync<ArgumentException>(() => settings.CopyProfileSettingsAsync(Profiles.DefaultName, "ghost"));
    }

    [Fact]
    public void Reload_RemakesTheProfileFolders()
    {
        using var settings = new AppSettings(_dir);
        Directory.Delete(settings.ProfileSplashDirectory);
        Directory.Delete(settings.ProfileSkillsDirectory);

        settings.Reload();

        Assert.True(Directory.Exists(settings.ProfileSplashDirectory));
        Assert.True(Directory.Exists(settings.ProfileSkillsDirectory));
    }

    [Fact]
    public void SplashFolderWarning_IsPinned()
    {
        Assert.Equal(@"Could not create the splash folder C:\x\splash: denied", AppSettings.SplashFolderWarning(@"C:\x\splash", "denied"));
    }

    [Fact]
    public async Task SwitchProfile_UnknownName_Throws()
    {
        using var settings = new AppSettings(_dir);
        await Assert.ThrowsAsync<ArgumentException>(() => settings.SwitchProfileAsync("ghost"));
        Assert.Equal(Profiles.DefaultName, settings.ProfileName);
    }

    [Fact]
    public async Task ResetProfile_TheLoadedOne_All_FlushesThenLoadsTheDefaults_AndRaisesChanged()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model" });
        using var settings = new AppSettings(_dir);
        await settings.SwitchProfileAsync("work");
        File.WriteAllText(Path.Combine(settings.ProfileDirectory, "persona.md"), "You are Rex.");
        settings.Update(d => d.LlmModel = "work-2");   // pending in the debounce: must not land after the reset
        var seen = new List<AppSettingsData>();
        settings.Changed += seen.Add;

        await settings.ResetProfileAsync("WORK", all: true);

        Assert.Equal("work", settings.ProfileName);
        AssertSame(new AppSettingsData(), settings.Current);
        Assert.Single(seen);
        AssertSame(new AppSettingsData(), seen[0]);
        Assert.Equal("You are Rex.", File.ReadAllText(Path.Combine(settings.ProfileDirectory, "persona.md")));   // the sidekick's files stay through a reset (2026-09-20)

        // The debounce never fires again: the file stays at the defaults.
        await Task.Delay(TimeSpan.FromMilliseconds(800));
        Assert.DoesNotContain("work-2", File.ReadAllText(Profiles.ProfileFile(_dir, "work")));
        Assert.DoesNotContain("work-model", File.ReadAllText(Profiles.ProfileFile(_dir, "work")));

        // And an edit after the reset lands as usual.
        settings.Update(d => d.LlmModel = "work-3");
        await settings.FlushAsync();
        Assert.Contains("work-3", File.ReadAllText(Profiles.ProfileFile(_dir, "work")));
    }

    [Fact]
    public async Task Reload_ReadsTheFileAgain_DropsThePendingSave_AndRaisesChanged()
    {
        // /profile reload (2026-09-21): the hand-edited file wins over the debounced save, and a missing file is the defaults.
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model" });
        using var settings = new AppSettings(_dir);
        await settings.SwitchProfileAsync("work");
        settings.Update(d => d.LlmModel = "work-2");   // pending in the debounce: must not land after the reload
        string file = Profiles.ProfileFile(_dir, "work");
        File.WriteAllText(file, JsonSerializer.Serialize(new AppSettingsData { LlmModel = "by-hand", TtsSpeed = 1.4 }, SettingsJsonContext.Default.AppSettingsData));
        var seen = new List<AppSettingsData>();
        settings.Changed += seen.Add;

        settings.Reload();

        Assert.Equal("by-hand", settings.Current.LlmModel);
        Assert.Equal(1.4, settings.Current.TtsSpeed);
        Assert.Equal("work", settings.ProfileName);
        Assert.Single(seen);
        Assert.Equal("by-hand", seen[0].LlmModel);
        await Task.Delay(TimeSpan.FromMilliseconds(800));
        Assert.Contains("by-hand", File.ReadAllText(file));   // the debounce never fired
        Assert.DoesNotContain("work-2", File.ReadAllText(file));

        // An edit after the reload lands as usual, over the reloaded values.
        settings.Update(d => d.LlmModel = "work-3");
        await settings.FlushAsync();
        Assert.Contains("work-3", File.ReadAllText(file));
        Assert.Contains("1.4", File.ReadAllText(file));

        // The file gone: the defaults, as a launch would find.
        File.Delete(file);
        settings.Reload();
        AssertSame(new AppSettingsData(), settings.Current);
    }

    /// <summary>
    /// A <c>chmod 600</c> on the profile's file outlasts the app's saves (2026-12-16, the Mac pass: every exit writes the file, and the move put the new
    /// file's default mode in its place); a wider mode than the umask gives is kept whole too, and a file saved for the first time is as before.
    /// </summary>
    [UnixFact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task AProfileFilesMode_OutlastsEverySave()
    {
        const UnixFileMode Own = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        const UnixFileMode Shared = Own | UnixFileMode.GroupRead | UnixFileMode.GroupWrite;
        using var settings = new AppSettings(_dir);
        settings.Update(d => d.TtsSpeed = 1.1);
        await settings.FlushAsync();   // the first save: no file to take a mode from

        foreach (var mode in new[] { Own, Shared })
        {
            File.SetUnixFileMode(settings.FilePath, mode);
            UnixFileMode? temp = null;
            settings.WriteHook = () =>
            {
                temp = File.GetUnixFileMode(Directory.EnumerateFiles(Path.GetDirectoryName(settings.FilePath)!, "*.tmp").Single());
                return Task.CompletedTask;
            };
            await settings.FlushAsync();   // the exit's write, nothing changed
            settings.WriteHook = null;
            Assert.Equal(mode, temp);
            Assert.Equal(mode, File.GetUnixFileMode(settings.FilePath));

            Profiles.WriteProfileFile(settings.FilePath, Profiles.ReadProfileFile(settings.FilePath));   // a push, a reset, a load's write-back
            Assert.Equal(mode, File.GetUnixFileMode(settings.FilePath));
        }

        Assert.Equal(1.1, Profiles.ReadProfileFile(settings.FilePath).TtsSpeed, 3);
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(settings.FilePath)!, "*.tmp"));
    }

    // ── Two writers on one profile file (2026-10-26, the review's R24) ─────────────────────────────────────

    /// <summary>The other copy's /profile push: the file rewritten whole, one section changed.</summary>
    private static void PushInto(string file, Action<AppSettingsData> change)
    {
        var data = Profiles.ReadProfileFile(file);
        change(data);
        Profiles.WriteProfileFile(file, data);
    }

    [Fact]
    public async Task APushIntoTheProfile_FromAnotherCopy_SurvivesThisOnesNextSave_AndIsTakenIntoItsData()
    {
        using var settings = new AppSettings(_dir);
        settings.Update(d => d.TtsSpeed = 1.1);
        await settings.FlushAsync();
        PushInto(settings.FilePath, d => d.ToolbarItems = ["clock", "files"]);

        settings.Update(d => d.TtsSpeed = 1.3);   // this side's own change, made after the push
        await settings.FlushAsync();

        var onDisk = Profiles.ReadProfileFile(settings.FilePath);
        Assert.Equal(["clock", "files"], onDisk.ToolbarItems);
        Assert.Equal(1.3, onDisk.TtsSpeed);
        Assert.Equal(["clock", "files"], settings.Current.ToolbarItems);   // the running app follows what it wrote
        var seen = new List<AppSettingsData>();
        settings.Changed += seen.Add;
        Assert.True(settings.OutsideChangesReady);
        var lines = settings.TakeOutsideChanges();
        Assert.StartsWith("ToolbarItems: ", Assert.Single(lines), StringComparison.Ordinal);
        Assert.Single(seen);
        Assert.Empty(settings.TakeOutsideChanges());   // handed over once
        Assert.Single(seen);
    }

    [Fact]
    public async Task AChangeMadeOnBothSides_KeepsThisSides()
    {
        using var settings = new AppSettings(_dir);
        PushInto(settings.FilePath, d => { d.LlmModel = "theirs"; d.Theme = "noir"; });
        settings.Update(d => d.LlmModel = "ours");
        await settings.FlushAsync();

        var onDisk = Profiles.ReadProfileFile(settings.FilePath);
        Assert.Equal("ours", onDisk.LlmModel);
        Assert.Equal("noir", onDisk.Theme);   // what only they changed is still taken
        Assert.Equal("ours", settings.Current.LlmModel);
    }

    [Fact]
    public async Task TwoCopiesSaving_EachKeepsTheOthersChanges()
    {
        using var first = new AppSettings(_dir);
        using var second = new AppSettings(_dir);
        first.Update(d => d.TtsSpeed = 1.2);
        await first.FlushAsync();
        second.Update(d => d.LlmModel = "second");
        await second.FlushAsync();
        first.Update(d => d.Theme = "noir");
        await first.FlushAsync();

        var onDisk = Profiles.ReadProfileFile(first.FilePath);
        Assert.Equal(1.2, onDisk.TtsSpeed);
        Assert.Equal("second", onDisk.LlmModel);
        Assert.Equal("noir", onDisk.Theme);
        Assert.True(second.PollOutsideChanges());   // the live look takes the first's
        Assert.Equal("noir", second.Current.Theme);
        Assert.Equal(1.2, second.Current.TtsSpeed);
    }

    [Fact]
    public async Task ThePoll_TakesAnOutsideChangeOnce_AndNothingAfterItsOwnSave()
    {
        using var settings = new AppSettings(_dir);
        settings.Update(d => d.TtsSpeed = 1.2);
        await settings.FlushAsync();
        Assert.False(settings.PollOutsideChanges());   // its own write is no outside change (the file read back as written)
        Assert.False(settings.OutsideChangesReady);

        PushInto(settings.FilePath, d => d.KeepMessageHistory = !d.KeepMessageHistory);   // any switch (CopyUserPrompt until it retired, 2026-12-05)
        bool hints = !settings.Current.KeepMessageHistory;
        var seen = new List<AppSettingsData>();
        settings.Changed += seen.Add;
        Assert.True(settings.PollOutsideChanges());
        Assert.Equal(hints, settings.Current.KeepMessageHistory);
        Assert.Empty(seen);   // raised when the screen takes them
        Assert.Single(settings.TakeOutsideChanges());
        Assert.Single(seen);
        Assert.False(settings.PollOutsideChanges());   // the file as last seen: nothing read

        settings.Update(d => d.TtsSpeed = 1.4);
        await settings.FlushAsync();
        Assert.False(settings.PollOutsideChanges());
        Assert.Empty(settings.TakeOutsideChanges());
        Assert.Equal(hints, Profiles.ReadProfileFile(settings.FilePath).KeepMessageHistory);
    }

    [Fact]
    public async Task AHandEdit_BetweenASaveAndAReload_SurvivesTheSave()
    {
        using var settings = new AppSettings(_dir);
        settings.Update(d => d.TtsSpeed = 1.1);
        await settings.FlushAsync();
        PushInto(settings.FilePath, d => d.LlmModel = "by-hand");   // /profile edit, saved in the editor
        settings.Update(d => d.TtsSpeed = 1.2);
        await settings.FlushAsync();

        settings.Reload();

        Assert.Equal("by-hand", settings.Current.LlmModel);
        Assert.Equal(1.2, settings.Current.TtsSpeed);
        Assert.Empty(settings.TakeOutsideChanges());   // a reload starts afresh: its Changed carried everything
    }

    [Fact]
    public async Task AResetMadeElsewhere_IsNotUndoneByThisOnesSave()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model", Theme = "noir" });
        using var settings = new AppSettings(_dir, "work");
        Profiles.Reset(_dir, "work");   // from the other copy: /profile reset work

        settings.Update(d => d.TtsSpeed = 1.3);
        await settings.FlushAsync();

        var onDisk = Profiles.ReadProfileFile(settings.FilePath);
        Assert.Equal(new AppSettingsData().Theme, onDisk.Theme);
        Assert.Equal(1.3, onDisk.TtsSpeed);
    }

    [Fact]
    public void ChangedElsewhere_LinesArePinned()
    {
        Assert.Equal("Changed elsewhere TtsSpeed: 1 → 1.2", AppSettings.OutsideChangeLogLine("TtsSpeed: 1 → 1.2"));
        Assert.Equal("(" + NoticeGlyphs.Profile + "profile \"work\" changed outside this window; 2 settings taken)", ProfileText.ChangedElsewhereNotice("work", 2));
        Assert.Equal("(" + NoticeGlyphs.Profile + "profile \"work\" changed outside this window; 1 setting taken)", ProfileText.ChangedElsewhereNotice("work", 1));
    }

    [Fact]
    public async Task ResetProfile_TheLoadedOne_KeepsItsCurrentUrlsPathsAndKeys()
    {
        // 2026-09-27: a plain reset keeps Profiles.ResetKeptSettings — the pending save's values, since the flush comes first.
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model", TtsSpeed = 1.4 });
        using var settings = new AppSettings(_dir);
        await settings.SwitchProfileAsync("work");
        settings.Update(d => { d.LlmModel = "work-2"; d.LlmUrl = "http://llm:1234/v1"; d.ObsidianVault = @"D:\Vault"; });
        var seen = new List<AppSettingsData>();
        settings.Changed += seen.Add;

        await settings.ResetProfileAsync("work");

        Assert.Equal("work-2", settings.Current.LlmModel);
        Assert.Equal("http://llm:1234/v1", settings.Current.LlmUrl);
        Assert.Equal(@"D:\Vault", settings.Current.ObsidianVault);
        Assert.Equal(new AppSettingsData().TtsSpeed, settings.Current.TtsSpeed);
        Assert.Equal("work-2", Assert.Single(seen).LlmModel);
        Assert.Equal("work-2", Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work")).LlmModel);
    }

    [Fact]
    public async Task ResetProfile_AnotherOne_LeavesTheLoadedDataAlone()
    {
        Profiles.Create(_dir, "work", new AppSettingsData { LlmModel = "work-model", TtsSpeed = 1.4 });
        Directory.CreateDirectory(Profiles.ConfigsDirectory(Profiles.Directory(_dir, "work")));
        File.WriteAllText(Profiles.ConfigPath(Profiles.Directory(_dir, "work"), "memory.json"), "[]");
        using var settings = new AppSettings(_dir);
        settings.Update(d => d.LlmModel = "default-model");
        int changes = 0;
        settings.Changed += _ => changes++;

        await settings.ResetProfileAsync("work");

        Assert.True(File.Exists(Profiles.ConfigPath(Profiles.Directory(_dir, "work"), "memory.json")));   // the memories stay (2026-09-20)
        Assert.Equal(0, changes);
        Assert.Equal(Profiles.DefaultName, settings.ProfileName);
        Assert.Equal("default-model", settings.Current.LlmModel);
        var work = Profiles.ReadProfileFile(Profiles.ProfileFile(_dir, "work"));
        Assert.Equal("work-model", work.LlmModel);   // kept (2026-09-27)
        Assert.Equal(new AppSettingsData().TtsSpeed, work.TtsSpeed);
        await settings.FlushAsync();
        Assert.Contains("default-model", File.ReadAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName)));
    }

    [Fact]
    public async Task ResetProfile_UnknownName_Throws()
    {
        using var settings = new AppSettings(_dir);
        await Assert.ThrowsAsync<ArgumentException>(() => settings.ResetProfileAsync("ghost"));
        Assert.Equal(Profiles.DefaultName, settings.ProfileName);
    }

    private static void AssertOldShapeLoaded(AppSettingsData s)
    {
        Assert.Equal("http://old:1234/v1", s.LlmUrl);
        Assert.Equal("af_heart", s.TtsVoice);
        Assert.Equal("", s.TtsHttpUrl);   // the default, empty since 2026-10-05
        Assert.False(s.TtsOutput);
        Assert.False(s.SttInput);
        Assert.False(s.SttWake);
        Assert.Equal("hey neon", s.SttWakePhrase);
        Assert.Equal("F4", s.SttPushToTalkKey);
        Assert.Equal(1.2, s.TtsSpeed);   // 1.0 until 2026-09-18
        Assert.Equal("ggml-base.en.bin", s.SttWhisperModel);
        Assert.False(s.SttInterrupt);
        Assert.Equal("none", s.LlmReasoning);
        Assert.Equal("am_eric", s.TtsVoice2);   // the defaults since 2026-09-16 fill the missing fields
        Assert.Equal(80, s.TtsVoiceMix);
        Assert.Equal("read-only", s.MemoryMode);   // the default since 2026-11-20
        Assert.Equal(100, s.SttInterruptEchoGuard);
        Assert.Equal(200, s.SttInterruptConfirmMs);   // 150 until 2026-09-17
        Assert.Equal("", s.WorkingDirectory);
        Assert.True(s.CommandTypoIntercept);
        Assert.True(s.KeepMessageHistory);   // 2026-09-25
        Assert.True(s.HideExitAutocomplete);
        Assert.False(s.EmojiPicker);   // off by default since 2026-12-05 (the user's call)
        Assert.True(s.ClearButton);   // 2026-12-05
        Assert.True(s.InputGhost);   // 2026-12-14
        Assert.Equal(0, s.LlmContextLength);
        Assert.Equal("summary", s.LlmCompactType);
        Assert.Equal(2, s.LlmCompactKeepRecent);
        Assert.False(s.LlmCompactShowSummary);   // 2026-09-21: the one notice line unless asked
        Assert.Equal(90, s.LlmAutoCompactPercent);   // 85 until 2026-10-12
        Assert.Equal(0, s.LlmMaxTurns);
        Assert.Equal(10000, s.LlmMaxToolIterations);
        Assert.Equal("small", s.TranscriptThumbnails);
        Assert.Equal("cyberpunk", s.Theme);   // the default since 2026-12-19 (synthwave from 2026-11-07)
        Assert.Equal(500, s.FileTreeMaxLength);
        Assert.True(s.FileTreeShowSizes);
        Assert.Equal(10, s.FileViewImageMaxPerCall);   // 2026-09-19 (a constant 4 in the tool until then)
        Assert.True(s.LlmOfferTools);
        Assert.True(s.LlmOneLocalModel);   // 2026-11-10: today's behavior
        Assert.True(s.DockerServerOneAtATime);
        Assert.False(s.LlmUseFunVerbs);
        Assert.False(s.LlmShowThinking);   // off by default since 2026-12-06 (the user's ask)
        Assert.False(s.LlmPreserveThinking);
        Assert.Null(s.LlmSampling);
        Assert.Null(s.LlmServers);   // nothing saved, so a blank URL asks nothing (the scan setting, "off" since 2026-09-29, retired 2026-12-11)
        Assert.False(s.WebTools);   // on until 2026-09-29 (the user's call: every tool group off in a fresh profile)
        Assert.False(s.TimerTools);   // on until 2026-11-07 (the user's call)
        Assert.Equal("auto", s.WebBrowserMode);
        Assert.Equal("", s.WebBrowserPath);
        Assert.Equal("internet", s.WebBrowserNetworkMode);
        Assert.Equal("", s.WebSearxngUrl);
        Assert.Equal(20, s.WebSearchMaxResults);
        Assert.Equal(1, AppSettingsData.MinWebSearchMaxResults);
        Assert.Equal(20, AppSettingsData.MaxWebSearchMaxResults);
        Assert.Equal(20, AppSettingsData.DefaultWebSearchMaxResults);
        Assert.True(s.TtsVoicePreview);
        Assert.Equal("compact", s.LlmToolCompactType);
        Assert.False(s.FileTools);   // on until 2026-09-29, with the web tools
        Assert.False(s.ObsidianTools || s.SqlTools || s.ComfyTools || s.HomeAssistantTools);   // the four integrations too, the same day
        Assert.False(s.EmbeddedLlmServer);   // the embedded model's switch: off since 2026-10-21 (the user's call: no server on by default; on from 2026-09-29)
        Assert.True(s.EmbeddedDrafter);   // MTP (2026-09-29): on
        Assert.Equal(50, s.PlanGapPasses);   // 2026-10-21, the user's ask (5 until then)
        Assert.Equal(50, s.CodeAuditPasses);   // since 2026-12-05, the user's ask; 5 until then
        Assert.Equal("metasearch", s.WebSearchMethod);   // the user's call, 2026-11-06
        Assert.Null(s.WebMetasearchEngines);   // all of them, so one added later starts on
        Assert.Equal("off", s.WebMetasearchSafeSearch);   // the user's call, 2026-11-06
        // The Ask tab (2026-09-15): the tool on, ten questions of ten choices; a choice needs two, so the choices floor is 2.
        Assert.True(s.AskUser);
        Assert.Equal(10, s.AskMaxQuestions);
        Assert.Equal(10, s.AskMaxChoices);
        Assert.Equal("in-process", s.TtsSource);
        Assert.Equal("vosk-model-small-en-us-0.15", s.SttVoskModel);
        Assert.Equal("remain", s.FileMentionFolderMode);
        Assert.True(s.AgentSkills);
        Assert.True(s.GlobalSkills);   // 2026-10-13: on by default, the user's pick
        Assert.False(s.ExternalSkills);
        Assert.True(s.ProjectFile);   // later on 2026-09-19: the notes read unless the toggle (the Options tab of /skills since 2026-10-01) says not
        Assert.Equal("protected", s.SkillCompactMode);
        Assert.True(s.TranscriptMarkdown);
        Assert.Equal("off", s.WelcomeSplashMode);   // 2026-09-18; a pick since 2026-09-24 (on was fullsize; image since 2026-10-20; off since 2026-10-21, the user's call)
        Assert.Equal("full", s.MenuMaxHeight);   // 2026-10-01; three-quarters until later that day
        Assert.False(s.ShowWorkingDirectory);   // 2026-09-18; off by default since 2026-09-21
        Assert.True(s.ShowHeader);   // 2026-10-01, the user's ask
        Assert.Null(s.ToolbarItems);   // 2026-09-21 as a switch, on; every item since the checklist, 2026-09-29
        Assert.Null(s.ToolbarLastItems);   // what a bare /toolbar brings back: the defaults until it hides a list (later on 2026-09-30)
        Assert.Null(s.PerformanceBarItems);   // the performance bar (2026-09-29): off, the user's call; no meter checked since the checklist, 2026-09-30; null the defaults since 2026-10-02, the user's ask (CTX among them since 2026-11-30)
        Assert.Null(s.PerformanceBarLastItems);   // what a bare /perfbar brings back: CPU, RAM, GPU and VRAM until it hides one (2026-09-30)
        Assert.Equal("led", s.PerformanceBarLook);   // the look (later on 2026-09-29); led since 2026-10-02, the user's ask (text before)
        Assert.Equal(NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Fit, s.EmbeddedVramBudget);       // fit since 2026-12-11 (the user's pick; 91 from 2026-12-02, 89 from 2026-11-12, 92 from 2026-11-06, 91 from 2026-09-30, off from later on 2026-09-29)
        Assert.Equal("parallel", s.EmbeddedHfDownloadType);   // 2026-09-30, the user's pick
        Assert.Equal(0, s.EmbeddedContextSize);       // fit (later on 2026-09-29; 32768 until then)
        Assert.True(s.ThemedBackground);   // 2026-10-03
        Assert.True(s.ThemedExternalWindows);   // later on 2026-09-27 (ThemedViewer until 2026-10-03)
        Assert.Null(s.ViewerLeft);   // 2026-09-28: Windows' own place until the viewer first closes
        Assert.Null(s.ViewerTop);
        Assert.Null(s.LogWindowLeft);   // 2026-10-02: Windows' own place until the log window first closes
        Assert.Null(s.LogWindowTop);
        Assert.Null(s.VideoWindowLeft);   // 2026-10-05: Windows' own place until the video window first closes
        Assert.Null(s.VideoWindowTop);
        Assert.Equal("", s.DraftEditor);   // 2026-09-19: the shell's default for .txt
        // The Sessions tab (2026-09-18): logging and the tool on, the model writes the title (the first line until later that day), kept forever, ten hits.
        Assert.True(s.SessionLogging);
        Assert.Equal("model-written", s.SessionNamingMode);
        Assert.Equal(365, s.SessionRetentionDays);   // 365 days since 2026-12-07 (the user's ask); 30 from 2026-12-05; 0, forever, until then
        Assert.Equal(10, s.SessionSearchMaxResults);
        Assert.Equal("profile", s.SessionTabTitle);   // the terminal tab names the profile alone (2026-12-07, the user's call)
        Assert.Equal("model-written", s.SessionShowName);   // the rule above the input row names the session (later on 2026-09-18); a model-written or typed name alone since 2026-12-05 (the user's ask; all until then)
        Assert.True(s.SessionTool);
        Assert.False(s.SessionSaveThinking);
        // The message queue (2026-09-18): automatic (Queue messages on until 2026-10-09), a cancelled reply empties it.
        Assert.Equal("automatic", s.QueueMode);
        Assert.Equal("automatic", QueueMode.Default);
        Assert.Equal("hold", s.QueueCancelMode);   // hold until 2026-09-20, empty until 2026-12-12
        // The paste preview (2026-09-16): 25 lines of a collapsed paste under the sent line, 0 = the label alone.
        Assert.Equal(25, s.PastePreviewLines);
        Assert.Equal(25, PasteBlocks.DefaultPreviewLines);
        Assert.Equal(200, PasteBlocks.MaxPreviewLines);
        Assert.True(s.SkillHashMention);
        Assert.True(s.ToolsDollarMention);   // 2026-09-19
        Assert.Equal([NeonSidekick.Llm.Tools.GitDeleteTool.ToolName, NeonSidekick.Llm.Tools.UncDeleteTool.ToolName, NeonSidekick.Llm.Tools.DockerRemoveTool.ToolName, NeonSidekick.Llm.Tools.DockerPruneTool.ToolName, NeonSidekick.Llm.Tools.HaTodoTool.ToolName, NeonSidekick.Llm.Tools.ServiceStartTypeTool.ToolName], s.ToolsDisabled);   // ha_todo since 2026-10-07; docker_remove and docker_prune since 2026-10-02; unc_delete since 2026-09-30; gitlib_delete since 2026-09-20 (the user's call; gitlib_discard with it until 2026-09-23, the user's call again), zip and unzip from 2026-09-21 until 2026-10-26; delete was opt-in from 2026-09-20 until later on 2026-09-21 (the user's call both times); a saved list stands
        // The git tools (2026-09-20): on, 500 patch lines (20–5000), 20 commits (1–200).
        Assert.False(s.GitLibTools);   // off by default since later on 2026-09-21 (on from 2026-09-20): the model reaches git through the shell unless the profile opts in
        Assert.Equal(500, s.GitLibDiffMaxLines);
        Assert.Equal(20, s.GitLibLogMaxCommits);
        Assert.Equal("", s.GitLibEmail);   // the /gituser pair (2026-09-21): not set until typed
        Assert.Equal("", s.GitLibName);
        // The shell tools (2026-09-21): ask before anything runs, nothing allowed for good, PowerShell, 180 s (1–3600) under a 600 s cap (10–3600), 30,000 chars of output (2000–500000).
        Assert.Equal("off", s.ShellCommandPolicy);   // "ask" until 2026-09-29 (the user's call)
        Assert.Equal("off", NeonSidekick.Shell.CommandPolicy.Default);
        Assert.Empty(s.ShellCommandAllowed);
        Assert.Equal("powershell", s.ShellDefault);
        Assert.Equal("powershell", NeonSidekick.Shell.ShellKinds.Default);
        Assert.Equal(180, s.ShellTimeoutSeconds);
        Assert.Equal(1, AppSettingsData.MinShellTimeoutSeconds);
        Assert.Equal(3600, AppSettingsData.MaxShellTimeoutSeconds);
        Assert.Equal(600, s.ShellForegroundCapSeconds);
        Assert.Equal(10, AppSettingsData.MinShellForegroundCapSeconds);
        Assert.Equal(3600, AppSettingsData.MaxShellForegroundCapSeconds);
        Assert.Equal(30000, s.ShellOutputMaxChars);
        Assert.Equal(2000, AppSettingsData.MinShellOutputMaxChars);
        Assert.Equal(500000, AppSettingsData.MaxShellOutputMaxChars);
        // execute_code (2026-09-21): every language the machine has, 300 s (1–3600), 50 tool calls a run (1–500).
        Assert.Equal(["powershell", "python", "node"], s.ShellCodeLanguages);
        Assert.Equal(["powershell", "python", "node"], NeonSidekick.Shell.CodeLanguages.Default);
        Assert.Equal(300, s.ShellCodeTimeoutSeconds);
        Assert.Equal(1, AppSettingsData.MinShellCodeTimeoutSeconds);
        Assert.Equal(3600, AppSettingsData.MaxShellCodeTimeoutSeconds);
        Assert.Equal(NeonSidekick.Shell.ForbiddenStrings.Defaults, s.ShellPoliceForbiddenStrings);   // 2026-10-08 (the user's call): the shared and this system's defaults; empty from 2026-10-03, nothing forbidden until the user typed it
        Assert.True(s.ShellPolice);   // 2026-09-22: a command, a script or text to a process stays under the working directory unless the user turns it off
        Assert.True(s.ShellPreferNative);   // 2026-09-26: a line a native tool covers goes back to that tool unless the user turns it off
        // The MCP servers (2026-09-20): off by default since 2026-09-21, none switched off, 30 s to connect (5–300).
        Assert.False(s.McpServers);
        Assert.Empty(s.McpServersDisabled);
        Assert.Equal(30, s.McpConnectTimeoutSeconds);
        Assert.Equal(5, AppSettingsData.MinMcpConnectTimeout);
        Assert.Equal(300, AppSettingsData.MaxMcpConnectTimeout);
        // Reflection › Auto-run (2026-09-17): on out of the box, the reflection at the profile's own level.
        Assert.True(s.ReflectionAutoLearn);
        Assert.Equal("profile", s.ReflectionReasoning);   // the profile's level (profile-default) until later on 2026-09-19, none until 2026-11-30, profile again since
        Assert.Equal(NeonSidekick.Skills.ReflectionReasoning.Default, s.ReflectionReasoning);
        Assert.Equal(3, s.ReflectionWindow);
        Assert.Equal(1, AppSettingsData.MinReflectionWindow);
        Assert.Equal(5, AppSettingsData.MaxReflectionWindow);
        Assert.Equal(4, s.ReflectionMinToolCalls);   // 5 until 2026-09-17
        Assert.Equal(3, AppSettingsData.MinReflectionMinToolCalls);
        Assert.Equal(20, AppSettingsData.MaxReflectionMinToolCalls);
        // Reflection › Max requests (2026-09-17): the constant of that morning, as the default.
        Assert.Equal(4, s.ReflectionMaxRequests);
        Assert.Equal(1, AppSettingsData.MinReflectionMaxRequests);
        Assert.Equal(20, AppSettingsData.MaxReflectionMaxRequests);
        // The cooldown and the sessions evidence (2026-09-19): five minutes (30 for an hour), 0 = off, scoped to the skill just written; the earlier sessions open every reflection.
        Assert.Equal(5, s.ReflectionCooldownMinutes);
        Assert.Equal("last-written-skill", s.ReflectionCooldownMode);
        Assert.Equal(0, AppSettingsData.MinReflectionCooldownMinutes);
        Assert.Equal(1440, AppSettingsData.MaxReflectionCooldownMinutes);
        Assert.True(s.ReflectionIncludesSessions);
        Assert.True(s.ReflectionYieldsToTurns);
        Assert.False(s.ReflectionEditsSupportingFiles);   // 2026-09-27: off for now, the user's call
        Assert.Equal("create-update", s.ReflectionMode);   // 2026-10-16: a reflection as it always was
        Assert.Equal(10, s.DiffMaxLines);   // later on 2026-10-03: 40 before, the user's call
        Assert.Equal(10, s.DiffCollapseCount);   // 2026-10-04, the user's pick
        Assert.Equal(1, AppSettingsData.MinAskMaxQuestions);
        Assert.Equal(10, AppSettingsData.MaxAskMaxQuestions);
        Assert.Equal(10, AppSettingsData.DefaultAskMaxQuestions);
        Assert.Equal(2, AppSettingsData.MinAskMaxChoices);
        Assert.Equal(15, AppSettingsData.MaxAskMaxChoices);
        Assert.Equal(10, AppSettingsData.DefaultAskMaxChoices);
    }

    [Fact]
    public async Task CorruptProfileFile_FallsBackToDefaults_KeepingEverySession()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        string file = Profiles.ProfileFile(_dir, Profiles.DefaultName);
        File.WriteAllText(file, "{ this is not json");

        using var settings = new AppSettings(_dir);
        // The defaults, except Session retention: an unreadable file must never let the start's purge delete sessions
        // (2026-12-05, a review finding), and the first save writes the 0 so the start after keeps them too.
        Assert.Equal(0, settings.Current.SessionRetentionDays);
        AssertSame(AppSettings.FallbackDefaults(), settings.Current);

        settings.Update(d => d.LlmModel = "after-the-fallback");
        await settings.FlushAsync();
        using var reread = JsonDocument.Parse(File.ReadAllText(file));
        Assert.Equal(0, reread.RootElement.GetProperty(nameof(AppSettingsData.SessionRetentionDays)).GetInt32());
    }

    /// <summary>A profile.json holding <c>null</c> parses to nothing: the same fallback, every session kept.</summary>
    [Fact]
    public void NullProfileFile_FallsBackToDefaults_KeepingEverySession()
    {
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        File.WriteAllText(Profiles.ProfileFile(_dir, Profiles.DefaultName), "null");

        using var settings = new AppSettings(_dir);
        Assert.Equal(0, settings.Current.SessionRetentionDays);
        AssertSame(AppSettings.FallbackDefaults(), settings.Current);
    }

    /// <summary>A missing file is a new profile: the plain defaults, 30-day retention with them.</summary>
    [Fact]
    public void MissingProfileFile_LoadsThePlainDefaults()
    {
        using var settings = new AppSettings(_dir);
        Assert.Equal(new AppSettingsData().SessionRetentionDays, settings.Current.SessionRetentionDays);
        Assert.NotEqual(0, settings.Current.SessionRetentionDays);
    }

    [Fact]
    public void ResolveStorageDirectory_PrefersTheOverride()
    {
        string resolved = AppSettings.ResolveStorageDirectory(_dir);
        Assert.Equal(Path.GetFullPath(_dir), resolved);
    }

    [Fact]
    public void ResolveStorageDirectory_DefaultsUnderTheUserProfile()
    {
        string resolved = AppSettings.ResolveStorageDirectory(null);
        Assert.EndsWith(AppSettings.DefaultDirectoryName, resolved);
    }

    /// <summary>
    /// An update flushed at once (2026-10-16, the first launch's shortcut offer: <c>MarkShortcutOfferedAsync</c>) leaves no faulted save behind:
    /// the flush disposed the debounce's source before the scheduled save read its token, and the save's task died unobserved with
    /// <see cref="ObjectDisposedException"/>, logged by the finalizer as an unobserved task exception.
    /// </summary>
    [Fact]
    public async Task AnUpdateFlushedAtOnce_LeavesNoFaultedSave()
    {
        var faults = new List<Exception>();
        EventHandler<UnobservedTaskExceptionEventArgs> seen = (_, e) =>
        {
            lock (faults)
            {
                faults.AddRange(e.Exception.InnerExceptions.Where(x => x.StackTrace?.Contains(nameof(AppSettings), StringComparison.Ordinal) == true));
            }
        };
        TaskScheduler.UnobservedTaskException += seen;
        try
        {
            using (var settings = new AppSettings(_dir))
            {
                for (int i = 0; i < 200; i++)
                {
                    settings.Update(d => d.LlmModel = "m" + i);
                    await settings.FlushAsync();
                }
            }

            await Task.Delay(300);   // the scheduled saves run (or die) on the pool
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= seen;
        }

        Assert.Empty(faults);
    }

    /// <summary>
    /// A reset waits for a debounced save already inside its write (2026-10-20, the review of 827b6e94): the flush before it cancelled
    /// only a save still in its debounce, so one mid-write moved the pre-reset values back over the reset's file and the reload read them.
    /// </summary>
    [Fact]
    public async Task AReset_WaitsForASaveInsideItsWrite_AndStands()
    {
        using var settings = new AppSettings(_dir) { SaveDebounce = TimeSpan.FromMilliseconds(1) };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int writes = 0;
        settings.WriteHook = async () =>
        {
            if (Interlocked.Increment(ref writes) == 1)
            {
                entered.SetResult();
                await release.Task.ConfigureAwait(false);
            }
        };

        settings.Update(d => d.LlmModel = "before-reset");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));   // the debounced save is inside its write

        Task reset = settings.ResetProfileAsync(Profiles.DefaultName, all: true);
        await Task.Delay(100);
        Assert.False(reset.IsCompleted);   // the flush waits for the write
        release.SetResult();
        await reset.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("", settings.Current.LlmModel);
        Assert.Equal("", Profiles.ReadProfileFile(settings.FilePath).LlmModel);
    }

    /// <summary>
    /// Updates from two threads at once leave the file on the last value (2026-10-20, the review of 827b6e94): the save was scheduled
    /// after the lock, so the older snapshot's schedule could run second, cancel the newer one's and become the file.
    /// </summary>
    [Fact]
    public async Task UpdatesFromTwoThreads_LeaveTheFileOnTheLastValue()
    {
        using var settings = new AppSettings(_dir) { SaveDebounce = TimeSpan.FromMilliseconds(1) };
        for (int round = 0; round < 20; round++)
        {
            using var barrier = new Barrier(2);
            Task Writer(string value) => Task.Run(() =>
            {
                barrier.SignalAndWait();
                settings.Update(d => d.LlmModel = value);
            });

            await Task.WhenAll(Writer($"a{round}"), Writer($"b{round}"));
            string expected = settings.Current.LlmModel;
            string? onDisk = null;
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    onDisk = Profiles.ReadProfileFile(settings.FilePath).LlmModel;
                }
                catch (Exception ex) when (ex is IOException or JsonException)
                {
                    onDisk = null;   // read while a save moved the file in
                }

                if (onDisk == expected)
                {
                    break;
                }

                await Task.Delay(20);
            }

            Assert.Equal(expected, onDisk);
            await Task.Delay(50);   // and no older save lands after it
            Assert.Equal(expected, Profiles.ReadProfileFile(settings.FilePath).LlmModel);
        }
    }

    [Fact]
    public void Update_LogsOneChangedLinePerProperty_AndNothingForANoOp()
    {
        using var settings = new AppSettings(_dir);
        var lines = new List<NeonSidekick.Diagnostics.DiagnosticEvent>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { if (e.Category == AppSettings.Category && e.Message.StartsWith("Changed ", StringComparison.Ordinal)) lines.Add(e); };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        try
        {
            settings.Update(d => { d.TtsSpeed = 1.3; d.TtsOutput = true; d.LlmApiKey = "sk-secret"; });
            settings.Update(d => d.TtsSpeed = 1.3);   // picked again: unchanged
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        Assert.Equal(["Changed LlmApiKey: (redacted)", "Changed TtsOutput: false → true", "Changed TtsSpeed: 1.2 → 1.3"], lines.Select(e => e.Message));
        Assert.All(lines, e => Assert.Equal(NeonSidekick.Diagnostics.DiagnosticLevel.Info, e.Level));
        Assert.Equal("Changed TtsSpeed: 1 → 1.2", AppSettings.ChangedLogLine("TtsSpeed: 1 → 1.2"));
        Assert.Equal("Settings", AppSettings.Category);
    }

    /// <summary>
    /// Global skills (2026-10-13): a profile.json from before the key loads it on, the saved value round-trips through Current, and
    /// SkillsView reads the profile's skills folder and the switch together.
    /// </summary>
    [Fact]
    public async Task GlobalSkills_AnOldProfileLoadsOn_TheValueRoundTrips_AndSkillsViewReadsBothTogether()
    {
        using (var first = new AppSettings(_dir))
        {
            first.Update(d => d.TtsOutput = false);
            await first.FlushAsync();
        }

        string file = Profiles.ProfileFile(_dir, Profiles.DefaultName);
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        json.Remove(nameof(AppSettingsData.GlobalSkills));
        File.WriteAllText(file, json.ToJsonString());   // a profile saved before the key

        using var settings = new AppSettings(_dir);
        Assert.True(settings.Current.GlobalSkills);
        Assert.Equal((settings.ProfileSkillsDirectory, true), settings.SkillsView);

        settings.Update(d => d.GlobalSkills = false);

        Assert.False(settings.Current.GlobalSkills);
        Assert.Equal((settings.ProfileSkillsDirectory, false), settings.SkillsView);
        var roots = Skills.SkillRoots.For(settings, Path.Combine(_dir, ".agents", "skills"));
        Assert.Equal((settings.ProfileSkillsDirectory, settings.GlobalSkillsDirectory, false), (roots.Profile, roots.Global, roots.GlobalOn));
        Assert.Equal([Skills.SkillScope.Profile], roots.WritableScopes);
        Assert.False(roots.Reads(Skills.SkillScope.Global));
        Assert.True(roots.Reads(Skills.SkillScope.External));
    }

    /// <summary>
    /// A profile with no profile.json that already holds sessions (2026-12-06, review #36: a --url or variable user never saved one) loads with
    /// every session kept; an empty folder is a new profile, 30 days.
    /// </summary>
    [Fact]
    public void AMissingProfileFile_WithSessions_KeepsEverySession()
    {
        string dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "retention-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, NeonSidekick.Sessions.SessionStore.FolderName));
            Assert.False(AppSettings.HoldsSessions(dir));
            File.WriteAllText(Path.Combine(dir, NeonSidekick.Sessions.SessionStore.FolderName, NeonSidekick.Sessions.SessionStore.FileName), "");
            Assert.True(AppSettings.HoldsSessions(dir));

            string legacy = Path.Combine(dir, "legacy");
            Directory.CreateDirectory(legacy);
            File.WriteAllText(Path.Combine(legacy, NeonSidekick.Sessions.SessionStore.FileName), "");
            Assert.True(AppSettings.HoldsSessions(legacy));
            Assert.Equal(0, AppSettings.FallbackDefaults().SessionRetentionDays);
            Assert.Equal(365, new AppSettingsData().SessionRetentionDays);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
    }
}
