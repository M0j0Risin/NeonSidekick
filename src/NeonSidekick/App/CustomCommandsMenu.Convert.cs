using NeonSidekick.CustomCommands;
using NeonSidekick.Files;
using NeonSidekick.Skills;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// A command made a skill (2026-11-28, Item #14 of the /usage cleanup, the user's idea): the page's <c>convert to skill</c> (the skill written, then
/// the command's file to the bin, asked) and <c>clone as skill</c> (the file kept). The file is read afresh (<see cref="SkillCommandConversion.FromCommand"/>),
/// the name kebab-cased (<c>/frontend:component</c> → <c>frontend-component</c>) and asked again in the row when taken, the skill written through
/// <see cref="SkillEditor.Create"/> in the same scope and recorded as the user's. Refused under a running reply (it writes a skill a turn may load),
/// and with the refusals <see cref="SkillEditor.Create"/> would give checked before the question where they can be. Offered while <c>Agent skills</c>
/// is off (the user's call): the line then says the model isn't offered it yet.
/// </summary>
internal sealed partial class CustomCommandsMenu
{
    private readonly Func<SkillRoots>? _skillRoots;
    private readonly SkillRecords? _records;
    private readonly Func<bool>? _skillsOn;
    private readonly Func<bool>? _externalSkills;

    /// <summary>
    /// The convert or clone (2026-11-28): the checks (a running reply, the file, blank or too long, global skills off, the name), a yes with its notes
    /// on the caption, the skill written and recorded, and on a convert the command's file through the bin. A delete refused after a good write says
    /// so and keeps both. True when the commands may have changed.
    /// </summary>
    /// <remarks>
    /// Since 2026-11-29 (the review of 48472034's #36, #39, #51): a file whose frontmatter didn't read is only cloned, its warning on the caption;
    /// the bin is probed (the file's folder) off the pane's task with its reason on the caption, the delete runs off it too, and a late no-bin is
    /// asked again before the file goes for good.
    /// </remarks>
    private async Task<bool> ToSkillAsync(CustomCommand command, bool convert, MenuPage page, int row, ReplyRun reply, CancellationToken cancellationToken)
    {
        if (reply.Running)
        {
            Sink.Notice(SettingsMenu.NotWhileReplyRunsNotice);
            return false;
        }

        string word = command.Word;
        if (SkillCommandConversion.FromCommand(command.FilePath, out var refused, out string detail) is not { } source)
        {
            Sink.Error(Refusal(new CustomCommandEditResult(refused, command.Name, command.Scope, command.FilePath, detail)));
            return refused == CustomCommandEditOutcome.Missing;
        }

        if (source.Instructions.Trim().Length == 0)
        {
            Sink.Error(ConvertText.BlankCommandError(word));
            return false;
        }

        if (source.Instructions.Length > SkillEditor.MaxInstructionChars)
        {
            Sink.Error(ConvertText.TooLongCommandError(word));
            return false;
        }

        if (source.Description.Length == 0)
        {
            Sink.Error(ConvertText.NoDescriptionError(word));
            return false;
        }

        if (convert && source.FrontmatterWarning is not null)
        {
            Sink.Error(ConvertText.FrontmatterConvertError(word));
            return false;
        }

        var roots = _skillRoots!();
        var scope = SkillCommandConversion.SkillScopeOf(command.Scope);
        if (roots.Hides(scope))
        {
            Sink.Error(ConvertText.GlobalOffError(word));
            return false;
        }

        bool external = _externalSkills?.Invoke() ?? false;
        if (await SkillNameAsync(page, row, SkillsMenu.KebabName(command.Name), roots, scope, external, cancellationToken).ConfigureAwait(false) is not { } name)
        {
            return false;
        }

        var notes = new List<string>();
        if (source.LivePlaceholders.Count > 0)
        {
            notes.Add(ConvertText.PlaceholdersNote(source.LivePlaceholders));
        }

        if (source.DroppedKeys.Count > 0)
        {
            notes.Add(ConvertText.CommandKeysNote(source.DroppedKeys));
        }

        if (source.FrontmatterWarning is { } warning)
        {
            notes.Add(ConvertText.FrontmatterWarningNote(warning));
        }

        // The way, decided once: the yes below is to this question. The bin judges a folder, so the file's own is probed.
        IRecycleBin? bin = null;
        bool noBin = false;
        if (convert)
        {
            string? why = null;
            if (_bin() is { } recycle)
            {
                string folder = Path.GetDirectoryName(Path.GetFullPath(command.FilePath))!;
                if (await Task.Run(() => recycle.Probe(folder), cancellationToken).ConfigureAwait(false) is { } probed)
                {
                    noBin = probed.Outcome == RecycleOutcome.NoBin;
                    why = noBin || probed.Message.Length == 0 ? FileText.RecycleNoBinHere : probed.Message;
                }
                else
                {
                    bin = recycle;
                }
            }

            if (bin is null)
            {
                notes.Add(ConvertText.CommandForGoodNote(why));
            }
        }

        string question = convert ? ConvertText.ConvertCommandQuestion(word, name) : ConvertText.CloneCommandQuestion(word, name);
        if (!await ConfirmAsync(question, cancellationToken, notes.Count > 0 ? string.Join(" ", notes) : null).ConfigureAwait(false))
        {
            Sink.Notice(ChatScreen.KeptNotice);
            return false;
        }

        var created = SkillEditor.Create(roots, scope, name, source.Description, source.Instructions, external);
        if (created.Outcome != SkillEditOutcome.Created)
        {
            Sink.Error(SkillRefusal(created, word));
            return false;
        }

        _records?.Edited(roots, created, SkillActors.User);
        string off = _skillsOn?.Invoke() == false ? " " + ConvertText.SkillsOffNote : "";
        if (!convert)
        {
            Sink.Notice(ConvertText.CommandClonedNotice(word, name, scope) + off);
            return true;
        }

        var commandRoots = _roots();
        var gone = await Task.Run(() => CustomCommandEditor.Delete(commandRoots, command.Scope, command.FilePath, bin, forGoodOnNoBin: false), cancellationToken).ConfigureAwait(false);
        if (gone.Outcome == CustomCommandEditOutcome.NoBin)
        {
            // No bin there after all: nothing went, and nothing is deleted for good behind the question's back.
            if (!await ConfirmAsync(question, cancellationToken, ConvertText.CommandForGoodNote(FileText.RecycleNoBinHere)).ConfigureAwait(false))
            {
                Sink.Notice(ConvertText.OriginalKeptNotice(ConvertText.SkillWritten(name)) + off);
                return true;
            }

            gone = await Task.Run(() => CustomCommandEditor.Delete(commandRoots, command.Scope, command.FilePath, bin: null), cancellationToken).ConfigureAwait(false);
            noBin = true;
        }

        if (noBin && gone.Outcome == CustomCommandEditOutcome.Deleted)
        {
            gone = gone with { Way = DeleteWay.DeletedNoBin };
        }

        if (gone.Outcome == CustomCommandEditOutcome.Deleted)
        {
            Sink.Notice(ConvertText.CommandConvertedNotice(word, name, scope, gone.Way) + off);
        }
        else
        {
            Sink.Error(ConvertText.OriginalKeptError(ConvertText.SkillWritten(name), ConvertText.CommandKeptReason(gone)));
        }

        return true;
    }

    // The skill's name: the proposal when no root holds it, else typed in the row (kebab-cased, as /skills' rename does), prefilled, until one is free or Esc.
    private async Task<string?> SkillNameAsync(MenuPage page, int row, string proposed, SkillRoots roots, SkillScope scope, bool external, CancellationToken cancellationToken)
    {
        string name = proposed;
        bool typedOnce = false;
        while (true)
        {
            string? refusal = name.Length == 0 ? (typedOnce ? ConvertText.SkillBadNameError : null)
                : !SkillFrontmatter.IsValidName(name) ? ConvertText.SkillBadNameError
                : Directory.Exists(Path.Combine(roots.Of(scope), name)) || File.Exists(Path.Combine(roots.Of(scope), name)) ? ConvertText.SkillNameTakenError(name, scope)
                : SkillEditor.Find(roots, name, external) is { } at ? ConvertText.SkillNameTakenError(name, at)
                : null;
            if (name.Length > 0 && refusal is null)
            {
                return name;
            }

            if (refusal is not null)
            {
                Sink.Error(refusal);
            }

            var typed = await _pane.EditAsync(page with { Hint = SettingsMenu.EditKeys }, row, _input, name, allowEmpty: false, cancellationToken).ConfigureAwait(false);
            if (typed is not InputResult.Submitted { Text: var text } || string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            name = SkillsMenu.KebabName(text);
            typedOnce = true;
        }
    }

    /// <summary><see cref="SkillEditor.Create"/>'s refusal in this page's words: nothing was written.</summary>
    internal static string SkillRefusal(SkillEditResult result, string word)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Outcome switch
        {
            SkillEditOutcome.EmptyInstructions => ConvertText.BlankCommandError(word),
            SkillEditOutcome.InstructionsTooLong => ConvertText.TooLongCommandError(word),
            SkillEditOutcome.EmptyDescription or SkillEditOutcome.DescriptionTooLong => ConvertText.NoDescriptionError(word),
            SkillEditOutcome.GlobalOff => ConvertText.GlobalOffError(word),
            SkillEditOutcome.BadName => ConvertText.SkillBadNameError,
            SkillEditOutcome.Exists or SkillEditOutcome.ExistsElsewhere or SkillEditOutcome.Disabled or SkillEditOutcome.ExternalReadOnly => ConvertText.SkillNameTakenError(result.Name, result.Scope),
            _ => ConvertText.SkillWriteFailedError(result.Detail),
        };
    }
}
