using System;
using System.Text.RegularExpressions;

// A tunnel invite contains only the temporary game endpoint and room code.
// Ordinary /ws connections keep the six-character code flow.
internal static class TunnelInvite
{
    private const string Suffix = ".trycloudflare.com/";
    private const string Endpoint = @"wss://[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com/ws/[0-9a-f]{32}";
    private static readonly Regex Format = new Regex(@"\A(" + Endpoint + @")#([2-9A-HJ-NP-Za-hj-np-z]{6})\z");

    internal static string Create(string endpoint, string code)
    {
        string invitation = endpoint + "#" + code;
        return Format.IsMatch(invitation) ? invitation : null;
    }

    // Only the launcher knows the ephemeral port. Never redirect an invitation
    // pasted from another host, even when this client also hosts a game.
    internal static Uri SocketAddress(Uri requested, string hosted, string port)
    {
        if (requested.OriginalString != hosted || !int.TryParse(port, out int number)
            || number < 1 || number > 65535 || !Regex.IsMatch(hosted, @"\A" + Endpoint + @"\z"))
            return requested;
        return new Uri($"ws://127.0.0.1:{number}{requested.AbsolutePath}");
    }

    internal static bool TryParse(string invitation, out string address, out string code)
    {
        address = code = null;
        if (string.IsNullOrEmpty(invitation) || invitation.Length > 256)
            return false;
        var match = Format.Match(invitation.Trim());
        if (!match.Success) return false;
        address = match.Groups[1].Value;
        code = match.Groups[2].Value.ToUpperInvariant();
        return true;
    }

    // Never draw the access key, including while the user edits the URL.
    internal static string DisplayAddress(string address)
    {
        int index = address.IndexOf(Suffix, StringComparison.OrdinalIgnoreCase);
        return index < 0 ? address : address.Substring(0, index + Suffix.Length) + "…";
    }
}
