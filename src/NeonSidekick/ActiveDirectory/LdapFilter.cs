using System.Globalization;
using System.Text;

namespace NeonSidekick.ActiveDirectory;

/// <summary>
/// LDAP filters built, never written by the model (2026-10-15, the admin-tools plan): every value a user or the model gives is escaped by
/// RFC 4515 (<c>*</c> <c>(</c> <c>)</c> <c>\</c> and NUL as <c>\2a</c>, <c>\28</c>, <c>\29</c>, <c>\5c</c>, <c>\00</c>; every byte past
/// ASCII as its hex too), so there is no filter injection; the builders below are the only filters the directory tools send. Pure.
/// </summary>
public static class LdapFilter
{
    /// <summary>A value escaped for an equality or substring term.</summary>
    public static string Escape(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = new StringBuilder(value.Length + 8);
        foreach (byte b in Encoding.UTF8.GetBytes(value))
        {
            if (b is (byte)'*' or (byte)'(' or (byte)')' or (byte)'\\' or 0 || b >= 0x80)
            {
                text.Append('\\').Append(b.ToString("x2", CultureInfo.InvariantCulture));
            }
            else
            {
                text.Append((char)b);
            }
        }

        return text.ToString();
    }

    /// <summary>Raw bytes (a SID, a GUID) as a filter value: every byte as <c>\xx</c>.</summary>
    public static string EscapeBytes(ReadOnlySpan<byte> bytes)
    {
        var text = new StringBuilder(bytes.Length * 3);
        foreach (byte b in bytes)
        {
            text.Append('\\').Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }

    public const string Users = "(objectCategory=person)(objectClass=user)";
    public const string Computers = "(objectCategory=computer)";
    public const string Groups = "(objectCategory=group)";

    /// <summary>
    /// The user a name means: sAMAccountName, UPN, displayName, cn or mail equal to it; a <c>DOMAIN\name</c> also by the name after the
    /// backslash (2026-10-23, the admin review's J9: <c>LAB\carol</c> was "no user named"). Given <paramref name="domain"/> (its DNS name),
    /// only a prefix that names it — the DNS name or its first label, the usual NetBIOS name — counts (the branch review of DP7:
    /// <c>OTHERDOM\administrator</c>, a trusted domain's, answered with this domain's Administrator).
    /// </summary>
    public static string UserByName(string name, string? domain = null) => "(&" + Users + AnyName(name, domain) + ")";

    public static string GroupByName(string name, string? domain = null) =>
        "(&" + Groups + "(|(sAMAccountName=" + Escape(name) + ")(cn=" + Escape(name) + ")(displayName=" + Escape(name) + ")(mail=" + Escape(name) + ")" + Bare(name, domain) + "))";

    /// <summary>A <c>DOMAIN\name</c>'s account term, or nothing (J9); with <paramref name="domain"/>, only for a prefix naming it (DP7).</summary>
    private static string Bare(string name, string? domain)
    {
        int slash = name.IndexOf('\\', StringComparison.Ordinal);
        if (slash <= 0 || slash >= name.Length - 1 || name[..slash].Contains(' ', StringComparison.Ordinal))
        {
            return "";
        }

        string prefix = name[..slash].Trim();
        if (domain is { Length: > 0 })
        {
            string dns = domain.Trim().TrimEnd('.');
            string first = dns.Split('.')[0];
            if (!string.Equals(prefix, dns, StringComparison.OrdinalIgnoreCase) && !string.Equals(prefix, first, StringComparison.OrdinalIgnoreCase))
            {
                return "";
            }
        }

        return "(sAMAccountName=" + Escape(name[(slash + 1)..]) + ")";
    }

    /// <summary>
    /// The service accounts (2026-10-15, the AD gaps plan): group managed, standalone managed and Windows Server 2025's delegated one, by class,
    /// since <c>(objectCategory=computer)</c> does not match them (each has a category of its own).
    /// </summary>
    public const string ServiceAccounts = "(|(objectClass=msDS-GroupManagedServiceAccount)(objectClass=msDS-ManagedServiceAccount)(objectClass=msDS-DelegatedManagedServiceAccount))";

    /// <summary>
    /// The objects <c>ad_memberof</c> reads the groups of, for a lookup by DN (2026-11-12, the memberof plan): users, groups, computers and service
    /// accounts. <see cref="KindTerm"/> without a type leaves the service accounts out.
    /// </summary>
    public static readonly string MemberOfKinds = "(|" + KindTerm(null) + ServiceAccounts + ")";

    /// <summary>
    /// A computer or service account by exactly its name (2026-11-12, the code review's 4): the account with or without its <c>$</c>, the cn, or
    /// the whole DNS name — never a dotted name's first label, which <see cref="ComputerByName"/> tries (J14), so a type-less <c>ad_memberof
    /// jane.doe</c> never finds the computer <c>JANE</c>.
    /// </summary>
    public static string ComputerOrServiceExact(string name)
    {
        string host = name.Trim().TrimEnd('.');
        string bare = host.TrimEnd('$');
        return "(&(|" + Computers + ServiceAccounts + ")(|(sAMAccountName=" + Escape(bare + "$") + ")(cn=" + Escape(bare) + ")(dNSHostName=" + Escape(host) + ")))";
    }

    public const string Contacts = "(objectClass=contact)";

    public const string Ous = "(objectClass=organizationalUnit)";

    /// <summary>The containers an OU path may name: an OU, a container (<c>CN=Users</c>), the builtin domain.</summary>
    public const string OuLike = "(|(objectClass=organizationalUnit)(objectClass=container)(objectClass=builtinDomain))";

    /// <summary>
    /// A computer by its name: the account (with or without its <c>$</c>), the cn, or the DNS name. A service account matches too (2026-10-15, the
    /// AD gaps plan: <c>ad_computer svc_web$</c> finds a gMSA), by its own term here only: <see cref="Computers"/> stays machines for the rest.
    /// </summary>
    /// <remarks>
    /// A DNS name's trailing dot dropped and its first label tried as the account and cn (2026-10-23, the admin review's J14:
    /// <c>fs01.lab.neon.test.</c> was not found).
    /// </remarks>
    public static string ComputerByName(string name)
    {
        string host = name.Trim().TrimEnd('.');
        string bare = host.TrimEnd('$');
        int dot = bare.IndexOf('.', StringComparison.Ordinal);
        string first = dot > 0 ? bare[..dot] : bare;
        return "(&(|" + Computers + ServiceAccounts + ")(|(sAMAccountName=" + Escape(first + "$") + ")(cn=" + Escape(first) + ")(dNSHostName=" + Escape(host) + ")))";
    }

    private static string AnyName(string name, string? domain)
    {
        string v = Escape(name);
        return "(|(sAMAccountName=" + v + ")(userPrincipalName=" + v + ")(displayName=" + v + ")(cn=" + v + ")(mail=" + v + ")" + Bare(name, domain) + ")";
    }

    /// <summary>One object by its DN, inside a kind's term: what a clicked row opens (2026-10-15, the AD gaps plan).</summary>
    public static string ByDn(string kindTerm, string dn) => "(&" + kindTerm + "(distinguishedName=" + Escape(dn) + "))";

    /// <summary>Any of <paramref name="dns"/> (the members a walk resolves, 50 at a time).</summary>
    public static string ByDns(IEnumerable<string> dns) => "(|" + string.Concat(dns.Select(d => "(distinguishedName=" + Escape(d) + ")")) + ")";

    /// <summary>
    /// Anything whose names hold the words: <c>*words*</c>, the words escaped. The description too since 2026-10-15 (the AD gaps plan); users, groups
    /// and computers without a type, the one kind asked with one (<see cref="TypeTerm"/>).
    /// </summary>
    /// <remarks><paramref name="descriptions"/> false leaves the description term out (2026-10-23, DA5: a redacted read matches descriptions itself).</remarks>
    public static string NameContains(string words, string? type = null, bool descriptions = true)
    {
        string v = "*" + Escape(words.Trim()) + "*";
        string description = descriptions ? "(description=" + v + ")" : "";
        return type switch
        {
            "ou" => "(&" + Ous + "(|(ou=" + v + ")(name=" + v + ")" + description + "))",
            "contact" => "(&" + Contacts + "(|(cn=" + v + ")(displayName=" + v + ")(mail=" + v + ")" + description + "))",
            _ => "(&" + KindTerm(type) + "(|(sAMAccountName=" + v + ")(displayName=" + v + ")(cn=" + v + ")(mail=" + v + ")(userPrincipalName=" + v + ")" + description + "))",
        };
    }

    /// <summary>
    /// A name search's words (2026-11-30): split on spaces and commas, the empties dropped, so "Smith, John" and "John Smith" are the same
    /// two words. One split for the filter, the refusal and the close matches.
    /// </summary>
    public static string[] NameWords(string? words) =>
        (words ?? "").Split([' ', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// Each word starting a first, last, display or account name, the words ANDed (2026-11-30, the user's ask: a last-name search bogged down a
    /// large domain). All four attributes carry an index in AD, and an initial substring (<c>w*</c>) uses it, so the DC reads only the matches;
    /// a medial one (<c>*w*</c>, <see cref="NameContains"/>) walks every object in scope. With two or more words the whole phrase as typed
    /// may also start a display or account name, so "Domain Admins" and "Smith, John" still match. Throws on no words (a filter of none
    /// would match every object); <c>FindProblem</c> refuses those first.
    /// </summary>
    public static string NameStartsTerms(string words)
    {
        var parts = NameWords(words);
        if (parts.Length == 0)
        {
            throw new ArgumentException("A name search needs a word.", nameof(words));
        }

        string each = string.Concat(parts.Select(w =>
        {
            string v = Escape(w) + "*";
            return "(|(givenName=" + v + ")(sn=" + v + ")(displayName=" + v + ")(sAMAccountName=" + v + "))";
        }));
        if (parts.Length == 1)
        {
            return each;
        }

        string phrase = Escape(words.Trim()) + "*";
        return "(|(&" + each + ")(displayName=" + phrase + ")(sAMAccountName=" + phrase + "))";
    }

    /// <summary>
    /// The default name search (2026-11-30): <see cref="NameStartsTerms"/> inside <see cref="KindTerm"/> (users, groups and computers, or the one
    /// type). An OU's search stays <see cref="NameContains"/>: OUs have none of the four.
    /// </summary>
    public static string NameStarts(string words, string? type = null) => "(&" + KindTerm(type) + NameStartsTerms(words) + ")";

    /// <summary>The objects a name search reads: one type's, or users, groups and computers when none is given.</summary>
    public static string KindTerm(string? type) => type is null ? "(|(&" + Users + ")" + Groups + Computers + ")" : TypeTerm(type);

    /// <summary>The term for one of <c>ad_find</c>'s types: user, group, computer, ou, contact, service.</summary>
    public static string TypeTerm(string type) => type switch
    {
        "user" => "(&" + Users + ")",
        "group" => Groups,
        "computer" => Computers,
        "ou" => Ous,
        "contact" => Contacts,
        "service" => ServiceAccounts,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "not a type"),
    };

    /// <summary>Objects of <paramref name="type"/> whose <paramref name="attribute"/> holds the words.</summary>
    public static string FieldContains(string type, string attribute, string words) =>
        "(&" + TypeTerm(type) + "(" + attribute + "=*" + Escape(words.Trim()) + "*))";

    /// <summary>
    /// Objects of <paramref name="type"/> whose <paramref name="attribute"/> starts with the words (2026-11-30): the name fields' default, an
    /// initial substring the server can answer from an index where the attribute has one.
    /// </summary>
    public static string FieldStarts(string type, string attribute, string words) =>
        "(&" + TypeTerm(type) + "(" + attribute + "=" + Escape(words.Trim()) + "*))";

    /// <summary>Computers whose operating system holds the words.</summary>
    public static string OsContains(string words) => "(&" + Computers + "(operatingSystem=*" + Escape(words.Trim()) + "*))";

    /// <summary>Users whose password never expires (UAC 65536).</summary>
    public const string PasswordNeverExpires = "(&" + Users + "(userAccountControl:1.2.840.113556.1.4.803:=65536))";

    /// <summary>Users whose account expires between two FILETIMEs (0 and the largest value never fall in a range).</summary>
    public static string AccountExpiresBetween(long from, long to) =>
        "(&" + Users + "(accountExpires>=" + from.ToString(CultureInfo.InvariantCulture) + ")(accountExpires<=" + to.ToString(CultureInfo.InvariantCulture) + "))";

    /// <summary>Objects of the types (users, groups and computers by default) made since a moment, as GeneralizedTime.</summary>
    public static string CreatedSince(string? type, DateTimeOffset since) =>
        "(&" + (type is null ? "(|(&" + Users + ")" + Groups + Computers + ")" : TypeTerm(type)) + "(whenCreated>=" + AdValues.ToGeneralizedTime(since) + "))";

    /// <summary>Groups with no member that are no system object: the candidates for <c>empty_groups</c> (someone's primary group is taken out after).</summary>
    public const string EmptyGroupCandidates = "(&" + Groups + "(!(member=*))(!(isCriticalSystemObject=TRUE)))";

    /// <summary>Objects (of the kind's term, none for any) whose primary group is one of <paramref name="rids"/>.</summary>
    public static string PrimaryGroupIn(string? kindTerm, IEnumerable<uint> rids)
    {
        string any = "(|" + string.Concat(rids.Select(r => "(primaryGroupID=" + r.ToString(CultureInfo.InvariantCulture) + ")")) + ")";
        return kindTerm is null ? any : "(&" + kindTerm + any + ")";
    }

    /// <summary>The objects once marked protected (<c>adminCount=1</c>).</summary>
    public const string AdminCount = "(adminCount=1)";

    /// <summary>An OU or container named <paramref name="name"/> (its <c>ou</c> or <c>cn</c>).</summary>
    public static string OuNamed(string name) => "(&" + OuLike + "(|(ou=" + Escape(name) + ")(cn=" + Escape(name) + ")))";

    /// <summary>The OU tree's OUs (every depth) and the top's containers: the advanced-view ones are hidden after, from the attribute read.</summary>
    public const string TreeOus = Ous;

    public const string TreeContainers = "(|(objectClass=container)(objectClass=builtinDomain))";

    /// <summary>
    /// A domain's fine-grained password policies: everything one level under the Password Settings Container, by presence — an ordinary account
    /// may not read a PSO's <c>objectClass</c>, and a term on an attribute it cannot read never matches (checked on Samba as <c>reader</c>,
    /// 2026-10-15: <c>(objectClass=msDS-PasswordSettings)</c> found nothing where <c>(objectClass=*)</c> listed ShortPasswords).
    /// </summary>
    public const string PasswordSettingsObjects = "(objectClass=*)";

    /// <summary>Objects with any of <paramref name="sids"/>: one <c>objectSid</c> term each.</summary>
    public static string BySids(IEnumerable<byte[]> sids) => "(|" + string.Concat(sids.Select(s => "(objectSid=" + EscapeBytes(s) + ")")) + ")";

    /// <summary>Locked users, by the stored attribute (the constructed ones cannot be filtered on): <c>lockoutTime&gt;=1</c>.</summary>
    public const string LockedCandidates = "(&" + Users + "(lockoutTime>=1))";

    /// <summary>Enabled users whose password can expire and has been set: the candidates for <c>password_expiring</c>.</summary>
    public const string ExpiringCandidates =
        "(&" + Users + "(!(userAccountControl:1.2.840.113556.1.4.803:=65536))(!(userAccountControl:1.2.840.113556.1.4.803:=2))(pwdLastSet>=1))";

    public const string DisabledUsers = "(&" + Users + "(userAccountControl:1.2.840.113556.1.4.803:=2))";

    /// <summary>Users or computers not signed in since the cutoff (a FILETIME), by the replicated <c>lastLogonTimestamp</c>.</summary>
    public static string StaleSince(bool computers, long cutoffFileTime) =>
        "(&" + (computers ? Computers : Users) + "(lastLogonTimestamp<=" + cutoffFileTime.ToString(CultureInfo.InvariantCulture) + "))";

    /// <summary>Users or computers never signed in (no <c>lastLogonTimestamp</c>).</summary>
    public static string NeverSignedIn(bool computers) => "(&" + (computers ? Computers : Users) + "(!(lastLogonTimestamp=*)))";

    /// <summary>
    /// The domain controllers: computers with SERVER_TRUST_ACCOUNT (8192), or PARTIAL_SECRETS_ACCOUNT (0x04000000), a read-only DC's (2026-10-23,
    /// the admin review's G9: RODCs were missing from ad_domain).
    /// </summary>
    public const string DomainControllers = "(&" + Computers + "(|(userAccountControl:1.2.840.113556.1.4.803:=8192)(userAccountControl:1.2.840.113556.1.4.803:=67108864)))";
}
