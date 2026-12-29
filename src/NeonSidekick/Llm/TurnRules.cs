using NeonSidekick.Llm.Tools;

namespace NeonSidekick.Llm;

/// <summary>
/// Which tool rules a turn's default operating rules carry (2026-10-04, the <c>/botchat</c> bots' tools): exactly the flags
/// <c>Assistant.DefaultRules</c> takes, worked out once from the tools a turn offers (<c>ChatScreen.ComposeTurnTools</c>) so the main chat and a bot read
/// them the same way. Memory, skills, the project notes and plan mode's directive are not here: each prompt decides those itself.
/// <paramref name="DatabasesPoliced"/> (2026-12-04, the police's jurisdiction) keeps the database rules' shell clause, and
/// <paramref name="ObsidianReadme"/> (2026-12-18) sends the model to the vault's README, and <paramref name="Mentions"/> (2026-12-29) explains the mention signs; last, so the positional shapes still read the same.
/// </summary>
public sealed record TurnRules(
    bool Web = false,
    bool Files = false,
    AskLimits? Ask = null,
    bool Sessions = false,
    bool Download = false,
    bool Delete = false,
    bool Mcp = false,
    bool Timers = false,
    bool Git = false,
    bool Shell = false,
    bool Police = true,
    bool Obsidian = false,
    bool ObsidianDelete = false,
    bool Sql = false,
    bool Native = false,
    bool HomeAssistant = false,
    bool Oracle = false,
    bool MySql = false,
    bool Unc = false,
    bool UncFetch = false,
    bool UncWrite = false,
    bool Docker = false,
    bool DockerWrite = false,
    bool Help = false,
    bool Sqlite = false,
    bool Postgres = false,
    bool SqliteWrite = false,
    ServerWrites ServerWrites = ServerWrites.None,
    bool Images = false,
    bool Advisors = false,
    bool Shopping = false,
    bool EventLog = false,
    AdminRules Admin = AdminRules.None,
    bool Clock = true,
    bool DuckDb = false,
    bool DuckDbWrite = false,
    bool DatabasesPoliced = true,
    bool ObsidianReadme = false,
    MentionSigns Mentions = MentionSigns.None)
{
    /// <summary>The default operating rules for <paramref name="markdown"/>: <c>Assistant.DefaultRules</c> with these flags and tools on. Pure.</summary>
    public string DefaultRules(bool markdown) =>
        Assistant.DefaultRules(markdown, tools: true, Files, Web, Ask, Sessions, Download, Delete, Mcp, Timers, Git, Shell, Police, Obsidian, ObsidianDelete, Sql, Native, HomeAssistant, Oracle, MySql, Unc, UncFetch, UncWrite, Docker, DockerWrite, Help, Sqlite, Postgres, Sqlite && SqliteWrite, ServerWrites, Images, Advisors, Shopping, EventLog, Admin, clock: Clock, duckDb: DuckDb, duckDbWrite: DuckDb && DuckDbWrite, databasesPoliced: DatabasesPoliced, obsidianReadme: ObsidianReadme, mentions: Mentions);
}
