using NeonSidekick.UI;

namespace NeonSidekick.Shell;

/// <summary>
/// <c>/shell env</c> (2026-12-01, the user's ask and picks: what a shell command's environment holds, one variable a line in every group, one
/// value column sized to the longest name): the app's secret variables set now and withheld (names only, values never shown), the variables
/// every child gets (<see cref="ChildEnvironment.Overrides"/>), and on Windows with isolation on the ones the container's folder supplies
/// (TEMP and TMP, git's two, <c>NODE_OPTIONS</c> with <see cref="IsolatedNodeOptions"/>' flags, <c>PYTHONPATH</c> with <see cref="IsolatedPythonStartup"/>'s folder first, <see cref="IsolatedToolFolders"/>'), the container's folder shortened to <c>…\AC</c> and spelled once below, with a
/// tool folder of your own inside the working folder kept; on a Mac (2026-12-03, the review's #101) the private temp's TMPDIR and TMP and the
/// tool folders under it. Nothing starts and no environment is read here: the caller hands in the withheld names
/// (<see cref="ChildEnvironment.WithheldForIsolated"/> under isolation, else <see cref="ChildEnvironment.WithheldForMcp"/>' keys) and the
/// containment's snapshot. Pure.
/// </summary>
public static class ShellEnvironmentView
{
    /// <summary>The group labels' column: the longest label and three blanks.</summary>
    internal static readonly int GroupCells = new[] { ShellText.WithheldLabel, ShellText.SetLabel, ShellText.IsolatedLabel, ShellText.KeptLabel }.Max(TextCells.Width) + 3;

    /// <param name="shell">The default shell's name, for the heading.</param>
    /// <param name="withheld">The withheld variables set now, by name.</param>
    /// <param name="isolated">Whether isolation's container supplies variables here (Windows, isolation on).</param>
    /// <param name="containerFolder">The container's folder, or null before one exists.</param>
    /// <param name="workingFolder">The working folder, for the kept tool folders.</param>
    /// <param name="toolVariables">Your own values of <see cref="IsolatedToolFolders.Names"/> (the containment's snapshot).</param>
    /// <param name="seatbeltTemp">A Mac's private temp (<see cref="SeatbeltPaths.PrivateTemp"/>) when isolation there supplies the variables; null on Windows.</param>
    public static ShellReport Build(string shell, IReadOnlyList<string> withheld, bool isolated, string? containerFolder, string workingFolder, IReadOnlyDictionary<string, string> toolVariables,
        string? seatbeltTemp = null)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(withheld);
        ArgumentNullException.ThrowIfNull(workingFolder);
        ArgumentNullException.ThrowIfNull(toolVariables);
        var withheldNames = withheld.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
        var set = ChildEnvironment.Overrides;
        var isolatedVariables = new List<KeyValuePair<string, string>>();
        var kept = new List<KeyValuePair<string, string>>();
        string? shortFolder = null;
        string? baseFolder = seatbeltTemp ?? containerFolder;
        if (isolated && !string.IsNullOrEmpty(baseFolder))
        {
            if (seatbeltTemp is null)
            {
                shortFolder = "…" + Path.DirectorySeparatorChar + Path.GetFileName(Path.TrimEndingDirectorySeparator(baseFolder));
                string temp = Path.Combine(baseFolder, "Temp");
                isolatedVariables.Add(new("TEMP", temp));
                isolatedVariables.Add(new("TMP", temp));
                isolatedVariables.AddRange(IsolatedGitConfig.Paths(baseFolder).OrderBy(pair => pair.Key == IsolatedGitConfig.GlobalVariable ? 0 : 1));
                isolatedVariables.Add(new(IsolatedNodeOptions.Variable, IsolatedNodeOptions.For(toolVariables.GetValueOrDefault(IsolatedNodeOptions.Variable))));   // Node's flags (later on 2026-12-03)
                // Python's startup folder, then yours, as a command gets it (2026-12-09).
                isolatedVariables.Add(new(ChildEnvironment.PythonPathVariable, IsolatedPythonStartup.PathFor(IsolatedPythonStartup.Folder(baseFolder, workingFolder),
                    toolVariables.GetValueOrDefault(ChildEnvironment.PythonPathVariable))));
            }
            else
            {
                // A Mac reads your own git settings: only the private temp's variables (2026-12-03).
                isolatedVariables.Add(new("TMPDIR", seatbeltTemp));
                isolatedVariables.Add(new("TMP", seatbeltTemp));
            }

            var tools = IsolatedToolFolders.For(baseFolder, workingFolder, toolVariables);
            foreach (var (name, _) in IsolatedToolFolders.Folders)
            {
                if (tools.TryGetValue(name, out string? value))
                {
                    isolatedVariables.Add(new(name, value));
                }
                else if (toolVariables.TryGetValue(name, out string? own))
                {
                    kept.Add(new(name, own));
                }
            }
        }

        var names = withheldNames.Concat(set.Select(pair => pair.Key)).Concat(isolatedVariables.Select(pair => pair.Key)).Concat(kept.Select(pair => pair.Key));
        int nameCells = names.Select(TextCells.Width).DefaultIfEmpty(0).Max() + 2;
        var lines = new List<ShellReportLine>();
        void Group(string label, IReadOnlyList<(string Name, string Value, bool Dim)> rows)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var (name, value, dim) = rows[i];
                lines.Add(ShellText.FactLine(i == 0 ? label : "", GroupCells, [name, value], [nameCells - 2], dimLast: dim));
            }
        }

        if (withheldNames.Count == 0)
        {
            lines.Add(ShellText.FactLine(ShellText.WithheldLabel, GroupCells, [ShellText.NoneSet], [], dimLast: true));
        }
        else
        {
            Group(ShellText.WithheldLabel, [.. withheldNames.Select(name => (name, ShellText.ValueNeverShown, true))]);
        }

        Group(ShellText.SetLabel, [.. set.Select(pair => (pair.Key, pair.Value, false))]);
        if (isolated)
        {
            if (string.IsNullOrEmpty(baseFolder))
            {
                lines.Add(ShellText.FactLine(ShellText.IsolatedLabel, GroupCells, [ShellText.SetAtFirstIsolated], [], dimLast: true));
            }
            else if (shortFolder is null)
            {
                Group(ShellText.IsolatedLabel, [.. isolatedVariables.Select(pair => (pair.Key, pair.Value, false))]);
            }
            else
            {
                Group(ShellText.IsolatedLabel, [.. isolatedVariables.Select(pair => (pair.Key, Shorten(pair.Value, baseFolder, shortFolder), false))]);
                lines.Add(ShellText.DimFactLine(GroupCells, ShellText.ContainerFolderNote(shortFolder, baseFolder)));
            }
        }

        if (kept.Count > 0)
        {
            for (int i = 0; i < kept.Count; i++)
            {
                lines.Add(ShellText.FactLine(i == 0 ? ShellText.KeptLabel : "", GroupCells, [kept[i].Key, kept[i].Value, ShellText.KeptNote], [nameCells - 2, TextCells.Width(kept[i].Value)], dimLast: true));
            }
        }

        string left = shell + (isolated ? ShellText.Separator + ShellText.EnvIsolated : "");
        string right = ShellText.EnvRight(withheldNames.Count, set.Count, isolatedVariables.Count);
        return new ShellReport(TranscriptHeadings.At(ShellText.EnvTitle, left, right), ShellText.PlainHeading(ShellText.EnvHeading, left, right), lines);
    }

    /// <summary><paramref name="value"/> with the container's folder written as its short form: <c>…\AC\Temp</c>.</summary>
    private static string Shorten(string value, string containerFolder, string shortFolder) =>
        value.StartsWith(containerFolder, StringComparison.OrdinalIgnoreCase) ? shortFolder + value[containerFolder.Length..] : value;
}
