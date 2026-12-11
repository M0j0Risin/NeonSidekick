using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>The precision of the embedded server's KV cache (2026-12-02): llama.cpp's <c>-ctk</c>/<c>-ctv</c>.</summary>
public enum KvPrecision
{
    /// <summary><c>f16</c>, llama.cpp's default: 16 bits a value (<c>Full</c> and the word <c>full</c> until later on 2026-12-02, the user's call).</summary>
    Sixteen,

    /// <summary><c>q8_0</c>: 8.5 bits a value, about half the memory.</summary>
    Eight,

    /// <summary><c>q4_0</c>: 4.5 bits a value, about a quarter; can cost quality on long contexts.</summary>
    Four,
}

/// <summary>
/// The setting <i>Embedded KV cache</i> (2026-12-02, the user's pick: one setting, its values theirs): <c>fit</c> (the default, the user's
/// call) picks the most precise cache whose fitted context reaches <i>Embedded fit target</i> (<see cref="KvFitPicker"/>, llama.cpp's own
/// <c>llama-fit-params</c>), <c>16-bit</c> (f16; <c>full</c> until later that day, the user's call, still read), <c>8-bit</c> (q8_0) or <c>4-bit</c> (q4_0). Benched that day on Qwen3.8 27B Q5 on an RTX 5090 at
/// 44k tokens and <c>-ub 2048</c>: 3,408 / 3,378 / 3,375 tok/s, all three within about 1%. A quantized V cache needs flash attention, which
/// llama.cpp turns on by itself where the backend offers it. Anything else reads as <see cref="Default"/>.
/// </summary>
public static class EmbeddedKvCache
{
    public const string Fit = "fit";
    public const string Sixteen = "16-bit";
    public const string Eight = "8-bit";
    public const string Four = "4-bit";

    /// <summary>The user's call. Pinned.</summary>
    public const string Default = Fit;

    /// <summary>The values in menu order.</summary>
    public static readonly string[] Names = [Fit, Sixteen, Eight, Four];

    /// <summary>The order <c>fit</c> tries: the most precise first.</summary>
    public static readonly KvPrecision[] FitOrder = [KvPrecision.Sixteen, KvPrecision.Eight, KvPrecision.Four];

    /// <summary>The canonical spelling of <paramref name="setting"/> (trimmed, any case; <c>8</c>/<c>4</c> without "-bit" too), or null when it is none.</summary>
    public static string? Normalize(string? setting) => (setting ?? "").Trim().ToLowerInvariant() switch
    {
        Fit => Fit,
        Sixteen or "16" or "16bit" or "f16" or "full" => Sixteen,   // "full" was the word until later on 2026-12-02
        Eight or "8" or "8bit" or "q8_0" => Eight,
        Four or "4" or "4bit" or "q4_0" => Four,
        _ => null,
    };

    /// <summary>What a start uses: the setting when valid, else <see cref="Default"/>.</summary>
    public static string Effective(string? setting) => Normalize(setting) ?? Default;

    /// <summary>The precision a fixed value names, or null for <c>fit</c>.</summary>
    public static KvPrecision? Fixed(string? setting) => Effective(setting) switch
    {
        Sixteen => KvPrecision.Sixteen,
        Eight => KvPrecision.Eight,
        Four => KvPrecision.Four,
        _ => null,
    };

    /// <summary>The setting's word for <paramref name="precision"/>.</summary>
    public static string Word(KvPrecision precision) => precision switch
    {
        KvPrecision.Eight => Eight,
        KvPrecision.Four => Four,
        _ => Sixteen,
    };

    /// <summary>llama.cpp's cache type for <paramref name="precision"/>: <c>f16</c>, <c>q8_0</c>, <c>q4_0</c>. Pinned.</summary>
    public static string CacheType(KvPrecision precision) => precision switch
    {
        KvPrecision.Eight => "q8_0",
        KvPrecision.Four => "q4_0",
        _ => "f16",
    };

    /// <summary>The cache's size against f16: 1, 8.5 / 16 and 4.5 / 16 bits a value (q8_0 and q4_0 blocks, their scales counted; exact since 2026-12-03, the review's #23). Pinned.</summary>
    public static double Factor(KvPrecision precision) => precision switch
    {
        KvPrecision.Eight => 8.5 / 16,
        KvPrecision.Four => 4.5 / 16,
        _ => 1.0,
    };

    /// <summary>The menu hint next to a value. Pinned.</summary>
    public static string Describe(string name) => name switch
    {
        Fit => "the most precise cache that holds Embedded fit target",
        Sixteen => "llama.cpp's default, the most precise",
        Eight => "about half the memory, as fast",
        Four => "about a quarter; can cost quality on long contexts",
        _ => "",
    };
}

/// <summary>
/// The setting <i>Embedded fit target</i> (2026-12-02, the user's idea and name): the context <c>fit</c> aims for (<see cref="EmbeddedKvCache"/>),
/// a picker of <see cref="Values"/>, 128k by default. Read only while <i>Embedded KV cache</i> is <c>fit</c> and <i>Embedded context length</i>
/// is 0 (a set length is the target itself). Logged as "context target", so it isn't confused with <c>--fit-target</c>, the VRAM budget's margin.
/// A model whose own window is smaller is held to it by <c>llama-fit-params</c>, which never prints more than the window.
/// </summary>
public static class EmbeddedFitContext
{
    /// <summary>The picker's values in tokens: 32k, 64k, 128k, 192k, 256k.</summary>
    public static readonly int[] Values = [32_768, 65_536, 131_072, 196_608, 262_144];

    /// <summary>128k, the user's pick. Pinned.</summary>
    public const int Default = 131_072;

    /// <summary>What a start uses: the setting when it is one of <see cref="Values"/>, else <see cref="Default"/>.</summary>
    public static int Effective(int value) => Values.Contains(value) ? value : Default;

    /// <summary>A value's label: <c>128k</c>. Pinned.</summary>
    public static string Label(int value) => (value / 1024).ToString(CultureInfo.InvariantCulture) + "k";

    /// <summary>A typed or picked label back to tokens (<c>128k</c>, <c>128</c>, <c>131072</c>), or null when it isn't one of <see cref="Values"/>.</summary>
    public static int? Parse(string? text)
    {
        string value = (text ?? "").Trim().ToLowerInvariant().TrimEnd('k');
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
        {
            return null;
        }

        int tokens = number < 1024 ? number * 1024 : number;
        return Values.Contains(tokens) ? tokens : null;
    }
}

/// <summary>
/// One <c>llama-fit-params</c> run's end: its exit code, its standard output, and its standard error (2026-12-10: where a model it couldn't read
/// says why, <see cref="LlamaServerHost.LoadFailure"/>).
/// </summary>
public readonly record struct FitProbeResult(int ExitCode, string Output, string Errors = "");

/// <summary>The seam over <c>llama-fit-params</c> (2026-12-02), so the pick is tested without a GPU.</summary>
public interface IFitProbe
{
    /// <summary>Runs <paramref name="executable"/> in <paramref name="workingDirectory"/> with <paramref name="arguments"/>; a run that couldn't start or timed out is exit −1.</summary>
    Task<FitProbeResult> RunAsync(string executable, string workingDirectory, IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

/// <summary>
/// <c>llama-fit-params</c> from the pinned runtime (2026-12-02, option A, the user's pick): a process-start site beside
/// <see cref="LlamaServerHost"/>, started the same way: the runtime folder as its working directory (its DLLs), no window, both streams
/// redirected, none of the app's secrets (<see cref="Shell.ChildEnvironment.Withhold"/>), Windows' kill-on-close job
/// (<see cref="ChildJob.Assign"/>). It lives under a second (0.4–0.8 s measured against b12262), so a Mac starts it without the guard;
/// <see cref="Timeout"/> kills it either way.
/// </summary>
public sealed class LlamaFitProbe : IFitProbe
{
    /// <summary>How long one run may take before it is killed and counted as failed.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public async Task<FitProbeResult> RunAsync(string executable, string workingDirectory, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
            WorkingDirectory = workingDirectory,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Shell.ChildEnvironment.Withhold(start.Environment);
        using var process = new Process { StartInfo = start };
        try
        {
            if (!process.Start())
            {
                return new FitProbeResult(-1, "");
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            DiagnosticLog.Warn(KvFitPicker.Category, "llama-fit-params didn't start: " + ex.Message);
            return new FitProbeResult(-1, "");
        }

        ChildJob.Assign(process);
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errors = process.StandardError.ReadToEndAsync(cancellationToken);   // drained, so a full pipe never stalls it; read for a model it couldn't load
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            await Task.WhenAll(output, errors).ConfigureAwait(false);
            return new FitProbeResult(process.ExitCode, await output.ConfigureAwait(false), await errors.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or AggregateException)
            {
                // Already gone, or the kill's own failure (2026-12-03, the review's #90, UpdateStage's filter): logged, never thrown past the probe.
                DiagnosticLog.Debug(KvFitPicker.Category, "llama-fit-params' kill: " + ex.Message);
            }

            // The reads observed before anything leaves (2026-12-03, the review's #25): the timeout's and the caller's cancel alike.
            try
            {
                await Task.WhenAll(output, errors).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
            {
                // the pipes closed with the process, or the caller's cancel stopped the reads
            }

            cancellationToken.ThrowIfCancellationRequested();
            DiagnosticLog.Warn(KvFitPicker.Category, "llama-fit-params took over " + Timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " s and was stopped.");
            return new FitProbeResult(-1, "");
        }
    }
}

/// <summary>
/// <i>Embedded KV cache</i> <c>fit</c>'s pick (2026-12-02, option A, the user's pick), run inside the host's start, after the old server has stopped
/// (it reads free memory now). With <i>Embedded context length</i> set: the first precision <c>llama-fit-params</c> passes with that <c>-c</c>
/// (exit 0 means it holds; measured against b12262: <c>-c 32768</c> "no changes needed", <c>-c 200000</c> "failed to fit … abort", exit 1;
/// and b13146 (2026-12-10): <c>-c 32768 -ngl -2</c> on stdout, exit 0, and "failed to fit … abort", exit 1). Unset:
/// <c>16-bit</c>, then <c>8-bit</c> taken only when its fitted context is larger, stopping once one reaches the target, then <c>4-bit</c> the same
/// way; within <see cref="TargetSlack"/> of the target counts as reaching it (the user's call). The tool never prints more than the model's own
/// window, so a lower precision that doesn't raise the context means the window is reached
/// and the more precise cache keeps it. A run that fails or prints no <c>-c</c> doesn't reach; when nothing passes, or the tool is missing
/// (it isn't in <see cref="LlamaRelease.RequiredFiles"/>, so an old folder may lack it), the launch takes <c>16-bit</c> with one warning.
/// A run that couldn't read the model at all (2026-12-10, <see cref="LlamaServerHost.LoadFailure"/> on its stderr) stops the tries at once:
/// no precision would read it, so it is <c>16-bit</c> with a warning naming the reason, and the start says the rest.
/// </summary>
public static partial class KvFitPicker
{
    public const string Category = "EmbeddedLlm";

    /// <summary>The projector's compute beside its file (the server's log put one at 1161 MiB worst case against a 0.89 GB file): 0.3 GiB.</summary>
    public const long ProjectorComputeBytes = 307L << 20;

    /// <summary>llama.cpp's own fit margin when the launch names none: 1024 MiB.</summary>
    public const int DefaultMarginMiB = 1024;

    /// <summary>
    /// How close to the target counts as reaching it (2026-12-02, the user's call: a cache 1% short shouldn't cost precision, so fail toward the
    /// more precise one): 95%, so 128k is reached at 124,519 tokens. Pinned.
    /// </summary>
    public const double TargetSlack = 0.95;

    /// <summary>Whether <paramref name="fitted"/> reaches <paramref name="target"/> within <see cref="TargetSlack"/>. Pure.</summary>
    public static bool Reaches(int fitted, int target) => fitted >= (int)Math.Ceiling(target * TargetSlack);

    /// <summary>
    /// The pick: the precision and the log line saying why; <paramref name="Warn"/> when nothing passed and <c>16-bit</c> was taken anyway;
    /// <paramref name="Why"/> the short reason the settings row shows (2026-12-02, the user's ask: as <i>Embedded backend</i>'s row does).
    /// </summary>
    public readonly record struct Pick(KvPrecision Precision, string Reason, bool Warn, string Why);

    /// <summary>
    /// The <c>--fit-target</c> the probe passes (MiB): the launch's (or llama.cpp's 1024), the draft model's share as the server's own margin carries
    /// it (<see cref="LlamaArguments.DraftMarginMiB"/>, 2026-12-02; a head's 0.6 GiB here alone until then), and the projector's file and compute,
    /// which the server's fit counts itself but the tool can't. The server's own fit then sets the real context; this decides only the precision.
    /// </summary>
    public static int MarginMiB(LlamaLaunch launch, long projectorBytes, long drafterBytes)
    {
        ArgumentNullException.ThrowIfNull(launch);
        long extra = 0;
        if (launch.MmprojPath is not null)
        {
            extra += projectorBytes + ProjectorComputeBytes;
        }

        return (launch.FitTargetMiB ?? DefaultMarginMiB) + LlamaArguments.DraftMarginMiB(launch, drafterBytes) + (int)Math.Ceiling(extra / 1_048_576.0);
    }

    /// <summary>The context a probe's output fitted (its <c>-c N</c>), or null.</summary>
    public static int? FittedContext(string output)
    {
        var match = ContextPattern().Match(output ?? "");
        return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int context) ? context : null;
    }

    [GeneratedRegex(@"(?:^|\s)-c\s+(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex ContextPattern();

    /// <summary>
    /// One probe run; any failure but the caller's cancel reads as "doesn't fit" (2026-12-03, the review's #92: a probe that threw ended the start),
    /// logged, so the pick goes on and at worst takes 16-bit with its warning.
    /// </summary>
    private static async Task<FitProbeResult> RunProbeAsync(IFitProbe probe, string tool, LlamaLaunch launch, KvPrecision precision, int marginMiB, CancellationToken cancellationToken)
    {
        try
        {
            return await probe.RunAsync(tool, launch.WorkingDirectory, LlamaArguments.FitProbe(launch, precision, marginMiB), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(Category, "llama-fit-params failed (" + EmbeddedKvCache.Word(precision) + "): " + ex.Message);
            return new FitProbeResult(-1, "");
        }
    }

    /// <summary>The pick for a failed run whose stderr says the model couldn't be read, else null.</summary>
    private static Pick? Unreadable(FitProbeResult run) =>
        run.ExitCode != 0 && LlamaServerHost.LoadFailure(run.Errors) is { } reason
            ? new Pick(KvPrecision.Sixteen, EmbeddedLlmText.FitPickUnreadable(reason), Warn: true, EmbeddedLlmText.KvWhyUnreadable)
            : null;

    /// <summary>
    /// Picks the precision for <paramref name="launch"/> (its <see cref="LlamaLaunch.KvCache"/> <c>fit</c>): <paramref name="tool"/> is the
    /// <c>llama-fit-params</c> path, null when it isn't there.
    /// </summary>
    public static async Task<Pick> PickAsync(IFitProbe probe, string? tool, LlamaLaunch launch, int marginMiB, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(launch);
        if (tool is null)
        {
            return new Pick(KvPrecision.Sixteen, EmbeddedLlmText.FitToolMissing, Warn: true, EmbeddedLlmText.KvWhyMissing);
        }

        var tried = new List<string>(3);
        if (launch.ContextSize > 0)
        {
            foreach (var precision in EmbeddedKvCache.FitOrder)
            {
                var run = await RunProbeAsync(probe, tool, launch, precision, marginMiB, cancellationToken).ConfigureAwait(false);
                if (Unreadable(run) is { } unreadable)
                {
                    return unreadable;
                }

                tried.Add(EmbeddedKvCache.Word(precision) + (run.ExitCode == 0 ? " holds it" : " doesn't"));
                if (run.ExitCode == 0)
                {
                    return new Pick(precision, EmbeddedLlmText.FitPickLine(precision, tried, launch.ContextSize, set: true), Warn: false,
                        EmbeddedLlmText.KvWhyHolds(launch.ContextSize));
                }
            }

            return new Pick(KvPrecision.Sixteen, EmbeddedLlmText.FitPickNone(tried, launch.ContextSize, set: true), Warn: true,
                EmbeddedLlmText.KvWhyNoneHolds(launch.ContextSize));
        }

        int target = launch.FitContext;
        (KvPrecision Precision, int Context)? best = null;
        bool window = false;
        foreach (var precision in EmbeddedKvCache.FitOrder)
        {
            var run = await RunProbeAsync(probe, tool, launch, precision, marginMiB, cancellationToken).ConfigureAwait(false);
            if (Unreadable(run) is { } unreadable)
            {
                return unreadable;
            }

            int? context = run.ExitCode == 0 ? FittedContext(run.Output) : null;
            tried.Add(EmbeddedKvCache.Word(precision) + " " + (context is { } c ? c.ToString("N0", CultureInfo.InvariantCulture) : "no fit"));
            if (context is not { } fitted)
            {
                continue;   // doesn't reach; a lower precision may
            }

            if (best is { } held && fitted <= held.Context)
            {
                window = true;
                break;   // no more context for less precision: the model's window is reached, the more precise cache keeps it
            }

            best = (precision, fitted);
            if (Reaches(fitted, target))
            {
                break;
            }
        }

        if (best is not { } pick)
        {
            return new Pick(KvPrecision.Sixteen, EmbeddedLlmText.FitPickNone(tried, target, set: false), Warn: true, EmbeddedLlmText.KvWhyNoneReaches(target));
        }

        string why = Reaches(pick.Context, target) ? EmbeddedLlmText.KvWhyReaches(pick.Context, target)
            : window ? EmbeddedLlmText.KvWhyWindow(pick.Context)
            : EmbeddedLlmText.KvWhyMost(pick.Context, target);
        return new Pick(pick.Precision, EmbeddedLlmText.FitPickLine(pick.Precision, tried, target, set: false), Warn: false, why);
    }
}
