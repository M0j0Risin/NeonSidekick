using System.Text.RegularExpressions;
using NeonSidekick.ActiveDirectory;
using NeonSidekick.App;
using NeonSidekick.Camera;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HomeAssistant;
using NeonSidekick.Plans;
using NeonSidekick.Prompts;
using NeonSidekick.Shopping;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using NeonSidekick.WebUi;
using NeonSidekick.YouTube;

namespace NeonSidekick.Tests;

/// <summary>
/// The panes' consistency pass (2026-10-07, the user's ask, phase 3 of the UI round): every remove asks, key letters lowercase in
/// every hint, Esc = close at a pane's top level, empty lists open their pane, and a filter's hint drops the letter keys it takes.
/// </summary>
public class ConsistencyPassTests
{
    /// <summary>
    /// One <c>summary</c> a member (2026-12-30, the last-15 review's #6 and #25: 65 members carried a second one, left behind when a new member was put
    /// between a comment and its own).
    /// </summary>
    [Fact]
    public void NoMember_HasTwoSummaries()
    {
        string root = Path.Combine(SearXNGBoundaryTests.RepoRoot(), "src", "NeonSidekick");
        var doubled = new List<string>();
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.StartsWith("bin/", StringComparison.Ordinal) || relative.StartsWith("obj/", StringComparison.Ordinal))
            {
                continue;
            }

            int number = 0, summaries = 0;
            foreach (string line in File.ReadLines(file))
            {
                number++;
                string text = line.TrimStart();
                summaries = !text.StartsWith("///", StringComparison.Ordinal) ? 0 : summaries + (text.Contains("<summary>", StringComparison.Ordinal) ? 1 : 0);
                if (summaries > 1 && text.Contains("<summary>", StringComparison.Ordinal))
                {
                    doubled.Add(relative + ":" + number.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
        }

        Assert.Empty(doubled);
    }

    /// <summary>
    /// No raw cut of free text by length (2026-12-30, the last-15 review's #12 and #27): <c>text[..80]</c> splits an emoji at the edge, and the half left can't
    /// be sent, saved or drawn. <see cref="NeonSidekick.Files.TextCut"/> cuts text; a hash, an id, bytes, or a name made ASCII is cut as it is, listed here.
    /// </summary>
    [Fact]
    public void NoTextIsCutRaw()
    {
        string[] fine =
        [
            "App/SidekickApp.HeadlessStart.cs|piped.Head[..headKeep]", "App/SidekickApp.HeadlessStart.cs|tail[^tailKeep..]", "Docker/DockerLogFollow.cs|text[..keep]",
            "Llm/Tools/UntrustedText.cs|body[..room]", "Printing/PrintLayout.cs|text[..keep]",   // step back themselves
            "App/SkillsMenu.cs|name[..SkillFrontmatter.MaxNameLength]", "Comfy/ComfyWorkflowFile.cs|name[..64]", "HomeAssistant/HaCamera.cs|kept[..40]", "HuggingFace/HfRepo.cs|Id[..Math.Max(0, Id.IndexOf('/', StringComparison.Ordinal))]",
            "HuggingFace/HfSearch.cs|id[..Math.Max(0, slash)]", "Llm/Anthropic/AnthropicRequest.cs|clean[..(MaxToolName - 9)]", "Mcp/McpToolName.cs|name[..MaxLength]", "Mcp/McpToolName.cs|name[..keep]",
            "Monitors/NvidiaDisplays.cs|target[..16]", "Plans/PlanSlug.cs|slug[..MaxLength]", "Shopping/ShoppingList.cs|slug[..60]",   // ASCII names
            "Docker/DockerInspect.cs|name[..12]", "Docker/DockerModels.cs|Id[..12]", "Docker/DockerModels.cs|hash[..12]", "EmbeddedLlm/EmbeddedFitMemory.cs|Sha256[..16]", "EmbeddedLlm/EmbeddedModelCatalog.cs|Sha256[..16]",
            "Skills/ProjectSkillTrust.cs|fingerprint[..Math.Min(16, fingerprint.Length)]",   // hashes
            "Docker/DockerLogFollow.cs|text[..19]", "Tasks/TaskWords.cs|from[..10]", "Tasks/TaskWords.cs|text[..16]",   // dates
            "Files/MarkOfTheWeb.cs|value[..Math.Min(value.Length, MaxVerdictBytes)]", "Gguf/GgufReader.cs|span[..width]", "Images/MetadataStripper.cs|payload[..12]",
            "Monitors/NvidiaDdc.cs|ids[..(int)Math.Min(count, (uint)ids.Length)]", "Speech/VoicePipeline.cs|seed[..maxBytes]", "Sql/MacKeychain.cs|key[..32]", "Sql/SqlAccess.cs|buffer[..SqlText.MaxBinaryBytes]",   // bytes and lists
        ];
        string root = Path.Combine(SearXNGBoundaryTests.RepoRoot(), "src", "NeonSidekick");
        var cut = new Regex(@"(?:Hex\w*|""N"")\)*\)\[\.\.\d+\]|(?<made>[\w.]*[\w)""])\[(?:\.\.(?!\^)(?<by>[^\[\]]*)|\^(?<by>[^\[\]]*)\.\.)\]", RegexOptions.CultureInvariant);
        var length = new Regex(@"(?i:max|chars|limit|room|keep|width|\bcount\b)|\b\d{2,}\b", RegexOptions.CultureInvariant);
        var raw = new List<string>();
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.StartsWith("bin/", StringComparison.Ordinal) || relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("SearXNG/", StringComparison.Ordinal) || relative == "Files/TextCut.cs")
            {
                continue;
            }

            int number = 0;
            foreach (string line in File.ReadLines(file))
            {
                number++;
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                raw.AddRange(cut.Matches(line).Where(m => m.Groups["by"].Success && length.IsMatch(m.Groups["by"].Value) && !line.Contains("HashData(", StringComparison.Ordinal))
                    .Where(m => !fine.Any(f => f.StartsWith(relative + "|", StringComparison.Ordinal) && m.Value.EndsWith(f[(relative.Length + 1)..], StringComparison.Ordinal)))
                    .Select(m => $"{relative}:{number}: {m.Value}"));
            }
        }

        Assert.Empty(raw);
    }

    /// <summary>The removal questions and the empty pane's hint, pinned.</summary>
    [Fact]
    public void TheRemovalQuestions_AndTheEmptyHint_ArePinned()
    {
        Assert.Equal("💾 Forget \"Their name is Chris.\"?", MemoryMenu.RemovePrompt("Their name is Chris."));
        Assert.Equal("⏳ Remove \"fix the tests\" from the queue?", QueueMenu.RemovePrompt("fix the tests"));
        Assert.Equal("Remove \"git push\" from the allowed commands? It will ask again.", SettingsMenu.RemovePrefixQuestion("git push"));
        Assert.Equal("Forget \"dotnet test\" for this session? It will ask again.", SettingsMenu.ForgetSessionAllowQuestion("dotnet test"));   // 2026-11-23
        Assert.Equal("Remove \"rm -rf\" from the forbidden strings? Commands holding it are no longer refused for it.", SettingsMenu.RemoveForbiddenQuestion("rm -rf"));
        Assert.Equal("Esc = close", MenuPane.EmptyKeys);
        Assert.Equal("d / o / s = pick · v = view · Enter = choose · Esc = deny", CameraMenu.AllowHintWithView);
    }

    /// <summary>The hints a pane shows: no key letter in capitals (<c>W = watch</c> was), and the top-level panes' Esc closes.</summary>
    public static TheoryData<string> Hints() =>
    [
        MemoryMenu.Keys, MenuFilter.Hint(MemoryMenu.Keys, "x"), MemoryMenu.EmptyPaneKeys, MemoryMenu.PlainKeys, MemoryMenu.ActionKeys, QueueMenu.Keys, QueueMenu.KeysWithSend, QueueMenu.EmptyKeysWithClear, RewindText.Keys,   // /memory filters and asks where (2026-12-19)
        SettingsMenu.SettingsTabKeys, SettingsMenu.WebUiTabKeys, ProfileText.AddProfileNameKeys,   // the Web UI tab's Alt+W and the add row's name step (2026-12-18)
        SettingsMenu.SwitchKeys, SettingsMenu.ToggleKeys, SettingsMenu.DefaultToggleKeys, SettingsMenu.ToolbarToggleKeys, SettingsMenu.PerfBarToggleKeys,
        SettingsMenu.AllowedCommandsKeys, SettingsMenu.AllowedCommandsPaneKeys, SettingsMenu.AllowedCommandsEmptyKeys, SettingsMenu.OfferedToggleKeys,
        SettingsMenu.WebToggleKeys, SettingsMenu.WebToggleOpenKeys, SettingsMenu.CameraToggleKeys, SettingsMenu.ChangedKeys, SettingsMenu.ProfileKeys,
        SettingsMenu.ThemeKeepKeys, SettingsMenu.ThemePlainKeepKeys, SettingsMenu.ThemePickKeys, EmbeddedModelFilter.Keys, EmbeddedModelFilter.CatalogKeys,
        CameraText.AllowHint, CameraMenu.AllowHintWithView, YouTubeText.SavedKeys, YouTubeText.PickKeys, YouTubeText.PlaylistPickKeys, MenuPane.EmptyKeys,   // the pickers' 2026-11-08
        SavedPromptText.PaneKeys, BrowserLinkText.PaneKeys, ShoppingText.PaneKeys, ShoppingText.StoresKeys, ShoppingText.LayoutKeys, ShoppingText.AislesKeys,   // 2026-10-16, the 120-column pass
        MenuFilter.HintBeforeEsc(ShoppingText.AddKeys, ""), TasksMenu.Keys, ServicesMenu.Keys, EventLogMenu.Keys, HomeBarText.BarHint,
        NeonSidekick.Audits.AuditText.DoneKeys(hasFix: true), NeonSidekick.Audits.AuditText.DoneKeys(hasFix: false), SettingsMenu.CodeAuditFocusKeys,   // the code audit's pane and focus checklist (2026-10-18)
        .. new[] { PlanPickMode.Open, PlanPickMode.Talk, PlanPickMode.Ralph, PlanPickMode.Edit }.SelectMany(mode => new[] { PlanText.PickerKeys(mode, false), PlanText.PickerKeys(mode, true) }),   // the plans picker (2026-10-18)
        Shell.ShellText.ApprovalKeys, Shell.ShellText.ApprovalKeysSession, Shell.ShellText.ApprovalKeysOnce,   // the shell approval's three hints (2026-11-24)
        SettingsMenu.ComfyManagerKeys, SettingsMenu.ComfyActionKeys, SettingsMenu.ComfyLoraKeys, SettingsMenu.ComfyLoraKeysNoWords, SettingsMenu.BusyKeys,   // the ComfyUI workflow manager (2026-11-25)
        SettingsMenu.ConnectionManagerKeys,   // the connection managers (2026-11-27)
        PlanText.ApprovalKeys, RalphText.CheckpointKeys, RalphText.ByHandKeys, RalphText.Hint,   // the approval pane with its Ralph row, the loop's checkpoint and its hint (later on 2026-10-18)
        NeonSidekick.Monitors.MonitorText.Keys, NeonSidekick.Monitors.MonitorText.NamesKeys, NeonSidekick.Monitors.MonitorText.EditKeys,   // the monitors pane (2026-10-23)
        NeonSidekick.Monitors.MonitorText.PcKeys,   // its This PC's input… list (later on 2026-10-23)
        NeonSidekick.Monitors.MonitorText.SetupsKeys, NeonSidekick.Monitors.MonitorText.SetupEditKeys,   // its Setups tab and a setup's edit page (2026-11-30)
        SettingsMenu.WizardSchemaKeys,   // the Oracle and PostgreSQL wizards' Schemas page, with its move keys (2026-11-15)
        SettingsMenu.AdvisorListKeys, SettingsMenu.AdvisorTemplateKeys,   // the advisor list and its template pages (2026-11-22)
        SettingsMenu.AdvisorListCloseKeys,   // the advisor list under /advisor list (2026-11-23)
        SettingsMenu.LeaveKeys,   // the unsaved-changes question (2026-11-26)
        SettingsMenu.HostsKeys(true, true, true), SettingsMenu.HostsKeys(false, false, false), SettingsMenu.HostsPromptKeys, Shell.ShellText.HostsPromptWaitingKeys,   // Isolation hosts and its administrator prompt (2026-12-25)
        NeonSidekick.CustomCommands.CustomCommandText.ArgumentsKeys, NeonSidekick.CustomCommands.CustomCommandText.ArgumentsEmptyKeys,   // /commands' argument editor (2026-12-12)
        CustomCommandsMenu.Keys,   // /commands' list
        ThemeText.EditHint, ThemeText.PickerHint,   // the theme editor and its picker (2026-11-26)
        SamplingText.Keys,   // /sampling, with its Space = on/off (2026-11-27)
        SamplingText.OthersKeys, SamplingText.ModelKeys,   // its list of the other models and one's own page (2026-12-26)
        InfoPane.StopsHintText,   // /usage › Context with its row cursor (2026-11-27), the fallback for a tab without StopKeys since 2026-11-28
        // Every row kind's hint on /usage › Context (2026-11-28, Item #3 of the /usage cleanup): the widest shown, collapse-all included where it fits.
        .. new[] { "Space = on/off · Enter = expand", "Space = on/off · Enter = collapse", "Enter = expand · - = collapse all", "Enter = collapse · - = collapse all",
            "Space = on/off · - = collapse all", "Enter = read · - = collapse all", "Enter = Tools tab · - = collapse all", "Enter = compact · - = collapse all",
            "Space = on/off · Enter = choose" }.Select(keys => InfoPane.StopsHint(keys)),
        InfoPane.PlainHint(true, UsageText.MemoryManageHint),   // /usage › System › Memory, read-only (2026-11-28, Item #9 of the /usage cleanup)
        InfoPane.PlainHint(true, UsageText.ProjectHint),   // /usage › System › Project, read-only (2026-11-28, Item #18); its source toggle 2026-11-29 to 2026-12-13
        InfoPane.PlainHint(true, UsageText.PromptEditKeys),   // the Prompt tab's, its edit button's key (2026-12-12)
        InfoPane.PlainHint(true, UsageText.PromptEditResetKeys),   // and with the reset's, while the profile has a persona.md (2026-12-19)
        NeonSidekick.Favorites.FavoritesText.PaneKeys,
        NeonSidekick.Favorites.FavoritesText.CategoryKeys,
        NeonSidekick.Favorites.FavoritesText.DuplicatesKeys,
        NeonSidekick.Favorites.FavoritesText.MoreKeys,
        NeonSidekick.Viewer.PicturesText.PaneKeys, NeonSidekick.Favorites.FavoritesText.MorePageKeys,   // a picture folder's pane, and both panes' more page (2026-12-19)
        NeonSidekick.Favorites.FavoritesText.FoldedKeys,   // /favorites' tabs and a folded category's page (2026-12-19)
        DockerMenu.Keys,
        DockerMenu.BackKeys,   // /docker's list and the Docker tools page's (2026-12-19, the running filter's key)
        ToolsText.ShellTabKeys,   // Core › Shell's d and e (2026-12-02)
        ToolsText.ComfyTabKeys,   // Apps › ComfyUI's d (2026-12-13)
        EmbeddedLlmText.AliasKeys,   // the model page's alias edit (2026-12-11)
        // /hf's hints (2026-12-06, the 2026-12-06 UI asks: none was here, so the 119 cells and the key spelling never saw them).
        NeonSidekick.HuggingFace.HfText.HintIdle, NeonSidekick.HuggingFace.HfText.HintTyped, NeonSidekick.HuggingFace.HfText.HintOffer,
        InfoPane.StopsHint(NeonSidekick.HuggingFace.HfText.FileStopKeys, cells: 119),   // drops its scroll and move keys to fit (2026-12-09, Item #15)
        SettingsMenu.KeepKeys.Replace(" · Esc", " · " + EmbeddedModelFilter.ServerAltKeys(uncensored: true, settings: true) + " · Esc", StringComparison.Ordinal),   // /server, idle
        MenuFilter.HintBeforeEsc(SettingsMenu.KeepKeys.Replace(" · Esc", " · " + EmbeddedModelFilter.ServerAltKeys(uncensored: true, settings: true) + " · Esc", StringComparison.Ordinal), "gem"),   // and filtering
        MenuFilter.HintBeforeEsc(SettingsMenu.EmbeddedModelsKeys, ""),   // the catalog, idle (Item #4)
        MenuFilter.HintBeforeEsc(SettingsMenu.EmbeddedModelsKeys, "e4b"),   // and filtering
        MenuFilter.HintBeforeEsc(SettingsMenu.EmbeddedModelsKeysNoUncensored, "e4b"),   // a catalog with no uncensored model (2026-12-31)
        InfoPane.PlainHint(true, UsageText.DatabaseHint(true, true)),   // /usage › Database with both buttons (2026-12-31)
        InfoPane.StopsHint(UsageText.BenchStopKeys, cells: 119),   // /usage › Bench's row cursor, Del and Shift+Del (2026-11-28, Item #8 of the /usage cleanup); no scroll keys since the export's (2026-12-29)
        InfoPane.StopsHint(UsageText.BenchAboutStopKeys, cells: 119), InfoPane.StopsHint(UsageText.BenchAboutExportStopKeys, cells: 119),   // a test's row, and with runs saved
        InfoPane.StopsHint(UsageText.BenchGridStopKeys, cells: 119), UsageText.BenchRowRunsKeys,   // a Tests row, and its runs (2027-01-01)
        InfoPane.PlainHint(tabs: true, UsageText.BenchRunExportKeys),   // no row in view
        InfoPane.FilterHint(UsageText.SessionsStopKeys, "", cursor: true),   // /usage › Sessions (2026-12-04), no filter typed
        InfoPane.FilterHint(UsageText.SessionsStopKeys, "some words", cursor: true),   // and while filtering
        InfoPane.FilterHint(UsageText.SessionsHereKeys, "", cursor: false),   // no stop in view
        SkillsText.TrustKeys,   // the project skills' trust question (2026-11-23)
        PrivateText.PicturesHint, PrivateText.EndHint, PrivateText.ClearHint,   // the private pictures question and the end's and /clear's three rows (2026-11-30)
        PrivateText.DeleteHint(Llm.Tools.PrivateDeleteKeeper.Bin), PrivateText.DeleteHint(Llm.Tools.PrivateDeleteKeeper.VaultTrash),   // the private delete card (2026-12-03)
        NeonSidekick.ProjectInit.ProjectInitText.QuestionKeys, NeonSidekick.ProjectInit.ProjectInitText.NotesKeys, NeonSidekick.ProjectInit.ProjectInitText.FeedbackKeys,   // /code init's questions, Write pane and Revise slot (2026-11-23)
        .. new[] { SettingsField.FileTools, SettingsField.ImageTools, SettingsField.PrintTools, SettingsField.ScreenTools, SettingsField.ObsidianTools, SettingsField.YouTubeTools }
            .Select(field => SettingsMenu.SettingButtonKeys(SettingsMenu.SettingButtonsFor(field)!)),   // the setting buttons' pages (2026-10-09)
    ];

    [Theory]
    [MemberData(nameof(Hints))]
    public void NoHint_SpellsAKeyLetter_InCapitals(string hint)
    {
        foreach (string piece in hint.Split(" · "))
        {
            int equals = piece.IndexOf(" = ", StringComparison.Ordinal);
            if (equals > 0)
            {
                Assert.DoesNotMatch(new Regex(@"^[A-Z]( / [A-Z])*$"), piece[..equals]);
            }
        }
    }

    /// <summary>A named key is written with a capital first letter only, as Enter, Space and Backspace are (2026-10-16, the user's
    /// call: <c>ESC</c> was the one key in capitals; <c>DEL</c> and <c>TAB</c> went with it).</summary>
    [Theory]
    [MemberData(nameof(Hints))]
    public void NoHint_SpellsAKeyNameInCapitals(string hint)
    {
        Assert.DoesNotMatch(new Regex(@"\b(ESC|DEL|TAB)\b"), hint);
    }

    /// <summary>
    /// One spelling for each key (2026-12-20, the UI polish: the panes had grown two or three of each): a slash between the arrows, <c>= tabs</c>, <c>= move</c>
    /// and <c>= on/off</c>, <c>Enter = choose</c>, Enter before Space, and <c> · </c> alone between the pieces. The letters that jump to a row keep
    /// their <c>d / o = pick</c>.
    /// </summary>
    [Theory]
    [MemberData(nameof(Hints))]
    public void EveryHint_SpellsAKeyOneWay(string hint)
    {
        Assert.DoesNotMatch(new Regex(@"↑↓|←→|↑ / ↓|← / →"), hint);
        Assert.DoesNotMatch(new Regex(@"(←/→|Tab) (tabs|questions)\b"), hint);
        Assert.DoesNotMatch(new Regex(@"(Enter|Space) = (flip|pick|on or off)\b"), hint);
        Assert.DoesNotMatch(new Regex(@"Space (/|or) Enter|Enter or Space"), hint);
        Assert.DoesNotMatch(new Regex(@"  | \| |, Esc|·\S|\S·"), hint);
    }

    /// <summary>A pane's hint ends with its Esc (2026-12-20), where the eye looks for the way out; the Ralph loop's line under a running reply is no pane's.</summary>
    [Theory]
    [MemberData(nameof(Hints))]
    public void EveryPanesHint_EndsWithItsEsc(string hint)
    {
        // The model filter's keys are pieces of the server lists' hints, held there whole.
        if (hint != RalphText.Hint && hint != EmbeddedModelFilter.Keys && hint != EmbeddedModelFilter.CatalogKeys)
        {
            Assert.StartsWith("Esc", hint.Split(" · ")[^1], StringComparison.Ordinal);
        }
    }

    /// <summary>In a window too narrow for a hint its pieces go, never its Esc (2026-12-20: 90 columns cut it off at the end).</summary>
    [Theory]
    [MemberData(nameof(Hints))]
    public void ACutHint_KeepsItsEsc(string hint)
    {
        foreach (int cells in (int[])[79, 89])
        {
            string cut = MenuFilter.Fitted(hint, cells);
            Assert.True(TextCells.Width(cut) <= cells, cut);
            Assert.Equal(hint.Contains("Esc", StringComparison.Ordinal), cut.Contains("Esc", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// The hints built from parts at their widest (2026-10-16): the info panes' buttons as a 120-column window draws them
    /// (<see cref="InfoPane.ButtonsHint"/> leaving out its scroll lead past <see cref="InfoPane.HintCells"/>), and a filtered list's.
    /// </summary>
    public static TheoryData<string> WidestHints() =>
    [
        InfoPane.ButtonsHint([('i', "install"), ('l', "later")], tabs: false, cells: InfoPane.HintCells, find: false),   // /update's offer (2026-11-04)
        InfoPane.ButtonsHint([('c', "cancel update"), ('k', "keep")], tabs: false, cells: InfoPane.HintCells, find: false),   // and its offer to cancel
        InfoPane.ButtonsHint(WebUiButtons, tabs: true, cells: InfoPane.HintCells),   // /webui with two or more addresses
        InfoPane.ButtonsHint(WebUiButtons, tabs: false, cells: InfoPane.HintCells),   // and with one
        InfoPane.ButtonsHint([('c', "copy"), ('a', "ask"), ('n', DirectoryText.NestingWord), ('u', DirectoryText.MembersWord), ('g', DirectoryText.AllGroupsWord)], tabs: false, cells: InfoPane.HintCells),   // /ad's group card
        InfoPane.ButtonsHint([('c', "copy"), ('a', "ask"), ('s', DirectoryText.LockoutWord), ('g', DirectoryText.AllGroupsWord)], tabs: false, cells: InfoPane.HintCells),   // a locked user's (g since 2026-11-12)
        InfoPane.ButtonsHint(Buttons(ServicesMenu.CopyAction, ServicesMenu.AskAction, ServicesMenu.StartAction, ServicesMenu.StopAction, ServicesMenu.RestartAction, ServicesMenu.StartTypeAction), tabs: false, cells: InfoPane.HintCells),
        InfoPane.ButtonsHint(Buttons(TasksMenu.CopyAction, TasksMenu.AskAction, TasksMenu.RunAction, TasksMenu.EndAction, TasksMenu.EnableAction, TasksMenu.DisableAction, TasksMenu.HistoryAction), tabs: false, cells: InfoPane.HintCells),
        InfoPane.ButtonsHint(Buttons(EventLogMenu.CopyAction, EventLogMenu.AskAction), tabs: true, cells: InfoPane.HintCells),
        InfoPane.ButtonsHint([('o', NeonSidekick.HuggingFace.HfText.OpenAction)], tabs: true, cells: InfoPane.HintCells),   // /hf's repo page off its quant cursor (2026-12-06)
        MenuFilter.Hint(SkillsMenu.LoadedKeys, "x"),
        MenuFilter.HintBeforeEsc(ShoppingText.AddKeys, "x"),
        MenuFilter.HintBeforeEsc(SettingsMenu.AllowedCommandsPaneKeys, ""),   // the allowed list on the pane, no filter yet (2026-12-01)
        // The address under the pointer (2026-11-01): a 300-character URL and a deep path, each cut to fit.
        LinkText.HoverHint("https://example.com/" + new string('a', 300), null, outside: false, LinkText.HintWidth)!,
        LinkText.HoverHint(LinkText.PathLink(@"C:\w\" + string.Join(@"\", Enumerable.Repeat("folder", 30)) + @"\Foo.cs"), string.Join(@"\", Enumerable.Repeat("folder", 30)) + @"\Foo.cs", outside: false, LinkText.HintWidth)!,
        LinkText.HoverHint(LinkText.PathLink(@"C:\old\" + string.Join(@"\", Enumerable.Repeat("folder", 30)) + @"\Foo.cs"), null, outside: true, LinkText.HintWidth)!,
    ];

    private static readonly (char Key, string Word)[] WebUiButtons =
        [(WebUiText.EnabledKey, WebUiText.EnabledWord), (WebUiText.ReachKey, WebUiText.ReachWord), (WebUiText.ResetKey, WebUiText.ResetWord), (WebUiText.CopyKey, WebUiText.CopyWord),
         (WebUiText.CheckKey, WebUiText.CheckWord)];   // check with the Set up HTTPS tab (2026-12-23)

    private static (char Key, string Word)[] Buttons(params InfoAction[] actions) => [.. actions.Select(a => (a.Key, a.Word))];

    /// <summary>Every hint fits the Hints bar of a 120-column window (2026-10-16, the user's ask): past it the bar cuts it with "…".</summary>
    [Theory]
    [MemberData(nameof(Hints))]
    [MemberData(nameof(WidestHints))]
    public void EveryHint_FitsA120ColumnWindow(string hint)
    {
        Assert.True(TextCells.Width(hint) <= InfoPane.HintCells, $"{TextCells.Width(hint)} cells: {hint}");
    }

    [Fact]
    public void TheTopLevelPanes_EscCloses()
    {
        foreach (string hint in (string[])[MemoryMenu.Keys, MemoryMenu.EmptyPaneKeys, MemoryMenu.PlainKeys, QueueMenu.Keys, QueueMenu.KeysWithSend, QueueMenu.EmptyKeysWithClear, RewindText.Keys, MenuPane.EmptyKeys, ShoppingText.PaneKeys])
        {
            Assert.EndsWith("Esc = close", hint);
        }
    }

    /// <summary>While a filter is typed the letter keys go on it, so the hint stops offering them (<c>d = remove</c> and <c>c = clear all</c> on /youtube list).</summary>
    [Fact]
    public void AFiltersHint_DropsTheLetterKeys_ItTakes()
    {
        Assert.Equal("Enter = play · Shift+↑/↓ = move · Alt + a add · w watched · r rewind · d remove · c clear · " + MenuFilter.TypeAndCloseKeys, MenuFilter.Hint(YouTubeText.SavedKeys, ""));
        // The Alt keys stay while a filter is typed (2026-12-09, Item #11): they still work; the move keys go (2026-10-13).
        Assert.Equal("Enter = play · Alt + a add · w watched · r rewind · d remove · c clear · " + MenuFilter.FilteringKeys, MenuFilter.Hint(YouTubeText.SavedKeys, "c"));
        Assert.Equal("Enter = open · Alt + a add · n name · e address · d remove · c clear · " + MenuFilter.FilteringKeys, MenuFilter.Hint(Viewer.BrowserLinkText.PaneKeys, "n"));
        Assert.Equal("Enter = add or remove · Alt + c clear all · type = filter · Esc = back", MenuFilter.HintBeforeEsc(SettingsMenu.AllowedCommandsPaneKeys, ""));
        Assert.Equal("Enter = add or remove · Alt + c clear all · " + MenuFilter.FilteringKeys, MenuFilter.HintBeforeEsc(SettingsMenu.AllowedCommandsPaneKeys, "git"));
        Assert.Equal("Enter = choose · " + MenuFilter.FilteringKeys, MenuFilter.HintBeforeEsc("Enter = choose · d / h / c = browser mode · Esc = keep", "x"));
        Assert.Equal(MenuFilter.FilteringKeys, MenuFilter.HintBeforeEsc("r = refresh · Esc = close", "x"));

        // The shopping add page (2026-10-16): Alt + x forget stays while a filter is typed (2026-12-09), and the filter's keys come.
        Assert.EndsWith(MenuFilter.TypeKeys + " · Esc = back", MenuFilter.HintBeforeEsc(ShoppingText.AddKeys, ""));
        string filtering = MenuFilter.HintBeforeEsc(ShoppingText.AddKeys, "milk");
        Assert.EndsWith("Alt + x forget a bought line · " + MenuFilter.FilteringKeys, filtering);
    }

    /// <summary>
    /// The wizards' summary captions (2026-11-28, Item #15 of the /usage cleanup, the user's pick): two short sentences, what Test does without
    /// saving and then the row's Enter, never the old "Check the …: …; Enter on a row below changes it." form.
    /// </summary>
    [Fact]
    public void EveryWizardSummaryCaption_IsTwoShortSentences()
    {
        string[] captions =
        [
            SettingsMenu.UncWizardSummaryCaption, SettingsMenu.SqlWizardSummaryCaption, SettingsMenu.SqliteWizardSummaryCaption,
            SettingsMenu.DuckDbWizardSummaryCaption, SettingsMenu.ComputerWizardSummaryCaption, SettingsMenu.DirectoryWizardSummaryCaption,
            SettingsMenu.EventLogWizardSummaryCaption, SettingsMenu.ComfyWizardSummaryCaption, SettingsMenu.ComfyEditCaption,
        ];
        foreach (string caption in captions)
        {
            Assert.EndsWith("Enter on a row to change it.", caption, StringComparison.Ordinal);
            Assert.DoesNotContain(";", caption, StringComparison.Ordinal);
            Assert.DoesNotContain("Check the", caption, StringComparison.Ordinal);
            Assert.Contains("without saving.", caption, StringComparison.Ordinal);
        }

        Assert.Equal("Test reads the domain under its account without saving. Enter on a row to change it.", SettingsMenu.DirectoryWizardSummaryCaption);
    }

    /// <summary>No ✖ (U+2716) anywhere (2027-01-01, the user's report): Windows Terminal draws it from its color emoji font, purple and two cells wide. ✕ is the plain one.</summary>
    [Fact]
    public void NoString_HoldsTheHeavyX()
    {
        string root = SearXNGBoundaryTests.RepoRoot();
        foreach (string file in new[] { Path.Combine(root, "src", "NeonSidekick"), Path.Combine(root, "assets", "webui"), Path.Combine(root, "docs") }
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
            .Where(f => Path.GetExtension(f) is ".cs" or ".js" or ".html" or ".css" or ".md"
                && !Path.GetRelativePath(root, f).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")))
        {
            Assert.DoesNotMatch(new Regex(@"\u2716|\\u\{?2716|&#(?:x2716|10006);", RegexOptions.IgnoreCase), File.ReadAllText(file));
        }
    }
}
