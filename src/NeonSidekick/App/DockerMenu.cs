using System.Globalization;
using NeonSidekick.Docker;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The bare <c>/docker</c> screen (2026-10-02, the <see cref="SessionsMenu"/> shape): every container on a
/// <see cref="MenuPane"/> page, running first — a state glyph in the theme's colours (● running, ◐ paused, ○ stopped), the
/// name padded to the widest, the health, the ports, the image and compose project dim. Enter or a double-click opens the
/// container's page (<see cref="RowTitle"/>) with what fits its state: <c>stop</c>, <c>restart</c> and <c>pause</c> for a
/// running one, each after a yes/no kept under the list (the cursor on No), <c>start</c> or <c>unpause</c> at once, <c>logs</c>
/// (the last <see cref="DockerCommand.DefaultLogLines"/> lines into the transcript, the pane closed), <c>open :port</c> per
/// published port (the browser, through the screen's existing opener — no process of Docker's own is started) and
/// <c>copy id</c>. The user's own hand: <c>Docker writes</c> never judges it; every change is audited. The button on the
/// title row reads the list again. Mid-turn the list shows and a pick is refused. Without the pane the list prints as lines.
/// The <see cref="LlmButton"/> beside it (2026-10-11, the user's ask) narrows the list to the LLM servers by <c>Docker server containers</c>'
/// own rule (<see cref="DockerServerWords.Servers"/>: the match words, plus the containers chosen there), off each time the list opens.
/// <see cref="RunningButton"/> beside that (2026-12-19, the user's ask) leaves the running ones, off at each opening too.
/// The Docker tools page's manage button opens the same list (2026-10-11), ESC there back to the page (<c>closeWhenDone: false</c>).
/// </summary>
internal sealed class DockerMenu
{
    // The key hints. Pinned.
    public const string Title = DockerText.Glyph + " Docker";
    public const string Keys = "Enter = open · Alt + r refresh · l llm · f running · " + MenuFilter.TypeAndCloseKeys;   // type to filter since 2026-10-07; l since 2026-10-11; Alt since 2026-12-09 (Item #11); f since 2026-12-19

    /// <summary>The hint under a host that drew the list (2026-10-11, the Docker tools page's manage button): ESC goes back to it. Pinned.</summary>
    public const string BackKeys = "Enter = open · Alt + r refresh · l llm · f running · " + MenuFilter.TypeKeys + " · Esc = back";

    public const string RowKeys = SettingsMenu.PickKeys;

    public const string EmptyNotice = "(" + DockerText.Glyph + " no containers)";

    /// <summary>The title row's button: the list read again.</summary>
    public const string RefreshButton = "⟳ refresh";

    /// <summary>The key that is the button.</summary>
    public const char RefreshKey = 'r';

    /// <summary>The title row's filter (2026-10-11, the user's ask): the LLM servers alone, lit while on; pressed again, every container. Pinned.</summary>
    public const string LlmButton = "◆ llm";

    /// <summary>The key that is <see cref="LlmButton"/>.</summary>
    public const char LlmKey = 'l';

    /// <summary>
    /// The running containers alone (2026-12-19, the user's ask: <c>/process</c>' title and key), lit while on; pressed again, every
    /// container. On and off only, no "not running", and off at each opening (the user's picks). Running is the rows' green ●
    /// (<see cref="DockerContainer.Running"/>): a paused container, a state of its own here, is left out. Pinned.
    /// </summary>
    public const string RunningButton = "● running";

    /// <summary>The key that is <see cref="RunningButton"/>.</summary>
    public const char RunningKey = 'f';

    private const int LlmIndex = 1;
    private const int RunningIndex = 2;

    /// <summary>The page's buttons: <see cref="RefreshButton"/>, then <see cref="LlmButton"/> and <see cref="RunningButton"/>, each lit while its filter is on. Pinned.</summary>
    public static IReadOnlyList<MenuButton> ButtonsFor(bool llmOnly, bool runningOnly) =>
        [new(RefreshButton, RefreshKey), new(LlmButton, LlmKey, llmOnly), new(RunningButton, RunningKey, runningOnly)];

    /// <summary>
    /// The caption while a button narrows the list, the typed filter counted in: <c>2 of 6 · LLM servers</c>, <c>6 of 22 · running</c>,
    /// <c>1 of 22 · running LLM servers</c> (2026-12-19); null with neither on. Pinned.
    /// </summary>
    public static string? FilterCaption(bool llmOnly, bool runningOnly, int shown, int total)
    {
        string? what = (llmOnly, runningOnly) switch
        {
            (true, true) => "running LLM servers",
            (true, false) => "LLM servers",
            (false, true) => "running",
            _ => null,
        };
        return what is null ? null : shown.ToString(CultureInfo.InvariantCulture) + " of " + total.ToString(CultureInfo.InvariantCulture) + " · " + what;
    }

    /// <summary>The list's one row while the LLM filter is on and no container is a server by the rule. Pinned.</summary>
    public const string NoLlmServersLine = "No container is an LLM server by Docker server match words; Alt+L lists every container.";

    /// <summary>The list's one row while <see cref="RunningButton"/> is on and nothing runs (2026-12-19). Pinned.</summary>
    public const string NoneRunningLine = "No container is running; Alt+F lists every container.";

    /// <summary>The list's one row while both filters are on and there are LLM servers, none of them running (2026-12-19). Pinned.</summary>
    public const string NoLlmRunningLine = "No LLM server is running; Alt+F lists the stopped ones too.";

    public const string LogsWord = "logs";
    public const string CopyIdWord = "copy id";
    public const string OpenWord = "open";

    /// <summary>The acts that ask first.</summary>
    public static readonly IReadOnlySet<string> AskFirst = new HashSet<string>(StringComparer.Ordinal) { "stop", "restart", "pause" };

    /// <summary>What a declined confirmation says on the status line: the transcript's word.</summary>
    public const string KeptNotice = ChatScreen.KeptNotice;

    private readonly DockerSession _docker;
    private readonly INoticeSink _transcript;
    private readonly MenuPane _pane;
    private readonly Action<string> _openUrl;
    private readonly Func<string, bool> _copy;
    private readonly Func<(IReadOnlyList<string> Words, IReadOnlyList<string> Chosen)> _llmRule;
    private readonly bool _closeWhenDone;
    private readonly Func<string, bool?>? _chord;

    /// <summary>
    /// The Docker log window on a container (2026-10-23, the user's ask: the logs button follows the log there, as
    /// <c>/docker logs</c> does): true when it opened (the notice written). Null where there is no window: the button reads the
    /// last lines into the transcript as before.
    /// </summary>
    private readonly Func<DockerContainer, bool>? _openLogWindow;

    /// <param name="docker">The door: the list is read when the pane opens and again after every change.</param>
    /// <param name="transcript">Where the lines outside the pane go.</param>
    /// <param name="pane">The menu host in the bottom pane.</param>
    /// <param name="openUrl">What <c>open :port</c> hands its URL to: the screen's browser opener.</param>
    /// <param name="copy">What <c>copy id</c> writes the id with, true on success.</param>
    /// <param name="llmRule">The <see cref="LlmButton"/>'s rule, read at each pass: <c>Docker server match words</c> and <c>Docker server containers</c> (2026-10-11).</param>
    /// <param name="closeWhenDone">Whether ESC closes the pane (the bare <c>/docker</c>'s own); false under a host that drew it, the Docker tools page (2026-10-11), whose page comes back.</param>
    /// <param name="chord">
    /// Under a host (<paramref name="closeWhenDone"/> false): what <c>logs</c> hands its <c>/docker logs</c> line to, the screen's
    /// <see cref="ScreenPane.Chord"/>, so the whole pane stack backs out and the lines land at the idle line; false from it, the stack is gone,
    /// true the line was done in place with the stack standing, null the chords are off there (<see cref="ScreenPane.ChordsOff"/>), so the
    /// lines are run here into the transcript and the host's pane is left up.
    /// </param>
    public DockerMenu(DockerSession docker, INoticeSink transcript, MenuPane pane, Action<string> openUrl, Func<string, bool> copy,
        Func<(IReadOnlyList<string> Words, IReadOnlyList<string> Chosen)> llmRule, bool closeWhenDone = true, Func<string, bool?>? chord = null,
        Func<DockerContainer, bool>? openLogWindow = null)
    {
        _docker = docker ?? throw new ArgumentNullException(nameof(docker));
        _transcript = transcript ?? throw new ArgumentNullException(nameof(transcript));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _openUrl = openUrl ?? throw new ArgumentNullException(nameof(openUrl));
        _copy = copy ?? throw new ArgumentNullException(nameof(copy));
        _llmRule = llmRule ?? throw new ArgumentNullException(nameof(llmRule));
        _closeWhenDone = closeWhenDone;
        _chord = chord;
        _openLogWindow = openLogWindow;
    }

    /// <summary>Where a notice goes: the pane's status line while the list is open there, else the transcript.</summary>
    private INoticeSink Sink => _pane.IsOpen ? _pane : _transcript;

    // ── Pinned statics ──────────────────────────────────────────────────────

    /// <summary>The container page's title: <c>🐳 Docker › mysql_dev</c>.</summary>
    public static string RowTitle(DockerContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return Title + " › " + container.Name;
    }

    /// <summary>The state glyph: ● running, ◐ paused, ○ anything else.</summary>
    public static string Glyph(DockerContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return container.Running ? "●" : container.Paused ? "◐" : "○";
    }

    /// <summary>
    /// A list row: the glyph (green running, red unhealthy, amber paused, dim stopped), the name padded to
    /// <paramref name="nameWidth"/>, the state and health, the ports, then the image and project dim. The state and the ports are columns of
    /// <paramref name="stateWidth"/> and <paramref name="portsWidth"/> cells (2026-12-20, <see cref="Columns"/>; 0 for none, the text as it is).
    /// </summary>
    public static string RowMarkup(DockerContainer container, int nameWidth, int stateWidth = 0, int portsWidth = 0)
    {
        ArgumentNullException.ThrowIfNull(container);
        var color = container.Health == "unhealthy" ? Theme.Bad : container.Running ? Theme.Good : container.Paused ? Theme.Warn : Theme.Dim;
        string state = Padded(StateOf(container), stateWidth);
        string ports = Padded(DockerText.Ports(container.Ports), portsWidth);
        string tail = container.Image + (container.Project is { } project ? " · " + project : "");
        return Theme.ColorMarkup(color, Glyph(container)) + " " + Markup.Escape(container.Name.PadRight(nameWidth)) + "  " + Markup.Escape(state)
            + (ports.Length > 0 ? "  " + Markup.Escape(ports) : "") + "  " + Theme.DimMarkup(tail);
    }

    /// <summary>The widest a list pads its ports column to (2026-12-20): a container that publishes a run of ports doesn't push every image off the row. Pinned.</summary>
    internal const int PortsCap = 40;

    private static string StateOf(DockerContainer container) => container.State + (container.Health is { } health ? " (" + health + ")" : "");

    // Padded to a column, never cut: a longer cell prints whole, its row's next column further right.
    private static string Padded(string text, int cells) => text + new string(' ', Math.Max(0, cells - TextCells.Width(text)));

    /// <summary>The state and ports columns of <paramref name="containers"/>: the widest of each, the ports' to <see cref="PortsCap"/> at most. Pure.</summary>
    internal static (int State, int Ports) Columns(IReadOnlyList<DockerContainer> containers) =>
        (containers.Select(c => TextCells.Width(StateOf(c))).DefaultIfEmpty(0).Max(),
         Math.Min(containers.Select(c => TextCells.Width(DockerText.Ports(c.Ports))).DefaultIfEmpty(0).Max(), PortsCap));

    /// <summary>
    /// The footer under the list for <paramref name="container"/> (2026-10-07, the user's ask: the image and project are the row's dim
    /// end, cut first): <c>mysql_dev · mysql:8.4 · project shop · 0.0.0.0:3306→3306/tcp · networks shop_default</c>, then Docker's own
    /// status (<c>Up 3 hours (healthy)</c>). Pinned.
    /// </summary>
    public static MenuFooter Footer(DockerContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        var parts = new List<string> { container.Name, container.Image };
        if (container.Project is { } project)
        {
            parts.Add("project " + project);
        }

        if (DockerText.Ports(container.Ports) is { Length: > 0 } ports)
        {
            parts.Add(ports);
        }

        if (container.Networks.Count > 0)
        {
            parts.Add((container.Networks.Count == 1 ? "network " : "networks ") + string.Join(", ", container.Networks));
        }

        return new MenuFooter(string.Join(" · ", parts), container.Status.Length > 0 ? container.Status : container.State);
    }

    /// <summary>Whether <paramref name="container"/> stays under <paramref name="filter"/>: its name, image or project holds it (2026-10-07).</summary>
    public static bool Matches(string filter, DockerContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return MenuFilter.Matches(filter, container.Name, container.Image + " " + container.Project);
    }

    /// <summary>The container page's words for <paramref name="container"/>'s state, in order.</summary>
    public static IReadOnlyList<string> RowWords(DockerContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        var words = new List<string>(8);
        if (container.Running)
        {
            words.AddRange(["stop", "restart", "pause"]);
        }
        else if (container.Paused)
        {
            words.Add("unpause");
        }
        else
        {
            words.Add("start");
        }

        words.Add(LogsWord);
        if (container.Running)
        {
            words.AddRange(Urls(container).Select(u => OpenWord + " " + u));
        }

        words.Add(CopyIdWord);
        return words;
    }

    /// <summary>The URLs of a container's published TCP ports, one per host port: <c>http://localhost:8123</c>, https for 443 and 8443, a bound address kept.</summary>
    public static IReadOnlyList<string> Urls(DockerContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return container.Ports
            .Where(p => p.Public is not null && string.Equals(p.Type, "tcp", StringComparison.OrdinalIgnoreCase))
            .Select(p =>
            {
                int port = p.Public!.Value;
                string host = p.Ip is null or "" or "0.0.0.0" or "::" ? "localhost" : p.Ip.Contains(':', StringComparison.Ordinal) ? "[" + p.Ip + "]" : p.Ip;
                string scheme = p.Private is 443 or 8443 ? "https" : "http";
                return scheme + "://" + host + ":" + port.ToString(CultureInfo.InvariantCulture);
            })
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>A container page's row: the word padded, what it does dim after it.</summary>
    public static string RowPageRow(string word) => RowPageRow(word, window: false);

    /// <summary>A container page's row; with <paramref name="window"/> (2026-10-23) the logs row says it opens the Docker log window.</summary>
    /// <remarks>
    /// <c>open</c> stands alone in the word column, its URL the description's start (2026-12-19, the user's pick: <c>open http://…</c> overran
    /// the column into "in the browser"); <see cref="RowWords"/> keeps the whole <c>open &lt;url&gt;</c>, which the pick goes by.
    /// </remarks>
    public static string RowPageRow(string word, bool window) => word.StartsWith(OpenWord + " ", StringComparison.Ordinal)
        ? Markup.Escape(OpenWord.PadRight(RowWordCells)) + Theme.DimMarkup(word[(OpenWord.Length + 1)..] + " in the browser")
        : Markup.Escape(word.PadRight(RowWordCells)) + Theme.DimMarkup(word switch
    {
        "stop" => "stop it (asks first)",
        "restart" => "stop and start it again (asks first)",
        "pause" => "freeze its processes (asks first)",
        "unpause" => "let its processes run again",
        "start" => "start it",
        LogsWord when window => Viewer.DockerLogWindowText.MenuNote,
        LogsWord => "its last " + DockerCommand.DefaultLogLines.ToString(CultureInfo.InvariantCulture) + " log lines, into the transcript",
        CopyIdWord => "its full id, to the clipboard",
        _ => "",
    });

    /// <summary>The container page's word column.</summary>
    private const int RowWordCells = 12;

    /// <summary>The question before a change from the pane.</summary>
    public static string ConfirmPrompt(string action, DockerContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return DockerText.Glyph + " " + char.ToUpperInvariant(action[0]) + action[1..] + " " + container.Name + " (" + container.Image + ", " + container.Status + ")?";
    }

    public static string OpenedNotice(string url) => "(" + DockerText.Glyph + " opened " + url + ")";

    public static string CopiedNotice(string name) => "(" + DockerText.Glyph + " copied " + name + "'s id)";

    public const string CopyFailedError = "Could not copy the id to the clipboard";

    // ── Screen ──────────────────────────────────────────────────────────────

    /// <summary>Shows the list until ESC.</summary>
    /// <param name="midTurn">The pane opened while a reply runs: the list shows, a pick is refused.</param>
    public async Task ShowAsync(CancellationToken cancellationToken, bool midTurn = false)
    {
        var (read, error) = await _docker.ContainersAsync(cancellationToken).ConfigureAwait(false);
        if (read is null)
        {
            Sink.Error(error!);   // the host's status line under the Docker tools page, else the transcript
            return;
        }

        var containers = DockerText.Ordered(read);
        if (containers.Count == 0)
        {
            Sink.Notice(EmptyNotice);
            return;
        }

        if (!_pane.Enabled)
        {
            foreach (string line in DockerCommandResult.Of(Llm.Tools.DockerContainersTool.List(containers, all: true, null, null)).Lines)
            {
                _transcript.Notice(line);
            }

            return;
        }

        // The container the cursor is on, by id (2026-12-19; by index before): a stop re-sorts the list, and the cursor stays on that
        // container, or goes to the first row when the filter drops it.
        string? cursor = null;
        string filter = "";
        bool llmOnly = false;
        bool runningOnly = false;
        try
        {
            while (true)
            {
                int width = containers.Max(c => c.Name.Length);
                var (stateWidth, portsWidth) = Columns(containers);
                // The rows under the filters (2026-10-07; the LLM servers alone first since 2026-10-11): indices into the list.
                var listed = containers;
                var (words, chosen) = _llmRule();
                var servers = llmOnly ? DockerServerWords.Servers(listed, words, chosen, strict: true).Select(c => c.Name).ToHashSet(StringComparer.Ordinal) : null;
                var left = listed.Where(c => (servers is null || servers.Contains(c.Name)) && (!runningOnly || c.Running)).ToList();   // the buttons' alone
                var shown = left.Where(c => Matches(filter, c)).ToList();
                List<string> rows = shown.Count > 0 ? shown.Select(c => RowMarkup(c, width, stateWidth, portsWidth)).ToList()
                    : servers is { Count: 0 } ? [Theme.DimMarkup(NoLlmServersLine)]
                    : left.Count == 0 ? [Theme.DimMarkup(llmOnly ? NoLlmRunningLine : NoneRunningLine)]
                    : [MenuFilter.NoMatchRow(filter)];
                string keys = _closeWhenDone ? Keys : BackKeys;
                var page = new MenuPage(Title, rows, MenuFilter.Hint(keys, filter))
                {
                    Buttons = ButtonsFor(llmOnly, runningOnly),
                    Filter = filter,
                    Placeholder = shown.Count == 0,
                    Caption = FilterCaption(llmOnly, runningOnly, shown.Count, listed.Count) ?? MenuFilter.CaptionOrNull(filter, shown.Count, listed.Count),
                    Footer = (_, row) => row < shown.Count ? Footer(shown[row]) : null,
                };
                var picked = await _pane.PickAsync(page, Math.Max(0, shown.FindIndex(c => c.Id == cursor)), cancellationToken).ConfigureAwait(false);
                if (picked is not { } pick)
                {
                    return;
                }

                if (pick.Filter is { } typed)
                {
                    filter = typed;
                    cursor = null;   // the first row left
                    continue;
                }

                if (pick.Button < 0 && (pick.Row < 0 || pick.Row >= shown.Count))
                {
                    continue;   // the no-match row
                }

                var at = pick.Row >= 0 && pick.Row < shown.Count ? shown[pick.Row] : null;
                cursor = at?.Id ?? cursor;
                if (pick.Button is LlmIndex or RunningIndex)
                {
                    // The filter flips; the list is not read again.
                    if (pick.Button == LlmIndex)
                    {
                        llmOnly = !llmOnly;
                    }
                    else
                    {
                        runningOnly = !runningOnly;
                    }

                    continue;
                }

                if (pick.Button < 0)
                {
                    if (midTurn)
                    {
                        Sink.Notice(SettingsMenu.NotWhileReplyRunsNotice);
                        continue;
                    }

                    var outcome = await PickRowAsync(at!, cancellationToken).ConfigureAwait(false);
                    if (outcome == RowOutcome.Close)
                    {
                        return;
                    }
                }

                var (again, failed) = await _docker.ContainersAsync(cancellationToken).ConfigureAwait(false);
                if (again is null)
                {
                    Sink.Error(failed!);
                    continue;
                }

                containers = DockerText.Ordered(again);
                if (containers.Count == 0)
                {
                    if (_closeWhenDone)
                    {
                        _pane.Close();
                    }

                    Sink.Notice(EmptyNotice);
                    return;
                }
            }
        }
        finally
        {
            if (_closeWhenDone)
            {
                _pane.Close();
            }
        }
    }

    private enum RowOutcome
    {
        Stay,
        Close,
    }

    /// <summary>The container's page under the list, then the act.</summary>
    private async Task<RowOutcome> PickRowAsync(DockerContainer container, CancellationToken cancellationToken)
    {
        var words = RowWords(container);
        // Rules between the state's actions, the logs and URLs, and the copy (2026-11-24, the user's pick of three groups), split at the
        // logs and copy-id words; RowWords stays as it is and the pick maps back through the ruled rows.
        var shown = words.Select(w => RowPageRow(w, _openLogWindow is not null)).ToList();
        int logs = Math.Max(0, words.ToList().IndexOf(LogsWord));
        int copy = words.ToList().IndexOf(CopyIdWord) is >= 0 and var at ? at : words.Count;
        var ruled = RuledRows.Of([shown[..logs], shown[logs..copy], shown[copy..]]);
        var page = new MenuPage(RowTitle(container), ruled.Rows, RowKeys) { Headings = ruled.Headings, Footer = (_, _) => Footer(container) };   // the list's band since 2026-12-19 (the user's pick)
        var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
        if (picked is not { Row: var pickedRow } || ruled.ItemOf(pickedRow) is not (>= 0 and var row))
        {
            return RowOutcome.Stay;   // Esc, or a rule (never a stop): never clamped to row 0, a running container's stop
        }

        string word = words[Math.Clamp(row, 0, words.Count - 1)];
        switch (word)
        {
            case LogsWord when _openLogWindow is { } openLogWindow:
                // The Docker log window (2026-10-23): straight there, never the chord; the bare /docker's pane closes as before,
                // the Docker tools page's stack stays.
                if (_closeWhenDone)
                {
                    _pane.Close();
                }

                openLogWindow(container);
                return _closeWhenDone ? RowOutcome.Close : RowOutcome.Stay;

            case LogsWord:
            {
                string count = DockerCommand.DefaultLogLines.ToString(CultureInfo.InvariantCulture);
                if (!_closeWhenDone && _chord is { } chord)
                {
                    // 2026-10-11 review: a bare true fell through to closing the host's pane and running the line here as well.
                    switch (chord("/docker logs " + container.Id + " " + count))
                    {
                        case false:
                            return RowOutcome.Close;   // the stack backs out; the screen runs the line at the idle line (2026-10-11)
                        case true:
                            return RowOutcome.Stay;    // done in place, the stack still standing
                        default:
                            break;                     // chords are off here: run below, the host's pane left standing
                    }
                }
                else
                {
                    _pane.Close();
                }

                var result = await DockerCommand.RunAsync(_docker, "logs " + container.Id + " " + count, cancellationToken).ConfigureAwait(false);
                foreach (string line in result.Lines)
                {
                    if (result.Failed)
                    {
                        _transcript.Error(line);
                    }
                    else
                    {
                        _transcript.Notice(line);
                    }
                }

                return !_closeWhenDone && _chord is not null ? RowOutcome.Stay : RowOutcome.Close;
            }

            case CopyIdWord:
                if (_copy(container.Id))
                {
                    Sink.Notice(CopiedNotice(container.Name));
                }
                else
                {
                    Sink.Error(CopyFailedError);
                }

                return RowOutcome.Stay;

            default:
                if (word.StartsWith(OpenWord + " ", StringComparison.Ordinal))
                {
                    string url = word[(OpenWord.Length + 1)..];
                    _openUrl(url);
                    Sink.Notice(OpenedNotice(url));
                    return RowOutcome.Stay;
                }

                if (AskFirst.Contains(word) && !await ConfirmAsync(ConfirmPrompt(word, container), cancellationToken).ConfigureAwait(false))
                {
                    Sink.Notice(KeptNotice);
                    return RowOutcome.Stay;
                }

                string done = await _docker.ActAsync(word, [container], null, DockerText.ByUser, cancellationToken).ConfigureAwait(false);
                if (done.StartsWith("Error:", StringComparison.Ordinal))
                {
                    Sink.Error(done);
                }
                else
                {
                    Sink.Notice("(" + DockerText.Glyph + " " + done + ")");
                }

                return RowOutcome.Stay;
        }
    }

    /// <summary>The yes/no page kept under the list (<see cref="SettingsMenu.ConfirmAsync"/>'s rows, keys and hotkeys, the cursor on No): true for Enter on Yes alone.</summary>
    private async Task<bool> ConfirmAsync(string question, CancellationToken cancellationToken)
    {
        var page = new MenuPage(question, SettingsMenu.ConfirmRows, SettingsMenu.ConfirmKeys) { Hotkeys = SettingsMenu.ConfirmHotkeys };
        var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
        return picked is { Row: 1 };
    }
}
