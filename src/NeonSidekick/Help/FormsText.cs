using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.Help;

/// <summary>
/// A command's forms in <c>/help</c>'s third column (2026-12-20, the UI polish): one per line, and a form wider than the column goes on under itself,
/// broken at a space outside its brackets, so <c>[&lt;name&gt; or all]</c> is never cut in two. Only a bracket wider than the column on its own breaks at
/// its spaces. The runs keep their tones: <paramref name="draw"/> draws the lines as it would the forms.
/// </summary>
internal sealed class FormsText(IReadOnlyList<string> forms, Func<IReadOnlyList<string>, Paragraph> draw) : IRenderable
{
    public Measurement Measure(RenderOptions options, int maxWidth) => ((IRenderable)draw(forms)).Measure(options, maxWidth);

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) =>
        ((IRenderable)draw([.. forms.SelectMany(form => Lines(form, maxWidth))])).Render(options, maxWidth);

    /// <summary><paramref name="form"/> in lines of at most <paramref name="width"/> cells, broken before a piece that doesn't fit. Pure.</summary>
    public static IReadOnlyList<string> Lines(string form, int width)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (TextCells.Width(form) <= width)
        {
            return [form];
        }

        var lines = new List<string>();
        string line = "";
        foreach (string piece in Pieces(form).SelectMany(p => TextCells.Width(p) <= width ? [p] : p.Split(' ')))
        {
            if (line.Length > 0 && TextCells.Width(line) + 1 + TextCells.Width(piece) > width)
            {
                lines.Add(line);
                line = piece;
            }
            else
            {
                line = line.Length == 0 ? piece : line + " " + piece;
            }
        }

        lines.Add(line);
        return lines;
    }

    // The form cut at the spaces outside every bracket.
    private static IEnumerable<string> Pieces(string form)
    {
        int depth = 0, start = 0;
        for (int i = 0; i < form.Length; i++)
        {
            switch (form[i])
            {
                case '[' or '<':
                    depth++;
                    break;
                case ']' or '>':
                    depth = Math.Max(0, depth - 1);
                    break;
                case ' ' when depth == 0:
                    yield return form[start..i];
                    start = i + 1;
                    break;
            }
        }

        yield return form[start..];
    }
}
