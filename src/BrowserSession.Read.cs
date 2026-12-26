using Microsoft.Web.WebView2.Core;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;

namespace MuseDesk;

internal sealed partial class BrowserSession
{
    private static readonly string QuotaScript = ReadScript("Quota");
    private static readonly string ReplyScript = ReadScript("Reply");
    private readonly DispatcherTimer quotaTimer = new() { Interval = TimeSpan.FromSeconds(12) };
    private bool readingWidget;
    private long subscriptionRequest;
    private long lastBalance;
    internal Quota? Balance { get; private set; }

    private void ClearQuota()
    {
        Balance = null;
        lastBalance = ++subscriptionRequest;
        quotaTimer.Stop();
        quotaTimer.Tick -= OnQuotaTick;
    }

    private void StartQuotaTimer()
    {
        if (quotaTimer.IsEnabled) return;
        quotaTimer.Tick += OnQuotaTick;
        quotaTimer.Start();
        _ = RefreshQuotaAsync();
    }

    private void OnQuotaTick(object? sender, EventArgs e) => _ = RefreshQuotaAsync();

    private void SetQuota(Quota value)
    {
        if (disposed) return;
        Balance = value;
        Changed?.Invoke();
    }

    internal async Task<bool> RefreshQuotaAsync()
    {
        if (readingWidget || Capture() is not { } target) return false;
        readingWidget = true;
        try
        {
            var raw = await Core.ExecuteScriptAsync($"{QuotaScript}({JsonSerializer.Serialize(target.Url)})")
                .WaitAsync(TimeSpan.FromSeconds(4));
            if (Capture() != target || Quota.FromPage(JsonSerializer.Deserialize<JsonElement>(raw)) is not { } value)
                return false;
            if (Balance is { } old && old.Remaining == value.Remaining && old.Summary == value.Summary)
                value = value with { Extra = old.Extra, Reset = value.Reset.Length == 0 ? old.Reset : value.Reset };
            SetQuota(value);
            return true;
        }
        catch { return false; }
        finally { readingWidget = false; }
    }

    // Observe bounded same-origin billing data. Never issue requests, inspect
    // request bodies or read credentials. No response is written to disk.
    private async void ReadSubscription(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs args)
    {
        try
        {
            if (disposed || !WebPolicy.CanSend(args.Request.Uri) || args.Response.StatusCode != 200) return;
            var url = new Uri(args.Request.Uri);
            string type = args.Response.Headers.GetHeader("Content-Type").Split(';')[0].Trim().ToLowerInvariant();
            bool billing = url.Segments.Any(part => part.TrimEnd('/') is "subscription" or "billing" or "usage" or "quota");
            bool component = type == "text/x-component" && args.Request.Method == "POST" && url.AbsolutePath == "/";
            if (!component && !(billing && type is "application/json" or "text/x-component")) return;
            const int limit = 524288;
            if (args.Response.Headers.Contains("Content-Length") &&
                long.TryParse(args.Response.Headers.GetHeader("Content-Length"), out long size) && size > limit) return;
            long serial = ++subscriptionRequest;
            using var stream = await args.Response.GetContentAsync().WaitAsync(TimeSpan.FromSeconds(12));
            if (stream == null || disposed || serial <= lastBalance) return;
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int count;
            while ((count = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (buffer.Length + count > limit) return;
                buffer.Write(chunk, 0, count);
            }
            var body = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
            var quota = await Task.Run(() => Quota.Parse(body));
            if (quota != null && !disposed && serial > lastBalance && WebPolicy.CanSend(Core.Source))
            {
                lastBalance = serial;
                SetQuota(quota);
            }
        }
        catch { /* Unsupported responses do not imply a zero balance. */ }
    }

    internal async Task<ReplySample?> ReadReplyAsync(string key)
    {
        if (Capture() is not { } current) return null;
        try
        {
            var raw = await Core.ExecuteScriptAsync(
                $"{ReplyScript}({JsonSerializer.Serialize(current.Url)},{JsonSerializer.Serialize(key)})")
                .WaitAsync(TimeSpan.FromSeconds(5));
            if (Capture() != current) return null;
            return JsonSerializer.Deserialize<ReplySample>(raw);
        }
        catch { return null; }
    }
}
