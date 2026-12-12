namespace NeonSidekick.Monitors;

/// <summary>
/// A saved monitor setup (2026-11-30, feature idea #55, the user's design): a <see cref="Name"/>, an optional <see cref="Layout"/> and some monitors'
/// <see cref="Inputs"/>. Applying one changes only what it holds: a setup without a layout leaves the layout be, and a monitor it doesn't hold
/// keeps its input. An entry of <see cref="Settings.AppSettingsData.MonitorSetups"/>; <c>/monitors use</c>, the 🖥️ pane's Setups tab,
/// <c>monitor_setup</c> and <see cref="Settings.AppSettingsData.MonitorProfileSetup"/> apply it through <see cref="MonitorSetups.Steps"/>.
/// </summary>
public sealed record MonitorSetup(string Name, MonitorSetupLayout? Layout, IReadOnlyList<MonitorSetupInput> Inputs);

/// <summary>
/// A setup's layout: <see cref="Kind"/> is <see cref="MonitorSetups.ExtendKind"/>, <see cref="MonitorSetups.DuplicateKind"/> or
/// <see cref="MonitorSetups.OnlyKind"/>; <see cref="Only"/> the <see cref="MonitorKey"/> of the one monitor left on for <c>only</c>;
/// <see cref="Primary"/> the key of the primary for <c>extend</c> (null: whichever Windows keeps).
/// </summary>
public sealed record MonitorSetupLayout(string Kind, string? Only = null, string? Primary = null);

/// <summary>
/// One monitor's input in a setup: its <see cref="MonitorKey"/>, its <see cref="Name"/> when saved (the column of a monitor that isn't connected),
/// and the input's VCP 0x60 <see cref="Code"/> in <c>x2</c> hex, as <see cref="MonitorWords.Entry"/> writes it (<c>0f</c>).
/// </summary>
public sealed record MonitorSetupInput(string Key, string Name, string Code);
