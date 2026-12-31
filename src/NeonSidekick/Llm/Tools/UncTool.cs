using Microsoft.Extensions.AI;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Unc;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// What the UNC tools share (2026-09-30, the user's ask): the <see cref="UncAccess"/> door, the settings in force at each call,
/// and the optional <c>share</c> — a name from <c>unc.json</c>; left out, the share a full <c>path</c> lies in, else the only
/// share offered (several refused since 2026-10-09, the setting <c>UNC default share</c> gone). A read runs as the share's account and is abandoned on ESC; a change is refused unless
/// both keys allow it (<c>UNC writes</c> and the share's <c>readwrite</c>), runs to its end, and leaves an audit line. A file
/// operation's result is <see cref="FileText"/>'s, its root named for the share (<see cref="UncText.Scoped"/>).
/// </summary>
public abstract class UncTool : AIFunction
{
    public const string ShareArgument = "share";
    public const string PathArgument = FileTool.PathArgument;

    /// <summary>The <c>share</c> property every schema but <c>unc_shares</c>' carries.</summary>
    public const string ShareProperty = "\"share\": { \"type\": \"string\", \"description\": \"The share's name (unc_shares lists them); it may be left out only when there is one share, or when path is a full \\\\\\\\server\\\\share path or a folder under one.\" }";

    private readonly UncAccess _unc;
    private readonly Func<AppSettingsData> _effective;

    protected UncTool(UncAccess unc, Func<AppSettingsData> effective)
    {
        _unc = unc ?? throw new ArgumentNullException(nameof(unc));
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
    }

    protected UncAccess Unc => _unc;

    protected AppSettingsData Effective => _effective();

    /// <summary>The <c>share</c> argument, or null when blank.</summary>
    protected static string? ReadShare(AIFunctionArguments arguments) =>
        ToolArguments.ReadString(arguments, ShareArgument).Trim() is { Length: > 0 } text ? text : null;

    /// <summary>
    /// A read on the share the call means: <paramref name="describe"/> over the share's sandbox and the path as given, as the
    /// share's account, its result scoped to the share — or the refusal that kept it from running.
    /// </summary>
    protected Task<string> ReadAsync(string? share, string path, Func<WorkingDirectory, string, string> describe, CancellationToken cancellationToken) =>
        ReadAsync(share, path, (files, relative, target) => UncText.Scoped(() => describe(files, relative), target), cancellationToken);

    /// <summary>
    /// <see cref="ReadAsync(string?, string, Func{WorkingDirectory, string, string}, CancellationToken)"/> for a tool that words its own
    /// result (<c>unc_fetch</c>, whose other end is the working directory): <paramref name="describe"/> gets the share too, and its
    /// text is returned as it stands.
    /// </summary>
    protected async Task<string> ReadAsync(string? share, string path, Func<WorkingDirectory, string, UncNamedShare, string> describe, CancellationToken cancellationToken)
    {
        var target = Unc.Resolve(share, path, out string relative, out string? error, mention: true);
        if (target is null)
        {
            return error!;
        }

        var result = await Unc.RunAsync(target, write: false, files => describe(files, relative, target), cancellationToken).ConfigureAwait(false);
        return result.Error ?? result.Value!;
    }

    /// <summary>
    /// A change on the share the call means: refused unless <c>UNC writes</c> is on and the share is <c>readwrite</c>
    /// (<see cref="UncAccess.WriteRefusal"/>); else <paramref name="change"/> over the share's sandbox as the share's account, waited
    /// out, and on success an audit line naming <paramref name="action"/> and the path. The result scoped to the share.
    /// <paramref name="touch"/> is what it does to the path, for a share nested in this one (<see cref="UncAccess.NestedRefusal"/>, 2026-12-31).
    /// </summary>
    protected Task<string> WriteAsync(string? share, string path, string action, Func<WorkingDirectory, string, UncChange> change, CancellationToken cancellationToken, UncTouch touch = UncTouch.Write) =>
        WriteAsync(share, path, action, (files, relative, target) => UncText.Scoped(() => change(files, relative), target), cancellationToken, touch);

    /// <summary>
    /// <see cref="WriteAsync(string?, string, string, Func{WorkingDirectory, string, ValueTuple{string, bool}}, CancellationToken)"/> for a
    /// tool that words its own result (<c>unc_put</c>, whose other end is the working directory): <paramref name="change"/> gets the
    /// share too, and its text is returned as it stands. With <paramref name="mention"/> (2026-12-31, the user's ask: <c>unc_copy</c>'s source, which is only
    /// read) a path written as the user's mention of it is the file it means, and <paramref name="change"/> and the audit line name that one.
    /// </summary>
    protected async Task<string> WriteAsync(string? share, string path, string action, Func<WorkingDirectory, string, UncNamedShare, UncChange> change, CancellationToken cancellationToken,
        UncTouch touch = UncTouch.Write, string? to = null, bool mention = false)
    {
        var target = Unc.Resolve(share, path, out string relative, out string? error, mention);
        if (target is null)
        {
            return error!;
        }

        if (UncAccess.WriteRefusal(target, Effective.UncWrites) is { } refused)
        {
            return refused;
        }

        var result = await Unc.RunAsync(target, write: true, files =>
        {
            if (mention)
            {
                relative = files.Unmentioned(relative);
            }

            if (Unc.NestedRefusal(target, files, relative, touch) is { } nested)
            {
                return (nested, false);
            }

            try
            {
                return change(files, relative, target);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Thrown after it began: what changed is not known, so it is logged as partway (review J8). A cancel is not (2026-11-15, the
                // tool-arguments review's #17, #30): the edits check it last before the save, so nothing was written.
                UncAccess.Audit(target, action, relative, to, partial: true);
                throw;
            }
        }, cancellationToken).ConfigureAwait(false);
        if (result.Error is { } failed)
        {
            return failed;
        }

        if (result.Value.Done || result.Value.Partial)
        {
            UncAccess.Audit(target, action, relative, to, partial: !result.Value.Done);
        }

        return result.Value.Text;
    }
}

/// <summary>
/// What a change on a share did (2026-10-22, review J8): its answer, whether it was done, and whether a failure may have left part of it done
/// (a recursive delete, a copy or move that failed after it began) — each of the last two is an audit line. A <c>(text, done)</c> pair is one
/// that was done or did nothing.
/// </summary>
public readonly record struct UncChange(string Text, bool Done, bool Partial = false)
{
    public static implicit operator UncChange((string Text, bool Done) change) => new(change.Text, change.Done);
}
