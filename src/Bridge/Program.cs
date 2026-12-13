using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using GrabSHell.Core.Agent;

// Started by the browser for the extension (native messaging). Passes each message to GrabSHellAgent and its answer back, and nothing else:
// the rules are in the agent (see WebLogin). Messages are JSON with their length in front, in the byte order of the computer.
const int maxLength = 64 * 1024;
using var input = Console.OpenStandardInput();
using var output = Console.OpenStandardOutput();
var header = new byte[4];
while (input.ReadAtLeast(header, 4, throwOnEndOfStream: false) == 4)
{
    int length = BitConverter.ToInt32(header);
    if (length is <= 0 or > maxLength) return 1;
    var message = new byte[length];
    try { input.ReadExactly(message); }
    catch (EndOfStreamException) { return 1; }
    var answer = Ask(message);
    output.Write([.. BitConverter.GetBytes(answer.Length), .. answer]);
    output.Flush();
}
return 0;

static byte[] Ask(byte[] message)
{
    const string notRunning = """{"error":"no_agent"}""";
    bool started = false;
    var end = Stopwatch.StartNew();
    while (true)
    {
        try { return AgentClient.WebLogin(message) ?? """{"error":"old_agent"}"""u8.ToArray(); }
        catch (TimeoutException) when (end.Elapsed > TimeSpan.FromMinutes(1)) { return """{"error":"cancelled"}"""u8.ToArray(); } // the user did not answer
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or FormatException)
        {
            if (!started && !(started = StartAgent()) || end.Elapsed > TimeSpan.FromSeconds(15)) return Encoding.UTF8.GetBytes(notRunning);
            Thread.Sleep(300);
        }
    }
}

static bool StartAgent()
{
    var program = Path.Combine(AppContext.BaseDirectory, "GrabSHellAgent.exe");
    if (!File.Exists(program)) return false;
    try
    {
        Process.Start(new ProcessStartInfo(program, "--tray") { UseShellExecute = true })?.Dispose(); // does not inherit the streams of the browser
        return true;
    }
    catch (Win32Exception) { return false; }
}
