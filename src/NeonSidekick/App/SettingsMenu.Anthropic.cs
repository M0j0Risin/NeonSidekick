using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── The Anthropic tab of /settings: the Claude Code server, /claude and the Anthropic API (2026-10-03; "Claude" until 2026-10-04) ──

internal sealed partial class SettingsMenu
{
    /// <summary>
    /// The Anthropic tab's strip title (2026-10-03, the user's ask: the Anthropic API's four rows and the Claude Code server's switch
    /// off <c>/tools</c>' ClaudeCode tab, which kept <c>/claude</c>'s and the advisor's; after Docker, the user's place). "Claude" until
    /// 2026-10-04, when both tabs were renamed so the names say which is which (the user's call: Anthropic here, ClaudeCLI there; ClaudeCode since 2026-10-09).
    /// Since 2026-10-10 (the user's call, the advisor tool retired and that tab gone) <c>/claude</c>'s four rows sit here under the Claude Code server's. Pinned.
    /// </summary>
    public const string AnthropicTabTitle = "Anthropic";

    /// <summary>
    /// <c>Anthropic API key</c> and <c>OpenAI API key</c> (2026-10-03, <see cref="SetHomeAssistantTokenAsync"/>'s shape; the Claude key
    /// was typed in the clear until then): a masked slot on the pane, the key never put back on the line — typing replaces it,
    /// empty clears it — then encrypted for this Windows user before it reaches the file (<see cref="SettingsSecrets.Protect"/>);
    /// where DPAPI fails, kept as typed and said so. A reconnect, as before.
    /// </summary>
    private async Task<bool> SetApiKeyAsync(SettingsField field, MenuPage page, int row, CancellationToken cancellationToken)
    {
        InputResult result;
        if (_pane.Enabled)
        {
            result = await _pane.EditAsync(page with { Hint = EditKeys }, row, _input, "", allowEmpty: true, cancellationToken, mask: true).ConfigureAwait(false);
        }
        else
        {
            Flow.Notice(PromptTitle(FieldName(field), EditKeys));
            result = await _input.ReadAsync("", remember: false, allowEmpty: true, cancellationToken: cancellationToken, escapeCancels: true, mask: true).ConfigureAwait(false);
        }

        if (result is not InputResult.Submitted submitted)
        {
            return Unchanged();
        }

        string stored = SettingsSecrets.Protect(submitted.Text.Trim(), out string? protectError);
        if (Llm.Hosted.HostedProviders.ByField(field) is { } hosted)
        {
            // 2026-12-11, the hosted-providers plan: a first key switches the provider on too, so the Connect rows need no second step.
            if (protectError is not null)
            {
                Sink.Warning(Llm.Hosted.HostedText.KeyPlainWarning(hosted, protectError));
            }

            Apply(field, d =>
            {
                var entry = HostedApis.Get(d.HostedApis, hosted.Id);
                bool first = string.IsNullOrWhiteSpace(entry.Key) && stored.Length > 0;
                d.HostedApis = HostedApis.With(d.HostedApis, hosted.Id, entry with { Key = stored.Length > 0 ? stored : null, On = entry.On || first });
            });
        }
        else if (field == SettingsField.OpenAIApiKey)
        {
            if (protectError is not null)
            {
                Sink.Warning(OpenAIApiKeyPlainWarning(protectError));
            }

            Apply(field, d => d.OpenAIApiKey = stored);
        }
        else
        {
            if (protectError is not null)
            {
                Sink.Warning(AnthropicApiKeyPlainWarning(protectError));
            }

            Apply(field, d => d.AnthropicApiKey = stored);
        }

        return true;
    }
}
