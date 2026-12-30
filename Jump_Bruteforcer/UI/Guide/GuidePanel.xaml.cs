using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Jump_Bruteforcer.UI;

public partial class GuidePanel : UserControl
{
    public static readonly DependencyProperty TopicProperty = DependencyProperty.RegisterAttached(
        "Topic", typeof(string), typeof(GuidePanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    public static void SetTopic(DependencyObject target, string value) => target.SetValue(TopicProperty, value);
    public static string? GetTopic(DependencyObject target) => (string?)target.GetValue(TopicProperty);

    internal event EventHandler? Dismissed;
    private string? topic;
    private bool updating;

    public GuidePanel()
    {
        InitializeComponent();
        DataContext = null;
        Loaded += (_, _) => UiText.Instance.Changed += RefreshLanguage;
        Unloaded += (_, _) => UiText.Instance.Changed -= RefreshLanguage;
    }

    internal void Open(string? id)
    {
        Query.Clear();
        SetLanguage(id);
        Find();
    }

    internal void Find()
    {
        Query.Focus();
        Query.SelectAll();
    }

    private void SetLanguage(string? id)
    {
        Chinese.IsChecked = GuideCatalog.UseChinese;
        English.IsChecked = !GuideCatalog.UseChinese;
        DataContext = GuideCatalog.UseChinese ? GuideCatalog.Chinese : GuideCatalog.English;
        Display(id);
    }

    private void Language_Click(object sender, RoutedEventArgs e)
    {
        GuideCatalog.UseChinese = sender == Chinese;
    }

    private void RefreshLanguage()
    {
        if (IsVisible) SetLanguage(topic);
    }

    private void Query_Changed(object sender, TextChangedEventArgs e) => Display(Query.Text.Length == 0 ? topic : null);

    private void Display(string? id)
    {
        if (DataContext is not GuideCatalog book) return;
        var groups = book.Filter(Query.Text);
        var group = groups.FirstOrDefault(g => g.Id == id || g.Topics.Any(t => t.Id == id))
            ?? groups.FirstOrDefault();
        Placeholder.Visibility = FindKey.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearQuery.Visibility = Query.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility = group == null ? Visibility.Visible : Visibility.Collapsed;
        Reader.Visibility = group == null ? Visibility.Collapsed : Visibility.Visible;
        updating = true;
        try
        {
            Groups.ItemsSource = groups;
            Groups.SelectedItem = group;
        }
        finally { updating = false; }
        if (group == null) return;
        Groups.ScrollIntoView(group);
        ShowGroup(group, id);
    }

    private void Group_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!updating && Groups.SelectedItem is GuideGroup group) ShowGroup(group, null);
    }

    private void ShowGroup(GuideGroup group, string? id)
    {
        topic = group.Topics.Any(t => t.Id == id) ? id : group.Id;
        Chapter.Text = group.Title;
        // Put the requested control first, even at the minimum window height.
        Entries.ItemsSource = group.Topics.OrderByDescending(t => t.Id == topic);
        Article.ScrollToTop();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        Query.Clear();
        Find();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Dismissed?.Invoke(this, EventArgs.Empty);

    private void Guide_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) Find();
        else if (Keyboard.Modifiers != ModifierKeys.None) return;
        else if (e.Key is Key.Escape or Key.F1)
        {
            if (!e.IsRepeat) Close_Click(sender, e);
        }
        else if (Query.IsKeyboardFocused && (e.Key is Key.Enter or Key.Down) && Groups.SelectedItem != null)
            Groups.Focus();
        else if (e.Key == Key.PageDown) Article.PageDown();
        else if (e.Key == Key.PageUp) Article.PageUp();
        else return;
        e.Handled = true;
    }

    internal static void ShowDialog(Window owner, string id)
    {
        var guide = new GuidePanel();
        var window = new Window
        {
            Owner = owner, Style = (Style)owner.FindResource("WorkbenchWindow"),
            Content = guide, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = Math.Min(840, SystemParameters.WorkArea.Width), MinWidth = 560,
            Height = Math.Min(660, SystemParameters.WorkArea.Height), MinHeight = 420,
            ShowInTaskbar = false
        };
        window.SetBinding(Window.TitleProperty, new System.Windows.Data.Binding("DataContext.Heading") { Source = guide });
        guide.Dismissed += (_, _) => window.Close();
        window.Loaded += (_, _) => guide.Open(id);
        window.ShowDialog();
    }
}
