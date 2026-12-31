using System.Text.Json;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;

namespace NeonSidekick.Settings;

/// <summary>
/// A <c>seed</c> saved in an extra body moves to its own field on load (2026-12-30, the user's ask: a named <c>seed</c> on <c>/sampling</c>). Until then
/// the extra body was the one way to fix it; as a named field it is refused there (<see cref="LlmSampling.ExtraProblem"/>), so a saved one would
/// have stopped being sent. Run wherever a profile file is read, right after <see cref="LlmServersUpgrade.Apply"/>. The key is matched as the refusal
/// matches it (<see cref="SamplingField.ByWire"/>, ignoring case). A named seed already there wins; a value the field doesn't take (llama.cpp's -1, its
/// "random") is dropped with a log line, which leaves the server's own. Idempotent.
/// </summary>
public static class SamplingSeedUpgrade
{
    private const string Category = "Settings";

    /// <summary>Moves every saved extra body's seed in place, on each entry and its two mode sets; true when anything changed.</summary>
    public static bool Apply(AppSettingsData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        bool changed = false;
        foreach (var (key, entry) in data.LlmSampling ?? [])
        {
            changed |= Move(key, entry) | Move(key, entry?.Thinking) | Move(key, entry?.NoThinking);
        }

        return changed;
    }

    private static bool Move(string key, LlmSamplingEntry? set)
    {
        if (set?.Extra is not { Count: > 0 } extra)
        {
            return false;
        }

        var field = SamplingField.For(SamplingKey.Seed);
        var names = extra.Keys.Where(name => SamplingField.ByWire(name) == field).ToList();
        foreach (string name in names)
        {
            var value = extra[name];
            extra.Remove(name);
            if (set.Seed is not null)
            {
                DiagnosticLog.Info(Category, $"Sampling for {key}: dropped the extra body's {name}; the seed field has one.");
            }
            else if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double seed) && field.Accepts(seed))
            {
                field.Set(set, seed);
                DiagnosticLog.Info(Category, $"Sampling for {key}: moved the extra body's {name} to the seed field.");
            }
            else
            {
                DiagnosticLog.Warn(Category, $"Sampling for {key}: dropped the extra body's {name} {value.GetRawText()}; a seed is {field.RangeText}.");
            }
        }

        if (extra.Count == 0)
        {
            set.Extra = null;
        }

        return names.Count > 0;
    }
}
