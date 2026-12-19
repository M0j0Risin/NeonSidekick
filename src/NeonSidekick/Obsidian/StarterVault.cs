using System.Globalization;
using System.Text;
using NeonSidekick.App;
using NeonSidekick.Files;

namespace NeonSidekick.Obsidian;

/// <summary>One thing the starter vault holds: its path in the vault (<c>/</c>-separated) and its text, or null for an empty folder.</summary>
public sealed record StarterItem(string Path, string? Text)
{
    public bool IsFolder => Text is null;

    /// <summary>The path as the pane and the notices name it: a folder ends in a slash.</summary>
    public string Label => IsFolder ? Path + "/" : Path;
}

/// <summary>
/// What <c>/vault init</c> found (2026-12-18): what it would make, what is there already, and what the user should know before saying yes.
/// </summary>
public sealed record StarterPlan(string Root, IReadOnlyList<StarterItem> Missing, IReadOnlyList<StarterItem> Kept, IReadOnlyList<string> Notes);

/// <summary>What a write did: the items made, those that came to be there since the plan (kept), and the error that undid it all.</summary>
public sealed record StarterWrite(IReadOnlyList<string> Created, IReadOnlyList<string> Kept, string? Error);

/// <summary>
/// The starter vault (2026-12-18, the user's design): <c>assets/vaults/starter/</c> embedded by the csproj — a root README with the vault's rules,
/// which the model reads first (<see cref="ObsidianVault.HasReadme"/>), a daily note template, a recipe template and the two settings files that point
/// Obsidian at them — and the two folders they speak of, empty, so made here. <c>/vault init</c> adds what is missing (<see cref="Plan"/>,
/// <see cref="Write"/>) to a vault Obsidian has opened; a file that exists is never changed.
/// </summary>
public static class StarterVault
{
    public const string ResourcePrefix = "vaults/starter/";
    public const string DailyFolder = "Daily Notes";
    public const string RecipesFolder = "Recipes";
    public const string DailyTemplate = "_Templates/Daily Note.md";
    public const string DailyConfig = ".obsidian/daily-notes.json";

    /// <summary>The README's <c>date</c> property, filled with the day it is written; every other <c>{{…}}</c> is Obsidian's or the README's own words.</summary>
    public const string DateLine = "\ndate: {{date:YYYY-MM-DD}}\n";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly Lazy<IReadOnlyList<StarterItem>> s_items = new(Load);

    /// <summary>The five files, the README first, then the two folders.</summary>
    public static IReadOnlyList<StarterItem> Items => s_items.Value;

    /// <summary>The manifest's <c>vaults/starter/</c> files (a Windows build writes the recursive part with <c>\</c>), texts with LF line ends.</summary>
    private static IReadOnlyList<StarterItem> Load() =>
    [
        .. typeof(StarterVault).Assembly.GetManifestResourceNames()
            .Select(name => (Name: name, Path: name.Replace('\\', '/')))
            .Where(r => r.Path.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            .Select(r => new StarterItem(r.Path[ResourcePrefix.Length..], EmbeddedText.Read(r.Name, "The starter vault's file").ReplaceLineEndings("\n")))
            .OrderByDescending(i => i.Path == ObsidianVault.ReadmeName).ThenByDescending(i => i.Path.StartsWith('_')).ThenBy(i => i.Path, StringComparer.Ordinal),
        new StarterItem(DailyFolder, null),
        new StarterItem(RecipesFolder, null),
    ];

    /// <summary>
    /// What <paramref name="root"/> lacks, reading only. <paramref name="daily"/> is the daily-note settings in force
    /// (<see cref="ObsidianVault.DailySettings"/>): where they name another folder, <c>Daily Notes/</c> isn't made; with no settings file and daily notes at the
    /// vault's top already (2026-12-19), neither is the file, which would send the next one elsewhere. A path that is there as
    /// anything, a file where a folder belongs included, counts as there; one a link leads out of the vault is refused, as the vault tools refuse it.
    /// </summary>
    public static StarterPlan Plan(string root, DailyNoteSettings daily)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(daily);
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var missing = new List<StarterItem>();
        var kept = new List<StarterItem>();
        var outside = new List<string>();
        foreach (var item in Items)
        {
            string full = FullPath(root, item);
            if (Exists(full))
            {
                kept.Add(item);
            }
            else if (WorkingDirectory.LinkEscape(root, full, WorkingDirectory.RealLinkTarget) is not null)
            {
                outside.Add(item.Label);
            }
            else
            {
                missing.Add(item);
            }
        }

        var notes = new List<string>();
        // With no settings file yet the new one decides, unless Periodic Notes makes the daily notes.
        bool ours = daily.Source == DailyNotes.CoreSource && missing.Any(i => i.Path == DailyConfig);
        bool newReadme = missing.Any(i => i.Path == ObsidianVault.ReadmeName);
        bool atTop = ours && HasDailyAtTop(root);
        if (atTop)
        {
            ours = false;
            missing.RemoveAll(i => i.Path is DailyConfig or DailyFolder);
            notes.Add(ObsidianText.StarterDailyAtTop(newReadme));
        }

        if (!ours && !atTop && !string.Equals(daily.Folder, DailyFolder, StringComparison.OrdinalIgnoreCase))
        {
            missing.RemoveAll(i => i.Path == DailyFolder);
            notes.Add(ObsidianText.StarterOtherDailyFolder(daily.Source, daily.Folder, newReadme));
        }

        // What the new README and template say, against the settings that stay (2026-12-19): the date format and the template, as the folder above.
        if (!ours && newReadme && !string.Equals(daily.Format, DailyNotes.DefaultFormat, StringComparison.Ordinal))
        {
            notes.Add(ObsidianText.StarterOtherFormat(daily.Source, daily.Format));
        }

        if (!ours && missing.Any(i => i.Path == DailyTemplate))
        {
            if (daily.Template.Length == 0)
            {
                notes.Add(ObsidianText.StarterTemplateUnused(daily.Source));
            }
            else if (!string.Equals(NoteName(daily.Template), NoteName(DailyTemplate), StringComparison.OrdinalIgnoreCase))
            {
                notes.Add(ObsidianText.StarterOtherTemplate(daily.Source, daily.Template));
            }
        }

        if (kept.Any(i => i.Path == ObsidianVault.ReadmeName) && missing.Any(i => !i.Path.StartsWith('.')))
        {
            notes.Add(ObsidianText.StarterReadmeKept);
        }

        notes.AddRange(outside.Select(ObsidianText.StarterOutside));
        return new StarterPlan(root, missing, kept, notes);
    }

    /// <summary>A template's path as Obsidian may spell it: without its <c>.md</c>.</summary>
    private static string NoteName(string path) => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? path[..^3] : path;

    /// <summary>Whether the vault's top folder holds a note named for a day, where Obsidian puts them with no settings; false when it can't be read.</summary>
    private static bool HasDailyAtTop(string root)
    {
        try
        {
            return Directory.EnumerateFiles(root, "????-??-??.md").Any(f =>
                DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Makes the plan's missing items, each opened as a new file only, so one that came since is kept and named. A failure removes what this call
    /// made, and nothing else, and says so.
    /// </summary>
    public static StarterWrite Write(StarterPlan plan, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var created = new List<string>();
        var kept = new List<string>();
        var madeFiles = new List<string>();
        var madeFolders = new List<string>();
        string at = "";
        try
        {
            foreach (var item in plan.Missing)
            {
                at = item.Label;
                string full = FullPath(plan.Root, item);
                if (Exists(full))
                {
                    kept.Add(item.Label);
                    continue;
                }

                if (WorkingDirectory.LinkEscape(plan.Root, full, WorkingDirectory.RealLinkTarget) is not null)
                {
                    throw new IOException(ObsidianText.StarterOutside(item.Label));
                }

                string folder = item.IsFolder ? full : Path.GetDirectoryName(full)!;
                if (!Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);   // one level down at most: the vault itself is there
                    madeFolders.Add(folder);
                }

                if (item.Text is not null)
                {
                    FileStream file;
                    try
                    {
                        file = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    }
                    catch (IOException) when (Exists(full))
                    {
                        kept.Add(item.Label);
                        continue;
                    }

                    madeFiles.Add(full);
                    using (file)
                    {
                        file.Write(Utf8NoBom.GetBytes(TextOf(item, today)));
                    }
                }

                created.Add(item.Label);
            }

            return new StarterWrite(created, kept, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            var left = Remove(madeFiles, madeFolders);
            return new StarterWrite([], kept, ObsidianText.StarterFailed(at, ex.Message, left.Select(p => Path.GetRelativePath(plan.Root, p).Replace('\\', '/')).ToList()));
        }
    }

    /// <summary>An item's text as written on <paramref name="today"/>: the README's own date filled, every other code left for whoever fills it.</summary>
    public static string TextOf(StarterItem item, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(item);
        string text = item.Text ?? "";
        return item.Path == ObsidianVault.ReadmeName
            ? text.Replace(DateLine, "\ndate: " + today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\n", StringComparison.Ordinal)
            : text;
    }

    /// <summary>The View's text: each new file whole under its name, an empty folder as one.</summary>
    public static string ViewText(StarterPlan plan, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return string.Join("\n\n", plan.Missing.Select(i => "── " + i.Label + " ──\n" + (i.IsFolder ? ObsidianText.StarterEmptyFolder : TextOf(i, today).TrimEnd())));
    }

    private static string FullPath(string root, StarterItem item) => Path.Combine(root, item.Path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Whether anything is at <paramref name="full"/>, a link to nothing included.</summary>
    private static bool Exists(string full) => File.Exists(full) || Directory.Exists(full) || WorkingDirectory.RealLinkTarget(full) is not null;

    /// <summary>Takes back what a failed write made, newest first, a folder only when empty; the paths that would not go.</summary>
    private static List<string> Remove(List<string> files, List<string> folders)
    {
        var left = new List<string>();
        foreach (string path in Enumerable.Reverse(files).Concat(Enumerable.Reverse(folders)))
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                else if (Directory.Exists(path))
                {
                    Directory.Delete(path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                left.Add(path);
            }
        }

        return left;
    }
}
