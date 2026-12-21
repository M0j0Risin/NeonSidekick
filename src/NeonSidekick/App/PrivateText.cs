using System.Globalization;

namespace NeonSidekick.App;

/// <summary>A private conversation's words (2026-11-25, the private-conversations plan), pinned by its tests.</summary>
public static class PrivateText
{
    /// <summary>The log category.</summary>
    public const string Category = "Private";

    /// <summary>The page's mark, and the first of the status bar's Status icons while private (on the upper rule 2026-11-25 – 2026-12-03).</summary>
    public const string Glyph = "🕶️";

    /// <summary>The command's word.</summary>
    public const string Command = "/private";

    /// <summary><c>/private on</c>'s word (2026-11-30, the user's ask: <c>/private [on|off]</c>, bare toggles; <c>new</c> gone).</summary>
    public const string OnWord = "on";

    /// <summary><c>/private off</c>'s word.</summary>
    public const string OffWord = "off";

    /// <summary><see cref="OnWord"/>'s completion note.</summary>
    public const string OnWordNote = "make this conversation private; nothing of it is saved from here";

    /// <summary><see cref="OffWord"/>'s completion note.</summary>
    public const string OffWordNote = "end the private conversation; the next one is saved";

    /// <summary>The usage line for a word <c>/private</c> doesn't take (2026-11-30, in <c>/tts</c>' wording).</summary>
    public const string Usage = "/private takes on or off, or nothing to toggle.";

    /// <summary>
    /// Every private conversation's opening line (2026-12-18, the user's words; up to four lines until then): <c>/private on</c>, a start under the flag,
    /// variable or setting, a profile switch, and <c>/clear</c>, <c>/new</c>, <c>/splash</c> or <c>/bench</c> in a private chat. What is kept and what the
    /// pictures do is in INTERFACE.md, and the end asks or says its own.
    /// </summary>
    public const string StartNotice = Glyph + " Private: this session is not saved and logs are redacted.";

    /// <summary>The end's yes/no (2026-11-30, the user's answer: ending asks first, Esc stays private).</summary>
    public const string EndQuestion = "End the private conversation? The next one is saved.";

    /// <summary>The yes/no's caption under <c>Private pictures</c> <c>delete</c> with files listed.</summary>
    public static string EndDeleteCaption(int pictures, int pdfs)
    {
        string what = Count(pictures, pdfs);
        return char.ToUpperInvariant(what[0]) + what[1..] + (pictures + pdfs == 1 ? " it made is" : " it made are") + " deleted for good.";
    }

    /// <summary>The end's three-row question under <c>ask</c> with files listed.</summary>
    public static string EndPicturesQuestion(int pictures, int pdfs) => $"{Glyph} End the private conversation? Keep {Count(pictures, pdfs)} it made, including any from before it went private?";

    /// <summary><c>/clear</c>'s three-row question in a private chat under <c>ask</c> with files listed.</summary>
    public static string ClearPicturesQuestion(int pictures, int pdfs) => $"{Glyph} Clear this private conversation? Keep {Count(pictures, pdfs)} it made, including any from before it went private?";

    /// <summary>The end's first row: nothing touched.</summary>
    public const string StayRow = "Stay private";

    /// <summary>The end's keep row: "them", or "it" for one file.</summary>
    public static string EndKeepRow(int total) => "End, keep " + Them(total);

    /// <summary>The end's delete row.</summary>
    public static string EndDeleteRow(int total) => "End, delete " + Them(total);

    /// <summary><c>/clear</c>'s first row: nothing touched.</summary>
    public const string CancelRow = "Cancel";

    /// <summary><c>/clear</c>'s keep row.</summary>
    public static string ClearKeepRow(int total) => "Clear, keep " + Them(total);

    /// <summary><c>/clear</c>'s delete row.</summary>
    public static string ClearDeleteRow(int total) => "Clear, delete " + Them(total);

    private static string Them(int total) => total == 1 ? "it" : "them";

    /// <summary>The end's hint (in <c>ConsistencyPassTests.Hints</c>).</summary>
    public const string EndHint = "s / k / d = pick · Enter = choose · Esc = stay private";

    /// <summary><c>/clear</c>'s hint (in <c>ConsistencyPassTests.Hints</c>).</summary>
    public const string ClearHint = "c / k / d = pick · Enter = choose · Esc = cancel";

    /// <summary>Stay private, Esc or a no at the end's question.</summary>
    public const string StayedNotice = "(" + Glyph + " still private)";

    /// <summary>Cancel or Esc at <c>/clear</c>'s question in a private chat.</summary>
    public const string NotClearedNotice = "(" + Glyph + " not cleared)";

    /// <summary>
    /// The question a double-click on the Status icons' 🕶️ (the upper rule's until 2026-12-03) asks first (2026-12-01, the user's ask), unless <c>/clear</c>'s own pictures question
    /// is about to ask. Pinned.
    /// </summary>
    public const string ClearQuestion = "Clear this private conversation? It stays private.";

    /// <summary><c>/private</c> while private.</summary>
    public const string AlreadyNotice = "This conversation is already private.";

    /// <summary><c>/private off</c> while not private.</summary>
    public const string NotPrivateNotice = "This conversation isn't private.";

    /// <summary><c>/private off</c>: the private conversation ended, a normal one begins.</summary>
    public const string OffNotice = Glyph + " The private conversation ended; nothing of it was saved. This one is saved as usual.";

    /// <summary><c>/private off</c> under <c>--private</c> or the variable. Pinned.</summary>
    public static string OffRefused(string source) => $"{source} keeps every conversation of this run private; /new starts a fresh private one.";

    /// <summary>A loop running. Pinned.</summary>
    public const string LoopRefused = "/private waits for the loop or review to end.";

    /// <summary>A bot chat running.</summary>
    public const string BotChatRefused = "/private waits for the bot chat to end.";

    /// <summary>
    /// The switch's yes/no on a saved conversation; with <paramref name="sharing"/> (2026-12-21, the review series' #3), <see cref="SharedTurnsLine"/>
    /// as a third line. Pinned.
    /// </summary>
    public static string SwitchQuestion(long id, int turns, DateTimeOffset started, IReadOnlyList<long> sharing)
    {
        ArgumentNullException.ThrowIfNull(sharing);
        string question = string.Create(CultureInfo.InvariantCulture,
            $"Make this conversation private?\nSession #{id} ({turns} turn{(turns == 1 ? "" : "s")}, from {started:yyyy-MM-dd}) is deleted from the store with its input lines, and its earlier file changes can no longer be undone.");
        return sharing.Count == 0 ? question : question + "\n" + SharedTurnsLine(sharing);
    }

    /// <summary>How many sharing sessions <see cref="SharedTurnsLine"/> names before "and N more", so the line fits one row.</summary>
    private const int SharedNamed = 3;

    /// <summary>
    /// The sessions a <c>/tangent</c> shares turns with (2026-12-21, the review series' #3): going private deletes this session only, so theirs keep the
    /// shared turns; erasing them is the user's call. <c>Session #12 keeps…</c>, <c>Sessions #12 and #14 keep…</c>, at most three named, then
    /// <c>and 2 more</c>. Pinned.
    /// </summary>
    public static string SharedTurnsLine(IReadOnlyList<long> sharing)
    {
        ArgumentNullException.ThrowIfNull(sharing);
        var names = sharing.Take(SharedNamed).Select(id => "#" + id.ToString(CultureInfo.InvariantCulture)).ToList();
        if (sharing.Count > SharedNamed)
        {
            names.Add(string.Create(CultureInfo.InvariantCulture, $"{sharing.Count - SharedNamed} more"));
        }

        return sharing.Count == 1
            ? $"Session {names[0]} keeps the turns it shares (a /tangent); delete it in /sessions."
            : $"Sessions {BotChat.JoinNames(names)} keep the turns they share (a /tangent); delete them in /sessions.";
    }

    /// <summary>The switch's yes/no when the conversation holds file checkpoints but no row (logging off, a failed turn).</summary>
    public const string SwitchCheckpointsQuestion = "Make this conversation private?\nIts earlier file changes can no longer be undone.";

    /// <summary>The switch deleted the row: said above <see cref="StartNotice"/>. Pinned.</summary>
    public static string DeletedNotice(long id) => string.Create(CultureInfo.InvariantCulture, $"Session #{id} deleted.");

    /// <summary>The switch's delete failed: nothing changed.</summary>
    public const string DeleteFailedError = "The session couldn't be deleted, so the conversation isn't private. See /log.";

    /// <summary>
    /// Under <see cref="StartNotice"/> when <c>Private deletes</c> is <c>delete</c> (2026-12-03; with the way to the setting 2026-12-18): the model's deletes skip
    /// the bin. The setting is read as a conversation goes private, so a change is the next one's: said in its SETTINGS.md row and help, no longer here
    /// (2026-12-20, the user's wording: the sentence that said it wrapped onto a second line). Pinned.
    /// </summary>
    public static string DeletesForGoodNote => "⚠️ Deletes skip the " + Files.FileText.RecycleBinName + ": /settings › Client › Sessions › Private deletes.";

    /// <summary>The delete card's question (2026-12-03, <c>Private deletes</c> <c>ask</c>). Pinned.</summary>
    public static string DeleteQuestion(string name) => $"Delete {name}?";

    /// <summary>
    /// The delete card's caption: where the file would outlive the conversation. Never "nothing is kept": the turn's checkpoint holds a copy until the
    /// private conversation ends. Pinned.
    /// </summary>
    public static string DeleteCaption(Llm.Tools.PrivateDeleteKeeper keeper) =>
        "This conversation is private; " + (keeper == Llm.Tools.PrivateDeleteKeeper.VaultTrash ? "the vault's .trash" : "the " + Files.FileText.RecycleBinName)
        + " would keep it after it ends.";

    /// <summary>The delete card's first row, where the cursor starts.</summary>
    public const string DeleteForGoodRow = "Delete for good";

    /// <summary>The delete card's second row: where the file goes as usual.</summary>
    public static string DeleteKeepRow(Llm.Tools.PrivateDeleteKeeper keeper) =>
        keeper == Llm.Tools.PrivateDeleteKeeper.VaultTrash ? "Vault's .trash" : Files.FileText.RecycleBinName;

    /// <summary>The delete card's last row.</summary>
    public const string DeleteDeclineRow = "Don't delete";

    /// <summary>The second row's hotkey: its first letter (<c>r</c>, <c>t</c> on a Mac, <c>v</c> for the vault's .trash).</summary>
    public static char DeleteKeepKey(Llm.Tools.PrivateDeleteKeeper keeper) => char.ToLowerInvariant(DeleteKeepRow(keeper)[0]);

    /// <summary>The delete card's hint (in <c>ConsistencyPassTests.Hints</c>).</summary>
    public static string DeleteHint(Llm.Tools.PrivateDeleteKeeper keeper) => $"d / {DeleteKeepKey(keeper)} / n = pick · Enter = choose · Esc = don't delete";

    /// <summary>The tool's answer to Don't delete or Esc. Pinned.</summary>
    public static string DeleteDeclined(string name) => $"not deleted: the user chose to keep {name} (this conversation is private, and they were asked first)";

    /// <summary>The delete card's failure line in the log.</summary>
    public const string DeleteAskFailed = "The private delete card failed: ";

    /// <summary>With no row: <c>/rename</c>, <c>/sessions title</c>, a bare <c>/sessions export</c>.</summary>
    public const string NotSavedNotice = "This conversation is private and isn't saved.";

    /// <summary>The page's and the Sessions tab's word for it.</summary>
    public const string PageTitle = "Private conversation";


    /// <summary>A restore while private: asks first. Pinned.</summary>
    public static string RestoreQuestion(long id) => string.Create(CultureInfo.InvariantCulture, $"Open session #{id}? This private conversation ends first.");

    /// <summary>A restore under the flag or variable: a private copy. Pinned.</summary>
    public static string CopyNotice(long id) =>
        string.Create(CultureInfo.InvariantCulture, $"{Glyph} Session #{id} opened as a private copy: the stored session stays as it is, and nothing of this conversation is saved.");

    /// <summary><c>/botchat --resume</c> of a saved chat while private.</summary>
    public const string BotResumeRefused = "A saved bot chat can't be carried on in a private conversation; /private off first.";

    /// <summary>The headless error: <c>/private</c> isn't a headless command.</summary>
    public const string HeadlessError = "/private is for the screen; start a private run with --private.";

    /// <summary><c>/tools</c>' reason for the two tools left out (its rows' note, and Enter on one, which doesn't flip it).</summary>
    public const string ToolsNote = "not offered in a private conversation (Private learning is off)";

    /// <summary><c>command_editor</c>'s note while private (2026-12-13): withheld whatever <c>Private learning</c> says, so that isn't its reason. Pinned.</summary>
    public const string CommandToolsNote = "not offered in a private conversation";

    /// <summary>The withheld note for <paramref name="tool"/>: <see cref="CommandToolsNote"/> for <c>command_editor</c>, else <see cref="ToolsNote"/>.</summary>
    public static string WithheldNote(string tool) =>
        string.Equals(tool, Llm.Tools.CommandEditorTool.ToolName, StringComparison.Ordinal) ? CommandToolsNote : ToolsNote;

    /// <summary><c>/usage</c> › Models while private (the glyph since 2026-11-30, the user's ask).</summary>
    public const string UsageNote = Glyph + " Private turns aren't counted here.";

    /// <summary>A file checkpoint's message excerpt for a private turn.</summary>
    public const string CheckpointExcerpt = "private turn";

    /// <summary>The <c>/log</c> buffer's line after its drop. Pinned.</summary>
    public const string LogDroppedLine = "The private conversation's lines were dropped from this window.";

    /// <summary>The Info line when a conversation goes private: <c>The conversation went private (command).</c></summary>
    public static string WentPrivateLogLine(PrivateReason reason) => "The conversation went private (" + reason.ToString().ToLowerInvariant() + ").";

    /// <summary>The Info line when a private conversation ends.</summary>
    public const string EndedLogLine = "The private conversation ended.";

    /// <summary>The Info line when a picture the end cancelled is still being made past its wait (a file it saves later is deleted).</summary>
    public const string PictureStillRunningLogLine = "A picture the private conversation's end cancelled was still being made; a file it saves is deleted.";

    /// <summary>The Warn line when one of the end's steps throws (the rest go on).</summary>
    public static string EndStepFailedLogLine(string kind) => "A step of the private conversation's end failed: " + kind;

    /// <summary>A file the end couldn't delete. Pinned.</summary>
    public static string DeleteFailedLogLine(string kind) => $"A private conversation's file couldn't be deleted ({kind}); it is tried again at exit.";

    /// <summary>The kept count when nothing could answer the ask. Pinned.</summary>
    public static string KeptUnaskedLogLine(int pictures, int pdfs) => $"Private conversation ended with nobody to ask: kept {Count(pictures, pdfs, the: false)}.";

    // ─── The pictures question ─────────────────────────────────────────────

    /// <summary>The Keep row.</summary>
    public const string KeepRow = "Keep";

    /// <summary>The Delete row.</summary>
    public const string DeleteRow = "Delete";

    /// <summary>The question's hint (in <c>ConsistencyPassTests.Hints</c>).</summary>
    public const string PicturesHint = "k / d = pick · Enter = choose · Esc = keep";

    /// <summary>
    /// With <paramref name="the"/>, each kind in its own form: "the picture", "the 3 pictures", "the picture and the PDF", "the picture and the 2 PDFs",
    /// "the 3 pictures and the PDF" (2026-11-26, the review's #79: one "the" over a mixed pair read wrong). Without it: "1 picture and 2 PDFs". Pinned.
    /// </summary>
    public static string Count(int pictures, int pdfs, bool the = true)
    {
        string p = pictures == 1 ? (the ? "the picture" : "1 picture") : (the ? "the " : "") + pictures.ToString(CultureInfo.InvariantCulture) + " pictures";
        string d = pdfs == 1 ? (the ? "the PDF" : "1 PDF") : (the ? "the " : "") + pdfs.ToString(CultureInfo.InvariantCulture) + " PDFs";
        if (pictures == 0)
        {
            return d;
        }

        return pdfs == 0 ? p : p + " and " + d;
    }

    /// <summary>The question: the conversation's pictures, those from before it went private too (2026-11-26, the review's #75). Pinned.</summary>
    public static string PicturesQuestion(int pictures, int pdfs) => $"{Glyph} Keep {Count(pictures, pdfs)} this conversation made, including any from before it went private?";

    /// <summary>The dim line under it: Delete is for good, never to the Recycle bin (the Trash on a Mac, <see cref="Files.FileText.RecycleBinName"/>). Pinned.</summary>
    public static string PicturesCaption(int total) =>
        $"Delete is permanent; {(total == 1 ? "it doesn't" : "they don't")} go to the {Files.FileText.RecycleBinName}.";

    /// <summary>The line afterwards. Pinned.</summary>
    public static string KeptLine(int pictures, int pdfs) => $"({Glyph} kept {ResultCount(pictures, pdfs)})";

    /// <summary>A result's count: "the picture and the PDF" for one of each kind at most, else "2 pictures and 1 PDF".</summary>
    public static string ResultCount(int pictures, int pdfs) => Count(pictures, pdfs, the: pictures <= 1 && pdfs <= 1);

    /// <summary>
    /// The line after the end's deletes: what went, the open files kept, and the files a delete failed on (a spill log or a temp copy, 2026-11-26, the
    /// review's #98: said apart from the open ones, and tried again at the exit). With no picture deleted or kept open, the failed part alone. Pinned.
    /// </summary>
    public static string DeletedLine(int pictures, int pdfs, IReadOnlyList<string> open, IReadOnlyList<string> failed, int favorites = 0, int unsure = 0)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(failed);
        string failedPart = failed.Count == 0 ? "" : $"couldn't delete {Names(failed)}, tried again at the exit";
        string favoritePart = (favorites > 0 ? "; " + Favorites.FavoritesText.PrivateKept(favorites) : "")   // 2026-11-29, gap review G6
            + (unsure > 0 ? "; " + Favorites.FavoritesText.PrivateKeptUnsure(unsure) : "");   // review #32
        if (pictures + pdfs == 0 && open.Count == 0 && failed.Count > 0)
        {
            return $"({Glyph} {failedPart}{favoritePart})";
        }

        string what = pictures + pdfs == 0 ? "nothing" : ResultCount(pictures, pdfs);
        string openPart = open.Count == 0 ? "" : $"; kept {Names(open)}, {(open.Count == 1 ? "which is" : "which are")} open";
        return $"({Glyph} deleted {what}{openPart}{(failedPart.Length == 0 ? "" : "; " + failedPart)}{favoritePart})";
    }

    /// <summary>"a.png", "a.png and b.png", "a.png, b.png and c.png", "a.png, b.png, c.png and 2 more": file names only.</summary>
    private static string Names(IReadOnlyList<string> paths)
    {
        var names = paths.Take(3).Select(Path.GetFileName).ToList();
        if (paths.Count > 3)
        {
            return string.Join(", ", names) + " and " + (paths.Count - 3).ToString(CultureInfo.InvariantCulture) + " more";
        }

        return names.Count switch
        {
            1 => names[0]!,
            2 => names[0] + " and " + names[1],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
        };
    }

    /// <summary>
    /// The next start's question about a private conversation that didn't end cleanly (2026-12-09, the twinkling-stream plan's Item #5: a crash, a
    /// kill or a power loss skipped its end), under <c>Private pictures</c> <c>ask</c>; Keep or Delete as at an end. Pinned.
    /// </summary>
    public static string SweepQuestion(int pictures, int pdfs) =>
        $"{Glyph} A private conversation that didn't end cleanly left {Count(pictures, pdfs, the: false)}. Keep {(pictures + pdfs == 1 ? "it" : "them")}?";

    /// <summary>The sweep's line after it deleted a crashed private conversation's pictures (<c>delete</c>, or the question's Delete). Pinned.</summary>
    public static string SweptDeletedLine(int pictures, int pdfs) =>
        $"({Glyph} a private conversation that didn't end cleanly left {ResultCount(pictures, pdfs)}: deleted)";

    /// <summary>The sweep's line after the question's Keep: they are the user's from here. Pinned.</summary>
    public static string SweptKeptLine(int pictures, int pdfs) =>
        $"({Glyph} kept {ResultCount(pictures, pdfs)} a private conversation that didn't end cleanly left)";

    /// <summary>The log line when the sweep had nobody to ask (headless, a console without menus): left for a start that can ask.</summary>
    public static string SweepLeftLogLine(int pictures, int pdfs) =>
        $"A private conversation that didn't end cleanly left {Count(pictures, pdfs, the: false)}; nobody to ask, so they wait for a start that can ask.";

    /// <summary>The log line for a record that doesn't parse (left where it is).</summary>
    public static string RecordUnreadableLogLine(string name) => $"A private conversation's record can't be read and is left: {name}";

    /// <summary>The log line when the record couldn't be written, read or removed.</summary>
    public static string RecordFailedLogLine(string kind) => $"A private conversation's record couldn't be written or read ({kind}).";

    /// <summary>
    /// At the app's exit, after the alternate buffer: the files left, the open ones apart from the ones a delete failed on (2026-11-26), and the
    /// favorites kept and the pictures kept because the favorites couldn't be read (2026-11-29, review #74). Null with none of these. Pinned.
    /// </summary>
    public static string? LeftAtExitLine(IReadOnlyList<string> open, IReadOnlyList<string> failed, int favorites = 0, int unsure = 0)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(failed);
        var parts = new List<string>();
        if (favorites > 0)
        {
            parts.Add(Favorites.FavoritesText.PrivateKept(favorites));
        }

        if (unsure > 0)
        {
            parts.Add(Favorites.FavoritesText.PrivateKeptUnsure(unsure));
        }

        if (open.Count > 0)
        {
            parts.Add(Names(open) + " (open elsewhere)");
        }

        if (failed.Count > 0)
        {
            parts.Add(Names(failed) + " (couldn't be deleted)");
        }

        return parts.Count == 0 ? null : $"{Glyph} Left from the private conversation: {string.Join("; ", parts)}";
    }
}
