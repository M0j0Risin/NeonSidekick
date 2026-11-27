using NeonSidekick.UI;

namespace NeonSidekick.Render;

/// <summary>
/// <c>/render view|thumbs|purge</c> (2026-11-27, the user's pick: the render tools' pictures moved into the profile's images folder, and every
/// picture folder there has <c>/comfy</c>'s three words): the <c>Render output folder</c>, opened in the picture viewer or the thumbnail browser,
/// or emptied after a yes, as <c>/pasted</c>'s is. Bare, or any other word, is the usage error. An empty setting is the profile's <c>images</c>
/// folder itself, which <c>view</c> and <c>thumbs</c> open and <c>purge</c> refuses.
/// </summary>
public static class RenderCommand
{
    /// <summary>The command's word.</summary>
    public const string Word = "/render";

    /// <summary>The argument list's words and notes. Pinned.</summary>
    public static readonly IReadOnlyList<CompletionItem> Words =
    [
        new(PictureFolderCommand.ViewWord, "open the picture viewer on the rendered pictures' folder"),
        new(PictureFolderCommand.ThumbsWord, "open the rendered pictures' folder as thumbnails"),
        new(PictureFolderCommand.PurgeWord, "delete every rendered picture saved there"),
    ];

    /// <summary>Bare <c>/render</c>, or a word it does not know. Pinned.</summary>
    public const string Usage = "Usage: /render view|thumbs|purge";

    /// <summary>Headless's refusal. Pinned.</summary>
    public const string NeedsScreen = "/render needs the screen: its windows and the purge's question are the interactive app's.";

    public static PictureFolderVerb Parse(string args) => PictureFolderCommand.Parse(args);

    public static IReadOnlyList<CompletionItem> Complete(string argText) => PictureFolderCommand.Complete(argText, Words);
}
