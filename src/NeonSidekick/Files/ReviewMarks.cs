using System.Text;

namespace NeonSidekick.Files;

/// <summary>
/// One mark a reviewer left (2026-12-05, Items #22 and #23: one shape for a PDF's comments and highlights and Office's comments): where it
/// sits (a page, a cell, under a heading; empty for none), its kind (<c>comment</c>, <c>highlight</c>, <c>note</c>…), its author (empty for
/// none), its text, the text it covers, and its replies.
/// </summary>
public sealed record ReviewMark(string Where, string Kind, string Author, string Text, string? Covered = null, IReadOnlyList<ReviewMark>? Replies = null);

/// <summary>
/// Review marks as a Markdown list (2026-12-05), the one format <c>read_pdf annotations</c> and <c>read_office extras</c> share:
/// <code>
/// - p. 3 · highlight · Ana Ruiz: "net 30 days" — Should this be 45?
///   - reply · Bo Chen: Agreed, 45.
/// - p. 5 · note: Check the date.
/// </code>
/// An empty place or author is left out, and dates are never shown. <c>fence</c> wraps each piece a reviewer wrote (the author, the text,
/// the covered text) where it is built; the places and kinds are the app's own and stay outside.
/// </summary>
public static class ReviewMarks
{
    /// <summary>The kind a reply is shown as.</summary>
    public const string Reply = "reply";

    /// <summary><paramref name="marks"/> as list lines, replies nested two spaces under their mark.</summary>
    public static string Format(IEnumerable<ReviewMark> marks, Func<string, string>? fence = null)
    {
        ArgumentNullException.ThrowIfNull(marks);
        fence ??= static text => text;
        var sb = new StringBuilder();
        foreach (var mark in marks)
        {
            Append(sb, mark, 0, fence);
        }

        return sb.ToString().TrimEnd('\n');
    }

    /// <summary>One mark's line, without its replies.</summary>
    public static string Line(ReviewMark mark, Func<string, string>? fence = null)
    {
        ArgumentNullException.ThrowIfNull(mark);
        fence ??= static text => text;
        var head = new List<string>(3);
        if (mark.Where.Length > 0)
        {
            head.Add(mark.Where);
        }

        head.Add(mark.Kind);
        if (mark.Author.Length > 0)
        {
            head.Add(fence(mark.Author));
        }

        string covered = mark.Covered is { Length: > 0 } c ? fence("\"" + c + "\"") : "";
        string text = mark.Text.Length > 0 ? fence(mark.Text) : "";
        string body = covered.Length > 0 && text.Length > 0 ? covered + " — " + text : covered + text;
        return "- " + string.Join(" · ", head) + (body.Length > 0 ? ": " + body : "");
    }

    /// <summary>
    /// One mark and its replies, depth first, without recursion (2026-12-06, review #22: a reply chain thousands deep overflowed the stack;
    /// Word's threads are capped where they are built, but this format is shared, so it never recurses).
    /// </summary>
    private static void Append(StringBuilder sb, ReviewMark mark, int depth, Func<string, string> fence)
    {
        var stack = new Stack<(ReviewMark Mark, int Depth)>();
        stack.Push((mark, depth));
        while (stack.Count > 0)
        {
            var (next, level) = stack.Pop();
            sb.Append(' ', level * 2).Append(Line(next, fence)).Append('\n');
            var replies = next.Replies ?? [];
            for (int i = replies.Count - 1; i >= 0; i--)
            {
                stack.Push((replies[i], level + 1));
            }
        }
    }
}
