// 고른 항목을 휴지통으로 옮긴다. 절대 바로 지우지 않는다.
// Windows 는 휴지통에 못 넣는 것(이동식·네트워크 드라이브, 휴지통 한도보다 큰 것, 휴지통을 끈 드라이브)을
// 바로 지워 버릴 수 있으므로, 그런 것은 옮기기 전에 건너뛴다.
using static Sseuksak.Core.L;

namespace Sseuksak.Core;

public enum SkipReason { Refused, Missing, Link, NotFixedDrive, NoRecycleBin, TooBig, Locked, BrowserRunning, LastCopy, Failed }

public sealed class CleanReport
{
    public long Moved { get; set; }
    public int Count { get; set; }
    public List<(string Path, SkipReason Reason)> Skipped { get; } = [];
    /// 켜져 있어서 건너뛴 브라우저 이름
    public SortedSet<string> Browsers { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// 창은 모두 닫혔는데 뒤에서 돌고 있어서(시작 부스트, 백그라운드 실행) 건너뛴 브라우저 이름
    public SortedSet<string> BackgroundBrowsers { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// 브라우저마다 건너뛴 캐시 수
    public Dictionary<string, int> BrowserSkips { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int CountOf(SkipReason r) => Skipped.Count(s => s.Reason == r);

    /// 창은 닫혔지만 뒤에서 도는 브라우저 안내. 확인 창에서도 쓴다.
    /// before 는 옮기기 전 확인 창에서 쓸 때(“건너뛰어요”), 아니면 결과(“건너뜀 N개”).
    public static string BackgroundLine(IEnumerable<string> names, int? count = null, bool before = false)
    {
        var n = string.Join(", ", names);
        var c = count is { } k ? T($" {k}개", $" ({k})") : "";
        var tip = T("브라우저 설정의 ‘시작 부스트’나 ‘닫은 뒤에도 백그라운드에서 계속 실행’을 끄면 함께 정리돼요",
                    "Turn off ‘Startup boost’ or ‘Continue running background apps when closed’ in its settings to include them");
        return before
            ? T($"{n} 이(가) 창은 닫혀 있지만 뒤에서 실행 중이라 그 캐시는 건너뛰어요. ", $"{n} has no open window but keeps running in the background, so its cache will be skipped. ") + tip + "."
            : T($"{n} 이(가) 창 없이 뒤에서 실행 중이라 캐시를 건너뜀{c}. ", $"Skipped caches{c} because {n} keeps running in the background with no window. ") + tip;
    }

    /// 건너뛴 이유를 사람이 읽을 글로.
    public List<string> SkipLines()
    {
        var lines = new List<string>();
        void Line(SkipReason r, string ko, string en) { var n = CountOf(r); if (n > 0) lines.Add(T($"{ko} {n}개", $"{en}: {n}")); }
        Line(SkipReason.Locked, "사용 중이라 건너뜀", "Skipped, in use");
        int Skips(IEnumerable<string> names) => names.Sum(n => BrowserSkips.GetValueOrDefault(n));
        if (Browsers.Count > 0)
            lines.Add(T($"{string.Join(", ", Browsers)} 이(가) 켜져 있어 캐시를 건너뜀 {Skips(Browsers)}개",
                        $"Skipped caches while {string.Join(", ", Browsers)} is open: {Skips(Browsers)}"));
        if (BackgroundBrowsers.Count > 0)
            lines.Add(BackgroundLine(BackgroundBrowsers, Skips(BackgroundBrowsers)));
        Line(SkipReason.TooBig, "휴지통에 들어가지 않아 건너뜀", "Skipped, too big for the Recycle Bin");
        Line(SkipReason.NoRecycleBin, "휴지통이 꺼진 드라이브라 건너뜀", "Skipped, Recycle Bin is turned off");
        Line(SkipReason.NotFixedDrive, "내부 드라이브가 아니라 건너뜀", "Skipped, not an internal drive");
        Line(SkipReason.LastCopy, "마지막 남은 사본이라 남겨 둠", "Kept as the last copy");
        int other = CountOf(SkipReason.Refused) + CountOf(SkipReason.Missing) + CountOf(SkipReason.Link) + CountOf(SkipReason.Failed);
        if (other > 0) lines.Add(T($"옮기지 못함 {other}개", $"Could not move: {other}"));
        return lines;
    }
}

/// 옮길 때 Windows 에 묻는 것들. 시험에서는 바꿔 끼운다.
public sealed class CleanContext
{
    public required string Home { get; init; }
    public IReadOnlyList<string> Exclusions { get; init; } = [];
    public Action<string> Trash { get; init; } = p => Platform.RecycleWithShell(p);
    public Func<string, DriveKind> DriveKindOf { get; init; } = Platform.GetDriveKind;
    public Func<string, RecycleBinInfo> RecycleBinOf { get; init; } = Platform.GetRecycleBinInfo;
    public Func<string, bool> IsLocked { get; init; } = Platform.IsLocked;
    public Func<string, bool> IsProcessRunning { get; init; } = name => System.Diagnostics.Process.GetProcessesByName(name).Length > 0;
    /// 그 이름의 프로세스 중 창이 있는 것이 있는지. 없으면 뒤에서만 도는 것이다.
    public Func<string, bool> HasWindow { get; init; } = Platform.HasWindow;
    /// 제거 프로그램이 끝나고 Uninstall 키가 사라진 앱(Item.Path). 이 앱의 남은 파일만 옮길 수 있다.
    public IReadOnlySet<string> RemovedApps { get; init; } = new HashSet<string>();
}

public static class Cleaner
{
    /// 중복 묶음마다 사본이 하나는 남아야 한다. 모두 고르면 원본까지 사라지므로 막는다.
    public static bool CanSelect(Item item, IReadOnlySet<string> selected, ScanResult result)
    {
        if (item.Kind != Kind.Duplicate || item.Group is null) return item.Movable;
        var others = result.Items.Where(i => i.Kind == Kind.Duplicate && string.Equals(i.Group, item.Group, StringComparison.OrdinalIgnoreCase) && !string.Equals(i.Path, item.Path, StringComparison.OrdinalIgnoreCase));
        return others.Count(o => !selected.Contains(o.Path)) >= 1;
    }

    public static CleanReport Clean(IEnumerable<Item> items, CleanContext ctx)
    {
        var r = new CleanReport();
        var list = items.ToList();

        // 중복은 묶음마다 하나를 꼭 남긴다. 묶음이 통째로 골라졌으면 원본(또는 첫 것)은 옮기지 않는다.
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in list.Where(i => i.Kind == Kind.Duplicate).GroupBy(i => i.Group ?? i.Path, StringComparer.OrdinalIgnoreCase))
        {
            var group = g.Key;
            // 이번에 옮기지 않는 같은 묶음의 파일이 디스크에 남아 있는지
            var batch = new HashSet<string>(g.Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
            bool groupKeyIsOther = !batch.Contains(group) && File.Exists(group);
            if (!groupKeyIsOther)
                keep.Add((g.FirstOrDefault(i => !i.Counted) ?? g.First()).Path);
        }

        foreach (var item in list)
        {
            var reason = Check(item, ctx, keep);
            if (reason is { } why)
            {
                r.Skipped.Add((item.Path, why));
                if (why == SkipReason.BrowserRunning && item.Title != null)
                {
                    var name = item.Title.Split(' ')[0];
                    (item.Process is { } proc && !ctx.HasWindow(proc) ? r.BackgroundBrowsers : r.Browsers).Add(name);
                    r.BrowserSkips[name] = r.BrowserSkips.GetValueOrDefault(name) + 1;
                }
                continue;
            }
            try { ctx.Trash(item.Path); }
            catch { }
            // 실제로 사라졌는지 보고 센다. 폴더 안 일부만 옮겨졌으면 옮겨진 만큼만.
            if (!File.Exists(item.Path) && !Directory.Exists(item.Path)) { r.Moved += item.Size; r.Count++; }
            else
            {
                var left = Directory.Exists(item.Path) ? FileSizes.Size(item.Path) : item.Size;
                r.Moved += Math.Max(0, item.Size - left);
                r.Skipped.Add((item.Path, left < item.Size ? SkipReason.Locked : SkipReason.Failed));
            }
        }
        return r;
    }

    static SkipReason? Check(Item item, CleanContext ctx, HashSet<string> keep)
    {
        var path = item.Path;
        // 남은 파일은 그 앱을 제거한 것이 확인됐을 때만 옮긴다
        bool leftoverOk = item.Kind == Kind.Leftover && item.Group is { } app && ctx.RemovedApps.Contains(app);
        if ((!item.Movable && !leftoverOk) || !Safety.IsSafeToTrash(path, item.Kind, ctx.Home) || Safety.IsExcluded(path, ctx.Exclusions)) return SkipReason.Refused;
        if (keep.Contains(path)) return SkipReason.LastCopy;
        bool isFile = File.Exists(path), isDir = Directory.Exists(path);
        if (!isFile && !isDir) return SkipReason.Missing;
        // 파일이어야 하는 종류에 폴더가 오면 거절
        if (isDir && item.Kind is Kind.Installer or Kind.BigFile or Kind.Duplicate) return SkipReason.Refused;
        // 바로가기나 그 안을 거쳐 다른 곳을 가리키면 거절
        if (PassesThroughLink(path, ctx.Home)) return SkipReason.Link;
        if (ctx.DriveKindOf(path) != DriveKind.Fixed) return SkipReason.NotFixedDrive;
        var bin = ctx.RecycleBinOf(path);
        if (!bin.Enabled) return SkipReason.NoRecycleBin;
        var size = isDir ? FileSizes.Size(path) : new FileInfo(path).Length;
        if (Math.Max(size, item.Size) >= bin.CapacityBytes) return SkipReason.TooBig;
        if (item.Process is { } proc && ctx.IsProcessRunning(proc)) return SkipReason.BrowserRunning;
        if (ctx.IsLocked(path)) return SkipReason.Locked;
        return null;
    }

    /// 사용자 폴더부터 이 항목까지 가는 길에 정션·심볼릭 링크가 있는지.
    public static bool PassesThroughLink(string path, string home)
    {
        path = Safety.Norm(path); home = Safety.Norm(home);
        if (!path.StartsWith(home + "\\", StringComparison.OrdinalIgnoreCase)) return true;
        var cur = home;
        foreach (var part in path[(home.Length + 1)..].Split('\\'))
        {
            cur = cur + "\\" + part;
            if (FileSizes.IsLink(cur)) return true;
        }
        return false;
    }
}
