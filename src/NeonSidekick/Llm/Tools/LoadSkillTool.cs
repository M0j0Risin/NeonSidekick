using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Skills;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>load_skill(name [, file])</c>: the second and third tiers of the Agent Skills disclosure.
/// With a name alone, the skill's full instructions — the SKILL.md body, frontmatter stripped,
/// wrapped in a tag that names it, with the folder and its bundled files listed
/// (<see cref="SkillText.Content"/>). With <c>file</c>, one bundled text file. The catalog in the
/// system prompt (<see cref="SkillsPrompt"/>) is what makes the model call it; the schema's
/// <c>enum</c> of names is rebuilt when the catalog's set changes, so the model cannot ask for a
/// skill that is not there — the specification's tip. Offered only while at least one skill is
/// installed (<c>ChatScreen.PrepareTurn</c>). A quiet tool: the transcript shows <see cref="Note"/>.
/// <para>With <c>only</c> (2026-10-04, the user's ask: <c>Botchat limited skills</c>) it serves those skills alone: the schema's
/// <c>enum</c>, the lookup and the unknown-name answer all leave the rest of the catalog out, so another skill is unknown. It
/// replaced the <c>preloaded</c> set of 2026-09-30, whose skills answered "already loaded" — the preloading went that day.</para>
/// </summary>
public sealed class LoadSkillTool : AIFunction
{
    public const string ToolName = "load_skill";
    public const string NameArgument = "name";
    public const string FileArgument = "file";

    /// <summary>
    /// The tool's name and parameter names (2026-09-30, code review): what a call to it written as text is caught by where no
    /// instance is at hand — the <c>/botchat</c> picture writer's last round, a bot not offered it (<see cref="Assistant.WrittenCallsTakenOut"/>).
    /// </summary>
    public static readonly (string Name, IReadOnlyList<string> Parameters) WrittenForm = (ToolName, [NameArgument, FileArgument]);

    private readonly SkillCatalog _catalog;
    private readonly HashSet<string>? _only;
    private readonly Action<Skill>? _used;
    private JsonElement _schema;
    private int _schemaVersion = -1;

    /// <param name="catalog">The skills it loads.</param>
    /// <param name="only">The skills it serves (any case), the rest of the catalog left out; null, every skill.</param>
    /// <param name="used">Told each skill whose instructions it served (2026-09-30, the skill records' last use, <see cref="SkillRecords.Used"/>); a bundled file read is not a use.</param>
    public LoadSkillTool(SkillCatalog catalog, IReadOnlyCollection<string>? only = null, Action<Skill>? used = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _used = used;
        _only = only is null ? null : new HashSet<string>(only, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The catalog's skills it serves, in the catalog's order: none of a root the live roots no longer read (2026-10-13, <c>Global skills</c>
    /// switched off mid-reply, before the next turn's scan drops them), so neither a load nor the unknown-name list offers one.
    /// </summary>
    private IEnumerable<Skill> Offered
    {
        get
        {
            var roots = _catalog.Roots;
            return _catalog.Skills.Where(s => roots.Reads(s.Scope) && (_only is null || _only.Contains(s.Name)));
        }
    }

    public override string Name => ToolName;

    public override string Description =>
        "Loads a skill's full instructions by name — the skills are listed in the system prompt with what each is for; call this before doing a task one covers. " +
        "With file, reads one of the text files bundled with the skill (a path from the list the instructions came with, relative to the skill's folder).";

    /// <summary>The schema with the offered names as the <c>enum</c> of <c>name</c>; rebuilt when the catalog's set changed.</summary>
    public override JsonElement JsonSchema
    {
        get
        {
            int version = _catalog.Version;
            if (version != _schemaVersion)
            {
                _schema = Schema(Offered.Select(s => s.Name).ToList());
                _schemaVersion = version;
            }

            return _schema;
        }
    }

    /// <summary>The schema for <paramref name="names"/>. Pure; pinned by the tests.</summary>
    public static JsonElement Schema(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        string list = string.Join(", ", names.Select(n => "\"" + JsonEncodedText.Encode(n).ToString() + "\""));
        return ToolSchema.Parse(
            $$"""
            {
              "type": "object",
              "properties": {
                "name": { "type": "string", "enum": [{{list}}], "description": "The skill to load, exactly as listed." },
                "file": { "type": "string", "description": "A file bundled with the skill to read instead of its instructions, relative to the skill's folder (references/guide.md). Leave it out for the instructions." }
              },
              "required": ["name"]
            }
            """);
    }

    /// <summary>The result for <paramref name="name"/> (and <paramref name="file"/>): the content, a file, or an <c>Error:</c> sentence.</summary>
    public string Describe(string name, string? file)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return SkillText.NoName;
        }

        var skill = _catalog.Find(name);
        if (skill is null && MentionName.Without(name, '#') is { } bare)
        {
            // Passed with its mention sign (2026-12-29): taken off here, so a repo's skill not offered still answers in its own words below.
            name = bare;
            skill = _catalog.Find(name);
        }

        if (skill is null || (_only is not null && !_only.Contains(skill.Name)) || !_catalog.Roots.Reads(skill.Scope))
        {
            // A repo's skill listed but not offered (2026-11-23): said in its own words, never read, never "no such skill".
            if (skill is null && _only is null && _catalog.FindPending(name) is { } pending)
            {
                return SkillText.ProjectNotOffered(pending.Skill.Name, pending.Reason);
            }

            return SkillText.Unknown(name, Offered.Select(s => s.Name).ToList());
        }

        // Trust was judged at the turn's scan; a project skill's files are hashed again before anything is handed over (a pull mid-turn).
        if (!_catalog.StillTrusted(skill))
        {
            return SkillText.ProjectChanged(skill.Name);
        }

        if (!string.IsNullOrWhiteSpace(file))
        {
            string relative = file.Trim();
            var read = SkillCatalog.ReadResource(skill, relative);
            return read.Outcome == SkillCatalog.ReadOutcome.Ok ? SkillText.File(skill.Name, relative, read.Text, read.Truncated) : SkillText.ReadError(skill, relative, read);
        }

        var body = SkillCatalog.ReadBody(skill);
        if (body.Outcome != SkillCatalog.ReadOutcome.Ok)
        {
            return SkillText.ReadError(skill, null, body);
        }

        var resources = SkillCatalog.Resources(skill, out bool more);
        _used?.Invoke(skill);
        return SkillText.Content(skill.Name, body.Text, skill.Directory, resources, more, body.Truncated, project: skill.Scope == SkillScope.Project);
    }

    /// <summary>
    /// The transcript's one dim line for a result: <c>loaded skill 'x' (1,234 characters)</c>,
    /// <c>read references/a.md of skill 'x'</c>, or the error sentence as it is. Pinned.
    /// </summary>
    public static string Note(string result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return Loaded(result) switch
        {
            { Path: null } loaded => $"loaded skill '{loaded.Skill}' ({result.Length.ToString("N0", CultureInfo.InvariantCulture)} characters)",
            { } read => $"read {read.Path} of skill '{read.Skill}'",
            null => result,
        };
    }

    private const string ContentOpen = "<skill_content name=\"";
    private const string FileOpen = "<skill_file skill=\"";

    /// <summary>
    /// The skill and the file a successful result holds (2026-12-02, the user's ask: <c>/usage</c> › Context shows only what's loaded):
    /// <c>(name, null)</c> for its instructions (<c>&lt;skill_content name="…"&gt;</c>), <c>(name, path)</c> for a bundled file
    /// (<c>&lt;skill_file skill="…" path="…"&gt;</c>), null for any other text, a pruned stub or an error. Pure.
    /// </summary>
    public static (string Skill, string? Path)? Loaded(string result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.StartsWith(ContentOpen, StringComparison.Ordinal))
        {
            return (Attribute(result, ContentOpen.Length), null);
        }

        if (result.StartsWith(FileOpen, StringComparison.Ordinal))
        {
            const string path = "\" path=\"";
            int at = result.IndexOf(path, StringComparison.Ordinal);
            return (Attribute(result, FileOpen.Length), at < 0 ? "" : Attribute(result, at + path.Length));
        }

        return null;
    }

    private static string Attribute(string text, int from)
    {
        int end = text.IndexOf('"', from);
        return end < 0 ? text[from..] : text[from..end];
    }

    protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return new ValueTask<object?>(Describe(ToolArguments.ReadString(arguments, NameArgument), ToolArguments.ReadString(arguments, FileArgument)));
    }
}
