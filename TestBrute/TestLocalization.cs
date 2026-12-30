using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jump_Bruteforcer;
using Jump_Bruteforcer.UI;

namespace TestBrute;

public class TestLocalization
{
    [Fact]
    public void BothCatalogsHaveTheSameKeysAndFormatArguments()
    {
        var en = TextCatalog.English.Strings;
        var zh = TextCatalog.Chinese.Strings;
        Assert.NotEmpty(en);
        Assert.Equal(en.Keys.Order(), zh.Keys.Order());
        foreach (var (key, value) in en)
        {
            Assert.False(string.IsNullOrWhiteSpace(zh[key]), key);
            Assert.False(string.IsNullOrWhiteSpace(value), key);
            Assert.Equal(CompositeFormat.Parse(value).MinimumArgumentCount,
                CompositeFormat.Parse(zh[key]).MinimumArgumentCount);
            static string[] Fields(string text) =>
                Regex.Matches(text, @"\{\d+[^}]*\}").Select(m => m.Value).Order().ToArray();
            Assert.True(Fields(value).SequenceEqual(Fields(zh[key])), key);
        }
        foreach (var cell in Enum.GetValues<CollisionType>().Except([CollisionType.None]))
            Assert.Contains("Cell." + cell, en.Keys);
    }

    [Fact]
    public void WorkerProgressCanBeReadInEitherLanguageWithoutRestarting()
    {
        var monitor = new SearchMonitor(default);
        monitor.SetStage(7, "Sections", 312);
        monitor.Begin("Progress.Part", 43, 2, 5);
        var phase = monitor.Phase;
        Assert.Contains("Sections", phase.Label(TextCatalog.English));
        Assert.Contains("分段搜索", phase.Label(TextCatalog.Chinese));
        Assert.Contains("2/5", phase.Label(TextCatalog.Chinese));
        Assert.Equal(355, monitor.Visited);
        Assert.Same(phase, monitor.Phase);
    }

    [Fact]
    public void LanguagePreferenceOverridesSystemAndUnknownValuesFallBack()
    {
        string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "language.txt");
        var ui = new UiText();
        var chinese = CultureInfo.GetCultureInfo("zh-CN");
        var english = CultureInfo.GetCultureInfo("en-US");
        try
        {
            ui.Start(file, chinese);
            Assert.Equal("开始搜索", ui["Search.Run"]);
            Assert.False(File.Exists(file));
            ui.Index = 0;
            Assert.Equal("en", File.ReadAllText(file));
            ui.Start(file, chinese);
            Assert.Equal("Start search", ui["Search.Run"]);
            ui.Index = 1;
            ui.Start(file, english);
            Assert.Equal(1, ui.Index);
            File.WriteAllText(file, "unknown");
            ui.Start(file, CultureInfo.GetCultureInfo("fr-FR"));
            Assert.Equal(0, ui.Index);
        }
        finally
        {
            File.Delete(file);
            if (Directory.Exists(folder)) Directory.Delete(folder);
        }
    }
}
