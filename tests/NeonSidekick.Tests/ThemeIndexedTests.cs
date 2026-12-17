using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The diff slabs on a 256-color terminal (2026-12-16, the Mac pass: Terminal.app drew a removed and an added line on greys, the same one in
/// six themes): <see cref="Theme.Indexed"/>.
/// </summary>
public sealed class ThemeIndexedTests : IDisposable
{
    private readonly ThemeScope _scope = new();

    public void Dispose() => _scope.Dispose();

    /// <summary>What the console writes for a ground on 256 colors: its index.</summary>
    private static string Index(Color ground)
    {
        var console = new TestConsole().Colors(ColorSystem.EightBit).EmitAnsiSequences();
        console.Write(new Text("x", new Style(background: ground)));
        string output = console.Output;
        int at = output.IndexOf("48;5;", StringComparison.Ordinal);
        Assert.True(at >= 0, output);
        return output[(at + 5)..output.IndexOf('m', at)];
    }

    [Fact]
    public void EveryTheme_TellsItsTwoSlabsApart_AndReadsOnThem()
    {
        Theme.Indexed = true;
        var problems = new List<string>();
        foreach (var palette in ThemeLibrary.All)
        {
            var styles = Theme.StylesBuilt(palette);
            var added = styles(ThemeStyleSlot.DiffAdded).Background;
            var removed = styles(ThemeStyleSlot.DiffRemoved).Background;
            string plus = Index(added), minus = Index(removed), ground = Index(palette.Bg);
            if (plus == minus || plus == ground || minus == ground)
            {
                problems.Add($"{palette.Name}: + {plus}, - {minus}, ground {ground}");
            }

            foreach (var (name, slab) in new[] { ("+", added), ("-", removed) })
            {
                if (ColorContrast.Contrast(palette.Ink, slab) is var ratio && ratio < ThemeChecks.TextTarget)
                {
                    problems.Add(FormattableString.Invariant($"{palette.Name}: ink on {name} {Theme.ToHex(slab)} {ratio:0.0}"));
                }

                foreach (var (_, slot) in Theme.CodeSlots)
                {
                    if (Theme.OnSlab(styles(slot), new Style(palette.Ink, slab)).Foreground is var ink && ink != Color.Default && ColorContrast.Contrast(ink, slab) is var code && code < ThemeChecks.CodeTarget)
                    {
                        problems.Add(FormattableString.Invariant($"{palette.Name}: {slot} on {name} {Theme.ToHex(slab)} {code:0.0}"));
                    }
                }
            }
        }

        Assert.True(problems.Count == 0, problems.Count + "\n" + string.Join('\n', problems));
    }

    [Fact]
    public void Indexed_ChangesTheStylesInForce_AndBack()
    {
        var full = Theme.DiffAdded.Background;
        Theme.Indexed = true;
        Assert.NotEqual(full, Theme.DiffAdded.Background);
        Assert.Equal(Theme.IndexedSlab(Theme.Current.Bg, Theme.Current.Good, Theme.Current.Ink), Theme.DiffAdded.Background);
        Theme.Indexed = false;
        Assert.Equal(full, Theme.DiffAdded.Background);
    }

    /// <summary>A code color too faint on the stronger slab gives way to the ink there; on true color every one keeps its own.</summary>
    [Fact]
    public void OnSlab_AFaintColor_TakesTheInk_OnlyWhenIndexed()
    {
        var slab = new Style(Color.White, new Color(0, 95, 0));
        var faint = new Style(new Color(200, 0, 0), decoration: Decoration.Italic);
        var clear = new Style(new Color(255, 230, 120));
        Assert.Equal(faint.Foreground, Theme.OnSlab(faint, slab).Foreground);
        Theme.Indexed = true;
        Assert.Equal(new Style(Color.White, slab.Background, Decoration.Italic), Theme.OnSlab(faint, slab));
        Assert.Equal(clear.Foreground, Theme.OnSlab(clear, slab).Foreground);
        Assert.Equal(Color.Default, Theme.OnSlab(new Style(), slab).Foreground);
    }

    /// <summary>The strongest channel leads, and a grey has none, so it keeps the true-color slab.</summary>
    [Fact]
    public void IndexedSlab_IsACubeEntry_OfTheHue()
    {
        Assert.Equal(new Color(0, 95, 0), Theme.IndexedSlab(new Color(10, 10, 14), new Color(60, 220, 130), Color.White));
        Assert.Equal(new Color(95, 0, 0), Theme.IndexedSlab(new Color(10, 10, 14), new Color(255, 70, 90), Color.White));
        Assert.Equal(Theme.Mix(Color.Black, new Color(128, 128, 128), Theme.DiffSlabShare), Theme.IndexedSlab(Color.Black, new Color(128, 128, 128), Color.White));
    }
}
