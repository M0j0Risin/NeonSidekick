namespace NeonSidekick.Comfy;

/// <summary>
/// The server side of a workflow check (2026-12-13, moved out of the workflow manager's <c>c</c> for <c>/comfy doctor</c>, the user's ask): each
/// node class read from <c>/object_info/&lt;class&gt;</c>, <see cref="ComfyCheck.Parallel"/> at a time, into one shared answer map. Both the
/// manager and the doctor call it; the manager keeps its busy page and marks.
/// </summary>
public static class ComfyServerCheck
{
    /// <summary>
    /// Reads every class of <paramref name="classes"/> not yet in <paramref name="info"/> into it (locked while it writes), what was read
    /// kept on a cancel. Answers how many classes stayed unread and the first failure's sentence (null when every read answered). The
    /// caller's cancellation throws, as the reads do.
    /// </summary>
    public static async Task<(int Unread, string? FirstError)> ReadClassesAsync(ComfyClient client, IReadOnlyList<string> classes, Dictionary<string, ComfyNodeInfo?> info,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(info);
        List<string> wanted;
        lock (info)
        {
            wanted = classes.Where(c => !info.ContainsKey(c)).Distinct(StringComparer.Ordinal).ToList();
        }

        string? failure = null;
        using (var gate = new SemaphoreSlim(ComfyCheck.Parallel))
        {
            var reads = wanted.Select(async nodeClass =>
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    var (read, error) = await client.ObjectInfoAsync(nodeClass, cancellationToken).ConfigureAwait(false);
                    lock (info)
                    {
                        if (read is not null)
                        {
                            info[nodeClass] = read;
                        }
                        else
                        {
                            failure ??= error;
                        }
                    }
                }
                finally
                {
                    gate.Release();
                }
            }).ToList();
            await Task.WhenAll(reads).ConfigureAwait(false);
        }

        lock (info)
        {
            return (wanted.Count(c => !info.ContainsKey(c)), failure);
        }
    }
}
