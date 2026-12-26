using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MuseDesk;

public partial class MainWindow
{
    private readonly ObservableCollection<WorkTopic> topics = [new("新话题")];
    private int nextMember;
    private WorkTopic Current => (Topics.SelectedItem as WorkTopic) ?? topics[0];
    private bool chat;
    private bool scanning;
    private CancellationTokenSource? running;
    private string progress = "";
    private string chatDraft = "", webDraft = "";
    private const string ChatHint = "核对后才发送。追问会带上上一题和可分享的答复，智能分工会把角色职责交给规划账号。";
    private const string WebHint = "任务交由 Muse 云端处理。请勿提交需要留在本机的内容。";

    private void WebTabClick(object sender, RoutedEventArgs e) => SetTab(false);
    private void ChatTabClick(object sender, RoutedEventArgs e) => SetTab(true);
    private void SetTab(bool showChat)
    {
        if (chat == showChat) return;
        if (chat) chatDraft = Draft.Text;
        else webDraft = Draft.Text;
        chat = showChat;
        Draft.Text = chat ? chatDraft : webDraft;
        Feedback.Text = chat ? ChatHint : WebHint;
        Refresh();
    }

    private void RenderDiscussion()
    {
        if (Topics == null || topics.Count == 0) return;
        bool free = running == null && !busy;
        var topic = Current;
        bool queued = topic.Waiting != null;
        int waiting = topics.Count(t => t.Waiting != null);
        ChatTab.Background = (Brush)FindResource(chat ? "Teal" : "Line");
        ChatTab.Foreground = chat ? Brushes.White : (Brush)FindResource("Ink");
        WebTab.Background = (Brush)FindResource(chat ? "Line" : "Teal");
        WebTab.Foreground = chat ? (Brush)FindResource("Ink") : Brushes.White;
        BrowserArea.Visibility = When(!chat);
        DiscussionArea.Visibility = ChatActions.Visibility = RoundTools.Visibility = When(chat);
        AccountActions.Visibility = When(!chat && Active != null);
        AccountActions.IsEnabled = free;
        ReadQuota.IsEnabled = !scanning && rows.Any(r => r.Eligible);
        CloseAll.IsEnabled = free && rows.Any(r => r.Session != null);
        InputTitle.Text = chat ? "讨论" : "同一任务";
        Send.Content = chat ? "预览群聊" : "核对并发送";
        Placeholder.Text = chat ? "输入问题或下一轮要求。直接互评、汇总时可留空。" :
            "在这里写下任务。确认后才会填入所选账号的当前对话。";
        Send.IsEnabled &= free && !(chat && queued);
        if (!chat) return;
        TitleText.Text = "AI 群聊";
        Domain.Text = running != null ? progress : $"本机保留 {topics.Count} 个话题   ·   {waiting} 项待执行   ·   退出后清空";
        NoRounds.Visibility = When(!queued && topic.Rounds.Count == 0);
        ChatScroll.Visibility = When(topic.Rounds.Count > 0);
        QueuePreview.Visibility = When(queued);
        if (topic.Waiting is { } ids)
        {
            var names = ids.Select(id => rows.FirstOrDefault(r => r.Data.Id == id)?.Alias ?? "账号不存在");
            QueuePreview.Text = "待执行  ·  " + string.Join("、", names) +
                "\n\n" + topic.TaskText + "\n\n执行前会核对所有任务和分工。队列会依次发送到各账号的当前网页对话。";
        }
        NewTopic.IsEnabled = RemoveTopic.IsEnabled = RenameTopic.IsEnabled = Topics.IsEnabled = free;
        RunQueue.IsEnabled = free && waiting > 0;
        RunQueue.Content = $"执行队列 ({waiting})";
        StopWaiting.Visibility = When(running != null);
        Enqueue.IsEnabled = free && rows.Any(r => r.Checked) && !string.IsNullOrWhiteSpace(Draft.Text);
        bool split = topic.Rounds.LastOrDefault()?.Mode == RoundMode.Split;
        SplitTask.Content = split ? "按分工派发" : "智能分工";
        SplitTask.IsEnabled = free && !queued && (split || !string.IsNullOrWhiteSpace(Draft.Text) && rows.Count(a => a.Checked) >= 2);
        PeerReview.IsEnabled = Summarize.IsEnabled = free && topic.Rounds.Count > 0 && !split;
    }

    private async void QuotaClick(object sender, RoutedEventArgs e)
    {
        var sessions = rows.Where(r => r.Eligible).Select(r => r.Session!).ToArray();
        if (scanning || sessions.Length == 0) return;
        scanning = true;
        Refresh();
        try
        {
            var updates = await Task.WhenAll(sessions.Select(s => s.RefreshQuotaAsync()));
            Feedback.Text = $"本次从用量区读取 {updates.Count(ok => ok)}/{sessions.Length} 个。未更新的保留上次读数，打开官网订阅或用量面板后可再读。";
        }
        finally { scanning = false; Refresh(); }
    }

    private void RoleClick(object sender, RoutedEventArgs e)
    {
        if (running != null) { Feedback.Text = "请在本次执行结束后修改分工。"; return; }
        if ((sender as FrameworkElement)?.DataContext is not AccountRow row ||
            Dialogs.Assign(this, row.Data) is not { } data || !Save(rows.Select(r => r == row ? data : r.Data))) return;
        row.Data = data;
        row.Update();
    }

    private void TopicSelected(object sender, SelectionChangedEventArgs e)
    {
        if (Topics.SelectedItem is not WorkTopic topic) return;
        Feed.ItemsSource = topic.Rounds;
        Feedback.Text = topic.Waiting != null ? "排队任务各自成题，不引用其他话题。官网原对话仍会保留自己的上下文。" :
            chat ? ChatHint : WebHint;
        ChatScroll.ScrollToEnd();
        Refresh();
    }

    private void AddTopic(WorkTopic topic)
    {
        topics.Add(topic);
        Topics.SelectedItem = topic;
    }

    private void NewTopicClick(object sender, RoutedEventArgs e)
    {
        if (running != null) return;
        AddTopic(new WorkTopic($"新话题 {topics.Count + 1}"));
        Feedback.Text = "新话题不会转发其他话题的内容。如需清空官网上下文，请在各账号中另开对话。";
    }

    private void RenameTopicClick(object sender, RoutedEventArgs e)
    {
        if (Dialogs.Name(this, topics.Where(t => t != Current).Select(t => t.Title), Current.Title, true) is not { } name) return;
        Current.Title = name;
        Current.Named = true;
        Current.Notify();
    }

    private void RemoveTopicClick(object sender, RoutedEventArgs e)
    {
        if (running != null || !Dialogs.Confirm(this, "移除本地话题？", "此话题的本地答复或排队任务会被清除。不会撤回官网任务。",
            Current.Title, "移除", true)) return;
        var topic = Current;
        if (topics.Count == 1) topics.Add(new("新话题"));
        topics.Remove(topic);
        Topics.SelectedIndex = 0;
        Refresh();
    }

    private void EditReplyClick(object sender, RoutedEventArgs e)
    {
        if (running != null) { Feedback.Text = "请等待收集结束，或点击「停止收集」后补录。"; return; }
        if ((sender as FrameworkElement)?.DataContext is GroupReply reply && Dialogs.Edit(this, reply) is { } text)
        {
            reply.Update("本机修订 · 默认不分享", text);
            Current.Notify();
            Refresh();
        }
    }

    private static string ShortTitle(string question)
    {
        string text = new(question.Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).Take(24).ToArray());
        return LocalStore.ValidAlias(text) ? text : "讨论";
    }

    private void EnqueueClick(object sender, RoutedEventArgs e)
    {
        var members = rows.Where(a => a.Checked).Select(a => a.Data.Id).ToArray();
        string task = Draft.Text.Trim();
        if (running != null || members.Length == 0 || task.Length == 0) return;
        AddTopic(new(ShortTitle(task)) { TaskText = task, Waiting = members });
        Draft.Clear();
        Feedback.Text = "已加入本地队列。可继续输入下一项，点击「执行队列」统一核对。";
    }

    private void StopClick(object sender, RoutedEventArgs e) => running?.Cancel();
    private async void QueueRunClick(object sender, RoutedEventArgs e) => await SubmitRound(RoundMode.Chat, true);
    private async void PeerClick(object sender, RoutedEventArgs e) => await SubmitRound(RoundMode.Review);
    private async void SummaryClick(object sender, RoutedEventArgs e) => await SubmitRound(RoundMode.Summary);
    private async void SplitClick(object sender, RoutedEventArgs e) => await SubmitRound(RoundMode.Split);

    private sealed record Recipient(AccountRow Row, BrowserSession Browser, TargetPage Page, Delivery Message);
    private sealed record Plan(WorkTopic Topic, GroupRound Round, Recipient[] Targets);

    private static GroupReply Member(AccountRow member) => new(member.Data, member.MemberNumber);

    private Plan Prepare(WorkTopic topic, RoundMode mode, Guid[] ids, string instruction,
        GroupReply[]? roster = null, Dictionary<Guid, string>? assignments = null)
    {
        var members = ids.Select(id => rows.FirstOrDefault(r => r.Data.Id == id)
            ?? throw new InvalidOperationException("成员不存在，请检查任务。")).ToArray();
        if (members.Length == 0 || members.Any(m => !m.Eligible))
            throw new InvalidOperationException("请先打开所有参与账号，登录后进入目标对话。");
        var answers = members.Select(Member).ToArray();
        var round = new GroupRound(topic.Rounds.Count + 1, mode, instruction, answers)
        {
            Roster = roster, Assignments = assignments
        };
        var messages = Discussion.Compose(topic.Rounds, round);
        return new(topic, round, messages.Select((message, i) => new Recipient(members[i],
            members[i].Session!, members[i].Session!.Capture()!.Value, message)).ToArray());
    }

    private async Task SubmitRound(RoundMode mode, bool queue = false)
    {
        if (busy || running != null || !chat) return;
        try
        {
            Plan[] plans;
            if (queue)
            {
                plans = topics.Where(t => t.Waiting != null).Select(t => Prepare(t, mode, t.Waiting!, t.TaskText)).ToArray();
                if (plans.Length == 0) return;
            }
            else
            {
                if (Current.Waiting != null) return;
                var ids = rows.Where(r => r.Checked).Select(r => r.Data.Id).ToArray();
                GroupReply[]? roster = null;
                Dictionary<Guid, string>? assignments = null;
                string question = Draft.Text.Trim();
                if (mode == RoundMode.Split && Current.Rounds.LastOrDefault() is { Mode: RoundMode.Split } split)
                {
                    assignments = Discussion.ParseSplit(split);
                    if (!assignments.Keys.ToHashSet().SetEquals(ids))
                        throw new InvalidOperationException("请勾选分工时的全部成员，或新建话题重新规划。");
                    mode = RoundMode.Chat;
                    question = split.Question + (question.Length == 0 ? "" : "\n补充要求：" + question);
                }
                else if (mode == RoundMode.Split)
                {
                    var options = rows.Where(r => r.Checked).ToArray();
                    if (options.Length < 2 || question.Length == 0) return;
                    if (Dialogs.Choose(this, options, true) is not { } planner) return;
                    roster = options.Select(Member).ToArray();
                    ids = [planner.Data.Id];
                }
                else if (mode == RoundMode.Summary)
                {
                    var options = rows.Where(r => r.Eligible).ToArray();
                    if (options.Length == 0) { Feedback.Text = "请先打开用于汇总的账号。"; return; }
                    if (Dialogs.Choose(this, options) is not { } selected) return;
                    ids = [selected.Data.Id];
                }
                if (question.Length == 0 && mode == RoundMode.Chat) return;
                if (question.Length == 0) question = mode == RoundMode.Review ? "相互评审并修订结论。" : "请汇总本题的最终答案。";
                plans = [Prepare(Current, mode, ids, question, roster, assignments)];
            }
            int count = plans.Sum(p => p.Targets.Length);
            string preview = string.Join("\n\n", plans.SelectMany((p, n) => p.Targets.Select(t =>
                $"━━ 任务 {n + 1}  →  {t.Row.Alias} ━━\n{t.Message.Text}")));
            string note = "以下各段将分别提交给对应的 Muse 云端对话，可能消耗额度。请检查参与账号、职责和跨账号引用。"
                + (queue ? "队列按顺序执行，每项并行发送。上一项收集不完整时暂停。" : "");
            if (!Dialogs.Confirm(this, $"{(queue ? "执行队列" : Discussion.Label(mode))} · 共 {count} 次发送",
                note, preview, "确认发送")) return;
            using var stop = new CancellationTokenSource();
            running = stop;
            int finished = 0, total = 0;
            bool interrupted = false;
            foreach (var plan in plans)
            {
                if (stop.IsCancellationRequested) break;
                if (plan.Targets.Any(t => t.Row.Session != t.Browser || t.Browser.Capture() != t.Page))
                {
                    Feedback.Text = "有页面发生变化，未发送当前项及后续任务。请核对后再执行。";
                    return;
                }
                var topic = plan.Topic;
                Topics.SelectedItem = topic;
                if (!queue && topic.Rounds.Count == 0 && !topic.Named)
                    topic.Title = ShortTitle(plan.Round.Question);
                topic.Waiting = null;
                topic.Rounds.Add(plan.Round);
                topic.Notify();
                string step = queue ? $"队列 {finished + 1}/{plans.Length}" : Discussion.Label(mode);
                progress = step + " · 正在提交";
                Refresh();
                ChatScroll.UpdateLayout();
                ChatScroll.ScrollToEnd();
                SetBusy(true);
                try
                {
                    await Task.WhenAll(plan.Targets.Select(DispatchMember));
                    if (!queue && plan.Targets.Any(t => t.Message.Answer.Pending)) Draft.Clear();
                }
                finally { SetBusy(false); }
                Feedback.Text = "正在收集文字答复。停止收集后可补录，不会取消已提交给 Muse 的任务。";
                void Report()
                {
                    int received = plan.Round.Answers.Count(a => a.Ready);
                    int waiting = plan.Round.Answers.Count(a => a.Pending);
                    progress = $"{step}   ·   已收集 {received}/{plan.Targets.Length}   ·   等待 {waiting}   ·   待核对 {plan.Targets.Length - received - waiting}";
                    topic.Notify();
                    Refresh();
                }
                Report();
                await Task.WhenAll(plan.Targets.Where(t => t.Message.Answer.Pending)
                    .Select(t => Collect(t, stop.Token, Report)));
                finished++;
                total += plan.Round.Answers.Count(a => a.Ready);
                interrupted = plan.Round.Answers.Any(a => !a.Collected);
                if (interrupted) break;
            }
            Feedback.Text = $"已收集 {total}/{count} 份答复。" +
                (stop.IsCancellationRequested ? "已停止收集，已提交任务可能继续运行。" :
                 interrupted ? "请核对未完成项，可补录答复。未执行的任务仍在队列中。" :
                 mode == RoundMode.Split ? "请核对或修订方案，再点击「按分工派发」。" : "可继续追问、互评或指定汇总。");
        }
        catch (InvalidOperationException ex) { Feedback.Text = ex.Message; }
        catch { Feedback.Text = "本轮已停止。请核对各账号网页回执，勿直接重发。"; }
        finally { running = null; Refresh(); }
    }

    private static async Task DispatchMember(Recipient target)
    {
        var answer = target.Message.Answer;
        var result = await target.Browser.DispatchAsync(target.Page, target.Message.Text);
        bool sent = result == "clicked";
        target.Row.LastResult = sent ? "等待本轮回复" : Describe(result);
        answer.Update(target.Row.LastResult, pending: sent);
        target.Row.Update();
    }

    private static async Task Collect(Recipient recipient, CancellationToken token, Action update)
    {
        var answer = recipient.Message.Answer;
        var row = recipient.Row;
        string prior = "";
        int stable = 0;
        var elapsed = Stopwatch.StartNew();
        try
        {
            while (elapsed.Elapsed < TimeSpan.FromMinutes(5))
            {
                await Task.Delay(1100, token);
                if (row.Session != recipient.Browser || !recipient.Browser.Initialized) break;
                var sample = await recipient.Browser.ReadReplyAsync(recipient.Message.Key);
                token.ThrowIfCancellationRequested();
                if (sample?.TooLong == true) { answer.Update("回复超过 5 万字，请在官网核对并补录"); break; }
                if (sample == null || sample.Busy || string.IsNullOrWhiteSpace(sample.Text)) { stable = 0; continue; }
                stable = sample.Text == prior ? stable + 1 : 1;
                prior = sample.Text;
                if (stable < (sample.Complete ? 2 : 6)) continue;
                answer.Collected = sample.Complete;
                answer.Update(sample.Complete ? "已收集" : "缺少结束标记，请核对后勾选分享", prior, share: sample.Complete);
                break;
            }
            if (answer.Pending) answer.Update("未识别到完整答复，请从官网补录");
        }
        catch (OperationCanceledException) { answer.Update("已停止收集，可手动补录"); }
        finally
        {
            row.LastResult = answer.Status;
            row.Update();
            update();
        }
    }
}
