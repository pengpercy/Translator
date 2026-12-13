using Translator.Core.Ocr;

namespace Translator.Services.Ocr;

internal static class OcrEngines
{
    private static readonly Lazy<VisionOcrEngine?> Mac = new(() =>
        OperatingSystem.IsMacOS() && new VisionOcrEngine() is { IsAvailable: true } engine ? engine : null);
#if WINDOWS && !WIN7
    private static readonly Lazy<WindowsOcrEngine?> Windows = new(() =>
        OperatingSystem.IsWindows() && new WindowsOcrEngine() is { IsAvailable: true } engine ? engine : null);
#endif
    private static readonly Lazy<TesseractOcrEngine?> Linux = new(() =>
        OperatingSystem.IsLinux() && new TesseractOcrEngine() is { IsAvailable: true } engine ? engine : null);

    private static IOcrEngine? Engine =>
        OperatingSystem.IsMacOS() ? Mac.Value :
#if WINDOWS && !WIN7
        OperatingSystem.IsWindows() ? Windows.Value :
#endif
        OperatingSystem.IsLinux() ? Linux.Value : null;

    public static bool IsAvailable => Engine is not null;

    public static Task<OcrResult> RecognizeAsync(string path, CancellationToken cancel = default) => Engine switch
    {
        VisionOcrEngine vision => vision.RecognizeAsync(path, 1, cancel),
        { } engine => engine.RecognizeAsync(path, cancel),
        null => Task.FromResult(OcrResult.Empty),
    };
}
