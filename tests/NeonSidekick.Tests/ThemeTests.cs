using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Tests;

public class ThemeTests
{
    /// <summary>
    /// No argument to a Theme helper that escapes it holds a <c>Markup.Escape</c> of its own (2026-12-07, review #71: a bracket then showed
    /// doubled, an IPv6 server URL as <c>[[::1]]</c>). A source scan: each call's own argument, walked to its matching parenthesis across lines
    /// and over string literals, since a line regex can't tell an escape outside the call (a ternary's other arm) from one inside it.
    /// </summary>
    [Fact]
    public void NoThemeMarkup_EscapesItsArgumentTwice()
    {
        var call = new System.Text.RegularExpressions.Regex(@"\b(DimMarkup|ColorMarkup|StyleMarkup|MarkedMarkup|AccentMarkup|GradientMarkup)\(");
        string src = Path.Combine(SearXNGBoundaryTests.RepoRoot(), "src", "NeonSidekick");
        var hits = new List<string>();
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            string text = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match m in call.Matches(text))
            {
                if (text[Math.Max(0, m.Index - 30)..m.Index].Contains("static string", StringComparison.Ordinal))
                {
                    continue;   // the helpers' own definitions
                }

                int i = m.Index + m.Length;
                int depth = 1;
                char quote = '\0';
                while (i < text.Length && depth > 0)
                {
                    char c = text[i];
                    if (quote != '\0')
                    {
                        if (c == '\\' && quote == '"')
                        {
                            i += 2;
                            continue;
                        }

                        if (c == quote)
                        {
                            quote = '\0';
                        }
                    }
                    else if (c is '"' or '\'')
                    {
                        quote = c;
                    }
                    else if (c == '(')
                    {
                        depth++;
                    }
                    else if (c == ')')
                    {
                        depth--;
                    }

                    i++;
                }

                if (text[(m.Index + m.Length)..Math.Max(m.Index + m.Length, i - 1)].Contains("Markup.Escape(", StringComparison.Ordinal))
                {
                    hits.Add(Path.GetRelativePath(src, file) + ":" + (text.AsSpan(0, m.Index).Count('\n') + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
        }

        Assert.Empty(hits);
    }

    [Fact]
    public void ToHex_RendersUppercaseSixDigitHex()
    {
        Assert.Equal("#FF2E97", Theme.ToHex(new Color(0xFF, 0x2E, 0x97)));
        Assert.Equal("#0B0416", Theme.ToHex(new Color(0x0B, 0x04, 0x16)));
    }

    /// <summary>
    /// The colour properties read the palette in force, role by role. Synthwave's hex values were pinned here until the themes became
    /// <c>assets/themes</c>' files (2026-10-05, the user's ask): the file is the source now, and editing it is the point.
    /// </summary>
    [Fact]
    public void Palette_TheRolesReadThePaletteInForce()
    {
        using var scope = new ThemeScope();
        var p = ShippedThemes.Synthwave;
        Assert.Equal(
            [p.Primary, p.Secondary, p.Tertiary, p.Deep, p.Highlight, p.Warm, p.Tint, p.Ink, p.Dim, p.Dimmer, p.Bg, p.PanelBg, p.Good, p.Bad, p.Warn],
            [Theme.Primary, Theme.Secondary, Theme.Tertiary, Theme.Deep, Theme.Highlight, Theme.Warm, Theme.Tint, Theme.Ink, Theme.Dim, Theme.Dimmer, Theme.Bg, Theme.PanelBg, Theme.Good, Theme.Bad, Theme.Warn]);
        Assert.Equal(Theme.Dimmer, Theme.Placeholder.Foreground);
        Assert.Equal(Theme.Deep, Theme.ToolbarOff.Background);   // the off switch's slab, the rule's colour (2026-10-11)
    }

    [Fact]
    public void GradientMarkup_StartsCyanAndEndsAmber()
    {
        string markup = Theme.GradientMarkup("ab");
        Assert.StartsWith("[#33E0FF]a[/]", markup);
        Assert.EndsWith("[#FFC832]b[/]", markup);
    }

    [Fact]
    public void GradientMarkup_EscapesMarkupCharacters()
    {
        string markup = Theme.GradientMarkup("[");
        Assert.Equal("[#33E0FF][[[/]", markup);
        Assert.NotNull(new Markup(markup)); // parses
    }

    [Fact]
    public void Rule_ProducesExactlyWidthGlyphs()
    {
        string markup = Theme.Rule(43);
        int glyphs = markup.Count(c => c == '─');
        Assert.Equal(43, glyphs);
        Assert.NotNull(new Markup(markup));
    }

    [Fact]
    public void Rule_ZeroWidthIsEmpty()
    {
        Assert.Equal(string.Empty, Theme.Rule(0));
    }

    /// <summary>Under five cells too (2026-10-29, the resize review: a rule at 2 cells drew 4), and a width not divisible by five keeps its remainder.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    public void Rule_IsExactlyItsWidth_AtSmallWidths(int width)
    {
        Assert.Equal(width, Theme.Rule(width).Count(c => c == '─'));
    }

    /// <summary>A width-made line measures what it draws there (2026-10-29, the resize review), so a container sizes it right.</summary>
    [Fact]
    public void WidthMarkup_MeasuresItsMarkupAtTheWidth()
    {
        using var console = new Spectre.Console.Testing.TestConsole();
        var options = Spectre.Console.Rendering.RenderOptions.Create(console, console.Profile.Capabilities);
        var measured = ((Spectre.Console.Rendering.IRenderable)new WidthMarkup(width => new string('x', width / 2))).Measure(options, 20);
        Assert.Equal(10, measured.Max);
    }

    [Fact]
    public void AccentMarkup_EscapesText()
    {
        string markup = Theme.AccentMarkup("a[b]");
        Assert.Equal("[#FF2E97 bold]a[[b]][/]", markup);
    }

    [Fact]
    public void SampleGradient_Endpoints()
    {
        Assert.Equal(Theme.Secondary, Theme.SampleGradient(0, Theme.GradientStops));
        Assert.Equal(Theme.Highlight, Theme.SampleGradient(1, Theme.GradientStops));
        Assert.Equal(Theme.Primary, Theme.SampleGradient(0.5, Theme.GradientStops));
    }

    // ── Themes (2026-09-23) ─────────────────────────────────────────────────

    [Fact]
    public void TheSuiteWearsSynthwave_TheAppStartsOnTheDefault()
    {
        using var scope = new ThemeScope();
        Assert.Same(ShippedThemes.Synthwave, Theme.Current);   // ModuleInit and ThemeScope: the renders the tests pin
        Assert.Equal("synthwave", ThemeLibrary.Default.Name);  // what Theme starts on in the app (2026-11-07)
        Assert.Equal(ShippedThemes.Synthwave.GradientStops, Theme.GradientStops);
    }

    [Fact]
    public void Use_SwapsEveryColourAndStyle_AndSynthwaveComesBack()
    {
        using var scope = new ThemeScope();
        Theme.Use(ShippedThemes.Netrunner);

        Assert.Same(ShippedThemes.Netrunner, Theme.Current);
        Assert.Equal("#00FF41", Theme.ToHex(Theme.Primary));
        Assert.Equal(ShippedThemes.Netrunner.Secondary, Theme.User.Foreground);
        Assert.Equal(ShippedThemes.Netrunner.Deep, Theme.PaneRule.Foreground);
        Assert.Equal(ShippedThemes.Netrunner.PanelBg, Theme.CodeString.Background);
        Assert.Equal(ShippedThemes.Netrunner.Highlight, Theme.CodeString.Foreground);
        Assert.Equal("[#00FF41 bold]x[/]", Theme.AccentMarkup("x"));
        Assert.StartsWith("[#0F6B2E]a[/]", Theme.GradientMarkup("ab"));

        Theme.Use(ShippedThemes.Synthwave);
        Assert.Equal("#FF2E97", Theme.ToHex(Theme.Primary));
        Assert.Equal(ShippedThemes.Synthwave.Secondary, Theme.User.Foreground);
    }

    [Fact]
    public void Noir_IsGreyscale_ButForTheRedOfFailures()
    {
        var noir = ShippedThemes.Noir;
        Color[] rest = [noir.Primary, noir.Secondary, noir.Tertiary, noir.Deep, noir.Highlight, noir.Warm, noir.Tint, noir.Ink, noir.Dim, noir.Dimmer, noir.Bg, noir.PanelBg, noir.Good, noir.Warn, .. noir.GradientStops];
        Assert.All(rest, c => Assert.True(c.R == c.G && c.G == c.B, $"{Theme.ToHex(c)} is not a gray"));
        Assert.True(noir.Bad.R > noir.Bad.G && noir.Bad.R > noir.Bad.B);   // the user's call: grey plus a muted red for errors
    }

    public static TheoryData<string> Palettes() => new(ShippedThemes.All.Select(p => p.Name));

    [Theory]
    [MemberData(nameof(Palettes))]
    public void EveryPalette_IsReadable_AndKeepsItsRolesApart(string name)
    {
        var p = ShippedThemes.All.Single(t => t.Name == name);
        Assert.Equal(name, name.ToLowerInvariant());
        Assert.NotEmpty(p.Description);
        Assert.InRange(p.GradientStops.Length, 2, ThemeFile.MaxGradientStops);   // five on the ten compiled ones until 2026-10-05; a file gives 2 to 16
        // WCAG contrast over the page and the lifted fill: body text comfortably, dim text legibly.
        Assert.True(Contrast(p.Ink, p.Bg) >= 7, $"{name}: ink on bg {Contrast(p.Ink, p.Bg):0.0}");
        Assert.True(Contrast(p.Ink, p.PanelBg) >= 7, $"{name}: ink on panel {Contrast(p.Ink, p.PanelBg):0.0}");
        Assert.True(Contrast(p.Dim, p.Bg) >= 3, $"{name}: dim on bg {Contrast(p.Dim, p.Bg):0.0}");
        Assert.True(Contrast(p.Dim, p.PanelBg) >= 3, $"{name}: dim on panel {Contrast(p.Dim, p.PanelBg):0.0}");
        Assert.True(Contrast(p.Bad, p.Bg) >= 3, $"{name}: bad on bg {Contrast(p.Bad, p.Bg):0.0}");
        Assert.True(Contrast(p.Good, p.Bg) >= 3, $"{name}: good on bg {Contrast(p.Good, p.Bg):0.0}");
        Assert.True(Contrast(p.Tint, p.Bg) >= 2.5, $"{name}: tint on bg {Contrast(p.Tint, p.Bg):0.0}");   // the cache meter's new prompt (2026-12-05; Good and Dim above)
        Assert.True(Contrast(p.Bg, p.Secondary) >= 4.5, $"{name}: the selection {Contrast(p.Bg, p.Secondary):0.0}");
        Assert.NotEqual(p.Good, p.Bad);
        Assert.NotEqual(p.Primary, p.Secondary);
        Assert.NotEqual(p.Bg, p.PanelBg);
    }

    // ── Style changes (2026-10-01, the user's themes) ───────────────────────

    [Fact]
    public void NoChanges_AnAliasIsItsSourcesStyle()
    {
        using var scope = new ThemeScope();
        Assert.Equal(Theme.AccentSecondary, Theme.User);
        Assert.Equal(Theme.AccentSecondary, Theme.SpinnerStyle);
        Assert.Equal(Theme.DimText, Theme.Hint);
        Assert.Equal(Theme.CodeKeyword, Theme.CodeTag);
        Assert.Equal(Theme.PaneRule, Theme.MarkdownRule);
    }

    [Fact]
    public void AChange_RestylesItsSlot_AndFlowsIntoItsAliases_ButNotIntoOneChangedItself()
    {
        using var scope = new ThemeScope();
        var green = new Color(0, 0xFF, 0);
        var red = new Color(0xFF, 0, 0);
        Theme.Use(ShippedThemes.Synthwave with
        {
            Name = "custom",
            Styles = new Dictionary<ThemeStyleSlot, StyleOverride>
            {
                [ThemeStyleSlot.AccentSecondary] = new(Foreground: green, Clear: Decoration.Bold),
                [ThemeStyleSlot.Spinner] = new(Foreground: red),
                [ThemeStyleSlot.CodeComment] = new(Background: red, Set: Decoration.Underline, Clear: Decoration.Italic),
            },
        });

        Assert.Equal(green, Theme.AccentSecondary.Foreground);
        Assert.Equal(Decoration.None, Theme.AccentSecondary.Decoration);
        Assert.Equal(green, Theme.User.Foreground);              // the alias follows its source
        Assert.Equal(ShippedThemes.Synthwave.Tertiary, Theme.MarkdownHeading.Foreground);   // H2 off the secondary since 2026-10-04 (the tertiary's)
        Assert.Equal(Theme.MarkdownBold, Theme.MarkdownHeading3);                         // H3 and below: the body ink, bold
        Assert.Equal(red, Theme.SpinnerStyle.Foreground);        // changed itself
        Assert.Equal(Decoration.None, Theme.SpinnerStyle.Decoration);   // over its source's final style
        Assert.Equal(ShippedThemes.Synthwave.Dim, Theme.CodeComment.Foreground);
        Assert.Equal(red, Theme.CodeComment.Background);
        Assert.Equal(Decoration.Underline, Theme.CodeComment.Decoration);
        Assert.Equal(ShippedThemes.Synthwave.Secondary, Theme.TableHeader.Foreground);   // no alias: untouched
        Assert.Equal(ShippedThemes.Synthwave.Secondary, Theme.Secondary);                // the palette colour stays
    }

    [Fact]
    public void Synthwave_StylesAreTheOriginalCompositions()
    {
        using var scope = new ThemeScope();
        var p = ShippedThemes.Synthwave;
        Assert.Equal(new Style(p.Primary, decoration: Decoration.Bold), Theme.Accent);
        Assert.Equal(new Style(p.Ink, p.PanelBg), Theme.MenuHighlight);
        Assert.Equal(new Style(p.Bg, p.Secondary), Theme.SelectedText);
        Assert.Equal(new Style(p.Dim, p.PanelBg, Decoration.Italic), Theme.ThinkingText);
        Assert.Equal(new Style(p.Tertiary, p.PanelBg, Decoration.Bold), Theme.CodeHeading);
        Assert.Equal(new Style(p.Dimmer), Theme.Placeholder);
    }

    /// <summary>The WCAG 2 contrast ratio of two colours, 1 to 21.</summary>
    internal static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    /// <summary>The pickers' preview (2026-10-02): a palette's styles as <see cref="Theme.Use"/> would give them, the one in force untouched.</summary>
    [Fact]
    public void StylesOf_IsWhatUseWouldGive_AndPutsNothingInForce()
    {
        using var scope = new ThemeScope();
        foreach (var palette in ShippedThemes.All)
        {
            var styles = Theme.StylesOf(palette);
            Assert.Same(ShippedThemes.Synthwave, Theme.Current);

            Theme.Use(palette);
            foreach (var slot in Enum.GetValues<ThemeStyleSlot>())
            {
                Assert.Equal(Theme.Of(slot), styles(slot));
            }

            Theme.Use(ShippedThemes.Synthwave);
        }
    }

    [Fact]
    public void GradientAndRule_OverAPalettesStops_AreTheFormsInForce()
    {
        using var scope = new ThemeScope();
        var other = ShippedThemes.All[1];
        string gradient = Theme.GradientMarkup("NEON", other.GradientStops);
        string rule = Theme.Rule(17, other.GradientStops);

        Theme.Use(other);

        Assert.Equal(Theme.GradientMarkup("NEON"), gradient);
        Assert.Equal(Theme.Rule(17), rule);
    }

    // ── Gradient rules (2026-11-01) ─────────────────────────────────────────

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(39)]
    [InlineData(120)]
    [InlineData(241)]
    public void RuleRuns_CoverEveryCellOnce_AndMergeEqualNeighbors(int width)
    {
        var runs = Theme.RuleRuns(width, ShippedThemes.Synthwave.GradientStops);
        Assert.Equal(width, runs.Sum(r => r.Text.Length));
        Assert.All(runs, r => Assert.True(r.Text.All(c => c == '─')));
        for (int i = 1; i < runs.Count; i++)
        {
            Assert.NotEqual(runs[i - 1].Color, runs[i].Color);
        }
    }

    [Fact]
    public void RuleRuns_APieceAtItsColumn_HasTheWholeLinesColorsThere()
    {
        var stops = ShippedThemes.Synthwave.GradientStops;
        Color[] whole = Cells(Theme.RuleRuns(120, stops));
        Color[] piece = Cells(Theme.RuleRuns(37, stops, startColumn: 50, fullWidth: 120));
        Assert.Equal(whole[50..87], piece);

        static Color[] Cells(IReadOnlyList<(string Text, Color Color)> runs) => [.. runs.SelectMany(r => Enumerable.Repeat(r.Color, r.Text.Length))];
    }

    [Fact]
    public void RuleRuns_ASmallWidth_IsOneCellARun_AndNothingAtZero()
    {
        Assert.Empty(Theme.RuleRuns(0, ShippedThemes.Synthwave.GradientStops));
        var runs = Theme.RuleRuns(2, [new Color(0, 0, 0), new Color(255, 255, 255)]);
        Assert.Equal(2, runs.Count);
    }

    [Fact]
    public void Rule_IsSmooth_MoreThanFiveColorsAtAFullWidth()
    {
        string markup = Theme.Rule(120);
        int colors = System.Text.RegularExpressions.Regex.Matches(markup, @"\[#[0-9A-F]{6}\]").Select(m => m.Value).Distinct().Count();
        Assert.True(colors > 5, $"{colors} colors");
        Assert.Equal(120, markup.Count(c => c == '─'));
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void QuietStops_ContrastWithThePageAsTheFlatRuleDoes(string name)
    {
        var p = ShippedThemes.All.Single(t => t.Name == name);
        var quiet = Theme.QuietStops(p);
        if (p.GradientStops.All(s => s.Equals(p.GradientStops[0])) || p.Styles?.ContainsKey(ThemeStyleSlot.PaneRule) == true)
        {
            Assert.Null(quiet);
            return;
        }

        Assert.NotNull(quiet);
        double target = Math.Max(ColorContrast.Contrast(p.Deep, p.Bg), Theme.QuietRuleFloor);
        Assert.All(quiet, c => Assert.InRange(ColorContrast.Contrast(c, p.Bg), target - 0.05, target + 0.05));
    }

    [Fact]
    public void QuietStops_ASolidTheme_OrItsOwnPaneRule_StaysFlat()
    {
        var solid = ShippedThemes.Synthwave with { Name = "solid", GradientStops = [Theme.Primary, Theme.Primary] };
        Assert.Null(Theme.QuietStops(solid));
        var own = ShippedThemes.Synthwave with
        {
            Name = "own",
            Styles = new Dictionary<ThemeStyleSlot, StyleOverride> { [ThemeStyleSlot.PaneRule] = new(Foreground: new Color(1, 2, 3)) },
        };
        Assert.Null(Theme.QuietStops(own));
        Assert.NotNull(Theme.QuietStops(ShippedThemes.Synthwave));
    }

    [Fact]
    public void UseRuleGradient_Off_MakesRuleStopsNull_AndOnGivesTheSameArray()
    {
        using var scope = new ThemeScope();
        Assert.Same(Theme.QuietGradient, Theme.RuleStops);
        Assert.NotNull(Theme.RuleStops);
        Theme.UseRuleGradient(false);
        Assert.Null(Theme.RuleStops);
        Assert.False(Theme.RuleGradientOn);
        Theme.UseRuleGradient(true);
        Assert.Same(Theme.QuietGradient, Theme.RuleStops);
    }
}
