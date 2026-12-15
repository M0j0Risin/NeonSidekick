using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using NeonSidekick.CustomCommands;
using NeonSidekick.Skills;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>command_editor(action, …)</c> (2026-12-13, the user's idea and picks): the model writes the user's custom commands — a new one, a new
/// description or body, part of the body, the arguments, or one made from a skill — under the profile's <c>commands</c> folder by default, or
/// the global one when asked, never a project's or another program's. Structured fields, never a raw file, as <see cref="SkillEditorTool"/>:
/// the app writes the frontmatter (<see cref="CustomCommandEditor"/>, whose checks it keeps: a built-in word, a bad or taken name and a link are
/// refused, nothing is overwritten). <b>Every write asks</b> Keep · View · Discard through <c>confirm</c> (no session allow, no setting to skip
/// it); with no pane to ask on the tool is never built. Each write's answer ends with the body checked against the arguments (the mapping
/// report), so the model can fix the mapping before it's done. Quiet: the transcript shows the answer's first line alone (<see cref="Note"/>).
/// </summary>
public sealed partial class CommandEditorTool : AIFunction, IRefusesPrunedStubs
{
    public const string ToolName = "command_editor";
    public const string ActionArgument = "action";
    public const string ScopeArgument = "scope";
    public const string NameArgument = "name";
    public const string DescriptionArgument = "description";
    public const string BodyArgument = "body";
    public const string ArgumentsArgument = "arguments";
    public const string OldTextArgument = "old_text";
    public const string NewTextArgument = "new_text";
    public const string ReplaceAllArgument = "replace_all";
    public const string SkillArgument = "skill";
    public const string SummaryArgument = "summary";

    public const string ListAction = "list";
    public const string ReadAction = "read";
    public const string CreateAction = "create";
    public const string UpdateAction = "update";
    public const string EditBodyAction = "edit_body";
    public const string SetArgumentsAction = "set_arguments";
    public const string FromSkillAction = "from_skill";

    /// <inheritdoc/>
    public IReadOnlyCollection<string> StubArguments { get; } = [BodyArgument, NewTextArgument];

    private const string Properties =
        """
            "action": { "type": "string", "enum": ["list", "read", "create", "update", "edit_body", "set_arguments", "from_skill"], "description": "list names the user's commands; read shows one whole; create writes a new one; update replaces its description, body or both; edit_body replaces old_text with new_text in its body; set_arguments sets its arguments (both frontmatter keys, so they always match); from_skill makes a command from a skill, the skill kept. Every write asks the user first." },
            "name": { "type": "string", "description": "The command's name without the slash: lowercase letters, digits and hyphens, a colon for a subfolder (frontend:component). For from_skill, the new command's name (default: the skill's)." },
            "description": { "type": "string", "description": "create / update: one line on what the command does, shown in /help and as you type." },
            "body": { "type": "string", "description": "create / update: the prompt the command sends, in Markdown. $name is a declared argument's word; $ARGUMENTS is everything typed; $0, $1 … single words." },
            "arguments": { "type": "array", "items": { "type": "object", "properties": { "name": { "type": "string" }, "required": { "type": "boolean" }, "type": { "type": "string", "enum": ["open", "numeric", "quoted"] } }, "required": ["name"] }, "description": "create / set_arguments: the arguments in order, each a name (letters, digits, _), required or not, and a type: open (a word, the default), numeric (a number) or quoted (several words in quotes)." },
            "old_text": { "type": "string", "description": "edit_body: the text to replace, copied exactly from the body as read shows it; it must occur once unless replace_all is true." },
            "new_text": { "type": "string", "description": "edit_body: the text to put in its place. Empty removes old_text." },
            "replace_all": { "type": "boolean", "description": "edit_body: true replaces every occurrence of old_text. Default false." },
            "skill": { "type": "string", "description": "from_skill: the skill's name, as the skills list shows it." },
            "summary": { "type": "string", "description": "Every write: one or two sentences on what you changed and why, shown to the user when they're asked. Optional." },
        """;

    private static readonly JsonElement Schema = ToolSchema.Parse(
        "{ \"type\": \"object\", \"properties\": {" + Properties +
        """
            "scope": { "type": "string", "enum": ["profile", "global"], "description": "create / from_skill: profile (the default) keeps the command for this profile; global for every profile. The other actions change the command where it is." }
          },
          "required": ["action"]
        }
        """);

    // Global commands off (2026-12-13, skill_editor's pick by GlobalOn): the scope enum is the profile alone.
    private static readonly JsonElement ProfileSchema = ToolSchema.Parse(
        "{ \"type\": \"object\", \"properties\": {" + Properties +
        """
            "scope": { "type": "string", "enum": ["profile"], "description": "create / from_skill: profile, this profile's commands. The other actions change the command where it is." }
          },
          "required": ["action"]
        }
        """);

    private readonly Func<CustomCommandRoots> _roots;
    private readonly Func<CustomCommandScan> _scan;
    private readonly Func<CommandProposal, CancellationToken, Task<bool>> _confirm;
    private readonly Func<SkillCatalog>? _skills;
    private readonly Action? _written;

    /// <param name="roots">Read per call: the profile's folder moves with a profile switch, and <c>Global commands</c> may flip.</param>
    /// <param name="scan">Read per call: the commands as the catalog reads them now (the two folders, the profile's winning a name).</param>
    /// <param name="confirm">The ask before every write (Keep · View · Discard): true writes, false writes nothing.</param>
    /// <param name="skills">The skill catalog, for <c>from_skill</c>; null answers it as no skill.</param>
    /// <param name="written">Told after every write that kept, so the host reads the commands again (completion, <c>/help</c>, <c>/commands</c>).</param>
    public CommandEditorTool(Func<CustomCommandRoots> roots, Func<CustomCommandScan> scan, Func<CommandProposal, CancellationToken, Task<bool>> confirm,
        Func<SkillCatalog>? skills = null, Action? written = null)
    {
        _roots = roots ?? throw new ArgumentNullException(nameof(roots));
        _scan = scan ?? throw new ArgumentNullException(nameof(scan));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        _skills = skills;
        _written = written;
    }

    public override string Name => ToolName;

    public override string Description =>
        "Writes the user's own slash commands: Markdown prompts they run as /name, kept in their commands folder. Use it when the user asks for a " +
        "command, or to improve one: read it first, keep its body's $name placeholders and its declared arguments in step, and suggest arguments " +
        "the body needs. Every write asks the user to keep or discard it; a discard is final for that change. Never deletes anything.";

    public override JsonElement JsonSchema => _roots().GlobalOn ? Schema : ProfileSchema;

    /// <summary>The transcript's line for a result (2026-12-13): its first line, the header every answer leads with.</summary>
    public static string Note(string result)
    {
        ArgumentNullException.ThrowIfNull(result);
        int cut = result.IndexOf('\n', StringComparison.Ordinal);
        return cut < 0 ? result : result[..cut];
    }

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string action = ToolArguments.ReadString(arguments, ActionArgument).Trim().ToLowerInvariant();
        string summary = ToolArguments.ReadString(arguments, SummaryArgument).Trim();
        switch (action)
        {
            case ListAction:
                return List();
            case ReadAction:
                return Read(ToolArguments.ReadName(arguments, NameArgument));
            case CreateAction when !ToolArguments.Has(arguments, BodyArgument):
                return CustomCommandText.ToolMissingArgument(CreateAction, BodyArgument);
            case EditBodyAction when !ToolArguments.Has(arguments, NewTextArgument):
                return CustomCommandText.ToolMissingArgument(EditBodyAction, NewTextArgument);
            case EditBodyAction when !ToolArguments.Has(arguments, OldTextArgument):
                return CustomCommandText.ToolMissingArgument(EditBodyAction, OldTextArgument);
            case UpdateAction when !ToolArguments.Has(arguments, BodyArgument) && !ToolArguments.Has(arguments, DescriptionArgument):
                return CustomCommandText.ToolUpdateNeedsText;
            case SetArgumentsAction when !ToolArguments.Has(arguments, ArgumentsArgument):
                return CustomCommandText.ToolMissingArgument(SetArgumentsAction, ArgumentsArgument);
            // A pruned stub copied back from the history is no text (the skill editor's rule, 2026-10-17).
            case CreateAction or UpdateAction when WriteFileTool.StubSent(arguments, BodyArgument) is { } stub:
                return stub;
            case EditBodyAction when WriteFileTool.StubSent(arguments, NewTextArgument) is { } stub:
                return stub;
            case CreateAction:
            {
                IReadOnlyList<CommandArgument>? list = null;
                if (ToolArguments.Has(arguments, ArgumentsArgument) && !TryReadArguments(arguments, out list, out string why))
                {
                    return CustomCommandText.ToolBadArguments(why);
                }

                return await CreateAsync(ToolArguments.ReadName(arguments, NameArgument), ToolArguments.ReadString(arguments, ScopeArgument),
                    ToolArguments.Has(arguments, DescriptionArgument) ? ToolArguments.ReadString(arguments, DescriptionArgument) : null,
                    ToolArguments.ReadString(arguments, BodyArgument), list, summary, cancellationToken).ConfigureAwait(false);
            }

            case UpdateAction:
                return await UpdateAsync(ToolArguments.ReadName(arguments, NameArgument),
                    ToolArguments.Has(arguments, DescriptionArgument) ? ToolArguments.ReadString(arguments, DescriptionArgument) : null,
                    ToolArguments.Has(arguments, BodyArgument) ? ToolArguments.ReadString(arguments, BodyArgument) : null, summary, cancellationToken).ConfigureAwait(false);
            case EditBodyAction:
                if (!ToolArguments.TryReadBoolean(arguments, ReplaceAllArgument, out bool? replaceAll, out string raw))
                {
                    return Files.FileText.BadBoolean(ReplaceAllArgument, raw);
                }

                return await EditBodyAsync(ToolArguments.ReadName(arguments, NameArgument), ToolArguments.ReadString(arguments, OldTextArgument),
                    ToolArguments.ReadString(arguments, NewTextArgument), replaceAll ?? false, summary, cancellationToken).ConfigureAwait(false);
            case SetArgumentsAction:
            {
                if (!TryReadArguments(arguments, out var list, out string why))
                {
                    return CustomCommandText.ToolBadArguments(why);
                }

                return await SetArgumentsAsync(ToolArguments.ReadName(arguments, NameArgument), list, summary, cancellationToken).ConfigureAwait(false);
            }

            case FromSkillAction:
                return await FromSkillAsync(ToolArguments.ReadName(arguments, SkillArgument), ToolArguments.ReadName(arguments, NameArgument),
                    ToolArguments.ReadString(arguments, ScopeArgument), summary, cancellationToken).ConfigureAwait(false);
            default:
                return CustomCommandText.ToolBadAction(action);
        }
    }

    // ── Reads ──────────────────────────────────────────────────────────────

    private string List()
    {
        var commands = _scan().Commands;
        if (commands.Count == 0)
        {
            return CustomCommandText.ListLine + "\n" + CustomCommandText.ToolNoCommands;
        }

        return CustomCommandText.ListLine + "\n" + string.Join('\n', commands.OrderBy(c => c.Name, StringComparer.Ordinal).Select(CustomCommandText.ToolListRow));
    }

    private string Read(string name)
    {
        if (Find(name) is not { } command)
        {
            return CustomCommandText.ToolNoCommand(Bare(name));
        }

        var sb = new StringBuilder(CustomCommandText.ReadLine(command.Word)).Append('\n');
        sb.Append("scope: ").Append(CustomCommandText.ScopeName(command.Scope)).Append('\n');
        sb.Append("description: ").Append(command.Description ?? "").Append('\n');
        sb.Append("argument-hint: ").Append(command.ArgumentHint ?? "").Append('\n');
        sb.Append("arguments: ").Append(string.Join(", ", command.Arguments)).Append('\n');
        sb.Append("body:\n").Append(command.Body);
        return sb.ToString();
    }

    // ── Writes: each asks, then writes, then reports the mapping ──────────

    private async Task<string> CreateAsync(string name, string scopeText, string? description, string body, IReadOnlyList<CommandArgument>? arguments, string summary,
        CancellationToken cancellationToken)
    {
        var roots = _roots();
        if (ScopeOf(scopeText) is not { } scope)
        {
            return CustomCommandText.ToolBadScope(scopeText, roots.GlobalOn);
        }

        return await NewFileAsync(roots, scope, Bare(name), description, body, arguments, CreateAction, CustomCommandText.AskCreate("/" + Bare(name)), summary,
            CustomCommandText.ChangeLine(body: true, description: description is not null, arguments?.Count), cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> FromSkillAsync(string skillName, string name, string scopeText, string summary, CancellationToken cancellationToken)
    {
        if (_skills?.Invoke().Find(skillName) is not { } skill)
        {
            return CustomCommandText.ToolNoSkill(skillName);
        }

        if (SkillCommandConversion.FromSkill(skill, out var failed) is not { } made)
        {
            return CustomCommandText.ToolSkillUnreadable(skill.Name, failed.Detail.Length > 0 ? failed.Detail : failed.Outcome.ToString());
        }

        var roots = _roots();
        CustomCommandScope scope;
        if (string.IsNullOrWhiteSpace(scopeText))
        {
            scope = SkillCommandConversion.CommandScopeOf(skill.Scope);
            scope = roots.Hides(scope) ? CustomCommandScope.Profile : scope;
        }
        else if (ScopeOf(scopeText) is { } asked)
        {
            scope = asked;
        }
        else
        {
            return CustomCommandText.ToolBadScope(scopeText, roots.GlobalOn);
        }

        string word = string.IsNullOrWhiteSpace(name) ? skill.Name : Bare(name);
        return await NewFileAsync(roots, scope, word, made.Description, made.Body, null, FromSkillAction, CustomCommandText.AskFromSkill("/" + word, skill.Name), summary,
            CustomCommandText.ChangeLine(body: true, description: true, null), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A new file (create, from_skill): refused before any ask when the editor would refuse it; then written whole, its arguments spliced in.</summary>
    private async Task<string> NewFileAsync(CustomCommandRoots roots, CustomCommandScope scope, string name, string? description, string body, IReadOnlyList<CommandArgument>? arguments,
        string action, string title, string summary, string change, CancellationToken cancellationToken)
    {
        if (roots.Hides(scope))
        {
            return CustomCommandText.GlobalCommandsOff;
        }

        if (CustomCommandEditor.NameRefusal(roots.Of(scope), name) is { } refused)
        {
            return CustomCommandText.Refusal(new CustomCommandEditResult(refused, name, scope));
        }

        string folded = CustomCommandFile.CleanBody(body.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'));
        if (folded.Trim().Length == 0)
        {
            return CustomCommandText.BlankError;
        }

        string after = CustomCommandEditor.SavedFile(folded, out _, string.IsNullOrWhiteSpace(description) ? null : description, escape: false);
        if (arguments is { Count: > 0 } && CustomCommandEditor.SplicedFile(after, arguments) is { } spliced)
        {
            after = spliced;
        }

        // The size of the file as it will be written, its arguments in (2026-12-14, review #1): refused before the ask, not after the user's yes.
        if (Encoding.UTF8.GetByteCount(after) > CustomCommandFile.MaxBytes)
        {
            return CustomCommandText.TooLargeError;
        }

        // A name the other folder holds too (2026-12-14, review #9): the ask and the answer say which one runs, as /commands new and save do.
        string word = "/" + name;
        string overrides = App.CustomCommandsMenu.OverrideNote(roots, scope, name);
        if (!await AskAsync(new CommandProposal(action, word, scope, title, Caption(summary, change) + overrides, null, after), cancellationToken).ConfigureAwait(false))
        {
            return Discarded(word);
        }

        // One write, the arguments spliced in (2026-12-14, review #1: a second write that failed left a file the tool called refused).
        var result = CustomCommandEditor.Save(roots, scope, name, folded, string.IsNullOrWhiteSpace(description) ? null : description, escape: false, arguments);
        return Wrote(result, word, created: true, roots, overrides);
    }

    private Task<string> UpdateAsync(string name, string? description, string? body, string summary, CancellationToken cancellationToken) =>
        ChangeAsync(name, UpdateAction, CustomCommandText.AskUpdate, summary, CustomCommandText.ChangeLine(body is not null, description is not null, null),
            text => (CustomCommandEditor.BodySpliced(text, description, body), CustomCommandText.FixFrontmatterFirst),
            (roots, command, before) => CustomCommandEditor.ReplaceBody(roots, command.Scope, command.FilePath, description, body, before), cancellationToken);

    private Task<string> EditBodyAsync(string name, string oldText, string newText, bool all, string summary, CancellationToken cancellationToken) =>
        ChangeAsync(name, EditBodyAction, CustomCommandText.AskUpdate, summary, CustomCommandText.ChangeLine(body: true, description: false, null),
            text => (CustomCommandEditor.EditedFile(text, oldText, newText, all, out string? why), why),
            (roots, command, before) => CustomCommandEditor.EditBody(roots, command.Scope, command.FilePath, oldText, newText, all, before), cancellationToken);

    private Task<string> SetArgumentsAsync(string name, IReadOnlyList<CommandArgument> arguments, string summary, CancellationToken cancellationToken) =>
        ChangeAsync(name, SetArgumentsAction, CustomCommandText.AskArguments, summary, CustomCommandText.ChangeLine(body: false, description: false, arguments.Count),
            text => (CustomCommandEditor.SplicedFile(text, arguments), CustomCommandText.FixFrontmatterFirst),
            (roots, command, before) => CustomCommandEditor.SetArguments(roots, command.Scope, command.FilePath, arguments, before), cancellationToken);

    /// <summary>
    /// A change to a command that is there (update, edit_body, set_arguments): found where it lives, its file read for the ask's before and after
    /// (<paramref name="preview"/>, the same pure rule the write runs), refused unasked when the change can't be made, then asked and written.
    /// <para>Since 2026-12-14: a change that leaves the body empty is refused before the ask (review #13: the catalog then skipped the file, so
    /// every later call said there was no such command), and the write is handed the text the user was shown (review #18): a file changed while
    /// they were asked is refused, never written over.</para>
    /// <para>Since 2026-12-14 (review #7 of the series over 906496a9^..ce6dae73) the write's own refusals come before the ask too: a linked or missing
    /// file (<see cref="CustomCommandEditor.Check"/>), an after the file's code page can't hold, and one past <see cref="CustomCommandFile.MaxBytes"/>
    /// were refused only after the user said yes. The write keeps its checks for a file changed while they were asked.</para>
    /// </summary>
    private async Task<string> ChangeAsync(string name, string action, Func<string, string> title, string summary, string change,
        Func<string, (string? Text, string? Why)> preview, Func<CustomCommandRoots, CustomCommand, string, CustomCommandEditResult> write, CancellationToken cancellationToken)
    {
        var roots = _roots();
        if (Find(name) is not { } command)
        {
            return CustomCommandText.ToolNoCommand(Bare(name));
        }

        if (roots.Hides(command.Scope))
        {
            return CustomCommandText.GlobalCommandsOff;
        }

        if (CustomCommandEditor.Check(roots, command.Scope, command.FilePath) is { } refused)
        {
            return CustomCommandText.Refusal(refused);
        }

        string before;
        Files.TextCodec codec;
        try
        {
            if (Files.RegularFiles.ReadAtMost(Path.GetFullPath(command.FilePath), CustomCommandFile.MaxBytes) is not { } bytes)
            {
                return CustomCommandText.TooLargeError;
            }

            before = Files.TextFile.Decode(bytes, out codec);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CustomCommandText.FailedError(ex.Message);
        }

        var (after, why) = preview(before);
        if (after is null)
        {
            return CustomCommandText.FailedError(why ?? "");
        }

        if (CustomCommandFile.Read(after).Body.Trim().Length == 0)
        {
            return CustomCommandText.BlankError;
        }

        if (codec.Encode(after) is not { } encoded)
        {
            return CustomCommandText.FailedError(CustomCommandText.ArgumentsCannotEncode);
        }

        if (encoded.Length > CustomCommandFile.MaxBytes)
        {
            return CustomCommandText.TooLargeError;
        }

        if (!await AskAsync(new CommandProposal(action, command.Word, command.Scope, title(command.Word), Caption(summary, change), before, after), cancellationToken).ConfigureAwait(false))
        {
            return Discarded(command.Word);
        }

        return Wrote(write(roots, command, before), command.Word, created: false, roots, "");
    }

    private async Task<bool> AskAsync(CommandProposal proposal, CancellationToken cancellationToken) =>
        await _confirm(proposal, cancellationToken).ConfigureAwait(false);

    private static string Caption(string summary, string change) => summary.Length > 0 ? summary : change;

    private static string Discarded(string word) => CustomCommandText.DiscardedLine(word) + "\n" + CustomCommandText.Discarded;

    /// <summary>The answer after a write: the transcript's line, what it did, then the mapping report read off the file as written.</summary>
    /// <remarks><paramref name="overrides"/> (2026-12-14, review #9): <see cref="App.CustomCommandsMenu.OverrideNote"/>'s words for a new file, after the
    /// answer; a global command a profile one hides isn't said to be ready to run.</remarks>
    private string Wrote(CustomCommandEditResult result, string word, bool created, CustomCommandRoots roots, string overrides)
    {
        if (!result.Done)
        {
            return CustomCommandText.Refusal(result);
        }

        _written?.Invoke();
        bool hidden = result.Scope == CustomCommandScope.Global && !roots.Same && CustomCommandEditor.Taken(roots.Profile, result.Name);
        string line = created ? CustomCommandText.CreatedLine(word, result.Scope) : CustomCommandText.UpdatedLine(word);
        return line + "\n" + CustomCommandText.WroteAnswer(word, result.Scope, created, hidden) + overrides
            + (MappingReport(result.Path) is { } report ? "\n" + report : "");
    }

    /// <summary>
    /// The body checked against the declared arguments (2026-12-13): the names declared and never used, the <c>$name</c> words used and never
    /// declared, else all used with the count of placeholders. Null when the file can't be read again.
    /// </summary>
    public static string? MappingReport(string file)
    {
        string text;
        try
        {
            text = File.ReadAllText(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }

        return MappingReportOf(text);
    }

    /// <summary><see cref="MappingReport"/> over a file's text. Pure.</summary>
    public static string MappingReportOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var read = CustomCommandFile.Read(text);
        var names = read.Arguments.Where(n => n.Length > 0).ToList();
        var uses = CustomCommandTemplate.NamedUses(read.Body, names);
        var unused = names.Where(n => uses.GetValueOrDefault(n) == 0).ToList();
        var undeclared = Placeholder().Matches(read.Body).Select(m => m.Groups[1].Value)
            .Where(n => n != "ARGUMENTS" && !names.Contains(n, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToList();

        // Capitals alone ($HOME, $PATH) are most likely the shell's own variables (2026-12-14, review #7): named apart, softly, and they don't
        // hide the all-used line; an argument may still be named in capitals, so they're never left out.
        var environment = undeclared.Where(LooksLikeEnvironment).ToList();
        undeclared.RemoveAll(LooksLikeEnvironment);
        var lines = new List<string>();
        if (unused.Count > 0)
        {
            lines.Add(CustomCommandText.MappingUnused(unused));
        }

        if (undeclared.Count > 0)
        {
            lines.Add(CustomCommandText.MappingMissing(undeclared));
        }

        if (lines.Count == 0)
        {
            lines.Add(CustomCommandText.MappingAllUsed(names.Count, CustomCommandTemplate.LivePlaceholders(read.Body, names).Count));
        }

        if (environment.Count > 0)
        {
            lines.Add(CustomCommandText.MappingEnvironment(environment));
        }

        return string.Join('\n', lines);
    }

    /// <summary>A name in capitals (a letter, none in lower case): an environment variable's look.</summary>
    private static bool LooksLikeEnvironment(string name) => name.Any(char.IsAsciiLetter) && !name.Any(char.IsAsciiLetterLower);

    // A $name not escaped with a \ (a declared name's form); $0 and $ARGUMENTS[0] start with a digit or are ARGUMENTS.
    [GeneratedRegex(@"(?<!\\)\$([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    // ── Helpers ────────────────────────────────────────────────────────────

    private CustomCommand? Find(string name) => _scan().Find(Bare(name));

    private static string Bare(string name) => name.Trim().TrimStart('/');

    /// <summary>A write's scope: blank is the profile's; global only while the profile reads it (else null).</summary>
    private static CustomCommandScope? ScopeOf(string text) => text.Trim().ToLowerInvariant() switch
    {
        "" or "profile" => CustomCommandScope.Profile,
        "global" => CustomCommandScope.Global,
        _ => null,
    };

    /// <summary>The <c>arguments</c> list: each a name, required (a boolean, default false) and a type (open, numeric or quoted; default open).</summary>
    private static bool TryReadArguments(AIFunctionArguments arguments, out IReadOnlyList<CommandArgument> list, out string why)
    {
        list = [];
        if (!ToolArguments.TryReadObjectList(arguments, ArgumentsArgument, out var objects, out string raw))
        {
            why = "not a list (" + raw + ")";
            return false;
        }

        var read = new List<CommandArgument>();
        foreach (var item in objects)
        {
            if (!item.TryGetProperty("name", out var nameValue) || nameValue.ValueKind != JsonValueKind.String || nameValue.GetString() is not { } name)
            {
                why = "each needs a name";
                return false;
            }

            bool required = item.TryGetProperty("required", out var r) && (r.ValueKind == JsonValueKind.True
                || (r.ValueKind == JsonValueKind.String && string.Equals(r.GetString(), "true", StringComparison.OrdinalIgnoreCase)));
            string type = item.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? (t.GetString() ?? "").Trim().ToLowerInvariant() : "";
            ArgumentKind? kind = type switch
            {
                "" or "open" => ArgumentKind.Open,
                "numeric" or "number" => ArgumentKind.Numeric,
                "quoted" => ArgumentKind.Quoted,
                _ => null,
            };
            if (kind is null)
            {
                why = "'" + type + "' is not a type";
                return false;
            }

            read.Add(new CommandArgument(name.Trim(), required, kind.Value));
        }

        if (CommandArguments.FirstUnusable(read) is { } bad)
        {
            why = CommandArguments.NameRefusal(read, bad.Name, read.IndexOf(bad)) ?? "'" + bad.Name + "' is not a name";
            return false;
        }

        why = "";
        list = read;
        return true;
    }
}
