// 무엇을 휴지통으로 옮겨도 되는지 정하는 마지막 관문. 맥의 isSafeToTrash 와 같은 역할.
// 사용자 폴더(%USERPROFILE%) 안의 정해진 위치만 받고, 시스템 경로와 그 밖은 모두 거절한다.
namespace Sseuksak.Core;

public static class Safety
{
    static readonly StringComparison IC = StringComparison.OrdinalIgnoreCase;

    /// 설치 파일로 보는 확장자.
    public static readonly string[] InstallerExtensions = [".exe", ".msi", ".msix", ".msixbundle"];

    /// 종류마다 옮길 수 있는 곳(사용자 폴더 기준). Inside 는 그 폴더 "안쪽"만, Whole 은 그 폴더 자체도 된다.
    /// '*' 는 아무 이름 하나(브라우저 프로필 이름 등)와 맞는다. DirectChild 이면 바로 아래 항목만 된다.
    public sealed record Rule(string Pattern, bool Whole = false, bool DirectChild = false);

    public static Rule[] AllowedRoots(Kind kind) => kind switch
    {
        Kind.Temp => [new(@"AppData\Local\Temp", DirectChild: true)],
        Kind.CrashDump => [new(@"AppData\Local\CrashDumps", DirectChild: true)],
        Kind.ErrorReport => [new(@"AppData\Local\Microsoft\Windows\WER\ReportArchive", DirectChild: true),
                             new(@"AppData\Local\Microsoft\Windows\WER\ReportQueue", DirectChild: true)],
        Kind.BrowserCache => [.. BrowserCachePatterns.Select(p => new Rule(p, Whole: true))],
        Kind.Npm => [new(@"AppData\Local\npm-cache", Whole: true)],
        Kind.Pip => [new(@"AppData\Local\pip\Cache", Whole: true)],
        Kind.Yarn => [new(@"AppData\Local\Yarn\Cache", Whole: true)],
        Kind.NuGet => [new(@".nuget\packages", Whole: true)],
        Kind.Gradle => [new(@".gradle\caches", Whole: true)],
        Kind.Installer => [new(@"Downloads", DirectChild: true)],
        Kind.IosBackup => [new(@"AppData\Roaming\Apple Computer\MobileSync\Backup", DirectChild: true),
                           new(@"Apple\MobileSync\Backup", DirectChild: true)],
        _ => [],
    };

    /// 브라우저 캐시 폴더. 지워도 브라우저가 다시 만든다.
    public static readonly string[] BrowserCachePatterns =
    [
        @"AppData\Local\Google\Chrome\User Data\*\Cache",
        @"AppData\Local\Google\Chrome\User Data\*\Code Cache",
        @"AppData\Local\Google\Chrome\User Data\*\GPUCache",
        @"AppData\Local\Microsoft\Edge\User Data\*\Cache",
        @"AppData\Local\Microsoft\Edge\User Data\*\Code Cache",
        @"AppData\Local\Microsoft\Edge\User Data\*\GPUCache",
        @"AppData\Local\Mozilla\Firefox\Profiles\*\cache2",
    ];

    /// 프로그램이 만들어 쓰는 폴더. 같은 파일이 많아도 지우면 안 되므로 큰 파일·중복 찾기에서 뺀다.
    public static readonly HashSet<string> ToolFolders = new(["node_modules", "packages", "bin", "obj", "site-packages", "vendor", "venv", ".venv", "__pycache__", "target", "build"], StringComparer.OrdinalIgnoreCase);

    /// 사용자 폴더 바로 아래에서 사용자 파일로 보지 않는 곳.
    static readonly HashSet<string> NotUserTop = new(["AppData", "Application Data", "Local Settings", "Apple", "OneDrive"], StringComparer.OrdinalIgnoreCase);

    /// 폴더 구분자를 맞추고 끝의 \ 를 뗀다.
    public static string Norm(string p) => p.Replace('/', '\\').TrimEnd('\\');

    /// 사용자가 직접 만든 파일로 볼 수 있는 곳. AppData, 숨은 폴더(.으로 시작), 개발 도구 폴더 안은 아니다.
    public static bool IsUserFile(string path, string home)
    {
        path = Norm(path); home = Norm(home);
        if (!path.StartsWith(home + "\\", IC)) return false;
        var comps = path[(home.Length + 1)..].Split('\\');
        if (comps.Length < 2 || NotUserTop.Contains(comps[0])) return false;
        foreach (var c in comps)
            if (c.StartsWith('.') || c.StartsWith('$') || ToolFolders.Contains(c)) return false;
        return true;
    }

    /// 제외 목록에 든 곳인지. 제외한 곳이 이 항목 안에 있어도 통째로 옮기면 같이 사라지므로 뺀다.
    public static bool IsExcluded(string path, IEnumerable<string> exclusions)
    {
        path = Norm(path);
        foreach (var raw in exclusions)
        {
            var ex = Norm(raw);
            if (ex.Length == 0) continue;
            if (path.Equals(ex, IC) || path.StartsWith(ex + "\\", IC) || ex.StartsWith(path + "\\", IC)) return true;
        }
        return false;
    }

    /// 어떤 경우에도 건드리지 않는 시스템 경로.
    public static IEnumerable<string> SystemRoots()
    {
        string?[] list =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetEnvironmentVariable("SystemRoot"),
            Environment.GetEnvironmentVariable("ProgramW6432"),
            @"C:\Windows", @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData",
            @"C:\Recovery", @"C:\System Volume Information", @"C:\$Recycle.Bin", @"C:\Users\Default", @"C:\Users\Public",
        ];
        return list.Where(s => !string.IsNullOrEmpty(s)).Select(s => Norm(s!)).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// 경로가 깔끔한 절대 경로인지. 상대 경로, .., 네트워크(\\server), \\?\ 접두사, 와일드카드, 대체 데이터 스트림은 거절한다.
    public static bool IsPlainAbsolute(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length < 4) return false;
        if (path.StartsWith(@"\\") || path.StartsWith("//")) return false;
        if (!char.IsAsciiLetter(path[0]) || path[1] != ':' || (path[2] != '\\' && path[2] != '/')) return false;
        if (path.IndexOfAny(['*', '?', '"', '<', '>', '|']) >= 0 || path.IndexOf(':', 2) >= 0) return false;
        foreach (var c in Norm(path).Split('\\'))
        {
            // 빈 이름(\\), . 과 .., 끝이 점이나 빈칸인 이름(Windows 가 몰래 떼어 다른 곳을 가리킬 수 있다)
            if (c.Length == 0 || c.EndsWith('.') || c.EndsWith(' ')) return false;
        }
        return true;
    }

    /// 앱이 남긴 폴더: AppData\Roaming·Local·LocalLow 바로 아래 {이름} 또는 {회사}\{이름}. 흔한 이름(Microsoft, Packages, Temp 등)은 거절한다.
    public static bool IsLeftoverPath(string rel)
    {
        var p = Norm(rel).Split('\\');
        if (p.Length is < 3 or > 4 || !p[0].Equals("AppData", IC)) return false;
        if (!(p[1].Equals("Roaming", IC) || p[1].Equals("Local", IC) || p[1].Equals("LocalLow", IC))) return false;
        return p.Skip(2).All(c => c.Length >= 2 && !AppList.CommonNames.Contains(c) && !c.StartsWith('.'));
    }

    /// 마지막 확인. 사용자 폴더 밖, 시스템 경로, 허용한 폴더 자체(Whole 이 아니면), 휴지통은 거절한다.
    public static bool IsSafeToTrash(string path, Kind kind, string home)
    {
        if (kind == Kind.RecycleBin) return false;
        if (!IsPlainAbsolute(path) || !IsPlainAbsolute(home)) return false;
        path = Norm(path); home = Norm(home);
        // 홈이 드라이브 맨 위(C:\)이거나 너무 얕으면 안 된다
        if (home.Split('\\').Length < 2 || home.Length <= 3) return false;
        if (!path.StartsWith(home + "\\", IC)) return false;
        foreach (var sys in SystemRoots())
            if (path.Equals(sys, IC) || path.StartsWith(sys + "\\", IC) || home.Equals(sys, IC) || home.StartsWith(sys + "\\", IC)) return false;
        var rel = path[(home.Length + 1)..];
        if (rel.Split('\\').Any(c => c.Equals("$Recycle.Bin", IC))) return false;

        if (kind is Kind.BigFile or Kind.Duplicate) return IsUserFile(path, home);

        if (kind == Kind.Leftover) return IsLeftoverPath(rel);
        if (kind == Kind.App) return false;

        if (kind == Kind.Installer && !InstallerExtensions.Any(e => rel.EndsWith(e, IC))) return false;

        var relParts = rel.Split('\\');
        foreach (var rule in AllowedRoots(kind))
        {
            var pat = rule.Pattern.Split('\\');
            if (relParts.Length < pat.Length) continue;
            bool match = true;
            for (int i = 0; i < pat.Length && match; i++)
                match = pat[i] == "*" ? relParts[i].Length > 0 : relParts[i].Equals(pat[i], IC);
            if (!match) continue;
            var extra = relParts.Length - pat.Length;
            if (extra == 0) { if (rule.Whole) return true; continue; }
            if (rule.DirectChild && extra != 1) continue;
            return true;
        }
        return false;
    }
}
