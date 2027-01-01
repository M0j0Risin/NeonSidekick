using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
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
    /// Since 2026-12-28 (the last-10 review's #2, #3, #9-#12, #14-#17, #19-#24) also a longer name (<c>DB_PASSWORD=</c>, <c>GITHUB_TOKEN:</c>,
    /// <c>X-Api-Key:</c>), a value to its own closing quote, an <c>Authorization</c> in quotes, cookies, SQL's <c>IDENTIFIED BY</c> and
    /// <c>PASSWORD '…'</c>, the passwords of curl, sqlcmd, signtool, keytool and java, a flag and its value as two list items, a config's
    /// <c>key</c>/<c>value</c> pair, a URL's password with an <c>@</c> or a slash in it, keys known by their shape and a private key cut in two.
    /// Since 2026-12-30 (the last-15 review's #2, #9, #26, #28-#35) also a name run together (<c>DbPassword</c>) or with an ending (<c>DB_PASSWORD_PROD</c>),
    /// a value in quotes a string escapes, a bare one to its line's end when its name starts the line, the ways code, YAML, XML and Markdown put a name and
    /// a value side by side, a header set by a call, a command wrapped over lines, more commands and SQL, and more keys known by their shape.
    /// </summary>
    public static string Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 0 ? text : AsWritten(InStrings(text), FreeText);
    }

    private static string FreeText(string text)
    {
        string result = Shared(text);
        result = LineValue().Replace(result, AfterHead);
        result = KeyValue().Replace(result, AfterHead);
        result = SlashSwitch().Replace(result, AfterHead);
        result = DashFlag().Replace(result, AfterHead);
        result = DashP().Replace(result, AfterHead);
        result = DashPAttached().Replace(result, AfterHead);
        return BareKey().Replace(result, Placeholder);
    }

    // The rules Text and Prose both begin with. The keys go first, cut ones too; SQL's before the key=value rule, which would take the PASSWORD( of
    // SET PASSWORD = PASSWORD('x') for the value.
    private static string Shared(string text)
    {
        string result = Pem().Replace(EscapedQuotes(text), Placeholder);
        result = KeyTails(CutPem().Replace(result, Placeholder));
        result = Jwt().Replace(result, Placeholder);
        result = AuthorizationFields().Replace(result, AfterHead);
        result = Authorization().Replace(result, AfterHead);
        result = Cookie().Replace(result, AfterHead);
        result = Url(result);
        result = NetUser().Replace(result, AfterHead);
        result = NetUseBefore().Replace(result, AfterHead);
        result = NetUse().Replace(result, AfterHead);
        result = SchtasksPassword().Replace(result, AfterHead);
        result = PipedSecureString().Replace(result, InQuotes);
        result = SecureString().Replace(result, AfterHead);
        result = PsCredential().Replace(result, AfterHead);
        result = Credential().Replace(result, AfterHead);
        result = Signtool().Replace(result, AfterHead);
        result = Sqlcmd().Replace(result, AfterHead);
        result = Curl().Replace(result, AfterHead);
        result = ListedCurl().Replace(result, AfterHead);
        result = BoundSwitch().Replace(result, AfterHead);
        result = ListedSwitch().Replace(result, InQuotes);
        result = ListedAttached().Replace(result, AfterHead);
        result = OracleLogin().Replace(result, AfterHead);
        result = Htpasswd().Replace(result, AfterHead);
        result = Chpasswd().Replace(result, AfterHead);
        result = JavaProperty().Replace(result, AfterHead);
        result = ListedFlag().Replace(result, InQuotes);
        result = SqlPassword().Replace(result, AfterHead);
        result = SqlBarePassword().Replace(result, AfterHead);
        result = SqlReplaced().Replace(result, AfterHead);
        result = SqlCompared().Replace(result, AfterHead);
        result = DuckSecret().Replace(result, statement => DuckSecretField().Replace(statement.Value, AfterHead));
        result = VariableCommand().Replace(result, AfterHead);
        result = SideBySide().Replace(result, AfterHead);
        result = SideBySideLine().Replace(result, AfterHead);
        result = Setter().Replace(result, AfterHead);
        result = NamedSetter().Replace(result, AfterHead);
        result = SignedAddress().Replace(result, AfterHead);
        result = QuotedItem().Replace(result, AfterHead);
        result = KeyAddress().Replace(result, AfterHead);
        result = ValueAttribute().Replace(result, AfterHead);
        result = ValueChild().Replace(result, BeforeTail);
        result = NamedCall().Replace(result, InQuotes);
        result = YamlBlock().Replace(result, AfterHead);
        result = YamlPair().Replace(result, AfterHead);
        result = JsonPair().Replace(result, InQuotes);
        result = QuotedAuth().Replace(result, InQuotes);
        result = TableRow().Replace(result, AfterHead);
        result = BoldName().Replace(result, AfterHead);
        result = Assignment().Replace(result, AfterHead);
        result = XmlElement().Replace(result, BeforeTail);
        result = NamedElement().Replace(result, BeforeTail);
        result = PlistPair().Replace(result, BeforeTail);
        return KeyTag().Replace(result, InQuotes);
    }

    private static string AfterHead(Match found) => found.Groups["head"].Value + Placeholder;

    private static string BeforeTail(Match found) => found.Groups["head"].Value + Placeholder + found.Groups["tail"].Value;

    private static string InQuotes(Match found) => found.Groups["head"].Value + found.Groups["q"].Value + Placeholder + found.Groups["q"].Value;

    /// <summary>
    /// The key lines above an <c>END … PRIVATE KEY</c> whose <c>BEGIN</c> is not in the text, hidden (2026-12-28, the last-10 review's #24): a check's
    /// last lines and a diff's hunk can hold one end. Read from each <c>END</c> upward, since a pattern reading on from every line took seconds on a body
    /// of nothing but such lines. The line right above it may be short; the others are 16 characters or more, or the text's first, cut one.
    /// </summary>
    private static string KeyTails(string text)
    {
        StringBuilder? shown = null;
        int copied = 0;
        int floor = 0;
        foreach (var end in PemEnd().EnumerateMatches(text))
        {
            int from = end.Index;
            int line = end.Index;
            int last = -1;
            while (LineBreakBefore(text, line, floor) is var stop && stop > floor)
            {
                int start = stop;
                while (start > floor && (char.IsAsciiLetterOrDigit(text[start - 1]) || text[start - 1] is '+' or '/' or '='))
                {
                    start--;
                }

                if (start > floor && start < stop && text[start - 1] == '\\' && text[start] is 'n' or 'r')
                {
                    start++;   // the n of a string's \n
                }

                bool whole = start == floor || LineBreakBefore(text, start, floor) >= 0;
                if (start == stop || (stop - start < 16 && (!whole || (last >= 0 && start > floor))))
                {
                    break;
                }

                last = last < 0 ? stop : last;
                from = start;
                if (!whole)
                {
                    break;
                }

                line = start;
            }

            if (last >= 0)
            {
                shown ??= new StringBuilder(text.Length);
                shown.Append(text, copied, from - copied).Append(Placeholder);
                copied = last;
            }

            floor = end.Index + end.Length;
        }

        return shown is null ? text : shown.Append(text, copied, text.Length - copied).ToString();
    }

    // Where the line before this one ends, a diff's mark and an indent stepped over, the break a real one or a string's \n; -1 with none.
    private static int LineBreakBefore(string text, int at, int floor)
    {
        int least = Math.Max(floor, at - 64);
        while (at > least && text[at - 1] is ' ' or '\t' or '+' or '-')
        {
            at--;
        }

        if (at > floor && text[at - 1] == '\n')
        {
            at--;
            return at > floor && text[at - 1] == '\r' ? at - 1 : at;
        }

        if (at - 2 < floor || text[at - 1] != 'n' || text[at - 2] != '\\')
        {
            return -1;
        }

        at -= 2;
        return at - 2 >= floor && text[at - 1] == 'r' && text[at - 2] == '\\' ? at - 2 : at;
    }

    /// <summary>
    /// <see cref="Text"/> for prose and build files (2026-11-23, <c>/code init</c>): every rule but the short command-line switches
    /// (<c>-p x</c>, <c>-P x</c>, <c>-pX</c>, <c>/p:x</c>), which would mask <c>docker run -p 8080:80</c>, <c>mvn -P release</c> and
    /// <c>pytest -p no:cacheprovider</c>, the very build lines project notes are about. The long secret flags (<c>--password x</c>) stay, and since
    /// 2026-12-30 (the last-15 review's #35) so does a <c>-p</c> behind a program of its own: mysql's, sshpass's, docker login's.
    /// </summary>
    public static string Prose(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return AsWritten(InStrings(text), plain => Prose(plain, KeyValue()));
    }

    /// <summary>
    /// <paramref name="text"/> with each JSON string that holds an escape or a line of its own read as what it says, redacted by the rules that need
    /// its own lines and quotes, and written back (2026-12-31, the last-10 review: a rule for a line, a quote or a call missed the same text in a log's JSON). A string with nothing
    /// to hide is left as it was written, one JSON can't read is left to the other rules; strings in a string are read too, to a depth.
    /// </summary>
    private static string InStrings(string text, int depth = 0)
    {
        if (depth >= MostDepth || !text.Contains('"'))
        {
            return text;
        }

        return JsonText().Replace(text, m =>
        {
            var inner = m.Groups["text"].ValueSpan;
            if (!SecretWord().IsMatch(inner))
            {
                return m.Value;
            }

            // Half an emoji, where a text was cut, is in no JSON: left to the other rules, as a string JSON can't read is.
            string plain;
            try
            {
                using var read = JsonDocument.Parse(m.Groups["string"].Value);
                plain = read.RootElement.GetString()!;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
            {
                return m.Value;
            }

            string shown = InStrings(plain, depth + 1);
            shown = SideBySide().Replace(shown, AfterHead);
            shown = SideBySideLine().Replace(shown, AfterHead);
            shown = Setter().Replace(shown, AfterHead);
            shown = LineValue().Replace(shown, AfterHead);
            shown = Assignment().Replace(shown, m => Unread(m) ? AfterHead(m) : m.Value);
            shown = KeyValue().Replace(shown, m => Unread(m) ? AfterHead(m) : m.Value);
            if (shown.Equals(plain, StringComparison.Ordinal))
            {
                return m.Value;
            }

            var encoder = inner.Contains("\\u00", StringComparison.Ordinal) ? JavaScriptEncoder.Default : JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
            return m.Groups["head"].Value + "\"" + encoder.Encode(shown).Replace("\\u003Credacted\\u003E", Placeholder, StringComparison.Ordinal) + "\"";
        });
    }

    private const int MostDepth = 3;

    // A value the rules for escaped quotes don't read: a text behind a prefix, or behind a typed name (password: &str = "x").
    private static bool Unread(Match m) => PrefixedText().IsMatch(m.ValueSpan[m.Groups["head"].Length..]) || TypedHead().IsMatch(m.Groups["head"].ValueSpan);

    [GeneratedRegex(@":[^:=""]{1,128}=\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex TypedHead();

    // A text behind a prefix (2026-12-31, the last-10 review's #11): f"x", @"x".
    [GeneratedRegex(@"\A(?:[$@]{1,2}|[FRBUNE]{1,2})[""']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrefixedText();

    // A JSON string that is a value or an item: behind a colon, a comma or a bracket, before a comma or a bracket.
    [GeneratedRegex(@"(?<head>[:,\[]\s{0,64})(?<string>""(?<text>(?>(?:[^""\\\r\n]|\\[^\r\n])*))"")(?=\s*[,}\]])", RegexOptions.CultureInvariant)]
    private static partial Regex JsonText();

    [GeneratedRegex(@"pass|pwd|pw|secret|token|key|auth|sig|cred|cookie|bearer|identified|-[pPaUu]|://|private|/[pr]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretWord();

    /// <summary>
    /// <paramref name="text"/> through <paramref name="redact"/> with a mark written <c>\u0022</c> or its kin read as the mark (<see cref="Unescaped"/>;
    /// 2026-12-30, the last-15 review's #30: .NET's JSON writes every quote so, and a log keeps a tool's arguments), then what stands around the hidden
    /// values as it was written. Each piece between two of them is looked for from where the last one ended, so what is copied is always a piece the
    /// redaction left.
    /// </summary>
    private static string AsWritten(string text, Func<string, string> redact)
    {
        if (!text.Contains("\\u00", StringComparison.Ordinal))
        {
            return redact(text);
        }

        // A bare value's own mark first: password=ab\u0027cd would end at it.
        string source = EscapedKeyValue().Replace(text, m => EscapedMark().IsMatch(m.Groups["value"].ValueSpan) ? m.Groups["head"].Value + Placeholder : m.Value);
        var marks = new List<(int Plain, int PlainLength, int Source, int SourceLength)>();
        int shorter = 0;
        string plain = EscapedMark().Replace(source, m =>
        {
            string mark = PlainMark(m);
            marks.Add((m.Index - shorter, mark.Length, m.Index, m.Length));
            shorter += m.Length - mark.Length;
            return mark;
        });
        string redacted = redact(plain);
        if (marks.Count == 0 || redacted.Equals(plain, StringComparison.Ordinal))
        {
            return marks.Count == 0 ? redacted : source;
        }

        var shown = new StringBuilder(source.Length);
        int from = 0;
        int next = 0;
        for (int at = 0; ;)
        {
            int hidden = redacted.IndexOf(Placeholder, at, StringComparison.Ordinal);
            var piece = redacted.AsSpan(at, (hidden < 0 ? redacted.Length : hidden) - at);
            int found = plain.AsSpan(from).IndexOf(piece);
            if (found < 0)
            {
                // Not a piece of the text as it was (2026-12-31): a value cut before its closing quote was given one. It goes in as the redaction spells it;
                // copied from the text, it was the secret itself.
                shown.Append(piece);
                if (hidden < 0)
                {
                    return shown.ToString();
                }

                shown.Append(Placeholder);
                at = hidden + Placeholder.Length;
                continue;
            }

            found += from;
            int end = found + piece.Length;
            for (int i = found; i < end;)
            {
                while (next < marks.Count && marks[next].Plain < i)
                {
                    next++;
                }

                int stop = next < marks.Count && marks[next].Plain + marks[next].PlainLength <= end ? marks[next].Plain : end;
                shown.Append(plain, i, stop - i);
                i = stop;
                if (stop < end)
                {
                    shown.Append(source, marks[next].Source, marks[next].SourceLength);
                    i += marks[next].PlainLength;
                }
            }

            if (hidden < 0)
            {
                return shown.ToString();
            }

            shown.Append(Placeholder);
            from = end;
            at = hidden + Placeholder.Length;
        }
    }

    private static string Prose(string text, Regex keyValue)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return text;
        }

        string result = Shared(text);
        result = LineValue().Replace(result, AfterHead);
        result = keyValue.Replace(result, AfterHead);
        result = LongSlashSwitch().Replace(result, AfterHead);
        result = DashFlag().Replace(result, AfterHead);
        return BareKey().Replace(result, Placeholder);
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
    /// user's call: harmless data under a name such as <c>passes</c> is the cost. Since 2026-12-25 (the review's #8, #11, #12, #15, #16) also a
    /// session's id, a cookie, a one-time code and a signature; JSON at any depth of strings; a tag's value and an object's <c>value</c> whose
    /// <c>name</c> is a secret's; and an address written from its <c>?</c> on. Since 2026-12-26 (the review's #6, #9, #10) also what is written with
    /// <c>\u0022</c> and its kin (<see cref="Unescaped"/>), codes sent to sign in, and a tag's own attribute of a secret's name; and since later that
    /// day (the last-10 review's #43, #75) a value with such a mark inside it, whole, and JSON written with <c>&amp;quot;</c>. Since 2026-12-27 (that day's
    /// last-10 review, #8, #14, #15, #16, #24, #26) the JSON of an attribute is read before anything else is, its marks being the attribute's own; a key may
    /// stand at a line's start in a string, and its value in escaped quotes. Best-effort.
    /// </summary>
    public static string Data(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string result = Fields(Tags(Unescaped(EscapedValues(EntityFields(InStrings(text))))));
        result = TextUrl().Replace(result, m => TextQueryField().Replace(m.Value, Query));
        return Prose(result, DataKeyValue());
    }

    /// <summary>
    /// A bare value holding a mark written <c>\u0027</c>, <c>\u003c</c> or <c>\u003e</c>, hidden before <see cref="Unescaped"/> turns that into the mark
    /// itself (2026-12-26, the last-10 review's #43): the address and <c>key=value</c> rules end at a mark, so <c>password=ab\u0027cd</c> kept its
    /// <c>cd</c>, and <c>?name=O\u0027Brien\u0026code=x</c> its code. A quoted value waits: <see cref="Fields"/> must see it whole.
    /// </summary>
    private static string EscapedValues(string text)
    {
        if (!text.Contains("\\u00", StringComparison.Ordinal))
        {
            return text;
        }

        string result = EscapedUrl().Replace(text, m => EscapedMark().IsMatch(m.ValueSpan) ? EscapedQueryField().Replace(m.Value, Query) : m.Value);
        return EscapedKeyValue().Replace(result, m => EscapedMark().IsMatch(m.Groups["value"].ValueSpan) ? m.Groups["head"].Value + Placeholder : m.Value);
    }

    /// <summary>
    /// <see cref="Fields"/> and the <c>key: value</c> rule for JSON, or a script's object, whose quotes are written <c>&amp;quot;</c>, <c>&amp;#39;</c> and
    /// their kin, as a page keeps it in a tag's attribute (2026-12-26, the last-10 review's #75: <c>data-page="{&amp;quot;csrfToken&amp;quot;:…}"</c>). It goes
    /// back with its quotes as entities, so the attribute's own still close it; one with nothing to hide isn't touched. Since 2026-12-27 (that day's
    /// last-10 review) it is read first and to the end of its attribute (#24: a <c>&lt;</c> or an escaped quote inside a value ended it, and the rest of the
    /// password stayed), the entity's <c>&amp;</c> may be <c>\u0026</c>, as .NET's JSON writes it (#8), and the single quote's entities count (#26).
    /// </summary>
    private static string EntityFields(string text)
    {
        StringBuilder? shown = null;
        int copied = 0;
        int at = 0;
        char standIn = '\0';
        int plainMark = -1;
        var next = QuoteMark().Match(text);
        var openers = new List<Opener>();
        HashSet<(char, bool, int)>? unclosed = null;
        while (EntityQuote().Match(text, at) is { Success: true } first)
        {
            // The attribute it stands in: the last quote after an = that hasn't closed. The marks are read once, whatever the runs.
            openers.Clear();
            for (; next.Success && next.Index < first.Index; next = next.NextMatch())
            {
                if (next.Index < at)
                {
                    continue;
                }

                var mark = new Opener(next);
                openers.RemoveAll(opener => opener.ClosedBy(mark));
                if (AfterEquals(text, next.Index, at))
                {
                    openers.Add(mark);
                }
            }

            int start = -1;
            int end = -1;
            int slashes = 0;   // the backslashes of a quote where the attribute stands
            bool raw = false;   // no JSON around it: that would have escaped the attribute's quote
            for (int i = openers.Count - 1; i >= 0 && end < 0; i--)
            {
                var opener = openers[i];
                if (unclosed?.Contains(opener.Spelled) == true)
                {
                    continue;
                }

                var closes = next;
                var value = new InValue(text, opener.End);
                while (closes.Success && (!opener.ClosedBy(new Opener(closes)) || value.Holds(opener, new Opener(closes), closes.Index)))
                {
                    closes = closes.NextMatch();
                }

                if (!closes.Success && opener.Mark == '\'')
                {
                    (unclosed ??= []).Add(opener.Spelled);   // an apostrophe of its own; never looked for again, or a long body takes minutes
                    continue;
                }

                start = opener.End;
                end = closes.Success ? closes.Index : text.Length;
                slashes = opener.Slashes;
                raw = opener is { Mark: '"', Slashes: 0 };
            }

            if (end < 0)
            {
                (start, end) = BetweenTags(text, at, first.Index, ref plainMark);
            }

            if (standIn == '\0')
            {
                standIn = StandIn(text);
            }

            string part = text[start..end];
            if (HiddenEntities(part, slashes, raw, standIn) is { } hidden)
            {
                shown ??= new StringBuilder(text.Length);
                shown.Append(text, copied, start - copied).Append(hidden);
                copied = end;
            }

            at = Math.Max(end, first.Index + first.Length);
        }

        return shown is null ? text : shown.Append(text, copied, text.Length - copied).ToString();
    }

    // A run of EntityFields with its secrets hidden; null for none. It is read with its entities as quotes. The backslashes before one are those of the
    // JSON it is, each doubled for every string around it.
    private static string? HiddenEntities(string part, int slashes, bool raw, char standIn)
    {
        int amp = 0;   // the backslashes of \u0026 there; the fewest, since a value's own stand before them
        bool singles = false;
        bool doubled = false;
        foreach (Match entity in EntityQuote().Matches(part))
        {
            int before = entity.Groups["slashes"].Length;
            bool escaped = entity.Groups["escaped"].Success;
            amp = escaped ? amp == 0 ? before : Math.Min(amp, before) : amp;
            doubled |= !escaped && before > 0 && before % 2 == 0;
            singles |= SingleEntity(entity);
        }

        int around = slashes > 0 ? slashes : amp > 0 ? BeforeAQuote(amp) : doubled && !raw ? 1 : 0;
        // A quote of the page's own ends no text of this JSON: another character holds its place.
        string plain = EntityQuote().Replace(part.Replace('"', standIn), entity =>
        {
            bool escaped = entity.Groups["escaped"].Success;
            int before = entity.Groups["slashes"].Length - (escaped ? amp : 0);
            if (escaped && before % (around + 1) != 0)
            {
                return entity.Value;   // the value's own text \u0026quot;, no quote of this JSON
            }

            return new string('\\', before / (around + 1)) + (SingleEntity(entity) ? '\'' : '"');
        });
        string hidden = DataKeyValue().Replace(Fields(plain), m =>
        {
            char quote = m.ValueSpan[m.Groups["head"].Length];
            return m.Groups["head"].Value + (quote is '"' or '\'' ? quote + Placeholder + quote : Placeholder);
        });
        if (hidden.Equals(plain, StringComparison.Ordinal))
        {
            return null;
        }

        string ampersand = amp > 0 ? new string('\\', amp) + "u0026" : "&";
        return PlainQuote().Replace(hidden, m => m.ValueSpan[^1] == '\'' && !singles
            ? m.Value
            : new string('\\', (m.Length - 1) * (around + 1)) + ampersand + (m.ValueSpan[^1] == '"' ? "quot;" : "#39;")).Replace(standIn, '"');
    }

    private static bool SingleEntity(Match entity) => entity.Groups["mark"].ValueSpan is "apos" or "APOS" or [.., '9' or '7'];

    // What an entity stands in between tags: from the last quote or tag to the next. Those written \u0022 and \u003c count too, but not after a plain <: the
    // JSON around it writes its tags so, and the mark is a value's own. The next plain one is kept from call to call: it can be a whole body away.
    private static (int Start, int End) BetweenTags(string text, int at, int entity, ref int plainMark)
    {
        var before = text.AsSpan(at, entity - at);
        int plain = before.LastIndexOfAny('"', '<');
        int escaped = Math.Max(before.LastIndexOf("\\u0022"), before.LastIndexOf("\\u003c", StringComparison.OrdinalIgnoreCase));
        int start = at + (escaped > plain ? escaped + 6 : plain + 1);
        if (plainMark < entity)
        {
            int length = text.AsSpan(entity).IndexOfAny('"', '<');
            plainMark = length < 0 ? text.Length : entity + length;
        }

        int end = plainMark;
        if (escaped > plain || plain < 0 || before[plain] == '"')
        {
            // Both in one look: one never found would be looked for to the text's end at every entity.
            for (int mark = entity; text.AsSpan(mark, end - mark).IndexOf("\\u00") is var found && found >= 0; mark += found + 4)
            {
                if (text.AsSpan(mark + found + 4) is ['2', '2', ..] or ['3', 'c' or 'C', ..])
                {
                    end = mark + found;
                    break;
                }
            }
        }

        return (start, Math.Max(entity, end - SlashesBefore(text, end, entity)));
    }

    // A character the text doesn't hold: one of Unicode's own that stand for nothing.
    private static char StandIn(string text)
    {
        char c = '\uFDD0';
        while (c < '\uFDEF' && text.Contains(c))
        {
            c++;
        }

        return c;
    }

    // Whether an = stands before an index, blanks between them; Gson writes it \u003d.
    private static bool AfterEquals(string text, int at, int from)
    {
        while (at > from && char.IsWhiteSpace(text[at - 1]))
        {
            at--;
        }

        return at > from && (text[at - 1] == '=' || (at - from > 5 && text.AsSpan(at - 6, 6).Equals("\\u003d", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// A quote that may open an attribute, or close one: which, whether it is written <c>\u0022</c> or <c>\u0027</c>, where it ends, and the backslashes a
    /// plain one has there.
    /// </summary>
    private readonly record struct Opener(char Mark, bool Escaped, int Slashes, int End)
    {
        public Opener(Match mark)
            : this(
                mark.Groups["code"] is { Success: true } code ? code.ValueSpan[1] == '2' ? '"' : '\'' : mark.ValueSpan[^1],
                mark.Groups["code"].Success,
                mark.Groups["code"].Success ? BeforeAQuote(mark.Groups["slashes"].Length) : mark.Groups["slashes"].Length,
                mark.Index + mark.Length)
        {
        }

        public (char, bool, int) Spelled => (Mark, Escaped, Slashes);

        // Its own quote ends it, whatever backslashes the value ends in, and so does the quote that ends the JSON string around it: a body cut inside a tag.
        public bool ClosedBy(Opener mark) => mark.Mark == Mark && mark.Escaped == Escaped
            ? Slashes == 0 || Level(mark.Slashes) <= Level(Slashes)
            : mark.Mark == '"' && (Mark == '"' || Escaped) && Level(mark.Slashes) < Level(Slashes);
    }

    // Whether a \' or a \" is a value's own, where a script writes the tag in a string (innerHTML='…&quot;it\'s x&quot;…'): one between a value's entity quotes
    // ends no attribute, or the rest of a password stands behind it. The entities are read once, forward, whatever the marks asked about.
    private struct InValue(string text, int from)
    {
        private Match? _entity;
        private int _slashes = -1;   // before a quote of this JSON; one with more is a value's own
        private bool _open;
        private bool _single;

        public bool Holds(Opener opener, Opener mark, int at)
        {
            if (opener.Slashes > 0 || mark.Slashes == 0)
            {
                return false;
            }

            for (_entity ??= EntityQuote().Match(text, from); _entity.Success && _entity.Index < at; _entity = _entity.NextMatch())
            {
                int before = _entity.Groups["slashes"].Length;
                _slashes = _slashes < 0 ? before : _slashes;
                bool single = SingleEntity(_entity);
                if (before == _slashes && (!_open || single == _single))
                {
                    _open = !_open;
                    _single = single;
                }
            }

            return _open;
        }
    }

    /// <summary>
    /// A secret key's value in quotes a string escapes, hidden to its own closing quote (2026-12-27, the last-10 review's #16):
    /// <c>password: \"x\"</c>, <c>--password \"x\"</c>, <c>$password = \"x\"</c>, and <c>\'x\'</c>. The rules after it end at any quote, so
    /// <c>x</c> stood right behind the mark, and the JSON around it was broken. The quotes stay. Since 2026-12-30 (the last-15 review's #30) in every
    /// text, not a page's data alone: a log keeps a tool's arguments, JSON in JSON.
    /// </summary>
    private static string EscapedQuotes(string text)
    {
        if (!text.Contains("\\\"", StringComparison.Ordinal) && !text.Contains("\\'", StringComparison.Ordinal))
        {
            return text;
        }

        StringBuilder? shown = null;
        int copied = 0;
        int at = 0;
        while (EscapedQuoted().Match(text, at) is { Success: true } found)
        {
            string quote = found.Groups["quote"].Value;
            int from = found.Index + found.Length;
            if (text.AsSpan(from).StartsWith(quote))
            {
                at = from + quote.Length;   // an empty text hides nothing (2026-12-31)
                continue;
            }

            if (ClosesAText(text, from - quote.Length, quote, from))
            {
                at = from;   // a prompt's own end (2027-01-01)
                continue;
            }

            at = quote[^1] == '"' ? OwnEnd(text, from, TextEnd(text, from, quote.Length - 1), quote.Length - 1) : EscapedSingleEnd(text, from, quote.Length - 1);
            shown ??= new StringBuilder(text.Length);
            shown.Append(text, copied, from - copied).Append(Placeholder).Append(quote);
            copied = at;
        }

        return shown is null ? text : shown.Append(text, copied, text.Length - copied).ToString();
    }

    // NotAClosingQuote for a quote a string escapes (2027-01-01): input(\"Password: \"). Marks are compared by their backslashes: one with as many is of
    // this text's depth, one with more stands inside it, and a " with fewer is the string around it, where the look back ends. So does a written line break.
    private static bool ClosesAText(string text, int at, string quote, int behind)
    {
        int run = quote.Length - 1;
        if (!EndsAText(text, behind, run))
        {
            return false;
        }

        for (int i = at - 1, least = Math.Max(0, at - 300); i >= least && text[i] is not ('\n' or '\r'); i--)
        {
            if (text[i] is not ('"' or '\'' or 'n' or 'r'))
            {
                continue;
            }

            int slashes = SlashesBefore(text, i);
            if (text[i] is 'n' or 'r')
            {
                if (slashes > 0 && slashes <= run)
                {
                    return false;
                }
            }
            else if (slashes == run && text[i] == quote[^1])
            {
                return OpensAText(text, i - run, run);
            }
            else if (slashes < run && (text[i] == '"' || text[i] == quote[^1]))
            {
                return false;
            }

            i -= slashes;
        }

        return false;
    }

    private static bool EndsAText(string text, int at, int run)
    {
        int mark = at;
        while (mark < text.Length && text[mark] == '\\')
        {
            mark++;
        }

        if (mark == text.Length)
        {
            return mark == at;
        }

        if (mark == at && (char.IsWhiteSpace(text[at]) || text[at] is ',' or ';' or ')' or '}' or ']' or ':' or '+'))
        {
            return true;
        }

        if (text[mark] != '"' || mark - at >= run)
        {
            return mark > at && text[mark] is 'n' or 'r' or 't';
        }

        int next = mark + 1;
        while (next < text.Length && char.IsWhiteSpace(text[next]))
        {
            next++;
        }

        return next == text.Length || text[next] is ',' or '}' or ']' or ':' or ')';
    }

    private static bool OpensAText(string text, int at, int run)
    {
        for (int prefix = 0; prefix < 2 && at > 0 && text[at - 1] is 'f' or 'F' or 'r' or 'R' or 'b' or 'B' or 'u' or 'U'; prefix++)
        {
            if (text[at - 1] is 'r' && SlashesBefore(text, at - 1) > 0)
            {
                break;   // a written \r, not a prefix
            }

            at--;
        }

        return at == 0 || char.IsWhiteSpace(text[at - 1]) || text[at - 1] is '(' or '[' or '{' or '=' or ',' or ':' or '+' or '>'
            || (text[at - 1] == '"' && SlashesBefore(text, at - 1) < run)   // as many is an empty text's own
            || (text[at - 1] is 'n' or 'r' or 't' && SlashesBefore(text, at - 1) > 0);
    }

    private static int SlashesBefore(string text, int at)
    {
        int from = at;
        while (from > 0 && text[from - 1] == '\\')
        {
            from--;
        }

        return at - from;
    }

    // A quote deeper inside is the value's own last backslash and its end, when the one found as the end opens another value, behind an =, a : or a flag
    // (2026-12-31, as Quoted has it): Password=\"a\\\";Pwd=\"x\" was read as one, and x was shown.
    private static int OwnEnd(string text, int from, int end, int run)
    {
        int opens = end - run - 1;
        if (opens <= from || end > text.Length || text[end - 1] != '"')
        {
            return end;
        }

        int least = Math.Max(from, opens - 80);
        if (!BeforeAValue().IsMatch(text.AsSpan(least, opens - least)))
        {
            return end;
        }

        for (int quote = text.IndexOf('"', from, opens - from); quote >= 0 && quote + 1 < opens; quote = text.IndexOf('"', quote + 1, opens - quote - 1))
        {
            if (text[quote + 1] is ';' or ',' or ')' or '&' or '|' or ' ')
            {
                return quote + 1;
            }
        }

        return end;
    }

    // Past the \' that closes one, or the end of its line; where JSON holds it (an even run, \\') that string's own quote ends it too.
    private static int EscapedSingleEnd(string text, int at, int run)
    {
        int slashes = 0;
        for (; at < text.Length && text[at] is not ('\n' or '\r'); at++)
        {
            char c = text[at];
            if (c == '\\')
            {
                slashes++;
                continue;
            }

            if (c == '\'' && slashes == run)
            {
                return at + 1;
            }

            if (c == '"' && run % 2 == 0 && slashes % 2 == 0)
            {
                break;
            }

            slashes = 0;
        }

        return at - slashes;
    }

    /// <summary>
    /// A quote, an apostrophe and a tag's brackets written <c>\u0022</c>, <c>\u0027</c>, <c>\u003c</c> and <c>\u003e</c> as the marks they stand for
    /// (2026-12-26, the review's #6: .NET's JSON writes them so in every string, and <c>{"payload":"{\u0022password\u0022:…"}</c> showed its password),
    /// at any depth of strings, so everything after this reads one spelling. The data is the same, and still JSON: a quote keeps the backslashes its
    /// depth asks for, the others need none. An equals sign too, <c>\u003d</c>, as Gson writes it (the last-10 review's #63).
    /// </summary>
    private static string Unescaped(string text) => !text.Contains("\\u00", StringComparison.Ordinal) ? text : EscapedMark().Replace(text, PlainMark);

    private static string PlainMark(Match m)
    {
        int slashes = m.Groups["slashes"].Length;
        return m.Groups["code"].Value switch
        {
            "22" => new string('\\', BeforeAQuote(slashes)) + '"',
            "27" => new string('\\', BeforeAMark(slashes)) + '\'',
            "3c" or "3C" => new string('\\', BeforeAMark(slashes)) + '<',
            "3d" or "3D" => new string('\\', BeforeAMark(slashes)) + '=',
            _ => new string('\\', BeforeAMark(slashes)) + '>',
        };
    }

    // An odd run escapes the u here; an even one is that many backslashes in the string around it, half as many one string further in.
    private static int BeforeAQuote(int slashes) => slashes % 2 == 1 ? slashes : (2 * BeforeAQuote(slashes / 2)) + 1;

    private static int BeforeAMark(int slashes) => slashes % 2 == 1 ? slashes - 1 : 2 * BeforeAMark(slashes / 2);

    // Every JSON field of a secret's name with its value hidden. One pass: a body can be two million characters.
    private static string Fields(string text)
    {
        var paired = Paired(text);
        StringBuilder? shown = null;
        int copied = 0;
        int at = 0;
        while (JsonHead().Match(text, at) is { Success: true } head)
        {
            at = head.Index + head.Length;
            string name = head.Groups["name"].Value;
            bool named = SecretField(name);
            if (!named && paired?.Contains(head.Index) != true
                && !(name.Equals("session", StringComparison.OrdinalIgnoreCase) && at < text.Length && text[at] is not ('[' or '{')))   // a conference's session is an object
            {
                continue;
            }

            shown ??= new StringBuilder(text.Length);
            shown.Append(text, copied, at - copied);
            at = copied = HideValue(text, at, head.Groups["quote"].Value, named && CountsTokens(name), shown);
        }

        return shown is null ? text : shown.Append(text, copied, text.Length - copied).ToString();
    }

    private static bool SecretField(string name) => PageSecret().IsMatch(name) || SoundsSecret(HarmlessFields().Replace(name, ""));

    // "prompt_tokens": 1204: its numbers are a count, no secret.
    private static bool CountsTokens(string name) =>
        !PageSecret().IsMatch(name) && !SoundsSecret(TokenCount().Replace(HarmlessFields().Replace(name, ""), ""));

    // What a name field or a name attribute says its value is: a cookie list's session too.
    private static bool NamesASecret(ReadOnlySpan<char> said) =>
        said.Length is > 0 and <= 100 && said.ToString() is var name && (SecretField(name) || name.Equals("session", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Where the <c>"value"</c> names stand of the objects whose <c>name</c> or <c>key</c> is a secret's (2026-12-25, the review's #15):
    /// <c>{"name":"csrf","value":"x"}</c>, in either order and with other fields between; null for none. Each depth of strings is read on its own.
    /// </summary>
    private static HashSet<int>? Paired(string text)
    {
        HashSet<int>? found = null;
        for (int run = 0; run <= MostHeld; run = (2 * run) + 1)
        {
            string quote = new string('\\', run) + '"';
            if (text.Contains(quote + "value" + quote, StringComparison.OrdinalIgnoreCase))
            {
                Paired(text, run, found ??= []);
            }
        }

        return found;
    }

    private static void Paired(string text, int run, HashSet<int> found)
    {
        int level = Level(run);
        var open = new Stack<(bool Object, bool Secret, int Value, string Field)>();
        void Close()
        {
            if (open.Pop() is { Secret: true, Value: >= 0 } done)
            {
                found.Add(done.Value);
            }
        }

        int at = 0;
        while (at < text.Length)
        {
            if (open.Count == 0)
            {
                // Outside an object a quote means nothing (a page's text): only a brace opens anything.
                int brace = text.AsSpan(at).IndexOf('{');
                if (brace < 0)
                {
                    return;
                }

                open.Push((true, false, -1, ""));
                at += brace + 1;
                continue;
            }

            char c = text[at];
            if (Blank(text, at, run) is var blank && blank > 0)
            {
                at += blank;
            }
            else if (c is '{' or '[')
            {
                open.Push((c == '{', false, -1, ""));
                at++;
            }
            else if (c is '}' or ']')
            {
                Close();
                at++;
            }
            else if (c == ',')
            {
                open.Push(open.Pop() with { Field = "" });
                at++;
            }
            else if (c == ':')
            {
                at++;
            }
            else
            {
                int slashes = Slashes(text, at);
                bool quoted = at + slashes < text.Length && text[at + slashes] == '"';
                if (quoted && Level(slashes) < level)
                {
                    // The string around this JSON ends here.
                    while (open.Count > 0)
                    {
                        Close();
                    }

                    at += slashes + 1;
                    continue;
                }

                if (!quoted || slashes != run)
                {
                    at = Math.Max(WordEnd(text, at, run), at + slashes + (quoted ? 1 : 0));
                    continue;
                }

                int end = TextEnd(text, at + run + 1, run);
                var said = text.AsSpan(at, end - at).Trim("\\\"");
                var frame = open.Pop();
                if (frame.Object && frame.Field.Length == 0 && ColonFollows(text, end, run))
                {
                    bool value = said.Equals("value", StringComparison.OrdinalIgnoreCase);
                    frame.Field = value || (!said.Equals("name", StringComparison.OrdinalIgnoreCase) && !said.Equals("key", StringComparison.OrdinalIgnoreCase)) ? "other" : "name";
                    frame.Value = value ? at : frame.Value;
                }
                else if (frame.Field == "name")
                {
                    frame.Secret |= NamesASecret(said);
                }

                open.Push(frame);
                at = end;
            }
        }

        while (open.Count > 0)
        {
            Close();   // a body cut inside it
        }
    }

    /// <summary>
    /// A page's own tags with the value a secret's name goes with hidden (2026-12-25, the review's #15): <c>&lt;meta name="csrf-token" content="x"&gt;</c>,
    /// <c>&lt;input type="hidden" name="state" value="x"&gt;</c>, whatever their order and quotes, and <c>\"</c> in HTML a string holds. A tag ends at a
    /// <c>&lt;</c> outside its quotes, so one left open costs nothing. An attribute whose own name is a secret's goes in any tag (2026-12-26, the review's
    /// #10): <c>&lt;div data-csrf-token="x"&gt;</c>.
    /// </summary>
    private static string Tags(string text)
    {
        StringBuilder? shown = null;
        int copied = 0;
        var values = new List<(int Start, int End, bool Own)>();
        for (int at = text.IndexOf('<'); at >= 0; at = at + 1 < text.Length ? text.IndexOf('<', at + 1) : -1)
        {
            values.Clear();
            if (at + 1 >= text.Length || !char.IsAsciiLetter(text[at + 1]) || !SecretTag(text, at + 1, values))
            {
                continue;
            }

            foreach (var (start, end, _) in values)
            {
                shown ??= new StringBuilder(text.Length);
                shown.Append(text, copied, start - copied).Append(Placeholder);
                copied = end;
                at = end - 1;   // a tag can stand right after a bare value
            }
        }

        return shown is null ? text : shown.Append(text, copied, text.Length - copied).ToString();
    }

    // Whether the tag at an index holds a secret, with where: its value and content when a name or a type says so, and each attribute that says so itself.
    private static bool SecretTag(string text, int at, List<(int Start, int End, bool Own)> values)
    {
        int last = Math.Min(text.Length, at + MostTag);
        int start = at;
        while (at < last && (char.IsAsciiLetterOrDigit(text[at]) || text[at] is '-' or ':'))
        {
            at++;
        }

        bool input = text.AsSpan(start, at - start).Equals("input", StringComparison.OrdinalIgnoreCase);
        bool secret = false;
        while (at < last && text[at] is not ('<' or '>'))
        {
            // Between attributes: blanks, a /, and in a string \n and \/.
            int slashes = Slashes(text, at);
            if (slashes > 0)
            {
                at += slashes + (at + slashes < last && text[at + slashes] is 'n' or 'r' or 't' ? 1 : 0);
                continue;
            }

            if (!AttributeName(text[at]))
            {
                at++;
                continue;
            }

            int name = at;
            while (at < last && AttributeName(text[at]))
            {
                at++;
            }

            var called = text.AsSpan(name, at - name);
            int equals = at;
            while (equals < last && char.IsWhiteSpace(text[equals]))
            {
                equals++;
            }

            if (equals >= last || text[equals] != '=')
            {
                continue;
            }

            at = equals + 1;
            while (at < last && char.IsWhiteSpace(text[at]))
            {
                at++;
            }

            slashes = Slashes(text, at);
            int from = at;
            int to;
            if (at + slashes < last && text[at + slashes] is '"' or '\'')
            {
                string quote = text.Substring(at, slashes + 1);
                from = at + quote.Length;
                int closes = from < last ? text.IndexOf(quote, from, last - from, StringComparison.Ordinal) : -1;
                to = closes < 0 ? last : closes;
                at = closes < 0 ? last : closes + quote.Length;
            }
            else
            {
                while (at < last && !char.IsWhiteSpace(text[at]) && text[at] is not ('<' or '>' or '"' or '\'' or '\\'))
                {
                    at++;
                }

                to = at;
            }

            var value = text.AsSpan(from, to - from);
            if (called.Equals("name", StringComparison.OrdinalIgnoreCase) || called.Equals("id", StringComparison.OrdinalIgnoreCase)
                || called.Equals("key", StringComparison.OrdinalIgnoreCase))   // a .NET config's <add key="ApiKey" value="x" /> (2026-12-28, the last-10 review's #12)
            {
                secret |= NamesASecret(value);
            }
            else if (input && called.Equals("type", StringComparison.OrdinalIgnoreCase))
            {
                secret |= value.Equals("password", StringComparison.OrdinalIgnoreCase) || value.Equals("hidden", StringComparison.OrdinalIgnoreCase);
            }
            else if (to > from && (called.Equals("value", StringComparison.OrdinalIgnoreCase) || called.Equals("content", StringComparison.OrdinalIgnoreCase)))
            {
                values.Add((from, to, false));
            }
            else if (to > from && called.Length <= 100 && SecretAttribute().IsMatch(called) && !HarmlessAttribute().IsMatch(called)
                && !value.Equals("true", StringComparison.OrdinalIgnoreCase) && !value.Equals("false", StringComparison.OrdinalIgnoreCase)
                && !(CountedAttribute().IsMatch(called) && Number().IsMatch(value)))   // a count or a conference's session; a password or a code can be a number
            {
                values.Add((from, to, true));
            }
        }

        if (!secret)
        {
            values.RemoveAll(value => !value.Own);
        }

        return values.Count > 0;
    }

    private static bool AttributeName(char c) => !char.IsWhiteSpace(c) && c is not ('=' or '<' or '>' or '"' or '\'' or '/' or '\\');

    /// <summary>
    /// The value at <paramref name="at"/> written to <paramref name="shown"/> with its texts and numbers hidden, and where it ends: a list or an
    /// object to its own end, at any depth, or to the end of a body cut inside it. <paramref name="quote"/> is how the text around it writes a quote:
    /// <c>\"</c> in JSON a string holds, <c>\\\"</c> in one held there (2026-12-25, the review's #12), whose own quote is that string's end. A script's
    /// object (a console line) is read too, its bare words and single-quoted texts hidden. A bare word as the whole value is left to
    /// <see cref="Prose"/>. With <paramref name="counts"/> numbers stay.
    /// </summary>
    private static int HideValue(string text, int at, string quote, bool counts, StringBuilder shown)
    {
        int run = quote.Length - 1;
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
            }

            if (Blank(text, at, run) is var blank && blank > 0)
            {
                shown.Append(text, at, blank);
                at += blank;
                continue;
            }

            int slashes = Slashes(text, at);
            bool aQuote = at + slashes < text.Length && text[at + slashes] == '"';
            if (aQuote && Level(slashes) < Level(run))
            {
                return at;   // the string around it ends
            }

            bool quoted = aQuote && slashes == run;
            bool single = !quoted && c == '\'';
            int end = quoted ? TextEnd(text, at + quote.Length, run) : single ? SingleQuotedEnd(text, at + 1, run) : WordEnd(text, at, run);
            if (end == at)
            {
                end = at + slashes + 1;   // a quote no JSON has here: a mark of its own
            }

            var token = text.AsSpan(at, end - at);
            bool number = !quoted && !single && Number().IsMatch(token);
            if (open.Count == 0 && !quoted && !single && !(token.TrimStart('-') is [>= '0' and <= '9', ..]))
            {
                return at;
            }

            if (naming && ColonFollows(text, end, run))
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

    // JSON held in a string writes its quote \", one held in that \\\", and so on: the backslashes before a quote say whose it is. Its level is how many
    // of their count's last bits are one: 0 and 2 (a backslash, then the end) are the outermost's, 1 is the next one's, 3 the one's after.
    private static int Level(int slashes) => System.Numerics.BitOperations.TrailingZeroCount(~slashes);

    // The most backslashes read before a quote: eight strings deep.
    private const int MostHeld = 255;

    // The most of a tag that is read.
    private const int MostTag = 20_000;

    // How many backslashes stand at an index.
    private static int Slashes(string text, int at)
    {
        int end = at;
        while (end < text.Length && text[end] == '\\')
        {
            end++;
        }

        return end - at;
    }

    // How many stand right before an index, no further back than another.
    private static int SlashesBefore(string text, int at, int from)
    {
        int start = at;
        while (start > from && text[start - 1] == '\\')
        {
            start--;
        }

        return at - start;
    }

    // How long the blank at an index is: a character, or \n and its kin where a string holds the JSON (\\n in one held there); 0 for none.
    private static int Blank(string text, int at, int run)
    {
        if (char.IsWhiteSpace(text[at]))
        {
            return 1;
        }

        int slashes = (run + 1) / 2;
        if (run == 0 || text[at] != '\\' || at + slashes >= text.Length || text[at + slashes] is not ('n' or 'r' or 't'))
        {
            return 0;
        }

        return text.AsSpan(at, slashes).ContainsAnyExcept('\\') ? 0 : slashes + 1;
    }

    private static bool ColonFollows(string text, int at, int run)
    {
        while (at < text.Length && Blank(text, at, run) is var blank && blank > 0)
        {
            at += blank;
        }

        return at < text.Length && text[at] == ':';
    }

    // Past a text's closing quote, or the end of a body cut inside it: the first quote of its own level closes it, a higher one is inside it, and a lower one
    // ends the string around it.
    private static int TextEnd(string text, int at, int run)
    {
        int from = at;
        while (at < text.Length && text.IndexOf('"', at) is var quote && quote >= 0)
        {
            int slashes = SlashesBefore(text, quote, from);
            if (Level(slashes) <= Level(run))
            {
                return Level(slashes) == Level(run) ? quote + 1 : quote - slashes;
            }

            at = quote + 1;
        }

        return text.Length;
    }

    // Past a single-quoted text's closing quote; it never runs over a line's end, so a stray apostrophe hides no more than its line.
    private static int SingleQuotedEnd(string text, int at, int run)
    {
        int slashes = 0;
        for (; at < text.Length; at++)
        {
            char c = text[at];
            if (c == '\\')
            {
                slashes++;
                continue;
            }

            if (c == '\'' && slashes / (run + 1) % 2 == 0)
            {
                return at + 1;
            }

            if (c is '\n' or '\r' || (run > 0 && ((c == '"' && Level(slashes) < Level(run)) || (c is 'n' or 'r' && slashes == (run + 1) / 2))))
            {
                return at - slashes;
            }

            slashes = 0;
        }

        return text.Length;
    }

    private static int WordEnd(string text, int at, int run)
    {
        int from = at;
        while (at < text.Length && text[at] is not (',' or ':' or '[' or ']' or '{' or '}' or '"') && Blank(text, at, run) == 0)
        {
            at++;
        }

        return at < text.Length && text[at] == '"' ? at - SlashesBefore(text, at, from) : at;
    }

    private static string Query(Match field) =>
        field.Groups["name"].Value is var name && (SoundsSecret(name) || PageSecret().IsMatch(name) || QuerySecret().IsMatch(name)) ? field.Groups["head"].Value + Placeholder : field.Value;

    /// <summary>A web address as it may be shown: its password hidden, the value of every query field of a secret's name, and the key a
    /// webhook's or a bot's address has for its path (2026-12-31, the last-10 review's #17).</summary>
    public static string Address(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return KeyAddress().Replace(QueryField().Replace(Url(url), Query), AfterHead);
    }

    /// <summary>A web address as the log has it (2027-01-01, the last-10 review's second series, its #11): <see cref="Address"/>, and of a <c>data:</c> one its start alone.</summary>
    public static string LogAddress(string url) => Address(WithoutContents(url));

    /// <inheritdoc cref="LogAddress(string)"/>
    public static string LogAddress(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return LogAddress(url.ToString());
    }

    /// <summary>A <c>data:</c> address up to its comma, since the rest is the file itself; any other as it is (2027-01-01). Pure.</summary>
    public static string WithoutContents(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        int comma = url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? url.IndexOf(',', StringComparison.Ordinal) : -1;
        return comma < 0 ? url : url[..comma];
    }

    private static bool SoundsSecret(string name) => IsSecretName(HarmlessWords().Replace(name, ""));

    [GeneratedRegex(@"pass|pwd|secret|token|key|credential|auth|cert|private|(?<![A-Za-z0-9])" + InPalau + "pw(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretWords();

    // The code or pin of a check: one sent to sign in, or kept to get back in.
    private const string CheckCode = @"(?:verification|one[_\-]?time|mfa|2fa|two[_\-]?factor|sms|login|security|recovery|backup|reset|confirmation|device)[_\-]?(?:pass)?(?:codes?|pins?)$";

    // A page's own secrets (2026-12-25, the review's #8 and #11), the short ones only whole: a spinner, an opinion and an inside aren't. Not Docker's, which
    // asks SecretWords alone. Since 2026-12-26 (the review's #9) a session's id at the end of a longer name (JSESSIONID, userSessionId; not possessionId),
    // otp and totp as a word of one, and the code or pin of a check (verification_code, mfaCode; recovery_codes, the last-10 review's #76); a country's or
    // an error's code stays.
    [GeneratedRegex(@"^(?:sid|(?:set[_\-]?)?cookies?|pin(?:[_\-]?code)?|cvv|cvc|sig)$|signature$|[cx]srf|(?<!pos|ob)sess(?:ion)?[_\-]?id$"
        + "|" + CheckCode
        + @"|(?:^|[_\-])t?otp(?:$|[_\-])|(?-i:^t?otp(?=[A-Z])|(?<=[a-z0-9])T?(?:Otp|OTP)(?=$|[A-Z_\-]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PageSecret();

    // A tag's own attribute that is a secret's, by the last word of its name (2026-12-26, the review's #10). Not SecretField: any "key" or "pass" satisfies
    // that, and onkeydown, wire:key, data-hotkey and data-private are ordinary. Since later that day a check's code (the last-10 review's #3; never a
    // bare pin, which is Pinterest's) and a password or secret run into the word before it (its #102: data-clientSecret).
    [GeneratedRegex(@"(?:secret|password|passwd|pwd)$|(?:^|[_\-:.])(?:token|credentials?|otp|pin[_\-]?code|(?:api|private|secret|auth|client|shared|account|signing|encryption|access)[_\-]?key)$"
        + @"|(?:csrf|xsrf|auth|access|refresh|bearer|api|id|session)token$|signature$|[cx]srf|(?<!pos|ob)sess(?:ion)?[_\-]?id$|" + CheckCode, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretAttribute();

    // The attributes whose number is a count or a conference's session, no secret.
    [GeneratedRegex(@"(?:token|[cx]srf|sess(?:ion)?[_\-]?id)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountedAttribute();

    // HTML's own keyboard shortcut, and a list's page.
    [GeneratedRegex(@"^accesskey$|page[_\-]?token$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HarmlessAttribute();

    // The whole run of backslashes, taken once from its start: a body of nothing else stays quick.
    [GeneratedRegex(@"(?<slashes>(?<!\\)(?>\\+))u00(?<code>22|27|3[c-eC-E])", RegexOptions.CultureInvariant)]
    private static partial Regex EscapedMark();

    // In an address alone: a sign-in's code (a JSON field's is usually an error's) and a session, which is a text there.
    [GeneratedRegex(@"^(?:code|session)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuerySecret();

    // An author's name, id and dates pass (authorName, authored_at; the case told apart, 2026-12-24, the review's #4), an authorization or an authority doesn't.
    [GeneratedRegex(@"author(?:s|ed)?(?-i:(?![a-z]|(?<=[A-Z])[A-Z]))|keyboards?|keywords?|passengers?|passages?|compass|certain|monkeys?|passed", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HarmlessWords();

    // What else is no secret as a JSON field's name (2026-12-24, the review's #5), though it may be one in an address (?key=): a list item's key, a
    // table's, a page's token or a tokenizer's.
    [GeneratedRegex(@"^keys?$|(?:primary|sort|foreign|cache)[_\- ]?keys?$|page[_\-]?tokens?$|" + PlainToken + @"[_\-]token$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HarmlessFields();

    [GeneratedRegex(@"tokens$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TokenCount();

    // A JSON field up to its value; in JSON a string holds, each quote is \", and \\\" in one held there: the whole run of them, read once from its start.
    [GeneratedRegex(@"(?<quote>(?<!\\)(?>\\{0,255})"")(?<name>[^""\\]{1,100})\k<quote>\s*:\s*", RegexOptions.CultureInvariant)]
    private static partial Regex JsonHead();

    [GeneratedRegex(@"\A-?[0-9][0-9.eE+\-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    // An address inside a text, JSON's https:\/\/ too: to a blank, a quote or an angle bracket. One without its site is read from its ? (2026-12-25, the
    // review's #16), here and not by a pass of its own, which would read what this one hid. A value hidden before it (EscapedValues) is part of the
    // address: ended there, the field got a second mark and what stood after it was never read (2026-12-26, seen proving the last-10 review's #63). An
    // apostrophe is its own by EscapedUrl's rule (2026-12-27, the last-10 review's #14).
    [GeneratedRegex(@"(?:\bhttps?:(?://|\\/\\/)|\?)(?>(?:[^\s""'<>\\]|" + Placeholder + "|'" + MarkInAddress + @"|\\(?![""'\s]))+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TextUrl();

    // QueryField where a script may have written & as \u0026.
    [GeneratedRegex(@"(?<head>(?:[?&#;]|\\u0026)(?<name>[^=&#?;\\]{1,100})=)(?>(?:[^&#;\\]|\\(?!u0026))*)", RegexOptions.CultureInvariant)]
    private static partial Regex TextQueryField();

    // The three of EscapedValues. In a value written with escaped marks, a quote always ends it; an apostrophe or a > is its own only with more of the
    // value right after; a < is unless it starts a tag.
    private const string EscapedInValue = @"(?>\\+)(?:u00(?:27|3[eE])(?=[\w%~@!$*])|u003[cC](?!!--|/?[A-Za-z][\w\-]*(?:[\s/>]|\\+(?:[nrt/]|u003[eE])))|(?!u00(?:22|27|3[cCeE])|[""'\s]|\z))";

    // In an address the mark is its own before the next field too, only what closes something standing between (2026-12-27, the last-10 review's #14:
    // ?$filter=startswith(n,\u0027bob\u0027)\u0026code=x kept its code). Sixteen at most: a long body of nothing but marks took 25 seconds. Not before a ;
    // or an &&, a script's own after the address it quotes ('/list?page=2';key=…).
    private const string MarkInAddress = @"(?=[\w%~@!$*]|(?:[)\]']|(?>\\+)u00(?:27|3[eE])){0,16}(?:&(?!&)|#|(?>\\+)u0026))";

    [GeneratedRegex(@"(?:\bhttps?:(?://|\\+/\\+/)|\?)(?>(?:[^\s""'<>\\]|(?>\\+)u00(?:27|3[eE])" + MarkInAddress + "|" + EscapedInValue + ")+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EscapedUrl();

    [GeneratedRegex(@"(?<head>(?:[?&#;]|\\+u0026)(?<name>[^=&#?;\\]{1,100})(?:=|\\+u003[dD]))(?>(?:[^&#;\\]|(?>\\+)(?!u0026))*)", RegexOptions.CultureInvariant)]
    private static partial Regex EscapedQueryField();

    [GeneratedRegex("(?<head>" + NameStart + "(?:" + SecretKey + @"|(?:[A-Za-z0-9]+[_\-]){0,8}(?<!" + PlainToken + @"[_\-])token(?=\\+u003d))\s*(?:[=:]|\\+u003d)\s*)(?<value>[^\s""';,&<>\\](?>(?:[^\s""';,&<>\\]|" + EscapedInValue + ")*))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EscapedKeyValue();

    // How HTML writes a quote inside an attribute, a string's \u0026 for its & too, with the backslashes before it.
    private const string QuoteEntity = "(?:quot|apos|#0{0,5}3[49]|#x0{0,5}2[27])";

    [GeneratedRegex(@"(?<!\\)(?:&|(?<slashes>(?>\\+))(?:&|(?<escaped>u0026)))(?<mark>" + QuoteEntity + ");", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EntityQuote();

    [GeneratedRegex(@"(?<!\\)(?<slashes>(?>\\*))(?:[""']|(?<=\\)u00(?<code>2[27]))", RegexOptions.CultureInvariant)]
    private static partial Regex QuoteMark();

    [GeneratedRegex(@"(?<!\\)(?>\\*)[""']", RegexOptions.CultureInvariant)]
    private static partial Regex PlainQuote();

    // What DataKeyValue, DashFlag, Assignment, SecureString, SqlPassword and the commands' rules start from, then a quote with its backslashes.
    [GeneratedRegex("(?<head>" + DataKey + "|" + SecretFlag + "|" + SecretVariable + "|" + SecureStringHead + "|" + NetUserHead + "|" + NetUseBeforeHead + "|" + NetUseHead + "|" + SchtasksHead + "|" + LongSlashHead
        + "|" + SigntoolHead + "|" + SqlcmdHead + "|" + BoundSwitchHead + "|" + CredentialHead + "|" + IdentifiedBy + "|" + SetPasswordFor + @")(?<quote>\\{1,255}[""'])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EscapedQuoted();

    [GeneratedRegex(@"(?:[=:]|\s--?[\w\-]{1,64})\s{0,8}\z", RegexOptions.CultureInvariant)]
    private static partial Regex BeforeAValue();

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

    // The password runs to the last @ before the first slash (2026-12-28, the last-10 review's #16: bob:a@b@host kept its b); with none there, over a slash
    // to the first @, unless the colon is a port's, a variable's in its place (http://localhost:${PORT}/@vite/client) or a drive's (file://C:/a@b). No quote is read over but by the last form, the rule until then. Bounded: unbroken letters took seconds.
    // Since 2026-12-30 (the last-15 review's #33, #34) JSON's https:\/\/ too, and a number before a quote, or a web address's before a ?, a # or a comma, is a port.
    [GeneratedRegex(@"(?<head>[a-z][a-z0-9+.\-]{0,30}:(?://|\\{1,8}/\\{1,8}/)(?!\[)[^:/@\s]{0,256}:)(?!\d{1,5}(?:[""']|\\+[""'nru]))(?<!(?:https?|wss?):(?://|\\{1,8}/\\{1,8}/)[^:/@\s]{0,256}:(?=\d{1,5}[?#,]))(?:[^\s/""'<>]{1,4096}@|(?!\\*/|(?:\d+|port|\$\w{1,64}|%\w{1,64}%|\$?\{{1,2}[^{}\s]{0,100}\}{1,2})\\*/)[^\s@""'<>]{1,4096}@|[^@\s/]{1,4096}@)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlCredentials();

    // Right after an escape a string is written with (2026-12-27, the last-10 review's #15): the n of \n, the 6 of \u0026 are no letters of the word behind them.
    private const string AfterEscape = @"(?<=\\[nrt])|(?<=\\u00[0-9a-f]{2})";

    // Where a name starts: at a word's start, right after an escape, or behind a diff's mark at a line's start, a string's first line too
    // (2026-12-28, the last-10 review's #3).
    private const string NameStart = @"(?:(?<![\w\-$/])|(?<=(?:\A|\n|\\n|"")[+\-])|" + AfterEscape + ")";

    // A text in quotes, a \" and a doubled quote stepped over (2026-12-28, the last-10 review's #9, #19); with no quote behind such a one, to the first.
    // A \" is the value's own last backslash and its end when the next quote opens another value, behind a = a : or a flag (2026-12-28, the review of
    // the fixes: Password="abc\";Pwd="x" was read as one, and x was shown).
    // An apostrophe behind two backslashes and before a letter is JSON's spelling of the value's own (2026-12-31): 'it\\'s x'.
    private const string SingleQuoted = @"(?:'(?:[^'\\]|\\\\'(?=\w)(?!\w{1,64}=)|\\(?!'[;,)\s&|][^'\\]{0,300}'(?<=(?:[=:]|\s--?[\w\-]{1,64})\s{0,8}'))[\s\S]|'')*'(?!')|'[^']*')";
    private const string Quoted = @"(?:""(?:[^""\\]|\\(?!""[;,)\s&|][^""\\]{0,300}""(?<=(?:[=:]|\s--?[\w\-]{1,64})\s{0,8}""))[\s\S]|"""")*""(?!"")|""[^""]*""|" + SingleQuoted + ")";

    // A quoted or bare value, the shape every rule below hides; SQL's N'x' and E'x' whole. A bare one leaves the backslashes of the quote that ends it.
    private const string Bare = @"(?:[^\s""';,&\\]|(?>\\+)(?![""']))+";

    // A placeholder with nothing of the value left behind it is that value (2026-12-31): hidden again, a string's \n and the line after it went too.
    private const string HiddenWhole = @"<redacted>(?=\\+[nrt""']|[\s""';,&)\]}<]|\z)";
    private const string Prefix = @"(?:[NE]|[$@]{1,2}|[FRBU]{1,2})?";

    // A text whose closing quote was cut off (2026-12-31, the last-10 review's #12: a log line is cut anywhere): to its line's end, or the quote of the string around it.
    private const string Unclosed = @"(?:""(?![\s,;)}\]:]|\z)[^""\r\n]{1,4096}(?=[\r\n]|\z)|'(?![\s,;)}\]""\\:]|\z)[^'""\r\n\\]{1,4096}(?=[""\\\r\n]|\z))";
    private const string Value = "(?:" + HiddenWhole + "|" + Prefix + "(?:" + Quoted + "|" + Unclosed + ")|" + Bare + ")";

    // A text whose quotes a string escapes, the whole of it (2026-12-30): a switch's own value, -p \"x\".
    private const string EscapedText = @"(?:(?<e>\\{1,255}[""'])(?:(?!\k<e>)[^\r\n]){0,1024}\k<e>)";

    // A value behind a name: in backticks too, and a call round a text, password = MD5('x') (2026-12-30, the last-15 review's #33).
    private const string Braced = @"\{(?:[^{}\r\n""']|\}\}){1,256}\}(?=\s*(?:;|\\*[""']|[\r\n]|\z))";

    // And a bare one goes on over an & that begins no next field, no entity and no && (2027-01-01, the last-10 review's second series, its #15): Password: a&b.
    private const string BareField = @"(?:[^\s""';,&\\]|(?>\\+)(?![""'])|&(?!&|[\w.\-]{1,64}=|#?\w{1,8};|\s|\z))+";
    private const string NamedValue = "(?:" + HiddenWhole + "|" + Prefix + "(?:" + Quoted + "|" + Unclosed + @")|`[^`\r\n]{1,1000}`|[A-Za-z_][\w.]{0,64}\(\s*[NE]?" + Quoted + @"[^()\r\n]{0,200}\)|" + Braced + "|" + BareField + ")";

    // A quote, plain or escaped; and one that opens a text, kept to find its end.
    private const string Mark = @"(?:\\*[""'`])";
    private const string OpenMark = @"(?<q>\\{0,255}[""'])";

    // One word with a digit or a mark in it, where a plain word is likelier to be a label's: a table's | Password | Description |.
    private const string NoPlainWord = @"(?=[^\s|""'`]{0,256}[\d!@#$%^&+=~?])";

    // A block's END is looked for up to the next BEGIN: a text of nothing but BEGINs was read to its end from each.
    [GeneratedRegex(@"-----BEGIN [A-Z0-9 ]{1,64}-----(?:(?!-----BEGIN)[\s\S])*?-----END [A-Z0-9 ]{1,64}-----", RegexOptions.CultureInvariant)]
    private static partial Regex Pem();

    // A private key with no END (2026-12-28, the last-10 review's #24): its own lines alone, header lines, a diff's marks and an indent too. KeyTails has
    // the other end.
    [GeneratedRegex(@"-----BEGIN [A-Z0-9 ]{0,64}PRIVATE KEY(?: BLOCK)?-----(?:(?:\\r)?(?:\\n|\r?\n)[+\-]?[ \t]{0,64}(?:[A-Za-z0-9+/=]{16,}|=[A-Za-z0-9+/]{4}|[\w\-]{1,40}: (?:[^\r\n""\\]|\\(?![nr""\\])){0,200}|(?=(?:\\r)?\\n|\r?\n)))*", RegexOptions.CultureInvariant)]
    private static partial Regex CutPem();

    [GeneratedRegex("-----END [A-Z0-9 ]{0,64}PRIVATE KEY(?: BLOCK)?-----", RegexOptions.CultureInvariant)]
    private static partial Regex PemEnd();

    // Keys known by their shape (moved from ProjectSecrets on 2026-12-28, the last-10 review's #20), a URL's user part too. sk- wants a digit or 20 letters
    // in a row: sk-spinner-fading-circle-container is a page's class. Hugging Face's, Google's, GitLab's, npm's, Stripe's and Slack's app tokens since
    // 2026-12-30 (the last-15 review's #9, #33).
    [GeneratedRegex(@"(?:\b|" + AfterEscape + @")(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|sk-(?=[A-Za-z_\-]{0,200}(?:\d|(?<=[A-Za-z]{20})))[A-Za-z0-9_\-]{20,}|AKIA[0-9A-Z]{16}|xox[bpas]-[A-Za-z0-9\-]{10,}"
        + @"|xapp-[A-Za-z0-9\-]{10,}|hf_[A-Za-z0-9]{30,}|AIza[0-9A-Za-z_\-]{35}|glpat-[A-Za-z0-9_\-]{16,}|npm_[A-Za-z0-9]{30,}|[sr]k_(?:live|test)_[A-Za-z0-9]{16,}"
        + @"|SG\.[A-Za-z0-9_\-]{16,64}\.[A-Za-z0-9_\-]{16,64}|pypi-(?=[A-Za-z_\-]{0,200}\d)[A-Za-z0-9_\-]{32,}|dckr_[po]at_[A-Za-z0-9_\-]{20,}|ya29\.[A-Za-z0-9_\-]{20,}|AGE-SECRET-KEY-1[A-Z0-9]{50,})", RegexOptions.CultureInvariant)]
    private static partial Regex BareKey();

    [GeneratedRegex(@"(?:\b|" + AfterEscape + @")eyJ[A-Za-z0-9_\-]{4,}\.[A-Za-z0-9_\-]{4,}\.[A-Za-z0-9_\-]+", RegexOptions.CultureInvariant)]
    private static partial Regex Jwt();

    // A header's text (2026-12-30, the last-15 review's #29, #32): to the quote that opened it, before its name or behind it, else to the line's end. A
    // quote of its own, sid="x", is read over, whether or not one opened it; a plain one inside an escaped text ends the string around both.
    // It is read over only where the opener closes on its line (2026-12-31: an apostrophe alone took the JSON behind the header).
    private const string HeaderOpen = @"(?<q>(?<bare>)(?=(?<o>[""'`])[^\r\n]{0,16384}?\k<o>)[""'`]|[""'`]|\\{1,255}[""'`])";

    private const string HeaderText = @"(?:(?!\k<q>)(?:=(?!\k<q>)(?<v>\\*[""'])(?![,}\]])(?:(?!\k<v>|\k<q>)[^\r\n]){0,4096}\k<v>|[^""'`\r\n\\]"
        + @"|(?(q)(?:['`]|\\+[""'`]|(?(bare)""(?!\s*[,}\]])|(?!)))|(?<=\w)['`](?=\w))|(?>\\+)(?![nr""'`])))+";

    // What stands between a header's name and its text: a colon, an equals sign, an arrow; a comma only behind a quote, headers.set('Authorization', 'x');
    // a list's bracket, {"Authorization": ["x"]} and Go's map[Authorization:[x]].
    private const string HeaderSep = "(?:" + Mark + @"?\]?\s*(?:=>|[:=])|" + Mark + @"\s*,)\s*(?:\[\s*)?(?(q)|" + HeaderOpen + "?)";

    // The key and its value may stand in quotes (2026-12-28, the last-10 review's #10). With a scheme this doesn't know the value goes only when it is one
    // word of 16 characters or more with a digit: "Authorization: required for every request" is prose. The token may have quotes of its own (2026-12-30).
    [GeneratedRegex(@"(?<head>(?:\b|" + AfterEscape + ")Authorization" + HeaderSep + @"(?:(?:Bearer|Basic|Digest|Negotiate|NTLM|token|ApiKey|AWS4-HMAC-SHA256)\s+(?:\\*[""'`](?=\w))?"
        + @"|OAuth\s+(?=[^\s""',;\\\d]{0,512}\d)|(?=[^\s""',;\\\d]{0,512}\d)(?=[^\s""',;\\]{16,4096}(?:\\*[""']|\\+[nr]|\s*(?:[\r\n]|\z)))))(?:[^\s""',;\\\]]|\](?=\w)|(?>\\+)/)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Authorization();

    // The schemes that write name="value" after them: Digest's response, OAuth's signature, GitHub's and Rails' token="x" (2026-12-30, #32).
    [GeneratedRegex("(?<head>(?:" + HeaderOpen + @"(?=Authorization\s*[:=]))?(?:\b|" + AfterEscape + ")Authorization" + HeaderSep + @"(?:Digest|OAuth|Hawk|Token|AWS4-HMAC-SHA256)\s+)(?=[\w\-]{1,64}\s*=)" + HeaderText,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AuthorizationFields();

    // A cookie header, or a script's, to its line's end or closing quote (2026-12-28, the last-10 review's #15); only with a name=, or it is prose.
    [GeneratedRegex("(?<head>(?:" + HeaderOpen + @"(?=(?:Set-)?Cookie\s*[:=]))?(?:\b|" + AfterEscape + ")(?:Set-)?Cookie" + HeaderSep + @")(?=[\w\-.]{1,256}=)" + HeaderText,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Cookie();

    // The switches a command takes before its password (2026-12-28, the last-10 review's #11). One ends at a ; an & or a |: the next command is none.
    private const string Switches = @"(?:/[^\s;&|]+[ \t]+){0,8}";

    // No password: a switch, the * that asks for one, a pipe.
    private const string NotAPassword = @"(?![/|<>;&]|\d>|\*(?:\s|$))";

    private const string NetUserHead = @"(?:\b|" + AfterEscape + @")net1?(?:\.exe)?\s+user\s+" + Switches + @"(?:\\*""[^""]+""|[^\s/""|<>;&]+)[ \t]+" + Switches;

    [GeneratedRegex("(?<head>" + NetUserHead + ")" + NotAPassword + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetUser();

    // To its first /user: and no further than a command runs: a long line of nothing but these was read to its end from each (2026-12-27).
    private const string NetUseHead = @"(?:\b|" + AfterEscape + @")net1?(?:\.exe)?\s+use\b(?>[^\r\n]{0,1000}?/user:)(?:\\*""[^""]+""|\S+)[ \t]+" + Switches;

    [GeneratedRegex("(?<head>" + NetUseHead + ")" + NotAPassword + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetUse();

    // The password between the share and /user: (2026-12-28, the last-10 review's #2), where Windows' own help has it.
    private const string NetUseBeforeHead = @"(?:\b|" + AfterEscape + @")net1?(?:\.exe)?\s+use\b(?>[^\r\n/\\""]{0,300})(?:\\*""\\\\[^""\r\n]+""|\\\\\S+)[ \t]+" + Switches;

    [GeneratedRegex("(?<head>" + NetUseBeforeHead + ")" + NotAPassword + NotHidden + Value + @"(?=[^\r\n]{0,300}/user:)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetUseBefore();

    // Passwords in other programs' switches, each only behind its own program (2026-12-28, the last-10 review's #14): /p and -u are ordinary elsewhere.
    // Each reads on no further than the program's next name, which starts a read of its own: a line of nothing but these was read over and over. Nor past
    // its own command's end outside quotes (the review of the fixes: sqlcmd … | Select-Object -Property x lost its word). A command wrapped over lines goes
    // on (2026-12-30, the last-15 review's #28): behind a \, a ` or a ^ that ends a line, and inside quotes.
    // over a line only where the quote opens a word (2026-12-31): two apostrophes in prose joined their lines. No text
    // in quotes may be read two ways, or a page of them takes for ever.
    private const string Argument = @"""[^""\r\n]{0,1000}""|'[^'\r\n]{0,1000}'|(?<!\w)(?:""[^""\r\n]{0,1000}[\r\n][^""]{0,1000}""|'[^'\r\n]{0,1000}[\r\n][^']{0,1000}')|[\\`^]\r?\n|[^\r\n|;&""']";

    private const string SigntoolHead = @"\bsigntool(?:\.exe)?\b(?:(?!\bsigntool\b)(?:" + Argument + @")){0,1000}?\s/p[ \t]+";

    [GeneratedRegex("(?<head>" + SigntoolHead + ")" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Signtool();

    private const string SqlcmdHead = @"\b(?:sqlcmd|osql|isql|bcp)(?:\.exe)?\b(?:(?!\b(?:sqlcmd|osql|isql|bcp)\b)(?:" + Argument + @")){0,1000}?\s(?-i:-P)[ \t]*";

    [GeneratedRegex("(?<head>" + SqlcmdHead + ")(?!-)" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sqlcmd();

    // Behind other short flags too, as scripts write it: curl -su bob:x.
    private const string CurlUser = @"\bcurl(?:\.exe)?\b(?:(?!\bcurl\b)(?:" + Argument + @")){0,1000}?\s(?:-u|-[A-Za-z#]{1,10}u(?=[ \t])|--user|--proxy-user)[ \t=]*";

    // The password alone may stand in quotes, bob:'x' (2026-12-30).
    [GeneratedRegex("(?<head>" + CurlUser + @"(?<q>\\{0,255}[""'])[^:""'\r\n]{0,256}:)(?:(?!\k<q>)[^\r\n]){1,1024}|(?<head>" + CurlUser + @"[^\s:""'\\]{0,256}:)(?:(?:""(?![,}\]])[^""\r\n]{1,1024}""|'[^'\r\n]{1,1024}'|" + EscapedText + @")[^\s""'\\]*|[^\s""'\\]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Curl();

    // The items of a list between a program and its switch: "curl", "-s", "-u", "bob:x".

    // The same, up to another program's name or a -- (2027-01-01, the last-10 review's second series, its #2).
    private const string OwnItems = @"\k<q>(?:\s*,\s*\k<q>(?!(?:scp|ssh|docker|podman|kubectl|mkdir|--)\k<q>)(?:(?!\k<q>)[^\r\n]){0,256}\k<q>){0,32}?\s*,\s*\k<q>";
    private const string ListedItems = @"\k<q>(?:\s*,\s*\k<q>(?:(?!\k<q>)[^\r\n]){0,256}\k<q>){0,32}?\s*,\s*\k<q>";

    // The start of such a list: the program, a folder before it.
    private const string ListedProgram = @"(?<!\\)" + OpenMark + @"(?:[^""'\\\s,]{0,256}/)?";

    [GeneratedRegex("(?<head>" + ListedProgram + @"curl(?:\.exe)?" + ListedItems + @"(?:-u|-[A-Za-z#]{1,10}u|--user|--proxy-user)\k<q>\s*,\s*\k<q>(?:(?!\k<q>)[^:\r\n]){0,256}:)(?:(?!\k<q>)[^\r\n]){1,1024}", RegexOptions.CultureInvariant)]
    private static partial Regex ListedCurl();

    // The short switches that are a password only behind their own program (2026-12-30, the last-15 review's #33, #35), so prose has them too: mysql's -px
    // (-p alone asks), sshpass's, docker login's, redis-cli's -a.
    private const string MySqlName = "(?:mysql|mariadb)(?:dump|admin|import|check|show|slap|-dump|-admin|-import|-check|-show)?";

    // The program, not a folder or a container of its name, and its -p, not find's -print or docker's port (2026-12-31).
    private const string MySqlRun = @"(?<![/\\](?<!bin[/\\]))(?<!--?(?:name|iname|host|hostname|h|link|network|network-alias|t|tag|C)[ \t=]+)\b" + MySqlName + @"(?:\.exe)?\b(?![:/\\])";

    private const string NotAName = @"(?<!--?(?:name|iname|host|hostname|h|link|network|network-alias|t|tag|C)[ \t=]+)";
    private const string Ports = @"(?!\d{1,5}:\d{1,5}\b)";

    // Where such a program's own words end (2027-01-01, the last-10 review's second series, its #2): docker exec mongo mkdir -p /data hid the folder. A word
    // behind a flag is that flag's, mongodump -u mysql.
    private const string OtherProgram = @"(?<=\s)(?<!\s--?[\w\-]{1,32}[ \t=]{1,4})(?:scp|sftp|ssh|docker|podman|kubectl|mkdir|cp|install|wget|curl|rsync|tar|git|psql|mysql)\b|(?<=\s)--[ \t]";

    private const string DashPNames = "(?:mongo(?:sh|dump|restore|export|import|stat|top|files)?|cqlsh|psexec(?:64)?)";

    private const string BoundSwitchHead = "(?:" + MySqlRun + "(?:(?!" + MySqlRun + ")(?:" + Argument + @")){0,1000}?\s(?-i:-p)(?!(?:ath|rint[0f]?|rune|erm|rogress)(?=[\s=]|\z)|\d{1,5}:\d{1,5}\b)"
        + @"|\bsshpass(?:\.exe)?\s+(?:-[vhP]\S{0,64}\s+){0,4}(?-i:-p)\s*"
        + @"|\b(?:docker|podman|nerdctl|buildah|skopeo|helm\s+registry)(?:\.exe)?\s+login\b(?:(?!\blogin\b)(?:" + Argument + @")){0,1000}?\s(?-i:-p)[ \t=]*"
        + @"|\bredis-cli(?:\.exe)?\b(?:(?!\bredis-cli\b)(?:" + Argument + @")){0,1000}?\s-a[ \t]+"
        + @"|(?<![/\\](?<!bin[/\\]))" + NotAName + @"(?<![.\w\-])" + DashPNames + @"(?:\.exe)?\b(?![:/\\\-]|\.\w)(?:(?!\b" + DashPNames + @"\b|" + OtherProgram + @")(?:" + Argument + @")){0,1000}?\s(?-i:-p)[ \t=]+" + Ports
        + @"|\baz(?:\.cmd)?\s+login\b(?:(?!\blogin\b)(?:" + Argument + @")){0,1000}?\s(?-i:-p)[ \t=]+"
        + @"|\b7z[ar]?(?:\.exe)?\s+[a-z]{1,2}\b(?:(?!\b7z[ar]?(?:\.exe)?\s+[a-z]{1,2}\s)(?:" + Argument + @")){0,1000}?\s(?-i:-p)(?=\S)"
        + @"|(?<![.\w\-])(?:zip|unzip|ipmitool)(?:\.exe)?\b(?![:/\\\-]|\.\w)(?:(?!\b(?:zip|unzip|ipmitool)\s|" + OtherProgram + @")(?:" + Argument + @")){0,1000}?\s(?-i:-P)[ \t]*(?=\S)"
        + @"|\bldap(?:search|modify|add|delete|passwd|whoami|compare|modrdn)\b(?:(?!\bldap)(?:" + Argument + @")){0,1000}?\s(?-i:-w)[ \t]+"
        + @"|\bgh(?:\.exe)?\s+secret\s+set\b(?:(?!\bsecret\s)(?:" + Argument + @")){0,1000}?\s(?:--body|-b)[ \t=]*)";

    [GeneratedRegex("(?<head>" + BoundSwitchHead + ")(?!-)" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BoundSwitch();

    [GeneratedRegex("(?<head>" + ListedProgram + "(?:(?:" + MySqlName + "|sshpass|" + DashPNames + @")(?:\.exe)?" + OwnItems + @"-p|(?:docker|podman|nerdctl|buildah|skopeo|az)(?:\.exe)?" + ListedItems + "login" + ListedItems + @"-p|redis-cli(?:\.exe)?" + ListedItems
        + @"-a|(?:sqlcmd|osql|isql|bcp|zip|unzip|ipmitool)(?:\.exe)?" + ListedItems + @"-P|signtool(?:\.exe)?" + ListedItems + @"/p)\k<q>\s*,\s*)(?!\k<q>-|\k<q>\d{1,5}:\d{1,5}\b)" + ToItsQuote, RegexOptions.CultureInvariant)]
    private static partial Regex ListedSwitch();

    // The same with the password in the switch's own item (2026-12-31, the last-10 review's #5, #22): "-pX", "-PX".
    [GeneratedRegex("(?<head>" + ListedProgram + "(?:" + MySqlName + @"(?:\.exe)?" + ListedItems + @"-p(?!(?:ath|rint[0f]?|rune|erm|rogress)\k<q>|\d{1,5}:\d{1,5}\b)|7z[ar]?(?:\.exe)?" + ListedItems + @"-p|(?:sqlcmd|osql|isql|bcp)(?:\.exe)?" + ListedItems + @"-P))(?:(?!\k<q>)[^\r\n]){1,1024}(?=\k<q>)", RegexOptions.CultureInvariant)]
    private static partial Regex ListedAttached();

    // Oracle's bob/x@db, behind its own tools and in a JDBC address.
    // Words with a slash of their own stay (2026-12-31): exp and/or items, sqlplus scripts/a.sql.
    private const string OracleFlags = @"(?:\.exe)?(?:\s+-\w{1,16}(?:\s+\d[\d.]{0,16})?){0,8}\s+";

    [GeneratedRegex(@"(?<head>\b(?:sqlplus|sqlldr|impdp|expdp)" + OracleFlags + @"(?:userid=)?[""']?(?!(?:and/or|n/a)\b)[\w.$#]{1,128}/(?![^\s@""']{0,256}\.sql\b)"
        + @"|\b(?:imp|exp|rman)" + OracleFlags + @"(?:(?:userid=|target\s+)[""']?[\w.$#]{1,128}/|[""']?[\w.$#]{1,128}/(?=[^\s@""'\\]{1,256}(?:@|[ \t]+\w{1,32}=)))|jdbc:oracle:\w{1,16}:[\w.$#\-]{1,128}/(?=[^\s@]{1,256}@))[^\s@""'\\]{1,256}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OracleLogin();

    // htpasswd's -b takes the password on the line, behind the file and the user; with -n there is no file.
    private const string HtpasswdFlags = @"(?:-\w{1,16}\s+(?:\d{1,3}\s+)?){0,8}";

    [GeneratedRegex(@"(?<head>\bhtpasswd(?:\.exe)?\s+" + HtpasswdFlags + @"(?:(?=-\w{0,16}b)-\w{0,16}n\w{0,16}\s+" + HtpasswdFlags + @"|(?!-\w{0,16}n)-\w{0,16}b\w{0,16}\s+" + HtpasswdFlags + @"(?!-)\S+\s+)(?!-)\S+\s+)" + Value, RegexOptions.CultureInvariant)]
    private static partial Regex Htpasswd();

    // echo "bob:x" | chpasswd.
    [GeneratedRegex(@"(?<head>(?<!\\)" + OpenMark + @"[\w.\-]{1,64}:)(?:(?!\k<q>)[^\r\n]){1,256}(?=\k<q>\s*\|\s*(?:sudo\s+)?chpasswd\b)|(?<head>\becho\s+[\w.\-]{1,64}:)[^\s|""']{1,256}(?=\s*\|\s*(?:sudo\s+)?chpasswd\b)",
        RegexOptions.CultureInvariant)]
    private static partial Regex Chpasswd();

    // java's -Djavax.net.ssl.keyStorePassword=x.
    [GeneratedRegex(@"(?<head>(?<![\w\-])-D[\w.\-]{0,64}(?:password|secret|passphrase|api[._\-]?key|(?<!" + CodeToken + @"[_\-.]?)token)=)" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JavaProperty();

    // To the quote it began with; a \" inside a plain one is stepped over.
    private const string ToItsQuote = @"\k<q>(?:(?!\k<q>)(?:\\\\|\\[""']|[\s\S])){0,4096}?\k<q>";

    // A flag and its value as two items of a list (2026-12-28, the last-10 review's #21): "args": ["--api-key", "x"].
    [GeneratedRegex(@"(?<head>(?<!\\)" + OpenMark + "--?" + FlagName + @"\k<q>\s*,\s*)(?!\k<q>--)" + ToItsQuote, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ListedFlag();

    // SQL (2026-12-28, the last-10 review's #19). A blank or a ( before the quote: a script's a === 'password' || b === 'x' holds none. Bare only behind
    // CREATE USER or ALTER USER ("patterns identified by the reviewer"); a role's, a database link's and a GRANT's too since 2026-12-30 (the last-15
    // review's #33), with SET PASSWORD FOR, IDENTIFIED WITH x AS, the old password behind REPLACE, and a name compared or put in a list.
    private const string IdentifiedBy = @"\bIDENTIFIED\s+(?:WITH\s+\S{1,128}\s+AS|(?:WITH\s+\S{1,128}\s+)?BY)\s+(?:(?:PASSWORD|VALUES)\s+)?";

    private const string SetPasswordFor = @"\bSET\s+PASSWORD\s+FOR\s+[^=;\r\n]{1,256}=\s*";

    [GeneratedRegex("(?<head>" + IdentifiedBy + "|" + SetPasswordFor + ")[NE]?" + Quoted + @"|(?<head>\bPASSWORD(?:\s+|\s*\(\s*))[NE]?" + SingleQuoted + @"|(?<head>\bPASSWORD\s+)(?<d>\$\w{0,32}\$)(?:(?!\k<d>)[\s\S]){1,1024}\k<d>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlPassword();

    [GeneratedRegex(@"(?<head>\b(?:(?:CREATE|ALTER)\s+(?:USER|ROLE|(?:(?:SHARED|PUBLIC)\s+){0,2}DATABASE\s+LINK)|GRANT)\b(?:(?!\b(?:CREATE|ALTER|GRANT)\b)[^;]){0,300}?" + IdentifiedBy + @")(?!<)[^\s;""'\\]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlBarePassword();

    [GeneratedRegex(@"(?<head>\bIDENTIFIED\s+BY\s+(?:\\*[""'])?<redacted>(?:\\*[""'])?\s+REPLACE\s+)(?!<)(?:" + EscapedText + "|" + Quoted + @"|[^\s;""'\\]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlReplaced();

    [GeneratedRegex("(?<head>" + NameStart + "(?:" + LongKey + @")[""`\]]?\s+(?:(?:NOT\s+)?(?:LIKE|IN\s*\()|<>|!=)\s*)[NE]?" + SingleQuoted, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlCompared();

    // DuckDB's CREATE SECRET: the statement once, whatever its fields; each reads no further than the next.
    [GeneratedRegex(@"\bCREATE\s+(?:OR\s+REPLACE\s+)?(?:(?:PERSISTENT|TEMPORARY)\s+)?SECRET\b(?:(?!\bCREATE\s)[^;]){1,4096}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DuckSecret();

    [GeneratedRegex(@"(?<head>[(,]\s*(?:SECRET|KEY|TOKEN|SESSION_TOKEN|PASSWORD|CLIENT_SECRET|CONNECTION_STRING|ACCOUNT_KEY)\s+)" + Quoted, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DuckSecretField();

    private const string SchtasksHead = @"(?:(?<![\w/])|" + AfterEscape + @")/RP\s+";

    [GeneratedRegex("(?<head>" + SchtasksHead + ")" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SchtasksPassword();

    // What EscapedQuotes hid before these: the rules without quotes of their own would take its backslash for a value.
    private const string NotHidden = @"(?!\\+[""']<redacted>\\+[""'])";

    private const string SecureStringHead = @"(?:\b|" + AfterEscape + @")ConvertTo-SecureString\s+(?:-(?:AsPlainText|Force|String)\s+){0,4}";

    [GeneratedRegex("(?<head>" + SecureStringHead + ")(?!-)" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecureString();

    // A text piped into it (2026-12-28, the last-10 review's #22).
    [GeneratedRegex(@"(?<!\\)(?<q>\\{0,255}[""'])(?:(?!\k<q>)[^\r\n]){0,1024}\k<q>(?=\s*\|\s*ConvertTo-SecureString\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PipedSecureString();

    [GeneratedRegex(@"(?<head>PSCredential(?:\]::new)?\s*\(\s*(?:""[^""]*""|'[^']*'|\$[\w:]+)\s*,\s*)[^)]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PsCredential();

    // The other ways a password follows its user in a call (2026-12-30, the last-15 review's #32, #33); a variable there holds none.
    private const string CredentialHead = @"(?:\b(?:NetworkCredential|AuthenticationHeaderValue)\s*\(\s*|\bPSCredential\s+-ArgumentList\s+(?:@?\(\s*)?)(?:\\*""[^""\r\n]{0,256}""|'[^'\r\n]{0,256}'|[$@]?[\w.:]{1,128})\s*,\s*";

    [GeneratedRegex("(?<head>" + CredentialHead + ")" + Quoted, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Credential();

    // pass is one only as the name's last word (2026-12-28, the last-10 review's #22): $pass, $dbPass, $env:DB_PASS; not $passed, $passCount, $bypass.
    private const string SecretVariable = @"\$[\w:]{0,128}(?:(?:password|passwd|pwd|passphrase|secret|token|apikey|api_key|access_?key|account_?key|private_?key)\w{0,64}|(?:(?<=[$:_])(?:pass|pw)|(?-i:Pass|Pw)))\s*=\s*";

    [GeneratedRegex("(?<head>" + SecretVariable + ")" + Prefix + Quoted, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Assignment();

    // pw is the password's shortest name (2027-01-01, the last-10 review's second series, its #14), and Palau's in a language tag, which every list of
    // locales holds: en-PW, en_PW, zh-Hans-PW. Read from the tag's start and from its last part, as a name may be tried from either.
    private const string TagBeforePalau = @"(?-i:(?<![\w\-])[a-z]{2,3}(?:[\-_][A-Z][a-z]{3})?[\-_])";
    private const string InPalau = "(?<!" + TagBeforePalau + @"(?=(?-i:PW)(?![\w\-])))";

    // What isn't a password though its name says so (2027-01-01, #17): the shell's own folder, PWD=/home/bob; and a tag for Palau.
    private const string NoSecretName = @"(?!(?-i:PWD|pwd)\s*[:=]\s*(?:/|~|\.{1,2}/|[A-Za-z]:[\\/]))(?!" + TagBeforePalau + @"(?-i:PW)(?![\w\-]))" + InPalau;

    // A pass: right under the line that says whose it is, User: bob or SMTP_USER=bob, is a password whatever it looks like (2027-01-01, #1).
    private const string AccountAbove = @"(?<=(?:^|\n)[ \t]*[\w\-.]{0,40}(?:user(?:name)?|login|email|account|uid)[ \t]*[:=][^\r\n]{1,200}\r?\n[ \t]*[\w\-.]{0,40}pass)";

    // PASS: and Pass: as a test runner writes them (2027-01-01, #1; any unquoted one was spared before, a password's line too): --- before it, (0.00s)
    // behind it, a test's name or a file's, several words, or one plain word or a count with nothing behind it.
    private const string RunnerLine = "(?!" + AccountAbove + @")(?<=(?-i:PASS|Pass))\s*:(?!\s*\\*[""'])(?:(?<=---[ \t]{1,4}(?:PASS|Pass)\s*:)|[ \t]*(?:[^\r\n]{1,300}\(\d+(?:\.\d+)?s\)|(?:(?-i:Test)|test_)\w*"
        + @"|[^\s]{1,200}(?:/|::|\.\w{1,5}(?=\s|\z))|[A-Za-z]{1,32}(?=[ \t]+\S)|(?:[A-Za-z]{1,32}|\d{1,3})(?=[ \t]*(?:[\r\n;,)\]}""'\\]|\z))))";

    // A secret read from a command is none itself (2027-01-01, #18): $(cat /run/secrets/x), and a command in backticks behind an =. One word in backticks
    // is a document's value.
    private const string CommandOutput = @"(?:\$\((?>[^()\r\n]|\((?:[^()\r\n]|\([^()\r\n]*\))*\))*\)|(?<==)`[^`\r\n]{0,1000}[ \t][^`\r\n]{0,1000}`(?=\s|\z))";

    // The key names that carry a secret: the password's spellings, secrets and keys, and the tokens (2026-10-23, C5).
    private const string LongKey = @"password|passwd|pwd|pw|passphrase|secret|client[_\-]?secret|api[_\-]?key|access[_\-]?key|account[_\-]?key|shared[_\-]?access[_\-]?key|(?:private|secret|encryption|signing|master)[_\-]?key|secret[_\-]?access[_\-]?key|secret[_\-]?key[_\-]?base|subscription[_\-]?key|passcode|sig";

    // A token of a tokenizer's, a price's or a list's, no secret (2026-12-28): eos_token, max_token, cost_per_token, next_page_token.
    private const string PlainWords = "page|next|eos|bos|pad|unk|cls|sep|mask|end|stop|start|special|max|min|num|per|total|image|audio|video|input|output|prompt|completion|cached|reasoning";
    private const string PlainToken = "(?<![A-Za-z0-9])(?:" + PlainWords + ")";

    // And a program's own (2026-12-30): cancellationToken alone stands a hundred times in a project like this one. A page's data doesn't have these two
    // lists' names (HarmlessFields): a current_token there may be one.
    private const string CodeToken = "(?<![A-Za-z0-9])(?:" + PlainWords + "|cancellation|stopping|syntax)";
    private const string CamelToken = @"(?:(?<![A-Za-z0-9])|(?<=\\[nrt])|(?=[A-Z]))(?i:" + PlainWords + "|cancellation|stopping|syntax|current|previous|first)";

    // What a secret's name may end in and still be one (2026-12-30, the last-15 review's #31): password2, DB_PASSWORD_PROD. Never any word:
    // PASSWORD_FILE and PASSWORD_MIN_LENGTH hold none.
    private const string KeyEnding = @"(?:[_\-]?\d{1,4}|[_\-](?:prod(?:uction)?|dev(?:elopment)?|test(?:ing)?|stag(?:e|ing)|qa|uat|old|new|live|local|backup|primary|secondary|root|admin))";

    // Whose a pass is a password: db_pass, smtpPass; a first_pass or an InPass is a count or a step.
    private const string Account = "(?:db|database|user|admin|root|smtp|imap|mail|email|ftp|sftp|ssh|redis|mysql|mariadb|pg|postgres|mongo|sql|login|auth|proxy|wifi|vpn|ldap|rabbitmq|mqtt|svc|service|app)";

    // A name run together, its last word capitalized (2026-12-30, the last-15 review's #2): DbPassword, adminPassword, githubToken. The group tells the
    // rules that a bare value may be code (NoCode); a field's _apiKey is in it too.
    private const string CamelKey = "(?<camel>(?-i:(?:[A-Za-z0-9]{1,64}_{1,4}){0,8}?[A-Za-z0-9]{1,64}?(?:(?:Password|Passwd|Pwd|Passphrase|Secret|(?:A(?:pi|PI)|Access|Account|Private|Secret|Encryption|Signing|Master)_?Key)(?i:" + KeyEnding + ")?"
        + "|(?<!" + CamelToken + ")Token(?=" + Mark + @"?\]?\s*(?:=|:\s*\\*[""'`]))|(?<=(?i:" + Account + "))(?:Pass|Pw))))";

    // A bare token only before = ("Elevated Token: Yes" is a Security event's own words), or with its value in quotes (2026-12-30). Since 2026-12-28 (the
    // last-10 review's #3) also at the end of a longer name, as .env files and headers write one: DB_PASSWORD, GITHUB_TOKEN (never PlainToken's), X-Api-Key;
    // pass there only in capitals, DB_PASS ("first-pass: 3" is a count), or behind an account's word; "pass: 12, fail: 3" is a count too.
    // The look ahead reads each word once for the letters every such name has, so ordinary text costs little.
    private const string SecretKey = NoSecretName + @"(?=[\w\-]{0,200}?(?:pass|pwd|pw|secret|token|key|sig|_auth))(?:_auth(?==""?[A-Za-z0-9+/]{4,}={0,2}(?:""|\s|\\|\z))|(?<camel>_{1,4})?(?:(?:" + LongKey + @"|PGPASSWORD|(?:access|auth|refresh|id|bearer|session|sas|api)[_\-]?token)" + KeyEnding + @"?|pass(?!" + RunnerLine + "|(?!" + AccountAbove + @")\s*:[ \t]+[^\s""'`\\,;}]{1,256}[ \t]+[^\s#]|\s*:\s*`|(?!" + AccountAbove + @")\s*:\s*\d+(?:[%/.]\d*)*(?:[\s,;)}\]]|\z))"
        + "|token(?=" + Mark + @"?\]?\s*(?:=|:\s*\\*[""'`])|:[ \t]+(?=[A-Za-z_\-.]{0,64}\d)(?=[\d_\-.]{0,64}[A-Za-z])[\w\-.+/=]{8,512}[ \t]*(?:[\r\n]|#|\\+[nr]|\z)))|(?:[A-Za-z0-9]+[_\-]{1,4}){1,8}?(?:" + LongKey + @"|(?<!" + CodeToken + @"[_\-]{1,4})token|(?-i:PASS))" + KeyEnding + "?"
        + "|(?:[A-Za-z0-9]+[_\\-]{1,4}){0,8}?" + Account + @"[_\-]pass|" + CamelKey + ")";

    // Behind such a name, a bare value that reads as code: a call, a dotted name, a lambda, a word of the language's own, or a plain one between a blank
    // and the statement's end (ApiKey = apiKey;).
    // The end of a value that is code: the statement's, the line's or the string's.
    private const string CodeEnd = @"(?=[ \t]*(?:[;,)}\]#]|//|[\r\n]|\\+[nr""']|""|\z))";

    // Under a plain name (password = ...) code is told more strictly than under DbPassword (2026-12-31, the last-10 review's #10: a type, null and
    // ${NAME} were hidden as if secret): an unquoted password in a file stands there too.
    private const string PlainCode = "(?:" + CommandOutput + @"|(?:null|true|false|undefined|none|nil|required|optional|mandatory|deprecated|omitted|unset)" + CodeEnd
        + @"|(?:string|str|bytes|boolean|bool|integer|int|number|any|varchar|SecretStr|SecureString)(?:\?|\[\]|\(\d{1,5}\))?(?:" + CodeEnd + @"|[ \t]*(?:=|\|)[ \t])"
        + @"|(?:\$\{\w{1,128}\}|\$?\{\{[^{}\r\n]{1,200}\}\}|\$(?-i:[A-Z][A-Z0-9_]{1,128})|%\w{1,128}%|\$env:\w{1,128}|\{\w{1,64}\}(?![ \t]*[;}]))" + CodeEnd
        + @"|(?<=[ \t])(?:[A-Za-z_$][\w$]{0,64}(?:[?!]?\.[A-Za-z_$][\w$]{0,64}){1,8}[ \t]*;|(?:[A-Za-z_$][\w$]{0,64}[?!]?\.){1,8}[\w$]{0,64}(?:password|passwd|pwd|secret|token|key)" + CodeEnd
        + @"|[A-Za-z_$][\w$.]{0,128}\[[ \t]*(?:\\*[""'][\w\-.:]{1,128}\\*[""']|[\w$]{1,64})[ \t]*\](?:" + CodeEnd + @"|[.?!])"
        + @"|(?:await[ \t]+)?[A-Za-z_$][\w$.<>?!:]{0,128}\((?!\s*\\*[""'`])[^\r\n]{0,400}\)"
        + @"|[\w$.:]{0,64}(?:getenv|getProperty|environ\.get|EnvironmentVariable|\benv|ENV\.fetch|env::var)\(\s*\\*[""'][\w\-.:]{1,128}\\*[""']\s*\)))";

    private const string NoCode = "(?(camel)" + CamelCode + "|(?!" + PlainCode + "))";
    private const string CamelCode = "(?!" + CommandOutput + @")(?!(?:null|true|false|default|undefined|none|nil|new|await)\b|[A-Za-z_$][\w$]*(?:[?!]?\.[A-Za-z_$][\w$]*)+(?:[\s;,)(\[\]}?!]|\z)|[A-Za-z_]\w*[ \t]*=>|(?<=[ \t])[A-Za-z_]+[;,)]|[\w$.<>?!]{1,128}\((?!\s*[""']))";

    // Between a name and its value (2026-12-30, the last-15 review's #31): = and : (never == nor ::), Go's :=, an indexer's "] before them, a type or a
    // property's braces before an = with a text behind it; PHP's and Ruby's => only behind a quoted name, or every lambda's token => would be one. Only
    // blanks follow, or an empty DB_PASSWORD= took the next line for its value (#34); behind a quoted key and its colon, JSON's, a line may break. A name
    // in backticks is a document's: `API_KEY`: the key of … stays. A list's bracket is no value.
    private const string QuotedMark = @"(?:\\*[""'])";
    // A type has a blank before its =, or is Python's str (2026-12-31: a key in base64 ends in one, and the string's own quote stood behind it).
    private const string TextNext = "(?=" + Prefix + @"\\*[""'`](?![,}\]])|<redacted>)";
    private const string KeySep = "(?:" + QuotedMark + @"?[ \t]*(?::[ \t]*(?:str(?:ing)?[ \t]*|(?:&(?:'\w{1,32}[ \t]+)?(?:mut[ \t]+)?)?[A-Za-z_][\w.<>\[\]?|]{0,64}[ \t]+)|\{[^{}\r\n]{0,80}\}[ \t]*)=[ \t]*" + TextNext + "|" + QuotedMark + @"\s*(?::(?!:)|=>)\s*|" + QuotedMark + @"?\][ \t]*=[ \t]*" + TextNext + @"|[ \t]*\[\d{0,5}\][ \t]*=[ \t]*" + TextNext + @"|(?<=(?<![\w:]):\w{1,64})[ \t]*=>[ \t]*" + TextNext
        + @"|`[ \t]*[:=][ \t]*(?:(?=[""'`])|" + NoPlainWord + ")|" + QuotedMark + @"?[ \t]*(?::=|=(?!=[\s=]|~[\s/""']|>)|:(?![:=]))[ \t]*(?:(?<=[ \t]=[ \t]{0,8})(?:\r?\n|(?:\\r)?\\n)[+\-]?[ \t]{1,64}(?=" + Prefix + @"\\*[""'])(?!\\*[""']{2}))?)(?:\[[ \t]*(?=\\*[""']))?";

    // A quote behind a name may be the one that closes a prompt (2027-01-01, found in Python's getpass.py: def f(prompt='Password: ', stream=None) lost
    // everything up to the next quote, 40 lines of it). It closes a text when the same quote stands earlier on its line, none between, where a text
    // opens, and what follows a text stands behind it. A command kept in JSON opens one at its string's own quote or a written line break, and ends one
    // there; a " with text behind it is no such end: 'password: '\"x\" hides x. The look back is the slow part, so the quote itself is asked for first.
    private const string TextOpens = @"]|\\[nrt])[FRBU]{0,2}";
    private const string TextCloses = @"(?=[\s,;)}\]:+]|\\[nrt]|""\s*(?:[,}\]:)]|\z)|\z)";
    private const string NotAClosingQuote = @"(?:(?![""'`])|(?!(?<=(?:\A|[\s(\[{=,:+>""" + TextOpens + @"'[^'\r\n]{0,300})'" + TextCloses + @")(?!(?<=(?:\A|[\s(\[{=,:+>" + TextOpens + @"""[^""\r\n]{0,300})""" + TextCloses
        + @")(?!(?<=(?:\A|[\s(\[{=,:+>""" + TextOpens + @"`[^`\r\n]{0,300})`" + TextCloses + "))";

    // What is hidden already keeps its quotes, and its list's brackets (2026-12-24: Data's fields go first; EscapedQuotes since 2026-12-30). A bracket that
    // ends its line opens an object, and so does one before a name; an empty text hides nothing; bold marks are BoldName's.
    private const string NotAgain = NotAClosingQuote + @"(?!(?:\r?\n|(?:\\r)?\\n)[+\-]?[ \t]*<redacted>)(?![\[\s]*" + AnyQuote + "<redacted>" + AnyQuote + @")(?!\[[\[\s]*<redacted>|(?<==>?[ \t]{0,8})""[,}\]]\s*(?:[""{\[}\],]|\z))(?!(?:[\[{(]|\*{2}[ \t][^\r\n]*)[ \t]*(?:[\r\n]|\z)|[|>][+\-\d]{0,3}[ \t]*\r?\n[+\-]?[ \t]+<redacted>|\{\s*\\*[""']?[\w\-]{1,64}\\*[""']?\s*:|\\*(?:""\\*""|'\\*')(?:[\s;,)\]}]|\z))";

    // A key, perhaps in quotes (JSON's "password": "x"), then = or :, then its value (C5: the quote after the key missed the rule).
    [GeneratedRegex("(?<head>" + NameStart + SecretKey + KeySep + ")" + NotAgain + NoCode + NamedValue, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyValue();

    // A name that starts its line, as in a .env file, YAML or a diff of one, has the rest of the line for a bare value (2026-12-30, the last-15 review's
    // #26: a comma, an & or a blank in the password ended it), but for the next field of a connection string, a query or an object on one line. Only at
    // a line's real start: inside a JSON string the line's end is the string's.
    // A command behind the value keeps its words (2026-12-31): PGPASSWORD=x psql -h db, export TOKEN=x; curl …. Only one known by its name or a path:
    // any other word may be the password's.
    private const string CommandNext = @"(?:[ \t]*;)?[ \t]+(?:&&|\|\||\.{0,2}/|~/|(?-i:sudo|npm|npx|yarn|pnpm|node|python3?|pip3?|uvicorn|dotnet|docker|docker-compose|podman|bash|sh|zsh|pwsh|powershell|php|cargo|git|curl|wget|psql|pg_\w{1,16}|mysql\w{0,16}|mariadb\w{0,16}|mongo\w{0,16}|redis-cli|terraform|kubectl|helm|ansible[\w\-]{0,16}|sshpass|ssh|scp|rsync|rclone|restic|aws|az|gcloud|gh)(?=\s|\z))";

    [GeneratedRegex(@"^(?<head>[+\-]?[ \t]*(?:(?:export|set)[ \t]+|-[ \t]+)?(?:[#;]{1,3}[ \t]*)?(?:[\w\-]{1,64}\.){0,8}(?!sig\b)" + SecretKey + @"(?>=(?![=>~]\s|==)[ \t]*|[ \t]{0,64}:[ \t]+|[ \t]{1,64}=(?![=>~]\s|==)[ \t]*(?![^\r\n]*(?:[;,({\[+?|&:][ \t]*\r?$|\s(?:\?\??|=>|:)\s))))(?![ \t]*\r?$|" + Prefix + @"\\*[""'`]|<redacted>|\*{2}|[\[{]|\([ \t]*\r?$|[|>][+\-\d]{0,3}[ \t]*\r?$)" + NoCode
        + "(?:(?<==)[^\\s;]{1,1024}(?=" + CommandNext + ")|" + @"(?:(?!;[ \t]{0,8}[\w .\-]{1,64}=|&[\w.\-]{1,64}=|,[ \t]{0,8}[""']?[\w.\-]{1,64}[""']?[ \t]{0,8}[:=])[^\r\n])+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex LineValue();

    // A whole NAME=value item in quotes (2026-12-31, the last-10 review's #13; docker's -e "NAME=a b", a JSON list's): the quote before the name says where the value ends, but for the next
    // field of a connection string or a query.
    [GeneratedRegex(@"(?<head>(?<!\\)" + OpenMark + SecretKey + @"=)(?!<redacted>|\\*[""'])" + NoCode + @"(?:[^\s;""'\\]{1,1024}(?=" + CommandNext + @")|(?:(?!\k<q>|;[ \t]{0,8}[\w .\-]{1,64}=|&[\w.\-]{1,64}=|,[ \t]{0,8}[\w.\-]{1,64}[ \t]{0,8}=|\\+[nrt])[^\r\n]){1,4096}(?=\k<q>|[;&,\\]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuotedItem();

    // KeyValue for a page's data (2026-12-24): a JSON key whose value opens a list or an object, or is true, false or null, is Fields' (its bracket went
    // before), and so is what the passes before it hid, in whichever quotes (2026-12-27: password: \u0026#39;<redacted>\u0026#39; was hidden twice). HTML's
    // accesskey="n" is a keyboard shortcut, always one character (2026-12-26).
    // A tag's own data-… attribute is Tags' to judge (2026-12-28): data-has-token="true" and data-token="3" hold none.
    private const string DataKey = NameStart + @"(?!data-[\w\-]{1,100}\s*=)(?!accesskey\s*=\s*\\*[""']?[^\s""'\\]\\*[""'\s/>])" + SecretKey + KeySep;

    private const string AnyQuote = @"(?:\\*[""'`]|(?:&|\\+u0026)" + QuoteEntity + ";)";

    [GeneratedRegex("(?<head>" + DataKey + ")" + NotAgain + @"(?!(?<=""\s*:\s*)(?:[\[{]|(?:true|false|null)(?=[\s,\]}]|\z)))" + NoCode + NamedValue, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DataKeyValue();

    // The commands that take a variable's name and its value side by side (2026-12-30, the last-15 review's #31): a Dockerfile's ENV, setx, cmd's
    // set "NAME=a value". SQL's SET PASSWORD FOR is its own.
    [GeneratedRegex(@"(?<head>^[+\-]?[ \t]*(?-i:ENV)[ \t]+" + SecretKey + @"[ \t]+)(?![=\-])[^\r\n]+|(?<head>\bsetx(?:\.exe)?\s+(?:/m\s+)?" + Mark + "?" + SecretKey + Mark + @"?[ \t]+)(?:" + EscapedText + "|" + Value + @")|(?<head>\bset\s+""" + SecretKey + @"=)[^""\r\n]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex VariableCommand();

    // Commands and files that put a secret's name and its value side by side (2026-12-31, the last-10 review's #15).
    [GeneratedRegex(@"(?<head>\baws(?:\.exe)?\s+configure\s+set\s+(?:[\w\-]{1,64}\.){0,3}" + SecretKey + @"\s+|\buser-secrets\s+set\s+" + Mark + @"?(?:[\w\-]{1,64}(?::|__)){0,8}" + SecretKey + Mark
        + @"?\s+|\bgit\s+config\s+(?!--(?:get|unset))(?:--?[\w\-]{1,32}(?:=\S{1,256})?\s+){0,4}(?:[\w\-]{1,64}\.){1,8}" + SecretKey + @"[ \t]+|\b(?:machine\s+\S{1,256}|default)\s+login\s+\S{1,256}\s+(?:account\s+\S{1,256}\s+)?password\s+)(?!-)" + NotHidden + Value
        + @"|(?<head>\bvault(?:\.exe)?\s+login\s+(?:-[\w\-]{1,64}(?:=\S{1,256})?\s+){0,8})(?!-|[\w\-]{1,64}=)(?=[^\s""'\\]{0,256}\d)" + NotHidden + Value
        + @"|(?<head>\b(?:smbclient|rpcclient|smbget)\b(?:(?!\bsmb)(?:" + Argument + @")){0,1000}?\s(?-i:-U)[ \t]*\\*[""']?[^\s%""']{1,256}%)[^\s""'\\]+"
        + @"|(?<head>\b(?:var|const)[ \t]+" + SecretKey + @"[ \t]+[\w.*\[\]]{1,64}[ \t]*=[ \t]*)" + Prefix + Quoted, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SideBySide();

    // The same at a line's start: redis.conf's requirepass, a Dockerfile's ARG, C's #define.
    [GeneratedRegex(@"^(?:(?<head>[+\-]?[ \t]*(?:requirepass|masterauth)[ \t]+)(?:" + Quoted + @"|[^\s""']+)(?=[ \t]*\r?$)|(?<head>[+\-]?[ \t]*(?-i:ARG)[ \t]+" + SecretKey + "=)" + NoCode + @"(?!<redacted>)[^\r\n]+"
        + @"|(?<head>[+\-]?[ \t]*#[ \t]*define[ \t]+" + SecretKey + @"[ \t]+)" + Prefix + Quoted + ")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex SideBySideLine();

    // A builder's or a setter's call (2026-12-31, the last-10 review's #16): .WithPassword("x"), setPassword("x").
    [GeneratedRegex(@"(?<head>\b(?-i:[Ww]ith|[Ss]et)_?(?-i:\w{0,64}?(?:[Pp]assword|[Pp]asswd|[Pp]wd|(?<=[a-z_(])Pw(?=\s*\()|(?<=[Ss]et_?)Pw|[Pp]assphrase|[Ss]ecret|[Aa]pi_?[Kk]ey|[Aa]ccess_?[Kk]ey|[Tt]oken))\s*\(\s*)(?!\\*(?:""""|''))" + Prefix + Quoted + @"(?=\s*\))", RegexOptions.CultureInvariant)]
    private static partial Regex Setter();

    // A call named for the secret alone (2027-01-01, the last-10 review's second series, its #16): .password("x").
    [GeneratedRegex(@"(?<head>\.(?:password|passwd|pwd|passphrase|secret|api_?key|access_?key|token)\s*\(\s*)(?!\\*(?:""""|''))" + Prefix + Quoted + @"(?=\s*\))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamedSetter();

    // A signed address is open to whoever has it (2027-01-01, the last-10 review's second series, its #11): Amazon's and Google's, in HTML and in .NET's JSON
    // too. Only behind a query's own mark: "signature: void Run()" is code.
    [GeneratedRegex(@"(?<head>(?:[?&]|&amp;|\\u0026)(?:X-(?:Amz|Goog)-)?Signature=)(?!<redacted>)[^\s&""'<>`\\#;)\]}]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SignedAddress();

    // Addresses whose path is the key (2026-12-31, the last-10 review's #17): Slack's and Discord's webhooks, a Telegram bot's.
    [GeneratedRegex(@"(?<head>\bhooks\.slack\.com\\?/(?:services|workflows|triggers)\\?/)(?:\\?/|[\w\-]){16,}|(?<head>\bdiscord(?:app)?\.com\\?/api\\?/(?:v\d{1,3}\\?/)?webhooks\\?/\d{5,32}\\?/)[\w\-]{16,}|(?<head>\bapi\.telegram\.org\\?/(?:file\\?/)?bot\d{5,32}:)[\w\-]{16,}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyAddress();

    // XML with the value in an attribute or a child of its own (2026-12-31, the last-10 review's #16): <Password Value="x" />, <AdministratorPassword><Value>x</Value>.
    [GeneratedRegex(@"(?<head><(?:\w{1,64}:)?" + SecretKey + @"\s(?:[^<>""']|""[^""<>]{0,300}""|'[^'<>]{0,300}'){0,300}?\bvalue\s*=\s*" + OpenMark + @")(?!\k<q>|<redacted>)(?:(?!\k<q>)[^\r\n]){1,4096}(?=\k<q>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ValueAttribute();

    [GeneratedRegex(@"(?<head><(?:\w{1,64}:)?" + SecretKey + @"(?:\s[^<>]{0,300})?>\s*<Value>)(?:[^<]|<redacted>){1,4096}(?<tail><\\*/Value>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ValueChild();

    // A call that sets a variable, a header or a parameter by its name: SetEnvironmentVariable("DB_PASSWORD", "x"), Headers.Add("X-Api-Key", "x").
    [GeneratedRegex("(?<head>(?:Add|Set|Append|Header|Variable|setenv|\\bdefine|getenv|environ\\.get|\\benv\\.get|\\bENV\\.fetch|WithValue|WithoutValidation)\\s*\\(\\s*" + OpenMark + "@?" + SecretKey + @"\k<q>\s*,\s*)" + ToItsQuote, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamedCall();

    // YAML's text block, password: | and the deeper lines under it.
    [GeneratedRegex(@"^(?<head>[+\-]?(?<in>[ \t]*)(?:-[ \t]+)?" + Mark + "?" + SecretKey + Mark + @"?:[ \t]*[|>][+\-\d]{0,3}[ \t]*\r?\n[+\-]?\k<in>[ \t]+)[^\r\n]+(?:\r?\n[+\-]?\k<in>[ \t]+[^\r\n]+)*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex YamlBlock();

    // A name and its value as two fields: YAML's - name: DB_PASSWORD over value: x, and JSON's {"name":"DB_PASSWORD","value":"x"}.
    [GeneratedRegex(@"(?<head>\bname:[ \t]*[""']?" + SecretKey + @"[""']?[ \t]*(?:\r?\n[+\-]?[ \t]*|,[ \t]*)value:[ \t]*)(?![\r\n])(?:" + Quoted + @"|(?:[^\r\n,}""\\]|" + InnerMark + ")+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex YamlPair();

    [GeneratedRegex(@"(?<head>(?<!\\)" + OpenMark + @"(?:name|key)\k<q>\s*:\s*\k<q>" + SecretKey + @"\k<q>\s*,\s*\k<q>value\k<q>\s*:\s*)" + ToItsQuote, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JsonPair();

    // A quoted key that says little by itself, "auth": "x", with a value that is no plain word.
    [GeneratedRegex(@"(?<head>(?<!\\)" + OpenMark + @"(?:auth|credentials?|jwt|bearer)\k<q>\s*:\s*)\k<q>" + NoPlainWord + @"(?:(?!\k<q>)\S){1,4096}\k<q>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuotedAuth();

    // A mark inside a bare word or a line's text, not the quote that ends the string around it (2026-12-31: the rest of the JSON went with the value).
    private const string InnerMark = @"\\*""(?![\s,}\]:\\]|\z)|(?>\\+)(?!"")";

    // Markdown: | Password | x |, **Password:** x and **Password**: x; only a word that is no plain one, or a table's own headings would go.
    [GeneratedRegex(@"(?<head>\|[ \t]+[*`]{0,3}" + SecretKey + @"[*`]{0,3}[ \t]+\|[ \t]+[*`]{0,3})" + NoPlainWord + @"(?:[^\s|`""\\]|" + InnerMark + @"){1,256}(?=[*`]{0,3}[ \t]*\|)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TableRow();

    [GeneratedRegex(@"(?<head>\*{2}" + SecretKey + @"(?::\*{2}|\*{2}[ \t]*:)[ \t]*`?)" + NoPlainWord + @"(?:[^\s`""\\]|" + InnerMark + "){1,256}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BoldName();

    // An XML element of a secret key's name: <Password>x</Password> (C5); with attributes, a prefix or CDATA too (2026-12-28, the last-10 review's #17, #23).
    [GeneratedRegex(@"(?<head><(?<tag>(?:\w{1,64}:)?" + SecretKey + @")(?:\s[^<>]{0,1000})?>)(?:<!\[CDATA\[[\s\S]{0,4096}?\]\]>|(?:[^<]|<redacted>)*)(?<tail><\\*/\k<tag>>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex XmlElement();

    // An element named by its attribute, <property name="password">x</property> (a doc comment's <param name="apiKey"> tells of one), and a plist's key over its string (2026-12-30, the last-15 review's #31).
    [GeneratedRegex(@"(?<head><(?!param\s)(?<tag>[\w:.\-]{1,64})\s[^<>]{0,300}?\b(?:name|key)\s*=\s*" + OpenMark + SecretKey + @"\k<q>[^<>]{0,300}>)(?:[^<]|<redacted>){1,4096}(?<tail><\\*/\k<tag>>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamedElement();

    [GeneratedRegex("(?<head><key>" + SecretKey + @"<\\*/key>\s*<string>)(?:[^<]|<redacted>){1,4096}(?<tail><\\*/string>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlistPair();

    // A config's pair (2026-12-28, the last-10 review's #12): <add key="DbPassword" value="x" />.
    [GeneratedRegex(@"(?<head>\b(?:key|name)\s*=\s*" + OpenMark + @"(?:(?!\k<q>)[^<>]){0,64}?(?:(?:" + LongKey + ")" + KeyEnding + @"?|(?<![A-Za-z])pass|(?-i:Pass)|(?<!" + CodeToken + "[_\\-]?|(?-i:" + CamelToken + @"))token)\k<q>\s+value\s*=\s*)" + ToItsQuote, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyTag();

    [GeneratedRegex(@"(?<head>(?<![\w/])/(?:password|pass|pwd|p):)" + NotHidden + "(?:" + EscapedText + "|" + Value + ")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SlashSwitch();

    // SlashSwitch's long names alone (2026-11-23, review #42): Prose drops the short /p:, a build switch, but /password:x, /pass:x and /pwd:x are secrets.
    private const string LongSlashHead = @"(?:(?<![\w/])|" + AfterEscape + ")/(?:password|pass|pwd):";

    [GeneratedRegex("(?<head>" + LongSlashHead + ")" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LongSlashSwitch();

    // A flag of a secret's name with its value after a space or =; - and _ alike (2026-10-23, A3: --api_key=, --client_secret=,
    // --account-key, --access-key and --auth-token passed).
    private const string SecretFlag = @"(?:(?<![\w\-])|" + AfterEscape + ")--?" + FlagName + @"(?:\s+|=)";

    // Since 2026-12-28 (the last-10 review's #14, #17) behind a longer name's start too (--db-password; never --no-password), plink's -pw and keytool's.
    // Since 2026-12-30 a name run together (--adminPassword), --secret-key and its kin, and curl's --oauth2-bearer.
    private const string FlagName = @"(?!no[_\-])(?:(?-i:(?!no[A-Z])[A-Za-z0-9]{1,64}?(?:Password|Passwd|Passphrase|Pwd|Secret|ApiKey|AccessKey|PrivateKey|SecretKey|(?<!" + CamelToken + @")Token))|(?:[A-Za-z0-9]+[_\-]{1,4}){0,4}?(?:oauth2-bearer|(?:secret|encryption|signing|master)[_\-]?key|password|passwd|passphrase|pwd|pass|pw|(?:src|dest)?(?:store|key)pass|secret|(?<!" + CodeToken + @"[_\-]{1,4})token|api[_\-]?key|client[_\-]?secret|account[_\-]?key|access[_\-]?key|private[_\-]?key|shared[_\-]?key"
        + @"|(?:auth|access|refresh|id|bearer|session|sas|api)[_\-]?token))";

    [GeneratedRegex("(?<head>" + SecretFlag + ")(?!-)" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DashFlag();

    [GeneratedRegex(@"(?<head>(?<![\w\-])-[pP]\s+)(?!-)" + NotHidden + "(?:" + EscapedText + "|" + Value + ")", RegexOptions.CultureInvariant)]
    private static partial Regex DashP();

    // -pSecret (mysql's): the rest of the word after a lowercase -p, unless it is a plain lowercase word (-path, -print).
    [GeneratedRegex(@"(?<head>(?<![\w\-])-p)(?![a-z]+(?:\s|$))(?=[^\s\-])" + NotHidden + Bare, RegexOptions.CultureInvariant)]
    private static partial Regex DashPAttached();
}
