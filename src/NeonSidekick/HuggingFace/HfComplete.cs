namespace NeonSidekick.HuggingFace;

/// <summary>One completion: the whole word it puts in place of the typed one, and its note (<c>in 31 repos</c>, <c>reads pictures</c>).</summary>
public sealed record HfCompletion(string Word, string Note);

/// <summary>What the last typed word completes to: the word as typed, and the matches, best first.</summary>
public sealed record HfOffer(string Typed, IReadOnlyList<HfCompletion> Matches)
{
    /// <summary>
    /// The ghost after the caret: the first match's rest (<c>@Hau</c> → <c>hauCS</c>); a match in another case than typed (an owner's in the
    /// Hub's own case, <c>@hau</c>) shows whole as <see cref="HfText.CycleGhost"/> (2026-12-07, review #4), so it previews what Tab puts in.
    /// </summary>
    public string Ghost => Matches.Count == 0 ? ""
        : Matches[0].Word.StartsWith(Typed, StringComparison.Ordinal) ? Matches[0].Word[Typed.Length..]
        : HfText.CycleGhost(Matches[0].Word);
}

/// <summary>
/// <c>/hf</c>'s auto-complete (2026-12-05, the user's ask): the word being typed (the last in the box) completes from the keywords, the loaded
/// rows' quants, owners, sizes and name parts, and fixed lists. The ghost only adds; a word typed in full offers nothing. Pure.
/// </summary>
public static class HfComplete
{
    /// <summary>The most matches an offer lists.</summary>
    public const int MaxMatches = 5;

    /// <summary>
    /// The offer for <paramref name="text"/>'s last word over <paramref name="rows"/>, or null (no <c>fits</c> keyword and its note since
    /// 2026-12-07, the user's call).
    /// </summary>
    public static HfOffer? For(string? text, IReadOnlyList<HfRepo> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        text ??= "";
        if (text.Length == 0 || char.IsWhiteSpace(text[^1]) || HfSearch.Split(text) is not { Count: > 0 } words)
        {
            return null;
        }

        string word = words[^1];
        if (word.StartsWith('"') || text.Count(c => c == '"') % 2 == 1)
        {
            return null;   // a quoted word is never completed
        }

        string sign = word.StartsWith('-') ? "-" : "";
        string stem = word[sign.Length..];
        if (stem.Length == 0 || (sign.Length > 0 && stem[0] == '@'))
        {
            return null;   // "-@owner" is no exclusion Parse reads (it would exclude the text "@owner"): nothing offered (2026-12-08, review fix #129)
        }

        // A word already on the line, kept or excluded, isn't offered again (2026-12-23, the completion review's #39).
        var given = words.Take(words.Count - 1).Select(w => w.TrimStart('-')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matches = Candidates(stem, rows)
            .Where(c => c.Word.StartsWith(stem, StringComparison.OrdinalIgnoreCase) && c.Word.Length > stem.Length && !given.Contains(c.Word))
            .Where(c => sign.Length == 0 || !c.Word.StartsWith(HfText.SortPrefix, StringComparison.Ordinal))   // no order to leave out (2026-12-30)
            .DistinctBy(c => c.Word, StringComparer.OrdinalIgnoreCase)
            .Take(IsSort(stem) ? HfText.Sorts.Count : MaxMatches)
            .Select(c => c with { Word = sign + (stem[0] == '@' ? c.Word : Cased(stem, c.Word)) })
            .ToList();

        // A word typed in full offers nothing.
        if (matches.Count == 0 || Candidates(stem, rows).Any(c => string.Equals(c.Word, stem, StringComparison.OrdinalIgnoreCase)) && IsKeyword(stem))
        {
            return null;
        }

        return new HfOffer(word, matches);
    }

    /// <summary>The fixed lists alone (no loaded rows), for the chat input's <c>/hf</c> completion.</summary>
    public static HfOffer? Fixed(string? text) => For(text, []);

    /// <summary>The caption's offer line: <c>Tab = complete · vision · (owner) @vicuna-team</c>.</summary>
    public static string Line(HfOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        return HfText.CompleteLead + " · " + string.Join(" · ", offer.Matches.Select(m => m.Note.Length > 0 ? m.Word + "  " + m.Note : m.Word));
    }

    // A sort being named (2026-12-30): every one is offered then, without notes, so the line stays short.
    private static bool IsSort(string stem) => stem.StartsWith(HfText.SortPrefix, StringComparison.OrdinalIgnoreCase);

    private static bool IsKeyword(string word) => HfText.Keywords.Any(k => string.Equals(k.Word, word, StringComparison.OrdinalIgnoreCase));

    // Keeps what was typed as typed: the ghost only adds. Owners aside (2026-12-06): the Hub's owner filter is case-sensitive, so an owner
    // completes to its own spelling (@hau → @HauhauCS).
    private static string Cased(string stem, string word) => stem + word[stem.Length..];

    private static IEnumerable<HfCompletion> Candidates(string stem, IReadOnlyList<HfRepo> rows)
    {
        char first = stem[0];
        if (first == '@')
        {
            foreach (var owner in rows.GroupBy(r => r.Owner, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                yield return new HfCompletion("@" + owner.Key, HfText.InRows(owner.Count()));
            }

            foreach (string owner in HfText.Owners)
            {
                yield return new HfCompletion("@" + owner, "");
            }

            yield break;
        }

        if (char.IsAsciiDigit(first) || first is '<' or '>')
        {
            if (stem.Length > 1 && char.ToLowerInvariant(stem[^1]) is 'k' or 'm' && stem[..^1].All(char.IsAsciiDigit))
            {
                foreach (string form in HfText.ContextForms)
                {
                    yield return new HfCompletion(form, HfText.ContextNote);
                }

                yield break;
            }

            foreach (var size in rows.Where(r => r.Params is not null).GroupBy(r => HfRepo.ParamsLabel(r.Params!.Value).ToLowerInvariant())
                .OrderByDescending(g => g.Count()))
            {
                yield return new HfCompletion(size.Key, HfText.InRows(size.Count()));
            }

            foreach (string form in HfText.SizeForms.Concat(HfText.ContextForms))
            {
                yield return new HfCompletion(form, "");
            }

            yield break;
        }

        foreach (var (word, note) in HfText.Keywords)
        {
            yield return new HfCompletion(word, note);
        }

        // The sorts (2026-12-30, the user's ask) from "so" on: a lone "s" still completes to the loaded names.
        if (stem.Length >= 2)
        {
            foreach (var (title, _) in HfText.Sorts)
            {
                yield return new HfCompletion(HfText.SortPrefix + title, IsSort(stem) ? "" : HfText.SortNote(title));
            }
        }

        if (char.ToUpperInvariant(first) is 'Q' or 'I' or 'B' or 'F' or 'M' or 'N' or 'U')
        {
            var counted = rows.SelectMany(r => HfQuants.Labels(r)).GroupBy(l => l, StringComparer.Ordinal).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal);
            foreach (var label in counted)
            {
                yield return new HfCompletion(label.Key, HfText.InRepos(label.Count()));
            }

            foreach (string label in HfQuants.Fixed)
            {
                yield return new HfCompletion(label, "");
            }
        }

        foreach (var part in rows.SelectMany(r => NameParts(r.Name)).GroupBy(p => p, StringComparer.Ordinal).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            yield return new HfCompletion(part.Key, "");
        }
    }

    /// <summary>The name parts a plain word completes to: <c>qwen</c>, <c>gemma</c>, <c>coder</c> (letters only, three or more, lower case).</summary>
    public static IEnumerable<string> NameParts(string name) =>
        (name ?? "").Split(['-', '_', '.', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(p => new string(p.TakeWhile(char.IsAsciiLetter).ToArray()).ToLowerInvariant())
            .Where(p => p.Length >= 3 && p != "gguf")
            .Distinct(StringComparer.Ordinal);
}
