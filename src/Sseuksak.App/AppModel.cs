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
        if (Scanning || Cleaning || Removing) return;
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
                AppPicks.IntersectWith(r.Apps.Select(a => a.Path));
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

    /// 켜져 있어서 캐시를 건너뛸 브라우저 이름. Background 는 창 없이 뒤에서만 도는 것(시작 부스트 등).
    public (List<string> Open, List<string> Background) RunningBrowsers(IEnumerable<Item> items)
    {
        var running = items.Where(i => i.Process != null && System.Diagnostics.Process.GetProcessesByName(i.Process).Length > 0)
                           .Select(i => (name: i.Title?.Split(' ')[0] ?? i.Process!, proc: i.Process!)).Distinct().ToList();
        return ([.. running.Where(b => Platform.HasWindow(b.proc)).Select(b => b.name).Distinct()],
                [.. running.Where(b => !Platform.HasWindow(b.proc)).Select(b => b.name).Distinct()]);
    }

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

    // ---------- 앱 지우기 ----------

    /// 지울 앱(Item.Path). 미리 고르지 않는다.
    public HashSet<string> AppPicks { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// 함께 옮기지 않기로 끈 남은 파일.
    public HashSet<string> LeftoverSkips { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool Removing { get; private set; }
    /// 지금 제거 프로그램을 기다리는 앱 이름.
    public string? RemovingName { get; private set; }
    public AppRemovalReport? LastRemoval { get; set; }
    volatile bool stopWaiting;

    public IEnumerable<Item> PickedApps => Result?.Apps.Where(a => AppPicks.Contains(a.Path)) ?? [];
    public IEnumerable<Item> PickedLeftovers(Item app) => Result?.LeftoversOf(app).Where(l => !LeftoverSkips.Contains(l.Path)) ?? [];
    public long PickedAppBytes => PickedApps.Sum(a => a.Size + PickedLeftovers(a).Sum(l => l.Size));

    public void StopWaiting() => stopWaiting = true;

    /// 고른 앱을 하나씩 제거한다. 앱의 제거 프로그램을 실행하고(UAC 가 뜨면 사용자가 직접 누른다),
    /// Uninstall 키가 사라진 것을 확인한 앱만 남은 파일을 휴지통으로 옮긴다.
    public void RemoveApps(IntPtr owner)
    {
        var apps = PickedApps.ToList();
        if (apps.Count == 0 || Removing || Scanning || Cleaning) return;
        var plan = apps.Select(a => (app: a, leftovers: PickedLeftovers(a).ToList())).ToList();
        Removing = true;
        stopWaiting = false;
        LastRemoval = null;
        Notify();
        var t = new Thread(() =>
        {
            var rep = new AppRemovalReport();
            foreach (var (app, leftovers) in plan)
            {
                if (app.App is not { } info) continue;
                RemovingName = app.Name;
                Notify();
                var cmd = AppList.ParseCommand(info.UninstallString, info.WindowsInstaller);
                if (cmd is not { } c) { rep.NotRemoved.Add(app.Name); continue; }
                try
                {
                    using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(c.File, c.Args) { UseShellExecute = true });
                    p?.WaitForExit();
                }
                catch { rep.NotRemoved.Add(app.Name); continue; } // UAC 를 취소했거나 실행할 수 없음
                // 제거 프로그램이 다른 창을 띄우고 먼저 끝나는 경우가 있어서, 키가 사라질 때까지 조금 기다린다
                var until = DateTime.Now.AddMinutes(10);
                while (AppList.StillInstalled(info.Id) && DateTime.Now < until && !stopWaiting) Thread.Sleep(1000);
                stopWaiting = false;
                if (AppList.StillInstalled(info.Id)) { rep.NotRemoved.Add(app.Name); continue; }
                rep.Removed.Add(app.Name);
                rep.Freed += app.Size;
                var ctx = new CleanContext
                {
                    Home = Paths.Home, Exclusions = [.. Settings.Exclusions], Trash = p => Platform.RecycleWithShell(p, owner),
                    RemovedApps = new HashSet<string>([app.Path], StringComparer.OrdinalIgnoreCase),
                };
                try
                {
                    var moved = Cleaner.Clean(leftovers.Where(l => Directory.Exists(l.Path) || File.Exists(l.Path)), ctx);
                    rep.Freed += moved.Moved;
                    rep.Leftovers += moved.Count;
                    rep.Skipped.AddRange(moved.SkipLines());
                }
                catch { }
            }
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                Settings.ReclaimedTotal += rep.Freed;
                if (rep.Removed.Count > 0) Settings.LastClean = DateTime.Now;
                LastRemoval = rep;
                Removing = false;
                RemovingName = null;
                AppPicks.Clear();
                Save();
                Changed?.Invoke();
                Scan();
            });
        }) { IsBackground = true, Name = "uninstall" };
        t.Start();
    }

    // ---------- 용량 지도 ----------

    /// 지금 보고 있는 곳까지의 길. 맨 앞이 홈.
    public List<MapNode> MapTrail { get; } = [];
    public bool Mapping { get; private set; }

    public void BuildMap(string? path = null)
    {
        if (Mapping) return;
        Mapping = true;
        var root = path ?? Paths.Home;
        Notify();
        var t = new Thread(() =>
        {
            Platform.BeginBackgroundMode();
            MapNode node;
            try { node = StorageMap.Build(root, 3); } catch { node = new MapNode(root, true); }
            finally { Platform.EndBackgroundMode(); }
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                Mapping = false;
                if (path == null) { MapTrail.Clear(); MapTrail.Add(node); }
                else
                {
                    // 나눠 두지 않았던 폴더를 새로 훑은 결과로 바꿔 끼운다
                    var cur = MapTrail.LastOrDefault();
                    if (cur != null && cur.Children.TryGetValue(System.IO.Path.GetFileName(path), out var old) && old.Cut)
                        cur.Children[System.IO.Path.GetFileName(path)] = node;
                    MapTrail.Add(node);
                }
                Changed?.Invoke();
            });
        }) { IsBackground = true, Name = "map" };
        t.Start();
    }

    public void OpenMapNode(MapNode n)
    {
        if (!n.IsDirectory || Mapping) return;
        if (n.Cut) BuildMap(n.Path);
        else { MapTrail.Add(n); Notify(); }
    }

    public void MapBack(int keep)
    {
        while (MapTrail.Count > Math.Max(keep, 1)) MapTrail.RemoveAt(MapTrail.Count - 1);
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

/// 앱 지우기 결과.
sealed class AppRemovalReport
{
    public List<string> Removed { get; } = [];
    public List<string> NotRemoved { get; } = [];
    public long Freed { get; set; }
    public int Leftovers { get; set; }
    public List<string> Skipped { get; } = [];
}
