using Microsoft.Extensions.AI;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.App;

/// <summary>
/// Vision-suggested categories (2026-11-29, the picture favorites plan's improvement, gap review #6 Y1): the pane's Suggest button sends the
/// tab's favorites (on All, those in no category) to the connected model in batches of <i>File view image max (per call)</i> or <i>Model › Max images</i>,
/// whichever is smaller, a batch also stopping at <i>Model › Max images (MB)</i> (review #99, 2026-11-29), each a one-off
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
        var settings = _effective();
        int batch = Math.Max(1, ViewImageTool.LimitOf(settings));
        if (settings.LlmPictureKeep > 0)
        {
            batch = Math.Min(batch, settings.LlmPictureKeep);   // review #99: a server limit lower than the view cap refused every batch
        }

        long megabytes = PictureMegabytes(settings) is > 0 and var cap ? cap * 1_000_000L : 0;
        var session = _session;

        async Task<FavoriteSuggestions> Work(CancellationToken token)
        {
            // A running warm-up waited out first, under this spinner and Esc (2026-12-03, the review's #82): the two would share the one slot.
            await _jobs.WhenEndedAsync(BackgroundJobKind.Warmup, token).ConfigureAwait(false);
            var found = new List<FavoriteSuggestion>();
            for (int at = 0; at < set.Count;)
            {
                token.ThrowIfCancellationRequested();
                var part = set.Skip(at).Take(batch).ToList();
                var (answer, error, used) = await SuggestBatchAsync(session, part, existing, megabytes, token).ConfigureAwait(false);
                if (error is not null)
                {
                    return new FavoriteSuggestions(found, error);
                }

                found.AddRange(answer);
                at += Math.Max(1, used);   // the ones past the MB cap go in the next batch, never skipped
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

    // One batch: the pictures numbered, the existing categories named, the answer read from the call (none when the model wrote no call). Used:
    // how many of the part it took (review #99): the unread ones count, a picture past the MB cap (as sent, base64) stops the batch, but the
    // first picture always goes, so each batch moves on by one at least.
    private static async Task<(IReadOnlyList<FavoriteSuggestion> Found, string? Error, int Used)> SuggestBatchAsync(LlmSession session, IReadOnlyList<FavoriteItem> part, IReadOnlyList<string> existing, long megabytes, CancellationToken cancellationToken)
    {
        // A side assistant (2026-12-11): on the Claude Code server a private process of its own, so suggest_categories is offered there too.
        using var side = session.CreateSideAssistant(new ConversationHistory(FavoritesText.SuggestSystem));
        if (side?.Assistant is not { } asker)
        {
            return ([], FavoritesText.SuggestNotConnected, part.Count);
        }

        var numbered = new List<FavoriteItem>(part.Count);
        var pictures = new List<AIContent>();
        long sent = 0;
        int used = 0;
        foreach (var item in part)
        {
            byte[] bytes;
            try
            {
                if (!ChatScreen.Readable(item.FullPath))   // review #100: the size and an offline file checked before reading
                {
                    used++;
                    continue;
                }

                bytes = await File.ReadAllBytesAsync(item.FullPath, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                used++;
                continue;
            }

            if (!ImageFile.TryLoad(bytes, item.Name, out var image, out _, photo: true, maxSide: 1024) || image is null)
            {
                used++;
                continue;
            }

            long size = (image.Bytes.LongLength + 2) / 3 * 4;
            if (megabytes > 0 && numbered.Count > 0 && sent + size > megabytes)
            {
                break;
            }

            sent += size;
            used++;
            numbered.Add(item);
            pictures.Add(new TextContent(FavoritesText.SuggestPictureLabel(numbered.Count, item.Name, item.Favorite.Note)));
            pictures.Add(ConversationHistory.ImagePart(image));
        }

        if (numbered.Count == 0)
        {
            return ([], null, used);
        }

        var parts = new List<AIContent>(pictures.Count + 1) { new TextContent(FavoritesText.SuggestRequest(existing, numbered.Count)) };
        parts.AddRange(pictures);

        try
        {
            IReadOnlyList<ChatMessage> messages = [new(ChatRole.System, FavoritesText.SuggestSystem), new(ChatRole.User, parts)];
            var response = await asker.RequestAsync(messages, [new SuggestCategoriesTool()], asker.Reasoning, cancellationToken, conversationId: side.ConversationId).ConfigureAwait(false);
            if (response.Usage is { } usage)
            {
                session.Usage.AddReview(usage, SideRequest.CategorySuggestions);
            }

            var call = response.Calls.FirstOrDefault(c => string.Equals(c.Name, SuggestCategoriesTool.AnswerName, StringComparison.Ordinal));
            var answer = SuggestCategoriesTool.Read(call?.Arguments, numbered.Count, existing);
            return ([.. answer.OrderBy(a => a.Key).Select(a => new FavoriteSuggestion(numbered[a.Key - 1], a.Value))], null, used);
        }
        // A cancellation that is not the caller's (an HTTP client's timeout) is a failed request, not a stop (the review's rule).
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Diagnostics.DiagnosticLog.Info(FavoritesText.Category, "favorites: the suggestion request failed: " + Assistant.Explain(ex));
            return ([], FavoritesText.SuggestFailed(Assistant.Explain(ex)), used);
        }
    }
}
