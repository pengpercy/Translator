<div align="center">

<img src="src/Translator/Assets/Branding/app_icon_macos.png" alt="Translator Logo" width="128" height="128" />

# Translator

**Native macOS-style Cross-Platform AI Desktop Translator**

Built with .NET 10, Avalonia 12, and NativeAOT. Fast startup, compact binary, local SQLite history, multi-provider LLM streaming, language detection, dictionary word mode, and native OCR screenshot translation.

<p>
  <a href="https://github.com/pengpercy/Translator/releases/latest"><img src="https://img.shields.io/github/v/release/pengpercy/Translator?style=flat-square&amp;color=007AFF" alt="Latest Release" /></a>
  <img src="https://img.shields.io/badge/Platform-macOS%20%7C%20Windows%20%7C%20Linux-475569?style=flat-square" alt="Platforms" />
  <img src="https://img.shields.io/badge/Runtime-.NET%2010%20NativeAOT-512BD4?style=flat-square" alt="NativeAOT" />
  <a href="https://github.com/pengpercy/Translator/actions"><img src="https://img.shields.io/github/actions/workflow/status/pengpercy/Translator/ci.yml?style=flat-square&amp;label=CI" alt="CI Status" /></a>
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
- **Multi-Provider Streaming & Dynamic Models**: Supports OpenAI, OpenAI-compatible APIs, DeepSeek, Anthropic Claude, Google Gemini, and local Ollama. Automatically fetches available models from `/models` or lets you enter any custom model name.
- **Language Detection**: Built-in offline detector (70+ languages, Simplified/Traditional Chinese distinction) with optional Google, Bing, and Baidu remote detection and automatic local fallback.
- **Local-First SQLite History**: Full-text search, favorites, date grouping, auto-save or manual save mode, batch delete, and JSON / Markdown export.
- **Screenshot OCR & Selection Translation**:
  - Offline native OCR: Apple Vision (`VNRecognizeTextRequest`) on macOS, `Windows.Media.Ocr` on Windows 10+, and `tesseract` on Linux.
  - Global hotkeys with macOS Screen Recording & Accessibility permission preflight and one-click System Settings guidance.
- **NativeAOT Compiled**: Release builds compile to a single native executable with full trimming and zero-reflection JSON serialization.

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

# Publish Release NativeAOT binary (example: macOS Apple Silicon)
dotnet publish src/Translator/Translator.csproj -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
```
