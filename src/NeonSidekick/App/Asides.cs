using NeonSidekick.Platform;

namespace NeonSidekick.App;

/// <summary>A stretch of an aside's reply, with the pause ahead of it.</summary>
internal sealed record AsideBeat(TimeSpan Before, string Text);

/// <summary>An aside: the mark of the word it answers and its beats for a profile's name.</summary>
internal sealed record Aside(uint Mark, Func<string, IReadOnlyList<AsideBeat>> Beats);

/// <summary>
/// Asides (2026-12-14, the user's ask): a few words get a line of their own at the idle line, drawn as a reply, in place of the
/// unknown-command error. A word is known by its mark (<see cref="Fnv1a"/> of the word as the parser folds it, slash and all), not
/// spelled out, so it stays the user's own; it is in no list, no completion and no help. The log notes it <see cref="LogNote"/>.
/// </summary>
internal static class Asides
{
    /// <summary>The log's note after such a word (the user's ask: the log stays truthful).</summary>
    internal const string LogNote = " (egg)";

    internal static readonly IReadOnlyList<Aside> All =
    [
        new(0xD50E9369, name =>
        [
            new(TimeSpan.Zero, "Yay, fruit cups!\n\U0001F963 \U0001F34E\U0001F34A\U0001F34B\U0001F34C\U0001F349 \U0001F963 \U0001F347\U0001F353\U0001F350\U0001F348\U0001F95D \U0001F963"),
            new(TimeSpan.FromSeconds(1), "\n\n\U0001F6D1 No! Property of " + name + ". \U0001F6D1"),
        ]),
    ];

    private static readonly List<Aside> Extras = [];

    /// <summary>The aside for <paramref name="word"/> (with its slash, any case), or null.</summary>
    internal static Aside? Find(string word)
    {
        uint mark = Fnv1a.Hash(word.ToLowerInvariant());
        foreach (var aside in All)
        {
            if (aside.Mark == mark)
            {
                return aside;
            }
        }

        lock (Extras)
        {
            return Extras.Find(a => a.Mark == mark);
        }
    }

    /// <summary>Adds <paramref name="extra"/> until the result is disposed: a test's own word (the suite runs serially).</summary>
    internal static IDisposable With(Aside extra)
    {
        lock (Extras)
        {
            Extras.Add(extra);
        }

        return new Removal(extra);
    }

    private sealed class Removal(Aside extra) : IDisposable
    {
        public void Dispose()
        {
            lock (Extras)
            {
                Extras.Remove(extra);
            }
        }
    }
}
