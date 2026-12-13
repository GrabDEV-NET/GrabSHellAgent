using System.IO;
using System.Windows;
using GrabSHell.App;
using GrabSHell.Core.Agent;
using GrabSHell.Core.Keys;
using Renci.SshNet;

namespace GrabSHell.Agent;

/// <summary>Asks for the passphrase when a key is added, and when a program wants to use a locked key.</summary>
public partial class PassphraseDialog : Window
{
    private readonly Func<string, PrivateKeyFile> _open;

    /// <summary>The decrypted key, or null if the user has cancelled. Belongs to the caller.</summary>
    public PrivateKeyFile? Key { get; private set; }
    public string Passphrase => PassphraseBox.Password;
    public KeyRetention Retention => (KeyRetention)RetentionBox.SelectedValue;
    public bool Confirm => ConfirmBox.IsChecked == true;

    public static IReadOnlyDictionary<KeyRetention, string> Retentions { get; } = new Dictionary<KeyRetention, string>
    {
        [KeyRetention.EveryUse] = T.S("keep_never"), [KeyRetention.Minutes30] = "30 min", [KeyRetention.Hours2] = "2 h",
        [KeyRetention.Hours4] = "4 h", [KeyRetention.Hours8] = "8 h", [KeyRetention.UntilExit] = T.S("keep_exit"),
    };

    private PassphraseDialog(Func<string, PrivateKeyFile> open, KeyRetention retention)
    {
        InitializeComponent();
        ((FrameworkElement)Content).FlowDirection = T.Direction;
        _open = open;
        RetentionBox.ItemsSource = Retentions;
        RetentionBox.SelectedValue = Retentions.ContainsKey(retention) ? retention : KeyRetention.EveryUse;
        Loaded += (_, _) => PassphraseBox.Focus();
    }

    /// <summary>For adding a key file.</summary>
    public PassphraseDialog(string path) : this(passphrase => KeyTool.Open(path, passphrase), AgentKey.DefaultRetention)
    {
        KeyText.Text = Path.GetFileName(path);
        KeyText.ToolTip = path;
    }

    /// <summary>For a program that wants to use the key. Stays in front, because the agent has no window of its own then.</summary>
    public PassphraseDialog(AgentKey key) : this(key.Open, key.Retention ?? AgentKey.DefaultRetention)
    {
        Title = "GrabSHellAgent";
        KeyText.Text = T.S("agent_unlock", key.Name);
        KeyText.ToolTip = key.Path;
        FingerprintText.Text = key.Fingerprint;
        FingerprintText.Visibility = Visibility.Visible;
        ConfirmBox.Visibility = Visibility.Collapsed;
        OkButton.Content = "OK";
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = ShowInTaskbar = true;
        Loaded += (_, _) => Activate();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private async void OnOk(object sender, RoutedEventArgs e)
    {
        OkButton.IsEnabled = RetentionBox.IsEnabled = false;
        ErrorText.Text = "";
        var passphrase = Passphrase;
        try
        {
            var key = await Task.Run(() => _open(passphrase)); // slow on purpose
            if (!IsVisible) { key.Dispose(); return; } // cancelled in the meantime
            Key = key;
            Close();
        }
        catch (Exception ex)
        {
            // The library reports a wrong passphrase in many different ways, depending on the format.
            ErrorText.Text = ex is IOException or UnauthorizedAccessException or FormatException ? T.S("key_error", ex.Message) : T.S("passphrase_wrong");
            OkButton.IsEnabled = RetentionBox.IsEnabled = true;
            PassphraseBox.SelectAll();
            PassphraseBox.Focus();
        }
    }
}
