using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using GrabSHell.Core.Keys;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Security;

namespace GrabSHell.Core.Agent;

internal sealed record AgentIdentity(byte[] Blob, byte[] Comment);

/// <summary>A key of the agent that was offered for a login.</summary>
internal interface IAgentLoginKey
{
    AgentIdentity Identity { get; }
    AgentClient Client { get; }
    /// <summary>The key was used, which does not mean that the server has accepted it.</summary>
    bool HasSigned { get; }
}

/// <summary>Uses the keys of a running agent for logging in.</summary>
public sealed class AgentClient(string pipeName, bool ownUserOnly)
{
    /// <summary>All keys of GrabSHellAgent, or else of the Windows OpenSSH agent. Empty if none is running.</summary>
    public static IPrivateKeySource[] FindKeys()
    {
        foreach (var client in new[] { new AgentClient(AgentPipeServer.DefaultName, true), new AgentClient(AgentPipeServer.OpenSshName, false) })
        {
            try
            {
                if (client.ListKeys() is { Length: > 0 } keys) return keys;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or FormatException) { }
        }
        return [];
    }

    /// <summary>The keys that the user has released in GrabSHellAgent for all sessions. Other agents do not know this setting.</summary>
    internal static (AgentClient Client, List<AgentIdentity> Keys) FindReleased()
    {
        var client = new AgentClient(AgentPipeServer.DefaultName, true);
        try { return (client, Identities(client.Extension(AgentMessage.ReleasedKeys, AgentMessage.OldReleasedKeys, [], TimeSpan.FromSeconds(3)))); }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or FormatException) { return (client, []); }
    }

    /// <summary>Passes a request of the browser extension to GrabSHellAgent. Waits for the user. Null if the agent is too old.</summary>
    /// <exception cref="IOException">The agent is not running, or has ended.</exception>
    /// <exception cref="TimeoutException">The same.</exception>
    public static byte[]? WebLogin(byte[] json)
    {
        var client = new AgentClient(AgentPipeServer.DefaultName, true);
        var response = client.Extension(AgentMessage.WebLogin, AgentMessage.OldWebLogin, json, TimeSpan.FromMinutes(5));
        return response[0] == AgentMessage.Success ? new WireReader(response.AsSpan(1)).Bytes() : null;
    }

    /// <summary>Sends an own extension request; an agent up to 0.1.15 answers only the old name, so a failure is asked again with it.</summary>
    private byte[] Extension(string name, string oldName, byte[] body, TimeSpan timeout)
    {
        byte[] Message(string n) { var w = new WireWriter(AgentMessage.Extension).Bytes(Encoding.ASCII.GetBytes(n)); return (body.Length > 0 ? w.Bytes(body) : w).ToArray(); }
        var response = Request(Message(name), timeout);
        return response.Length > 0 && response[0] == AgentMessage.Failure ? Request(Message(oldName), timeout) : response;
    }

    public IPrivateKeySource[] ListKeys() => [.. List([AgentMessage.RequestIdentities]).Select(k => new RemoteKey(this, k))];

    private List<AgentIdentity> List(byte[] request) => Identities(Request(request, TimeSpan.FromSeconds(3)));

    private static List<AgentIdentity> Identities(byte[] response)
    {
        if (response[0] != AgentMessage.Identities) return [];
        var reader = new WireReader(response.AsSpan(1));
        var keys = new List<AgentIdentity>();
        for (uint i = reader.UInt32(); i > 0; i--) keys.Add(new(reader.Bytes(), reader.Bytes()));
        return keys;
    }

    private byte[] Request(byte[] message, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        try { return Exchange(message, cts.Token); }
        catch (OperationCanceledException ex) { throw new TimeoutException("The agent does not respond", ex); }
    }

    private byte[] Exchange(byte[] message, CancellationToken ct)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | (ownUserOnly ? PipeOptions.CurrentUserOnly : 0),
            TokenImpersonationLevel.Identification); // the other side may see who we are, but not act in our name
        pipe.Connect(300);
        if (!ownUserOnly && OperatingSystem.IsWindows()) CheckOwner(pipe);
        return Task.Run(async () =>
        {
            await AgentMessage.WriteAsync(pipe, message, ct).ConfigureAwait(false);
            return await AgentMessage.ReadAsync(pipe, ct).ConfigureAwait(false);
        }).GetAwaiter().GetResult() ?? throw new IOException("The agent closed the connection");
    }

    /// <summary>The agent of Windows belongs to the system. Everybody can create a pipe with its name while it is not running.</summary>
    [SupportedOSPlatform("windows")]
    private static void CheckOwner(NamedPipeClientStream pipe)
    {
        using var user = WindowsIdentity.GetCurrent();
        if (pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner
            || !(owner == user.User || owner.IsWellKnown(WellKnownSidType.LocalSystemSid) || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)))
            throw new UnauthorizedAccessException("The agent belongs to another user");
    }

    /// <summary>Passes on a request to sign; the agent may ask the user.</summary>
    internal byte[] Forward(byte[] request) => Request(request, TimeSpan.FromMinutes(2));

    private byte[] Sign(byte[] blob, byte[] data, uint flags)
    {
        var response = Forward(new WireWriter(AgentMessage.SignRequest).Bytes(blob).Bytes(data).UInt32(flags).ToArray());
        if (response[0] != AgentMessage.SignResponse) throw new SshAuthenticationException("The agent refused to use the key.");
        return new WireReader(response.AsSpan(1)).Bytes();
    }

    private sealed class RemoteKey : IPrivateKeySource, IAgentLoginKey
    {
        public RemoteKey(AgentClient client, AgentIdentity identity)
        {
            (Client, Identity) = (client, identity);
            var type = KeyTool.TypeOf(identity.Blob);
            HostKeyAlgorithms = type == "ssh-rsa"
                ? [new RemoteAlgorithm("rsa-sha2-512", this, AgentMessage.RsaSha512), new RemoteAlgorithm("rsa-sha2-256", this, AgentMessage.RsaSha256)]
                : [new RemoteAlgorithm(type, this, 0)];
        }

        public AgentClient Client { get; }
        public AgentIdentity Identity { get; }
        public bool HasSigned { get; set; }
        public IReadOnlyCollection<HostAlgorithm> HostKeyAlgorithms { get; }
    }

    private sealed class RemoteAlgorithm(string name, RemoteKey key, uint flags) : HostAlgorithm(name)
    {
        public override byte[] Data => key.Identity.Blob;

        public override byte[] Sign(byte[] data)
        {
            var signature = key.Client.Sign(Data, data, flags);
            key.HasSigned = true;
            return signature;
        }

        public override bool VerifySignature(byte[] data, byte[] signature) => throw new NotSupportedException();
    }
}
