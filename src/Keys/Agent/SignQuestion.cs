using System.Text;
using GrabSHell.Core.Files;

namespace GrabSHell.Core.Agent;

/// <summary>What the user is asked before a key is used: which key, which program, and what is signed.</summary>
/// <param name="Client">The asking program as far as it is known for sure, or null.</param>
/// <param name="User">The account of an SSH login, or null.</param>
/// <param name="Namespace">For a file signature (SSHSIG, e.g. a git commit), its namespace; "" if unreadable.</param>
public sealed record SignQuestion(AgentKey Key, string? Client, string? User, string? Namespace)
{
    public static SignQuestion For(AgentKey key, byte[] data, string? client) => new(key, client, SignData.LoginUser(data), SignData.Namespace(data));
}

/// <summary>Reads what a program wants to sign. Only for showing it; the signature is made over the data as they are.</summary>
public static class SignData
{
    /// <summary>The account is part of what is signed for a login (RFC 4252, section 7), so the server cannot pretend another one.</summary>
    public static string? LoginUser(byte[] data)
    {
        const byte loginRequest = 50;
        try
        {
            int start = 4 + new WireReader(data).Bytes().Length; // after the id of the session
            if (start >= data.Length || data[start] != loginRequest) return null;
            var reader = new WireReader(data.AsSpan(start + 1));
            var user = Clean(Encoding.UTF8.GetString(reader.Bytes()));
            return Encoding.UTF8.GetString(reader.Bytes()) == "ssh-connection" ? user : null;
        }
        catch (FormatException) { return null; }
    }

    /// <summary>The namespace of a file signature (data starts with "SSHSIG"), "" if unreadable, null for anything else.</summary>
    public static string? Namespace(byte[] data)
    {
        if (data.Length < 6 || !data.AsSpan(0, 6).SequenceEqual("SSHSIG"u8)) return null;
        try
        {
            var space = new WireReader(data.AsSpan(6)).Bytes();
            return space.Length is > 0 and <= 64 && space.All(b => b is > 0x20 and < 0x7F) ? Encoding.ASCII.GetString(space) : "";
        }
        catch (FormatException) { return ""; }
    }

    /// <summary>For a dialog: no line breaks, direction marks or other tricks, and not too long.</summary>
    public static string Clean(string text) => string.Concat(text.Where(c => !char.IsControl(c) && !LocalName.IsDirectionMark(c)).Take(100));
}
