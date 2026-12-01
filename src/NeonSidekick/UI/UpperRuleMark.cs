namespace NeonSidekick.UI;

/// <summary>
/// A mark on the upper rule a double-click acts on (2026-12-01, the user's ask): 🕶️ clears the private conversation as <c>/clear</c> does, 🫧
/// switches <c>Shell isolation</c> off. The values are pinned: each mark's double-click pair key is <c>-700_000 - mark</c>
/// (<see cref="InputLine.UpperRuleMarkPairKey"/>, a band of its own).
/// </summary>
public enum UpperRuleMark
{
    /// <summary>🕶️, <see cref="ScreenPane.PrivateGlyph"/>: the private conversation.</summary>
    Private = 1,

    /// <summary>🫧, <see cref="ScreenPane.IsolationGlyph"/>: shell isolation.</summary>
    Isolated = 2,
}
