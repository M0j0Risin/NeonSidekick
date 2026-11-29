using Microsoft.Extensions.AI;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.App;

/// <summary>
/// Vision-suggested categories (2026-11-29, the picture favorites plan's improvement, gap review #6 Y1): the pane's Suggest button sends the
/// tab's favorites (on All, those in no category) to the connected model in batches of <i>File view image max (per call)</i>, each a one-off
/// request beside the conversation (the Ralph review's shape: its own history, one answer tool, its tokens billed as a side request). The pane
/// then asks per picture which suggestions to take. Under the idle line's watch, so Esc stops it.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>The pictures' suggestions, or why there are none (the model can't see, nothing connected, a failed request).</summary>
    private async Task<FavoriteSuggestions> SuggestCategoriesAsync(IReadOnlyList<FavoriteItem> set, CancellationToken cancellationToken)
    {
        if (!ModelSeesPictures())
        {
            return new FavoriteSuggestions([], FavoritesText.ModelCantSee);
        }

        var existing = FavoritesSnapshotNow().Categories.Select(c => c.Name).ToList();
        int batch = Math.Max(1, ViewImageTool.LimitOf(_effective()));
        var session = _session;

        async Task<FavoriteSuggestions> Work(CancellationToken token)
        {
            var found = new List<FavoriteSuggestion>();
            for (int at = 0; at < set.Count; at += batch)
            {
                token.ThrowIfCancellationRequested();
                var part = set.Skip(at).Take(batch).ToList();
                var (answer, error) = await SuggestBatchAsync(session, part, existing, token).ConfigureAwait(false);
                if (error is not null)
                {
                    return new FavoriteSuggestions(found, error);
                }

                found.AddRange(answer);
            }

            return new FavoriteSuggestions(found, null);
        }

        try
        {
            if (_turnRunning)
            {
                return await _transcript.WithSpinnerAsync(FavoritesText.Suggesting, () => Work(cancellationToken)).ConfigureAwait(false);
            }

            var (result, cancelled) = await UnderWatchAsync<FavoriteSuggestions>(FavoritesText.Suggesting, Work, cancellationToken).ConfigureAwait(false);
            return cancelled || result is null ? new FavoriteSuggestions([], FavoritesText.Stopped) : result;
        }
        catch (OperationCanceledException)
        {
            return new FavoriteSuggestions([], FavoritesText.Stopped);
        }
    }

    // One batch: the pictures numbered, the existing categories named, the answer read from the call (none when the model wrote no call).
    private static async Task<(IReadOnlyList<FavoriteSuggestion> Found, string? Error)> SuggestBatchAsync(LlmSession session, IReadOnlyList<FavoriteItem> part, IReadOnlyList<string> existing, CancellationToken cancellationToken)
    {
        if (session.CreateAssistant(new ConversationHistory(FavoritesText.SuggestSystem)) is not { } asker)
        {
            return ([], FavoritesText.SuggestNotConnected);
        }

        var parts = new List<AIContent> { new TextContent(FavoritesText.SuggestRequest(existing, part.Count)) };
        var numbered = new List<FavoriteItem>(part.Count);
        foreach (var item in part)
        {
            byte[] bytes;
            try
            {
                bytes = await File.ReadAllBytesAsync(item.FullPath, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            if (!ImageFile.TryLoad(bytes, item.Name, out var image, out _, photo: true, maxSide: 1024) || image is null)
            {
                continue;
            }

            numbered.Add(item);
            parts.Add(new TextContent(FavoritesText.SuggestPictureLabel(numbered.Count, item.Name, item.Favorite.Note)));
            parts.Add(ConversationHistory.ImagePart(image));
        }

        if (numbered.Count == 0)
        {
            return ([], null);
        }

        try
        {
            IReadOnlyList<ChatMessage> messages = [new(ChatRole.System, FavoritesText.SuggestSystem), new(ChatRole.User, parts)];
            var response = await asker.RequestAsync(messages, [new SuggestCategoriesTool()], asker.Reasoning, cancellationToken).ConfigureAwait(false);
            if (response.Usage is { } usage)
            {
                session.Usage.AddReview(usage);
            }

            var call = response.Calls.FirstOrDefault(c => string.Equals(c.Name, SuggestCategoriesTool.AnswerName, StringComparison.Ordinal));
            var answer = SuggestCategoriesTool.Read(call?.Arguments, numbered.Count, existing);
            return ([.. answer.OrderBy(a => a.Key).Select(a => new FavoriteSuggestion(numbered[a.Key - 1], a.Value))], null);
        }
        // A cancellation that is not the caller's (an HTTP client's timeout) is a failed request, not a stop (the review's rule).
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Diagnostics.DiagnosticLog.Info(FavoritesText.Category, "favorites: the suggestion request failed: " + Assistant.Explain(ex));
            return ([], FavoritesText.SuggestFailed(Assistant.Explain(ex)));
        }
    }
}
