<div align="center">

<img src="src/Translator/Assets/Branding/app_icon_macos.png" alt="Translator Logo" width="128" height="128" />

# Translator

**简洁、快速的跨平台 AI 桌面翻译工具**

专为专注阅读与写作打造，支持 macOS、Windows 与 Linux。极速启动、多模型流式翻译、语种自动检测、单词词典视图、本机历史收藏与离线截图识字翻译。

<p>
  <a href="https://github.com/pengpercy/Translator/releases/latest"><img src="https://img.shields.io/github/v/release/pengpercy/Translator?style=flat-square&amp;color=007AFF" alt="最新发布版本" /></a>
  <img src="https://img.shields.io/badge/Platform-macOS%20%7C%20Windows%20%7C%20Linux-475569?style=flat-square" alt="支持平台" />
  <img src="https://img.shields.io/badge/License-MIT-22C55E?style=flat-square" alt="MIT 协议" />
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
- **多服务商流式输出与灵活模型选择**：支持 OpenAI、OpenAI 兼容接口、DeepSeek、Anthropic Claude、Google Gemini 与本地 Ollama；可自动拉取可用模型，也支持自由输入自定义模型名。
- **智能语种检测**：内置离线语种检测（支持 70+ 语言及简繁体中文区分），可选 Google / Bing / 百度检测并在异常时自动回退本地。
- **本机历史记录与收藏**：支持自动保存或手动保存、关键词搜索、一键收藏筛选、批量删除、JSON / Markdown 导出，以及原文/译文/例句语音朗读。
- **截图识字与划词翻译**：
  - 全平台离线文字识别，截图即译，无需上传图片到第三方 OCR 服务。
  - 支持全局快捷键注册/释放，macOS 自动检查权限并提供一键跳转系统设置引导。
- **轻量流畅与自动更新**：原生级冷启动速度、低内存占用，内置应用内自动检查更新与一键安装。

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

# 发布 Release 二进制（以 macOS Apple Silicon 为例）
dotnet publish src/Translator/Translator.csproj -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true
```
