using NeonSidekick.UI;

namespace NeonSidekick.Images;

/// <summary>
/// <c>/pasted view|thumbs|purge</c> (2026-10-18, the user's ask): the <c>pasted</c> folder, where the clipboard's pictures are saved as
/// their messages are sent (<c>ChatScreen.Pasted.cs</c>), opened in the picture viewer or the thumbnail browser, or emptied after a yes. Bare,
/// or any other word, is the usage error. An empty setting is the profile's <c>images</c> folder itself, which <c>view</c> and <c>thumbs</c>
/// open and <c>purge</c> refuses.
/// </summary>
public static class PastedCommand
{
    /// <summary>The command's word.</summary>
    public const string Word = "/pasted";

    /// <summary>The argument list's words and notes (the notes in <see cref="ImageText"/>, 2026-11-28, the a9235f1e review's #20).</summary>
    public static readonly IReadOnlyList<CompletionItem> Words =
    [
        new(PictureFolderCommand.BrowseWord, ImageText.PastedBrowseNote),
        new(PictureFolderCommand.ViewWord, ImageText.PastedViewNote),
        new(PictureFolderCommand.ThumbsWord, ImageText.PastedThumbsNote),
        new(PictureFolderCommand.PurgeWord, ImageText.PastedPurgeNote),
    ];

    public static PictureFolderVerb Parse(string args) => PictureFolderCommand.Parse(args);

    public static IReadOnlyList<CompletionItem> Complete(string argText) => PictureFolderCommand.Complete(argText, Words);
}
