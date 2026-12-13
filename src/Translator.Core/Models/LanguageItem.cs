namespace Translator.Core.Models;

public sealed record LanguageItem(
    string Code,
    string Name,
    string NameEn,
    bool IsSource = true,
    bool IsTarget = true,
    bool IsVariant = false,
    string Direction = "ltr",
    string? PhoneticNotation = "transcription",
    string RolePrompt = "You are a professional translator.")
{
    public string DisplayName => Name;

    public override string ToString() => Name;
}
