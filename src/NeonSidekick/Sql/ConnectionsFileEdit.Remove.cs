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
    /// <summary>
    /// One entry of a section as the walk found it: its trimmed name, its name token's range, its value's range (from the reader's own token
    /// start, 2026-11-28, the a9235f1e review's #11: a colon inside a comment between the name and the value fooled a search for the first
    /// <c>:</c>) and its credentials.
    /// </summary>
    private readonly record struct SectionEntry(string Name, int NameStart, int NameEnd, int ValueStart, int ValueEnd, IReadOnlyList<string> Credentials, IReadOnlyList<string> Stores);

    /// <summary>A section's entries in file order, or why the file can't be walked (the root or the section not an object).</summary>
    private readonly record struct SectionWalk(List<SectionEntry> Entries, string? Error);

    /// <summary>
    /// What a failed read or splice says (2026-11-28, the a9235f1e review's #92/#130): <see cref="SqlText.NotUtf8"/> when the file's bytes
    /// aren't UTF-8 (a <see cref="DecoderFallbackException"/> anywhere in the chain: the reader wraps it in an
    /// <see cref="InvalidOperationException"/>, the deserializer may wrap that in a <see cref="JsonException"/>), else the message, cut short.
    /// </summary>
    public static string ReadProblem(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        for (var at = ex; at is not null; at = at.InnerException)
        {
            if (at is DecoderFallbackException)
            {
                return SqlText.NotUtf8;
            }
        }

        return LogText.Excerpt(ex.Message);
    }

    /// <summary>
    /// Walks <paramref name="section"/> of <paramref name="json"/> (2026-11-27): every entry in file order with each <c>credential</c> string
    /// it holds (the key matched in any case, as the loaders read it; a key given twice counts twice). No section, or a <c>null</c> root or
    /// section (2026-11-28, the a9235f1e review's #71: the loaders read both as no entries): none. Throws <see cref="JsonException"/> on JSON
    /// it can't read, and <see cref="InvalidOperationException"/> on a name or a string value that isn't UTF-8.
    /// </summary>
    private static SectionWalk WalkSection(ReadOnlySpan<byte> json, string section)
    {
        var entries = new List<SectionEntry>();
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return new SectionWalk(entries, reader.TokenType == JsonTokenType.Null ? null : SqlText.FileNotAnObject);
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

            if (reader.TokenType == JsonTokenType.Null)
            {
                return new SectionWalk(entries, null);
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
                int valueStart = (int)reader.TokenStartIndex;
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
                        if (into is not null && reader.TokenType is JsonTokenType.String or JsonTokenType.Null)
                        {
                            into.Add(reader.GetString() ?? "");   // a null reads as none, as a blank does (#62)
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

                entries.Add(new SectionEntry(name, nameStart, nameEnd, valueStart, (int)reader.BytesConsumed, credentials, stores));
            }

            return new SectionWalk(entries, null);
        }

        return new SectionWalk(entries, null);
    }

    /// <summary>
    /// Removes entry <paramref name="name"/> from <paramref name="path"/> (2026-11-27, the connection managers' Delete): its bytes from its name
    /// to its value's end with its own comma, or, for the last entry, the comma before it; a line it had alone goes whole. Every comment outside
    /// the entry stays, except a comment on the entry's own line after it (2026-11-28, the a9235f1e review's #88: it is the entry's note, and
    /// was left on a line of its own). Refused when the file or the entry is missing, the section is given twice, or two entries share the
    /// name; given <paramref name="expectedValue"/> (a move's copy, #65), also when the entry's value no longer reads as that text
    /// (<see cref="EntryValueText"/>'s). Null on success, else why not.
    /// </summary>
    public static string? RemoveConnection(string path, string name, string section = DefaultSection, string noun = DefaultNoun, string? expectedValue = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (LockFor(path))
        {
            try
            {
                using var _ = CrossProcess(path);
                return RemoveConnectionLocked(path, name.Trim(), section, noun, expectedValue);
            }
            catch (IOException ex)
            {
                return ReadProblem(ex);
            }
            finally
            {
                Computers.ConfigCache.Invalidate(path);
            }
        }
    }

    private static string? RemoveConnectionLocked(string path, string name, string section, string noun, string? expectedValue)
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
            if (expectedValue is not null && !string.Equals(ValueTextOf(json, entry).Text, expectedValue, StringComparison.Ordinal))
            {
                return SqlText.ConnectionChangedMeanwhile(name, noun);
            }

            var splices = new List<(int Start, int End, string Insert)>();
            int start = entry.NameStart;
            int end = entry.ValueEnd;
            int own = CommaAfter(json, entry.ValueEnd);
            var note = StartsItsLine(json, entry.NameStart) ? TrailingComment(json, entry.ValueEnd) : null;
            bool ownTaken = false;
            if (note is { } trailing)
            {
                // The entry's own note goes with it (#88): its comma, if any, sits before the comment, and the line is the entry's.
                end = trailing.End;
                ownTaken = trailing.AfterComma;
                if (!trailing.AfterComma && own >= 0)
                {
                    splices.Add((bom + own, bom + own + 1, ""));   // a comma on a later line, past the note
                }
            }
            else if (own >= 0)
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

            if (!ownTaken && own < 0 && index > 0 && CommaAfter(json, entries[index - 1].ValueEnd) is >= 0 and var before)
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return ReadProblem(ex);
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
                return ReadProblem(ex);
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return ReadProblem(ex);
        }
    }

    /// <summary>What <see cref="EntryValueText"/> read: the value's text, the comment after it on its line (null for none), or why not.</summary>
    public readonly record struct EntryValue(string? Text, string? Trailing, string? Error);

    /// <summary>
    /// Entry <paramref name="name"/>'s value as the file holds it (2026-11-27, the managers' Duplicate and Move): its bytes from the brace to the
    /// end, its comments, unknown keys and sealed password with them, the entry's own indent taken off each later line so
    /// <see cref="AddConnection"/> indents it afresh, and the comment after it on the line it ends (#88, <see cref="EntryValue.Trailing"/>).
    /// Read under both of the edits' locks (#65), bytes that aren't UTF-8 refused rather than read as U+FFFD (#130). A UTF-16 file read as
    /// text. The text, or why not (as <see cref="RemoveConnection"/> refuses).
    /// </summary>
    public static EntryValue EntryValueText(string path, string name, string section = DefaultSection, string noun = DefaultNoun)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (LockFor(path))
        {
            try
            {
                if (!File.Exists(path))
                {
                    return new EntryValue(null, null, SqlText.ConnectionNotInFile(name, noun));
                }

                using var held = CrossProcess(path);
                byte[] bytes = ForEdit(File.ReadAllBytes(path), out _);
                var json = bytes.AsSpan(Bom(bytes));
                if (RepeatedSection(json, section) is { } twice)
                {
                    return new EntryValue(null, null, SqlText.SectionTwice(twice));
                }

                var walk = WalkSection(json, section);
                if (walk.Error is { } refused)
                {
                    return new EntryValue(null, null, refused);
                }

                var named = walk.Entries.Where(e => string.Equals(e.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                if (named.Count != 1)
                {
                    return new EntryValue(null, null, named.Count == 0 ? SqlText.ConnectionNotInFile(name, noun) : SqlText.ConnectionNamedTwice(name, noun));
                }

                var (text, trailing) = ValueTextOf(json, named[0]);
                return new EntryValue(text, trailing, null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or DecoderFallbackException)
            {
                return new EntryValue(null, null, ReadProblem(ex));
            }
        }
    }

    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// An entry's value text, its own indent off each later line (the leading blanks of its closing line, #103, so an inline entry copies at
    /// the right indent and a one-line value needs none), and its trailing comment's text.
    /// </summary>
    private static (string Text, string? Trailing) ValueTextOf(ReadOnlySpan<byte> json, SectionEntry entry)
    {
        var lines = s_strictUtf8.GetString(json[entry.ValueStart..entry.ValueEnd]).ReplaceLineEndings("\n").Split('\n');
        string last = lines[^1];
        string pad = lines.Length > 1 && last.TrimStart(' ', '\t') is { Length: > 0 } closing && closing[0] is '}' or ']'
            ? last[..(last.Length - last.TrimStart(' ', '\t').Length)]
            : "";
        for (int i = 1; i < lines.Length; i++)
        {
            if (pad.Length > 0 && lines[i].StartsWith(pad, StringComparison.Ordinal))
            {
                lines[i] = lines[i][pad.Length..];
            }
        }

        string? trailing = TrailingComment(json, entry.ValueEnd) is { } note ? s_strictUtf8.GetString(json[note.Start..note.End]) : null;
        return (string.Join('\n', lines), trailing);
    }

    /// <summary>
    /// What <see cref="CredentialTargets"/> read: every entry's name with each target it may sign in with (null for an entry that reads none)
    /// and whether the file named it (<c>Explicit</c>: a <c>credential</c> key, 2026-11-28, the a9235f1e review's #12/#25), or the file that
    /// can't be read (then none are known) and why (<see cref="Reason"/>, #113).
    /// </summary>
    public readonly record struct CredentialScan(IReadOnlyList<(string Name, string? Target, bool Explicit)> Entries, string? Unreadable, string? Reason = null);

    /// <summary>
    /// Every entry of <paramref name="section"/> in <paramref name="path"/> with the credential targets it may sign in with (2026-11-27, the
    /// managers' in-use check): each <c>credential</c> that isn't blank (each one, for a key given twice, whatever its store says), and
    /// <paramref name="prefix"/> + its name when its <c>passwordStore</c> is <c>credman</c> and it has no <c>credential</c> or a blank copy of
    /// one (2026-11-28, #62: the loader may keep the blank one); an entry with neither is listed with no target. Usable or refused, each copy
    /// of a name given twice; nothing written. A missing file holds none; one that can't be read or parsed, or that gives the section twice
    /// (#4: the loader reads the last, the walk the first), is <see cref="CredentialScan.Unreadable"/>, so the caller keeps the password.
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

            if (RepeatedSection(json, section) is { } twice)
            {
                return new CredentialScan([], path, SqlText.SectionTwice(twice));
            }

            var walk = WalkSection(json, section);
            if (walk.Error is { } refused)
            {
                return new CredentialScan([], path, refused);
            }

            var found = new List<(string, string?, bool)>();
            foreach (var entry in walk.Entries)
            {
                var named = entry.Credentials.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToList();
                if (named.Count < entry.Credentials.Count || entry.Credentials.Count == 0)
                {
                    bool credman = entry.Stores.Any(s => string.Equals(s.Trim(), SqlConnectionConfig.CredmanStore, StringComparison.OrdinalIgnoreCase));
                    found.Add((entry.Name, credman ? prefix + entry.Name : null, false));
                }

                found.AddRange(named.Select(c => (entry.Name, (string?)c, true)));
            }

            return new CredentialScan(found, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or DecoderFallbackException)
        {
            return new CredentialScan([], path, ReadProblem(ex));
        }
    }

    /// <summary>
    /// Every entry name of <paramref name="section"/> in <paramref name="path"/>, one per entry in file order, usable or refused (2026-11-28,
    /// the a9235f1e review's #45/#101: a name given twice is listed twice); null when the file can't be read or walked. A missing file holds
    /// none.
    /// </summary>
    public static IReadOnlyList<string>? EntryNames(string path, string section)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            if (!File.Exists(path))
            {
                return [];
            }

            byte[] bytes = ForEdit(File.ReadAllBytes(path), out _);
            var json = bytes.AsSpan(Bom(bytes));
            if (json.Trim(" \t\r\n"u8).IsEmpty)
            {
                return [];
            }

            var walk = WalkSection(json, section);
            return walk.Error is null && RepeatedSection(json, section) is null ? walk.Entries.Select(e => e.Name).ToList() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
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

    /// <summary>
    /// The comment an entry's line ends with (2026-11-28, the a9235f1e review's #88/#118/#119: the entry's own note): past spaces and tabs
    /// after <paramref name="from"/> (its value's end), its comma if one comes first (<c>AfterComma</c>), then a <c>//</c> comment to the
    /// line's end (the break left out) or a <c>/* … */</c> that closes on the same line; null when anything else, or a line break, comes first.
    /// </summary>
    private static (int Start, int End, bool AfterComma)? TrailingComment(ReadOnlySpan<byte> json, int from)
    {
        int i = SkipSpaces(json, from);
        bool comma = i < json.Length && json[i] == (byte)',';
        if (comma)
        {
            i = SkipSpaces(json, i + 1);
        }

        if (i + 1 >= json.Length || json[i] != (byte)'/')
        {
            return null;
        }

        int lineEnd = json[i..].IndexOfAny((byte)'\r', (byte)'\n') is var cut and >= 0 ? i + cut : json.Length;
        if (json[i + 1] == (byte)'/')
        {
            return (i, lineEnd, comma);
        }

        if (json[i + 1] == (byte)'*' && json[(i + 2)..lineEnd].IndexOf("*/"u8) is var close and >= 0)
        {
            return (i, i + 2 + close + 2, comma);
        }

        return null;

        static int SkipSpaces(ReadOnlySpan<byte> json, int at)
        {
            while (at < json.Length && json[at] is (byte)' ' or (byte)'\t')
            {
                at++;
            }

            return at;
        }
    }

    /// <summary>Whether only spaces and tabs stand before <paramref name="at"/> on its line.</summary>
    private static bool StartsItsLine(ReadOnlySpan<byte> json, int at)
    {
        int lineStart = json[..at].LastIndexOfAny((byte)'\n', (byte)'\r') + 1;
        return json[lineStart..at].Trim(" \t"u8).IsEmpty;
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
