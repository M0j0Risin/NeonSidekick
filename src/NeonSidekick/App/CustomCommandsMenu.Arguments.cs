using NeonSidekick.CustomCommands;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The argument editor (2026-12-12, the user's ask: edit a custom command's arguments from the TUI; the mockups agreed that day, the
/// <see cref="BrowserLinksMenu"/> shape): one list of the file's declared arguments, each a name, required or optional and of a type (open, numeric
/// or quoted, 2026-12-13), with buttons to add, rename, mark, type, remove and save. Save writes both frontmatter keys so they always match (<see cref="CustomCommandEditor.SetArguments"/>),
/// the body never touched; the band says how often the body uses each name. Nothing is written until save, and Esc with changes asks the app's
/// unsaved-changes question.
/// </summary>
internal sealed partial class CustomCommandsMenu
{
    /// <summary>
    /// The editor's buttons in the order drawn: add, name, required, type, remove, save; then type's second key, <c>q</c> (2026-12-13: the quoted
    /// button's key until then, kept so the habit works), drawn nowhere and last, so a click's index is the drawn one's. Each answers its bare
    /// letter (no filter). Pinned.
    /// </summary>
    public static readonly IReadOnlyList<MenuButton> ArgumentButtons =
    [
        new(CustomCommandText.AddArgumentButton, CustomCommandText.AddArgumentKey),
        new(CustomCommandText.NameArgumentButton, CustomCommandText.NameArgumentKey),
        new(CustomCommandText.RequiredButton, CustomCommandText.RequiredKey),
        new(CustomCommandText.TypeButton, CustomCommandText.TypeKey),
        new(CustomCommandText.RemoveArgumentButton, CustomCommandText.RemoveArgumentKey),
        new(CustomCommandText.SaveArgumentsButton, CustomCommandText.SaveArgumentsKey),
        new MenuButton(CustomCommandText.TypeButton, CustomCommandText.TypeAltKey) { Hidden = true },
    ];

    private const int AddArgument = 0;
    private const int NameArgument = 1;
    private const int RequiredArgument = 2;
    private const int TypeArgument = 3;
    private const int RemoveArgument = 4;
    private const int SaveArguments = 5;
    private const int TypeArgumentAlt = 6;

    /// <summary>The type after <paramref name="kind"/> as <c>t</c> steps it (2026-12-13): open → numeric → quoted → open.</summary>
    public static ArgumentKind NextKind(ArgumentKind kind) => kind switch
    {
        ArgumentKind.Open => ArgumentKind.Numeric,
        ArgumentKind.Numeric => ArgumentKind.Quoted,
        _ => ArgumentKind.Open,
    };

    /// <summary>
    /// The editor's rows (2026-12-12): number, name, its hint token, required or optional and the type (numeric or quoted; nothing for open), the
    /// columns lined up; a name the app can't
    /// use marked <c>⚠</c> with what to do. Escaped markup. Pure.
    /// </summary>
    public static IReadOnlyList<string> ArgumentRows(IReadOnlyList<CommandArgument> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        int names = arguments.Select(a => TextCells.Width(a.Name)).DefaultIfEmpty(0).Max();
        int tokens = arguments.Select(a => TextCells.Width(a.Token)).DefaultIfEmpty(0).Max();
        int numbers = arguments.Count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        return [.. arguments.Select((a, i) =>
        {
            string number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(numbers);
            if (!CommandArguments.Usable(arguments, i))
            {
                return Markup.Escape(number + "  ⚠ " + a.Name + "  ") + Theme.DimMarkup(CustomCommandText.NotANameRow);
            }

            string flags = (a.Required ? CustomCommandText.RequiredWord : CustomCommandText.OptionalWord) + (a.Kind switch
            {
                ArgumentKind.Quoted => " · " + CustomCommandText.QuotedWord,
                ArgumentKind.Numeric => " · " + CustomCommandText.NumericWord,
                _ => "",
            });
            return Markup.Escape(number + "  " + a.Name.PadRight(names) + "  " + a.Token.PadRight(tokens) + "  ") + Theme.DimMarkup(flags);
        })];
    }

    /// <summary>
    /// The band under the editor for the row at <paramref name="index"/>: the word it gets and its uses in <paramref name="body"/>
    /// (<see cref="CustomCommandTemplate.NamedUses"/>), the quoting line on a quoted row, the number line on a numeric one (2026-12-13), the order warning on a required row after an optional
    /// one; an unusable row's band says its slot still takes its word. Null past the rows. Pure.
    /// </summary>
    public static MenuFooter? ArgumentBand(string word, IReadOnlyList<CommandArgument> arguments, int index, string body)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(body);
        if (index < 0 || index >= arguments.Count)
        {
            return null;
        }

        if (!CommandArguments.Usable(arguments, index))
        {
            return new MenuFooter(CustomCommandText.UnusableBand(index + 1));
        }

        var argument = arguments[index];
        var uses = CustomCommandTemplate.NamedUses(body, [.. arguments.Where((_, i) => CommandArguments.Usable(arguments, i)).Select(a => a.Name)]);
        var lines = new List<string> { CustomCommandText.ArgumentWordBand(argument.Name, index + 1, uses.GetValueOrDefault(argument.Name)) };
        if (argument.Kind == ArgumentKind.Quoted)
        {
            lines.Add(CustomCommandText.QuotedBand(word));
        }
        else if (argument.Kind == ArgumentKind.Numeric)
        {
            lines.Add(CustomCommandText.NumericBand(word));
        }

        if (CommandArguments.AfterOptional(arguments, index))
        {
            lines.Add(CustomCommandText.OrderBand);
        }

        return new MenuFooter(string.Join('\n', lines)) { KeepLines = true };
    }

    /// <summary>
    /// The editor's page (2026-12-12): its title (a <c>●</c> while <paramref name="unsaved"/>), the live usage as the caption with the old hint
    /// under it when it didn't match (<paramref name="oldHint"/>), the rows or the no-arguments row, the buttons, the bands. Pure.
    /// </summary>
    public static MenuPage ArgumentsPage(string word, IReadOnlyList<CommandArgument> arguments, string? oldHint, string body, bool unsaved)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        bool empty = arguments.Count == 0;
        string caption = CustomCommandText.ArgumentsUsage(word, CommandArguments.Hint(arguments)) + (oldHint is null ? "" : "\n" + CustomCommandText.ArgumentsHintMismatch(oldHint));
        IReadOnlyList<string> rows = empty ? [Theme.DimMarkup(CustomCommandText.NoArgumentsRow(word))] : ArgumentRows(arguments);
        return new MenuPage(CustomCommandText.ArgumentsTitle(word, unsaved), rows, empty ? CustomCommandText.ArgumentsEmptyKeys : CustomCommandText.ArgumentsKeys)
        {
            Buttons = ArgumentButtons,
            Caption = caption,
            CaptionKeepLines = true,
            Placeholder = empty,
            SpaceToggles = !empty,
            Moves = !empty,
            Footer = (_, row) => empty ? null : ArgumentBand(word, arguments, row, body),
        };
    }

    // The editor over one command's file: read it (a frontmatter that doesn't read keeps it shut), edit the list, save or leave. True when the
    // file was saved, or found gone (the caller scans again); false when nothing changed.
    private async Task<bool> ArgumentsAsync(CustomCommand command, CancellationToken cancellationToken)
    {
        if (ReadForView(command.FilePath) is not { } opened)
        {
            Sink.Error(CustomCommandText.MissingError(command.Word));
            return true;
        }

        var file = CustomCommandFile.Read(opened);
        if (file.FrontmatterWarning is not null)
        {
            Sink.Notice(CustomCommandText.FixFrontmatterFirst);
            return false;
        }

        var read = CommandArguments.Read(file.RawArguments, file.ArgumentHint);
        var original = read.Arguments.ToList();
        var list = original.ToList();
        string? oldHint = read.HintMatched ? null : file.ArgumentHint;
        int cursor = 0;
        while (true)
        {
            bool unsaved = !list.SequenceEqual(original);
            var page = ArgumentsPage(command.Word, list, oldHint, file.Body, unsaved);
            bool save = false;
            if (await _pane.PickAsync(page, Math.Clamp(cursor, 0, Math.Max(0, list.Count - 1)), cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                if (_pane.Dismissed || !unsaved)
                {
                    return false;   // a dismissed pane leaves without writing; nothing changed goes straight back
                }

                var leave = new MenuPage(SettingsMenu.LeaveQuestion(CustomCommandText.ArgumentsLeaveName(command.Word)), SettingsMenu.LeaveRows, SettingsMenu.LeaveKeys) { Question = true };
                int? choice = (await _pane.PickAsync(leave, 0, cancellationToken).ConfigureAwait(false))?.Row;
                if (_pane.Dismissed || choice == 2)
                {
                    return false;   // Discard
                }

                if (choice != 1)
                {
                    continue;   // Keep editing (Esc too)
                }

                save = true;
            }
            else
            {
                cursor = Math.Max(0, pick.Row);
                if (pick.Button == AddArgument)
                {
                    if (await TypeArgumentNameAsync(page, cursor, "", null, cancellationToken).ConfigureAwait(false) is { } added)
                    {
                        if (CommandArguments.NameRefusal(list, added, -1) is { } refused)
                        {
                            _pane.Error(refused);
                        }
                        else
                        {
                            cursor = list.Count == 0 ? 0 : Math.Min(cursor + 1, list.Count);
                            list.Insert(cursor, new CommandArgument(added));
                        }
                    }

                    continue;
                }

                if (pick.Button == SaveArguments)
                {
                    save = true;   // before the no-arguments guard (2026-12-13, review #22): removing every argument, then s, saves none
                }
                else if (list.Count == 0 || cursor >= list.Count)
                {
                    continue;   // the no-arguments row: only add
                }
                else if (pick.Move != 0)
                {
                    var at = list[cursor];
                    int to = pick.Move == int.MinValue ? 0 : pick.Move == int.MaxValue ? list.Count - 1 : Math.Clamp(cursor + pick.Move, 0, list.Count - 1);
                    list.RemoveAt(cursor);
                    list.Insert(to, at);
                    cursor = to;
                }
                else if (pick.Button == RequiredArgument || pick.Toggle)
                {
                    list[cursor] = list[cursor] with { Required = !list[cursor].Required };
                }
                else if (pick.Button is TypeArgument or TypeArgumentAlt)
                {
                    list[cursor] = list[cursor] with { Kind = NextKind(list[cursor].Kind) };
                }
                else if (pick.Button == RemoveArgument || pick.Remove)
                {
                    list.RemoveAt(cursor);
                    cursor = Math.Min(cursor, Math.Max(0, list.Count - 1));
                }
                else
                {
                    // n, or Enter on a row: a new name for it, warned when the body uses the old one.
                    var at = list[cursor];
                    int uses = CommandArguments.Usable(list, cursor) ? CustomCommandTemplate.NamedUses(file.Body, [at.Name]).GetValueOrDefault(at.Name) : 0;
                    string? warning = uses > 0 ? CustomCommandText.RenameUsesWarning(at.Name, uses) : null;
                    if (await TypeArgumentNameAsync(page, cursor, at.Name, warning, cancellationToken).ConfigureAwait(false) is { } renamed && renamed != at.Name)
                    {
                        if (CommandArguments.NameRefusal(list, renamed, cursor) is { } refused)
                        {
                            _pane.Error(refused);
                        }
                        else
                        {
                            list[cursor] = at with { Name = renamed };
                        }
                    }
                }
            }

            if (!save)
            {
                continue;
            }

            if (CommandArguments.FirstUnusable(list) is { } bad)
            {
                _pane.Error(CustomCommandText.ArgumentsSaveBlocked(bad.Name));
                continue;
            }

            // The theme editor's check: the file changed on disk since the editor opened asks before the save goes into it.
            if (ReadForView(command.FilePath) is { } now && !string.Equals(now, opened, StringComparison.Ordinal)
                && !await ConfirmAsync(CustomCommandText.ArgumentsChangedPrompt(command.Word), cancellationToken).ConfigureAwait(false))
            {
                Sink.Notice(ChatScreen.KeptNotice);
                continue;
            }

            var result = CustomCommandEditor.SetArguments(_roots(), command.Scope, command.FilePath, list);
            if (result.Outcome != CustomCommandEditOutcome.Saved)
            {
                Sink.Error(Refusal(result));
                return result.Outcome == CustomCommandEditOutcome.Missing;
            }

            Sink.Notice(CustomCommandText.ArgumentsSavedNotice(command.Word, CommandArguments.Hint(list)));
            return true;
        }
    }

    // A name typed on the input row under the list: the rule in the band, a rename's warning over it; null on Esc or an empty line.
    private async Task<string?> TypeArgumentNameAsync(MenuPage page, int row, string initial, string? warning, CancellationToken cancellationToken)
    {
        var slot = page with
        {
            Hint = SettingsMenu.EditKeys,
            Footer = (_, _) => new MenuFooter(warning is null ? CustomCommandText.ArgumentNameTitle : warning + "\n" + CustomCommandText.ArgumentNameTitle) { KeepLines = true },
        };
        var typed = await _pane.EditAsync(slot, row, _input, initial, allowEmpty: false, cancellationToken).ConfigureAwait(false);
        return typed is InputResult.Submitted { Text: var text } && text.Trim().Length > 0 ? text.Trim() : null;
    }
}
