using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GrabSHell.App;
using GrabSHell.Core;
using GrabSHell.Core.Agent;

namespace GrabSHell.Agent;

/// <summary>The questions for logins on web sites. Called by the threads that serve the agent.</summary>
internal sealed class WebLoginPrompt(Dispatcher dispatcher) : IWebLoginPrompt
{
    public AgentKey? ChooseKey(string origin, IReadOnlyList<AgentKey> keys, AgentKey? last) =>
        dispatcher.Invoke(() => new WebLoginDialog(origin, keys, last).AskAsync()).GetAwaiter().GetResult();

    public bool Connect(string origin, string nameSpace, string message, IReadOnlyList<string> others) => dispatcher.Invoke(() =>
    {
        bool known = others.Count > 0;
        var text = known ? T.S("web_connect_other", origin, nameSpace, string.Join(", ", others)) : T.S("web_connect", origin, nameSpace);
        return new Notice(null, text, "GrabSHellAgent", known ? NoticeKind.Warning : NoticeKind.Question, [T.S("yes"), T.S("no")], 1, message)
        {
            Owner = null, Topmost = true, ShowInTaskbar = true, WindowStartupLocation = WindowStartupLocation.CenterScreen,
        }.AskAsync();
    }).GetAwaiter().GetResult() == 0;
}

/// <summary>Shows the address of the page and lets the user choose a key.</summary>
internal sealed class WebLoginDialog : Window
{
    private readonly ListBox _list = new() { MaxHeight = 300, Margin = new Thickness(0, 14, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly Button _ok = new() { Content = T.S("web_login"), IsDefault = true, MinWidth = 110, IsEnabled = false };
    private AgentKey? _result;

    public WebLoginDialog(string origin, IReadOnlyList<AgentKey> keys, AgentKey? last)
    {
        (Title, Width, SizeToContent, ResizeMode, Topmost, WindowStartupLocation) = ("GrabSHellAgent", 520, SizeToContent.Height, ResizeMode.NoResize, true, WindowStartupLocation.CenterScreen);
        var frames = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/agent.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
        Icon = frames[0];
        var logo = new Image { Source = frames.MaxBy(f => f.PixelWidth), Width = 52, Height = 52, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        DockPanel.SetDock(logo, Dock.Left);
        // The address is never shortened: its end is the part that counts.
        var site = new TextBlock { Text = origin, FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0) };
        site.SetResourceReference(TextBlock.ForegroundProperty, "BrandTextBrush");
        var head = new DockPanel { Children = { logo, new StackPanel { Children = { new TextBlock { Text = T.S("web_question"), TextWrapping = TextWrapping.Wrap }, site } } } };
        foreach (var key in keys)
        {
            var item = new ListBoxItem
            {
                Tag = key, Padding = new Thickness(10, 7, 10, 7),
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = key.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = $"{key.Type} · {key.Fingerprint}", FontSize = 12, Opacity = 0.8, TextTrimming = TextTrimming.CharacterEllipsis, FlowDirection = FlowDirection.LeftToRight },
                    },
                },
            };
            System.Windows.Automation.AutomationProperties.SetName(item, key.Name);
            item.IsSelected = key == last || keys.Count == 1;
            _list.Items.Add(item);
        }
        _ok.SetResourceReference(StyleProperty, "AccentButtonStyle");
        _ok.Click += (_, _) => { _result = (_list.SelectedItem as ListBoxItem)?.Tag as AgentKey; Close(); };
        var cancel = new Button { Content = T.S("cancel"), IsCancel = true, MinWidth = 92, Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(22), FlowDirection = T.Direction,
            Children = { head, _list, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0), Children = { cancel, _ok } } },
        };
    }

    public Task<AgentKey?> AskAsync()
    {
        var result = new TaskCompletionSource<AgentKey?>(TaskCreationOptions.RunContinuationsAsynchronously);
        // What is being typed while the window appears must not answer it.
        var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        void Update() => _ok.IsEnabled = !delay.IsEnabled && _list.SelectedItem is not null;
        delay.Tick += (_, _) => { delay.Stop(); Update(); (_list.SelectedItem as ListBoxItem ?? (UIElement)_list).Focus(); };
        PreviewKeyDown += (_, e) =>
        {
            if (!delay.IsEnabled) return;
            e.Handled = true;
            delay.Stop();
            delay.Start();
        };
        _list.SelectionChanged += (_, _) => Update();
        Closed += (_, _) => { delay.Stop(); result.TrySetResult(_result); };
        delay.Start();
        Show();
        Activate();
        return result.Task;
    }
}

/// <summary>Sites that may ask for signatures, with the possibility to remove them.</summary>
internal sealed class WebSitesWindow : Window
{
    public WebSitesWindow(EncryptedList<WebSite> sites)
    {
        (Title, Width, Height, MinWidth, MinHeight, WindowStartupLocation, ShowInTaskbar) = (T.S("web_sites"), 560, 400, 400, 300, WindowStartupLocation.CenterOwner, false);
        var list = new ListBox();
        var remove = new Button { Content = T.S("remove"), IsEnabled = false, Margin = new Thickness(0, 0, 8, 0) };
        var close = new Button { Content = T.S("close"), IsCancel = true, MinWidth = 92 };
        var hint = new TextBlock { Text = T.S("web_sites_hint"), TextWrapping = TextWrapping.Wrap, Opacity = 0.8, Margin = new Thickness(0, 0, 0, 12) };
        void Refresh()
        {
            list.Items.Clear();
            foreach (var site in Read()) list.Items.Add(new ListBoxItem { Tag = site, Content = new TextBlock { Text = $"{site.Origin}  ({site.Namespace})", FlowDirection = FlowDirection.LeftToRight } });
        }
        List<WebSite> Read()
        {
            try { return sites.Load(); }
            catch (CryptographicException) { return []; }
        }
        list.SelectionChanged += (_, _) => remove.IsEnabled = list.SelectedItem is not null;
        remove.Click += (_, _) =>
        {
            if (list.SelectedItem is not ListBoxItem { Tag: WebSite site }) return;
            sites.Save(Read().Where(s => s != site));
            Refresh();
        };
        close.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), Children = { remove, close } };
        DockPanel.SetDock(hint, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = new DockPanel { Margin = new Thickness(18), FlowDirection = T.Direction, Children = { hint, buttons, list } };
        Refresh();
    }
}
