using NeonSidekick.Settings;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.App;

/// <summary>
/// <c>/window</c> (2026-12-20, the user's ask): <c>size</c> or nothing, the terminal window's size (<see cref="WindowNotice"/>, as since 2026-09-19);
/// <c>reset</c>, the app's own windows closed and every remembered place forgotten, so each opens where the system puts it next time.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>How long <c>/window reset</c> waits for the camera's live window's close to end, as each other window's close waits for its own.</summary>
    internal static readonly TimeSpan WindowCloseWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The app's own windows closed, each waited for briefly so it writes its place, and how many were open (2026-12-20, <c>/window reset</c>): the
    /// viewer, thumbnails, log, process, Docker log and video windows (<c>Program.cs</c>). The Browser window and the camera's live window close
    /// through the screen's own seams. Null = none here.
    /// </summary>
    private readonly Func<int>? _closeWindows;

    /// <summary>
    /// Waits up to the given time for the camera's live window to be gone (2026-12-20, the review series' #1): <see cref="StopLive"/> only posts its
    /// close, and that close writes the window's place, so the forget waits for it. Null = no live window here (and in tests that don't set it).
    /// </summary>
    private readonly Func<TimeSpan, bool>? _waitLiveClosed;

    /// <summary>Whether <paramref name="args"/> is <c>/window reset</c>, the form that waits for a reply to end (a tool may be using the Browser window).</summary>
    internal static bool IsWindowReset(string args) => string.Equals(args.Trim(), WindowText.ResetWord, StringComparison.OrdinalIgnoreCase);

    /// <summary><c>/window</c>'s completion (2026-12-20): its two words; one word, so a blank closes the list. Pure.</summary>
    internal static IReadOnlyList<CompletionItem> WindowChoices(string argText) =>
        argText.Contains(' ', StringComparison.Ordinal)
            ? []
            : MentionCompleter.Matches([new(WindowText.SizeWord, WindowText.SizeNote), new(WindowText.ResetWord, WindowText.ResetNote)], argText);

    /// <summary><c>/window [size|reset]</c>, at the idle line or (size only) under a reply; a word it doesn't take is its usage error.</summary>
    private void HandleWindow(string args)
    {
        string word = args.Trim();
        if (word.Length == 0 || string.Equals(word, WindowText.SizeWord, StringComparison.OrdinalIgnoreCase))
        {
            _transcript.Notice(WindowNotice(_pane.Profile.Width, _pane.Profile.Height));
            return;
        }

        if (!IsWindowReset(word))
        {
            _transcript.Error(WindowText.UsageError(word));
            return;
        }

        ResetWindows();
    }

    /// <summary>
    /// <c>/window reset</c>: close first, then forget, since each window writes its place as it closes (each close waits up to 2 seconds for that).
    /// The Browser window closes as the user's close does (Ctrl+B's), so the visit's sign-ins carry over, told to forget its place rather than
    /// waited for (2026-12-21, the review series' #1: its close's last write can come ~4 s in, after the harvest and the clear, and a window hidden
    /// in a check's linger writes when the linger ends); one holding a bot check stays open and keeps its place, said so. The camera's live window
    /// ends through <see cref="StopLive"/>, so the camera lets go too; its close is only posted, so it is waited for (<see cref="_waitLiveClosed"/>)
    /// before the places are forgotten, or its late write would put its place back.
    /// </summary>
    private void ResetWindows()
    {
        int closed = _closeWindows?.Invoke() ?? 0;
        if (_liveLease is not null)
        {
            StopLive();
            closed++;
            _waitLiveClosed?.Invoke(WindowCloseWait);
        }

        bool botCheck = false;
        if (_browserWindow is { } browser)
        {
            switch (browser.CloseAsUser(forgetPlace: true))
            {
                case BrowserCloseOutcome.Closing:
                    closed++;
                    break;
                case BrowserCloseOutcome.BotCheck:
                    botCheck = true;
                    break;
            }
        }

        _settings.Update(data => WindowPlaces.Forget(data, keepBrowser: botCheck));
        _transcript.Notice(WindowText.ResetNotice(closed));
        if (botCheck)
        {
            _transcript.Notice(BotCheckText.KeptForBotCheck);
        }
    }
}
