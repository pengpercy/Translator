<div align="center">

<img src="src/Translator/Assets/Branding/app_icon_macos.png" alt="Translator Logo" width="128" height="128" />

# Translator

**macOS 原生风格的跨平台 AI 桌面翻译工具**

基于 .NET 10、Avalonia 12 与 NativeAOT 构建。原生启动速度、轻量单文件体积，支持多模型流式翻译、语种自动检测、单词词典模式、本机 SQLite 历史记录与离线截图文字识别翻译。

<p>
  <a href="https://github.com/pengpercy/Translator/releases/latest"><img src="https://img.shields.io/github/v/release/pengpercy/Translator?style=flat-square&amp;color=007AFF" alt="最新发布版本" /></a>
  <img src="https://img.shields.io/badge/Platform-macOS%20%7C%20Windows%20%7C%20Linux-475569?style=flat-square" alt="支持平台" />
  <img src="https://img.shields.io/badge/Runtime-.NET%2010%20NativeAOT-512BD4?style=flat-square" alt="NativeAOT" />
  <a href="https://github.com/pengpercy/Translator/actions"><img src="https://img.shields.io/github/actions/workflow/status/pengpercy/Translator/ci.yml?style=flat-square&amp;label=CI" alt="CI Status" /></a>
</p>

<p>
  <a href="README.md">English</a> · <strong>简体中文</strong>
</p>

<p>
  <a href="https://github.com/pengpercy/Translator/releases/latest">下载安装</a> ·
  <a href="#界面预览">界面预览</a> ·
  <a href="#核心特性">核心特性</a> ·
  <a href="#快捷键">快捷键</a> ·
  <a href="#源码构建">源码构建</a>
</p>

</div>

---

## 界面预览

### 主窗口（浅色 / 深色模式）

遵循 macOS 15 原生设计语言：贴边可折叠侧栏（记住上次折叠状态与拖拽宽度）、一体化顶栏五模式分段切换（翻译、润色、总结、分析、解释代码）、上下可拖拽分栏、自动检测语种与实时流式输出。

| 浅色模式（Light） | 深色模式（Dark） |
| :---: | :---: |
| ![Translator 浅色](docs/screenshots/translate-light.png) | ![Translator 深色](docs/screenshots/translate-dark.png) |

### 单词词典模式

输入单个单词时自动切换为结构化词典视图，展示音标、词性释义、双语例句（支持逐句朗读）与词源说明。

| 词典视图（浅色） | 词典视图（深色） |
| :---: | :---: |
| ![单词模式浅色](docs/screenshots/word-light.png) | ![单词模式深色](docs/screenshots/word-dark.png) |

### 历史记录与设置

独立历史记录窗口支持全文搜索、收藏筛选、日期分组、多选批量删除、JSON / Markdown 导出与实时语音朗读进度条；设置窗口支持多服务商配置、自动拉取模型列表或手动填写自定义模型、全局快捷键与 macOS 权限引导。

| 历史记录与语音朗读 | 翻译服务与提示词预览 |
| :---: | :---: |
| ![历史记录窗口](docs/screenshots/history-audio.png) | ![翻译服务设置](docs/screenshots/settings-service.png) |

### 跨平台原生窗口适配（Windows / Linux）

| Windows | Linux |
| :---: | :---: |
| ![Windows 界面](docs/screenshots/windows.png) | ![Linux 界面](docs/screenshots/linux.png) |

---

## 核心特性

- **五种 AI 翻译模式**：翻译、润色、总结、语法分析、解释代码，以及自动识别的独立单词词典模式。
- **多模型流式接口与动态模型拉取**：支持 OpenAI、OpenAI 兼容接口、DeepSeek、Anthropic Claude、Google Gemini 与本地 Ollama；支持从接口 `/models` 自动拉取模型列表，也可自由输入任意自定义模型名。
- **语种自动检测**：内置离线语种检测（支持 70+ 语言及简繁体中文区分），可选 Google / Bing / 百度远程检测并在失败时自动回退本地检测。
- **本地 SQLite 历史记录**：支持自动保存或手动保存模式、关键词搜索、收藏筛选、批量删除、JSON / Markdown 导出，以及原文/译文/例句语音朗读。
- **截图 OCR 与划词翻译**：
  - 全平台离线文字识别：macOS 调用原生 Apple Vision（`VNRecognizeTextRequest`），Windows 10+ 调用 `Windows.Media.Ocr`，Linux 调用 `tesseract`。
  - 支持全局快捷键注册/释放，macOS 自动预检「录屏与系统录音」与「辅助功能」权限并提供一键跳转系统设置引导。
- **Release NativeAOT 编译**：单文件原生二进制发布，极速冷启动、低内存占用。

---

## 快捷键

| 功能 | macOS | Windows / Linux |
| --- | --- | --- |
| 执行翻译 | `⌘ Return` | `Ctrl + Enter` |
| 打开设置 | `⌘ ,` | `Ctrl + ,` |
| 截图翻译（全局） | `⌃ ⌥ S` | `Ctrl + Alt + S` |
| 划词翻译（全局） | `⌃ ⌥ W` | `Ctrl + Alt + W` |

---

## 源码构建

需要 [.NET 10 SDK](https://dotnet.microsoft.com/)。

```bash
# Debug 运行
dotnet run --project src/Translator/Translator.csproj

# 运行单元测试
dotnet test Translator.sln -c Release

# 发布 Release NativeAOT 二进制（以 macOS Apple Silicon 为例）
dotnet publish src/Translator/Translator.csproj -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
```
