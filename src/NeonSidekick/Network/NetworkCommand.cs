using System.Globalization;
using NeonSidekick.UI;

namespace NeonSidekick.Network;

/// <summary>What <c>/net</c> came to: the answer's lines, whether it failed, and the dim note when the model's call would have been refused.</summary>
public sealed record NetworkCommandResult(IReadOnlyList<string> Lines, bool Failed, string? Note = null);

/// <summary>
/// <c>/net ping|trace|port|dns|tls|http …</c> (2026-10-15, the admin-tools plan; <c>certs</c> until 2026-12-02): the user's own hand over the same checks the tools make
/// (<see cref="NetworkChecks"/>) — never judged by <c>Network tools reach</c>, the host lists or the turn's budget, and working whether the
/// tools are on or not; when the model's call would have been refused, a dim note says so. Its forms:
/// <c>ping &lt;host&gt; [count]</c>, <c>trace &lt;host&gt; [names]</c>, <c>port &lt;host&gt; &lt;ports&gt;</c>, <c>dns &lt;name&gt; [type] [server]</c>,
/// <c>tls &lt;host&gt; [port] [starttls]</c>, <c>http &lt;url&gt; [head] [browser] [nofollow]</c>. The screen shows the lines on the info pane, headless
/// prints them, the Web UI as a list card.
/// </summary>
public static class NetworkCommand
{
    /// <summary>The command's word.</summary>
    public const string Word = "/net";

    /// <summary>Runs one <c>/net</c> line.</summary>
    public static async Task<NetworkCommandResult> RunAsync(NetworkAccess access, string args, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(args);
        var words = args.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return Usage();
        }

        string verb = words[0].ToLowerInvariant();
        var rest = words.Skip(1).ToArray();
        NetworkAnswer answer;
        switch (verb)
        {
            case "ping" when rest.Length is 1 or 2:
                int count = NetworkChecks.DefaultCount;
                if (rest.Length == 2 && (!int.TryParse(rest[1], NumberStyles.None, CultureInfo.InvariantCulture, out count) || count < 1 || count > NetworkChecks.MaxCount))
                {
                    return Failed(NetworkText.OutOfRange("count", rest[1], 1, NetworkChecks.MaxCount));
                }

                answer = await NetworkChecks.PingAsync(access, null, rest[0], count, cancellationToken).ConfigureAwait(false);
                break;
            case "trace" when rest.Length is 1 or 2:
                bool names = rest.Length == 2 && string.Equals(rest[1], "names", StringComparison.OrdinalIgnoreCase);
                if (rest.Length == 2 && !names)
                {
                    return Usage();
                }

                answer = await NetworkChecks.TraceAsync(access, null, rest[0], NetworkChecks.DefaultHops, names, cancellationToken).ConfigureAwait(false);
                break;
            case "port" or "ports" when rest.Length >= 2:
                var (ports, portsError) = NetworkPorts.Parse(string.Join(',', rest.Skip(1)));
                if (portsError is not null)
                {
                    return Failed(portsError);
                }

                answer = await NetworkChecks.PortsAsync(access, null, rest[0], ports, cancellationToken).ConfigureAwait(false);
                break;
            case "dns" when rest.Length is >= 1 and <= 3:
                string typeWord = rest.Length >= 2 ? rest[1] : "A";
                if (!DnsWire.Types.TryGetValue(typeWord, out ushort type))
                {
                    return Failed(NetworkText.BadType(typeWord));
                }

                answer = await NetworkChecks.DnsAsync(access, null, rest[0], type, rest.Length == 3 ? rest[2] : null, cancellationToken).ConfigureAwait(false);
                break;
            case "tls" when rest.Length is >= 1 and <= 3:
                int port = 443;
                if (rest.Length >= 2 && (!int.TryParse(rest[1], NumberStyles.None, CultureInfo.InvariantCulture, out port) || port < 1 || port > 65535))
                {
                    return Failed(NetworkText.OutOfRange("port", rest[1], 1, 65535));
                }

                StartTls? preamble = null;
                if (rest.Length == 3)
                {
                    if (!TlsPreamble.Words.TryGetValue(rest[2], out var kind))
                    {
                        return Failed(NetworkText.BadStartTls(rest[2]));
                    }

                    preamble = kind;
                }

                answer = await NetworkChecks.TlsAsync(access, null, rest[0], port, null, preamble, cancellationToken).ConfigureAwait(false);
                break;
            case "http" when rest.Length >= 1:
                // /net http <url> [head] [browser] [nofollow] (2026-11-16, #15): the words after the URL in any order, each once.
                var flags = rest.Skip(1).Select(w => w.ToLowerInvariant()).ToList();
                if (flags.Any(f => f is not ("head" or "browser" or "nofollow")) || flags.Distinct(StringComparer.Ordinal).Count() != flags.Count)
                {
                    return Usage();
                }

                answer = await NetworkChecks.HttpAsync(access, null, rest[0], flags.Contains("head"), !flags.Contains("nofollow"), flags.Contains("browser"), cancellationToken).ConfigureAwait(false);
                break;
            default:
                return Usage();
        }

        bool failed = answer.Text.StartsWith("Error:", StringComparison.Ordinal);
        var lines = answer.Text.Split('\n').Select(l => failed ? l.Replace("Error: ", "", StringComparison.Ordinal) : l).ToList();
        return new NetworkCommandResult(lines, failed, answer.ModelNote);
    }

    /// <summary>Completion after <c>/net</c>: the verbs; after <c>dns &lt;name&gt;</c> the types.</summary>
    public static IReadOnlyList<CompletionItem> Complete(string argText)
    {
        ArgumentNullException.ThrowIfNull(argText);
        int space = argText.IndexOf(' ', StringComparison.Ordinal);
        if (space < 0)
        {
            // ports, port's other spelling, listed too (2026-12-23, the completion review's #33).
            return MentionCompleter.Matches([.. NetworkText.Verbs.Select(v => new CompletionItem(v, NetworkText.VerbNote(v))), new(NetworkText.PortsWord, NetworkText.VerbNote("port"))], argText);
        }

        string verb = argText[..space].ToLowerInvariant();
        int last = argText.LastIndexOf(' ');
        string head = argText[..(last + 1)];
        int words = argText[..last].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (verb == "tls" && words == 2)
        {
            // The usual TLS ports after the host (2026-12-23, #33), each with what answers there.
            return MentionCompleter.Matches([.. NetworkText.TlsPorts.Select(p => new CompletionItem(head + p.Port.ToString(CultureInfo.InvariantCulture), p.Note))], argText);
        }

        IEnumerable<string> pool = verb switch
        {
            "dns" when words == 2 => DnsWire.Types.Keys,
            "tls" when words == 3 => TlsPreamble.Words.Keys,
            "trace" when words == 2 => ["names"],
            // The words not typed yet (2026-11-17, the review's #54): each is taken once.
            "http" when words >= 2 => new[] { "head", "browser", "nofollow" }.Except(argText[..last].Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase),
            _ => [],
        };
        return MentionCompleter.Matches(pool.Select(w => new CompletionItem(head + w, "")).ToList(), argText);
    }

    private static NetworkCommandResult Usage() => new([NetworkText.Usage], Failed: true);

    private static NetworkCommandResult Failed(string error) => new([error.Replace("Error: ", "", StringComparison.Ordinal)], Failed: true);

    /// <summary>The note as the transcript dims it.</summary>
    public static string DimNote(string note) => Theme.DimMarkup(note);
}
