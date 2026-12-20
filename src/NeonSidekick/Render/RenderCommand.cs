using NeonSidekick.UI;

namespace NeonSidekick.Render;

/// <summary>
/// <c>/render view|thumbs|purge</c> (2026-11-27, the user's pick: the render tools' pictures moved into the profile's images folder, and every
/// picture folder there has <c>/comfy</c>'s three words): the <c>render</c> folder, opened in the picture viewer or the thumbnail browser,
/// or emptied after a yes, as <c>/pasted</c>'s is. Bare, or any other word, is the usage error. An empty setting is the profile's <c>images</c>
/// folder itself, which <c>view</c> and <c>thumbs</c> open and <c>purge</c> refuses.
/// </summary>
public static class RenderCommand
{
    /// <summary>The command's word.</summary>
    public const string Word = "/render";

    /// <summary>The argument list's words and notes (the notes in <see cref="RenderText"/>, 2026-11-28, the a9235f1e review's #20).</summary>
    public static readonly IReadOnlyList<CompletionItem> Words =
    [
        new(PictureFolderCommand.BrowseWord, RenderText.CommandBrowseNote),
        new(PictureFolderCommand.ViewWord, RenderText.CommandViewNote),
        new(PictureFolderCommand.ThumbsWord, RenderText.CommandThumbsNote),
        new(PictureFolderCommand.PurgeWord, RenderText.CommandPurgeNote),
    ];

    public static PictureFolderVerb Parse(string args) => PictureFolderCommand.Parse(args);

    public static IReadOnlyList<CompletionItem> Complete(string argText) => PictureFolderCommand.Complete(argText, Words);
}
