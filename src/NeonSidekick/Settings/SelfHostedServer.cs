using System.Text.Json.Serialization;

namespace NeonSidekick.Settings;

/// <summary>
/// One saved LLM server (2026-12-09, the twinkling-stream plan's Item #6, the user's ask: several self-hosted URLs, each with its own key and name, as
/// <c>Docker server containers</c> lists containers). An entry of <see cref="AppSettingsData.LlmServers"/>. <see cref="Url"/> is the normalized
/// <c>http(s)://host:port/…/v1</c> (<see cref="Llm.SelfHostedServers.Normalize"/>), or <c>docker:&lt;name&gt;</c> for a container's key-only entry.
/// <see cref="Name"/> overrides the derived server name wherever it is shown; null for none. <see cref="ApiKey"/> is the server's own key, kept
/// encrypted (<c>dpapi:</c>, or the Keychain's) by <see cref="SettingsSecrets.ProtectAtRest"/>; null for none. A server joins the list once used.
/// </summary>
public sealed record SelfHostedServer(
    string Url,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Name = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? ApiKey = null);
