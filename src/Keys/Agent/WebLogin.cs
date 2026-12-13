using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace GrabSHell.Core.Agent;

/// <summary>A web site that may get signatures of one namespace. Each site uses its own, so that its signatures are worthless elsewhere.</summary>
/// <param name="Fingerprint">The key that was used last.</param>
public sealed record WebSite(string Origin, string Namespace, string Fingerprint);

/// <summary>Asks the user. The functions may block for as long as the user needs.</summary>
public interface IWebLoginPrompt
{
    /// <param name="last">The key that was used last on this site, or null.</param>
    AgentKey? ChooseKey(string origin, IReadOnlyList<AgentKey> keys, AgentKey? last);
    /// <summary>The first login on a site.</summary>
    /// <param name="others">Sites that already use this namespace: the new one may be a fake.</param>
    bool Connect(string origin, string nameSpace, string message, IReadOnlyList<string> others);
}

/// <summary>
/// Logins on web sites that accept an SSH signature. The browser extension asks first for a key and then, with the ticket it got,
/// for one signature. It reports the address of the page as the browser knows it, not as the page claims it to be.
/// </summary>
/// <remarks>
/// This protects against web pages. Programs of the user can already ask the agent for signatures directly, and could also use this way.
/// </remarks>
public sealed partial class WebLogin(KeyAgent agent, IWebLoginPrompt prompt, Func<IReadOnlyList<WebSite>> load, Action<IReadOnlyList<WebSite>> save, TimeProvider? clock = null)
{
    private sealed record Request(string? Op, string? Origin, string? Namespace, string? Message, string? Ticket);
    private sealed record Ticket(string Origin, AgentKey Key, long Created);

    private static readonly TimeSpan Validity = TimeSpan.FromMinutes(3);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private const int MaxTickets = 20;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<string, Ticket> _tickets = [];
    private readonly SemaphoreSlim _asking = new(1); // one login at a time

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._@-]{0,63}\z")]
    private static partial Regex NamespacePattern();

    /// <summary>Namespaces with a meaning outside of web sites: commits of git and files.</summary>
    private static readonly string[] Reserved = ["git", "file"];

    /// <summary>Answers one request of the extension. Never throws because of its content.</summary>
    public string Handle(ReadOnlySpan<byte> json)
    {
        object answer;
        try
        {
            var request = JsonSerializer.Deserialize<Request>(json, Json);
            answer = request switch
            {
                { Op: "status" } => new { ok = true, keys = agent.Keys.Count },
                { Op: "choose", Origin: { } origin } when IsValidOrigin(origin) => Choose(origin),
                { Op: "sign", Origin: { } origin, Ticket: { } ticket, Namespace: { } nameSpace, Message: { } message } when IsValidNamespace(nameSpace) && IsValidMessage(message) =>
                    Sign(origin, ticket, nameSpace, message),
                _ => Error("bad_request"),
            };
        }
        catch (JsonException) { answer = Error("bad_request"); }
        return JsonSerializer.Serialize(answer, Json);
    }

    private static object Error(string code) => new { error = code };

    /// <summary>Scheme, host and port as the browser writes them. Only encrypted pages, and the own computer for tests.</summary>
    internal static bool IsValidOrigin(string origin) =>
        origin.Length <= 300 && origin.All(char.IsAscii) && Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.GetLeftPart(UriPartial.Authority) == origin && uri.UserInfo.Length == 0
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));

    internal static bool IsValidNamespace(string text) => NamespacePattern().IsMatch(text) && !Reserved.Contains(text, StringComparer.OrdinalIgnoreCase);

    /// <summary>One line of text, as in a request to log in. No files.</summary>
    internal static bool IsValidMessage(string text) => text.Length is >= 16 and <= 1024 && text.All(c => c is >= ' ' and <= '~');

    private object Choose(string origin)
    {
        var keys = agent.Keys;
        if (keys.Count == 0) return Error("no_keys");
        if (!_asking.Wait(0)) return Error("busy");
        try
        {
            var last = load().LastOrDefault(s => s.Origin == origin)?.Fingerprint;
            if (prompt.ChooseKey(origin, keys, keys.FirstOrDefault(k => k.Fingerprint == last)) is not { } key) return Error("cancelled");
            var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            lock (_tickets)
            {
                foreach (var old in _tickets.Where(t => IsExpired(t.Value)).Select(t => t.Key).ToList()) _tickets.Remove(old);
                if (_tickets.Count >= MaxTickets) return Error("busy");
                _tickets[id] = new(origin, key, _clock.GetTimestamp());
            }
            return new { ticket = id, publicKey = $"{key.Type} {Convert.ToBase64String(key.PublicBlob)}", name = key.Name };
        }
        finally { _asking.Release(); }
    }

    private bool IsExpired(Ticket ticket) => _clock.GetElapsedTime(ticket.Created) > Validity;

    private object Sign(string origin, string id, string nameSpace, string message)
    {
        Ticket? ticket;
        lock (_tickets) _tickets.Remove(id, out ticket); // good for one signature
        if (ticket is null || IsExpired(ticket) || ticket.Origin != origin || !agent.Keys.Contains(ticket.Key)) return Error("expired");
        if (!_asking.Wait(0)) return Error("busy");
        try
        {
            var sites = load();
            if (!sites.Any(s => s.Origin == origin && s.Namespace == nameSpace)
                && !prompt.Connect(origin, nameSpace, message, [.. sites.Where(s => s.Namespace == nameSpace).Select(s => s.Origin).Distinct()])) return Error("cancelled");
            if (agent.SignConfirmed(ticket.Key, SshSignature.DataToSign(nameSpace, Encoding.ASCII.GetBytes(message))) is not { } signature) return Error("refused");
            var site = new WebSite(origin, nameSpace, ticket.Key.Fingerprint);
            if (!sites.Contains(site) || sites[^1] != site) save([.. sites.Where(s => s.Origin != origin || s.Namespace != nameSpace), site]);
            return new { signature = SshSignature.Armor(ticket.Key.PublicBlob, nameSpace, signature) };
        }
        finally { _asking.Release(); }
    }
}
