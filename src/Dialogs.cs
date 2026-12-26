using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MuseDesk;

internal static class Dialogs
{
    private static Window Create(Window owner, string title, out StackPanel panel)
    {
        panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = new Window
        {
            Owner = owner, Title = "MuseDesk", Content = panel, Width = 530,
            ShowInTaskbar = false, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold });
        return dialog;
    }

    private static TextBlock Paragraph(string value) => new()
    {
        Text = value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12),
        LineHeight = 23, Foreground = (Brush)Application.Current.FindResource("Muted")
    };

    private static Button Buttons(Window dialog, StackPanel panel, string label, bool danger = false)
    {
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0)
        };
        var cancel = new Button { Content = "取消", IsCancel = true, Margin = new Thickness(0, 0, 10, 0) };
        var ok = new Button { Content = label, Style = (Style)dialog.FindResource("Primary") };
        if (danger) ok.Background = ok.BorderBrush = Brushes.Firebrick;
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        panel.Children.Add(buttons);
        return ok;
    }

    internal static string? Name(Window owner, IEnumerable<string> others, string? current = null, bool topic = false)
    {
        var dialog = Create(owner, topic ? "修改话题名称" : current == null ? "添加本地账号" : "修改昵称", out var panel);
        panel.Children.Add(Paragraph(topic ? "话题名称只在本地显示，最多 32 个字符。" : "昵称仅保存在这台电脑上。请在官网输入登录信息。"));
        var name = new TextBox { Text = current ?? "", MaxLength = 32 };
        panel.Children.Add(name);
        var submit = Buttons(dialog, panel, current == null ? "添加" : "保存");
        submit.IsDefault = true;
        void Check() => submit.IsEnabled = LocalStore.ValidAlias(name.Text.Trim()) &&
            !others.Contains(name.Text.Trim(), StringComparer.OrdinalIgnoreCase);
        name.TextChanged += (_, _) => Check();
        Check();
        submit.Click += (_, _) => dialog.DialogResult = true;
        dialog.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        return dialog.ShowDialog() == true ? name.Text.Trim() : null;
    }

    internal static Account? Assign(Window owner, Account account)
    {
        var dialog = Create(owner, "分工 · " + account.Alias, out var panel);
        panel.Children.Add(Paragraph("自定义角色名（可留空，最多 32 个字符）"));
        var role = new TextBox { Text = account.Role, MaxLength = 32 };
        panel.Children.Add(role);
        panel.Children.Add(Paragraph("职责与工作方式（可留空，最多 2000 个字符）"));
        var duty = new TextBox { Text = account.Duty, MaxLength = 2000, Height = 128,
            TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(duty);
        panel.Children.Add(Paragraph("分工在本机加密保存。普通群聊只发给此账号，智能分工时也会发给你选定的规划账号。清空两项并保存即可取消分工。"));
        var ok = Buttons(dialog, panel, "保存分工");
        role.TextChanged += (_, _) => ok.IsEnabled = string.IsNullOrWhiteSpace(role.Text) || LocalStore.ValidAlias(role.Text.Trim());
        ok.Click += (_, _) => dialog.DialogResult = true;
        return dialog.ShowDialog() == true ? account with { Role = role.Text.Trim(), Duty = duty.Text.Trim() } : null;
    }

    internal static string? Edit(Window owner, GroupReply reply)
    {
        var dialog = Create(owner, reply.EditLabel + " · " + reply.Name, out var panel);
        panel.Children.Add(Paragraph("粘贴或修订此成员的本轮答复。保存只更新本地群聊，勾选「可分享」后才会加入后续预览。"));
        var input = new TextBox { Text = reply.Body, Height = 240, AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(input);
        var ok = Buttons(dialog, panel, "保存答复");
        ok.IsEnabled = reply.Ready;
        input.TextChanged += (_, _) => ok.IsEnabled = !string.IsNullOrWhiteSpace(input.Text) && input.Text.Length <= 50000;
        ok.Click += (_, _) => dialog.DialogResult = true;
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }

    internal static AccountRow? Choose(Window owner, AccountRow[] options, bool planning = false)
    {
        var dialog = Create(owner, planning ? "指定规划账号" : "指定汇总账号", out var panel);
        panel.Children.Add(Paragraph(planning ? "选定账号将收到本次任务及所有勾选成员的角色和职责。生成方案后可以修订，再按分工派发。"
            : "只有下列选定的一个账号会收到本题、可分享的回答及评审。"));
        var list = new ComboBox { ItemsSource = options, DisplayMemberPath = "Alias", SelectedIndex = 0, Padding = new Thickness(9) };
        panel.Children.Add(list);
        Buttons(dialog, panel, "查看预览").Click += (_, _) => dialog.DialogResult = true;
        return dialog.ShowDialog() == true ? list.SelectedItem as AccountRow : null;
    }

    internal static bool Confirm(Window owner, string title, string note, string detail, string action, bool danger = false)
    {
        var dialog = Create(owner, title, out var panel);
        panel.Children.Add(new ScrollViewer
        {
            Content = Paragraph(note), MaxHeight = 140, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        panel.Children.Add(new TextBox
        {
            Text = detail, IsReadOnly = true, IsUndoEnabled = false, MaxHeight = 230, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        Buttons(dialog, panel, action, danger).Click += (_, _) => dialog.DialogResult = true;
        return dialog.ShowDialog() == true;
    }
}
