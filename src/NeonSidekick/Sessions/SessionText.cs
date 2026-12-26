using System.Globalization;
using System.Text;

namespace NeonSidekick.Sessions;

/// <summary>
/// Every sentence the session store shows the model or the user, pinned: <c>session_manager</c>'s
/// results and errors (the <see cref="Files.FileText"/> shape — a mistake is an <c>Error:</c>
/// sentence, never a Warning), the title helpers, the row labels the pane and the tool share.
/// Times are shown in the local zone the caller passes (<see cref="Moment"/>); the store keeps UTC.
/// </summary>
public static class SessionText
{
    /// <summary>The label over the command that carries a saved conversation on, printed after the app closes (2026-11-30, the user's pick). Pinned.</summary>
    public const string CarryOnLabel = "To carry on:";

    /// <summary>
    /// The command that carries session <paramref name="id"/> on (2026-11-30): <c>NeonSidekick.exe --profile architect --session 233</c>,
    /// <c>--profile</c> only with a <paramref name="profile"/> (a profile name needs no quoting: letters, digits, <c>-</c> and <c>_</c>). Pinned.
    /// </summary>
    public static string CarryOnCommand(string exe, string? profile, long id) =>
        exe + (profile is null ? "" : " --profile " + profile) + " --session " + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The app for <see cref="CarryOnCommand"/> (2026-11-30): <paramref name="processPath"/>'s file name led by <c>.\</c> (<c>./</c> on a Mac; the
    /// user's ask after the hand check: PowerShell runs nothing from the current folder without it) when the app's folder is
    /// <paramref name="currentFolder"/>; else (2026-12-03, the review's #44/#107: started from another folder, <c>.\</c> named nothing) its
    /// full path, with spaces quoted (<c>&amp; '…'</c> on Windows, for PowerShell). The app's name, led by <c>.\</c>, when the process is a .NET host
    /// (<c>dotnet</c>, <c>testhost</c>) or the path is unknown. No PATH lookup: only <c>EnvironmentOverrides</c> reads variables.
    /// </summary>
    public static string CarryOnExe(string? processPath, string? currentFolder)
    {
        string app = OperatingSystem.IsWindows() ? "NeonSidekick.exe" : "NeonSidekick";
        string name = string.IsNullOrEmpty(processPath) ? "" : Path.GetFileName(processPath);
        string stem = Path.GetFileNameWithoutExtension(name);
        bool host = name.Length == 0 || stem.Equals("dotnet", StringComparison.OrdinalIgnoreCase) || stem.Equals("testhost", StringComparison.OrdinalIgnoreCase);
        if (host)
        {
            return Path.Combine(".", app);
        }

        string full = Path.GetFullPath(processPath!);
        string? folder = Path.GetDirectoryName(full);
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (folder is not null && !string.IsNullOrEmpty(currentFolder)
            && string.Equals(Path.TrimEndingDirectorySeparator(folder), Path.TrimEndingDirectorySeparator(Path.GetFullPath(currentFolder)), comparison))
        {
            return Path.Combine(".", name);
        }

        if (!full.Contains(' ', StringComparison.Ordinal))
        {
            return full;
        }

        return OperatingSystem.IsWindows() ? "& '" + full.Replace("'", "''", StringComparison.Ordinal) + "'" : "'" + full.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }

    /// <summary><c>--session</c> at the screen when the profile changed at the start before the restore was due (2026-11-30). Pinned.</summary>
    public const string StartSessionProfileChanged = "--session: the profile changed before the session was restored";

    /// <summary>The most characters a title keeps, from either source.</summary>
    public const int MaxTitleChars = 60;

    /// <summary>The most characters of the first user line and the first reply the title request shows the model.</summary>
    public const int TitleSampleChars = 600;

    /// <summary>The most characters a <c>read</c> answers with; older turns past it are cut with <see cref="ReadCut"/>.</summary>
    public const int MaxReadChars = 12_000;

    /// <summary>The most words <see cref="SearchWords"/> keeps of a user line for the reflection's evidence search (2026-09-19).</summary>
    public const int MaxSearchWords = 12;

    /// <summary>A word shorter than this is left out of <see cref="SearchWords"/> — the articles, the pronouns, the prepositions carry no topic.</summary>
    public const int MinSearchWordLength = 4;

    /// <summary>The system line of the model-written title request. Pinned.</summary>
    public const string TitleInstruction =
        "Write a title of at most six words for the conversation below, in the language it is in. Answer with the title alone: no quotes, no full stop, no explanation.";

    /// <summary>The title of a session whose first line was blank.</summary>
    public const string Untitled = "(untitled)";

    public const string NoSessions = "No earlier sessions are stored.";
    public const string NoQuery = "Error: give the text to search for";
    public const string NoId = "Error: give the session id to read";

    // ---- the session's folder (2026-11-21, feature idea #4) ----

    /// <summary>The resume's question when the session's folder is another one that still exists.</summary>
    public static string SwitchFolderQuestion(string folder) => $"This session worked in {folder}. Switch to it? It becomes this profile's working folder.";

    /// <summary>The resume's notice when the folder's check didn't answer in time (a share that's gone quiet, 2026-11-22, the review's #142).</summary>
    public static string FolderUnreachable(string folder) => $"This session worked in {folder}, which can't be reached right now; staying in this folder.";

    /// <summary>The resume's notice when the session's folder is gone, or is written for the other system (the review's #78, #82).</summary>
    public static string FolderGone(string folder) => $"This session worked in {folder}, which is gone; staying in this folder.";

    /// <summary>The resume's notice under <c>--cwd</c> or its variable: the flag holds the folder for this launch.</summary>
    public static string FolderHeld(string folder, string overriddenBy) => $"This session worked in {folder}; {overriddenBy} holds the folder for this launch.";

    /// <summary>The PC's notice when the page resumed a session from another folder: the page is sent the folder in force alone, and a move is asked at the PC.</summary>
    public static string FolderDiffers(string folder) => $"This session worked in {folder}; /cwd switches to it.";

    /// <summary><c>/sessions here</c>'s word and its completion note.</summary>
    public const string HereWord = "here";

    public const string HereNote = "this folder's sessions";

    /// <summary>The dim mark on a row of this folder's session.</summary>
    public const string HereMark = "this folder";

    /// <summary>An empty <c>/sessions here</c>.</summary>
    public const string NoneHere = "No sessions in this folder yet. A session saved without a folder isn't listed here.";

    /// <summary>The pane's footer line naming the session's folder.</summary>
    public static string FolderFooter(string folder) => "folder: " + folder;

    /// <summary>The command words a side turn's model starts with (2026-11-23), shared by the callers and <see cref="IsSideTurnModel"/>.</summary>
    public const string CmdSideTurn = "/cmd";

    public const string ClaudeSideTurn = "/claude";

    public const string AdvisorSideTurn = "/advisor";

    /// <summary>
    /// The model a side turn records (2026-11-21, feature idea #7): the command that answered it (<c>/claude</c>, <c>/cmd</c>), and for
    /// <c>/advisor</c> the advisor's profile too (<c>/advisor neo</c>); never blank, so the chat's model, which never answered it, gets no credit.
    /// Since 2026-11-23 (the user's ask) <c>/usage</c> › Models leaves these out of its table and counts them in one note (<see cref="IsSideTurnModel"/>).
    /// </summary>
    public static string SideTurnModel(string command, string? who = null) => string.IsNullOrWhiteSpace(who) ? command : command + " " + who.Trim();

    /// <summary>
    /// Whether <paramref name="model"/> is what <see cref="SideTurnModel"/> writes (2026-11-23): <c>/cmd</c>, <c>/claude</c>, or <c>/advisor</c> alone
    /// or with a space and a profile. Never "any model starting with /": vLLM and SGLang serve a model under its path (<c>/models/Qwen3-27B</c>). Pure.
    /// </summary>
    public static bool IsSideTurnModel(string? model) =>
        model is CmdSideTurn or ClaudeSideTurn or AdvisorSideTurn
        || (model is not null && model.StartsWith(AdvisorSideTurn + " ", StringComparison.Ordinal) && model.Length > AdvisorSideTurn.Length + 1
            && !model[(AdvisorSideTurn.Length + 1)..].Contains(' ', StringComparison.Ordinal));

    // ---- titles ----

    /// <summary>The first non-blank line of <paramref name="text"/>, its spaces collapsed, cut to <see cref="MaxTitleChars"/> with an ellipsis; <see cref="Untitled"/> for none.</summary>
    public static string FirstLineTitle(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (string line in text.Split('\n'))
        {
            string collapsed = string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (collapsed.Length > 0)
            {
                return Cut(collapsed, MaxTitleChars);
            }
        }

        return Untitled;
    }

    /// <summary>
    /// The model's title answer as a slug (the user's call, 2026-09-18): the first non-blank line,
    /// a leading <c>Title:</c> dropped, then <see cref="Slug"/> — always lower-case, letters and
    /// digits alone with one hyphen between the words (<c>Pip the Frog's Secret Rhythm</c> →
    /// <c>pip-the-frogs-secret-rhythm</c>), cut to <see cref="MaxTitleChars"/>; null when nothing
    /// usable is left (the first line stays). The first-line and typed titles are never slugged.
    /// </summary>
    public static string? CleanTitle(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("Title:", StringComparison.OrdinalIgnoreCase))
            {
                line = line["Title:".Length..];
            }

            if (Slug(line) is { } slug)
            {
                return slug;
            }
        }

        return null;
    }

    /// <summary>
    /// <paramref name="text"/> as a lower-case kebab-case slug: apostrophes vanish (<c>Frog's</c> →
    /// <c>frogs</c>), every other run of characters that are not letters or digits (accented
    /// letters survive) becomes one hyphen, none at either end, cut to <see cref="MaxTitleChars"/>
    /// with no hyphen left at the cut; null when nothing is left. Pinned.
    /// </summary>
    public static string? Slug(string text) => SlugOf(text);

    /// <summary>
    /// A title as the screen shows it (2026-10-04, the UI review: the rule read <c>summary-of-notes-file</c>): a model-written slug as
    /// words, its first letter raised (<c>Summary of notes file</c>); a first-line or typed title as it is. The store keeps the slug. Pure.
    /// </summary>
    public static string DisplayTitle(SessionSummary session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.TitleSource == TitleSource.Model ? Words(session.Title) : session.Title;
    }

    /// <summary>A slug's words: hyphens as spaces, the first letter raised. Pure.</summary>
    public static string Words(string slug)
    {
        ArgumentNullException.ThrowIfNull(slug);
        string words = slug.Replace('-', ' ').Trim();
        return words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
    }

    private static string? SlugOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var sb = new StringBuilder(text.Length);
        bool pendingHyphen = false;
        foreach (char c in text.ToLowerInvariant())
        {
            if (c is '\'' or '’')
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                if (pendingHyphen && sb.Length > 0)
                {
                    sb.Append('-');
                }

                pendingHyphen = false;
                sb.Append(c);
            }
            else
            {
                pendingHyphen = true;
            }
        }

        if (sb.Length > MaxTitleChars)
        {
            sb.Length = MaxTitleChars;
        }

        string slug = sb.ToString().TrimEnd('-');
        return slug.Length > 0 ? slug : null;
    }

    /// <summary>The user message of the title request: the first line and the first reply, each cut to <see cref="TitleSampleChars"/>. Pinned.</summary>
    public static string TitleRequest(string userText, string replyText)
    {
        ArgumentNullException.ThrowIfNull(userText);
        ArgumentNullException.ThrowIfNull(replyText);
        return "User: " + Cut(userText.Trim(), TitleSampleChars) + "\n\nAssistant: " + Cut(replyText.Trim(), TitleSampleChars);
    }

    /// <summary>
    /// The words of a user line worth searching the earlier sessions for (2026-09-19, the reflection's
    /// evidence): every run of letters and digits of at least <see cref="MinSearchWordLength"/>
    /// characters, lower-cased, distinct, in order, at most <see cref="MaxSearchWords"/> of them.
    /// Pure and pinned; <c>SessionStore.FtsQueryAny</c> quotes them.
    /// </summary>
    public static IReadOnlyList<string> SearchWords(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var words = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var word = new StringBuilder();
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && char.IsLetterOrDigit(text[i]))
            {
                word.Append(char.ToLowerInvariant(text[i]));
                continue;
            }

            if (word.Length >= MinSearchWordLength && seen.Add(word.ToString()))
            {
                words.Add(word.ToString());
                if (words.Count == MaxSearchWords)
                {
                    break;
                }
            }

            word.Clear();
        }

        return words;
    }

    // ---- labels ----

    /// <summary><c>2026-09-18 14:05</c>: the stored UTC moment in <paramref name="zone"/>.</summary>
    public static string Moment(DateTimeOffset at, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return TimeZoneInfo.ConvertTime(at, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary><c>#12</c>.</summary>
    public static string Id(long id) => "#" + id.ToString(CultureInfo.InvariantCulture);

    /// <summary><c>1 turn</c> / <c>12 turns</c>.</summary>
    public static string Turns(int turns) => turns.ToString(CultureInfo.InvariantCulture) + (turns == 1 ? " turn" : " turns");

    /// <summary><c>1 session</c> / <c>12 sessions</c>.</summary>
    public static string Sessions(int count) => count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " session" : " sessions");

    // ---- ages (2026-09-21) ----

    /// <summary>
    /// The age <c>/sessions purge older</c> takes: a bare number is days (the 2026-09-18 grammar,
    /// <c>purge older 30</c>, kept so the README and habit still hold; <c>0</c> stays legal, every
    /// session but one updated this instant), otherwise a <see cref="Timers.TimerText.TryParseDuration(string, bool, out TimeSpan)"/>
    /// duration with days on: <c>12h</c>, <c>90m</c>, <c>2 hours</c>, <c>1d 6h</c>, <c>1h30m</c>,
    /// each unit at most once and never zero. Up to six digits a number, as the timers allow.
    /// </summary>
    public static bool TryParseAge(string text, out TimeSpan age)
    {
        age = TimeSpan.Zero;
        if (text is null)
        {
            return false;
        }

        string s = text.Trim();
        if (s.Length > 0 && s.All(char.IsAsciiDigit))
        {
            if (s.Length > 6)
            {
                return false;
            }

            age = TimeSpan.FromDays(int.Parse(s, CultureInfo.InvariantCulture));
            return true;
        }

        return Timers.TimerText.TryParseDuration(s, withDays: true, out age);
    }

    /// <summary>
    /// <c>30 days</c>, <c>12 hours</c>, <c>1 day 6 hours</c>, <c>45 minutes</c>, <c>1 hour 30 minutes 10 seconds</c>;
    /// the non-zero parts largest first, and <c>0 days</c> for nothing at all. Its own formatter, not
    /// <see cref="Timers.TimerText.Describe"/>: a timer has no day unit and says <c>26 hours</c>.
    /// </summary>
    public static string Age(TimeSpan age)
    {
        long total = (long)Math.Round(age.TotalSeconds);
        long d = total / 86400, h = total % 86400 / 3600, m = total % 3600 / 60, s = total % 60;
        var parts = new List<string>(4);
        if (d > 0)
        {
            parts.Add(Llm.Tools.ClockText.Count((int)d, "day"));
        }

        if (h > 0)
        {
            parts.Add(Llm.Tools.ClockText.Count((int)h, "hour"));
        }

        if (m > 0)
        {
            parts.Add(Llm.Tools.ClockText.Count((int)m, "minute"));
        }

        if (s > 0)
        {
            parts.Add(Llm.Tools.ClockText.Count((int)s, "second"));
        }

        return parts.Count == 0 ? Llm.Tools.ClockText.Count(0, "day") : string.Join(' ', parts);
    }

    /// <summary>The one-line label of a session the tool and the pane share: <c>#12 · 2026-09-18 14:05 · 12 turns · Title</c>. Pinned.</summary>
    public static string Label(SessionSummary session, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Id(session.Id) + " · " + Moment(session.UpdatedAt, zone) + " · " + Turns(session.Turns) + " · " + session.Title;
    }

    // ---- the export (2026-10-29, /sessions export) ----

    /// <summary>The spinner's words while a session is written out, and the pane's status line meanwhile.</summary>
    public const string ExportingSpinner = "Exporting the session";

    /// <summary>A turn's heading word in an export: <c>Turn 3 · 2026-10-29 14:05</c>.</summary>
    public const string ExportTurnWord = "Turn";

    /// <summary>The facts line's words before the start and the last turn, as the pane's footer says them.</summary>
    public const string ExportStarted = "started";
    public const string ExportLast = "last";

    /// <summary>The note under a turn the keys cut short (American spelling since 2026-10-30, review F98).</summary>
    public const string ExportCancelledNote = "(canceled)";

    /// <summary>The heading over a turn's sources in an export (2026-11-15, the web-tools plan's §2).</summary>
    public const string ExportSourcesHeading = "Sources:";

    /// <summary>The export list's last item: the turn's searches, counted, never listed.</summary>
    public static string ExportSourcesSearches(int searches) => "and " + Web.WebText.SourcesSearches(searches);

    /// <summary>The note under a turn a picture of which wouldn't read, so the export left it out (2026-10-30, review F10).</summary>
    public const string ExportPictureDroppedNote = "(a picture that couldn't be read is left out)";

    // The export's words on the screen, moved here from ChatScreen and SessionsMenu on 2026-10-30 (review F100).

    /// <summary>An export's stem when its title leaves nothing to name the file by (2026-10-30, review F51): <c>session-2026-10-30-0912.md</c>.</summary>
    public const string ExportStem = "session";

    /// <summary>The formats' words on the Sessions pane's format page (PDF and DOCX since 2026-12-23).</summary>
    public const string ExportMarkdownWord = "Markdown";
    public const string ExportHtmlWord = "HTML";
    public const string ExportPdfWord = "PDF";
    public const string ExportDocxWord = "DOCX";

    /// <summary>What each format makes: the format page's rows and the completions of <c>/sessions export</c> and <c>/export</c>.</summary>
    public const string ExportMarkdownNote = "a Markdown note, its pictures in a folder beside it";
    public const string ExportHtmlNote = "one HTML page in your theme, its pictures inside";
    public const string ExportPdfNote = "a PDF for paper, its pictures inside";
    public const string ExportDocxNote = "a Word document, its pictures inside";

    /// <summary>The formats as every usage line lists them.</summary>
    public const string ExportFormats = "md|html|pdf|docx";

    /// <summary>The Sessions pane's page while a PDF or a Word document is made (2026-12-23), and its keys.</summary>
    public const string ExportingRow = "Exporting…";
    public const string ExportingKeys = "Esc = cancel the export";

    /// <summary>A PDF export with no browser to print it (2026-12-23): the other formats need none.</summary>
    public static string ExportNoBrowserError => "Exporting a PDF needs Edge, Chrome" + (OperatingSystem.IsMacOS() ? ", Brave or Chromium" : " or Brave")
        + ", and none was found: set Web › Browser path, or export docx, html or md, which need none.";

    /// <summary>A PDF or Word export whose pictures are too much for one document (2026-12-23).</summary>
    public static string ExportPicturesTooLargeError(int mb) =>
        $"The session's pictures come to over {mb.ToString(CultureInfo.InvariantCulture)} MB, too much for one PDF or Word document; export it as md or html instead.";

    /// <summary>The Sessions pane's row page: what <c>export</c> does.</summary>
    public const string ExportRowNote = "write it to a file in the working folder: Markdown, HTML, PDF or Word";

    /// <summary>A bare <c>/sessions export</c> while <c>Session logging</c> is off and nothing was saved (2026-10-30).</summary>
    public const string NotSavedNotice = "(" + App.NoticeGlyphs.Session + "this conversation isn't saved: Session logging is off; /sessions export <id> exports a stored one)";

    /// <summary>An export written (2026-10-30): <c>(💬 exported session #12 to Notes-2026-10-30-0912.md)</c>, the path relative to the working folder.</summary>
    public static string ExportedNotice(long id, string path) => $"({App.NoticeGlyphs.Session}exported session {Id(id)} to {path})";

    /// <summary>An export Esc stopped before its file was in place (2026-12-24): <c>(💬 stopped exporting session #12; nothing was written)</c>.</summary>
    public static string ExportStoppedNotice(long id) => $"({App.NoticeGlyphs.Session}stopped exporting session {Id(id)}; nothing was written)";

    /// <summary>An export that failed for a reason no file names (2026-10-30, review F10): the error sentence, the detail in the log.</summary>
    public static string ExportFailedError(long id) => $"Couldn't export session {Id(id)}; the log has the details.";

    /// <summary>Headless <c>/sessions export</c> (2026-10-30, review F60) and <c>/export</c> (2026-12-23): the export is the screen's, so headless says so and never sends it to the model.</summary>
    public static string ExportScreenOnlyError(string word) => word + " works on the screen only.";

    /// <summary>The replay's tool line under a restored user row: <c>1 tool call</c> / <c>3 tool calls</c>.</summary>
    public static string ToolCallsNote(int calls) => calls.ToString(CultureInfo.InvariantCulture) + (calls == 1 ? " tool call" : " tool calls");

    // ---- the tool's results ----

    public static string SearchHeader(string query, int count) => "Searched \"" + query + "\" (" + Sessions(count) + "):";

    public static string NoHits(string query) => "Searched \"" + query + "\": no earlier session matches";

    /// <summary>The numbered hits under <see cref="SearchHeader"/>: the label, then the matching turn's snippet indented under it.</summary>
    public static string SearchResults(string query, IReadOnlyList<SessionHit> hits, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(hits);
        if (hits.Count == 0)
        {
            return NoHits(query);
        }

        var sb = new StringBuilder(SearchHeader(query, hits.Count));
        foreach (var hit in hits)
        {
            sb.Append('\n').Append(Label(hit.Session, zone));
            sb.Append("\n   turn ").Append(hit.Turn.ToString(CultureInfo.InvariantCulture)).Append(": ").Append(Flatten(hit.Snippet));
        }

        return sb.ToString();
    }

    public static string ListHeader(int count) => "Sessions, newest first (" + Sessions(count) + "):";

    /// <summary>The list under <see cref="ListHeader"/>, one <see cref="Label"/> per session; <see cref="NoSessions"/> for none.</summary>
    public static string ListResults(IReadOnlyList<SessionSummary> sessions, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        if (sessions.Count == 0)
        {
            return NoSessions;
        }

        var sb = new StringBuilder(ListHeader(sessions.Count));
        foreach (var session in sessions)
        {
            sb.Append('\n').Append(Label(session, zone));
        }

        return sb.ToString();
    }

    /// <summary><c>Session #12 "Title" (2026-09-18 14:05, 12 turns), turns 3–5:</c>.</summary>
    public static string ReadHeader(SessionSummary session, int from, int to, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(session);
        return "Session " + Id(session.Id) + " \"" + session.Title + "\" (" + Moment(session.StartedAt, zone) + ", " + Turns(session.Turns) + "), turns "
            + from.ToString(CultureInfo.InvariantCulture) + "–" + to.ToString(CultureInfo.InvariantCulture) + ":";
    }

    /// <summary>The cut line when a read passes <see cref="MaxReadChars"/>: <c>… (turns 7–12 cut; call read with from_turn 7)</c>.</summary>
    public static string ReadCut(int from, int to) =>
        "… (turns " + from.ToString(CultureInfo.InvariantCulture) + "–" + to.ToString(CultureInfo.InvariantCulture) + " cut; call read with from_turn " + from.ToString(CultureInfo.InvariantCulture) + ")";

    /// <summary>
    /// The turns <paramref name="from"/>..<paramref name="to"/> (1-based, inclusive, clamped to what
    /// the session holds) under <see cref="ReadHeader"/>: <c>Turn n</c>, <c>You:</c>, <c>Neon:</c>
    /// per turn, the whole cut at <see cref="MaxReadChars"/> with <see cref="ReadCut"/> naming the
    /// turns left out. <see cref="NoTurns"/> for a range past the end.
    /// </summary>
    public static string Read(SessionRecord record, int from, int to, TimeZoneInfo zone) => Read(record, from, to, zone, MaxReadChars);

    /// <summary><see cref="Read(SessionRecord, int, int, TimeZoneInfo)"/> cut at <paramref name="maxChars"/> instead — the reflection's pass reads several sessions at once (2026-09-19).</summary>
    public static string Read(SessionRecord record, int from, int to, TimeZoneInfo zone, int maxChars)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxChars, 1);
        int last = record.Turns.Count;
        from = Math.Max(1, from);
        to = to <= 0 ? last : Math.Min(to, last);
        if (from > to)
        {
            return NoTurns(record.Summary, last);
        }

        var sb = new StringBuilder(ReadHeader(record.Summary, from, to, zone));
        for (int i = from; i <= to; i++)
        {
            var turn = record.Turns[i - 1];
            string block = "\n\nTurn " + i.ToString(CultureInfo.InvariantCulture) + (turn.Cancelled ? " (cut short)" : "") + "\nYou: " + turn.UserText.Trim() + "\nNeon: " + turn.ReplyText.Trim();
            if (sb.Length + block.Length > maxChars)
            {
                sb.Append("\n\n").Append(ReadCut(i, to));
                break;
            }

            sb.Append(block);
        }

        return sb.ToString();
    }

    public static string NoTurns(SessionSummary session, int last) =>
        "Error: session " + Id(session.Id) + " has " + Turns(last) + "; from_turn is past the end";

    public static string Missing(long id) => "Error: no session " + Id(id) + "; call list or search first";

    public static string BadAction(string raw) => "Error: '" + raw.Trim() + "' is not one of search, list, read for 'action'";

    public static string BadResultCount(int min, int max) =>
        "Error: max_results must be " + min.ToString(CultureInfo.InvariantCulture) + " to " + max.ToString(CultureInfo.InvariantCulture);

    /// <summary>The text cut to <paramref name="max"/> characters with an ellipsis in the last place.</summary>
    public static string Cut(string text, int max)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length <= max ? text : Files.TextCut.Safe(text, max - 1).TrimEnd() + "…";   // never half an emoji (2026-12-03, the review's #24)
    }

    private static string Flatten(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
