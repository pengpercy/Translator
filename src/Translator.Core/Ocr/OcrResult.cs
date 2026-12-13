namespace Translator.Core.Ocr;

public sealed record OcrLine(string Text, OcrRect Bounds, float Confidence);

public readonly record struct OcrRect(double X, double Y, double Width, double Height)
{
    public double MidY => Y + Height / 2;
    public double Right => X + Width;
}

public sealed record OcrResult(IReadOnlyList<OcrLine> Lines)
{
    public static OcrResult Empty { get; } = new([]);

    public string Text => OcrLayout.Join(Lines);

    public float AverageConfidence => Lines.Count == 0 ? 0 : Lines.Average(l => l.Confidence);

    public double Score => Lines.Sum(l => l.Confidence * l.Text.Length);
}

public static class OcrLayout
{
    public static IReadOnlyList<IReadOnlyList<OcrLine>> Rows(IEnumerable<OcrLine> lines)
    {
        var rows = new List<List<OcrLine>>();
        foreach (var line in lines.OrderBy(l => l.Bounds.MidY))
        {
            var row = rows.FirstOrDefault(r =>
            {
                var top = r.Min(l => l.Bounds.Y);
                var bottom = r.Max(l => l.Bounds.Y + l.Bounds.Height);
                var tolerance = Math.Max(line.Bounds.Height, bottom - top) * 0.85;
                return Math.Abs(line.Bounds.MidY - (top + bottom) / 2) <= tolerance / 2 + 1e-9;
            });
            if (row is null) rows.Add([line]);
            else row.Add(line);
        }
        return rows.Select(r => (IReadOnlyList<OcrLine>)r.OrderBy(l => l.Bounds.X).ToArray()).ToArray();
    }

    public static string Join(IEnumerable<OcrLine> lines) =>
        string.Join("\n", Rows(lines).Select(row => string.Join(" ", row.Select(l => l.Text.Trim()))));
}

public interface IOcrEngine
{
    bool IsAvailable { get; }
    Task<OcrResult> RecognizeAsync(string imagePath, CancellationToken cancel = default);
}

public static class OcrText
{
    public static string JoinWords(IEnumerable<string> words)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var raw in words)
        {
            var word = raw.Trim();
            if (word.Length == 0) continue;
            var previous = sb.Length > 0 ? sb[^1] : '\0';
            if (sb.Length > 0 && !(IsCjk(previous) && IsCjk(word[0])) && !IsCjkPunctuation(previous) && !IsCjkPunctuation(word[0]))
                sb.Append(' ');
            sb.Append(word);
        }
        return sb.ToString();
    }

    public static string CollapseCjkSpaces(string line) =>
        JoinWords(line.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public static bool IsCjkPunctuation(char c) =>
        c is >= '\u3000' and <= '\u303F' or >= '\uFF00' and <= '\uFFEF';

    public static bool IsCjk(char c) =>
        c is >= '\u4E00' and <= '\u9FFF'
          or >= '\u3400' and <= '\u4DBF'
          or >= '\u3000' and <= '\u303F'
          or >= '\u3040' and <= '\u30FF'
          or >= '\uAC00' and <= '\uD7AF'
          or >= '\uFF00' and <= '\uFFEF';
}
