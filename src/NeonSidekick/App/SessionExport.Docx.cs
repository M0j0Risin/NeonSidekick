using System.Globalization;
using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Images;
using NeonSidekick.Llm;
using NeonSidekick.Office;
using NeonSidekick.Pdf;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using NeonSidekick.UI.Markdown;

namespace NeonSidekick.App;

/// <summary>
/// A session as a Word document (2026-12-23, the user's ask after the PDF): one <see cref="MarkdownDocument"/> built from the rows and written by
/// <see cref="WordWriter"/>, so it needs no browser and no Word. Built from blocks, never by reading the Markdown export back: that one carries
/// Obsidian's properties, and a code fence a reply left open would swallow the turns after it. It holds what the HTML export holds, in its order.
/// </summary>
public static partial class SessionExport
{
    /// <summary>How far a reply's headings step down, so Word's outline lists the turns (level 2) before anything a reply wrote.</summary>
    private const int ReplyHeadingStep = 2;

    /// <summary>
    /// What an exported picture's address starts with in the document's tree: a NUL, which no parsed Markdown can hold, so an address inside a reply
    /// (<c>![](turn-1-1.png)</c>, <c>![](C:\\secret.png)</c>) never finds a picture and never reads a file.
    /// </summary>
    private const string OwnPicture = "\0";

    /// <summary><paramref name="record"/> written to <paramref name="output"/> (left open) as a Word document, <paramref name="cancellationToken"/> checked between blocks.</summary>
    internal static WordStats Docx(SessionRecord record, TimeZoneInfo zone, Stream output, TimeProvider time, CancellationToken cancellationToken)
    {
        var pictures = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        var summary = record.Summary with { Turns = record.Turns.Count };
        string title = SessionText.DisplayTitle(summary).ReplaceLineEndings(" ");
        var document = DocxDocument(record, summary, title, zone, pictures);
        return WordWriter.Write(output, document, new WordPage(), title, title, address =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return pictures.TryGetValue(address, out var bytes) ? ForWord(ArrayOf(bytes)) : null;
        }, time, cancellationToken);
    }

    /// <summary>
    /// A picture as Word takes it, its location and camera data out (<see cref="WordPicture.From"/>); another format, a WebP as a rule, is made a
    /// PNG first. Null, the placeholder, for one that won't convert.
    /// </summary>
    private static WordPicture? ForWord(byte[] bytes)
    {
        if (WordPicture.From(bytes) is { } fit)
        {
            return fit;
        }

        var (made, error) = ImageEditor.Apply(bytes, new ImageEditRequest(), ImageFormats.Png);
        if (made is null)
        {
            DiagnosticLog.Warn(ChatScreen.AppCategory, "session export: a picture wouldn't convert for Word: " + error);
            return null;
        }

        return new WordPicture(made.Bytes, made.Format, made.Width, made.Height);
    }

    private static MarkdownDocument DocxDocument(SessionRecord record, SessionSummary summary, string title, TimeZoneInfo zone, Dictionary<string, ReadOnlyMemory<byte>> pictures)
    {
        var byRow = Pictures(record);
        var blocks = new List<MarkdownBlock>
        {
            new HeadingBlock(1, [new TextRun(title)]),
            Line(Facts(summary, zone, pinned: SessionHistory.PinnedSetOf(record.HistoryJson))),
        };
        for (int i = 0; i < record.Turns.Count; i++)
        {
            var turn = record.Turns[i];
            int number = i + 1;
            var names = new TurnPictureNames(summary.Id, number);
            void Images(IReadOnlyList<DataContent> shown)
            {
                foreach (var picture in shown)
                {
                    if (names.Next(picture) is { } image)
                    {
                        pictures[OwnPicture + image.Name] = image.Bytes;
                        blocks.Add(new ParagraphBlock([new ImageRun(image.Alt, OwnPicture + image.Name)]));
                    }
                }
            }

            var shownHere = byRow.GetValueOrDefault(turn.Ordinal);
            blocks.Add(new HeadingBlock(2, [new TextRun(TurnHeading(number, turn, zone))]));
            blocks.Add(new QuoteBlock(PlainText(PasteBlocks.WithoutSavedPaths(turn.UserText))));
            if (shownHere is not null)
            {
                Images(shownHere.Imagined);
                Images(shownHere.Own);
            }

            if (turn.ToolCalls > 0)
            {
                blocks.Add(Line(ToolLine(turn, static name => name)));
            }

            // The app's own list, so its links are vetted as a reply's are.
            if (SourcesList(turn) is { Length: > 0 } sources)
            {
                blocks.AddRange(MarkdigParser.Replies.Parse(sources).Blocks);
            }

            if (shownHere is not null)
            {
                Images(shownHere.Tools);
            }

            if (names.Dropped)
            {
                blocks.Add(Note(SessionText.ExportPictureDroppedNote));
            }

            if (turn.ReplyText.Trim().Length > 0)
            {
                blocks.AddRange(MarkdigParser.Replies.Parse(turn.ReplyText).Blocks.Select(Lowered));
            }

            if (turn.Cancelled)
            {
                blocks.Add(Note(SessionText.ExportCancelledNote));
            }
        }

        return new MarkdownDocument(blocks);
    }

    private static ParagraphBlock Line(string text) => new([new TextRun(text)]);

    private static ParagraphBlock Note(string text) => new([new TextRun(text, Italic: true)]);

    /// <summary>The user's text as it was typed, never read as Markdown: a blank line ends a paragraph, every other line break stays one.</summary>
    private static List<MarkdownBlock> PlainText(string text)
    {
        var paragraphs = new List<MarkdownBlock>();
        var inlines = new List<MarkdownInline>();
        void End()
        {
            if (inlines.Count > 0)
            {
                paragraphs.Add(new ParagraphBlock([.. inlines]));
                inlines.Clear();
            }
        }

        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                End();
                continue;
            }

            if (inlines.Count > 0)
            {
                inlines.Add(new HardBreak());
            }

            inlines.Add(new TextRun(line));
        }

        End();
        return paragraphs;
    }

    /// <summary>A reply's block with its headings, a quote's and a list's too, <see cref="ReplyHeadingStep"/> levels down.</summary>
    private static MarkdownBlock Lowered(MarkdownBlock block) => block switch
    {
        HeadingBlock heading => heading with { Level = Math.Min(6, heading.Level + ReplyHeadingStep) },
        QuoteBlock quote => new QuoteBlock([.. quote.Blocks.Select(Lowered)]),
        ListBlock list => list with { Items = [.. list.Items.Select(item => new ListItem([.. item.Blocks.Select(Lowered)]))] },
        _ => block,
    };
}
