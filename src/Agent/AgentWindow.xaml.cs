using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using GrabSHell.App;
using GrabSHell.Core.Agent;
using GrabSHell.Core;
using GrabSHell.Core.Keys;
using GrabSHell.Core.Updates;

namespace GrabSHell.Agent;

public partial class AgentWindow : Window
{
    /// <summary>One line of the list, as it was at the last refresh.</summary>
    private sealed record Row(AgentKey Key, bool Unlocked, string State, int Position)
    {
        public bool Protected => Key.Retention is not null;
        public IReadOnlyDictionary<KeyRetention, string> Retentions => PassphraseDialog.Retentions;

        public static Row From(AgentKey key, int index)
        {
            var remaining = key.Remaining;
            bool unlocked = key.IsUnlocked;
            return new(key, unlocked, !unlocked ? T.S("key_locked") : remaining is { } time ? T.S("key_until", (DateTime.Now + time).ToString("t")) : T.S("key_ready"), index + 1);
        }
    }

    private readonly App _app;

    public AgentWindow(App app)
    {
        InitializeComponent();
        ((FrameworkElement)Content).FlowDirection = T.Direction;
        _app = app;
        Title = "GrabSHellAgent v" + Product.Version.ToString(3);
        VersionButton.Content = "v" + Product.Build;
        AutostartBox.IsChecked = Autostart.Enabled;
        UpdateBox.ItemsSource = new Dictionary<UpdateInterval, string>
        {
            [UpdateInterval.Daily] = T.S("update_daily"), [UpdateInterval.Weekly] = T.S("update_weekly"),
            [UpdateInterval.Monthly] = T.S("update_monthly"), [UpdateInterval.Never] = T.S("update_never"),
        };
        UpdateBox.SelectedValue = AppSettings.Load().Updates;
        UpdateBox.SelectionChanged += (_, _) => (AppSettings.Load() with { Updates = (UpdateInterval)UpdateBox.SelectedValue }).Save();
        if (app.Update is { } update) ShowUpdate(update);
        if (AppPackage.IsPackaged) UpdateLabel.Visibility = UpdateBox.Visibility = Visibility.Collapsed; // the Store updates the package
        Refresh();
    }

    /// <summary>The version button becomes the way to the update.</summary>
    public void ShowUpdate(UpdateInfo update)
    {
        VersionButton.Content = T.S("update_available", update.Version);
        VersionButton.SetResourceReference(StyleProperty, "AccentButtonStyle");
    }

    private AgentKey? Selected => (List.SelectedItem as Row)?.Key;
    /// <summary>Number of usable keys that the list shows.</summary>
    public int UnlockedCount => List.Items.Cast<Row>().Count(r => r.Unlocked);

    public void Refresh()
    {
        static string Mark(bool on) => on ? "✓" : "✗";
        StatusText.Text = $"GrabSHell {Mark(_app.GrabSHellActive)} · OpenSSH {Mark(_app.OpenSshActive)} · PuTTY {Mark(_app.PuttyActive)}";
        StatusText.ToolTip = _app.GrabSHellActive && _app.OpenSshActive && _app.PuttyActive ? null : T.S("agent_busy");
        var selected = Selected;
        var rows = _app.Keys.Keys.Select((key, index) => Row.From(key, index)).ToList();
        List.ItemsSource = rows;
        List.SelectedItem = rows.Find(r => r.Key == selected);
        OnSelect(this, null);
    }

    private void OnSelect(object sender, SelectionChangedEventArgs? e)
    {
        CopyButton.IsEnabled = RemoveButton.IsEnabled = Selected is not null;
        UpButton.IsEnabled = List.SelectedIndex > 0;
        DownButton.IsEnabled = List.SelectedIndex >= 0 && List.SelectedIndex < List.Items.Count - 1;
        LockButton.IsEnabled = List.SelectedItem is Row { Protected: true, Unlocked: true };
    }

    /// <summary>Keys without a passphrase are added at once. A passphrase is also tried for the following files.</summary>
    private async void OnAdd(object sender, RoutedEventArgs e)
    {
        var errors = new List<string>();
        PassphraseDialog? last = null;
        AddButton.IsEnabled = false;
        foreach (var path in KeyFileDialog.AskMany(this))
        {
            try
            {
                // Decrypting is slow on purpose and must not block the window.
                if (await Task.Run(() => KeyTool.OpenPlain(path)) is { } plain)
                {
                    Add(new AgentKey(plain, path, false));
                    continue;
                }
            }
            catch (Exception ex) { errors.Add($"{path}: {ex.Message}"); continue; } // not a key, missing permissions

            if (last is { Passphrase: var passphrase, Confirm: var confirm, Retention: var retention })
            {
                try
                {
                    Add(await Task.Run(() => AgentKey.Unlocked(KeyTool.Open(path, passphrase), path, confirm, retention)));
                    continue;
                }
                catch (Exception) { } // another passphrase: ask
            }
            if (!IsLoaded) return; // closed in the meantime
            var dialog = new PassphraseDialog(path) { Owner = this };
            dialog.ShowDialog();
            if (dialog.Key is not { } opened) continue; // skips only this file
            Add(AgentKey.Unlocked(opened, path, dialog.Confirm, dialog.Retention));
            last = dialog;
        }
        AddButton.IsEnabled = true;
        if (errors.Count > 0) Notice.Show(this, T.S("key_error", string.Join("\n", errors)), title: "GrabSHellAgent");
    }

    private void Add(AgentKey key)
    {
        _app.Keys.Add(key);
        Store(key.Path, StoredKey.From(key));
        Refresh();
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        var box = (CheckBox)sender;
        if (box.DataContext is not Row { Key: var key } || key.Confirm == box.IsChecked) return; // only displayed, not changed
        key.Confirm = box.IsChecked == true;
        _app.UpdateStored(key);
    }

    private void OnReleased(object sender, RoutedEventArgs e)
    {
        var box = (CheckBox)sender;
        if (box.DataContext is not Row { Key: var key } || key.Released == box.IsChecked) return; // only displayed, not changed
        key.Released = box.IsChecked == true;
        _app.UpdateStored(key);
    }

    private void OnRetention(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { DataContext: Row { Key: var key }, SelectedValue: KeyRetention retention } || key.Retention == retention) return;
        key.Retention = retention;
        _app.UpdateStored(key);
        Dispatcher.BeginInvoke(Refresh); // not while the list is being operated
    }

    /// <summary>The order in which the keys are offered: servers often give up after about six refused keys.</summary>
    private void OnMove(object sender, RoutedEventArgs e) => Move(int.Parse((string)((Button)sender).Tag));

    private void OnListKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Alt) return;
        var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        if (key is not (System.Windows.Input.Key.Up or System.Windows.Input.Key.Down)) return;
        e.Handled = true;
        Move(key == System.Windows.Input.Key.Up ? -1 : 1);
    }

    private void Move(int offset)
    {
        if (Selected is not { } key || !_app.Keys.Move(key, offset)) return;
        _app.SaveOrder();
        Refresh();
        (List.ItemContainerGenerator.ContainerFromItem(List.SelectedItem) as ListViewItem)?.Focus();
    }

    private void OnLock(object sender, RoutedEventArgs e)
    {
        Selected?.LockNow();
        Refresh();
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } key) return;
        _app.Keys.Remove(key);
        Store(key.Path, null);
        key.Dispose();
        Refresh();
    }

    private void Store(string path, StoredKey? entry)
    {
        List<StoredKey> stored;
        try { stored = _app.Stored.Load(); }
        catch (CryptographicException) { stored = []; } // Save keeps the unreadable file as a backup
        int place = stored.FindIndex(k => string.Equals(k.Path, path, StringComparison.OrdinalIgnoreCase));
        int removed = stored.RemoveAll(k => string.Equals(k.Path, path, StringComparison.OrdinalIgnoreCase));
        if (entry is not null) stored.Insert(place < 0 ? stored.Count : place, entry); // a key added again keeps its place
        if (entry is not null || removed > 0) _app.Stored.Save(stored);
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (Selected is { } key) WindowsClipboard.Set(key.PublicLine);
    }

    private void OnSites(object sender, RoutedEventArgs e) => new WebSitesWindow(_app.Sites) { Owner = this, Icon = Icon }.ShowDialog();

    private void OnAbout(object sender, RoutedEventArgs e) => _app.ShowAbout();

    private void OnAutostart(object sender, RoutedEventArgs e) => Autostart.Enabled = AutostartBox.IsChecked == true;
}
