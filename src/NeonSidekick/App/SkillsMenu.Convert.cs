using NeonSidekick.CustomCommands;
using NeonSidekick.Files;
using NeonSidekick.Skills;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// A skill made a command (2026-11-28, Item #14 of the /usage cleanup, the user's idea): the page's <c>convert</c> (the command written, then the
/// skill to the bin, asked) and <c>clone</c> (the command written, the skill kept). Same name (kebab-cased, so a loaded skill's lenient name is a
/// valid segment) and same scope, a refused name asked again in the row, prefilled. Convert follows delete's rules: a locked skill gets the lock
/// refusal, an installed one only clone, and supporting files refuse it (clone leaves them, saying so). The command's file carries the skill's
/// description whole and its body escaped (<see cref="CustomCommandEditor.Save"/>), and the commands are read again at once.
/// </summary>
internal sealed partial class SkillsMenu
{
    /// <summary>The external skill's one-row page caption (2026-11-28): why there is only clone.</summary>
    public const string ExternalReadOnlyCaption = "External skills are read only here; move the folder by hand.";

    // Convert and clone as a command, after copy (2026-11-28): only with the command seams; convert where the skill can be deleted from this page.
    private (int Convert, int Clone) AddCommandRows(List<string> rows, Skill skill)
    {
        if (_commandRoots is null)
        {
            return (-1, -1);
        }

        int convert = -1;
        if (SkillProvenance.Read(skill.Directory) is null)
        {
            convert = rows.Count;
            rows.Add(ConvertText.SkillConvertRow(_bin?.Invoke() is not null));
        }

        int clone = rows.Count;
        rows.Add(ConvertText.SkillCloneRow);
        return (convert, clone);
    }

    // An external skill's page (2026-11-28): clone alone, the read-only sentence its caption. True when a command was written.
    private async Task<bool> ExternalPageAsync(Skill skill, SkillsFacts facts, CancellationToken cancellationToken)
    {
        var page = new MenuPage(ScopeTitle(skill.Name), [ConvertText.SkillCloneRow], ScopeKeys) { Caption = ExternalReadOnlyCaption };
        if (await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false) is not { Row: 0 })
        {
            return false;
        }

        return await ToCommandAsync(skill, facts.Roots, convert: false, page, 0, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The convert or clone (2026-11-28): the checks before any question (supporting files for a convert, a readable <c>SKILL.md</c>, the name),
    /// then a yes with its notes on the caption, the command written, and on a convert the skill sent through the bin (its records with it). A
    /// delete refused after a good write says so and keeps both. True when anything was written.
    /// </summary>
    private async Task<bool> ToCommandAsync(Skill skill, SkillRoots roots, bool convert, MenuPage page, int row, CancellationToken cancellationToken)
    {
        var commandRoots = _commandRoots!();
        var resources = SkillCatalog.Resources(skill, out bool more);
        if (convert && resources.Count > 0)
        {
            Sink.Error(ConvertText.ConvertLosesFilesError(skill.Name, resources.Count, more));
            return false;
        }

        if (SkillCommandConversion.FromSkill(Path.Combine(skill.Directory, SkillCatalog.FileName), out string? problem) is not { } source)
        {
            Sink.Error(ConvertText.UnreadableSkillError(skill.Name, problem ?? ""));
            return false;
        }

        var scope = SkillCommandConversion.CommandScopeOf(skill.Scope);
        if (await CommandNameAsync(page, row, KebabName(skill.Name), commandRoots.Of(scope), scope, cancellationToken).ConfigureAwait(false) is not { } name)
        {
            return false;
        }

        string word = "/" + name;
        var notes = new List<string>();
        if (!convert && resources.Count > 0)
        {
            notes.Add(ConvertText.SupportingFilesNote(resources.Count, more));
        }

        if (source.DroppedKeys.Count > 0)
        {
            notes.Add(ConvertText.FrontmatterKeysNote(source.DroppedKeys));
        }

        if (source.MayReadDifferently)
        {
            notes.Add(CustomCommandText.SavedMayReadDifferently);
        }

        // The way, read once: the yes below is to this question.
        IRecycleBin? bin = convert ? _bin?.Invoke() : null;
        if (convert && bin is null)
        {
            notes.Add(ConvertText.ForGoodNote("skill"));
        }

        string question = convert ? ConvertText.ConvertSkillQuestion(skill.Name, word) : ConvertText.CloneSkillQuestion(skill.Name, word);
        if (!await ConfirmAsync(question, cancellationToken, notes.Count > 0 ? string.Join(" ", notes) : null).ConfigureAwait(false))
        {
            Sink.Notice(KeptNotice);
            return false;
        }

        var saved = CustomCommandEditor.Save(commandRoots, scope, name, source.Body, source.Description);
        if (saved.Outcome != CustomCommandEditOutcome.Saved)
        {
            Sink.Error(CustomCommandsMenu.Refusal(saved));
            return false;
        }

        _commandsChanged?.Invoke();
        string shadow = CustomCommandsMenu.OverrideNote(commandRoots, scope, name);
        if (!convert)
        {
            Sink.Notice(ConvertText.SkillClonedNotice(skill.Name, word) + shadow);
            return true;
        }

        var gone = SkillEditor.Recycle(roots, skill, bin);
        if (gone.Outcome == SkillEditOutcome.Deleted)
        {
            _records?.Deleted(skill.Scope, skill.FolderName);
            Sink.Notice(ConvertText.SkillConvertedNotice(skill.Name, word, gone.Way) + shadow);
        }
        else
        {
            Sink.Error(ConvertText.OriginalKeptError(word, gone.Outcome switch
            {
                SkillEditOutcome.Locked => SkillRecordText.LockedNotice(skill.Name),
                SkillEditOutcome.Missing => MissingError(skill.Name),
                SkillEditOutcome.GlobalOff => SkillRecordText.GlobalOffNotice(skill.Name),
                _ => gone.Detail,
            }));
        }

        return true;
    }

    // The command's name: the proposal when the folder takes it, else typed in the row, prefilled, until one is taken or Esc (null).
    private async Task<string?> CommandNameAsync(MenuPage page, int row, string proposed, string root, CustomCommandScope scope, CancellationToken cancellationToken)
    {
        string name = proposed;
        while (true)
        {
            if (name.Length > 0)
            {
                if (CustomCommandEditor.NameRefusal(root, name) is not { } refusal)
                {
                    return name;
                }

                Sink.Error(CustomCommandsMenu.Refusal(new CustomCommandEditResult(refusal, name, scope)));
            }

            var typed = await _pane.EditAsync(page with { Hint = SettingsMenu.EditKeys }, row, _input, name, allowEmpty: false, cancellationToken).ConfigureAwait(false);
            if (typed is not InputResult.Submitted { Text: var text } || string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            name = CustomCommandName.Normalize(text);
            if (name.Length == 0)
            {
                name = text.Trim();   // said as a bad name on the next pass
            }
        }
    }
}
