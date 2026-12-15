using System.IO;
using System.Security.Cryptography;
using System.Windows;
using GrabSHell.App;
using GrabSHell.Core;
using GrabSHell.Core.Agent;
using GrabSHell.Core.Localization;
using Forms = System.Windows.Forms;

namespace GrabSHell.Agent;

/// <summary>Tray program that keeps SSH keys ready for GrabSHell, OpenSSH and PuTTY-compatible programs.</summary>
public partial class App : Application
{
    private readonly List<IDisposable> _services = [];
    private Mutex? _single;
    private AgentWindow? _window;
    private Forms.NotifyIcon? _tray;

    /// <summary>A newer version found by the automatic check; shown in the window and offered in the info window.</summary>
    public Core.Updates.UpdateInfo? Update { get; private set; }

    public KeyAgent Keys { get; }
    public EncryptedList<WebSite> Sites { get; } = new(AppPaths.File("agent-sites.dat"), new DpapiProtector());
    public EncryptedList<StoredKey> Stored { get; } = new(AppPaths.File("agent-keys.dat"), new DpapiProtector());
    public bool GrabSHellActive { get; private set; }
    public bool OpenSshActive { get; private set; }
    public bool PuttyActive { get; private set; }

    public App()
    {
        Keys = new KeyAgent(question => Dispatcher.Invoke(() => Confirm(question)).GetAwaiter().GetResult() == 0, key => Dispatcher.Invoke(() => AskPassphrase(key)).GetAwaiter().GetResult());
        Keys.WebLogin = new(Keys, new WebLoginPrompt(Dispatcher), () =>
        {
            try { return Sites.Load(); }
            catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException) { return []; } // asks again
        }, sites =>
        {
            try { Sites.Save(sites); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // the same
        });
        Keys.Unlocked += () => Dispatcher.BeginInvoke(() => _window?.Refresh());
    }

    private void OnStartup(object sender, StartupEventArgs e)
    {
        bool tray = e.Args.Contains("--tray");
        var id = "GrabSHellAgent-" + Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(AppPaths.DataDirectory)))[..16];
        // A second start only brings the window of the running agent to the front.
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + id + "-show");
        _single = new Mutex(true, @"Local\" + id, out bool first);
        if (!first)
        {
            show.Set();
            Shutdown();
            return;
        }
        DispatcherUnhandledException += (_, x) =>
        {
            Notice.ShowError(x.Exception, "GrabSHellAgent");
            x.Handled = true;
        };
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Dispatcher.BeginInvoke(ShowWindow), null, Timeout.Infinite, false);

        Texts.Initialize();
        Theme.Initialize();
        StartServices();
        // Another agent can still be running now, e.g. Pageant from the autostart: take over as soon as it ends.
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) =>
        {
            if (StartServices()) _window?.Refresh();
            if (GrabSHellActive && OpenSshActive && PuttyActive) timer.Stop();
        };
        timer.Start();
        // Expired keys are also refused without this, but they should not stay in memory.
        var expiry = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        expiry.Tick += (_, _) => { if (Keys.Keys.Count(k => k.IsUnlocked) != _window?.UnlockedCount) _window?.Refresh(); };
        expiry.Start();
        CreateTrayIcon();
        BrowserBridge.Register();
        LoadStoredKeys();
        if (!tray) ShowWindow();
        StartUpdateChecks();
#if DEBUG
        if (Array.IndexOf(e.Args, "--screenshot") is >= 0 and var shot) Dispatcher.BeginInvoke(() => { foreach (var name in new[] { "alex@laptop", "deploy@company" }) Keys.Add(KeyOf(name)); GrabSHellActive = OpenSshActive = PuttyActive = true; AgentKey KeyOf(string name) { var path = System.IO.Path.GetTempFileName(); System.IO.File.WriteAllText(path, Core.Keys.KeyTool.ToOpenSsh(Core.Keys.KeyTool.Generate(Core.Keys.KeyKind.All[0], name), null)); var key = new AgentKey(Core.Keys.KeyTool.Open(path, null), path, name[0] == 'd') { Released = name[0] == 'a' }; System.IO.File.Delete(path); return key; } _window?.Refresh(); if (e.Args.Contains("--window") && _window is { } w) /* only the main window, narrower, for the web site */ { var columns = ((System.Windows.Controls.GridView)w.List.View).Columns; (columns[2].Width, columns[3].Width, columns[4].Width) = (215, 105, 0); (w.Width, w.Height) = (1100, 380); return; } ShowAbout(); _ = new WebLoginDialog("https://portal.example.com", Keys.Keys, Keys.Keys[0]).AskAsync(); DebugShots.Save(e.Args[shot + 1]); });
#endif
    }

    /// <summary>Returns true if something was started that was not running before.</summary>
    private bool StartServices()
    {
        var before = (GrabSHellActive, OpenSshActive, PuttyActive);
        if (!GrabSHellActive) GrabSHellActive = StartPipe(AgentPipeServer.DefaultName);
        if (!OpenSshActive) OpenSshActive = StartPipe(AgentPipeServer.OpenSshName);
        if (!PuttyActive)
        {
            try
            {
                if (PageantWindow.TryCreate(Keys) is { } pageant)
                {
                    _services.Add(pageant);
                    PuttyActive = true;
                }
            }
            catch (System.ComponentModel.Win32Exception) { } // shown as inactive
        }
        return before != (GrabSHellActive, OpenSshActive, PuttyActive);
    }

    private bool StartPipe(string name)
    {
        try { _services.Add(new AgentPipeServer(Keys, name)); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; } // another agent is running
    }

    private void CreateTrayIcon()
    {
        using var icon = GetResourceStream(new Uri("Assets/agent.ico", UriKind.Relative)).Stream;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(T.S("open"), null, (_, _) => ShowWindow());
        menu.Items.Add(T.S("about").Replace("&", "&&"), null, (_, _) => ShowAbout());
        menu.Items.Add(T.S("exit"), null, (_, _) => Shutdown());
        var tray = _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize), Text = "GrabSHellAgent v" + Product.Version.ToString(3), Visible = true, ContextMenuStrip = menu };
        tray.MouseClick += (_, x) => { if (x.Button == Forms.MouseButtons.Left) ShowWindow(); };
        tray.BalloonTipClicked += (_, _) => ShowAbout();
        _services.Add(tray);
    }

    private async void LoadStoredKeys()
    {
        var errors = new List<string>();
        try
        {
            var all = Stored.Load();
            if (all.Exists(k => k.OldPassphrase is not null)) // older versions stored passphrases
            {
                all = await Task.Run(() => all.ConvertAll(k => k.WithoutPassphrase()));
                Stored.Save(all);
            }
            foreach (var stored in all)
            {
                // Decrypting is slow on purpose and must not block the start.
                try { Keys.Add(await Task.Run(stored.Load)); }
                catch (Exception ex) { errors.Add($"{stored.Path}: {ex.Message}"); } // e.g. file moved: the other keys still load
            }
        }
        catch (CryptographicException) { errors.Add(T.S("credentials_unreadable")); }
        _window?.Refresh();
        if (errors.Count > 0)
            Notice.Show(_window, T.S("key_error", string.Join("\n", errors)), title: "GrabSHellAgent");
    }

    private void ShowWindow()
    {
        if (_window is null)
        {
            _window = new AgentWindow(this);
            _window.Closed += (_, _) => _window = null; // the agent keeps running in the tray
        }
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public void ShowAbout() => ProductWindow.OpenFree(_window, "GrabSHellAgent", "Assets/agent.ico", T.S("agent_about"), Update);

    /// <summary>
    /// The agent often runs for days, so it looks again every few hours; the interval of the settings (shared with GrabSHell)
    /// decides whether the server is asked at all. GrabSHell and the agent of one installation share the result, so only one asks. Silent without internet; a found update is announced once in the tray.
    /// </summary>
    private void StartUpdateChecks()
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) }; // not during the login
        timer.Tick += async (_, _) =>
        {
            timer.Interval = TimeSpan.FromHours(6);
            if (AppPackage.IsPackaged) return; // the Store updates the package
            var interval = AppSettings.Load().Updates;
            if (Update is not null || interval == Core.Updates.UpdateInterval.Never) return;
            if (!UpdateFlow.Checker.IsDue(interval, DateOnly.FromDateTime(DateTime.Today))) Update = UpdateFlow.Checker.Cached(Product.Version); // checked by GrabSHell
            else
                try { Update = await UpdateFlow.CheckAsync(); }
                catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or UnauthorizedAccessException) { return; }
            if (Update is not { } update) return;
            _window?.ShowUpdate(update);
            _tray?.ShowBalloonTip(15000, T.S("update_available", $"{UpdateFlow.Target.Name} {update.Version}"), T.S("update_click"), Forms.ToolTipIcon.Info);
        };
        timer.Start();
    }

    /// <summary>Not modal, so that questions about different keys do not wait for each other.</summary>
    private Task<Renci.SshNet.PrivateKeyFile?> AskPassphrase(AgentKey key)
    {
        var result = new TaskCompletionSource<Renci.SshNet.PrivateKeyFile?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var dialog = new PassphraseDialog(key);
        dialog.Closed += (_, _) =>
        {
            if (dialog.Key is not null && key.Retention != dialog.Retention)
            {
                key.Retention = dialog.Retention;
                UpdateStored(key);
            }
            result.SetResult(dialog.Key);
        };
        dialog.Show();
        return result.Task;
    }

    /// <summary>Saves the order of the list. Entries whose file could not be loaded keep their order behind the others.</summary>
    public void SaveOrder()
    {
        try
        {
            var order = Keys.Keys.Select(k => k.Path).ToList();
            int Rank(StoredKey entry) => order.FindIndex(p => string.Equals(p, entry.Path, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i ? i : int.MaxValue;
            Stored.Save([.. Stored.Load().OrderBy(Rank)]); // OrderBy is stable
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException) { } // applies until the agent ends
    }

    /// <summary>Saves changed settings of a key that is in the list.</summary>
    public void UpdateStored(AgentKey key)
    {
        try
        {
            var stored = Stored.Load();
            int index = stored.FindIndex(k => string.Equals(k.Path, key.Path, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return;
            stored[index] = StoredKey.From(key);
            Stored.Save(stored);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException) { } // applies until the agent ends
    }

    /// <summary>Stays in front, like the question for a passphrase. Says who asks and for what, so that a question at the wrong moment stands out.</summary>
    private static Task<int> Confirm(SignQuestion question) => new Notice(null, T.S("agent_question", SignData.Clean(question.Key.Name)), "GrabSHellAgent", NoticeKind.Question,
        [T.S("yes"), T.S("no")], 1, Details(question))
    {
        Owner = null, Topmost = true, ShowInTaskbar = true, WindowStartupLocation = WindowStartupLocation.CenterScreen,
    }.AskAsync();

    private static string Details(SignQuestion question)
    {
        var lines = new List<string> { question.Key.Fingerprint, "", T.S("agent_program", question.Client ?? T.S("agent_program_unknown")) };
        if (question.User is { } user) lines.Add($"{T.S("user")}: {user}");
        if (question.Namespace is { } space) lines.Add(T.S("agent_signature", space.Length > 0 ? space : "?"));
        return string.Join("\n", lines);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        foreach (var service in _services) service.Dispose();
        foreach (var key in Keys.Keys) key.Dispose();
        base.OnExit(e);
    }
}
