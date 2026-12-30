# Changelog

## 0.1.12

- Restore verified in-app updates, installation and restart for Linux DEB/RPM packages.

## 0.1.11

- Keep the update dialog size stable between checking, up-to-date, downloading, extracting and ready-to-install states. Resize only for release details and mirror editing.

## 0.1.10

- On Linux, custom title bar windows now use a 6px corner radius and render a soft drop shadow with matching caption overlay insets when compositing is available (softer when inactive), automatically falling back to flush corners without shadow when maximized or uncomposited.

## 0.1.9

- Match the mirror address input in Settings and the update interface to the application theme, with rounded borders and a full focus outline instead of the Fluent bottom accent line.
- Align the staged update dialog, render formatted release notes and make the mirror editor expand with the window. Offer the release page when Linux packages cannot self-update.

## 0.1.8

- Add a persistent custom HTTPS mirror option in Settings and the update interface. Save a blank address to restore automatic selection.
- Try githubproxy.cc, gh-proxy.com, ghfast.top and GitHub in that order on mainland China. A custom mirror takes priority worldwide and falls back directly to GitHub. Official SHA-256 verification remains required for mirrored downloads.

## 0.1.7

- Upgrade target frameworks, build configuration, and CI toolchain to .NET 11, drop `PublishSingleFile` alongside NativeAOT, and use native `windows-11-arm` runners for `win-arm64`.
- Update download optimization: for this repository's public GitHub Release packages with a valid official SHA-256 digest, probe egress country via `https://ipinfo.io/country` (2s timeout, no IP stored). Only mainland China (`CN`) tries `https://githubproxy.cc/`, `https://ghfast.top/`, and then the official URL; all other regions, failed probes, or missing digests go straight to GitHub. Automatically falls back on timeout, network error, length mismatch, or SHA-256 mismatch, stops immediately on cancellation, cleans up temporary files, and only hands verified downloads to the updater.

## 0.1.6

- Prevent translating a language into itself (e.g. English to English) by automatically selecting a distinct target language during detection, manual selection, and translation.
- Fix source and target language picker popovers so manually selecting languages and active checkmarks work reliably.
- Animate input pane height transitions smoothly when displaying word dictionary results while keeping source text clearly visible throughout translation.

## 0.1.5

- Align the left sidebar scrollbar flush against the vertical divider in both the main window and history window.

## 0.1.4

- Display extracted source text with a quick copy button inside the screenshot translation popup.
- Refine screenshot and selection popup proportions with a slimmer width, tighter padding, balanced font sizes, compact action buttons, and draggable header.

## 0.1.3

- Keep the app running in the system tray when closing the main window, destroying and recreating the window on demand while preserving translation state and global shortcuts.
- Reopen the main window cleanly from the system tray icon, tray menu, macOS Dock icon, or single-instance relaunch, and allow opening Settings, History, About, and Update windows independently when the main window is closed.
- Add keyboard shortcuts to all system tray menu items (automatically adapted to `Cmd` on macOS and `Ctrl` on Windows/Linux).

## 0.1.2

- Add native About window (accessible from the application menu and tray menu) and an About tab in Settings.
- Restore clickable favorite star buttons on sidebar and history list rows with hover reveal and active-row contrast.
- Fix software update window resize distortion on macOS by using explicit window dimensions per stage.
- Fix vertical alignment of the language selector dropdown chevron icon.
- Refine product-focused copy across the About interface, README, and repository description.

## 0.1.1

- Align Dark and Light mode palettes with pure neutral macOS system grays (removing wallpaper blue tint).
- Add smooth sliding selection indicators to History window filter tabs and sidebar list.
- Add searchable macOS-style language picker popovers and refine search icon sizing.
- Add Downio-style Sparkle auto-update with SHA-256 verification and automatic cross-platform installation.
- Add macOS monochrome template status bar icon, Dock icon, native menus, window size persistence, and model selection memory.

## 0.1.0

- Initial release of Translator desktop app for macOS, Windows, and Linux with NativeAOT support.
- Verbatim NextAI Translator prompts across Translate, Polishing, Summarize, Analyze, Explain Code, Word Dictionary, and Selection Context modes.
- Language detection (local + optional Google/Bing/Baidu fallback) and local SQLite translation history with favorites, search, batch management, and export.
