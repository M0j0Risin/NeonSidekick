using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>
/// A live block that streams in the pane's slot showing its tail, then commits as one folded group (2026-12-06, Item #9: the thinking block's
/// way, shared with a command's output): <see cref="ScreenPane"/> draws a streaming one's <see cref="ThinkingBlock.Tail"/> of its
/// <see cref="LiveView"/> and commits nothing of it until it ends; then its header row is the group's summary and every other row a member,
/// folded to <see cref="Summary"/>.
/// </summary>
public interface IFoldingLiveBlock : IRenderable
{
    /// <summary>It still streams: the slot draws its tail.</summary>
    bool Streaming { get; }

    /// <summary>The block over its last rows only, for the slot's draw, at a cost that doesn't grow with the block.</summary>
    IRenderable LiveView();

    /// <summary>The folded group's summary row, folded or unfolded.</summary>
    string Summary(bool expanded);
}
