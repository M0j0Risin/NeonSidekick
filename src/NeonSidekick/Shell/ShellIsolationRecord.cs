using System.Text.Json.Serialization;

namespace NeonSidekick.Shell;

/// <summary>
/// A profile's <c>configs/shell-isolation.json</c> (2026-11-30, the shell sandboxing plan's §4, Windows only): the profile's container id (a
/// GUID made at the first isolated launch, never a hash of the profile's name, so a rename keeps it and a copy never shares it), every folder
/// granted to it, and the copies of the app holding it. Written atomically before each entry is set and trimmed only after one is removed, so a
/// crash mid-grant leaves a record the next reconcile finds. Machine-local: <c>SettingsArchive</c> leaves it out of an export.
/// Since 2026-12-24 <c>shell-isolation-hosts.json</c> beside it is the same for <i>Isolation network</i>'s <c>hosts</c>, a container of its own, so
/// its firewall rules never touch the other modes.
/// </summary>
public sealed class ShellIsolationRecord
{
    /// <summary>The container's id; its name is <see cref="ShellContainer.NamePrefix"/> and this.</summary>
    public string? ContainerId { get; set; }

    /// <summary>
    /// The id a purge took <see cref="ContainerId"/> out to (2026-12-24, <c>hosts</c>'s record alone): the next container takes it back, and a
    /// container's SID comes from its name, so the firewall rules an administrator made for it still fit.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RulesId { get; set; }

    /// <summary>
    /// The ids a <c>hosts</c> record whose JSON broke still named (2026-12-25, the review's #18): the next container has a new one, and the firewall
    /// rules an administrator made for these can still be offered for removal. Never pruned: one whose rules are gone is simply not offered.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? LeftRules { get; set; }

    /// <summary>The folders granted, each once.</summary>
    public List<ShellGrantEntry> Grants { get; set; } = [];

    /// <summary>The copies of the app that have isolation in force on this profile, each with the folders it wants.</summary>
    public List<ShellHolder> Holders { get; set; } = [];
}

/// <summary>One granted folder: its path (relative to the profile folder when inside it, so a rename that moves the folder still finds it), the access, and whether its removal waits on a running job.</summary>
public sealed class ShellGrantEntry
{
    /// <summary>The folder: absolute, or relative to the profile folder when <see cref="Relative"/>.</summary>
    public string Folder { get; set; } = "";

    /// <summary>Whether <see cref="Folder"/> is relative to the profile folder.</summary>
    public bool Relative { get; set; }

    /// <summary>Modify (the working folder) rather than read and execute (a read folder).</summary>
    public bool Modify { get; set; }

    /// <summary>No one wants it, but a job of the container still runs: taken at the next reconcile after the jobs end.</summary>
    public bool Pending { get; set; }
}

/// <summary>A copy of the app holding the profile's isolation: its process id and start time (so a reused id never passes for it), and the folders it wants, keyed as <see cref="ShellGrantEntry"/>'s.</summary>
public sealed class ShellHolder
{
    /// <summary>The process id.</summary>
    public int Pid { get; set; }

    /// <summary>The process's start time, UTC ticks.</summary>
    public long Started { get; set; }

    /// <summary>The folders it wants, each as <c>m|</c> or <c>r|</c> (modify or read) and the record's key.</summary>
    public List<string> Folders { get; set; } = [];
}

/// <summary>The source-generated context for <see cref="ShellIsolationRecord"/> (the shell area had none: <c>ShellRecords</c> writes text lines). Reflection serialisation is off.</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(ShellIsolationRecord))]
public sealed partial class ShellJsonContext : JsonSerializerContext;
