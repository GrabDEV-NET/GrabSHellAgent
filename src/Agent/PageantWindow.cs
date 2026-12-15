using System.Buffers.Binary;
using System.ComponentModel;
using GrabSHell.App;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Threading;
using GrabSHell.Core.Agent;

namespace GrabSHell.Agent;

/// <summary>
/// Invisible window that speaks the protocol of PuTTY's Pageant, so that PuTTY, WinSCP, FileZilla and others
/// find our keys: the client passes the name of a shared memory block with WM_COPYDATA, and the reply is written into it.
/// It has a thread of its own, because a request can wait for an answer of the user in a window of the main thread.
/// </summary>
internal sealed class PageantWindow : IDisposable
{
    private const uint WmCopyData = 0x004A, SeKernelObject = 6, OwnerInformation = 1;
    private const uint CopyDataId = 0x804E50BA;

    private delegate nint WndProc(nint hwnd, uint message, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClass
    {
        public uint Style;
        public WndProc Proc;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public string? MenuName;
        public string ClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CopyData { public nint Id; public int Size; public nint Data; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterClassW", SetLastError = true)]
    private static extern ushort RegisterClass(in WndClass windowClass);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW", SetLastError = true)]
    private static extern nint CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y, int w, int h,
        nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static extern nint DefWindowProc(nint hwnd, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindWindowW")]
    private static extern nint FindWindow(string className, string title);
    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint hwnd);
    [DllImport("advapi32.dll")]
    private static extern uint GetSecurityInfo(SafeHandle handle, uint type, uint information, out nint owner, nint group, nint dacl, nint sacl, out nint descriptor);
    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);

    private readonly KeyAgent _agent;
    private readonly WndProc _proc; // keeps the callback alive for the garbage collector
    private readonly Dispatcher _dispatcher;
    private nint _hwnd;

    /// <summary>Returns null if Pageant or a compatible agent is already running.</summary>
    public static PageantWindow? TryCreate(KeyAgent agent)
    {
        var name = "Pageant";
#if DEBUG
        name = Environment.GetEnvironmentVariable("GRABSHELL_PAGEANT_NAME") ?? name; // tests next to a running Pageant
#endif
        return FindWindow(name, name) != 0 ? null : new PageantWindow(agent, name);
    }

    private PageantWindow(KeyAgent agent, string name)
    {
        _agent = agent;
        _proc = OnMessage;
        var started = new TaskCompletionSource<Dispatcher>();
        new Thread(() =>
        {
            try { Create(name); }
            catch (Win32Exception ex) { started.SetException(ex); return; }
            started.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true, Name = "Pageant" }.Start();
        _dispatcher = started.Task.GetAwaiter().GetResult();
    }

    private void Create(string name)
    {
        var windowClass = new WndClass { Proc = _proc, ClassName = name };
        if (RegisterClass(windowClass) == 0) throw new Win32Exception();
        _hwnd = CreateWindowEx(0, name, name, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        if (_hwnd == 0) throw new Win32Exception();
    }

    /// <summary>Other programs are still served while the user is asked.</summary>
    private byte[] Handle(byte[] request)
    {
        var frame = new DispatcherFrame();
        // The program behind the shared memory cannot be found out for sure (its name is chosen by the program), so only the way is named
        var task = Task.Run(() => _agent.Handle(request, T.S("agent_pageant")));
        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        return task.GetAwaiter().GetResult();
    }

    private nint OnMessage(nint hwnd, uint message, nint wParam, nint lParam)
    {
        if (message != WmCopyData) return DefWindowProc(hwnd, message, wParam, lParam);
        try
        {
            var data = Marshal.PtrToStructure<CopyData>(lParam);
            if (unchecked((uint)data.Id) != CopyDataId || data.Size is < 2 or > 256) return 0;
            return Answer(Marshal.PtrToStringAnsi(data.Data, data.Size).TrimEnd('\0')) ? 1 : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OperationCanceledException)
        {
            return 0; // exceptions must not pass through the Windows message loop
        }
    }

    private bool Answer(string mapName)
    {
        using var map = MemoryMappedFile.OpenExisting(mapName, MemoryMappedFileRights.ReadWrite | MemoryMappedFileRights.ReadPermissions);
        if (!BelongsToUser(map.SafeMemoryMappedFileHandle)) return false;
        using var view = map.CreateViewStream();
        Span<byte> header = stackalloc byte[4];
        view.ReadExactly(header);
        uint length = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (length == 0 || length > view.Length - 4) return false;
        var request = new byte[length];
        view.ReadExactly(request);

        var response = Handle(request);
        if (response.Length > view.Length - 4) response = [5]; // SSH_AGENT_FAILURE: too many keys for the client's buffer
        BinaryPrimitives.WriteInt32BigEndian(header, response.Length);
        view.Position = 0;
        view.Write(header);
        view.Write(response);
        return true;
    }

    /// <summary>Programs of other users on the same desktop must not be able to use the keys.</summary>
    private static bool BelongsToUser(SafeHandle handle)
    {
        if (GetSecurityInfo(handle, SeKernelObject, OwnerInformation, out var owner, 0, 0, 0, out var descriptor) != 0) return false;
        try
        {
            using var me = WindowsIdentity.GetCurrent();
            var sid = new SecurityIdentifier(owner);
            return sid == me.User || sid == me.Owner;
        }
        finally { _ = LocalFree(descriptor); }
    }

    public void Dispose() => _dispatcher.BeginInvoke(() =>
    {
        DestroyWindow(_hwnd); // only possible on its own thread
        _dispatcher.InvokeShutdown();
    });
}
