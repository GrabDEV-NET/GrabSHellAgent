using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GrabSHell.Core.Localization;
using GrabSHell.Core.Updates;

namespace GrabSHell.App;

/// <summary>
/// "Info &amp; legal" of all three programs: a head with logo, version and links, pages as underlined tabs
/// (overview with the search for updates, legal texts, and the third-party components as a searchable list).
/// </summary>
internal partial class InfoWindow : Window
{
    private readonly Grid _pages = new();
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(32, 6, 32, 0) };
    private readonly List<(RadioButton Tab, FrameworkElement Page)> _all = [];
    private readonly Button _check = new() { Content = T.S("update_now"), Padding = new Thickness(14, 6, 14, 6) };
    private readonly Button _install = new() { Content = T.S("update_install"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly CancellationTokenSource _closing = new();
    private UpdateInfo? _update;

    /// <param name="pills">Short facts next to the version, e.g. the license or "free of charge".</param>
    /// <param name="details">Rows of the overview, e.g. the details of the license.</param>
    /// <param name="legal">Legal texts as tabs, see <see cref="Product.LegalText"/>.</param>
    public InfoWindow(string name, string icon, string description, string[] pills, IReadOnlyList<KeyValuePair<string, string>> details, string[] legal)
    {
        (Title, Width, Height, MinWidth, MinHeight, ShowInTaskbar) = (T.S("about"), 920, 700, 720, 520, false);
        var frames = BitmapDecoder.Create(new Uri("pack://application:,,,/" + icon), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
        Icon = frames[0];

        // Head
        var logo = new Image { Source = frames.MaxBy(f => f.PixelWidth), Width = 84, Height = 84, Margin = new Thickness(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Top };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        DockPanel.SetDock(logo, Dock.Left);
        var pillRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        pillRow.Children.Add(Pill("v" + Product.Build, strong: true));
        foreach (var pill in pills.Where(p => p.Length > 0)) pillRow.Children.Add(Pill(pill, strong: false));
        var links = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        links.Children.Add(Link("", "grabdev.net", "https://grabdev.net"));
        links.Children.Add(Link("", "info@grabdev.net", "mailto:info@grabdev.net"));
        var german = Texts.Current == "de";
        links.Children.Add(Link("\uE8A1", T.S("imprint"), german ? "https://grabdev.net/impressum" : "https://grabdev.net/imprint"));
        links.Children.Add(Link("\uE72E", T.S("privacy"), german ? "https://grabdev.net/datenschutz" : "https://grabdev.net/privacy"));
        var head = new Border
        {
            Padding = new Thickness(0, 24, 0, 0), BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new StackPanel
            {
                Children =
                {
                    new DockPanel
                    {
                        Margin = new Thickness(32, 0, 32, 6),
                        Children =
                        {
                            logo,
                            new StackPanel
                            {
                                VerticalAlignment = VerticalAlignment.Center,
                                Children = { new TextBlock { Text = name, FontSize = 26, FontWeight = FontWeights.SemiBold }, pillRow, links },
                            },
                        },
                    },
                    _tabs,
                },
            },
        };
        head.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        DockPanel.SetDock(head, Dock.Top);

        // Pages
        AddPage(T.S("overview"), Overview(name, description, details));
        foreach (var page in legal) AddPage(T.S(page), page == "third_party" ? ThirdParty() : TextPage(Product.LegalText(page)));
        _all[0].Tab.IsChecked = true;

        // Foot
        var close = new Button { Content = T.S("close"), IsCancel = true, Padding = new Thickness(24, 6, 24, 6) };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        var copyright = new TextBlock { Text = Product.Copyright, VerticalAlignment = VerticalAlignment.Center, FontSize = 12, FlowDirection = FlowDirection.LeftToRight };
        copyright.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var foot = new Border { Padding = new Thickness(32, 12, 32, 12), BorderThickness = new Thickness(0, 1, 0, 0), Child = new DockPanel { Children = { close, copyright } } };
        foot.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        DockPanel.SetDock(foot, Dock.Bottom);

        _pages.Margin = new Thickness(32, 20, 32, 20);
        Content = new DockPanel { FlowDirection = T.Direction, Children = { head, foot, _pages } };
        _check.Click += OnCheck;
        _install.SetResourceReference(StyleProperty, "AccentButtonStyle");
        _install.Click += OnInstall;
    }

    protected override void OnClosed(EventArgs e)
    {
        _closing.Cancel(); // stops a running download; the unfinished file is deleted
        base.OnClosed(e);
    }

#if DEBUG
    public void CheckForTests() => OnCheck(this, new RoutedEventArgs());
#endif

    /// <summary>What happens after an installer was started; by default the program ends, it could not replace its running files.</summary>
    public Action AfterInstall { get; init; } = () => Application.Current.Shutdown();

    public void SelectPage(int index) => _all[Math.Clamp(index, 0, _all.Count - 1)].Tab.IsChecked = true;

    private void AddPage(string title, FrameworkElement page)
    {
        var tab = new RadioButton { Content = title, GroupName = "info" + GetHashCode(), Template = TabTemplate(), Cursor = Cursors.Hand, FontSize = 14, MinWidth = 0 };
        tab.Checked += (_, _) => { foreach (var (t, p) in _all) p.Visibility = t == tab ? Visibility.Visible : Visibility.Collapsed; };
        page.Visibility = Visibility.Collapsed;
        _all.Add((tab, page));
        _tabs.Children.Add(tab);
        _pages.Children.Add(page);
    }

    // ---- Overview and updates ----

    private FrameworkElement Overview(string name, string description, IReadOnlyList<KeyValuePair<string, string>> details)
    {
        var about = new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
        var stack = new StackPanel { Children = { Card(name, about) } };
        if (details.Count > 0)
        {
            var grid = new Grid { ColumnDefinitions = { new() { Width = new GridLength(230) }, new() } };
            foreach (var (row, i) in details.Select((d, i) => (d, i)))
            {
                grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                var key = new TextBlock { Text = row.Key, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 12, 3) };
                key.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
                var value = new TextBlock { Text = row.Value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) };
                Grid.SetRow(key, i); Grid.SetRow(value, i); Grid.SetColumn(value, 1);
                grid.Children.Add(key); grid.Children.Add(value);
            }
            stack.Children.Add(Card(T.S("license"), grid, top: 14));
        }
        if (!AppPackage.IsPackaged) // the Store updates the package
            stack.Children.Add(Card(T.S("updates"), new StackPanel { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { _check, _install } }, _status } }, top: 14));
        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    public void ShowUpdate(UpdateInfo update)
    {
        _update = update;
        _status.Text = T.S("update_available", $"{UpdateFlow.Target.Name} {update.Version}");
        _install.Visibility = Visibility.Visible;
    }

    private async void OnCheck(object sender, RoutedEventArgs e)
    {
        _check.IsEnabled = false;
        try
        {
            if (await UpdateFlow.CheckAsync(_closing.Token) is { } update) ShowUpdate(update);
            else (_update, _status.Text, _install.Visibility) = (null, UpdateFlow.UpToDate, Visibility.Collapsed);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or System.IO.IOException or UnauthorizedAccessException) { _status.Text = T.S("update_failed"); }
        if (IsLoaded) _check.IsEnabled = true;
    }

    /// <summary>An installer closes the program afterwards: it could not replace the running files.</summary>
    private async void OnInstall(object sender, RoutedEventArgs e)
    {
        if (_update is not { } update) return;
        _check.IsEnabled = _install.IsEnabled = false;
        if (await UpdateFlow.RunAsync(this, update, text => _status.Text = text, _closing.Token))
        {
            Close();
            AfterInstall();
            return;
        }
        if (IsLoaded) _check.IsEnabled = _install.IsEnabled = true;
    }

    // ---- Legal texts ----

    private static FrameworkElement TextPage(string text)
    {
        var box = new TextBox
        {
            Text = text.Trim(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            Padding = new Thickness(22, 18, 22, 18), FontSize = 13.5, FlowDirection = FlowDirection.LeftToRight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        TextBlock.SetLineHeight(box, 21);
        return CardFrame(box);
    }

    private sealed record Component(string Name, string Version, string License, string Text)
    {
        /// <summary>The name may break after its dots in the narrow list.</summary>
        public string Display => Name.Replace(".", ".\u200B");
    }

    [GeneratedRegex(@"^={10,}\r?\n(.+?)\r?\n={10,}\r?\n", RegexOptions.Multiline)]
    private static partial Regex ComponentHead();

    /// <summary>legal/third-party.txt: an introduction, then one block per component with a head between two lines of "=".</summary>
    private static (string Intro, List<Component> Items) Components(string text)
    {
        var heads = ComponentHead().Matches(text);
        var items = new List<Component>();
        for (int i = 0; i < heads.Count; i++)
        {
            int start = heads[i].Index + heads[i].Length, end = i + 1 < heads.Count ? heads[i + 1].Index : text.Length;
            var body = text[start..end].Trim();
            var title = heads[i].Groups[1].Value.Trim();
            int space = title.LastIndexOf(' ');
            var license = Regex.Match(body.Length > 400 ? body[..400] : body, @"\b(MIT|Apache|BSD|MPL|ISC)\b", RegexOptions.IgnoreCase) is { Success: true } m
                ? m.Value.ToUpperInvariant() == "APACHE" ? "Apache" : m.Value.ToUpperInvariant() : "–";
            items.Add(new(space > 0 ? title[..space] : title, space > 0 ? title[(space + 1)..] : "", license, Reflow(body)));
        }
        return (heads.Count > 0 ? text[..heads[0].Index].Trim() : text.Trim(), items);
    }

    /// <summary>Joins paragraphs that were broken by hand at a fixed width, so that they wrap with the window; short lines (lists, addresses) stay.</summary>
    private static string Reflow(string text) => string.Join("\n\n", Regex.Split(text.Replace("\r\n", "\n"), @"\n\s*\n").Select(paragraph =>
    {
        var lines = paragraph.Split('\n');
        return lines.Length > 1 && lines[..^1].All(l => l.Trim().Length >= 60) ? string.Join(" ", lines.Select(l => l.Trim())) : paragraph;
    }));

    private static FrameworkElement ThirdParty()
    {
        var (intro, items) = Components(Product.LegalText("third_party"));
        var search = new TextBox { VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties(search, T.S("search"));
        var hint = new TextBlock { Text = T.S("search"), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var searchBox = new Grid { Margin = new Thickness(0, 0, 0, 8), Children = { search, hint } };
        DockPanel.SetDock(searchBox, Dock.Top);
        var count = new TextBlock { FontSize = 12, Margin = new Thickness(4, 8, 0, 0) };
        count.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        DockPanel.SetDock(count, Dock.Bottom);
        var list = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, ItemTemplate = ComponentTemplate() };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);

        var title = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var meta = new TextBlock { FontSize = 12, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
        meta.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var detailHead = new Border { Padding = new Thickness(22, 16, 22, 14), BorderThickness = new Thickness(0, 0, 0, 1), Child = new StackPanel { Children = { title, meta } } };
        detailHead.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        DockPanel.SetDock(detailHead, Dock.Top);
        var body = new TextBox
        {
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontSize = 12.5,
            Padding = new Thickness(18, 12, 18, 12), FlowDirection = FlowDirection.LeftToRight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };

        void Filter()
        {
            var text = search.Text.Trim();
            hint.Visibility = text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
            var shown = items.Where(c => $"{c.Name} {c.License}".Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToList();
            list.ItemsSource = shown;
            count.Text = $"{shown.Count} / {items.Count}";
            if (shown.Count > 0) list.SelectedIndex = 0;
        }
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is Component c) (title.Text, meta.Text, body.Text) = (c.Name, $"{c.Version} · {c.License}", c.Text);
            else (title.Text, meta.Text, body.Text) = (T.S("third_party"), "", intro);
        };
        search.TextChanged += (_, _) => Filter();
        var introText = new TextBlock { Text = intro, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 12) };
        introText.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        Filter();

        var left = new DockPanel { Children = { searchBox, count, list } };
        var right = CardFrame(new DockPanel { Children = { detailHead, body } });
        Grid.SetColumn(right, 2);
        var grid = new Grid { ColumnDefinitions = { new() { Width = new GridLength(300) }, new() { Width = new GridLength(18) }, new() }, Children = { left, right } };
        DockPanel.SetDock(introText, Dock.Top);
        return new DockPanel { Children = { introText, grid } };
    }

    private static DataTemplate ComponentTemplate()
    {
        var pill = new FrameworkElementFactory(typeof(Border));
        pill.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        pill.SetValue(Border.PaddingProperty, new Thickness(7, 1, 7, 1));
        pill.SetValue(Border.MarginProperty, new Thickness(8, 0, 0, 0));
        pill.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
        pill.SetResourceReference(Border.BackgroundProperty, "BrandSoftBrush");
        var license = new FrameworkElementFactory(typeof(TextBlock));
        license.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(Component.License)));
        license.SetValue(TextBlock.FontSizeProperty, 11.0);
        license.SetResourceReference(TextBlock.ForegroundProperty, "BrandTextBrush");
        pill.AppendChild(license);
        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(Component.Display)));
        name.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        name.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        var version = new FrameworkElementFactory(typeof(TextBlock));
        version.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(Component.Version)));
        version.SetValue(TextBlock.FontSizeProperty, 12.0);
        version.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var line = new FrameworkElementFactory(typeof(StackPanel));
        line.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        line.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 0));
        line.AppendChild(version);
        line.AppendChild(pill);
        var root = new FrameworkElementFactory(typeof(StackPanel));
        root.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 3, 2, 3));
        root.AppendChild(name);
        root.AppendChild(line);
        return new DataTemplate { VisualTree = root };
    }

    // ---- Parts ----

    private static void AutomationProperties(UIElement element, string name) => System.Windows.Automation.AutomationProperties.SetName(element, name);

    private static Border Pill(string text, bool strong)
    {
        var label = new TextBlock { Text = text, FontSize = 12, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, FlowDirection = FlowDirection.LeftToRight };
        var pill = new Border { CornerRadius = new CornerRadius(11), Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(0, 0, 6, 6), BorderThickness = new Thickness(1), Child = label };
        pill.SetResourceReference(Border.BackgroundProperty, strong ? "BrandSoftBrush" : "SubtleFillColorSecondaryBrush");
        pill.SetResourceReference(Border.BorderBrushProperty, strong ? "BrandBrush" : "CardStrokeColorDefaultBrush");
        if (!strong) label.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        return pill;
    }

    private static Button Link(string glyph, string text, string target)
    {
        var icon = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "BrandTextBrush");
        var button = new Button
        {
            Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0), ToolTip = target.Replace("mailto:", ""),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, new TextBlock { Text = text, Margin = new Thickness(8, 0, 0, 0) } } },
        };
        button.Click += (_, _) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        return button;
    }

    private static Border Card(string title, UIElement content, double top = 0)
    {
        var head = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) };
        var card = CardFrame(new StackPanel { Children = { head, content } });
        card.Padding = new Thickness(20, 16, 20, 16);
        card.Margin = new Thickness(0, top, 0, 0);
        return card;
    }

    private static Border CardFrame(UIElement content)
    {
        var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = content };
        card.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        return card;
    }

    /// <summary>Tabs as underlined toggle buttons.</summary>
    private static ControlTemplate TabTemplate()
    {
        const string xaml = """
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="RadioButton">
              <Border Background="Transparent" Padding="2,10,2,0" Margin="0,0,26,0">
                <StackPanel>
                  <ContentPresenter x:Name="Text" HorizontalAlignment="Center" TextElement.Foreground="{DynamicResource TextFillColorSecondaryBrush}" />
                  <Border x:Name="Line" Height="3" CornerRadius="1.5" Margin="0,8,0,0" Background="Transparent" />
                </StackPanel>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsChecked" Value="True">
                  <Setter TargetName="Line" Property="Background" Value="{DynamicResource BrandBrush}" />
                  <Setter TargetName="Text" Property="TextElement.Foreground" Value="{DynamicResource TextFillColorPrimaryBrush}" />
                  <Setter TargetName="Text" Property="TextElement.FontWeight" Value="SemiBold" />
                </Trigger>
                <Trigger Property="IsMouseOver" Value="True">
                  <Setter TargetName="Text" Property="TextElement.Foreground" Value="{DynamicResource TextFillColorPrimaryBrush}" />
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """;
        return (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
    }
}
