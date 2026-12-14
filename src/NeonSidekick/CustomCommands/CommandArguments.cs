namespace NeonSidekick.CustomCommands;

/// <summary>
/// An argument's type as the hint marks it (2026-12-13, the user's ask and picks): open (a bare name, the default), numeric (<c>#name</c>: a
/// number) or quoted (<c>"name"</c>: a value of several words). One of the three, never numeric and quoted at once.
/// </summary>
public enum ArgumentKind
{
    Open,
    Numeric,
    Quoted,
}

/// <summary>
/// One declared argument of a custom command as the <c>/commands</c> argument editor holds it (2026-12-12, the user's ask): its name as written,
/// whether the hint marks it required (<c>&lt;…&gt;</c>, else <c>[…]</c>) and its type (<see cref="ArgumentKind"/>, 2026-12-13; a quoted flag until
/// then). The marks only change how the hint reads: typed text is cut into words the same way whatever they say, and nothing is checked at run time.
/// </summary>
public sealed record CommandArgument(string Name, bool Required = false, ArgumentKind Kind = ArgumentKind.Open)
{
    /// <summary>The hint's token: <c>&lt;subject&gt;</c>, <c>["style"]</c>, <c>[#words]</c>.</summary>
    public string Token
    {
        get
        {
            string inner = Kind switch
            {
                ArgumentKind.Quoted => "\"" + Name + "\"",
                ArgumentKind.Numeric => "#" + Name,
                _ => Name,
            };
            return Required ? "<" + inner + ">" : "[" + inner + "]";
        }
    }
}

/// <summary>
/// The argument list the editor opens on (<see cref="CommandArguments.Read"/>): the arguments in the file's order, and whether the file's hint
/// matched them token for token (false: every one starts optional and open, and the old hint is shown as one Save replaces).
/// </summary>
public sealed record CommandArgumentsRead(IReadOnlyList<CommandArgument> Arguments, bool HintMatched);

/// <summary>
/// A command's <c>arguments</c> and <c>argument-hint</c> as one list (2026-12-12, the user's ask: edit them from the TUI, the app writing both so
/// they always match): the names as declared, each with its required mark and type read off the hint by position. Pure.
/// </summary>
public static class CommandArguments
{
    /// <summary>
    /// The list from <paramref name="names"/> (the raw names, <see cref="CustomCommandFileText.RawArguments"/>) and <paramref name="hint"/>:
    /// where the hint's tokens are exactly the names in order, each takes its marks from its token; otherwise every one starts optional and
    /// open (<see cref="CommandArgumentsRead.HintMatched"/> false; true with no hint at all, which has nothing to show as replaced).
    /// </summary>
    public static CommandArgumentsRead Read(IReadOnlyList<string> names, string? hint)
    {
        ArgumentNullException.ThrowIfNull(names);
        IReadOnlyList<CommandArgument>? tokens = hint is null ? [] : Tokens(hint);
        bool matched = tokens is not null && tokens.Count == names.Count
            && tokens.Select((t, i) => string.Equals(t.Name, names[i], StringComparison.Ordinal)).All(same => same);
        var arguments = names.Select((name, i) => matched ? tokens![i] with { Name = name } : new CommandArgument(name)).ToList();
        return new CommandArgumentsRead(arguments, matched || string.IsNullOrWhiteSpace(hint));
    }

    /// <summary>
    /// The tokens of <paramref name="hint"/>, split on white space: each <c>&lt;…&gt;</c> or <c>[…]</c> around a name, a <c>"name"</c> or a
    /// <c>#name</c> (2026-12-13; never both marks, so <c>#"name"</c> and <c>"#name"</c> aren't tokens); null when any token isn't one (free text, Claude's <c>[issue] [branch] …</c> with words past the names). Pure.
    /// </summary>
    public static IReadOnlyList<CommandArgument>? Tokens(string hint)
    {
        ArgumentNullException.ThrowIfNull(hint);
        var tokens = new List<CommandArgument>();
        foreach (string token in hint.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length < 3 || !((token[0] == '<' && token[^1] == '>') || (token[0] == '[' && token[^1] == ']')))
            {
                return null;
            }

            string inner = token[1..^1];
            var kind = inner.Length >= 2 && inner[0] == '"' && inner[^1] == '"' ? ArgumentKind.Quoted
                : inner.Length >= 2 && inner[0] == '#' ? ArgumentKind.Numeric
                : ArgumentKind.Open;
            string name = kind switch { ArgumentKind.Quoted => inner[1..^1], ArgumentKind.Numeric => inner[1..], _ => inner };
            if (!CustomCommandFile.IsArgumentName(name))
            {
                return null;
            }

            tokens.Add(new CommandArgument(name, token[0] == '<', kind));
        }

        return tokens;
    }

    /// <summary>The hint for <paramref name="arguments"/>: their tokens joined by one space; null for none.</summary>
    public static string? Hint(IReadOnlyList<CommandArgument> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments.Count == 0 ? null : string.Join(' ', arguments.Select(a => a.Token));
    }

    /// <summary>
    /// Whether the argument at <paramref name="index"/> is one the app can use: a name (<see cref="CustomCommandFile.IsArgumentName"/>) that
    /// no row before it holds. Pure.
    /// </summary>
    public static bool Usable(IReadOnlyList<CommandArgument> arguments, int index)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string name = arguments[index].Name;
        return CustomCommandFile.IsArgumentName(name) && !arguments.Take(index).Any(a => string.Equals(a.Name, name, StringComparison.Ordinal));
    }

    /// <summary>The first argument the app can't use (<see cref="Usable"/>), or null when every one is.</summary>
    public static CommandArgument? FirstUnusable(IReadOnlyList<CommandArgument> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return Enumerable.Range(0, arguments.Count).Where(i => !Usable(arguments, i)).Select(i => arguments[i]).FirstOrDefault();
    }

    /// <summary>Whether a required argument at <paramref name="index"/> follows an optional one: it then needs that one typed too.</summary>
    public static bool AfterOptional(IReadOnlyList<CommandArgument> arguments, int index)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments[index].Required && arguments.Take(index).Any(a => !a.Required);
    }

    /// <summary>
    /// Why <paramref name="name"/> can't be added or given to the row at <paramref name="index"/> (-1 for a new one): not a name, or a name
    /// another row holds; null when it can. Pure.
    /// </summary>
    public static string? NameRefusal(IReadOnlyList<CommandArgument> arguments, string name, int index)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(name);
        if (!CustomCommandFile.IsArgumentName(name))
        {
            return CustomCommandText.ArgumentNotANameError(name);
        }

        return arguments.Where((a, i) => i != index && string.Equals(a.Name, name, StringComparison.Ordinal)).Any()
            ? CustomCommandText.ArgumentRepeatError(name)
            : null;
    }
}
