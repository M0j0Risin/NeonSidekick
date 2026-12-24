using System.Globalization;
using NeonSidekick.Files;
using NeonSidekick.UI;

namespace NeonSidekick.ActiveDirectory;

/// <summary>
/// What a <c>/ad</c> line asks for: the verb (user, group, computer, find, ou, domain; bare words a name search), its argument, the domain, and
/// (2026-10-15, the AD gaps plan) a group's <c>members:</c>, a find's <c>type:</c>, <c>ou:</c> and <c>field:</c>, and <c>to:</c>.
/// </summary>
public sealed record DirectoryCommandArgs(string Verb, string Argument, string? Domain, bool Nested, int Days, string? Members = null, string? Type = null, string? Ou = null,
    string? Field = null, string? To = null, string? Compare = null, bool Contains = false);

/// <summary>
/// What a <c>/ad</c> line came to: the answer (the card's; null on a refusal before any read), its lines without the pane (the card unbounded, or
/// the refusal), whether it failed, the PDC emulator a locked user's "Search 4740" searches, the card's title, the line read and the domain.
/// </summary>
public sealed record DirectoryCommandResult(DirectoryAnswer? Answer, IReadOnlyList<string> Lines, bool Failed, string? LockedPdc = null, string? Title = null, DirectoryCommandArgs? Args = null, string? Domain = null);

/// <summary>
/// <c>/ad &lt;words&gt;</c> or <c>/ad user|group|memberof|computer|find|ou|domain …</c> [<c>domain:x</c>] (2026-10-15, the admin-tools plan; the AD gaps plan
/// the same day; <c>memberof</c> 2026-11-12, the memberof plan): the user's own hand over the directory, read-only, the same answers the tools give. On the pane the answer is a card in columns
/// with copy and ask (and on a locked user the "Search 4740" button, on a group the nested and users-only switches; a double-click on a row opens
/// its card); elsewhere its lines. <c>to:</c> saves a list as a CSV in the working directory: the user's own hand, so neither plan mode nor
/// *File tools* applies, but the write goes through <see cref="WorkingDirectory"/> (the sandbox and the database guard hold).
/// </summary>
public static class DirectoryCommand
{
    public const string Word = "/ad";

    public static readonly IReadOnlyList<string> Verbs = ["user", "group", "memberof", "computer", "find", "ou", "domain"];

    /// <summary>The key words lifted from anywhere on the line (only these: a name with another colon stays a name). Pinned.</summary>
    public static readonly IReadOnlyList<string> Keys = ["domain", "type", "ou", "field", "members", "to", "compare", "match"];   // match 2026-11-30 (the name search by its start)

    /// <summary>
    /// The <c>type:</c> values a verb takes, null for a verb that takes none (2026-11-12, the code review's 36: one list per verb for the parse,
    /// the keys and the completion).
    /// </summary>
    public static IReadOnlyList<string>? TypesFor(string verb) => verb switch
    {
        "find" => DirectoryQueries.FindTypes,
        "memberof" => DirectoryQueries.MemberOfTypes,
        _ => null,
    };

    /// <summary>Which verbs take which key (domain: every one).</summary>
    private static bool Takes(string verb, string key) => key switch
    {
        "domain" => true,
        "members" => verb == "group",
        "type" => TypesFor(verb) is not null,
        "field" or "ou" or "match" => verb == "find",
        "to" => verb is "group" or "memberof" or "find" or "ou",
        "compare" => verb == "memberof",   // 2026-11-16, #16: another account's groups beside this one's
        _ => false,
    };

    /// <summary>A <c>key:value</c> word of <see cref="Keys"/> (the first colon splits, so <c>to:D:\x.csv</c> keeps its drive).</summary>
    public static (string Key, string Value)? KeyWord(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        int colon = word.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0)
        {
            return null;
        }

        string key = word[..colon].ToLowerInvariant();
        return Keys.Contains(key) ? (key, word[(colon + 1)..]) : null;
    }

    public static (DirectoryCommandArgs? Args, string? Error) Parse(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        bool nested = false;
        var words = new List<string>();
        foreach (string word in CompletionWord.Words(args))
        {
            if (KeyWord(word) is { } key)
            {
                if (key.Value.Trim().Length == 0)
                {
                    // Said, never read as absent (2026-10-23, the admin review's V6: domain: searched the default domain).
                    return (null, DirectoryText.KeyNeedsValue(key.Key));
                }

                keys[key.Key] = key.Value;
            }
            else
            {
                words.Add(word);
            }
        }

        string? Key(string name) => keys.TryGetValue(name, out string? value) && value.Trim().Length > 0 ? value.Trim() : null;
        string? domain = Key("domain");
        if (words.Count == 0)
        {
            return (null, Usage);
        }

        // A verb only as the usage writes it, lower case, and domain only alone (2026-10-23, the admin review's P2: /ad Domain Admins showed the
        // domain card and /ad Group Policy Creator Owners looked up "Policy Creator Owners"); anything else is a name.
        string verb = words[0].ToLowerInvariant();
        string? match = Key("match")?.ToLowerInvariant();
        if (match is not null && !DirectoryQueries.MatchChoices.Contains(match))
        {
            return (null, Bare(DirectoryText.BadChoice("match", match, DirectoryQueries.MatchChoices)));
        }

        if (!Verbs.Contains(verb) || !string.Equals(words[0], verb, StringComparison.Ordinal) || (verb == "domain" && words.Count > 1))
        {
            // match: on bare words too (2026-11-30): /ad smi match:contains is the old search inside names and descriptions.
            string bare = string.Join(' ', words);
            if (keys.Keys.FirstOrDefault(k => k is not ("domain" or "match")) is { } stray)
            {
                return (null, KeyNotTaken(stray, "<name>"));
            }

            return DirectoryQueries.FindProblem("name", false, bare, null, null, null, redacted: false, match) is { } nameProblem
                ? (null, Bare(nameProblem))
                : (new DirectoryCommandArgs("name", bare, domain, false, 0, Contains: match == "contains"), null);
        }

        if (keys.Keys.FirstOrDefault(k => !Takes(verb, k)) is { } refused)
        {
            return (null, KeyNotTaken(refused, verb));
        }

        var rest = words.Skip(1).ToList();
        if (verb is "group" or "memberof" && rest.Count > 1 && (rest[0] == "nested" || rest[^1] == "nested"))
        {
            // nested only for a group or an account's groups, lower case, first or last (2026-10-23, the admin review's P6: lifted from any line,
            // so /ad group Nested Admins looked up "Admins").
            rest.RemoveAt(rest[0] == "nested" ? 0 : rest.Count - 1);
            nested = true;
        }

        string? to = Key("to");
        switch (verb)
        {
            case "domain":
                return (new DirectoryCommandArgs(verb, "", domain, false, 0), null);
            case "ou":
                return (new DirectoryCommandArgs(verb, string.Join(' ', rest), domain, false, 0, To: to), null);
        }

        if (rest.Count == 0)
        {
            return (null, Usage);
        }

        if (verb == "find")
        {
            string kind = rest[0].ToLowerInvariant();
            int days = DirectoryQueries.DefaultDays(kind);
            bool daysGiven = false;
            var others = rest.Skip(1).ToList();
            if (DirectoryQueries.DaysKinds.Contains(kind) && others.Count > 0 && long.TryParse(others[0], NumberStyles.None, CultureInfo.InvariantCulture, out long given))
            {
                if (given is < 1 or > 3650)
                {
                    // Out of range said so (2026-10-23, the admin review's V7: it stayed a find word, refused as "takes no words").
                    return (null, Bare(Llm.Tools.ArgumentText.OutOfRange("days", others[0], 1, 3650)));
                }

                days = (int)given;
                daysGiven = true;
                others.RemoveAt(0);
            }

            string? findWords = others.Count > 0 ? string.Join(' ', others) : null;
            string? type = Key("type")?.ToLowerInvariant();
            string? field = Key("field")?.ToLowerInvariant();
            string? ou = Key("ou");
            if (DirectoryQueries.FindProblem(kind, daysGiven, findWords, type, field, ou, redacted: false, match) is { } problem)
            {
                return (null, Bare(problem));
            }

            return (new DirectoryCommandArgs("find:" + kind, findWords ?? "", domain, false, days, Type: type, Ou: ou, Field: field, To: to, Contains: match == "contains"), null);
        }

        if (verb == "memberof")
        {
            string? kind = Key("type")?.ToLowerInvariant();
            if (kind is not null && TypesFor(verb) is { } types && !types.Contains(kind))
            {
                return (null, Bare(DirectoryText.BadChoice("type", kind, types)));
            }

            return (new DirectoryCommandArgs(verb, string.Join(' ', rest), domain, nested, 0, Type: kind, To: to, Compare: Key("compare")), null);
        }

        string? members = Key("members")?.ToLowerInvariant();
        if (members is not null && !DirectoryQueries.MemberChoices.Contains(members))
        {
            return (null, Bare(DirectoryText.BadChoice("members", members, DirectoryQueries.MemberChoices)));
        }

        return (new DirectoryCommandArgs(verb, string.Join(' ', rest), domain, nested, 0, Members: members is "all" ? null : members, To: to), null);
    }

    /// <summary>A key word on a verb that takes none of it. Pinned.</summary>
    public static string KeyNotTaken(string key, string verb) => $"{Word} {verb} takes no {key}: word";

    /// <summary>The usage line: the kinds from <see cref="DirectoryQueries.FindKinds"/>, so it can never name one the tool lacks. Pinned.</summary>
    public static string Usage =>
        "Usage: /ad <name> [match:contains] · user <name> · group <name> [nested] [members:users|computers|groups] · memberof <name> [nested] [type:"
        + string.Join('|', DirectoryQueries.MemberOfTypes) + "] [compare:<name>] · computer <name> · ou [<path>] · find "
        + string.Join('|', DirectoryQueries.FindKinds) + " [days] [words] [type:<type>] [field:<field>] [match:contains] [ou:<path>] · domain · domain:<name> and to:<file-or-folder> (a .csv file or a folder); the key words ("
        + string.Join(", ", Keys.Select(k => k + ":")) + ") may stand anywhere";

    private static string Bare(string error) => error.Replace("Error: ", "", StringComparison.Ordinal);

    /// <summary>The question a made-up <c>to</c> file is named from (<c>ad-group-staff.csv</c>).</summary>
    public static string Question(DirectoryCommandArgs line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Verb switch
        {
            "group" => "group " + line.Argument + (line.Nested ? " nested" : "") + (line.Members is { } m ? " " + m : ""),
            "memberof" => MemberOfQuestion(line.Argument, line.Nested, line.Type, line.Compare),
            "ou" => "ou " + (line.Argument.Length > 0 ? line.Argument : "tree"),
            _ when line.Verb.StartsWith("find:", StringComparison.Ordinal) => "find " + line.Verb[5..] + (line.Type is { } t ? " " + t : "") + (line.Argument.Length > 0 ? " " + line.Argument : "") + (line.Contains ? " contains" : ""),
            "name" when line.Contains => "name " + line.Argument + " contains",
            _ => line.Verb + " " + line.Argument,
        };
    }

    /// <summary>
    /// A line run: parsed, its domain, its <c>to</c> checked before any read (in <paramref name="files"/>, the working directory), the answer read
    /// under the call's deadline, the save written. The lines are the card unbounded (the Web UI's card, headless).
    /// </summary>
    public static async Task<DirectoryCommandResult> RunAsync(DirectoryAccess access, string args, CancellationToken cancellationToken, Func<WorkingDirectory?>? files = null)
    {
        ArgumentNullException.ThrowIfNull(access);
        if (access.System is null)
        {
            return Failed(DirectoryText.NoneHere);   // no directory here (since 2026-10-18 a Mac has one: the managed client)
        }

        var (line, error) = Parse(args);
        if (line is null)
        {
            return Failed(error!);
        }

        DirectorySaveTarget? target = null;
        if (line.To is { } to)
        {
            if (files?.Invoke() is not { } root)
            {
                return Failed(FileText.SaveNotHere);
            }

            var (checkedTarget, refused) = DirectoryCsv.Check(root, to, Question(line));
            if (checkedTarget is null)
            {
                return Failed(refused!);
            }

            target = checkedTarget;
        }

        var now = access.Time.GetUtcNow();
        var zone = access.Time.LocalTimeZone;
        int cap = target is null ? DirectoryLimits.MaxEntries : DirectoryLimits.MaxCounted;
        var result = await RunCardAsync(access, line.Domain, (session, source, deadline) => line.Verb switch
        {
            "user" => DirectoryQueries.UserAnswer(session, source, line.Argument, now, zone, deadline: deadline),
            "group" => DirectoryQueries.GroupAnswer(session, source, line.Argument, line.Nested, line.Members ?? "all", DirectoryLimits.MaxEntries, zone, deadline),
            // Explicit (the plan's pass 2): the default arm reads any other verb as find:<kind>.
            "memberof" when line.Compare is { } other => DirectoryQueries.MemberOfCompare(session, source, line.Argument, other, line.Type, line.Nested, DirectoryLimits.MaxEntries, zone, deadline,
                canSave: target is null && files?.Invoke() is not null),
            "memberof" => DirectoryQueries.MemberOfAnswer(session, source, line.Argument, line.Type, line.Nested, DirectoryLimits.MaxEntries, zone, deadline,
                canSave: target is null && files?.Invoke() is not null),
            "computer" => DirectoryQueries.ComputerAnswer(session, source, line.Argument, zone, deadline: deadline),
            "domain" => DirectoryQueries.DomainAnswer(session, source, deadline, zone),
            "ou" => DirectoryQueries.OuAnswer(session, source, line.Argument.Length > 0 ? line.Argument : null, DirectoryLimits.MaxEntries, deadline, cap: cap, zone: zone),
            "name" => DirectoryQueries.FindAnswer(session, source, new FindOptions("name", 0, line.Argument, DirectoryLimits.MaxEntries, Cap: cap, Contains: line.Contains), now, zone, deadline),
            _ => DirectoryQueries.FindAnswer(session, source, new FindOptions(line.Verb[5..], line.Days, line.Argument.Length > 0 ? line.Argument : null, DirectoryLimits.MaxEntries, line.Type, line.Ou, line.Field, cap, Contains: line.Contains), now, zone, deadline),
        }, Describe(line), cancellationToken, line.Verb != "memberof" ? null
            : line.Compare is { } compared ? a => DirectoryText.DescribeCompare(line.Argument, compared, line.Nested, a.AccountType, a.OtherAccountType)
            : a => DescribeMemberOf(line.Argument, line.Nested, a.AccountType)).ConfigureAwait(false);
        if (target is not null && result.Answer is { Failed: false } answer)
        {
            answer.Saved = DirectoryCsv.Save(target, answer, answer.Partial);
            result = result with { Lines = DirectoryRender.CardText(answer) };
        }

        return result with { Args = line };
    }

    /// <summary>
    /// One card read in <paramref name="domain"/> under the call's deadline (a typed line, a clicked row, a group card's switch): the answer, and on a
    /// locked user the PDC emulator.
    /// </summary>
    public static async Task<DirectoryCommandResult> RunCardAsync(DirectoryAccess access, string? domain, Func<IDirectorySession, DirectorySource, DirectoryDeadline, DirectoryAnswer> work, string title, CancellationToken cancellationToken,
        Func<DirectoryAnswer, string?>? titled = null)
    {
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(work);
        var (source, refused) = access.Domain(domain, forceRedacted: false);
        if (source is null)
        {
            return Failed(refused!);
        }

        var result = await access.RunAsync(source, (session, deadline) => work(session, source, deadline), cancellationToken).ConfigureAwait(false);
        if (result.Error is { } failed)
        {
            return Failed(failed);
        }

        var read = result.Value!;
        string? pdc = read.Kind == "user" && read.Locked ? read.Pdc : null;
        return read.Failed
            ? new DirectoryCommandResult(read, Bare(read.Error!).Split('\n'), true, null, read.CandidatesTitle ?? title, Domain: source.Domain.Name)
            : new DirectoryCommandResult(read, DirectoryRender.CardText(read), false, pdc, titled?.Invoke(read) ?? title, Domain: source.Domain.Name);
    }

    /// <summary>A clicked row's card (2026-10-15, the AD gaps plan, §6b): the object by its DN in the card's own domain.</summary>
    public static Task<DirectoryCommandResult> OpenAsync(DirectoryAccess access, string? domain, DirectoryRowTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(target);
        return RunCardAsync(access, domain, (session, source, deadline) => DirectoryQueries.Open(session, source, target, access.Time.GetUtcNow(), access.Time.LocalTimeZone, deadline, limit: DirectoryLimits.MaxEntries),
            target.Name, cancellationToken, TitleOf);
    }

    /// <summary>A card opened by a click, in the words a typed line's card has ("the user alice"), by what the object turned out to be. Pinned.</summary>
    public static string? TitleOf(DirectoryAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Self is not { } self ? null : answer.Kind switch
        {
            "user" => "the user " + self.Name,
            "group" => "the group " + self.Name,
            "computer" => "the computer " + self.Name,
            "ou" => "the OU " + self.Name,
            _ => null,
        };
    }

    /// <summary>A group card read again with its switches flipped (the card's <c>n</c> and <c>u</c>), by its DN.</summary>
    public static Task<DirectoryCommandResult> GroupAsync(DirectoryAccess access, string? domain, DirectoryRowTarget group, bool nested, string members, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(group);
        return RunCardAsync(access, domain, (session, source, deadline) =>
            DirectoryQueries.GroupAnswer(session, source, group.Name, nested, members, DirectoryLimits.MaxEntries, access.Time.LocalTimeZone, deadline, dn: group.Dn),
            DescribeGroup(group.Name, nested, members), cancellationToken);
    }

    /// <summary>
    /// An account's groups by its DN (2026-11-12, the memberof plan): a card's <c>g</c>, a memberof card's <c>n</c> switch and a picked candidate
    /// of an ambiguous <c>/ad memberof</c>; titled with the kind read (the code review's 47) and the name the card showed (49).
    /// </summary>
    public static Task<DirectoryCommandResult> MemberOfAsync(DirectoryAccess access, string? domain, DirectoryRowTarget account, bool nested, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(account);
        return RunCardAsync(access, domain, (session, source, deadline) =>
            DirectoryQueries.MemberOfAnswer(session, source, account.Name, null, nested, DirectoryLimits.MaxEntries, access.Time.LocalTimeZone, deadline, dn: account.Dn),
            DescribeMemberOf(account.Name, nested), cancellationToken, a => DescribeMemberOf(account.Name, nested, a.AccountType));
    }

    /// <summary>
    /// Two accounts' groups compared by their DNs (2026-11-16, #16): the compare card's <c>n</c>, which flips nested and keeps both accounts.
    /// </summary>
    public static Task<DirectoryCommandResult> CompareAsync(DirectoryAccess access, string? domain, DirectoryRowTarget account, DirectoryRowTarget other, bool nested, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(other);
        return RunCardAsync(access, domain, (session, source, deadline) =>
            DirectoryQueries.MemberOfCompare(session, source, account.Name, other.Name, null, nested, DirectoryLimits.MaxEntries, access.Time.LocalTimeZone, deadline, dn: account.Dn, otherDn: other.Dn),
            DirectoryText.DescribeCompare(account.Name, other.Name, nested), cancellationToken,
            a => DirectoryText.DescribeCompare(account.Name, other.Name, nested, a.AccountType, a.OtherAccountType));
    }

    /// <summary>
    /// A compare re-run with a candidate picked for its ambiguous side (2026-11-17, the review's #31): the picked DN for that side, the other side
    /// by the DN already settled or by its name, so a second ambiguous side offers its own candidates with the first kept.
    /// </summary>
    public static Task<DirectoryCommandResult> CompareAsync(DirectoryAccess access, string? domain, ComparePending pending, DirectoryRowTarget picked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(picked);
        string? dn = pending.PickingOther ? pending.Dn : picked.Dn;
        string? otherDn = pending.PickingOther ? picked.Dn : pending.OtherDn;
        return RunCardAsync(access, domain, (session, source, deadline) =>
            DirectoryQueries.MemberOfCompare(session, source, pending.Name, pending.Other, pending.Type, pending.Nested, DirectoryLimits.MaxEntries, access.Time.LocalTimeZone, deadline,
                dn: dn, otherDn: otherDn),
            DirectoryText.DescribeCompare(pending.Name, pending.Other, pending.Nested, pending.Type, pending.Type), cancellationToken,
            a => DirectoryText.DescribeCompare(pending.Name, pending.Other, pending.Nested, a.AccountType, a.OtherAccountType));
    }

    /// <summary>
    /// The words a line's last word may become (2026-10-15, the AD gaps plan: <c>key:value</c> words may stand anywhere, so the verb is the first
    /// word that is none): the verbs and the domains first; a find's kinds; a group's <c>nested</c> and <c>members:</c>; a key's values. Since
    /// 2026-12-23 (the completion review): each option offered once (#5: <c>nested</c> stands first or last, so a second one became part of the
    /// name), a find's options only those its kind takes (#17, <see cref="DirectoryQueries"/>' own tables), <c>match:</c> after
    /// a bare name and <c>domain:</c> after any verb (#26).
    /// </summary>
    public static IReadOnlyList<CompletionItem> Complete(string argText, IReadOnlyList<string> domains)
    {
        ArgumentNullException.ThrowIfNull(argText);
        ArgumentNullException.ThrowIfNull(domains);
        var named = domains.Select(d => "domain:" + CompletionWord.Quoted(d));   // one with a blank quoted (2026-12-24), or it parsed as two words
        int start = CompletionWord.WordStart(argText);
        string head = argText[..start];
        string current = argText[start..];
        var given = CompletionWord.Words(head);
        var before = given.Where(w => KeyWord(w) is null).ToList();
        IEnumerable<string> pool;
        if (current.Contains(':', StringComparison.Ordinal))
        {
            pool = current[..current.IndexOf(':', StringComparison.Ordinal)].ToLowerInvariant() switch
            {
                "domain" => named,
                // The verb's own values (the plan's pass 12), the verb read as Parse reads it, lower case only (the code review's 14).
                "type" => (before.Count > 0 && TypesFor(before[0]) is { } types ? types : DirectoryQueries.FindTypes).Select(t => "type:" + t),
                "field" => DirectoryQueries.FieldNames.Select(f => "field:" + f),
                "members" => DirectoryQueries.MemberChoices.Select(m => "members:" + m),
                "match" => DirectoryQueries.MatchChoices.Select(m => "match:" + m),
                _ => [],
            };
        }
        else if (before.Count == 0)
        {
            pool = CompletionWord.Given("domain:", given) ? Verbs : Verbs.Concat(named);
        }
        else
        {
            // The verb as Parse reads it: lower case as written; any other first word starts a name search.
            string verb = Verbs.Contains(before[0], StringComparer.Ordinal) ? before[0] : "";
            IEnumerable<string> options = verb switch
            {
                "find" when before.Count == 1 => DirectoryQueries.FindKinds,
                "find" => FindOptions(before[1].ToLowerInvariant()),
                "group" => ["nested", "members:", "to:", "domain:"],
                "memberof" => ["nested", "type:", "compare:", "to:", "domain:"],
                "ou" => ["to:", "domain:"],
                "user" or "computer" or "domain" => ["domain:"],
                _ => ["match:", "domain:"],
            };
            pool = CompletionWord.Unused(options, given);
        }

        return CompletionWord.Narrow(head, current, pool.Select(p => new CompletionItem(p, "")));
    }

    // The keys a find of this kind takes (2026-12-23, #17), from the tables FindProblem refuses by.
    private static IEnumerable<string> FindOptions(string kind)
    {
        if (DirectoryQueries.TypeKinds.Contains(kind))
        {
            yield return "type:";
        }

        if (DirectoryQueries.FieldKinds.Contains(kind))
        {
            yield return "field:";
        }

        if (DirectoryQueries.MatchKinds.Contains(kind))
        {
            yield return "match:";
        }

        if (DirectoryQueries.OuKinds.Contains(kind))
        {
            yield return "ou:";
        }

        yield return "to:";
        yield return "domain:";
    }

    private static DirectoryCommandResult Failed(string error) => new(null, [Bare(error)], true);

    /// <summary>
    /// What a <c>/ad</c> line looked up, in words: the card's title and the ask draft's subject (2026-10-15, the user's report: the draft read
    /// "Look up find:name carol"); a find held to an OU says where. <c>to:</c> is left out: where a list was saved is not what was looked up. Pinned.
    /// </summary>
    public static string Describe(DirectoryCommandArgs line)
    {
        ArgumentNullException.ThrowIfNull(line);
        string days = line.Days.ToString(CultureInfo.InvariantCulture);
        string what = line.Verb switch
        {
            "user" => "the user " + line.Argument,
            "group" => DescribeGroup(line.Argument, line.Nested, line.Members ?? "all"),
            // One type: filters both lookups, so it names both sides' kind (2026-11-17, #50).
            "memberof" when line.Compare is { } other => DirectoryText.DescribeCompare(line.Argument, other, line.Nested, line.Type, line.Type),
            "memberof" => DescribeMemberOf(line.Argument, line.Nested, line.Type),
            "computer" => "the computer " + line.Argument,
            "domain" => "the domain",
            "ou" => line.Argument.Length > 0 ? "the OU " + line.Argument : "the OU tree",
            // By the start since 2026-11-30; "hold" under match:contains and for OUs (whose search stays inside the text).
            "name" => "the accounts whose names " + (line.Contains ? "hold" : "start with") + " \"" + line.Argument + "\"",
            "find:name" => "the " + (line.Type is { } t ? DirectoryQueries.Plural(t) : "accounts") + " whose names " + (line.Contains || line.Type == "ou" ? "hold" : "start with") + " \"" + line.Argument + "\"",
            "find:field" => "the " + DirectoryQueries.Plural(line.Type ?? "user") + " whose " + (line.Field ?? "description")
                + (line.Field is { } f && AdAttributes.NameFields.Contains(f) && !line.Contains ? " starts with" : " holds") + " \"" + line.Argument + "\"",
            "find:os" => "the computers whose OS holds \"" + line.Argument + "\"",
            "find:locked" => "the locked users",
            "find:password_expiring" => "the passwords ending within " + days + " days",
            "find:disabled" => "the disabled users",
            "find:stale_users" => "the users not signed in for " + days + " days",
            "find:stale_computers" => "the computers not signed in for " + days + " days",
            "find:password_never_expires" => "the users whose password never expires",
            "find:account_expiring" => "the accounts expiring within " + days + " days",
            "find:created" => "the " + (line.Type is { } c ? DirectoryQueries.Plural(c) : "objects") + " created in the last " + days + " days",
            "find:privileged" => "the privileged accounts",
            "find:empty_groups" => "the empty groups",
            _ => line.Verb + " " + line.Argument,
        };
        return line.Ou is { } ou ? what + " in the OU " + ou : what;
    }

    /// <summary>
    /// An account's groups' card title and ask draft (2026-11-12, the memberof plan): "belongs to", since <see cref="AskDraft"/> writes
    /// "Look up … in Active Directory" and "is in" read "is in in"; the account's kind when known (the code review's 47: a draft without it
    /// asked about the user when the card showed the group of the same name). Pinned.
    /// </summary>
    public static string DescribeMemberOf(string name, bool nested, string? type = null) =>
        "the groups " + (type is null ? "" : "the " + DirectoryText.KindWord(type) + " ") + name + " belongs to" + (nested ? " at any depth" : "");

    /// <summary>
    /// The question an account's groups' CSV is named from: nested, the type and a compare's other account kept, so the direct, the nested and the
    /// compared saves differ. Pinned.
    /// </summary>
    public static string MemberOfQuestion(string name, bool nested, string? type, string? compare = null) =>
        "memberof " + name + (compare is { } c ? " compare " + c : "") + (nested ? " nested" : "") + (type is { } t ? " " + t : "");

    /// <summary>A group card's title: what its two switches show ("the users in Staff at any depth"). Pinned.</summary>
    public static string DescribeGroup(string name, bool nested, string members) => members switch
    {
        "users" or "computers" or "groups" => "the " + members + (nested ? " in " + name + " at any depth" : " directly in " + name),
        _ => "the group " + name + (nested ? " and its nested members" : ""),
    };

    /// <summary>The draft an answer's <c>ask</c> leaves: what was looked up and the domain by its entry's name and DNS name. Pinned.</summary>
    /// <remarks>What was looked up escaped and cut (2026-10-23, the admin review's L9: a card's names went in raw).</remarks>
    public static string AskDraft(string what, string domain, string dnsName) =>
        "Look up " + Llm.Tools.UntrustedText.Cut(Llm.Tools.UntrustedText.Name(what), 300) + " in Active Directory, domain " + domain + (string.Equals(domain, dnsName, StringComparison.OrdinalIgnoreCase) ? "" : " (" + dnsName + ")") + ", and explain what you find";

    /// <summary>The <c>/eventlog</c> line the "Search 4740" button opens: the Security log's lockouts on the PDC emulator.</summary>
    public static string LockoutLine(string computer) => "Security computer:" + computer + " id:4740 audit:any";

    /// <summary>The button's label. Pinned.</summary>
    public static string LockoutButton(string pdc) => "Search 4740 on " + pdc;
}
