using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Settings;

/// <summary>
/// Loads, holds and persists <see cref="AppSettingsData"/> for the loaded profile.
///
/// <para>The settings are the loaded profile's <c>profiles\&lt;name&gt;\profile.json</c> (<see cref="FilePath"/>), and
/// <see cref="SwitchProfileAsync"/> swaps the loaded data for another profile's in place, so every holder of this store sees
/// the switch through <see cref="Current"/>. Which profile a launch opens is the caller's word alone (2026-10-16, the user's
/// call): <c>--profile</c>, <c>NEONSIDEKICK_PROFILE</c> or a desktop shortcut, else <see cref="Profiles.DefaultName"/>. The
/// home's root <c>settings.json</c>, which remembered the last profile switched to and held the shortcut's flag, is no
/// longer read or written; a file left from before stays on disk, ignored.</para>
///
/// <para><see cref="Current"/> is a snapshot, not the live object. Handing out the live instance
/// would let a caller change a value without <see cref="Changed"/> ever firing, which is the
/// failure that looks like the UI ignoring you. <see cref="Update"/> is the only mutation; saving
/// is debounced and atomic (temp file then <c>File.Move</c>), one write at a time, each taking the loaded data and the loaded
/// profile's path together when it writes (2026-10-20; captured when the save was scheduled until then): a switch flushes first,
/// which ends every older debounced save's turn, so a write for the old profile never lands in the new one.</para>
/// </summary>
public sealed class AppSettings : IDisposable
{
    public const string DefaultDirectoryName = ".neonsidekick";
    /// <summary>The log category of every settings line, <see cref="Profiles"/>' too.</summary>
    public const string Category = "Settings";

    /// <summary>
    /// How long a burst of edits coalesces. Long enough that a menu that touches six fields
    /// writes once; short enough that a user who changes something and immediately kills the
    /// process still keeps it. Settable (2026-09-30) so a test can hold a save in the debounce: the v0.3.6 CI
    /// run's screen started slower than 250 ms, and the fixture's save landed before <c>/profile edit</c> looked.
    /// Read when a save is scheduled.
    /// </summary>
    internal TimeSpan SaveDebounce { get; set; } = TimeSpan.FromMilliseconds(250);

    private readonly object _gate = new();
    private AppSettingsData _data;
    private string _profileName;

    private CancellationTokenSource? _pendingSave;
    private bool _disposed;

    /// <summary>
    /// Bumped under <see cref="_gate"/> by every scheduled save, flush, reload and the dispose (2026-10-20, the review of 827b6e94): a
    /// debounced save writes only while it is still the latest turn, so an older one never lands after a newer one however the pool
    /// orders them; the one that took over writes instead.
    /// </summary>
    private long _saveTurn;

    /// <summary>
    /// One write at a time (2026-10-20, the same review): a flush waits for a debounced save already inside its write, so a reset, a
    /// pull or a switch that follows the flush is never overwritten by an older snapshot finishing late. Each write takes its snapshot
    /// and path under <see cref="_gate"/> once it holds this, so the file always ends on the last snapshot taken. Never disposed: a
    /// late save may still wait on it after <see cref="Dispose"/>, and it holds no wait handle.
    /// </summary>
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    /// <summary>Awaited inside a write, after the temp file is written and before it moves into place: a test holds a save mid-write with it.</summary>
    internal Func<Task>? WriteHook { get; set; }

    /// <summary>
    /// What the file held when last read or written here (2026-10-26, the review's R24: a <c>/profile push toolbar</c> into a profile open
    /// in a second copy of the app was undone by that copy's next save, which wrote its whole snapshot): the file as parsed, before any
    /// upgrade, as JSON. A write first takes what changed in the file since and not here (<see cref="MergeOutside"/>). Null when the
    /// file couldn't be read: nothing is merged then. Under <see cref="_gate"/>.
    /// </summary>
    private JsonObject? _base;

    /// <summary>Bumped with every <see cref="_base"/> a load sets (a switch, a reset, a copy, a reload): a merge from before one is dropped.</summary>
    private long _baseEpoch;

    /// <summary>The file's write time and length when <see cref="PollOutsideChanges"/> last looked: an unchanged one costs one <c>stat</c>.</summary>
    private (DateTime Written, long Length)? _seenStamp;

    /// <summary>The changes taken from the file and not yet handed to the screen (<see cref="TakeOutsideChanges"/>). Under <see cref="_gate"/>.</summary>
    private readonly List<string> _outsideChanges = [];

    /// <param name="storageDirectory">The home: <c>models</c> and <c>profiles</c> live under it. Created on first save if absent.</param>
    /// <param name="profileOverride">
    /// The profile this launch loads (2026-09-26, <c>--profile</c> / <c>NEONSIDEKICK_PROFILE</c>, the user's ask; since 2026-10-16
    /// the only say a launch has, null being <see cref="Profiles.DefaultName"/>). Matched as <see cref="Profiles.Resolve"/> matches,
    /// loaded under its listed spelling. Honored as given: a temporary profile loads, and an unknown name throws
    /// <see cref="ArgumentException"/> with <see cref="UnknownProfileMessage"/> rather than falling back — a script must not quietly
    /// run in the wrong profile.
    /// </param>
    /// <summary>The load's one-time notices not yet shown (2026-12-11, the hosted-providers plan: a saved server moved to its Frontier tab).</summary>
    private readonly List<string> _upgradeNotices = [];

    /// <summary>The load's one-time notices since the last call, then none: the start's and each profile switch's.</summary>
    public IReadOnlyList<string> TakeUpgradeNotices()
    {
        lock (_upgradeNotices)
        {
            var taken = _upgradeNotices.ToList();
            _upgradeNotices.Clear();
            return taken;
        }
    }

    public AppSettings(string storageDirectory, string? profileOverride = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageDirectory);
        StorageDirectory = storageDirectory;

        string wanted = profileOverride ?? Profiles.DefaultName;
        _profileName = Profiles.Resolve(storageDirectory, wanted)
            ?? throw new ArgumentException(UnknownProfileMessage(wanted, Profiles.List(storageDirectory)), nameof(profileOverride));
        _data = Load(FilePath, _upgradeNotices);
        ResetBase(FilePath);
        DiagnosticLog.Info(Category, LoadedProfileNotice(_profileName));
        EnsureProfileDirectories();
    }

    /// <summary>The home directory: the models and the profiles.</summary>
    public string StorageDirectory { get; }

    /// <summary>The models directory: <c>models</c> under the home, so <c>NEONSIDEKICK_HOME</c> moves both; shared by every profile.</summary>
    public string ModelsDirectory => Path.Combine(StorageDirectory, "models");

    /// <summary>The embedded model's downloads (2026-09-29): <c>models/llm</c> under the home, one folder per catalog model, every profile's.</summary>
    public string EmbeddedModelsDirectory => Path.Combine(ModelsDirectory, "llm");

    /// <summary>The llama.cpp runtimes the embedded model runs on (2026-09-29): <c>llama</c> under the home, one folder per build and backend.</summary>
    public string LlamaDirectory => Path.Combine(StorageDirectory, "llama");

    /// <summary>The user's themes (2026-10-01): <c>themes</c> under the home, every profile's (<see cref="UI.ThemeCatalog"/>).</summary>
    public string ThemesDirectory => Path.Combine(StorageDirectory, UI.ThemeCatalog.DirectoryName);

    /// <summary>The global skills folder: <c>skills</c> under the home, every profile's (<c>Skills.SkillRoots</c>).</summary>
    public string GlobalSkillsDirectory => Path.Combine(StorageDirectory, Skills.SkillRoots.DirectoryName);

    /// <summary>The loaded profile's own skills folder: <c>skills</c> under <see cref="ProfileDirectory"/>.</summary>
    public string ProfileSkillsDirectory => Path.Combine(ProfileDirectory, Skills.SkillRoots.DirectoryName);

    /// <summary>
    /// The loaded profile's skills folder and its <see cref="AppSettingsData.GlobalSkills"/> switch, read together under one lock
    /// (2026-10-13, the Global skills switch): <see cref="Skills.SkillRoots.For"/> builds every roots value from it, so a profile switch
    /// never mixes one profile's folder with another's switch, and the roots, read at every records write and catalog scan, never
    /// copy the whole <see cref="Current"/>.
    /// </summary>
    public (string ProfileSkills, bool GlobalSkills) SkillsView
    {
        get
        {
            lock (_gate)
            {
                return (Path.Combine(Profiles.Directory(StorageDirectory, _profileName), Skills.SkillRoots.DirectoryName), _data.GlobalSkills);
            }
        }
    }

    /// <summary>
    /// The loaded profile's commands folder and its <see cref="AppSettingsData.GlobalCommands"/> switch, read together under one lock
    /// (2026-11-29, the Global commands switch, <see cref="SkillsView"/>'s shape): <see cref="CustomCommands.CustomCommandRoots.For"/>
    /// builds every roots value from it, so a profile switch never pairs one profile's folder with another's switch.
    /// </summary>
    public (string ProfileCommands, bool GlobalCommands) CommandsView
    {
        get
        {
            lock (_gate)
            {
                return (Path.Combine(Profiles.Directory(StorageDirectory, _profileName), CustomCommands.CustomCommandRoots.DirectoryName), _data.GlobalCommands);
            }
        }
    }

    /// <summary>
    /// The loaded profile's own splash folder, whose pictures stand in for the embedded set (<see cref="UI.SplashImages.FromDirectory"/>):
    /// <c>splash</c> under <see cref="ProfileImagesDirectory"/> since 2026-10-20, <c>splash_images</c> there from 2026-10-10 (the user's
    /// call), <c>splash</c> under <see cref="ProfileDirectory"/> until then.
    /// </summary>
    public string ProfileSplashDirectory => Path.Combine(ProfileImagesDirectory, UI.SplashImages.ProfileFolderName);

    /// <summary>The name of the profile's images folder (<see cref="ProfileImagesDirectory"/>). Pinned.</summary>
    public const string ImagesFolderName = "images";

    /// <summary>
    /// The loaded profile's images folder: <c>images</c> under <see cref="ProfileDirectory"/> (2026-10-09, the user's ask: the camera's,
    /// the screen's, ComfyUI's and the pasted pictures kept out of the working directory). The <c>camera</c> folder, <c>Screen
    /// capture output folder</c>, <c>comfy</c> folder and <c>pasted</c> folder settings name folders under it.
    /// </summary>
    public string ProfileImagesDirectory => Path.Combine(ProfileDirectory, ImagesFolderName);

    /// <summary>The name of the profile's downloads folder (<see cref="ProfileDownloadsDirectory"/>). Pinned.</summary>
    public const string DownloadsFolderName = "downloads";

    /// <summary>
    /// The loaded profile's downloads folder: <c>downloads</c> under <see cref="ProfileDirectory"/> (2026-12-31, the user's ask: every browser session
    /// in the app keeps its files in the profile, with no setting), made on first use (<see cref="Web.BrowserDownloads"/>). The model reads it, never
    /// writes it.
    /// </summary>
    public string ProfileDownloadsDirectory => Path.Combine(ProfileDirectory, DownloadsFolderName);

    /// <summary>
    /// The loaded profile's ComfyUI workflows folder: <c>configs\comfy</c> under <see cref="ProfileDirectory"/> (2026-11-23, the user's call, no migration:
    /// <c>comfy</c> at the profile's top from 2026-09-24, no longer read), read ahead of <see cref="GlobalComfyDirectory"/> (<see cref="Comfy.ComfyWorkflowCatalog"/>).
    /// </summary>
    public string ProfileComfyDirectory => ProfileComfyDirectoryOf(ProfileDirectory);

    /// <summary>The global ComfyUI workflows folder: <c>configs\comfy</c> under the home, every profile's (2026-11-23, the user's call, no migration; <c>comfy</c> at the home's top from 2026-09-24).</summary>
    public string GlobalComfyDirectory => GlobalComfyDirectoryOf(StorageDirectory);

    /// <summary><see cref="ProfileComfyDirectory"/> for any profile folder (2026-11-23): the wizard's catalog reads it too, so the two can't drift.</summary>
    public static string ProfileComfyDirectoryOf(string profileDirectory) => Path.Combine(Profiles.ConfigsDirectory(profileDirectory), Comfy.ComfyWorkflowCatalog.DirectoryName);

    /// <summary><see cref="GlobalComfyDirectory"/> for any home (2026-11-23).</summary>
    public static string GlobalComfyDirectoryOf(string home) => Path.Combine(Profiles.ConfigsDirectory(home), Comfy.ComfyWorkflowCatalog.DirectoryName);

    /// <summary>The loaded profile's custom commands folder: <c>commands</c> under <see cref="ProfileDirectory"/> (2026-10-30, the custom commands plan), read ahead of <see cref="GlobalCustomCommandsDirectory"/> (<see cref="CustomCommands.CustomCommandCatalog"/>).</summary>
    public string ProfileCustomCommandsDirectory => Path.Combine(ProfileDirectory, CustomCommands.CustomCommandRoots.DirectoryName);

    /// <summary>The global custom commands folder: <c>commands</c> under the home, every profile's (2026-10-30).</summary>
    public string GlobalCustomCommandsDirectory => Path.Combine(StorageDirectory, CustomCommands.CustomCommandRoots.DirectoryName);

    /// <summary>The loaded profile's name, spelt as its directory is.</summary>
    public string ProfileName
    {
        get { lock (_gate) { return _profileName; } }
    }

    /// <summary>The loaded profile's directory: where its <c>profile.json</c>, <c>persona.md</c>, <c>operata.md</c> and <c>vocalia.md</c> live, its other settings files in <c>configs</c> (<see cref="Profiles.ConfigPath"/>, 2026-10-16).</summary>
    public string ProfileDirectory => Profiles.Directory(StorageDirectory, ProfileName);

    /// <summary>
    /// Whether the loaded profile has offered its desktop shortcut (<see cref="AppSettingsData.ShortcutOffered"/>, per profile since
    /// 2026-10-16): the offer is asked while this is false, at start and after a switch.
    /// </summary>
    public bool ShortcutOffered
    {
        get { lock (_gate) { return _data.ShortcutOffered == true; } }
    }

    /// <summary>
    /// Records that the loaded profile's shortcut was offered (2026-10-09; per profile since 2026-10-16): the flag is set and the
    /// profile written at once rather than left in the debounce, so a relaunch straight after the answer reads it. Never throws;
    /// a failed write is logged by the save and the offer is asked again next time.
    /// </summary>
    public async Task MarkShortcutOfferedAsync()
    {
        Update(d => d.ShortcutOffered = true);
        await FlushAsync().ConfigureAwait(false);
    }

    /// <summary>The full path of the loaded profile's settings file.</summary>
    public string FilePath => Profiles.ProfileFile(StorageDirectory, ProfileName);

    /// <summary>Raised after a change is applied (or a profile switch), on the calling thread.</summary>
    public event Action<AppSettingsData>? Changed;

    /// <summary>An immutable-by-convention snapshot of the saved values.</summary>
    public AppSettingsData Current
    {
        get { lock (_gate) { return Copy(_data); } }
    }

    /// <summary>
    /// What an unknown <c>--profile</c> / <c>NEONSIDEKICK_PROFILE</c> ends the launch with (2026-09-26), the profiles
    /// there are named so the script's author can fix the name. Pinned.
    /// </summary>
    public static string UnknownProfileMessage(string name, IReadOnlyList<string> available) =>
        $"Profile \"{name}\" does not exist. Profiles: {string.Join(", ", available)}.";

    /// <summary>The log line naming the profile a launch loaded (2026-10-16; the override's notice since 2026-09-26). Pinned.</summary>
    public static string LoadedProfileNotice(string name) =>
        $"Loading profile \"{name}\" for this launch.";

    /// <summary>The warning when a skills folder could not be created (2026-09-18); the app runs on, the catalog reads an absent root as empty. Pinned.</summary>
    public static string SkillsFolderWarning(string path, string detail) =>
        $"Could not create the skills folder {path}: {detail}";

    /// <summary>The warning when the profile's splash folder could not be created (2026-09-22); the app runs on, and an absent folder is the embedded set. Pinned.</summary>
    public static string SplashFolderWarning(string path, string detail) =>
        $"Could not create the splash folder {path}: {detail}";

    /// <summary>The warning when the profile's ComfyUI workflows folder could not be created (2026-09-24); the app runs on, and an absent folder is no workflow. Pinned.</summary>
    public static string ComfyFolderWarning(string path, string detail) =>
        $"Could not create the ComfyUI workflows folder {path}: {detail}";

    /// <summary>The warning when a custom commands folder could not be created (2026-10-30); the app runs on, and an absent folder is no command. Pinned.</summary>
    public static string CommandsFolderWarning(string path, string detail) =>
        $"Could not create the custom commands folder {path}: {detail}";

    /// <summary>
    /// The folders a loaded profile is given exist: the two skills roots (2026-09-18, the user's
    /// call) — <see cref="GlobalSkillsDirectory"/> and <see cref="ProfileSkillsDirectory"/> — and
    /// <see cref="ProfileSplashDirectory"/> (2026-09-22, the user's ask: nothing created the splash
    /// folder before, so using it meant making it by hand; empty, it is no splash at all, since
    /// <see cref="UI.SplashImages.FromDirectory"/> reads a folder with no picture as none and the
    /// embedded set stands). Made whenever a profile is loaded — the constructor, a switch (the one
    /// after <c>/profile add</c> included), a reset of the loaded profile, a reload. Never for a
    /// profile that is not loaded (nothing is created for a look). A failure is a warning, never an
    /// exception. Named <c>EnsureSkillsDirectories</c> until the splash folder joined it. <see cref="ProfileComfyDirectory"/>
    /// joined on 2026-09-24, so the place a ComfyUI workflow goes is there to be found. Since the splash folder moved under
    /// <see cref="ProfileImagesDirectory"/> (2026-10-10) a load makes the images folder too, made on first use until then. The two
    /// <c>commands</c> folders joined on 2026-10-30 (the custom commands plan), the global one as the global skills folder is, so a user
    /// opening the home finds an empty folder to drop a command file into.
    /// </summary>
    private void EnsureProfileDirectories()
    {
        foreach ((string path, Func<string, string, string> warning) in new (string, Func<string, string, string>)[]
        {
            (GlobalSkillsDirectory, SkillsFolderWarning),
            (ProfileSkillsDirectory, SkillsFolderWarning),
            (ProfileSplashDirectory, SplashFolderWarning),
            (ProfileComfyDirectory, ComfyFolderWarning),
            (GlobalCustomCommandsDirectory, CommandsFolderWarning),
            (ProfileCustomCommandsDirectory, CommandsFolderWarning),
        })
        {
            try
            {
                Directory.CreateDirectory(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticLog.Warn(Category, warning(path, ex.Message));
            }
        }
    }

    /// <summary>
    /// Resolves the settings directory: an explicit override (<c>NEONSIDEKICK_HOME</c>), else
    /// <c>%USERPROFILE%\.neonsidekick</c>, else next to the binary when no profile exists.
    /// </summary>
    public static string ResolveStorageDirectory(string? overrideDirectory)
    {
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            return Path.GetFullPath(overrideDirectory);
        }

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(profile))
        {
            return Path.Combine(profile, DefaultDirectoryName);
        }

        return Path.Combine(AppContext.BaseDirectory, DefaultDirectoryName);
    }

    /// <summary>
    /// Applies a mutation, raises <see cref="Changed"/> and schedules a save.
    ///
    /// <para>The mutation runs under the lock; the event is raised outside it. Raising while
    /// holding a lock runs arbitrary subscriber code with it on the stack, which is the shape
    /// that makes deadlocks. The save is scheduled under the same lock as the mutation (2026-10-20, the review of 827b6e94: two
    /// threads' updates — the viewer's window place and a menu's flip — scheduled after it in the other order, and the older
    /// snapshot's save cancelled the newer one's and became the file).</para>
    /// </summary>
    public void Update(Action<AppSettingsData> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        AppSettingsData before;
        AppSettingsData snapshot;
        CancellationTokenSource? superseded = null;
        CancellationToken token = default;
        TimeSpan debounce = default;
        long turn = 0;
        bool schedule;
        lock (_gate)
        {
            before = Copy(_data);
            mutate(_data);
            snapshot = Copy(_data);
            schedule = !_disposed;
            if (schedule)
            {
                superseded = _pendingSave;
                _pendingSave = new CancellationTokenSource();
                // The token taken here, under the lock (2026-10-16, the first launch's unobserved ObjectDisposedException): a flush straight
                // after the update (MarkShortcutOfferedAsync) cancels and disposes the source before the pool runs the save, and the source's
                // Token getter throws once disposed. A token taken before is only cancelled, which the delay below answers as such.
                token = _pendingSave.Token;
                turn = ++_saveTurn;
                debounce = SaveDebounce;
            }
        }

        // Cancelled outside the lock (2026-10-20): a cancel runs the superseded delay's continuation inline, and its catch must
        // never run with the lock on the stack.
        Retire(superseded);

        // Every writer comes through here (the pickers, /tts off, /cwd, a /tools flip), so this is
        // the one place a change is logged: one line per property, none for a value picked again.
        foreach (string change in SettingsDiff.Changes(before, snapshot))
        {
            DiagnosticLog.Info(Category, ChangedLogLine(change));
        }

        if (schedule)
        {
            // Fire-and-forget, deliberately: a menu submission must not block on the disk. A save superseded by a later edit, a
            // flush, a reload or the dispose writes nothing (SaveLatestAsync's turn check); the one that superseded it writes.
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(debounce, token).ConfigureAwait(false);
                    await SaveLatestAsync(turn).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Superseded by a later edit, a flush, or shutdown.
                }
            });
        }

        RaiseChanged(snapshot);
    }

    /// <summary>Cancels and disposes a debounce no longer wanted. Called outside <see cref="_gate"/> (2026-10-20, the review of 827b6e94).</summary>
    private static void Retire(CancellationTokenSource? source)
    {
        if (source is null)
        {
            return;
        }

        source.Cancel();
        source.Dispose();
    }

    /// <summary>The log line for one changed property: <c>Changed TtsSpeed: 1 → 1.2</c>.</summary>
    public static string ChangedLogLine(string change) => "Changed " + change;

    /// <summary>
    /// The log line naming the values that are not the compiled defaults (<see cref="SettingsDiff.NotDefault"/>):
    /// <c>Not default: TtsSpeed=1.2, WorkingDirectory=D:\x</c>, or <see cref="AllDefaultLogLine"/>.
    /// </summary>
    public static string NotDefaultLogLine(IReadOnlyList<string> notDefault) =>
        notDefault.Count == 0 ? AllDefaultLogLine : "Not default: " + string.Join(", ", notDefault);

    public const string AllDefaultLogLine = "Every setting is at its default.";

    /// <summary>
    /// Loads another profile in place: the pending save of the loaded one is written first, the
    /// other's <c>profile.json</c> (or the compiled defaults, when it has none yet) replaces the
    /// data, and <see cref="Changed"/> fires with the new snapshot. The switch lasts for this run
    /// (2026-10-16): the next launch opens the profile its caller names, else the default.
    /// <paramref name="name"/> must be a listed profile (<see cref="Profiles.Resolve"/>); an
    /// unknown one is the caller's mistake and throws <see cref="ArgumentException"/>.
    /// </summary>
    public async Task SwitchProfileAsync(string name)
    {
        string resolved = Profiles.Resolve(StorageDirectory, name)
            ?? throw new ArgumentException($"No profile named \"{name}\".", nameof(name));

        await FlushAsync().ConfigureAwait(false);

        AppSettingsData snapshot;
        lock (_gate)
        {
            _profileName = resolved;
            _data = Load(Profiles.ProfileFile(StorageDirectory, resolved), _upgradeNotices);
            ResetBase(Profiles.ProfileFile(StorageDirectory, resolved));
            snapshot = Copy(_data);
        }

        DiagnosticLog.Info(Category, $"Switched to profile \"{resolved}\".");
        EnsureProfileDirectories();
        RaiseChanged(snapshot);
    }

    /// <summary>
    /// Takes a profile's settings back to the compiled defaults (<see cref="Profiles.Reset"/>: <c>profile.json</c>
    /// rewritten, the sidekick's files untouched since 2026-09-20). For the loaded
    /// profile the pending save is written first — a debounced write landing after the reset would
    /// bring the old values back — and the defaults then replace the data in place, with
    /// <see cref="Changed"/> firing on the new snapshot; another profile is disk only.
    /// <paramref name="name"/> must be a listed profile (<see cref="Profiles.Resolve"/>);
    /// an unknown one throws <see cref="ArgumentException"/>. <paramref name="all"/> resets
    /// <see cref="Profiles.ResetKeptSettings"/> too (2026-09-27; the flush first is what lets a plain
    /// reset keep the loaded profile's current values).
    /// </summary>
    public async Task ResetProfileAsync(string name, bool all = false)
    {
        string resolved = Profiles.Resolve(StorageDirectory, name)
            ?? throw new ArgumentException($"No profile named \"{name}\".", nameof(name));

        bool loaded = Profiles.NameEquals(resolved, ProfileName);
        if (loaded)
        {
            await FlushAsync().ConfigureAwait(false);
        }

        Profiles.Reset(StorageDirectory, resolved, all);
        if (!loaded)
        {
            DiagnosticLog.Info(Category, $"Reset profile \"{resolved}\".");
            return;
        }

        AppSettingsData snapshot;
        lock (_gate)
        {
            _data = Load(Profiles.ProfileFile(StorageDirectory, resolved), _upgradeNotices);
            ResetBase(Profiles.ProfileFile(StorageDirectory, resolved));
            snapshot = Copy(_data);
        }

        DiagnosticLog.Info(Category, $"Reset profile \"{resolved}\" (loaded).");
        EnsureProfileDirectories();
        RaiseChanged(snapshot);
    }

    /// <summary>
    /// Copies <paramref name="from"/>'s settings over <paramref name="to"/>'s (2026-09-28, <c>/profile push</c> and
    /// <c>/profile pull</c>; <see cref="Profiles.CopySettings"/>: every setting but the target's working directory and session retention). When
    /// either is the loaded profile the pending save is written first — a push then copies the values on screen, and a
    /// pull leaves no debounced write to bring the old values back over the copy. When <paramref name="to"/> is the loaded
    /// one the copy replaces the data in place and <see cref="Changed"/> fires on the new snapshot, as a reset does;
    /// otherwise it is disk only. Both must be listed profiles (<see cref="Profiles.Resolve"/>);
    /// an unknown one throws <see cref="ArgumentException"/>. A corrupt source throws <see cref="JsonException"/>, nothing written.
    /// </summary>
    public async Task CopyProfileSettingsAsync(string from, string to)
    {
        string source = Profiles.Resolve(StorageDirectory, from)
            ?? throw new ArgumentException($"No profile named \"{from}\".", nameof(from));
        string target = Profiles.Resolve(StorageDirectory, to)
            ?? throw new ArgumentException($"No profile named \"{to}\".", nameof(to));

        string loadedName = ProfileName;
        bool intoLoaded = Profiles.NameEquals(target, loadedName);
        if (intoLoaded || Profiles.NameEquals(source, loadedName))
        {
            await FlushAsync().ConfigureAwait(false);
        }

        Profiles.CopySettings(StorageDirectory, source, target);
        if (!intoLoaded)
        {
            return;
        }

        AppSettingsData snapshot;
        lock (_gate)
        {
            _data = Load(Profiles.ProfileFile(StorageDirectory, target), _upgradeNotices);
            ResetBase(Profiles.ProfileFile(StorageDirectory, target));
            snapshot = Copy(_data);
        }

        EnsureProfileDirectories();
        RaiseChanged(snapshot);
    }

    /// <summary>
    /// Re-reads the loaded profile's <c>profile.json</c> from disk (2026-09-21, <c>/profile reload</c>,
    /// the way back in after <c>/profile edit</c>): the pending debounced save is cancelled — the
    /// hand-edited file is what the user wants, not what the menu last saved —, the data replaced in
    /// place (the compiled defaults when the file is unreadable, as <see cref="Load"/> says), the
    /// profile folders made sure of, and <see cref="Changed"/> raised with the new snapshot. A save already past its debounce and inside its write at that instant
    /// still lands; the window is milliseconds, and the next reload reads it.
    /// </summary>
    public void Reload()
    {
        AppSettingsData snapshot;
        string name;
        CancellationTokenSource? superseded;
        lock (_gate)
        {
            superseded = _pendingSave;
            _pendingSave = null;
            _saveTurn++;
            name = _profileName;
            _data = Load(Profiles.ProfileFile(StorageDirectory, name), _upgradeNotices);
            ResetBase(Profiles.ProfileFile(StorageDirectory, name));
            snapshot = Copy(_data);
        }

        Retire(superseded);
        DiagnosticLog.Info(Category, $"Reloaded profile \"{name}\" from disk.");
        EnsureProfileDirectories();
        RaiseChanged(snapshot);
    }

    private void RaiseChanged(AppSettingsData snapshot)
    {
        try
        {
            Changed?.Invoke(snapshot);
        }
        catch (Exception ex)
        {
            // A subscriber that throws must not take out the caller: losing the rest of a
            // settings menu's work would apply half a page.
            DiagnosticLog.Error(Category, $"A settings subscriber threw: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Writes now, skipping the debounce. Called on the way out and before a profile switch, a reset or a copy. Since 2026-10-20 (the
    /// review of 827b6e94) it waits for a debounced save already inside its write, so nothing older lands after it: a reset that
    /// followed a flush was undone by a save finishing late.
    /// </summary>
    public Task FlushAsync()
    {
        CancellationTokenSource? superseded;
        lock (_gate)
        {
            superseded = _pendingSave;
            _pendingSave = null;
            _saveTurn++;
        }

        Retire(superseded);
        return SaveLatestAsync(turn: null);
    }

    /// <summary>
    /// One write, under <see cref="_writeGate"/>: the loaded profile's data to the loaded profile's file, both read under
    /// <see cref="_gate"/> once the write is ours, so a switch can never pair one profile's values with another's file. A debounced
    /// save passes its <paramref name="turn"/> and writes nothing once another turn has begun (that one writes); a flush passes null
    /// and always writes. Since 2026-10-26 (the review's R24) what another writer changed in the file since it was last read or written
    /// here, and this side hasn't, is taken into the write first (<see cref="MergeOutside"/>), so a push, a reset or a copy made from
    /// another copy of the app is never undone by this one's save; the flushes before a switch, a reset or a copy merge the same way.
    /// </summary>
    private async Task SaveLatestAsync(long? turn)
    {
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            AppSettingsData snapshot;
            string path;
            JsonObject? baseNode;
            long epoch;
            lock (_gate)
            {
                if (turn is { } mine && mine != _saveTurn)
                {
                    return;
                }

                snapshot = Copy(_data);
                path = Profiles.ProfileFile(StorageDirectory, _profileName);
                baseNode = _base;
                epoch = _baseEpoch;
            }

            if (baseNode is not null)
            {
                MergeOutside(snapshot, path, baseNode, epoch);
            }

            if (await SaveAsync(snapshot, path).ConfigureAwait(false))
            {
                var written = Node(snapshot);
                lock (_gate)
                {
                    if (epoch == _baseEpoch)
                    {
                        _base = written;
                    }
                }
            }
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>
    /// Sets <see cref="_base"/> to what <paramref name="path"/> holds now, as a load leaves it (its plain keys written back encrypted), and
    /// starts a new epoch: changes taken from the file before it are dropped, the screen's untaken ones with them (the load raises
    /// <see cref="Changed"/> with everything). Under <see cref="_gate"/>.
    /// </summary>
    private void ResetBase(string path)
    {
        _base = ReadFile(path)?.Node;
        _baseEpoch++;
        _outsideChanges.Clear();
        _seenStamp = Stamp(path);
    }

    /// <summary>The file's write time and length, or null when there is none (<c>MemoryStore</c>'s stamp).</summary>
    private static (DateTime Written, long Length)? Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? (info.LastWriteTimeUtc, info.Length) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A snapshot as JSON, the file's shape (the property names are the keys).</summary>
    private static JsonObject Node(AppSettingsData data) =>
        (JsonObject)JsonSerializer.SerializeToNode(data, SettingsJsonContext.Default.AppSettingsData)!;

    /// <summary>
    /// <paramref name="path"/> read for a merge: the file as parsed (before any upgrade) as JSON, and the data it loads to — the upgrades
    /// <see cref="Load"/> makes, quietly, a plain key encrypted in memory and never written back here (the merge's write carries it). A
    /// missing file reads as the defaults; one that can't be read or parsed is null.
    /// </summary>
    private static (JsonObject Node, AppSettingsData Data)? ReadFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                var defaults = new AppSettingsData();
                return (Node(defaults), defaults);
            }

            string json = File.ReadAllText(path);
            if (JsonSerializer.Deserialize(json, ReadInfo) is not { } data)
            {
                return null;
            }

            var node = Node(data);
            RetiredWords.Upgrade(data);
            KvItemUpgrade.Apply(data, json);   // 2026-12-05: the KV cache item where the retired Show KV on tool bars had it
            LlmServersUpgrade.Apply(data);   // 2026-12-09, Item #6: the single LLM API key moved onto its server's entry
            SamplingSeedUpgrade.Apply(data);   // 2026-12-30: an extra body's seed moved to its own field
            if (data.SttInterrupt && !data.SttWake)
            {
                data.SttInterrupt = false;
            }

            SettingsSecrets.ProtectAtRest(data);
            return (node, data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Takes into <paramref name="ours"/> (a snapshot of this side's data, owned by the caller) what another writer changed in
    /// <paramref name="path"/> since <paramref name="baseNode"/>, property by property: a property the file changed and this side didn't
    /// takes the file's value; one both changed keeps this side's. What it took goes into the loaded data too (a property an
    /// <see cref="Update"/> changed since the snapshot keeps the newer value), is logged and waits for <see cref="TakeOutsideChanges"/>.
    /// Dropped when a load came since (<paramref name="epoch"/>). Returns the file's JSON when it differed from the base, else null.
    /// Called under <see cref="_writeGate"/>.
    /// </summary>
    private JsonObject? MergeOutside(AppSettingsData ours, string path, JsonObject baseNode, long epoch)
    {
        if (ReadFile(path) is not { } file || JsonNode.DeepEquals(file.Node, baseNode))
        {
            return null;
        }

        var oursNode = Node(ours);
        var taken = new List<JsonPropertyInfo>();
        foreach (var property in SettingsJsonContext.Default.AppSettingsData.Properties)
        {
            if (property.Get is not null && property.Set is not null
                && !JsonNode.DeepEquals(file.Node[property.Name], baseNode[property.Name])
                && JsonNode.DeepEquals(oursNode[property.Name], baseNode[property.Name]))
            {
                taken.Add(property);
            }
        }

        if (taken.Count == 0)
        {
            return file.Node;
        }

        var before = Copy(ours);
        var theirs = Copy(file.Data);
        foreach (var property in taken)
        {
            property.Set!(ours, property.Get!(theirs));
        }

        var lines = SettingsDiff.Changes(before, ours);
        lock (_gate)
        {
            if (epoch != _baseEpoch)
            {
                return null;
            }

            var now = Node(_data);
            var forData = Copy(file.Data);
            foreach (var property in taken)
            {
                if (JsonNode.DeepEquals(now[property.Name], oursNode[property.Name]))
                {
                    property.Set!(_data, property.Get!(forData));
                }
            }

            _outsideChanges.AddRange(lines);
        }

        foreach (string change in lines)
        {
            DiagnosticLog.Info(Category, OutsideChangeLogLine(change));
        }

        return file.Node;
    }

    /// <summary>The log line for one property taken from the file another writer changed (2026-10-26): <c>Changed elsewhere TtsSpeed: 1 → 1.2</c>.</summary>
    public static string OutsideChangeLogLine(string change) => "Changed elsewhere " + change;

    /// <summary>
    /// Looks for another writer's changes to the loaded profile's file (2026-10-26, the review's R24), the screen's idle check every few
    /// seconds: nothing but a <c>stat</c> while the file's write time and length are as last seen; else, when no write of this side's is
    /// under way (it would merge them itself), the changes are taken as a save takes them (<see cref="MergeOutside"/>) and wait for
    /// <see cref="TakeOutsideChanges"/>. True when changes wait. Any thread.
    /// </summary>
    public bool PollOutsideChanges()
    {
        string path;
        (DateTime, long)? seen;
        lock (_gate)
        {
            if (_disposed)
            {
                return false;
            }

            path = Profiles.ProfileFile(StorageDirectory, _profileName);
            seen = _seenStamp;
        }

        var stamp = Stamp(path);
        if (stamp == seen || !_writeGate.Wait(0))
        {
            return OutsideChangesReady;
        }

        try
        {
            AppSettingsData ours;
            JsonObject? baseNode;
            long epoch;
            lock (_gate)
            {
                if (!string.Equals(path, Profiles.ProfileFile(StorageDirectory, _profileName), StringComparison.Ordinal))
                {
                    return false;
                }

                // The stamp taken before the read: a write after it changes it again, and the next look reads once more.
                _seenStamp = stamp;
                ours = Copy(_data);
                baseNode = _base;
                epoch = _baseEpoch;
            }

            if (baseNode is not null && MergeOutside(ours, path, baseNode, epoch) is { } file)
            {
                lock (_gate)
                {
                    if (epoch == _baseEpoch)
                    {
                        _base = file;
                    }
                }
            }
        }
        finally
        {
            _writeGate.Release();
        }

        return OutsideChangesReady;
    }

    /// <summary>Whether changes taken from the file wait for <see cref="TakeOutsideChanges"/>: the idle read's arm-time check.</summary>
    public bool OutsideChangesReady
    {
        get
        {
            lock (_gate)
            {
                return _outsideChanges.Count > 0;
            }
        }
    }

    /// <summary>
    /// The changes taken from the file since the last call (a save's merge, or <see cref="PollOutsideChanges"/>), as
    /// <see cref="SettingsDiff.Changes"/> lines, <see cref="Changed"/> raised once on the loaded data when there are any, so the screen
    /// follows them as <c>/profile reload</c> does. Empty when none wait.
    /// </summary>
    public IReadOnlyList<string> TakeOutsideChanges()
    {
        List<string> lines;
        AppSettingsData snapshot;
        lock (_gate)
        {
            if (_outsideChanges.Count == 0)
            {
                return [];
            }

            lines = [.. _outsideChanges];
            _outsideChanges.Clear();
            snapshot = Copy(_data);
        }

        RaiseChanged(snapshot);
        return lines;
    }

    /// <summary>Writes <paramref name="snapshot"/> to <paramref name="path"/>; false when the write failed (logged).</summary>
    private async Task<bool> SaveAsync(AppSettingsData snapshot, string path)
    {
        // Temp file then File.Move: a half-written settings file is indistinguishable from a
        // corrupt one on the next launch. The GUID suffix keeps two writers apart.
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var json = JsonSerializer.Serialize(snapshot, SettingsJsonContext.Default.AppSettingsData);
            var stream = Profiles.CreateTemp(tempPath, path);   // with the file's own mode (2026-12-16)
            await using (stream.ConfigureAwait(false))
            {
                await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(json)).ConfigureAwait(false);
            }

            if (WriteHook is { } hook)
            {
                await hook().ConfigureAwait(false);
            }

            File.Move(tempPath, path, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort */ }
            DiagnosticLog.Error(Category, $"Failed to save settings to {path}: {ex.Message}", ex);
            return false;
        }
    }

    /// <summary>
    /// Reads a profile file, falling back to defaults on anything unreadable. Refusing to launch
    /// over a bad value in a preferences file would be absurd, so it is logged loudly instead.
    /// </summary>
    private static AppSettingsData Load(string filePath, List<string> notices)
    {
        // A missing file is a new profile: the plain defaults, a 365-day Session retention with them. Unless the profile already holds sessions
        // (2026-12-06, review #36: a --url or variable user never saved a profile.json, yet has sessions.db): then every session is kept, as
        // the unreadable file's fallback keeps them.
        if (!File.Exists(filePath))
        {
            return HoldsSessions(Path.GetDirectoryName(filePath)) ? FallbackDefaults() : new AppSettingsData();
        }

        try
        {
            var json = File.ReadAllText(filePath);
            var loaded = JsonSerializer.Deserialize(json, ReadInfo);
            if (loaded is not null)
            {
                // A setting word retired on 2026-10-13 (the settings verbiage pass) reads as its successor; the file follows at the next save.
                RetiredWords.Upgrade(loaded);
                KvItemUpgrade.Apply(loaded, json);   // 2026-12-05: the KV cache an item of its own on both bars, kept where it showed
                var hosted = new List<Llm.Hosted.HostedProvider>();
                bool moved = LlmServersUpgrade.Apply(loaded, hosted);   // 2026-12-09, Item #6: the single LLM API key moved onto its server's entry
                bool seeds = SamplingSeedUpgrade.Apply(loaded);   // 2026-12-30: an extra body's seed moved to its own field
                // 2026-12-11, the hosted-providers plan: a saved server on Gemini's or OpenRouter's host moved to its Frontier tab, said once.
                string profile = Path.GetFileName(Path.GetDirectoryName(filePath)) ?? "";
                foreach (var row in hosted)
                {
                    string line = Llm.Hosted.HostedText.Moved(row, profile);
                    DiagnosticLog.Info(Category, line);
                    lock (notices)
                    {
                        notices.Add(line);
                    }
                }

                // 2026-12-14, review #11: a retired picture-folder setting that named another folder, said once: the file is written back below,
                // which drops the retired key.
                var retiredFolders = PictureFoldersRetired.Notices(json, profile);
                foreach (string line in retiredFolders)
                {
                    DiagnosticLog.Info(Category, line);
                    lock (notices)
                    {
                        notices.Add(line);
                    }
                }

                // The interrupt needs the wake word (2026-09-13); a profile saved before that
                // rule loads with it off, and the file follows at the next save.
                if (loaded.SttInterrupt && !loaded.SttWake)
                {
                    loaded.SttInterrupt = false;
                    DiagnosticLog.Info(Category, "Interrupt switched off: it needs the wake word on.");
                }

                // A plain key in the file — a hand edit, a file from before, the LLM API key before 2026-09-28 — is
                // encrypted as it loads and the file written back at once (the user's call: all three keys, no
                // retyping). A failed write keeps the encrypted values in memory for the next save to write.
                if (SettingsSecrets.ProtectAtRest(loaded) | moved | seeds | retiredFolders.Count > 0)
                {
                    try
                    {
                        Profiles.WriteProfileFile(filePath, loaded);
                        DiagnosticLog.Info(Category, "Wrote the profile back: plain API keys encrypted, a moved setting or a retired one dropped.");
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        DiagnosticLog.Warn(Category, $"Could not write the encrypted API keys back ({ex.Message}); the next save will.");
                    }
                }

                return loaded;
            }

            DiagnosticLog.Warn(Category, "Settings file parsed to null. Using defaults; every session is kept.");
        }
        catch (JsonException ex)
        {
            DiagnosticLog.Error(Category, $"Settings file is corrupt ({ex.Message}). Using defaults; every session is kept.", ex);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error(Category, $"Could not read settings ({ex.Message}). Using defaults; every session is kept.", ex);
        }

        return FallbackDefaults();
    }

    /// <summary>
    /// The defaults a profile.json that can't be read falls back to (2026-12-05, a review finding): Session retention 0,
    /// every session kept. The compiled default is 365 days (30 from 2026-12-05 to 2026-12-07) and the start purges at every profile bind; a broken or locked
    /// file must never cost sessions, and the fallback's first save writes this whole snapshot, so the 0 has to be here,
    /// not a skip flag. A missing file is a new profile and keeps the plain defaults, unless the profile already holds sessions
    /// (<see cref="HoldsSessions"/>, 2026-12-06, review #36), which takes these.
    /// </summary>
    internal static AppSettingsData FallbackDefaults() => new() { SessionRetentionDays = 0 };

    /// <summary>
    /// Whether the profile folder <paramref name="profileDirectory"/> holds a session store: <c>db/sessions/sessions.db</c>, or a legacy one at its
    /// root that the store moves at its first open (review #36).
    /// </summary>
    internal static bool HoldsSessions(string? profileDirectory) =>
        profileDirectory is { Length: > 0 } dir
        && (File.Exists(Path.Combine(dir, Sessions.SessionStore.FolderName, Sessions.SessionStore.FileName)) || File.Exists(Path.Combine(dir, Sessions.SessionStore.FileName)));

    /// <summary>
    /// How a profile file is read: <see cref="SettingsJsonContext"/>'s metadata with a JSON <c>null</c> skipped for every property
    /// that is never null in code, so its default stands (the third 2026-10-04 review). System.Text.Json writes the null into a
    /// non-nullable <c>string</c> or <c>List&lt;string&gt;</c> all the same: <c>"LlmModel": null</c> threw at <c>/settings</c>'
    /// <c>.Trim()</c>, a null list in <see cref="Copy"/>'s spread and <c>ForbiddenStrings.Find</c>. The review before patched five
    /// lists by hand; this covers every field, a new one included. The nullable ones (<c>ToolbarItems</c> and the like) still read
    /// null as null. <c>RespectNullableAnnotations</c> was not the way: it throws, and the whole file would fall back to defaults.
    /// </summary>
    internal static JsonTypeInfo<AppSettingsData> ReadInfo { get; } = BuildReadInfo();

    private static JsonTypeInfo<AppSettingsData> BuildReadInfo()
    {
        var options = new JsonSerializerOptions(SettingsJsonContext.Default.Options)
        {
            TypeInfoResolver = SettingsJsonContext.Default.WithAddedModifier(KeepDefaultForNull),
        };
        return (JsonTypeInfo<AppSettingsData>)options.GetTypeInfo(typeof(AppSettingsData));
    }

    /// <summary>A non-nullable reference property's setter wrapped to pass a null by: the property keeps its initial value.</summary>
    private static void KeepDefaultForNull(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object)
        {
            return;
        }

        foreach (var property in info.Properties)
        {
            if (property.Set is { } set && !property.IsSetNullable && !property.PropertyType.IsValueType)
            {
                property.Set = (target, value) =>
                {
                    if (value is not null)
                    {
                        set(target, value);
                    }
                };
            }
        }
    }

    /// <summary>
    /// A hand-written copy, because the alternative is reflection.
    ///
    /// <para>Every new field must be added here as well as to <see cref="AppSettingsData"/>. A
    /// missed field loses its value on the next <see cref="Update"/> rather than failing loudly,
    /// so <c>AppSettingsTests</c> round-trips a fully non-default object to turn the omission
    /// into a test failure.</para>
    /// </summary>
    internal static AppSettingsData Copy(AppSettingsData source) => new()
    {
        SchemaVersion = source.SchemaVersion,
        CommandTypoIntercept = source.CommandTypoIntercept,
        KeepMessageHistory = source.KeepMessageHistory,
        ModelAvatar = source.ModelAvatar,
        UserAvatar = source.UserAvatar,
        UserLineStyle = source.UserLineStyle,
        DraftEditor = source.DraftEditor,
        CodeEditor = source.CodeEditor,
        ImageEditor = source.ImageEditor,
        ThemedBackground = source.ThemedBackground,
        ThemedExternalWindows = source.ThemedExternalWindows,
        GradientRules = source.GradientRules,
        ReplyFooter = source.ReplyFooter,
        WebFooter = source.WebFooter,
        CheckForUpdatesAtStart = source.CheckForUpdatesAtStart,
        ViewerLeft = source.ViewerLeft,
        ViewerTop = source.ViewerTop,
        CameraWindowLeft = source.CameraWindowLeft,
        CameraWindowTop = source.CameraWindowTop,
        ShortcutOffered = source.ShortcutOffered,
        LogWindowLeft = source.LogWindowLeft,
        LogWindowTop = source.LogWindowTop,
        ProcessWindowLeft = source.ProcessWindowLeft,
        ProcessWindowTop = source.ProcessWindowTop,
        DockerLogWindowLeft = source.DockerLogWindowLeft,
        DockerLogWindowTop = source.DockerLogWindowTop,
        VideoWindowLeft = source.VideoWindowLeft,
        VideoWindowTop = source.VideoWindowTop,
        BrowserWindowLeft = source.BrowserWindowLeft,
        BrowserWindowTop = source.BrowserWindowTop,
        YouTubeTools = source.YouTubeTools,
        YouTubeApiKey = source.YouTubeApiKey,
        YouTubeSearchMaxResults = source.YouTubeSearchMaxResults,
        YouTubeAutoplay = source.YouTubeAutoplay,
        YouTubeVoice = source.YouTubeVoice,
        YouTubeOpenLinksIn = source.YouTubeOpenLinksIn,
        YouTubeSearchOrder = source.YouTubeSearchOrder,
        YouTubeSafeSearch = source.YouTubeSafeSearch,
        YouTubeRegion = source.YouTubeRegion,
        YouTubeLanguage = source.YouTubeLanguage,
        ThumbsWindowLeft = source.ThumbsWindowLeft,
        ThumbsWindowTop = source.ThumbsWindowTop,
        HideExitAutocomplete = source.HideExitAutocomplete,
        EmojiPicker = source.EmojiPicker,
        InputGhost = source.InputGhost,
        ClearButton = source.ClearButton,
        MidiInput = source.MidiInput,
        TranscriptThumbnails = source.TranscriptThumbnails,
        MemoryMode = source.MemoryMode,
        PastePreviewLines = source.PastePreviewLines,
        QueueCancelMode = source.QueueCancelMode,
        QueueMode = source.QueueMode,
        ShowWorkingDirectory = source.ShowWorkingDirectory,
        ShowHeader = source.ShowHeader,
        ToolbarItems = source.ToolbarItems is null ? null : [.. source.ToolbarItems],
        StatusBarItems = source.StatusBarItems is null ? null : [.. source.StatusBarItems],
        StatusBarOrder = source.StatusBarOrder is null ? null : [.. source.StatusBarOrder],
        StatusBarRight = source.StatusBarRight is null ? null : [.. source.StatusBarRight],
        HintsBar = source.HintsBar,
        ToolbarRight = source.ToolbarRight is null ? null : [.. source.ToolbarRight],
        ToolbarLastItems = source.ToolbarLastItems is null ? null : [.. source.ToolbarLastItems],
        PerformanceBarItems = source.PerformanceBarItems is null ? null : [.. source.PerformanceBarItems],
        PerformanceBarLastItems = source.PerformanceBarLastItems is null ? null : [.. source.PerformanceBarLastItems],
        ToolbarOrder = source.ToolbarOrder is null ? null : [.. source.ToolbarOrder],
        PerformanceBarOrder = source.PerformanceBarOrder is null ? null : [.. source.PerformanceBarOrder],
        PerformanceBarLeft = source.PerformanceBarLeft is null ? null : [.. source.PerformanceBarLeft],
        PerformanceBarRight = source.PerformanceBarRight is null ? null : [.. source.PerformanceBarRight],
        HomeBarItems = source.HomeBarItems is null ? null : [.. source.HomeBarItems],
        HomeBarLastItems = source.HomeBarLastItems is null ? null : [.. source.HomeBarLastItems],
        HomeBarLeft = source.HomeBarLeft is null ? null : [.. source.HomeBarLeft],
        HomeBarRight = source.HomeBarRight is null ? null : [.. source.HomeBarRight],
        HomeBarAliases = source.HomeBarAliases is null ? null : new Dictionary<string, string>(source.HomeBarAliases, StringComparer.Ordinal),
        HomeBarGlyphs = source.HomeBarGlyphs is null ? null : new Dictionary<string, string>(source.HomeBarGlyphs, StringComparer.Ordinal),
        BarOrder = source.BarOrder is null ? null : [.. source.BarOrder],
        PerformanceBarLook = source.PerformanceBarLook,
        Theme = source.Theme,
        TranscriptMarkdown = source.TranscriptMarkdown,
        WelcomeSplashMode = source.WelcomeSplashMode,
        MenuMaxHeight = source.MenuMaxHeight,
        WorkingDirectory = source.WorkingDirectory,
        SessionLogging = source.SessionLogging,
        SessionNamingMode = source.SessionNamingMode,
        SessionRetentionDays = source.SessionRetentionDays,
        SessionSearchMaxResults = source.SessionSearchMaxResults,
        SessionShowName = source.SessionShowName,
        SessionTabTitle = source.SessionTabTitle,
        PrivateAtStart = source.PrivateAtStart,
        PrivatePictures = source.PrivatePictures,
        PrivateDeletes = source.PrivateDeletes,
        PrivateLearning = source.PrivateLearning,
        SessionSaveThinking = source.SessionSaveThinking,
        SessionTool = source.SessionTool,
        LlmApiKey = source.LlmApiKey,
        LlmServers = source.LlmServers is null ? null : [.. source.LlmServers],   // 2026-12-09, Item #6: the entries are records
        LlmServersPendingKey = source.LlmServersPendingKey,
        LlmAutoCompactPercent = source.LlmAutoCompactPercent,
        LlmMaxTurns = source.LlmMaxTurns,
        LlmCompactKeepRecent = source.LlmCompactKeepRecent,
        LlmPictureKeep = source.LlmPictureKeep,
        LlmPictureMegabytes = source.LlmPictureMegabytes,
        LlmCompactShowSummary = source.LlmCompactShowSummary,
        LlmCompactType = source.LlmCompactType,
        LlmContextLength = source.LlmContextLength,
        LlmMidTurnUsage = source.LlmMidTurnUsage,
        LlmMaxToolIterations = source.LlmMaxToolIterations,
        PlanGapPasses = source.PlanGapPasses,
        PlanSizeLimit = source.PlanSizeLimit,   // 2026-12-08
        PlanGapCleanPasses = source.PlanGapCleanPasses,
        ConfirmFocusByChange = source.ConfirmFocusByChange,
        PlanGapAskUser = source.PlanGapAskUser,
        PlanGapStopTone = source.PlanGapStopTone,
        RalphLoopReviewer = source.RalphLoopReviewer,
        RalphLoopCheckpoint = source.RalphLoopCheckpoint,
        RalphLoopPasses = source.RalphLoopPasses,
        RalphLoopPassesPerStep = source.RalphLoopPassesPerStep,
        RalphLoopCheckTimeoutSeconds = source.RalphLoopCheckTimeoutSeconds,
        RalphLoopTokenBudget = source.RalphLoopTokenBudget,
        RalphLoopStopTone = source.RalphLoopStopTone,
        CodeAuditPasses = source.CodeAuditPasses,
        CodeAuditCleanPasses = source.CodeAuditCleanPasses,
        CodeAuditLowKeepsStreak = source.CodeAuditLowKeepsStreak,
        CodeAuditAskUser = source.CodeAuditAskUser,
        CodeAuditFocus = source.CodeAuditFocus is null ? null : [.. source.CodeAuditFocus],
        CodeAuditWebResearch = source.CodeAuditWebResearch,
        CodeAuditPassToolCalls = source.CodeAuditPassToolCalls,
        CodeAuditStopTone = source.CodeAuditStopTone,
        LlmModel = source.LlmModel,
        LlmOfferTools = source.LlmOfferTools,
        LlmReasoning = source.LlmReasoning,
        LlmRequestTimeoutSeconds = source.LlmRequestTimeoutSeconds,
        LlmToolCompactType = source.LlmToolCompactType,
        LlmTurnTimeoutSeconds = source.LlmTurnTimeoutSeconds,
        LlmUrl = source.LlmUrl,
        LlmUseFunVerbs = source.LlmUseFunVerbs,
        LlmOneLocalModel = source.LlmOneLocalModel,
        LlmShowThinking = source.LlmShowThinking,
        TranscriptCommandOutput = source.TranscriptCommandOutput,
        LlmPreserveThinking = source.LlmPreserveThinking,
        LlmSampling = LlmSamplingEntry.CopyAll(source.LlmSampling),
        LlmSamplingVariable = source.LlmSamplingVariable?.Copy(),
        LlmSamplingCards = source.LlmSamplingCards,
        TtsHttpUrl = source.TtsHttpUrl,
        TtsOutput = source.TtsOutput,
        TtsSource = source.TtsSource,
        TtsSpeed = source.TtsSpeed,
        TtsVoice = source.TtsVoice,
        TtsVoice2 = source.TtsVoice2,
        TtsVoiceMix = source.TtsVoiceMix,
        TtsVoicePreview = source.TtsVoicePreview,
        SttInput = source.SttInput,
        SttDestination = source.SttDestination,
        SttInterrupt = source.SttInterrupt,
        SttInterruptConfirmMs = source.SttInterruptConfirmMs,
        SttInterruptEchoGuard = source.SttInterruptEchoGuard,
        SttPushToTalkKey = source.SttPushToTalkKey,
        SttVoskModel = source.SttVoskModel,
        SttWake = source.SttWake,
        SttWakePhrase = source.SttWakePhrase,
        SttWhisperModel = source.SttWhisperModel,
        AgentSkills = source.AgentSkills,
        GlobalSkills = source.GlobalSkills,
        GlobalCommands = source.GlobalCommands,
        ExternalSkills = source.ExternalSkills,
        ProjectSkills = source.ProjectSkills,
        ProjectFile = source.ProjectFile,
        ReflectionAutoLearn = source.ReflectionAutoLearn,
        ReflectionCooldownMinutes = source.ReflectionCooldownMinutes,
        ReflectionCooldownMode = source.ReflectionCooldownMode,
        ReflectionConfirmMode = source.ReflectionConfirmMode,
        ReflectionMode = source.ReflectionMode,
        ReflectionIncludesSessions = source.ReflectionIncludesSessions,
        ReflectionMaxRequests = source.ReflectionMaxRequests,
        ReflectionMinToolCalls = source.ReflectionMinToolCalls,
        ReflectionReasoning = source.ReflectionReasoning,
        ReflectionProfile = source.ReflectionProfile,
        ReflectionWindow = source.ReflectionWindow,
        ReflectionYieldsToTurns = source.ReflectionYieldsToTurns,
        ReflectionEditsSupportingFiles = source.ReflectionEditsSupportingFiles,
        SkillCompactMode = source.SkillCompactMode,
        SkillHashMention = source.SkillHashMention,
        ToolsDisabled = [.. source.ToolsDisabled],
        ToolsDollarMention = source.ToolsDollarMention,
        ToolCollapseCount = source.ToolCollapseCount,
        CodeCollapseCount = source.CodeCollapseCount,
        ShowFileDiffs = source.ShowFileDiffs,
        DiffMaxLines = source.DiffMaxLines,
        DiffCollapseCount = source.DiffCollapseCount,
        AskMaxChoices = source.AskMaxChoices,
        AskMaxQuestions = source.AskMaxQuestions,
        AskUser = source.AskUser,
        AskRepeatGuard = source.AskRepeatGuard,
        CameraTools = source.CameraTools,
        CameraShutter = source.CameraShutter,
        CameraPreview = source.CameraPreview,
        CameraDevice = source.CameraDevice,
        CameraResolution = source.CameraResolution,
        CameraKeepInSessions = source.CameraKeepInSessions,
        CameraWatchSeconds = source.CameraWatchSeconds,
        CameraWatchThreshold = source.CameraWatchThreshold,
        CameraWatchUnprompted = source.CameraWatchUnprompted,
        CameraWatchMinGapSeconds = source.CameraWatchMinGapSeconds,
        ScreenTools = source.ScreenTools,
        ScreenAsk = source.ScreenAsk,
        ScreenPreview = source.ScreenPreview,
        ScreenKeepInSessions = source.ScreenKeepInSessions,
        FileMentionFolderMode = source.FileMentionFolderMode,
        FileAtMention = source.FileAtMention,
        FileBrowserMode = source.FileBrowserMode,
        FileTools = source.FileTools,
        FileTreeMaxLength = source.FileTreeMaxLength,
        FileTreeShowSizes = source.FileTreeShowSizes,
        FileViewImageMaxPerCall = source.FileViewImageMaxPerCall,
        FileSearchMaxResults = source.FileSearchMaxResults,
        ImageTools = source.ImageTools,
        ShoppingTools = source.ShoppingTools,
        MonitorTools = source.MonitorTools,
        MonitorInputNames = source.MonitorInputNames is null ? null : new Dictionary<string, string>(source.MonitorInputNames, StringComparer.Ordinal),
        MonitorInputsHidden = source.MonitorInputsHidden is null ? null : [.. source.MonitorInputsHidden],
        MonitorPcInputs = source.MonitorPcInputs is null ? null : [.. source.MonitorPcInputs],
        MonitorInputsSeen = source.MonitorInputsSeen is null ? null : [.. source.MonitorInputsSeen],
        MonitorSetups = source.MonitorSetups is null ? null : [.. source.MonitorSetups],
        MonitorProfileSetup = source.MonitorProfileSetup,
        ImageEditQuality = source.ImageEditQuality,
        ImageEditMetadata = source.ImageEditMetadata,
        ImageEditMode = source.ImageEditMode,
        VideoTools = source.VideoTools,
        VideoFilesPlayIn = source.VideoFilesPlayIn,
        ImageEditOutputFolder = source.ImageEditOutputFolder,
        GitLibDiffMaxLines = source.GitLibDiffMaxLines,
        GitLibLogMaxCommits = source.GitLibLogMaxCommits,
        GitLibTools = source.GitLibTools,
        GitLibEmail = source.GitLibEmail,
        GitLibName = source.GitLibName,
        ObsidianTools = source.ObsidianTools,
        ObsidianAllowDelete = source.ObsidianAllowDelete,
        ObsidianVault = source.ObsidianVault,
        SqlTools = source.SqlTools,
        SqlMode = source.SqlMode,
        SqlStatementsAllowed = source.SqlStatementsAllowed is null ? null : [.. source.SqlStatementsAllowed],
        SqlConnectionsOffered = source.SqlConnectionsOffered is null ? null : [.. source.SqlConnectionsOffered],
        DatabasePercentMention = source.DatabasePercentMention,
        SqlQueryMaxRows = source.SqlQueryMaxRows,
        SqlQueryTimeoutSeconds = source.SqlQueryTimeoutSeconds,
        QueryResultMaxChars = source.QueryResultMaxChars,
        OracleTools = source.OracleTools,
        OracleMode = source.OracleMode,
        OracleStatementsAllowed = source.OracleStatementsAllowed is null ? null : [.. source.OracleStatementsAllowed],
        OracleConnectionsOffered = source.OracleConnectionsOffered is null ? null : [.. source.OracleConnectionsOffered],
        OracleQueryMaxRows = source.OracleQueryMaxRows,
        OracleQueryTimeoutSeconds = source.OracleQueryTimeoutSeconds,
        MySqlTools = source.MySqlTools,
        MySqlMode = source.MySqlMode,
        MySqlStatementsAllowed = source.MySqlStatementsAllowed is null ? null : [.. source.MySqlStatementsAllowed],
        MySqlConnectionsOffered = source.MySqlConnectionsOffered is null ? null : [.. source.MySqlConnectionsOffered],
        MySqlQueryMaxRows = source.MySqlQueryMaxRows,
        MySqlQueryTimeoutSeconds = source.MySqlQueryTimeoutSeconds,
        SqliteTools = source.SqliteTools,
        SqliteMode = source.SqliteMode,
        SqliteStatementsAllowed = source.SqliteStatementsAllowed is null ? null : [.. source.SqliteStatementsAllowed],
        SqliteDatabasesOffered = source.SqliteDatabasesOffered is null ? null : [.. source.SqliteDatabasesOffered],
        SqliteSandboxFiles = source.SqliteSandboxFiles,
        SqliteQueryMaxRows = source.SqliteQueryMaxRows,
        SqliteQueryTimeoutSeconds = source.SqliteQueryTimeoutSeconds,
        DuckDbTools = source.DuckDbTools,
        DuckDbMode = source.DuckDbMode,
        DuckDbStatementsAllowed = source.DuckDbStatementsAllowed is null ? null : [.. source.DuckDbStatementsAllowed],
        DuckDbDatabasesOffered = source.DuckDbDatabasesOffered is null ? null : [.. source.DuckDbDatabasesOffered],
        DuckDbSandboxFiles = source.DuckDbSandboxFiles,
        DuckDbQueryMaxRows = source.DuckDbQueryMaxRows,
        DuckDbQueryTimeoutSeconds = source.DuckDbQueryTimeoutSeconds,
        PostgresTools = source.PostgresTools,
        PostgresMode = source.PostgresMode,
        PostgresStatementsAllowed = source.PostgresStatementsAllowed is null ? null : [.. source.PostgresStatementsAllowed],
        PostgresConnectionsOffered = source.PostgresConnectionsOffered is null ? null : [.. source.PostgresConnectionsOffered],
        PostgresQueryMaxRows = source.PostgresQueryMaxRows,
        PostgresQueryTimeoutSeconds = source.PostgresQueryTimeoutSeconds,
        UncTools = source.UncTools,
        UncWrites = source.UncWrites,
        DockerTools = source.DockerTools,
        EventLogTools = source.EventLogTools,
        EventLogComputersOffered = source.EventLogComputersOffered is null ? null : [.. source.EventLogComputersOffered],
        EventLogMaxEvents = source.EventLogMaxEvents,
        EventLogScanLimit = source.EventLogScanLimit,
        NetworkTools = source.NetworkTools,
        NetworkToolsReach = source.NetworkToolsReach,
        NetworkMaxHostsPerTurn = source.NetworkMaxHostsPerTurn,
        NetworkMaxPortsPerTurn = source.NetworkMaxPortsPerTurn,
        NetworkAllowedHosts = [.. source.NetworkAllowedHosts],
        NetworkDeniedHosts = [.. source.NetworkDeniedHosts],
        ServiceTools = source.ServiceTools,
        ServiceWrites = source.ServiceWrites,
        ServiceComputersOffered = source.ServiceComputersOffered is null ? null : [.. source.ServiceComputersOffered],
        TaskTools = source.TaskTools,
        TaskWrites = source.TaskWrites,
        TaskComputersOffered = source.TaskComputersOffered is null ? null : [.. source.TaskComputersOffered],
        DirectoryTools = source.DirectoryTools,
        DirectoryDomainsOffered = source.DirectoryDomainsOffered is null ? null : [.. source.DirectoryDomainsOffered],
        DockerWrites = source.DockerWrites,
        DockerEnginePipe = source.DockerEnginePipe,
        DockerServers = source.DockerServers,
        DockerServerContainers = source.DockerServerContainers is null ? null : [.. source.DockerServerContainers],
        DockerServerMatchWords = [.. source.DockerServerMatchWords],
        DockerServerStopTimeoutSeconds = source.DockerServerStopTimeoutSeconds,
        DockerServerPostStopDelaySeconds = source.DockerServerPostStopDelaySeconds,
        DockerServerReadyTimeoutSeconds = source.DockerServerReadyTimeoutSeconds,
        DockerServerOneAtATime = source.DockerServerOneAtATime,
        DockerServerStopOnExit = source.DockerServerStopOnExit,
        UncSharesOffered = source.UncSharesOffered is null ? null : [.. source.UncSharesOffered],
        UncCaretMention = source.UncCaretMention,
        ComfyTools = source.ComfyTools,
        ComfyUrl = source.ComfyUrl,
        ComfyWorkflowsOffered = source.ComfyWorkflowsOffered is null ? null : [.. source.ComfyWorkflowsOffered],
        ComfyStarMention = source.ComfyStarMention,
        ComfyTimeoutSeconds = source.ComfyTimeoutSeconds,
        ComfyMaxPicturesPerCall = source.ComfyMaxPicturesPerCall,
        ComfyReinforceNegatives = source.ComfyReinforceNegatives,
        ComfyShowPrompts = source.ComfyShowPrompts,
        ComfyPictureStrip = source.ComfyPictureStrip,
        BotChatLlmMode = source.BotChatLlmMode,
        BotChatMultiEmbedded = source.BotChatMultiEmbedded,
        BotChatMultiEmbeddedKill = source.BotChatMultiEmbeddedKill,
        BotChatLimitedComfyWorkflows = source.BotChatLimitedComfyWorkflows is null ? null : [.. source.BotChatLimitedComfyWorkflows],
        BotChatImageMode = source.BotChatImageMode,
        BotChatImg2ImgMode = source.BotChatImg2ImgMode,
        BotChatImageAsync = source.BotChatImageAsync,
        BotChatNonTtsDelaySeconds = source.BotChatNonTtsDelaySeconds,
        BotChatMaxTurns = source.BotChatMaxTurns,
        BotChatLimitedTools = source.BotChatLimitedTools is null ? null : [.. source.BotChatLimitedTools],
        BotChatLimitedSkills = source.BotChatLimitedSkills is null ? null : [.. source.BotChatLimitedSkills],
        BotChatMemory = source.BotChatMemory,
        BotChatMemoryMode = source.BotChatMemoryMode,
        BotChatVision = source.BotChatVision,
        BotChatCamera = source.BotChatCamera,
        BotChatRecentContext = source.BotChatRecentContext,
        ClaudeCodeExecutable = source.ClaudeCodeExecutable,
        ClaudeCodePermissions = source.ClaudeCodePermissions,
        ClaudeCodeModel = source.ClaudeCodeModel,
        ClaudeCodeEffort = source.ClaudeCodeEffort,
        Advisors = source.Advisors,
        AdvisorList = source.AdvisorList is null ? null : [.. source.AdvisorList],
        AdvisorContext = source.AdvisorContext,
        AdvisorCallsPerTurn = source.AdvisorCallsPerTurn,
        AdvisorMaxToolIterations = source.AdvisorMaxToolIterations,
        AdvisorThreadPairs = source.AdvisorThreadPairs,
        AdvisorEmbedded = source.AdvisorEmbedded,
        AdvisorConfirm = source.AdvisorConfirm,
        AnthropicApi = source.AnthropicApi,
        AnthropicApiKey = source.AnthropicApiKey,
        AnthropicApiMaxTokens = source.AnthropicApiMaxTokens,
        AnthropicApiPromptCaching = source.AnthropicApiPromptCaching,
        ClaudeCodeServer = source.ClaudeCodeServer,
        OpenAIApi = source.OpenAIApi,
        OpenAIApiKey = source.OpenAIApiKey,
        HostedApis = Settings.HostedApis.Copy(source.HostedApis),   // 2026-12-11: a new dictionary over the same records
        OpenAIApiMaxTokens = source.OpenAIApiMaxTokens,
        OpenAIApiOrganization = source.OpenAIApiOrganization,
        OpenAIApiProject = source.OpenAIApiProject,
        EmbeddedBackend = source.EmbeddedBackend,
        EmbeddedContextSize = source.EmbeddedContextSize,
        EmbeddedVramBudget = source.EmbeddedVramBudget,
        EmbeddedHfDownloadType = source.EmbeddedHfDownloadType,
        EmbeddedGpuLayers = source.EmbeddedGpuLayers,
        EmbeddedVision = source.EmbeddedVision,
        EmbeddedVramOnly = source.EmbeddedVramOnly,
        EmbeddedLlmServer = source.EmbeddedLlmServer,
        EmbeddedDrafter = source.EmbeddedDrafter,
        EmbeddedIdleUnloadMinutes = source.EmbeddedIdleUnloadMinutes,
        EmbeddedKvCache = source.EmbeddedKvCache,
        EmbeddedFitContext = source.EmbeddedFitContext,
        EmbeddedWarmup = source.EmbeddedWarmup,
        HomeAssistantTools = source.HomeAssistantTools,
        HomeAssistantUrl = source.HomeAssistantUrl,
        HomeAssistantToken = source.HomeAssistantToken,
        HomeAssistantActionPolicy = source.HomeAssistantActionPolicy,
        HomeAssistantSafeServices = source.HomeAssistantSafeServices is null ? null : [.. source.HomeAssistantSafeServices],
        HomeAssistantAssistAgent = source.HomeAssistantAssistAgent,
        HomeAssistantTimeoutSeconds = source.HomeAssistantTimeoutSeconds,
        PrintTools = source.PrintTools,
        PrintActionPolicy = source.PrintActionPolicy,
        PrintDefaultPrinter = source.PrintDefaultPrinter,
        PrintFontSize = source.PrintFontSize,
        PdfEngine = source.PdfEngine,
        WebUi = source.WebUi,
        WebUiPort = source.WebUiPort,
        WebUiReach = source.WebUiReach,
        WebUiHttpsAddress = source.WebUiHttpsAddress,
        WebUiCommands = source.WebUiCommands,
        WebUiConnectionDetails = source.WebUiConnectionDetails,
        WebUiBotCheckControl = source.WebUiBotCheckControl,
        WebUiHomeControls = source.WebUiHomeControls,
        WebUiChatControls = source.WebUiChatControls,
        WebUiVoice = source.WebUiVoice,
        WebUiShoppingControls = source.WebUiShoppingControls,
        WebUiYouTubeControls = source.WebUiYouTubeControls,
        WebUiProfileTheme = source.WebUiProfileTheme,
        WebUiToken = source.WebUiToken,
        TimerTools = source.TimerTools,
        TimerTone = source.TimerTone,
        TimerCommandPriority = source.TimerCommandPriority,
        TimerLoopPriority = source.TimerLoopPriority,
        ClockTools = source.ClockTools,
        HelpTools = source.HelpTools,
        FileDeletesToRecycleBin = source.FileDeletesToRecycleBin,
        FileCheckpoints = source.FileCheckpoints,
        FileCheckpointKeepDays = source.FileCheckpointKeepDays,
        FileCheckpointMaxMegabytes = source.FileCheckpointMaxMegabytes,
        FileCheckpointLargestFileMegabytes = source.FileCheckpointLargestFileMegabytes,
        WebBrowserSignInMode = source.WebBrowserSignInMode,
        ShellCodeLanguages = [.. source.ShellCodeLanguages],
        ShellCodeTimeoutSeconds = source.ShellCodeTimeoutSeconds,
        ShellCommandAllowed = [.. source.ShellCommandAllowed],
        ShellCommandPolicy = source.ShellCommandPolicy,
        ShellDefault = source.ShellDefault,
        ShellForegroundCapSeconds = source.ShellForegroundCapSeconds,
        ShellOutputMaxChars = source.ShellOutputMaxChars,
        ShellPolice = source.ShellPolice,
        ShellPoliceStrings = source.ShellPoliceStrings,
        ShellPoliceDatabases = source.ShellPoliceDatabases,
        ShellPoliceAdmin = source.ShellPoliceAdmin,
        ShellPoliceProjectFile = source.ShellPoliceProjectFile,
        ShellPoliceForbiddenStrings = [.. source.ShellPoliceForbiddenStrings],
        ShellPoliceWatch = source.ShellPoliceWatch,
        ShellIsolation = source.ShellIsolation,
        ShellIsolationNetwork = source.ShellIsolationNetwork,
        ShellIsolationHosts = [.. source.ShellIsolationHosts],
        ShellIsolationHostsInternet = source.ShellIsolationHostsInternet,
        ShellIsolationReadFolders = [.. source.ShellIsolationReadFolders],
        ShellPreferNative = source.ShellPreferNative,
        ShellTimeoutSeconds = source.ShellTimeoutSeconds,
        WebBrowserMode = source.WebBrowserMode,
        WebBrowserNetworkMode = source.WebBrowserNetworkMode,
        WebBrowserPath = source.WebBrowserPath,
        WebBrowserBotcheckWindow = source.WebBrowserBotcheckWindow,
        WebBrowserHomePage = source.WebBrowserHomePage,
        BrowserPrivacy = source.BrowserPrivacy,
        WebOpenLinksIn = source.WebOpenLinksIn,
        WebSearchMaxResults = source.WebSearchMaxResults,
        WebDownloadMaxMegabytes = source.WebDownloadMaxMegabytes,
        WebSearchMethod = source.WebSearchMethod,
        WebSearxngUrl = source.WebSearxngUrl,
        WebMetasearchEngines = source.WebMetasearchEngines is null ? null : [.. source.WebMetasearchEngines],
        WebMetasearchSafeSearch = source.WebMetasearchSafeSearch,
        WebMetasearchBraveApiKey = source.WebMetasearchBraveApiKey,
        HuggingFaceTools = source.HuggingFaceTools,
        HuggingFaceApiKey = source.HuggingFaceApiKey,
        WebTools = source.WebTools,
        McpConnectTimeoutSeconds = source.McpConnectTimeoutSeconds,
        McpServers = source.McpServers,
        McpKeepInSessions = source.McpKeepInSessions,
        McpServersDisabled = [.. source.McpServersDisabled],
    };

    public void Dispose()
    {
        CancellationTokenSource? superseded;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            superseded = _pendingSave;
            _pendingSave = null;
            _saveTurn++;
        }

        Retire(superseded);
    }
}
