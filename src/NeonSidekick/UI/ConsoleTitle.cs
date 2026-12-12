namespace NeonSidekick.UI;

/// <summary>
/// The one writer of the console window's title. Windows Terminal shows it on the tab (the
/// console's <c>SetConsoleTitle</c> reaches it through ConPTY; a WT profile with "use
/// application title" off keeps its own name). Nothing else in the process touches
/// <see cref="Console.Title"/>; the chat screen takes this as its <c>setTitle</c> seam.
/// </summary>
public static class ConsoleTitle
{
    /// <summary>The push of the terminal's title stack (xterm's <c>CSI 22;0t</c>), sent before the app's first title on a Mac.</summary>
    public const string PushTitle = "\x1b[22;0t";

    /// <summary>The pop of the terminal's title stack (<c>CSI 23;0t</c>): the title the shell had back at exit on a Mac.</summary>
    public const string PopTitle = "\x1b[23;0t";

    // The title as the shell left it, kept for the exit (2026-12-08, review fix #85). Built per OS: Windows reads the console's title
    // back; a Mac can't, so it pushes the terminal's title stack and pops it.
    private static readonly TitleKeeper Keeper = OperatingSystem.IsWindows()
        ? new TitleKeeper(value => Console.Title = value, read: ReadWindowsTitle)
        : new TitleKeeper(value => Console.Title = value, escape: WriteEscape);

    /// <summary>
    /// The title last set, null before any (2026-10-07): a Mac's screen capture tells the app's own terminal window from the
    /// terminal's others by it, since <c>Console.Title</c> cannot be read back off Windows.
    /// </summary>
    public static string? Last => Keeper.Last;

    /// <summary>
    /// Sets the window title. True when it took; false on a detached or redirected console, where
    /// the runtime throws — the title is decoration, never worth a crash. The first call keeps the title it replaces (<see cref="Restore"/>).
    /// </summary>
    public static bool TrySet(string title) => Keeper.TrySet(title);

    /// <summary>
    /// The title the app found at its first set put back (2026-12-08, review fix #85): <c>Sessions › Tab title</c> names the conversation, which
    /// must not stay on the terminal's tab once the app is gone. Called once as the app ends, before <c>ProcessEnd.Now</c> on Windows;
    /// nothing when no title was set (headless, the checks).
    /// </summary>
    public static void Restore() => Keeper.Restore();

    private static string? ReadWindowsTitle() => OperatingSystem.IsWindows() ? Console.Title : null;

    private static void WriteEscape(string sequence)
    {
        lock (Console.Out)
        {
            Console.Out.Write(sequence);
            Console.Out.Flush();
        }
    }
}

/// <summary>
/// <see cref="ConsoleTitle"/>'s logic over seams, so the tests never touch the real console's title (2026-12-08, review fix #85): the first
/// set keeps what it replaces, either the title read back (<paramref name="read"/>, Windows) or a push of the terminal's title stack
/// (<paramref name="escape"/>, a Mac), and <see cref="Restore"/> puts it back once.
/// </summary>
internal sealed class TitleKeeper(Action<string> write, Func<string?>? read = null, Action<string>? escape = null)
{
    private readonly Lock _gate = new();
    private bool _kept;
    private bool _restored;
    private string? _original;

    /// <summary>The title last set, null before any.</summary>
    public string? Last { get; private set; }

    /// <summary>Sets <paramref name="title"/>; true when it took. The first call keeps the title it replaces first.</summary>
    public bool TrySet(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        lock (_gate)
        {
            try
            {
                if (!_kept)
                {
                    _kept = true;
                    if (read is not null)
                    {
                        try
                        {
                            _original = read();
                        }
                        catch
                        {
                            // Unreadable: nothing to put back, and the set below still tries.
                        }
                    }
                    else
                    {
                        escape?.Invoke(ConsoleTitle.PushTitle);
                    }
                }

                write(title);
                Last = title;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>Puts the kept title back, once; nothing when no title was ever set or none could be read.</summary>
    public void Restore()
    {
        lock (_gate)
        {
            if (!_kept || _restored)
            {
                return;
            }

            _restored = true;
            try
            {
                if (read is not null)
                {
                    if (_original is { } original)
                    {
                        write(original);
                    }
                }
                else
                {
                    escape?.Invoke(ConsoleTitle.PopTitle);
                }
            }
            catch
            {
                // The title is decoration: a console gone by now is no failure.
            }
        }
    }
}
