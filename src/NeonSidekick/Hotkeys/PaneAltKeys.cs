using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.Plans;
using NeonSidekick.Prompts;
using NeonSidekick.Shopping;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using NeonSidekick.WebUi;
using NeonSidekick.YouTube;

namespace NeonSidekick.Hotkeys;

/// <summary>
/// The panes' Alt+ keys for <c>/keycheck</c> (2026-12-28, the user's ask: "we need to know if any of those is in use too"): on a pane that filters
/// or finds as you type a button answers Alt+letter alone (<see cref="MenuPane"/>, <see cref="InfoPane"/>), so a global hotkey on that chord leaves
/// the button dead with nothing said. One row a chord, the action and its panes in the meaning (the user's pick), after the Keys tab's own rows;
/// <c>/help</c>'s Keys tab and <c>neon_help</c> don't list them (the user's pick: the key check only).
/// Left out: a pane without a filter, where the bare letter works, and the Browser window's own Alt keys.
/// A key comes from its button's constant where there is one, so a changed key moves its row; a new button on a filtering pane needs its line here
/// (<c>KeyCheckTests</c> holds <c>docs/INTERFACE.md</c>'s Alt+letters against this table).
/// </summary>
public static class PaneAltKeys
{
    private const string Pictures = "/favorites, /view";
    private const string Checklists = "the checklists";
    private const string Lists = "/prompts, /youtube list, /browser links";
    private const string OpenRouter = "/model on OpenRouter";

    /// <summary>Every button that needs Alt: its key, what it does, where. A key's entries stand in the order its row says them.</summary>
    private static readonly (char Key, string Word, string Where)[] s_buttons =
    [
        (SettingsMenu.SelectAllKey, "select all", Checklists),
        (EventLogMenu.AskAction.Key, "ask", "/eventlog, /services, /tasks, /ad, /hf"),
        ('a', "attach", Pictures),
        (SavedPromptText.AddKey, "add", "/prompts, /browser links"),

        (EmbeddedLlmText.VramBudgetKey, "VRAM budget", "/catalog, /hf"),
        ('b', "album", Pictures),

        (EventLogMenu.CopyAction.Key, "copy", "/eventlog, /services, /tasks, /ad, /webui"),
        (EventLogMenu.ComputerKey, "computer", "/eventlog, /services, /tasks"),
        (QueueMenu.ClearAllKey, "clear all", Lists + ", Shell › Allowed commands"),
        (PlanText.TalkKey, "talk it through", "/plan open"),
        ('c', "categories", "/favorites"),
        (SettingsMenu.ComfyCheckKey, "check", "ComfyUI › Workflows"),
        (EmbeddedModelFilter.CatalogKey, "the catalog", "/server"),
        (OpenRouterModelFilter.WindowKey, "context", OpenRouter),

        (SettingsMenu.DefaultsKey, "default", Checklists),
        (SavedPromptText.RemoveKey, "remove", Lists),
        (EmbeddedModelFilter.DrafterKey, "drafter", "/catalog"),
        (TasksMenu.DisableAction.Key, "disable", "/tasks"),

        (SavedPromptText.EditKey, "edit", "/prompts"),
        (BrowserLinkText.AddressKey, "address", "/browser links"),
        ('e', "show the file", Pictures),
        (WebUiText.EnabledKey, "on/off", "/webui"),
        (TasksMenu.EndAction.Key, "end", "/tasks"),
        (UsageText.BenchExportKey, "export", "/usage Bench, Database"),

        (DockerMenu.RunningKey, "running only", "/docker"),
        ('f', "folder", "/tasks"),
        (SavedPromptText.FromDraftKey, "from draft", "/prompts"),
        ('f', "find missing", "/favorites"),

        ('g', "all groups", "/ad"),
        ('g', "suggest", "/favorites"),

        ('h', "this folder's sessions", "/usage Sessions"),
        (TasksMenu.HistoryAction.Key, "history", "/tasks"),
        (SettingsMenu.ShowBarKey, "show or hide the bar", "Tool bar, Performance bar"),

        (EmbeddedModelFilter.ShowKey, "installed", "/catalog"),
        (HfText.InstallKey, "install", "/hf"),
        (OpenRouterModelFilter.PicturesKey, "pictures", OpenRouter),

        (EmbeddedLlmText.KvKey, "KV cache", "/server, /catalog, /hf"),
        (WebUiText.CheckKey, "check again", "/webui"),
        (KeyCheckText.ToggleKey, KeyCheckText.ToggleWord, "/help Keys"),

        (DockerMenu.LlmKey, "LLM servers only", "/docker"),
        (WebUiText.ReachKey, WebUiText.ReachWord, "/webui"),
        (PlanText.RalphKey, "Ralph loop", "/plan open"),
        (PerfBarMode.LookKey, "look", "Performance bar"),

        ('m', "more", Pictures),
        (EventLogMenu.MoreKey, "more events", "/eventlog"),
        (MemoryMenu.ModeKey, "Memory mode", "/memory"),
        (SavedPromptText.AsCommandKey, "as command", "/prompts"),
        ('m', "mention", "/tree"),
        (OpenRouterModelFilter.MakerKey, "maker", OpenRouter),

        (SettingsMenu.SelectNoneKey, "select none", Checklists),
        ('n', "nested or direct", "/ad"),
        (BrowserLinkText.NameKey, "name", "/browser links"),
        (TasksMenu.EnableAction.Key, "enable", "/tasks"),

        (EmbeddedModelFilter.SortSizeKey, "sort", "/server, /catalog, /hf, /model on OpenRouter"),
        (PlanText.OpenKey, "open", "/plan open, /hf"),
        (SettingsMenu.ConnectionOpenFileKey, "open a file", "the connection lists"),
        ('o', "collage", Pictures),

        (UsageText.PromptPersonaKey, "persona", "/usage Prompt"),
        ('p', "pin", Pictures),
        (OpenRouterModelFilter.PriceKey, "price", OpenRouter),

        (DockerMenu.RefreshKey, "refresh", "/docker, /eventlog, /services, /tasks, /hf"),
        (MemoryMenu.RememberKey, "remember", "/memory"),
        (UsageText.BenchRunKey, "run", "/usage Bench, /tasks"),
        (UsageText.PromptResetKey, "reset persona", "/usage Prompt"),
        (UsageText.DatabaseReclaimKey, "reclaim", "/usage Database"),
        (ServicesMenu.RestartAction.Key, "restart", "/services"),
        (WebUiText.ResetKey, WebUiText.ResetWord, "/webui"),
        (OpenRouterModelFilter.ReasonsKey, "reasoning", OpenRouter),

        (EmbeddedModelFilter.SizeKey, "size", "/server, /catalog"),
        ('s', "slide show", Pictures),
        (ServicesMenu.StartAction.Key, "start", "/services"),
        ('s', "lockout events", "/ad"),

        ('t', "thumbs", Pictures),
        (SavedPromptText.ToDraftKey, "to draft", "/prompts"),
        (ServicesMenu.StartTypeAction.Key, "start type", "/services"),

        ('u', "users only or all", "/ad"),

        ('v', "view", Pictures),
        (SettingsMenu.DividerKey, "divider", "Tool bar"),

        ('w', "Windows' own", "/tasks"),
        (SettingsMenu.WebUiPaneKey, "the /webui pane", "Client › WebUI"),

        (EmbeddedModelFilter.UncensoredKey, "uncensored", "/server, /catalog"),
        (ServicesMenu.StopAction.Key, "stop", "/services"),
        ('x', "remove missing", "/favorites"),
        (ShoppingText.ForgetKey, "forget", "/shopping add"),

        ('y', "copy", Pictures),

        (FolderText.CollapseAllKey, "collapse all", "/usage Context"),
    ];

    /// <summary>
    /// The named keys, which Shift does too (<see cref="MenuPane.MoveOf"/>, <see cref="MenuPane.SideOf"/>). Left off a Mac's list as the Keys tab's
    /// own Option+arrow rows are left unasked: they reach the app without Option as Meta, so "held by the terminal" could be false.
    /// </summary>
    private static readonly (string Key, string Meaning)[] s_moves =
    [
        ("Alt+Up / Down", "move a row (the lists you can order; Shift does it too)"),
        ("Alt+Left / Right", "pin to a side (the bars' pages; Shift does it too)"),
        ("Alt+Home / End", "move a row to the top or bottom (Shift does it too)"),
    ];

    /// <summary>The rows in the shape of the Keys tab's (<c>KeyRow.Pair</c>): the letters A to Z, <c>Alt+-</c>, then the named keys where they are asked. Pure.</summary>
    public static IReadOnlyList<(string Key, string Meaning)> Rows(bool mac)
    {
        var letters = s_buttons.GroupBy(b => char.ToUpperInvariant(b.Key))
            .OrderBy(g => char.IsAsciiLetter(g.Key) ? 0 : 1).ThenBy(g => g.Key)
            .Select(g => ("Alt+" + g.Key, string.Join(KeyCheck.MeaningSeparator, g.Select(b => b.Word + " (" + b.Where + ")"))));
        return [.. letters, .. mac ? [] : s_moves];
    }
}
