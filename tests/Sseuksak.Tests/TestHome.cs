// 시험용 임시 사용자 폴더. 끝나면 지운다(쓱싹이 아니라 시험이 만든 임시 폴더만).
using Sseuksak.Core;

namespace Sseuksak.Tests;

public sealed class TestHome : IDisposable
{
    public string Home { get; }
    public UserPaths Paths { get; }
    public DateTime Now { get; } = DateTime.Now;

    public TestHome()
    {
        // %TEMP% 아래가 아닌 곳에 둔다. 임시 폴더 찾기가 자기 자신을 찾지 않게.
        var root = Path.Combine(Path.GetTempPath(), "..", "sseuksak-tests");
        Home = Path.GetFullPath(Path.Combine(root, Guid.NewGuid().ToString("N")[..10]));
        Directory.CreateDirectory(Home);
        Paths = UserPaths.Under(Home);
    }

    public string P(string rel) => Path.Combine(Home, rel);

    public string Write(string rel, int bytes, double? ageDays = null, byte fill = 7)
    {
        var p = P(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, Enumerable.Repeat(fill, bytes).ToArray());
        if (ageDays is { } d) Age(p, d);
        return p;
    }

    public string Put(string rel, byte[] data, double? ageDays = null, DateTime? created = null)
    {
        var p = P(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, data);
        if (created is { } c) File.SetCreationTime(p, c);
        if (ageDays is { } d) Age(p, d);
        return p;
    }

    public void Age(string path, double days)
    {
        var t = Now.AddDays(-days);
        if (Directory.Exists(path))
        {
            foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)) { File.SetLastWriteTime(f, t); File.SetCreationTime(f, t); }
            foreach (var d in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories)) Directory.SetLastWriteTime(d, t);
            Directory.SetLastWriteTime(path, t);
        }
        else { File.SetLastWriteTime(path, t); File.SetCreationTime(path, t); }
    }

    /// 정션(관리자 권한 없이 만들 수 있는 폴더 바로가기).
    public bool Junction(string rel, string target)
    {
        var p = P(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{p}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using var proc = System.Diagnostics.Process.Start(psi)!;
        proc.WaitForExit();
        return Directory.Exists(p) && new DirectoryInfo(p).LinkTarget != null;
    }

    public Scanner Scanner(long binSize = 70_000, List<InstalledApp>? apps = null) => new(Paths) { Now = Now, RecycleBin = () => (binSize, 3), InstalledApps = () => apps ?? [], Launches = () => [], IsRunning = _ => false, BigMin = 3_000_000, DupMin = 1_000_000 };

    /// 시험용 휴지통: 진짜 휴지통 대신 임시 폴더 안으로 옮긴다. 드라이브와 휴지통 한도는 정상으로 본다.
    public CleanContext Context(IReadOnlyList<string>? exclusions = null, Func<string, DriveKind>? drive = null,
                                RecycleBinInfo? bin = null, Func<string, bool>? locked = null, Func<string, bool>? running = null, IReadOnlySet<string>? removed = null, Func<string, bool>? window = null)
    {
        var fake = P("FakeTrash");
        Directory.CreateDirectory(fake);
        return new CleanContext
        {
            Home = Home,
            Exclusions = exclusions ?? [],
            Trash = path =>
            {
                var dest = Path.Combine(fake, Guid.NewGuid().ToString("N")[..6] + "-" + Path.GetFileName(path));
                if (Directory.Exists(path)) Directory.Move(path, dest); else File.Move(path, dest);
            },
            DriveKindOf = drive ?? (_ => DriveKind.Fixed),
            RecycleBinOf = _ => bin ?? new RecycleBinInfo(true, 50_000_000_000),
            IsLocked = locked ?? (_ => false),
            IsProcessRunning = running ?? (_ => false),
            RemovedApps = removed ?? new HashSet<string>(),
            HasWindow = window ?? (_ => true),
        };
    }

    public string[] Trashed => Directory.Exists(P("FakeTrash")) ? Directory.GetFileSystemEntries(P("FakeTrash")).Select(p => Path.GetFileName(p)!).ToArray() : [];

    public void Dispose()
    {
        try
        {
            // 정션은 안쪽을 따라 지우지 않도록 먼저 떼어 낸다
            foreach (var d in Directory.EnumerateDirectories(Home, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
                if (new DirectoryInfo(d).LinkTarget != null) Directory.Delete(d);
        }
        catch { }
        try { Directory.Delete(Home, true); } catch { }
        // 비어 있으면 시험 폴더 묶음도 치운다
        try { var root = Path.GetDirectoryName(Home)!; if (!Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root); } catch { }
    }
}
