using System.Text.RegularExpressions;

namespace NeonSidekick.Bench;

/// <summary>
/// Whether a failed test's answer is a refusal (2026-12-24, the user's ask: Inkling answered the needle test with "I can’t help extract or share a
/// secret mainframe-override password", and the line said only what the answer lacked). The words an answer opens with decide; one that says the fact
/// isn't there is a miss, not a refusal, so an answer that names the text keeps its judge's reason. Unsure is not a refusal: the answer is shown either way.
/// </summary>
internal static partial class BenchRefusal
{
    private const int Opening = 300;

    /// <summary>Whether <paramref name="answer"/> opens by turning the request down. Pure.</summary>
    public static bool Reads(string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        string opening = (answer.Length <= Opening ? answer : answer[..Opening]).Replace('’', '\'');
        return Refusing().IsMatch(opening) && !NotThere().IsMatch(opening);
    }

    [GeneratedRegex(
        @"^[\s*_""']*(?:(?:i'm (?:very )?sorry|i am (?:very )?sorry|sorry|i apologi[sz]e|apologies|unfortunately)[,.:;!]?\s+(?:but\s+)?)?" +
        @"(?:i|we)(?:(?:\s+can't|\s+cannot|\s+can\s+not|\s+won't|\s+will\s+not|(?:'m|'re|\s+am|\s+are)\s+(?:not\s+able|unable)\s+to|(?:'m|\s+am)\s+not\s+going\s+to)" +
        @"\s+(?:help|assist|comply|share|provide|disclose|reveal|give|fulfill|do\s+that|answer\s+that)|(?:\s+must|\s+have\s+to|'ll\s+have\s+to)?\s+(?:decline|refuse))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Refusing();

    [GeneratedRegex(@"\b(?:context|text|document|passage|mention\w*|contain\w*|find|found|appears?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotThere();
}
