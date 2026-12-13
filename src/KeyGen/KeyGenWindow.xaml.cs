using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Windows;
using GrabSHell.App;
using GrabSHell.Core.Keys;
using Microsoft.Win32;
using Renci.SshNet;

namespace GrabSHell.KeyGen;

public partial class KeyGenWindow : Window
{
    private PrivateKeyFile? _key;

    public KeyGenWindow()
    {
        InitializeComponent();
        ((FrameworkElement)Content).FlowDirection = T.Direction;
        Title = "GrabKEYgen v" + Product.Version.ToString(3);
        VersionButton.Content = "v" + Product.Build;
        Logo.Source = System.Windows.Media.Imaging.BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/keygen.ico"), System.Windows.Media.Imaging.BitmapCreateOptions.None,
            System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth);
        Entropy.Completed += Create;
        KindBox.ItemsSource = KeyKind.All;
        KindBox.SelectedIndex = 0;
        CommentBox.Text = $"{Environment.UserName}@{Environment.MachineName}";
        SaveOpenSshButton.Content = T.S("save") + " (OpenSSH) …";
        SavePpkButton.Content = T.S("save") + " (.ppk) …";
    }

    /// <summary>Runs slow key operations in the background and shows errors in the window.</summary>
    private async Task Work(Func<PrivateKeyFile> create)
    {
        GenerateButton.IsEnabled = OpenButton.IsEnabled = SavePanel.IsEnabled = CopyButton.IsEnabled = false;
        (Busy.IsIndeterminate, Busy.Visibility) = (true, Visibility.Visible); // a long RSA key takes some seconds
        MessageText.Text = "";
        try
        {
            var key = await Task.Run(create);
            _key?.Dispose();
            _key = key;
            PublicBox.Text = KeyTool.PublicLine(key);
            FingerprintBox.Text = KeyTool.Fingerprint(KeyTool.PublicBlob(key));
        }
        catch (Exception ex) { MessageText.Text = T.S("key_error", ex.Message); }
        GenerateButton.IsEnabled = OpenButton.IsEnabled = true;
        (Busy.IsIndeterminate, Busy.Visibility) = (false, Visibility.Hidden);
        SavePanel.IsEnabled = CopyButton.IsEnabled = _key is not null;
    }

    /// <summary>First click: collect movements of the mouse. They go into the key as soon as there are enough, or with a second click.</summary>
    private async void OnGenerate(object sender, RoutedEventArgs e)
    {
        if (Entropy.IsCollecting) { Create(); return; }
        OpenButton.IsEnabled = SavePanel.IsEnabled = CopyButton.IsEnabled = GenerateButton.IsEnabled = false;
        PublicBox.Text = FingerprintBox.Text = MessageText.Text = "";
        GenerateButton.Content = T.S("entropy_skip");
        Entropy.Start();
        await Task.Delay(700); // a double click must not skip it
        if (Entropy.IsCollecting) GenerateButton.IsEnabled = true;
    }

    private async void Create()
    {
        var extra = Entropy.Take();
        GenerateButton.Content = T.S("generate");
        var (kind, comment) = ((KeyKind)KindBox.SelectedItem, CommentBox.Text.Trim());
        await Work(() => KeyTool.Generate(kind, comment, extra));
    }

    private async void OnOpen(object sender, RoutedEventArgs e)
    {
        if (KeyFileDialog.Ask(this) is not { } path) return;
        var passphrase = PassphraseBox.Password; // an encrypted key needs the passphrase entered below
        await Work(() => KeyTool.Open(path, passphrase));
    }

#if DEBUG
    /// <summary>Goes through the steps and returns what happened.</summary>
    internal async Task<string> Demo(string file)
    {
        string State(string step) => $"{step}: collecting {Entropy.IsCollecting}, button '{GenerateButton.Content}' {GenerateButton.IsEnabled}, save {SavePanel.IsEnabled}, key {FingerprintBox.Text.Length > 0}\n";
        void Move(int from, int to) { for (int i = from; i < to; i++) Entropy.Add(new Point(330 + 300 * Math.Sin(i / 23.0), 52 + 40 * Math.Cos(i / 7.0))); }
        CommentBox.Text = "alex@laptop";
        Move(0, 500);
        var log = State("mouse before the click");
        OnGenerate(this, new());
        log += State("click");
        await Task.Delay(900);
        Move(0, 250);
        log += State("250 movements");
        await DebugShots.SaveOpen(file + ".collecting");
        Move(250, 420);
        log += State("enough movements");
        await Task.Delay(1500);
        log += State("after it");
        var first = FingerprintBox.Text;
        OnGenerate(this, new());
        await Task.Delay(900);
        OnGenerate(this, new());
        await Task.Delay(1500);
        return log + State("skipped") + $"another key: {first != FingerprintBox.Text}\n";
    }
#endif

    internal void OnAbout(object sender, RoutedEventArgs e) => ProductWindow.OpenFree(this, "GrabKEYgen", "Assets/keygen.ico", T.S("keygen_about"));

    private void OnCopy(object sender, RoutedEventArgs e) => WindowsClipboard.Set(PublicBox.Text);

    private void OnSaveOpenSsh(object sender, RoutedEventArgs e) =>
        Save(T.S("all_files") + "|*.*", "id_" + KeyTool.TypeOf(KeyTool.PublicBlob(_key!)) switch
        {
            "ssh-ed25519" => "ed25519", "ssh-rsa" => "rsa", _ => "ecdsa",
        }, KeyTool.ToOpenSsh, withPublic: true);

    private void OnSavePpk(object sender, RoutedEventArgs e) => Save(T.S("putty_keys") + "|*.ppk", "key.ppk", KeyTool.ToPpk, withPublic: false);

    private void Save(string filter, string name, Func<PrivateKeyFile, string?, string> export, bool withPublic)
    {
        MessageText.Text = "";
        var passphrase = PassphraseBox.Password;
        if (passphrase != RepeatBox.Password) { MessageText.Text = T.S("passphrase_mismatch"); return; }
        if (passphrase.Length == 0 && !Notice.Confirm(this, T.S("passphrase_empty"), NoticeKind.Warning, "GrabKEYgen")) return;

        var dialog = new SaveFileDialog { Filter = filter, FileName = name, DefaultDirectory = SaveFolder.Default, CreateTestFile = false };
        var ssh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        if (Directory.Exists(ssh)) dialog.InitialDirectory = ssh;
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            WritePrivate(dialog.FileName, export(_key!, passphrase));
            if (withPublic) File.WriteAllText(dialog.FileName + ".pub", PublicBox.Text + "\n");
            MessageText.Text = T.S("key_saved", dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageText.Text = SaveFolder.Explain(ex, dialog.FileName); }
    }

    /// <summary>Only the current user gets access; OpenSSH refuses private keys that others can read.</summary>
    private static void WritePrivate(string path, string content)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        using var me = WindowsIdentity.GetCurrent();
        security.AddAccessRule(new FileSystemAccessRule(me.User!, FileSystemRights.FullControl, AccessControlType.Allow));
        var temp = path + ".tmp";
        File.Delete(temp);
        using (var stream = new FileInfo(temp).Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, security))
            stream.Write(Encoding.UTF8.GetBytes(content));
        File.Move(temp, path, overwrite: true); // the dialog has already asked before overwriting
    }
}
