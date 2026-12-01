using System.Diagnostics;
using System.Globalization;
using System.Text;
using NeonSidekick.Diagnostics;
using NeonSidekick.EventLog;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.ActiveDirectory;

/// <summary>The domain's password and lockout policy: the domain head's, or a fine-grained one's.</summary>
/// <remarks><see cref="UnreadPso"/>: the fine-grained policy that applies but whose settings this account cannot read, the domain's used in its place.</remarks>
/// <remarks><c>Unread</c> (2026-10-23, the admin review's Q6): the domain head gave none of its policy, so nothing here is a fact.</remarks>
public sealed record AdPolicy(string? Name, AdInterval? MaxPasswordAge, AdInterval? LockoutDuration, long? LockoutThreshold, AdInterval? ObservationWindow, long? MinLength, long? History, bool Complex,
    string? UnreadPso = null, bool Unread = false);

/// <summary>A lockout and a password expiry worked out, and how.</summary>
public sealed record AdAccountState(bool Locked, DateTimeOffset? LockedAt, DateTimeOffset? Unlocks, bool LockedForever, string LockedHow, DateTimeOffset? PasswordSet, DateTimeOffset? Expires, bool NeverExpires, bool MustChange, string ExpiresHow);

/// <summary>
/// One <c>ad_find</c> (2026-10-15, the AD gaps plan): the kind, its days and words, the type (user, group, computer, ou, contact, service), the
/// field, the OU it is held to, how many to list, how many to read at most (<see cref="DirectoryLimits.MaxEntries"/>, or
/// <see cref="DirectoryLimits.MaxCounted"/> for a <c>to</c>) and whether the cap's note may offer a save. <paramref name="Contains"/>
/// (2026-11-30): <c>match: contains</c>, the name and name-field search inside the text (the old way, which walks); by their start without it.
/// </summary>
public sealed record FindOptions(string Kind, int Days, string? Words, int Limit, string? Type = null, string? Ou = null, string? Field = null, int Cap = DirectoryLimits.MaxEntries, bool CanSave = false, int ScanFrom = 0,
    bool Contains = false);

/// <summary>
/// The questions the directory tools answer (2026-10-15, the admin-tools plan, and the AD gaps plan the same day): a user's card, a group's
/// members, a computer's card, a structured find, an OU's tree or contents, the domain's facts — each built once as a <see cref="DirectoryAnswer"/>
/// and drawn by <see cref="DirectoryRender"/> (the tools' text), the card and the CSV. Constructed attributes are read when the domain computes
/// them (<c>msDS-User-Account-Control-Computed</c>, <c>msDS-UserPasswordExpiryTimeComputed</c>, <c>tokenGroups</c>, <c>msDS-ResultantPSO</c>)
/// and worked out from the policy when it does not (Samba sets no <c>ADS_UF_PASSWORD_EXPIRED</c>): locked when <c>lockoutTime</c> &gt; 0 and
/// the duration is forever or not yet over; the expiry never with <c>DONT_EXPIRE_PASSWORD</c> or a never-aging policy, "must change" with
/// <c>pwdLastSet</c> 0, else <c>pwdLastSet</c> + the maximum age. Every card says which way each was found. A stranger's text — names, titles,
/// descriptions, DNs — is fenced in what the model reads. Pure over <see cref="IDirectorySession"/>.
/// </summary>
public static class DirectoryQueries
{
    public const int MaxChars = 16_000;

    /// <summary>The most OUs the tree reads.</summary>
    public const int MaxTree = 500;

    // ── The choices (one list each: the refusals, /ad's words, the help's form and the schemas' enums are held to them) ─────

    public static readonly IReadOnlyList<string> FindKinds =
        ["locked", "password_expiring", "disabled", "stale_users", "stale_computers", "name", "field", "os", "password_never_expires", "account_expiring", "created", "privileged", "empty_groups"];

    public static readonly IReadOnlyList<string> FindTypes = ["user", "group", "computer", "ou", "contact", "service"];

    public static readonly IReadOnlyList<string> FieldNames = ["department", "title", "company", "office", "description", "first_name", "last_name", "initials", "middle_name"];   // the name fields since 2026-11-30

    /// <summary>How a name or a name field's words match (2026-11-30): by their start (the default, from the indexes) or inside the text.</summary>
    public static readonly IReadOnlyList<string> MatchChoices = ["starts", "contains"];

    /// <summary>The kinds <c>match</c> applies to.</summary>
    public static readonly IReadOnlyList<string> MatchKinds = ["name", "field"];

    public static readonly IReadOnlyList<string> MemberChoices = ["all", "users", "computers", "groups"];

    /// <summary>The kinds of account whose groups <c>ad_memberof</c> lists (2026-11-12, the memberof plan): <c>ad_find</c>'s words for them.</summary>
    public static readonly IReadOnlyList<string> MemberOfTypes = ["user", "group", "computer", "service"];

    public static readonly IReadOnlyList<string> WordsKinds = ["name", "field", "os"];

    public static readonly IReadOnlyList<string> DaysKinds = ["password_expiring", "account_expiring", "stale_users", "stale_computers", "created"];

    public static readonly IReadOnlyList<string> TypeKinds = ["name", "field", "created"];

    public static readonly IReadOnlyList<string> FieldKinds = ["field"];

    public static readonly IReadOnlyList<string> OuKinds = [.. FindKinds.Where(k => k != "privileged")];

    /// <summary>A kind's days when none are given, for the tool and <c>/ad</c> alike.</summary>
    public static int DefaultDays(string kind) => kind switch
    {
        "password_expiring" => 14,
        "account_expiring" or "created" => 30,
        _ => 90,
    };

    /// <summary>The fields a type has: a user and a contact all nine (the four name fields since 2026-11-30); a group, a computer, an OU and a service account a description alone.</summary>
    public static IReadOnlyList<string> FieldsFor(string type) => type is "user" or "contact" ? FieldNames : ["description"];

    /// <summary>
    /// Why a find cannot be asked as given, before anything is read; null when it can (2026-10-15, the AD gaps plan): a kind it is not, an argument
    /// the kind takes not (naming the kinds that do), words missing, a type or field it is not, a field the type has not, <c>office</c> redacted.
    /// Since 2026-11-30: a <c>match</c> that is neither starts nor contains, or on a kind that takes none; a name search of no words (a comma
    /// alone would match every object) or of more than <see cref="DirectoryLimits.MaxNameWords"/>; and <c>scan_from</c> on a search by the
    /// start, which scans nothing.
    /// </summary>
    public static string? FindProblem(string kind, bool daysGiven, string? words, string? type, string? field, string? ou, bool redacted, string? match = null, bool scanFromGiven = false)
    {
        if (!FindKinds.Contains(kind))
        {
            return DirectoryText.BadKind(kind);
        }

        if (daysGiven && !DaysKinds.Contains(kind))
        {
            return DirectoryText.NotTaken("days", kind, DaysKinds);
        }

        if (words is not null && !WordsKinds.Contains(kind))
        {
            return DirectoryText.NotTaken("words", kind, WordsKinds);
        }

        if (type is not null && !TypeKinds.Contains(kind))
        {
            return DirectoryText.NotTaken("type", kind, TypeKinds);
        }

        if (field is not null && !FieldKinds.Contains(kind))
        {
            return DirectoryText.NotTaken("field", kind, FieldKinds);
        }

        if (ou is not null && !OuKinds.Contains(kind))
        {
            return DirectoryText.NotTaken("ou", kind, OuKinds);
        }

        if (WordsKinds.Contains(kind) && words is null)
        {
            return DirectoryText.WordsNeeded(kind);
        }

        if (type is not null && !FindTypes.Contains(type))
        {
            return DirectoryText.BadChoice("type", type, FindTypes);
        }

        if (kind == "field")
        {
            if (field is null)
            {
                return DirectoryText.Missing("field");
            }

            if (!FieldNames.Contains(field))
            {
                return DirectoryText.BadChoice("field", field, FieldNames);
            }

            string of = type ?? "user";
            if (!FieldsFor(of).Contains(field))
            {
                return DirectoryText.FieldNotForType(field, of, FieldsFor(of));
            }

            if (field == "office" && redacted)
            {
                return DirectoryText.OfficeRedacted;
            }
        }

        if (match is not null)
        {
            if (!MatchChoices.Contains(match))
            {
                return DirectoryText.BadChoice("match", match, MatchChoices);
            }

            if (!MatchKinds.Contains(kind))
            {
                return DirectoryText.NotTaken("match", kind, MatchKinds);
            }
        }

        bool contains = match == "contains";
        bool byName = kind == "name" && type != "ou";
        bool byNameField = kind == "field" && field is not null && AdAttributes.NameFields.Contains(field);
        if ((byName || byNameField) && words is not null)
        {
            int count = LdapFilter.NameWords(words).Length;
            if (count == 0)
            {
                return DirectoryText.WordsNeeded(kind);
            }

            if (count > DirectoryLimits.MaxNameWords && !contains)
            {
                return DirectoryText.TooManyWords(DirectoryLimits.MaxNameWords);
            }
        }

        if (scanFromGiven && ((byName && !contains) || byNameField))
        {
            return DirectoryText.ScanFromNeedsContains;
        }

        return null;
    }

    // ── Lookups ─────────────────────────────────────────────────────────────

    /// <summary>The most candidates an ambiguous name lists; one more is read to tell "these" from "these and more" (Q13).</summary>
    public const int MaxCandidates = 20;

    /// <summary>The one object a name means; the candidates when several match; null for none.</summary>
    public static (DirectoryEntry? Found, IReadOnlyList<string> Candidates) One(IDirectorySession session, string baseDn, string filter, IReadOnlyList<string> attributes)
    {
        var (found, candidates) = OneOf(session, baseDn, filter, attributes);
        return (found, candidates.Take(MaxCandidates).Select(CandidateLine).ToList());
    }

    /// <summary>
    /// <see cref="One"/>'s entries: the one, or the candidates as entries (the card offers them). Up to <see cref="MaxCandidates"/> + 1 are read
    /// (2026-10-23, the admin review's Q13: 20 were read and listed as if they were all); more than <see cref="MaxCandidates"/> means "and more".
    /// </summary>
    public static (DirectoryEntry? Found, IReadOnlyList<DirectoryEntry> Candidates) OneOf(IDirectorySession session, string baseDn, string filter, IReadOnlyList<string> attributes, TimeSpan? timeLimit = null)
    {
        var results = session.Search(baseDn, DirectoryScope.Subtree, filter, attributes, MaxCandidates + 1, paged: false, timeLimit);
        return results.Entries.Count switch
        {
            0 => (null, []),
            1 => (results.Entries[0], []),
            _ => (null, results.Entries),
        };
    }

    private static string CandidateLine(DirectoryEntry e) => (e.Text("sAMAccountName") ?? AdValues.FirstName(e.Dn)) + "  " + UntrustedText.Fenced(UntrustedText.Cut(e.Dn, 300));

    /// <summary>A name several accounts share (2026-10-15, the AD gaps plan): the model's refusal as ever, and the candidates as a list the card offers.</summary>
    private static DirectoryAnswer Ambiguous(string name, IReadOnlyList<DirectoryEntry> candidates)
    {
        bool more = candidates.Count > MaxCandidates;
        var shown = candidates.Take(MaxCandidates).ToList();
        return new DirectoryAnswer
        {
            Error = DirectoryText.Ambiguous(name, shown.Select(CandidateLine).ToList(), more),
            Candidates = CandidatesTable(shown),
            CandidatesTitle = DirectoryText.AmbiguousTitle(name, shown.Count),
        };
    }

    /// <summary>The candidates as the card lists them, each row opening its object.</summary>
    private static DirectoryTable CandidatesTable(IReadOnlyList<DirectoryEntry> shown)
    {
        var table = new DirectoryTable([new(DirectoryText.ColAccount), new(DirectoryText.ColName, Flexible: true), new(DirectoryText.ColOu, Flexible: true)]);
        foreach (var e in shown)
        {
            table.Rows.Add(new DirectoryRow(CandidateLine(e), [e.Text("sAMAccountName"), Display(e), AdValues.Parent(e.Dn)], e.Dn, Display(e), Opens: true));
        }

        return table;
    }

    /// <summary>
    /// A name nothing matched exactly (2026-11-30, the user's ask): the objects of <paramref name="kindTerm"/> whose names start with its words,
    /// read as <see cref="OneOf"/> reads (<see cref="MaxCandidates"/> + 1, the call's time), listed as the error and a table the card opens; the
    /// plain <c>NotFound</c> when none start so, the name was an exact form (<c>DOMAIN\name</c>, a UPN), has no words or too many, or the
    /// extra search timed out or failed.
    /// </summary>
    private static DirectoryAnswer NotFoundOrNear(IDirectorySession session, string baseDn, string kindTerm, string what, string name, string where, DirectoryDeadline deadline)
    {
        var notFound = DirectoryAnswer.Refused(DirectoryText.NotFound(what, name, where));
        int words = LdapFilter.NameWords(name).Length;
        if (name.Contains('\\', StringComparison.Ordinal) || name.Contains('@', StringComparison.Ordinal) || words == 0 || words > DirectoryLimits.MaxNameWords || !deadline.CanStart)
        {
            return notFound;
        }

        DirectoryResults read;
        try
        {
            read = session.Search(baseDn, DirectoryScope.Subtree, "(&" + kindTerm + LdapFilter.NameStartsTerms(name) + ")", AdAttributes.NameRow, MaxCandidates + 1, paged: false, deadline.Limit);
        }
        catch (DirectoryException)
        {
            return notFound;
        }

        if (read.TimedOut || read.Entries.Count == 0)
        {
            return notFound;
        }

        bool more = read.Entries.Count > MaxCandidates;
        var shown = read.Entries.Take(MaxCandidates).ToList();
        return new DirectoryAnswer
        {
            Error = DirectoryText.NotFoundNear(what, name, where, shown.Select(CandidateLine).ToList(), more),
            Candidates = CandidatesTable(shown),
            CandidatesTitle = DirectoryText.NearTitle(name, shown.Count),
        };
    }

    /// <summary>
    /// The domain's head, where its policy, its roles, its PSOs and its SID live (2026-10-23, the admin review's H1): the base itself when none is
    /// configured; else the base's own <c>DC=</c> part, or the domain's name as a DN when it has none. A configured <c>baseDn</c> (an OU) read
    /// as the head left the policy unread (a stale <c>lockoutTime</c> read as locked), the roles "?", no PSOs and no Domain or Enterprise
    /// Admins in <c>privileged</c>. Read from the base since the branch review of 2026-10-23 (DP7): the root DSE's
    /// <c>defaultNamingContext</c> cost a round trip on every answer, and was another domain's head for an OU of a child domain read through a
    /// parent's DC or a global catalog.
    /// </summary>
    public static string HeadOf(IDirectorySession session, DirectoryDomain domain)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(domain);
        if (string.IsNullOrWhiteSpace(domain.Config.BaseDn))
        {
            return domain.BaseDn;
        }

        return AdValues.DomainPart(domain.BaseDn) is { Length: > 0 } head ? head : AdValues.DomainDn(domain.DomainName);
    }

    /// <summary>
    /// The domain head's policy, and a fine-grained one's over it when <paramref name="psoDn"/> names one that can be read. A PSO this account
    /// reads the object of but none of its settings (an ordinary account on Samba, 2026-10-15; <see cref="SettingsUnreadable"/>) or may not read at
    /// all is the domain's policy with <see cref="AdPolicy.UnreadPso"/> naming it (2026-10-20, a review's finding: its all-null intervals had read a
    /// stale <c>lockoutTime</c> as locked forever); <paramref name="domain"/>, when the caller has the domain's already, saves the head's read.
    /// </summary>
    public static AdPolicy Policy(IDirectorySession session, string baseDn, string? psoDn, DirectoryDeadline deadline = default, AdPolicy? domain = null)
    {
        string? unread = null;
        if (psoDn is { Length: > 0 })
        {
            unread = AdValues.FirstName(psoDn);
            try
            {
                var pso = session.Search(psoDn, DirectoryScope.Base, "(objectClass=*)", AdAttributes.PasswordSettings, 1, paged: false, deadline.Limit);
                if (pso.Entries.Count > 0)
                {
                    var p = pso.Entries[0];
                    unread = p.Text("name") ?? unread;
                    if (!SettingsUnreadable(p))
                    {
                        return new AdPolicy(unread, AdValues.Interval(p.Text("msDS-MaximumPasswordAge")), AdValues.Interval(p.Text("msDS-LockoutDuration")),
                            AdValues.Integer(p.Text("msDS-LockoutThreshold")), AdValues.Interval(p.Text("msDS-LockoutObservationWindow")), AdValues.Integer(p.Text("msDS-MinimumPasswordLength")), null, false);
                    }
                }
            }
            catch (DirectoryException)
            {
                // A PSO the account may not read: the domain's policy below.
            }
        }

        var fallback = domain ?? DomainPolicy(session, baseDn, deadline);
        return unread is null ? fallback : fallback with { Name = null, UnreadPso = unread };
    }

    /// <summary>
    /// Whether a PSO's entry came back without its settings (every one is a must-have of <c>msDS-PasswordSettings</c>, so none read means none
    /// readable). Shared by the user's policy and the domain card's list.
    /// </summary>
    private static bool SettingsUnreadable(DirectoryEntry p) =>
        p.Text("msDS-PasswordSettingsPrecedence") is null && p.Text("msDS-MaximumPasswordAge") is null && p.Text("msDS-MinimumPasswordLength") is null
        && p.Text("msDS-LockoutDuration") is null && p.Text("msDS-LockoutThreshold") is null;

    /// <summary>
    /// Each account's policy for a find (2026-10-20, a review's finding: <c>locked</c> read a PSO per candidate and <c>password_expiring</c> none):
    /// the domain's once, each PSO once by its DN; null when one not yet read cannot start under the deadline.
    /// </summary>
    private sealed class PolicyCache(IDirectorySession session, string baseDn, DirectoryDeadline deadline)
    {
        private readonly Dictionary<string, AdPolicy> _psos = new(StringComparer.OrdinalIgnoreCase);
        private AdPolicy? _domain;

        public AdPolicy? For(DirectoryEntry account)
        {
            if (_domain is null)
            {
                if (!deadline.CanStart)
                {
                    return null;
                }

                _domain = DomainPolicy(session, baseDn, deadline);
            }

            if (account.Text("msDS-ResultantPSO") is not { Length: > 0 } pso)
            {
                return _domain;
            }

            if (_psos.TryGetValue(pso, out var known))
            {
                return known;
            }

            if (!deadline.CanStart)
            {
                return null;
            }

            return _psos[pso] = Policy(session, baseDn, pso, deadline, _domain);
        }
    }

    private static AdPolicy DomainPolicy(IDirectorySession session, string baseDn, DirectoryDeadline deadline)
    {
        var head = session.Search(baseDn, DirectoryScope.Base, "(objectClass=*)", AdAttributes.DomainHead, 1, paged: false, deadline.Limit);
        if (head.Entries.Count == 0)
        {
            return new AdPolicy(null, null, null, null, null, null, null, false, Unread: true);
        }

        var h = head.Entries[0];
        long properties = AdValues.Integer(h.Text("pwdProperties")) ?? 0;
        return new AdPolicy(null, AdValues.Interval(h.Text("maxPwdAge")), AdValues.Interval(h.Text("lockoutDuration")), AdValues.Integer(h.Text("lockoutThreshold")),
            AdValues.Interval(h.Text("lockOutObservationWindow")), AdValues.Integer(h.Text("minPwdLength")), AdValues.Integer(h.Text("pwdHistoryLength")), (properties & 1) != 0);
    }

    /// <summary>A user's lockout and password expiry: the computed attributes first, the policy's arithmetic after. Pure.</summary>
    public static AdAccountState State(DirectoryEntry user, AdPolicy policy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(policy);
        int uac = (int)(AdValues.Integer(user.Text("userAccountControl")) ?? 0);
        var lockedAt = AdValues.FileTime(user.Text("lockoutTime"));
        bool locked;
        bool forever = policy.LockoutDuration is { Endless: true };
        DateTimeOffset? unlocks = null;
        string lockedHow;
        if (AdValues.Integer(user.Text("msDS-User-Account-Control-Computed")) is { } computed)
        {
            locked = (computed & AdValues.Lockout) != 0;
            lockedHow = DirectoryText.Computed;
        }
        else
        {
            locked = lockedAt is { } at && (forever || policy.LockoutDuration?.Span is not { } span || AdValues.Plus(at, span) is not { } ends || now < ends);
            lockedHow = DirectoryText.WorkedOut;
        }

        if (locked && lockedAt is { } since && !forever && policy.LockoutDuration?.Span is { } duration)
        {
            unlocks = AdValues.Plus(since, duration);
        }

        var set = AdValues.FileTime(user.Text("pwdLastSet"));
        // A zero pwdLastSet is a change at next sign-in only for an account whose password can expire (2026-10-23, the admin review's H3:
        // MS-ADTS sets PASSWORD_EXPIRED without DONT_EXPIRE_PASSWD, SMARTCARD_REQUIRED or a trust bit; a smart-card account read as expired);
        // the computed bit, when the server gives it, has the last word.
        bool mustChange = AdValues.Integer(user.Text("pwdLastSet")) == 0 && (uac & (AdValues.DontExpirePassword | AdValues.SmartcardRequired | AdValues.TrustAccounts)) == 0
            && (AdValues.Integer(user.Text("msDS-User-Account-Control-Computed")) is not { } bits || (bits & AdValues.PasswordExpired) != 0);
        bool neverExpires = (uac & AdValues.DontExpirePassword) != 0;
        DateTimeOffset? expires = null;
        string expiresHow;
        string? computedExpiry = user.Text("msDS-UserPasswordExpiryTimeComputed");
        if (computedExpiry is not null && !mustChange)
        {
            expires = AdValues.FileTime(computedExpiry);
            neverExpires |= expires is null;
            expiresHow = DirectoryText.Computed;
        }
        else
        {
            expiresHow = DirectoryText.WorkedOut;
            if (policy.MaxPasswordAge is { Endless: true })
            {
                neverExpires = true;
            }
            else if (!neverExpires && !mustChange && set is { } s && policy.MaxPasswordAge?.Span is { } age)
            {
                expires = AdValues.Plus(s, age);
                neverExpires = expires is null;   // an age past the calendar's end never comes
            }
        }

        return new AdAccountState(locked, lockedAt, unlocks, locked && forever, lockedHow, set, expires, neverExpires && !mustChange, mustChange, expiresHow);
    }

    /// <summary>The PDC emulator's DNS name: the domain head's <c>fSMORoleOwner</c> (an NTDS Settings object) → its server's <c>dNSHostName</c>.</summary>
    public static string? RoleHolder(IDirectorySession session, string objectDn, DirectoryDeadline deadline = default)
    {
        try
        {
            if (!deadline.CanStart)
            {
                return null;
            }

            var holder = session.Search(objectDn, DirectoryScope.Base, "(objectClass=*)", ["fSMORoleOwner"], 1, paged: false, deadline.Limit);
            if (holder.Entries.Count == 0 || holder.Entries[0].Text("fSMORoleOwner") is not { } ntds)
            {
                return null;
            }

            string server = AdValues.Parent(ntds);
            if (!deadline.CanStart)
            {
                return AdValues.FirstName(server);
            }

            var host = session.Search(server, DirectoryScope.Base, "(objectClass=*)", ["dNSHostName"], 1, paged: false, deadline.Limit);
            return host.Entries.Count > 0 ? host.Entries[0].Text("dNSHostName") ?? AdValues.FirstName(server) : AdValues.FirstName(server);
        }
        catch (DirectoryException)
        {
            return null;
        }
    }

    /// <summary>
    /// The groups an account is in: <c>tokenGroups</c> (a base read, nested, security groups only) resolved 50 SIDs at a time, with the direct
    /// <c>memberOf</c> added so a distribution group shows (2026-10-15, the AD gaps plan); the direct <c>memberOf</c> and the primary group (by
    /// RID) when the domain gives no <c>tokenGroups</c>. Each by its name and DN, by name.
    /// </summary>
    public static (IReadOnlyList<(string Name, string Dn)> Groups, bool Nested, bool Partial, bool Stopped) GroupsOf(IDirectorySession session, string baseDn, DirectoryEntry entry, DirectoryDeadline deadline = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        bool stopped = false;
        var token = session.Search(entry.Dn, DirectoryScope.Base, "(objectClass=*)", ["tokenGroups"], 1, paged: false, deadline.Limit);
        var sids = token.Entries.Count > 0 ? token.Entries[0].Values("tokenGroups") : [];
        var (memberOf, partial) = entry.ValuesOrFirstRange("memberOf");
        var groups = new Dictionary<string, (string Name, string Dn)>(StringComparer.OrdinalIgnoreCase);
        foreach (var batch in sids.Chunk(DirectoryLimits.SidBatch))
        {
            if (groups.Count >= DirectoryLimits.MaxEntries || !deadline.CanStart)
            {
                // Said, not silent (2026-10-23, the admin review's Q5: "groups (50, nested)" with most of the SIDs never resolved).
                stopped = true;
                break;
            }

            var found = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.BySids(batch), ["sAMAccountName", "cn"], DirectoryLimits.SidBatch, paged: false, deadline.Limit);
            foreach (var e in found.Entries)
            {
                groups[e.Dn] = (e.Text("sAMAccountName") ?? e.Text("cn") ?? AdValues.FirstName(e.Dn), e.Dn);
            }
        }

        foreach (string dn in memberOf)
        {
            groups.TryAdd(dn, (AdValues.FirstName(dn), dn));
        }

        if (sids.Count == 0 && PrimaryGroupOf(session, baseDn, entry, deadline) is { } primary)
        {
            groups.TryAdd(primary.Dn, primary);
        }

        return (groups.Values.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList(), sids.Count > 0, partial, stopped);
    }

    /// <summary>An account's primary group (its <c>primaryGroupID</c> under its own SID's domain), by name and DN; null when it has none or none reads.</summary>
    public static (string Name, string Dn)? PrimaryGroupOf(IDirectorySession session, string baseDn, DirectoryEntry entry, DirectoryDeadline deadline = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (PrimaryGroupSid(entry) is not { } group)
        {
            return null;
        }

        var found = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.BySids([group]), ["sAMAccountName", "cn"], 1, paged: false, deadline.Limit);
        return found.Entries.Count > 0 ? (found.Entries[0].Text("sAMAccountName") ?? found.Entries[0].Text("cn") ?? AdValues.FirstName(found.Entries[0].Dn), found.Entries[0].Dn) : null;
    }

    // ── A user ──────────────────────────────────────────────────────────────

    public static string User(IDirectorySession session, DirectorySource source, string name, DateTimeOffset now, TimeZoneInfo zone, DirectoryDeadline deadline = default) =>
        DirectoryRender.ForModel(UserAnswer(session, source, name, now, zone, deadline: deadline));

    /// <summary>A user's card, by a name or (a clicked row) by its DN.</summary>
    public static DirectoryAnswer UserAnswer(IDirectorySession session, DirectorySource source, string name, DateTimeOffset now, TimeZoneInfo zone, string? dn = null, DirectoryDeadline deadline = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        string baseDn = source.Domain.BaseDn;
        var (user, candidates) = OneOf(session, baseDn, dn is null ? LdapFilter.UserByName(name, source.Domain.DomainName) : LdapFilter.ByDn("(&" + LdapFilter.Users + ")", dn), AdAttributes.User, deadline.Limit);
        if (user is null)
        {
            return candidates.Count > 0 ? Ambiguous(name, candidates)
                : dn is null ? NotFoundOrNear(session, baseDn, "(&" + LdapFilter.Users + ")", "user", name, source.Where, deadline)   // close matches since 2026-11-30
                : DirectoryAnswer.Refused(DirectoryText.Gone(name, source.Where));
        }

        string head = HeadOf(session, source.Domain);
        var policy = Policy(session, head, user.Text("msDS-ResultantPSO"), deadline);
        var state = State(user, policy, now);
        int uac = (int)(AdValues.Integer(user.Text("userAccountControl")) ?? 0);
        string account = user.Text("sAMAccountName") ?? name;
        var answer = Start("user", now, zone);
        answer.Self = new DirectoryRowTarget(user.Dn, account);
        // An account past its expiry cannot sign in (2026-10-23, the admin review's H11: it read "enabled").
        bool expired = AdValues.FileTime(user.Text("accountExpires")) is { } accountEnds && accountEnds <= now;
        answer.Head = $"User {Plain(account)} in {source.Where}: " + ((uac & AdValues.AccountDisable) != 0 ? "disabled" : "enabled") + (expired ? ", " + DirectoryText.AccountExpiredWord : "") + (state.Locked ? ", locked" : "");
        Add(answer, "name", Fence(user.Text("displayName") ?? user.Text("cn") ?? "") + (user.Text("userPrincipalName") is { } upn ? " · upn " + Fence(upn) : "") + (user.Text("mail") is { } mail ? " · mail " + Fence(mail) : ""));
        // The name's parts (2026-11-30, the name search by first and last name): only those set; none for most service accounts.
        var nameParts = new List<string>();
        foreach (var (word, attribute) in (ReadOnlySpan<(string, string)>)[("first", "givenName"), ("middle", "middleName"), ("initials", "initials"), ("last", "sn")])
        {
            if (user.Text(attribute) is { Length: > 0 } part)
            {
                nameParts.Add(word + " " + Fence(part));
            }
        }

        if (nameParts.Count > 0)
        {
            Add(answer, DirectoryText.NamePartsLabel, string.Join(" · ", nameParts));
        }

        Add(answer, "dn", Fence(user.Dn));
        if (state.Locked)
        {
            answer.Pdc = RoleHolder(session, head, deadline);
            string pdc = answer.Pdc ?? "the PDC emulator";
            Add(answer, DirectoryText.LockedLabel, (state.LockedAt is { } at ? "since " + Time(at, zone) : "yes") + (state.LockedForever ? ", " + DirectoryText.ForeverWord : state.Unlocks is { } unlocks ? ", unlocks " + Time(unlocks, zone) : "")
                + " (" + state.LockedHow + "); " + DirectoryText.LockoutSource(pdc));
        }

        if (AdValues.Integer(user.Text("badPwdCount")) is { } bad && bad > 0)
        {
            Add(answer, "bad passwords", bad.ToString(CultureInfo.InvariantCulture) + (AdValues.FileTime(user.Text("badPasswordTime")) is { } last ? ", last " + Time(last, zone) : "") + " (this DC's count)");
        }

        Add(answer, "password", (state.PasswordSet is { } set ? "set " + Time(set, zone) + ", " : "")
            + (state.MustChange ? DirectoryText.MustChange : state.NeverExpires ? "never expires" : state.Expires is { } expires ? (expires < now ? "expired " : "expires ") + Time(expires, zone) : "expiry unknown")
            + " (" + state.ExpiresHow + ")");
        Add(answer, "policy", policy.Name is { } pso ? "fine-grained: " + Fence(pso)
            : policy.UnreadPso is { } unread ? DirectoryText.PolicyUnreadOver(Fence(unread))
            : user.Text("msDS-ResultantPSO") is null ? DirectoryText.DomainPolicyMaybe : "the domain policy");
        Add(answer, "last sign-in", (AdValues.FileTime(user.Text("lastLogonTimestamp")) is { } logon ? Time(logon, zone) : DirectoryText.NeverWord) + " (" + DirectoryText.StaleNote + ")");
        Add(answer, "account expires", AdValues.FileTime(user.Text("accountExpires")) is { } ends ? Time(ends, zone) : DirectoryText.NeverWord);
        foreach (string field in (string[])["title", "department", "company", "description"])
        {
            if (user.Text(field) is { } value)
            {
                Add(answer, field, Fence(Free(value, source.Redacted)!));
            }
        }

        if (user.Text("manager") is { } manager)
        {
            answer.Fields.Add(new DirectoryField("manager", Fence(AdValues.FirstName(manager)), new DirectoryRowTarget(manager, AdValues.FirstName(manager))));
        }

        var (reports, reportsPartial) = user.ValuesOrFirstRange("directReports");
        if (reports.Count > 0)
        {
            var sorted = reports.OrderBy(AdValues.FirstName, StringComparer.OrdinalIgnoreCase).ToList();
            string label = "direct reports (" + reports.Count.ToString(CultureInfo.InvariantCulture) + (reportsPartial ? "+" : "") + ")";
            answer.Fields.Add(new DirectoryField(label, string.Join(", ", sorted.Take(50).Select(r => Fence(AdValues.FirstName(r)))) + (sorted.Count > 50 ? " and more" : ""),
                Links: LinkTable(label, sorted.Take(50).Select(r => (AdValues.FirstName(r), r)))));
        }

        Add(answer, "ou", Fence(AdValues.Parent(user.Dn)));
        var flags = AdValues.Flags(uac).Where(f => f != "disabled").ToList();
        if (flags.Count > 0)
        {
            Add(answer, "flags", string.Join(", ", flags));
        }

        if (!source.Redacted)
        {
            foreach (string field in AdAttributes.Personal)
            {
                if (user.Text(field) is { } value)
                {
                    Add(answer, field, Fence(Free(value, source.Redacted)!));
                }
            }
        }

        var (groups, nested, partial, groupsStopped) = GroupsOf(session, baseDn, user, deadline);
        string groupsLabel = "groups (" + groups.Count.ToString(CultureInfo.InvariantCulture) + (nested ? ", nested" : ", direct") + ")";
        answer.Fields.Add(new DirectoryField(groupsLabel, string.Join(", ", groups.Take(200).Select(g => Fence(g.Name))) + (groups.Count > 200 ? " and more" : ""),
            Links: LinkTable(groupsLabel, groups.Take(200))));
        if (source.Redacted)
        {
            answer.Notes.Add("phones, addresses and employee numbers left out (redacted)");
        }

        if (partial || reportsPartial)
        {
            answer.Notes.Add(DirectoryText.FirstRangeNote);
        }

        if (groupsStopped)
        {
            answer.Partial = true;
            answer.Notes.Add(DirectoryText.GroupsNotAllRead);
        }

        // The card's list is the first 200, tokenGroups' security groups and the direct distribution ones (2026-11-12, the memberof plan): a cut,
        // a short read, or a nested list (which holds no nested distribution group, the code review's 34) points at the tool that reads them all.
        if (nested || groups.Count > 200 || partial || groupsStopped)
        {
            answer.Notes.Add(DirectoryText.MemberOfPointer);
        }

        return answer;
    }

    /// <summary>A card's link list (a user's groups, its reports, a group's <c>member of</c>): one column, every row opening its own card.</summary>
    private static DirectoryTable LinkTable(string title, IEnumerable<(string Name, string Dn)> links)
    {
        var table = new DirectoryTable([new(DirectoryText.ColName, Flexible: true)], list: false) { Title = title };
        foreach (var (linkName, dn) in links)
        {
            table.Rows.Add(new DirectoryRow(Fence(linkName), [linkName], dn, linkName, Opens: true));
        }

        return table;
    }

    // ── A group ─────────────────────────────────────────────────────────────

    public static string Group(IDirectorySession session, DirectorySource source, string name, bool nested, int limit) =>
        DirectoryRender.ForModel(GroupAnswer(session, source, name, nested, "all", limit));

    /// <summary>
    /// A group's card and members (2026-10-15, the AD gaps plan, §1): its type, owner, mail, creation and the groups it is in (every one above it
    /// with <paramref name="nested"/>), then its members — direct, or at any depth through the groups below it, each with the group that brings it
    /// in — and the members by primary group, every one read (up to <see cref="DirectoryLimits.MaxCounted"/>), sorted by account, the first
    /// <paramref name="limit"/> listed; <paramref name="members"/> one kind alone (<see cref="MemberChoices"/>).
    /// </summary>
    public static DirectoryAnswer GroupAnswer(IDirectorySession session, DirectorySource source, string name, bool nested, string members, int limit, TimeZoneInfo? zone = null,
        DirectoryDeadline deadline = default, bool canSave = false, string? dn = null, int cap = DirectoryLimits.MaxCounted)
    {
        ArgumentNullException.ThrowIfNull(source);
        zone ??= TimeZoneInfo.Utc;
        string baseDn = source.Domain.BaseDn;
        var (group, candidates) = OneOf(session, baseDn, dn is null ? LdapFilter.GroupByName(name, source.Domain.DomainName) : LdapFilter.ByDn(LdapFilter.Groups, dn), AdAttributes.Group, deadline.Limit);
        if (group is null)
        {
            return candidates.Count > 0 ? Ambiguous(name, candidates) : DirectoryAnswer.Refused(dn is null ? DirectoryText.NotFound("group", name, source.Where) : DirectoryText.Gone(name, source.Where));
        }

        string head = HeadOf(session, source.Domain);
        var walk = Walk(session, baseDn, head, [group], nested, members, cap, deadline);
        // A cycle (A holds B, B holds A) brings the group back in through a nested one: never listed or counted as its own member (2026-10-20, a review's finding).
        var listed = walk.Members.Values.Where(m => Wanted(m, members) && !string.Equals(m.Dn, group.Dn, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => SortKey(m), StringComparer.OrdinalIgnoreCase).ToList();
        int total = listed.Count;
        int direct = listed.Count(m => m.Direct);
        int primary = listed.Count(m => !m.Direct && m.Primary);
        int through = total - direct - primary;
        string noun = members switch { "users" => "user", "computers" => "computer", "groups" => "group", _ => "member" } + (total == 1 ? "" : "s");
        string count = total.ToString("N0", CultureInfo.InvariantCulture) + (walk.Cut ? "+" : "");
        string paren = nested ? " (" + direct.ToString("N0", CultureInfo.InvariantCulture) + " direct, " + through.ToString("N0", CultureInfo.InvariantCulture) + " through other groups"
                + (primary > 0 ? ", " + primary.ToString("N0", CultureInfo.InvariantCulture) + " by primary group" : "") + ")"
            : primary > 0 ? " (" + direct.ToString("N0", CultureInfo.InvariantCulture) + " in its member list, " + primary.ToString("N0", CultureInfo.InvariantCulture) + " by primary group)" : "";
        var answer = Start("group", deadline.Now, zone);
        string account = group.Text("sAMAccountName") ?? name;
        answer.Self = new DirectoryRowTarget(group.Dn, account);
        // Groups left unwalked are a partial answer too (2026-10-23, the admin review's Q3: a CSV of a 300-group nesting was saved as complete).
        answer.Partial = walk.Cut || walk.TimedOut || walk.GroupsCut;
        answer.Head = $"Group {Fence(account)} in {source.Where}: {count} {noun}, " + (nested ? "nested" : "direct") + paren
            + (total > limit ? "; " + DirectoryText.FirstListed(limit, canSave) : "")
            + (walk.Cut ? "; " + DirectoryText.CapNote(cap, false) : "")
            + (walk.TimedOut ? "; " + DirectoryText.StoppedAtTimeLimit : "")
            + (walk.GroupsCut ? "; " + DirectoryText.GroupsNotWalked : "");
        if (group.Text("description") is { } description)
        {
            Add(answer, "description", Fence(Free(description, source.Redacted)!));
        }

        if (AdValues.Integer(group.Text("groupType")) is { } type)
        {
            Add(answer, "type", AdValues.GroupKind(type));
        }

        if (group.Text("managedBy") is { } owner)
        {
            answer.Fields.Add(new DirectoryField("managed by", Fence(AdValues.FirstName(owner)), new DirectoryRowTarget(owner, AdValues.FirstName(owner))));
        }

        if (group.Text("mail") is { } mail)
        {
            Add(answer, "mail", Fence(mail));
        }

        if (AdValues.GeneralizedTime(group.Text("whenCreated")) is { } created)
        {
            Add(answer, "created", Time(created, zone));
        }

        AddMemberOf(session, answer, group, head, nested, deadline);
        var table = new DirectoryTable([new(DirectoryText.ColName, Flexible: true), new(DirectoryText.ColKind), new(DirectoryText.ColAccount), new(DirectoryText.ColVia, Flexible: true)])
        {
            Shown = limit,
            CutReserve = 600,
            CutNote = left => "… " + left.ToString(CultureInfo.InvariantCulture) + " more; lower limit or ask for one member",
        };
        foreach (var m in listed)
        {
            string via = m.Direct ? (nested ? DirectoryText.DirectWord : "") : m.Primary ? m.PrimaryGroup + " (" + DirectoryText.PrimaryGroupWord + ")" : m.Via.Count > 0 ? m.Via[0] + (m.Via.Count > 1 ? " +" + (m.Via.Count - 1).ToString(CultureInfo.InvariantCulture) : "") : "";
            string viaModel = m.Direct ? (nested ? " " + DirectoryText.DirectWord : "")
                : m.Primary ? " via " + Fence(m.PrimaryGroup ?? "") + " (" + DirectoryText.PrimaryGroupWord + ")"
                : m.Via.Count > 0 ? " via " + Fence(m.Via[0]) + (m.Via.Count > 1 ? " +" + (m.Via.Count - 1).ToString(CultureInfo.InvariantCulture) : "") : "";
            table.Rows.Add(new DirectoryRow(MemberLine(m) + viaModel, [m.Name, m.KindWord, m.Account, via.Length > 0 ? via : null], m.Dn, m.Name, Opens: m.Opens));
        }

        answer.Tables.Add(table);
        return answer;
    }

    /// <summary>
    /// The groups an object is in: its whole direct <c>memberOf</c> (read past the first range, the code review's 33), and with
    /// <paramref name="nested"/> every group above, by <see cref="WalkUp"/> under <see cref="DirectoryLimits.MaxWalkedGroups"/> groups past the
    /// direct ones (2026-11-12, the memberof plan: one base read per group until then, and a silent stop at 200; the review's 2: the direct ones
    /// always listed). Only the names are read on the way up (the review's 22). A cut, a stop, unread groups and groups in another domain are said,
    /// with the pointer to <c>ad_memberof</c>.
    /// </summary>
    private static void AddMemberOf(IDirectorySession session, DirectoryAnswer answer, DirectoryEntry entry, string head, bool nested, DirectoryDeadline deadline)
    {
        var (direct, directShort, directStopped) = WholeValues(session, entry, "memberOf", DirectoryLimits.MaxCounted, deadline);
        IReadOnlyList<(string Name, string Dn)> found = [.. direct.Select(dn => (AdValues.FirstName(dn), dn))];
        UpWalk? walk = null;
        if (nested && direct.Count > 0)
        {
            walk = WalkUp(session, head, entry.Dn, direct, null, nested: true, DirectoryLimits.MaxWalkedGroups, deadline, AdAttributes.MemberOfAbove);
            found = [.. walk.Groups.Values.Select(g => (g.Name, g.Dn))];
        }

        var notes = new List<string>();
        if (directShort)
        {
            notes.Add(DirectoryText.FirstRangeNote);
        }

        if (walk is { Cut: true })
        {
            notes.Add(DirectoryText.GroupsAboveNotWalked(DirectoryLimits.MaxWalkedGroups));
        }

        if (directStopped || walk is { TimedOut: true })
        {
            notes.Add(DirectoryText.StoppedAtTimeLimit);
        }

        if (walk is not null)
        {
            AddWalkNotes(walk, notes);
        }

        if (found.Count > 0)
        {
            var sorted = found.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
            string label = DirectoryText.MemberOfLabel(sorted.Count, walk is { Cut: true } || directShort, nested);
            answer.Fields.Add(new DirectoryField(label, string.Join(", ", sorted.Select(g => Fence(g.Name))), Links: LinkTable(label, sorted)));
        }

        answer.Notes.AddRange(notes);
        if (notes.Count > 0)
        {
            answer.Notes.Add(DirectoryText.MemberOfPointer);
        }
    }

    /// <summary>A walk's own notes: unread groups (nothing above them listed), groups' own groups not read whole, groups in another domain.</summary>
    private static void AddWalkNotes(UpWalk walk, List<string> notes)
    {
        int unread = walk.Groups.Values.Count(g => g.State is DirectoryText.NotRead or DirectoryText.NotReadable);
        if (unread > 0)
        {
            notes.Add(DirectoryText.GroupsUnreadNote(unread));
        }

        if (walk.Short)
        {
            notes.Add(DirectoryText.ParentsNotWhole);
        }

        if (walk.Groups.Values.Any(g => g.State == DirectoryText.OtherDomain))
        {
            notes.Add(DirectoryText.OtherDomainGroupsNote);
        }
    }

    // ── An account's groups ─────────────────────────────────────────────────

    /// <summary>
    /// The groups an account is in (2026-11-12, the memberof plan, the user's report: a heavily nested user's groups came back short — the user
    /// card lists 200, its nesting is <c>tokenGroups</c>' security groups alone, and its <c>memberOf</c> only the first range): its whole
    /// <c>memberOf</c> by range retrieval and its primary group, and with <paramref name="nested"/> every group above them by <see cref="WalkUp"/>,
    /// security and distribution alike, each with the group it comes through; every one read (up to <paramref name="cap"/>), sorted by account,
    /// the first <paramref name="limit"/> listed. A user, a group, a computer or a service account: <paramref name="type"/> one of
    /// <see cref="MemberOfTypes"/>, or none (kind by kind, users first, other kinds of the same name said in a note); by <paramref name="dn"/> for
    /// the card's buttons and a picked candidate, <paramref name="name"/> then the name the card shows.
    /// </summary>
    /// <remarks>
    /// The code review of 2026-11-12 (55 findings, the list in that session's scratchpad): the groups are read under the domain's head, not the
    /// configured base (1); a lookup that timed out is said, never read as "none" (38); the other kinds' probes read the class alone, start only
    /// with time left and never fail the answer (9, 44); the primary group is read once, with the walk's attributes (10, 29); a list not read
    /// whole, a cut, a stop or an unread group makes the answer partial and says so (5, 16, 17, 19, 37).
    /// </remarks>
    public static DirectoryAnswer MemberOfAnswer(IDirectorySession session, DirectorySource source, string name, string? type, bool nested, int limit, TimeZoneInfo? zone = null,
        DirectoryDeadline deadline = default, bool canSave = false, string? dn = null, int cap = DirectoryLimits.MaxCounted)
    {
        ArgumentNullException.ThrowIfNull(source);
        zone ??= TimeZoneInfo.Utc;
        var (read, refusal) = ReadMemberOf(session, source, name, type, nested, deadline, dn, cap);
        if (read is null)
        {
            return refusal!;
        }

        int total = read.Listed.Count;
        int directCount = read.Listed.Count(g => g.Direct);
        int primaryCount = read.Listed.Count(g => !g.Direct && g.Primary);
        var answer = Start("memberof", deadline.Now, zone);
        // The name asked for, so a switch keeps its title (the review's 49: sAMAccountName read "WS01$" after n).
        answer.Self = new DirectoryRowTarget(read.Account.Dn, name);
        answer.AccountType = read.AccountType;
        answer.Partial = read.Partial;
        answer.Head = DirectoryText.MemberOfHead(read.Kind, read.Shown, source.Where, total, read.Cut, nested, directCount, primaryCount, total - directCount - primaryCount)
            + (total > limit ? "; " + DirectoryText.FirstGroupsListed(limit, limit < DirectoryLimits.MaxEntries, canSave) : "")
            + (read.Walk.Cut ? "; " + DirectoryText.GroupsCapNote(cap) : "")
            + (read.Stopped ? "; " + DirectoryText.StoppedAtTimeLimit : "");
        answer.Tables.Add(OnlyTable(read.Listed, nested, limit, canSave, cutReserve: 600, title: null, section: null));
        answer.Notes.AddRange(read.Notes);
        return answer;
    }

    /// <summary>
    /// Two accounts' groups side by side (2026-11-16, plan sharded-hugging-puppy #16, "give Bob what Alice has"): each read as
    /// <see cref="MemberOfAnswer"/> reads one, in the same session and under the same deadline, then split by group DN into three lists — the
    /// groups only <paramref name="name"/> is in, only <paramref name="other"/> is in, and both — each with how its account is in it. A side that is
    /// ambiguous, not found or out of time answers alone, with no compare; two names that find one account are refused. <paramref name="type"/>
    /// applies to both names, <paramref name="limit"/> to each list. By DN (<paramref name="dn"/>, <paramref name="otherDn"/>) for the card's
    /// <c>n</c>, which re-runs the compare with nested flipped.
    /// </summary>
    public static DirectoryAnswer MemberOfCompare(IDirectorySession session, DirectorySource source, string name, string other, string? type, bool nested, int limit,
        TimeZoneInfo? zone = null, DirectoryDeadline deadline = default, bool canSave = false, string? dn = null, string? otherDn = null, int cap = DirectoryLimits.MaxCounted)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        zone ??= TimeZoneInfo.Utc;

        // Both accounts found before either is walked (2026-11-17, the review's #14): one account named twice is refused at once.
        var foundA = FindMemberOfAccount(session, source, name, type, deadline, dn);
        if (foundA.Account is null)
        {
            return Pending(foundA.Refusal!, new ComparePending(name, other, Dn: null, OtherDn: otherDn, PickingOther: false, type, nested));
        }

        var foundB = FindMemberOfAccount(session, source, other, type, deadline, otherDn);
        if (foundB.Account is null)
        {
            return Pending(foundB.Refusal!, new ComparePending(name, other, Dn: foundA.Account.Dn, OtherDn: null, PickingOther: true, type, nested));
        }

        if (string.Equals(foundA.Account.Dn, foundB.Account.Dn, StringComparison.OrdinalIgnoreCase))
        {
            return DirectoryAnswer.Refused(DirectoryText.CompareSameAccount(name, other));
        }

        var a = WalkMemberOf(session, source, foundA.Account, name, foundA.Also, nested, deadline, cap);
        var b = WalkMemberOf(session, source, foundB.Account, other, foundB.Also, nested, deadline, cap);

        var inB = b.Listed.ToDictionary(g => g.Dn, StringComparer.OrdinalIgnoreCase);
        var inA = a.Listed.Select(g => g.Dn).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var onlyA = a.Listed.Where(g => !inB.ContainsKey(g.Dn)).ToList();
        var onlyB = b.Listed.Where(g => !inA.Contains(g.Dn)).ToList();
        var both = a.Listed.Where(g => inB.ContainsKey(g.Dn)).Select(g => (A: g, B: inB[g.Dn])).ToList();

        var answer = Start(MemberOfCompareKind, deadline.Now, zone);
        answer.Self = new DirectoryRowTarget(a.Account.Dn, name);
        answer.Other = new DirectoryRowTarget(b.Account.Dn, other);
        answer.AccountType = a.AccountType;
        answer.OtherAccountType = b.AccountType;
        answer.Partial = a.Partial || b.Partial;
        bool over = onlyA.Count > limit || onlyB.Count > limit || both.Count > limit;
        answer.Head = DirectoryText.MemberOfCompareHead(a.Kind, a.Shown, b.Kind, b.Shown, source.Where, nested, onlyA.Count, onlyB.Count, both.Count, a.Cut || b.Cut)
            + (over ? "; " + DirectoryText.FirstGroupsListedEach(limit, limit < DirectoryLimits.MaxEntries, canSave) : "");
        foreach (var (side, read) in new[] { (a.Shown, a), (b.Shown, b) })
        {
            if (read.Walk.Cut)
            {
                answer.Head += "; " + DirectoryText.SideNote(side, DirectoryText.GroupsCapNote(cap));
            }

            if (read.Stopped)
            {
                answer.Head += "; " + DirectoryText.SideNote(side, DirectoryText.StoppedAtTimeLimit);
            }
        }

        // Only A, only B, then both (the plan's order): the differences are the point of the question, so the first two leave room for the third.
        // A side read only in part may hide a shared group in the other's only list, which says so (2026-11-17, #112); the two names are made
        // together, so two that share their first 40 characters still name two sections and two columns (#15).
        var (sideA, sideB) = DirectoryText.SideNames(a.AccountName, b.AccountName);
        answer.Tables.Add(OnlyTable(onlyA, nested, limit, canSave, cutReserve: 5000,
            DirectoryText.OnlyTitle(a.Shown, onlyA.Count, b.Partial ? b.Shown : null), DirectoryText.OnlySection(sideA)));
        answer.Tables.Add(OnlyTable(onlyB, nested, limit, canSave, cutReserve: 3000,
            DirectoryText.OnlyTitle(b.Shown, onlyB.Count, a.Partial ? a.Shown : null), DirectoryText.OnlySection(sideB)));
        var bothTable = new DirectoryTable([new(DirectoryText.ColName, Flexible: true), new(DirectoryText.ColType), new(DirectoryText.ColAccount),
            new(DirectoryText.ViaColumn(sideA), Flexible: true), new(DirectoryText.ViaColumn(sideB), Flexible: true)])
        {
            Title = DirectoryText.BothTitle(both.Count),
            TitleInModel = true,
            Section = DirectoryText.BothSection,
            Shown = limit,
            CutReserve = 600,
            CutNote = left => DirectoryText.MoreGroups(left, canSave),
        };
        foreach (var (ga, gb) in both)
        {
            var sa = ShapeOf(ga, nested);
            var sb = ShapeOf(gb, nested);
            // A side in a group by no Via it could read is blank, never "direct" (2026-11-17, #174).
            string line = sa.Lead + ") " + Side(a.Shown, sa.Word) + "; " + Side(b.Shown, sb.Word);
            bothTable.Rows.Add(new DirectoryRow(line, [ga.Name, sa.Kind, sa.Account, sa.Via ?? (ga.Direct ? DirectoryText.DirectWord : null), sb.Via ?? (gb.Direct ? DirectoryText.DirectWord : null)],
                ga.Dn, ga.Name, Opens: ga.Entry is not null));
        }

        answer.Tables.Add(bothTable);
        answer.Notes.AddRange(a.Notes.Select(n => DirectoryText.SideNote(a.Shown, n)));
        answer.Notes.AddRange(b.Notes.Select(n => DirectoryText.SideNote(b.Shown, n)));
        return answer;
    }

    /// <summary>The compare's card kind (2026-11-16, #16): its <c>n</c> re-runs the compare by both DNs, never one account's groups.</summary>
    public const string MemberOfCompareKind = "memberof-compare";

    /// <summary>A side of a both row: its account as the head writes it, and how it is in the group when that is known.</summary>
    private static string Side(string shown, string word) => word.Length > 0 ? shown + " " + word : shown;

    /// <summary>
    /// A refusal for a compare's side, carrying what a pick on its candidates needs to re-run the compare (2026-11-17, the review's #31): only an
    /// ambiguous side has candidates; the other refusals answer alone.
    /// </summary>
    private static DirectoryAnswer Pending(DirectoryAnswer refusal, ComparePending pending)
    {
        if (refusal.Candidates is not null)
        {
            refusal.Compare = pending;
        }

        return refusal;
    }

    /// <summary>
    /// A list of groups with how the account is in each (2026-11-17, the review's #103: one account's card and a compare's only lists share it):
    /// <paramref name="title"/> and <paramref name="section"/> null for one account's card, which has neither.
    /// </summary>
    private static DirectoryTable OnlyTable(List<UpGroup> groups, bool nested, int limit, bool canSave, int cutReserve, string? title, string? section)
    {
        var table = new DirectoryTable([new(DirectoryText.ColName, Flexible: true), new(DirectoryText.ColType), new(DirectoryText.ColAccount), new(DirectoryText.ColVia, Flexible: true)])
        {
            Title = title,
            TitleInModel = title is not null,
            Section = section,
            Shown = limit,
            CutReserve = cutReserve,
            CutNote = left => DirectoryText.MoreGroups(left, canSave),
        };
        foreach (var g in groups)
        {
            var shape = ShapeOf(g, nested);
            table.Rows.Add(new DirectoryRow(shape.Lead + shape.PrimaryMark + ")" + shape.How, [g.Name, shape.Kind, shape.Account, shape.Via], g.Dn, g.Name, Opens: g.Entry is not null));
        }

        return table;
    }

    /// <summary>
    /// One account's groups as read (2026-11-16, #16: <see cref="MemberOfAnswer"/>'s reading half, shared with <see cref="MemberOfCompare"/>): the
    /// account, its kind, its name as its own card writes it, the groups sorted by account, and what cut or stopped the read.
    /// </summary>
    private sealed record MemberOfRead(DirectoryEntry Account, string? AccountType, string Kind, string AccountName, string Shown, List<UpGroup> Listed, UpWalk Walk,
        bool Cut, bool Stopped, bool Partial, List<string> Notes);

    /// <summary>
    /// The account a name (or <paramref name="dn"/>) means and its groups, as <see cref="MemberOfAnswer"/> always read them; or the refusal that
    /// answers instead (several accounts, none, a lookup out of time, gone by DN).
    /// </summary>
    private static (MemberOfRead? Read, DirectoryAnswer? Refusal) ReadMemberOf(IDirectorySession session, DirectorySource source, string name, string? type, bool nested,
        DirectoryDeadline deadline, string? dn, int cap)
    {
        var found = FindMemberOfAccount(session, source, name, type, deadline, dn);
        return found.Account is null ? (null, found.Refusal) : (WalkMemberOf(session, source, found.Account, name, found.Also, nested, deadline, cap), null);
    }

    /// <summary>
    /// The account a name (or <paramref name="dn"/>) means, and the other kinds of account the name means too (2026-11-17, the review's #14: the
    /// lookups split from the walk, so a compare refuses one account named twice before walking either); or the refusal that answers instead.
    /// </summary>
    private static (DirectoryEntry? Account, List<string> Also, DirectoryAnswer? Refusal) FindMemberOfAccount(IDirectorySession session, DirectorySource source, string name,
        string? type, DirectoryDeadline deadline, string? dn)
    {
        string baseDn = source.Domain.BaseDn;
        DirectoryEntry? account = null;
        if (dn is not null)
        {
            (account, _) = OneOf(session, baseDn, LdapFilter.ByDn(LdapFilter.MemberOfKinds, dn), AdAttributes.MemberOfAccount, deadline.Limit);
            if (account is null)
            {
                return (null, [], DirectoryAnswer.Refused(DirectoryText.Gone(name, source.Where)));
            }
        }
        else
        {
            foreach (var (_, filter) in MemberOfLookups(name, type, source.Domain.DomainName))
            {
                var read = session.Search(baseDn, DirectoryScope.Subtree, filter, AdAttributes.MemberOfAccount, MaxCandidates + 1, paged: false, deadline.Limit);
                if (read.Entries.Count > 1)
                {
                    return (null, [], Ambiguous(name, read.Entries));
                }

                if (read.Entries.Count == 1)
                {
                    account = read.Entries[0];
                    break;
                }

                if (read.TimedOut)
                {
                    return (null, [], DirectoryAnswer.Refused(DirectoryText.LookupTimedOut(name, source.Where)));
                }
            }

            if (account is null)
            {
                // Close matches by name start since 2026-11-30 (a compare's mistyped name too).
                return (null, [], NotFoundOrNear(session, baseDn, type is null ? LdapFilter.MemberOfKinds : LdapFilter.TypeTerm(type), type is null ? "account" : DirectoryText.KindWord(type), name, source.Where, deadline));
            }
        }

        var also = type is null ? OtherKindsNamed(session, baseDn, name, source.Domain.DomainName, TypeWord(account), deadline) : [];
        return (account, also, null);
    }

    /// <summary>
    /// One found account's groups, read as <see cref="MemberOfAnswer"/> always read them (2026-11-17, #14's walking half): its direct list, its
    /// primary group and, with <paramref name="nested"/>, every group above; <paramref name="name"/> and <paramref name="also"/> for the notes.
    /// </summary>
    private static MemberOfRead WalkMemberOf(IDirectorySession session, DirectorySource source, DirectoryEntry account, string name, List<string> also, bool nested,
        DirectoryDeadline deadline, int cap)
    {
        string? accountType = TypeWord(account);
        string head = HeadOf(session, source.Domain);
        var attributes = nested ? AdAttributes.MemberOfWalkUp : AdAttributes.MemberOfWalk;
        var (direct, directShort, directStopped) = WholeValues(session, account, "memberOf", cap, deadline);
        var primary = PrimaryGroupEntry(session, head, account, attributes, deadline);
        var walk = WalkUp(session, head, account.Dn, direct, primary, nested, cap, deadline, attributes);
        var listed = walk.Groups.Values.OrderBy(g => g.SortKey, StringComparer.OrdinalIgnoreCase).ToList();
        bool cut = walk.Cut || directShort;
        bool stopped = walk.TimedOut || directStopped;
        var notes = new List<string>();
        if (directShort)
        {
            notes.Add(DirectoryText.FirstRangeNote);
        }

        if (nested)
        {
            AddWalkNotes(walk, notes);
        }
        else if (walk.Groups.Values.Any(g => g.State == DirectoryText.OtherDomain))
        {
            notes.Add(DirectoryText.OtherDomainGroupsNote);
        }

        if (also.Count > 0)
        {
            notes.Add(DirectoryText.AlsoNamed(name, also));
        }

        string kind = AdValues.KindOf(account.Texts("objectClass"));
        string accountName = account.Text("sAMAccountName") ?? Display(account);
        // Unread groups in a nested walk hide what is above them (the review's 19); a short direct list or a short parent read is a cut.
        bool partial = cut || stopped || (nested && (walk.Short || walk.Groups.Values.Any(g => g.State is DirectoryText.NotRead or DirectoryText.NotReadable)));
        // As the account's own card writes it (the review's 55): a user's plain, the others fenced.
        string shown = kind == "user" ? Plain(accountName) : Fence(accountName);
        return new MemberOfRead(account, accountType, kind, accountName, shown, listed, walk, cut, stopped, partial, notes);
    }

    /// <summary>
    /// A group's row parts, worked out once (the review's 12): <see cref="GroupShape.Lead"/> the model's line up to its closing parenthesis, the
    /// primary-group mark that goes inside it, the model's compact how (<c> via X +2</c>), the same as a word for a compare's both list, and the
    /// cells: the model's line takes the first group and a count, the cells (the card and the CSV) every group it comes through (the review's 43).
    /// </summary>
    private readonly record struct GroupShape(string Lead, string PrimaryMark, string How, string Word, string Kind, string? Account, string? Via);

    private static GroupShape ShapeOf(UpGroup g, bool nested)
    {
        string groupKind = g.Entry is { } e ? (AdValues.Integer(e.Text("groupType")) is { } groupType ? AdValues.GroupKind(groupType) : AdValues.KindOf(e.Texts("objectClass"))) : g.State ?? DirectoryText.NotRead;
        string? groupAccount = g.Entry?.Text("sAMAccountName");
        bool through = !g.Direct && !g.Primary && g.Via.Count > 0;
        string more = g.Via.Count > 1 ? " +" + (g.Via.Count - 1).ToString(CultureInfo.InvariantCulture) : "";
        string? via = g.Direct ? (nested ? DirectoryText.DirectWord : null) : g.Primary ? DirectoryText.PrimaryGroupWord : through ? string.Join(", ", g.Via) : null;
        // Compact (the plan's pass 20): the account only where it is not the name, so the default 200 rows fit the model's 16,000 characters.
        string lead = Fence(g.Name) + " (" + groupKind + (groupAccount is not null && !string.Equals(groupAccount, g.Name, StringComparison.OrdinalIgnoreCase) ? " " + Plain(groupAccount) : "");
        string mark = !g.Direct && g.Primary ? ", " + DirectoryText.PrimaryGroupWord : "";
        string how = g.Direct && nested ? " " + DirectoryText.DirectWord : through ? " via " + Fence(g.Via[0]) + more : "";
        string word = g.Direct ? DirectoryText.DirectWord : g.Primary ? DirectoryText.PrimaryGroupWord : through ? "via " + Fence(g.Via[0]) + more : "";
        return new GroupShape(lead, mark, how, word, groupKind, groupAccount, via);
    }

    /// <summary>
    /// The searches that find the account a name means, each with its <c>type</c> word: the one <paramref name="type"/> names, or (none) users,
    /// then groups, then computers and service accounts by their exact names (the review's 4) — the first kind with a match answers, the later ones
    /// only say they share the name. Each term from <see cref="LdapFilter.TypeTerm"/> where it is a kind's own (the review's 13).
    /// </summary>
    private static IReadOnlyList<(string? Type, string Filter)> MemberOfLookups(string name, string? type, string? domainName) => type switch
    {
        "user" => [("user", LdapFilter.UserByName(name, domainName))],
        "group" => [("group", LdapFilter.GroupByName(name, domainName))],
        "computer" or "service" => [(type, "(&" + LdapFilter.TypeTerm(type) + LdapFilter.ComputerByName(name) + ")")],
        _ => [("user", LdapFilter.UserByName(name, domainName)), ("group", LdapFilter.GroupByName(name, domainName)), (null, LdapFilter.ComputerOrServiceExact(name))],
    };

    /// <summary>
    /// The other kinds of account a name means too, for the note (the review's 9, 20 and 44): every candidate's kind, the lookups of the account's
    /// own kind skipped, the class alone read, a search started only with time left, and a failing one passed over — the note is optional, the
    /// answer is not.
    /// </summary>
    private static List<string> OtherKindsNamed(IDirectorySession session, string baseDn, string name, string? domainName, string? own, DirectoryDeadline deadline)
    {
        var kinds = new List<string>();
        foreach (var (lookup, filter) in MemberOfLookups(name, null, domainName))
        {
            if (lookup is not null ? lookup == own : own is "computer" or "service")
            {
                continue;
            }

            if (!deadline.CanStart)
            {
                break;
            }

            try
            {
                var read = session.Search(baseDn, DirectoryScope.Subtree, filter, AdAttributes.Open, MaxCandidates + 1, paged: false, deadline.Limit);
                foreach (var e in read.Entries)
                {
                    if (TypeWord(e) is { } word && word != own && !kinds.Contains(word))
                    {
                        kinds.Add(word);
                    }
                }
            }
            catch (DirectoryException)
            {
                // Said nowhere: a probe for a note never fails the answer.
            }
        }

        return kinds;
    }

    /// <summary>An entry's kind as <see cref="MemberOfTypes"/> words it; null for another (the review's 13: one mapping, by the kinds' own words).</summary>
    private static string? TypeWord(DirectoryEntry entry) => AdValues.KindOf(entry.Texts("objectClass")) switch
    {
        AdValues.KindServiceAccount => "service",
        var kind when MemberOfTypes.Contains(kind) => kind,
        _ => null,
    };

    /// <summary>
    /// A linked attribute's values whole (the review's 16, 33, 37 and 39): those in hand, and when the server sent only its first range, the rest
    /// by range retrieval from where that range ended, added to them — never in their place. Short when not read whole (cut at
    /// <paramref name="cap"/>, a failed or empty later range); stopped when the deadline left no time.
    /// </summary>
    private static (IReadOnlyList<string> Values, bool Short, bool Stopped) WholeValues(IDirectorySession session, DirectoryEntry entry, string attribute, int cap, DirectoryDeadline deadline)
    {
        var first = entry.Texts(attribute);
        string? ranged = entry.RangedName(attribute);
        if (ranged is null || ranged.EndsWith("-*", StringComparison.Ordinal))
        {
            return first.Count > cap ? ([.. first.Take(cap)], true, false) : (first, false, false);
        }

        int dash = ranged.LastIndexOf('-');
        if (first.Count >= cap || !int.TryParse(ranged[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int last))
        {
            return ([.. first.Take(cap)], true, false);
        }

        if (!deadline.CanStart)
        {
            return (first, false, true);
        }

        try
        {
            var (rest, truncated, timedOut, _) = MembersOf(session, entry.Dn, cap - first.Count, deadline, attribute, last + 1);
            return ([.. first, .. rest], truncated, timedOut);
        }
        catch (DirectoryException)
        {
            return (first, true, false);
        }
    }

    /// <summary>The SID of an account's primary group (its <c>primaryGroupID</c> under its own SID's domain); null when it has none.</summary>
    private static byte[]? PrimaryGroupSid(DirectoryEntry entry)
    {
        if (AdValues.Integer(entry.Text("primaryGroupID")) is not { } rid || entry.Values("objectSid") is not { Count: > 0 } sids || AdValues.Rid(sids[0]) is null)
        {
            return null;
        }

        byte[] group = [.. sids[0]];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(group.AsSpan(group.Length - 4), (uint)rid);
        return group;
    }

    /// <summary>
    /// An account's primary group read once, under the domain's head, with the walk's attributes (the review's 1, 10 and 29): handed to the walk
    /// already read; none when there is no time left or the read fails.
    /// </summary>
    private static DirectoryEntry? PrimaryGroupEntry(IDirectorySession session, string head, DirectoryEntry account, IReadOnlyList<string> attributes, DirectoryDeadline deadline)
    {
        if (PrimaryGroupSid(account) is not { } sid || !deadline.CanStart)
        {
            return null;
        }

        try
        {
            var found = session.Search(head, DirectoryScope.Subtree, LdapFilter.BySids([sid]), attributes, 1, paged: false, deadline.Limit);
            return found.Entries.Count > 0 ? found.Entries[0] : null;
        }
        catch (DirectoryException)
        {
            return null;
        }
    }

    /// <summary>One group an upward walk found: its entry once resolved, how the account is in it (direct, by primary group, through which groups), or why it is unread.</summary>
    private sealed class UpGroup(string dn)
    {
        public string Dn { get; } = dn;

        public DirectoryEntry? Entry { get; set; }

        /// <summary>Why it has no entry: not read, not readable, or in another domain.</summary>
        public string? State { get; set; }

        public bool Direct { get; set; }

        public bool Primary { get; set; }

        /// <summary>The groups below it in the walk whose <c>memberOf</c> holds it, in the walk's order (the first is its "via").</summary>
        public List<string> Via { get; } = [];

        public string Name => Entry is { } e ? Display(e) : AdValues.FirstName(Dn);

        public string SortKey => Entry?.Text("sAMAccountName") ?? Name;
    }

    private sealed class UpWalk
    {
        public Dictionary<string, UpGroup> Groups { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The cap stopped it: more groups above than it holds.</summary>
        public bool Cut { get; set; }

        public bool TimedOut { get; set; }

        /// <summary>Some group's own groups were not read whole (a failed, cut or empty later range).</summary>
        public bool Short { get; set; }
    }

    /// <summary>
    /// The groups above an object, walked up (2026-11-12, the memberof plan): breadth first from its direct groups (and its primary group, already
    /// read), the unread ones resolved 50 at a time by <see cref="LdapFilter.ByDns"/> under the domain's head (the review's 1: the configured base
    /// may be an OU the groups are not in), each read with <paramref name="attributes"/> — its own <c>memberOf</c> too when nested, read whole by
    /// <see cref="WholeValues"/>. A visited set ends cycles, and <paramref name="self"/> (a group's own card) is never one of its groups. Without
    /// <paramref name="nested"/>, the start alone, resolved for names and types. The start is always held; at most <paramref name="cap"/> groups
    /// beyond it (the review's 2), and past the cap nothing more is climbed (52). A batch whose search fails is "not read", never the whole answer
    /// failed (the review's 3). Every search checks <paramref name="deadline"/> first; an unresolved DN's state is <see cref="UnreadState"/>'s.
    /// </summary>
    private static UpWalk WalkUp(IDirectorySession session, string head, string self, IReadOnlyList<string> direct, DirectoryEntry? primary, bool nested, int cap,
        DirectoryDeadline deadline, IReadOnlyList<string> attributes)
    {
        var result = new UpWalk();
        var frontier = new List<string>();
        int above = 0;
        UpGroup? Take(string dn, bool start)
        {
            if (string.Equals(dn, self, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (result.Groups.TryGetValue(dn, out var group))
            {
                return group;
            }

            if (!start)
            {
                if (above >= cap)
                {
                    result.Cut = true;
                    return null;
                }

                above++;
            }

            group = new UpGroup(dn);
            result.Groups[dn] = group;
            frontier.Add(dn);
            return group;
        }

        void Climb(DirectoryEntry e)
        {
            if (!nested || result.Cut)
            {
                return;
            }

            var (parents, isShort, stopped) = WholeValues(session, e, "memberOf", cap, deadline);
            result.Short |= isShort;
            result.TimedOut |= stopped;
            foreach (string parent in parents)
            {
                Take(parent, start: false)?.Via.Add(Display(e));
                if (result.Cut)
                {
                    break;
                }
            }
        }

        foreach (string dn in direct)
        {
            if (Take(dn, start: true) is { } group)
            {
                group.Direct = true;
            }
        }

        if (primary is not null && Take(primary.Dn, start: true) is { } first)
        {
            first.Primary = true;
            if (first.Entry is null)
            {
                first.Entry = primary;
                frontier.Remove(primary.Dn);
                Climb(primary);
            }
        }

        while (frontier.Count > 0)
        {
            var round = frontier.ToList();
            frontier.Clear();
            foreach (var batch in round.Chunk(DirectoryLimits.SidBatch))
            {
                if (!deadline.CanStart)
                {
                    result.TimedOut = true;
                    MarkUnread(result, batch, whole: false, head);
                    continue;
                }

                DirectoryResults found;
                try
                {
                    found = session.Search(head, DirectoryScope.Subtree, LdapFilter.ByDns(batch), attributes, batch.Length + 10, paged: false, deadline.Limit);
                }
                catch (DirectoryException)
                {
                    MarkUnread(result, batch, whole: false, head);
                    continue;
                }

                result.TimedOut |= found.TimedOut;
                foreach (var e in found.Entries)
                {
                    if (result.Groups.TryGetValue(e.Dn, out var group) && group.Entry is null)
                    {
                        group.Entry = e;
                        Climb(e);
                    }
                }

                MarkUnread(result, batch, whole: !found.TimedOut && !found.Truncated, head);
            }
        }

        return result;
    }

    /// <summary>A batch's groups that did not resolve, each with why.</summary>
    private static void MarkUnread(UpWalk result, IEnumerable<string> batch, bool whole, string head)
    {
        foreach (string dn in batch)
        {
            if (result.Groups.TryGetValue(dn, out var group) && group.Entry is null)
            {
                group.State = UnreadState(dn, whole, head);
            }
        }
    }

    /// <summary>
    /// Why a DN a walk did not resolve has no entry, for both walks (the review's 23: one rule, 2026-10-23 D7 and Q9): "not read" when its batch's
    /// search was cut, failed or ran out of time; "in another domain" by its domain part against <paramref name="head"/>'s; else "not readable".
    /// </summary>
    private static string UnreadState(string dn, bool whole, string head) =>
        !whole ? DirectoryText.NotRead : AdValues.SameDomain(dn, head) ? DirectoryText.NotReadable : DirectoryText.OtherDomain;

    private static bool Wanted(WalkMember m, string members) => members switch
    {
        "users" => m.Kind == "user",
        "computers" => m.Kind == "computer",
        "groups" => m.Kind == "group",
        _ => true,
    };

    private static string SortKey(WalkMember m) => m.Account ?? m.Name;

    /// <summary>A member's line: <c>⟪Display⟫ (kind account)</c>; a contact and a foreign principal have no account, an unread member says why.</summary>
    private static string MemberLine(WalkMember m) =>
        Fence(m.Name) + " (" + m.KindWord + (m.Account is { } account ? " " + Plain(account) : "") + ")";

    /// <summary>A group's direct members by range retrieval (<c>member;range=0-*</c>, then on from where each answer ended), up to <paramref name="limit"/>.</summary>
    public static (IReadOnlyList<string> Dns, bool Truncated) Members(IDirectorySession session, string groupDn, int limit)
    {
        var (dns, truncated, _, _) = MembersOf(session, groupDn, limit, default);
        return (dns, truncated);
    }

    /// <summary>
    /// An object's values of a linked attribute by range retrieval: a group's <c>member</c>, or (2026-11-12, the memberof plan) an account's or a
    /// group's <c>memberOf</c>, read past the server's MaxValRange, from <paramref name="start"/> (where a first range in hand ended, the code
    /// review's 39). The option is written lower case: Samba's <c>ranged_results</c> parses only that (Samba bug 11838). A round that ran out of
    /// time is a stop, and a later round with no entry a cut (the review's 37: both returned the values so far as whole).
    /// </summary>
    private static (IReadOnlyList<string> Dns, bool Truncated, bool TimedOut, int Searches) MembersOf(IDirectorySession session, string groupDn, int limit, DirectoryDeadline deadline,
        string attribute = "member", int start = 0)
    {
        var dns = new List<string>();
        int from = start;
        int searches = 0;
        for (int round = 0; round < 64; round++)
        {
            if (!deadline.CanStart)
            {
                return (dns, false, true, searches);
            }

            searches++;
            var read = session.Search(groupDn, DirectoryScope.Base, "(objectClass=*)", [attribute + ";range=" + from.ToString(CultureInfo.InvariantCulture) + "-*"], 1, paged: false, deadline.Limit);
            if (read.Entries.Count == 0)
            {
                // The first round finding nothing is an empty list (a group gone); a later one, a list not read whole.
                return (dns, from > 0 && !read.TimedOut, read.TimedOut, searches);
            }

            var entry = read.Entries[0];
            string? ranged = entry.RangedName(attribute);
            var values = ranged is null ? entry.Values(attribute) : entry.Attributes[ranged];
            dns.AddRange(values.Select(v => Encoding.UTF8.GetString(v)));
            if (read.TimedOut && !(ranged is null || ranged.EndsWith("-*", StringComparison.Ordinal)))
            {
                return (dns.Take(limit).ToList(), false, true, searches);
            }
            bool ended = ranged is null || ranged.EndsWith("-*", StringComparison.Ordinal);
            // Truncated only when members are left (2026-10-23, the admin review's Q11: exactly the cap read "N+", a partial answer).
            if (dns.Count > limit || (dns.Count == limit && !ended))
            {
                return (dns.Take(limit).ToList(), true, false, searches);
            }

            if (ended)
            {
                return (dns, false, false, searches);
            }

            int dash = ranged!.LastIndexOf('-');
            if (!int.TryParse(ranged[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int last))
            {
                break;
            }

            from = last + 1;
        }

        // 64 rounds and the range still open (Q11): cut, said so.
        return (dns, true, false, searches);
    }

    /// <summary>One object a walk found: its entry once resolved, how it is in (direct, through which groups, by primary group), or why it is unread.</summary>
    private sealed class WalkMember(string dn)
    {
        public string Dn { get; } = dn;

        public DirectoryEntry? Entry { get; set; }

        public string Kind { get; set; } = "";

        /// <summary>Why it has no entry: not readable, or in another domain.</summary>
        public string? State { get; set; }

        public bool Direct { get; set; }

        public bool Primary { get; set; }

        public string? PrimaryGroup { get; set; }

        /// <summary>The walked group whose RID is its <c>primaryGroupID</c>, by DN (<c>privileged</c> reaches its members through it).</summary>
        public string? PrimaryGroupDn { get; set; }

        /// <summary>The walked groups whose member list holds it, in the walk's order (the first is its "via").</summary>
        public List<string> Via { get; } = [];

        public string Name => Entry is { } e ? Display(e) : AdValues.FirstName(Dn);

        public string? Account => Entry?.Text("sAMAccountName");

        public string KindWord => State ?? Kind;

        public bool Opens => Entry is not null && Kind is "user" or "group" or "computer" or AdValues.KindServiceAccount;
    }

    private sealed class WalkResult
    {
        public Dictionary<string, WalkMember> Members { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The groups walked, the roots first, by DN, with their names.</summary>
        public List<(string Dn, string Name)> Groups { get; } = [];

        /// <summary>Each walked group's member DNs.</summary>
        public Dictionary<string, IReadOnlyList<string>> Edges { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool Cut { get; set; }

        public bool TimedOut { get; set; }

        public bool GroupsCut { get; set; }
    }

    /// <summary>
    /// A group's members read forward (2026-10-15, the AD gaps plan, §0's spike against <c>samba_ad_dev</c>: 5,000 users in 200 groups nested
    /// five deep, the top group's members, the median of 5 runs after a warm-up: the in-chain rule 4,410 ms, it with the users-only term 4,390 ms,
    /// a walk by <c>memberOf</c> equality ORs 5,306 ms over 12 searches, this walk 603 ms over 400 searches; one <c>(memberOf=…)</c> alone took
    /// 62 ms, a scan — Samba does not index the back-link — while a batch of 50 DNs took 4 ms. So the walk reads each group's <c>member</c> by
    /// range retrieval and resolves the DNs 50 at a time (<see cref="LdapFilter.ByDns"/>), breadth first from <paramref name="roots"/>, a visited
    /// set ending cycles, at most <see cref="DirectoryLimits.MaxWalkedGroups"/> groups; then the members by primary group, one indexed
    /// <c>primaryGroupID</c> OR per 50 walked groups. Without <paramref name="nested"/>, the roots alone. A DN under the base that does not
    /// resolve is "not readable", one outside it "in another domain". Every search checks <paramref name="deadline"/> first and takes what it has
    /// left. A Windows DC's numbers are a check for <c>.notes/remote_admin_todo.md</c>.
    /// </summary>
    /// <remarks>
    /// Since 2026-10-23 (the admin review): a DN a batch did not resolve because the batch's search was cut or ran out of time is "not read", never
    /// called unreadable or foreign (D7); "in another domain" is judged by the DN's domain part against <paramref name="head"/>'s (Q9: a child
    /// domain's DN ends in its parent's and was called unreadable).
    /// </remarks>
    private static WalkResult Walk(IDirectorySession session, string baseDn, string head, IReadOnlyList<DirectoryEntry> roots, bool nested, string members, int cap, DirectoryDeadline deadline)
    {
        long started = Stopwatch.GetTimestamp();
        var result = new WalkResult();
        var queue = new Queue<DirectoryEntry>(roots);
        var visited = new HashSet<string>(roots.Select(r => r.Dn), StringComparer.OrdinalIgnoreCase);
        var rootDns = new HashSet<string>(visited, StringComparer.OrdinalIgnoreCase);
        var rids = new Dictionary<uint, (string Dn, string Name)>();
        int searches = 0;
        void Walked(DirectoryEntry group)
        {
            result.Groups.Add((group.Dn, Display(group)));
            if (group.Values("objectSid") is { Count: > 0 } sid && AdValues.Rid(sid[0]) is { } rid)
            {
                rids.TryAdd(rid, (group.Dn, Display(group)));
            }
        }

        foreach (var root in roots)
        {
            Walked(root);
        }

        while (queue.Count > 0 && !result.Cut)
        {
            var group = queue.Dequeue();
            var (dns, truncated, timedOut, rounds) = MembersOf(session, group.Dn, cap, deadline);
            searches += rounds;
            result.TimedOut |= timedOut;
            result.Edges[group.Dn] = dns;
            bool root = rootDns.Contains(group.Dn);
            var fresh = new List<string>();
            foreach (string dn in dns)
            {
                if (!result.Members.TryGetValue(dn, out var member))
                {
                    if (result.Members.Count >= cap)
                    {
                        result.Cut = true;
                        break;
                    }

                    member = new WalkMember(dn);
                    result.Members[dn] = member;
                    fresh.Add(dn);
                }

                if (root)
                {
                    member.Direct = true;
                }
                else
                {
                    member.Via.Add(Display(group));
                }
            }

            result.Cut |= truncated;
            foreach (var batch in fresh.Chunk(DirectoryLimits.SidBatch))
            {
                if (!deadline.CanStart)
                {
                    result.TimedOut = true;
                    break;
                }

                searches++;
                var found = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.ByDns(batch), AdAttributes.Member, batch.Length + 10, paged: false, deadline.Limit);
                result.TimedOut |= found.TimedOut;
                foreach (var e in found.Entries)
                {
                    if (!result.Members.TryGetValue(e.Dn, out var member))
                    {
                        continue;
                    }

                    member.Entry = e;
                    member.Kind = AdValues.KindOf(e.Texts("objectClass"));
                    if (member.Kind == "group" && nested && visited.Add(e.Dn))
                    {
                        if (result.Groups.Count < DirectoryLimits.MaxWalkedGroups)
                        {
                            queue.Enqueue(e);
                            Walked(e);
                        }
                        else
                        {
                            result.GroupsCut = true;
                        }
                    }
                }

                bool whole = !found.TimedOut && !found.Truncated;
                foreach (string dn in batch)
                {
                    var member = result.Members[dn];
                    if (member.Entry is null)
                    {
                        member.State = UnreadState(dn, whole, head);
                    }
                }
            }

            if (result.TimedOut)
            {
                break;
            }
        }

        // The members by primary group: in no member list (how every user is in Domain Users), found by the indexed primaryGroupID.
        string? term = members switch { "users" => LdapFilter.Users, "computers" => LdapFilter.Computers, _ => null };
        if (members != "groups" && !result.Cut && !result.TimedOut)
        {
            foreach (var batch in rids.Keys.Chunk(DirectoryLimits.SidBatch))
            {
                if (!deadline.CanStart)
                {
                    result.TimedOut = true;
                    break;
                }

                searches++;
                var found = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.PrimaryGroupIn(term, batch), [.. AdAttributes.Member, "primaryGroupID"], cap + 1, paged: true, deadline.Limit);
                result.TimedOut |= found.TimedOut;
                foreach (var e in found.Entries)
                {
                    if (result.Members.ContainsKey(e.Dn))
                    {
                        continue;
                    }

                    if (result.Members.Count >= cap)
                    {
                        result.Cut = true;
                        break;
                    }

                    uint rid = (uint)(AdValues.Integer(e.Text("primaryGroupID")) ?? 0);
                    bool known = rids.TryGetValue(rid, out var primaryGroup);
                    result.Members[e.Dn] = new WalkMember(e.Dn)
                    {
                        Entry = e,
                        Kind = AdValues.KindOf(e.Texts("objectClass")),
                        Primary = true,
                        PrimaryGroup = known ? primaryGroup.Name : rid.ToString(CultureInfo.InvariantCulture),
                        PrimaryGroupDn = known ? primaryGroup.Dn : null,
                    };
                }
            }
        }

        DiagnosticLog.Debug(DirectoryText.Category, $"walk of {roots.Count.ToString(CultureInfo.InvariantCulture)} group(s): {result.Groups.Count.ToString(CultureInfo.InvariantCulture)} walked, "
            + $"{searches.ToString(CultureInfo.InvariantCulture)} searches, {result.Members.Count.ToString(CultureInfo.InvariantCulture)} entries, "
            + $"{Stopwatch.GetElapsedTime(started).TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture)} ms" + (result.TimedOut ? ", stopped at the time limit" : ""));
        return result;
    }

    // ── A computer ──────────────────────────────────────────────────────────

    public static string Computer(IDirectorySession session, DirectorySource source, string name, TimeZoneInfo zone, DirectoryDeadline deadline = default) =>
        DirectoryRender.ForModel(ComputerAnswer(session, source, name, zone, deadline: deadline));

    /// <summary>A computer's card — or a service account's, which <c>ad_computer</c> finds by name too (2026-10-15, the AD gaps plan) — by a name or a DN.</summary>
    public static DirectoryAnswer ComputerAnswer(IDirectorySession session, DirectorySource source, string name, TimeZoneInfo zone, string? dn = null, DirectoryDeadline deadline = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        string baseDn = source.Domain.BaseDn;
        var (computer, candidates) = OneOf(session, baseDn, dn is null ? LdapFilter.ComputerByName(name) : LdapFilter.ByDn("(|" + LdapFilter.Computers + LdapFilter.ServiceAccounts + ")", dn), AdAttributes.Computer, deadline.Limit);
        if (computer is null)
        {
            return candidates.Count > 0 ? Ambiguous(name, candidates) : DirectoryAnswer.Refused(dn is null ? DirectoryText.NotFound("computer", name, source.Where) : DirectoryText.Gone(name, source.Where));
        }

        bool service = AdValues.KindOf(computer.Texts("objectClass")) == AdValues.KindServiceAccount;
        int uac = (int)(AdValues.Integer(computer.Text("userAccountControl")) ?? 0);
        var answer = Start("computer", deadline.Now, zone);
        answer.Self = new DirectoryRowTarget(computer.Dn, computer.Text("cn") ?? name);
        // A read-only DC is a DC too (2026-10-23, the admin review's G9: PARTIAL_SECRETS_ACCOUNT with a workstation trust).
        answer.Head = (service ? "Service account " : "Computer ") + $"{Fence(computer.Text("cn") ?? name)} in {source.Where}: " + ((uac & AdValues.AccountDisable) != 0 ? "disabled" : "enabled")
            + ((uac & AdValues.ServerTrustAccount) != 0 ? ", a domain controller" : (uac & AdValues.PartialSecretsAccount) != 0 ? ", a read-only domain controller" : "");
        if (computer.Text("dNSHostName") is { } host)
        {
            Add(answer, "dns name", Fence(host));
        }

        if (computer.Text("operatingSystem") is { } os)
        {
            Add(answer, "os", Fence(os + (computer.Text("operatingSystemVersion") is { } version ? " " + version : "")));
        }

        Add(answer, "last sign-in", (AdValues.FileTime(computer.Text("lastLogonTimestamp")) is { } logon ? Time(logon, zone) : DirectoryText.NeverWord) + " (" + DirectoryText.StaleNote + ")");
        if (AdValues.FileTime(computer.Text("pwdLastSet")) is { } set)
        {
            Add(answer, "machine password set", Time(set, zone));
        }

        Add(answer, "ou", Fence(AdValues.Parent(computer.Dn)));
        foreach (string field in (string[])["description", "location"])
        {
            if (computer.Text(field) is { } value)
            {
                Add(answer, field, Fence(Free(value, source.Redacted)!));
            }
        }

        if (computer.Text("managedBy") is { } owner)
        {
            answer.Fields.Add(new DirectoryField("managed by", Fence(AdValues.FirstName(owner)), new DirectoryRowTarget(owner, AdValues.FirstName(owner))));
        }

        // memberOf read with its range (2026-10-23, the admin review's Q8), as a user's is.
        var (memberOf, memberOfPartial) = computer.ValuesOrFirstRange("memberOf");
        if (memberOfPartial)
        {
            answer.Notes.Add(DirectoryText.FirstRangeNote);
        }

        var groups = memberOf.Select(g => (Name: AdValues.FirstName(g), Dn: g)).ToList();
        if (PrimaryGroupOf(session, baseDn, computer, deadline) is { } primary && !groups.Any(g => string.Equals(g.Dn, primary.Dn, StringComparison.OrdinalIgnoreCase)))
        {
            groups.Add(primary);
        }

        if (groups.Count > 0)
        {
            var sorted = groups.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
            string label = "groups (" + sorted.Count.ToString(CultureInfo.InvariantCulture) + ")";
            answer.Fields.Add(new DirectoryField(label, string.Join(", ", sorted.Select(g => Fence(g.Name))), Links: LinkTable(label, sorted)));
            // Its direct groups alone: the groups above them are ad_memberof's (the code review's 48).
            answer.Notes.Add(DirectoryText.MemberOfPointer);
        }

        return answer;
    }

    // ── Finds ───────────────────────────────────────────────────────────────

    /// <summary>
    /// <c>ad_find</c>: the stored attributes filtered on the server, the constructed ones refined here, all inside the 1,000-entry cap (the client
    /// step counted too); never-signed-in accounts listed apart for the stale kinds.
    /// </summary>
    public static string Find(IDirectorySession session, DirectorySource source, string kind, int days, string? words, int limit, DateTimeOffset now, TimeZoneInfo zone) =>
        DirectoryRender.ForModel(FindAnswer(session, source, new FindOptions(kind, days, words, limit), now, zone));

    public static string Find(IDirectorySession session, DirectorySource source, FindOptions options, DateTimeOffset now, TimeZoneInfo zone) =>
        DirectoryRender.ForModel(FindAnswer(session, source, options, now, zone));

    /// <summary>
    /// A find's answer (2026-10-15, the AD gaps plan, §2 and §3): the kinds of <see cref="FindKinds"/>, each a filter built by
    /// <see cref="LdapFilter"/> and a list in the <c>account  ⟪display⟫  detail</c> shape, optionally held to one OU (<see cref="Branch"/>).
    /// </summary>
    public static DirectoryAnswer FindAnswer(IDirectorySession session, DirectorySource source, FindOptions o, DateTimeOffset now, TimeZoneInfo zone, DirectoryDeadline deadline = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(o);
        string baseDn = source.Domain.BaseDn;
        string head = HeadOf(session, source.Domain);
        string scope = baseDn;
        string where = source.Where;
        if (o.Ou is { } ou)
        {
            var (branch, candidates) = Branch(session, baseDn, ou, deadline);
            if (branch is null)
            {
                return candidates.Count > 0 ? AmbiguousOu(ou, candidates, baseDn, source.Redacted) : DirectoryAnswer.Refused(DirectoryText.NotFound("OU", ou, source.Where));
            }

            scope = branch.Dn;
            where = PathOf(branch, baseDn) + " (" + source.Where + ")";
        }

        if (o.Field == "office" && source.Redacted)
        {
            return DirectoryAnswer.Refused(DirectoryText.OfficeRedacted);
        }

        var answer = Start("find", now, zone);
        var main = new DirectoryTable(Columns(o), list: true) { Shown = o.Limit, CutNote = _ => "… more; lower limit or narrow the search" };
        DirectoryTable? apart = null;
        bool cut = false;
        bool timed = false;
        string what;
        int cap = o.Cap;
        // A redacted scan's read is cut at its window by design, never the cap (2026-10-23, the branch review of DP7): only its matches count.
        DirectoryResults Search(string filter, IReadOnlyList<string> attributes, int size) => Read(filter, attributes, size, scan: false);
        DirectoryResults ScanSearch(string filter, IReadOnlyList<string> attributes, int size) => Read(filter, attributes, size, scan: true);
        DirectoryResults Read(string filter, IReadOnlyList<string> attributes, int size, bool scan)
        {
            if (!deadline.CanStart)
            {
                timed = true;
                return new DirectoryResults([], false, true);
            }

            var found = session.Search(scope, DirectoryScope.Subtree, filter, attributes, size, paged: true, deadline.Limit);
            timed |= found.TimedOut;
            cut |= !scan && found.Truncated && !found.TimedOut;
            return found;
        }

        switch (o.Kind)
        {
            case "locked":
            {
                what = "locked users";
                var policies = new PolicyCache(session, head, deadline);
                foreach (var e in Search(LdapFilter.LockedCandidates, AdAttributes.Find, cap).Entries)
                {
                    if (policies.For(e) is not { } own)
                    {
                        timed = true;
                        break;
                    }

                    var state = State(e, own, now);
                    if (state.Locked)
                    {
                        main.Rows.Add(Row(Acct(e) + "  " + Fence(Display(e)) + "  locked " + (state.LockedAt is { } at ? Time(at, zone) : "") + (state.Unlocks is { } u ? ", unlocks " + Time(u, zone) : ""),
                            e, [e.Text("sAMAccountName"), Display(e), DirectoryCell.At(state.LockedAt), DirectoryCell.At(state.Unlocks)]));
                    }
                }

                break;
            }

            case "password_expiring":
            {
                what = "passwords ending within " + o.Days.ToString(CultureInfo.InvariantCulture) + " days";
                var policies = new PolicyCache(session, head, deadline);
                var limitDate = now.AddDays(o.Days);
                var states = new List<(DirectoryEntry Entry, AdAccountState State)>();
                foreach (var e in Search(LdapFilter.ExpiringCandidates, AdAttributes.Find, cap).Entries)
                {
                    if (policies.For(e) is not { } own)
                    {
                        timed = true;
                        break;
                    }

                    states.Add((e, State(e, own, now)));
                }

                foreach (var (e, state) in states.Where(p => p.State.Expires is { } x && x <= limitDate).OrderBy(p => p.State.Expires))
                {
                    main.Rows.Add(Row(Acct(e) + "  " + Fence(Display(e)) + "  " + (state.Expires < now ? "expired " : "expires ") + Time(state.Expires!.Value, zone) + " (" + state.ExpiresHow + ")",
                        e, [e.Text("sAMAccountName"), Display(e), DirectoryCell.At(state.Expires), state.ExpiresHow]));
                }

                break;
            }

            case "disabled":
            {
                what = "disabled users";
                foreach (var e in Search(LdapFilter.DisabledUsers, AdAttributes.Find, cap).Entries)
                {
                    main.Rows.Add(Row(Acct(e) + "  " + Fence(Display(e)), e, [e.Text("sAMAccountName"), Display(e)]));
                }

                break;
            }

            case "stale_users":
            case "stale_computers":
            {
                bool computers = o.Kind == "stale_computers";
                what = (computers ? "computers" : "users") + " not signed in for " + o.Days.ToString(CultureInfo.InvariantCulture) + " days";
                long cutoff = AdValues.ToFileTime(now.AddDays(-o.Days));
                if (o.Days < DirectoryText.StaleLagDays)
                {
                    // lastLogonTimestamp replicates every 9 to 14 days (2026-10-23, the admin review's V5, decision DA6): run, and say so.
                    answer.Notes.Add(DirectoryText.StaleLagNote);
                }

                var found = Search(LdapFilter.StaleSince(computers, cutoff), AdAttributes.Find, cap);
                // Its own read, its title a count only when whole (2026-10-23, the admin review's Q12: sized by what was left of the cap, its
                // capped read printed as the count).
                var never = Search(LdapFilter.NeverSignedIn(computers), AdAttributes.Find, cap);
                string NameOf(DirectoryEntry e) => e.Text(computers ? "dNSHostName" : "displayName") ?? AdValues.FirstName(e.Dn);
                foreach (var e in found.Entries.OrderBy(e => AdValues.Integer(e.Text("lastLogonTimestamp")) ?? 0))
                {
                    var last = AdValues.FileTime(e.Text("lastLogonTimestamp"));
                    main.Rows.Add(Row(Acct(e) + "  " + Fence(NameOf(e)) + "  last " + (last is { } l ? Time(l, zone) : "?"), e, [e.Text("sAMAccountName"), NameOf(e), DirectoryCell.At(last)]));
                }

                apart = new DirectoryTable(main.Columns)
                {
                    Title = "never signed in (" + never.Entries.Count.ToString(CultureInfo.InvariantCulture) + (never.Truncated ? "+" : "") + ")",
                    TitleInModel = true,
                    Section = "never signed in",
                    Shown = Math.Max(10, o.Limit / 2),
                    CutReserve = 400,
                };
                foreach (var e in never.Entries)
                {
                    apart.Rows.Add(Row(Acct(e) + "  " + Fence(NameOf(e)), e, [e.Text("sAMAccountName"), NameOf(e), DirectoryCell.None]));
                }

                break;
            }

            case "name" when !o.Contains && o.Type != "ou":
            {
                // By the start of a first, last, display or account name (2026-11-30, the user's ask): the indexes answer it, the rows read
                // only their names, and no description is scanned (a redacted domain's names are matched on the server: names are no free text).
                what = DirectoryText.NamesStarting(o.Type is null ? null : Plural(o.Type), o.Words ?? "");
                var entries = Search(LdapFilter.NameStarts(o.Words ?? "", o.Type), AdAttributes.NameRow, cap).Entries;
                foreach (var e in entries)
                {
                    main.Rows.Add(NameRow(e, o.Type, source.Redacted));
                }

                if (entries.Count == 0 && !timed)
                {
                    answer.Notes.Add(DirectoryText.NothingStarts(o.Words ?? ""));
                }

                break;
            }

            case "name":
            {
                what = o.Type is null ? "names holding \"" + (o.Words ?? "") + "\"" : Plural(o.Type) + " whose names or descriptions hold \"" + (o.Words ?? "") + "\"";
                var attributes = o.Type == "ou" ? AdAttributes.Ou : AdAttributes.Find;

                // Under redacted the server is never asked about description text (2026-10-23, the admin review's E2, decision DA5: a hit or a
                // miss told hidden text a character at a time): names on the server, descriptions matched here on their redacted value. A later
                // page of the scan (scan_from) reads only the scan.
                var entries = new List<DirectoryEntry>();
                if (o.ScanFrom == 0)
                {
                    entries.AddRange(Search(LdapFilter.NameContains(o.Words ?? "", o.Type, descriptions: !source.Redacted), attributes, cap).Entries);
                }

                if (source.Redacted)
                {
                    var seen = new HashSet<string>(entries.Select(e => e.Dn), StringComparer.OrdinalIgnoreCase);
                    var scan = ScanRedacted(ScanSearch, LdapFilter.KindTerm(o.Type), attributes, "description", o.Words ?? "", o.ScanFrom, cap - entries.Count);
                    entries.AddRange(scan.Matched.Where(e => seen.Add(e.Dn)));
                    cut |= scan.Capped;
                    answer.Notes.Add(ScanNote("descriptions", scan, o));
                }

                foreach (var e in entries)
                {
                    main.Rows.Add(o.Type == "ou" ? OuRow(e, source.Redacted, baseDn) : NameRow(e, o.Type, source.Redacted));
                }

                break;
            }

            case "field":
            {
                string type = o.Type ?? "user";
                string field = o.Field ?? "description";
                string attribute = AdAttributes.Fields[field];
                // A name field (2026-11-30): matched on the server, redacted or not, by its start unless match: contains; its rows read only names.
                bool nameField = AdAttributes.NameFields.Contains(field);
                bool starts = nameField && !o.Contains;
                what = Plural(type) + " whose " + field + (starts ? " starts with" : " holds") + " \"" + (o.Words ?? "") + "\"";
                IReadOnlyList<string> attributes = type == "ou" ? AdAttributes.Ou : nameField ? [.. AdAttributes.NameRow, attribute] : [.. AdAttributes.Find, attribute];
                IReadOnlyList<DirectoryEntry> entries;
                if (nameField)
                {
                    entries = Search(starts ? LdapFilter.FieldStarts(type, attribute, o.Words ?? "") : LdapFilter.FieldContains(type, attribute, o.Words ?? ""), attributes, cap).Entries;
                }
                else if (source.Redacted)
                {
                    // A free-text field matched here, on its redacted value, never on the server (E2, DA5; C3 redacts the four alike).
                    var scan = ScanRedacted(ScanSearch, "(&" + LdapFilter.TypeTerm(type) + "(" + attribute + "=*))", attributes, attribute, o.Words ?? "", o.ScanFrom, cap);
                    entries = scan.Matched;
                    cut |= scan.Capped;
                    answer.Notes.Add(ScanNote(field, scan, o));
                }
                else
                {
                    entries = Search(LdapFilter.FieldContains(type, attribute, o.Words ?? ""), attributes, cap).Entries;
                }

                foreach (var e in entries)
                {
                    string? value = nameField ? e.Text(attribute) : Free(e.Text(attribute), source.Redacted);
                    main.Rows.Add(type == "ou" ? OuRow(e, source.Redacted, baseDn)
                        : Row((type == "contact" ? "" : Acct(e) + "  ") + Fence(Display(e)) + "  " + Fence(value ?? ""), e, [e.Text("sAMAccountName"), Display(e), value]));
                }

                break;
            }

            case "os":
            {
                what = "computers whose OS holds \"" + (o.Words ?? "") + "\"";
                foreach (var e in Search(LdapFilter.OsContains(o.Words ?? ""), AdAttributes.Find, cap).Entries)
                {
                    var last = AdValues.FileTime(e.Text("lastLogonTimestamp"));
                    string host = e.Text("dNSHostName") ?? AdValues.FirstName(e.Dn);
                    string system = (e.Text("operatingSystem") ?? "") + (e.Text("operatingSystemVersion") is { } v ? " " + v : "");
                    main.Rows.Add(Row(Acct(e) + "  " + Fence(host) + "  " + Fence(system) + "  last " + (last is { } l ? Time(l, zone) : DirectoryText.NeverWord),
                        e, [e.Text("sAMAccountName"), host, e.Text("operatingSystem"), e.Text("operatingSystemVersion"), DirectoryCell.At(last)]));
                }

                break;
            }

            case "password_never_expires":
            {
                what = "users whose password never expires";
                foreach (var e in Search(LdapFilter.PasswordNeverExpires, AdAttributes.Find, cap).Entries)
                {
                    bool disabled = ((AdValues.Integer(e.Text("userAccountControl")) ?? 0) & AdValues.AccountDisable) != 0;
                    main.Rows.Add(Row(Acct(e) + "  " + Fence(Display(e)) + (disabled ? "  disabled" : ""), e, [e.Text("sAMAccountName"), Display(e), disabled ? "disabled" : null]));
                }

                break;
            }

            case "account_expiring":
            {
                what = "accounts expiring within " + o.Days.ToString(CultureInfo.InvariantCulture) + " days";
                long from = AdValues.ToFileTime(now);
                foreach (var e in Search(LdapFilter.AccountExpiresBetween(from, AdValues.ToFileTime(now.AddDays(o.Days))), AdAttributes.Find, cap).Entries.OrderBy(e => AdValues.Integer(e.Text("accountExpires"))))
                {
                    var ends = AdValues.FileTime(e.Text("accountExpires"));
                    main.Rows.Add(Row(Acct(e) + "  " + Fence(Display(e)) + "  expires " + (ends is { } x ? Time(x, zone) : "?"), e, [e.Text("sAMAccountName"), Display(e), DirectoryCell.At(ends)]));
                }

                var expired = Search(LdapFilter.AccountExpiresBetween(1, from), AdAttributes.Find, cap);
                apart = new DirectoryTable(main.Columns)
                {
                    Title = "already expired (" + expired.Entries.Count.ToString(CultureInfo.InvariantCulture) + (expired.Truncated ? "+" : "") + ")",
                    TitleInModel = true,
                    Section = "already expired",
                    Shown = Math.Max(10, o.Limit / 2),
                    CutReserve = 400,
                };
                foreach (var e in expired.Entries.OrderByDescending(e => AdValues.Integer(e.Text("accountExpires"))))
                {
                    var ends = AdValues.FileTime(e.Text("accountExpires"));
                    apart.Rows.Add(Row(Acct(e) + "  " + Fence(Display(e)) + "  expired " + (ends is { } x ? Time(x, zone) : "?"), e, [e.Text("sAMAccountName"), Display(e), DirectoryCell.At(ends)]));
                }

                break;
            }

            case "created":
            {
                what = (o.Type is null ? "objects" : Plural(o.Type)) + " created in the last " + o.Days.ToString(CultureInfo.InvariantCulture) + " days";
                var found = Search(LdapFilter.CreatedSince(o.Type, now.AddDays(-o.Days)), o.Type == "ou" ? AdAttributes.Ou : AdAttributes.Find, cap);
                foreach (var e in found.Entries.OrderByDescending(e => e.Text("whenCreated"), StringComparer.Ordinal))
                {
                    var made = AdValues.GeneralizedTime(e.Text("whenCreated"));
                    string at = made is { } m ? Time(m, zone) : "?";
                    main.Rows.Add(o.Type == "ou"
                        ? OuRow(e, source.Redacted, baseDn, "  created " + at, DirectoryCell.At(made))
                        : Row((o.Type == "contact" ? "" : Acct(e) + "  ") + KindOf(e) + "  " + Fence(Display(e)) + "  created " + at, e, [e.Text("sAMAccountName"), KindOf(e), Display(e), DirectoryCell.At(made)]));
                }

                break;
            }

            case "privileged":
            {
                what = "privileged accounts";
                (apart, var missing) = Privileged(session, head, main, cap, deadline, ref cut, ref timed);
                if (missing.Count > 0)
                {
                    answer.Notes.Add(DirectoryText.MissingProtected(missing));
                }

                break;
            }

            case "empty_groups":
            {
                what = "empty groups";
                var candidates = Search(LdapFilter.EmptyGroupCandidates, AdAttributes.Find, cap).Entries;
                var used = new HashSet<uint>();
                // A group whose primary-group search was cut, ran out of time or never ran is not called empty (2026-10-23, the admin review's
                // G12: still someone's primary group, it was listed as a deletion candidate with Partial false).
                var unsure = new HashSet<uint>();
                var rids = candidates.Select(e => e.Values("objectSid") is { Count: > 0 } s ? AdValues.Rid(s[0]) : null).OfType<uint>().Distinct().ToList();
                foreach (var batch in rids.Chunk(DirectoryLimits.SidBatch))
                {
                    if (!deadline.CanStart)
                    {
                        timed = true;
                        unsure.UnionWith(batch);
                        continue;
                    }

                    var primary = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.PrimaryGroupIn(null, batch), ["primaryGroupID"], DirectoryLimits.MaxCounted, paged: true, deadline.Limit);
                    used.UnionWith(primary.Entries.Select(e => (uint)(AdValues.Integer(e.Text("primaryGroupID")) ?? 0)));
                    if (primary.Truncated || primary.TimedOut)
                    {
                        unsure.UnionWith(batch);
                        timed |= primary.TimedOut;
                        cut |= primary.Truncated && !primary.TimedOut;
                    }
                }

                if (unsure.Count > 0)
                {
                    answer.Notes.Add(DirectoryText.EmptyGroupsUnsure(candidates.Count(e => e.Values("objectSid") is { Count: > 0 } s && AdValues.Rid(s[0]) is { } rid && unsure.Contains(rid) && !used.Contains(rid))));
                }

                foreach (var e in candidates.Where(e => !(e.Values("objectSid") is { Count: > 0 } s && AdValues.Rid(s[0]) is { } rid && (used.Contains(rid) || unsure.Contains(rid)))).OrderBy(e => e.Text("sAMAccountName") ?? Display(e), StringComparer.OrdinalIgnoreCase))
                {
                    main.Rows.Add(Row(Acct(e) + "  " + Fence(Display(e)) + "  " + GroupType(e) + Described(e, source.Redacted), e, [e.Text("sAMAccountName"), Display(e), GroupType(e), Free(e.Text("description"), source.Redacted)]));
                }

                break;
            }

            default:
                return DirectoryAnswer.Refused(DirectoryText.BadKind(o.Kind));
        }

        int count = main.Rows.Count;
        answer.Partial = cut || timed;
        answer.Head = $"{what} in {where}: {count.ToString(CultureInfo.InvariantCulture)}" + (count > o.Limit ? $", the first {o.Limit.ToString(CultureInfo.InvariantCulture)} shown" : "")
            + (cut ? "; " + DirectoryText.CapNote(cap, o.CanSave && cap < DirectoryLimits.MaxCounted) : "")
            + (timed ? "; " + DirectoryText.StoppedAtTimeLimit : "");
        answer.Tables.Add(main);
        if (apart is { Rows.Count: > 0 })
        {
            answer.Tables.Add(apart);
        }

        return answer;
    }

    /// <summary>A find's columns: the account and the name, then the kind's own (a kind column where one list can mix kinds); an OU list's path and description.</summary>
    private static IReadOnlyList<DirectoryColumn> Columns(FindOptions o)
    {
        DirectoryColumn account = new(DirectoryText.ColAccount), name = new(DirectoryText.ColName, Flexible: true), kind = new(DirectoryText.ColKind),
            description = new(DirectoryText.ColDescription, Flexible: true);
        if (o.Type == "ou" && o.Kind is "name" or "field" or "created")
        {
            return o.Kind == "created" ? [new(DirectoryText.ColPath, Flexible: true), description, new(DirectoryText.ColCreated, Date: true)] : [new(DirectoryText.ColPath, Flexible: true), description];
        }

        return o.Kind switch
        {
            "locked" => [account, name, new(DirectoryText.ColLockedSince, Date: true), new(DirectoryText.ColUnlocks, Date: true)],
            "password_expiring" => [account, name, new(DirectoryText.ColExpires, Date: true), new(DirectoryText.ColHow)],
            "stale_users" or "stale_computers" => [account, name, new(DirectoryText.ColLastSignIn, Date: true)],
            "name" => o.Type switch
            {
                null => [account, kind, name],
                "group" => [account, name, new(DirectoryText.ColType), description],
                _ => [account, name, description],
            },
            "field" => [account, name, new(o.Field ?? DirectoryText.ColDescription, Flexible: true)],
            "os" => [account, name, new(DirectoryText.ColOs, Flexible: true), new(DirectoryText.ColVersion), new(DirectoryText.ColLastSignIn, Date: true)],
            "password_never_expires" => [account, name, new(DirectoryText.ColState)],
            "account_expiring" => [account, name, new(DirectoryText.ColExpires, Date: true)],
            "created" => [account, kind, name, new(DirectoryText.ColCreated, Date: true)],
            "privileged" => [account, kind, name, new(DirectoryText.ColGroups, Flexible: true), new(DirectoryText.ColVia, Flexible: true)],
            "empty_groups" => [account, name, new(DirectoryText.ColType), description],
            _ => [account, name],
        };
    }

    /// <summary>The protected groups of Microsoft's AdminSDHolder list (Appendix C), by RID under the domain's SID, then the builtin ones.</summary>
    private static readonly (uint Rid, string Name)[] DomainProtected = [(512, "Domain Admins"), (518, "Schema Admins"), (519, "Enterprise Admins"), (526, "Key Admins"), (527, "Enterprise Key Admins")];

    private static readonly (string Sid, string Name)[] BuiltinProtected =
        [("S-1-5-32-544", "Administrators"), ("S-1-5-32-548", "Account Operators"), ("S-1-5-32-549", "Server Operators"), ("S-1-5-32-550", "Print Operators"), ("S-1-5-32-551", "Backup Operators"), ("S-1-5-32-552", "Replicator")];

    /// <summary>
    /// <c>privileged</c> (2026-10-15, the AD gaps plan, §3): the members at any depth of the protected groups (found by SID; Domain Controllers and
    /// Read-only DCs left out, their members being DCs by design) — users, computers, service accounts, each with its groups and the group it
    /// comes through — in one walk over all the roots; then, apart, the objects marked <c>adminCount=1</c> the walk did not reach (not the walked
    /// groups, which carry it too, nor a DC), the built-in Administrator (500) and krbtgt (502) marked expected. A protected group the domain
    /// does not have (Key Admins before 2016, Schema and Enterprise Admins outside the forest root) is named.
    /// </summary>
    /// <remarks>
    /// Since 2026-10-23 (the admin review): read under the domain's head, not a configured base (H1); every member not a group is listed —
    /// foreign principals, members in another domain or not readable (H2: only users, computers and service accounts were, so admin paths went
    /// uncounted); a walk that left groups unwalked is cut (Q3); an adminCount search that was cut or ran out of time says so (Q4), and when the
    /// walk did not end whole, an object it did not reach is "not reached", never "no longer protected" (Q2).
    /// </remarks>
    private static (DirectoryTable? Apart, IReadOnlyList<string> Missing) Privileged(IDirectorySession session, string baseDn, DirectoryTable main, int cap, DirectoryDeadline deadline, ref bool cut, ref bool timed)
    {
        var head = session.Search(baseDn, DirectoryScope.Base, "(objectClass=*)", ["objectSid"], 1, paged: false, deadline.Limit);
        string? domainSid = head.Entries.Count > 0 && head.Entries[0].Values("objectSid") is { Count: > 0 } sid ? AdValues.Sid(sid[0]) : null;
        var wanted = new List<(string Sid, string Name)>();
        if (domainSid is not null)
        {
            wanted.AddRange(DomainProtected.Select(p => (domainSid + "-" + p.Rid.ToString(CultureInfo.InvariantCulture), p.Name)));
        }

        wanted.AddRange(BuiltinProtected);
        var found = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.BySids(wanted.Select(w => AdValues.SidBytes(w.Sid)!)), AdAttributes.Member, wanted.Count + 5, paged: false, deadline.Limit);
        var roots = found.Entries.ToList();
        var foundSids = roots.Select(r => r.Values("objectSid") is { Count: > 0 } s ? AdValues.Sid(s[0]) : null).ToHashSet(StringComparer.Ordinal);
        var missing = wanted.Where(w => !foundSids.Contains(w.Sid)).Select(w => w.Name).ToList();
        var walk = Walk(session, baseDn, baseDn, roots, nested: true, "all", cap, deadline);
        cut |= walk.Cut || walk.GroupsCut;
        timed |= walk.TimedOut;
        bool whole = !walk.Cut && !walk.TimedOut && !walk.GroupsCut;

        // Which protected groups reach each member, and through which group: a walk from each root over the edges read.
        var reach = new Dictionary<string, (List<string> Roots, string? Via)>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            string rootName = Display(root);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root.Dn };
            var queue = new Queue<(string Dn, string? Via)>([(root.Dn, null)]);
            while (queue.Count > 0)
            {
                var (dn, via) = queue.Dequeue();
                foreach (string child in walk.Edges.TryGetValue(dn, out var children) ? children : [])
                {
                    if (!seen.Add(child) || !walk.Members.TryGetValue(child, out var member))
                    {
                        continue;
                    }

                    if (!reach.TryGetValue(child, out var known))
                    {
                        reach[child] = known = ([], null);
                    }

                    if (!known.Roots.Contains(rootName))
                    {
                        known.Roots.Add(rootName);
                    }

                    if (known.Via is null && via is not null)
                    {
                        reach[child] = (known.Roots, via);
                    }

                    if (member.Kind == "group")
                    {
                        queue.Enqueue((child, member.Name));
                    }
                }
            }
        }

        // The members by primary group (a Domain Admin whose primaryGroupID is 512 is in no member list): reached by the roots that reach that
        // group, or the root it is (2026-10-20, a review's finding: they were left out, then listed among the leftovers as no longer protected).
        var rootNames = roots.ToDictionary(r => r.Dn, Display, StringComparer.OrdinalIgnoreCase);
        foreach (var m in walk.Members.Values.Where(m => m.Primary && m.PrimaryGroupDn is not null))
        {
            var through = new List<string>();
            if (rootNames.TryGetValue(m.PrimaryGroupDn!, out var rootName))
            {
                through.Add(rootName);
            }

            if (reach.TryGetValue(m.PrimaryGroupDn!, out var above))
            {
                through.AddRange(above.Roots.Where(r => !through.Contains(r)));
            }

            if (through.Count > 0)
            {
                reach[m.Dn] = (through, rootName is null ? m.PrimaryGroup : null);
            }
        }

        var accounts = walk.Members.Values.Where(m => m.Kind != "group" && reach.ContainsKey(m.Dn)).OrderBy(SortKey, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var m in accounts)
        {
            var (inRoots, via) = reach[m.Dn];
            main.Rows.Add(new DirectoryRow(Plain(m.Account ?? "?") + "  " + m.KindWord + "  " + Fence(m.Name) + "  " + string.Join(", ", inRoots.Select(Fence)) + (via is null ? "" : " via " + Fence(via)),
                [m.Account, m.KindWord, m.Name, string.Join(", ", inRoots), via], m.Dn, m.Name, Opens: m.Opens));
        }

        // The objects once protected the walk did not reach: neither a member, nor a walked group, nor a DC or the DCs' groups.
        if (!deadline.CanStart)
        {
            timed = true;
            return (null, missing);
        }

        var marked = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.AdminCount, AdAttributes.Find, cap, paged: true, deadline.Limit);
        cut |= marked.Truncated && !marked.TimedOut;
        timed |= marked.TimedOut;
        var walked = walk.Groups.Select(g => g.Dn).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var apart = new DirectoryTable([new(DirectoryText.ColAccount), new(DirectoryText.ColKind), new(DirectoryText.ColName, Flexible: true), new(DirectoryText.ColNote, Flexible: true)])
        {
            TitleInModel = true,
            Section = DirectoryText.LeftoversSection,
            CutReserve = 400,
        };
        foreach (var e in marked.Entries.OrderBy(e => e.Text("sAMAccountName") ?? Display(e), StringComparer.OrdinalIgnoreCase))
        {
            string kind = KindOf(e);
            uint? rid = e.Values("objectSid") is { Count: > 0 } s ? AdValues.Rid(s[0]) : null;
            int uac = (int)(AdValues.Integer(e.Text("userAccountControl")) ?? 0);
            if (reach.ContainsKey(e.Dn) || walked.Contains(e.Dn) || (kind == "group" && rid is 516 or 521) || (uac & (AdValues.ServerTrustAccount | 0x4000000)) != 0)
            {
                continue;
            }

            string note = rid is 500 or 502 ? DirectoryText.ExpectedNote : whole ? DirectoryText.LeftoverNote : DirectoryText.NotReachedNote;
            apart.Rows.Add(Row(Acct(e) + "  " + kind + "  " + Fence(Display(e)) + "  " + note, e, [e.Text("sAMAccountName"), kind, Display(e), note]));
        }

        apart.Title = DirectoryText.LeftoversTitle + " (" + apart.Rows.Count.ToString(CultureInfo.InvariantCulture) + ")";
        return (apart, missing);
    }

    // ── OUs ─────────────────────────────────────────────────────────────────

    /// <summary>The containers the tree hides when the domain marks none advanced-view-only (what Active Directory Users and Computers hides).</summary>
    public static readonly IReadOnlySet<string> AdvancedContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Program Data", "Keys", "LostAndFound", "Infrastructure", "NTDS Quotas", "TPM Devices",
    };

    /// <summary>
    /// An OU a call names (2026-10-15, the AD gaps plan): a DN, a path (<c>Neon/Engineering</c>, a <c>/</c> in a name written <c>\/</c> and a
    /// <c>\</c> as <c>\\</c>, canonicalName's escaping) or a bare name; only an OU, a container or the builtin domain found by a search under the
    /// domain's base (so a Configuration or another domain's DN is refused, never searched). Several → the candidates.
    /// </summary>
    public static (DirectoryEntry? Found, IReadOnlyList<DirectoryEntry> Candidates) Branch(IDirectorySession session, string baseDn, string ou, DirectoryDeadline deadline = default)
    {
        ArgumentNullException.ThrowIfNull(ou);
        string text = ou.Trim();
        if (LooksLikeDn(text))
        {
            var byDn = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.ByDn(LdapFilter.OuLike, text), AdAttributes.Ou, 2, paged: false, deadline.Limit);
            return byDn.Entries.Count == 1 ? (byDn.Entries[0], []) : (null, []);
        }

        var parts = AdValues.PathParts(text);
        if (parts.Count == 0)
        {
            return (null, []);
        }

        // Every OU of that name, paged (2026-10-23, the admin review's H4: 50 were read, so Sites/Site97/Computers among 120 OUs named
        // Computers was not found).
        var found = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.OuNamed(parts[^1]), AdAttributes.Ou, DirectoryLimits.MaxEntries, paged: true, deadline.Limit).Entries;
        var matches = parts.Count > 1
            ? found.Where(e => AdValues.PathParts(PathOf(e, baseDn)).SequenceEqual(parts, StringComparer.OrdinalIgnoreCase)).ToList()
            : found.ToList();
        return matches.Count == 1 ? (matches[0], []) : (null, matches);
    }

    private static bool LooksLikeDn(string text) =>
        text.Contains('=', StringComparison.Ordinal) && (text.StartsWith("OU=", StringComparison.OrdinalIgnoreCase) || text.StartsWith("CN=", StringComparison.OrdinalIgnoreCase) || text.StartsWith("DC=", StringComparison.OrdinalIgnoreCase));

    /// <summary>An OU's path in the domain: its computed <c>canonicalName</c>, else worked out from its DN.</summary>
    private static string PathOf(DirectoryEntry e, string baseDn) => e.Text("canonicalName") is { } canonical ? AdValues.PathOfCanonical(canonical) : AdValues.CanonicalPath(e.Dn, baseDn);

    private static DirectoryAnswer AmbiguousOu(string name, IReadOnlyList<DirectoryEntry> candidates, string baseDn, bool redacted)
    {
        var table = new DirectoryTable([new(DirectoryText.ColPath, Flexible: true), new(DirectoryText.ColDescription, Flexible: true)]);
        foreach (var e in candidates.OrderBy(e => PathOf(e, baseDn), StringComparer.OrdinalIgnoreCase))
        {
            table.Rows.Add(OuRow(e, redacted, baseDn));
        }

        return new DirectoryAnswer
        {
            Error = DirectoryText.AmbiguousOu(name, table.Rows.Select(r => Fence(r.Cells[0]?.Text ?? "")).ToList()),
            Candidates = table,
            CandidatesTitle = DirectoryText.AmbiguousOuTitle(name, candidates.Count),
        };
    }

    /// <summary>An OU as a row: its path and description (and a created cell when asked); its card opens on a double-click.</summary>
    private static DirectoryRow OuRow(DirectoryEntry e, bool redacted, string baseDn, string? extraModel = null, DirectoryCell? extra = null, int indent = 0)
    {
        string path = PathOf(e, baseDn);
        string? description = Free(e.Text("description"), redacted);
        return new DirectoryRow(new string(' ', indent) + Fence(path) + (description is null ? "" : "  " + Fence(description)) + extraModel,
            extra is null ? [new DirectoryCell(path, Indent: indent), description] : [new DirectoryCell(path, Indent: indent), description, extra], e.Dn, path, Opens: true);
    }

    public static string Ou(IDirectorySession session, DirectorySource source, string? ou, int limit) => DirectoryRender.ForModel(OuAnswer(session, source, ou, limit));

    /// <summary>
    /// <c>ad_ou</c> (2026-10-15, the AD gaps plan, §4, the user's question: "tools that can search for and list OUs specifically?"): without an OU
    /// the tree — every OU and the containers one level under the base, as paths, the advanced-view ones hidden, sorted, up to 500; with one (or a
    /// clicked DN) its card — DN, description, owner, linked GPOs — and its direct objects counted by kind, the child OUs first, the first
    /// <paramref name="limit"/> listed.
    /// </summary>
    public static DirectoryAnswer OuAnswer(IDirectorySession session, DirectorySource source, string? ou, int limit, DirectoryDeadline deadline = default, bool canSave = false,
        string? dn = null, int cap = DirectoryLimits.MaxEntries, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        string baseDn = source.Domain.BaseDn;
        var answer = Start("ou", deadline.Now, zone ?? TimeZoneInfo.Utc);
        if (ou is null && dn is null)
        {
            return Tree(session, source, answer, deadline);
        }

        DirectoryEntry? branch;
        if (dn is not null)
        {
            var byDn = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.ByDn(LdapFilter.OuLike, dn), AdAttributes.Ou, 2, paged: false, deadline.Limit);
            branch = byDn.Entries.Count == 1 ? byDn.Entries[0] : null;
            if (branch is null)
            {
                return DirectoryAnswer.Refused(DirectoryText.Gone(ou ?? AdValues.FirstName(dn), source.Where));
            }
        }
        else
        {
            var (found, candidates) = Branch(session, baseDn, ou!, deadline);
            if (found is null)
            {
                return candidates.Count > 0 ? AmbiguousOu(ou!, candidates, baseDn, source.Redacted) : DirectoryAnswer.Refused(DirectoryText.NotFound("OU", ou!, source.Where));
            }

            branch = found;
        }

        string path = PathOf(branch, baseDn);
        answer.Self = new DirectoryRowTarget(branch.Dn, path);
        bool timed = !deadline.CanStart;
        var contents = timed ? new DirectoryResults([], false, true)
            : session.Search(branch.Dn, DirectoryScope.OneLevel, "(objectClass=*)", AdAttributes.OuContent, cap, paged: true, deadline.Limit);
        timed |= contents.TimedOut;
        bool cut = contents.Truncated && !contents.TimedOut;
        var entries = contents.Entries.Select(e => (Entry: e, Kind: KindOf(e))).ToList();
        var counts = entries.GroupBy(e => e.Kind).OrderBy(g => g.Key is "ou" or "container" ? 0 : 1).ThenByDescending(g => g.Count()).Select(g => KindCount(g.Key, g.Count())).ToList();
        int total = entries.Count;
        answer.Partial = cut || timed;
        answer.Head = $"OU {Fence(path)} in {source.Where}: {total.ToString("N0", CultureInfo.InvariantCulture)}{(cut ? "+" : "")} object" + (total == 1 ? "" : "s")
            + (counts.Count > 0 ? " (" + string.Join(", ", counts) + ")" : "")
            + (total > limit ? $", the first {limit.ToString(CultureInfo.InvariantCulture)} shown" : "")
            + (cut ? "; " + DirectoryText.CapNote(cap, canSave && cap < DirectoryLimits.MaxCounted) : "")
            + (timed ? "; " + DirectoryText.StoppedAtTimeLimit : "");
        Add(answer, "dn", Fence(branch.Dn));
        if (branch.Text("description") is { } description)
        {
            Add(answer, "description", Fence(Free(description, source.Redacted)!));
        }

        if (branch.Text("managedBy") is { } owner)
        {
            answer.Fields.Add(new DirectoryField("managed by", Fence(AdValues.FirstName(owner)), new DirectoryRowTarget(owner, AdValues.FirstName(owner))));
        }

        var (links, disabled, enforced) = AdValues.GpLinks(branch.Text("gPLink"));
        var linkWords = new List<string>(2);
        if (disabled > 0)
        {
            linkWords.Add(disabled.ToString(CultureInfo.InvariantCulture) + " disabled");
        }

        if (enforced > 0)
        {
            linkWords.Add(enforced.ToString(CultureInfo.InvariantCulture) + " enforced");
        }

        Add(answer, "GPOs linked", links == 0 ? "none" : links.ToString(CultureInfo.InvariantCulture) + (linkWords.Count > 0 ? " (" + string.Join(", ", linkWords) + ")" : ""));
        var table = new DirectoryTable([new(DirectoryText.ColAccount), new(DirectoryText.ColKind), new(DirectoryText.ColName, Flexible: true)]) { Shown = limit, CutNote = _ => "… more; lower limit" };
        foreach (var (e, kind) in entries.OrderBy(p => p.Kind is "ou" or "container" ? 0 : 1).ThenBy(p => p.Entry.Text("sAMAccountName") ?? Display(p.Entry), StringComparer.OrdinalIgnoreCase))
        {
            string? account = e.Text("sAMAccountName");
            string display = kind is "ou" or "container" ? e.Text("ou") ?? e.Text("name") ?? AdValues.FirstName(e.Dn) : Display(e);
            table.Rows.Add(new DirectoryRow((account is null ? DirectoryRender.NoValue : Plain(account)) + "  " + kind + "  " + Fence(display), [account, kind, display], e.Dn, display,
                Opens: kind is "user" or "group" or "computer" or AdValues.KindServiceAccount or "ou" or "container"));
        }

        answer.Tables.Add(table);
        return answer;
    }

    private static DirectoryAnswer Tree(IDirectorySession session, DirectorySource source, DirectoryAnswer answer, DirectoryDeadline deadline)
    {
        string baseDn = source.Domain.BaseDn;
        var ous = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.TreeOus, AdAttributes.Ou, MaxTree, paged: true, deadline.Limit);
        var tops = deadline.CanStart ? session.Search(baseDn, DirectoryScope.OneLevel, LdapFilter.TreeContainers, AdAttributes.Ou, 200, paged: false, deadline.Limit) : new DirectoryResults([], false, true);
        var all = ous.Entries.Concat(tops.Entries).GroupBy(e => e.Dn, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        static bool Advanced(DirectoryEntry e) => string.Equals(e.Text("showInAdvancedViewOnly"), "TRUE", StringComparison.OrdinalIgnoreCase);
        bool marked = all.Any(Advanced);
        var shown = all.Where(e => marked ? !Advanced(e) : !(AdValues.PathParts(PathOf(e, baseDn)) is [var top] && AdvancedContainers.Contains(top)))
            .Select(e => (Entry: e, Parts: AdValues.PathParts(PathOf(e, baseDn))))
            .OrderBy(p => p.Parts, PartsOrder.Instance)
            .ToList();
        bool timed = ous.TimedOut || tops.TimedOut;
        // The containers' read counts too (2026-10-23, the admin review's Q3).
        answer.Partial = timed || ous.Truncated || tops.Truncated;
        answer.Head = $"OU tree of {source.Where}: {shown.Count.ToString(CultureInfo.InvariantCulture)} OUs and containers" + (ous.Truncated && !ous.TimedOut ? $"; the first {MaxTree.ToString(CultureInfo.InvariantCulture)} OUs read" : "")
            + (timed ? "; " + DirectoryText.StoppedAtTimeLimit : "");
        var table = new DirectoryTable([new(DirectoryText.ColPath, Flexible: true), new(DirectoryText.ColDescription, Flexible: true)]) { CutNote = left => "… " + left.ToString(CultureInfo.InvariantCulture) + " more; name an OU" };
        foreach (var (e, parts) in shown)
        {
            table.Rows.Add(OuRow(e, source.Redacted, baseDn, indent: 2 * Math.Max(0, parts.Count - 1)));
        }

        answer.Tables.Add(table);
        return answer;
    }

    /// <summary>Paths compared part by part, so a branch's OUs follow it (a plain string order puts "Neon Team" between "Neon" and "Neon/Engineering").</summary>
    private sealed class PartsOrder : IComparer<IReadOnlyList<string>>
    {
        public static readonly PartsOrder Instance = new();

        public int Compare(IReadOnlyList<string>? x, IReadOnlyList<string>? y)
        {
            if (x is null || y is null)
            {
                return (x is null ? 0 : 1) - (y is null ? 0 : 1);
            }

            for (int i = 0; i < Math.Min(x.Count, y.Count); i++)
            {
                int c = StringComparer.OrdinalIgnoreCase.Compare(x[i], y[i]);
                if (c != 0)
                {
                    return c;
                }
            }

            return x.Count.CompareTo(y.Count);
        }
    }

    private static string KindCount(string kind, int count)
    {
        string noun = kind switch
        {
            "ou" => "OU",
            "foreign" => "foreign principal",
            _ => kind,
        };
        return count.ToString("N0", CultureInfo.InvariantCulture) + " " + noun + (count == 1 ? "" : "s");
    }

    // ── The domain ──────────────────────────────────────────────────────────

    public static string Domain(IDirectorySession session, DirectorySource source, DirectoryDeadline deadline = default, TimeZoneInfo? zone = null) => DirectoryRender.ForModel(DomainAnswer(session, source, deadline, zone));

    /// <summary>
    /// The domain's facts, and its fine-grained password policies (2026-10-15, the AD gaps plan, §5): as many as this account may see. Since
    /// 2026-10-23 (the admin review): read at the domain's head, not a configured base (H1), and on the call's clock and zone (E9).
    /// </summary>
    public static DirectoryAnswer DomainAnswer(IDirectorySession session, DirectorySource source, DirectoryDeadline deadline = default, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        string baseDn = HeadOf(session, source.Domain);
        var root = session.RootDse();
        var policy = Policy(session, baseDn, null, deadline);
        var answer = Start("domain", deadline.Now, zone ?? TimeZoneInfo.Utc);
        answer.Head = $"Domain {source.Where} ({Fence(baseDn)}): functional level {AdValues.FunctionalLevel(AdValues.Integer(root.Text("domainFunctionality")))}, forest {AdValues.FunctionalLevel(AdValues.Integer(root.Text("forestFunctionality")))}";
        var dcs = session.Search(baseDn, DirectoryScope.Subtree, LdapFilter.DomainControllers, ["dNSHostName", "cn", "operatingSystem"], 200, paged: true, deadline.Limit);
        var dcTable = new DirectoryTable([new(DirectoryText.ColDnsName), new(DirectoryText.ColOs, Flexible: true)], list: false) { Title = "domain controllers (" + dcs.Entries.Count.ToString(CultureInfo.InvariantCulture) + ")" };
        foreach (var e in dcs.Entries)
        {
            string host = e.Text("dNSHostName") ?? e.Text("cn") ?? "?";
            dcTable.Rows.Add(new DirectoryRow(Fence(host), [host, e.Text("operatingSystem")], e.Dn, e.Text("cn") ?? host, Opens: true));
        }

        answer.Fields.Add(new DirectoryField("domain controllers", string.Join(", ", dcs.Entries.Select(e => Fence(e.Text("dNSHostName") ?? e.Text("cn") ?? "?") + (e.Text("operatingSystem") is { } os ? " (" + Fence(os) + ")" : ""))), Links: dcTable));
        string config = root.Text("configurationNamingContext") ?? "";
        string schema = root.Text("schemaNamingContext") ?? "";
        var roles = new List<string>(5)
        {
            "PDC emulator " + Fence(RoleHolder(session, baseDn, deadline) ?? "?"),
            "RID master " + Fence(RoleHolder(session, "CN=RID Manager$,CN=System," + baseDn, deadline) ?? "?"),
            "infrastructure " + Fence(RoleHolder(session, "CN=Infrastructure," + baseDn, deadline) ?? "?"),
        };
        if (schema.Length > 0)
        {
            roles.Add("schema master " + Fence(RoleHolder(session, schema, deadline) ?? "?"));
        }

        if (config.Length > 0)
        {
            roles.Add("naming master " + Fence(RoleHolder(session, "CN=Partitions," + config, deadline) ?? "?"));
        }

        Add(answer, "roles", string.Join(" · ", roles));
        Add(answer, "password policy", PolicyWords(policy));
        Add(answer, "lockout", LockoutWords(policy));
        var policies = PasswordPolicies(session, baseDn, deadline);
        if (policies.Rows.Count == 0)
        {
            Add(answer, DirectoryText.PoliciesLabel, DirectoryText.PoliciesNone);
        }
        else
        {
            answer.Tables.Add(policies);
        }

        return answer;
    }

    /// <summary>
    /// The fine-grained password policies (one level under the Password Settings Container), by precedence. An account without rights reads a
    /// policy's object but none of its settings (checked on Samba as <c>reader</c>, 2026-10-15): such a one is named and said unreadable.
    /// </summary>
    private static DirectoryTable PasswordPolicies(IDirectorySession session, string baseDn, DirectoryDeadline deadline)
    {
        var table = new DirectoryTable([new(DirectoryText.ColName, Flexible: true), new(DirectoryText.ColPrecedence), new(DirectoryText.ColMaxAge), new(DirectoryText.ColMinLength),
            new(DirectoryText.ColLockout, Flexible: true), new(DirectoryText.ColAppliesTo, Flexible: true)], list: true) { TitleInModel = true, CutReserve = 400 };
        IReadOnlyList<DirectoryEntry> found;
        try
        {
            found = session.Search("CN=Password Settings Container,CN=System," + baseDn, DirectoryScope.OneLevel, LdapFilter.PasswordSettingsObjects, AdAttributes.PasswordSettings, 200, paged: false, deadline.Limit).Entries;
        }
        catch (DirectoryException)
        {
            found = [];
        }

        foreach (var p in found.OrderBy(p => AdValues.Integer(p.Text("msDS-PasswordSettingsPrecedence")) ?? long.MaxValue))
        {
            string name = p.Text("name") ?? AdValues.FirstName(p.Dn);
            var precedence = AdValues.Integer(p.Text("msDS-PasswordSettingsPrecedence"));
            if (SettingsUnreadable(p))
            {
                table.Rows.Add(new DirectoryRow(Fence(name) + "  " + DirectoryText.PolicyUnreadable, [name, null, null, null, DirectoryText.PolicyUnreadable, null], p.Dn, name));
                continue;
            }

            var settings = new AdPolicy(name, AdValues.Interval(p.Text("msDS-MaximumPasswordAge")), AdValues.Interval(p.Text("msDS-LockoutDuration")), AdValues.Integer(p.Text("msDS-LockoutThreshold")),
                AdValues.Interval(p.Text("msDS-LockoutObservationWindow")), AdValues.Integer(p.Text("msDS-MinimumPasswordLength")), null, false);
            var applies = p.Texts("msDS-PSOAppliesTo").Select(AdValues.FirstName).ToList();
            string maxAge = Span(settings.MaxPasswordAge, DirectoryText.NeverWord);
            string lockout = LockoutWords(settings);
            table.Rows.Add(new DirectoryRow(Fence(name) + "  precedence " + (precedence?.ToString(CultureInfo.InvariantCulture) ?? "?") + ", maximum age " + maxAge
                    + ", " + (settings.MinLength is { } min ? "at least " + min.ToString(CultureInfo.InvariantCulture) + " characters" : "no minimum length") + ", lockout " + lockout
                    + (applies.Count > 0 ? "; applies to " + string.Join(", ", applies.Select(Fence)) : ""),
                [name, precedence?.ToString(CultureInfo.InvariantCulture), maxAge, settings.MinLength?.ToString(CultureInfo.InvariantCulture), lockout, applies.Count > 0 ? string.Join(", ", applies) : null], p.Dn, name));
        }

        table.Title = DirectoryText.PoliciesTitle(table.Rows.Count);
        return table;
    }

    /// <remarks>
    /// An unread policy says so, and an unread minimum is unknown (2026-10-23, the admin review's Q6: "no minimum length" and "complexity off" were
    /// stated as facts from a head that answered nothing).
    /// </remarks>
    public static string PolicyWords(AdPolicy policy) =>
        policy.Unread ? DirectoryText.PolicyNotRead
        : (policy.MinLength is { } min ? (min == 0 ? "no minimum length" : "at least " + min.ToString(CultureInfo.InvariantCulture) + " characters") : "minimum length unknown")
        + (policy.History is { } history ? ", history " + history.ToString(CultureInfo.InvariantCulture) : "")
        + ", maximum age " + Span(policy.MaxPasswordAge, DirectoryText.NeverWord)
        + (policy.Complex ? ", complexity on" : ", complexity off");

    /// <remarks>An unread threshold is unknown, never "no threshold" (Q6).</remarks>
    public static string LockoutWords(AdPolicy policy) =>
        policy.Unread ? DirectoryText.PolicyNotRead
        : policy.LockoutThreshold is null ? "unknown"
        : policy.LockoutThreshold == 0 ? "never (no threshold)"
        : "after " + policy.LockoutThreshold.Value.ToString(CultureInfo.InvariantCulture) + " bad passwords within " + Span(policy.ObservationWindow, "any time")
          + ", for " + Span(policy.LockoutDuration, DirectoryText.ForeverWord);

    private static string Span(AdInterval? interval, string endless) => interval switch
    {
        null => "unknown",
        { Endless: true } => endless,
        { Span: { } span } => span.TotalDays >= 1 ? Math.Round(span.TotalDays).ToString(CultureInfo.InvariantCulture) + " days"
            : span.TotalHours >= 1 ? Math.Round(span.TotalHours).ToString(CultureInfo.InvariantCulture) + " hours"
            : Math.Round(span.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " minutes",
        _ => "unknown",
    };

    // ── Open by DN (a clicked row) ──────────────────────────────────────────

    /// <summary>
    /// The card a clicked row opens (2026-10-15, the AD gaps plan, §6b): the object by its DN (one result, never an ambiguous name), its card picked
    /// by its own <c>objectClass</c> — a row's kind is never trusted over the object; a service account opens the computer card. Gone →
    /// <see cref="DirectoryText.Gone"/> by the row's name.
    /// </summary>
    public static DirectoryAnswer Open(IDirectorySession session, DirectorySource source, DirectoryRowTarget target, DateTimeOffset now, TimeZoneInfo zone, DirectoryDeadline deadline = default,
        bool nested = false, string members = "all", int limit = 100)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        var found = session.Search(source.Domain.BaseDn, DirectoryScope.Subtree, "(distinguishedName=" + LdapFilter.Escape(target.Dn) + ")", AdAttributes.Open, 2, paged: false, deadline.Limit);
        if (found.Entries.Count != 1)
        {
            return DirectoryAnswer.Refused(DirectoryText.Gone(target.Name, source.Where));
        }

        string dn = found.Entries[0].Dn;
        return AdValues.KindOf(found.Entries[0].Texts("objectClass")) switch
        {
            "user" => UserAnswer(session, source, target.Name, now, zone, dn, deadline),
            "group" => GroupAnswer(session, source, target.Name, nested, members, limit, zone, deadline, dn: dn),
            "computer" or AdValues.KindServiceAccount => ComputerAnswer(session, source, target.Name, zone, dn, deadline),
            "ou" or "container" => OuAnswer(session, source, target.Name, limit, deadline, dn: dn, zone: zone),
            _ => DirectoryAnswer.Refused(DirectoryText.Gone(target.Name, source.Where)),
        };
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private static DirectoryAnswer Start(string kind, DateTimeOffset now, TimeZoneInfo zone) => new() { Kind = kind, Now = now, Zone = zone };

    private static DirectoryRow Row(string model, DirectoryEntry e, IReadOnlyList<DirectoryCell?> cells) =>
        new(model, cells, e.Dn, Display(e), Opens: KindOf(e) is "user" or "group" or "computer" or AdValues.KindServiceAccount or "ou" or "container");

    private static string KindOf(DirectoryEntry entry) => AdValues.KindOf(entry.Texts("objectClass"));

    private static string Display(DirectoryEntry e) => e.Text("displayName") ?? e.Text("cn") ?? AdValues.FirstName(e.Dn);

    private static string Acct(DirectoryEntry e) => Plain(e.Text("sAMAccountName") ?? "?");

    private static string GroupType(DirectoryEntry e) => AdValues.Integer(e.Text("groupType")) is { } type ? AdValues.GroupKind(type) : "group";

    private static string Described(DirectoryEntry e, bool redacted) => Free(e.Text("description"), redacted) is { } description ? "  " + Fence(description) : "";

    /// <summary>A name search's row, by the type asked (none: users, groups and computers with their kind); an OU's is <c>OuRow</c>.</summary>
    private static DirectoryRow NameRow(DirectoryEntry e, string? type, bool redacted) => type switch
    {
        null => Row(Acct(e) + "  " + KindOf(e) + "  " + Fence(Display(e)), e, [e.Text("sAMAccountName"), KindOf(e), Display(e)]),
        "group" => Row(Acct(e) + "  " + Fence(Display(e)) + "  " + GroupType(e) + Described(e, redacted), e, [e.Text("sAMAccountName"), Display(e), GroupType(e), Free(e.Text("description"), redacted)]),
        "contact" => Row(Fence(Display(e)) + Described(e, redacted), e, [null, Display(e), Free(e.Text("description"), redacted)]),
        _ => Row(Acct(e) + "  " + Fence(Display(e)) + Described(e, redacted), e, [e.Text("sAMAccountName"), Display(e), Free(e.Text("description"), redacted)]),
    };

    /// <summary>
    /// The objects <paramref name="filter"/> finds, read page by page from the <paramref name="from"/>th up to
    /// <see cref="DirectoryLimits.RedactedScan"/> more (or the call's deadline), whose <paramref name="attribute"/>, redacted, holds
    /// <paramref name="words"/> (case ignored), at most <paramref name="cap"/> of them (2026-10-23, the admin review's E2, decision DA5). How
    /// many were read, and whether more are left (the scan stopped at its limit, or the deadline). Since the branch review of 2026-10-23 (DP7):
    /// whether more matched than the cap (<c>Capped</c>, the find's own cut), and whether the deadline ended the read before it reached
    /// <paramref name="from"/> (<c>Unreached</c>: no next call then, or the model would repeat the same one forever).
    /// </summary>
    private static ScanRead ScanRedacted(Func<string, IReadOnlyList<string>, int, DirectoryResults> search,
        string filter, IReadOnlyList<string> attributes, string attribute, string words, int from, int cap)
    {
        var read = search(filter, attributes, from + DirectoryLimits.RedactedScan);
        var scanned = read.Entries.Skip(from).ToList();
        string wanted = words.Trim();
        var all = scanned.Where(e => e.Text(attribute) is { } value && ToolRedaction.Text(value).Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        int room = Math.Max(0, cap);
        bool unreached = scanned.Count == 0 && read.TimedOut;
        return new ScanRead(all.Take(room).ToList(), scanned.Count, !unreached && (read.Truncated || read.TimedOut), all.Count > room, unreached);
    }

    private sealed record ScanRead(IReadOnlyList<DirectoryEntry> Matched, int Scanned, bool More, bool Capped, bool Unreached);

    private static string ScanNote(string what, ScanRead scan, FindOptions o) => scan.Unreached
        ? DirectoryText.ScanUnreached(what, o.ScanFrom)
        : DirectoryText.RedactedScan(what, scan.Scanned, o.ScanFrom, scan.More ? DirectoryText.NextScan(o, o.ScanFrom + scan.Scanned) : null);

    /// <summary>
    /// A free-text value (a description, title, department, company, location) as a redacted read shows it (2026-10-23, the admin review's C3:
    /// fenced but not redacted, so a password typed into a description reached advisors and scripts); the value itself under full detail.
    /// </summary>
    private static string? Free(string? text, bool redacted) => text is null || !redacted ? text : ToolRedaction.Text(text);

    /// <summary>A find type's plural ("OUs", "service accounts", "users"), for the finds' heads and <c>/ad</c>'s titles.</summary>
    internal static string Plural(string type) => type switch
    {
        "ou" => "OUs",
        "service" => "service accounts",
        _ => type + "s",
    };

    private static string Fence(string text) => UntrustedText.Fenced(UntrustedText.Cut(text));

    /// <summary>
    /// An account name: fenced, one line, cut at 120 (2026-10-23, the admin review's C9: scrubbed only, so a 256-character sAMAccountName of
    /// instructions read as the app's own words in every head line and row).
    /// </summary>
    private static string Plain(string text) => DirectoryText.Plain(text);

    private static string Time(DateTimeOffset moment, TimeZoneInfo zone) => EventLogText.Time(moment, zone);

    private static void Add(DirectoryAnswer answer, string label, string value) => answer.Fields.Add(new DirectoryField(label, value));
}
