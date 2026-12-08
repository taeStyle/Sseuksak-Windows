// 시작: 하나만 켜지게 하고, 트레이 아이콘을 올리고, 1분마다 정해진 검사 시각을 본다.
using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace Sseuksak.App;

public partial class App : Application
{
    Mutex? single;
    EventWaitHandle? showSignal;
    internal AppModel Model { get; private set; } = null!;
    internal Tray Tray { get; private set; } = null!;
    CleanWindow? cleanWindow;
    SettingsWindow? settingsWindow;
    MenuPopup? menu;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMinutes(1) };

    internal static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool background = Array.Exists(e.Args, a => a == "--background");
        int snap = Array.IndexOf(e.Args, "--snapshot");
        if (snap >= 0 && snap + 1 < e.Args.Length) { Snapshot.Run(e.Args[snap + 1], Array.Exists(e.Args, a => a == "--en")); return; }

        // 이미 켜져 있으면 그쪽 창을 열게 하고 끝낸다
        single = new Mutex(true, @"Local\Sseuksak.Single", out bool first);
        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Sseuksak.Show");
        if (!first)
        {
            showSignal.Set();
            Shutdown();
            return;
        }
        new Thread(() => { while (showSignal.WaitOne()) Dispatcher.BeginInvoke(() => ShowClean()); }) { IsBackground = true }.Start();

        Model = new AppModel();
        LaunchAtLogin.Refresh();
        bool firstRun = Model.Settings.LastScan == null;
        Tray = new Tray(Model, () => ShowMenu());
        Model.Changed += () => { Tray.Update(); menu?.Render(); };

        timer.Tick += (_, _) => Model.Tick();
        timer.Start();

        if (firstRun) Model.Scan();
        if (!background)
        {
            if (firstRun) Tray.Balloon(Sseuksak.Core.L.T("쓱싹이 알림 영역에 있어요. 아이콘을 누르면 메뉴가 열려요.", "Sseuksak lives in the notification area. Click the icon to open the menu."));
            ShowClean();
        }
    }

    internal void ShowMenu()
    {
        menu ??= new MenuPopup(Model);
        menu.Toggle();
    }

    internal void ShowClean()
    {
        menu?.Hide();
        if (cleanWindow == null)
        {
            cleanWindow = new CleanWindow(Model);
            cleanWindow.Closed += (_, _) => cleanWindow = null;
            cleanWindow.Show();
        }
        if (cleanWindow.WindowState == WindowState.Minimized) cleanWindow.WindowState = WindowState.Normal;
        cleanWindow.Activate();
        if (Model.Result == null && !Model.Scanning) Model.Scan();
    }

    internal void ShowSettings()
    {
        menu?.Hide();
        if (settingsWindow == null)
        {
            settingsWindow = new SettingsWindow(Model);
            settingsWindow.Closed += (_, _) => settingsWindow = null;
            settingsWindow.Show();
        }
        settingsWindow.Activate();
    }

    /// 언어를 바꾸면 열린 창을 모두 다시 그린다.
    internal void Relabel()
    {
        cleanWindow?.Render();
        settingsWindow?.Render();
        menu?.Render();
        Tray.Update();
    }

    internal void Quit()
    {
        Model.Save();
        Tray.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { Tray?.Dispose(); } catch { }
        single?.Dispose();
        base.OnExit(e);
    }
}
