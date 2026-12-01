namespace NeonSidekick.Shell;

/// <summary>
/// Which shell containment backends a system has (2026-11-30, the shell sandboxing plan): Windows both (the descendant watch and the
/// AppContainer), a Mac isolation only (Seatbelt), any other system none. The rows the pane shows (<c>ToolsText.ShownFields</c>), the
/// variables read (<c>EnvironmentOverrides</c>) and the help's startup list all follow it, so a system without a backend never shows or
/// honors a switch it can't act on.
/// </summary>
[Flags]
public enum ShellBackends
{
    /// <summary>No backend (a Linux build, for now).</summary>
    None = 0,

    /// <summary>The descendant watch (Windows).</summary>
    Watch = 1,

    /// <summary>Isolation: the AppContainer on Windows, Seatbelt on a Mac.</summary>
    Isolation = 2,
}

/// <summary><see cref="ShellBackends"/>' two readings, <c>ShellBackends.Here</c> and <c>ShellBackends.For(windows)</c> (C# 14 static extension members).</summary>
public static class ShellBackendsExtensions
{
    extension(ShellBackends)
    {
        /// <summary>This machine's backends: Windows both, macOS isolation, anything else none.</summary>
        public static ShellBackends Here => OperatingSystem.IsWindows() ? ShellBackends.Watch | ShellBackends.Isolation
            : OperatingSystem.IsMacOS() ? ShellBackends.Isolation
            : ShellBackends.None;

        /// <summary>The help's view of a system: Windows both, otherwise isolation (the help reads every non-Windows system as a Mac).</summary>
        public static ShellBackends For(bool windows) => windows ? ShellBackends.Watch | ShellBackends.Isolation : ShellBackends.Isolation;
    }
}
