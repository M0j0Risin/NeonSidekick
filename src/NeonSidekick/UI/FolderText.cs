using NeonSidekick.Files;
using Spectre.Console;

namespace NeonSidekick.UI;

/// <summary>
/// The <c>/cwd browse</c> pane's words (<see cref="FolderPane"/>, 2026-09-21), and since 2026-12-05 the 🌳 Tree and 💎 Vault panes' (<c>/tree</c>
/// and <c>/vault</c>; <c>/browse</c> merged into <c>/tree</c>, the user's ask), pinned by <c>FolderPaneTests</c>.
/// </summary>
public static class FolderText
{
    /// <summary>The folder (2026-09-29, the user's ask): ahead of <see cref="Title"/> and the toolbar checklist's working-directory row (<see cref="App.ToolbarItems.Glyph"/>). Two cells. Not <c>Glyph</c>: that is a node's.</summary>
    public const string FolderGlyph = "📂";

    /// <summary>The strip's label: the folder and the word since 2026-09-29 (the user's ask; the word alone before).</summary>
    public const string Title = FolderGlyph + " Folders";

    /// <summary>The one button on the strip, drawn as a dim tab: every node closed, the cursor on its root.</summary>
    public const string CollapseAllButton = "⊟ collapse all";

    /// <summary>The key that is the button.</summary>
    public const char CollapseAllKey = '-';

    /// <summary>The hint row under the pane.</summary>
    public const string Hint = "Enter = choose · Space = expand/collapse · - = collapse all · Esc = back";

    /// <summary>A node with subfolders to show, or not yet read.</summary>
    public const string CollapsedGlyph = "▸";

    /// <summary>A node whose subfolders are listed under it.</summary>
    public const string ExpandedGlyph = "▾";

    /// <summary>A node known to have nothing under it, or one the source could not read.</summary>
    public const string LeafGlyph = "·";

    /// <summary>A file, in <c>/tree</c>'s tree (2026-10-09, <c>/browse</c>'s until 2026-12-05): the open bullet, one cell, apart from an empty folder's dot.</summary>
    public const string FileGlyph = "◦";

    /// <summary>
    /// <c>/tree</c>'s glyph (2026-12-05, the user's pick: 📁 is the File tools item, <c>/cwd browse</c>'s and Sessions' already; 🌳 is unused
    /// and needs no VS16).
    /// </summary>
    public const string TreeGlyph = "🌳";

    /// <summary><c>/tree</c>'s strip label (2026-12-05; <c>/browse</c>'s "📂 Browse" until then). Pinned.</summary>
    public const string TreeTitle = TreeGlyph + " Tree";

    /// <summary><c>/vault</c>'s strip label (2026-12-05): the Obsidian tools' glyph, one source.</summary>
    public const string VaultTitle = App.ChatScreen.ObsidianToolGlyph + " Vault";

    /// <summary>The second strip button (2026-12-05, 🌳 and 💎): every folder opened, up to <c>File › Tree max entries</c>.</summary>
    public const string ExpandAllButton = "⊞ expand all";

    /// <summary>The key that is <see cref="ExpandAllButton"/>.</summary>
    public const char ExpandAllKey = '+';

    /// <summary>🌳's third button (2026-12-05, the user's pick): the row as an <c>@</c> mention on the input line. Alt+M is its key.</summary>
    public const string MentionButton = "@ mention";

    /// <summary>🌳 Tree's hint (2026-12-05, the user's pick; Del = delete added 2026-12-08, review #94, 86 cells). Pinned.</summary>
    public const string TreeHint = "Enter = open · Space = expand · +/- = all · Alt+M = mention · Del = delete · Esc = back";

    /// <summary>💎 Vault's hint: <see cref="TreeHint"/> without the mention. Pinned.</summary>
    public const string VaultHint = "Enter = open · Space = expand · +/- = all · Del = delete · Esc = back";

    /// <summary>Alt+M or @ on the tree's root row (2026-12-06, review #50): the root has no name to mention. Pinned.</summary>
    public const string RootNoMention = "The top folder has no name to mention; pick a file or folder under it.";

    /// <summary>The path row's note when ⊞ left folders closed to stay under the cap (a folder is read whole, hence "about"). Pinned.</summary>
    public static string ExpandStoppedNote(int cap) =>
        "(stopped at about " + cap.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " entries: File › Tree max entries)";

    /// <summary>Between a file row's name and its size, at least.</summary>
    public const int SizeGap = 2;

    /// <summary>Ahead of the <see cref="ProfileLabel"/> shortcut's label: the house.</summary>
    public const string ShortcutGlyph = "⌂";

    /// <summary>
    /// Ahead of the <see cref="ImagesLabel"/> shortcut's label (2026-09-24, the splash shortcut's until 2026-10-10): the framed
    /// square, a picture frame — the user's pick over ✦ ❖ ☼. One cell, like the house; an emoji (🖼) is two and would
    /// push the label off the house's column.
    /// </summary>
    public const string ImagesGlyph = "▣";

    /// <summary>The profile's own <c>files</c> folder's label at the top of the tree (later on 2026-09-21, the user's word).</summary>
    public const string ProfileLabel = "profile";

    /// <summary>
    /// The profile's <c>images</c> folder's label, the row under <see cref="ProfileLabel"/> (2026-10-10, the user's call: the
    /// splash folder moved under it as <c>splash_images</c>, so the shortcut names the folder holding every picture folder;
    /// <c>splash</c> on the splash folder itself from 2026-09-24).
    /// </summary>
    public const string ImagesLabel = "images";

    /// <summary>Each depth's indent, ahead of the glyph.</summary>
    public const int IndentCells = 2;

    /// <summary>The transcript's line when the pane closes with nothing picked.</summary>
    public const string KeptNotice = App.NoticeGlyphs.Folder + "Working directory kept.";   // the folder since 2026-09-22

    /// <summary>The transcript's line for <c>/cwd browse</c> with no pane to open (a redirected console).</summary>
    public const string NeedsPaneNotice = "/cwd browse needs the interactive screen.";

    /// <summary>The <c>/cwd</c> completion's note on the browse word.</summary>
    public const string BrowseNote = "pick a folder on the screen";

    /// <summary>The status line after an expand the source refused.</summary>
    public static string DeniedNotice(string path) => "Cannot read " + path + ".";

    /// <summary>The glyph for <paramref name="node"/> as it stands.</summary>
    public static string Glyph(FolderNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.IsFile ? FileGlyph : node.IsLeaf ? LeafGlyph : node.Expanded ? ExpandedGlyph : CollapsedGlyph;
    }

    /// <summary>
    /// A row's markup past the pointer: the depth's indent, the glyph, a space, the name (the
    /// shortcut's own glyph and a space ahead of a shortcut's label) — escaped, dim for a denied node. The
    /// pointer and the highlight are the menu's (<see cref="MenuPane.RowMarkup"/>).
    /// </summary>
    public static string RowMarkup(FolderNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        string text = new string(' ', node.Depth * IndentCells) + Glyph(node) + " " + (node.ShortcutGlyph is { } mark ? mark + " " : "") + node.Name;
        // DimMarkup escapes for itself.
        return node.Denied ? Theme.DimMarkup(text) : Markup.Escape(text);
    }

    /// <summary>
    /// <see cref="RowMarkup(FolderNode)"/> with a file's size (2026-12-05, <c>File › Tree show sizes</c>): dim and right-aligned in
    /// <paramref name="cells"/> (the row past the pointer), the name cut first when the row is narrow. A folder, or a file with no size kept,
    /// is the plain row.
    /// </summary>
    public static string RowMarkup(FolderNode node, bool showSizes, int cells)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!showSizes || !node.IsFile || node.Size is not { } bytes)
        {
            return RowMarkup(node);
        }

        string size = FileText.Size(bytes);
        string head = new string(' ', node.Depth * IndentCells) + Glyph(node) + " " + node.Name;
        int room = cells - TextCells.Width(size) - SizeGap;
        if (room < 4)
        {
            return RowMarkup(node);   // no room for both: the name alone, as the fitted row cuts it
        }

        if (TextCells.Width(head) > room)
        {
            head = TextCells.Cut(head, room - 1) + "…";
        }

        int pad = Math.Max(SizeGap, cells - TextCells.Width(head) - TextCells.Width(size));
        return Markup.Escape(head + new string(' ', pad)) + Theme.DimMarkup(size);
    }

    /// <summary>The first column past the glyph and its space on a row at <paramref name="depth"/>: a click before it toggles the node, one on it or after moves the cursor.</summary>
    public static int NameColumn(int depth) => MenuPane.NoPointer.Length + depth * IndentCells + 2;

    /// <summary>The row under the strip: the highlighted node's full path, dim — what Enter chooses.</summary>
    public static string PathMarkup(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Theme.DimMarkup(path);
    }
}
