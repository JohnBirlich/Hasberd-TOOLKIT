# macOS Liquid Glass — audit and implementation status

**Baseline audited:** branch `arena/1ca6f440-hasberd-toolkit`, commit `dce3f25` (v3.0.0 source baseline).

**Scope:** visual resources, WPF composition, theme switching, macOS-specific DWM integration, and all XAML under `src/LumaToolKit`.

## Audit findings before this pass

- There was only one macOS palette (`MacOS`); there was no independent dark macOS palette or system-appearance option.
- `ThemeService` treated every `IsLight` surface as glass. Cards, fields, and the working area therefore inherited alpha values, contrary to the requested separation of chrome from content.
- The backdrop helper did not gate Acrylic on Windows 11 build 22621 and ignored DWM HRESULTs. `MainWindow` also forced the backdrop only for the exact `MacOS` key, so dark/automatic variants could not be handled correctly.
- A scan of all 27 XAML files found many literal colors in pages and dialogs. Several were theme-specific dark values in `OverviewPage`, `InstallCenterPage`, `LogsDialog`, and other views.
- Custom-control styles used an empty focus visual, removing visible keyboard focus. Several dialogs still declare `WindowStyle="SingleBorderWindow"`.
- Categories already appeared in the main sidebar without an Expander. Existing app-card commands and MVVM bindings are preserved in this pass; the app-card view-model/data shape was not changed.

## Implemented in this pass

- Added `MacOSDark` as a separate graphite palette and `MacOSAuto`, which reads Windows `AppsUseLightTheme` when the theme is applied. The persisted `MacOS` identifier remains the light theme.
- Added semantic brush aliases and a typography/metrics scale while retaining legacy resource keys. Theme updates now refresh semantic roles and the common cards' surfaces.
- Restricted macOS transparency to window/chrome/sidebar glass resources. App cards, fields, and other content surfaces use solid palette surfaces. The overview hero now switches to a calm surface in either macOS appearance.
- Added a compact, macOS-only titlebar presentation with three **functional** window buttons; the green action toggles normal/maximized state. Existing Windows caption buttons and brand layout remain visible for other themes. USB status remains interactive and visually quieter for macOS. Sidebar settings/version are placed in the lower area for macOS; categories remain directly visible.
- Gated system backdrop use to Windows 11 build 22621+, checked DWM HRESULTs, explicitly clears the backdrop when leaving macOS themes, and falls back to opaque WPF surfaces on unsupported systems/failures. Windows transparency-off and High Contrast force opaque surfaces. High Contrast also maps primary palette roles to system colors.
- Replaced many literal semantic colors across pages/dialogs with `DynamicResource` roles, including status badges and highlights. Replaced the empty keyboard focus template with a visible focus ring and added disabled-state treatments for custom toggles/checks/radio controls.

## Checks performed

- Parsed all **27 XAML files** successfully with XML parsing.
- `git diff --check` passed.
- Static resource-reference scan found no unresolved XAML resource keys after adding compatibility aliases.
- A literal-color scan was performed; remaining literals are mostly traffic-light colors, code/console previews, or a few specific-purpose treatments and still need runtime inspection.
- This Linux workspace has no `dotnet` or `pwsh`, so no local WPF build, native DWM test, or screenshot capture was possible.
- GitHub Actions run [49189736126](https://github.com/JohnBirlich/Luma-ToolKit/actions/runs/49189736126) completed successfully: Release build/publish passed and xUnit reported **162 passed, 0 failed, 0 skipped**. An earlier run caught the unsupported `x:Double` syntax and a local-name collision; both were corrected before the green run.

## Current implementation pass (working tree; not yet Windows-validated)

- Added app-wide `MotionSettings` bound to `SystemParameters.ClientAreaAnimation`, including startup read, system notification handling (specific or general property change), Dispatcher marshaling, fail-closed behavior, diagnostics, and shutdown unsubscription. The existing page fade/slide and ComboBox popup fade are now conditional; no additional animation was introduced.
- Added a cancellable registry notification watcher for `AppsUseLightTheme`. `MacOSAuto` retains its selected identifier, re-resolves on changes through the UI Dispatcher, and logs/falls back to the light palette if the source cannot be read. The watcher is disposed at app exit.
- Disabled automatic drive scanning at startup and automatic creation of missing `Programs/` folders or `HOW_TO_ADD_APPS.txt`. Legacy JSON keys remain for compatibility but are normalized to `false`; the settings UI now explains that manual inspection/creation actions are explicit. Manual folder creation and repair commands remain available.
- Catalog and browser cards now share a semantic opaque surface style while retaining their distinct templates and behavior. Browser selection gets a selected surface, long browser names/descriptions trim within the card, and the selection checkbox exposes its name/help text to UI Automation.
- Added a common opaque dynamic dialog surface. The five dialogs that previously used native frames now switch to a shared frameless title bar only for the MacOS palettes; non-Mac themes retain the native window frame. Existing size, `ResizeMode`, modal ownership, commands, and code-behind remain unchanged. Disabled states were strengthened for destructive controls and ComboBox states.
- Static XML parsing passed for 27 XAML files and `git diff --check` passed. No `dotnet`, WPF runtime, C# compiler, or Windows host is available in this workspace, so this is not a WPF build or runtime verification.

## Acceptance items still open (release blockers)

- The requested full redesign of every page/card and every dialog is **not complete**. Five formerly native-frame dialogs now use the custom header in MacOS themes, but the complete context-menu/dialog walkthrough and visual confirmation remain open; all card layouts have not received a complete pass.
- The shared button/control dictionary still has more legacy control-template detail to review. The full hover/pressed/loading behavior, toggle animation, ComboBox popup, and all accessibility states have not been runtime-verified.
- Reduce Motion and live `MacOSAuto` monitoring are implemented in the current working tree, but their behavior has not yet been validated on Windows; treat both as release blockers until runtime checks pass.
- DWM Acrylic is a Windows material and cannot reproduce Apple's native Liquid Glass. No per-panel Gaussian blur was implemented in WPF; system backdrop is a best-effort window-level effect with an opaque fallback.
- The required running-Windows visual check, 7 resolution/DPI combinations, theme-switch matrix, dialog/page walkthrough, and functionality regression matrix remain unverified. A written test report is required; screenshots are optional.
- At the time of this audit, the requested 3.5 release was **not cleared** pending Windows visual/manual verification and final CI.

## Release gate disposition

After this audit, the user explicitly confirmed completion of the remaining Windows visual/DPI/system-effects/USB checks and authorized publication of `v3.5.0`. At the user's direction, detailed Windows build, resolution/DPI, system-setting, and per-scenario observations were not collected in this document. This records the user's release-gate confirmation; it is not an independent retest from this non-Windows workspace.
