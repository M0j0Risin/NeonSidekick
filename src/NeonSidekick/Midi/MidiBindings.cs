using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using NeonSidekick.Diagnostics;
using NeonSidekick.UI;

namespace NeonSidekick.Midi;

/// <summary>
/// One learned button and the command line it runs (2026-11-12, the MIDI plan), or the <paramref name="Action"/> it does (2026-12-26), whose
/// <paramref name="Command"/> is empty. <see cref="MidiText.Runs"/> is either as the user reads it.
/// </summary>
public sealed record MidiBinding(MidiTrigger Trigger, string Command, ButtonAction? Action = null)
{
    /// <summary>A binding to an action.</summary>
    public MidiBinding(MidiTrigger trigger, ButtonAction action)
        : this(trigger, "", action)
    {
    }

    /// <summary>Whether <paramref name="action"/> can work on <paramref name="kind"/>: a program change has no release, so it can't hold a talk (2026-12-26).</summary>
    public static bool Suits(ButtonAction action, MidiKind kind) => action != ButtonAction.TalkHold || kind != MidiKind.ProgramChange;
}

/// <summary>
/// The bindings as the file has them (2026-11-12): <paramref name="Bindings"/> in the user's order, <paramref name="Skipped"/> each
/// entry a hand edit left unusable (shown on the pane, never dropped from the file until the user saves), and the file's state.
/// </summary>
public sealed record MidiBindingSet(IReadOnlyList<MidiBinding> Bindings, IReadOnlyList<string> Skipped, MidiFileState State)
{
    public static readonly MidiBindingSet Empty = new([], [], MidiFileState.Ok);

    /// <summary>The binding for <paramref name="trigger"/>'s button, or null.</summary>
    public MidiBinding? Find(MidiTrigger trigger) => Bindings.FirstOrDefault(b => b.Trigger.SameButton(trigger));
}

/// <summary>How <c>midi.json</c> read (2026-11-12).</summary>
public enum MidiFileState
{
    Ok,

    /// <summary>Not JSON, or null: no bindings, and the next save moves it aside to <c>.bad</c> first.</summary>
    Broken,

    /// <summary>From a newer NeonSidekick: left alone, every save refused.</summary>
    Newer,

    /// <summary>There but could not be read (locked, no access): no bindings, every save refused.</summary>
    Unreadable,
}

/// <summary>What a change to the bindings did (2026-11-12).</summary>
public enum MidiSaveOutcome
{
    Saved,

    /// <summary>The file is a newer NeonSidekick's: left alone.</summary>
    Newer,

    /// <summary>The file could not be read or written (logged); nothing changed.</summary>
    Failed,

    /// <summary>The binding shown is no longer in the file (a hand edit meanwhile, 2026-11-14, the review's #9); nothing changed.</summary>
    Gone,
}

/// <summary>What <see cref="MidiBindings.Import"/> did (2026-11-12, <c>/profile push|pull midi</c>).</summary>
public enum MidiImportOutcome
{
    Done,

    /// <summary>The target's file is there but could not be read, or is a newer NeonSidekick's: left alone, nothing written.</summary>
    Unreadable,

    /// <summary>The file could not be written (logged); nothing changed.</summary>
    Failed,
}

/// <summary>What <see cref="MidiBindings.Import"/> did: its outcome, the bindings added or replaced, and those kept as the target had them.</summary>
public readonly record struct MidiImport(MidiImportOutcome Outcome, int Added, int Skipped);

/// <summary>
/// The profile's MIDI bindings (2026-11-12, the MIDI plan: a learned button and the slash command it runs), in <see cref="FileName"/>
/// beside <c>youtube.json</c>. <c>BrowserLinks</c>' shape: read on each use, a save a temp file moved over the old one, one static lock
/// for every instance (the screen and the board's thread both read), a failure logged and reported, never thrown; a broken file is moved
/// aside to <c>.bad</c> before the first write, and one from a newer version is left alone and refuses every write. An entry a hand edit
/// made unusable (a kind that isn't <c>note</c>, <c>cc</c> or <c>program</c>, a channel outside 1–16, a number outside 0–127, a command
/// that doesn't start with <c>/</c>, an action this version doesn't know) is skipped with one warning and listed in <see cref="MidiBindingSet.Skipped"/>; the file keeps it
/// until the user next saves from the <c>/midi</c> pane, so a typo is seen before it is lost (2026-11-14: <c>/midi forget</c> and an import
/// without overwrite keep it, as they never showed it). The model can't write here: the file is under the home (<c>WriteGuard</c>).
/// </summary>
public sealed class MidiBindings
{
    public const string FileName = "midi.json";

    /// <summary>The file's version; a higher one is a newer NeonSidekick's and is left alone.</summary>
    public const int Version = 1;

    private const string Category = "MIDI";

    private static readonly Lock s_gate = new();

    private readonly string _filePath;

    /// <param name="directory">The profile's directory; the file is <see cref="FileName"/> in its <c>configs</c>.</param>
    public MidiBindings(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory = Path.GetFullPath(directory);
        _filePath = Settings.Profiles.ConfigPath(Directory, FileName);
    }

    /// <summary>The profile directory the file lives in.</summary>
    public string Directory { get; }

    public string FilePath => _filePath;

    /// <summary>The bindings, the skipped entries and the file's state.</summary>
    public MidiBindingSet Load()
    {
        lock (s_gate)
        {
            return Read().Set;
        }
    }

    /// <summary>
    /// <paramref name="command"/> bound to <paramref name="trigger"/>'s button: the binding it had replaced in place, else a new one last.
    /// The skipped entries go with this save (the pane showed them), kept with <paramref name="keepSkipped"/> (2026-12-26, the last-10 review's #97:
    /// <c>/midi learn &lt;command&gt;</c> never showed them, as <see cref="Forget"/>'s doesn't). <paramref name="replaces"/> is the binding the user agreed
    /// to replace, another occurrence's perhaps (2026-12-28, <see cref="MidiBoard.BindingOf"/>); it goes, and the button's own if that is a third.
    /// </summary>
    public MidiSaveOutcome Bind(MidiTrigger trigger, string command, bool keepSkipped = false, MidiBinding? replaces = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        return Bind(new MidiBinding(trigger, command.Trim()), keepSkipped, replaces);
    }

    /// <summary><see cref="Bind(MidiTrigger, string, bool, MidiBinding?)"/> for an action (2026-12-26).</summary>
    public MidiSaveOutcome Bind(MidiTrigger trigger, ButtonAction action, bool keepSkipped = false, MidiBinding? replaces = null) =>
        Bind(new MidiBinding(trigger, action), keepSkipped, replaces);

    private MidiSaveOutcome Bind(MidiBinding binding, bool keepSkipped, MidiBinding? replaces)
    {
        var trigger = binding.Trigger;
        ArgumentNullException.ThrowIfNull(trigger);
        return Change(list =>
        {
            int at = replaces is null ? -1 : IndexOf(list, replaces);
            at = at >= 0 ? at : list.FindIndex(b => b.Trigger.SameButton(trigger));
            if (at >= 0)
            {
                list[at] = binding;
                list.RemoveAll(b => !ReferenceEquals(b, binding) && b.Trigger.SameButton(trigger));
            }
            else
            {
                list.Add(binding);
            }

            return true;
        }, keepSkipped);
    }

    /// <summary>
    /// <paramref name="shown"/> (the pane's binding, found by its button in the file as it reads now: 2026-11-14, the review's #9, so a hand
    /// edit in between never changes another) given <paramref name="command"/>. Failed when that button is no longer bound.
    /// </summary>
    public MidiSaveOutcome SetCommand(MidiBinding shown, string command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        return SetRuns(shown, command.Trim(), null);
    }

    /// <summary><see cref="SetCommand"/> for an action (2026-12-26): the command it had goes.</summary>
    public MidiSaveOutcome SetAction(MidiBinding shown, ButtonAction action) => SetRuns(shown, "", action);

    private MidiSaveOutcome SetRuns(MidiBinding shown, string command, ButtonAction? action)
    {
        ArgumentNullException.ThrowIfNull(shown);
        return Change(list =>
        {
            int index = IndexOf(list, shown);
            if (index < 0)
            {
                return false;
            }

            list[index] = list[index] with { Command = command, Action = action };
            return true;
        });
    }

    /// <summary>
    /// <paramref name="shown"/> given <paramref name="trigger"/>'s button, any other binding of that button removed, and <paramref name="replaces"/>, the
    /// one the user agreed to replace (2026-12-28); found by its button.
    /// </summary>
    public MidiSaveOutcome SetTrigger(MidiBinding shown, MidiTrigger trigger, MidiBinding? replaces = null)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(trigger);
        return Change(list =>
        {
            int index = IndexOf(list, shown);
            if (index < 0)
            {
                return false;
            }

            var moved = list[index] with { Trigger = trigger };
            list[index] = moved;
            list.RemoveAll(b => !ReferenceEquals(b, moved) && (b.Trigger.SameButton(trigger) || replaces?.Trigger.SameButton(b.Trigger) == true));
            return true;
        });
    }

    /// <summary><paramref name="shown"/> removed, found by its button (the pane's Del).</summary>
    public MidiSaveOutcome Remove(MidiBinding shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        return Change(list =>
        {
            int index = IndexOf(list, shown);
            if (index < 0)
            {
                return false;
            }

            list.RemoveAt(index);
            return true;
        });
    }

    /// <summary>
    /// <c>/midi forget N</c>: the binding at <paramref name="index"/> (0-based, the number <c>/midi list</c> shows) removed. The entries a hand
    /// edit made unusable stay in the file (2026-11-14, the review's #40 leftover): the user read only the list, never the pane that shows them.
    /// </summary>
    public MidiSaveOutcome Forget(int index) => Change(list =>
    {
        if (index < 0 || index >= list.Count)
        {
            return false;
        }

        list.RemoveAt(index);
        return true;
    }, keepSkipped: true);

    /// <summary>Where <paramref name="shown"/>'s button is bound in <paramref name="list"/> (a button is bound once per file), or -1.</summary>
    private static int IndexOf(List<MidiBinding> list, MidiBinding shown) => list.FindIndex(b => b.Trigger.SameButton(shown.Trigger));

    /// <summary>
    /// <c>/profile push|pull midi [overwrite]</c> (2026-11-12): <paramref name="bindings"/> (another profile's) added in their order. A
    /// button this file binds already keeps its own command unless <paramref name="overwrite"/>, which replaces the whole list. Unlike
    /// <see cref="Load"/>, a file that is there but can't be read, or a newer version's, is refused and never written over.
    /// </summary>
    public MidiImport Import(IReadOnlyList<MidiBinding> bindings, bool overwrite)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        lock (s_gate)
        {
            var file = Read();
            if (file.Set.State is MidiFileState.Broken or MidiFileState.Newer or MidiFileState.Unreadable)
            {
                return new(MidiImportOutcome.Unreadable, 0, 0);
            }

            var kept = overwrite ? [] : file.Set.Bindings.ToList();
            int added = 0, skipped = 0;
            foreach (var binding in bindings)
            {
                if (kept.Any(b => b.Trigger.SameButton(binding.Trigger)))
                {
                    skipped++;
                    continue;
                }

                kept.Add(binding);
                added++;
            }

            // The target's unusable entries stay unless the whole list is replaced (2026-11-14, the review's #40 leftover): nobody saw them here.
            bool changed = overwrite || added > 0;
            return !changed || Write(kept, file.Set.State, overwrite ? null : file.Skipped) ? new(MidiImportOutcome.Done, added, skipped) : new(MidiImportOutcome.Failed, 0, 0);
        }
    }

    /// <summary>
    /// A file entry as a binding, or the reason it can't be one (shown on the pane as "(skipped: …)"). Pure.
    /// </summary>
    public static (MidiBinding? Binding, string? Problem) Parse(MidiBindingEntry? entry)
    {
        if (entry is null)
        {
            return (null, MidiText.SkippedEmpty);
        }

        var kind = KindOf(entry.Kind);
        string device = MidiNames.Normalize(entry.Device);
        string command = (entry.Command ?? "").Trim();
        bool acts = !string.IsNullOrWhiteSpace(entry.Action);
        var action = ButtonActions.Parse(entry.Action);
        string? problem =
            kind is null ? MidiText.SkippedKind(entry.Kind)
            : device.Length == 0 ? MidiText.SkippedDevice
            : entry.Channel is < 1 or > 16 ? MidiText.SkippedChannel(entry.Channel)
            : entry.Number is < 0 or > 127 ? MidiText.SkippedNumber(entry.Number)
            : entry.Occurrence is < 0 ? MidiText.SkippedOccurrence(entry.Occurrence.Value)
            : acts && command.Length > 0 ? MidiText.SkippedBoth
            : acts && action is null ? MidiText.SkippedAction(entry.Action)
            : action is { } held && !MidiBinding.Suits(held, kind.Value) ? MidiText.SkippedHold
            : !acts && command.Length == 0 ? MidiText.SkippedNothing
            : !acts && (!command.StartsWith('/') || command.Length < 2) ? MidiText.SkippedCommand(entry.Command)
            : null;
        return problem is not null
            ? (null, problem)
            : (new MidiBinding(new MidiTrigger(device, entry.Occurrence ?? 0, kind!.Value, entry.Channel, entry.Number), command, action), null);
    }

    /// <summary>A binding as the file writes it. Pure.</summary>
    public static MidiBindingEntry Entry(MidiBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        var t = binding.Trigger;
        return new MidiBindingEntry
        {
            Device = t.Device,
            Occurrence = t.Occurrence == 0 ? null : t.Occurrence,
            Kind = KindWord(t.Kind),
            Channel = t.Channel,
            Number = t.Number,
            Command = binding.Action is null ? binding.Command : null,
            Action = binding.Action is { } action ? ButtonActions.Word(action) : null,
        };
    }

    /// <summary>The file's word for <paramref name="kind"/>: <c>note</c>, <c>cc</c>, <c>program</c>.</summary>
    public static string KindWord(MidiKind kind) => kind switch
    {
        MidiKind.Note => "note",
        MidiKind.ControlChange => "cc",
        _ => "program",
    };

    /// <summary>The kind <paramref name="word"/> names (case ignored), or null.</summary>
    public static MidiKind? KindOf(string? word) => word?.Trim().ToLowerInvariant() switch
    {
        "note" => MidiKind.Note,
        "cc" => MidiKind.ControlChange,
        "program" => MidiKind.ProgramChange,
        _ => null,
    };

    /// <summary>An edit of the bindings saved; <paramref name="keepSkipped"/> keeps the file's unusable entries (else they go: the pane showed them).</summary>
    private MidiSaveOutcome Change(Func<List<MidiBinding>, bool> edit, bool keepSkipped = false)
    {
        lock (s_gate)
        {
            var file = Read();
            switch (file.Set.State)
            {
                case MidiFileState.Newer:
                    return MidiSaveOutcome.Newer;
                case MidiFileState.Unreadable:
                    return MidiSaveOutcome.Failed;
            }

            var list = file.Set.Bindings.ToList();
            if (!edit(list))
            {
                return MidiSaveOutcome.Gone;
            }

            return Write(list, file.Set.State, keepSkipped ? file.Skipped : null) ? MidiSaveOutcome.Saved : MidiSaveOutcome.Failed;
        }
    }

    /// <summary>The file as read, and its skipped entries as they came (2026-11-14: so a save that keeps them writes them back unchanged).</summary>
    private sealed record Loaded(MidiBindingSet Set, IReadOnlyList<MidiBindingEntry?> Skipped)
    {
        public Loaded(MidiBindingSet set)
            : this(set, [])
        {
        }
    }

    /// <summary>The file as it reads: none for a missing one; none, logged, for a broken one or a newer version's. Caller holds the lock.</summary>
    private Loaded Read()
    {
        if (!File.Exists(_filePath))
        {
            return new Loaded(MidiBindingSet.Empty);
        }

        try
        {
            var file = JsonSerializer.Deserialize(File.ReadAllText(_filePath), MidiJsonContext.Default.MidiBindingsFile);
            if (file is null)
            {
                DiagnosticLog.Warn(Category, $"{FileName} is empty or null; starting with no MIDI bindings (it is moved aside at the next save).");
                return new Loaded(new([], [], MidiFileState.Broken));
            }

            if (file.Version > Version)
            {
                DiagnosticLog.Warn(Category, $"{FileName} is version {file.Version.ToString(CultureInfo.InvariantCulture)}, from a newer NeonSidekick; it is left alone and the MIDI bindings can't be changed here.");
                return new Loaded(new([], [], MidiFileState.Newer));
            }

            var bindings = new List<MidiBinding>();
            var skipped = new List<string>();
            var raw = new List<MidiBindingEntry?>();
            foreach (var entry in file.Bindings ?? [])
            {
                var (binding, problem) = Parse(entry);
                if (binding is null)
                {
                    skipped.Add(problem!);
                    raw.Add(entry);
                }
                else if (bindings.Any(b => b.Trigger.SameButton(binding.Trigger)))
                {
                    skipped.Add(MidiText.SkippedDuplicate(MidiText.Describe(binding.Trigger)));
                    raw.Add(entry);
                }
                else
                {
                    bindings.Add(binding);
                }
            }

            if (skipped.Count > 0)
            {
                DiagnosticLog.Warn(Category, $"{FileName}: {skipped.Count.ToString(CultureInfo.InvariantCulture)} entr{(skipped.Count == 1 ? "y" : "ies")} skipped: {string.Join("; ", skipped)}");
            }

            return new Loaded(new(bindings, skipped, MidiFileState.Ok), raw);
        }
        catch (JsonException ex)
        {
            DiagnosticLog.Warn(Category, $"Could not read {FileName}; starting with no MIDI bindings (it is moved aside at the next save): {ex.Message}", ex);
            return new Loaded(new([], [], MidiFileState.Broken));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(Category, $"Could not read {FileName}: {ex.Message}", ex);
            return new Loaded(new([], [], MidiFileState.Unreadable));
        }
    }

    /// <summary>
    /// The list written (a temp file moved over the old one), a broken file moved aside to <c>.bad</c> first; false, logged, when it could
    /// not be. Caller holds the lock and has refused a newer version's file. <paramref name="kept"/>: skipped entries written back after the
    /// bindings, as they came (2026-11-14).
    /// </summary>
    private bool Write(List<MidiBinding> bindings, MidiFileState state, IReadOnlyList<MidiBindingEntry?>? kept = null)
    {
        string tempPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            if (state == MidiFileState.Broken && File.Exists(_filePath))
            {
                File.Move(_filePath, _filePath + ".bad", overwrite: true);
                DiagnosticLog.Warn(Category, $"The unreadable {FileName} was moved aside to {FileName}.bad.");
            }

            var file = new MidiBindingsFile { Version = Version, Bindings = [.. bindings.Select(b => (MidiBindingEntry?)Entry(b)), .. kept ?? []] };
            File.WriteAllText(tempPath, JsonSerializer.Serialize(file, MidiJsonContext.Default.MidiBindingsFile));
            File.Move(tempPath, _filePath, overwrite: true);
            Computers.ConfigCache.Invalidate(_filePath);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(tempPath); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { /* best effort */ }
            DiagnosticLog.Error(Category, $"Could not write {FileName}: {ex.Message}", ex);
            return false;
        }
    }
}

/// <summary><c>midi.json</c>'s shape (2026-11-12).</summary>
public sealed class MidiBindingsFile
{
    public int Version { get; set; } = MidiBindings.Version;

    public List<MidiBindingEntry?>? Bindings { get; set; }
}

/// <summary>One binding as <c>midi.json</c> writes it: the input's name, its occurrence (left out for the first), the kind word, channel 1–16, number 0–127, and the command or the action's word (2026-12-26).</summary>
public sealed class MidiBindingEntry
{
    public string? Device { get; set; }

    public int? Occurrence { get; set; }

    public string? Kind { get; set; }

    public int Channel { get; set; }

    public int Number { get; set; }

    public string? Command { get; set; }

    public string? Action { get; set; }
}

/// <summary>The source-generated context for <c>&lt;profile&gt;/configs/midi.json</c> (2026-11-12). Reflection serialization is off.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(MidiBindingsFile))]
public sealed partial class MidiJsonContext : JsonSerializerContext;
