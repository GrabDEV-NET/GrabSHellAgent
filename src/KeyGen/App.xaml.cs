using System.Windows;
using GrabSHell.App;
using GrabSHell.Core.Localization;

namespace GrabSHell.KeyGen;

public partial class App : Application
{
    private async void OnStartup(object sender, StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, x) =>
        {
            Notice.ShowError(x.Exception, "GrabKEYgen");
            x.Handled = true;
        };
        Texts.Initialize();
        Theme.Initialize();
        var window = new KeyGenWindow();
        window.Show();
#if DEBUG
        // Screenshots for docs and web site: a neutral comment instead of the real "user@computer"
        if (Array.IndexOf(e.Args, "--comment") is >= 0 and var comment && comment + 1 < e.Args.Length) window.CommentBox.Text = e.Args[comment + 1];
        int shot = Array.IndexOf(e.Args, "--screenshot");
        if (shot >= 0 && e.Args.Contains("--about")) // update check against the real server
        {
            window.OnAbout(window, new RoutedEventArgs());
            ProductWindow.CheckForTests();
            await Task.Delay(5000);
            DebugShots.Save(e.Args[shot + 1]);
        }
        else if (shot >= 0)
        {
            System.IO.File.WriteAllText(e.Args[shot + 1] + ".txt", await window.Demo(e.Args[shot + 1]));
            DebugShots.Save(e.Args[shot + 1]);
        }
#endif
    }
}
