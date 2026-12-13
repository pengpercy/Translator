namespace Translator.Core.Models;

public enum TranslateMode
{
    Translate,
    Polishing,
    Summarize,
    Analyze,
    ExplainCode
}

public enum AppThemeMode
{
    System,
    Light,
    Dark
}

public enum LanguageDetectionEngine
{
    Local,
    Google,
    Bing,
    Baidu
}

public enum ProviderKind
{
    OpenAi,
    OpenAiCompatible,
    Anthropic,
    Gemini,
    DeepSeek,
    Ollama
}
