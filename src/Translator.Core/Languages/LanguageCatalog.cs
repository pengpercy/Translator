using Translator.Core.Models;

namespace Translator.Core.Languages;

public sealed record LangConfigEntry(
    string Code,
    string Name,
    string NameEn,
    string? Iso6391Name,
    string ChineseDisplayName,
    bool IsSource = true,
    bool IsTarget = true,
    bool IsVariant = false,
    string Direction = "ltr",
    string? PhoneticNotation = "transcription",
    string RolePrompt = "You are a professional translator.",
    Func<LangConfigEntry, string>? CustomCommandPrompt = null)
{
    public string GenCommandPrompt(LangConfigEntry sourceLanguageConfig)
    {
        if (CustomCommandPrompt is not null)
            return CustomCommandPrompt(sourceLanguageConfig);
        return $"Please translate to {Code}";
    }

    public LanguageItem ToLanguageItem(bool preferChinese = true) =>
        new(
            Code: Code,
            Name: preferChinese ? ChineseDisplayName : Name,
            NameEn: NameEn,
            IsSource: IsSource,
            IsTarget: IsTarget,
            IsVariant: IsVariant,
            Direction: Direction,
            PhoneticNotation: PhoneticNotation,
            RolePrompt: RolePrompt);
}

public static class LanguageCatalog
{
    public static readonly HashSet<string> ChineseLangCodes = new(StringComparer.Ordinal)
    {
        "zh-Hans", "zh-Hant", "lzh", "yue", "jdbhw", "xdbhw"
    };

    private static readonly LangConfigEntry[] Entries =
    [
        // English
        new("en", "English", "English", "English", "英语", PhoneticNotation: "IPA"),
        new("en-US", "American English", "English (US)", null, "美式英语", IsSource: false, PhoneticNotation: "IPA"),
        new("en-GB", "British English", "English (UK)", null, "英式英语", IsSource: false, PhoneticNotation: "IPA"),
        new("en-CA", "Canadian English", "English (Canada)", null, "加拿大英语", IsSource: false, PhoneticNotation: "IPA"),
        new("en-AU", "Australian English", "English (Australia)", null, "澳大利亚英语", IsSource: false, PhoneticNotation: "IPA"),

        // Chinese
        new("zh-Hans", "简体中文", "Simplified Chinese", null, "简体中文", IsVariant: true, PhoneticNotation: "Pinyin"),
        new("zh-Hant", "繁體中文", "Traditional Chinese", null, "繁體中文", IsVariant: true, PhoneticNotation: "Bopomofo"),
        new("yue", "粤语", "Cantonese", null, "粤语", IsSource: false, PhoneticNotation: "Jyutping"),
        new("lzh", "古文", "Classical Chinese", null, "古文", PhoneticNotation: "Pinyin"),
        new("jdbhw", "近代白话文", "Modern Standard Chinese", null, "近代白话文", IsSource: false, PhoneticNotation: "Gwoyeu Romatzyh", RolePrompt: "您是一位在中文系研究中文的资深学者"),
        new("xdbhw", "现代白话文", "Contemporary Chinese", null, "现代白话文", IsSource: false, PhoneticNotation: "Hanyu Pinyin", RolePrompt: "您是一位在中文系研究中文的资深学者"),

        // Japanese & Korean
        new("ja", "日本語", "Japanese", "Japanese", "日语", PhoneticNotation: "hiragana"),
        new("ko", "한국어", "Korean", "Korean", "韩语", PhoneticNotation: "Revised Romanization"),
        new("ko-banmal", "한국어 반말", "Korean", null, "韩语（非敬语）", IsSource: false, IsVariant: true, PhoneticNotation: "Revised Romanization",
            CustomCommandPrompt: src => $"Translate from {src.NameEn} to Korean banmal. Please use 이다 and 다 endings. Never use formal or honorific endings. Return translated text only."),

        // Major European & World languages
        new("fr", "Français", "French", "French", "法语", PhoneticNotation: "IPA"),
        new("de", "Deutsch", "German", "German", "德语", PhoneticNotation: "IPA"),
        new("es", "Español", "Spanish", "Spanish", "西班牙语", PhoneticNotation: "IPA"),
        new("it", "Italiano", "Italian", "Italian", "意大利语", PhoneticNotation: "IPA"),
        new("ru", "Русский", "Russian", "Russian", "俄语", PhoneticNotation: "Latin transcription"),
        new("pt", "Português", "Portuguese", "Portuguese", "葡萄牙语"),
        new("nl", "Nederlands", "Dutch", "Dutch", "荷兰语"),
        new("pl", "Polski", "Polish", "Polish", "波兰语"),
        new("ar", "العربية", "Arabic", "Arabic", "阿拉伯语", Direction: "rtl", PhoneticNotation: "Arabic script"),
        new("af", "Afrikaans", "Afrikaans", "Afrikaans", "南非荷兰语", PhoneticNotation: "IPA"),
        new("am", "አማርኛ", "Amharic", "Amharic", "阿姆哈拉语"),
        new("az", "Azərbaycan", "Azerbaijani", "Azerbaijani", "阿塞拜疆语"),
        new("be", "Беларуская", "Belarusian", "Belarusian", "白俄罗斯语"),
        new("bg", "Български", "Bulgarian", "Bulgarian", "保加利亚语"),
        new("bn", "বাংলা", "Bengali", "Bengali", "孟加拉语"),
        new("bs", "Bosanski", "Bosnian", "Bosnian", "波斯尼亚语"),
        new("ca", "Català", "Catalan", "Catalan", "加泰罗尼亚语"),
        new("ceb", "Cebuano", "Cebuano", null, "宿务语"),
        new("co", "Corsu", "Corsican", "Corsican", "科西嘉语"),
        new("cs", "Čeština", "Czech", "Czech", "捷克语"),
        new("cy", "Cymraeg", "Welsh", "Welsh", "威尔士语"),
        new("da", "Dansk", "Danish", "Danish", "丹麦语"),
        new("el", "Ελληνικά", "Greek", "Greek", "希腊语"),
        new("eo", "Esperanto", "Esperanto", "Esperanto", "世界语"),
        new("et", "Eesti", "Estonian", "Estonian", "爱沙尼亚语"),
        new("eu", "Euskara", "Basque", "Basque", "巴斯克语"),
        new("fa", "فارسی", "Persian", "Persian", "波斯语", Direction: "rtl", PhoneticNotation: "latin transcription"),
        new("fi", "Suomi", "Finnish", "Finnish", "芬兰语"),
        new("fj", "Fijian", "Fijian", "Fijian", "斐济语"),
        new("fy", "Frysk", "Frisian", "Western Frisian", "弗里西语"),
        new("ga", "Gaeilge", "Irish", "Irish", "爱尔兰语"),
        new("gd", "Gàidhlig", "Scottish Gaelic", "Scottish Gaelic", "苏格兰盖尔语"),
        new("gl", "Galego", "Galician", "Galician", "加利西亚语"),
        new("gu", "ગુજરાતી", "Gujarati", "Gujarati", "古吉拉特语"),
        new("ha", "Hausa", "Hausa", "Hausa", "豪萨语"),
        new("haw", "Hawaiʻi", "Hawaiian", null, "夏威夷语"),
        new("he", "עברית", "Hebrew", "Hebrew", "希伯来语", Direction: "rtl", PhoneticNotation: "latin transcription"),
        new("hi", "हिन्दी", "Hindi", "Hindi", "印地语", PhoneticNotation: "latin transcription"),
        new("hmn", "Hmong", "Hmong", null, "苗语", PhoneticNotation: "latin transcription"),
        new("hr", "Hrvatski", "Croatian", "Croatian", "克罗地亚语"),
        new("ht", "Kreyòl Ayisyen", "Haitian Creole", "Haitian", "海地克里奥尔语"),
        new("hu", "Magyar", "Hungarian", "Hungarian", "匈牙利语"),
        new("hy", "Հայերեն", "Armenian", "Armenian", "亚美尼亚语"),
        new("id", "Bahasa Indonesia", "Indonesian", "Indonesian", "印度尼西亚语"),
        new("ig", "Igbo", "Igbo", "Igbo", "伊博语"),
        new("is", "Íslenska", "Icelandic", "Icelandic", "冰岛语"),
        new("jw", "Jawa", "Javanese", null, "爪哇语"),
        new("ka", "ქართული", "Georgian", "Georgian", "格鲁吉亚语"),
        new("kk", "Қазақ", "Kazakh", "Kazakh", "哈萨克语"),
        new("mn", "Монгол хэл", "Mongolian", "Mongolian", "蒙古语", PhoneticNotation: "Latin script"),
        new("tr", "Türkçe", "Turkish", "Turkish", "土耳其语"),
        new("ug", "ئۇيغۇر تىلى", "Uyghur", "Uighur", "维吾尔语", Direction: "rtl", PhoneticNotation: "Latin Yëziqi"),
        new("uk", "Українська", "Ukrainian", "Ukrainian", "乌克兰语", PhoneticNotation: "national transcription"),
        new("ur", "اردو", "Urdu", "Urdu", "乌尔都语", Direction: "rtl", PhoneticNotation: "Urdu script"),
        new("vi", "Tiếng Việt", "Vietnamese", "Vietnamese", "越南语", PhoneticNotation: null),
        new("sv", "Svenska", "Swedish", "Swedish", "瑞典语", PhoneticNotation: "IPA"),
        new("th", "ไทย", "Thai", "Thai", "泰语", PhoneticNotation: "IPA"),
    ];

    private static readonly Dictionary<string, LangConfigEntry> ByCode =
        Entries.ToDictionary(e => e.Code, StringComparer.Ordinal);

    public static IReadOnlyList<LangConfigEntry> All => Entries;

    public static IReadOnlyList<LanguageItem> GetSourceLanguages(bool preferChinese = true)
    {
        var list = new List<LanguageItem>(Entries.Length + 1)
        {
            new("auto", preferChinese ? "自动检测" : "Auto Detect", "Auto Detect", IsSource: true, IsTarget: false)
        };
        foreach (var e in Entries)
        {
            if (e.IsSource)
                list.Add(e.ToLanguageItem(preferChinese));
        }
        return list;
    }

    public static IReadOnlyList<LanguageItem> GetTargetLanguages(bool preferChinese = true)
    {
        var list = new List<LanguageItem>(Entries.Length);
        foreach (var e in Entries)
        {
            if (e.IsTarget)
                list.Add(e.ToLanguageItem(preferChinese));
        }
        return list;
    }

    public static LangConfigEntry GetLangConfig(string langCode)
    {
        if (!string.IsNullOrEmpty(langCode) && ByCode.TryGetValue(langCode, out var entry))
            return entry;

        return new LangConfigEntry(
            Code: langCode,
            Name: "Unknown",
            NameEn: "Unknown",
            Iso6391Name: null,
            ChineseDisplayName: langCode,
            PhoneticNotation: "transcription",
            RolePrompt: "You are a professional translator.");
    }

    /// <summary>
    /// Mirrors upstream NextAI Translator's getLangName(langCode):
    /// ISO6391.getName(langCode) || langMap.get(langCode) || langCode
    /// </summary>
    public static string GetLangName(string langCode)
    {
        if (ByCode.TryGetValue(langCode, out var entry))
            return entry.Iso6391Name ?? entry.Name;
        return langCode;
    }

    public static string GetDisplayName(string langCode, bool preferChinese = true)
    {
        if (langCode == "auto")
            return preferChinese ? "自动检测" : "Auto Detect";
        if (ByCode.TryGetValue(langCode, out var entry))
            return preferChinese ? entry.ChineseDisplayName : entry.Name;
        return langCode;
    }

    public static string IntoLangCode(string? langCode)
    {
        if (!string.IsNullOrEmpty(langCode) && ByCode.ContainsKey(langCode))
            return langCode;
        return "en";
    }

    public static bool IsSameLanguageFamily(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
            return false;

        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            return true;

        if (IsEnglishCode(a) && IsEnglishCode(b))
            return true;

        if (IsKoreanCode(a) && IsKoreanCode(b))
            return true;

        return false;
    }

    private static bool IsEnglishCode(string code) =>
        string.Equals(code, "en", StringComparison.OrdinalIgnoreCase)
        || code.StartsWith("en-", StringComparison.OrdinalIgnoreCase);

    private static bool IsKoreanCode(string code) =>
        string.Equals(code, "ko", StringComparison.OrdinalIgnoreCase)
        || code.StartsWith("ko-", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Picks a target language that never translates a language into itself (or same language family).
    /// </summary>
    public static string PickTranslateAutoTargetLang(
        string sourceLang,
        string? defaultTargetLanguage,
        string? writingTargetLanguage)
    {
        var defaultTarget = string.IsNullOrEmpty(defaultTargetLanguage) ? "en" : defaultTargetLanguage;
        if ((sourceLang is "zh-Hans" or "zh-Hant") && (defaultTarget is "zh-Hans" or "zh-Hant"))
            return "en";

        if (!IsSameLanguageFamily(sourceLang, defaultTarget))
            return defaultTarget;

        var writing = string.IsNullOrEmpty(writingTargetLanguage) ? "en" : writingTargetLanguage;
        if (!IsSameLanguageFamily(sourceLang, writing))
            return writing;

        return IsEnglishCode(sourceLang) ? "zh-Hans" : "en";
    }
}
