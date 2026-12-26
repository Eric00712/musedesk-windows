using System.IO;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MuseDesk;

internal readonly record struct TargetPage(long Version, string Url);

internal sealed partial class BrowserSession : IDisposable
{
    internal WebView2 View { get; } = new() { AllowExternalDrop = false };
    private readonly HashSet<string> denied = new(StringComparer.Ordinal);
    internal IEnumerable<string> BlockedHosts => denied.Order();
    internal event Action? Changed;
    internal bool Initialized { get; private set; }
    internal bool Loaded { get; private set; }
    internal string Status { get; private set; } = "正在打开";
    internal string Host => Initialized ? WebPolicy.HostOnly(Core.Source) : "";
    private CoreWebView2 Core => View.CoreWebView2;
    private bool disposed;
    private CoreWebView2Environment? browserEnvironment;
    private readonly TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task Released => browserEnvironment == null ? Task.CompletedTask : exited.Task;
    private long version;
    private static readonly string Script = ReadScript("Composer");

    private static string ReadScript(string name)
    {
        using var input = typeof(BrowserSession).Assembly.GetManifestResourceStream($"MuseDesk.{name}.js")!;
        using var reader = new StreamReader(input);
        return reader.ReadToEnd();
    }

    internal async Task InitializeAsync(string directory)
    {
        var options = new CoreWebView2EnvironmentOptions
        {
            AllowSingleSignOnUsingOSPrimaryAccount = false,
            AreBrowserExtensionsEnabled = false,
            IsCustomCrashReportingEnabled = true,
            EnableTrackingPrevention = true,
            ExclusiveUserDataFolderAccess = true,
            AdditionalBrowserArguments = "--disable-background-networking --disable-sync --no-first-run --disable-domain-reliability --disable-features=AutofillServerCommunication,msEdgeShoppingAssistant"
        };
        var environment = await CoreWebView2Environment.CreateAsync(null, directory, options);
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!Path.GetFullPath(environment.UserDataFolder).TrimEnd('\\')
                 .Equals(Path.GetFullPath(directory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("系统重定向了浏览器数据目录。");
        await View.EnsureCoreWebView2Async(environment);
        ObjectDisposedException.ThrowIf(disposed, this);
        browserEnvironment = environment;
        environment.BrowserProcessExited += BrowserExited;

        var settings = Core.Settings;
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.AreDevToolsEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.IsStatusBarEnabled = false;
        Core.Profile.PreferredTrackingPreventionLevel = CoreWebView2TrackingPreventionLevel.Strict;
        Core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
            CoreWebView2WebResourceRequestSourceKinds.All);
        Core.WebResourceResponseReceived += ReadSubscription;
        Core.WebResourceRequested += (_, args) =>
        {
            if (WebPolicy.CanRequest(args.Request.Uri)) return;
            args.Response = environment.CreateWebResourceResponse(null, 403, "Blocked by MuseDesk", "Cache-Control: no-store");
            Block(args.Request.Uri);
        };
        Core.NavigationStarting += (_, args) =>
        {
            if (!WebPolicy.CanNavigate(args.Uri))
            {
                args.Cancel = true;
                Block(args.Uri);
                if (!Loaded) SetStatus("已拦截网页跳转");
                return;
            }
            version++;
            Loaded = false;
            ClearQuota();
            SetStatus("加载中");
        };
        Core.SourceChanged += (_, _) =>
        {
            version++;
            if (Loaded) SetStatus(PageStatus());
        };
        Core.FrameNavigationStarting += (_, args) =>
        {
            if (!WebPolicy.CanFrame(args.Uri))
            {
                args.Cancel = true;
                Block(args.Uri);
            }
        };
        Core.NewWindowRequested += (_, args) => { args.Handled = true; Block(args.Uri); };
        Core.LaunchingExternalUriScheme += (_, args) => args.Cancel = true;
        Core.PermissionRequested += (_, args) =>
        {
            args.SavesInProfile = false;
            args.State = CoreWebView2PermissionState.Deny;
        };
        Core.DownloadStarting += (_, args) => args.Cancel = true;
        Core.ServerCertificateErrorDetected += (_, args) => args.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
        Core.NavigationCompleted += (_, args) =>
        {
            if (disposed || args.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
            Loaded = args.IsSuccess && WebPolicy.CanNavigate(Core.Source);
            SetStatus(Loaded ? PageStatus() : "加载失败，请重试");
            if (Capture() != null) StartQuotaTimer();
        };
        Core.ProcessFailed += (_, args) =>
        {
            if (args.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessExited)) return;
            Initialized = Loaded = false;
            ClearQuota();
            version++;
            SetStatus("网页异常，请关闭重开");
        };
        Initialized = true;
    }

    private void BrowserExited(object? sender, CoreWebView2BrowserProcessExitedEventArgs args)
    {
        if (browserEnvironment != null) browserEnvironment.BrowserProcessExited -= BrowserExited;
        browserEnvironment = null;
        exited.TrySetResult();
    }

    private string PageStatus() => WebPolicy.CanSend(Core.Source) ? "官网已打开" : "登录页面";

    private void SetStatus(string next)
    {
        Status = next;
        if (!disposed) Changed?.Invoke();
    }

    private void Block(string url)
    {
        if (!disposed && denied.Count < 50 && denied.Add(WebPolicy.HostOnly(url))) Changed?.Invoke();
    }

    internal void Home()
    {
        if (Initialized) Core.Navigate(WebPolicy.Home);
    }

    internal TargetPage? Capture() => !disposed && Loaded && WebPolicy.CanSend(Core.Source)
        ? new TargetPage(version, Core.Source) : null;

    private async Task<string> EvaluateAsync(TargetPage target, string stage, string text)
    {
        if (Capture() != target) return "changed";
        string code = $"{Script}({JsonSerializer.Serialize(stage)},{JsonSerializer.Serialize(text)},{JsonSerializer.Serialize(target.Url)})";
        string json = await Core.ExecuteScriptAsync(code).WaitAsync(TimeSpan.FromSeconds(5));
        return JsonSerializer.Deserialize<string>(json) ?? "unknown";
    }

    internal async Task<string> DispatchAsync(TargetPage target, string message)
    {
        // Run only after confirmation. A single click is the stopping point, even if
        // a navigation makes the return value indeterminate. Never replay a click.
        if (string.IsNullOrWhiteSpace(message)) return "length";
        try
        {
            var result = await EvaluateAsync(target, "check", "");
            if (result != "ready") return result;
            result = await EvaluateAsync(target, "insert", message);
            if (result != "inserted") return result;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                await Task.Delay(200);
                result = await EvaluateAsync(target, "submit", message);
                if (result != "wait") return result;
            }
            return "manual";
        }
        catch (Exception) { return "unknown"; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        ClearQuota();
        Initialized = Loaded = false;
        version++;
        Changed = null;
        View.Dispose();
    }
}
