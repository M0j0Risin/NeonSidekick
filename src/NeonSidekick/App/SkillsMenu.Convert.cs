using NeonSidekick.CustomCommands;
using NeonSidekick.Files;
using NeonSidekick.Skills;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// A skill made a command (2026-11-28, Item #14 of the /usage cleanup, the user's idea): the page's <c>convert</c> (the command written, then the
/// skill to the bin, asked) and <c>clone</c> (the command written, the skill kept). Same name (kebab-cased, so a loaded skill's lenient name is a
/// valid segment) and same scope, a refused name asked again in the row, prefilled. Convert follows delete's rules: a locked skill gets the lock
/// refusal (an installed one only clone until 2026-12-06, when <c>/skills add</c> was retired), and supporting files refuse it (clone leaves them, saying so). The command's file carries the skill's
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

        int convert = rows.Count;
        rows.Add(ConvertText.SkillConvertRow(_bin?.Invoke() is not null));

        int clone = rows.Count;
        rows.Add(ConvertText.SkillCloneRow);
        return (convert, clone);
    }

    // An external skill's page (2026-11-28): clone, the read-only sentence its caption; view first with the view seam (2026-12-08, the user's
    // ask), which shows the page again, its cursor on view. True when a command was written.
    private async Task<bool> ExternalPageAsync(Skill skill, SkillsFacts facts, CancellationToken cancellationToken)
    {
        var rows = new List<string>();
        int viewRow = _view is not null ? rows.Count : -1;
        if (viewRow >= 0)
        {
            rows.Add(ViewRow);
        }

        int cloneRow = _commandRoots is not null ? rows.Count : -1;
        if (cloneRow >= 0)
        {
            rows.Add(ConvertText.SkillCloneRow);
        }

        var page = new MenuPage(ScopeTitle(skill.Name), rows, ScopeKeys) { Caption = ExternalReadOnlyCaption };
        int cursor = 0;
        while (true)
        {
            if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { Row: var row } || row < 0 || row >= rows.Count)
            {
                return false;
            }

            if (row == viewRow)
            {
                await ViewSkillAsync(skill, cancellationToken).ConfigureAwait(false);
                cursor = row;
                continue;
            }

            return row == cloneRow && await ToCommandAsync(skill, facts.Roots, convert: false, page, row, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The convert or clone (2026-11-28): the checks before any question (supporting files for a convert, a readable <c>SKILL.md</c>, the name),
    /// then a yes with its notes on the caption, the command written, and on a convert the skill sent through the bin (its records with it). A
    /// delete refused after a good write says so and keeps both. True when anything was written.
    /// </summary>
    /// <remarks>
    /// Since 2026-11-29 (the review of 48472034's #11, #17, #18, #20, #36, #39, #60, #63), modeled on <see cref="DeleteProjectAsync"/>: a full walk
    /// for files of its own, the catalog's read, a project skill's trust checked before the question and the write, every delete refusal before
    /// the question, a link said and never binned, the bin probed off the pane's task with its reason on the caption, and a late no-bin asked
    /// again before anything goes for good. The command keeps the skill's placeholders live (the user's call).
    /// </remarks>
    private async Task<bool> ToCommandAsync(Skill skill, SkillRoots roots, bool convert, MenuPage page, int row, CancellationToken cancellationToken)
    {
        var commandRoots = _commandRoots!();
        if (convert && SkillCatalog.HasOwnFiles(skill.Directory, out string? listError))
        {
            if (listError is not null)
            {
                Sink.Error(ConvertText.UnlistedFilesError(skill.Name, listError));
            }
            else
            {
                var listed = SkillCatalog.Resources(skill, out bool many);
                Sink.Error(ConvertText.ConvertLosesFilesError(skill.Name, Math.Max(1, listed.Count), many || listed.Count == 0));
            }

            return false;
        }

        var resources = SkillCatalog.Resources(skill, out bool more);
        if (convert && SkillEditor.DeleteRefusal(roots, skill) is { } refusedNow)
        {
            Sink.Error(ConvertText.ConvertRefusedError(skill.Name, ConvertText.SkillKeptReason(refusedNow)));
            return false;
        }

        if (!await StillTrustedAsync(skill, cancellationToken).ConfigureAwait(false))
        {
            Sink.Error(ConvertText.ProjectCloneChangedError(skill.Name));
            return false;
        }

        if (SkillCommandConversion.FromSkill(skill, out var failed) is not { } source)
        {
            Sink.Error(ConvertText.UnreadableSkillError(skill.Name, UnreadableReason(skill, failed)));
            return false;
        }

        // Where the command goes (2026-11-30, the user's ask: no refusal for a global skill under Global commands off): the page with the skill's
        // own scope first, none when only the profile is writable; a project skill's clone keeps the profile's commands with no page.
        var start = SkillCommandConversion.CommandScopeOf(skill.Scope);
        CustomCommandScope scope;
        if (skill.Scope == SkillScope.Project)
        {
            scope = start;
        }
        else if (await CustomCommandsMenu.AskScopeAsync(_pane, commandRoots, ConvertText.CommandWhereTitle(skill.Name), cancellationToken, start).ConfigureAwait(false) is { } picked)
        {
            scope = picked;
        }
        else
        {
            return false;   // Esc on the where page: nothing written, no notice
        }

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

        if (source.LivePlaceholders.Count > 0)
        {
            notes.Add(ConvertText.FilledPlaceholdersNote(source.LivePlaceholders, word));
        }

        if (source.MayReadDifferently)
        {
            notes.Add(CustomCommandText.SavedMayReadDifferently);
        }

        if (convert && skill.Scope == SkillScope.Global && scope == CustomCommandScope.Profile)
        {
            notes.Add(ConvertText.NarrowerNote("command"));
        }

        // The way, decided once: the yes below is to this question. A link is never handed to the bin (only the link goes); a bin that can't take
        // the folder says why, and the delete then goes for good, as asked.
        IRecycleBin? bin = null;
        bool link = false;
        bool noBin = false;
        if (convert)
        {
            link = IsLinkedFolder(skill.Directory);
            string? why = null;
            if (!link && _bin?.Invoke() is { } recycle)
            {
                if (await Task.Run(() => recycle.Probe(Path.GetFullPath(skill.Directory)), cancellationToken).ConfigureAwait(false) is { } refused)
                {
                    noBin = refused.Outcome == RecycleOutcome.NoBin;
                    why = noBin || refused.Message.Length == 0 ? FileText.RecycleNoBinHere : refused.Message;
                }
                else
                {
                    bin = recycle;
                }
            }

            if (link)
            {
                notes.Add(ConvertText.LinkOnlyNote);
            }
            else if (bin is null)
            {
                notes.Add(ConvertText.SkillForGoodNote(why));
            }
        }

        string question = convert ? ConvertText.ConvertSkillQuestion(skill.Name, word) : ConvertText.CloneSkillQuestion(skill.Name, word);
        if (!await ConfirmAsync(question, cancellationToken, notes.Count > 0 ? string.Join(" ", notes) : null).ConfigureAwait(false))
        {
            Sink.Notice(KeptNotice);
            return false;
        }

        if (!await StillTrustedAsync(skill, cancellationToken).ConfigureAwait(false))
        {
            Sink.Error(ConvertText.ProjectCloneChangedError(skill.Name));
            return false;
        }

        var saved = CustomCommandEditor.Save(commandRoots, scope, name, source.Body, source.Description, escape: false);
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

        var gone = await Task.Run(() => SkillEditor.Recycle(roots, skill, bin, forGoodOnNoBin: false), cancellationToken).ConfigureAwait(false);
        if (gone.Outcome == SkillEditOutcome.NoBin)
        {
            // No bin there after all: nothing went, and nothing is deleted for good behind the question's back.
            if (!await ConfirmAsync(ConvertText.ConvertSkillQuestion(skill.Name, word), cancellationToken, ConvertText.SkillForGoodNote(FileText.RecycleNoBinHere)).ConfigureAwait(false))
            {
                Sink.Notice(ConvertText.OriginalKeptNotice(word));
                return true;
            }

            gone = await Task.Run(() => SkillEditor.Recycle(roots, skill, bin: null), cancellationToken).ConfigureAwait(false);
            noBin = true;
        }

        if (noBin && gone.Outcome == SkillEditOutcome.Deleted)
        {
            gone = gone with { Way = DeleteWay.DeletedNoBin };   // the drive has no bin: said so, as the project delete says it
        }

        if (gone.Outcome == SkillEditOutcome.Deleted)
        {
            _records?.Deleted(skill.Scope, skill.FolderName);
            Sink.Notice(ConvertText.SkillConvertedNotice(skill.Name, word, gone.Way, link) + shadow);
        }
        else
        {
            Sink.Error(ConvertText.OriginalKeptError(word, ConvertText.SkillKeptReason(gone)));
        }

        return true;
    }

    // A project skill's trust, read again off the pane's task (2026-11-29, #17, as CopyProjectAsync does); the user's own scopes always pass.
    private async Task<bool> StillTrustedAsync(Skill skill, CancellationToken cancellationToken) =>
        skill.Scope != SkillScope.Project || _catalog is not { } catalog
        || await Task.Run(() => catalog.StillTrusted(skill), cancellationToken).ConfigureAwait(false);

    // Whether the skill's folder is itself a link (a junction or symlink): its delete removes only the link.
    private static bool IsLinkedFolder(string directory)
    {
        try
        {
            var info = new DirectoryInfo(Path.TrimEndingDirectorySeparator(directory));
            return info.Exists && (info.Attributes & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    // The shared read's refusal in the page's words (2026-11-29, #18): a SKILL.md over the cap with its size, a gone one, else the detail.
    private string UnreadableReason(Skill skill, SkillCatalog.ReadResult failed)
    {
        switch (failed.Outcome)
        {
            case SkillCatalog.ReadOutcome.TooBig:
                try
                {
                    return SkillText.SkillMdTooBigRefusal(new FileInfo(skill.FilePath).Length, ProjectSkillTrust.MaxSkillFileBytes);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return ex.Message;
                }

            case SkillCatalog.ReadOutcome.Missing:
                return MissingError(skill.Name);
            default:
                return failed.Detail.Length > 0 ? failed.Detail : CustomCommandText.UnreadSkillFrontmatter;
        }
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
