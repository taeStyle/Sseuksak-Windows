// 무엇을 찾는지: 분류, 종류, 찾은 항목, 검사 결과.
using static Sseuksak.Core.L;

namespace Sseuksak.Core;

public enum Category { System, Dev, Installers, IPhone, BigFiles, Apps, Duplicates }

public static class Categories
{
    /// 사이드바 "정리" 칸. 1단계에서 찾는 것.
    public static readonly Category[] Cleanup = [Category.System, Category.Dev, Category.Installers, Category.IPhone];
    /// 사이드바 "직접 골라요" 칸 (2단계).
    public static readonly Category[] Picks = [Category.BigFiles, Category.Apps, Category.Duplicates];
    /// 저절로 쌓이는 것. 청소할 때인지는 이것만 보고 정한다. 큰 파일이나 앱은 일부러 둔 것일 수 있어서.
    public static readonly Category[] Junk = [Category.System, Category.Dev, Category.Installers];

    public static string Name(this Category c) => c switch
    {
        Category.System => T("시스템 찌꺼기", "System junk"),
        Category.Dev => T("개발 도구", "Dev tools"),
        Category.Installers => T("설치 파일·다운로드", "Installers"),
        Category.IPhone => T("아이폰 백업", "iPhone backups"),
        Category.BigFiles => T("오래된 큰 파일", "Old large files"),
        Category.Apps => T("오래 안 쓴 앱", "Unused apps"),
        _ => T("중복 파일", "Duplicates"),
    };

    public static string Detail(this Category c) => c switch
    {
        Category.System => T("임시 파일 · 오류 보고서 · 브라우저 캐시 · 휴지통", "Temp files · error reports · browser caches · Recycle Bin"),
        Category.Dev => T("npm · pip · Yarn · NuGet · Gradle 캐시", "npm · pip · Yarn · NuGet · Gradle caches"),
        Category.Installers => T("다 쓴 .exe · .msi · .msix", "Leftover .exe · .msi · .msix"),
        Category.IPhone => T("Apple 기기 앱·iTunes 의 기기 백업", "Device backups from Apple Devices or iTunes"),
        Category.BigFiles => T("1년 넘게 안 연 200MB 넘는 파일", "Files over 200MB unopened for a year"),
        Category.Apps => T("180일 넘게 안 연 앱과 남은 파일", "Apps unused for 180 days, with leftovers"),
        _ => T("내용이 똑같은 사본", "Identical copies"),
    };

    /// 미리 고르지 않고 사용자가 직접 확인해야 하는 분류.
    public static bool UserPicks(this Category c) => !Junk.Contains(c);
}

public enum Kind
{
    Temp, CrashDump, ErrorReport, BrowserCache, RecycleBin,
    Npm, Pip, Yarn, NuGet, Gradle,
    Installer,
    IosBackup,
    BigFile, Duplicate,
    App, Leftover,
}

public static class Kinds
{
    public static Category Category(this Kind k) => k switch
    {
        Kind.Temp or Kind.CrashDump or Kind.ErrorReport or Kind.BrowserCache or Kind.RecycleBin => Core.Category.System,
        Kind.Npm or Kind.Pip or Kind.Yarn or Kind.NuGet or Kind.Gradle => Core.Category.Dev,
        Kind.Installer => Core.Category.Installers,
        Kind.IosBackup => Core.Category.IPhone,
        Kind.BigFile => Core.Category.BigFiles,
        Kind.App or Kind.Leftover => Core.Category.Apps,
        _ => Core.Category.Duplicates,
    };

    public static string Name(this Kind k) => k switch
    {
        Kind.Temp => T("임시 파일", "Temp file"),
        Kind.CrashDump => T("충돌 덤프", "Crash dump"),
        Kind.ErrorReport => T("오류 보고서", "Error report"),
        Kind.BrowserCache => T("브라우저 캐시", "Browser cache"),
        Kind.RecycleBin => T("휴지통", "Recycle Bin"),
        Kind.Npm => T("npm 캐시", "npm cache"),
        Kind.Pip => T("pip 캐시", "pip cache"),
        Kind.Yarn => T("Yarn 캐시", "Yarn cache"),
        Kind.NuGet => T("NuGet 패키지 캐시", "NuGet package cache"),
        Kind.Gradle => T("Gradle 캐시", "Gradle cache"),
        Kind.Installer => T("설치 파일", "Installer"),
        Kind.IosBackup => T("기기 백업", "Device backup"),
        Kind.BigFile => T("큰 파일", "Large file"),
        Kind.App => T("앱", "App"),
        Kind.Leftover => T("남은 파일", "Leftover"),
        _ => T("사본", "Copy"),
    };

    /// 폴더 하나를 통째로 한 항목으로 보이는 종류. 이름 대신 종류 이름을 보인다.
    public static bool ShowsKindName(this Kind k) => k is Kind.Npm or Kind.Pip or Kind.Yarn or Kind.NuGet or Kind.Gradle or Kind.RecycleBin;
}

public sealed record Item(string Path, long Size, Kind Kind)
{
    public DateTime? Modified { get; init; }
    /// 합계에 넣는 것. 중복 중 남겨 둘 원본은 false.
    public bool Counted { get; init; } = true;
    /// 중복은 같은 내용끼리 묶는 값.
    public string? Group { get; init; }
    /// 이름 대신 보일 글자(기기 이름, 브라우저 이름).
    public string? Title { get; init; }
    /// 이름 아래에 보일 설명.
    public string? Info { get; init; }
    public DateTime? LastUsed { get; init; }
    /// 브라우저 캐시라면 그 브라우저 프로세스 이름(chrome, msedge, firefox). 켜져 있으면 건너뛴다.
    public string? Process { get; init; }
    /// 앱이라면 그 앱의 Uninstall 정보.
    public InstalledApp? App { get; init; }
    /// 휴지통 안의 것은 다시 휴지통으로 옮길 수 없다. 비우기는 사용자가 직접 한다.
    /// 앱과 남은 파일은 휴지통 단추로 옮기지 않는다. 앱 지우기 화면에서 제거 프로그램을 돌린 뒤에만 옮긴다.
    public bool Movable => Kind is not (Kind.RecycleBin or Kind.App or Kind.Leftover);

    public string Name => Title ?? (Kind.ShowsKindName() ? Kind.Name() : System.IO.Path.GetFileName(Path));
}

public sealed class ScanResult
{
    public List<Item> Items { get; init; } = [];
    public DateTime Date { get; init; } = DateTime.Now;

    public IEnumerable<Item> Of(Category c) => Items.Where(i => i.Kind.Category() == c);
    public long Total(Category c) => Of(c).Where(i => i.Counted).Sum(i => i.Size);
    public long All => Items.Where(i => i.Counted).Sum(i => i.Size);
    /// 청소할 때인지 정하는 합계. 저절로 쌓이는 것만 보고, 휴지통은 뺀다.
    /// 쓱싹이 옮긴 것이 휴지통에 쌓이므로, 휴지통까지 세면 청소한 뒤에도 주황 점이 사라지지 않는다.
    public long JunkTotal => Categories.Junk.Sum(Total) - Items.Where(i => i.Kind == Kind.RecycleBin && i.Counted).Sum(i => i.Size);

    /// 설치한 앱(남은 파일 제외). 안 쓴 앱이 먼저, 그다음 큰 것.
    public List<Item> Apps => [.. Items.Where(i => i.Kind == Kind.App).OrderByDescending(i => i.Counted).ThenByDescending(i => i.Size + LeftoverSize(i))];
    public List<Item> UnusedApps => [.. Apps.Where(i => i.Counted)];
    public List<Item> LeftoversOf(Item app) => [.. Items.Where(i => i.Kind == Kind.Leftover && string.Equals(i.Group, app.Path, StringComparison.OrdinalIgnoreCase))];
    public long LeftoverSize(Item app) => LeftoversOf(app).Sum(i => i.Size);

    /// 같은 내용끼리 묶은 중복. 묶음마다 원본(Counted == false)이 맨 앞.
    public List<List<Item>> DuplicateGroups =>
        Items.Where(i => i.Kind == Kind.Duplicate)
             .GroupBy(i => i.Group ?? i.Path, StringComparer.OrdinalIgnoreCase)
             .Select(g => g.OrderBy(i => i.Counted).ToList())
             .ToList();
}
