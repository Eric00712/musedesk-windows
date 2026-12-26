using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using MuseDesk;

internal sealed partial class TestApp
{
    private const string Subscription = """
        {"subscription":{"subscriptionType":"PAID","tier":{"name":"Plus"},"usage":{"state":"ACTIVE","percentUsed":42.4,"resetsAt":1900000000,"quotaStatus":"NORMAL"},"topupBalance":30,"topupTotal":100}}
        """;

    private static void TestDiscussion()
    {
        var quota = Quota.Parse("0:[\"$\",null]\n1:" + Subscription + "\n");
        Check(quota is { Remaining: 57.6, Extra: "额外额度 30 / 100" } && quota.Reset.Contains("重置"), "subscription RSC percentage, reset and top-up");
        Check(Quota.Parse("""{"subscription":{"usage":{"state":"UNLIMITED","percentUsed":100}}}""")?.Summary == "无限额度", "unlimited has no fake limit");
        Check(Quota.Parse("""{"usage":{"quota_status":"DEPLETED"}}""")?.Remaining == 0, "depleted");
        Check(Quota.Parse("""{"subscription":{"usage":{"remaining_credits":13,"total_credits":50}}}""")?.Remaining == 26, "absolute credits");
        Check(Quota.Parse("""{"usage":{"percent_used":101}}""") == null && Quota.Parse("broken") == null &&
              Quota.Parse("""{"messages":[{"subscription":{"usage":{"percentUsed":80}}}]}""") == null, "no fictitious balance");
        var a = new GroupReply(new Account(Guid.NewGuid(), "private alias A", "甲方", "只做甲"), 1);
        var b = new GroupReply(new Account(Guid.NewGuid(), "private alias B", "乙方", "只做乙"), 2);
        var first = new GroupRound(1,RoundMode.Chat,"任务",[a,b]);
        var drafts = Discussion.Compose([],first);
        Check(drafts[0].Text.Contains("只做甲") && !drafts[0].Text.Contains("只做乙") &&
            drafts.All(m => !m.Text.Contains("alias")), "only own configured roles, no local aliases");
        a.Update("ok", "answer A", share: true);
        b.Update("ok", "answer B", share: true);
        var review = Discussion.Compose([first], new(2, RoundMode.Review, "check", [a,b]));
        Check(review[0].Text.Contains("answer B") && !review[0].Text.Contains("answer A") &&
              review[1].Text.Contains("answer A") && !review[1].Text.Contains("answer B"), "mutual review excludes own content");
        b.Include = false;
        var followUp = Discussion.Compose([first], new(2, RoundMode.Chat, "follow up", [a]));
        Check(!followUp[0].Text.Contains("answer B") && followUp[0].Text.Contains("answer A"), "opt-out respected in follow-up");
        bool Rejected(Action action)
        {
            try { action(); return false; }
            catch (InvalidOperationException) { return true; }
        }
        Check(Rejected(() => Discussion.Compose([first], new(2,RoundMode.Review,"review",[a,b]))), "cannot forward opted-out response by peer review");
        var planner = new GroupRound(1,RoundMode.Split,"任务",[a]) { Roster = [a,b] };
        a.Update("ok","成员 1 | 任务 A\n成员 1 | 任务 B", share: true);
        Check(Rejected(() => Discussion.ParseSplit(planner)), "reject repeated assignment");
        a.Update("ok","成员 1 | 任务 A", share: true);
        Check(Rejected(() => Discussion.ParseSplit(planner)), "reject missing assignments");
        a.Update("ok","成员 2 | 任务 B\n成员 1 | 任务 A", share: true);
        var jobs = Discussion.ParseSplit(planner);
        Check(jobs[a.Id] == "任务 A" && jobs[b.Id] == "任务 B", "parse subtask by stable ID");
    }

    private static void Click(Button button)
    {
        if (!button.IsEnabled) throw new Exception($"Disabled: {button.Name}");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    // React only to this test window's dialogs, and never to an actual website.
    private static void ClickThrough(MainWindow host, Button button, int dialogs = 1, bool confirm = true)
    {
        void Answer(int remaining)
        {
            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                var dialog = host.OwnedWindows.Cast<Window>().Single();
                dialog.Opacity = 0;
                var body = (StackPanel)dialog.Content;
                if (remaining > 1) Answer(remaining - 1);
                if (!confirm) { dialog.DialogResult = false; return; }
                Click((Button)((StackPanel)body.Children[body.Children.Count - 1]).Children[1]);
            }));
        }
        Answer(dialogs);
        Click(button);
    }

    private static async Task WaitUntil(Func<bool> condition, int ms = 15000)
    {
        for (int i = 0; i < ms / 100; i++)
        {
            if (condition()) return;
            await Task.Delay(100);
        }
        throw new TimeoutException("integration test timeout");
    }

    private static void Render(MainWindow host, string name)
    {
        host.UpdateLayout();
        var target = new RenderTargetBitmap((int)host.ActualWidth,(int)host.ActualHeight,96,96,PixelFormats.Pbgra32);
        target.Render(host.Surface);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var output = File.Create(Path.Combine(RunFolder, name + ".png"));
        encoder.Save(output);
    }

    private static async Task CheckGroup(MainWindow host, BrowserSession a, BrowserSession b, AccountRow rowA, AccountRow rowB)
    {
        var wa = a.View.CoreWebView2;
        var wb = b.View.CoreWebView2;
        await wa.ExecuteScriptAsync("fetch('/api/subscription').then(r=>r.text()).then(t=>window.received=t.length).catch(()=>window.received=-1);void 0");
        await WaitUntil(() => a.Balance != null, 8000);
        Check(a.Balance?.Remaining == 57.6 && b.Balance == null, "real WebView response assigned only to its own account");
        await wa.ExecuteScriptAsync("fetch('/', {method:'POST'}).then(r=>r.text()).then(t=>window.received=t.length);void 0");
        await WaitUntil(() => a.Balance?.Remaining == 77.6, 8000);
        Check(a.Balance?.Remaining == 77.6 && b.Balance == null, "same-origin RSC refresh");
        await wb.ExecuteScriptAsync("document.body.innerHTML='<article><div data-testid=usage>已用 45%</div></article>'");
        Check(!await b.RefreshQuotaAsync() && b.Balance == null, "ignore quota text in messages");
        await wb.ExecuteScriptAsync("document.body.innerHTML='<div data-testid=usage>Usage 72% remaining</div>'");
        Check(await b.RefreshQuotaAsync() && b.Balance?.Remaining == 72, "unambiguous remaining widget");
        await wb.ExecuteScriptAsync("document.body.innerHTML='<div data-testid=usage>已使用 91%<br>明天重置</div>'");
        Check(await b.RefreshQuotaAsync() && b.Balance?.Remaining == 9 && rowB.LowQuota, "visible usage widget and low quota");
        // This simulated two-member exchange also supplies the README screenshot.
        rowA.Data = rowA.Data with { Alias = "青禾", Role = "主笔", Duty = "拟写邀请" };
        rowB.Data = rowB.Data with { Alias = "木棉", Role = "校对", Duty = "检查活动信息" };
        rowA.Update();
        rowB.Update();
        const string setup = """
            document.body.innerHTML='<main><div data-message-author-role="assistant">旧消息</div><form><textarea></textarea><button type="button" aria-label="Send">Send</button></form></main>';
            window.prompts=[];
            document.querySelector('button').onclick=()=>{
              const field=document.querySelector('textarea');
              const text=field.value, id=text.match(/MD-[0-9a-f]{16}/)[0];
              window.prompts.push(text);
              field.value='';
              const add=(role,body)=>{
                const block=document.createElement('div');
                block.dataset.messageAuthorRole=role;
                block.innerText=body;
                document.querySelector('main').prepend(document.createElement('hr'));
                document.querySelector('main').append(block);
                return block;
              };
              add('user',text);
              if (window.quiet) return;
              const reply=text.includes('把总任务拆成')?'成员 1 | 拟写邀请\n成员 2 | 核对活动信息':
                  text.includes('逐一评审')?'评审结果'+window.who:text.includes('综合下面')?'综合结论':window.example;
              const out=add('assistant',id+'-BEGIN\n短暂的流式片段');
              setTimeout(()=>{out.innerText=id+'-BEGIN\n'+reply+'\n'+id+'-END'},250);
            }; void 0
            """;
        const string firstAnswer = "周六下午两点，带一本你舍得送人的好书来巷口书店，换一个没读过的故事。";
        const string secondAnswer = "时间和地点都明确了。建议补上一句换书规则，方便读者提前准备。";
        await wa.ExecuteScriptAsync($"window.who='甲';window.example={JsonSerializer.Serialize(firstAnswer)};" + setup);
        await wb.ExecuteScriptAsync($"window.who='乙';window.example={JsonSerializer.Serialize(secondAnswer)};" + setup);
        rowA.Checked = rowB.Checked = true;
        Click(host.ChatTab);
        Check(host.DiscussionArea.IsVisible && !a.View.IsVisible && !b.View.IsVisible, "group page hides both official WebViews");
        _ = host.Dispatcher.BeginInvoke(new Action(() =>
        {
            var dialog = host.OwnedWindows.Cast<Window>().Single();
            dialog.Opacity = 0;
            var panel = (StackPanel)dialog.Content;
            panel.Children.OfType<TextBox>().Single().Text = "社区活动文案";
            Click((Button)((StackPanel)panel.Children[panel.Children.Count - 1]).Children[1]);
        }));
        Click(host.RenameTopic);
        Check(((WorkTopic)host.Topics.SelectedItem).Title == "社区活动文案", "topic name can be chosen locally");
        Render(host,"group-start");
        Check(await a.ReadReplyAsync("1234567812345678") == null, "cannot collect old text");
        host.Draft.Text = "巷口书店周六下午两点办换书会。请写一句邀请，再检查有没有遗漏。";
        ClickThrough(host,host.Send,confirm:false);
        Check(await wa.ExecuteScriptAsync("prompts.length") == "0", "group preview cancel");
        async Task Run(Button button, int dialogs = 1)
        {
            ClickThrough(host,button,dialogs);
            await WaitUntil(() => host.NewTopic.IsEnabled, 24000);
            Console.WriteLine("Round " + host.Feedback.Text);
        }
        static async Task<string> Last(CoreWebView2 view) =>
            JsonSerializer.Deserialize<string>(await view.ExecuteScriptAsync("prompts.at(-1)"))!;
        WorkTopic Topic() => (WorkTopic)host.Topics.SelectedItem;
        await Run(host.SplitTask,2);
        Check(Topic().Title == "社区活动文案" && !(await Last(wa)).Contains("社区活动文案"), "title not overwritten or sent to planner");
        Check(Topic().Rounds.Last().Mode == RoundMode.Split && (await Last(wa)).Contains("校对") &&
            await wb.ExecuteScriptAsync("prompts.length") == "0","planner receives role descriptions once");
        await Run(host.SplitTask);
        Check((await Last(wa)).Contains("拟写邀请") && !(await Last(wa)).Contains("核对活动信息") &&
            (await Last(wb)).Contains("核对活动信息"),"individual jobs sent to correct accounts");
        Check(Topic().Rounds.Last().Answers.All(x => x.Collected && x.Include) &&
            Topic().Rounds.Last().Answers.Select(x => x.Body).SequenceEqual([firstAnswer, secondAnswer]),
            "collect only final tagged answers from hidden pages");
        Render(host,"group-chat");
        host.Width = 950;
        host.Height = 660;
        await Task.Delay(120);
        Render(host,"group-small");
        await Run(host.PeerReview);
        Check((await Last(wa)).Contains(secondAnswer) && !(await Last(wa)).Contains(firstAnswer) &&
            (await Last(wb)).Contains(firstAnswer), "UI review sends peers' answers");
        await Run(host.Summarize,2);
        Check((await Last(wa)).Contains("评审结果乙") && Topic().Rounds.Last().Answers.Single().Body == "综合结论",
            "selected summary includes review");
        host.Draft.Text = "第一个排队任务";
        Click(host.Enqueue);
        host.Draft.Text = "第二个排队任务";
        Click(host.Enqueue);
        Check((await Last(wa)).Contains("评审结果乙") && host.RunQueue.IsEnabled, "enqueue does not submit");
        await Run(host.RunQueue);
        Check(await wa.ExecuteScriptAsync("prompts.at(-2).includes('第一个排队任务') && prompts.at(-1).includes('第二个排队任务') && !prompts.at(-1).includes('第一个排队任务')") == "true",
            "FIFO, no carryover between topics");
        await wb.ExecuteScriptAsync("window.quiet=true");
        host.Draft.Text = "等待中";
        Click(host.Enqueue);
        host.Draft.Text = "不能提前发送";
        Click(host.Enqueue);
        ClickThrough(host,host.RunQueue);
        await WaitUntil(() => host.Surface.IsEnabled && host.StopWaiting.IsVisible);
        Click(host.StopWaiting);
        await WaitUntil(() => host.NewTopic.IsEnabled);
        Check(host.RunQueue.IsEnabled && !(await Last(wa)).Contains("不能提前发送"), "cancel pauses unsent jobs");
        while (host.Topics.Items.Count > 1 || Topic().Waiting != null || Topic().Rounds.Count > 0)
            ClickThrough(host,host.RemoveTopic);
        Click(host.WebTab);
    }
}
