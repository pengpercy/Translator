using Translator.Core.Ocr;

namespace Translator.Tests;

public class OcrLayoutTests
{
    [Fact]
    public void OcrLayout_OrdersRowsTopToBottomAndLeftToRight()
    {
        var lines = new[]
        {
            new OcrLine("second line", new OcrRect(0.1, 0.5, 0.4, 0.1), 0.9f),
            new OcrLine("right", new OcrRect(0.5, 0.1, 0.2, 0.1), 0.95f),
            new OcrLine("left", new OcrRect(0.1, 0.11, 0.2, 0.1), 0.92f)
        };

        var result = new OcrResult(lines);
        Assert.Equal("left right\nsecond line", result.Text);
    }

    [Fact]
    public void OcrText_JoinsCjkWithoutExtraSpaces()
    {
        var joined = OcrText.JoinWords(["截", "图", "翻", "译", "Translator", "0.1"]);
        Assert.Equal("截图翻译 Translator 0.1", joined);
    }
}
