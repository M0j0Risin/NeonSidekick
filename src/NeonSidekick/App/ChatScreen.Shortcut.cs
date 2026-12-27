using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using NeonSidekick.Shortcuts;
using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── /shortcut (2026-10-07) ────────────────────────────────────────────────

internal sealed partial class ChatScreen
{
    /// <summary>
    /// Writes <c>/shortcut</c>'s desktop shortcut (<see cref="WindowsShortcutWriter"/>, <see cref="MacShortcutWriter"/> since 2026-10-08,
    /// a fake in tests); null elsewhere.
    /// </summary>
    private readonly IShortcutWriter? _shortcutWriter;

    /// <summary>
    /// <c>/shortcut [profile] [--log]</c> (2026-10-07, the user's ask): a desktop shortcut that starts this exe on the loaded profile,
    /// or the one named (as the profile list spells it), and with <c>--log</c> a stamped log beside the exe
    /// (<see cref="DesktopShortcut"/> decides the name, the command line and the folder it starts in). One already there is
    /// replaced and the notice says so. A temporary profile is allowed: <c>--profile</c> opens one. Each start opens <c>neon</c>
    /// unless something names another (2026-10-16), so a shortcut is how a profile is opened from the desktop. On a Mac (2026-10-08) a <c>.command</c> file in the same place, with the same command line; elsewhere, an error.
    /// </summary>
    private void HandleShortcut(string args)
    {
        if (_shortcutWriter is not { } writer)
        {
            _transcript.Error(ShortcutText.NotHere);
            return;
        }

        if (!DesktopShortcut.TryParse(args, out var request))
        {
            _transcript.Error(ShortcutText.Usage);
            return;
        }

        string profile = _settings.ProfileName;
        if (request.Profile is { } typed)
        {
            if (Profiles.Resolve(_settings.StorageDirectory, typed) is not { } found)
            {
                _transcript.Error(ProfileMissingError(typed));
                return;
            }

            profile = found;
        }

        if (writer.Executable is not { } exe)
        {
            _transcript.Error(ShortcutText.NoOwnExecutable);
            return;
        }

        var spec = DesktopShortcut.For(exe, writer.DesktopFolder, profile, request.Log, writer.Kind);
        bool replaced = File.Exists(spec.LinkPath);
        try
        {
            writer.Write(spec);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _transcript.Error(ShortcutText.WriteFailed(spec.LinkPath, ex.Message));
            return;
        }

        DiagnosticLog.Info(ShortcutText.Category, ShortcutText.LogLine(spec));
        _transcript.Notice(ShortcutText.Made(spec.LinkPath, spec.Arguments, replaced));
    }

    /// <summary>
    /// The offer of the desktop shortcut (2026-10-09, the user's ask; per profile since 2026-10-16, the user's call): while the
    /// loaded profile's <see cref="AppSettingsData.ShortcutOffered"/> is unset, one pane asks No / Yes / Yes, with a log (the user's pick: one
    /// pane, three rows), and a yes is <c>/shortcut</c> or <c>/shortcut --log</c> through <see cref="HandleShortcut"/>, its
    /// notice and errors as typed. Any answer marks the offer made, ESC and a pane closed off it too (the user's pick: asked once).
    /// Run as the screen opens, before the LLM's connect (the user's call the same day: first, not behind the server picker or
    /// the Connect page), and after every profile switch at the same place (<see cref="AfterProfileSwitchAsync"/>), so each
    /// profile is asked once, as it is first opened. Not asked — and not
    /// marked, so a later start asks — without a writer or the exe's path, without menus (a redirected console: a typed
    /// fallback would take the user's first line), or on a temporary profile (a shortcut to scratch is the wrong first offer). A shortcut already on
    /// the desktop for the loaded profile marks it unasked.
    /// </summary>
    private async Task OfferShortcutAsync(CancellationToken cancellationToken)
    {
        if (_settings.ShortcutOffered
            || _shortcutWriter is not { Executable: { } exe } writer
            || !_menu.CanShowMenus()
            || Profiles.IsTemporary(_settings.ProfileName))
        {
            return;
        }

        string linkPath = DesktopShortcut.For(exe, writer.DesktopFolder, _settings.ProfileName, log: false, writer.Kind).LinkPath;
        if (File.Exists(linkPath))
        {
            DiagnosticLog.Info(ShortcutText.Category, ShortcutText.OfferAlreadyThere(linkPath));
            await _settings.MarkShortcutOfferedAsync().ConfigureAwait(false);
            return;
        }

        var page = new MenuPage(Spectre.Console.Markup.Escape(ShortcutText.OfferQuestion(_settings.ProfileName)), ShortcutText.OfferRows.Select(Spectre.Console.Markup.Escape).ToList(), ShortcutText.OfferKeys)
        {
            Hotkeys = ShortcutText.OfferHotkeys,
            Question = true,
        };
        int? picked = await _menu.ChooseAsync(page, cancellationToken).ConfigureAwait(false);
        await _settings.MarkShortcutOfferedAsync().ConfigureAwait(false);
        switch (picked)
        {
            case 1:
                HandleShortcut("");
                break;
            case 2:
                HandleShortcut(DesktopShortcut.LogSwitch);
                break;
            default:
                _transcript.Notice(ShortcutText.OfferDeclined);
                break;
        }
    }

    /// <summary>
    /// <c>/shortcut</c>'s argument list: every profile (the loaded one marked) and <c>--log</c>; after a profile, <c>--log</c>;
    /// after <c>--log</c>, the profiles. Nothing once both are typed.
    /// </summary>
    internal static IReadOnlyList<CompletionItem> ShortcutItems(string argText, IReadOnlyList<string> profiles, string? loaded)
    {
        CompletionItem Profile(string prefix, string name) =>
            new(prefix + name, Profiles.NameEquals(name, loaded) ? ShortcutText.LoadedProfileNote : ShortcutText.ProfileNote);

        var log = new CompletionItem(DesktopShortcut.LogSwitch, ShortcutText.LogNote);
        int space = argText.IndexOf(' ', StringComparison.Ordinal);
        if (space < 0)
        {
            return MentionCompleter.Matches([.. profiles.Select(name => Profile("", name)), log], argText);
        }

        string first = argText[..space];
        if (string.Equals(first, DesktopShortcut.LogSwitch, StringComparison.OrdinalIgnoreCase))
        {
            return MentionCompleter.Matches(profiles.Select(name => Profile(first + " ", name)).ToList(), argText);
        }

        return MentionCompleter.Matches([new(first + " " + DesktopShortcut.LogSwitch, ShortcutText.LogNote)], argText);
    }
}
