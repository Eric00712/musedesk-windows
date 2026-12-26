// MuseDesk adaptation of providers.rs from 叠号 (Apache-2.0, Copyright 2026 ldjx7).
// Changes: separate exact message origins, navigation, and resource permissions.
namespace MuseDesk;

internal static class WebPolicy
{
    public const string Home = "https://muse.ai/";
    private static readonly string[] Login = ["auth.muse.ai", "meta.com", "accountscenter.meta.com",
        "auth.meta.com", "www.meta.com", "accounts.meta.com", "secure.oculus.com",
        "www.facebook.com", "m.facebook.com", "accountscenter.facebook.com", "www.instagram.com"];

    private static readonly string[] Services = ["muse.ai", "metaaivm.com", "museai.com",
        "hatch.ai", "meta.ai", "meta.com", "facebook.com", "fbcdn.net", "fbsbx.com",
        "cdninstagram.com", "oculus.com", "metaaiusercontent.com", "ecto1usercontent.com"];

    private static bool IsSecure(string? url, bool sockets, out string host)
    {
        host = "";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.HostNameType != UriHostNameType.Dns || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            (uri.Scheme != "https" && !(sockets && uri.Scheme == "wss"))) return false;
        host = uri.IdnHost.ToLowerInvariant();
        return true;
    }

    internal static bool CanSend(string? url) => IsSecure(url, false, out var host)
        && host is "muse.ai" or "www.muse.ai";

    internal static bool CanNavigate(string? url) =>
        CanSend(url) || IsSecure(url, false, out var host) && Login.Contains(host);

    internal static bool CanRequest(string? url)
    {
        if (!IsSecure(url, true, out var host)) return false;
        return host is "d2wd4rtwmj1kpu.cloudfront.net" or "www.instagram.com" ||
            Services.Any(d => host == d || host.EndsWith("." + d, StringComparison.Ordinal));
    }

    internal static bool CanFrame(string url) =>
        url is "about:blank" or "about:srcdoc" ||
        (url.StartsWith("blob:https://", StringComparison.Ordinal) && CanRequest(url[5..])) ||
        (url.StartsWith("https://", StringComparison.Ordinal) && CanRequest(url));

    internal static string HostOnly(string? url) =>
        IsSecure(url, true, out var host) ? host : "受限地址";
}
