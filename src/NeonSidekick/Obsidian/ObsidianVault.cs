using System.Globalization;
using System.Text;
using System.Text.Json;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;

namespace NeonSidekick.Obsidian;

/// <summary>
/// A <c>vault_delete</c> that passed its checks (2026-12-03, <c>Private deletes</c>): the vault's root, the file, its path in the vault, the notes and
/// canvases linking it, the "also named" tail, and whether the system's bin (not the vault's <c>.trash</c>) would keep it.
/// </summary>
public sealed record VaultDeletePlan(string Root, string Full, string Relative, IReadOnlyList<string> LinkedFrom, string Also, bool ToBin);

/// <summary>How <c>vault_write</c> puts its content in a note.</summary>
public enum VaultWriteMode
{
    Create,
    Overwrite,
    Append,
    Prepend,
}

/// <summary>What <c>vault_list</c> lists.</summary>
public enum VaultListing
{
    Notes,
    Tags,
    Properties,
}

/// <summary>
/// The user's Obsidian vault as the tools reach it (2026-09-22, the user's ask: "Obsidian integration"),
/// the <see cref="Git.GitAccess"/> counterpart — a folder of Markdown notes read and written straight on
/// disk, so it works whether Obsidian is running or not (Obsidian watches the folder and picks every
/// change up), needs no plugin, no network and starts no process.
///
/// <para>The root is the setting <c>Obsidian › Vault</c>, read on every call; it is a vault when it holds
/// a <c>.obsidian</c> folder (<see cref="IsVault"/>). Every path resolves inside it (<see cref="WorkingDirectory.IsInside"/>,
/// the sandbox's check on the path's spelling), and nothing under a dot-folder — <c>.obsidian</c> (the
/// app's config), <c>.trash</c>, <c>.git</c> — is ever written or listed: Obsidian's own. Notes are found
/// the way Obsidian resolves a link (<see cref="NoteIndex.Resolve"/>); the index is re-walked on each
/// call and re-reads only what changed. A write goes through <see cref="WorkingDirectory.WriteAtomically"/>
/// and keeps the note's byte-order mark and line endings; <see cref="Move"/> rewrites every link that
/// pointed at the note. Calls are serialised on one lock: the model's calls are sequential, but the
/// screen and a background check must never interleave a walk. Nothing throws for a model's mistake —
/// every refusal is an <see cref="ObsidianText"/> sentence starting <c>Error:</c>.</para>
/// </summary>
public sealed class ObsidianVault
{
    public const string ConfigFolderName = ".obsidian";
    public const string TrashFolderName = ".trash";
    public const string Category = "Obsidian";

    public const int DefaultSearchLimit = 50;
    public const int MaxSearchLimit = 200;
    public const int DefaultListLimit = 100;
    public const int MaxListLimit = 500;
    public const int MaxLinesShown = 200;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Func<string> _root;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly NoteIndex _index = new();

    /// <param name="root">The setting in force, read on every call: a save in <c>/tools</c> needs no rebind.</param>
    /// <param name="time">The clock "today" is read from for the daily note.</param>
    public ObsidianVault(Func<string> root, TimeProvider time)
    {
        _root = root ?? throw new ArgumentNullException(nameof(root));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>
    /// Whether the shopping tools are offered (2026-10-17, the user's report), read at each <c>vault_write</c> and <c>vault_move</c>: while true
    /// they refuse a note named as a shopping or grocery list (<see cref="Shopping.ShoppingFileGuard"/>). Null never refuses.
    /// </summary>
    public Func<bool>? ShoppingListGuard { get; set; }

    /// <summary>Whether <paramref name="root"/> is a vault: an existing folder with a <c>.obsidian</c> folder in it.</summary>
    public static bool IsVault(string? root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return false;
        }

        try
        {
            return Directory.Exists(Path.Combine(root.Trim(), ConfigFolderName));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The note at a vault's root that holds its own rules (2026-12-18, the user's ask): layout, naming, what to check before saving.</summary>
    public const string ReadmeName = "README.md";

    /// <summary>
    /// Whether <paramref name="root"/> holds a <see cref="ReadmeName"/> (2026-12-18): the default rules then send the model to it first
    /// (<see cref="Llm.Assistant.ObsidianReadmeRule"/>). The root's own alone: one in a subfolder is a note like any other. One the notes leave out
    /// (<see cref="NoteIndex.Skipped"/>: hidden, or a link) counts as none (2026-12-19), since the vault tools can't read it.
    /// </summary>
    public static bool HasReadme(string? root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return false;
        }

        try
        {
            var readme = new FileInfo(Path.Combine(root.Trim(), ReadmeName));
            return readme.Exists && (readme.Attributes & NoteIndex.Skipped) == 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The root in force, full and without a trailing separator; empty when the setting is.</summary>
    public string Root
    {
        get
        {
            string configured = _root().Trim();
            if (configured.Length == 0)
            {
                return "";
            }

            try
            {
                return Path.TrimEndingDirectorySeparator(Path.GetFullPath(configured));
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
            {
                return configured;
            }
        }
    }

    /// <summary>The root checked and the index current, or the refusal; the walk reads <paramref name="cancellationToken"/> (2026-10-22, review V4).</summary>
    private bool Open(out string root, out string error, CancellationToken cancellationToken = default)
    {
        root = Root;
        if (root.Length == 0)
        {
            error = ObsidianText.NoVault;
            return false;
        }

        if (!IsVault(root))
        {
            error = ObsidianText.NotAVault(root);
            return false;
        }

        _index.Refresh(root, cancellationToken);
        error = "";
        return true;
    }

    /// <summary>
    /// The system's bin for <see cref="Delete"/> under <c>.obsidian/app.json</c>'s <c>trashOption</c> <c>system</c> (2026-10-22, review U6, the
    /// fix plan's D3); null, or a bin that has no room on the vault's volume, uses the vault's <c>.trash</c>.
    /// </summary>
    public Func<IRecycleBin?>? SystemTrash { get; set; }

    // ---- resolution ----

    /// <summary>A <c>note</c> argument as a link target: <c>[[Plan#Goals|the plan]]</c> as <c>Plan</c> (and its <c>#Goals</c>).</summary>
    public static string Reference(string note, out string subpath)
    {
        ArgumentNullException.ThrowIfNull(note);
        string text = note.Trim();
        if (text.StartsWith('!'))
        {
            text = text[1..];
        }

        if (text.StartsWith("[[", StringComparison.Ordinal) && text.EndsWith("]]", StringComparison.Ordinal))
        {
            text = text[2..^2];
        }

        int pipe = text.IndexOf('|', StringComparison.Ordinal);
        if (pipe >= 0)
        {
            text = text[..pipe];
        }

        NoteScanner.SplitSubpath(text, out string target, out subpath);
        return target;
    }

    /// <summary>The existing note <paramref name="note"/> names, or the refusal; <paramref name="also"/> the ambiguity line.</summary>
    private bool TryNote(string note, out NoteEntry entry, out string also, out string error, ResolveFor use = ResolveFor.Read)
    {
        entry = null!;
        also = "";
        string target = Reference(note, out _);
        if (target.Length == 0)
        {
            error = ObsidianText.Required("note");
            return false;
        }

        var found = _index.Resolve(target, use: use);
        if (found.Attachment is { } attachment)
        {
            error = ObsidianText.NotANote(attachment);
            return false;
        }

        if (found.Note is null)
        {
            string name = VaultPaths.NameOf(VaultPaths.Normalize(target));
            var near = _index.Notes.Where(n => n.Name.Contains(name, StringComparison.OrdinalIgnoreCase) || n.Aliases.Any(a => a.Contains(name, StringComparison.OrdinalIgnoreCase)))
                .Take(5).Select(n => n.Relative).ToList();
            error = ObsidianText.NotFound(target, near);
            return false;
        }

        // A call that changes the note never picks one of several of its name (review J5): the path is asked for.
        if (use == ResolveFor.Write && found.Others.Count > 0)
        {
            error = ObsidianText.AmbiguousChange(target, [found.Note.Relative, .. found.Others]);
            return false;
        }

        entry = found.Note;
        also = ObsidianText.AlsoNamed(entry.Name, found.Others);
        error = "";
        return true;
    }

    /// <summary>Why a note's lines could not be had, in the vault's words (2026-10-22, review K4: an unreadable note said "not a text file").</summary>
    private static string NotRead(NoteRead why, string relative, string detail) => why switch
    {
        NoteRead.TooLarge => ObsidianText.TooLargeToRead(relative),
        NoteRead.NotText => ObsidianText.Failed("read", relative, "not a text file"),
        _ => ObsidianText.Failed("read", relative, detail),
    };

    /// <summary>
    /// Where a new note named <paramref name="note"/> goes: a path as given (<c>.md</c> added); a bare name
    /// into the folder <c>app.json</c>'s "Default location for new notes" names (the root otherwise). Refused
    /// outside the vault, under a dot-folder, or with another extension.
    /// </summary>
    private bool TryNewPath(string root, string note, out string relative, out string full, out string error)
    {
        relative = full = "";
        string target = VaultPaths.Normalize(Reference(note, out _));
        if (target.Length == 0)
        {
            error = ObsidianText.Required("note");
            return false;
        }

        if (!target.Contains('/', StringComparison.Ordinal) && NewNoteFolder(root) is { Length: > 0 } folder)
        {
            target = folder + "/" + target;
        }

        return TryPath(root, target, out relative, out full, out error);
    }

    /// <summary>A vault-relative note path checked: inside, not hidden, <c>.md</c> (added when it has no extension).</summary>
    private static bool TryPath(string root, string target, out string relative, out string full, out string error)
    {
        relative = full = "";
        if (target.Split('/').FirstOrDefault(part => part is not ("." or "..") && !VaultPaths.IsValidName(part)) is { } bad)
        {
            error = ObsidianText.BadName(bad);
            return false;
        }

        if (!VaultPaths.IsNote(target))
        {
            if (VaultPaths.HasFileExtension(target))
            {
                error = ObsidianText.NotANote(target);
                return false;
            }

            target += VaultPaths.NoteExtension;
        }

        try
        {
            full = Path.GetFullPath(Path.Combine(root, target.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException)
        {
            error = ObsidianText.OutsideVault(target);
            return false;
        }

        if (!WorkingDirectory.IsInside(root, full) || string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
        {
            error = ObsidianText.OutsideVault(target);
            return false;
        }

        relative = Path.GetRelativePath(root, full).Replace('\\', '/');
        if (VaultPaths.IsHidden(relative))
        {
            error = ObsidianText.HiddenPath(relative);
            return false;
        }

        if (Refusal(root, full, relative, WriteRole.Write) is { } refused)
        {
            error = refused;
            return false;
        }

        error = "";
        return true;
    }

    /// <summary>
    /// Why a vault write may not reach <paramref name="full"/>, or null (2026-10-22): a link in the vault that leads outside it (review H5:
    /// vault_write, vault_move and vault_daily wrote through a symlink or junction to anywhere), and the write guard's refusals on the file it
    /// lands on — a shopping list's name reached through an alias or a move into a folder (review H16), a database (review J14), the home.
    /// </summary>
    private static string? Refusal(string root, string full, string relative, WriteRole role)
    {
        if (WorkingDirectory.LinkEscape(root, full, WorkingDirectory.RealLinkTarget) is not null)
        {
            return ObsidianText.OutsideVault(relative);
        }

        return WriteGuard.Judge(root, full, role) is { } guarded ? FileText.Error(guarded, relative, role == WriteRole.Write ? "write" : "delete") : null;
    }

    private static string? NewNoteFolder(string root)
    {
        var config = ReadConfig(root, "app.json", ObsidianJsonContext.Default.ObsidianAppConfigFile);
        return config is { NewFileLocation: "folder", NewFileFolderPath: { } folder } ? VaultPaths.Normalize(folder) : null;
    }

    private static T? ReadConfig<T>(string root, string file, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) where T : class
    {
        string path = Path.Combine(root, ConfigFolderName, file);
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), type) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            DiagnosticLog.Debug(Category, $"Could not read {path}: {ex.Message}");
            return null;
        }
    }

    // ---- reading ----

    /// <summary>
    /// <c>vault_read</c>: the note's text, or one heading's section of it (the heading line to the next heading
    /// of the same or a higher level), or a window of lines — <paramref name="startLine"/> always a line of
    /// the whole note, so the header's <c>next: start_line</c> means the same with or without a heading.
    /// </summary>
    public string Read(string note, string heading, int? startLine, int? maxLines, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!Open(out _, out string error, cancellationToken) || !TryNote(note, out var entry, out string also, out error))
            {
                return error;
            }

            if (NoteIndex.TryReadLines(entry.Full, out var lines, out string detail) is { } why)
            {
                return NotRead(why, entry.Relative, detail);
            }

            int from = 1;
            int to = lines.Count;
            if (heading.Trim().Length > 0)
            {
                // The headings of the lines just read, not the index's (2026-10-22, review J6: a note changed since the walk had its section
                // cut at the old lines).
                var headings = NoteScanner.Scan(lines).Headings;
                if (Section(headings, heading, lines.Count) is not { } section)
                {
                    return ObsidianText.HeadingNotFound(entry.Relative, heading.Trim().TrimStart('#').Trim(), headings.Select(h => h.Text).ToList());
                }

                (from, to) = section;
            }

            int sectionStart = from;
            int sectionEnd = to;
            // A negative start_line counts from the end, the note's or the section's, as read_file does (2026-10-22, review M10: it was ignored),
            // and one past the section's end is refused rather than read as an empty, inverted range.
            if (startLine is { } s && s != 0)
            {
                long wanted = s < 0 ? (long)sectionEnd + s + 1 : s;
                if (wanted > sectionEnd && heading.Trim().Length > 0)
                {
                    return ObsidianText.PastSection(entry.Relative, heading.Trim().TrimStart('#').Trim(), s, sectionStart, sectionEnd);
                }

                from = (int)Math.Clamp(wanted, sectionStart, Math.Max(sectionStart, (long)lines.Count + 1));
            }

            // In long (2026-10-22, review I16: max_lines int.MaxValue made from + m - 1 wrap, and the window came back empty).
            if (maxLines is { } m && m > 0 && (long)from + m - 1 < to)
            {
                to = from + m - 1;
            }

            var sb = new StringBuilder();
            bool truncated = false;
            bool lineCut = false;
            int cutLine = 0, cutLength = 0;
            int last = from - 1;
            for (int i = from; i <= to && i <= lines.Count; i++)
            {
                // A line over the cap is cut rather than skipped (2026-10-22, review K3: a first line past it read as nothing, and "next" pointed at
                // the same line for ever), never inside a surrogate pair.
                if (sb.Length + lines[i - 1].Length + 1 > WorkingDirectory.MaxReadChars && sb.Length > 0)
                {
                    truncated = true;
                    break;
                }

                if (sb.Length > 0)
                {
                    sb.Append('\n');
                }

                if (lines[i - 1].Length > WorkingDirectory.MaxReadChars && cutLine == 0)
                {
                    cutLine = i;
                    cutLength = lines[i - 1].Length;
                }

                lineCut |= lines[i - 1].Length > WorkingDirectory.MaxReadChars;
                sb.Append(TextCut.Safe(lines[i - 1], WorkingDirectory.MaxReadChars));
                last = i;
            }

            var result = new ReadResult(FileOutcome.Ok, entry.Relative, sb.ToString(), lines.Count, from, last, truncated, LineCut: lineCut) { CutLine = cutLine, CutLength = cutLength };
            string text = FileText.Read(result);
            if (heading.Trim().Length > 0 && last == sectionEnd && !truncated && last < lines.Count)
            {
                // The whole section read: the header's "next" would point past it, into the next heading's.
                int hint = text.IndexOf(FileText.NextHint(last + 1), StringComparison.Ordinal);
                text = hint < 0 ? text : text.Remove(hint, FileText.NextHint(last + 1).Length);
            }

            return ObsidianText.WithAlso(text, also);
        }
    }

    /// <summary>The 1-based line range of <paramref name="heading"/>'s section (<c>## Goals</c> or <c>Goals</c>, any case), or null.</summary>
    private static (int From, int To)? Section(IReadOnlyList<NoteHeading> headings, string heading, int lineCount)
    {
        string wanted = heading.Trim().TrimStart('#').Trim();
        for (int i = 0; i < headings.Count; i++)
        {
            if (!string.Equals(headings[i].Text, wanted, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int end = lineCount;
            for (int j = i + 1; j < headings.Count; j++)
            {
                if (headings[j].Level <= headings[i].Level)
                {
                    end = headings[j].Line - 1;
                    break;
                }
            }

            return (headings[i].Line, end);
        }

        return null;
    }

    /// <summary>
    /// <c>vault_search</c>: the lines holding <paramref name="query"/> (any case), and the notes whose name or
    /// alias holds it, within <paramref name="folder"/> and <paramref name="tag"/> when given; frontmatter lines count.
    /// </summary>
    public string Search(string query, string tag, string folder, int? limit, CancellationToken cancellationToken = default)
    {
        string q = query.Trim();
        if (q.Length == 0)
        {
            return ObsidianText.SearchNeedsQuery;
        }

        lock (_gate)
        {
            if (!Open(out _, out string error, cancellationToken))
            {
                return error;
            }

            int cap = Math.Clamp(limit ?? DefaultSearchLimit, 1, MaxSearchLimit);
            var hits = new List<string>();
            // Counted as the volume compares paths (2026-10-23, the Mac pass: on a case-sensitive volume Plan.md and plan.md were "1 note").
            var notes = new HashSet<string>(_index.PathComparer);
            int total = 0;
            int unread = 0;
            foreach (var entry in Filter(folder, tag))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || entry.Aliases.Any(a => a.Contains(q, StringComparison.OrdinalIgnoreCase)))
                {
                    total++;
                    notes.Add(entry.Relative);
                    if (hits.Count < cap)
                    {
                        hits.Add(entry.Relative + ": (name)");
                    }
                }

                // No further than 2 MB a note (review H7), and a note left unread is counted, not passed over in silence.
                if (NoteIndex.TryReadLines(entry.Full, out var lines, out _) is not null)
                {
                    unread++;
                    continue;
                }

                for (int i = 0; i < lines.Count; i++)
                {
                    if (!lines[i].Contains(q, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    total++;
                    notes.Add(entry.Relative);
                    if (hits.Count < cap)
                    {
                        hits.Add(entry.Relative + ":" + (i + 1).ToString(CultureInfo.InvariantCulture) + ": " + Clip(lines[i]));
                    }
                }
            }

            string scope = Scope(folder, tag);
            string skipped = unread > 0 ? ObsidianText.NotSearched(unread) : "";
            if (total == 0)
            {
                return $"no matches for \"{q}\"{scope}" + skipped;
            }

            string head = $"{ObsidianText.Count(total, "match", "matches")} in {ObsidianText.Count(notes.Count, "note")} for \"{q}\"{scope}"
                + (total > hits.Count ? ObsidianText.FirstShown(hits.Count, cap, MaxSearchLimit) : "") + skipped + ":";
            return head + "\n" + string.Join("\n", hits);
        }
    }

    private static string Scope(string folder, string tag)
    {
        var parts = new List<string>(2);
        if (VaultPaths.Normalize(folder) is { Length: > 0 } f)
        {
            parts.Add("in " + f + "/");
        }

        if (tag.Trim().TrimStart('#') is { Length: > 0 } t)
        {
            parts.Add("tagged #" + t);
        }

        return parts.Count == 0 ? "" : " " + string.Join(", ", parts);
    }

    private IEnumerable<NoteEntry> Filter(string folder, string tag)
    {
        string f = VaultPaths.Normalize(folder);
        string t = tag.Trim().TrimStart('#');
        return _index.Notes.Where(n =>
            (f.Length == 0 || n.Relative.StartsWith(f + "/", StringComparison.OrdinalIgnoreCase))
            && (t.Length == 0 || n.HasTag(t)));
    }

    private static string Clip(string line)
    {
        string trimmed = line.Trim();
        return trimmed.Length <= WorkingDirectory.MaxLineChars ? trimmed : TextCut.Safe(trimmed, WorkingDirectory.MaxLineChars - 1) + "…";
    }

    /// <summary>
    /// <c>vault_list</c>: the notes (path order; with <paramref name="property"/> its value beside each), or every
    /// tag with how many notes carry it, or every property key with its count — within the filters given.
    /// </summary>
    public string List(VaultListing what, string folder, string tag, string property, string value, int? limit, CancellationToken cancellationToken = default)
    {
        // A value with no property to hold it (2026-10-22, review V9: it was dropped, and every note listed as if it matched).
        if (value.Trim().Length > 0 && property.Trim().Length == 0)
        {
            return ObsidianText.ValueNeedsProperty;
        }

        lock (_gate)
        {
            if (!Open(out _, out string error, cancellationToken))
            {
                return error;
            }

            int cap = Math.Clamp(limit ?? DefaultListLimit, 1, MaxListLimit);
            string key = property.Trim();
            string wanted = value.Trim();
            var notes = Filter(folder, tag).Where(n => key.Length == 0
                || (n.Frontmatter.Find(key) is { } p && (wanted.Length == 0 || NoteProperties.Matches(p, wanted)))).ToList();
            string scope = Scope(folder, tag) + (key.Length == 0 ? "" : wanted.Length == 0 ? $" with {key}" : $" with {key}: {wanted}");
            string cut = _index.Truncated ? $" (the vault is larger than {NoteIndex.MaxNotes.ToString("N0", CultureInfo.InvariantCulture)} notes; the rest are not indexed)" : "";
            switch (what)
            {
                case VaultListing.Tags:
                    var tags = notes.SelectMany(n => n.Tags.Distinct(StringComparer.OrdinalIgnoreCase))
                        .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
                        .Select(g => (Tag: g.First(), Count: g.Count()))
                        .OrderByDescending(g => g.Count).ThenBy(g => g.Tag, StringComparer.OrdinalIgnoreCase).ToList();
                    return Listed(ObsidianText.Count(tags.Count, "tag") + scope + cut, tags.Select(t => $"#{t.Tag} ({t.Count.ToString(CultureInfo.InvariantCulture)})").ToList(), cap);
                case VaultListing.Properties:
                    var keys = notes.SelectMany(n => n.Frontmatter.Properties.Select(p => p.Key).Distinct(StringComparer.OrdinalIgnoreCase))
                        .GroupBy(k => k, StringComparer.OrdinalIgnoreCase)
                        .Select(g => (Key: g.First(), Count: g.Count()))
                        .OrderByDescending(g => g.Count).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
                    return Listed(ObsidianText.Count(keys.Count, "property", "properties") + scope + cut, keys.Select(k => $"{k.Key} ({k.Count.ToString(CultureInfo.InvariantCulture)})").ToList(), cap);
                default:
                    var rows = notes.Select(n => key.Length > 0 && n.Frontmatter.Find(key) is { } p ? n.Relative + " · " + ClipValue(NoteProperties.Describe(p).ReplaceLineEndings(" ")) : n.Relative).ToList();
                    return Listed(ObsidianText.Count(notes.Count, "note") + scope + cut, rows, cap);
            }
        }
    }

    private static string Listed(string head, IReadOnlyList<string> rows, int cap)
    {
        if (rows.Count == 0)
        {
            return head;
        }

        string more = rows.Count > cap ? "\n… " + ObsidianText.Count(rows.Count - cap, "more") + ObsidianText.MoreHint(cap, MaxListLimit) : "";
        return Capped(head + ":\n" + string.Join("\n", rows.Take(cap))) + more;
    }

    /// <summary>The most characters a link or a property value shows in a result (2026-10-22, review M4: raw text went in whole).</summary>
    public const int MaxValueChars = 200;

    /// <summary>A value or link as a result shows it: <see cref="MaxValueChars"/> at most, cut whole, with an ellipsis.</summary>
    public static string ClipValue(string text) =>
        text.Length <= MaxValueChars ? text : TextCut.Safe(text, MaxValueChars - 1) + "…";

    /// <summary>A result held to <see cref="WorkingDirectory.MaxReadChars"/>, cut at a line, with a note (review M4: megabytes into the context).</summary>
    public static string Capped(string text)
    {
        if (text.Length <= WorkingDirectory.MaxReadChars)
        {
            return text;
        }

        int at = text.LastIndexOf('\n', WorkingDirectory.MaxReadChars - 200);
        return (at > 0 ? text[..at] : TextCut.Safe(text, WorkingDirectory.MaxReadChars - 200)) + "\n" + ObsidianText.ResultCut;
    }

    /// <summary><c>vault_links</c>: the note's outgoing links (resolved or not), its embeds, and every link to it.</summary>
    public string Links(string note, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!Open(out string root, out string error, cancellationToken) || !TryNote(note, out var entry, out string also, out error))
            {
                return error;
            }

            var links = entry.Scan.Links.Where(l => !l.IsEmbed).ToList();
            var embeds = entry.Scan.Links.Where(l => l.IsEmbed).ToList();
            var back = _index.Backlinks(entry, cancellationToken).Where(b => !ReferenceEquals(b.Source, entry)).ToList();
            var canvases = CanvasesLinking(root, entry, cancellationToken);
            int unresolved = links.Count(l => !_index.ResolveLink(entry, l).Found);
            var sb = new StringBuilder();
            sb.Append(entry.Relative).Append(": ").Append(ObsidianText.Count(links.Count, "link")).Append(" out");
            if (unresolved > 0)
            {
                sb.Append(" (").Append(unresolved.ToString(CultureInfo.InvariantCulture)).Append(" unresolved)");
            }

            sb.Append(", ").Append(ObsidianText.Count(embeds.Count, "embed")).Append(", ").Append(ObsidianText.Count(back.Count, "backlink"));
            Section("Links out", links);
            Section("Embeds", embeds);
            if (back.Count > 0)
            {
                sb.Append("\nBacklinks:");
                foreach (var (source, link) in back.Take(MaxLinesShown))
                {
                    sb.Append("\n  ").Append(source.Relative).Append(':').Append(link.Line.ToString(CultureInfo.InvariantCulture)).Append(": ").Append(ClipValue(link.Raw));
                }

                if (back.Count > MaxLinesShown)
                {
                    sb.Append("\n  … ").Append(ObsidianText.Count(back.Count - MaxLinesShown, "more"));
                }
            }

            // The canvases that place it or link it (review O4).
            if (canvases.Count > 0)
            {
                sb.Append("\nCanvases:");
                foreach (string canvas in canvases.Take(MaxLinesShown))
                {
                    sb.Append("\n  ").Append(canvas);
                }
            }

            return ObsidianText.WithAlso(Capped(sb.ToString()), also);

            void Section(string title, List<NoteLink> list)
            {
                if (list.Count == 0)
                {
                    return;
                }

                sb.Append('\n').Append(title).Append(':');
                foreach (var link in list.Take(MaxLinesShown))
                {
                    var found = _index.ResolveLink(entry, link);
                    sb.Append("\n  ").Append(ClipValue(link.Raw)).Append(" → ").Append(found.Relative ?? "unresolved")
                        .Append(" (line ").Append(link.Line.ToString(CultureInfo.InvariantCulture)).Append(')');
                }

                if (list.Count > MaxLinesShown)
                {
                    sb.Append("\n  … ").Append(ObsidianText.Count(list.Count - MaxLinesShown, "more"));
                }
            }
        }
    }

    // ---- writing ----

    /// <summary>A note's text as it sits on disk: decoded, with whether it had a byte-order mark and its line ending.</summary>
    /// <summary>A note's text with the encoding it is in (2026-10-22, the codec: a UTF-16 or code-page note is written back as it was) and its main line ending.</summary>
    private readonly record struct NoteText(string Text, TextCodec Codec, string NewLine);

    private static bool TryReadText(string full, string relative, out NoteText text, out string error)
    {
        text = default;
        try
        {
            var info = new FileInfo(full);
            if (info.Length > WorkingDirectory.MaxTextFileBytes)
            {
                error = ObsidianText.TooLarge(relative);
                return false;
            }

            byte[] bytes = RegularFiles.ReadAllBytes(full);
            if (WorkingDirectory.LooksBinary(bytes))
            {
                error = ObsidianText.Failed("edit", relative, "not a text file");
                return false;
            }

            // The note's own encoding and its main line ending (2026-10-22, review H6: "\r\n" if any, else "\n", forced one form on a mixed note).
            string decoded = TextFile.Decode(bytes, out var codec);
            text = new NoteText(decoded, codec, WorkingDirectory.DetectLineEnding(decoded));
            error = "";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ObsidianText.Failed("read", relative, ex.Message);
            return false;
        }
    }

    /// <summary>Whether <paramref name="text"/> in <paramref name="codec"/> would pass what a note may hold (review K6: every edit after would refuse it).</summary>
    private static bool TooLargeAfter(string text, TextCodec codec) =>
        text.Length > WorkingDirectory.MaxTextFileBytes || (codec.Encode(text)?.LongLength ?? 0) > WorkingDirectory.MaxTextFileBytes;

    /// <summary>A note written back in its own encoding and mark; an <see cref="IOException"/> (the callers' failure) when that can't hold the text.</summary>
    private static void WriteText(string full, string text, TextCodec codec)
    {
        byte[] body = codec.Encode(text) ?? throw new IOException(FileText.CannotEncode(Path.GetFileName(full), codec.Label ?? "UTF-8"));
        WorkingDirectory.WriteAtomically(full, body);
    }

    /// <summary>Lines joined with <paramref name="newLine"/>, ending with one; no lines, no text.</summary>
    private static string Join(IReadOnlyList<string> lines, string newLine) => lines.Count == 0 ? "" : string.Join(newLine, lines) + newLine;

    /// <summary>
    /// <c>vault_write</c>. <see cref="VaultWriteMode.Create"/> makes a new note and refuses an existing one;
    /// <see cref="VaultWriteMode.Overwrite"/> replaces the whole note, for good (until 2026-10-01 the setting <c>File safe edits</c>
    /// copied the previous version into the vault's <c>.trash</c> first; it went, and the user's call is that a write never
    /// trashes — only <see cref="Delete"/> uses the vault's <c>.trash</c>); <see cref="VaultWriteMode.Append"/> adds at the end, or at the end of
    /// <paramref name="heading"/>'s section; <see cref="VaultWriteMode.Prepend"/> adds right after the frontmatter, or right
    /// under the heading. The last three create a missing note (a heading then is refused). The content takes the note's line endings.
    /// </summary>
    public string Write(string note, string content, VaultWriteMode mode, string heading, CancellationToken cancellationToken = default)
    {
        // write_file's cap per call (2026-10-22, review K6: an append of any length grew a note past what every later edit can read).
        if (content.Length > WorkingDirectory.MaxWriteChars)
        {
            return ObsidianText.ContentTooLong;
        }

        lock (_gate)
        {
            if (!Open(out string root, out string error, cancellationToken))
            {
                return error;
            }

            NoteEntry? existing = null;
            string also = "";
            if (mode != VaultWriteMode.Create && Reference(note, out _).Length > 0)
            {
                // A path as written, else a name; never a suffix or an alias, and one of several of a name is asked for by its path
                // (2026-10-22, review J5: an overwrite of a missing path reached a different note).
                var found = _index.Resolve(Reference(note, out _), use: ResolveFor.Write);
                existing = found.Note;
                if (found.Attachment is { } attachment)
                {
                    return ObsidianText.NotANote(attachment);
                }

                if (existing is not null && found.Others.Count > 0)
                {
                    return ObsidianText.AmbiguousChange(Reference(note, out _), [existing.Relative, .. found.Others]);
                }
            }

            string relative;
            string full;
            if (existing is not null)
            {
                relative = existing.Relative;
                full = existing.Full;
            }
            else if (!TryNewPath(root, note, out relative, out full, out error))
            {
                return error;
            }
            else if (File.Exists(full) && mode == VaultWriteMode.Create)
            {
                return ObsidianText.Exists(relative);
            }

            if (existing is not null && Refusal(root, full, relative, WriteRole.Write) is { } refused)
            {
                return refused;
            }

            string h = heading.Trim().TrimStart('#').Trim();
            bool created = !File.Exists(full);
            try
            {
                string result;
                if (created || mode is VaultWriteMode.Create or VaultWriteMode.Overwrite)
                {
                    if (created && h.Length > 0 && mode is VaultWriteMode.Append or VaultWriteMode.Prepend)
                    {
                        return ObsidianText.HeadingNotFound(relative, h, []);
                    }

                    var codec = TextCodec.Utf8;
                    string newLine = "\n";
                    if (!created)
                    {
                        if (!TryReadText(full, relative, out var old, out error))
                        {
                            return error;
                        }

                        (codec, newLine) = (old.Codec, old.NewLine);
                    }

                    string text = Join(WorkingDirectory.SplitLines(content), newLine);
                    WriteText(full, text, codec);
                    result = mode is VaultWriteMode.Append or VaultWriteMode.Prepend
                        ? ObsidianText.Inserted(relative, created: true, mode == VaultWriteMode.Append, "", text)
                        : ObsidianText.Wrote(relative, created, text);
                }
                else
                {
                    if (!TryReadText(full, relative, out var old, out error))
                    {
                        return error;
                    }

                    var lines = WorkingDirectory.SplitLines(old.Text);
                    var added = WorkingDirectory.SplitLines(content);
                    int at;
                    if (h.Length > 0)
                    {
                        // The headings of the text read now (review J6).
                        var headings = NoteScanner.Scan(lines).Headings;
                        if (Section(headings, h, lines.Count) is not { } section)
                        {
                            return ObsidianText.HeadingNotFound(relative, h, headings.Select(x => x.Text).ToList());
                        }

                        if (mode == VaultWriteMode.Prepend)
                        {
                            at = section.From;
                        }
                        else
                        {
                            at = section.To;
                            while (at > section.From && lines[at - 1].Trim().Length == 0)
                            {
                                at--;
                            }
                        }
                    }
                    else
                    {
                        at = mode == VaultWriteMode.Prepend ? NoteProperties.BodyStart(lines) : lines.Count;
                    }

                    lines.InsertRange(at, added);
                    string text = Join(lines, old.NewLine);
                    if (TooLargeAfter(text, old.Codec))
                    {
                        return ObsidianText.WouldBeTooLarge(relative);
                    }

                    WriteText(full, text, old.Codec);
                    result = ObsidianText.Inserted(relative, created: false, mode == VaultWriteMode.Append, h, text);
                }

                _index.Update(relative, full);
                return ObsidianText.WithAlso(result, also);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return ObsidianText.Failed("write", relative, ex.Message);
            }
        }
    }

    /// <summary>
    /// A free name in the vault's <c>.trash</c> for the file at <paramref name="full"/>, the folder made when missing:
    /// its own name, then <c>Plan 1.md</c>, <c>Plan 2.md</c>, … with <paramref name="extension"/> (2026-09-22; <see cref="Delete"/>
    /// keeps an attachment's own). Nothing there is ever overwritten.
    /// </summary>
    private static string TrashTarget(string root, string full, string extension)
    {
        string trash = Path.Combine(root, TrashFolderName);
        Directory.CreateDirectory(trash);
        string name = Path.GetFileNameWithoutExtension(full);
        string candidate = Path.Combine(trash, name + extension);
        for (int n = 1; File.Exists(candidate) || Directory.Exists(candidate); n++)
        {
            candidate = Path.Combine(trash, name + " " + n.ToString(CultureInfo.InvariantCulture) + extension);
        }

        return candidate;
    }

    /// <summary>
    /// <c>vault_delete</c> (2026-09-22, the user's ask, behind the setting <c>Obsidian › Allow delete (.trash)</c>, on by default since 2026-09-23):
    /// one note — named as Obsidian names it — or one attachment by its path, moved into the vault's <c>.trash</c>
    /// under a free name (Obsidian's "Move to Obsidian trash"), never destroyed. A folder, a file under a dot-folder
    /// or a name nothing matches is refused. The links that still point at it are left alone (a deletion is no
    /// rename) and named in the result, so the model can tell the user what now reads as unresolved.
    /// </summary>
    public string Delete(string target, CancellationToken cancellationToken = default) =>
        DeleteCheck(target, out var plan, cancellationToken) ?? Delete(plan!, forGood: false);

    /// <summary>
    /// <see cref="Delete(string, CancellationToken)"/> with a last word on the file (2026-12-08, review #34: the favorites' guard ran between the
    /// check and the delete, outside the lock, so a rename in that gap deleted a file it never judged): the check, <paramref name="refuse"/> on the
    /// file's full path and the delete, all under one hold of the vault's lock (it is reentrant). <paramref name="refuse"/>'s text, when it gives
    /// one, is the answer and nothing moves.
    /// </summary>
    public string Delete(string target, Func<string, string?> refuse, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(refuse);
        lock (_gate)
        {
            if (DeleteCheck(target, out var plan, cancellationToken) is { } refused)
            {
                return refused;
            }

            return refuse(plan!.Full) ?? Delete(plan, forGood: false);
        }
    }

    /// <summary>
    /// <see cref="Delete(string, CancellationToken)"/>'s checks alone, under the lock and nothing moved (2026-12-03, <c>Private deletes</c>: the card
    /// can't wait inside the lock, and asks only for a delete that will go ahead): the refusal's text, or null with the <paramref name="plan"/>
    /// for <see cref="Delete(VaultDeletePlan, bool)"/>.
    /// </summary>
    public string? DeleteCheck(string target, out VaultDeletePlan? plan, CancellationToken cancellationToken = default)
    {
        plan = null;
        lock (_gate)
        {
            if (!Open(out string root, out string error, cancellationToken))
            {
                return error;
            }

            string reference = Reference(target, out _);
            string normalized = VaultPaths.Normalize(reference);
            if (normalized.Length == 0)
            {
                return ObsidianText.Required("note");
            }

            if (VaultPaths.IsHidden(normalized))
            {
                return ObsidianText.HiddenPath(normalized);
            }

            string asPath;
            try
            {
                asPath = Path.GetFullPath(Path.Combine(root, normalized.Replace('/', Path.DirectorySeparatorChar)));
            }
            catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException)
            {
                return ObsidianText.OutsideVault(normalized);
            }

            if (!WorkingDirectory.IsInside(root, asPath) || string.Equals(asPath, root, StringComparison.OrdinalIgnoreCase))
            {
                return ObsidianText.OutsideVault(normalized);
            }

            // The note first, the folder after (2026-10-22, review K15: Projects/ beside Projects.md made the note impossible to delete by name);
            // by its path or its name, never an alias, and one of several of a name asked for by its path (review J5's rule).
            var found = _index.Resolve(reference, use: ResolveFor.Write);
            if (found.Note is { } candidate && found.Others.Count > 0)
            {
                return ObsidianText.AmbiguousChange(reference, [candidate.Relative, .. found.Others]);
            }

            if (found.Relative is null && Directory.Exists(asPath))
            {
                return ObsidianText.IsAFolder(Path.GetRelativePath(root, asPath).Replace('\\', '/'));
            }

            if (found.Relative is not { } relative)
            {
                string name = VaultPaths.NameOf(normalized);
                var near = _index.Notes.Where(n => n.Name.Contains(name, StringComparison.OrdinalIgnoreCase) || n.Aliases.Any(a => a.Contains(name, StringComparison.OrdinalIgnoreCase)))
                    .Take(5).Select(n => n.Relative).ToList();
                return ObsidianText.NotFound(reference, near);
            }

            string full = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            string also = found.Note is { } named ? ObsidianText.AlsoNamed(named.Name, found.Others) : "";

            // The notes whose links still reach it, read before the move: once it is gone they resolve to nothing.
            var linkedFrom = new List<string>();
            foreach (var source in _index.Notes)
            {
                if (ReferenceEquals(source, found.Note))
                {
                    continue;
                }

                bool links = source.Scan.Links.Any(link =>
                {
                    var hit = _index.ResolveLink(source, link);
                    return found.Note is not null
                        ? ReferenceEquals(hit.Note, found.Note)
                        : hit.Note is null && string.Equals(hit.Attachment, relative, StringComparison.OrdinalIgnoreCase);
                });
                if (links)
                {
                    linkedFrom.Add(source.Relative);
                }
            }

            // The canvases that place it or link it (review O4).
            linkedFrom.AddRange(found.Note is { } placed ? CanvasesLinking(root, placed, cancellationToken) : CanvasesPlacing(root, relative, cancellationToken));
            linkedFrom.Sort(StringComparer.OrdinalIgnoreCase);
            if (Refusal(root, full, relative, WriteRole.Remove) is { } refused)
            {
                return refused;
            }

            // The system's bin keeps it only where the bin would take it (review 3's pass 19: Delete falls through to .trash otherwise).
            bool toBin = TrashOption(root) == "system" && SystemTrash?.Invoke() is { } systemBin && systemBin.Probe(root) is null;
            plan = new VaultDeletePlan(root, full, relative, linkedFrom, also, toBin);
            return null;
        }
    }

    /// <summary>
    /// Deletes what a passed <see cref="DeleteCheck"/> found: where the vault sends deleted files, or for good with <paramref name="forGood"/>
    /// (2026-12-03, a private conversation's <c>Private deletes</c> alone: never otherwise, D15). A file gone since the check is not found.
    /// </summary>
    public string Delete(VaultDeletePlan plan, bool forGood)
    {
        ArgumentNullException.ThrowIfNull(plan);
        (string root, string full, string relative, var linkedFrom, string also) = (plan.Root, plan.Full, plan.Relative, plan.LinkedFrom, plan.Also);
        lock (_gate)
        {
            if (!File.Exists(full))
            {
                return ObsidianText.NotFound(relative, []);
            }

            try
            {
                if (forGood)
                {
                    File.Delete(full);
                    DiagnosticLog.Info(Category, $"Deleted {relative} for good (a private conversation)");
                    return ObsidianText.WithAlso(ObsidianText.DeletedForGood(relative, linkedFrom, MaxLinesShown), also);
                }

                // Where Obsidian's own setting sends a deleted file (2026-10-22, review U6, the fix plan's D3): the system's bin under
                // trashOption system (its default), the vault's .trash under local — and under none too, never deleted for good (D15).
                if (TrashOption(root) == "system" && SystemTrash?.Invoke() is { } bin)
                {
                    var recycled = bin.Move(full);
                    if (recycled.Outcome == RecycleOutcome.Recycled)
                    {
                        DiagnosticLog.Info(Category, $"Deleted {relative} into the {FileText.RecycleBinName}");
                        return ObsidianText.WithAlso(ObsidianText.Deleted(relative, "the " + FileText.RecycleBinName, linkedFrom, MaxLinesShown), also);
                    }

                    if (recycled.Outcome == RecycleOutcome.Failed)
                    {
                        return ObsidianText.Failed("delete", relative, recycled.Message);
                    }
                }

                string destination = TrashTarget(root, full, Path.GetExtension(full));
                File.Move(full, destination);
                DiagnosticLog.Info(Category, $"Deleted {relative} into {destination}");
                return ObsidianText.WithAlso(ObsidianText.Deleted(relative, TrashFolderName + "/" + Path.GetFileName(destination), linkedFrom, MaxLinesShown), also);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return ObsidianText.Failed("delete", relative, ex.Message);
            }
        }
    }

    /// <summary>
    /// <c>.obsidian/app.json</c>'s <c>trashOption</c>, lower-cased: <c>system</c>, <c>local</c> or <c>none</c>; <c>system</c> when absent or
    /// unknown (review U6: no source confirms the strings, so an unknown one lands in a bin, never nowhere). The key matched without case.
    /// </summary>
    private static string TrashOption(string root)
    {
        using var doc = ReadJson(root, "app.json");
        if (doc?.RootElement is { ValueKind: JsonValueKind.Object } app)
        {
            foreach (var property in app.EnumerateObject())
            {
                if (property.Name.Equals("trashOption", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
                {
                    string option = property.Value.GetString()!.Trim().ToLowerInvariant();
                    return option is "local" or "none" ? option : "system";
                }
            }
        }

        return "system";
    }

    /// <summary>One of <c>.obsidian</c>'s JSON files as a document (comments and trailing commas tolerated), or null; the caller disposes it.</summary>
    private static JsonDocument? ReadJson(string root, string file)
    {
        string path = Path.Combine(root, ConfigFolderName, file.Replace('/', Path.DirectorySeparatorChar));
        try
        {
            return File.Exists(path)
                ? JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            DiagnosticLog.Debug(Category, $"Could not read {path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>The canvases (vault paths) with a file card for <paramref name="note"/> or a text card's wikilink to it (review O4).</summary>
    private List<string> CanvasesLinking(string root, NoteEntry note, CancellationToken cancellationToken) =>
        Canvases(root, cancellationToken, (canvas, nodes) => nodes.Any(n =>
            (n.Type == "file" && n.File is { } f && _index.PathComparer.Equals(VaultPaths.Normalize(f), note.Relative))
            || (n.Type == "text" && n.Text is { } t && TextLinks(t, VaultPaths.FolderOf(canvas)).Any(l => ReferenceEquals(l.Found.Note, note)))));

    /// <summary>The canvases with a file card for the attachment at <paramref name="relative"/>.</summary>
    private List<string> CanvasesPlacing(string root, string relative, CancellationToken cancellationToken) =>
        Canvases(root, cancellationToken, (_, nodes) => nodes.Any(n => n.Type == "file" && n.File is { } f && _index.PathComparer.Equals(VaultPaths.Normalize(f), relative)));

    private List<string> Canvases(string root, CancellationToken cancellationToken, Func<string, IReadOnlyList<CanvasNode>, bool> keep)
    {
        var found = new List<string>();
        foreach (string canvas in _index.Attachments.Where(CanvasFile.IsCanvas).Take(CanvasFile.MaxCanvases))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReadCanvas(root, canvas) is { } json && keep(canvas, CanvasFile.Nodes(json)))
            {
                found.Add(canvas);
            }
        }

        return found;
    }

    /// <summary>A canvas's text, at most 2 MB, or null.</summary>
    private static string? ReadCanvas(string root, string relative)
    {
        try
        {
            return RegularFiles.ReadAtMost(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)), WorkingDirectory.MaxTextFileBytes) is { } bytes
                ? WorkingDirectory.Decode(bytes, out _)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A text card's wikilinks, each with what it resolves to from <paramref name="folder"/> (the canvas's).</summary>
    private IEnumerable<(NoteLink Link, Resolution Found)> TextLinks(string text, string folder) =>
        NoteScanner.Scan(WorkingDirectory.SplitLines(text)).Links.Where(l => l.IsWiki && l.Target.Length > 0)
            .Select(l => (l, _index.Resolve(l.Target, folder, markdown: false, ResolveFor.Link)));

    /// <summary>
    /// <c>vault_properties</c>: the note's properties; or, with <paramref name="set"/> (an object of keys and
    /// values) and/or <paramref name="remove"/> (keys), the note with those changed in one write — only the
    /// lines of the named keys touched (<see cref="NoteProperties"/>) — and the properties after.
    /// </summary>
    public string Properties(string note, JsonElement? set, IReadOnlyList<string> remove, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(remove);
        lock (_gate)
        {
            // A change finds its note as a write does (review J5's rule); a read as a read.
            var use = set is null && remove.Count == 0 ? ResolveFor.Read : ResolveFor.Write;
            if (!Open(out string root, out string error, cancellationToken) || !TryNote(note, out var entry, out string also, out error, use))
            {
                return error;
            }

            if (set is null && remove.Count == 0)
            {
                return ObsidianText.WithAlso(DescribeProperties(entry), also);
            }

            if (!TryReadText(entry.Full, entry.Relative, out var old, out error))
            {
                return error;
            }

            var lines = WorkingDirectory.SplitLines(old.Text);
            var setKeys = new List<string>();
            if (set is { } changes)
            {
                foreach (var property in changes.EnumerateObject())
                {
                    string key = property.Name.Trim();
                    if (key.Length == 0)
                    {
                        continue;
                    }

                    if (!NoteProperties.TryRender(key, property.Value, out var rendered))
                    {
                        return ObsidianText.BadProperty(key);
                    }

                    lines = NoteProperties.Set(lines, key, rendered);
                    setKeys.Add(key);
                }
            }

            var removed = new List<string>();
            var missing = new List<string>();
            foreach (var key in remove.Select(k => k.Trim()).Where(k => k.Length > 0))
            {
                lines = NoteProperties.Remove(lines, key, out bool gone);
                (gone ? removed : missing).Add(key);
            }

            try
            {
                if ((setKeys.Count > 0 || removed.Count > 0) && Refusal(root, entry.Full, entry.Relative, WriteRole.Write) is { } refused)
                {
                    return refused;
                }

                if (setKeys.Count > 0 || removed.Count > 0)
                {
                    WriteText(entry.Full, Join(lines, old.NewLine), old.Codec);
                    _index.Update(entry.Relative, entry.Full);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return ObsidianText.Failed("write", entry.Relative, ex.Message);
            }

            var after = _index.Get(entry.Relative) ?? entry;
            return ObsidianText.WithAlso(ObsidianText.PropertiesChanged(entry.Relative, setKeys, removed, missing) + "\n" + DescribeProperties(after), also);
        }
    }

    private static string DescribeProperties(NoteEntry entry)
    {
        var properties = entry.Frontmatter.Properties;
        var sb = new StringBuilder(ObsidianText.PropertiesHeader(entry.Relative, properties.Count));
        foreach (var property in properties)
        {
            sb.Append('\n').Append(ClipValue(NoteProperties.Describe(property)));
        }

        var inline = entry.Scan.Tags.Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (inline.Count > 0)
        {
            sb.Append("\n(inline tags: ").Append(string.Join(", ", inline.Select(t => "#" + t))).Append(')');
        }

        return Capped(sb.ToString());
    }

    /// <summary>
    /// The daily-notes settings in force (2026-10-22, review U10: daily-notes.json was read whatever else said): Periodic Notes' daily settings
    /// while that community plugin is on and makes the daily notes, else <c>.obsidian/daily-notes.json</c> (or the plugin's defaults), marked
    /// <see cref="DailyNoteSettings.CoreOff"/> when <c>core-plugins.json</c> has the core Daily notes plugin off.
    /// </summary>
    public DailyNoteSettings DailySettings(string root)
    {
        if (PeriodicDaily(root) is { } periodic)
        {
            return periodic;
        }

        var core = DailyNotes.Settings(ReadConfig(root, "daily-notes.json", ObsidianJsonContext.Default.DailyNotesConfigFile));
        return CorePluginOn(root, "daily-notes") is false ? core with { CoreOff = true } : core;
    }

    /// <summary>
    /// Whether <c>core-plugins.json</c> has the core plugin <paramref name="id"/> on — an array of the ones on (older vaults) or an object of
    /// id → true/false (newer) — or null with no file to say.
    /// </summary>
    private static bool? CorePluginOn(string root, string id)
    {
        using var doc = ReadJson(root, "core-plugins.json");
        if (doc is null)
        {
            return null;
        }

        var plugins = doc.RootElement;
        if (plugins.ValueKind == JsonValueKind.Array)
        {
            return plugins.EnumerateArray().Any(p => p.ValueKind == JsonValueKind.String && p.GetString() == id);
        }

        if (plugins.ValueKind == JsonValueKind.Object)
        {
            return plugins.TryGetProperty(id, out var on) && on.ValueKind == JsonValueKind.True;
        }

        return null;
    }

    /// <summary>Periodic Notes' daily settings (<c>plugins/periodic-notes/data.json</c>'s <c>daily</c>) while it is on and its daily notes are, else null.</summary>
    private static DailyNoteSettings? PeriodicDaily(string root)
    {
        using var community = ReadJson(root, "community-plugins.json");
        if (community?.RootElement is not { ValueKind: JsonValueKind.Array } enabled
            || !enabled.EnumerateArray().Any(p => p.ValueKind == JsonValueKind.String && p.GetString() == "periodic-notes"))
        {
            return null;
        }

        using var data = ReadJson(root, "plugins/periodic-notes/data.json");
        if (data?.RootElement is not { ValueKind: JsonValueKind.Object } settings
            || !settings.TryGetProperty("daily", out var daily) || daily.ValueKind != JsonValueKind.Object
            || !daily.TryGetProperty("enabled", out var on) || on.ValueKind != JsonValueKind.True)
        {
            return null;
        }

        string format = Text(daily, "format");
        return new DailyNoteSettings(DailyNotes.Clean(Text(daily, "folder")), format.Trim().Length == 0 ? DailyNotes.DefaultFormat : format.Trim(),
            DailyNotes.Clean(Text(daily, "template")), DailyNotes.PeriodicSource);

        static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    }

    /// <summary>
    /// <c>vault_daily</c>: the daily note for <paramref name="date"/> (<see cref="DailyNotes.TryParseDay"/>, today by default),
    /// created from the plugin's template when missing — the way Obsidian's "Open today's daily note" does — with
    /// <paramref name="append"/> added at its end when given; the note's text after.
    /// </summary>
    public string Daily(string date, string append, CancellationToken cancellationToken = default)
    {
        if (append.Length > WorkingDirectory.MaxWriteChars)
        {
            return ObsidianText.ContentTooLong;
        }

        lock (_gate)
        {
            if (!Open(out string root, out string error, cancellationToken))
            {
                return error;
            }

            var now = _time.GetLocalNow();
            if (!DailyNotes.TryParseDay(date, DateOnly.FromDateTime(now.DateTime), out var day))
            {
                return ObsidianText.BadDate(date.Trim());
            }

            var settings = DailySettings(root);
            if (!TryPath(root, DailyNotes.PathFor(settings, day), out string relative, out string full, out error))
            {
                return error;
            }

            var status = new List<string>(3);
            if (settings.Source == DailyNotes.PeriodicSource)
            {
                status.Add(ObsidianText.DailyFromPeriodic);
            }
            else if (settings.CoreOff)
            {
                status.Add(ObsidianText.DailyNotesOff);
            }

            try
            {
                if (!File.Exists(full))
                {
                    string template = "";
                    string text = "";
                    if (settings.Template.Length > 0 && _index.Resolve(settings.Template).Note is { } source)
                    {
                        template = source.Relative;
                        // The note's name, its day and the daily format as the plugin fills a template (review U5), the zone for X and Z (review I15).
                        text = DailyNotes.ApplyTemplate(TryReadText(source.Full, source.Relative, out var t, out _) ? t.Text : "", VaultPaths.NameOf(relative), day, now.DateTime, settings.Format, now.Offset);
                    }

                    WriteText(full, text.Length == 0 ? "" : Join(WorkingDirectory.SplitLines(text), "\n"), TextCodec.Utf8);
                    status.Add(ObsidianText.CreatedFrom(template));
                }

                if (append.Trim().Length > 0)
                {
                    if (!TryReadText(full, relative, out var old, out error))
                    {
                        return error;
                    }

                    var lines = WorkingDirectory.SplitLines(old.Text);
                    lines.AddRange(WorkingDirectory.SplitLines(append));
                    string joined = Join(lines, old.NewLine);
                    if (TooLargeAfter(joined, old.Codec))
                    {
                        return ObsidianText.WouldBeTooLarge(relative);
                    }

                    WriteText(full, joined, old.Codec);
                    status.Add("appended");
                }

                _index.Update(relative, full);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return ObsidianText.Failed("write", relative, ex.Message);
            }

            if (!TryReadText(full, relative, out var current, out error))
            {
                return error;
            }

            var shown = WorkingDirectory.SplitLines(current.Text);
            string body = string.Join("\n", shown);
            if (body.Length > WorkingDirectory.MaxReadChars)
            {
                body = TextCut.Safe(body, WorkingDirectory.MaxReadChars) + "\n… (cut; vault_read reads the rest)";
            }

            string header = ObsidianText.DailyHeader(relative, string.Join(", ", status), shown.Count);
            return body.Length == 0 ? header.TrimEnd(':') : header + "\n" + body;
        }
    }

    // ---- moving ----

    /// <summary>One span of a note's line to replace, and the text the scan saw there (2026-10-22, review J6: checked before it is replaced).</summary>
    private readonly record struct LinkEdit(int Line, int Column, int Length, string Text, string Expected);

    /// <summary>
    /// <c>vault_move</c>: the note renamed or moved to <paramref name="to"/> — a bare name renames it in its folder, a
    /// path ending <c>/</c> (or naming a folder) moves it there under its name, anything else is the new path — and every
    /// link that pointed at it rewritten, Obsidian's "Automatically update internal links": a wikilink by name keeps the
    /// name while it still finds the note alone, else takes the new name or, when that is shared, the path; a
    /// path-form or Markdown link takes the new path (a Markdown link relative to its note stays relative). The moved
    /// note's own relative Markdown links are re-aimed from its new folder. Every new text is computed before anything is
    /// written; the other notes are written first, then the note is moved, then its own rewrite lands.
    /// </summary>
    public string Move(string note, string to, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!Open(out string root, out string error, cancellationToken) || !TryNote(note, out var entry, out _, out error, ResolveFor.Write))
            {
                return error;
            }

            string dest = VaultPaths.Normalize(to);
            if (dest.Length == 0)
            {
                return ObsidianText.Required("to");
            }

            bool intoFolder = to.Trim().EndsWith('/') || to.Trim().EndsWith('\\') || Directory.Exists(Path.Combine(root, dest.Replace('/', Path.DirectorySeparatorChar)));
            if (intoFolder)
            {
                dest = VaultPaths.Join(dest, Path.GetFileName(entry.Relative));
            }
            else if (!dest.Contains('/', StringComparison.Ordinal))
            {
                dest = VaultPaths.Join(entry.Folder, dest);
            }

            if (!TryPath(root, dest, out string newRelative, out string newFull, out error))
            {
                return error;
            }

            if (Refusal(root, entry.Full, entry.Relative, WriteRole.Remove) is { } taken)
            {
                return taken;
            }

            if (string.Equals(newRelative, entry.Relative, StringComparison.Ordinal))
            {
                return ObsidianText.NothingToMove;
            }

            if (File.Exists(newFull) && !string.Equals(newFull, entry.Full, StringComparison.OrdinalIgnoreCase))
            {
                return ObsidianText.MoveTargetExists(newRelative);
            }

            string newName = VaultPaths.NameOf(newRelative);
            string newFolder = VaultPaths.FolderOf(newRelative);
            // Whether a bare name finds the moved note alone afterwards: no other note (or alias) goes by it.
            bool Unique(string name) => !_index.Notes.Any(n => !ReferenceEquals(n, entry) && (string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase) || n.Aliases.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase))));
            string newNoExt = newRelative[..^VaultPaths.NoteExtension.Length];

            // Every note's edits, computed before any write.
            var plans = new List<(NoteEntry Source, List<LinkEdit> Edits)>();
            foreach (var source in _index.Notes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool self = ReferenceEquals(source, entry);
                var edits = new List<LinkEdit>();
                foreach (var link in source.Scan.Links)
                {
                    if (link.Target.Length == 0)
                    {
                        continue;
                    }

                    var found = _index.ResolveLink(source, link);
                    string fromFolder = self ? newFolder : source.Folder;
                    if (ReferenceEquals(found.Note, entry))
                    {
                        if (Rewrite(link, found.By, fromFolder) is { } text && text != link.Raw)
                        {
                            edits.Add(new LinkEdit(link.Line, link.Column, link.Length, text, link.Raw));
                        }
                    }
                    else if (self && !link.IsWiki && found.By == ResolveBy.RelativePath && found.Relative is { } target
                        && !string.Equals(newFolder, entry.Folder, StringComparison.OrdinalIgnoreCase))
                    {
                        string url = NoteScanner.Encode(Markdownish(link, VaultPaths.RelativeFrom(newFolder, target))) + EncodeSubpath(link.Subpath);
                        edits.Add(new LinkEdit(link.Line, link.Column, link.Length, (link.IsEmbed ? "!" : "") + "[" + link.Alias + "](" + url + Title(link) + ")", link.Raw));
                    }
                }

                if (edits.Count > 0)
                {
                    plans.Add((source, edits));
                }
            }

            var rewritten = new List<(NoteEntry Source, string Old, string Text, TextCodec Codec, int Count)>();
            foreach (var (source, edits) in plans)
            {
                if (!TryReadText(source.Full, source.Relative, out var old, out error))
                {
                    return error;
                }

                string changed;
                try
                {
                    changed = Apply(old.Text, edits);
                }
                catch (IOException ex)
                {
                    // A note changed since the walk: nothing written anywhere (review J6).
                    return ObsidianText.MoveFailedPartway(ex.Message, [], movedNote: false);
                }

                rewritten.Add((source, old.Text, changed, old.Codec, edits.Count));
            }

            // The canvases' file cards and text cards that reach the note (2026-10-22, review O4), planned with the notes.
            var canvases = new List<(string Relative, string Full, string Old, string Text)>();
            foreach (string canvas in _index.Attachments.Where(CanvasFile.IsCanvas).Take(CanvasFile.MaxCanvases))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (ReadCanvas(root, canvas) is not { } json)
                {
                    continue;
                }

                string folder = VaultPaths.FolderOf(canvas);
                string? next = CanvasFile.Rewrite(json,
                    file => _index.PathComparer.Equals(VaultPaths.Normalize(file), entry.Relative) ? newRelative : null,
                    text =>
                    {
                        var edits = TextLinks(text, folder).Where(l => ReferenceEquals(l.Found.Note, entry))
                            .Select(l => Rewrite(l.Link, l.Found.By, folder) is { } t && t != l.Link.Raw ? new LinkEdit(l.Link.Line, l.Link.Column, l.Link.Length, t, l.Link.Raw) : (LinkEdit?)null)
                            .OfType<LinkEdit>().ToList();
                        return edits.Count == 0 ? null : Apply(text, edits);
                    });
                if (next is not null)
                {
                    canvases.Add((canvas, Path.Combine(root, canvas.Replace('/', Path.DirectorySeparatorChar)), json, next));
                }
            }

            // Written in order, every earlier write taken back if a later one fails before the note itself has moved (2026-10-22, review N8:
            // a failed move left links pointing at a path that was never made, and the answer never said whether the note moved).
            var done = new List<(string Relative, string Full, string Old, TextCodec Codec)>();
            bool moved = false;
            try
            {
                foreach (var (source, old, text, codec, _) in rewritten.Where(r => !ReferenceEquals(r.Source, entry)))
                {
                    WriteText(source.Full, text, codec);
                    done.Add((source.Relative, source.Full, old, codec));
                }

                foreach (var (relative, full, old, text) in canvases)
                {
                    WriteText(full, text, TextCodec.Utf8);
                    done.Add((relative, full, old, TextCodec.Utf8));
                }

                Directory.CreateDirectory(Path.GetDirectoryName(newFull)!);
                File.Move(entry.Full, newFull);
                moved = true;
                if (rewritten.FirstOrDefault(r => ReferenceEquals(r.Source, entry)) is { Source: not null } own)
                {
                    WriteText(newFull, own.Text, own.Codec);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                var notPutBack = new List<string>();
                if (!moved)
                {
                    foreach (var (relative, full, old, codec) in done)
                    {
                        try
                        {
                            WriteText(full, old, codec);
                        }
                        catch (Exception undo) when (undo is IOException or UnauthorizedAccessException)
                        {
                            notPutBack.Add(relative);
                        }
                    }
                }

                _index.Refresh(root, CancellationToken.None);
                return moved
                    ? ObsidianText.MovedOwnLinksFailed(entry.Relative, newRelative, ex.Message)
                    : ObsidianText.MoveFailedPartway(ex.Message, notPutBack, movedNote: false);
            }

            _index.Refresh(root, CancellationToken.None);
            int links = rewritten.Sum(r => r.Count);
            string result = ObsidianText.Moved(entry.Relative, newRelative, links, rewritten.Count + canvases.Count);
            var list = rewritten.Select(r => (ReferenceEquals(r.Source, entry) ? newRelative : r.Source.Relative) + " (" + r.Count.ToString(CultureInfo.InvariantCulture) + ")")
                .Concat(canvases.Select(c => c.Relative + " (canvas)")).ToList();
            // The notes the move could not look into (2026-10-22, review H10: past MaxNotes, or too big or unreadable, said nothing).
            int unread = _index.Notes.Count(n => n.NotRead is not null);
            string notChecked = ObsidianText.MoveUnchecked(unread, _index.Truncated);
            return (list.Count == 0 ? result : result + ":\n" + string.Join("\n", list)) + notChecked;

            string? Rewrite(NoteLink link, ResolveBy by, string fromFolder)
            {
                string bang = link.IsEmbed ? "!" : "";
                if (link.IsWiki)
                {
                    string target;
                    // A target with no folder in it is a name, whichever way it was found (a root note matches by path too).
                    bool byName = !link.Target.Contains('/', StringComparison.Ordinal);
                    if (byName && by == ResolveBy.Alias)
                    {
                        return null;   // an alias travels with the note's properties
                    }

                    if (byName && string.Equals(VaultPaths.NameOf(link.Target), newName, StringComparison.OrdinalIgnoreCase) && Unique(newName))
                    {
                        return null;
                    }

                    target = byName && Unique(newName) ? newName : newNoExt;
                    if (VaultPaths.IsNote(link.Target))
                    {
                        target += VaultPaths.NoteExtension;
                    }

                    string pipe = link.Raw.Contains("\\|", StringComparison.Ordinal) ? "\\|" : "|";   // a link in a table escapes its pipe
                    return bang + "[[" + target + link.Subpath + (link.Alias is null ? "" : pipe + link.Alias) + "]]";
                }

                if (by is ResolveBy.Name && !link.Target.Contains('/', StringComparison.Ordinal)
                    && string.Equals(VaultPaths.NameOf(link.Target), newName, StringComparison.OrdinalIgnoreCase) && Unique(newName))
                {
                    return null;
                }

                string path = by == ResolveBy.RelativePath ? VaultPaths.RelativeFrom(fromFolder, newRelative) : newRelative;
                string url = NoteScanner.Encode(Markdownish(link, path)) + EncodeSubpath(link.Subpath);
                return bang + "[" + link.Alias + "](" + url + Title(link) + ")";
            }
        }
    }

    /// <summary>A Markdown link's title kept through a rewrite, after one space (2026-10-22, review H19).</summary>
    private static string Title(NoteLink link) => link.Title.Length == 0 ? "" : " " + link.Title;

    /// <summary>A path the way the link wrote its own: with <c>.md</c> when it had one, without when it did not.</summary>
    private static string Markdownish(NoteLink link, string path) =>
        VaultPaths.IsNote(link.Target) || !VaultPaths.IsNote(path) ? path : path[..^VaultPaths.NoteExtension.Length];

    private static string EncodeSubpath(string subpath) =>
        subpath.Length == 0 ? "" : "#" + NoteScanner.Encode(subpath[1..]);

    /// <summary>
    /// The text with the edits applied, each span of its line replaced — from the last to the first, so the columns hold; the line endings as
    /// they were. The lines start where the scanner's do (2026-10-22, review H1: '\n' alone here, '\r\n', '\n' and a lone '\r' there since
    /// <see cref="WorkingDirectory.SplitLines"/>, so a CR-only note's edits landed at wrong offsets or threw); an edit that no longer fits
    /// its line is an <see cref="IOException"/>, the move's failure, never a write at the wrong place.
    /// </summary>
    private static string Apply(string text, List<LinkEdit> edits)
    {
        var starts = new List<int> { 0 };
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
                starts.Add(i + 1);
            }
            else if (text[i] is '\n' or '\r')
            {
                starts.Add(i + 1);
            }
        }

        var sb = new StringBuilder(text);
        foreach (var edit in edits.OrderByDescending(e => e.Line).ThenByDescending(e => e.Column))
        {
            if (edit.Line < 1 || edit.Line > starts.Count || starts[edit.Line - 1] + edit.Column + edit.Length > text.Length
                || string.CompareOrdinal(text, starts[edit.Line - 1] + edit.Column, edit.Expected, 0, edit.Length) != 0)
            {
                throw new IOException(ObsidianText.NoteChangedUnderMove);
            }

            int at = starts[edit.Line - 1] + edit.Column;
            sb.Remove(at, edit.Length).Insert(at, edit.Text);
        }

        return sb.ToString();
    }
}
