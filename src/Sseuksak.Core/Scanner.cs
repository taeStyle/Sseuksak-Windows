// 찾기. 사용자 폴더 안의 정해진 곳만 훑는다. 바로가기(심볼릭 링크, 정션)는 따라가지 않는다.
using System.Xml.Linq;
using static Sseuksak.Core.L;

namespace Sseuksak.Core;

/// 찾을 곳. 실제 PC 에서는 Windows 가 알려 주는 폴더를, 시험에서는 임시 폴더를 넣는다.
public sealed record UserPaths(string Home, string Local, string Roaming, string Temp, string Downloads)
{
    /// 사용자 폴더 기준으로 만든다(시험용).
    public static UserPaths Under(string home) => new(home, Path.Combine(home, @"AppData\Local"), Path.Combine(home, @"AppData\Roaming"),
                                                      Path.Combine(home, @"AppData\Local\Temp"), Path.Combine(home, "Downloads"));
}

public static class FileSizes
{
    static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true, ReturnSpecialDirectories = false,
        // 정션·심볼릭 링크는 따라가지 않는다. 클라우드 자리표시 파일(OneDrive)도 건드리지 않는다.
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// 크기와 가장 최근에 바뀐 때. 폴더는 안쪽을 모두 더한다.
    public static (long Size, DateTime Newest) Measure(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            if (fi.Exists)
                return fi.Attributes.HasFlag(FileAttributes.ReparsePoint) ? (0, fi.LastWriteTime) : (fi.Length, fi.LastWriteTime);
            var di = new DirectoryInfo(path);
            if (!di.Exists || di.Attributes.HasFlag(FileAttributes.ReparsePoint)) return (0, DateTime.MinValue);
            long sum = 0;
            var newest = di.LastWriteTime;
            foreach (var f in di.EnumerateFiles("*", Walk))
            {
                try { sum += f.Length; if (f.LastWriteTime > newest) newest = f.LastWriteTime; } catch { }
            }
            return (sum, newest);
        }
        catch { return (0, DateTime.MinValue); }
    }

    public static long Size(string path) => Measure(path).Size;

    public static bool IsLink(string path)
    {
        try
        {
            FileSystemInfo fi = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            return fi.Exists && fi.LinkTarget != null;
        }
        catch { return true; }
    }
}

public sealed class Scanner(UserPaths paths)
{
    public UserPaths Paths { get; } = paths;
    public List<string> Exclusions { get; init; } = [];
    public DateTime Now { get; init; } = DateTime.Now;
    /// 이보다 오래된 임시 파일만 센다.
    public TimeSpan TempAge { get; init; } = TimeSpan.FromDays(1);
    /// 휴지통 크기. 시험에서는 바꿔 끼운다.
    public Func<(long Size, long Count)?> RecycleBin { get; init; } = Platform.QueryRecycleBin;

    public const string RecycleBinPath = "::RecycleBin";

    /// 큰 파일·중복·앱까지 찾는다. 끄면 1단계 항목만.
    public bool Deep { get; init; } = true;
    public long BigMin { get; init; } = 200_000_000;
    public long DupMin { get; init; } = Duplicates.MinSize;
    public TimeSpan BigAge { get; init; } = TimeSpan.FromDays(365);
    public Func<List<InstalledApp>> InstalledApps { get; init; } = AppList.Read;
    public Func<Dictionary<string, DateTime>> Launches { get; init; } = AppList.ReadLaunches;
    public Func<InstalledApp, bool> IsRunning { get; init; } = AppList.IsRunning;

    public ScanResult Scan(CancellationToken ct = default)
    {
        var items = new List<Item>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool Add(string path, Kind kind, Func<Item, Item>? edit = null, long? size = null, DateTime? newest = null)
        {
            ct.ThrowIfCancellationRequested();
            path = Safety.Norm(path);
            if (seen.Contains(path) || Safety.IsExcluded(path, Exclusions) || (!path.StartsWith("::") && FileSizes.IsLink(path))) return false;
            var m = size is null ? FileSizes.Measure(path) : (size.Value, newest ?? DateTime.MinValue);
            if (m.Item1 <= 0) return false;
            var item = new Item(path, m.Item1, kind) { Modified = m.Item2 == DateTime.MinValue ? null : m.Item2 };
            if (edit != null) item = edit(item);
            items.Add(item);
            seen.Add(path);
            return true;
        }

        // 시스템 찌꺼기: 하루 넘은 임시 파일
        var cutoff = Now - TempAge;
        foreach (var c in Children(Paths.Temp))
        {
            var m = FileSizes.Measure(c);
            if (m.Newest < cutoff) Add(c, Kind.Temp, size: m.Size, newest: m.Newest);
        }
        foreach (var c in Children(Path.Combine(Paths.Local, "CrashDumps"))) Add(c, Kind.CrashDump);
        foreach (var sub in new[] { "ReportArchive", "ReportQueue" })
            foreach (var c in Children(Path.Combine(Paths.Local, @"Microsoft\Windows\WER", sub))) Add(c, Kind.ErrorReport);

        // 브라우저 캐시
        foreach (var (name, process, userData, folders) in Browsers())
            foreach (var profile in Dirs(userData))
                foreach (var f in folders)
                {
                    var p = Path.Combine(profile, f);
                    if (Directory.Exists(p))
                        Add(p, Kind.BrowserCache, i => i with { Title = T($"{name} 캐시", $"{name} cache"), Info = $"{Path.GetFileName(profile)} · {f}", Process = process });
                }

        // 휴지통: 세기만 한다
        if (RecycleBin() is { Size: > 0 } bin)
            Add(RecycleBinPath, Kind.RecycleBin, i => i with { Info = T($"{bin.Count}개 · 비우기는 직접 해 주세요", $"{bin.Count} items · empty it yourself") }, size: bin.Size);

        // 개발 도구
        (string, Kind)[] dev =
        [
            (Path.Combine(Paths.Local, "npm-cache"), Kind.Npm),
            (Path.Combine(Paths.Local, @"pip\Cache"), Kind.Pip),
            (Path.Combine(Paths.Local, @"Yarn\Cache"), Kind.Yarn),
            (Path.Combine(Paths.Home, @".nuget\packages"), Kind.NuGet),
            (Path.Combine(Paths.Home, @".gradle\caches"), Kind.Gradle),
        ];
        foreach (var (p, k) in dev) if (Directory.Exists(p)) Add(p, k);

        // 설치 파일: 다운로드 폴더 바로 아래의 .exe .msi .msix
        foreach (var f in Files(Paths.Downloads))
            if (Safety.InstallerExtensions.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
            {
                var fi = new FileInfo(f);
                // 다운로드한 날(만든 날)과 바뀐 날 중 늦은 쪽
                var when = fi.CreationTime > fi.LastWriteTime ? fi.CreationTime : fi.LastWriteTime;
                Add(f, Kind.Installer, i => i with { Modified = when, Info = T($"{Format.Ago(when, Now)} 받음", $"Downloaded {Format.Ago(when, Now).ToLowerInvariant()}") });
            }

        // 아이폰 백업 (Apple 기기 앱·iTunes 데스크톱판, iTunes 스토어판)
        foreach (var root in new[] { Path.Combine(Paths.Roaming, @"Apple Computer\MobileSync\Backup"), Path.Combine(Paths.Home, @"Apple\MobileSync\Backup") })
            foreach (var b in Dirs(root))
            {
                var (device, date) = ReadBackupInfo(Path.Combine(b, "Info.plist"));
                date ??= new DirectoryInfo(b).LastWriteTime;
                Add(b, Kind.IosBackup, i => i with
                {
                    Title = device ?? Path.GetFileName(b),
                    Info = T($"{Format.Ago(date, Now)} 백업", $"Backed up {Format.Ago(date, Now).ToLowerInvariant()}"),
                    LastUsed = date,
                });
            }

        if (Deep) { ScanApps(Add, ct); ScanUserFiles(Add, ct); }

        items.Sort((a, b) => b.Size.CompareTo(a.Size));
        return new ScanResult { Items = items, Date = Now };
    }

    public delegate bool Adder(string path, Kind kind, Func<Item, Item>? edit = null, long? size = null, DateTime? newest = null);

    /// 설치한 앱과 그 앱이 AppData 에 남긴 폴더. 180일 넘게 안 쓴 앱만 합계에 넣는다.
    void ScanApps(Adder add, CancellationToken ct)
    {
        List<InstalledApp> all;
        try { all = [.. InstalledApps().Where(AppList.Listable)]; } catch { return; }
        var launches = Launches();
        foreach (var app in all)
        {
            ct.ThrowIfCancellationRequested();
            var used = IsRunning(app) ? Now : AppList.LastUsed(app, launches);
            bool unused = used is { } u && u < Now - AppList.UnusedAge;
            long size = app.EstimatedSize;
            if (size <= 0 && app.InstallLocation is { } loc && Directory.Exists(loc)) size = FileSizes.Size(loc);
            var key = @"::App\" + app.Id;
            var added = add(key, Kind.App, i => i with
            {
                Title = app.Name, Info = app.Publisher, LastUsed = used, Counted = unused, Group = key, App = app,
            }, size: Math.Max(size, 1));
            if (!added) continue;
            foreach (var l in AppList.Leftovers(app, Paths, all))
                if (Safety.IsSafeToTrash(l, Kind.Leftover, Paths.Home))
                    add(l, Kind.Leftover, i => i with { Group = key, Counted = unused, Title = Safety.Norm(l)[(Paths.Home.Length + 1)..] });
        }
    }

    /// 사용자 폴더를 훑어 중복과 오래된 큰 파일을 찾는다. AppData, 숨은 폴더, 개발 도구 폴더, 바로가기는 들어가지 않는다.
    void ScanUserFiles(Adder add, CancellationToken ct)
    {
        var candidates = new List<FileInfo>();
        Walk(Paths.Home, 0);
        void Walk(string dir, int depth)
        {
            ct.ThrowIfCancellationRequested();
            IEnumerable<FileSystemInfo> entries;
            try { entries = new DirectoryInfo(dir).EnumerateFileSystemInfos(); } catch { return; }
            foreach (var e in entries)
            {
                try
                {
                    var attr = e.Attributes;
                    if ((attr & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) continue;
                    if ((attr & FileAttributes.Hidden) != 0 && depth > 0) continue;
                    if (e is DirectoryInfo d)
                    {
                        if (Safety.IsUserFile(Path.Combine(d.FullName, "x"), Paths.Home) && !Safety.IsExcluded(d.FullName, Exclusions)) Walk(d.FullName, depth + 1);
                    }
                    else if (e is FileInfo f && f.Length >= Math.Min(DupMin, BigMin)
                             && (attr & (FileAttributes.Offline | (FileAttributes)0x00400000 | (FileAttributes)0x00040000)) == 0
                             && Safety.IsUserFile(f.FullName, Paths.Home))
                        candidates.Add(f);
                }
                catch { }
            }
        }

        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // 중복을 먼저. 가장 먼저 만든 것을 원본으로 남긴다.
        foreach (var group in Duplicates.Find(candidates.Where(f => f.Length >= DupMin).Select(f => f.FullName)))
        {
            ct.ThrowIfCancellationRequested();
            var sorted = group.OrderBy(p => File.GetCreationTime(p)).ThenBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            var key = sorted[0];
            for (int i = 0; i < sorted.Count; i++)
            {
                var original = i == 0;
                var fi = new FileInfo(sorted[i]);
                if (add(sorted[i], Kind.Duplicate, it => it with
                {
                    Group = key, Counted = !original, Modified = fi.LastWriteTime,
                    Info = original ? L.T("원본으로 남겨 둘 것", "Original to keep") : L.T($"{sorted.Count}개 중 사본", $"Copy of {sorted.Count}"),
                }, size: fi.Length, newest: fi.LastWriteTime))
                    taken.Add(sorted[i]);
            }
        }
        // 중복이 아닌 오래된 큰 파일
        foreach (var f in candidates)
        {
            if (f.Length < BigMin || taken.Contains(f.FullName)) continue;
            var used = f.LastAccessTime > f.LastWriteTime ? f.LastAccessTime : f.LastWriteTime;
            if (used >= Now - BigAge) continue;
            var days = Format.DaysBetween(used, Now);
            add(f.FullName, Kind.BigFile, it => it with { LastUsed = used, Modified = f.LastWriteTime, Info = L.T($"{days}일 동안 안 열었어요", $"Not opened for {days} days") },
                size: f.Length, newest: f.LastWriteTime);
        }
    }

    IEnumerable<(string Name, string Process, string UserData, string[] Folders)> Browsers()
    {
        string[] chromium = ["Cache", "Code Cache", "GPUCache"];
        yield return ("Chrome", "chrome", Path.Combine(Paths.Local, @"Google\Chrome\User Data"), chromium);
        yield return ("Edge", "msedge", Path.Combine(Paths.Local, @"Microsoft\Edge\User Data"), chromium);
        yield return ("Firefox", "firefox", Path.Combine(Paths.Local, @"Mozilla\Firefox\Profiles"), ["cache2"]);
    }

    static IEnumerable<string> Children(string dir)
    {
        try { return Directory.Exists(dir) && !FileSizes.IsLink(dir) ? Directory.EnumerateFileSystemEntries(dir).ToList() : []; }
        catch { return []; }
    }
    static IEnumerable<string> Dirs(string dir) => Children(dir).Where(Directory.Exists);
    static IEnumerable<string> Files(string dir) => Children(dir).Where(File.Exists);

    /// 백업 폴더의 Info.plist (XML) 에서 기기 이름과 마지막 백업 날을 읽는다.
    public static (string? Device, DateTime? Date) ReadBackupInfo(string plist)
    {
        try
        {
            if (!File.Exists(plist)) return (null, null);
            using var reader = System.Xml.XmlReader.Create(plist, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null });
            var dict = XDocument.Load(reader).Root?.Element("dict");
            if (dict == null) return (null, null);
            string? device = null; DateTime? date = null;
            var els = dict.Elements().ToList();
            for (int i = 0; i + 1 < els.Count; i++)
            {
                if (els[i].Name != "key") continue;
                if (els[i].Value == "Device Name") device = els[i + 1].Value;
                if (els[i].Value == "Last Backup Date" && DateTime.TryParse(els[i + 1].Value, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var d))
                    date = d.ToLocalTime();
            }
            return (device, date);
        }
        catch { return (null, null); }
    }
}
