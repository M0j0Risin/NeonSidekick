using NeonSidekick.CustomCommands;
using NeonSidekick.Skills;

namespace NeonSidekick.Tests;

/// <summary>
/// The reads behind convert and clone (2026-11-29, the review of 48472034's #18, #19, #27, #51, #60): a skill read as the catalog reads it, a
/// command unescaped with its declared names, its fallback description unescaped, and its frontmatter warning carried.
/// </summary>
public sealed class SkillCommandConversionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-conversion-" + Guid.NewGuid().ToString("N"));

    public SkillCommandConversionTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private Skill SkillAt(string folder, string text, SkillScope scope = SkillScope.Profile)
    {
        string directory = Path.Combine(_dir, folder);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, SkillCatalog.FileName), text);
        return new Skill(folder, "", scope, directory);
    }

    private string CommandAt(string name, string text)
    {
        string path = Path.Combine(_dir, name + ".md");
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>A Claude-style skill with no name and a <c>when_to_use</c> reads by Claude's rules (#18): its description takes the line in.</summary>
    [Fact]
    public void FromSkill_ANamelessClaudeSkill_ReadsByClaudesRules()
    {
        var skill = SkillAt("deploy", "---\ndescription: Ships it.\nwhen_to_use: on release day\n---\n\nSteps.\n") with { ClaudeRules = true };

        var source = SkillCommandConversion.FromSkill(skill, out var failed);

        Assert.NotNull(source);
        Assert.Equal(SkillCatalog.ReadOutcome.Ok, failed.Outcome);
        Assert.Contains("Ships it.", source.Description, StringComparison.Ordinal);
        Assert.Contains("on release day", source.Description, StringComparison.Ordinal);
        Assert.Equal("Steps.", source.Body);

        var strict = SkillCommandConversion.FromSkill(skill with { ClaudeRules = false }, out var refused);
        Assert.Null(strict);
        Assert.Equal(SkillCatalog.ReadOutcome.Unparseable, refused.Outcome);
    }

    /// <summary>A skill's body is kept as written (#60): its placeholders are live, and a <c>\$</c> of its own is said to read differently.</summary>
    [Fact]
    public void FromSkill_KeepsThePlaceholdersLive_AndSaysWhenABackslashReadsDifferently()
    {
        var live = SkillCommandConversion.FromSkill(SkillAt("haiku", "---\nname: haiku\ndescription: d\n---\n\nWrite about $1 as $ARGUMENTS says.\n"), out _)!;
        Assert.Equal(["$1", "$ARGUMENTS"], live.LivePlaceholders);
        Assert.False(live.MayReadDifferently);

        var escaped = SkillCommandConversion.FromSkill(SkillAt("price", "---\nname: price\ndescription: d\n---\n\nIt costs \\$5.\n"), out _)!;
        Assert.True(escaped.MayReadDifferently);
    }

    /// <summary>A declared name's escape comes off (#19), and the fallback description is the unescaped first line (#27).</summary>
    [Fact]
    public void FromCommand_UnescapesWithTheDeclaredNames_AndTheFallbackDescription()
    {
        string path = CommandAt("greet", "---\narguments: name\n---\nGreet \\$name with \\$1.\n");

        var source = SkillCommandConversion.FromCommand(path, out _, out _)!;

        Assert.Equal("Greet $name with $1.", source.Instructions);
        Assert.Equal("Greet $name with $1.", source.Description);
        Assert.Null(source.FrontmatterWarning);
    }

    /// <summary>A frontmatter with no closing line (#51): its warning rides the result, so the menu refuses convert and names it on clone.</summary>
    [Fact]
    public void FromCommand_CarriesTheFrontmatterWarning()
    {
        string path = CommandAt("broken", "---\ndescription: half a header\nCheck the build.\n");

        var source = SkillCommandConversion.FromCommand(path, out _, out _)!;

        Assert.Equal(CustomCommandText.UnclosedFrontmatterWarning, source.FrontmatterWarning);
    }
}
