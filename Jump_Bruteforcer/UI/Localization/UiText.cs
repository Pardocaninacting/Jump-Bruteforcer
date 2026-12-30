using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;

namespace Jump_Bruteforcer.UI;

// Text resources are independent of the process culture used by the map and macro formats.
internal sealed class TextCatalog
{
    internal static readonly TextCatalog English = new("en");
    internal static readonly TextCatalog Chinese = new("zh-Hans");
    internal IReadOnlyDictionary<string, string> Strings { get; }

    private TextCatalog(string tag)
    {
        using var stream = typeof(TextCatalog).Assembly.GetManifestResourceStream($"UI.{tag}.json")
            ?? throw new InvalidDataException($"Missing UI language {tag}.");
        Strings = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidDataException($"Empty UI language {tag}.");
    }

    internal string this[string key] => Strings.TryGetValue(key, out var value) ? value : English.Strings[key];
    internal string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, this[key], args);
}

// Keep Latin text and numbers in their original faces. Explicitly select simplified
// Chinese glyphs even in English mode, e.g. for map names and guide queries.
public static class UiFonts
{
    private const string Chinese = "Microsoft YaHei UI, Microsoft YaHei, Noto Sans SC, Noto Sans CJK SC, Source Han Sans SC, SimHei, SimSun";
    public static FontFamily Body { get; } = new("Segoe UI, " + Chinese);
    public static FontFamily Numeric { get; } = new("Consolas, " + Chinese);
}

// One selection covers the toolbar, the guide and all currently open windows.
public sealed class UiText : INotifyPropertyChanged
{
    public static UiText Instance { get; } = new();
    private string? preferencePath;
    private int index;
    internal UiText() { }
    public event PropertyChangedEventHandler? PropertyChanged;
    internal event Action? Changed;
    private TextCatalog Catalog => index == 1 ? TextCatalog.Chinese : TextCatalog.English;
    internal static TextCatalog Current => Instance.Catalog;
    public string this[string key] => Catalog[key];
    internal static string T(string key) => Current[key];
    internal static string T(string key, params object?[] args) => Current.Format(key, args);

    // A failed search can remain visible while the user switches language.
    // Keep the resource and its values without changing the exception type.
    private sealed record Diagnostic(string Key, object?[] Values);

    internal static ArgumentException InvalidArgument(string key, params object?[] values) =>
        new(T(key, values)) { Data = { [typeof(UiText)] = new Diagnostic(key, values) } };

    internal static InvalidOperationException InvalidOperation(string key, params object?[] values) =>
        new(T(key, values)) { Data = { [typeof(UiText)] = new Diagnostic(key, values) } };

    internal static string ErrorText(Exception error) => error.Data[typeof(UiText)] is Diagnostic diagnostic
        ? T(diagnostic.Key, diagnostic.Values) : error.Message;

    internal static string Tick(int tick, TextCatalog text) => tick switch
    {
        AppleClock.FixedA => text["Apple.FixedA"],
        AppleClock.FixedB => text["Apple.FixedB"],
        _ => AppleClock.Label(tick)
    };

    public XmlLanguage Language => XmlLanguage.GetLanguage(index == 1 ? "zh-CN" : "en-US");

    public int Index
    {
        get => index;
        set
        {
            if (value is not (0 or 1) || value == index) return;
            index = value;
            PropertyChanged?.Invoke(this, new(nameof(Index)));
            PropertyChanged?.Invoke(this, new(nameof(Language)));
            PropertyChanged?.Invoke(this, new("Item[]"));
            Changed?.Invoke();
            if (preferencePath == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(preferencePath)!);
                File.WriteAllText(preferencePath, value == 1 ? "zh-Hans" : "en");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A read-only profile can still switch language for this session.
            }
        }
    }

    internal void Start(string path, CultureInfo system)
    {
        preferencePath = null;
        string? saved = null;
        try { saved = File.ReadAllText(path).Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Index = saved switch { "en" => 0, "zh-Hans" => 1, _ => system.TwoLetterISOLanguageName == "zh" ? 1 : 0 };
        preferencePath = path;
    }
}

// A binding also works for DataGridColumn headers outside the visual tree.
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{key}]") { Source = UiText.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}

// Refresh the text without replacing the route collection or touching selection.
public sealed class RouteLabelConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values[0] switch
        {
            SolutionCandidate route => route.FormatLabel(UiText.Current),
            FrameTrack track => track.Label,
            _ => ""
        };

    public object[] ConvertBack(object value, Type[] types, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
