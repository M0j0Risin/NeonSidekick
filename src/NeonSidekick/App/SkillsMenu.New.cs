using NeonSidekick.Skills;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary><c>/skills new &lt;name&gt; [--global]</c>'s start (2026-11-30, Item #27): the name typed in the command, the scope it goes to.</summary>
internal sealed record SkillsNewStart(string Name, SkillScope Scope);

/// <summary>
/// The Offered tab's <c>new skill…</c> row (2026-11-30, Item #27, the user's ask: a way to add a skill from the pane, and
/// <c>/skills new</c>): a form page of its own (name, then description, typed in the slot under it; the skill list isn't behind it, the
/// user found that confusing), the where page on the all sub-tab, then the choice: <c>save empty draft</c> (the frontmatter alone, the
/// instructions written in the editor) or <c>draft with the model</c> (a one-off request, the pane closed while it runs). Then the
/// <c>SKILL.md</c> is written, the records told (the user's, a drafted one too: they asked for it), the notice, and the file opened in the
/// editor. Esc goes back a step; Esc at the name (or, under <c>/skills new</c>, at the description) ends it with nothing written.
/// </summary>
internal sealed partial class SkillsMenu
{
    /// <summary>
    /// Whether <paramref name="name"/> can't be a new skill's (2026-11-30, shared with <c>/commands</c>' convert and clone as a skill): not a
    /// skill name, a folder of that name in <paramref name="scope"/>'s root (with or without a <c>SKILL.md</c>; null when the root isn't known
    /// yet), or a skill of that name anywhere the catalog reads (<see cref="SkillEditor.Find"/>, a trusted project's names included when the
    /// roots carry them). The refusal's words, or null. Reads the disk.
    /// </summary>
    public static string? NameRefusal(string name, SkillRoots roots, SkillScope? scope, bool external)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(roots);
        return !SkillFrontmatter.IsValidName(name) ? ConvertText.SkillBadNameError
            : scope is { } root && (Directory.Exists(Path.Combine(roots.Of(root), name)) || File.Exists(Path.Combine(roots.Of(root), name))) ? ConvertText.SkillNameTakenError(name, root)
            : SkillEditor.Find(roots, name, external) is { } at ? ConvertText.SkillNameTakenError(name, at)
            : null;
    }

    private SkillRoots EditorRoots() => _editorRoots?.Invoke() ?? _facts().Roots;

    private bool External => _externalSkills?.Invoke() ?? false;

    /// <summary>
    /// The new skill's flow: <paramref name="scope"/> null asks where (the all sub-tab, the plain tab), else the sub-tab's; <paramref name="name"/>
    /// given (<c>/skills new</c>) starts at the description, its Esc closing. The skill made, or null when nothing was written.
    /// </summary>
    private async Task<SkillsNewStart?> NewSkillAsync(SkillScope? scope, string? name, CancellationToken cancellationToken)
    {
        bool fromCommand = name is not null;
        string typedName = name ?? "";
        string chosenName = name ?? "";
        string typedDescription = "";
        string description = "";
        SkillScope? where = scope;
        int choiceCursor = 0;
        int step = fromCommand ? 1 : 0;
        while (true)
        {
            switch (step)
            {
                case 0:
                {
                    var typed = await _pane.EditAsync(FormPage(0, "", fromCommand), 0, _input, typedName, allowEmpty: false, cancellationToken).ConfigureAwait(false);
                    if (typed is not InputResult.Submitted { Text: var text } || string.IsNullOrWhiteSpace(text))
                    {
                        return null;
                    }

                    typedName = text;
                    string kebab = KebabName(text);
                    // The root isn't known yet on the all sub-tab: Find alone now, the root's folder once where has answered.
                    if (NameRefusal(kebab, EditorRoots(), scope, External) is { } refusal)
                    {
                        _pane.Error(refusal);
                        continue;
                    }

                    chosenName = kebab;
                    step = 1;
                    continue;
                }

                case 1:
                {
                    var typed = await _pane.EditAsync(FormPage(1, chosenName, fromCommand), 1, _input, typedDescription, allowEmpty: false, cancellationToken).ConfigureAwait(false);
                    if (typed is not InputResult.Submitted { Text: var text } || string.IsNullOrWhiteSpace(text))
                    {
                        if (fromCommand)
                        {
                            return null;   // the name was typed in the command: no name step to go back to
                        }

                        typedName = chosenName;
                        step = 0;
                        continue;
                    }

                    typedDescription = text;
                    string flat = SkillFrontmatter.Flatten(text);
                    if (flat.Length > SkillFrontmatter.MaxDescriptionLength)
                    {
                        _pane.Error(SkillsText.DescriptionTooLongError(flat.Length));
                        continue;
                    }

                    description = flat;
                    where = scope;
                    step = 2;
                    continue;
                }

                case 2:
                {
                    var roots = EditorRoots();
                    if (where is null)
                    {
                        if (await AskScopeAsync(_pane, roots, SkillsText.NewWhereTitle(chosenName), SkillScope.Profile, cancellationToken).ConfigureAwait(false) is not { } picked)
                        {
                            step = 1;
                            continue;
                        }

                        where = picked;
                    }

                    if (NameRefusal(chosenName, roots, where, External) is { } refusal)
                    {
                        _pane.Error(refusal);
                        if (fromCommand)
                        {
                            return null;
                        }

                        typedName = chosenName;
                        step = 0;
                        continue;
                    }

                    choiceCursor = 0;
                    step = 3;
                    continue;
                }

                default:
                {
                    var roots = EditorRoots();
                    var target = where!.Value;
                    string file = Path.Combine(roots.Of(target), chosenName, SkillCatalog.FileName);
                    bool connected = _draft is not null && (_draftReady?.Invoke() ?? false);
                    var choice = new MenuPage(SkillsText.NewChoiceTitle(chosenName), SkillsText.NewChoiceRows(connected), SettingsMenu.PickKeys)
                    {
                        Caption = SkillsText.NewChoiceCaption(description, file),
                    };
                    if (await _pane.PickAsync(choice, choiceCursor, cancellationToken).ConfigureAwait(false) is not { Row: var row and (0 or 1) })
                    {
                        step = 1;   // Esc: back to the description (the where page again after it, on all)
                        continue;
                    }

                    string instructions = "";
                    if (row == 1)
                    {
                        choiceCursor = 1;
                        if (!connected)
                        {
                            _pane.Error(SkillsText.DraftNotConnectedError);
                            continue;
                        }

                        _pane.Close();
                        var drafted = await _draft!(chosenName, description, cancellationToken).ConfigureAwait(false);
                        if (drafted.Instructions is not { } text)
                        {
                            _pane.Error(drafted.Error ?? SkillDraftText.NoDraft);   // shown when the choice page opens again
                            continue;
                        }

                        instructions = text;
                    }

                    roots = EditorRoots();
                    var created = SkillEditor.Create(roots, target, chosenName, description, instructions, External, blankBody: row == 0);
                    if (created.Outcome != SkillEditOutcome.Created)
                    {
                        switch (created.Outcome)
                        {
                            case SkillEditOutcome.GlobalOff:
                                if (fromCommand || scope is not null)
                                {
                                    _transcript.Error(SkillsText.NewGlobalOffError);   // the root went off meanwhile: nothing to pick here
                                    return null;
                                }

                                _pane.Error(SkillsText.NewGlobalOffError);
                                where = null;
                                step = 2;
                                continue;
                            case SkillEditOutcome.Exists or SkillEditOutcome.ExistsElsewhere or SkillEditOutcome.Disabled or SkillEditOutcome.ExternalReadOnly or SkillEditOutcome.BadName:
                                string taken = created.Outcome == SkillEditOutcome.BadName ? ConvertText.SkillBadNameError : ConvertText.SkillNameTakenError(created.Name, created.Scope);
                                if (fromCommand)
                                {
                                    _transcript.Error(taken);
                                    return null;
                                }

                                _pane.Error(taken);
                                typedName = chosenName;
                                step = 0;
                                continue;
                            default:
                                _pane.Error(ConvertText.SkillWriteFailedError(created.Detail));
                                continue;
                        }
                    }

                    _records?.Edited(roots, created, SkillActors.User);
                    _pane.Notice(SkillsText.CreatedNotice(chosenName, target, file));
                    try
                    {
                        _openFile(file);   // no second notice: the created one said where it is
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
                    {
                        _pane.Error(EditFailedError(ex.Message));
                    }

                    return new SkillsNewStart(chosenName, target);
                }
            }
        }
    }

    // The form: its two rows, the step's marked with its note, the done name beside its label; Esc closes on /skills new's description step.
    private static MenuPage FormPage(int step, string name, bool fromCommand) =>
        new(SkillsText.NewFormTitle, SkillsText.NewFormRows(step, name), fromCommand && step == 1 ? SkillsText.NewFormCloseKeys : SkillsText.NewFormKeys)
        {
            Caption = SkillsText.NewFormCaption,
        };
}
