using System.IO.Pipes;

namespace GrabSHell.Core.Agent;

/// <summary>Serves a <see cref="KeyAgent"/> on a named pipe that only the current user can open.</summary>
public sealed class AgentPipeServer : IDisposable
{
    /// <summary>Contains the user name, so that several users can work on one computer.</summary>
    public static string DefaultName { get; } = "GrabSHellAgent." + Environment.UserName;
    /// <summary>The pipe used by ssh, git and other programs based on Windows' own OpenSSH.</summary>
    public const string OpenSshName = "openssh-ssh-agent";

    private readonly CancellationTokenSource _cts = new();
    private readonly KeyAgent _agent;
    private readonly string _name;

    /// <exception cref="IOException">The pipe is in use by another agent.</exception>
    /// <exception cref="UnauthorizedAccessException">The same, if it belongs to another user.</exception>
    public AgentPipeServer(KeyAgent agent, string name)
    {
        _agent = agent;
        _name = name;
        // FirstPipeInstance: never share a name with another program that would receive part of the requests.
        _ = AcceptLoop(Create(PipeOptions.FirstPipeInstance));
    }

    private NamedPipeServerStream Create(PipeOptions extra) => new(_name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | extra);

    private async Task AcceptLoop(NamedPipeServerStream pipe)
    {
        try
        {
            while (true)
            {
                bool ok = true;
                try { await pipe.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false); }
                catch (IOException) { ok = false; } // the client has already gone; this must not stop the agent
                var connected = pipe;
                pipe = Create(PipeOptions.None); // before serving, so that the name is never free
                if (ok) _ = Task.Run(() => Serve(connected)); // a question to the user must not stop the others
                else await connected.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        finally { await pipe.DisposeAsync().ConfigureAwait(false); }
    }

    private async Task Serve(NamedPipeServerStream pipe)
    {
        await using (pipe)
        {
            try
            {
                while (await AgentMessage.ReadAsync(pipe, _cts.Token).ConfigureAwait(false) is { } request)
                    await AgentMessage.WriteAsync(pipe, _agent.Handle(request), _cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or FormatException or OperationCanceledException) { }
        }
    }

    public void Dispose() => _cts.Cancel();
}
