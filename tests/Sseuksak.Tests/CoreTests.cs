// 맥 Tests.swift 를 따라 화면 없이 Core 를 시험한다. 정리 시험은 모두 임시 폴더와 가짜 휴지통으로 한다.
using Sseuksak.Core;

namespace Sseuksak.Tests;

[CollectionDefinition("lang", DisableParallelization = true)]
public class LangCollection { }

[Collection("lang")]
public class FormatTests
{
    public FormatTests() { L.Forced = LangChoice.Ko; }

    [Theory]
    [InlineData(0, "0KB")]
    [InlineData(410_000_000, "410MB")]
    [InlineData(17_700_000_000, "17.7GB")]
    [InlineData(999_700_000, "1.0GB")]      // 999.7MB 는 1.0GB 로 올린다
    [InlineData(494_000_000_000, "494GB")]  // 100GB 넘으면 소수점 없이
    public void 크기_글자(long bytes, string text) => Assert.Equal(text, Format.Size(bytes));

    [Fact]
    public void 시각_글자()
    {
        var sunNight = new DateTime(2026, 12, 6, 21, 41, 0); // 일요일
        var threeAM = new DateTime(2026, 12, 6, 3, 0, 0);
        var nextSun = new DateTime(2026, 12, 13, 22, 0, 0);
        Assert.Equal("오늘 오전 3:00", Format.When(threeAM, sunNight));
        Assert.Equal("일요일 밤 10:00", Format.When(nextSun, sunNight.AddDays(1)));
        Assert.Equal("12월 13일 밤 10:00", Format.When(nextSun, sunNight));
        L.Forced = LangChoice.En;
        try
        {
            Assert.Equal("Today 3:00 AM", Format.When(threeAM, sunNight));
            Assert.Equal("Dev tools", Category.Dev.Name());
        }
        finally { L.Forced = LangChoice.Ko; }
    }
}

public class ScheduleTests
{
    static readonly DateTime SunNight = new(2026, 12, 6, 21, 41, 0); // 일요일

    [Fact] public void 기본은_매주_일요일_밤10시() => Assert.Equal(new DateTime(2026, 12, 6, 22, 0, 0), new Schedule().Next(SunNight));
    [Fact] public void 지나면_다음주() => Assert.Equal(new DateTime(2026, 12, 13, 22, 0, 0), new Schedule().Next(new DateTime(2026, 12, 6, 22, 1, 0)));
    [Fact] public void 같은_시각이면_다음주() => Assert.Equal(new DateTime(2026, 12, 13, 22, 0, 0), new Schedule().Next(new DateTime(2026, 12, 6, 22, 0, 0)));
    [Fact] public void 매일_새벽3시() => Assert.Equal(new DateTime(2026, 12, 7, 3, 0, 0), new Schedule(Every.Daily, Hour: 3).Next(SunNight));
    [Fact] public void 매달_1일() => Assert.Equal(new DateTime(2027, 1, 1, 9, 0, 0), new Schedule(Every.Monthly, Hour: 9).Next(SunNight));
    [Fact] public void 매주_수요일() => Assert.Equal(new DateTime(2026, 12, 9, 7, 30, 0), new Schedule(Every.Weekly, 4, 7, 30).Next(SunNight));

    [Fact]
    public void 배터리()
    {
        Assert.True(Due.ShouldPostpone(15, false));
        Assert.False(Due.ShouldPostpone(15, true));
        Assert.False(Due.ShouldPostpone(null, false));
        Assert.False(Due.ShouldPostpone(20, false));
    }

    [Fact]
    public void 시계_일정()
    {
        var s = new AppSettings();
        var now = SunNight;
        Assert.Equal(TickAction.Rescheduled, Ticker.Tick(s, now, new Power(null, true)));
        Assert.Equal(new DateTime(2026, 12, 6, 22, 0, 0), s.NextScan);
        Assert.Equal(TickAction.None, Ticker.Tick(s, now.AddMinutes(1), new Power(null, true)));
        // 시각이 됐는데 배터리 15% 면 한 시간 미룬다
        var at = new DateTime(2026, 12, 6, 22, 0, 30);
        Assert.Equal(TickAction.Postponed, Ticker.Tick(s, at, new Power(15, false)));
        Assert.Equal(at.AddHours(1), s.NextScan);
        // 한 시간 뒤 충전 중이면 검사하고 다음 주로
        Assert.Equal(TickAction.Scan, Ticker.Tick(s, at.AddHours(1), new Power(15, true)));
        Assert.Equal(new DateTime(2026, 12, 13, 22, 0, 0), s.NextScan);
        // 설정에서 일정을 바꾸면 다시 정한다
        s.Every = Every.Daily; s.Hour = 3;
        Assert.Equal(TickAction.Rescheduled, Ticker.Tick(s, at.AddHours(1), new Power(null, true)));
        Assert.Equal(new DateTime(2026, 12, 7, 3, 0, 0), s.NextScan);
    }
}

public class DueTests
{
    const long GB = 1_000_000_000;
    static readonly DateTime Now = DateTime.Now;
    static List<DueReason> Due_(long r, long free = 200 * GB, DateTime? last = null, bool noLast = false) =>
        Due.Reasons(r, free, 500 * GB, noLast ? null : last ?? Now, Now, Now, 5 * GB);

    [Fact] public void 사GB는_아직() => Assert.Empty(Due_(4 * GB));
    [Fact] public void 오GB_넘으면() => Assert.Equal([DueReason.PiledUp], Due_(5 * GB));
    [Fact] public void 남은공간_8퍼센트() => Assert.Equal([DueReason.LowDisk], Due_(1 * GB, free: 40 * GB));
    [Fact] public void 삼십일일_지나고_1GB() => Assert.Equal([DueReason.LongTime], Due_(1 * GB, last: Now.AddDays(-31)));
    [Fact] public void 삼십일일_지나도_거의_없으면_아직() => Assert.Empty(Due_(100_000_000, last: Now.AddDays(-31)));
    [Fact] public void 이십구일은_아직() => Assert.Empty(Due_(1 * GB, last: Now.AddDays(-29)));
    [Fact]
    public void 청소한_적_없으면_처음_켠_날부터() =>
        Assert.Equal([DueReason.LongTime], Due.Reasons(GB, 200 * GB, 500 * GB, null, Now.AddDays(-40), Now, 5 * GB));
}

public class SafetyTests
{
    const string H = @"C:\Users\u";

    [Fact]
    public void 정해진_곳_안쪽만()
    {
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Temp\x.tmp", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Temp", Kind.Temp, H));             // 폴더 자체는 안 된다
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Temp\a\b.tmp", Kind.Temp, H));     // 바로 아래만
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Packages\x", Kind.Temp, H));       // 허용 밖
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\Documents\x", Kind.Temp, H));
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\CrashDumps\a.dmp", Kind.CrashDump, H));
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Microsoft\Windows\WER\ReportArchive\r1", Kind.ErrorReport, H));
    }

    [Fact]
    public void 시스템_경로는_거절()
    {
        Assert.False(Safety.IsSafeToTrash(@"C:\Windows\Temp\x", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Program Files\App\x.exe", Kind.Installer, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Program Files (x86)\x", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\ProgramData\x", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Windows\System32\x.dll", Kind.Duplicate, H));
        // 홈이 시스템 경로이거나 드라이브 맨 위면 아무것도 안 된다
        Assert.False(Safety.IsSafeToTrash(@"C:\Windows\AppData\Local\Temp\x", Kind.Temp, @"C:\Windows"));
        Assert.False(Safety.IsSafeToTrash(@"C:\AppData\Local\Temp\x", Kind.Temp, @"C:\"));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\Public\AppData\Local\Temp\x", Kind.Temp, @"C:\Users\Public"));
    }

    [Fact]
    public void 빠져나가기와_이상한_경로는_거절()
    {
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Temp\..\..\..\Documents", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Temp\.", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"\\server\share\Users\u\AppData\Local\Temp\x", Kind.Temp, @"\\server\share\Users\u"));
        Assert.False(Safety.IsSafeToTrash(@"\\?\C:\Users\u\AppData\Local\Temp\x", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Temp\*", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Temp\x.txt:stream", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Temp\x. ", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"AppData\Local\Temp\x", Kind.Temp, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\uu\AppData\Local\Temp\x", Kind.Temp, H));          // 이름이 비슷한 다른 사용자
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\$Recycle.Bin\x", Kind.Duplicate, H));
        Assert.False(Safety.IsSafeToTrash(Scanner.RecycleBinPath, Kind.RecycleBin, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Temp\x", Kind.RecycleBin, H));      // 휴지통은 세기만
    }

    [Fact]
    public void 개발도구와_브라우저_캐시()
    {
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\npm-cache", Kind.Npm, H));
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\.nuget\packages", Kind.NuGet, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\.nuget", Kind.NuGet, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\npm-cache", Kind.Pip, H));            // 종류가 다르면 안 된다
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Google\Chrome\User Data\Default\Cache", Kind.BrowserCache, H));
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Microsoft\Edge\User Data\Profile 1\Code Cache", Kind.BrowserCache, H));
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Mozilla\Firefox\Profiles\ab.default\cache2", Kind.BrowserCache, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Google\Chrome\User Data\Default", Kind.BrowserCache, H));   // 프로필은 안 된다
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\Google\Chrome\User Data\Default\Login Data", Kind.BrowserCache, H));
    }

    [Fact]
    public void 설치파일과_아이폰_백업()
    {
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\Downloads\setup.EXE", Kind.Installer, H));
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\Downloads\a.msixbundle", Kind.Installer, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\Downloads\photo.jpg", Kind.Installer, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\Downloads\sub\setup.exe", Kind.Installer, H));
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Roaming\Apple Computer\MobileSync\Backup\00008-ABC", Kind.IosBackup, H));
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\Apple\MobileSync\Backup\00008-ABC", Kind.IosBackup, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\Apple\MobileSync\Backup", Kind.IosBackup, H));
    }

    [Fact]
    public void 큰파일과_중복은_사용자_파일만()
    {
        Assert.True(Safety.IsSafeToTrash(@"C:\Users\u\Documents\a.mov", Kind.BigFile, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\AppData\Local\a.mov", Kind.BigFile, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\a.mov", Kind.BigFile, H));                         // 사용자 폴더 맨 위는 아니다
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\Dev\proj\node_modules\a", Kind.Duplicate, H));
        Assert.False(Safety.IsSafeToTrash(@"C:\Users\u\Dev\.git\objects\a", Kind.Duplicate, H));
    }

    [Fact]
    public void 제외_목록()
    {
        Assert.True(Safety.IsExcluded(@"C:\a\b\c", [@"C:\a\b"]));
        Assert.True(Safety.IsExcluded(@"C:\A\B", [@"c:\a\b\c\"]));    // 제외한 곳이 안에 있어도
        Assert.False(Safety.IsExcluded(@"C:\a\bc", [@"C:\a\b"]));
        Assert.True(Safety.IsExcluded(@"C:\a\b", ["C:/a/b"]));
    }
}

public class ScanAndCleanTests : IDisposable
{
    readonly TestHome t = new();
    public void Dispose() => t.Dispose();

    void Fixture()
    {
        var tmp = @"AppData\Local\Temp";
        t.Write($@"{tmp}\old.tmp", 50_000, ageDays: 3);
        t.Write($@"{tmp}\new.tmp", 50_000, ageDays: 0.2);
        t.Write($@"{tmp}\oldDir\a.bin", 300_000); t.Write($@"{tmp}\oldDir\sub\b.bin", 200_000); t.Age(t.P($@"{tmp}\oldDir"), 5);
        t.Write($@"{tmp}\mixedDir\old.bin", 10_000, ageDays: 5); t.Write($@"{tmp}\mixedDir\new.bin", 10_000, ageDays: 0.1);
        t.Write(@"AppData\Local\CrashDumps\app.exe.123.dmp", 120_000);
        t.Write(@"AppData\Local\Microsoft\Windows\WER\ReportArchive\AppCrash_x\Report.wer", 30_000);
        t.Write(@"AppData\Local\Google\Chrome\User Data\Default\Cache\Cache_Data\data_0", 400_000);
        t.Write(@"AppData\Local\Google\Chrome\User Data\Default\Login Data", 40_000);
        t.Write(@"AppData\Local\Microsoft\Edge\User Data\Profile 1\GPUCache\x", 60_000);
        t.Write(@"AppData\Local\Mozilla\Firefox\Profiles\ab.default\cache2\entries\x", 70_000);
        t.Write(@"AppData\Local\npm-cache\_cacache\content\x", 150_000);
        t.Write(@".nuget\packages\newtonsoft.json\13.0.1\x.nupkg", 250_000);
        t.Write(@"Downloads\Old Setup.exe", 500_000, ageDays: 20);
        t.Write(@"Downloads\New.MSI", 80_000, ageDays: 1);
        t.Write(@"Downloads\photo.jpg", 80_000, ageDays: 30);
        var backup = t.P(@"AppData\Roaming\Apple Computer\MobileSync\Backup\00008-ABC");
        t.Write(@"AppData\Roaming\Apple Computer\MobileSync\Backup\00008-ABC\aa\x", 400_000);
        File.WriteAllText(Path.Combine(backup, "Info.plist"), """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0"><dict>
              <key>Build Version</key><string>21A</string>
              <key>Device Name</key><string>시험 아이폰</string>
              <key>Last Backup Date</key><date>2024-09-29T12:00:00Z</date>
            </dict></plist>
            """);
    }

    static bool About(long size, long bytes) => size >= bytes && size < bytes + 64 * 1024;

    [Fact]
    public void 찾기()
    {
        L.Forced = LangChoice.Ko;
        Fixture();
        var r = t.Scanner().Scan();
        Item? One(string name) => r.Items.FirstOrDefault(i => Path.GetFileName(i.Path) == name);

        Assert.Equal(["oldDir", "old.tmp"], r.Items.Where(i => i.Kind == Kind.Temp).Select(i => Path.GetFileName(i.Path)).OrderByDescending(x => x).ToArray());
        Assert.True(About(One("oldDir")!.Size, 500_000), "하위 폴더까지 더한 크기");
        Assert.NotNull(One("app.exe.123.dmp"));
        Assert.Equal(Kind.ErrorReport, One("AppCrash_x")!.Kind);

        var caches = r.Items.Where(i => i.Kind == Kind.BrowserCache).ToList();
        Assert.Equal(3, caches.Count);
        Assert.Contains(caches, c => c.Process == "chrome" && c.Path.EndsWith(@"Default\Cache") && c.Title == "Chrome 캐시");
        Assert.Contains(caches, c => c.Process == "msedge" && c.Path.EndsWith(@"Profile 1\GPUCache"));
        Assert.Contains(caches, c => c.Process == "firefox" && c.Path.EndsWith("cache2"));

        var bin = r.Items.Single(i => i.Kind == Kind.RecycleBin);
        Assert.False(bin.Movable);
        Assert.Equal(70_000, bin.Size);

        Assert.Equal([Kind.Npm, Kind.NuGet], r.Of(Category.Dev).Select(i => i.Kind).OrderBy(k => k).ToArray());
        Assert.Equal(["New.MSI", "Old Setup.exe"], r.Of(Category.Installers).Select(i => i.Name).OrderBy(x => x).ToArray());
        Assert.True(About(r.Total(Category.Dev), 400_000));
        Assert.Equal(r.Items.OrderByDescending(i => i.Size).Select(i => i.Path), r.Items.Select(i => i.Path));

        var backup = r.Items.Single(i => i.Kind == Kind.IosBackup);
        Assert.Equal("시험 아이폰", backup.Name);
        Assert.Contains("일 전 백업", backup.Info);

        // 미리 고르기
        Assert.True(Due.Preselected(One("Old Setup.exe")!, t.Now));
        Assert.False(Due.Preselected(One("New.MSI")!, t.Now));
        Assert.True(Due.Preselected(One("old.tmp")!, t.Now));
        Assert.False(Due.Preselected(bin, t.Now));
        Assert.False(Due.Preselected(backup, t.Now));
        // 청소할 때인지는 저절로 쌓이는 것만 보고, 휴지통은 뺀다(청소하면 휴지통이 커지므로)
        Assert.Equal(r.Total(Category.System) + r.Total(Category.Dev) + r.Total(Category.Installers) - bin.Size, r.JunkTotal);
        Assert.Equal(r.All - r.Total(Category.IPhone), r.JunkTotal + bin.Size);
    }

    [Fact]
    public void 바로가기는_따라가지_않는다()
    {
        t.Write(@"Downloads\setup.exe", 100_000);
        t.Write(@"AppData\Local\Temp\real\a.bin", 100_000); t.Age(t.P(@"AppData\Local\Temp\real"), 3);
        if (!t.Junction(@"AppData\Local\Temp\link", t.P("Downloads"))) return; // 정션을 못 만드는 PC
        t.Age(t.P(@"AppData\Local\Temp\real"), 3);
        var r = t.Scanner().Scan();
        Assert.DoesNotContain(r.Items, i => i.Path.EndsWith("link"));
        // 정션을 거쳐 가는 경로는 옮기지 않는다
        var via = new Item(t.P(@"AppData\Local\Temp\link\setup.exe"), 100_000, Kind.Temp);
        Assert.True(Cleaner.PassesThroughLink(via.Path, t.Home));
        var rep = Cleaner.Clean([via], t.Context());
        Assert.Equal(0, rep.Count);
        Assert.True(File.Exists(t.P(@"Downloads\setup.exe")));
    }

    [Fact]
    public void 제외한_곳은_찾지_않는다()
    {
        Fixture();
        var s = new Scanner(t.Paths) { Now = t.Now, RecycleBin = () => null, Exclusions = [t.P("Downloads"), t.P(@"AppData\Local\npm-cache")] };
        var r = s.Scan();
        Assert.Empty(r.Of(Category.Installers));
        Assert.DoesNotContain(r.Items, i => i.Kind == Kind.Npm);
        Assert.Contains(r.Items, i => i.Kind == Kind.NuGet);
    }

    [Fact]
    public void 휴지통으로_옮기기()
    {
        Fixture();
        var r = t.Scanner().Scan();
        Item One(string name) => r.Items.First(i => Path.GetFileName(i.Path) == name);
        Item[] pick = [One("oldDir"), One("Old Setup.exe"), r.Items.Single(i => i.Kind == Kind.RecycleBin),
                       new(@"C:\Windows\Temp\x", 1, Kind.Temp),
                       new(t.P(@"AppData\Local\Packages\p.dat"), 1, Kind.Temp)];
        var rep = Cleaner.Clean(pick, t.Context());
        Assert.Equal(2, rep.Count);
        Assert.Equal(3, rep.CountOf(SkipReason.Refused));
        Assert.True(About(rep.Moved, 1_000_000));
        Assert.False(Directory.Exists(pick[0].Path));
        Assert.Contains(t.Trashed, n => n.EndsWith("-oldDir"));
        Assert.True(File.Exists(t.P(@"AppData\Local\Temp\new.tmp")), "고르지 않은 것은 그대로");

        // 제외한 것은 옮기지 않는다
        var npm = r.Items.First(i => i.Kind == Kind.Npm);
        var rep2 = Cleaner.Clean([npm], t.Context(exclusions: [npm.Path]));
        Assert.Equal(0, rep2.Count);
        Assert.True(Directory.Exists(npm.Path));
    }

    [Fact]
    public void 이동식_네트워크_드라이브는_거절()
    {
        Fixture();
        var item = t.Scanner().Scan().Items.First(i => i.Kind == Kind.Npm);
        foreach (var kind in new[] { DriveKind.Removable, DriveKind.Network, DriveKind.Other })
        {
            var rep = Cleaner.Clean([item], t.Context(drive: _ => kind));
            Assert.Equal(0, rep.Count);
            Assert.Equal(1, rep.CountOf(SkipReason.NotFixedDrive));
            Assert.True(Directory.Exists(item.Path));
        }
    }

    [Fact]
    public void 휴지통에_안_들어가면_건너뛴다()
    {
        Fixture();
        var r = t.Scanner().Scan();
        var big = r.Items.First(i => i.Path.EndsWith("Old Setup.exe"));
        var small = r.Items.First(i => i.Path.EndsWith("app.exe.123.dmp"));
        var rep = Cleaner.Clean([big, small], t.Context(bin: new RecycleBinInfo(true, 200_000)));
        Assert.Equal(1, rep.Count);
        Assert.Equal(1, rep.CountOf(SkipReason.TooBig));
        Assert.True(File.Exists(big.Path));
        L.Forced = LangChoice.Ko;
        Assert.Contains(rep.SkipLines(), l => l.StartsWith("휴지통에 들어가지 않아 건너뜀"));

        // 휴지통을 끈 드라이브("바로 제거")에서는 아무것도 옮기지 않는다
        var rep2 = Cleaner.Clean([big], t.Context(bin: new RecycleBinInfo(false, 50_000_000_000)));
        Assert.Equal(0, rep2.Count);
        Assert.Equal(1, rep2.CountOf(SkipReason.NoRecycleBin));
    }

    [Fact]
    public void 잠긴_파일과_켜진_브라우저는_건너뛴다()
    {
        Fixture();
        var r = t.Scanner().Scan();
        var chrome = r.Items.First(i => i.Process == "chrome");
        var edge = r.Items.First(i => i.Process == "msedge");
        var dump = r.Items.First(i => i.Kind == Kind.CrashDump);
        var rep = Cleaner.Clean([chrome, edge, dump], t.Context(locked: p => p == dump.Path, running: n => n == "chrome"));
        Assert.Equal(1, rep.Count);
        Assert.True(Directory.Exists(chrome.Path));
        Assert.False(Directory.Exists(edge.Path));
        Assert.Equal(["Chrome"], rep.Browsers.ToArray());
        Assert.Equal(1, rep.CountOf(SkipReason.Locked));
    }

    [Fact]
    public void 창_없이_뒤에서_도는_브라우저는_따로_알린다()
    {
        Fixture();
        var r = t.Scanner().Scan();
        var chrome = r.Items.First(i => i.Process == "chrome");
        var edge = r.Items.Where(i => i.Process == "msedge").ToList();
        var rep = Cleaner.Clean([chrome, .. edge], t.Context(running: _ => true, window: n => n == "chrome"));
        Assert.Equal(0, rep.Count);
        Assert.Equal(["Chrome"], rep.Browsers.ToArray());
        Assert.Equal(["Edge"], rep.BackgroundBrowsers.ToArray());
        Assert.Equal(edge.Count, rep.BrowserSkips["Edge"]);
        var lines = rep.SkipLines();
        Assert.Contains(lines, l => l.StartsWith("Chrome 이(가) 켜져 있어 캐시를 건너뜀 1개"));
        Assert.Contains(lines, l => l.StartsWith($"Edge 이(가) 창 없이 뒤에서 실행 중이라 캐시를 건너뜀 {edge.Count}개") && l.Contains("시작 부스트"));
        Assert.True(edge.All(e => Directory.Exists(e.Path)));
    }

    [Fact]
    public void 진짜로_잠긴_파일을_알아챈다()
    {
        var p = t.Write(@"AppData\Local\Temp\busy\a.bin", 1000);
        Assert.False(Platform.IsLocked(t.P(@"AppData\Local\Temp\busy")));
        using (new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.True(Platform.IsFileLocked(p));
            Assert.True(Platform.IsLocked(t.P(@"AppData\Local\Temp\busy")));
        }
        Assert.False(Platform.IsLocked(p));
    }

    [Fact]
    public void 중복은_하나를_꼭_남긴다()
    {
        var rnd = new Random(1);
        var blob = new byte[1_500_000]; rnd.NextBytes(blob);
        var a = t.Put(@"Documents\a.bin", blob, created: t.Now.AddMinutes(-15));
        var copy = t.Put(@"Pictures\a copy.bin", blob, created: t.Now.AddMinutes(-1));
        var head = (byte[])blob.Clone(); head[0] ^= 0xFF; t.Put(@"Desktop\b.bin", head);
        var tail = (byte[])blob.Clone(); tail[^1] ^= 0xFF; t.Put(@"Desktop\c.bin", tail);
        var groups = Duplicates.Find(Directory.EnumerateFiles(t.Home, "*.bin", SearchOption.AllDirectories));
        Assert.Single(groups);
        Assert.Equal(2, groups[0].Count);

        Item orig = new(a, blob.Length, Kind.Duplicate) { Group = a, Counted = false };
        Item dup = new(copy, blob.Length, Kind.Duplicate) { Group = a };
        var result = new ScanResult { Items = [orig, dup] };
        Assert.True(Cleaner.CanSelect(dup, new HashSet<string>(), result));
        Assert.False(Cleaner.CanSelect(orig, new HashSet<string>([dup.Path]), result));

        // 화면에서 분류를 통째로 골라도 원본은 빠진다
        var sel = new Selection(); sel.Reset(result);
        Assert.Empty(sel.Items());
        sel.Toggle(Category.Duplicates);
        Assert.Equal([dup.Path], sel.Items().Select(i => i.Path).ToArray());
        sel.Toggle(orig);
        Assert.DoesNotContain(orig.Path, sel.Paths);

        // 둘 다 넘겨도 마지막 관문에서 하나는 남긴다
        var rep = Cleaner.Clean([orig, dup], t.Context());
        Assert.Equal(1, rep.Count);
        Assert.Equal(1, rep.CountOf(SkipReason.LastCopy));
        Assert.True(File.Exists(a));
        Assert.False(File.Exists(copy));
    }

    [Fact]
    public void 하드링크는_사본이_아니다()
    {
        var blob = new byte[1_200_000]; new Random(2).NextBytes(blob);
        var a = t.Put(@"Documents\a.bin", blob);
        var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /H \"{t.P(@"Documents\hard.bin")}\" \"{a}\"") { CreateNoWindow = true, UseShellExecute = false };
        System.Diagnostics.Process.Start(psi)!.WaitForExit();
        if (!File.Exists(t.P(@"Documents\hard.bin"))) return;
        Assert.Empty(Duplicates.Find([a, t.P(@"Documents\hard.bin")]));
    }

    [Fact]
    public void 폴더는_중복이나_설치파일로_옮기지_않는다()
    {
        Directory.CreateDirectory(t.P(@"Documents\folder"));
        Directory.CreateDirectory(t.P(@"Downloads\fake.exe"));
        t.Write(@"Downloads\fake.exe\x", 10);
        var rep = Cleaner.Clean([new(t.P(@"Documents\folder"), 1, Kind.Duplicate), new(t.P(@"Downloads\fake.exe"), 10, Kind.Installer)], t.Context());
        Assert.Equal(0, rep.Count);
        Assert.True(Directory.Exists(t.P(@"Downloads\fake.exe")));
    }

    [Fact]
    public void 설정_저장과_읽기()
    {
        var store = new SettingsStore(t.P(@"AppData\Roaming\Sseuksak\settings.json"));
        var s = store.Load();
        Assert.Equal(Every.Weekly, s.Every);
        Assert.Equal(5, s.ThresholdGB);
        s.Exclusions.Add(@"C:\x"); s.ReclaimedTotal = 123; s.Language = LangChoice.En; s.LastClean = t.Now;
        store.Save(s);
        var back = store.Load();
        Assert.Equal([@"C:\x"], back.Exclusions);
        Assert.Equal(123, back.ReclaimedTotal);
        Assert.Equal(LangChoice.En, back.Language);
        Assert.Equal(t.Now, back.LastClean);
    }
}

public class PlatformTests
{
    [Fact]
    public void 이_PC의_시스템_드라이브는_내부_고정_드라이브()
    {
        Assert.Equal(DriveKind.Fixed, Platform.GetDriveKind(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.Equal(DriveKind.Network, Platform.GetDriveKind(@"\\server\share\x"));
    }

    [Fact]
    public void 휴지통_정보를_읽는다()
    {
        var info = Platform.GetRecycleBinInfo(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        Assert.True(info.CapacityBytes > 0 || !info.Enabled);
        Assert.NotNull(Platform.QueryRecycleBin());
    }

    [Fact]
    public void 디스크를_읽는다()
    {
        var d = Platform.ReadDisk(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        Assert.True(d.Total > 10_000_000_000 && d.Free > 0 && d.Free < d.Total);
    }

    [Fact]
    public void 휴지통_옵션은_영구삭제로_넘어가지_않는다()
    {
        const uint ALLOWUNDO = 0x40, WANTNUKEWARNING = 0x4000, RECYCLEONDELETE = 0x80000;
        Assert.Equal(ALLOWUNDO, Platform.TrashFlags & ALLOWUNDO);
        Assert.Equal(WANTNUKEWARNING, Platform.TrashFlags & WANTNUKEWARNING);
        Assert.Equal(RECYCLEONDELETE, Platform.TrashFlags & RECYCLEONDELETE);
    }
}
