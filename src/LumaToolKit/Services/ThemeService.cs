using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using LumaToolKit.Core.Services;
using Microsoft.Win32;

namespace LumaToolKit.Services;

public static class ThemeService
{
    private static string _currentThemeName = "LumaDark";
    private static ILoggerService? _logger;
    private static ResourceDictionary? _activeThemeResources;

    public static bool IsAutoSelected => string.Equals(Volatile.Read(ref _currentThemeName), "MacOSAuto", StringComparison.OrdinalIgnoreCase);

    public static void ConfigureLogger(ILoggerService? logger) => _logger = logger;

    /// <summary>Re-resolves the system appearance only when the persisted theme is still MacOSAuto.</summary>
    public static void RefreshAutoAppearance()
    {
        Application? app = Application.Current;
        if (app is null || app.Dispatcher.HasShutdownStarted || app.Dispatcher.HasShutdownFinished) return;

        void Refresh()
        {
            if (IsAutoSelected)
            {
                Apply(Volatile.Read(ref _currentThemeName));
            }
        }

        if (app.Dispatcher.CheckAccess()) Refresh();
        else
        {
            try { app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(Refresh)); }
            catch (InvalidOperationException ex) { _logger?.Warn("Theme", $"Не удалось обновить MacOSAuto через UI Dispatcher: {ex.Message}"); }
        }
    }

    // The original fields and resource keys remain stable for saved settings and existing XAML.
    public sealed record ThemePalette(
        string Name, string DisplayName,
        Color BgDeep, Color BgBase, Color BgShell,
        Color Surface, Color SurfaceElevated, Color SurfaceHover, Color SurfacePressed, Color InputBg,
        Color BorderSubtle, Color BorderDefault, Color BorderStrong,
        Color Purple, Color PurpleHover, Color PurplePressed, Color PurpleSoft, Color PurpleDim,
        Color Blue, Color BlueSoft, Color Cyan, Color CyanSoft, Color Teal,
        Color TextPrimary, Color TextSecondary, Color TextMuted, Color TextSubtle,
        Color NavHover, Color NavActive, Color NavIndicator,
        bool IsLight = false, bool IsMacOS = false, bool IsAuto = false);

    public static readonly IReadOnlyList<ThemePalette> Palettes =
    [
        new("LumaDark", "Luma Dark (фиолетовый)",
            C("#0A0C12"), C("#0D1017"), C("#111520"), C("#161B28"), C("#1B2131"), C("#21283B"), C("#272F45"), C("#0F131D"),
            C("#1E2436"), C("#272F45"), C("#36415E"), C("#7C3AED"), C("#8B5CF6"), C("#6D28D9"), C("#A78BFA"), C("#247C3AED"),
            C("#3B82F6"), C("#60A5FA"), C("#06B6D4"), C("#22D3EE"), C("#14B8A6"), C("#F8FAFC"), C("#CBD5E1"), C("#94A3B8"), C("#64748B"),
            C("#188B5CF6"), C("#287C3AED"), C("#8B5CF6")),
        new("Midnight", "Midnight (синий)",
            C("#080C14"), C("#0B1120"), C("#0F172A"), C("#141C2E"), C("#19243A"), C("#1F2D47"), C("#263552"), C("#0C1322"),
            C("#1C2740"), C("#263552"), C("#34486B"), C("#3B82F6"), C("#60A5FA"), C("#2563EB"), C("#93C5FD"), C("#243B82F6"),
            C("#6366F1"), C("#818CF8"), C("#38BDF8"), C("#7DD3FC"), C("#2DD4BF"), C("#F8FAFC"), C("#CBD5E1"), C("#94A3B8"), C("#64748B"),
            C("#183B82F6"), C("#283B82F6"), C("#60A5FA")),
        new("Ocean", "Ocean (бирюзовый)",
            C("#071314"), C("#091A1C"), C("#0D2023"), C("#122A2D"), C("#163336"), C("#1C3F43"), C("#234B50"), C("#0A181A"),
            C("#1A363A"), C("#234B50"), C("#2F646B"), C("#14B8A6"), C("#2DD4BF"), C("#0D9488"), C("#5EEAD4"), C("#2414B8A6"),
            C("#06B6D4"), C("#22D3EE"), C("#22D3EE"), C("#67E8F9"), C("#34D399"), C("#F0FDFA"), C("#CCFBF1"), C("#99F6E4"), C("#5EEAD4"),
            C("#182DD4BF"), C("#282DD4BF"), C("#2DD4BF")),
        new("Forest", "Forest (зелёный)",
            C("#0A120D"), C("#0D1811"), C("#111F16"), C("#16281D"), C("#1B3224"), C("#21402D"), C("#284D36"), C("#0C1610"),
            C("#1D3528"), C("#284D36"), C("#35664A"), C("#10B981"), C("#34D399"), C("#059669"), C("#6EE7B7"), C("#2410B981"),
            C("#22C55E"), C("#4ADE80"), C("#2DD4BF"), C("#5EEAD4"), C("#84CC16"), C("#F0FDF4"), C("#D1FAE5"), C("#A7F3D0"), C("#6EE7B7"),
            C("#1834D399"), C("#2834D399"), C("#34D399")),
        new("Rose", "Rose (розовый)",
            C("#140A10"), C("#1A0D14"), C("#211119"), C("#2A1621"), C("#341C29"), C("#402333"), C("#4D2A3D"), C("#170C12"),
            C("#3A1F2F"), C("#4D2A3D"), C("#663A52"), C("#E11D48"), C("#F43F5E"), C("#BE123C"), C("#FB7185"), C("#24E11D48"),
            C("#EC4899"), C("#F472B6"), C("#F97316"), C("#FB923C"), C("#F59E0B"), C("#FFF1F2"), C("#FECDD3"), C("#FDA4AF"), C("#FB7185"),
            C("#18F43F5E"), C("#28F43F5E"), C("#F43F5E")),
        // Stable legacy key: MacOS always means the light appearance.
        new("MacOS", "macOS Liquid Glass (светлая)",
            C("#EEF1F6"), C("#F5F5F7"), C("#EBEDF0"), C("#FFFFFF"), C("#F8F9FB"), C("#F1F3F6"), C("#E6E8EC"), C("#FFFFFF"),
            C("#E4E5E9"), C("#D2D2D7"), C("#A8A9AE"), C("#007AFF"), C("#006BE6"), C("#005AC1"), C("#4DA3FF"), C("#1A007AFF"),
            C("#0A84FF"), C("#5AC8FA"), C("#34AADC"), C("#64D2FF"), C("#34C759"), C("#1D1D1F"), C("#515154"), C("#86868B"), C("#6E6E73"),
            C("#10007AFF"), C("#1A007AFF"), C("#007AFF"), true, true),
        new("MacOSAuto", "macOS Liquid Glass (системная)",
            C("#EEF1F6"), C("#F5F5F7"), C("#EBEDF0"), C("#FFFFFF"), C("#F8F9FB"), C("#F1F3F6"), C("#E6E8EC"), C("#FFFFFF"),
            C("#E4E5E9"), C("#D2D2D7"), C("#A8A9AE"), C("#007AFF"), C("#006BE6"), C("#005AC1"), C("#4DA3FF"), C("#1A007AFF"),
            C("#0A84FF"), C("#5AC8FA"), C("#34AADC"), C("#64D2FF"), C("#34C759"), C("#1D1D1F"), C("#515154"), C("#86868B"), C("#6E6E73"),
            C("#10007AFF"), C("#1A007AFF"), C("#007AFF"), true, true, true),
        new("MacOSDark", "macOS Liquid Glass (тёмная)",
            C("#17181B"), C("#1C1D21"), C("#24262B"), C("#292B30"), C("#32353B"), C("#3A3D44"), C("#42464E"), C("#202226"),
            C("#373A40"), C("#454950"), C("#5A5F68"), C("#0A84FF"), C("#409CFF"), C("#0068D6"), C("#72B7FF"), C("#260A84FF"),
            C("#64D2FF"), C("#8BE0FF"), C("#5AC8FA"), C("#8BE0FF"), C("#30D158"), C("#F5F5F7"), C("#D1D1D6"), C("#A1A1A6"), C("#86868B"),
            C("#240A84FF"), C("#380A84FF"), C("#0A84FF"), false, true),
        new("Cherry", "Cherry (вишнёвая)",
            C("#12080A"), C("#1A0C10"), C("#221015"), C("#2C151C"), C("#361A23"), C("#42202B"), C("#4E2734"), C("#180B0F"),
            C("#3D1C27"), C("#4E2734"), C("#6A3446"), C("#DC143C"), C("#F43F5E"), C("#BE123C"), C("#FB7185"), C("#24DC143C"),
            C("#FB7185"), C("#FDA4AF"), C("#F97316"), C("#FDBA74"), C("#FB7185"), C("#FFF5F6"), C("#FECDD3"), C("#FDA4AF"), C("#F87171"),
            C("#18DC143C"), C("#28DC143C"), C("#F43F5E"))
    ];

    public static IReadOnlyList<string> ThemeNames => Palettes.Select(p => p.Name).ToList();

    public static string GetDisplayName(string? name) =>
        Palettes.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.DisplayName
        ?? Palettes[0].DisplayName;

    public static void Apply(string? themeName)
    {
        ThemePalette selected = Palettes.FirstOrDefault(p => string.Equals(p.Name, themeName, StringComparison.OrdinalIgnoreCase)) ?? Palettes[0];
        Volatile.Write(ref _currentThemeName, selected.Name);
        bool autoAppearanceIsDark = false;
        if (selected.IsAuto && !TryGetSystemDarkAppearance(out autoAppearanceIsDark))
        {
            autoAppearanceIsDark = false; // Safe, explicit light fallback; keep the selected key as MacOSAuto.
        }
        ThemePalette p = selected.IsAuto
            ? Palettes.First(x => x.Name == (autoAppearanceIsDark ? "MacOSDark" : "MacOS"))
            : selected;
        if (SystemParameters.HighContrast)
        {
            Color windowColor = SystemColors.WindowColor;
            Color text = SystemColors.WindowTextColor;
            Color control = SystemColors.ControlColor;
            Color controlText = SystemColors.ControlTextColor;
            Color highlight = SystemColors.HighlightColor;
            p = p with
            {
                BgDeep = windowColor, BgBase = windowColor, BgShell = control,
                Surface = control, SurfaceElevated = control, SurfaceHover = highlight, SurfacePressed = highlight, InputBg = windowColor,
                BorderSubtle = controlText, BorderDefault = controlText, BorderStrong = text,
                Purple = highlight, PurpleHover = highlight, PurplePressed = highlight, PurpleSoft = highlight, PurpleDim = WithAlpha(highlight, 0x40),
                Blue = highlight, BlueSoft = highlight, Cyan = highlight, CyanSoft = highlight, Teal = highlight,
                TextPrimary = text, TextSecondary = controlText, TextMuted = controlText, TextSubtle = controlText,
                NavHover = WithAlpha(highlight, 0x30), NavActive = WithAlpha(highlight, 0x50), NavIndicator = highlight, IsLight = true
            };
        }
        ThemeAppearanceState.SetMacOSTheme(p.IsMacOS);
        Application? app = Application.Current;
        if (app is null) return;
        ResourceDictionary applicationResources = app.Resources;
        // Build the complete palette off-tree, then replace one merged dictionary. Updating
        // over a hundred Application.Resources entries one by one causes repeated WPF
        // DynamicResource invalidation and makes theme changes appear to hang.
        var resources = new ResourceDictionary();

        bool reduceTransparency = SystemParameters.HighContrast || !IsTransparencyEnabled();
        resources["IsMacOSTheme"] = p.IsMacOS;
        resources["IsMacOSDarkTheme"] = p.IsMacOS && !p.IsLight;

        SetColor(resources, "ColorBgDeep", p.BgDeep); SetColor(resources, "ColorBgBase", p.BgBase); SetColor(resources, "ColorBgShell", p.BgShell);
        SetColor(resources, "ColorSurface", p.Surface); SetColor(resources, "ColorSurfaceElevated", p.SurfaceElevated);
        SetColor(resources, "ColorSurfaceHover", p.SurfaceHover); SetColor(resources, "ColorSurfacePressed", p.SurfacePressed); SetColor(resources, "ColorInputBg", p.InputBg);
        SetColor(resources, "ColorBorderSubtle", p.BorderSubtle); SetColor(resources, "ColorBorderDefault", p.BorderDefault); SetColor(resources, "ColorBorderStrong", p.BorderStrong);
        SetColor(resources, "ColorPurple", p.Purple); SetColor(resources, "ColorPurpleHover", p.PurpleHover); SetColor(resources, "ColorPurplePressed", p.PurplePressed);
        SetColor(resources, "ColorPurpleSoft", p.PurpleSoft); SetColor(resources, "ColorPurpleDim", p.PurpleDim);
        SetColor(resources, "ColorBlue", p.Blue); SetColor(resources, "ColorBlueSoft", p.BlueSoft); SetColor(resources, "ColorCyan", p.Cyan);
        SetColor(resources, "ColorCyanSoft", p.CyanSoft); SetColor(resources, "ColorTeal", p.Teal);
        SetColor(resources, "ColorTextPrimary", p.TextPrimary); SetColor(resources, "ColorTextSecondary", p.TextSecondary);
        SetColor(resources, "ColorTextMuted", p.TextMuted); SetColor(resources, "ColorTextSubtle", p.TextSubtle);

        Color glassBgBase = p.IsMacOS && !reduceTransparency ? WithAlpha(p.BgBase, 0xD8) : p.BgBase;
        Color glassBgShell = p.IsMacOS && !reduceTransparency ? WithAlpha(p.BgShell, 0xD8) : p.BgShell;
        Color glassSurface = p.IsMacOS && !reduceTransparency ? WithAlpha(p.Surface, 0xE4) : p.Surface;
        Color glassSurfaceElevated = p.IsMacOS && !reduceTransparency ? WithAlpha(p.SurfaceElevated, 0xEC) : p.SurfaceElevated;
        SetBrush(resources, "BrushBgDeep", p.BgDeep); SetBrush(resources, "BrushBgBase", glassBgBase); SetBrush(resources, "BrushBgShell", glassBgShell);
        SetBrush(resources, "BrushSurface", glassSurface); SetBrush(resources, "BrushSurfaceElevated", glassSurfaceElevated);
        SetBrush(resources, "BrushSurfaceHover", p.IsMacOS && !reduceTransparency ? WithAlpha(p.SurfaceHover, 0xEC) : p.SurfaceHover);
        SetBrush(resources, "BrushSurfacePressed", p.IsMacOS && !reduceTransparency ? WithAlpha(p.SurfacePressed, 0xF4) : p.SurfacePressed);
        SetBrush(resources, "BrushInputBg", p.IsMacOS && !reduceTransparency ? WithAlpha(p.InputBg, 0xF0) : p.InputBg);
        SetBrush(resources, "BrushBgCard", glassSurface); SetBrush(resources, "BrushBgSurface", glassBgBase);
        SetBrush(resources, "BrushBorderSubtle", p.BorderSubtle); SetBrush(resources, "BrushBorderDefault", p.BorderDefault); SetBrush(resources, "BrushBorderStrong", p.BorderStrong);
        SetBrush(resources, "BrushPurple", p.Purple); SetBrush(resources, "BrushPurpleHover", p.PurpleHover); SetBrush(resources, "BrushPurplePressed", p.PurplePressed);
        SetBrush(resources, "BrushPurpleSoft", p.PurpleSoft); SetBrush(resources, "BrushPurpleDim", p.PurpleDim);
        SetBrush(resources, "BrushBlue", p.Blue); SetBrush(resources, "BrushBlueSoft", p.BlueSoft); SetBrush(resources, "BrushCyan", p.Cyan);
        SetBrush(resources, "BrushCyanSoft", p.CyanSoft); SetBrush(resources, "BrushTeal", p.Teal);
        SetBrush(resources, "BrushTextPrimary", p.TextPrimary); SetBrush(resources, "BrushTextSecondary", p.TextSecondary);
        SetBrush(resources, "BrushTextMuted", p.TextMuted); SetBrush(resources, "BrushTextSubtle", p.TextSubtle);
        SetBrush(resources, "BrushSuccess", p.IsMacOS ? C("#30D158") : C("#10B981"));
        SetBrush(resources, "BrushWarning", p.IsMacOS ? C("#FF9F0A") : C("#F59E0B"));
        SetBrush(resources, "BrushDanger", p.IsMacOS ? C("#FF453A") : C("#EF4444"));
        SetBrush(resources, "BrushDangerSoft", p.IsMacOS ? C("#FF6961") : C("#F87171"));
        SetBrush(resources, "BrushSuccessDim", WithAlpha(p.IsMacOS ? C("#34C759") : C("#10B981"), 0x22));
        SetBrush(resources, "BrushWarningDim", WithAlpha(p.IsMacOS ? C("#FF9F0A") : C("#F59E0B"), 0x24));
        SetBrush(resources, "BrushDangerDim", WithAlpha(p.IsMacOS ? C("#FF453A") : C("#EF4444"), 0x24));

        // New semantic tokens are aliases over the stable palette model; legacy resources remain intact.
        SetBrush(resources, "BrushContentBackground", glassBgBase);
        SetBrush(resources, "BrushSidebarBackground", glassBgShell);
        SetBrush(resources, "BrushToolbarBackground", glassBgShell);
        SetBrush(resources, "BrushDialogBackground", p.IsMacOS ? glassSurfaceElevated : p.BgShell);
        SetBrush(resources, "BrushOverlayBackground", Color.FromArgb(0x70, 0, 0, 0));
        SetBrush(resources, "BrushSurfacePrimary", glassSurface);
        SetBrush(resources, "BrushSurfaceSecondary", glassSurfaceElevated);
        SetBrush(resources, "BrushSurfaceSelected", p.NavActive);
        SetBrush(resources, "BrushSurfaceDisabled", p.InputBg);
        SetBrush(resources, "BrushSurfaceGlass", WithAlpha(p.BgShell, p.IsMacOS && !reduceTransparency ? (byte)0xD8 : (byte)255));
        SetBrush(resources, "BrushSurfaceGlassElevated", WithAlpha(p.SurfaceElevated, p.IsMacOS && !reduceTransparency ? (byte)0xEC : (byte)255));
        SetBrush(resources, "BrushBorderFocused", p.Purple); SetBrush(resources, "BrushBorderSeparator", p.BorderSubtle); SetBrush(resources, "BrushBorderSelected", p.Purple);
        SetBrush(resources, "BrushTextPlaceholder", p.TextMuted); SetBrush(resources, "BrushTextDisabled", p.TextSubtle); SetBrush(resources, "BrushTextOnAccent", SystemParameters.HighContrast ? SystemColors.HighlightTextColor : Colors.White);
        SetBrush(resources, "BrushAccentPrimary", p.Purple); SetBrush(resources, "BrushAccentHover", p.PurpleHover); SetBrush(resources, "BrushAccentPressed", p.PurplePressed);
        SetBrush(resources, "BrushAccentSoft", p.PurpleSoft); SetBrush(resources, "BrushAccentDisabled", p.BorderStrong); SetBrush(resources, "BrushAccentBorder", p.Purple);
        SetBrush(resources, "BrushInformation", p.Blue);
        SetBrush(resources, "BrushAccent", p.PurpleSoft);
        SetBrush(resources, "BrushBorderFocus", p.Purple);
        SetBrush(resources, "BrushSurfaceAlt", glassSurfaceElevated);
        SetBrush(resources, "BrushBlueDim", WithAlpha(p.Blue, 0x24));
        SetBrush(resources, "BrushCyanDim", WithAlpha(p.Cyan, 0x22));
        SetBrush(resources, "BrushNeutralDim", WithAlpha(p.TextMuted, 0x22));

        SetBrushResource(resources, "BrushWindowBackground", p.IsMacOS
            ? new SolidColorBrush(WithAlpha(p.BgBase, reduceTransparency ? (byte)255 : (byte)0xD8))
            : new LinearGradientBrush(new GradientStopCollection { new(p.BgDeep, 0), new(p.BgBase, 0.5), new(p.BgDeep, 1) }, new Point(0, 0), new Point(1, 1)));
        SetBrushResource(resources, "BrushSidebarGlass", p.IsMacOS
            ? new SolidColorBrush(WithAlpha(p.BgShell, reduceTransparency ? (byte)255 : (byte)0xD8))
            : new LinearGradientBrush(new GradientStopCollection { new(p.BgShell, 0), new(p.BgDeep, 1) }, new Point(0, 0), new Point(0, 1)));
        SetBrushResource(resources, "BrushTitleBarBackground", p.IsMacOS
            ? new SolidColorBrush(WithAlpha(p.BgShell, reduceTransparency ? (byte)255 : (byte)0xE0))
            : new LinearGradientBrush(new GradientStopCollection { new(p.BgDeep, 0), new(p.BgShell, 1) }, new Point(0, 0), new Point(0, 1)));
        SetBrushResource(resources, "BrushGlassHighlight", GlassHighlight(p, reduceTransparency));
        SetBrushResource(resources, "BrushGlassBorder", new SolidColorBrush(WithAlpha(p.BorderDefault, p.IsMacOS && !reduceTransparency ? (byte)0x90 : (byte)255)));
        SetBrushResource(resources, "BrushHeaderGlowLine", p.IsMacOS
            ? new SolidColorBrush(Colors.Transparent)
            : new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb(0, p.Purple.R, p.Purple.G, p.Purple.B), 0), new(p.PurpleSoft, 0.5), new(Color.FromArgb(0, p.Cyan.R, p.Cyan.G, p.Cyan.B), 1) }, new Point(0, 0), new Point(1, 0)));
        SetBrushResource(resources, "BrushOverviewHero", p.IsMacOS
            ? new SolidColorBrush(glassSurfaceElevated)
            : new LinearGradientBrush(new GradientStopCollection { new(C("#1E1B36"), 0), new(C("#14192A"), 0.55), new(C("#101E2B"), 1) }, new Point(0, 0), new Point(1, 1)));
        SetBrushResource(resources, "BrushCardBackground", p.IsMacOS
            ? new SolidColorBrush(glassSurface)
            : new LinearGradientBrush(new GradientStopCollection { new(p.Surface, 0), new(p.BgShell, 1) }, new Point(0, 0), new Point(0, 1)));
        SetBrushResource(resources, "BrushCardBackgroundHover", p.IsMacOS
            ? new SolidColorBrush(WithAlpha(p.SurfaceHover, reduceTransparency ? (byte)255 : (byte)0xF0))
            : new LinearGradientBrush(new GradientStopCollection { new(p.SurfaceHover, 0), new(p.Surface, 1) }, new Point(0, 0), new Point(0, 1)));
        SetBrushResource(resources, "BrushCardMissingBackground", p.IsMacOS
            ? new SolidColorBrush(Blend(p.Surface, p.IsLight ? C("#FFEBE9") : C("#4B2427"), 0.18))
            : new LinearGradientBrush(new GradientStopCollection { new(C("#1E1721"), 0), new(C("#16121A"), 1) }, new Point(0, 0), new Point(0, 1)));

        SetBrush(resources, "BrushNavHover", p.NavHover); SetBrush(resources, "BrushNavActive", p.NavActive); SetBrush(resources, "BrushNavActiveIndicator", p.NavIndicator);
        SetBrushResource(resources, "BrushPrimaryButton", p.IsMacOS
            ? new SolidColorBrush(p.Purple)
            : new LinearGradientBrush(new GradientStopCollection { new(p.PurpleHover, 0), new(p.Purple, 0.55), new(p.PurplePressed, 1) }, new Point(0, 0), new Point(1, 1)));
        SetBrushResource(resources, "BrushPrimaryButtonHover", p.IsMacOS
            ? new SolidColorBrush(p.PurpleHover)
            : new LinearGradientBrush(new GradientStopCollection { new(p.PurpleSoft, 0), new(p.PurpleHover, 0.55), new(p.Purple, 1) }, new Point(0, 0), new Point(1, 1)));
        SetBrushResource(resources, "BrushPrimaryButtonPressed", p.IsMacOS
            ? new SolidColorBrush(p.PurplePressed)
            : new LinearGradientBrush(new GradientStopCollection { new(p.PurplePressed, 0), new(Darken(p.PurplePressed, 0.15), 1) }, new Point(0, 0), new Point(1, 1)));
        SetBrush(resources, "BrushPrimaryButtonDisabled", p.BorderStrong);
        SetBrush(resources, "BrushSelection", WithAlpha(p.Purple, p.IsLight ? (byte)0x22 : (byte)0xC8));
        SetBrush(resources, "BrushSelectionHover", WithAlpha(p.Purple, p.IsLight ? (byte)0x18 : (byte)0xA8));
        SetBrush(resources, "BrushSelectionBorder", p.Purple);
        SetBrush(resources, "BrushListRowHover", WithAlpha(p.TextPrimary, p.IsLight ? (byte)0x10 : (byte)0x14));
        SetBrush(resources, "BrushListRowSelected", WithAlpha(p.Purple, p.IsLight ? (byte)0x16 : (byte)0x28));
        SetBrush(resources, "BrushBadgeBasicBg", WithAlpha(p.Blue, 0x24)); SetBrush(resources, "BrushBadgeBasicFg", p.BlueSoft);
        SetBrush(resources, "BrushBadgeAdvancedBg", WithAlpha(p.Purple, 0x24)); SetBrush(resources, "BrushBadgeAdvancedFg", p.PurpleSoft);
        SetBrush(resources, "BrushScrollThumb", p.IsLight ? C("#B0BCCB") : C("#3A4560"));
        SetBrush(resources, "BrushScrollThumbHover", p.IsLight ? C("#8E9BB0") : C("#566380"));

        SetBrushResource(resources, "BrushAccentGradient", new LinearGradientBrush(new GradientStopCollection { new(p.Purple, 0), new(Blend(p.Purple, p.Blue, 0.5), 0.55), new(p.Cyan, 1) }, new Point(0, 0), new Point(1, 0)));
        SetBrushResource(resources, "BrushAccentVerticalGradient", new LinearGradientBrush(new GradientStopCollection { new(p.PurpleSoft, 0), new(p.Purple, 0.5), new(p.Cyan, 1) }, new Point(0, 0), new Point(0, 1)));

        InstallThemeResources(applicationResources, resources);
        if (app.MainWindow is Window window)
        {
            window.Background = (Brush)resources["BrushWindowBackground"];
            bool backdropActive = false;
            if (p.IsMacOS)
            {
                backdropActive = LumaToolKit.Native.WindowBackdropHelper.Apply(window, !reduceTransparency, !p.IsLight);
                // A known opaque WPF fallback is used on Windows 10, older Windows 11,
                // High Contrast, disabled transparency, and all DWM failures.
                if (!backdropActive)
                {
                    SetBrushResource(resources, "BrushWindowBackground", new SolidColorBrush(p.BgBase));
                    SetBrushResource(resources, "BrushSidebarGlass", new SolidColorBrush(p.BgShell));
                    SetBrushResource(resources, "BrushTitleBarBackground", new SolidColorBrush(p.BgShell));
                    window.Background = (Brush)resources["BrushWindowBackground"];
                }
            }
            else
            {
                // Explicitly clear any macOS-specific DWM backdrop on theme changes.
                LumaToolKit.Native.WindowBackdropHelper.Apply(window, enableGlass: false, darkMode: true);
                LumaToolKit.Native.WindowDwmHelper.ApplyModernDarkFrame(window);
            }
            resources["SystemBackdropActive"] = backdropActive;
        }
    }

    private static LinearGradientBrush GlassHighlight(ThemePalette p, bool reduceTransparency) =>
        new(new GradientStopCollection
        {
            new(WithAlpha(p.IsLight ? Colors.White : C("#FFFFFF"), p.IsMacOS && !reduceTransparency ? (byte)0x50 : (byte)0), 0),
            new(WithAlpha(p.IsLight ? Colors.White : C("#FFFFFF"), 0), 1)
        }, new Point(0, 0), new Point(0, 1));

    private static bool TryGetSystemDarkAppearance(out bool isDark)
    {
        isDark = false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", writable: false);
            object? rawValue = key?.GetValue("AppsUseLightTheme");
            if (rawValue is null)
            {
                _logger?.Warn("Theme", "MacOSAuto: AppsUseLightTheme недоступен; применён светлый fallback, выбор MacOSAuto сохранён.");
                return false;
            }

            int lightThemeValue = Convert.ToInt32(rawValue, System.Globalization.CultureInfo.InvariantCulture);
            isDark = lightThemeValue == 0;
            return true;
        }
        catch (Exception ex)
        {
            _logger?.Error("Theme", "MacOSAuto: не удалось прочитать AppsUseLightTheme; применён светлый fallback, выбор MacOSAuto сохранён.", ex);
            return false;
        }
    }

    private static bool IsTransparencyEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("EnableTransparency") is not int value || value != 0;
        }
        catch { return true; }
    }

    private static void InstallThemeResources(ResourceDictionary applicationResources, ResourceDictionary replacement)
    {
        var dictionaries = applicationResources.MergedDictionaries;
        if (_activeThemeResources is not null)
        {
            int existingIndex = dictionaries.IndexOf(_activeThemeResources);
            if (existingIndex >= 0)
            {
                dictionaries[existingIndex] = replacement;
                _activeThemeResources = replacement;
                return;
            }
        }

        dictionaries.Add(replacement);
        _activeThemeResources = replacement;
    }

    private static void SetColor(ResourceDictionary resources, string key, Color value) => resources[key] = value;

    private static void SetBrush(ResourceDictionary resources, string key, Color value)
    {
        var brush = new SolidColorBrush(value);
        if (brush.CanFreeze) brush.Freeze();
        resources[key] = brush;
    }

    private static void SetBrushResource(ResourceDictionary resources, string key, Brush brush)
    {
        if (brush.CanFreeze) brush.Freeze();
        resources[key] = brush;
    }
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);
    private static Color Blend(Color a, Color b, double t) => Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    private static Color Darken(Color color, double amount) => Color.FromArgb(color.A, (byte)(color.R * (1 - amount)), (byte)(color.G * (1 - amount)), (byte)(color.B * (1 - amount)));
}
