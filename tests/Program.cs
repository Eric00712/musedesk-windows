using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using MuseDesk;

internal sealed partial class TestApp : Application
{
    private static int passed;
    private static readonly string RunFolder = Path.GetFullPath(Path.Combine(".cache", "test-" + Guid.NewGuid().ToString("N")));
    [STAThread]
    public static int Main()
    {
        var app = new TestApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = new ResourceDictionary { Source = new Uri("/MuseDesk;component/Theme.xaml", UriKind.Relative) };
        return app.Run();
    }

    private static void Check(bool value, string name)
    {
        if (!value) throw new Exception("FAIL " + name);
        Console.WriteLine($"PASS {++passed}  {name}");
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        try
        {
            Console.WriteLine(RunFolder);
            if (e.Args is ["--public-login"])
            {
                await CheckPublicLogin(new LocalStore(RunFolder));
                Shutdown(0);
                return;
            }
            TestPolicy();
            TestDiscussion();
            var store = new LocalStore(RunFolder);
            var rows = TestStore(store);
            await CheckStartup(store, rows);
            await TestPages(store, rows);
            foreach (var row in rows)
            {
                await store.EraseProfileAsync(row.Id);
                Check(!Directory.Exists(Path.Combine(RunFolder, "Profiles", row.Id.ToString("N"))), "profile removed");
            }
            Console.WriteLine($"Passed {passed} checks");
            Shutdown(0);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            Shutdown(1);
        }
    }

    // Opt-in only. New profile, no account, no text entry, no clicks.
    private static async Task CheckPublicLogin(LocalStore store)
    {
        Guid id = Guid.NewGuid();
        using var page = new BrowserSession();
        var host = new Window { Width = 1080, Height = 730, Content = page.View, Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
        host.Show();
        try
        {
            await page.InitializeAsync(store.Profile(id));
            var core = page.View.CoreWebView2;
            core.NavigationStarting += (_, args) => Console.WriteLine("Top navigation: " + WebPolicy.HostOnly(args.Uri));
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            core.NavigationCompleted += (_, args) =>
            {
                Console.WriteLine($"Navigation {page.Host} {args.HttpStatusCode} {args.WebErrorStatus}");
                ready.TrySetResult(args.IsSuccess);
            };
            page.Home();
            Check(await ready.Task.WaitAsync(TimeSpan.FromSeconds(45)), "public Muse page reachable");
            const string hasLogin = """
                Boolean(document.querySelector('input[autocomplete="username"],input[type=email],input[type=tel]'))
                || /log in|sign in|登录|登入/i.test(document.body.innerText)
                """;
            for (int i = 0; i < 20; i++)
            {
                await Task.Delay(500);
                if (await core.ExecuteScriptAsync(hasLogin) == "true") break;
            }
            Check(await core.ExecuteScriptAsync(hasLogin) == "true", "login interface detected");
        }
        finally
        {
            Console.WriteLine("Blocked hosts: " + string.Join(", ", page.BlockedHosts));
            page.Dispose();
            await page.Released.WaitAsync(TimeSpan.FromSeconds(25));
            host.Close();
            await store.EraseProfileAsync(id);
        }
    }

    private static void TestPolicy()
    {
        Check(WebPolicy.CanSend("https://muse.ai/") && WebPolicy.CanSend("https://www.muse.ai/test"), "exact origin");
        Check(WebPolicy.CanNavigate("https://auth.meta.com/") && !WebPolicy.CanSend("https://auth.meta.com/"), "login is not a send target");
        Check(WebPolicy.CanNavigate("https://auth.muse.ai/") && !WebPolicy.CanSend("https://auth.muse.ai/"), "Muse auth redirect only");
        Check(WebPolicy.CanRequest("wss://hatch.metaaivm.com/v1/noise") && !WebPolicy.CanNavigate("https://hatch.metaaivm.com"), "resource is not a top page");
        Check(!WebPolicy.CanSend("https://files.muse.ai"), "no prompts to subdomains");
        foreach (string url in new[] { "https://muse.ai.evil.example/", "http://muse.ai/", "https://muse.ai:9443/",
            "https://fake-muse.ai", "https://muse.ai@evil.example/", "https://foreign.invalid@muse.ai",
            "https://api.diehao.top/", "https://github.com", "file:///C:/test", "http://127.0.0.1:8080/",
            "wss://other.invalid/ws", "https://muse.ai./", "javascript:alert(1)" })
            Check(!WebPolicy.CanSend(url) && !WebPolicy.CanNavigate(url) && !WebPolicy.CanRequest(url), "deny " + url);
    }

    private static Account[] TestStore(LocalStore store)
    {
        Account[] rows = [new(Guid.NewGuid(), "Test-No-Plaintext"), new(Guid.NewGuid(), "备用账号")];
        var legacy = JsonSerializer.SerializeToUtf8Bytes(rows.Select(r => new { r.Id, r.Alias }));
        var protectedList = System.Security.Cryptography.ProtectedData.Protect(legacy, null,
            System.Security.Cryptography.DataProtectionScope.CurrentUser);
        File.WriteAllBytes(Path.Combine(RunFolder, "accounts.dat"), protectedList);
        Check(store.Load().SequenceEqual(rows), "1.0 encrypted account list opens without migration or role assumptions");
        store.Save(rows);
        Check(store.Load().SequenceEqual(rows), "DPAPI store roundtrip");
        Check(store.Load().All(a => a.Role == "" && a.Duty == ""), "no preset roles");
        store.Save([rows[0] with { Role = "自由角色", Duty = "核对风格" }, rows[1]]);
        Check(store.Load()[0].Role == "自由角色" && store.Load()[0].Duty == "核对风格", "custom roles saved per member");
        store.Save(rows);
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(RunFolder, "accounts.dat"))).Contains("Test-No-Plaintext"), "no alias in plaintext");
        Check(store.Profile(rows[0].Id) != store.Profile(rows[1].Id), "separate profile paths");
        try { store.Save([rows[0], rows[0]]); throw new Exception("duplicate accepted"); }
        catch (InvalidDataException) { Check(store.Load().SequenceEqual(rows), "reject duplicate without overwrite"); }
        return rows;
    }

    private static async Task CheckStartup(LocalStore store, Account[] rows)
    {
        foreach (var entries in new[] { Array.Empty<Account>(), rows })
        {
            var main = new MainWindow(store, entries) { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
            main.Show();
            await Task.Delay(120);
            main.UpdateLayout();
            Check(main.Pages.Children.Count == 0 && !main.Send.IsEnabled, $"no new WebView or send on launch with {entries.Length} profiles");
            var target = new RenderTargetBitmap((int)main.ActualWidth, (int)main.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            target.Render(main.Surface);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(target));
            using var output = File.Create(Path.Combine(RunFolder, $"screen{entries.Length}.png"));
            encoder.Save(output);
            main.Close();
        }
    }

    private const string Form = """
        <form><textarea rows="4" cols="40" placeholder="Message Muse"></textarea>
          <button type="button" aria-label="Send message" onclick="window.count++;window.sent=document.querySelector('textarea').value">Send</button>
        </form>
        """;

    private static async Task Attach(BrowserSession page, string dir)
    {
        await page.InitializeAsync(dir).WaitAsync(TimeSpan.FromSeconds(25));
        var core = page.View.CoreWebView2;
        Check(!core.Settings.AreHostObjectsAllowed && !core.Settings.IsWebMessageEnabled &&
              !core.Settings.IsPasswordAutosaveEnabled && !core.Settings.IsGeneralAutofillEnabled, "web to host bridge and password saving off");
        // Never load a live site. Satisfy allowed requests with a document from memory.
        core.WebResourceRequested += (_, args) =>
        {
            if (args.Response != null) return;
            if (args.Request.Method == "POST" && args.Request.Uri == "https://muse.ai/")
            {
                args.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes("0:[]\n1:" + Subscription.Replace("42.4", "22.4"))),
                    200, "OK", "Content-Type: text/x-component\r\nCache-Control: no-store");
                return;
            }
            if (args.Request.Uri.EndsWith("/api/subscription", StringComparison.Ordinal))
            {
                args.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(Subscription)),
                    200, "OK", "Content-Type: application/json\r\nCache-Control: no-store");
                return;
            }
            string html = "<!doctype html><meta charset=utf-8><script>window.count=0;</script>" + Form;
            args.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)),
                200, "OK", "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        };
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        core.NavigationCompleted += (_, args) => loaded.TrySetResult(args.IsSuccess);
        page.Home();
        Check(await loaded.Task.WaitAsync(TimeSpan.FromSeconds(15)) && page.Capture() != null, "local mock ready");
    }

    private static async Task TestPages(LocalStore store, Account[] rows)
    {
        using var a = new BrowserSession();
        using var b = new BrowserSession();
        var host = new MainWindow(store, rows) { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
        var grid = host.Pages;
        var rowA = (AccountRow)host.Accounts.Items[0];
        var rowB = (AccountRow)host.Accounts.Items[1];
        rowA.Session = a;
        rowB.Session = b;
        a.Changed += rowA.Update;
        b.Changed += rowB.Update;
        grid.Children.Add(a.View);
        grid.Children.Add(b.View);
        host.Show();
        await Attach(a, store.Profile(rows[0].Id));
        await Attach(b, store.Profile(rows[1].Id));
        host.Accounts.SelectedIndex = 1;
        host.Accounts.SelectedIndex = 0;
        Check(!b.View.IsVisible && a.View.IsVisible, "switching hides the inactive page");
        var first = a.View.CoreWebView2;
        var second = b.View.CoreWebView2;
        await first.ExecuteScriptAsync("localStorage.setItem('marker','only A')");
        Check(await second.ExecuteScriptAsync("localStorage.getItem('marker')") == "null", "isolated DOM storage");
        var ta = a.Capture()!.Value;
        const string text = "同一条任务\n\"</script>\" + ' ; window.bad=1; //";
        host.Draft.Text = text;
        Check(!host.Send.IsEnabled, "no targets by default");
        host.AllButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(rowA.Checked && rowB.Checked && host.Send.IsEnabled, "both accounts selected");
        void SendWithReview(bool confirm)
        {
            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                var dialog = host.OwnedWindows.Cast<Window>().Single();
                dialog.Opacity = 0;
                var panel = (StackPanel)dialog.Content;
                var buttons = (StackPanel)panel.Children[panel.Children.Count - 1];
                if (!confirm) dialog.DialogResult = false;
                else ((Button)buttons.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            host.Send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        SendWithReview(false);
        Check(await first.ExecuteScriptAsync("document.querySelector('textarea').value === '' && !window.count") == "true",
            "review cancelled before filling");
        SendWithReview(true);
        for (int i = 0; i < 120 && !host.Surface.IsEnabled; i++) await Task.Delay(100);
        Check(host.Feedback.Text.Contains("2/2"), "parallel click including hidden page: " + host.Feedback.Text);
        Check(!rowA.Checked && !rowB.Checked && host.Draft.Text == "", "reset selection and draft after clicks");
        foreach (var core in new[] {first, second})
        {
            Check(await core.ExecuteScriptAsync("window.count === 1 && !window.bad") == "true", "exactly one click, no injection");
            Check(JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("window.sent")) == text, "faithful text");
        }
        Check(await a.DispatchAsync(ta, "next") == "draft" && await first.ExecuteScriptAsync("window.count") == "1", "protect draft, no replay");
        async Task Fixture(string html, string status)
        {
            await first.ExecuteScriptAsync("document.body.innerHTML=" + JsonSerializer.Serialize(html));
            string actual = await a.DispatchAsync(ta, text);
            Check(actual == status && await first.ExecuteScriptAsync("window.count") == "1", "skip " + status + ", got " + actual);
        }
        await Fixture(Form + "<input type=password>", "login");
        await Fixture(Form + "<div role=dialog>Confirm before continuing</div>", "dialog");
        await Fixture(Form + "<button aria-label='Stop generation'>Stop</button>", "busy");
        await Fixture(Form + "<textarea></textarea>", "ambiguous");
        await Fixture(Form.Replace("</form>", "<span aria-label='Remove attachment'></span></form>"), "attachment");
        await Fixture("<form><textarea></textarea><button type=submit onclick='window.count++'>Approve</button></form>", "manual");
        await Fixture("<textarea placeholder=search></textarea>", "missing");
        await Fixture("<form><textarea></textarea><button type=button aria-label='Send'>Send</button><button type=button>Send</button></form>", "manual");
        await first.ExecuteScriptAsync("document.body.innerHTML=" + JsonSerializer.Serialize(Form.Replace("<textarea rows=\"4\" cols=\"40\" placeholder=\"Message Muse\"></textarea>", "<div contenteditable=true> </div>").Replace("document.querySelector('textarea').value", "document.querySelector('div').innerText")));
        Check(await a.DispatchAsync(ta, "可编辑区") == "clicked" && await first.ExecuteScriptAsync("window.count") == "2", "rich text composer");
        await first.ExecuteScriptAsync("fetch('https://blocked.invalid/test').catch(()=>{}); void 0");
        await Task.Delay(350);
        Check(a.BlockedHosts.Contains("blocked.invalid"), "resource blocked in WebView");
        await first.ExecuteScriptAsync("history.pushState({},'','/changed')");
        Check(await a.DispatchAsync(ta, "X") == "changed", "changed page cannot receive task");
        await CheckGroup(host, a, b, rowA, rowB);
        host.CloseAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(host.Pages.Children.Count == 0 && !rowA.Eligible && !rowB.Eligible, "close all pages from UI");
        await Task.WhenAll(a.Released, b.Released).WaitAsync(TimeSpan.FromSeconds(20));
        Check(true, "both browser processes exited");
        host.Close();
    }
}
