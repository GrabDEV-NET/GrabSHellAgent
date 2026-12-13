using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GrabSHell.App;

internal enum NoticeKind { Info, Question, Warning, Error }

/// <summary>Messages and questions in the design of the program, instead of those of Windows.</summary>
internal sealed class Notice : Window
{
    private static bool _showingError;
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };

    /// <summary>Index of the chosen button. Escape and closing the window choose the safe one.</summary>
    public int Choice { get; private set; }

    /// <param name="safe">The button for Enter and Escape, so that nothing happens by accident.</param>
    /// <param name="details">Shown in a box of its own, e.g. a fingerprint or the text to be pasted. Can come from elsewhere.</param>
    public Notice(Window? owner, string text, string title, NoticeKind kind, string[] buttons, int safe, string? details = null)
    {
        Choice = safe;
        (Title, Width, SizeToContent, ResizeMode, ShowInTaskbar) = (title, 510, SizeToContent.Height, ResizeMode.NoResize, false);
        owner ??= Application.Current?.MainWindow;
        if (owner is { IsVisible: true } && owner != this) (Owner, Icon, WindowStartupLocation) = (owner, owner.Icon, WindowStartupLocation.CenterOwner);
        else (Topmost, ShowInTaskbar, WindowStartupLocation) = (true, true, WindowStartupLocation.CenterScreen);

        var message = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21, VerticalAlignment = VerticalAlignment.Center };
        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { message } };
        if (!string.IsNullOrEmpty(details)) content.Children.Add(DetailsBox(details));
        var symbol = Symbol(kind);
        DockPanel.SetDock(symbol, Dock.Left);
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            var button = new Button { Content = new TextBlock { Text = buttons[i] }, MinWidth = 92, Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0), IsDefault = i == safe, IsCancel = i == safe };
            AutomationProperties.SetName(button, buttons[i]);
            if (i == safe) button.SetResourceReference(StyleProperty, "AccentButtonStyle");
            button.Click += (_, _) => { Choice = index; Close(); };
            _buttons.Children.Add(button);
        }
        Content = new StackPanel
        {
            Margin = new Thickness(22), FlowDirection = T.Direction,
            Children = { new DockPanel { Children = { symbol, new ScrollViewer { Content = content, MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } } }, _buttons },
        };
        Loaded += (_, _) => _buttons.Children[safe].Focus();
    }

    private static Border Symbol(NoticeKind kind)
    {
        var glyph = new TextBlock
        {
            Text = kind switch { NoticeKind.Info => "", NoticeKind.Question => "", NoticeKind.Warning => "", _ => "" },
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 21, FlowDirection = FlowDirection.LeftToRight,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var circle = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top, Child = glyph };
        if (kind is NoticeKind.Info or NoticeKind.Question)
        {
            glyph.SetResourceReference(TextBlock.ForegroundProperty, "BrandTextBrush");
            circle.SetResourceReference(Border.BackgroundProperty, "BrandSoftBrush");
        }
        else
        {
            var color = (kind, Theme.IsDark) switch
            {
                (NoticeKind.Warning, true) => Color.FromRgb(0xFF, 0xB8, 0x3D), (NoticeKind.Warning, false) => Color.FromRgb(0x9A, 0x5B, 0x00),
                (_, true) => Color.FromRgb(0xFF, 0x7B, 0x7F), _ => Color.FromRgb(0xC4, 0x2B, 0x32),
            };
            glyph.Foreground = new SolidColorBrush(color);
            circle.Background = new SolidColorBrush(Color.FromArgb(0x2C, color.R, color.G, color.B));
        }
        return circle;
    }

    private static Border DetailsBox(string details)
    {
        const int limit = 20_000; // a long text would take a long time to lay out
        var text = new TextBlock
        {
            Text = ShowHidden(details.Length > limit ? details[..limit] + "\n…" : details), FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap, FlowDirection = FlowDirection.LeftToRight,
        };
        var box = new Border
        {
            Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(12, 9, 4, 9), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
            Child = new ScrollViewer { Content = text, MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        };
        box.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        box.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        return box;
    }

    /// <summary>Control characters and marks that change the order of a text become visible, so that it cannot look harmless.</summary>
    private static string ShowHidden(string text) => string.Concat(text.ReplaceLineEndings("\n").Select(c =>
        c is '\n' or '\t' ? c : c < ' ' ? (char)(0x2400 + c) : char.IsControl(c) || Core.Files.LocalName.IsDirectionMark(c) ? '\uFFFD' : c));

    /// <summary>For questions that appear by themselves: what is being typed at that moment must not answer them.</summary>
    public Task<int> AskAsync(CancellationToken ct = default)
    {
        var result = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _buttons.IsEnabled = false;
        var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        delay.Tick += (_, _) =>
        {
            delay.Stop();
            _buttons.IsEnabled = true;
            foreach (Button button in _buttons.Children) if (button.IsCancel) button.Focus();
        };
        // Somebody who goes on typing has not read the question yet: only a pause enables the buttons.
        // Arrow keys belong to typing as well, so the other buttons are only reached with Tab or the mouse.
        PreviewKeyDown += (_, e) =>
        {
            e.Handled = !_buttons.IsEnabled || e.Key is System.Windows.Input.Key.Left or System.Windows.Input.Key.Right or System.Windows.Input.Key.Up or System.Windows.Input.Key.Down;
            if (_buttons.IsEnabled) return;
            delay.Stop();
            delay.Start();
        };
        var cancel = ct.Register(() => Dispatcher.BeginInvoke(Close));
        Closed += (_, _) =>
        {
            delay.Stop();
            cancel.Dispose();
            result.TrySetResult(Choice);
        };
        Show();
        Activate();
        delay.Start();
        return result.Task;
    }

    public static void Show(Window? owner, string text, NoticeKind kind = NoticeKind.Warning, string title = "GrabSHell") =>
        new Notice(owner, text, title, kind, ["OK"], 0).ShowDialog();

    /// <summary>Enter and Escape mean "No".</summary>
    public static bool Confirm(Window? owner, string text, NoticeKind kind = NoticeKind.Question, string title = "GrabSHell", string? details = null)
    {
        var notice = new Notice(owner, text, title, kind, [T.S("yes"), T.S("no")], 1, details);
        notice.ShowDialog();
        return notice.Choice == 0;
    }

    /// <summary>For unexpected errors. These can also concern the windows themselves, so Windows shows the message if this one fails.</summary>
    public static void ShowError(Exception error, string title)
    {
        if (!_showingError)
        {
            _showingError = true;
            try
            {
                Show(null, error.Message, NoticeKind.Error, title);
                return;
            }
            catch (Exception) { }
            finally { _showingError = false; }
        }
        MessageBox.Show(error.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
