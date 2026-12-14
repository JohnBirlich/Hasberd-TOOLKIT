using System.Windows;
using System.Windows.Media;

namespace LumaToolKit.Services;

public static class ThemeService
{
    public sealed record ThemePalette(
        string Name,
        string DisplayName,
        Color BgDeep, Color BgBase, Color BgShell,
        Color Surface, Color SurfaceElevated, Color SurfaceHover, Color SurfacePressed, Color InputBg,
        Color BorderSubtle, Color BorderDefault, Color BorderStrong,
        Color Purple, Color PurpleHover, Color PurplePressed, Color PurpleSoft, Color PurpleDim,
        Color Blue, Color BlueSoft, Color Cyan, Color CyanSoft, Color Teal,
        Color TextPrimary, Color TextSecondary, Color TextMuted, Color TextSubtle,
        Color NavHover, Color NavActive, Color NavIndicator,
        bool IsLight = false);

    public static readonly IReadOnlyList<ThemePalette> Palettes =
    [
        new ThemePalette("LumaDark", "Luma Dark (фиолетовый)",
            C("#0A0C12"), C("#0D1017"), C("#111520"),
            C("#161B28"), C("#1B2131"), C("#21283B"), C("#272F45"), C("#0F131D"),
            C("#1E2436"), C("#272F45"), C("#36415E"),
            C("#7C3AED"), C("#8B5CF6"), C("#6D28D9"), C("#A78BFA"), C("#247C3AED"),
            C("#3B82F6"), C("#60A5FA"), C("#06B6D4"), C("#22D3EE"), C("#14B8A6"),
            C("#F8FAFC"), C("#CBD5E1"), C("#94A3B8"), C("#64748B"),
            C("#188B5CF6"), C("#287C3AED"), C("#8B5CF6"),
            false),

        new ThemePalette("Midnight", "Midnight (синий)",
            C("#080C14"), C("#0B1120"), C("#0F172A"),
            C("#141C2E"), C("#19243A"), C("#1F2D47"), C("#263552"), C("#0C1322"),
            C("#1C2740"), C("#263552"), C("#34486B"),
            C("#3B82F6"), C("#60A5FA"), C("#2563EB"), C("#93C5FD"), C("#243B82F6"),
            C("#6366F1"), C("#818CF8"), C("#38BDF8"), C("#7DD3FC"), C("#2DD4BF"),
            C("#F8FAFC"), C("#CBD5E1"), C("#94A3B8"), C("#64748B"),
            C("#183B82F6"), C("#283B82F6"), C("#60A5FA"),
            false),

        new ThemePalette("Ocean", "Ocean (бирюзовый)",
            C("#071314"), C("#091A1C"), C("#0D2023"),
            C("#122A2D"), C("#163336"), C("#1C3F43"), C("#234B50"), C("#0A181A"),
            C("#1A363A"), C("#234B50"), C("#2F646B"),
            C("#14B8A6"), C("#2DD4BF"), C("#0D9488"), C("#5EEAD4"), C("#2414B8A6"),
            C("#06B6D4"), C("#22D3EE"), C("#22D3EE"), C("#67E8F9"), C("#34D399"),
            C("#F0FDFA"), C("#CCFBF1"), C("#99F6E4"), C("#5EEAD4"),
            C("#182DD4BF"), C("#282DD4BF"), C("#2DD4BF"),
            false),

        new ThemePalette("Forest", "Forest (зелёный)",
            C("#0A120D"), C("#0D1811"), C("#111F16"),
            C("#16281D"), C("#1B3224"), C("#21402D"), C("#284D36"), C("#0C1610"),
            C("#1D3528"), C("#284D36"), C("#35664A"),
            C("#10B981"), C("#34D399"), C("#059669"), C("#6EE7B7"), C("#2410B981"),
            C("#22C55E"), C("#4ADE80"), C("#2DD4BF"), C("#5EEAD4"), C("#84CC16"),
            C("#F0FDF4"), C("#D1FAE5"), C("#A7F3D0"), C("#6EE7B7"),
            C("#1834D399"), C("#2834D399"), C("#34D399"),
            false),

        new ThemePalette("Rose", "Rose (розовый)",
            C("#140A10"), C("#1A0D14"), C("#211119"),
            C("#2A1621"), C("#341C29"), C("#402333"), C("#4D2A3D"), C("#170C12"),
            C("#3A1F2F"), C("#4D2A3D"), C("#663A52"),
            C("#E11D48"), C("#F43F5E"), C("#BE123C"), C("#FB7185"), C("#24E11D48"),
            C("#EC4899"), C("#F472B6"), C("#F97316"), C("#FB923C"), C("#F59E0B"),
            C("#FFF1F2"), C("#FECDD3"), C("#FDA4AF"), C("#FB7185"),
            C("#18F43F5E"), C("#28F43F5E"), C("#F43F5E"),
            false),

        // macOS / iOS "Liquid Glass" inspired light theme
        new ThemePalette("MacOS", "macOS Liquid Glass (светлая)",
            C("#EEF1F6"), C("#F5F5F7"), C("#E9EDF3"),
            C("#FBFCFE"), C("#FFFFFF"), C("#F1F4F8"), C("#E7EBF1"), C("#F8FAFC"),
            C("#D7DDE6"), C("#C8D2DE"), C("#AEBACC"),
            C("#007AFF"), C("#2F8CFF"), C("#0066D6"), C("#4FA3FF"), C("#16007AFF"),
            C("#5AC8FA"), C("#7DD8FC"), C("#34AADC"), C("#64D2FF"), C("#30D158"),
            C("#1D1D1F"), C("#3C3C43"), C("#6E6E73"), C("#8E8E93"),
            C("#10007AFF"), C("#1A007AFF"), C("#007AFF"),
            true),

        // Cherry: deep red/crimson dark theme
        new ThemePalette("Cherry", "Cherry (вишнёвая)",
            C("#12080A"), C("#1A0C10"), C("#221015"),
            C("#2C151C"), C("#361A23"), C("#42202B"), C("#4E2734"), C("#180B0F"),
            C("#3D1C27"), C("#4E2734"), C("#6A3446"),
            C("#DC143C"), C("#F43F5E"), C("#BE123C"), C("#FB7185"), C("#24DC143C"),
            C("#FB7185"), C("#FDA4AF"), C("#F97316"), C("#FDBA74"), C("#FB7185"),
            C("#FFF5F6"), C("#FECDD3"), C("#FDA4AF"), C("#F87171"),
            C("#18DC143C"), C("#28DC143C"), C("#F43F5E"),
            false),
    ];

    public static IReadOnlyList<string> ThemeNames => Palettes.Select(p => p.Name).ToList();

    public static string GetDisplayName(string? name) =>
        Palettes.FirstOrDefault(p => p.Name == name)?.DisplayName ?? Palettes[0].DisplayName;

    public static void Apply(string? themeName)
    {
        var p = Palettes.FirstOrDefault(x => string.Equals(x.Name, themeName, StringComparison.OrdinalIgnoreCase))
                ?? Palettes[0];
        var r = Application.Current?.Resources;
        if (r is null) return;

        SetColor(r, "ColorBgDeep", p.BgDeep);
        SetColor(r, "ColorBgBase", p.BgBase);
        SetColor(r, "ColorBgShell", p.BgShell);
        SetColor(r, "ColorSurface", p.Surface);
        SetColor(r, "ColorSurfaceElevated", p.SurfaceElevated);
        SetColor(r, "ColorSurfaceHover", p.SurfaceHover);
        SetColor(r, "ColorSurfacePressed", p.SurfacePressed);
        SetColor(r, "ColorInputBg", p.InputBg);

        SetColor(r, "ColorBorderSubtle", p.BorderSubtle);
        SetColor(r, "ColorBorderDefault", p.BorderDefault);
        SetColor(r, "ColorBorderStrong", p.BorderStrong);

        SetColor(r, "ColorPurple", p.Purple);
        SetColor(r, "ColorPurpleHover", p.PurpleHover);
        SetColor(r, "ColorPurplePressed", p.PurplePressed);
        SetColor(r, "ColorPurpleSoft", p.PurpleSoft);
        SetColor(r, "ColorPurpleDim", p.PurpleDim);

        SetColor(r, "ColorBlue", p.Blue);
        SetColor(r, "ColorBlueSoft", p.BlueSoft);
        SetColor(r, "ColorCyan", p.Cyan);
        SetColor(r, "ColorCyanSoft", p.CyanSoft);
        SetColor(r, "ColorTeal", p.Teal);

        SetColor(r, "ColorTextPrimary", p.TextPrimary);
        SetColor(r, "ColorTextSecondary", p.TextSecondary);
        SetColor(r, "ColorTextMuted", p.TextMuted);
        SetColor(r, "ColorTextSubtle", p.TextSubtle);

        // Rebuild key brushes that depend on these colors
        SetBrush(r, "BrushBgDeep", p.BgDeep);
        SetBrush(r, "BrushBgBase", p.BgBase);
        SetBrush(r, "BrushBgShell", p.BgShell);
        // For the light "glass" theme, make surfaces translucent so the
        // acrylic/gradient backdrop reads through (liquid-glass feel).
        if (p.IsLight)
        {
            r["BrushSurface"] = new SolidColorBrush(Color.FromArgb(0xB8, p.Surface.R, p.Surface.G, p.Surface.B));
            r["BrushSurfaceElevated"] = new SolidColorBrush(Color.FromArgb(0xD8, p.SurfaceElevated.R, p.SurfaceElevated.G, p.SurfaceElevated.B));
            r["BrushSurfaceHover"] = new SolidColorBrush(Color.FromArgb(0xCC, p.SurfaceHover.R, p.SurfaceHover.G, p.SurfaceHover.B));
            r["BrushSurfacePressed"] = new SolidColorBrush(Color.FromArgb(0xD8, p.SurfacePressed.R, p.SurfacePressed.G, p.SurfacePressed.B));
            r["BrushInputBg"] = new SolidColorBrush(Color.FromArgb(0xC8, p.InputBg.R, p.InputBg.G, p.InputBg.B));
            r["BrushBgCard"] = new SolidColorBrush(Color.FromArgb(0xA8, p.Surface.R, p.Surface.G, p.Surface.B));
            r["BrushBgSurface"] = new SolidColorBrush(Color.FromArgb(0x9A, p.BgBase.R, p.BgBase.G, p.BgBase.B));
            r["BrushBgShell"] = new SolidColorBrush(Color.FromArgb(0x90, p.BgShell.R, p.BgShell.G, p.BgShell.B));
            r["BrushSidebarGlass"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0xA8, 0xF8, 0xFA, 0xFD), 0.0),
                    new GradientStop(Color.FromArgb(0x7A, 0xEA, 0xEF, 0xF7), 0.45),
                    new GradientStop(Color.FromArgb(0x96, 0xF4, 0xF7, 0xFB), 1.0)
                }, new Point(0, 0), new Point(0.15, 1));
            r["BrushWindowBackground"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x88, 0xF0, 0xF4, 0xFA), 0.0),
                    new GradientStop(Color.FromArgb(0x66, 0xF8, 0xFA, 0xFD), 0.45),
                    new GradientStop(Color.FromArgb(0x88, 0xEC, 0xF1, 0xF8), 1.0)
                }, new Point(0, 0), new Point(1, 1));
            // Glass highlight/border overlays for "liquid glass" feel
            r["BrushGlassHighlight"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 0.35),
                    new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1.0)
                }, new Point(0, 0), new Point(0, 1));
            r["BrushGlassBorder"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF), 0.5),
                    new GradientStop(Color.FromArgb(0x70, 0xC8, 0xD6, 0xE6), 1.0)
                }, new Point(0, 0), new Point(0, 1));
        }
        else
        {
            SetBrush(r, "BrushSurface", p.Surface);
            SetBrush(r, "BrushSurfaceElevated", p.SurfaceElevated);
            SetBrush(r, "BrushSurfaceHover", p.SurfaceHover);
            SetBrush(r, "BrushSurfacePressed", p.SurfacePressed);
            SetBrush(r, "BrushInputBg", p.InputBg);
            SetBrush(r, "BrushBgCard", p.Surface);
            SetBrush(r, "BrushBgSurface", p.BgBase);
            r["BrushBgShell"] = new SolidColorBrush(p.BgShell);
            r["BrushSidebarGlass"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(p.BgShell, 0.0),
                    new GradientStop(p.BgDeep, 1.0)
                }, new Point(0, 0), new Point(0, 1));
            r["BrushWindowBackground"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(p.BgDeep, 0.0),
                    new GradientStop(p.BgBase, 0.35),
                    new GradientStop(p.BgDeep, 1.0)
                }, new Point(0, 0), new Point(1, 1));
            r["BrushGlassHighlight"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1.0)
                }, new Point(0, 0), new Point(0, 1));
            r["BrushGlassBorder"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF), 1.0)
                }, new Point(0, 0), new Point(0, 1));
        }

        SetBrush(r, "BrushBorderSubtle", p.BorderSubtle);
        SetBrush(r, "BrushBorderDefault", p.BorderDefault);
        SetBrush(r, "BrushBorderStrong", p.BorderStrong);

        SetBrush(r, "BrushPurple", p.Purple);
        SetBrush(r, "BrushPurpleHover", p.PurpleHover);
        SetBrush(r, "BrushPurplePressed", p.PurplePressed);
        SetBrush(r, "BrushPurpleSoft", p.PurpleSoft);
        SetBrush(r, "BrushPurpleDim", p.PurpleDim);

        SetBrush(r, "BrushBlue", p.Blue);
        SetBrush(r, "BrushBlueSoft", p.BlueSoft);
        SetBrush(r, "BrushCyan", p.Cyan);
        SetBrush(r, "BrushCyanSoft", p.CyanSoft);
        SetBrush(r, "BrushTeal", p.Teal);

        SetBrush(r, "BrushTextPrimary", p.TextPrimary);
        SetBrush(r, "BrushTextSecondary", p.TextSecondary);
        SetBrush(r, "BrushTextMuted", p.TextMuted);
        SetBrush(r, "BrushTextSubtle", p.TextSubtle);

        // Gradients
        r["BrushAccentGradient"] = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(p.Purple, 0.0),
                new GradientStop(Blend(p.Purple, p.Blue, 0.5), 0.55),
                new GradientStop(p.Cyan, 1.0)
            }, new Point(0, 0), new Point(1, 0));

        r["BrushAccentVerticalGradient"] = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(p.PurpleSoft, 0.0),
                new GradientStop(p.Purple, 0.5),
                new GradientStop(p.Cyan, 1.0)
            }, new Point(0, 0), new Point(0, 1));

        r["BrushPrimaryButton"] = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(p.PurpleHover, 0.0),
                new GradientStop(p.Purple, 0.55),
                new GradientStop(p.PurplePressed, 1.0)
            }, new Point(0, 0), new Point(1, 1));

        r["BrushPrimaryButtonHover"] = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(p.PurpleSoft, 0.0),
                new GradientStop(p.PurpleHover, 0.55),
                new GradientStop(p.Purple, 1.0)
            }, new Point(0, 0), new Point(1, 1));

        r["BrushPrimaryButtonPressed"] = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(p.PurplePressed, 0.0),
                new GradientStop(Darken(p.PurplePressed, 0.15), 1.0)
            }, new Point(0, 0), new Point(1, 1));

        // Window/shell background: for light "glass" theme use a translucent airy gradient (liquid glass).
        r["BrushWindowBackground"] = p.IsLight
            ? new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x78, 0xEC, 0xF2, 0xFA), 0.0),
                    new GradientStop(Color.FromArgb(0x55, 0xF8, 0xFA, 0xFD), 0.45),
                    new GradientStop(Color.FromArgb(0x78, 0xE8, 0xEE, 0xF7), 1.0)
                }, new Point(0, 0), new Point(1, 1))
            : new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(p.BgDeep, 0.0),
                    new GradientStop(p.BgBase, 0.5),
                    new GradientStop(p.BgDeep, 1.0)
                }, new Point(0, 0), new Point(1, 1));

        r["BrushHeaderGlowLine"] = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0, p.Purple.R, p.Purple.G, p.Purple.B), 0.0),
                new GradientStop(Color.FromArgb(0xA0, p.Purple.R, p.Purple.G, p.Purple.B), 0.25),
                new GradientStop(Color.FromArgb(0xD0, p.PurpleSoft.R, p.PurpleSoft.G, p.PurpleSoft.B), 0.5),
                new GradientStop(Color.FromArgb(0x90, p.Cyan.R, p.Cyan.G, p.Cyan.B), 0.75),
                new GradientStop(Color.FromArgb(0, p.Cyan.R, p.Cyan.G, p.Cyan.B), 1.0)
            }, new Point(0, 0), new Point(1, 0));

        r["BrushTitleBarBackground"] = p.IsLight
            ? new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0xF2, 0xF7, 0xF9, 0xFC), 0.0),
                    new GradientStop(Color.FromArgb(0xEE, 0xEE, 0xF2, 0xF8), 1.0)
                }, new Point(0, 0), new Point(0, 1))
            : new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(p.BgDeep, 0.0),
                    new GradientStop(p.BgShell, 1.0)
                }, new Point(0, 0), new Point(0, 1));

        // update brushes
        r["BrushNavHover"] = new SolidColorBrush(p.NavHover);
        r["BrushNavActive"] = new SolidColorBrush(p.NavActive);
        r["BrushNavActiveIndicator"] = new SolidColorBrush(p.NavIndicator);
        r["BrushPrimaryButtonDisabled"] = new SolidColorBrush(p.IsLight ? Color.FromArgb(0xFF, 0xC8, 0xD6, 0xE5) : Color.FromArgb(0xFF, (byte)(p.PurplePressed.R/2), (byte)(p.PurplePressed.G/2), (byte)(Math.Min(255, p.PurplePressed.B/2+20))));

        r["BrushSelection"] = new SolidColorBrush(p.IsLight ? Color.FromArgb(0x22, p.Purple.R, p.Purple.G, p.Purple.B) : C("#C8402A68"));
        r["BrushSelectionHover"] = new SolidColorBrush(p.IsLight ? Color.FromArgb(0x18, p.Purple.R, p.Purple.G, p.Purple.B) : C("#A84C3578"));
        r["BrushSelectionBorder"] = new SolidColorBrush(p.Purple);
        r["BrushListRowHover"] = new SolidColorBrush(p.IsLight ? Color.FromArgb(0x10, 0x00, 0x00, 0x00) : C("#14FFFFFF"));
        r["BrushListRowSelected"] = new SolidColorBrush(p.IsLight ? Color.FromArgb(0x16, p.Purple.R, p.Purple.G, p.Purple.B) : C("#1E7C3AED"));

        // Badge/card shadows feel: soften for light theme via surface colors
        r["BrushBadgeBasicBg"] = new SolidColorBrush(p.IsLight ? Color.FromArgb(0x18, 0x00, 0x7A, 0xFF) : C("#243B82F6"));
        r["BrushBadgeBasicFg"] = new SolidColorBrush(p.IsLight ? C("#0062CC") : C("#60A5FA"));
        r["BrushBadgeAdvancedBg"] = new SolidColorBrush(p.IsLight ? Color.FromArgb(0x18, 0xAF, 0x52, 0xDE) : C("#24A855F7"));
        r["BrushBadgeAdvancedFg"] = new SolidColorBrush(p.IsLight ? C("#8E44AD") : C("#C084FC"));

        // Scrollbar/thumb (used by some styles)
        r["BrushScrollThumb"] = new SolidColorBrush(p.IsLight ? C("#B0BCCB") : C("#3A4560"));
        r["BrushScrollThumbHover"] = new SolidColorBrush(p.IsLight ? C("#8E9BB0") : C("#566380"));

        // Make the window itself feel more "glass" on light theme
        if (Application.Current?.MainWindow is Window w)
        {
            try
            {
                w.Background = (Brush)r["BrushWindowBackground"];
                LumaToolKit.Native.WindowBackdropHelper.Apply(w, p.IsLight);
            }
            catch { }
        }
    }

    private static void SetColor(ResourceDictionary r, string key, Color value) => r[key] = value;
    private static void SetBrush(ResourceDictionary r, string key, Color value) => r[key] = new SolidColorBrush(value);
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Color Blend(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t),
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t));

    private static Color Darken(Color c, double amount) => Color.FromArgb(c.A,
        (byte)(c.R * (1 - amount)), (byte)(c.G * (1 - amount)), (byte)(c.B * (1 - amount)));
}
