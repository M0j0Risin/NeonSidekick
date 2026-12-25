using System.Text;
using System.Text.RegularExpressions;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// What every tool that hides a secret from the model shares (2026-10-15, the event-log plan: the generic rules of
/// <c>Docker/DockerRedaction.cs</c> moved out so the event-log redaction stands on the same ground): the placeholder a hidden value
/// reads as, a URL's password hidden wherever it stands, and (later on 2026-10-15, the admin-tools plan: moved out of
/// <c>EventLog/EventLogRedaction</c> so a service's image path, a task's command line and a failure command are read the same way)
/// the free-text rules of <see cref="Text"/>. <see cref="Docker.DockerRedaction"/> keeps its own name rules over these;
/// <see cref="EventLog.EventLogRedaction"/> its own field names. Pure.
/// </summary>
public static partial class ToolRedaction
{
    /// <summary>What a hidden value reads as: <c>&lt;redacted&gt;</c> (Docker's word since 2026-10-02). Pinned.</summary>
    public const string Placeholder = "<redacted>";

    /// <summary>Every <c>scheme://user:password@</c> in <paramref name="text"/> with the password hidden.</summary>
    public static string Url(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return UrlCredentials().Replace(text, m => m.Groups["head"].Value + Placeholder + "@");
    }

    /// <summary>
    /// <paramref name="text"/> with every secret the free-text rules know hidden: the forms a secret takes on a command line or in a
    /// script — a URL's password, <c>password=…</c> and its kin (<c>Pwd=</c>, <c>AccountKey=</c>, <c>client_secret=</c>, <c>api_key=</c>,
    /// a SAS's <c>sig=</c>), <c>-Password x</c> and <c>--password x</c>, <c>/pass:x</c> and <c>/p:x</c>, <c>-p x</c>, <c>-P x</c> and
    /// <c>-pX</c>, <c>net user u &lt;pw&gt;</c>, <c>net use … /user:u &lt;pw&gt;</c>, <c>schtasks /RP x</c>,
    /// <c>ConvertTo-SecureString '…' -AsPlainText</c>, the <c>PSCredential</c> constructor, <c>$password = '…'</c>,
    /// <c>Authorization: Bearer|Basic x</c>, a JWT, a PEM block. Best-effort: no rule can know every secret in free text.
    /// Since 2026-10-23 (the admin review's A3, C5) also <c>--api_key=</c>, <c>--client_secret=</c>, <c>--account-key</c>,
    /// <c>--access-key</c>, <c>--auth-token</c> and the other token flags; a key in quotes (JSON's <c>"password": "x"</c>); the token keys
    /// (<c>?access_token=…</c>, <c>refresh_token=</c>); an XML element (<c>&lt;Password&gt;x&lt;/Password&gt;</c>). Their neighbors that
    /// hold no secret (<c>token_type</c>, <c>passwordLastSet</c>) are left alone.
    /// </summary>
    public static string Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return text;
        }

        string result = Pem().Replace(text, Placeholder);
        result = Jwt().Replace(result, Placeholder);
        result = Authorization().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = Url(result);
        result = NetUser().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = NetUse().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = SchtasksPassword().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = SecureString().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = PsCredential().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = Assignment().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = XmlElement().Replace(result, m => m.Groups["head"].Value + Placeholder + m.Groups["tail"].Value);
        result = KeyValue().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = SlashSwitch().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = DashFlag().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = DashP().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = DashPAttached().Replace(result, m => m.Groups["head"].Value + Placeholder);
        return result;
    }

    /// <summary>
    /// <see cref="Text"/> for prose and build files (2026-11-23, <c>/code init</c>): every rule but the short command-line switches
    /// (<c>-p x</c>, <c>-P x</c>, <c>-pX</c>, <c>/p:x</c>), which would mask <c>docker run -p 8080:80</c>, <c>mvn -P release</c> and
    /// <c>pytest -p no:cacheprovider</c>, the very build lines project notes are about. The long secret flags (<c>--password x</c>) stay.
    /// </summary>
    public static string Prose(string text) => Prose(text, KeyValue());

    private static string Prose(string text, Regex keyValue)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return text;
        }

        string result = Pem().Replace(text, Placeholder);
        result = Jwt().Replace(result, Placeholder);
        result = Authorization().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = Url(result);
        result = NetUser().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = NetUse().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = SchtasksPassword().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = SecureString().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = PsCredential().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = Assignment().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = XmlElement().Replace(result, m => m.Groups["head"].Value + Placeholder + m.Groups["tail"].Value);
        result = keyValue.Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = LongSlashSwitch().Replace(result, m => m.Groups["head"].Value + Placeholder);
        result = DashFlag().Replace(result, m => m.Groups["head"].Value + Placeholder);
        return result;
    }

    /// <summary>Whether a variable, label, field or flag name sounds like it holds a secret (2026-12-23: moved from <see cref="Docker.DockerRedaction"/>, since a web page's data asks too).</summary>
    public static bool IsSecretName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return SecretWords().IsMatch(name);
    }

    /// <summary>
    /// A web page's data (2026-12-23, <c>browser_response</c> and <c>browser_fetch</c>): every JSON field of a secret's name (<see cref="IsSecretName"/>,
    /// but for the words that only look like one: an author, a keyboard, a list's <c>key</c>), JSON held in a string included; the query fields
    /// <see cref="Address"/> hides, in every address of the text; and <see cref="Prose"/>. The fields go first (2026-12-24, the review's #20):
    /// <see cref="Prose"/> ends a value at its first quote, an escaped one too, so the rest of a password stayed. Under such a field every text and
    /// number is hidden at any depth (later on 2026-12-24, the review's #2: <c>{"token":{"value":"x"}}</c> showed it), only the names, <c>true</c>,
    /// <c>false</c>, <c>null</c> and the punctuation left, so it is still JSON. Plain-looking values (<c>id</c>, <c>name</c>, <c>price</c>) go too, the
    /// user's call: harmless data under a name such as <c>passes</c> is the cost. Best-effort.
    /// </summary>
    public static string Data(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string result = TextUrl().Replace(Fields(text), m => TextQueryField().Replace(m.Value, Query));
        return Prose(result, DataKeyValue());
    }

    // Every JSON field of a secret's name with its value hidden. One pass: a body can be two million characters.
    private static string Fields(string text)
    {
        StringBuilder? shown = null;
        int copied = 0;
        int at = 0;
        while (JsonHead().Match(text, at) is { Success: true } head)
        {
            at = head.Index + head.Length;
            string name = head.Groups["name"].Value;
            if (!SecretField(name))
            {
                continue;
            }

            shown ??= new StringBuilder(text.Length);
            shown.Append(text, copied, at - copied);
            at = copied = HideValue(text, at, head.Groups["quote"].Value, CountsTokens(name), shown);
        }

        return shown is null ? text : shown.Append(text, copied, text.Length - copied).ToString();
    }

    private static bool SecretField(string name) => name.Equals("sig", StringComparison.OrdinalIgnoreCase) || SoundsSecret(HarmlessFields().Replace(name, ""));

    // "prompt_tokens": 1204: its numbers are a count, no secret.
    private static bool CountsTokens(string name) =>
        !name.Equals("sig", StringComparison.OrdinalIgnoreCase) && !SoundsSecret(TokenCount().Replace(HarmlessFields().Replace(name, ""), ""));

    /// <summary>
    /// The value at <paramref name="at"/> written to <paramref name="shown"/> with its texts and numbers hidden, and where it ends: a list or an
    /// object to its own end, at any depth, or to the end of a body cut inside it. <paramref name="quote"/> is how the text around it writes a quote:
    /// <c>\"</c> in JSON a string holds, whose bare quote is that string's end. A script's object (a console line) is read too, its bare words and
    /// single-quoted texts hidden. A bare word as the whole value is left to <see cref="Prose"/>. With <paramref name="counts"/> numbers stay.
    /// </summary>
    private static int HideValue(string text, int at, string quote, bool counts, StringBuilder shown)
    {
        bool held = quote.Length == 2;
        var open = new Stack<(bool Object, bool Counts)>();
        bool naming = false;   // in an object, before its next colon
        while (at < text.Length)
        {
            char c = text[at];
            if (c is '[' or '{')
            {
                open.Push((c == '{', counts));
                naming = c == '{';
                shown.Append(c);
                at++;
                continue;
            }

            if (open.Count > 0)
            {
                if (c is ']' or '}')
                {
                    shown.Append(c);
                    at++;
                    open.Pop();
                    naming = false;
                    if (open.Count == 0)
                    {
                        return at;
                    }

                    continue;
                }

                if (c is ',' or ':')
                {
                    if (c == ',')
                    {
                        (naming, counts) = open.Peek();
                    }
                    else
                    {
                        naming = false;
                    }

                    shown.Append(c);
                    at++;
                    continue;
                }

                if (Blank(text, at, held) is var blank && blank > 0)
                {
                    shown.Append(text, at, blank);
                    at += blank;
                    continue;
                }
            }

            if (held && c == '"')
            {
                return at;
            }

            bool quoted = string.CompareOrdinal(text, at, quote, 0, quote.Length) == 0;
            bool single = !quoted && c == '\'';
            int end = quoted ? TextEnd(text, at + quote.Length, held) : single ? SingleQuotedEnd(text, at + 1, held) : WordEnd(text, at, held);
            var token = text.AsSpan(at, end - at);
            bool number = !quoted && !single && Number().IsMatch(token);
            if (open.Count == 0 && !quoted && !single && !(token.TrimStart('-') is [>= '0' and <= '9', ..]))
            {
                return at;
            }

            if (naming && ColonFollows(text, end, held))
            {
                // A secret's name inside a token count's object hides its numbers again.
                string name = token.Trim(quoted ? quote : single ? "'" : "").ToString();
                counts = open.Peek().Counts && (!SecretField(name) || CountsTokens(name));
                shown.Append(token);
            }
            else if ((counts && number) || token is "true" or "false" or "null")
            {
                shown.Append(token);
            }
            else
            {
                shown.Append(quote).Append(Placeholder).Append(quote);
            }

            at = end;
            if (open.Count == 0)
            {
                return at;
            }
        }

        return at;
    }

    // How long the blank at an index is: a character, or \n and its kin where a string holds the JSON; 0 for none.
    private static int Blank(string text, int at, bool held) =>
        char.IsWhiteSpace(text[at]) ? 1 : held && text[at] == '\\' && at + 1 < text.Length && text[at + 1] is 'n' or 'r' or 't' ? 2 : 0;

    private static bool ColonFollows(string text, int at, bool held)
    {
        while (at < text.Length && Blank(text, at, held) is var blank && blank > 0)
        {
            at += blank;
        }

        return at < text.Length && text[at] == ':';
    }

    // Past a text's closing quote, or the end of a body cut inside it. Held in a string, \" closes it, \\\" is a quote inside it and a bare " ends the string.
    private static int TextEnd(string text, int at, bool held)
    {
        while (at < text.Length)
        {
            if (text[at] == '"')
            {
                return held ? at : at + 1;
            }

            if (text[at] != '\\')
            {
                at++;
            }
            else if (!held)
            {
                at += 2;
            }
            else if (at + 1 < text.Length && text[at + 1] == '"')
            {
                return at + 2;
            }
            else
            {
                at += at + 1 < text.Length && text[at + 1] == '\\' && at + 2 < text.Length && text[at + 2] == '\\' ? 4 : 2;
            }
        }

        return text.Length;
    }

    // Past a single-quoted text's closing quote; it never runs over a line's end, so a stray apostrophe hides no more than its line.
    private static int SingleQuotedEnd(string text, int at, bool held)
    {
        while (at < text.Length)
        {
            char c = text[at];
            if (c == '\'')
            {
                return at + 1;
            }

            if (c is '\n' or '\r' || (held && (c == '"' || (c == '\\' && at + 1 < text.Length && text[at + 1] is 'n' or 'r'))))
            {
                return at;
            }

            at += c != '\\' ? 1 : held && at + 1 < text.Length && text[at + 1] == '\\' ? 3 : 2;
        }

        return text.Length;
    }

    private static int WordEnd(string text, int at, bool held)
    {
        while (at < text.Length && text[at] is not (',' or ':' or '[' or ']' or '{' or '}' or '"') && Blank(text, at, held) == 0)
        {
            if (held && text[at] == '\\')
            {
                if (at + 1 < text.Length && text[at + 1] == '"')
                {
                    break;
                }

                at++;
            }

            at++;
        }

        return Math.Min(at, text.Length);
    }

    private static string Query(Match field) =>
        SoundsSecret(field.Groups["name"].Value) || field.Groups["name"].Value is "sig" or "code" ? field.Groups["head"].Value + Placeholder : field.Value;

    /// <summary>A web address as it may be shown: its password hidden, and the value of every query field of a secret's name.</summary>
    public static string Address(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return QueryField().Replace(Url(url), Query);
    }

    private static bool SoundsSecret(string name) => IsSecretName(HarmlessWords().Replace(name, ""));

    [GeneratedRegex(@"pass|pwd|secret|token|key|credential|auth|cert|private", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretWords();

    // An author's name, id and dates pass (authorName, authored_at; the case told apart, 2026-12-24, the review's #4), an authorization or an authority doesn't.
    [GeneratedRegex(@"author(?:s|ed)?(?-i:(?![a-z]|(?<=[A-Z])[A-Z]))|keyboards?|keywords?|passengers?|passages?|compass|certain|monkeys?|passed", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HarmlessWords();

    // What else is no secret as a JSON field's name (2026-12-24, the review's #5), though it may be one in an address (?key=): a list item's key, a
    // table's, a page's token.
    [GeneratedRegex(@"^keys?$|(?:primary|sort|foreign|cache)[_\- ]?keys?$|page[_\-]?tokens?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HarmlessFields();

    [GeneratedRegex(@"tokens$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TokenCount();

    // A JSON field up to its value; in JSON a string holds, each quote is \".
    [GeneratedRegex(@"(?<quote>\\?"")(?<name>[^""\\]{1,100})\k<quote>\s*:\s*", RegexOptions.CultureInvariant)]
    private static partial Regex JsonHead();

    [GeneratedRegex(@"\A-?[0-9][0-9.eE+\-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    // An address inside a text, JSON's https:\/\/ too: to a blank, a quote or an angle bracket.
    [GeneratedRegex(@"\bhttps?:(?://|\\/\\/)(?>(?:[^\s""'<>\\]|\\(?![""'\s]))+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TextUrl();

    // QueryField where a script may have written & as \u0026.
    [GeneratedRegex(@"(?<head>(?:[?&#;]|\\u0026)(?<name>[^=&#?;\\]{1,100})=)(?>(?:[^&#;\\]|\\(?!u0026))*)", RegexOptions.CultureInvariant)]
    private static partial Regex TextQueryField();

    [GeneratedRegex(@"(?<head>[?&#;](?<name>[^=&#?;]{1,100})=)[^&#;]*", RegexOptions.CultureInvariant)]
    private static partial Regex QueryField();

    // The user part may be empty (2026-11-20, the mcp-ask review's #21): redis://:pw@host carries a password with no user name.
    /// <summary>The longest an audit line's text runs before its <c>…</c> (<see cref="AuditText"/>).</summary>
    public const int AuditChars = 2000;

    /// <summary>
    /// Text as an audit line keeps it (2026-11-20, the mcp-ask review's #11, #100, #96, #41, #123): redacted (<see cref="Text"/>), cut at
    /// <paramref name="max"/> characters of the raw text without splitting a pair (<c>…</c> after a cut), and only then its hiding characters
    /// escaped (<see cref="Files.NameScrub.Display"/>). Redacting first, so a cut can't split a secret past its pattern; escaping last, so the
    /// escapes neither count against the cap nor get cut in half (each is six characters for one). One line: the caller folds its breaks.
    /// The database audit, the MCP audit and headless <c>--allow</c>'s line share it. Pure.
    /// </summary>
    public static string AuditText(string text, int max = AuditChars)
    {
        ArgumentNullException.ThrowIfNull(text);
        string redacted = Text(text);
        string cut = redacted.Length <= max ? redacted : Files.TextCut.Safe(redacted, max) + "…";
        return Files.NameScrub.Display(cut);
    }

    [GeneratedRegex(@"(?<head>[a-z][a-z0-9+.\-]*://[^:/@\s]*:)[^@\s/]+@", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlCredentials();

    // A quoted or bare value, the shape every rule below hides.
    private const string Value = "(?:\"[^\"]*\"|'[^']*'|[^\\s\"';,&]+)";

    [GeneratedRegex(@"-----BEGIN [A-Z0-9 ]+-----[\s\S]*?-----END [A-Z0-9 ]+-----", RegexOptions.CultureInvariant)]
    private static partial Regex Pem();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_\-]{4,}\.[A-Za-z0-9_\-]{4,}\.[A-Za-z0-9_\-]+", RegexOptions.CultureInvariant)]
    private static partial Regex Jwt();

    [GeneratedRegex(@"(?<head>\bAuthorization\s*[:=]\s*(?:Bearer|Basic|Digest|Negotiate|NTLM)\s+)[^\s""',;]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Authorization();

    [GeneratedRegex(@"(?<head>\bnet1?(?:\.exe)?\s+user\s+(?:""[^""]+""|[^\s/""]+)\s+)(?!/|\*(?:\s|$))" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetUser();

    [GeneratedRegex(@"(?<head>\bnet1?(?:\.exe)?\s+use\b[^\r\n]*?/user:(?:""[^""]+""|\S+)\s+)(?!/|\*(?:\s|$))" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetUse();

    [GeneratedRegex(@"(?<head>(?<![\w/])/RP\s+)" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SchtasksPassword();

    [GeneratedRegex(@"(?<head>\bConvertTo-SecureString\s+(?:-String\s+)?)" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecureString();

    [GeneratedRegex(@"(?<head>PSCredential\s*\(\s*(?:""[^""]*""|'[^']*'|\$[\w:]+)\s*,\s*)[^)]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PsCredential();

    [GeneratedRegex(@"(?<head>\$[\w:]*(?:password|passwd|pwd|secret|token|apikey|api_key)[\w]*\s*=\s*)(?:""[^""]*""|'[^']*')", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Assignment();

    // The key names that carry a secret: the password's spellings, secrets and keys, and the tokens (2026-10-23, C5).
    private const string SecretKey = @"(?:password|passwd|pwd|pass|secret|client[_\-]?secret|api[_\-]?key|access[_\-]?key|account[_\-]?key|shared[_\-]?access[_\-]?key|private[_\-]?key|sig"
        + @"|token(?=[""']?\s*=)|(?:access|auth|refresh|id|bearer|session|sas|api)[_\-]?token)";   // a bare token only before = ("Elevated Token: Yes" is a Security event's own words)

    // A key, perhaps in quotes (JSON's "password": "x"), then = or :, then its value (C5: the quote after the key missed the rule). One already hidden
    // keeps its quotes, and its list's brackets (2026-12-24: Data's fields go first).
    [GeneratedRegex(@"(?<head>(?<![\w\-$/])" + SecretKey + @"[""']?\s*[=:]\s*)(?![\[\s]*""<redacted>"")" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyValue();

    // KeyValue for a page's data (2026-12-24): a JSON key whose value opens a list or an object, or is true, false or null, is Fields' (its bracket went
    // before), and so is what Fields hid in JSON a string holds.
    [GeneratedRegex(@"(?<head>(?<![\w\-$/])" + SecretKey + @"[""']?\s*[=:]\s*)(?![\[\s]*\\?""<redacted>\\?"")(?!(?<=""\s*:\s*)(?:[\[{]|(?:true|false|null)(?=[\s,\]}]|\z)))" + Value,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DataKeyValue();

    // An XML element of a secret key's name: <Password>x</Password> (C5).
    [GeneratedRegex(@"(?<head><(?<tag>" + SecretKey + @")>)[^<]*(?<tail></\k<tag>>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex XmlElement();

    [GeneratedRegex(@"(?<head>(?<![\w/])/(?:password|pass|pwd|p):)" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SlashSwitch();

    // SlashSwitch's long names alone (2026-11-23, review #42): Prose drops the short /p:, a build switch, but /password:x, /pass:x and /pwd:x are secrets.
    [GeneratedRegex(@"(?<head>(?<![\w/])/(?:password|pass|pwd):)" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LongSlashSwitch();

    // A flag of a secret's name with its value after a space or =; - and _ alike (2026-10-23, A3: --api_key=, --client_secret=,
    // --account-key, --access-key and --auth-token passed).
    [GeneratedRegex(@"(?<head>(?<![\w\-])--?(?:password|passwd|pwd|pass|secret|token|api[_\-]?key|client[_\-]?secret|account[_\-]?key|access[_\-]?key|private[_\-]?key|shared[_\-]?key"
        + @"|(?:auth|access|refresh|id|bearer|session|sas|api)[_\-]?token)(?:\s+|=))(?!-)" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DashFlag();

    [GeneratedRegex(@"(?<head>(?<![\w\-])-[pP]\s+)(?!-)" + Value, RegexOptions.CultureInvariant)]
    private static partial Regex DashP();

    // -pSecret (mysql's): the rest of the word after a lowercase -p, unless it is a plain lowercase word (-path, -print).
    [GeneratedRegex(@"(?<head>(?<![\w\-])-p)(?![a-z]+(?:\s|$))(?=[^\s\-])[^\s""';,&]+", RegexOptions.CultureInvariant)]
    private static partial Regex DashPAttached();
}
