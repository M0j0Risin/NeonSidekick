using System.Globalization;
using System.Text.RegularExpressions;
using NeonSidekick.UI;

namespace NeonSidekick.Comfy;

/// <summary>
/// <c>/comfy imagine [workflow] &lt;prompt&gt; [-- &lt;negative&gt;] [--seed N] [--size WxH] [--steps N] [--cfg X] [--denoise X]
/// [--image &lt;path&gt;] [--image2 &lt;path&gt;] [--image3 &lt;path&gt;] [--count N]</c> read into a request (2026-09-24, the user's ask: "in addition to the model
/// generating per-model prompts, we will be able to send standard prompts too, as in score_9, etc."). The prompt and
/// the negative are the user's text exactly as typed — commas, parentheses and weights kept, nothing added — so the
/// request is always <see cref="ComfyRequest.Verbatim"/>. The first word names the workflow when it is one's name;
/// otherwise the only workflow of the right kind is used. A flag's value is one word, or a double-quoted run (a path
/// with a space). A bare <c>--</c> starts the negative; <c>--no-negative</c> (later on 2026-09-24, the user's ask) sends
/// none at all — not the sidecar's, not the family's. The first word may name any installed workflow, offered to the
/// model or not (<see cref="ComfyRequest.AnyWorkflow"/>); without one the offered ones are the choice. Pure.
/// </summary>
public static partial class ComfyImagine
{
    /// <summary>The bare word that starts the negative prompt.</summary>
    public const string NegativeWord = "--";

    /// <summary>The flag that sends no negative prompt.</summary>
    public const string NoNegativeWord = "--no-negative";

    /// <summary>
    /// The flags <see cref="Parse"/> reads (<see cref="FlagPattern"/> and <see cref="NoNegativeFlag"/>), in the argument list's order
    /// (2026-10-27, the completion survey); the bare <see cref="NegativeWord"/> is offered beside them. A test holds each to the parse.
    /// </summary>
    public static readonly IReadOnlyList<string> Flags = ["--seed", "--size", "--steps", "--count", "--cfg", "--denoise", "--image", "--image2", "--image3", NoNegativeWord];

    /// <summary>The flags whose value is a picture's path: after one, the argument list is the pictures (<c>ChatScreen.ArgumentPaths</c>).</summary>
    public static readonly IReadOnlyList<string> ImageFlags = ["--image", "--image2", "--image3"];

    /// <summary>
    /// <c>/comfy imagine</c>'s argument list (2026-10-27, the completion survey): the <paramref name="workflows"/> while the first word is typed
    /// (unless it starts with <c>-</c>); then, while the word being typed starts with <c>-</c>, the flags not typed yet with what each takes
    /// (<c>--image2</c> and <c>--image3</c> each after the one before it), and the bare <c>--</c> for the negative (neither it nor <c>--no-negative</c> once either is typed). A flag's value and the prompt are
    /// free text. Pure.
    /// </summary>
    public static IReadOnlyList<CompletionItem> Complete(string argText, Func<IReadOnlyList<CompletionItem>> workflows)
    {
        ArgumentNullException.ThrowIfNull(argText);
        ArgumentNullException.ThrowIfNull(workflows);
        int gap = argText.LastIndexOf(' ');
        string current = argText[(gap + 1)..];
        if (gap < 0 && !current.StartsWith('-'))
        {
            return MentionCompleter.Matches(workflows(), argText);
        }

        if (!current.StartsWith('-'))
        {
            return [];
        }

        string head = gap < 0 ? "" : argText[..(gap + 1)];
        var typed = head.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => t.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        bool negative = typed.Contains(NegativeWord) || typed.Contains(NoNegativeWord);
        // --image2 only after --image, --image3 after --image2 (2026-10-27, the review): the parse refuses a gap.
        var words = Flags.Where(f => !typed.Contains(f) && !(negative && f == NoNegativeWord)
            && !(f == ImageFlags[1] && !typed.Contains(ImageFlags[0])) && !(f == ImageFlags[2] && !typed.Contains(ImageFlags[1]))).ToList();
        if (!negative)
        {
            words.Add(NegativeWord);
        }

        // Not MentionCompleter.Matches: the bare -- typed in full would close the list on the flags it starts.
        return words.Select(f => new CompletionItem(head + f, ComfyText.FlagShape(f)))
            .Where(i => i.Text.StartsWith(argText, StringComparison.OrdinalIgnoreCase) && !string.Equals(i.Text, argText, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>
    /// The value being typed after an <see cref="ImageFlags"/> flag, and the text before it; null when the line doesn't end in one. A value
    /// whose double quote is still open runs to the end, blanks and all (<see cref="FlagPattern"/> reads it so), and is
    /// <paramref name="argText"/>'s without its quote, <c>Opened</c> (2026-10-27, the review: completion stopped at a path's first blank).
    /// </summary>
    public static (string Head, string Path, bool Opened)? ImagePathAt(string argText)
    {
        ArgumentNullException.ThrowIfNull(argText);
        var match = ImageValueAtEnd().Match(argText);
        if (!match.Success)
        {
            return null;
        }

        string value = match.Groups[1].Value;
        string head = argText[..match.Groups[1].Index];
        return value.StartsWith('"') ? (head, value[1..], true) : (head, value, false);
    }

    [GeneratedRegex("""(?:^|\s)--image[23]?\s+("[^"]*|[^\s"]*)$""", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ImageValueAtEnd();

    [GeneratedRegex("""(?:^|\s)--(seed|size|steps|cfg|denoise|image[23]?|count)(?:\s+("[^"]*"|\S+))?(?=\s|$)""", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FlagPattern();

    [GeneratedRegex(@"(?:^|\s)--(?:\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex NegativeSplit();

    [GeneratedRegex(@"(?:^|\s)--no-negative(?=\s|$)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex NoNegativeFlag();

    /// <summary>The request, or the sentence for the first thing that does not read (<see cref="ComfyText.ImagineUsage"/> for nothing at all).</summary>
    public static (ComfyRequest? Request, string? Error) Parse(string args, IReadOnlyList<ComfyWorkflow> workflows, int maxCount = Settings.AppSettingsData.DefaultComfyMaxPicturesPerCall)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(workflows);
        if (string.IsNullOrWhiteSpace(args))
        {
            return (null, ComfyText.ImagineUsage);
        }

        long? seed = null;
        int? width = null, height = null, steps = null, count = null;
        double? cfg = null, denoise = null;
        // Slot order (later still on 2026-09-24, the face swap): --image, --image2, --image3.
        var images = new string?[ComfyWorkflow.MaxInputImages];
        string? error = null;
        bool noNegative = NoNegativeFlag().IsMatch(args);
        string rest = FlagPattern().Replace(NoNegativeFlag().Replace(args, " "), match =>
        {
            string flag = "--" + match.Groups[1].Value.ToLowerInvariant();
            string value = match.Groups[2].Success ? match.Groups[2].Value.Trim('"') : "";
            if (error is not null)
            {
                return " ";
            }

            // A picture's value that is a flag (--image --seed 4) is the flag forgotten, never a file named so (2026-10-27, the review).
            bool ok = !(ImageFlags.Contains(flag) && value.StartsWith("--", StringComparison.Ordinal)) && flag switch
            {
                "--seed" => TryLong(value, out seed),
                "--steps" => TryInt(value, out steps),
                "--count" => TryInt(value, out count),
                "--cfg" => TryDouble(value, out cfg),
                "--denoise" => TryDouble(value, out denoise),
                "--image" => (images[0] = value).Length > 0,
                "--image2" => (images[1] = value).Length > 0,
                "--image3" => (images[2] = value).Length > 0,
                _ => TrySize(value, out width, out height),
            };
            if (!ok)
            {
                error = ComfyText.BadFlag(flag, value);
            }

            return " ";
        });

        if (error is not null)
        {
            return (null, error);
        }

        var parts = NegativeSplit().Split(rest, 2);
        string positive = parts[0].Trim();
        string? negative = parts.Length > 1 ? parts[1].Trim() : null;
        string? workflow = null;
        int space = positive.IndexOfAny([' ', '\t']);
        string first = space < 0 ? positive : positive[..space];
        first = Llm.MentionName.Without(first, '*') ?? first;   // as ComfyStudio.Pick (2026-12-30, the last-15 review's #23); a *word that is no workflow stays the prompt's
        if (workflows.Any(w => string.Equals(w.Name, first, StringComparison.OrdinalIgnoreCase)))
        {
            workflow = first;
            positive = space < 0 ? "" : positive[(space + 1)..].Trim();
        }

        // A named workflow with no {{prompt}} (a face swap) runs on its pictures alone.
        bool promptless = workflow is not null && workflows.First(w => string.Equals(w.Name, workflow, StringComparison.OrdinalIgnoreCase)) is { TakesPrompt: false };
        if (positive.Length == 0 && !promptless)
        {
            return (null, ComfyText.ImagineUsage);
        }

        for (int i = 1; i < images.Length; i++)
        {
            if (images[i] is not null && images[i - 1] is null)
            {
                return (null, ComfyText.ImageGap("--" + ComfyWorkflow.ImageKeys[i], "--" + ComfyWorkflow.ImageKeys[i - 1]));
            }
        }

        if (noNegative && !string.IsNullOrEmpty(negative))
        {
            return (null, ComfyText.NegativeAndNoNegative);
        }

        // "" is "no negative at all"; null leaves the workflow's own.
        string? sent = noNegative ? "" : string.IsNullOrEmpty(negative) ? null : negative;
        var request = new ComfyRequest(positive, workflow, sent, Verbatim: true, seed, width, height, steps, cfg, denoise, images.OfType<string>().ToList(), count ?? 1, AnyWorkflow: true);
        return ComfyStudio.Check(request, maxCount) is { } range ? (null, range) : (request, null);
    }

    private static bool TryInt(string text, out int? value)
    {
        value = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : null;
        return value is not null;
    }

    private static bool TryLong(string text, out long? value)
    {
        value = long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? n : null;
        return value is not null;
    }

    private static bool TryDouble(string text, out double? value)
    {
        value = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) ? n : null;
        return value is not null;
    }

    private static bool TrySize(string text, out int? width, out int? height)
    {
        width = height = null;
        int x = text.IndexOfAny(['x', 'X', '*']);
        if (x <= 0 || !TryInt(text[..x], out var w) || !TryInt(text[(x + 1)..], out var h))
        {
            return false;
        }

        (width, height) = (w, h);
        return true;
    }
}
