using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Skills;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>/skills</c>' <c>new skill…</c> › <c>draft with the model</c>'s way to answer (2026-11-30, Item #27, the user's ask):
/// <c>draft_skill(instructions)</c>, offered on that one-off request only and never run; its call is read from the response
/// (<see cref="Read"/>), as <see cref="SuggestCategoriesTool"/>'s is. Never offered to the conversation's model, so the tool catalog, plan
/// mode and <c>/tools</c> don't know it.
/// </summary>
public sealed class DraftSkillTool : AIFunction
{
    /// <summary>The answer's name. Pinned.</summary>
    public const string AnswerName = "draft_skill";

    /// <summary>Its one parameter.</summary>
    public const string InstructionsParameter = "instructions";

    private static readonly JsonElement Schema = ToolSchema.Parse(
        """
        {
          "type": "object",
          "properties": {
            "instructions": { "type": "string", "description": "The Markdown body of the SKILL.md, with no frontmatter." }
          },
          "required": ["instructions"]
        }
        """);

    public override string Name => AnswerName;

    public override string Description => SkillDraftText.ToolDescription;

    public override JsonElement JsonSchema => Schema;

    /// <summary>The calls a model writes out as text are caught for this answer (a long argument written inline is the likely miss).</summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<string> Parameters)> WrittenCalls { get; } = [(AnswerName, [InstructionsParameter])];

    /// <summary>Never run: the request reads the call.</summary>
    protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) =>
        ValueTask.FromResult<object?>("Recorded.");

    /// <summary>The instructions, trimmed; empty when missing. Pure.</summary>
    public static string Read(IDictionary<string, object?>? arguments) =>
        arguments is null ? "" : ToolArguments.ReadString(new AIFunctionArguments(arguments), InstructionsParameter).Trim();
}
