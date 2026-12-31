using NeonSidekick.Llm;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// The reasoning question of a model's first load (2026-12-25, the user's pick: a model never loaded before asks after its load, once its levels are
/// known; the next time it asks before, as it always did).
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>
    /// The picker after a first load, then the quiet reconnect <c>/reasoning</c> does (the loaded server is reused). Nothing when the load failed or was
    /// canceled. With something typed meanwhile the picker would take those keys, so one line names the choices instead.
    /// </summary>
    private async Task AskReasoningAfterLoadAsync(CancellationToken cancellationToken)
    {
        if (_session.Assistant is null || _session.Endpoint is not { } endpoint || !_menu.CanShowMenus())
        {
            return;
        }

        if (_input.Chat.Text.Length > 0 || _keys.Buffered > 0)   // the held line, or keys typed under the load
        {
            _transcript.Notice(NoticeGlyphs.Llm + ReasoningChoicesNotice(_menu.MainReasoningChoices() ?? ReasoningChoices.All, ShownModelName()));
            return;
        }

        if (await _menu.PickReasoningAsync("", _effective().LlmReasoning, cancellationToken).ConfigureAwait(false) && _session.Endpoint == endpoint)
        {
            await ConnectLlmAsync(cancellationToken, quiet: true).ConfigureAwait(false);
        }
    }

    /// <summary>What a first load says when the picker would have opened over your typing. Pinned.</summary>
    public static string ReasoningChoicesNotice(ReasoningChoices choices, string model)
    {
        ArgumentNullException.ThrowIfNull(choices);
        return $"{model} takes {choices.Words} for reasoning: /reasoning picks one.";
    }

    /// <summary>The picker of a server that runs already, its levels asked first (llama.cpp, vLLM, SGLang, LM Studio).</summary>
    private async Task AskAndPickReasoningAsync(LlmServer picked, CancellationToken cancellationToken, bool close = true)
    {
        await _session.AskReasoningAsync(_effective(), picked, cancellationToken).ConfigureAwait(false);
        await _menu.PickReasoningAsync("", _effective().LlmReasoning, cancellationToken, close).ConfigureAwait(false);
    }

    /// <summary>The model's levels as the completion list and the page's card offer them.</summary>
    private static List<CompletionItem> ReasoningItems(ReasoningChoices? choices) =>
        [.. (choices ?? ReasoningChoices.All).Rows.Select(row => new CompletionItem(row.Word, ReasoningLevel.Describe(row.Word)))];
}
