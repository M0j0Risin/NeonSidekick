namespace NeonSidekick.UI;

/// <summary>
/// What a learned MIDI button can do beside running a command (2026-12-26, the user's ask: talk, Esc, send, the scrolls and a reading's
/// play and pause have no slash command, and a pedal is best at them). In the picker's order.
/// </summary>
public enum ButtonAction
{
    /// <summary>The push-to-talk key: a press listens, the next one is done.</summary>
    Talk,

    /// <summary>Listens while the button is held.</summary>
    TalkHold,

    /// <summary>Esc, but it never clears a draft, opens <c>/rewind</c> or answers a tool's question.</summary>
    Esc,

    /// <summary>Enter on the draft.</summary>
    Send,

    PageUp,
    PageDown,
    Top,
    Bottom,

    /// <summary>A wheel notch up; repeats while held.</summary>
    LineUp,

    /// <summary>A wheel notch down; repeats while held.</summary>
    LineDown,

    MessageUp,
    MessageDown,

    /// <summary>A <c>/read</c> reading paused or played.</summary>
    PlayPause,
}

/// <summary>The actions' words in <c>midi.json</c> and <c>/midi learn</c>, and what kind each is (2026-12-26). Pure but for <see cref="Scroll"/>.</summary>
public static class ButtonActions
{
    /// <summary>Every action, in the picker's order.</summary>
    public static readonly IReadOnlyList<ButtonAction> All =
    [
        ButtonAction.Talk, ButtonAction.TalkHold, ButtonAction.Esc, ButtonAction.Send, ButtonAction.PageUp, ButtonAction.PageDown, ButtonAction.Top, ButtonAction.Bottom,
        ButtonAction.LineUp, ButtonAction.LineDown, ButtonAction.MessageUp, ButtonAction.MessageDown, ButtonAction.PlayPause,
    ];

    /// <summary>The file's word for <paramref name="action"/>. A lasting name: saved in the user's files.</summary>
    public static string Word(ButtonAction action) => action switch
    {
        ButtonAction.Talk => "talk",
        ButtonAction.TalkHold => "talk-hold",
        ButtonAction.Esc => "esc",
        ButtonAction.Send => "send",
        ButtonAction.PageUp => "page-up",
        ButtonAction.PageDown => "page-down",
        ButtonAction.Top => "top",
        ButtonAction.Bottom => "bottom",
        ButtonAction.LineUp => "line-up",
        ButtonAction.LineDown => "line-down",
        ButtonAction.MessageUp => "message-up",
        ButtonAction.MessageDown => "message-down",
        ButtonAction.PlayPause => "play-pause",
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    /// <summary>The action <paramref name="word"/> names (any case), or null.</summary>
    public static ButtonAction? Parse(string? word)
    {
        string text = (word ?? "").Trim();
        foreach (var action in All)
        {
            if (string.Equals(Word(action), text, StringComparison.OrdinalIgnoreCase))
            {
                return action;
            }
        }

        return null;
    }

    /// <summary>Whether the action goes on until its button is let go, so the press carries a token its release cancels.</summary>
    public static bool Holds(ButtonAction action) => action is ButtonAction.TalkHold || Repeats(action);

    /// <summary>Whether a held button does it again and again (the line scrolls alone).</summary>
    public static bool Repeats(ButtonAction action) => action is ButtonAction.LineUp or ButtonAction.LineDown;

    /// <summary>Whether the action moves the transcript.</summary>
    public static bool Scrolls(ButtonAction action) => action is ButtonAction.PageUp or ButtonAction.PageDown or ButtonAction.Top or ButtonAction.Bottom
        or ButtonAction.LineUp or ButtonAction.LineDown or ButtonAction.MessageUp or ButtonAction.MessageDown;

    /// <summary>Whether the action is a talk of either kind.</summary>
    public static bool Talks(ButtonAction action) => action is ButtonAction.Talk or ButtonAction.TalkHold;

    /// <summary>The transcript on <paramref name="pane"/> moved as <paramref name="action"/> says, as its key or a wheel notch would; false for an action that isn't a scroll.</summary>
    public static bool Scroll(ScreenPane pane, ButtonAction action)
    {
        ArgumentNullException.ThrowIfNull(pane);
        switch (action)
        {
            case ButtonAction.PageUp:
                pane.ScrollPage(-1);
                return true;
            case ButtonAction.PageDown:
                pane.ScrollPage(1);
                return true;
            case ButtonAction.Top:
                pane.ScrollToTop();
                return true;
            case ButtonAction.Bottom:
                pane.ScrollToEnd();
                return true;
            case ButtonAction.LineUp:
                pane.ScrollWheel(1);
                return true;
            case ButtonAction.LineDown:
                pane.ScrollWheel(-1);
                return true;
            case ButtonAction.MessageUp:
                pane.JumpMessage(-1);
                return true;
            case ButtonAction.MessageDown:
                pane.JumpMessage(1);
                return true;
            default:
                return false;
        }
    }
}
