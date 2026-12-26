using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace MuseDesk;

public partial class MainWindow : Window
{
    private readonly LocalStore store;
    private readonly ObservableCollection<AccountRow> rows = [];
    private AccountRow? Active => Accounts.SelectedItem as AccountRow;
    private bool busy;
    private bool exiting;

    internal MainWindow(LocalStore localStore, Account[] accounts)
    {
        store = localStore;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        foreach (var account in accounts) rows.Add(new AccountRow(account, Refresh) { MemberNumber = ++nextMember });
        Accounts.ItemsSource = rows;
        Topics.ItemsSource = topics;
        Topics.SelectedIndex = 0;
        Accounts.SelectedIndex = rows.Count > 0 ? 0 : -1;
        Refresh();
    }

    private static Visibility When(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void Refresh()
    {
        if (exiting || Send == null) return;
        var row = Active;
        var session = row?.Session;
        bool hasAccount = row != null;
        int pages = rows.Count(a => a.Session != null);
        int chosen = rows.Count(a => a.Checked);
        int eligible = rows.Count(a => a.Eligible);
        ListHint.Visibility = When(rows.Count == 0);
        Count.Text = $"我的账号  {rows.Count}";
        Choice.Text = $"已选 {chosen} 个账号";
        Network.Text = pages == 0 ? "未打开网页" : $"已打开 {pages} 个网页";
        AllButton.Content = chosen > 0 && chosen == eligible ? "取消全选" : "勾选已打开";
        AllButton.IsEnabled = eligible > 0;
        CloseAll.IsEnabled = pages > 0;
        AccountActions.Visibility = When(hasAccount);
        HomeButton.Visibility = When(session?.Initialized == true);
        SwitchButton.Visibility = When(session != null);
        TitleText.Text = row?.Alias ?? "本地工作台";
        Domain.Text = session == null ? "本地管理  /  未连接 Muse" :
            $"{session.Host}   ·   {session.Status}" +
            (session.BlockedHosts.Any() ? "   ·   已拦截部分请求，详见隐私说明" : "");
        Welcome.Visibility = When(session == null);
        Heading.Text = hasAccount ? "打开这个账号的独立网页" : "多个账号，一次派发任务";
        Intro.Text = hasAccount
            ? "打开后会连接 Muse 和登录服务。请在官网完成登录，进入目标对话。\n切换账号时，已打开的网页会继续运行。"
            : "为每个 Muse 账号添加昵称，分别打开官网登录。\n勾选要协作的账号，再输入同一个任务。";
        BeginButton.Content = hasAccount ? "打开 muse.ai" : "添加第一个账号";
        Placeholder.Visibility = When(Draft.Text.Length == 0);
        ClearButton.IsEnabled = Draft.Text.Length > 0;
        Send.IsEnabled = !busy && chosen > 0 && !string.IsNullOrWhiteSpace(Draft.Text);
        RenderDiscussion();
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        foreach (var row in rows)
            if (row.Session is { } session)
                session.View.Visibility = When(row == Active);
        Refresh();
    }

    private void DraftChanged(object sender, TextChangedEventArgs e) => Refresh();
    private void ClearClick(object sender, RoutedEventArgs e) => Draft.Clear();
    private void HomeClick(object sender, RoutedEventArgs e) => Active?.Session?.Home();
    private void SwitchClick(object sender, RoutedEventArgs e)
    {
        if (Active is { } row) ClosePage(row);
    }

    private void CloseAllClick(object sender, RoutedEventArgs e)
    {
        foreach (var row in rows) ClosePage(row);
        Feedback.Text = "网页已关闭。本机保留登录状态，已交给 Muse 的任务可能继续运行。";
    }

    private void AllClick(object sender, RoutedEventArgs e)
    {
        bool select = rows.Any(r => r.Eligible && !r.Checked);
        foreach (var row in rows) row.Checked = select && row.Eligible;
    }

    private void SetBusy(bool value)
    {
        busy = value;
        Surface.IsEnabled = !busy;
        Refresh();
    }

    private bool Save(IEnumerable<Account> next)
    {
        try { store.Save(next.ToArray()); return true; }
        catch
        {
            MessageBox.Show(this, "未能保存账号清单。请检查本机目录权限与磁盘空间。", "MuseDesk");
            return false;
        }
    }

    private void AddClick(object sender, RoutedEventArgs e)
    {
        var name = Dialogs.Name(this, rows.Select(a => a.Alias));
        if (name == null) return;
        var data = new Account(Guid.NewGuid(), name);
        if (!Save(rows.Select(a => a.Data).Append(data))) return;
        var row = new AccountRow(data, Refresh) { MemberNumber = ++nextMember };
        SetTab(false);
        rows.Add(row);
        Accounts.SelectedItem = row;
        Accounts.ScrollIntoView(row);
        Refresh();
    }

    private void RenameClick(object sender, RoutedEventArgs e)
    {
        if (Active is not { } row) return;
        var name = Dialogs.Name(this, rows.Where(a => a != row).Select(a => a.Alias), row.Alias);
        if (name == null) return;
        var data = row.Data with { Alias = name };
        if (!Save(rows.Select(r => r == row ? data : r.Data))) return;
        row.Data = data;
        row.Update();
    }

    private async void RemoveClick(object sender, RoutedEventArgs e)
    {
        if (Active != null && topics.Any(t => t.Waiting?.Contains(Active.Data.Id) == true))
        {
            Feedback.Text = "此账号仍在待执行队列中。请先移除相关排队话题。";
            return;
        }
        if (Active is not { } row || !Dialogs.Confirm(this, "从这台电脑移除账号？",
            "将永久删除下列昵称及其独立网页目录，包括登录状态和缓存。此操作不会注销 Muse 账号或删除其云端记录。",
            row.Alias, "移除本机数据", true)) return;
        SetBusy(true);
        try
        {
            ClosePage(row);
            await row.Released.WaitAsync(TimeSpan.FromSeconds(15));
            await store.EraseProfileAsync(row.Data.Id);
            if (!Save(rows.Where(a => a != row).Select(a => a.Data))) return;
            rows.Remove(row);
            Accounts.SelectedIndex = rows.Count == 0 ? -1 : 0;
        }
        catch
        {
            MessageBox.Show(this, "本地目录未能完全清除。已保留昵称，请关闭程序后重启再试。", "MuseDesk");
        }
        finally { SetBusy(false); }
    }

    private async void BeginClick(object sender, RoutedEventArgs e)
    {
        if (Active is not { } row) { AddClick(sender, e); return; }
        if (row.Session != null) return;
        SetBusy(true);
        try
        {
            await row.Released.WaitAsync(TimeSpan.FromSeconds(15));
            var session = new BrowserSession();
            row.Session = session;
            row.LastResult = null;
            session.Changed += row.Update;
            Pages.Children.Add(session.View);
            row.Update();
            await session.InitializeAsync(store.Profile(row.Data.Id));
            session.Home();
            row.Update();
        }
        catch (Exception error)
        {
            ClosePage(row);
            MessageBox.Show(this, "无法启动该账号的独立网页。请检查 WebView2 运行时、数据目录及其他已打开的实例。\n"
                + error.GetType().Name + $" (0x{error.HResult:X8})", "MuseDesk");
        }
        finally { SetBusy(false); }
    }

    private void ClosePage(AccountRow row)
    {
        if (row.Session is not { } session) return;
        row.Session = null;
        row.LastResult = null;
        row.Released = session.Released;
        Pages.Children.Remove(session.View);
        session.Dispose();
        row.Update();
    }

    // Port of 叠号 src/main.ts broadcast handler (Copyright 2026 ldjx7, Apache-2.0).
    // Local changes: explicit targets and review, parallel page dispatch, no persistent prompts.
    private async void SendClick(object sender, RoutedEventArgs e)
    {
        if (busy || running != null) return;
        if (chat) { await SubmitRound(RoundMode.Chat); return; }
        string message = Draft.Text.ReplaceLineEndings("\n");
        var targets = rows.Where(r => r.Checked)
            .Select(r => (Row: r, Session: r.Session!, Page: r.Session?.Capture())).ToArray();
        if (targets.Length == 0 || targets.Any(t => t.Page == null) || string.IsNullOrWhiteSpace(message)) return;
        var names = string.Join("\n", targets.Select(t => "  •  " + t.Row.Alias));
        if (!Dialogs.Confirm(this, $"向 {targets.Length} 个账号发送同一任务？",
            "任务会填入各账号的当前对话并提交给 Muse 云端，可能消耗额度。请确认已登录正确的账号、对话与附件。\n\n" + names,
            message, "确认发送")) return;
        if (targets.Any(t => !t.Row.Checked || t.Session.Capture() != t.Page))
        {
            Feedback.Text = "有账号页面发生变化。本次未填写或发送，请重新核对。";
            return;
        }
        SetBusy(true);
        try
        {
            Feedback.Text = "正在分别检查输入框并提交，请稍候…";
            var outcomes = await Task.WhenAll(targets.Select(async t =>
            {
                t.Row.LastResult = "正在检查";
                t.Row.Update();
                var result = await t.Session.DispatchAsync(t.Page!.Value, message);
                t.Row.Checked = false;
                t.Row.LastResult = Describe(result);
                t.Row.Update();
                return result;
            }));
            int clicks = outcomes.Count(s => s == "clicked");
            if (clicks == outcomes.Length) Draft.Clear();
            Feedback.Text = $"已点击发送 {clicks}/{targets.Length}。请逐个查看官网回执。"
                + (clicks < outcomes.Length ? "部分账号需核对，详情见左侧。请勿直接重发。" : "");
        }
        finally { SetBusy(false); }
    }

    private static string Describe(string result) => result switch
    {
        "clicked" => "已点击发送，请查看回执",
        "changed" => "页面已变化，请检查",
        "login" => "请先登录",
        "dialog" => "请先处理网页弹窗",
        "busy" => "有任务运行中，已跳过",
        "ambiguous" => "有多个输入框，已跳过",
        "missing" => "请登录并打开目标对话",
        "draft" => "发现已有草稿，已跳过",
        "attachment" => "发现附件，已跳过",
        "length" => "请检查消息长度",
        "manual" => "请核对网页草稿，手动发送",
        _ => "状态未知，请查看官网回执"
    };

    private void PrivacyClick(object sender, RoutedEventArgs e)
    {
        string blocked = string.Join("\n", Active?.Session?.BlockedHosts ?? []);
        MessageBox.Show(this,
            "昵称、角色和职责由当前 Windows 用户加密保存。登录状态和缓存由独立的 WebView2 目录管理。请勿分享或同步此目录。\n\n"
            + LocalStore.DefaultRoot + "\n\n"
            + "管理器不提供云同步、日志上传、遥测、热更新或远程控制。任务草稿不写入账号清单。\n\n"
            + "群聊和队列仅保留在本次窗口中。确认后会把分工、任务和预览中的引用发送给对应的 Muse 账号。工作台会读取官网用量与本轮文字答复。\n\n"
            + "打开网页后，Muse、Meta 登录服务、静态资源和浏览器运行时可能联网。网页可读到你输入或确认填入的内容。关闭网页不会撤销云端任务。\n\n"
            + "当前网页拦截过的主机（仅本次打开期间）\n" + (blocked.Length == 0 ? "暂无" : blocked.Replace('\n', ' ')),
            "MuseDesk  ·  隐私说明");
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (busy) { e.Cancel = true; return; }
        if ((running != null || topics.Any(t => t.Waiting != null || t.Rounds.Count > 0)) &&
            MessageBox.Show(this, "退出会清空本地群聊与待执行队列，不会取消已提交的云端任务。确认退出？", "MuseDesk",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
        { e.Cancel = true; return; }
        running?.Cancel();
        exiting = true;
        foreach (var row in rows) ClosePage(row);
        base.OnClosing(e);
    }
}
