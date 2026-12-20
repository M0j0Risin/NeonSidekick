namespace NeonSidekick.Viewer;

/// <summary>
/// A favorites set handed to the viewer or the thumbnail browser (2026-11-29, the picture favorites plan's phase 4b): its category (null: every
/// favorite), the picture to hold on (null: the set's first) and, for the viewer, whether its slide show starts (<c>/favorites show</c>).
/// Quiet: the window comes to the front without the keyboard (2026-12-19, opened from the <c>/favorites</c> pane, which keeps it).
/// </summary>
public sealed record FavoriteSetOpen(string? Category, string? Select = null, bool Slides = false, bool Quiet = false);
