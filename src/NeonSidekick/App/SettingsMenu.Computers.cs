using System.Globalization;
using NeonSidekick.Computers;
using NeonSidekick.Services;
using NeonSidekick.Settings;
using NeonSidekick.Tasks;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The computer families' rows on <c>/tools</c> › Admin (2026-10-15, the admin-tools plan: the EventLog menu's rows made generic over
/// <see cref="ComputerFamily{TConfig}"/>): the offered checklist (<c>local</c> first), the masked password prompt for a runas computer, the
/// wizard (<c>SettingsMenu.ComputerWizard.cs</c>) and the two edit rows. The services' and the tasks' menus are these over their families.
/// </summary>
internal sealed partial class SettingsMenu
{

    /// <summary>The wizards' tests (the screen sets them; null where there is no system, and the wizard says so).</summary>
    public Func<Computer<ServiceComputerConfig>, CancellationToken, Task<(bool Ok, string Text)>>? TestServiceComputer { get; set; }

    public Func<Computer<TaskComputerConfig>, CancellationToken, Task<(bool Ok, string Text)>>? TestTaskComputer { get; set; }

    /// <summary>The value of an <c>… computers offered</c> row: ticked of loaded, <c>none of N</c>. Pinned.</summary>
    public static string ComputersOfferedValue<TConfig>(IReadOnlyList<string>? offered, ComputerCatalog<TConfig> loaded) where TConfig : ComputerConfig
    {
        ArgumentNullException.ThrowIfNull(loaded);
        int kept = loaded.Offered(offered).Computers.Count;
        return (kept == 0 ? "none" : kept.ToString(CultureInfo.InvariantCulture)) + " of " + loaded.Computers.Count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A family's ticked computers on a pick page, the current one under the cursor; the picked name, or null for Esc (2026-10-23, the admin
    /// review's T19: the services and tasks panes each had a copy).
    /// </summary>
    public static async Task<string?> PickComputerAsync<TConfig>(MenuPane pane, string title, IReadOnlyList<Computer<TConfig>> computers, string current, CancellationToken cancellationToken)
        where TConfig : ComputerConfig
    {
        ArgumentNullException.ThrowIfNull(pane);
        ArgumentNullException.ThrowIfNull(computers);
        int width = computers.Max(c => c.Name.Length) + 2;
        var rows = computers.Select(c => Spectre.Console.Markup.Escape(c.Name.PadRight(width)) + Theme.DimMarkup(ComputerNote(c))).ToList();
        int cursor = Math.Max(0, computers.ToList().FindIndex(c => string.Equals(c.Name, current, StringComparison.OrdinalIgnoreCase)));
        var page = new MenuPage(title + " · computer", rows, PickKeys);
        return await pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is { Row: var row } && row >= 0 && row < computers.Count ? computers[row].Name : null;
    }

    /// <summary>A computer's note on the checklist: where, as whom, read or readwrite, the detail. Pinned.</summary>
    public static string ComputerNote<TConfig>(Computer<TConfig> computer) where TConfig : ComputerConfig
    {
        ArgumentNullException.ThrowIfNull(computer);
        var c = computer.Config;
        var parts = new List<string> { computer.Where, computer.IsLocal ? "as " + computer.Account : c.IsRunAs ? "runas " + c.User?.Trim() : "as you" };
        parts.Add(c.ReadWrite ? "readwrite" + (c.ControlActions is { } actions ? " (" + (actions.Count == 0 ? "no actions" : string.Join(", ", actions)) + ")" : "") : "read");
        parts.Add(c.DetailWord);
        return string.Join(" · ", parts);
    }

    /// <summary>The status line after an edit row opened an admin family's file. Pinned.</summary>
    public static string AdminEditingNotice(string path, string file) => $"Opened {path} in the editor; the tools read {file} at their next call.";
}
