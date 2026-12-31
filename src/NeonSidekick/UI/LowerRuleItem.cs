namespace NeonSidekick.UI;

/// <summary>
/// What an item on the lower rule stands for (2026-11-23, the user's ask: the jobs group). The values are pinned: each kind's double-click
/// pair key is <c>-600_000 - kind</c> (<see cref="InputLine.LowerRulePairKey"/>, a band of its own since 2026-11-24, the last-7 review's #18).
/// </summary>
public enum LowerRuleKind
{
    /// <summary>
    /// The running processes' count, <c>⚡ n</c> (<c>▶ n</c> until 2026-11-24, <c>⚡n</c> until 2026-11-27): <c>/process</c>. Dropped beside another
    /// item, after the queued count and before the pictures' timer; alone it is cut, never dropped (2026-11-27, the last-3 review's #42: the
    /// doc said never dropped).
    /// </summary>
    Processes = 1,

    /// <summary>The update's marker, <c>📦 0.5.9 at quit</c> (<c>⠋ 📦 0.6.0 42%</c> while it downloads or checks, 2026-11-30): <c>/update</c>. Dropped first.</summary>
    Update = 2,

    /// <summary>The loop under way: 🔁 a Ralph loop, 🔎 a code audit, ⟳ a <c>/loop</c>; a double-click ends it after the pass in progress.</summary>
    Loop = 3,

    /// <summary>
    /// The downloads running, <c>⠋ 📥 42%</c> (the spinner left of the glyph since 2026-11-30), <c>+n</c> for more than one (2026-12-07): a double-click
    /// opens <c>/downloads</c> (it canceled the embedded download until 2026-12-07).
    /// </summary>
    Download = 4,

    /// <summary>
    /// ComfyUI pictures under way, <c>🖼️  00:38</c> / <c>🖼️  2 · 00:38</c> (🎨 for a rework; <c>🖼️ 2</c> at the right until 2026-11-27): pinned left,
    /// before the queued count. A double-click cancels them.
    /// </summary>
    Pictures = 5,

    /// <summary>The MCP servers connecting behind the line, <c>⠋ 🔌 1/3</c> (the status bar's until 2026-11-25; the spinner since 2026-11-30): a double-click cancels the wave.</summary>
    Mcp = 6,

    /// <summary>Voice input setting up, <c>⠋ 🎙️ 42%</c> (the status bar's until 2026-11-25; the spinner since 2026-11-30): a double-click cancels it.</summary>
    Voice = 7,

    /// <summary>Speech output setting up, <c>⠋ 🔈</c> (the status bar's until 2026-11-25; the spinner since 2026-11-30): a double-click cancels it.</summary>
    Speech = 8,

    /// <summary>A reflection running, <c>⠋ 🧠</c> (the status bar's until 2026-11-25; the spinner since 2026-11-30), the brain alone while its ask waits: a double-click cancels it, as Ctrl+L does.</summary>
    Learning = 9,

    /// <summary>A botchat's extra embedded servers idle, <c>🧟</c> (the status bar's until 2026-11-25): a double-click is <c>/botchat --kill</c>.</summary>
    Extras = 10,

    /// <summary>The camera held open (live view or watch), <c>📷</c> (the status bar's until 2026-11-25): a double-click is <c>/camera off</c>. Never dropped.</summary>
    Camera = 11,

    /// <summary>
    /// The messages waiting to be sent, <c>⏳ 2 queued</c> (📤 until 2026-12-30; the status bar's until 2026-11-26, the user's ask): pinned at the rule's left end, the
    /// jobs at its right. A double-click is <c>/queue</c>.
    /// </summary>
    Queued = 12,

    /// <summary>
    /// The pinned favorites set (2026-11-29, the picture favorites plan, gap review G20), <c>📌 pets 12</c>: dropped before the camera (rank 1).
    /// A double-click unpins it (<c>/favorites unpin</c>; 2026-11-30, the user's ask: it opened the pane until then), after a reply if one runs.
    /// </summary>
    Pinned = 13,

    /// <summary>
    /// The timers and stopwatches running, <c>⏰ pasta 07:12 · ⏱️ watch 27:50</c> (the Status bar's until 2026-11-29, the user's ask), ➤ before a
    /// timer that sends a prompt: pinned left after the queued count, dropped last of all and only beside another item. A double-click at the
    /// idle line asks, then cancels them all; under a reply it does nothing.
    /// </summary>
    Timers = 14,

    /// <summary>
    /// An isolated shell start setting up its container, <c>⠋ 🫧</c> (2026-11-30, the shell sandboxing plan): a first grant on a large folder, or a
    /// wait on another copy. After the pictures' timer, before the queued count; a double-click does nothing (the command's own Esc cancels it).
    /// </summary>
    Isolation = 15,

    /// <summary>
    /// The embedded model's first-prompt warm-up, <c>⠋ 🫖</c> (2026-12-02, the startup-hangs plan): after the setups, dropped with speech's
    /// (rank 3). A double-click cancels it; the first message then reads the whole prompt.
    /// </summary>
    Warmup = 16,

    /// <summary>
    /// The fixed seed sent with every request, <c>🌱 313</c> (2026-12-30, the user's idea), between the pin and the processes' count. It stands as long as the
    /// seed does and only reminds, so a narrow window drops it before anything else. A double-click opens <c>/sampling</c> on the seed's row.
    /// </summary>
    Seed = 17,

    /// <summary>
    /// The last minute before the embedded model's idle unload, <c>💤 00:57</c> (2026-12-30, the user's ask), between the camera and the pin; dropped with the
    /// pin's rank, before it. A double-click keeps the model loaded: the full minutes start again.
    /// </summary>
    IdleUnload = 18,
}

/// <summary>One item on the lower rule (2026-11-23): its kind and its text, drawn whole or not at all (<see cref="ScreenPane.LowerRuleFit"/>).</summary>
public readonly record struct LowerRuleItem(LowerRuleKind Kind, string Text);
