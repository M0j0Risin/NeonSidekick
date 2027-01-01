namespace NeonSidekick.Llm;

/// <summary>
/// The mention signs a turn's rules explain (2026-12-29, the user's ask: "does the model interpret them correctly?"): those whose <c>Mentions</c>
/// switch is on and whose tools the turn offers (<c>ChatScreen.ComposeTurnTools</c>). One value through the rules' plumbing
/// (<see cref="TurnRules"/>, <c>Assistant.DefaultRules</c>, <c>SystemPromptFacts</c>), <see cref="ServerWrites"/>' shape. A bot, an advisor and
/// headless have none: nobody picks from a list there.
/// </summary>
[Flags]
public enum MentionSigns
{
    None = 0,

    /// <summary><c>@path</c>, a file or folder of the working directory.</summary>
    File = 1,

    /// <summary><c>#name</c>, a skill.</summary>
    Skill = 2,

    /// <summary><c>$name</c>, a tool.</summary>
    Tool = 4,

    /// <summary><c>%name</c>, a database connection of any family.</summary>
    Database = 8,

    /// <summary><c>^name</c>, a UNC share.</summary>
    Share = 16,

    /// <summary><c>*name</c>, a ComfyUI workflow.</summary>
    Workflow = 32,
}

/// <summary>A name a model passed with its mention sign still on (2026-12-29): the lookups try it bare once the name as written finds nothing.</summary>
public static class MentionName
{
    /// <summary><paramref name="name"/> trimmed and without one leading <paramref name="sign"/>; null when it doesn't start with one or nothing follows. Pure.</summary>
    public static string? Without(string? name, char sign)
    {
        string text = (name ?? "").Trim();
        return text.Length > 1 && text[0] == sign && text[1..].Trim() is { Length: > 0 } bare ? bare : null;
    }

    /// <summary><paramref name="text"/> trimmed and without the one pair of quotes around it (2026-12-30, the review's #23): <c>@"my shop.db"</c> keeps its own. Pure.</summary>
    public static string Unquoted(string? text)
    {
        string trimmed = (text ?? "").Trim();
        return trimmed.Length > 2 && trimmed[0] == '"' && trimmed[^1] == '"' ? trimmed[1..^1] : trimmed;
    }

    /// <summary>
    /// A path as a <c>@</c> mention spells it, bare: without its sign, its quotes or both (2026-12-30, the review's #23: the model drops the sign, as the rule
    /// asks, and may keep the pair); null when it has neither. The fence a tool's answer put round a path goes first (2027-01-01, the last-10 review's second
    /// series, its #32: a page names its download in one). Pure.
    /// </summary>
    public static string? Path(string? path)
    {
        string text = (path ?? "").Trim();
        string inside = Tools.UntrustedText.Unquoted(text), bare = Unquoted(Without(inside, '@') ?? inside);
        return bare.Length > 0 && bare != text ? bare : null;
    }
}
