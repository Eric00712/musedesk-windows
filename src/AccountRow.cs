using System.ComponentModel;

namespace MuseDesk;

internal sealed class AccountRow(Account account, Action onChange) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    internal Account Data { get; set; } = account;
    internal BrowserSession? Session { get; set; }
    internal Task Released { get; set; } = Task.CompletedTask;
    internal string? LastResult { get; set; }
    public string Alias => Data.Alias;
    internal int MemberNumber { get; init; }
    public string NumberedAlias => $"{MemberNumber} · {Alias}";
    public string RoleLabel => Data.Role.Length > 0 ? Data.Role : Data.Duty.Length > 0 ? "已分工" : "设分工";
    public string RoleTip => Data.Duty.Length == 0 ? "自定义角色名和职责，可留空" : Data.Duty;
    public string Label => LastResult ?? Session?.Status ?? "未打开";
    public string QuotaLabel => Session?.Balance is { } q ? $"{q.Summary}   ·   {q.Observed:HH:mm}" : "额度未读取";
    public string QuotaTip => Session?.Balance?.Detail ?? "在 Muse 官网打开用量或订阅面板后点击「读取额度」。";
    public double QuotaValue => Session?.Balance?.Remaining ?? 0;
    public bool LowQuota => Session?.Balance?.Remaining is <= 15;
    public bool HasPercent => Session?.Balance?.Remaining != null;
    public bool Eligible => Session?.Capture() != null;
    private bool selected;
    public bool Checked
    {
        get => selected;
        set
        {
            if (selected == value || value && !Eligible) return;
            selected = value;
            Update();
        }
    }

    internal void Update()
    {
        if (!Eligible) selected = false;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        onChange();
    }
}
