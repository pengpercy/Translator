using Translator.Core.Parsing;

namespace Translator.Tests;

public class WordEntryParserTests
{
    [Fact]
    public void TryParse_ParsesChineseDictionaryFormat()
    {
        const string raw = """
            explore
            [英语]· / /ɪkˈsplɔːr/
            [v.] 探索，探测；游览，探访；探讨，仔细研究；探查。]
            例句：
            1. We explored the old town on foot.(我们步行游览了老城区。)
            2. The team is exploring new ways to store energy.(团队正在探索储存能源的新方法。)
            3. The film explores the meaning of home.(这部电影探讨了家的意义。)
            词源：
            源自拉丁语 explorare，意为“调查、探查”。
            """;

        var entry = WordEntryParser.TryParse(raw, "explore", "英语");

        Assert.NotNull(entry);
        Assert.Equal("explore", entry.Word);
        Assert.Equal("英语", entry.LanguageLabel);
        Assert.Equal("/ɪkˈsplɔːr/", entry.Phonetic);
        Assert.Single(entry.Senses);
        Assert.Equal("v.", entry.Senses[0].PartOfSpeech);
        Assert.Contains("探索", entry.Senses[0].Meaning);
        Assert.Equal(3, entry.Examples.Count);
        Assert.Equal("We explored the old town on foot.", entry.Examples[0].Sentence);
        Assert.Equal("我们步行游览了老城区。", entry.Examples[0].Translation);
        Assert.Contains("explorare", entry.Etymology);
    }
}
