using System.IO;
using System.Text.Json;

namespace Jump_Bruteforcer.UI;

// IDs also identify controls. Copy and examples live in the language files.
internal sealed record GuideTopic(string Id, string Label, string Body, string? Example);
internal sealed record GuideGroup(string Id, string Name, string Title, GuideTopic[] Topics);
internal sealed record GuideCatalog(string Heading, string Prompt, string Empty, string Clear,
    string Close, string Index, string Lang, GuideGroup[] Groups)
{
    internal static readonly GuideCatalog English = Load("en");
    internal static readonly GuideCatalog Chinese = Load("zh-Hans");
    internal static bool UseChinese
    {
        get => UiText.Instance.Index == 1;
        set => UiText.Instance.Index = value ? 1 : 0;
    }

    private static GuideCatalog Load(string code)
    {
        using var data = typeof(GuideCatalog).Assembly.GetManifestResourceStream($"Guide.{code}.json")
            ?? throw new InvalidDataException($"Missing guide language {code}.");
        return JsonSerializer.Deserialize<GuideCatalog>(data, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException($"Empty guide language {code}.");
    }

    // Players often write "换XA" and ".5yaBH" without the spacing used in prose.
    private static string Compact(string text) => text.Replace(" ", "");

    // Index both languages so a label works even after switching languages.
    private static readonly Dictionary<string, (string Label, string Text)> IndexById = new[] { English, Chinese }
        .SelectMany(book => book.Groups.SelectMany(g => g.Topics.Select(t =>
            (t.Id, t.Label, Text: $"{g.Name} {g.Title} {t.Label} {t.Body} {t.Example}"))))
        .GroupBy(entry => entry.Id)
        .ToDictionary(group => group.Key, group => (
            Compact(string.Join(" ", group.Select(e => e.Label))),
            Compact(string.Join(" ", group.Select(e => e.Text)))));

    internal GuideGroup[] Filter(string query)
    {
        string[] terms = query.Split([' ', '\t', '\r', '\n', '(', ')', '（', '）', '·', ',', '，', '、'], StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0) return Groups;
        // Accept "0.5ya" even when the guide uses the community shorthand ".5ya".
        terms = Array.ConvertAll(terms, term => term.StartsWith("0.", StringComparison.Ordinal) ? term[1..] : term);
        bool Matches(string text) => terms.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
        bool Named(GuideTopic t) => Matches(IndexById[t.Id].Label);
        // A control's own entry comes before incidental mentions in other chapters.
        return Groups.Select(g => g with
                     {
                         Topics = g.Topics.Where(t => Matches(IndexById[t.Id].Text)).OrderByDescending(Named).ToArray()
                     })
                     .Where(g => g.Topics.Length > 0)
                     .OrderByDescending(g => Named(g.Topics[0])).ToArray();
    }
}
