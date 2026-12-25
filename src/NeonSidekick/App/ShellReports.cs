using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Shell;

namespace NeonSidekick.App;

/// <summary>A wait's label while the work runs: the screen's spinner, or nothing (headless).</summary>
internal interface IShellSpinner
{
    /// <summary>Runs <paramref name="work"/> under <paramref name="label"/>.</summary>
    Task<T> RunAsync<T>(string label, Func<Task<T>> work);
}

/// <summary>Headless's spinner: none, the work awaited as it is.</summary>
internal sealed class NoShellSpinner : IShellSpinner
{
    /// <summary>The one instance.</summary>
    public static readonly NoShellSpinner Instance = new();

    /// <inheritdoc/>
    public Task<T> RunAsync<T>(string label, Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return work();
    }
}

/// <summary>
/// What <c>/shell</c>'s reports read (2026-12-01): the effective settings, the isolation host, the working folder, the locators, the runner for the
/// doctor's probes, the container (null off Windows or without one), the profile folder its record lives in, and the gate the check previews.
/// </summary>
internal sealed record ShellReportInputs(
    AppSettingsData Effective,
    ShellHost Host,
    WorkingDirectory Files,
    Interpreters Interpreters,
    ShellRunner Runner,
    ShellContainer? Container,
    string ProfileDirectory,
    CommandGate Gate)
{
    /// <summary>
    /// Whether the doctor draws a ⧉ after each path (2026-12-01, plan purrfect-sleeping-plum item #5): the screen's doctor with the pane on,
    /// where a click can land; never headless, check or env.
    /// </summary>
    public bool CopyGlyphs { get; init; }

    /// <summary>The doctor's prepare's <c>preparing</c> (2026-12-03, the review's #72): the screen's grants notice once a run, headless's own; null for none.</summary>
    public Func<string, IDisposable>? Preparing { get; init; }
}

/// <summary>
/// <c>/shell doctor</c>, <c>check</c> and <c>env</c>'s facts gathered (2026-12-01, the user's picks), shared by the screen and headless (the plan's
/// headless pass: the same reports, printed as <c>[notice]</c> lines there). The container's status and size walk run off the caller's thread.
/// </summary>
internal static class ShellReports
{
    /// <summary>The isolation status off the caller's thread: null on a Mac (Seatbelt keeps none), none without a container object.</summary>
    public static async Task<ShellIsolationStatus?> StatusAsync(ShellReportInputs inputs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (!inputs.Host.Windows)
        {
            return null;
        }

        if (inputs.Container is not { } container)
        {
            return ShellIsolationStatus.None;
        }

        string profile = inputs.ProfileDirectory;
        bool forHosts = IsolationNetworks.Resolve(inputs.Effective, inputs.Host.Windows) == IsolationNetwork.Hosts;   // its own container (2026-12-24)
        return await Task.Run(() => container.Status(profile, forHosts), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>hosts</c>'s hosts and whether the firewall holds the shell to them (2026-12-24), for the doctor's row while isolated; null in every other
    /// mode. Read off the caller's thread.
    /// </summary>
    private static async Task<string?> HostsAsync(ShellReportInputs inputs, CancellationToken cancellationToken)
    {
        if (!inputs.Effective.ShellIsolation || !inputs.Host.Windows || IsolationNetworks.Resolve(inputs.Effective, windows: true) != IsolationNetwork.Hosts)
        {
            return null;
        }

        var (hosts, problem) = IsolationHosts.Read(inputs.Effective.ShellIsolationHosts);
        bool internet = inputs.Effective.ShellIsolationHostsInternet;
        return problem ?? ShellText.HostsValue(hosts.Count, internet, hosts.Count == 0 ? null : ShellText.FirewallShort(
            inputs.Container is { } container ? await container.RulesStateAsync(inputs.ProfileDirectory, hosts, internet, cancellationToken).ConfigureAwait(false) : FirewallState.Unreadable));
    }

    /// <summary>
    /// <c>/shell doctor</c>'s report: the status and size, the working folder and tools judged as if isolation were on, then the probes while it is on
    /// (Windows) or always (a Mac: Seatbelt wraps one launch and leaves nothing behind). Since 2026-12-03 (plan reactive-taco item #1) each ✓ tool
    /// found is started in the container after the probes, and the status is read again after them: the probes' prepare is what grants a read
    /// folder just added (gap review pass 12), so the Granted block shows what the tools ran with.
    /// Since later on 2026-12-03 (the user's picks) with isolation off on Windows the inside write and each tool found are made and started as
    /// you, through cmd with no container, and the report says what isolation would do; the outside write and the network probes are skipped.
    /// Under Shell policy <c>ask</c> those starts aren't asked about, one by one, on purpose: you typed <c>/shell doctor</c>, and its lines are
    /// the app's fixed harmless checks, as its contained probes are (they go straight to the runner, past the policy, the police still watching).
    /// With the policy off, or no isolation on this system, nothing is started.
    /// </summary>
    public static async Task<ShellReport> DoctorAsync(ShellReportInputs inputs, IShellSpinner spinner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(spinner);
        var effective = inputs.Effective;
        var host = inputs.Host;
        var asIf = AppSettings.Copy(effective);
        asIf.ShellIsolation = true;
        var judged = ShellContainment.From(asIf, null, inputs.Files, host);
        var status = await StatusAsync(inputs, cancellationToken).ConfigureAwait(false);
        string? size = null;
        if (status?.ContainerFolder is { } folder)
        {
            size = FileText.Size(await spinner.RunAsync(ShellText.MeasuringLabel, () => Task.Run(() => ShellContainer.FolderBytes(folder), cancellationToken)).ConfigureAwait(false));
        }

        string root = inputs.Files.Root;
        string? folderReason = judged.Isolation?.Refusal is not null ? ShellContainment.FolderReason(root, host) : null;
        var kind = ShellKinds.Resolve(effective);
        var tools = new List<ShellDoctorTool>();
        void Tool(string label, string? path)
        {
            ShellProgramVerdict? verdict = path is not null && host.Windows && judged.Isolation is { } want
                ? ShellDoctor.JudgeProgram(path, want, ShellContainment.SystemFolders(), ShellContainment.ProgramFilesFolders(), host.FileExists, host.Access,
                    ShellContainment.WindowsPowerShellPath())
                : null;
            tools.Add(new ShellDoctorTool(label, path, verdict));
        }

        var interpreters = inputs.Interpreters;
        Tool(ShellKinds.Name(kind), interpreters.Locate(kind));
        if (host.Windows && kind != ShellKind.Cmd)
        {
            Tool(ShellKinds.Name(ShellKind.Cmd), interpreters.Locate(ShellKind.Cmd));
        }

        Tool("git", interpreters.Find("git"));
        Tool("dotnet", interpreters.Find("dotnet"));
        Tool("python", interpreters.Locate(CodeLanguage.Python));
        Tool("node", interpreters.Locate(CodeLanguage.Node));
        Tool("npm", interpreters.Find("npm"));

        ShellDoctorProbes? probes = null;
        string? skipped = null;
        IReadOnlyList<ShellDoctorTool> checkedTools = tools;
        ShellInsideWrite? unisolatedInside = null;
        if (!host.Backends.HasFlag(ShellBackends.Isolation))
        {
            skipped = ShellText.DoctorProbesNoBackend;
        }
        else if (ShellContainment.Holds(effective))
        {
            skipped = ShellText.DoctorProbesPolicyOff;   // 2026-12-01: nothing runs, and the probes would grant ahead of the held reconcile
        }
        else if (host.Windows && !effective.ShellIsolation)
        {
            // Isolation off (2026-12-03, the user's picks): the inside write and the tools run as you, through cmd with no container, and the
            // rows say what isolation would do; the outside write and the network probes need the container, so they're skipped.
            skipped = ShellText.DoctorProbesSkipped;
            if (interpreters.Locate(ShellKind.Cmd) is { } cmd && Directory.Exists(root))
            {
                ProcessLaunch Unisolated(string line) => ShellCommandLine.For(ShellKind.Cmd, line, cmd, root);
                (unisolatedInside, checkedTools) = await spinner.RunAsync(ShellText.CheckingUnisolatedLabel, async () =>
                {
                    var wrote = await ShellDoctor.WriteInsideAsync(inputs.Runner, Unisolated, root, ShellDoctor.ProbeFileName(), windows: true, cancellationToken).ConfigureAwait(false);
                    var started = await ShellDoctor.ProbeToolsAsync(inputs.Runner, Unisolated, tools, windows: true, ShellDoctor.ToolProbeTimeout, cancellationToken, isolated: false)
                        .ConfigureAwait(false);
                    return (wrote, started);
                }).ConfigureAwait(false);
            }
        }
        else
        {
            (probes, checkedTools) = await ProbesAsync(inputs, asIf, spinner, tools, cancellationToken).ConfigureAwait(false);
            status = await StatusAsync(inputs, cancellationToken).ConfigureAwait(false);
            if (status?.ContainerFolder is { } after)
            {
                size = FileText.Size(await spinner.RunAsync(ShellText.MeasuringLabel, () => Task.Run(() => ShellContainer.FolderBytes(after), cancellationToken)).ConfigureAwait(false));
            }
        }

        return ShellDoctor.Build(new ShellDoctorFacts(ShellKinds.Name(kind), root, host.Windows, effective.ShellIsolation, IsolationNetworks.Resolve(effective, host.Windows),
            status, size, folderReason, judged.Unavailable, checkedTools, probes?.Lines, skipped,
            probes?.InsideWrote ?? unisolatedInside?.Wrote, probes?.InsideNotRun ?? unisolatedInside?.NotRun, probes?.InsideFile ?? unisolatedInside?.File, probes?.Outside,
            CommandsRun: !ShellContainment.Holds(effective),   // the try hint's condition (2026-12-04): Shell policy isn't off
            Police: ShellText.DoctorPolice(effective.ShellPolice, effective.ShellPoliceWatch, host.Backends.HasFlag(ShellBackends.Watch),
                [.. Enum.GetValues<PoliceJurisdiction>().Where(which => ShellPoliceChecks.Covers(effective, which))]),
            InsideDeleted: probes?.InsideDeleted ?? unisolatedInside?.Deleted,
            Hosts: await HostsAsync(inputs, cancellationToken).ConfigureAwait(false)),
            inputs.CopyGlyphs);
    }

    /// <summary>
    /// The doctor's probes: the container prepared as any start's, then short isolated launches (cmd on Windows, the login shell on a Mac), then each
    /// ✓ tool started through the same launch (2026-12-03, plan reactive-taco item #1). When it gives up early (no shell, no working folder, a
    /// refused prepare) it has one skip line and the tools come back as they went in, judged.
    /// </summary>
    private static async Task<(ShellDoctorProbes Probes, IReadOnlyList<ShellDoctorTool> Tools)> ProbesAsync(ShellReportInputs inputs, AppSettingsData isolated,
        IShellSpinner spinner, IReadOnlyList<ShellDoctorTool> tools, CancellationToken cancellationToken)
    {
        var host = inputs.Host;
        var interpreters = inputs.Interpreters;
        string root = inputs.Files.Root;
        var kind = host.Windows ? ShellKind.Cmd : interpreters.Locate(ShellKind.Zsh) is not null ? ShellKind.Zsh : ShellKind.Bash;
        if (interpreters.Locate(kind) is not { } executable || !Directory.Exists(root))
        {
            return (new ShellDoctorProbes(null, null, [new ShellProbeLine(ShellMark.Skip, ShellText.ProbesLabel,
                ShellText.ProbeNotRun(Directory.Exists(root) ? ShellKinds.Name(kind) + " " + ShellText.DoctorNotFound : root + " " + ShellText.DoctorNotFound))]), tools);
        }

        var containment = ShellContainment.From(isolated, new CommandRequest(ShellKinds.Name(kind), ShellText.ProbingLabel, []), inputs.Files, host);
        string? refused = containment.Backend == ShellBackend.AppContainer
            ? await spinner.RunAsync(ShellText.IsolationPreparing(root), () => ShellContainer.PrepareOrRefuseAsync(inputs.Container, containment, inputs.Preparing, cancellationToken)).ConfigureAwait(false)
            : null;
        if (refused is not null)
        {
            return (new ShellDoctorProbes(null, null, [new ShellProbeLine(ShellMark.Skip, ShellText.ProbesLabel, ShellText.ProbeNotRun(ShellCheck.StripError(refused).Split('\n')[0]))]), tools);
        }

        // The network probes (2026-12-02, the user's ask): the internet and the router on Windows; a Mac's one row since 2026-12-18 (the Mac pass's
        // 17.1), since its Seatbelt doesn't tell the internet from the local network.
        ProcessLaunch Launch(string line) => ShellCommandLine.For(kind, line, executable, root) with { Containment = containment };
        return await spinner.RunAsync(ShellText.ProbingLabel, async () =>
        {
            var probes = await ShellDoctor.ProbeAsync(inputs.Runner, Launch, root, host.UserFolder, host.Windows, host.FileExists, cancellationToken,
                host.Windows ? await ShellDoctor.NetTargetsAsync(IsolationNetworks.Resolve(isolated, windows: true), cancellationToken, containment.Isolation?.Hosts,
                        containment.Isolation?.HostsInternet == true).ConfigureAwait(false)
                    : await ShellDoctor.MacNetTargetsAsync(IsolationNetworks.Resolve(isolated, windows: false), cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            var started = await ShellDoctor.ProbeToolsAsync(inputs.Runner, Launch, tools, host.Windows, ShellDoctor.ToolProbeTimeout, cancellationToken).ConfigureAwait(false);
            return (probes, started);
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>/shell check</c>'s report: the line parsed as <c>/cmd</c> parses it (no <c>--bg</c>), the police judged over the working folder's root (never
    /// made), the policy previewed (headless's gate has no asker, so an ask reads as refused there), isolation judged for the shell's program. No
    /// report but the error when the line or the shell is wrong. Nothing runs, is saved or counted. Since 2026-12-25 (the review's #4: it said "would
    /// run" of a line every start refused) <c>hosts</c>'s firewall rules are read under <paramref name="spinner"/> too, only for a line that gets that far.
    /// </summary>
    public static async Task<(ShellReport? Report, string? Error)> CheckAsync(ShellReportInputs inputs, string rest, IShellSpinner spinner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(rest);
        ArgumentNullException.ThrowIfNull(spinner);
        var effective = inputs.Effective;
        if (!ChatScreen.TryParseCmd(rest, effective, out var kind, out string command, out bool background, out string? parseError))
        {
            return (null, parseError == ShellText.CmdUsage ? ShellText.CheckUsage : parseError ?? ShellText.CheckUsage);
        }

        if (background)
        {
            return (null, ShellText.CheckNoBackground);
        }

        if (inputs.Interpreters.Locate(kind) is not { } executable)
        {
            return (null, ShellText.ShellNotInstalled(kind));
        }

        var files = inputs.Files;
        string options = rest.Trim();
        options = options.EndsWith(command, StringComparison.Ordinal) ? options[..^command.Length] : "";
        string? shellGiven = options.Contains(ShellText.CmdShellOption, StringComparison.OrdinalIgnoreCase) ? ShellKinds.Name(kind) : null;
        var host = inputs.Host;
        var request = new CommandRequest(ShellKinds.Name(kind), command, CommandPrefix.All(command, kind));
        var policed = ShellPoliceChecks.Judge(request, command, files.Root, files, effective);
        var preview = inputs.Gate.Preview(request);
        string? unavailable = null;
        string? folderReason = null;
        string program = Path.GetFileName(executable);
        ShellProgramVerdict? verdict = null;
        string? lineRefusal = null;
        string? networkRefusal = null;
        string? unpassable = ShellCommandLine.Refusal(kind, command);
        if (effective.ShellIsolation)
        {
            var containment = ShellContainment.From(effective, request, files, host);
            unavailable = containment.Unavailable;
            folderReason = containment.Isolation?.Refusal is not null ? ShellContainment.FolderReason(files.Root, host) : null;
            if (containment.Backend == ShellBackend.AppContainer && containment.Isolation is { } want)
            {
                verdict = ShellDoctor.JudgeProgram(executable, want, ShellContainment.SystemFolders(), ShellContainment.ProgramFilesFolders(), host.FileExists, host.Access,
                    ShellContainment.WindowsPowerShellPath());
                program = verdict.RunsAs ?? program;
                lineRefusal = ShellContainment.ShellOpenRefusal(command, kind);   // as ShellRunner.CheckContainment refuses it (2026-12-02)
                if (unpassable is null && policed is null && want.Refusal is null
                    && preview.Kind is CommandPreviewKind.Yolo or CommandPreviewKind.Allowed or CommandPreviewKind.Asks)
                {
                    networkRefusal = await NetworkRefusalAsync(inputs, want, spinner, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        DiagnosticLog.Debug(ShellKinds.Category, "shell check: a dry run of a " + request.Kind + " line");
        var policeOff = effective.ShellPolice ? ShellPoliceChecks.Switchable.Where(which => !ShellPoliceChecks.Covers(effective, which)).ToList() : [];   // 2026-12-04
        return (ShellCheck.Build(new ShellCheckFacts(command, shellGiven, effective.ShellPolice, policed, preview, effective.ShellIsolation, folderReason, unavailable, program, verdict, lineRefusal,
            policeOff, unpassable, networkRefusal)), null);
    }

    /// <summary>Why <see cref="ShellContainer.PrepareAsync"/> would refuse <paramref name="want"/> over <c>hosts</c>'s list, or null.</summary>
    private static async Task<string?> NetworkRefusalAsync(ShellReportInputs inputs, ShellIsolationWant want, IShellSpinner spinner, CancellationToken cancellationToken)
    {
        if (want.HostsProblem is { } problem)
        {
            return ShellText.CheckHostsUnreadable(problem);
        }

        if (want.Hosts is not { Count: > 0 } hosts)
        {
            return null;
        }

        if (inputs.Container?.RulesGoing(inputs.ProfileDirectory) == true)
        {
            return ShellText.CheckRulesGoing;
        }

        var state = inputs.Container is { } container
            ? await spinner.RunAsync(ShellText.CheckingFirewallLabel, () => container.RulesStateAsync(inputs.ProfileDirectory, hosts, want.HostsInternet, cancellationToken)).ConfigureAwait(false)
            : FirewallState.Unreadable;
        return state == FirewallState.Match ? null : ShellText.CheckFirewallRefused(state);
    }

    /// <summary>
    /// <c>/shell env</c>'s report: the withheld names set now (every secret-named one while isolation is on, 2026-12-03, the review's #105), the
    /// overrides, and isolation's variables: the container's on Windows, the private temp's on a Mac.
    /// </summary>
    public static async Task<ShellReport> EnvAsync(ShellReportInputs inputs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var effective = inputs.Effective;
        var host = inputs.Host;
        bool isolated = effective.ShellIsolation && ShellContainment.Unavailability(host) is null;
        string? containerFolder = isolated && host.Windows ? (await StatusAsync(inputs, cancellationToken).ConfigureAwait(false))?.ContainerFolder : null;
        var containment = isolated ? ShellContainment.From(effective, null, inputs.Files, host) : null;
        var toolVariables = containment?.Isolation?.ToolVariables ?? new Dictionary<string, string>();
        var withheld = isolated ? ChildEnvironment.WithheldForIsolated() : ChildEnvironment.WithheldForMcp().Keys.ToList();
        string? seatbeltTemp = isolated && !host.Windows ? SeatbeltPaths.PrivateTemp(Path.GetTempPath(), inputs.ProfileDirectory) : null;
        return ShellEnvironmentView.Build(ShellKinds.Name(ShellKinds.Resolve(effective)), withheld, isolated, containerFolder, inputs.Files.Root, toolVariables, seatbeltTemp);
    }
}
