using System.Windows;

namespace GrabSHell.App;

/// <summary>Opens the info window of a program once; a second call brings the open one to the front.</summary>
internal static class ProductWindow
{
    private static InfoWindow? _open;

    /// <summary>Not modal: it must never block a question of the agent.</summary>
    /// <param name="update">An update that was already found, e.g. by the automatic check of the agent.</param>
    public static InfoWindow Open(Window? owner, Func<InfoWindow> create, Core.Updates.UpdateInfo? update = null, bool modal = false)
    {
        if (_open is null)
        {
            _open = create();
            if (owner is { IsVisible: true }) (_open.Owner, _open.WindowStartupLocation) = (owner, WindowStartupLocation.CenterOwner);
            else (_open.WindowStartupLocation, _open.ShowInTaskbar) = (WindowStartupLocation.CenterScreen, true);
            _open.Closed += (_, _) => _open = null;
        }
        if (update is not null) _open.ShowUpdate(update);
        if (modal && !_open.IsVisible) _open.ShowDialog();
        else { _open.Show(); _open.Activate(); }
        return _open;
    }

    /// <summary>GrabSHellAgent and GrabKEYgen: free of charge, so the head says so instead of naming a license.</summary>
    public static void OpenFree(Window? owner, string name, string icon, string description, Core.Updates.UpdateInfo? update = null) =>
        Open(owner, () => new InfoWindow(name, icon, T.S("agent_free") + "\n\n" + description, [T.S("free_pill")], [], ["terms", "disclaimer", "privacy", "third_party"]), update);

#if DEBUG
    /// <summary>For pictures: the open window looks for updates as if its button had been clicked.</summary>
    public static void CheckForTests() => _open?.CheckForTests();

    public static void SelectPage(int page) => _open?.SelectPage(page);
#endif
}
