namespace NeonSidekick.Llm.Hosted;

/// <summary>
/// The hosted providers' user-visible words (2026-12-11, the hosted-providers plan's section 10): the settings rows' notices and warnings, the
/// refusals, the migration notice and the lines that name a provider. Kept here so tests can pin them.
/// </summary>
public static class HostedText
{
    /// <summary>How the settings import names the hosted providers' keys it dropped, once for all of them.</summary>
    public static string KeysLabel => string.Join(" and ", HostedProviders.All.Select(row => row.Title)) + " API keys";

    /// <summary>The Space flip's notice on a row's switch (the OpenAI API's wording).</summary>
    public static string Flipped(HostedProvider row, bool on)
    {
        ArgumentNullException.ThrowIfNull(row);
        return on ? $"/server offers {row.Title} while a key is set (billed per message)" : $"{row.Title} is not offered";
    }

    /// <summary>The warning when the key couldn't be encrypted and was saved as typed (<c>OpenAIApiKeyPlainWarning</c>'s shape).</summary>
    public static string KeyPlainWarning(HostedProvider row, string reason)
    {
        ArgumentNullException.ThrowIfNull(row);
        return $"{row.KeyName} saved unencrypted: {reason}.";
    }

    /// <summary>Where a row's settings live: <c>/settings › Frontier › Gemini</c>.</summary>
    public static string TabPath(HostedProvider row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return "/settings › " + App.SettingsMenu.FrontierTabTitle + " › " + row.Title;
    }

    /// <summary>A provider's model list refused the key: <c>401 on /api/v1/models/user; check OpenRouter API key</c>.</summary>
    public static string ListWantsKey(int status, string path, HostedProvider row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return $"{status.ToString(System.Globalization.CultureInfo.InvariantCulture)} on {path}; check {row.KeyName}";
    }

    /// <summary>
    /// The model picker's line for a hosted model (2026-12-11, the user's call on 2026-11-26): OpenRouter's
    /// <c>$1.00 in · $5.00 out per M tokens · 200k context</c> (two decimals, more under a cent), <c>free</c> for a model that costs nothing, the
    /// automatic router's <c>price set by the model it picks</c>; Gemini's window alone (<c>1M context</c>). Tiered, cache, picture and search prices
    /// aren't shown.
    /// </summary>
    // ── The OpenRouter picker's buttons (2026-12-13, Item #1) ──

    /// <summary>The maker button: <c>🏢 maker: all</c>, or the maker set, cut to <see cref="OpenRouterModelFilter.MakerCells"/>. Pinned.</summary>
    public static string MakerButton(string? maker) =>
        "🏢 " + (maker is null ? "maker: all" : UI.TextCells.Cut(maker, OpenRouterModelFilter.MakerCells));

    /// <summary>The price button at stop <paramref name="stop"/>: <c>💲 price: any</c>, <c>free</c>, <c>≤ $1</c>, <c>≤ $5</c>. Pinned.</summary>
    public static string PriceButton(int stop) => "💲 price: " + stop switch { 1 => "free", 2 => "≤ $1", 3 => "≤ $5", _ => "any" };

    /// <summary>The window button at stop <paramref name="stop"/>: <c>📐 context: any</c>, <c>128k+</c>, <c>256k+</c>, <c>1M+</c>. Pinned.</summary>
    public static string WindowButton(int stop) => "📐 context: " + stop switch { 1 => "128k+", 2 => "256k+", 3 => "1M+", _ => "any" };

    /// <summary>The reasoning switch. Pinned.</summary>
    public const string ReasoningButton = "🧠 reasoning";

    /// <summary>The pictures switch. Pinned.</summary>
    public const string PicturesButton = "🖼️ pictures";

    /// <summary>The sort button, naming the order shown: <c>⇅ sort (name)</c>. Pinned.</summary>
    public static string SortButton(OpenRouterModelSort sort) => "⇅ sort (" + sort switch
    {
        OpenRouterModelSort.Newest => "newest",
        OpenRouterModelSort.Price => "price",
        OpenRouterModelSort.Context => "context",
        _ => "name",
    } + ")";

    /// <summary>The picker's Alt keys, one piece of its hint. Pinned.</summary>
    public const string OpenRouterAltKeys = "Alt + m maker · p price · c context · r reasons · i pictures · o sort";

    /// <summary>The picker's hint before the filter's piece (<c>MenuFilter.HintBeforeEsc</c> puts <c>type = filter</c> before Esc). Pinned.</summary>
    public const string OpenRouterPickerKeys = "Enter = choose · " + OpenRouterAltKeys + " · Esc = keep";

    /// <summary>The one dim row when the buttons pass no model. Pinned.</summary>
    public const string NoFilterMatch = "No model passes these filters";

    /// <summary>The maker list's first row: every maker. Pinned.</summary>
    public const string AllMakers = "(all makers)";

    /// <summary>The maker list's crumb after the picker's title. Pinned.</summary>
    public const string MakerCrumb = "Maker";

    /// <summary>
    /// The picker's caption: <c>Filter: sonnet · 3 of 304</c> with text typed, <c>6 of 304</c> with buttons alone, null when nothing thins the list
    /// (<c>MenuFilter.CaptionOrNull</c> is null with nothing typed). Pinned.
    /// </summary>
    public static string? FilterCaption(string text, int shown, int total, bool buttons)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length > 0 ? UI.MenuFilter.Caption(text, shown, total)
            : buttons ? shown.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of " + total.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : null;
    }

    public static string ModelNote(HostedProvider row, HostedModelFacts facts)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(facts);
        string window = Window(facts.Window.Tokens) + " context";
        if (row.Wire == HostedWire.Gemini || facts.PromptPrice is not { } prompt || facts.CompletionPrice is not { } completion)
        {
            return window;
        }

        if (prompt < 0 || completion < 0)
        {
            return "price set by the model it picks · " + window;
        }

        if (prompt == 0 && completion == 0)
        {
            return "free · " + window;
        }

        return $"{PerMillion(prompt)} in · {PerMillion(completion)} out per M tokens · {window}";
    }

    /// <summary><c>$1.00</c>, <c>$0.04</c>, <c>$0.0036</c>: dollars per million tokens, two decimals, more under a cent.</summary>
    public static string PerMillion(decimal perToken)
    {
        decimal value = perToken * 1_000_000m;
        return "$" + value.ToString(value >= 0.01m || value == 0 ? "0.00" : "0.00##", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary><c>200k</c>, <c>1M</c>, <c>1.5M</c>: a window as the picker's line says it.</summary>
    public static string Window(int tokens)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        return tokens >= 1_000_000
            ? Math.Round(tokens / 1_000_000m, 1).ToString("0.#", invariant) + "M"
            : Math.Round(tokens / 1_000m).ToString("0", invariant) + "k";
    }

    /// <summary>The warning as the one retry waits: <c>OpenRouter answered 429; trying once more in 20 s.</c></summary>
    public static string Retrying(HostedProvider row, int status, TimeSpan wait)
    {
        ArgumentNullException.ThrowIfNull(row);
        return $"{row.Title} answered {status.ToString(System.Globalization.CultureInfo.InvariantCulture)}; trying once more in {LlmTimeouts.Format(wait)}.";
    }

    /// <summary>How many tools some models take (OpenAI's limit, kept by others): a refused request over it says so.</summary>
    public const int ToolCountSomeTake = 128;

    /// <summary>What a refused request over <see cref="ToolCountSomeTake"/> tools adds. Pinned.</summary>
    public static string ManyTools(int offered) =>
        $"{offered.ToString(System.Globalization.CultureInfo.InvariantCulture)} tools were offered and some models take {ToolCountSomeTake}; /tools turns families off.";

    /// <summary>A hosted provider refused its key: only its own tab named. Pinned.</summary>
    public static string KeyRefused(HostedProvider row, string detail)
    {
        ArgumentNullException.ThrowIfNull(row);
        return $"{row.Title} refused the key ({detail}). {TabPath(row)} sets it.";
    }

    /// <summary>OpenRouter's 403: moderation or the key's own limit, never the key step. Pinned.</summary>
    public static string Forbidden(HostedProvider row, string detail)
    {
        ArgumentNullException.ThrowIfNull(row);
        return $"{row.Title} refused this request ({detail}).";
    }

    /// <summary>A 402: the account's credit doesn't cover this request (never "no credit left"). Pinned.</summary>
    public static string NoCredit(string detail) => $"Not enough credit for this request ({detail}).";

    /// <summary>A hosted provider's failure inside a reply or a stream. Pinned.</summary>
    public static string Failed(HostedProvider? row, string detail) =>
        $"{row?.Title ?? "The provider"} failed the reply ({detail}); send again, or /model picks another.";

    /// <summary>OpenRouter's daily free-model limit: when it resets, in UTC. Pinned.</summary>
    public static string FreeDay(DateTimeOffset? reset) =>
        "The free models' daily limit is reached" + (reset is { } at ? "; it resets at " + at.UtcDateTime.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " UTC" : "") + ". /model picks a paid one.";

    /// <summary>OpenRouter's per-minute free-model limit. Pinned.</summary>
    public static string FreeMinute(TimeSpan? wait) =>
        "The free models' per-minute limit is reached; send again in " + (wait is { } w ? LlmTimeouts.Format(w) : "a minute") + ".";

    /// <summary>What a provider's shared-pool 429 adds. Pinned.</summary>
    public const string SharedPool = " Another model, or a provider key of your own at OpenRouter, avoids the shared pool.";

    /// <summary>A private request no provider of the model can take (OpenRouter's 404 "Filter by Data Policy"). Pinned.</summary>
    public static string PrivateNoProvider(string detail) =>
        $"No provider of this model keeps no data while private ({detail}). /model picks another, or /private off sends it as usual.";

    /// <summary>The words of OpenRouter's 404 to a private request that no provider can take.</summary>
    public static readonly IReadOnlyList<string> DataPolicyTexts = ["Filter by Data Policy", "No endpoints found matching your data policy"];

    /// <summary>The warning as a <c>none</c> refused as mandatory is resent at the model's lowest level.</summary>
    public static string MandatoryResend(string modelId) => $"{modelId} can't switch its reasoning off; sending again at its lowest level.";

    /// <summary>The saved-servers manager's refusal of a provider's host (it is a Frontier server, never a self-hosted one).</summary>
    public static string UseItsTab(HostedProvider row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return $"{row.Host} is {row.Title}: turn it on and set its key in {TabPath(row)}, then pick it in /server.";
    }

    /// <summary>The warning when the saved or typed URL is a provider's while it isn't offered (off, or no key).</summary>
    public static string NotOffered(HostedProvider row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return $"{row.Title} isn't offered: turn it on and set its key in {TabPath(row)}.";
    }

    /// <summary>The load notice when a profile's saved server on a provider's host moved to its tab.</summary>
    public static string Moved(HostedProvider row, string profile)
    {
        ArgumentNullException.ThrowIfNull(row);
        return $"Profile {profile}: the saved {row.Host} server is now {row.Title}, a Frontier server; its key moved to {TabPath(row)}.";
    }

    /// <summary>The band under a row's switch: what it does, that it is billed, and its privacy line.</summary>
    public static string EnabledBand(HostedProvider row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return $"Offers {row.Title} in /server while a key is set. Every message is billed. " + Privacy(row);
    }

    /// <summary>The provider's privacy line, short.</summary>
    public static string Privacy(HostedProvider row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Wire == HostedWire.Gemini
            ? "Google keeps messages 55 days for abuse checks; an unpaid key's may train its models."
            : "OpenRouter keeps no prompt or reply unless your account turns logging on; the model's provider gets the messages.";
    }

    /// <summary>The band under a row's key.</summary>
    public static string KeyBand(HostedProvider row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return $"Your {row.KeyName}, saved encrypted and sent only to {row.Host}. Typing replaces it; a first key turns {row.Title} on; empty clears it.";
    }
}
