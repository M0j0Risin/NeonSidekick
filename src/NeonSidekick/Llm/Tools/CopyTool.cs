using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;

namespace NeonSidekick.Llm.Tools;

/// <summary><c>copy(from, to, overwrite?)</c>: copies a file or a folder (with everything in it) to a new path.</summary>
public sealed class CopyTool : FileTool
{
    public const string ToolName = "copy";

    public const string FromArgument = "from";
    public const string ToArgument = "to";

    private static readonly JsonElement Schema = ToolSchema.Parse(
        """
        {
          "type": "object",
          "properties": {
            "from": { "type": "string", "description": "The file or folder to copy, relative to the working directory, or the full path of a saved picture (a file)." },
            "to": { "type": "string", "description": "The path of the copy, relative to the working directory (the new name, not a parent folder)." },
            "overwrite": { "type": "boolean", "description": "true to replace files already at the new path. Without it the copy is refused." }
          },
          "required": ["from", "to"]
        }
        """);

    /// <summary>The most a file copied out of the images folder may hold: it is read whole before it is written.</summary>
    public const long MaxImagesCopyBytes = 200_000_000;

    private readonly Func<bool>? _isPrivate;

    /// <param name="images">The profile's images folder (2026-11-28, the a9235f1e review's #29/#74, the user's call): a file there, named by its
    /// full path, is copied into the working directory; null = the working directory alone.</param>
    /// <param name="isPrivate">Whether the conversation is private: a picture is not copied out of the images folder then (its end deletes the
    /// pictures it made, and a copy in the working directory would outlive it).</param>
    public CopyTool(WorkingDirectory files, WorkingDirectory? images = null, Func<bool>? isPrivate = null) : base(files, images)
    {
        _isPrivate = isPrivate;
    }

    public override string Name => ToolName;

    public override string Description => DescriptionBase + (Downloads is null ? "" : " " + FileText.DownloadsCopySentence) + FileText.GuardedPathsNow;   // the clause follows the Project file row (2026-12-05)

    /// <summary>The description; what a <c>.trash</c> kept went with File safe edits (2026-10-01, the user's call). Pinned.</summary>
    public const string DescriptionBase =
        "Copies a file or a folder (with everything in it) under the working directory (the user's cwd / current directory) to a new path. " +
        "Refuses to replace something already at the new path unless overwrite is true; " +
        "a file is replaced in place and a folder in the way is refused (a folder copied over a folder merges into it). " +
        "A saved picture (a file in the user's images folder) is copied into the working directory by its full path.";

    public override JsonElement JsonSchema => Schema;

    public string Describe(string from, string to, bool overwrite) => FileText.Copied(Files.Copy(from, to, overwrite));

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        bool? overwrite = ReadOverwrite(arguments, out var raw);
        if (overwrite is null)
        {
            return FileText.BadBoolean(OverwriteArgument, raw);
        }

        if (!RequirePath(arguments, FromArgument, out string from, out string error) || !RequirePath(arguments, ToArgument, out string to, out error))
        {
            return error;
        }

        // The user's mention of the source is the file it means (2026-12-31, the user's ask), settled before anything judges the name: a copy only reads it.
        bool named = MentionName.Path(from) is null;
        from = FilesFor(from).Unmentioned(from);
        if (ShoppingListRefusal(from, to) is { } refused)
        {
            return refused;
        }

        if (Files.MentionRefusal(to, ToArgument, source: named ? from : null) is { } mentioned)
        {
            return mentioned;
        }

        var source = FilesFor(from);
        if (Downloads is { } downloads && ReferenceEquals(source, downloads))
        {
            // Streamed on the disk with its internet mark, off the turn's thread as it may be large (2026-12-31); allowed in a private
            // conversation, whose end deletes no downloads.
            return await Task.Run(() => FileText.Copied(OutOfDownloads(downloads, from, to, overwrite.Value, cancellationToken)), cancellationToken).ConfigureAwait(false);
        }

        return !ReferenceEquals(source, Files) ? CopyOutOfImages(from, to, overwrite.Value) : Describe(from, to, overwrite.Value);
    }

    /// <summary>A file or folder of the downloads folder copied to <paramref name="to"/>, a file with the mark it has, or one put on it when its volume kept none.</summary>
    private MoveResult OutOfDownloads(WorkingDirectory downloads, string from, string to, bool overwrite, CancellationToken cancellationToken)
    {
        var copied = WorkingDirectory.CopyBetween(downloads, from, Files, to, overwrite, cancellationToken, capped: false);
        if (copied.Outcome == FileOutcome.Ok && !copied.IsDirectory && downloads.Resolve(from, forWrite: false, out string source) == FileOutcome.Ok
            && Files.ResolveAsWritten(to, out string made) == FileOutcome.Ok && File.Exists(made) && !MarkOfTheWeb.IsFromInternet(made))
        {
            MarkOfTheWeb.Carry(MarkOfTheWeb.Read(source) ?? MarkOfTheWeb.ForDownload("", DateTimeOffset.UtcNow), [made]);
        }

        return copied;
    }

    /// <summary>
    /// A file of the images folder copied to <paramref name="to"/> in the working directory, through its own write (WriteGuard, the overwrite
    /// rule); a folder, and any copy while the conversation is private, refused (2026-11-28, #29/#74).
    /// </summary>
    private string CopyOutOfImages(string from, string to, bool overwrite)
    {
        if (_isPrivate?.Invoke() == true)
        {
            return FileText.CopyPrivatePicture;
        }

        var images = FilesFor(from);
        if (images.Resolve(from, forWrite: false, out string full) is var found && found != FileOutcome.Ok)
        {
            return FileText.Error(found, from, "copy");
        }

        if (Directory.Exists(full))
        {
            return FileText.CopyPictureFolder;
        }

        var read = images.ReadBytes(from, MaxImagesCopyBytes);
        if (read.Outcome != FileOutcome.Ok || read.Bytes is not { } bytes)
        {
            return FileText.Error(read.Outcome, from, "copy", read.Detail);
        }

        var written = Files.WriteBytes(to, bytes, overwrite);
        return FileText.Copied(new MoveResult(written.Outcome, full, written.Outcome == FileOutcome.Ok ? written.Relative : to, IsDirectory: false, Renamed: false, written.Detail)
        {
            Replaced = written.Replaced,
            AtDestination = written.Outcome != FileOutcome.Ok,
        });
    }
}
