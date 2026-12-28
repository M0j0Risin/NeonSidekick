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
    /// Since 2026-12-28 (the last-10 review's #2, #3, #9-#12, #14-#17, #19-#24) also a longer name (<c>DB_PASSWORD=</c>, <c>GITHUB_TOKEN:</c>,
    /// <c>X-Api-Key:</c>), a value to its own closing quote, an <c>Authorization</c> in quotes, cookies, SQL's <c>IDENTIFIED BY</c> and
    /// <c>PASSWORD '…'</c>, the passwords of curl, sqlcmd, signtool, keytool and java, a flag and its value as two list items, a config's
    /// <c>key</c>/<c>value</c> pair, a URL's password with an <c>@</c> or a slash in it, keys known by their shape and a private key cut in two.
    /// </summary>
    public static string Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return text;
        }

        string result = Shared(text);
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
        string result = Pem().Replace(text, Placeholder);
        result = KeyTails(CutPem().Replace(result, Placeholder));
        result = Jwt().Replace(result, Placeholder);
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
        result = Signtool().Replace(result, AfterHead);
        result = Sqlcmd().Replace(result, AfterHead);
        result = Curl().Replace(result, AfterHead);
        result = JavaProperty().Replace(result, AfterHead);
        result = ListedFlag().Replace(result, InQuotes);
        result = SqlPassword().Replace(result, AfterHead);
        result = SqlBarePassword().Replace(result, AfterHead);
        result = Assignment().Replace(result, AfterHead);
        result = XmlElement().Replace(result, m => m.Groups["head"].Value + Placeholder + m.Groups["tail"].Value);
        return KeyTag().Replace(result, InQuotes);
    }

    private static string AfterHead(Match found) => found.Groups["head"].Value + Placeholder;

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

        string result = Shared(text);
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
        string result = Fields(Tags(Unescaped(EscapedValues(EntityFields(text)))));
        result = TextUrl().Replace(result, m => TextQueryField().Replace(m.Value, Query));
        return Prose(EscapedQuotes(result), DataKeyValue());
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
    /// <c>x</c> stood right behind the mark, and the JSON around it was broken. The quotes stay.
    /// </summary>
    private static string EscapedQuotes(string text)
    {
        StringBuilder? shown = null;
        int copied = 0;
        int at = 0;
        while (EscapedQuoted().Match(text, at) is { Success: true } found)
        {
            string quote = found.Groups["quote"].Value;
            int from = found.Index + found.Length;
            at = quote[^1] == '"' ? TextEnd(text, from, quote.Length - 1) : EscapedSingleEnd(text, from, quote.Length - 1);
            shown ??= new StringBuilder(text.Length);
            shown.Append(text, copied, from - copied).Append(Placeholder).Append(quote);
            copied = at;
        }

        return shown is null ? text : shown.Append(text, copied, text.Length - copied).ToString();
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
    private static string Unescaped(string text) => !text.Contains("\\u00", StringComparison.Ordinal) ? text : EscapedMark().Replace(text, m =>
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
    });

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

    /// <summary>A web address as it may be shown: its password hidden, and the value of every query field of a secret's name.</summary>
    public static string Address(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return QueryField().Replace(Url(url), Query);
    }

    private static bool SoundsSecret(string name) => IsSecretName(HarmlessWords().Replace(name, ""));

    [GeneratedRegex(@"pass|pwd|secret|token|key|credential|auth|cert|private", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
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
        + "|" + SigntoolHead + "|" + SqlcmdHead + "|" + IdentifiedBy + @")(?<quote>\\{1,255}[""'])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EscapedQuoted();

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
    [GeneratedRegex(@"(?<head>[a-z][a-z0-9+.\-]{0,30}://(?!\[)[^:/@\s]{0,256}:)(?:[^\s/""'<>]{1,4096}@|(?!/|(?:\d+|port|\$\w{1,64}|%\w{1,64}%|\$?\{{1,2}[^{}\s]{0,100}\}{1,2})/)[^\s@""'<>]{1,4096}@|[^@\s/]{1,4096}@)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlCredentials();

    // Right after an escape a string is written with (2026-12-27, the last-10 review's #15): the n of \n, the 6 of \u0026 are no letters of the word behind them.
    private const string AfterEscape = @"(?<=\\[nrt])|(?<=\\u00[0-9a-f]{2})";

    // Where a name starts: at a word's start, right after an escape, or behind a diff's mark at a line's start, a string's first line too
    // (2026-12-28, the last-10 review's #3).
    private const string NameStart = @"(?:(?<![\w\-$/])|(?<=(?:\A|\n|\\n|"")[+\-])|" + AfterEscape + ")";

    // A text in quotes, a \" and a doubled quote stepped over (2026-12-28, the last-10 review's #9, #19); with no quote behind such a one, to the first.
    // A \" is the value's own last backslash and its end when the next quote opens another value, behind a = a : or a flag (2026-12-28, the review of
    // the fixes: Password="abc\";Pwd="x" was read as one, and x was shown).
    private const string SingleQuoted = @"(?:'(?:[^'\\]|\\(?!'[;,)\s&|][^'\\]{0,300}'(?<=(?:[=:]|\s--?[\w\-]{1,64})\s{0,8}'))[\s\S]|'')*'(?!')|'[^']*')";
    private const string Quoted = @"(?:""(?:[^""\\]|\\(?!""[;,)\s&|][^""\\]{0,300}""(?<=(?:[=:]|\s--?[\w\-]{1,64})\s{0,8}""))[\s\S]|"""")*""(?!"")|""[^""]*""|" + SingleQuoted + ")";

    // A quoted or bare value, the shape every rule below hides; SQL's N'x' and E'x' whole.
    private const string Value = "(?:[NE]?" + Quoted + @"|[^\s""';,&]+)";

    // A block's END is looked for up to the next BEGIN: a text of nothing but BEGINs was read to its end from each.
    [GeneratedRegex(@"-----BEGIN [A-Z0-9 ]{1,64}-----(?:(?!-----BEGIN)[\s\S])*?-----END [A-Z0-9 ]{1,64}-----", RegexOptions.CultureInvariant)]
    private static partial Regex Pem();

    // A private key with no END (2026-12-28, the last-10 review's #24): its own lines alone, header lines, a diff's marks and an indent too. KeyTails has
    // the other end.
    [GeneratedRegex(@"-----BEGIN [A-Z0-9 ]{0,64}PRIVATE KEY-----(?:(?:\\r)?(?:\\n|\r?\n)[+\-]?[ \t]{0,64}(?:[A-Za-z0-9+/=]{16,}|[\w\-]{1,40}: [^\r\n]{0,200}|(?=\r?\n)))*", RegexOptions.CultureInvariant)]
    private static partial Regex CutPem();

    [GeneratedRegex("-----END [A-Z0-9 ]{0,64}PRIVATE KEY-----", RegexOptions.CultureInvariant)]
    private static partial Regex PemEnd();

    // Keys known by their shape (moved from ProjectSecrets on 2026-12-28, the last-10 review's #20), a URL's user part too. sk- wants a digit or 20 letters
    // in a row: sk-spinner-fading-circle-container is a page's class.
    [GeneratedRegex(@"(?:\b|" + AfterEscape + @")(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|sk-(?=[A-Za-z_\-]{0,200}(?:\d|(?<=[A-Za-z]{20})))[A-Za-z0-9_\-]{20,}|AKIA[0-9A-Z]{16}|xox[bpas]-[A-Za-z0-9\-]{10,})", RegexOptions.CultureInvariant)]
    private static partial Regex BareKey();

    [GeneratedRegex(@"(?:\b|" + AfterEscape + @")eyJ[A-Za-z0-9_\-]{4,}\.[A-Za-z0-9_\-]{4,}\.[A-Za-z0-9_\-]+", RegexOptions.CultureInvariant)]
    private static partial Regex Jwt();

    // The key and its value may stand in quotes (2026-12-28, the last-10 review's #10). With a scheme this doesn't know the value goes only when it is one
    // word of 16 characters or more with a digit: "Authorization: required for every request" is prose.
    [GeneratedRegex(@"(?<head>(?:\b|" + AfterEscape + @")Authorization\\*[""']?\]?\s*[:=]\s*\\*[""']?(?:(?:Bearer|Basic|Digest|Negotiate|NTLM|token|ApiKey|AWS4-HMAC-SHA256)\s+"
        + @"|(?=[^\s""',;\\\d]{0,512}\d)(?=[^\s""',;\\]{16,4096}(?:\\*[""']|\\+[nr]|\s*(?:[\r\n]|\z)))))(?:[^\s""',;\\]|(?>\\+)/)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Authorization();

    // A cookie header, or a script's, to its line's end or closing quote (2026-12-28, the last-10 review's #15); only with a name=, or it is prose.
    [GeneratedRegex(@"(?<head>(?:\b|" + AfterEscape + @")(?:Set-)?Cookie\\*[""']?\s*[:=]\s*\\*[""']?)(?=[\w\-.]{1,256}=)(?:[^""'\r\n\\]|(?>\\+)(?![nr""']))+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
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
    // its own command's end outside quotes (the review of the fixes: sqlcmd … | Select-Object -Property x lost its word).
    private const string Argument = @"""[^""\r\n]{0,1000}""|'[^'\r\n]{0,1000}'|[^\r\n|;&""']";

    private const string SigntoolHead = @"\bsigntool(?:\.exe)?\b(?:(?!\bsigntool\b)(?:" + Argument + @")){0,1000}?\s/p[ \t]+";

    [GeneratedRegex("(?<head>" + SigntoolHead + ")" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Signtool();

    private const string SqlcmdHead = @"\b(?:sqlcmd|bcp)(?:\.exe)?\b(?:(?!\b(?:sqlcmd|bcp)\b)(?:" + Argument + @")){0,1000}?\s(?-i:-P)[ \t]*";

    [GeneratedRegex("(?<head>" + SqlcmdHead + ")(?!-)" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sqlcmd();

    // Behind other short flags too, as scripts write it: curl -su bob:x.
    private const string CurlUser = @"\bcurl(?:\.exe)?\b(?:(?!\bcurl\b)(?:" + Argument + @")){0,1000}?\s(?:-u|-[A-Za-z#]{1,10}u(?=[ \t])|--user|--proxy-user)[ \t=]*";

    [GeneratedRegex("(?<head>" + CurlUser + @"(?<q>\\{0,255}[""'])[^:""'\r\n]{0,256}:)(?:(?!\k<q>)[^\r\n]){1,1024}|(?<head>" + CurlUser + @"[^\s:""'\\]{0,256}:)[^\s""'\\]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Curl();

    // java's -Djavax.net.ssl.keyStorePassword=x.
    [GeneratedRegex(@"(?<head>(?<![\w\-])-D[\w.\-]{0,64}(?:password|secret)=)" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JavaProperty();

    // To the quote it began with; a \" inside a plain one is stepped over.
    private const string ToItsQuote = @"\k<q>(?:(?!\k<q>)(?:\\\\|\\[""']|[\s\S])){0,4096}?\k<q>";

    // A flag and its value as two items of a list (2026-12-28, the last-10 review's #21): "args": ["--api-key", "x"].
    [GeneratedRegex(@"(?<head>(?<!\\)(?<q>\\{0,255}[""'])--?" + FlagName + @"\k<q>\s*,\s*)(?!\k<q>--)" + ToItsQuote, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ListedFlag();

    // SQL (2026-12-28, the last-10 review's #19). A blank or a ( before the quote: a script's a === 'password' || b === 'x' holds none. Bare only behind
    // CREATE USER or ALTER USER ("patterns identified by the reviewer").
    private const string IdentifiedBy = @"\bIDENTIFIED\s+(?:WITH\s+\S{1,128}\s+)?BY\s+(?:(?:PASSWORD|VALUES)\s+)?";

    [GeneratedRegex("(?<head>" + IdentifiedBy + ")[NE]?" + Quoted + @"|(?<head>\bPASSWORD(?:\s+|\s*\(\s*))[NE]?" + SingleQuoted, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlPassword();

    [GeneratedRegex(@"(?<head>\b(?:CREATE|ALTER)\s+USER\b[^;]{0,300}?" + IdentifiedBy + @")(?!<)[^\s;""'\\]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlBarePassword();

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

    [GeneratedRegex(@"(?<head>PSCredential\s*\(\s*(?:""[^""]*""|'[^']*'|\$[\w:]+)\s*,\s*)[^)]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PsCredential();

    // pass is one only as the name's last word (2026-12-28, the last-10 review's #22): $pass, $dbPass, $env:DB_PASS; not $passed, $passCount, $bypass.
    private const string SecretVariable = @"\$[\w:]{0,128}(?:(?:password|passwd|pwd|passphrase|secret|token|apikey|api_key|access_?key|account_?key|private_?key)\w{0,64}|(?:(?<=[$:_])pass|(?-i:Pass)))\s*=\s*";

    [GeneratedRegex("(?<head>" + SecretVariable + ")" + Quoted, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Assignment();

    // The key names that carry a secret: the password's spellings, secrets and keys, and the tokens (2026-10-23, C5).
    private const string LongKey = @"password|passwd|pwd|passphrase|secret|client[_\-]?secret|api[_\-]?key|access[_\-]?key|account[_\-]?key|shared[_\-]?access[_\-]?key|private[_\-]?key|secret[_\-]?access[_\-]?key|sig";

    // A token of a tokenizer's, a price's or a list's, no secret (2026-12-28): eos_token, max_token, cost_per_token, next_page_token.
    private const string PlainToken = @"(?<![A-Za-z0-9])(?:page|next|eos|bos|pad|unk|cls|sep|mask|end|stop|start|special|max|min|num|per|total|image|audio|video|input|output|prompt|completion|cached|reasoning)";

    // A bare token only before = ("Elevated Token: Yes" is a Security event's own words). Since 2026-12-28 (the last-10 review's #3) also at the end of a
    // longer name, as .env files and headers write one: DB_PASSWORD, GITHUB_TOKEN (never PlainToken's), X-Api-Key; pass there only in capitals, DB_PASS
    // ("first-pass: 3" is a count).
    private const string SecretKey = "(?:" + LongKey + @"|pass|PGPASSWORD|token(?=[""']?\s*=)|(?:access|auth|refresh|id|bearer|session|sas|api)[_\-]?token"
        + @"|(?:[A-Za-z0-9]+[_\-]){1,8}?(?:" + LongKey + @"|(?<!" + PlainToken + @"[_\-])token|(?-i:PASS)))";

    // A key, perhaps in quotes (JSON's "password": "x"), then = or :, then its value (C5: the quote after the key missed the rule). One already hidden
    // keeps its quotes, and its list's brackets (2026-12-24: Data's fields go first).
    [GeneratedRegex("(?<head>" + NameStart + SecretKey + @"[""']?\s*[=:]\s*)(?![\[\s]*""<redacted>"")" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyValue();

    // KeyValue for a page's data (2026-12-24): a JSON key whose value opens a list or an object, or is true, false or null, is Fields' (its bracket went
    // before), and so is what the passes before it hid, in whichever quotes (2026-12-27: password: \u0026#39;<redacted>\u0026#39; was hidden twice). HTML's
    // accesskey="n" is a keyboard shortcut, always one character (2026-12-26). A bare value leaves the backslashes of the quote that ends it.
    // A tag's own data-… attribute is Tags' to judge (2026-12-28): data-has-token="true" and data-token="3" hold none.
    private const string DataKey = NameStart + @"(?!data-[\w\-]{1,100}\s*=)(?!accesskey\s*=\s*\\*[""']?[^\s""'\\]\\*[""'\s/>])" + SecretKey + @"[""']?\s*[=:]\s*";

    private const string AnyQuote = @"(?:\\*[""']|(?:&|\\+u0026)" + QuoteEntity + ";)";

    [GeneratedRegex("(?<head>" + DataKey + @")(?![\[\s]*" + AnyQuote + "<redacted>" + AnyQuote + @")(?!(?<=""\s*:\s*)(?:[\[{]|(?:true|false|null)(?=[\s,\]}]|\z)))"
        + "(?:[NE]?" + Quoted + @"|(?:[^\s""';,&\\]|(?>\\+)(?![""']))+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DataKeyValue();

    // An XML element of a secret key's name: <Password>x</Password> (C5); with attributes, a prefix or CDATA too (2026-12-28, the last-10 review's #17, #23).
    [GeneratedRegex(@"(?<head><(?<tag>(?:\w{1,64}:)?" + SecretKey + @")(?:\s[^<>]{0,1000})?>)(?:<!\[CDATA\[[\s\S]{0,4096}?\]\]>|(?:[^<]|<redacted>)*)(?<tail><\\*/\k<tag>>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex XmlElement();

    // A config's pair (2026-12-28, the last-10 review's #12): <add key="DbPassword" value="x" />.
    [GeneratedRegex(@"(?<head>\bkey\s*=\s*(?<q>\\{0,255}[""'])(?:(?!\k<q>)[^<>]){0,64}?(?:" + LongKey + @"|(?<![A-Za-z])pass|(?-i:Pass)|(?<!" + PlainToken + @"[_\-]?)token)\k<q>\s+value\s*=\s*)" + ToItsQuote, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyTag();

    [GeneratedRegex(@"(?<head>(?<![\w/])/(?:password|pass|pwd|p):)" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SlashSwitch();

    // SlashSwitch's long names alone (2026-11-23, review #42): Prose drops the short /p:, a build switch, but /password:x, /pass:x and /pwd:x are secrets.
    private const string LongSlashHead = @"(?:(?<![\w/])|" + AfterEscape + ")/(?:password|pass|pwd):";

    [GeneratedRegex("(?<head>" + LongSlashHead + ")" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LongSlashSwitch();

    // A flag of a secret's name with its value after a space or =; - and _ alike (2026-10-23, A3: --api_key=, --client_secret=,
    // --account-key, --access-key and --auth-token passed).
    private const string SecretFlag = @"(?:(?<![\w\-])|" + AfterEscape + ")--?" + FlagName + @"(?:\s+|=)";

    // Since 2026-12-28 (the last-10 review's #14, #17) behind a longer name's start too (--db-password; never --no-password), plink's -pw and keytool's.
    private const string FlagName = @"(?!no[_\-])(?:[A-Za-z0-9]+[_\-]){0,4}?(?:password|passwd|passphrase|pwd|pass|pw|(?:src|dest)?(?:store|key)pass|secret|(?<!" + PlainToken + @"[_\-])token|api[_\-]?key|client[_\-]?secret|account[_\-]?key|access[_\-]?key|private[_\-]?key|shared[_\-]?key"
        + @"|(?:auth|access|refresh|id|bearer|session|sas|api)[_\-]?token)";

    [GeneratedRegex("(?<head>" + SecretFlag + ")(?!-)" + NotHidden + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DashFlag();

    [GeneratedRegex(@"(?<head>(?<![\w\-])-[pP]\s+)(?!-)" + Value, RegexOptions.CultureInvariant)]
    private static partial Regex DashP();

    // -pSecret (mysql's): the rest of the word after a lowercase -p, unless it is a plain lowercase word (-path, -print).
    [GeneratedRegex(@"(?<head>(?<![\w\-])-p)(?![a-z]+(?:\s|$))(?=[^\s\-])[^\s""';,&]+", RegexOptions.CultureInvariant)]
    private static partial Regex DashPAttached();
}
