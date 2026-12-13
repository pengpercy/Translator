<div align="center">

<img src="src/Translator/Assets/Branding/app_icon_macos.png" alt="Translator Logo" width="128" height="128" />

# Translator

**A Fast, Lightweight, Native-Feeling AI Desktop Translator**

Designed for focused reading and writing across macOS, Windows, and Linux. Instant startup, streaming multi-model translation, automatic language detection, structured dictionary lookup, local history & favorites, and offline screenshot OCR translation.

<p>
  <a href="https://github.com/pengpercy/Translator/releases/latest"><img src="https://img.shields.io/github/v/release/pengpercy/Translator?style=flat-square&amp;color=007AFF" alt="Latest Release" /></a>
  <img src="https://img.shields.io/badge/Platform-macOS%20%7C%20Windows%20%7C%20Linux-475569?style=flat-square" alt="Platforms" />
  <img src="https://img.shields.io/badge/License-MIT-22C55E?style=flat-square" alt="MIT License" />
</p>

<p>
  <strong>English</strong> · <a href="README.zh-CN.md">简体中文</a>
</p>

<p>
  <a href="https://github.com/pengpercy/Translator/releases/latest">Download</a> ·
  <a href="#screenshots">Screenshots</a> ·
  <a href="#features">Features</a> ·
  <a href="#shortcuts">Shortcuts</a> ·
  <a href="#build-from-source">Build</a>
</p>

</div>

---

## Screenshots

### Main Window (Light & Dark)

Flush macOS 15-style collapsible sidebar, unified titlebar with 5-mode segmented control (`Translate`, `Polishing`, `Summarize`, `Analyze`, `Explain Code`), live language detection, draggable splitters, and streaming results.

| Light Mode | Dark Mode |
| :---: | :---: |
| ![Translator Light](docs/screenshots/translate-light.png) | ![Translator Dark](docs/screenshots/translate-dark.png) |

### Dictionary Word Mode

Single-word inputs automatically switch into a structured dictionary layout with phonetics, parts of speech, bilingual example sentences with per-sentence TTS, and etymology.

| Word Mode (Light) | Word Mode (Dark) |
| :---: | :---: |
| ![Word Mode Light](docs/screenshots/word-light.png) | ![Word Mode Dark](docs/screenshots/word-dark.png) |

### History Manager & Settings

Standalone history window with search, favorites filter, date grouping, multi-select batch delete, JSON/Markdown export, and real-time TTS playback progress. Settings cover General, Service (with dynamic model fetching & custom models), History, and Global Shortcuts.

| History & Audio Playback | Translation Service & Prompt Preview |
| :---: | :---: |
| ![History Window](docs/screenshots/history-audio.png) | ![Service Settings](docs/screenshots/settings-service.png) |

### Cross-Platform Native Chrome (Windows & Linux)

| Windows | Linux |
| :---: | :---: |
| ![Windows](docs/screenshots/windows.png) | ![Linux](docs/screenshots/linux.png) |

---

## Features

- **Multi-Mode AI Translation**: Translate, Polishing, Summarize, Grammar Analysis, Explain Code, and automatic single-word Dictionary mode.
- **Multi-Provider Streaming & Flexible Models**: Works with OpenAI, OpenAI-compatible APIs, DeepSeek, Anthropic Claude, Google Gemini, and local Ollama. Automatically fetches available models or lets you enter any custom model name.
- **Smart Language Detection**: Built-in offline detection for 70+ languages (including Simplified/Traditional Chinese), with optional Google, Bing, and Baidu detection and automatic local fallback.
- **Local-First History & Favorites**: Full-text search, favorites, date grouping, auto-save or manual save mode, batch delete, JSON / Markdown export, and speech playback.
- **Screenshot OCR & Selection Translation**:
  - Offline system OCR across macOS, Windows, and Linux for instant screenshot text recognition.
  - Global hotkeys with guided macOS Screen Recording & Accessibility permission setup.
- **Fast & Lightweight**: Instant launch, low memory footprint, and built-in automatic updates.

---

## Shortcuts

| Action | macOS | Windows / Linux |
| --- | --- | --- |
| Translate | `⌘ Return` | `Ctrl + Enter` |
| Settings | `⌘ ,` | `Ctrl + ,` |
| Screenshot Translate (Global) | `⌃ ⌥ S` | `Ctrl + Alt + S` |
| Selection Translate (Global) | `⌃ ⌥ W` | `Ctrl + Alt + W` |

---

## Build from Source

Requires [.NET 10 SDK](https://dotnet.microsoft.com/).

```bash
# Run in Debug mode
dotnet run --project src/Translator/Translator.csproj

# Run unit tests
dotnet test Translator.sln -c Release

# Publish release binary (example: macOS Apple Silicon)
dotnet publish src/Translator/Translator.csproj -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
```
