using NeonSidekick.Diagnostics;

namespace NeonSidekick.Viewer;

/// <summary>
/// A shown favorites set read again off the window's thread (review #65, 2026-11-29: a set on a slow or offline share stalled the window's
/// messages while each file was checked). One read in flight per window; a change meanwhile reads it once more when that one lands. The
/// result goes back on the window's thread through the given post and is applied only while the window still shows that set (the same
/// generation and category: a rename changes the category without a new generation, review #41). Used on the window's thread only, but for
/// the pool read.
/// </summary>
internal sealed class SetRelist
{
    private readonly Func<Action, bool> _post;
    private bool _running;
    private bool _again;

    /// <param name="post">Runs an action on the window's thread; false when the window is gone.</param>
    public SetRelist(Func<Action, bool> post) => _post = post ?? throw new ArgumentNullException(nameof(post));

    /// <summary>
    /// Reads <paramref name="category"/>'s set on the pool, then, on the window's thread, hands it to <paramref name="apply"/> (null: it couldn't
    /// be read, or the category is gone) when <paramref name="stillShown"/> holds for the generation and category it was read for. A request while
    /// one runs makes <paramref name="rerun"/> run once after it.
    /// </summary>
    public void Request(int generation, string? category, Func<int, string?, bool> stillShown, Action<(string Label, IReadOnlyList<string> Paths)?> apply, Action rerun)
    {
        ArgumentNullException.ThrowIfNull(stillShown);
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(rerun);
        if (_running)
        {
            _again = true;
            return;
        }

        _running = true;
        _ = Task.Run(() =>
        {
            (string Label, IReadOnlyList<string> Paths)? found = null;
            try
            {
                found = PictureMenu.SetNow(category);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                DiagnosticLog.Warn("Viewer", $"The favorites set could not be read again: {ex.Message}");
            }

            // The window gone: nothing lands, and nothing runs on it again.
            _post(() =>
            {
                _running = false;
                if (stillShown(generation, category))
                {
                    apply(found);
                }

                if (_again)
                {
                    _again = false;
                    rerun();
                }
            });
        });
    }
}
