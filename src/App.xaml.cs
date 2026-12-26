using System.Windows;

namespace MuseDesk;

public partial class App : Application
{
    private Mutex? single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        single = new Mutex(true, @"Local\MuseDesk-2602865b-e83e-48af-b2a0-4312a7fdb559", out var first);
        if (!first)
        {
            MessageBox.Show("MuseDesk 已在运行。请切回已打开的窗口。", "MuseDesk");
            Shutdown();
            return;
        }
        try
        {
            var store = new LocalStore(LocalStore.DefaultRoot);
            MainWindow = new MainWindow(store, store.Load());
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show("启动失败。请检查当前 Windows 用户、数据目录权限和程序文件是否完整。\n"
                + "为保护原有清单，程序不会重置本地数据。\n" + ex.GetType().Name, "MuseDesk");
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        single?.Dispose();
        base.OnExit(e);
    }
}
