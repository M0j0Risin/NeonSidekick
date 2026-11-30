using NeonSidekick.App;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests;

public class SidekickOptionsTests
{
    [Fact]
    public void Parse_NoArgs_IsNone()
    {
        var o = SidekickOptions.Parse(Array.Empty<string>());
        Assert.Equal(SidekickOptions.None, o);
        Assert.Null(o.Error);
    }

    [Theory]
    [InlineData("--smoke")]
    [InlineData("--SMOKE")]
    [InlineData("  --smoke ")]
    public void Parse_Smoke(string arg)
    {
        Assert.True(SidekickOptions.Parse(new[] { arg }).Smoke);
    }

    [Fact]
    public void Parse_Headless()
    {
        Assert.True(SidekickOptions.Parse(new[] { "--headless" }).Headless);
    }

    /// <summary>
    /// 2026-09-26: --profile over NEONSIDEKICK_PROFILE over "neon": a headless run's default then, every launch's since 2026-10-16
    /// (the home's settings.json retired, the user's call).
    /// </summary>
    [Theory]
    [InlineData("--headless --profile work", "home", "work")]
    [InlineData("--headless", "home", "home")]
    [InlineData("--headless", null, "neon")]
    [InlineData("--headless --smoke", null, "neon")]
    [InlineData("--profile work", null, "work")]
    [InlineData("", "home", "home")]
    [InlineData("", null, "neon")]       // every launch since 2026-10-16: no root settings.json to follow
    [InlineData("--smoke", null, "neon")]
    public void LaunchProfile_DefaultsToNeon_UnlessNamed(string args, string? environment, string expected)
    {
        var o = SidekickOptions.Parse(args.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(expected, o.LaunchProfile(environment));
    }

    [Fact]
    public void Parse_AudioCheck()
    {
        var o = SidekickOptions.Parse(new[] { "--audio-check" });
        Assert.True(o.AudioCheck);
        Assert.False(o.Smoke);
        Assert.Null(o.Error);
    }

    [Fact]
    public void Parse_VoiceCheck()
    {
        Assert.Null(SidekickOptions.Parse(new[] { "--voice-check" }).OracleCheck);
        var oracle = SidekickOptions.Parse(new[] { "--oracle-check", "free" });
        Assert.Equal("free", oracle.OracleCheck);
        Assert.True(oracle.IsCheck);
        Assert.False(SidekickOptions.None.IsCheck);
        Assert.NotNull(SidekickOptions.Parse(new[] { "--oracle-check" }).Error);   // the connection is required
        var mysql = SidekickOptions.Parse(new[] { "--mysql-check", "shop" });
        Assert.Equal("shop", mysql.MySqlCheck);
        Assert.True(mysql.IsCheck);
        Assert.Equal("mysql-check", mysql.Mode);
        Assert.NotNull(SidekickOptions.Parse(new[] { "--mysql-check" }).Error);
        var sql = SidekickOptions.Parse(new[] { "--sql-check", "aw" });   // 2026-10-03: the SQL tools' own, come late
        Assert.Equal("aw", sql.SqlCheck);
        Assert.True(sql.IsCheck);
        Assert.Equal("sql-check", sql.Mode);
        Assert.Equal("aw", SidekickOptions.Parse(new[] { "--sql-check=aw" }).SqlCheck);
        Assert.NotNull(SidekickOptions.Parse(new[] { "--sql-check" }).Error);
        Assert.Contains("--sql-check <connection>", SidekickOptions.Usage);
        var unc = SidekickOptions.Parse(new[] { "--unc-check", "eng" });   // later still on 2026-09-30
        Assert.Equal("eng", unc.UncCheck);
        Assert.True(unc.IsCheck);
        Assert.Equal("unc-check", unc.Mode);
        Assert.NotNull(SidekickOptions.Parse(new[] { "--unc-check" }).Error);
        var eventLog = SidekickOptions.Parse(new[] { "--eventlog-check", "dc01" });   // 2026-10-15
        Assert.Equal("dc01", eventLog.EventLogCheck);
        Assert.True(eventLog.IsCheck);
        Assert.Equal("eventlog-check", eventLog.Mode);
        Assert.NotNull(SidekickOptions.Parse(new[] { "--eventlog-check" }).Error);
        Assert.Contains("--eventlog-check <computer>  prove the event-log tools against that computer of eventlog.json, or local (reads only), exit 0/1", SidekickOptions.UsageFor(mac: false));
        var o = SidekickOptions.Parse(new[] { "--voice-check" });
        Assert.True(o.VoiceCheck);
        Assert.False(o.AudioCheck);
        Assert.Null(o.Error);
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    [InlineData("-?")]
    [InlineData("/?")]
    public void Parse_Help(string arg)
    {
        Assert.True(SidekickOptions.Parse(new[] { arg }).ShowHelp);
    }

    [Fact]
    public void Parse_Version()
    {
        Assert.True(SidekickOptions.Parse(new[] { "--version" }).ShowVersion);
    }

    [Fact]
    public void Parse_UnknownArgument_SetsErrorNamingIt()
    {
        var o = SidekickOptions.Parse(new[] { "--smoke", "--bogus" });
        Assert.NotNull(o.Error);
        Assert.Contains("--bogus", o.Error);
        Assert.True(o.Smoke, "flags before the bad one are kept so the caller can report accurately");
    }

    [Theory]
    [InlineData("--url", "http://h:1", "--model", "m")]
    [InlineData("--URL=http://h:1", "--Model=m")]
    [InlineData("--headless", "--url=http://h:1", "--model", "m")]
    public void Parse_UrlAndModel_TakeValues(params string[] args)
    {
        var o = SidekickOptions.Parse(args);
        Assert.Null(o.Error);
        Assert.Equal("http://h:1", o.Url);
        Assert.Equal("m", o.Model);
        Assert.Equal(new[] { "--url", "--model" }, o.ActiveFlags());
    }

    [Theory]
    [InlineData("--log", @"C:\tmp\neon.log")]
    [InlineData(@"--LOG=C:\tmp\neon.log")]
    [InlineData("--headless", "--log", @"C:\tmp\neon.log", "--smoke")]
    public void Parse_Log_TakesAPath_AndIsNotAnOverride(params string[] args)
    {
        var o = SidekickOptions.Parse(args);
        Assert.Null(o.Error);
        Assert.Equal(@"C:\tmp\neon.log", o.LogPath);
        Assert.Empty(o.ActiveFlags());   // a log file overrides no setting
    }

    /// <summary>
    /// The one-shot flags (2026-11-21, feature ideas #42 to #44): <c>--prompt</c> and <c>--prompt-file</c> imply <c>--headless</c> (so <c>--allow</c>,
    /// <c>--quiet</c> and <c>--session</c> go with them in any order), never together; <c>--quiet</c> and <c>--session</c> need a headless run.
    /// </summary>
    [Fact]
    public void Parse_Prompt_ImpliesHeadless_AndTheFlagsThatNeedIt_GoWithIt()
    {
        var o = SidekickOptions.Parse(["--allow", "mcp", "--prompt", "hi there", "--quiet"]);
        Assert.Null(o.Error);
        Assert.True(o.Headless);
        Assert.Equal("hi there", o.Prompt);
        Assert.True(o.RepliesOnly);
        Assert.Equal("--prompt --quiet", o.Describe()!.Split("--allow mcp ")[^1]);   // the prompt's text never logged
        Assert.Equal(SidekickOptions.PromptConflict, SidekickOptions.Parse(["--prompt", "a", "--prompt-file", "b.md"]).Error);
        Assert.Equal(SidekickOptions.QuietNeedsHeadless, SidekickOptions.Parse(["--quiet"]).Error);
        // --session at the screen since 2026-11-30 (the user's ask); a check mode still refuses it.
        var atScreen = SidekickOptions.Parse(["--session", "3"]);
        Assert.Null(atScreen.Error);
        Assert.Equal(3, atScreen.SessionId);
        Assert.False(atScreen.Headless);
        Assert.True(SidekickOptions.Parse(["--session", "last"]) is { Error: null, SessionLast: true });
        Assert.Equal(SidekickOptions.SessionNeedsHeadless, SidekickOptions.Parse(["--smoke", "--session", "3"]).Error);
        Assert.Equal(SidekickOptions.SessionNeedsHeadless, SidekickOptions.Parse(["--audio-check", "--session", "last"]).Error);
        Assert.Null(SidekickOptions.Parse(["--headless", "--smoke", "--session", "3"]).Error);
        Assert.Equal("--prompt needs a value", SidekickOptions.Parse(["--prompt"]).Error);
        Assert.False(SidekickOptions.Parse(["--headless", "--quiet"]).Prompt is not null);
    }

    [Fact]
    public void Parse_PromptFile_IsMadeFull_FromTheProcessFolder()
    {
        var o = SidekickOptions.Parse(["--prompt-file", "notes.md", "--cwd", "C:\\elsewhere"]);
        Assert.Null(o.Error);
        Assert.True(o.Headless);
        Assert.Equal(Path.GetFullPath("notes.md"), o.PromptFile);
    }

    [Theory]
    [InlineData("12", 12L, false)]
    [InlineData("#12", 12L, false)]
    [InlineData("last", null, true)]
    [InlineData("LAST", null, true)]
    public void Parse_Session_TakesAnIdOrLast(string value, long? id, bool last)
    {
        var o = SidekickOptions.Parse(["--headless", "--session", value]);
        Assert.Null(o.Error);
        Assert.Equal((id, last), (o.SessionId, o.SessionLast));
        Assert.True(o.ResumesSession);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("#")]
    public void Parse_Session_AnythingElse_IsABadArgument(string value) =>
        Assert.Equal(SidekickOptions.SessionBad(value), SidekickOptions.Parse(["--headless", "--session", value]).Error);

    /// <summary><c>--allow</c> (2026-11-19, feature idea #45): lists and repeats join, the words without regard to case, the server as typed.</summary>
    [Fact]
    public void Parse_Allow_JoinsListsAndRepeats_KeepingTheServersCase()
    {
        var o = SidekickOptions.Parse(["--headless", "--allow", "docker", "--allow=mcp:GitHub,MCP", "--allow", "Docker"]);
        Assert.Null(o.Error);
        Assert.Equal(["docker", "mcp:GitHub", "mcp"], o.AllowList);
        Assert.Equal("--allow docker,mcp:GitHub,mcp", o.Describe());
        Assert.Empty(o.ActiveFlags());   // it overrides no setting
        var effective = new NeonSidekick.Settings.AppSettingsData();
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(effective, NeonSidekick.Settings.SettingsJsonContext.Default.AppSettingsData),
            System.Text.Json.JsonSerializer.Serialize(o.ApplyTo(effective), NeonSidekick.Settings.SettingsJsonContext.Default.AppSettingsData));
    }

    [Fact]
    public void Parse_Allow_NeedsHeadless_InEitherOrder_AndRefusesAnUnknownEntryOrABlankServer()
    {
        Assert.Null(SidekickOptions.Parse(["--allow", "mcp", "--headless"]).Error);
        Assert.Null(SidekickOptions.Parse(["--headless", "--allow", "mcp"]).Error);
        Assert.Equal(SidekickOptions.AllowNeedsHeadless, SidekickOptions.Parse(["--allow", "mcp"]).Error);
        Assert.Equal("--allow is for --headless or --prompt runs; the screen asks instead", SidekickOptions.AllowNeedsHeadless);
        Assert.Equal(SidekickOptions.AllowUnknown("shell"), SidekickOptions.Parse(["--headless", "--allow", "shell"]).Error);
        Assert.Equal(SidekickOptions.AllowBlankServer, SidekickOptions.Parse(["--headless", "--allow=mcp:"]).Error);
        Assert.Equal("--allow needs a value", SidekickOptions.Parse(["--headless", "--allow"]).Error);
        Assert.Empty(SidekickOptions.Parse(["--headless"]).AllowList);
    }

    [Theory]
    [InlineData("--log", @"logs\NeonSidekick_{ts}.log")]
    [InlineData(@"--log=logs\NeonSidekick_{ts}.log")]
    public void Parse_Log_KeepsTheStampTokenAsTyped(params string[] args)
    {
        Assert.Equal(@"logs\NeonSidekick_{ts}.log", SidekickOptions.Parse(args).LogPath);
    }

    [Theory]
    [InlineData(@"logs\NeonSidekick_{ts}.log", @"logs\NeonSidekick_20261003-142530.log")]
    [InlineData(@"logs\NeonSidekick_{TS}.log", @"logs\NeonSidekick_20261003-142530.log")]
    [InlineData(@"logs\{ts}\run_{Ts}.log", @"logs\20261003-142530\run_20261003-142530.log")]
    [InlineData(@"C:\tmp\neon.log", @"C:\tmp\neon.log")]
    [InlineData(@"C:\tmp\neon_{t}.log", @"C:\tmp\neon_{t}.log")]
    public void WithLogStamp_ReplacesEveryToken_WithTheStartTime(string typed, string expected)
    {
        var o = SidekickOptions.Parse(["--log", typed]).WithLogStamp(new DateTime(2026, 10, 3, 14, 25, 30));
        Assert.Equal(expected, o.LogPath);
        Assert.Equal("--log " + expected, o.Describe());
    }

    [Fact]
    public void WithLogStamp_WithoutLog_LeavesTheOptionsAlone()
    {
        var o = SidekickOptions.Parse(["--headless"]);
        Assert.Same(o, o.WithLogStamp(new DateTime(2026, 10, 3, 14, 25, 30)));
        Assert.Null(o.LogPath);
    }

    [Theory]
    [InlineData("--url")]
    [InlineData("--url", "--smoke")]
    [InlineData("--url=")]
    [InlineData("--model", "")]
    [InlineData("--log")]
    [InlineData("--log=")]
    public void Parse_ValueFlagWithoutValue_SetsError(params string[] args)
    {
        var o = SidekickOptions.Parse(args);
        Assert.NotNull(o.Error);
        Assert.Contains("needs a value", o.Error);
    }

    [Fact]
    public void ApplyTo_LayersFlagsOverTheEffectiveSnapshot_WithoutMutatingIt()
    {
        var effective = new AppSettingsData { LlmUrl = "http://env:1", LlmModel = "env-model", TtsVoice = "bf_emma" };
        var o = SidekickOptions.Parse(new[] { "--model", "flag-model" });

        var result = o.ApplyTo(effective);

        Assert.Equal("http://env:1", result.LlmUrl);      // no flag: untouched
        Assert.Equal("flag-model", result.LlmModel);
        Assert.Equal("bf_emma", result.TtsVoice);
        Assert.Equal("env-model", effective.LlmModel);
        Assert.Empty(SidekickOptions.None.ActiveFlags());
    }

    [Theory]
    [InlineData("--cwd", "D:\\proj")]
    [InlineData("--CWD=D:\\proj", null)]
    public void Parse_Cwd_TakesAValue_AndIsAnActiveFlag(string first, string? second)
    {
        var args = second is null ? new[] { first } : new[] { first, second };
        var o = SidekickOptions.Parse(args);
        Assert.Null(o.Error);
        Assert.Equal("D:\\proj", o.WorkingDirectory);
        Assert.Equal(new[] { SidekickOptions.CwdFlag }, o.ActiveFlags());
    }

    [Theory]
    [InlineData("--cwd")]
    [InlineData("--cwd=")]
    [InlineData("--cwd --smoke")]
    public void Parse_Cwd_WithoutAValue_IsAnError(string line)
    {
        var o = SidekickOptions.Parse(line.Split(' '));
        Assert.Equal("--cwd needs a value", o.Error);
    }

    [Theory]
    [InlineData("--profile", "work")]
    [InlineData("--PROFILE=work", null)]
    public void Parse_Profile_TakesAValue_AndIsAnActiveFlag(string first, string? second)
    {
        var args = second is null ? new[] { "--headless", first } : new[] { "--headless", first, second };
        var o = SidekickOptions.Parse(args);
        Assert.Null(o.Error);
        Assert.True(o.Headless);
        Assert.Equal("work", o.Profile);
        Assert.Equal(new[] { SidekickOptions.ProfileFlag }, o.ActiveFlags());
        Assert.Equal("--profile work", o.Describe());
    }

    [Theory]
    [InlineData("--profile")]
    [InlineData("--profile=")]
    [InlineData("--profile --headless")]
    public void Parse_Profile_WithoutAValue_IsAnError(string line)
    {
        var o = SidekickOptions.Parse(line.Split(' '));
        Assert.Equal("--profile needs a value", o.Error);
    }

    [Theory]
    [InlineData("--yolo")]
    [InlineData("--YOLO")]
    public void Parse_Yolo_IsASwitch_AndAnActiveFlag(string flag)
    {
        var o = SidekickOptions.Parse(new[] { "--headless", flag });
        Assert.Null(o.Error);
        Assert.True(o.Yolo);
        Assert.Equal(new[] { SidekickOptions.YoloFlag }, o.ActiveFlags());
        Assert.Equal("--yolo", o.Describe());
        Assert.False(SidekickOptions.None.Yolo);
    }

    /// <summary><c>--yolo</c> (2026-09-26) sets the policy over whatever the variable and the file said, and leaves the path police alone.</summary>
    [Fact]
    public void ApplyTo_Yolo_SetsThePolicy_AndLeavesThePolice()
    {
        var effective = new AppSettingsData { ShellCommandPolicy = "off", ShellPolice = true };
        var o = SidekickOptions.Parse(new[] { "--yolo" });

        var result = o.ApplyTo(effective);

        Assert.Equal("yolo", result.ShellCommandPolicy);
        Assert.True(result.ShellPolice);
        Assert.Equal("off", effective.ShellCommandPolicy);   // input untouched
        Assert.Equal("off", SidekickOptions.None.ApplyTo(effective).ShellCommandPolicy);
    }

    [Theory]
    [InlineData("--no-police")]
    [InlineData("--NO-POLICE")]
    public void Parse_NoPolice_IsASwitch_AndAnActiveFlag(string flag)
    {
        var o = SidekickOptions.Parse(new[] { "--headless", "--yolo", flag });
        Assert.Null(o.Error);
        Assert.True(o.NoPolice);
        Assert.Equal(new[] { SidekickOptions.YoloFlag, SidekickOptions.NoPoliceFlag }, o.ActiveFlags());
        Assert.Equal("--yolo --no-police", o.Describe());
        Assert.False(SidekickOptions.None.NoPolice);
        Assert.False(SidekickOptions.Parse(new[] { "--yolo" }).NoPolice);   // never implied by --yolo
    }

    /// <summary><c>--no-police</c> (2026-09-26) turns the police off over the variable and the file, and leaves the command policy.</summary>
    [Fact]
    public void ApplyTo_NoPolice_TurnsThePoliceOff_AndLeavesThePolicy()
    {
        var effective = new AppSettingsData { ShellCommandPolicy = "ask", ShellPolice = true };

        var result = SidekickOptions.Parse(new[] { "--no-police" }).ApplyTo(effective);

        Assert.False(result.ShellPolice);
        Assert.Equal("ask", result.ShellCommandPolicy);
        Assert.True(effective.ShellPolice);   // input untouched
        Assert.True(SidekickOptions.None.ApplyTo(effective).ShellPolice);
    }

    [Fact]
    public void ApplyTo_LeavesTheProfileToAppSettings()
    {
        var o = SidekickOptions.Parse(new[] { "--profile", "work" });
        var saved = new AppSettingsData { LlmUrl = "http://saved:1" };
        Assert.Equal(
            System.Text.Json.JsonSerializer.Serialize(saved, SettingsJsonContext.Default.AppSettingsData),
            System.Text.Json.JsonSerializer.Serialize(o.ApplyTo(saved), SettingsJsonContext.Default.AppSettingsData));
    }

    [WindowsFact]
    public void ApplyTo_MakesTheCwdFull_AgainstTheLaunchDirectory()
    {
        var o = SidekickOptions.Parse(new[] { "--cwd", "sub\\dir" });
        var result = o.ApplyTo(new AppSettingsData { WorkingDirectory = "D:\\saved" });
        Assert.Equal(Path.Combine(Environment.CurrentDirectory, "sub", "dir"), result.WorkingDirectory);
        Assert.Equal("D:\\saved", SidekickOptions.None.ApplyTo(new AppSettingsData { WorkingDirectory = "D:\\saved" }).WorkingDirectory);
    }

    /// <summary>The Unix twin of <see cref="ApplyTo_MakesTheCwdFull_AgainstTheLaunchDirectory"/> (2026-10-06, the macOS build): its paths with <c>/</c>.</summary>
    [UnixFact]
    public void ApplyTo_MakesTheCwdFull_AgainstTheLaunchDirectory_Unix()
    {
        var o = SidekickOptions.Parse(new[] { "--cwd", "sub/dir" });
        var result = o.ApplyTo(new AppSettingsData { WorkingDirectory = "/saved" });
        Assert.Equal(Path.Combine(Environment.CurrentDirectory, "sub", "dir"), result.WorkingDirectory);
        Assert.Equal("/saved", SidekickOptions.None.ApplyTo(new AppSettingsData { WorkingDirectory = "/saved" }).WorkingDirectory);
    }

    /// <summary>
    /// A Mac's help text has its own event-log and directory check lines (2026-11-03, the docs pass: it offered a named event-log computer
    /// and the <c>current</c> domain, neither of which a Mac has), and both texts tag the services and tasks checks "Windows".
    /// </summary>
    [Fact]
    public void UsageOnAMac_HasItsOwnCheckLines_AndBothTagTheWindowsChecks()
    {
        string mac = SidekickOptions.UsageFor(mac: true);
        string windows = SidekickOptions.UsageFor(mac: false);
        Assert.Contains("--eventlog-check <computer>  " + SidekickOptions.EventLogCheckMacLine + ", exit 0/1", mac);
        Assert.Contains("--ad-check <domain>          " + SidekickOptions.AdCheckMacLine + ", exit 0/1", mac);
        Assert.Contains("--docker-check               " + SidekickOptions.DockerCheckSocketLine + ", exit 0/1", mac);
        Assert.DoesNotContain("or current", mac, StringComparison.Ordinal);
        Assert.DoesNotContain("computer of eventlog.json", mac, StringComparison.Ordinal);
        Assert.Contains("--ad-check <domain>          prove the directory tools against that domain of ad.json, or current (reads only), exit 0/1", windows);
        foreach (string text in new[] { mac, windows })
        {
            Assert.Contains("--services-check <computer>  prove the services tools against that computer of services.json, or local (reads only; Windows), exit 0/1", text);
            Assert.Contains("--tasks-check <computer>     prove the task tools against that computer of tasks.json, or local (reads only; Windows), exit 0/1", text);
        }

        Assert.Equal(OperatingSystem.IsMacOS() ? mac : windows, SidekickOptions.Usage);
    }

    [Fact]
    public void Usage_NamesEveryFlagAndTheKeyContract()
    {
        Assert.Contains("--headless", SidekickOptions.Usage);
        Assert.Contains("--smoke", SidekickOptions.Usage);
        Assert.Contains("--audio-check", SidekickOptions.Usage);
        Assert.Contains("--voice-check  record up to 5 s from the microphone, transcribe it, exit 0/1", SidekickOptions.Usage);
        Assert.Contains("--oracle-check <connection>  prove the Oracle tools against that connection of oracle.json (reads only), exit 0/1", SidekickOptions.Usage);
        Assert.Contains("--mysql-check <connection>   prove the MySQL tools against that connection of mysql.json (reads only), exit 0/1", SidekickOptions.Usage);
        Assert.Contains("--unc-check <share>          prove the UNC tools against that share of unc.json (reads only), exit 0/1", SidekickOptions.Usage);
        Assert.Contains("[--unc-check <share>]", SidekickOptions.Usage);
        // --docker-check names the system's transport (2026-10-11): Docker Desktop's pipe on Windows, the engine's socket on a Mac.
        Assert.Contains("--docker-check               " + (OperatingSystem.IsMacOS() ? SidekickOptions.DockerCheckSocketLine : "prove the Docker tools against Docker Desktop's engine pipe (reads only)") + ", exit 0/1", SidekickOptions.Usage);
        Assert.Contains("--url <url>", SidekickOptions.Usage);
        Assert.Contains("--model <id>", SidekickOptions.Usage);
        Assert.Contains("--cwd <path>   working directory for this launch (outranks the saved setting)", SidekickOptions.Usage);
        Assert.Contains("[--cwd <path>]", SidekickOptions.Usage);
        Assert.Contains("[--profile <name>]", SidekickOptions.Usage);
        Assert.Contains("[--yolo]", SidekickOptions.Usage);
        Assert.Contains("--yolo         run every shell command without asking, this launch only (outranks NEONSIDEKICK_COMMAND_POLICY; the path police still applies unless --no-police)", SidekickOptions.Usage);
        Assert.Contains("[--no-police]", SidekickOptions.Usage);
        Assert.Contains("--no-police    let shell commands name paths outside the working directory, this launch only (outranks NEONSIDEKICK_SHELL_POLICE)", SidekickOptions.Usage);
        Assert.Contains("Exit codes: 0 done, 1 a check failed, 2 bad argument or unknown profile, 3 headless run in which a shell command or a call --allow covers was refused, 4 headless run in which a message or a command failed (4 beats 3)", SidekickOptions.Usage);
        Assert.Contains("[--allow <list>]", SidekickOptions.Usage);
        Assert.Contains("--profile <name>  profile for this launch (outranks NEONSIDEKICK_PROFILE; default neon)", SidekickOptions.Usage);
        Assert.Contains("--log <path>   append every diagnostic line (Trace and up) to a file; {ts} in the path becomes the start time (yyyyMMdd-HHmmss)", SidekickOptions.Usage);
        Assert.Contains("--version", SidekickOptions.Usage);
        Assert.Contains("--help", SidekickOptions.Usage);
        Assert.Contains("Esc = cancel/back", SidekickOptions.Usage);
        Assert.DoesNotContain("Ctrl+Q", SidekickOptions.Usage);
        Assert.DoesNotContain("quit", SidekickOptions.Usage.Split("Keys:")[1]);
    }
    [Fact]
    public void Mode_AndDescribe_NameTheLaunch()
    {
        Assert.Equal("interactive", SidekickOptions.Parse([]).Mode);
        Assert.Equal("headless", SidekickOptions.Parse(["--headless"]).Mode);
        Assert.Equal("smoke", SidekickOptions.Parse(["--smoke"]).Mode);
        Assert.Equal("audio-check", SidekickOptions.Parse(["--audio-check"]).Mode);
        Assert.Equal("voice-check", SidekickOptions.Parse(["--voice-check"]).Mode);
        Assert.Equal("oracle-check", SidekickOptions.Parse(["--oracle-check", "free"]).Mode);
        Assert.Null(SidekickOptions.Parse(["--headless"]).Describe());
        Assert.Equal(@"--url http://h:1/v1 --model m --cwd D:\x --log C:\t.log", SidekickOptions.Parse(["--url", "http://h:1/v1", "--model", "m", "--cwd", @"D:\x", "--log", @"C:\t.log"]).Describe());
    }
}
