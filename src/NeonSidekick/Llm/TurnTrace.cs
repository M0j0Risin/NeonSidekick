using NeonSidekick.Web;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.Llm;

/// <summary>
/// The shape of one turn as its events tell it: how many tools the model called on its own, how
/// many of those answered with an error, whether the turn went on to succeed after the last error,
/// and whether it wrote a skill. Fed one <see cref="TurnEvent"/> at a time by the screen's event
/// loop (<see cref="Observe"/>); read by <c>SkillLearner.ShouldLearn</c> once the turn is over.
/// Only the model's own calls count: an opening pair (<see cref="Assistant.IsOpeningCallId"/> — the
/// clock, the working directory, the memory) is the app's doing and says nothing about the task. An error is a result whose text starts with <c>Error</c> — the
/// app's one convention for a tool's refusal, an unknown tool, unparseable arguments and a throwing
/// tool alike (<see cref="Assistant.InvokeToolAsync"/>). Pure; never touches the console.
/// </summary>
public sealed class TurnTrace
{
    private readonly HashSet<string> _seeded = new(StringComparer.Ordinal);
    private readonly List<string> _loaded = [];
    private readonly List<string> _names = [];

    /// <summary>The prefix every tool error result carries, seeded and model calls alike.</summary>
    public const string ErrorPrefix = "Error";

    /// <summary>The model's own tool calls (seeded pairs excluded).</summary>
    public int ToolCalls { get; private set; }

    /// <summary>Of those, the calls that answered with an error.</summary>
    public int Errors { get; private set; }

    /// <summary>Whether a call succeeded after the last error — the turn found its way past it.</summary>
    public bool Recovered { get; private set; }

    /// <summary>Whether a <c>skill_editor</c> call of the model's own succeeded: the turn kept its own lesson.</summary>
    public bool WroteSkill { get; private set; }

    /// <summary>The skills the model loaded itself, in order, for the log line.</summary>
    public IReadOnlyList<string> LoadedSkills => _loaded;

    private readonly Dictionary<string, int> _errorsAfter = new(StringComparer.Ordinal);

    /// <summary>
    /// Each skill the model loaded, by name, and the error results that came after its first load (2026-10-02, the reflection
    /// audit: a turn's errors before the load say nothing about the skill). What the skill records' <c>used</c> event keeps.
    /// </summary>
    public IReadOnlyDictionary<string, int> ErrorsAfterLoad => _errorsAfter;

    /// <summary>The distinct names of the model's own calls in first-call order (seeded pairs excluded) — the session store's <c>tool_names</c> (2026-09-19).</summary>
    public IReadOnlyList<string> ToolNames => _names;

    private readonly List<WebSource> _sources = [];
    private readonly HashSet<(WebSourceKind, string, string)> _sourceKeys = [];

    /// <summary>
    /// What the turn took from the web (2026-11-15, the web-tools plan's §2, feature idea #27), in first-use order: each page read and file
    /// saved once (a page by <see cref="Web.WebFetcher.PageKey"/>, so <c>…#a</c> and <c>…#b</c> are one; a page and a download of one address
    /// stay two), and one <see cref="WebSourceKind.Search"/> per search that answered, counted, never listed. A URL loses any
    /// <c>user:password@</c>, and a title is one line of at most <see cref="MaxSourceTitleChars"/>, before it is kept.
    /// </summary>
    public IReadOnlyList<WebSource> Sources => _sources;

    /// <summary>The longest source title kept (2026-11-15): a page picks its own, so a very long one can't bloat the store or the export.</summary>
    public const int MaxSourceTitleChars = 200;

    /// <summary>Counts <paramref name="evt"/>; every other event is ignored.</summary>
    public void Observe(TurnEvent evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        switch (evt)
        {
            case TurnEvent.ToolCall call:
                if (Assistant.IsOpeningCallId(call.CallId))
                {
                    _seeded.Add(call.CallId);
                }
                else
                {
                    ToolCalls++;
                    if (!_names.Contains(call.Name, StringComparer.Ordinal))
                    {
                        _names.Add(call.Name);
                    }
                }

                break;

            case TurnEvent.ToolResult result:
                // The loop's own refusal of a copied stub or cut marker (2026-11-10, review P20-1/P22-2) is no lesson: nothing ran. An
                // argument refusal (2026-11-15, #19) is: the model misread the tool, and what it called next is how it recovered.
                if (_seeded.Contains(result.CallId) || (result.GuardRefused && !result.ArgumentError))
                {
                    break;
                }

                bool error = IsError(result.Text);
                if (error)
                {
                    Errors++;
                    Recovered = false;
                    foreach (string loaded in _errorsAfter.Keys.ToList())
                    {
                        _errorsAfter[loaded]++;
                    }
                }
                else
                {
                    if (Errors > 0)
                    {
                        Recovered = true;
                    }

                    if (!result.GuardRefused)
                    {
                        NoteSource(result);
                    }

                    if (string.Equals(result.Name, SkillEditorTool.ToolName, StringComparison.Ordinal))
                    {
                        WroteSkill = true;
                    }
                    else if (string.Equals(result.Name, LoadSkillTool.ToolName, StringComparison.Ordinal) && LoadedName(result.Text) is { } name)
                    {
                        _loaded.Add(name);
                        _errorsAfter.TryAdd(name, 0);
                    }
                }

                break;
        }
    }

    /// <summary>
    /// Folds a finished turn's trace into this one, the running tally across the turns since the
    /// last reflection (the <c>Reflection › Window</c>'s trigger): the calls add up; a turn with
    /// errors brings its own count and its own verdict on recovery (its last error's); a clean turn
    /// with calls after an unrecovered error is the recovery; a written skill sticks; the loaded
    /// names follow in order.
    /// </summary>
    public void Absorb(TurnTrace turn)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ToolCalls += turn.ToolCalls;
        if (turn.Errors > 0)
        {
            Errors += turn.Errors;
            Recovered = turn.Recovered;
        }
        else if (turn.ToolCalls > 0 && Errors > 0)
        {
            Recovered = true;
        }

        WroteSkill |= turn.WroteSkill;
        _loaded.AddRange(turn._loaded);
        foreach (var (name, errors) in turn._errorsAfter)
        {
            _errorsAfter[name] = _errorsAfter.GetValueOrDefault(name) + errors;
        }

        foreach (string name in turn._names)
        {
            if (!_names.Contains(name, StringComparer.Ordinal))
            {
                _names.Add(name);
            }
        }

        Turns++;
    }

    private void NoteSource(TurnEvent.ToolResult result)
    {
        NoteSource(result.Source);
        foreach (var also in result.Source?.Also ?? [])
        {
            NoteSource(also);   // the files a page's visit saved (2026-12-31)
        }
    }

    private void NoteSource(WebSource? found)
    {
        // A search counts by its own source (2026-11-16, the web-tools review's #35): web_search hands one only when it listed results.
        if (found is { Kind: WebSourceKind.Search })
        {
            _sources.Add(new WebSource(WebSourceKind.Search, "", ""));
            return;
        }

        // A page once per address; a download once per address and name (2026-11-16, the web-tools review's #44): one URL saved to two
        // paths is two files.
        if (Kept(found) is { } source
            && _sourceKeys.Add((source.Kind, Web.WebFetcher.PageKey(source.Url), source.Kind == WebSourceKind.Download ? source.Title : "")))
        {
            _sources.Add(source);
        }
    }

    /// <summary>A source as it is kept: its URL without credentials, its title one line and cut; null for none, or one with no URL.</summary>
    public static WebSource? Kept(WebSource? source)
    {
        if (source is null || source.Kind == WebSourceKind.Search || string.IsNullOrWhiteSpace(source.Url))
        {
            return null;
        }

        // No credentials (2026-11-16, the web-tools review's #36: the one rule); an address too long to be a link at all is kept without its
        // query and fragment, where a signed URL's key sits, then cut to the cap (#34, #43).
        string url = Files.SafeText.WithoutUserInfo(source.Url.Trim());

        // A page is the page: its fragment off, as web_fetch's cache keys it (#33), so the line links the page, not the place read.
        if (source.Kind == WebSourceKind.Page)
        {
            url = Web.WebFetcher.PageKey(url);
        }
        if (url.Length > Files.SafeText.MaxWebLinkLength)
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var parsed))
            {
                url = parsed.GetLeftPart(UriPartial.Path);
            }

            url = Files.TextCut.Safe(url, Files.SafeText.MaxWebLinkLength);
        }

        // The raw title cut first, then made one line, so an escape is never split (#141).
        return source with { Url = url, Title = UntrustedText.OneLine(UntrustedText.Cut(source.Title, MaxSourceTitleChars)) };
    }


    /// <summary>How many turns <see cref="Absorb"/> folded in; zero for a single turn's own trace.</summary>
    public int Turns { get; private set; }

    /// <summary>Whether a tool result's text is an error by the app's convention (<c>Error:</c> — every tool sentence and <see cref="Assistant.ToolFailed"/> alike since 2026-09-18).</summary>
    public static bool IsError(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.StartsWith(ErrorPrefix, StringComparison.Ordinal);
    }

    /// <summary>The name a successful <c>load_skill</c> result carries in its opening tag (<c>&lt;skill_content name="…"&gt;</c>); null for any other shape.</summary>
    internal static string? LoadedName(string text)
    {
        const string open = "<skill_content name=\"";
        if (!text.StartsWith(open, StringComparison.Ordinal))
        {
            return null;
        }

        int end = text.IndexOf('"', open.Length);
        return end > open.Length ? text[open.Length..end] : null;
    }

    /// <summary>The figures on one line for the log: <c>7 tool calls, 1 error, recovered, loaded: docker-deploy</c>. Pinned.</summary>
    public override string ToString()
    {
        var parts = new List<string>(4)
        {
            ToolCalls == 1 ? "1 tool call" : ToolCalls.ToString(System.Globalization.CultureInfo.InvariantCulture) + " tool calls",
            Errors == 1 ? "1 error" : Errors.ToString(System.Globalization.CultureInfo.InvariantCulture) + " errors",
        };
        if (Recovered)
        {
            parts.Add("recovered");
        }

        if (WroteSkill)
        {
            parts.Add("wrote a skill");
        }

        if (_loaded.Count > 0)
        {
            parts.Add("loaded: " + string.Join(", ", _loaded));
        }

        if (Turns > 1)
        {
            parts.Add("over " + Turns.ToString(System.Globalization.CultureInfo.InvariantCulture) + " turns");
        }

        return string.Join(", ", parts);
    }
}
