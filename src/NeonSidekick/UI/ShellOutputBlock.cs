using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>
/// A foreground command's output in the pane's live slot (2026-12-06, Item #9, the user's ask: a model's <c>run_command</c> and
/// <c>execute_code</c> stream in the transcript, folded when they end, the way thinking does): a dim header handed over as data (the view's
/// <c>ShellText.OutputLiveHeader</c>, read afresh at every draw so its time ticks), then the lines as <c>/cmd</c> draws them
/// (<see cref="TranscriptRenderer.ShellOutputMarkup"/>), then a dim cut row past <c>Shell › Output max chars</c>. While it streams the pane
/// draws the header and the last <see cref="ThinkingBlock.LiveTailRows"/> rows; when it ends it commits as one folded group whose summary
/// the view's function gives. <c>UI</c> keeps no dependency on <c>Shell</c>: the words come in as data.
/// </summary>
public sealed class ShellOutputBlock : IFoldingLiveBlock
{
    private readonly IReadOnlyList<(string Text, bool IsError)> _lines;
    private readonly string? _cut;
    private readonly string? _gap;
    private readonly Func<bool, string> _summary;
    private IRenderable? _content;

    /// <param name="header">The header row's text, as read for this draw.</param>
    /// <param name="lines">The lines kept so far, each with whether it came on stderr.</param>
    /// <param name="cut">The dim row past the cap; null while under it.</param>
    /// <param name="summary">The folded group's summary, folded or unfolded.</param>
    /// <param name="ended">The run ended: no longer <see cref="Streaming"/>.</param>
    /// <param name="gap">The dim row under the header for lines dropped before they could be drawn (2026-12-08, review fix #32); null for none.</param>
    public ShellOutputBlock(string header, IReadOnlyList<(string Text, bool IsError)> lines, string? cut, Func<bool, string> summary, bool ended, string? gap = null)
    {
        Header = header ?? throw new ArgumentNullException(nameof(header));
        _lines = lines ?? throw new ArgumentNullException(nameof(lines));
        _cut = cut;
        _gap = gap;
        _summary = summary ?? throw new ArgumentNullException(nameof(summary));
        Ended = ended;
    }

    public string Header { get; }

    public bool Ended { get; }

    public bool Streaming => !Ended;

    public string Summary(bool expanded) => _summary(expanded);

    /// <summary>The header and the last <see cref="ThinkingBlock.LiveTailRows"/> lines (the cut row among them), so a tick costs the same however long the run.</summary>
    public IRenderable LiveView()
    {
        // The cut row is one of the tail's rows (2026-12-08, review fix #17: it came on top of them, one row past the slot).
        int keep = Math.Max(0, ThinkingBlock.LiveTailRows - (_cut is null ? 0 : 1) - (_gap is null ? 0 : 1));
        var tail = _lines.Count <= keep ? _lines : _lines.Skip(_lines.Count - keep).ToList();
        return Build(tail, _cut);
    }

    public Measurement Measure(RenderOptions options, int maxWidth) => Content.Measure(options, maxWidth);

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => Content.Render(options, maxWidth);

    private IRenderable Content => _content ??= Build(_lines, _cut);

    private IRenderable Build(IReadOnlyList<(string Text, bool IsError)> lines, string? cut)
    {
        var rows = new List<IRenderable> { new Text(Header, Theme.DimText).Overflow(Overflow.Ellipsis) };
        if (_gap is not null)
        {
            rows.Add(new Markup(Theme.DimMarkup(TranscriptRenderer.ToolAnswerIndent + _gap)));
        }

        foreach (var (text, isError) in lines)
        {
            string markup = TranscriptRenderer.ShellOutputMarkup(text, isError);
            // A blank line keeps its row (Rows skips a child that renders nothing).
            rows.Add(Markup.Remove(markup).Trim().Length == 0 ? new Text(" ") : new Markup(markup));
        }

        if (cut is not null)
        {
            rows.Add(new Markup(Theme.DimMarkup(TranscriptRenderer.ToolAnswerIndent + cut)));
        }

        return new Rows(rows);
    }
}
