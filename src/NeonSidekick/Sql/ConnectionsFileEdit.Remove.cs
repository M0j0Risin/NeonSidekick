using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Sql;

/// <summary>
/// The connection managers' splices (2026-11-27, the user's ask: no entry of the database, UNC and admin families could be deleted): an entry
/// removed with its comma, an entry renamed in its name token alone, and a read-only walk of every entry's sign-in target for the managers'
/// "is this password still used" check. Each walks the section with the same comment-tolerant reader as the other splices.
/// </summary>
public static partial class ConnectionsFileEdit
{
    /// <summary>One entry of a section as the walk found it: its trimmed name, its name token's range, its value's end and its credentials.</summary>
    private readonly record struct SectionEntry(string Name, int NameStart, int NameEnd, int ValueEnd, IReadOnlyList<string> Credentials, IReadOnlyList<string> Stores);

    /// <summary>A section's entries in file order, or why the file can't be walked (the root or the section not an object).</summary>
    private readonly record struct SectionWalk(List<SectionEntry> Entries, string? Error);

    /// <summary>
    /// Walks <paramref name="section"/> of <paramref name="json"/> (2026-11-27): every entry in file order with each <c>credential</c> string
    /// it holds (the key matched in any case, as the loaders read it; a key given twice counts twice). No section: none. Throws
    /// <see cref="JsonException"/> on JSON it can't read.
    /// </summary>
    private static SectionWalk WalkSection(ReadOnlySpan<byte> json, string section)
    {
        var entries = new List<SectionEntry>();
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return new SectionWalk(entries, SqlText.FileNotAnObject);
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            bool isSection = reader.GetString()!.Equals(section, StringComparison.OrdinalIgnoreCase);
            reader.Read();
            if (!isSection)
            {
                reader.Skip();
                continue;
            }

            if (reader.TokenType != JsonTokenType.StartObject)
            {
                return new SectionWalk(entries, section == DefaultSection ? SqlText.ConnectionsNotAnObject : SqlText.SectionNotAnObject(section));
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                string name = reader.GetString()!.Trim();
                int nameStart = (int)reader.TokenStartIndex;
                int nameEnd = nameStart + reader.ValueSpan.Length + 2;   // the raw token between its quotes, escapes as written
                reader.Read();
                var credentials = new List<string>();
                var stores = new List<string>();
                if (reader.TokenType == JsonTokenType.StartObject)
                {
                    while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                    {
                        string key = reader.GetString()!;
                        var into = key.Equals("credential", StringComparison.OrdinalIgnoreCase) ? credentials
                            : key.Equals("passwordStore", StringComparison.OrdinalIgnoreCase) ? stores
                            : null;
                        reader.Read();
                        if (into is not null && reader.TokenType == JsonTokenType.String)
                        {
                            into.Add(reader.GetString()!);
                        }
                        else
                        {
                            reader.Skip();
                        }
                    }
                }
                else
                {
                    reader.Skip();
                }

                entries.Add(new SectionEntry(name, nameStart, nameEnd, (int)reader.BytesConsumed, credentials, stores));
            }

            return new SectionWalk(entries, null);
        }

        return new SectionWalk(entries, null);
    }

    /// <summary>
    /// Removes entry <paramref name="name"/> from <paramref name="path"/> (2026-11-27, the connection managers' Delete): its bytes from its name
    /// to its value's end with its own comma, or, for the last entry, the comma before it; a line it had alone goes whole. Every comment outside
    /// the entry stays. Refused when the file or the entry is missing, the section is given twice, or two entries share the name. Null on
    /// success, else why not.
    /// </summary>
    public static string? RemoveConnection(string path, string name, string section = DefaultSection, string noun = DefaultNoun)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (LockFor(path))
        {
            try
            {
                using var _ = CrossProcess(path);
                return RemoveConnectionLocked(path, name.Trim(), section, noun);
            }
            catch (IOException ex)
            {
                return LogText.Excerpt(ex.Message);
            }
            finally
            {
                Computers.ConfigCache.Invalidate(path);
            }
        }
    }

    private static string? RemoveConnectionLocked(string path, string name, string section, string noun)
    {
        try
        {
            if (!File.Exists(path))
            {
                return SqlText.ConnectionNotInFile(name, noun);
            }

            byte[] bytes = ForEdit(File.ReadAllBytes(path), out var wide);
            int bom = Bom(bytes);
            var json = bytes.AsSpan(bom);
            if (RepeatedSection(json, section) is { } twice)
            {
                return SqlText.SectionTwice(twice);
            }

            var walk = WalkSection(json, section);
            if (walk.Error is { } refused)
            {
                return refused;
            }

            var entries = walk.Entries;
            var at = entries.Select((e, i) => (e, i)).Where(p => string.Equals(p.e.Name, name, StringComparison.OrdinalIgnoreCase)).Select(p => p.i).ToList();
            if (at.Count == 0)
            {
                return SqlText.ConnectionNotInFile(name, noun);
            }

            if (at.Count > 1)
            {
                return SqlText.ConnectionNamedTwice(name, noun);
            }

            int index = at[0];
            var entry = entries[index];
            var splices = new List<(int Start, int End, string Insert)>();
            int start = entry.NameStart;
            int end = entry.ValueEnd;
            int own = CommaAfter(json, entry.ValueEnd);
            bool ownTaken = false;
            if (own >= 0)
            {
                if (OnlyBlanks(json, entry.ValueEnd, own))
                {
                    end = own + 1;   // "a": { … },
                    ownTaken = true;
                }
                else
                {
                    splices.Add((bom + own, bom + own + 1, ""));   // the comma past a comment: the comment stays
                }
            }
            else if (index > 0 && CommaAfter(json, entries[index - 1].ValueEnd) is >= 0 and var before)
            {
                splices.Add((bom + before, bom + before + 1, ""));   // the last entry: the one before it loses its comma
            }

            var (lineStart, lineEnd) = WholeLines(json, start, end);
            if (lineStart == start && lineEnd == end)
            {
                // Not a line of its own: the blanks after its comma go with it ({ "a": 1, "b": 2 } → { "b": 2 }), or, for the last, those
                // before it ({ "a": 1, "b": 2 } → { "a": 1 }).
                if (ownTaken)
                {
                    while (lineEnd < json.Length && json[lineEnd] is (byte)' ' or (byte)'\t')
                    {
                        lineEnd++;
                    }
                }
                else
                {
                    while (lineStart > 0 && json[lineStart - 1] is (byte)' ' or (byte)'\t')
                    {
                        lineStart--;
                    }
                }
            }

            splices.Add((bom + lineStart, bom + lineEnd, ""));
            SpliceAll(path, bytes, splices, wide);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return LogText.Excerpt(ex.Message);
        }
    }

    /// <summary>
    /// Renames entry <paramref name="oldName"/> of <paramref name="path"/> to <paramref name="newName"/> (2026-11-27, the managers' Rename):
    /// only its name token is spliced, so its comments, keys and sealed password stay as they are. A rename to the same name in another case
    /// goes through; one onto another entry's name is refused, as are a missing entry, a name given twice and a section given twice.
    /// </summary>
    public static string? RenameConnection(string path, string oldName, string newName, string section = DefaultSection, string noun = DefaultNoun)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(oldName);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);
        lock (LockFor(path))
        {
            try
            {
                using var _ = CrossProcess(path);
                return RenameConnectionLocked(path, oldName.Trim(), newName.Trim(), section, noun);
            }
            catch (IOException ex)
            {
                return LogText.Excerpt(ex.Message);
            }
            finally
            {
                Computers.ConfigCache.Invalidate(path);
            }
        }
    }

    private static string? RenameConnectionLocked(string path, string oldName, string newName, string section, string noun)
    {
        try
        {
            if (!File.Exists(path))
            {
                return SqlText.ConnectionNotInFile(oldName, noun);
            }

            byte[] bytes = ForEdit(File.ReadAllBytes(path), out var wide);
            int bom = Bom(bytes);
            var json = bytes.AsSpan(bom);
            if (RepeatedSection(json, section) is { } twice)
            {
                return SqlText.SectionTwice(twice);
            }

            var walk = WalkSection(json, section);
            if (walk.Error is { } refused)
            {
                return refused;
            }

            var named = walk.Entries.Where(e => string.Equals(e.Name, oldName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (named.Count == 0)
            {
                return SqlText.ConnectionNotInFile(oldName, noun);
            }

            if (named.Count > 1)
            {
                return SqlText.ConnectionNamedTwice(oldName, noun);
            }

            if (!string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase)
                && walk.Entries.Any(e => string.Equals(e.Name, newName, StringComparison.OrdinalIgnoreCase)))
            {
                return SqlText.ConnectionAlreadyInFile(newName, noun);
            }

            var entry = named[0];
            string token = "\"" + JsonEncodedText.Encode(newName, JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\"";
            Splice(path, bytes, bom + entry.NameStart, bom + entry.NameEnd, token, wide);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return LogText.Excerpt(ex.Message);
        }
    }

    /// <summary>
    /// Entry <paramref name="name"/>'s value as the file holds it (2026-11-27, the managers' Duplicate and Move): its bytes from the brace to the
    /// end, its comments, unknown keys and sealed password with them, the entry's own indent taken off each later line so
    /// <see cref="AddConnection"/> indents it afresh. A UTF-16 file read as text. The text, or why not (as <see cref="RemoveConnection"/> refuses).
    /// </summary>
    public static (string? Text, string? Error) EntryValueText(string path, string name, string section = DefaultSection, string noun = DefaultNoun)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        try
        {
            if (!File.Exists(path))
            {
                return (null, SqlText.ConnectionNotInFile(name, noun));
            }

            byte[] bytes = ForEdit(File.ReadAllBytes(path), out _);
            var json = bytes.AsSpan(Bom(bytes));
            if (RepeatedSection(json, section) is { } twice)
            {
                return (null, SqlText.SectionTwice(twice));
            }

            var walk = WalkSection(json, section);
            if (walk.Error is { } refused)
            {
                return (null, refused);
            }

            var named = walk.Entries.Where(e => string.Equals(e.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (named.Count != 1)
            {
                return (null, named.Count == 0 ? SqlText.ConnectionNotInFile(name, noun) : SqlText.ConnectionNamedTwice(name, noun));
            }

            var entry = named[0];
            int colon = json[entry.NameEnd..].IndexOf((byte)':') + entry.NameEnd;
            int valueStart = colon + 1;
            while (valueStart < entry.ValueEnd && json[valueStart] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            {
                valueStart++;
            }

            int lineStart = json[..entry.NameStart].LastIndexOfAny((byte)'\n', (byte)'\r') + 1;
            string pad = Encoding.UTF8.GetString(json[lineStart..entry.NameStart]);
            pad = pad.Trim().Length == 0 ? pad : "";
            var lines = Encoding.UTF8.GetString(json[valueStart..entry.ValueEnd]).ReplaceLineEndings("\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                if (pad.Length > 0 && lines[i].StartsWith(pad, StringComparison.Ordinal))
                {
                    lines[i] = lines[i][pad.Length..];
                }
            }

            return (string.Join('\n', lines), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or DecoderFallbackException)
        {
            return (null, LogText.Excerpt(ex.Message));
        }
    }

    /// <summary>
    /// What <see cref="CredentialTargets"/> read: every entry's name with each target it may sign in with (null for an entry that reads none),
    /// or the file that can't be read (then none are known).
    /// </summary>
    public readonly record struct CredentialScan(IReadOnlyList<(string Name, string? Target)> Entries, string? Unreadable);

    /// <summary>
    /// Every entry of <paramref name="section"/> in <paramref name="path"/> with the credential targets it may sign in with (2026-11-27, the
    /// managers' in-use check): its <c>credential</c> when that isn't blank (each one, for a key given twice, whatever its store says), else
    /// <paramref name="prefix"/> + its name when its <c>passwordStore</c> is <c>credman</c>; an entry with neither is listed with no target.
    /// Usable or refused, each copy of a name given twice; nothing written. A missing file holds none; one that can't be read or parsed is
    /// <see cref="CredentialScan.Unreadable"/>, so the caller keeps the password.
    /// </summary>
    public static CredentialScan CredentialTargets(string path, string section, string prefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(prefix);
        try
        {
            if (!File.Exists(path))
            {
                return new CredentialScan([], null);
            }

            byte[] bytes = ForEdit(File.ReadAllBytes(path), out _);
            var json = bytes.AsSpan(Bom(bytes));
            if (json.Trim(" \t\r\n"u8).IsEmpty)
            {
                return new CredentialScan([], null);
            }

            var walk = WalkSection(json, section);
            if (walk.Error is not null)
            {
                return new CredentialScan([], path);
            }

            var found = new List<(string, string?)>();
            foreach (var entry in walk.Entries)
            {
                var named = entry.Credentials.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToList();
                if (named.Count == 0)
                {
                    bool credman = entry.Stores.Any(s => string.Equals(s.Trim(), SqlConnectionConfig.CredmanStore, StringComparison.OrdinalIgnoreCase));
                    found.Add((entry.Name, credman ? prefix + entry.Name : null));
                }

                found.AddRange(named.Select(c => (entry.Name, (string?)c)));
            }

            return new CredentialScan(found, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or DecoderFallbackException)
        {
            return new CredentialScan([], path);
        }
    }

    /// <summary>The comma after <paramref name="from"/> past blanks and comments, or -1 when something else comes first (the section's brace).</summary>
    private static int CommaAfter(ReadOnlySpan<byte> json, int from)
    {
        int i = from;
        while (i < json.Length)
        {
            byte b = json[i];
            if (b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            {
                i++;
            }
            else if (b == (byte)'/' && i + 1 < json.Length && json[i + 1] == (byte)'/')
            {
                int newline = json[i..].IndexOf((byte)'\n');
                i = newline < 0 ? json.Length : i + newline + 1;
            }
            else if (b == (byte)'/' && i + 1 < json.Length && json[i + 1] == (byte)'*')
            {
                int close = json[(i + 2)..].IndexOf("*/"u8);
                i = close < 0 ? json.Length : i + 2 + close + 2;
            }
            else
            {
                return b == (byte)',' ? i : -1;
            }
        }

        return -1;
    }

    /// <summary>Whether <c>[from, to)</c> holds only spaces, tabs and line breaks.</summary>
    private static bool OnlyBlanks(ReadOnlySpan<byte> json, int from, int to) => json[from..to].Trim(" \t\r\n"u8).IsEmpty;

    /// <summary>
    /// <c>[start, end)</c> widened to its whole lines, the line break after included, when only blanks stand before it on its first line and
    /// after it on its last; else as it is.
    /// </summary>
    private static (int Start, int End) WholeLines(ReadOnlySpan<byte> json, int start, int end)
    {
        int lineStart = json[..start].LastIndexOfAny((byte)'\n', (byte)'\r') + 1;
        int after = end;
        while (after < json.Length && json[after] is (byte)' ' or (byte)'\t')
        {
            after++;
        }

        bool blankBefore = json[lineStart..start].Trim(" \t"u8).IsEmpty;
        bool blankAfter = after == json.Length || json[after] is (byte)'\r' or (byte)'\n';
        if (!blankBefore || !blankAfter)
        {
            return (start, end);
        }

        if (after < json.Length && json[after] == (byte)'\r')
        {
            after++;
        }

        if (after < json.Length && json[after] == (byte)'\n')
        {
            after++;
        }

        return (lineStart, after);
    }
}
