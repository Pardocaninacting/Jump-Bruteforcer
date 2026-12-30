using Jump_Bruteforcer.UI;

namespace TestBrute;

public class TestGuide
{
    [Fact]
    public void BothLanguagesCoverTheSameControls()
    {
        static string[] Keys(GuideCatalog book)
        {
            var keys = new List<string>();
            Assert.NotEmpty(book.Groups);
            foreach (var group in book.Groups)
            {
                keys.Add(group.Id);
                Assert.False(string.IsNullOrWhiteSpace(group.Title));
                Assert.False(string.IsNullOrWhiteSpace(group.Name));
                Assert.NotEmpty(group.Topics);
                foreach (var t in group.Topics)
                {
                    keys.Add(t.Id);
                    Assert.False(string.IsNullOrWhiteSpace(t.Label));
                    Assert.False(string.IsNullOrWhiteSpace(t.Body));
                }
            }
            Assert.Equal(keys.Count, keys.Distinct().Count());
            return keys.ToArray();
        }

        Assert.Equal(Keys(GuideCatalog.English), Keys(GuideCatalog.Chinese));
    }

    [Theory]
    [InlineData("sections", "sections")]
    [InlineData("分段搜索", "sections")]
    [InlineData("标准重搜", "sections")]
    [InlineData("多候选重试", "multi")]
    [InlineData("自动调起跳 YA", "launch")]
    [InlineData("允许 A/D（DT）", "nudge")]
    [InlineData("自适应多轮优化", "adaptive")]
    [InlineData("Float32（Y、VY）", "float")]
    [InlineData("换XA", "xa")]
    [InlineData("贴墙", "xa")]
    [InlineData("必经区", "waypoint")]
    [InlineData("换相", "walls")]
    [InlineData("XA changes", "walls")]
    [InlineData("恢复起终点", "previous")]
    [InlineData("Restore points", "previous")]
    [InlineData("Ctrl+O", "load")]
    [InlineData("YA", "ya")]
    [InlineData("YA偏移", "float")]
    [InlineData(".5yaBH", "bh")]
    [InlineData("0.5ya BH", "bh")]
    [InlineData("VFPI bhop", "bh")]
    [InlineData("仙人掌", "cactus")]
    [InlineData("JC", "jc")]
    [InlineData("DT", "nudge")]
    [InlineData("磕藤", "vine")]
    [InlineData("飞机跳", "vine")]
    [InlineData("y-string", "ystring")]
    [InlineData("6f+6 8p 1f", "notation")]
    [InlineData("多候选", "multi")]
    [InlineData("adaptive extra", "adaptive")]
    [InlineData("Float32 (Y, VY)", "float")]
    [InlineData("起跳调位", "launch")]
    [InlineData("Allow A/D (d-trick)", "nudge")]
    [InlineData("multi-state 判重", "multi")]
    public void SearchPrioritizesMatchingOptionNamesInEitherLanguage(string text, string expected)
    {
        foreach (var guide in new[] { GuideCatalog.English, GuideCatalog.Chinese })
            Assert.Equal(expected, guide.Filter(text).First().Topics.First().Id);
    }

    [Fact]
    public void SearchHandlesWhitespaceMissingTermsAndDecimalSteps()
    {
        var guide = GuideCatalog.Chinese;
        Assert.Same(guide.Groups, guide.Filter("   "));
        Assert.Empty(guide.Filter("no-such-option"));
        Assert.Contains(guide.Filter("0.02").SelectMany(g => g.Topics), t => t.Id == "scale");
    }
}
