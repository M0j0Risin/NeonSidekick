using NeonSidekick.Llm.Tools;

namespace NeonSidekick.ProjectInit;

/// <summary>
/// The secret rules <c>/code init</c> masks the digest with and lists a draft's lines by (2026-11-23): <see cref="ToolRedaction.Prose"/>,
/// which leaves the build lines alone (<c>docker run -p 8080:80</c>, <c>mvn -P release</c>) and since 2026-12-28 holds the bare key shapes that
/// stood here (<c>ghp_…</c>, <c>sk-…</c>, <c>AKIA…</c>: every tool hides them now). Never blocks: the digest is masked, a draft only
/// warned about. Pure.
/// </summary>
public static class ProjectSecrets
{
    /// <summary><paramref name="text"/> with every secret the rules know hidden as <see cref="ToolRedaction.Placeholder"/>.</summary>
    public static string Mask(string text) => ToolRedaction.Prose(text);

    /// <summary>
    /// The lines of <paramref name="text"/> the rules would change, or that hold <see cref="ToolRedaction.Placeholder"/> already (a value hidden
    /// from the model, which Write would save as the mask): each 1-based line number and the line masked.
    /// </summary>
    public static IReadOnlyList<ProjectSecretLine> Lines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var found = new List<ProjectSecretLine>();
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string masked = Mask(lines[i]);
            bool holds = lines[i].Contains(ToolRedaction.Placeholder, StringComparison.Ordinal);
            if (holds || !string.Equals(masked, lines[i], StringComparison.Ordinal))
            {
                found.Add(new ProjectSecretLine(i + 1, masked.Trim(), holds));
            }
        }

        return found;
    }
}
