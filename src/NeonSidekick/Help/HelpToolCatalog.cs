using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Plans;
using NeonSidekick.Settings;
using NeonSidekick.DuckDb;
using NeonSidekick.Sql;
using NeonSidekick.Sqlite;

namespace NeonSidekick.Help;

/// <summary>
/// One tool <c>neon_help</c> knows (2026-10-25, the neon_help plan's Step 1): its name (the tool's own <c>ToolName</c> const), the group
/// <c>/tools</c> lists it under and that group's switch, what it does in one sentence, whether a headless run offers it, whether it needs
/// the bottom pane (it asks the user there), the settings beyond the switch it waits on, and a setup note (what must exist for it to be
/// offered, never an off reason). What a system lacks by OS is left out of the catalog; what it lacks at run time is the live line's.
/// </summary>
internal sealed record ToolHelp(string Name, string Group, SettingsField? Switch, string Does, bool Headless, bool NeedsPane, IReadOnlyList<SettingsField> Needs, string? Setup);

/// <summary>
/// Every tool the model can be offered, for <c>neon_help</c> (2026-10-25, the user's ask of 2026-10-14: a tools catalog): one
/// <see cref="ToolHelp"/> per tool class's <c>ToolName</c>, each group's label and switch as <see cref="SystemPromptSummary.ToolGroups"/> gives
/// them (pinned by a test), and the three pass-only tools under groups of their own. Off Windows the services, tasks and monitors entries are
/// left out (<see cref="ToolsText.MenuHere(string, bool)"/>), as <c>/tools</c>, the toolbar and the help leave their menus out. Hand-written
/// sentences only; the plan-mode, default and place facts are worked out (<see cref="PlanTools.Allowed"/>, a fresh <see cref="AppSettingsData"/>,
/// <see cref="HelpLocation.Of(SettingsField, bool)"/>). A new tool needs its entry here (<c>NeonHelpTests.EveryTool_HasExactlyOneHelpEntry</c>).
/// </summary>
internal static class HelpToolCatalog
{
    // The groups' labels as SystemPromptSummary.ToolGroups gives them, and the pass-only tools' own.
    public const string FilesGroup = "Files";
    public const string ShellGroup = "Shell";
    public const string WebGroup = "Web";
    public const string MemoryGroup = "Memory";
    public const string SkillsGroup = "Skills";
    public const string CommandsGroup = SystemPromptSummary.CommandsGroup;   // command_editor's (2026-12-13)
    public const string SessionsGroup = ToolsText.SessionsMenuTitle;   // its /tools menu since 2026-11-21
    public const string QuestionsGroup = "Questions";
    public const string McpGroup = "MCP";
    public const string PlanGroup = "Plan";
    public const string AuditGroup = "Code audit";
    public const string RalphGroup = "Ralph loop";
    public const string ProjectGroup = "Project notes";   // /code init's (2026-11-23)

    /// <summary>The groups only a pass offers, listed last.</summary>
    public static readonly IReadOnlyList<string> PassGroups = [PlanGroup, AuditGroup, RalphGroup, ProjectGroup];

    /// <summary>The bare tool names that match only as the whole query, in backticks, or followed by "tool" (common English words).</summary>
    public static readonly IReadOnlySet<string> BareWords = new HashSet<string>(StringComparer.Ordinal)
    {
        CopyTool.ToolName, DeleteTool.ToolName, MoveTool.ToolName, OpenTool.ToolName, ProcessTool.ToolName, ZipTool.ToolName, UnzipTool.ToolName,
    };

    private static readonly IReadOnlyList<SettingsField> None = [];

    private const string FileSetup = "works under the working directory (*Working directory (cwd)*); every path stays inside it";
    private const string BrowserSetup = "needs a browser: Edge, Chrome or Brave, or the one *Web › Browser path* names";
    private const string ConnectionSetup = "needs a connection in `{0}`, offered on `/tools {1}`";
    private const string ExecuteSetup = "only on a connection whose entry says `\"access\": \"readwrite\"`; each change asks on the pane";

    /// <summary>Every entry, both systems' (the services, tasks and monitors among them).</summary>
    public static readonly IReadOnlyList<ToolHelp> All =
    [
        // Clock
        T(GetCurrentTimeTool.ToolName, ToolsText.ClockMenuTitle, SettingsField.ClockTools, "Tells the current date, time, weekday and time zone."),
        T(ShiftDateTool.ToolName, ToolsText.ClockMenuTitle, SettingsField.ClockTools, "Adds or subtracts days, weeks, months or years to a date and gives the date with its weekday."),
        T(DateDifferenceTool.ToolName, ToolsText.ClockMenuTitle, SettingsField.ClockTools, "Counts the days between two dates, and the years, months and days once the gap is a month or more."),
        // Timers
        T(StartTimerTool.ToolName, ToolsText.TimersMenuTitle, SettingsField.TimerTools, "Starts a named countdown timer that alerts the user when it ends.", headless: false),
        T(StopTimerTool.ToolName, ToolsText.TimersMenuTitle, SettingsField.TimerTools, "Stops a running timer or stopwatch by name, or silences one that has gone off.", headless: false),
        T(ListTimersTool.ToolName, ToolsText.TimersMenuTitle, SettingsField.TimerTools, "Lists every running timer and stopwatch with the time left or the time run.", headless: false),
        // Help
        T(NeonHelpTool.ToolName, HelpText.GroupTitle, SettingsField.HelpTools, "Looks things up in NeonSidekick's own manual: commands, settings, panes, keys, tools, bars, flags, variables and files.",
            setup: "with *Help tools* off, `/help <words>` still answers from the manual itself"),
        // Files
        T(GetWorkingDirectoryTool.ToolName, FilesGroup, SettingsField.FileTools, "Names the working directory, where the user's files live and where the file tools read and write.", setup: FileSetup),
        T(SearchFilesTool.ToolName, FilesGroup, SettingsField.FileTools, "Searches the text files under the working directory for a word or phrase, each hit as file, line and text.", setup: FileSetup),
        T(FileInfoTool.ToolName, FilesGroup, SettingsField.FileTools, "Tells a file's size, modified time, lines, words, line endings and BOM, or a folder's counts and size, for one path or several.", setup: FileSetup),
        T(ReadFileTool.ToolName, FilesGroup, SettingsField.FileTools, "Reads text files under the working directory, whole or a window of lines, one or several at once.", setup: FileSetup),
        T(ReadPdfTool.ToolName, FilesGroup, SettingsField.FileTools, "Reads a PDF under the working directory page by page, its outline, its pictures, its form fields, its comments and highlights, or its tables rebuilt.", setup: BrowserSetup),
        T(ReadOfficeTool.ToolName, FilesGroup, SettingsField.FileTools, "Reads a Word document, an Excel spreadsheet's sheets and cells, or a PowerPoint presentation's slides as text, with comments, headers and tracked changes on request.", setup: FileSetup),
        T(CompareDocumentsTool.ToolName, FilesGroup, SettingsField.FileTools, "Compares two versions of a PDF, Word or text file sentence by sentence: what was removed, added or changed, with each change's page or heading.", setup: FileSetup),
        T(WriteFileTool.ToolName, FilesGroup, SettingsField.FileTools, "Writes a text file under the working directory, making any missing folders.", setup: FileSetup),
        T(PatchFileTool.ToolName, FilesGroup, SettingsField.FileTools, "Changes part of a text file under the working directory by replacing exact pieces of its text, one or several in a call.", setup: FileSetup),
        T(CreateDirectoryTool.ToolName, FilesGroup, SettingsField.FileTools, "Makes a folder, and any missing parents, under the working directory.", setup: FileSetup),
        T(MoveTool.ToolName, FilesGroup, SettingsField.FileTools, "Renames or moves a file or folder under the working directory.", setup: FileSetup),
        T(CopyTool.ToolName, FilesGroup, SettingsField.FileTools, "Copies a file or folder, with everything in it, to a new path under the working directory; a saved picture (not in a private conversation) or a browser download by its full path.", setup: FileSetup),
        T(DeleteTool.ToolName, FilesGroup, SettingsField.FileTools, "Deletes a file or folder under the working directory, to the bin or for good, as the user's delete setting says; in a private conversation, as *Private deletes* says.", setup: FileSetup),
        T(ZipTool.ToolName, FilesGroup, SettingsField.FileTools, "Packs a file or folder under the working directory into a .zip archive.", setup: FileSetup),
        T(UnzipTool.ToolName, FilesGroup, SettingsField.FileTools, "Extracts a .zip archive under the working directory into a folder.", setup: FileSetup),
        T(OpenTool.ToolName, FilesGroup, SettingsField.FileTools, "Opens a file in the user's own editor or viewer, or a folder in the file manager, on their screen.", setup: FileSetup),
        T(ConvertToDocxTool.ToolName, FilesGroup, SettingsField.FileTools, "Makes a Word document in the working directory from a Markdown or text file, or Markdown text; its pictures may be saved ones, by full path.", setup: FileSetup),
        T(ConvertToXlsxTool.ToolName, FilesGroup, SettingsField.FileTools, "Makes an Excel workbook in the working directory from a CSV, TSV or JSON file or a table, or adds a sheet to one.", setup: FileSetup),
        T(ConvertToPdfTool.ToolName, FilesGroup, SettingsField.FileTools, "Makes a PDF in the working directory from a file, a web page or Markdown text; its pictures may be saved ones, by full path.", setup: BrowserSetup + ", or a printer engine as *PDF engine* says"),
        T(PdfEditTool.ToolName, FilesGroup, SettingsField.FileTools, "Edits PDFs in the working directory: merges, extracts, deletes or rotates pages, or fills a form, writing a new PDF.", setup: BrowserSetup),
        // GitLib
        T(GitStatusTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Shows the git repository's branch, how far it is from its upstream, and every changed path."),
        T(GitLogTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Lists the git history, newest first, one commit a line, filtered by time, author or message."),
        T(GitShowTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Shows one commit: who made it, when, its message and the files it changed."),
        T(GitDiffTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Shows changes as a unified diff: unstaged, staged, one commit, or between two commits."),
        T(GitBlameTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Shows who last changed each line of a file and in which commit."),
        T(GitBranchTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Lists, creates, switches to or renames git branches."),
        T(GitStageTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Stages or unstages changes for the next commit."),
        T(GitCommitTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Commits what is staged with the message given, as the user's git identity."),
        T(GitStashTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Puts the working tree's changes aside as a stash and brings them back."),
        T(GitRevertTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Undoes a commit on the current branch with a new commit that reverses it; refuses while there are uncommitted changes."),
        T(GitTagTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Lists the git tags, or tags a commit, lightweight or with a message."),
        T(GitDiscardTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Throws uncommitted changes away for good, for the paths named or the whole tree."),
        T(GitDeleteTool.ToolName, ToolsText.GitTabTitle, SettingsField.GitLibTools, "Removes a local branch, a tag or a stash."),
        // Image
        T(ViewImageTool.ToolName, ToolsText.ImageMenuTitle, SettingsField.ImageTools, "Shows the model picture files under the working directory or in the user's images or downloads folder."),
        T(ImageInfoTool.ToolName, ToolsText.ImageMenuTitle, SettingsField.ImageTools, "Reads facts about pictures without loading them: format, size, frames, orientation and the metadata they carry."),
        T(ImageEditTool.ToolName, ToolsText.ImageMenuTitle, SettingsField.ImageTools, "Edits a picture and writes a new file: resize, crop, rotate, flip, color, blur, sharpen, a border, another format."),
        T(SetSplashImageTool.ToolName, ToolsText.ImageMenuTitle, SettingsField.ImageTools, "Adds a picture to the profile's splash pictures, shown at start and by `/splash`."),
        T(RenderPictureTool.ToolName, ToolsText.ImageMenuTitle, SettingsField.ImageTools, "Draws a Mermaid diagram, or the model's own SVG or HTML, to a PNG in the profile's images folder (`render`).", setup: BrowserSetup),
        T(RenderChartTool.ToolName, ToolsText.ImageMenuTitle, SettingsField.ImageTools, "Draws a bar, line or pie chart of a table, given as text or a CSV, TSV or JSON file, to a PNG in the profile's images folder.", setup: BrowserSetup),
        T(RenderCollageTool.ToolName, ToolsText.ImageMenuTitle, SettingsField.ImageTools, "Lays pictures out in a grid with captions and a title, saved as one JPEG or PNG in the profile's images folder.", setup: BrowserSetup),
        // The picture favorites (2026-11-29): the user's marked pictures, by number, never by a path the model picks.
        T(FavoritePicturesTool.ToolName, ToolsText.ImageMenuTitle, SettingsField.ImageTools, "Lists the user's favorite pictures by category and shows the model those in the working directory, the images folder or the downloads folder."),
        T(FavoriteEditTool.ToolName, ToolsText.ImageMenuTitle, SettingsField.ImageTools, "Marks a picture a favorite, or tags favorites with one of the user's categories; it never makes a category."),
        T(FavoriteCopyTool.ToolName, ToolsText.ImageMenuTitle, SettingsField.ImageTools, "Copies favorites into the working directory after asking every time; never overwrites. Headless only with `--allow favorites`."),
        // Video (2026-11-12): no setup line; a file with no player opens in its default app.
        T(PlayVideoTool.ToolName, ToolsText.VideoMenuTitle, SettingsField.VideoTools, "Plays a video file from the working directory where *Video › Video player* says.", headless: false),
        T(VideoControlTool.ToolName, ToolsText.VideoMenuTitle, SettingsField.VideoTools, "Controls the video file playing: play, pause, seek, volume, mute, its status, or close the player.", headless: false),
        // Shell
        T(RunCommandTool.ToolName, ShellGroup, SettingsField.ShellCommandPolicy, "Runs a command line in a shell on the user's computer and gives back its exit code and output.",
            setup: "each line passes *Shell policy* (ask, allowed list or yolo) and the shell police (*Shell › Police*), and runs isolated while *Shell › Isolation* is on"),
        T(ProcessTool.ToolName, ShellGroup, SettingsField.ShellCommandPolicy, "Lists, polls, waits on, reads, feeds or ends the background processes `run_command` started."),
        T(ExecuteCodeTool.ToolName, ShellGroup, SettingsField.ShellCommandPolicy, "Runs a script in a fresh process in the working directory and gives back what it printed.",
            setup: "needs an interpreter for one of the languages *Shell › Code languages* names; each script asks once or for the session; a headless run refuses it unless it has --allow code; runs isolated while *Shell › Isolation* is on"),
        // Obsidian
        T(VaultSearchTool.ToolName, ToolsText.ObsidianTabTitle, SettingsField.ObsidianTools, "Searches the user's Obsidian vault for a text, by line and by note name.", setup: "needs a vault in *Obsidian › Vault*"),
        T(VaultListTool.ToolName, ToolsText.ObsidianTabTitle, SettingsField.ObsidianTools, "Lists the vault's notes by folder, tag or property.", setup: "needs a vault in *Obsidian › Vault*"),
        T(VaultReadTool.ToolName, ToolsText.ObsidianTabTitle, SettingsField.ObsidianTools, "Reads a note from the vault, found the way Obsidian resolves a link.", setup: "needs a vault in *Obsidian › Vault*"),
        T(VaultLinksTool.ToolName, ToolsText.ObsidianTabTitle, SettingsField.ObsidianTools, "Shows a note's links and embeds, and the notes that link back to it.", setup: "needs a vault in *Obsidian › Vault*"),
        T(VaultDailyTool.ToolName, ToolsText.ObsidianTabTitle, SettingsField.ObsidianTools, "Opens a day's daily note, made from the vault's template when missing, and can append to it.", setup: "needs a vault in *Obsidian › Vault*"),
        T(VaultWriteTool.ToolName, ToolsText.ObsidianTabTitle, SettingsField.ObsidianTools, "Writes a note in the vault: creates, replaces, appends or prepends.", setup: "needs a vault in *Obsidian › Vault*"),
        T(VaultPropertiesTool.ToolName, ToolsText.ObsidianTabTitle, SettingsField.ObsidianTools, "Reads or changes a note's properties (its frontmatter).", setup: "needs a vault in *Obsidian › Vault*"),
        T(VaultMoveTool.ToolName, ToolsText.ObsidianTabTitle, SettingsField.ObsidianTools, "Renames or moves a note and rewrites every link that pointed at it.", setup: "needs a vault in *Obsidian › Vault*"),
        T(VaultDeleteTool.ToolName, ToolsText.ObsidianTabTitle, SettingsField.ObsidianTools, "Deletes a note or attachment where the vault sends deleted files, so it can be restored; in a private conversation *Private deletes* may ask or delete it for good.", needs: [SettingsField.ObsidianAllowDelete], setup: "needs a vault in *Obsidian › Vault*"),
        // SQL
        T(SqlConnectionsTool.ToolName, ToolsText.SqlTabTitle, SettingsField.SqlTools, "Lists the SQL Server connections the user has set up.", setup: Conn("sql.json", "sql")),
        T(SqlTablesTool.ToolName, ToolsText.SqlTabTitle, SettingsField.SqlTools, "Lists a SQL Server database's tables and views with their row counts.", setup: Conn("sql.json", "sql")),
        T(SqlColumnsTool.ToolName, ToolsText.SqlTabTitle, SettingsField.SqlTools, "Finds the columns of a SQL Server database whose name matches.", setup: Conn("sql.json", "sql")),
        T(SqlDescribeTool.ToolName, ToolsText.SqlTabTitle, SettingsField.SqlTools, "Describes one SQL Server table or view: columns, keys, joins and indexes.", setup: Conn("sql.json", "sql")),
        T(SqlRelationshipsTool.ToolName, ToolsText.SqlTabTitle, SettingsField.SqlTools, "Lists a SQL Server database's foreign keys as join paths.", setup: Conn("sql.json", "sql")),
        T(SqlIndexesTool.ToolName, ToolsText.SqlTabTitle, SettingsField.SqlTools, "Lists a SQL Server table's or database's indexes and how much each is used.", setup: Conn("sql.json", "sql")),
        T(SqlQueryTool.ToolName, ToolsText.SqlTabTitle, SettingsField.SqlTools, "Runs one read-only T-SQL SELECT and gives back the rows, or writes them all to an Excel, CSV or JSON file.", setup: Conn("sql.json", "sql")),
        T(SqlExplainTool.ToolName, ToolsText.SqlTabTitle, SettingsField.SqlTools, "Shows how SQL Server would run a SELECT (its estimated plan, missing-index hints), without running it.", setup: Conn("sql.json", "sql")),
        T(SqlProfileTool.ToolName, ToolsText.SqlTabTitle, SettingsField.SqlTools, "Profiles one SQL Server table or view in one answer: its rows and, per column, nulls, distinct values, min, max and most common values (a big table sampled).", setup: Conn("sql.json", "sql")),
        T(SqlExecuteTool.ToolName, ToolsText.SqlTabTitle, SettingsField.SqlTools, "Runs one statement that changes a SQL Server database.", headless: false, pane: true, needs: [SettingsField.SqlMode], setup: ExecuteSetup),
        // Oracle
        T(OracleConnectionsTool.ToolName, ToolsText.OracleTabTitle, SettingsField.OracleTools, "Lists the Oracle connections the user has set up.", setup: Conn("oracle.json", "oracle")),
        T(OracleTablesTool.ToolName, ToolsText.OracleTabTitle, SettingsField.OracleTools, "Lists an Oracle schema's tables and views with their row counts and comments.", setup: Conn("oracle.json", "oracle")),
        T(OracleColumnsTool.ToolName, ToolsText.OracleTabTitle, SettingsField.OracleTools, "Finds the columns whose name matches in an Oracle connection's schema or schemas.", setup: Conn("oracle.json", "oracle")),
        T(OracleDescribeTool.ToolName, ToolsText.OracleTabTitle, SettingsField.OracleTools, "Describes one Oracle table or view: columns, keys, joins, indexes, checks and triggers.", setup: Conn("oracle.json", "oracle")),
        T(OracleRelationshipsTool.ToolName, ToolsText.OracleTabTitle, SettingsField.OracleTools, "Lists the foreign keys of an Oracle connection's schema or schemas as join paths.", setup: Conn("oracle.json", "oracle")),
        T(OracleIndexesTool.ToolName, ToolsText.OracleTabTitle, SettingsField.OracleTools, "Lists the indexes of an Oracle table or of the connection's schema or schemas, and their recorded use.", setup: Conn("oracle.json", "oracle")),
        T(OracleQueryTool.ToolName, ToolsText.OracleTabTitle, SettingsField.OracleTools, "Runs one read-only Oracle SELECT and gives back the rows, or writes them all to an Excel, CSV or JSON file.", setup: Conn("oracle.json", "oracle")),
        T(OracleProfileTool.ToolName, ToolsText.OracleTabTitle, SettingsField.OracleTools, "Profiles one Oracle table or view in one answer: its rows and, per column, nulls, distinct values, min, max and most common values (a big table sampled).", setup: Conn("oracle.json", "oracle")),
        T(OracleExecuteTool.ToolName, ToolsText.OracleTabTitle, SettingsField.OracleTools, "Runs one statement that changes an Oracle database.", headless: false, pane: true, needs: [SettingsField.OracleMode], setup: ExecuteSetup),
        // MySQL
        T(MySqlConnectionsTool.ToolName, ToolsText.MySqlTabTitle, SettingsField.MySqlTools, "Lists the MySQL and MariaDB connections the user has set up.", setup: Conn("mysql.json", "mysql")),
        T(MySqlTablesTool.ToolName, ToolsText.MySqlTabTitle, SettingsField.MySqlTools, "Lists a MySQL database's tables and views with their row counts and comments.", setup: Conn("mysql.json", "mysql")),
        T(MySqlColumnsTool.ToolName, ToolsText.MySqlTabTitle, SettingsField.MySqlTools, "Finds the columns of a MySQL database whose name matches.", setup: Conn("mysql.json", "mysql")),
        T(MySqlDescribeTool.ToolName, ToolsText.MySqlTabTitle, SettingsField.MySqlTools, "Describes one MySQL table or view: columns, keys, joins, indexes, checks and triggers.", setup: Conn("mysql.json", "mysql")),
        T(MySqlRelationshipsTool.ToolName, ToolsText.MySqlTabTitle, SettingsField.MySqlTools, "Lists a MySQL database's foreign keys as join paths.", setup: Conn("mysql.json", "mysql")),
        T(MySqlIndexesTool.ToolName, ToolsText.MySqlTabTitle, SettingsField.MySqlTools, "Lists a MySQL table's or database's indexes and how much each is used.", setup: Conn("mysql.json", "mysql")),
        T(MySqlQueryTool.ToolName, ToolsText.MySqlTabTitle, SettingsField.MySqlTools, "Runs one read-only SELECT on a MySQL or MariaDB connection and gives back the rows, or writes them all to an Excel, CSV or JSON file.", setup: Conn("mysql.json", "mysql")),
        T(MySqlExplainTool.ToolName, ToolsText.MySqlTabTitle, SettingsField.MySqlTools, "Shows how MySQL or MariaDB would run a SELECT (its query plan), without running it (MySQL may compute a constant subquery while planning).", setup: Conn("mysql.json", "mysql")),
        T(MySqlProfileTool.ToolName, ToolsText.MySqlTabTitle, SettingsField.MySqlTools, "Profiles one MySQL or MariaDB table or view in one answer: its rows and, per column, nulls, distinct values, min, max and most common values (a big table's first rows).", setup: Conn("mysql.json", "mysql")),
        T(MySqlExecuteTool.ToolName, ToolsText.MySqlTabTitle, SettingsField.MySqlTools, "Runs one statement that changes a MySQL database.", headless: false, pane: true, needs: [SettingsField.MySqlMode], setup: ExecuteSetup),
        // SQLite
        T(SqliteDatabasesTool.ToolName, ToolsText.SqliteTabTitle, SettingsField.SqliteTools, "Lists the SQLite databases the user has named, and whether a database file in the working directory may be named by its path.", setup: SqliteSetup),
        T(SqliteTablesTool.ToolName, ToolsText.SqliteTabTitle, SettingsField.SqliteTools, "Lists a SQLite database's tables and views.", setup: SqliteSetup),
        T(SqliteDescribeTool.ToolName, ToolsText.SqliteTabTitle, SettingsField.SqliteTools, "Describes a SQLite table or view: columns, foreign keys, indexes and its CREATE statement.", setup: SqliteSetup),
        T(SqliteQueryTool.ToolName, ToolsText.SqliteTabTitle, SettingsField.SqliteTools, "Runs one read-only SELECT on a SQLite database and gives back the rows, or writes them all to an Excel, CSV or JSON file.", setup: SqliteSetup),
        T(SqliteExplainTool.ToolName, ToolsText.SqliteTabTitle, SettingsField.SqliteTools, "Shows how SQLite would run a SELECT (its query plan), without running it.", setup: SqliteSetup),
        T(SqliteProfileTool.ToolName, ToolsText.SqliteTabTitle, SettingsField.SqliteTools, "Profiles one SQLite table or view in one answer: its rows and, per column, nulls, distinct values, min, max and most common values (a big table's first rows).", setup: SqliteSetup),
        T(SqliteExecuteTool.ToolName, ToolsText.SqliteTabTitle, SettingsField.SqliteTools, "Runs one statement that changes a SQLite database.", headless: false, pane: true, needs: [SettingsField.SqliteMode],
            setup: "only the statement kinds *SQLite statements allowed* ticks; each new database file asks on the pane"),
        // DuckDB (2026-10-25)
        T(DuckDbDatabasesTool.ToolName, ToolsText.DuckDbTabTitle, SettingsField.DuckDbTools, "Lists the DuckDB databases the user has named, and whether DuckDB and data files in the working directory may be named by their paths.", setup: DuckDbSetup),
        T(DuckDbTablesTool.ToolName, ToolsText.DuckDbTabTitle, SettingsField.DuckDbTools, "Lists a DuckDB database's tables and views.", setup: DuckDbSetup),
        T(DuckDbDescribeTool.ToolName, ToolsText.DuckDbTabTitle, SettingsField.DuckDbTools, "Describes a DuckDB table or view: columns, keys, indexes and its CREATE statement.", setup: DuckDbSetup),
        T(DuckDbQueryTool.ToolName, ToolsText.DuckDbTabTitle, SettingsField.DuckDbTools, "Runs one read-only SELECT on a DuckDB database, or over CSV, Parquet and JSON files in the working directory, and gives back the rows, or writes them all to an Excel, CSV or JSON file.", setup: DuckDbSetup),
        T(DuckDbExplainTool.ToolName, ToolsText.DuckDbTabTitle, SettingsField.DuckDbTools, "Shows how DuckDB would run a read, data files included (its query plan), without running it.", setup: DuckDbSetup),
        T(DuckDbProfileTool.ToolName, ToolsText.DuckDbTabTitle, SettingsField.DuckDbTools, "Profiles one DuckDB table, view or CSV, Parquet or JSON file in one answer: its rows and, per column, nulls, distinct values, min, max and most common values (a big one sampled).", setup: DuckDbSetup),
        T(DuckDbExecuteTool.ToolName, ToolsText.DuckDbTabTitle, SettingsField.DuckDbTools, "Runs one statement that changes a DuckDB database.", headless: false, pane: true, needs: [SettingsField.DuckDbMode],
            setup: "only the statement kinds *DuckDB statements allowed* ticks; each new database file asks on the pane"),
        // PostgreSQL
        T(PostgresConnectionsTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Lists the PostgreSQL connections the user has set up.", setup: Conn("postgres.json", "postgres")),
        T(PostgresSchemasTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Lists a PostgreSQL database's schemas with their table counts and owners.", setup: Conn("postgres.json", "postgres")),
        T(PostgresTablesTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Lists a PostgreSQL database's tables and views with their row counts and comments.", setup: Conn("postgres.json", "postgres")),
        T(PostgresColumnsTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Finds the columns of a PostgreSQL database whose name matches.", setup: Conn("postgres.json", "postgres")),
        T(PostgresDescribeTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Describes a PostgreSQL table or view: columns, foreign keys, indexes and checks.", setup: Conn("postgres.json", "postgres")),
        T(PostgresRelationshipsTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Lists a PostgreSQL schema's foreign keys as join paths.", setup: Conn("postgres.json", "postgres")),
        T(PostgresIndexesTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Lists a PostgreSQL schema's or table's indexes and how often each was scanned.", setup: Conn("postgres.json", "postgres")),
        T(PostgresQueryTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Runs one read-only SELECT on a PostgreSQL connection and gives back the rows, or writes them all to an Excel, CSV or JSON file.", setup: Conn("postgres.json", "postgres")),
        T(PostgresExplainTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Shows how PostgreSQL would run a SELECT (its query plan), without running it.", setup: Conn("postgres.json", "postgres")),
        T(PostgresProfileTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Profiles one PostgreSQL table or view in one answer: its rows and, per column, nulls, distinct values, min, max and most common values (a big table sampled).", setup: Conn("postgres.json", "postgres")),
        T(PostgresExecuteTool.ToolName, ToolsText.PostgresTabTitle, SettingsField.PostgresTools, "Runs one statement that changes a PostgreSQL database.", headless: false, pane: true, needs: [SettingsField.PostgresMode], setup: ExecuteSetup),
        // UNC
        T(UncSharesTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Lists the network shares and outside folders the user has set up for the UNC tools.", setup: UncSetup),
        T(UncSearchTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Searches the text files on one of the user's shares for a word or phrase.", setup: UncSetup),
        T(UncInfoTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Tells about a file or folder on one of the user's shares: size, times, lines, counts.", setup: UncSetup),
        T(UncReadTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Reads a text file on one of the user's shares, whole or a range of lines.", setup: UncSetup),
        T(UncFetchTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Copies a file or folder from a share into the working directory.", needs: [SettingsField.FileTools], setup: UncSetup),
        T(UncWriteTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Writes a text file on one of the user's read-write shares.", needs: [SettingsField.UncWrites], setup: UncWriteSetup),
        T(UncPatchTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Changes part of a text file on a read-write share by replacing an exact piece of its text, one or several pieces at once.", needs: [SettingsField.UncWrites], setup: UncWriteSetup),
        T(UncCreateDirectoryTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Makes a folder, and any missing parents, on a read-write share.", needs: [SettingsField.UncWrites], setup: UncWriteSetup),
        T(UncMoveTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Moves or renames a file or folder within a read-write share.", needs: [SettingsField.UncWrites], setup: UncWriteSetup),
        T(UncCopyTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Copies a file or folder within a read-write share.", needs: [SettingsField.UncWrites], setup: UncWriteSetup),
        T(UncDeleteTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Deletes a file or folder, with everything in it, on a read-write share.", needs: [SettingsField.UncWrites], setup: UncWriteSetup),
        T(UncPutTool.ToolName, ToolsText.UncTabTitle, SettingsField.UncTools, "Copies a file or folder from the working directory onto a read-write share.", needs: [SettingsField.UncWrites, SettingsField.FileTools], setup: UncWriteSetup),
        // Docker
        T(DockerContainersTool.ToolName, ToolsText.DockerTabTitle, SettingsField.DockerTools, "Lists the Docker containers on this machine with their state, health, image and ports."),
        T(DockerLogsTool.ToolName, ToolsText.DockerTabTitle, SettingsField.DockerTools, "Reads a Docker container's recent log lines."),
        T(DockerInspectTool.ToolName, ToolsText.DockerTabTitle, SettingsField.DockerTools, "Shows one Docker container in detail, with every environment value hidden."),
        T(DockerStatsTool.ToolName, ToolsText.DockerTabTitle, SettingsField.DockerTools, "Shows the CPU, memory, network and disk use of one running container, or of all of them."),
        T(DockerResourcesTool.ToolName, ToolsText.DockerTabTitle, SettingsField.DockerTools, "Lists Docker images, volumes or networks, or the disk space Docker takes."),
        T(DockerComposeTool.ToolName, ToolsText.DockerTabTitle, SettingsField.DockerTools, "Lists the Docker Compose projects on this machine with their folders and services."),
        T(DockerLifecycleTool.ToolName, ToolsText.DockerTabTitle, SettingsField.DockerTools, "Starts, stops, restarts, pauses or unpauses a container or a compose project.", needs: [SettingsField.DockerWrites], setup: DockerWriteSetup),
        T(DockerPullTool.ToolName, ToolsText.DockerTabTitle, SettingsField.DockerTools, "Pulls a public Docker image from its registry. Shows in /downloads, where ✕ stops waiting for it.", needs: [SettingsField.DockerWrites], setup: DockerWriteSetup),
        T(DockerRemoveTool.ToolName, ToolsText.DockerTabTitle, SettingsField.DockerTools, "Removes one Docker container, image or volume for good.", needs: [SettingsField.DockerWrites], setup: DockerWriteSetup),
        T(DockerPruneTool.ToolName, ToolsText.DockerTabTitle, SettingsField.DockerTools, "Removes every unused Docker thing of one kind, such as stopped containers or the build cache.", needs: [SettingsField.DockerWrites], setup: DockerWriteSetup),
        // EventLog
        T(EventLogLogsTool.ToolName, ToolsText.EventLogTabTitle, SettingsField.EventLogTools, "Lists the computers whose event logs can be read, a computer's logs, and the log files in the working directory.", setup: EventLogSetup),
        T(EventLogSearchTool.ToolName, ToolsText.EventLogTabTitle, SettingsField.EventLogTools, "Searches an event log, newest first, by level, event id, provider, time, a field or text.", setup: EventLogSetup),
        T(EventLogSummaryTool.ToolName, ToolsText.EventLogTabTitle, SettingsField.EventLogTools, "Counts an event log's events since a time by provider and event id, with a sample message of each.", setup: EventLogSetup),
        T(EventLogEventTool.ToolName, ToolsText.EventLogTabTitle, SettingsField.EventLogTools, "Reads one event in full by its record number.", setup: EventLogSetup),
        // Network
        T(NetDnsTool.ToolName, ToolsText.NetworkMenuTitle, SettingsField.NetworkTools, "Looks up a DNS name: its addresses, mail servers, text records, name servers and other records.", setup: NetworkSetup),
        T(NetPingTool.ToolName, ToolsText.NetworkMenuTitle, SettingsField.NetworkTools, "Pings one host: whether it answers, the loss and the round-trip times.", setup: NetworkSetup + "; needs a way to send a ping here"),
        T(NetTraceTool.ToolName, ToolsText.NetworkMenuTitle, SettingsField.NetworkTools, "Traces the route to one host: each router on the way and its round-trip time.", setup: NetworkSetup + "; needs a way to trace a route here"),
        T(NetPortTool.ToolName, ToolsText.NetworkMenuTitle, SettingsField.NetworkTools, "Checks whether TCP ports on one host are open, refused or silent.", setup: NetworkSetup),
        T(NetTlsTool.ToolName, ToolsText.NetworkMenuTitle, SettingsField.NetworkTools, "Connects to a TLS service and reports its protocol, cipher and certificate.", setup: NetworkSetup),
        T(NetHttpTool.ToolName, ToolsText.NetworkMenuTitle, SettingsField.NetworkTools, "Checks whether a web address answers: its status, each redirect with its time, the HTTP version and a few headers; never reads the page.", setup: NetworkSetup),
        // Services (Windows only)
        T(ServiceListTool.ToolName, ToolsText.ServicesMenuTitle, SettingsField.ServiceTools, "Lists the Windows services on a computer with their states.", setup: ServiceSetup),
        T(ServiceInfoTool.ToolName, ToolsText.ServicesMenuTitle, SettingsField.ServiceTools, "Reads one Windows service in full: state, start type, account, program, recovery and dependencies.", setup: ServiceSetup),
        T(ServiceControlTool.ToolName, ToolsText.ServicesMenuTitle, SettingsField.ServiceTools, "Starts, stops or restarts a Windows service, as the computer's agreed actions allow.", headless: false, pane: true, needs: [SettingsField.ServiceWrites], setup: ServiceWriteSetup),
        T(ServiceStartTypeTool.ToolName, ToolsText.ServicesMenuTitle, SettingsField.ServiceTools, "Changes how a Windows service starts: automatic, delayed, manual or disabled.", headless: false, pane: true, needs: [SettingsField.ServiceWrites], setup: ServiceWriteSetup),
        // Tasks (Windows only)
        T(TaskListTool.ToolName, ToolsText.TasksMenuTitle, SettingsField.TaskTools, "Lists the scheduled tasks on a computer with their states and runs.", setup: TaskSetup),
        T(TaskInfoTool.ToolName, ToolsText.TasksMenuTitle, SettingsField.TaskTools, "Reads one scheduled task in full: its triggers in words, what it runs, who it runs as, its last result.", setup: TaskSetup),
        T(TaskControlTool.ToolName, ToolsText.TasksMenuTitle, SettingsField.TaskTools, "Runs, ends, enables or disables a scheduled task, as the computer's agreed actions allow.", headless: false, pane: true, needs: [SettingsField.TaskWrites], setup: TaskWriteSetup),
        // Directory
        T(AdUserTool.ToolName, ToolsText.DirectoryMenuTitle, SettingsField.DirectoryTools, "Reads an Active Directory user: enabled, locked, password expiry, last sign-in, groups, manager and OU; a name it doesn't know lists close matches.", setup: DirectorySetup),
        T(AdGroupTool.ToolName, ToolsText.DirectoryMenuTitle, SettingsField.DirectoryTools, "Lists an Active Directory group's members, direct or nested, and the groups it is in.", setup: DirectorySetup + "; a list's `to` writes a CSV only with *File tools* on and not in plan mode"),
        T(AdMemberOfTool.ToolName, ToolsText.DirectoryMenuTitle, SettingsField.DirectoryTools, "Lists every group an Active Directory account is in, direct or nested at any depth, with the group each comes through; with `compare`, the groups only it, only another account, or both are in.", setup: DirectorySetup + "; a list's `to` writes a CSV only with *File tools* on and not in plan mode"),
        T(AdComputerTool.ToolName, ToolsText.DirectoryMenuTitle, SettingsField.DirectoryTools, "Reads an Active Directory computer or service account: its system, state, last sign-in, OU and groups.", setup: DirectorySetup),
        T(AdFindTool.ToolName, ToolsText.DirectoryMenuTitle, SettingsField.DirectoryTools, "Finds Active Directory objects by the start of a name, by a field, or by a state such as locked, disabled or stale.", setup: DirectorySetup + "; a list's `to` writes a CSV only with *File tools* on and not in plan mode"),
        T(AdOuTool.ToolName, ToolsText.DirectoryMenuTitle, SettingsField.DirectoryTools, "Lists Active Directory's OUs as a tree, or one OU's owner, linked GPOs and the objects in it.", setup: DirectorySetup),
        T(AdDomainTool.ToolName, ToolsText.DirectoryMenuTitle, SettingsField.DirectoryTools, "Reads an Active Directory domain: its controllers, levels, password and lockout policy, and its role holders.", setup: DirectorySetup),
        // ComfyUI
        T(GenerateImageTool.ToolName, ToolsText.ComfyTabTitle, SettingsField.ComfyTools, "Makes pictures on the user's ComfyUI server from one of their workflows.", setup: "needs *ComfyUI › URL* and a workflow ticked in *ComfyUI › Workflows*"),
        // Home Assistant
        T(HaOverviewTool.ToolName, ToolsText.HomeAssistantGroupTitle, SettingsField.HomeAssistantTools, "Gives Home Assistant at a glance: lights on by room, media players, temperatures, motion, batteries and lists.", setup: HaSetup),
        T(HaStatesTool.ToolName, ToolsText.HomeAssistantGroupTitle, SettingsField.HomeAssistantTools, "Lists Home Assistant entities with their ids and states, narrowed by name, domain or room.", setup: HaSetup),
        T(HaHistoryTool.ToolName, ToolsText.HomeAssistantGroupTitle, SettingsField.HomeAssistantTools, "Shows a Home Assistant entity's state changes over the last hours.", setup: HaSetup),
        T(HaCameraTool.ToolName, ToolsText.HomeAssistantGroupTitle, SettingsField.HomeAssistantTools, "Fetches a Home Assistant camera's still for the model, kept in home-cameras under the profile's images folder.", setup: HaSetup),
        T(HaLightsTool.ToolName, ToolsText.HomeAssistantGroupTitle, SettingsField.HomeAssistantTools, "Turns Home Assistant lights on or off by room, name or id, with brightness or a color.", setup: HaSetup),
        T(HaSceneTool.ToolName, ToolsText.HomeAssistantGroupTitle, SettingsField.HomeAssistantTools, "Activates a Home Assistant scene by name.", setup: HaSetup),
        T(HaMediaTool.ToolName, ToolsText.HomeAssistantGroupTitle, SettingsField.HomeAssistantTools, "Controls a Home Assistant media player: power, volume, mute, source, play, pause, skip.", setup: HaSetup),
        T(HaTodoTool.ToolName, ToolsText.HomeAssistantGroupTitle, SettingsField.HomeAssistantTools, "Reads and edits a Home Assistant to-do list.", setup: HaSetup),
        T(HaCallServiceTool.ToolName, ToolsText.HomeAssistantGroupTitle, SettingsField.HomeAssistantTools, "Calls any Home Assistant service the other ha_ tools do not cover.", setup: HaSetup),
        T(HaAssistTool.ToolName, ToolsText.HomeAssistantGroupTitle, SettingsField.HomeAssistantTools, "Hands one plain sentence to Home Assistant's own Assist agent.", setup: HaSetup),
        // Print
        T(ListPrintersTool.ToolName, ToolsText.PrintTabTitle, SettingsField.PrintTools, "Lists the printers installed on the user's computer, marking the default."),
        T(PrintFileTool.ToolName, ToolsText.PrintTabTitle, SettingsField.PrintTools, "Prints a file from the working directory, or one in the profile's images or downloads folder by its full path, on the user's printer.", setup: PrintSetup),
        // Camera
        T(CameraCaptureTool.ToolName, ToolsText.CameraTabTitle, SettingsField.CameraTools, "Asks the user for a photo from their camera and shows it to the model.", headless: false, pane: true, setup: PictureSetup("a camera")),
        // Screen
        T(ScreenCaptureTool.ToolName, ToolsText.ScreenTabTitle, SettingsField.ScreenTools, "Takes a screenshot of a monitor, every monitor or one window and shows it to the model.", headless: false, pane: true, setup: PictureSetup("screen capture support")),
        T(ScreenListTool.ToolName, ToolsText.ScreenTabTitle, SettingsField.ScreenTools, "Lists the monitors and the windows on the screen, with the target that names each.", headless: false, pane: true, setup: PictureSetup("screen capture support")),
        // YouTube
        T(YouTubeSearchTool.ToolName, ToolsText.YouTubeTabTitle, SettingsField.YouTubeTools, "Searches YouTube for videos, playlists or channels: with a *YouTube › API key* through YouTube's API, without one by reading YouTube's results page."),
        T(YouTubePlaylistTool.ToolName, ToolsText.YouTubeTabTitle, SettingsField.YouTubeTools, "Lists a public YouTube playlist's videos.", setup: "needs a *YouTube › API key*"),
        T(YouTubePlayTool.ToolName, ToolsText.YouTubeTabTitle, SettingsField.YouTubeTools, "Plays a YouTube video where *YouTube › Open links in* says.", headless: false, setup: VideoSetup),
        T(YouTubeControlTool.ToolName, ToolsText.YouTubeTabTitle, SettingsField.YouTubeTools, "Controls the video playing: play, pause, seek to a time or a chapter, volume, mute, the playlist, or close the player.", headless: false, setup: VideoSetup),
        T(YouTubeStatusTool.ToolName, ToolsText.YouTubeTabTitle, SettingsField.YouTubeTools, "Tells what the video player is playing, where it is, its volume and a YouTube video's chapters.", headless: false, setup: VideoSetup),
        T(YouTubeSavedTool.ToolName, ToolsText.YouTubeTabTitle, SettingsField.YouTubeTools, "Lists the user's saved YouTube videos and playlists and where each was left."),
        T(YouTubeSaveTool.ToolName, ToolsText.YouTubeTabTitle, SettingsField.YouTubeTools, "Adds a YouTube video or playlist to the user's saved videos, or removes one."),
        // Hugging Face (2026-12-05): the group's two-word title, not the tab's one word; no key needed.
        T(HfSearchTool.ToolName, ToolsText.HuggingFaceGroupTitle, SettingsField.HuggingFaceTools, "Searches Hugging Face for models: their sizes, capabilities and downloads."),
        T(HfRepoTool.ToolName, ToolsText.HuggingFaceGroupTitle, SettingsField.HuggingFaceTools, "Lists one repo's quants with sizes, fit, context and license."),
        T(HfCardTool.ToolName, ToolsText.HuggingFaceGroupTitle, SettingsField.HuggingFaceTools, "Reads a repo's model card, or its base model's."),
        // Shopping
        T(ShoppingListTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Shows the user's shopping list, grouped by aisle in the order the store is walked."),
        T(ShoppingAddTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Adds items to the user's shopping list."),
        T(ShoppingCheckTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Ticks lines of the shopping list as bought, or unticks them."),
        T(ShoppingRemoveTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Removes lines from the shopping list."),
        T(ShoppingClearTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Removes the ticked lines from the shopping list, or the whole list once the user agrees."),
        T(ShoppingLocateTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Finds where a product is at a store, and why."),
        T(ShoppingPlaceTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Records where a product, brand or category is at a store."),
        T(ShoppingStoresTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Lists the stores the shopping list knows and shows one store's layout."),
        T(ShoppingLayoutTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Changes the stores and their layouts: stores, sections, aisles and the walking order."),
        T(ShoppingRecentTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Lists what the user bought before and is not on the list now, the most often first."),
        T(ShoppingReferenceTool.ToolName, ToolsText.ShoppingMenuTitle, SettingsField.ShoppingTools, "Looks in a store's reference documents, such as a store guide or a floor map."),
        // Monitors (Windows only)
        T(MonitorListTool.ToolName, ToolsText.MonitorsMenuTitle, SettingsField.MonitorTools, "Lists the user's monitors: name, connector, mode, input and the layout.", headless: false, pane: true),
        T(MonitorInputTool.ToolName, ToolsText.MonitorsMenuTitle, SettingsField.MonitorTools, "Switches a monitor's input, after asking the user.", headless: false, pane: true),
        T(MonitorLayoutTool.ToolName, ToolsText.MonitorsMenuTitle, SettingsField.MonitorTools, "Changes the monitors' layout (extend, duplicate, one monitor, primary), after asking the user.", headless: false, pane: true),
        T(MonitorSetupTool.ToolName, ToolsText.MonitorsMenuTitle, SettingsField.MonitorTools, "Lists the user's saved monitor setups, or applies one (layout and inputs), after asking the user.", headless: false, pane: true),
        // Advisors
        T(NeonAdvisorTool.ToolName, ToolsText.AdvisorsGroupTitle, SettingsField.Advisors, "Asks one of the user's advisors, another profile with its own model, for its view.", setup: AdvisorSetup),
        // Web
        T(WebSearchTool.ToolName, WebGroup, SettingsField.WebTools, "Searches the web and gives back the top results, from the past day, week, month or year if asked."),
        T(WebFetchTool.ToolName, WebGroup, SettingsField.WebTools, "Fetches a web page and gives back its readable text as Markdown, a part at a time, or its headings, or the passages holding given words. A file it downloads goes to `downloads`."),
        T(OpenUrlTool.ToolName, WebGroup, SettingsField.WebTools, "Opens a web page in the user's browser on their screen; under *Web › Browser open* `browser-control`, in the Browser window for the browser_ tools."),
        // The driven Browser window (2026-12-09, the twinkling-stream plan's Item #1)
        T(BrowserReadTool.ToolName, WebGroup, SettingsField.WebTools, "Reads the page in the Browser window: its numbered elements in view, or its text.", headless: false, pane: true, needs: [SettingsField.WebOpenLinksIn], setup: BrowserControlSetup),
        T(BrowserScreenshotTool.ToolName, WebGroup, SettingsField.WebTools, "Takes a picture of the page in the Browser window.", headless: false, pane: true, needs: [SettingsField.WebOpenLinksIn], setup: BrowserControlSetup),
        T(BrowserClickTool.ToolName, WebGroup, SettingsField.WebTools, "Clicks an element or a point of the page in the Browser window; the first act on a site asks. A file it downloads is saved in the profile's `downloads` folder.", headless: false, pane: true, needs: [SettingsField.WebOpenLinksIn], setup: BrowserControlSetup),
        T(BrowserTypeTool.ToolName, WebGroup, SettingsField.WebTools, "Types into a field of the page in the Browser window; a password or card field asks every time.", headless: false, pane: true, needs: [SettingsField.WebOpenLinksIn], setup: BrowserControlSetup),
        T(BrowserKeyTool.ToolName, WebGroup, SettingsField.WebTools, "Presses a key (Enter, Escape, Tab, the arrows…) in the page in the Browser window.", headless: false, pane: true, needs: [SettingsField.WebOpenLinksIn], setup: BrowserControlSetup),
        T(BrowserScrollTool.ToolName, WebGroup, SettingsField.WebTools, "Scrolls the page in the Browser window, or brings an element into view.", headless: false, pane: true, needs: [SettingsField.WebOpenLinksIn], setup: BrowserControlSetup),
        T(BrowserBackTool.ToolName, WebGroup, SettingsField.WebTools, "Goes back one page in the Browser window.", headless: false, pane: true, needs: [SettingsField.WebOpenLinksIn], setup: BrowserControlSetup),
        T(BrowserLogTool.ToolName, WebGroup, SettingsField.WebTools, "Shows the errors of the page in the Browser window, or the requests it made.", headless: false, pane: true, needs: [SettingsField.WebOpenLinksIn], setup: BrowserControlSetup),
        T(BrowserResponseTool.ToolName, WebGroup, SettingsField.WebTools, "Reads the text one of the page's requests got back (Windows only).", headless: false, pane: true, needs: [SettingsField.WebOpenLinksIn], setup: BrowserControlSetup),
        T(BrowserFetchTool.ToolName, WebGroup, SettingsField.WebTools, "Reads one address of the page's own site, signed in as the user is there; the first on a site asks.", headless: false, pane: true, needs: [SettingsField.WebOpenLinksIn], setup: BrowserControlSetup),
        T(WebLinksTool.ToolName, WebGroup, SettingsField.WebTools, "Lists the user's saved web links."),
        T(WebSaveLinkTool.ToolName, WebGroup, SettingsField.WebTools, "Saves, removes or renames one of the user's saved web links."),
        T(DownloadFileTool.ToolName, WebGroup, SettingsField.WebTools, "Downloads a file from the web into the working directory, unread and unopened, checked against a SHA-256 or SHA-512 when one is given. Shows in /downloads, where ✕ cancels it.", needs: [SettingsField.FileTools]),
        // Memory
        T(SaveMemoryTool.ToolName, MemoryGroup, SettingsField.MemoryMode, "Saves one lasting fact about the user, known in every later session; `here` keeps a fact about the project to the working folder.", needs: [SettingsField.MemoryMode], setup: "only while *Memory mode* is read-write"),
        T(RecallMemoryTool.ToolName, MemoryGroup, SettingsField.MemoryMode, "Gives back the facts saved for everywhere and for the working folder, oldest first."),
        // Skills
        T(LoadSkillTool.ToolName, SkillsGroup, SettingsField.AgentSkills, "Loads a skill's full instructions by name.", setup: "needs a skill installed or a trusted project skill (`/skills`)"),
        T(SkillEditorTool.ToolName, SkillsGroup, SettingsField.AgentSkills, "Creates or updates a skill: a named folder of instructions kept for later sessions. `from_command` makes one from a custom command, the command kept."),
        // Commands (2026-12-13)
        T(CommandEditorTool.ToolName, CommandsGroup, SettingsField.CommandEditor, "Writes your custom commands (a new one, its body or arguments, or one made from a skill), asking you to keep, view or discard each write.", headless: false, pane: true, setup: "never in a private conversation"),
        // Sessions
        T(SessionManagerTool.ToolName, SessionsGroup, SettingsField.SessionTool, "Finds and reads the user's earlier conversations in this profile."),
        // MCP (2026-11-21, feature idea #33): the one built-in MCP tool; the servers' own tools are answered by McpAnswer
        T(Mcp.McpReadTool.ToolName, McpGroup, SettingsField.McpServers, "Lists and reads the resources a connected MCP server publishes, and follows resource links in its tools' results.", setup: "needs a connected server that offers resources; a read asks for a server whose `ask` is `always`"),
        // Questions
        T(AskUserTool.ToolName, QuestionsGroup, SettingsField.AskUser, "Asks the user questions on screen, a choice or free text, and waits for the answers.", headless: false, pane: true),
        // The passes' own
        T(PresentPlanTool.ToolName, PlanGroup, null, "Presents a plan for the user's approval and saves it in the working folder's `.neon` folder.", setup: "only while planning, under `/plan`"),
        T(PresentAuditTool.ToolName, AuditGroup, null, "Records a code audit pass's findings in the audit's report.", setup: "only during a `/code audit` pass"),
        T(FinishStepTool.ToolName, RalphGroup, null, "Reports a Ralph loop pass's step as done, blocked or split.", setup: "only during a Ralph loop pass, under `/plan ralph`"),
        T(PresentProjectNotesTool.ToolName, ProjectGroup, null, "Shows a draft of the working folder's `NEON.md` for the user to write, revise or cancel.", headless: false, pane: true, setup: "only during `/code init`"),
    ];

    private const string SqliteSetup = "needs a database in `sqlite.json` offered on `/tools sqlite`, or *SQLite sandbox files* on";
    private const string DuckDbSetup = "needs a database in `duckdb.json` offered on `/tools duckdb`, or *DuckDB sandbox files* on";
    private const string UncSetup = "needs a share in `unc.json`, offered on `/tools unc`";
    private const string UncWriteSetup = "only on a share whose entry says `\"access\": \"readwrite\"`";
    private const string DockerWriteSetup = "each change asks on the pane; a headless run refuses every one unless it has --allow docker";
    private const string EventLogSetup = "reads the computers offered in *EventLog › Computers*; with none offered, only log files in the working directory";
    private const string NetworkSetup = "each host is judged by *Network tools reach* and the host lists, within a scan budget each turn";
    private const string ServiceSetup = "reads the computers offered in *Services › Computers*";
    private const string ServiceWriteSetup = "needs an offered computer with `\"access\": \"readwrite\"` whose control list allows the action; each change asks on the pane";
    private const string TaskSetup = "reads the computers offered in *Tasks › Computers*";
    private const string TaskWriteSetup = "needs an offered computer with `\"access\": \"readwrite\"` whose control list allows the action; each change asks on the pane";
    private const string DirectorySetup = "needs a domain offered in *Directory › Domains*: one in `ad.json`, or `current` where this computer is joined to one";
    private const string HaSetup = "needs *HomeAssistant › URL* and *HomeAssistant › API key*; an asked call waits on the pane; a headless run refuses an asked call unless it has --allow ha";

    // The headless --allow pointers (2026-11-20, the mcp-ask review's #57), in DockerWriteSetup's shape.
    private const string PrintSetup = "asks under *Print › Policy* ask; a headless run refuses it unless it has --allow print";
    private const string AdvisorSetup = "needs a profile in *Advisor list* that's on (`/advisor list`), or one from a template: `/advisor new <template>`; with *Advisors › Confirm* on, a headless run refuses it unless it has --allow advisor";
    private const string VideoSetup = "needs a video player here";

    private static string Conn(string file, string word) => string.Format(System.Globalization.CultureInfo.InvariantCulture, ConnectionSetup, file, word);

    private static string PictureSetup(string device) => $"needs {device} and a model that reads pictures; it asks on the pane";

    /// <summary>The browser_ tools' setup note (2026-12-09, Item #1).</summary>
    private const string BrowserControlSetup = "under *Web › Browser open* `browser-control`, with the Browser window (Windows, or macOS 14 or later)";

    private static ToolHelp T(string name, string group, SettingsField? @switch, string does, bool headless = true, bool pane = false, IReadOnlyList<SettingsField>? needs = null, string? setup = null) =>
        new(name, group, @switch, does, headless, pane, needs ?? None, setup);

    private static readonly Lazy<IReadOnlyList<ToolHelp>> s_windows = new(() => All.Where(e => ToolsText.MenuHere(e.Group, windows: true)).ToList());
    private static readonly Lazy<IReadOnlyList<ToolHelp>> s_elsewhere = new(() => All.Where(e => ToolsText.MenuHere(e.Group, windows: false) && e.Name != BrowserResponseTool.ToolName).ToList());

    /// <summary>The entries a system knows: every one on Windows, all but the Windows-only groups' elsewhere (2026-10-25, G102). Built once each.</summary>
    public static IReadOnlyList<ToolHelp> Entries(bool windows) => windows ? s_windows.Value : s_elsewhere.Value;

    /// <summary><see cref="Entries"/>, under the name the plan gives it.</summary>
    public static IReadOnlyList<ToolHelp> EntriesFor(bool windows) => Entries(windows);

    /// <summary>The entry named <paramref name="name"/> on a system, any case; null for none.</summary>
    public static ToolHelp? Find(string name, bool windows) =>
        Entries(windows).FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The groups in the order <c>/tools</c> › Offered shows them (A to Z, any case), the pass-only groups last, each with its tools.</summary>
    public static IReadOnlyList<(string Group, IReadOnlyList<ToolHelp> Tools)> Groups(bool windows)
    {
        var groups = Entries(windows).GroupBy(e => e.Group, StringComparer.Ordinal).Select(g => (Group: g.Key, Tools: (IReadOnlyList<ToolHelp>)g.ToList())).ToList();
        return groups.Where(g => !PassGroups.Contains(g.Group)).OrderBy(g => g.Group, StringComparer.OrdinalIgnoreCase)
            .Concat(PassGroups.SelectMany(p => groups.Where(g => g.Group == p))).ToList();
    }

    /// <summary>The group a switch offers, on a system; null for a field that switches no group of the catalog.</summary>
    public static (string Group, IReadOnlyList<ToolHelp> Tools)? GroupOfSwitch(SettingsField field, bool windows)
    {
        foreach (var group in Groups(windows))
        {
            if (group.Tools[0].Switch == field)
            {
                return group;
            }
        }

        return null;
    }

    /// <summary>
    /// The group <paramref name="words"/> names (lower case, a question's words): "camera tools", "shell tool" — the group's label or its
    /// switch's name less "tools", followed by "tool(s)"; with <paramref name="bare"/> (<c>kind: tool</c>) the label or stem alone too.
    /// </summary>
    public static (string Group, IReadOnlyList<ToolHelp> Tools)? GroupNamed(IReadOnlyList<string> words, bool bare, bool windows)
    {
        ArgumentNullException.ThrowIfNull(words);
        string joined = " " + string.Join(' ', words) + " ";
        foreach (var group in Groups(windows))
        {
            foreach (string stem in Stems(group))
            {
                if (joined.Contains(" " + stem + " tools ", StringComparison.Ordinal) || joined.Contains(" " + stem + " tool ", StringComparison.Ordinal)
                    || (bare && string.Equals(joined.Trim(), stem, StringComparison.Ordinal)))
                {
                    return group;
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> Stems((string Group, IReadOnlyList<ToolHelp> Tools) group)
    {
        yield return group.Group.ToLowerInvariant();
        if (group.Tools[0].Switch is { } field)
        {
            string name = SettingsMenu.FieldName(field).ToLowerInvariant();
            foreach (string tail in (string[])[" tools", " tool"])
            {
                if (name.EndsWith(tail, StringComparison.Ordinal))
                {
                    yield return name[..^tail.Length];
                }
            }
        }
    }

    /// <summary>One tool in full (<see cref="HelpText.Tool"/>), the live line last when <paramref name="live"/> is given.</summary>
    public static string Answer(ToolHelp entry, HelpLive? live, bool windows, bool mac)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string? needs = entry.Needs.Count == 0 ? null : string.Join("; ", entry.Needs.Select(n => NeedText(n, windows)));
        string? macLine = mac && HelpMac.Tools.TryGetValue(entry.Name, out var line) ? line : null;
        return HelpText.Tool(entry.Name, entry.Does, entry.Group, SwitchText(entry, windows),
            PlanTools.Allowed(entry.Name) ? HelpText.PlanOffered : PlanTools.ReadForms.Contains(entry.Name) ? HelpText.PlanListOnly : HelpText.PlanNotOffered, entry.Headless, entry.NeedsPane, needs, entry.Setup, macLine, live?.Line(entry));
    }

    /// <summary>A group: its switch and live line, then each tool with what it does.</summary>
    public static string GroupAnswer((string Group, IReadOnlyList<ToolHelp> Tools) group, HelpLive? live, bool windows)
    {
        var first = group.Tools[0];
        var sb = new System.Text.StringBuilder(HelpText.ToolGroupHeading(group.Group));
        if (SwitchText(first, windows) is { } switchLine)
        {
            sb.Append("\n  Switch: ").Append(switchLine);
        }
        else if (first.Setup is not null)
        {
            sb.Append("\n  Offered: ").Append(first.Setup);
        }

        if (live is not null)
        {
            sb.Append("\n  ").Append(live.GroupLine(first.Switch, group.Tools));
        }

        foreach (var tool in group.Tools)
        {
            sb.Append("\n- `").Append(tool.Name).Append("`: ").Append(tool.Does);
        }

        return sb.ToString();
    }

    /// <summary>Every group on a line of its own, its switch named, the live line after it when given, then the MCP line (<c>kind: tool</c>, no query).</summary>
    public static string List(HelpLive? live, bool windows)
    {
        var sb = new System.Text.StringBuilder(HelpText.ToolListHeading);
        foreach (var group in Groups(windows))
        {
            var first = group.Tools[0];
            sb.Append("\n- ").Append(group.Group);
            if (first.Switch is { } field)
            {
                sb.Append(" (").Append(SettingsMenu.QualifiedName(field)).Append(')');
            }

            sb.Append(": ").Append(string.Join(", ", group.Tools.Select(t => $"`{t.Name}`")));
            if (live is not null)
            {
                sb.Append(" — ").Append(live.GroupLine(first.Switch, group.Tools));
            }
        }

        return sb.Append('\n').Append(HelpText.ToolListMcpLine).ToString();
    }

    /// <summary>What a group switch's setting answer adds: its tools, and the group's live line when given; null for a field that switches no group.</summary>
    public static string? SwitchTools(SettingsField field, HelpLive? live, bool windows)
    {
        if (GroupOfSwitch(field, windows) is not { } group)
        {
            return null;
        }

        string tools = HelpText.ToolsLine(group.Tools.Select(t => t.Name));
        return live is null ? tools : tools + "\n  " + live.GroupLine(field, group.Tools);
    }

    /// <summary>
    /// An MCP tool by its whole name (2026-10-25): with a session, the server it belongs to and that server's state; without one (the
    /// advisors' copy), the generic facts, naming no server. Never the server's own description or detail.
    /// </summary>
    public static string McpAnswer(string name, HelpLive? live)
    {
        var found = live?.Mcp?.Invoke(name);
        var row = HelpLocation.Of(SettingsField.McpServers);
        string switchLine = HelpText.SwitchLine(row.Label, row.Path, Offers(SettingsField.McpServers, new AppSettingsData()) == true, toolStartsOff: false);
        return HelpText.McpTool(name, found?.Server, switchLine, live?.McpLine(name, found));
    }

    /// <summary>Whether <paramref name="name"/> reads as an MCP tool's name: letters, digits, <c>_</c> and <c>-</c>, two underscores inside.</summary>
    public static bool LooksLikeMcpName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int at = name.IndexOf("__", StringComparison.Ordinal);
        return at > 0 && at < name.Length - 2 && name.Length <= Mcp.McpToolName.MaxLength && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    }

    private static string? SwitchText(ToolHelp entry, bool windows)
    {
        if (entry.Switch is not { } field || HelpLocation.Of(field, windows) is not { } row)
        {
            return null;
        }

        return HelpText.SwitchLine(row.Label, row.Path, Offers(field, new AppSettingsData()) == true, StartsOff(entry));
    }

    private static string NeedText(SettingsField field, bool windows)
    {
        string label = SettingsMenu.FieldName(field);
        string state = field switch
        {
            SettingsField.MemoryMode or SettingsField.SqlMode or SettingsField.OracleMode or SettingsField.MySqlMode or SettingsField.PostgresMode or SettingsField.SqliteMode or SettingsField.DuckDbMode => "read-write",
            _ => "on",
        };
        return HelpLocation.Of(field, windows) is { } row ? $"{label} {state} ({row.Path})" : $"{label} {state}";
    }

    /// <summary>
    /// Whether <paramref name="field"/> lets its tools be offered in <paramref name="data"/>: a switch through <see cref="ToolsText.SwitchOn"/>,
    /// <c>Memory mode</c> not disabled, a write mode read-write (the four server families' and SQLite's). Null for a field it does not know.
    /// </summary>
    public static bool? Offers(SettingsField field, AppSettingsData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return field switch
        {
            SettingsField.MemoryMode => MemoryMode.Enabled(data),
            SettingsField.SqlMode => DatabaseWriteModes.IsReadWrite(data.SqlMode),
            SettingsField.OracleMode => DatabaseWriteModes.IsReadWrite(data.OracleMode),
            SettingsField.MySqlMode => DatabaseWriteModes.IsReadWrite(data.MySqlMode),
            SettingsField.PostgresMode => DatabaseWriteModes.IsReadWrite(data.PostgresMode),
            SettingsField.SqliteMode => SqliteModes.TryParse(data.SqliteMode, out var mode) && mode == SqliteMode.ReadWrite,
            SettingsField.DuckDbMode => DuckDbModes.TryParse(data.DuckDbMode, out var duckMode) && duckMode == DuckDbMode.ReadWrite,
            // The browser_ tools' need (2026-12-09, the twinkling-stream plan's Item #3): Web › Browser open is browser-control.
            SettingsField.WebOpenLinksIn => Web.OpenLinksIn.Resolve(data) == Web.OpenLinksInKind.BrowserControl,
            _ => ToolsText.SwitchOn(field, data),
        };
    }

    /// <summary>Whether a need is met: <see cref="Offers"/>, except that <c>Memory mode</c> as a need (<c>save_memory</c>'s) means read-write.</summary>
    public static bool? NeedMet(SettingsField field, AppSettingsData data) =>
        field == SettingsField.MemoryMode ? MemoryMode.Saves(data) : Offers(field, data);

    /// <summary>Why an unmet need keeps a tool off: <c>Docker writes is off</c>, <c>SQL mode is read-only</c>, <c>Memory mode is not read-write</c>.</summary>
    public static string NeedReason(SettingsField field) => field switch
    {
        SettingsField.MemoryMode => SettingsMenu.FieldName(field) + " is not read-write",
        SettingsField.SqlMode or SettingsField.OracleMode or SettingsField.MySqlMode or SettingsField.PostgresMode or SettingsField.SqliteMode or SettingsField.DuckDbMode => SettingsMenu.FieldName(field) + " is read-only",
        SettingsField.WebOpenLinksIn => SettingsMenu.QualifiedName(field) + " is not browser-control",
        _ => ToolsText.SwitchOffReason(field),
    };

    /// <summary>Whether a tool starts off by default: its switch off in a fresh profile, or the tool in a fresh profile's <c>/tools</c> list.</summary>
    public static bool StartsOff(ToolHelp entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new AppSettingsData().ToolsDisabled.Contains(entry.Name, StringComparer.Ordinal);
    }
}
