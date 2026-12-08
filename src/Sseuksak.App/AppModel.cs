// 화면이 보는 상태. 검사 결과, 고른 항목, 설정, 정해진 시각의 검사를 맡는다. 맥 Model.swift 와 같은 역할.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Sseuksak.Core;

namespace Sseuksak.App;

sealed class AppModel
{
    public AppSettings Settings { get; }
    readonly SettingsStore store = new(SettingsStore.DefaultPath);
    public Selection Selection { get; } = new();
    public ScanResult? Result => Selection.Result;
    public Disk Disk { get; private set; }
    public CleanReport? LastReport { get; set; }
    public bool Scanning { get; private set; }
    public bool Cleaning { get; private set; }
    public UserPaths Paths { get; } = RealPaths();

    /// 검사가 끝나거나 청소한 뒤, 설정을 바꾼 뒤 화면과 트레이 점을 다시 그리게 한다.
    public event Action? Changed;
    public void Notify() => Application.Current.Dispatcher.BeginInvoke(() => Changed?.Invoke());

    public AppModel()
    {
        Settings = store.Load();
        L.Choice = Settings.Language;
        Settings.FirstRun ??= DateTime.Now;
        Disk = Platform.ReadDisk(Paths.Home);
        Ticker.Tick(Settings, DateTime.Now, new Power(null, true)); // 일정이 없으면 정한다
        Save();
    }

    public void Save() { try { store.Save(Settings); } catch { } }

    // ---------- 읽기 ----------

    public DateTime NextScan => Settings.NextScan ?? Settings.Schedule.Next(DateTime.Now);
    /// 이번 실행에서 아직 검사하지 않았으면 지난번 결과의 합계를 보여 준다.
    public long Reclaimable => Result?.All ?? Settings.LastTotal;
    /// 청소할 때인지 정할 때 쓰는 합계. 저절로 쌓이는 것만.
    public long Junk => Result?.JunkTotal ?? Settings.LastJunk;

    public List<DueReason> Reasons =>
        Result == null && Settings.LastScan == null ? [] :
        Due.Reasons(Junk, Disk.Free, Disk.Total, Settings.LastClean, Settings.FirstRun ?? DateTime.Now, DateTime.Now, Settings.Threshold);
    public bool IsDue => Reasons.Count > 0;

    // ---------- 검사 ----------

    /// background 는 정해진 시각에 돌 때. CPU 와 디스크를 낮은 우선순위로 쓴다.
    public void Scan(bool background = false)
    {
        if (Scanning || Cleaning) return;
        Scanning = true;
        Notify();
        var scanner = new Scanner(Paths) { Exclusions = [.. Settings.Exclusions] };
        var t = new Thread(() =>
        {
            if (background) Platform.BeginBackgroundMode();
            ScanResult r;
            try { r = scanner.Scan(); }
            catch { r = new ScanResult(); }
            finally { if (background) Platform.EndBackgroundMode(); }
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                Selection.Reset(r);
                Disk = Platform.ReadDisk(Paths.Home);
                Scanning = false;
                Settings.LastScan = r.Date;
                Settings.LastTotal = r.All;
                Settings.LastJunk = r.JunkTotal;
                Save();
                Changed?.Invoke();
            });
        }) { IsBackground = true, Priority = background ? ThreadPriority.Lowest : ThreadPriority.BelowNormal, Name = "scan" };
        t.Start();
    }

    /// 1분마다 부른다.
    public void Tick()
    {
        var before = Settings.NextScan;
        var action = Ticker.Tick(Settings, DateTime.Now, Platform.ReadPower());
        if (action == TickAction.Scan) Scan(background: true);
        if (Settings.NextScan != before) { Save(); Notify(); }
    }

    public void Reschedule()
    {
        Settings.ScheduleSig = null;
        Ticker.Tick(Settings, DateTime.Now, new Power(null, true));
        Save();
        Notify();
    }

    // ---------- 청소 ----------

    public IReadOnlyList<Item> ToMove => [.. Selection.Items()];

    /// 켜져 있어서 캐시를 건너뛸 브라우저 이름.
    public IEnumerable<string> RunningBrowsers(IEnumerable<Item> items) =>
        items.Where(i => i.Process != null && System.Diagnostics.Process.GetProcessesByName(i.Process).Length > 0)
             .Select(i => i.Title?.Split(' ')[0] ?? i.Process!).Distinct();

    public void CleanSelected(IntPtr owner)
    {
        var items = ToMove;
        if (items.Count == 0 || Cleaning || Scanning) return;
        Cleaning = true;
        LastReport = null;
        Notify();
        var ctx = new CleanContext { Home = Paths.Home, Exclusions = [.. Settings.Exclusions], Trash = p => Platform.RecycleWithShell(p, owner) };
        var t = new Thread(() =>
        {
            CleanReport rep;
            try { rep = Cleaner.Clean(items, ctx); }
            catch { rep = new CleanReport(); }
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                Settings.ReclaimedTotal += rep.Moved;
                if (rep.Count > 0) Settings.LastClean = DateTime.Now;
                LastReport = rep;
                Cleaning = false;
                Save();
                Changed?.Invoke();
                Scan();
            });
        }) { IsBackground = true, Name = "clean" };
        t.Start();
    }

    public void Exclude(string path)
    {
        if (!Settings.Exclusions.Any(e => string.Equals(Safety.Norm(e), Safety.Norm(path), StringComparison.OrdinalIgnoreCase)))
            Settings.Exclusions.Add(path);
        Selection.Exclude(path);
        Save();
        Notify();
    }

    // ---------- 경로 ----------

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    static string Downloads(string home)
    {
        try
        {
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0)
            {
                var s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p);
                if (!string.IsNullOrEmpty(s)) return s;
            }
        }
        catch { }
        return Path.Combine(home, "Downloads");
    }

    static UserPaths RealPaths()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new UserPaths(home,
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"),
            Downloads(home));
    }
}

/// Windows 시작 시 실행. HKCU 의 Run 키만 쓴다(관리자 권한 없음).
static class LaunchAtLogin
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Sseuksak";
    static string Command => $"\"{Environment.ProcessPath}\" --background";

    public static bool Enabled
    {
        get
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key);
            return k?.GetValue(Name) is string s && s.Length > 0;
        }
        set
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key);
            if (value) k.SetValue(Name, Command); else k.DeleteValue(Name, false);
        }
    }

    /// exe 를 옮겼으면 등록된 경로를 지금 위치로 고친다.
    public static void Refresh() { if (Enabled) Enabled = true; }
}
