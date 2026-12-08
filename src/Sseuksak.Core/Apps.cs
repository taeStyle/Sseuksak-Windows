// 앱 지우기. 레지스트리 Uninstall 키로 설치한 앱 목록을 만들고, 앱이 AppData 에 남긴 폴더를 찾는다.
// 앱 자체는 쓱싹이 지우지 않는다. 앱의 제거 프로그램을 실행하고, 앱이 정말 사라진 뒤에만 남은 폴더를 휴지통으로 옮긴다.
using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace Sseuksak.Core;

/// Uninstall 키 하나.
public sealed record InstalledApp(string Id, string Name)
{
    public string? Publisher { get; init; }
    public string? InstallLocation { get; init; }
    public string? UninstallString { get; init; }
    public string? DisplayIcon { get; init; }
    public bool WindowsInstaller { get; init; }
    /// 레지스트리가 알려 준 크기(바이트). 없으면 0.
    public long EstimatedSize { get; init; }
    public DateTime? InstallDate { get; init; }
    public bool SystemComponent { get; init; }
    /// 업데이트나 다른 앱에 딸린 항목(ParentKeyName, ReleaseType)
    public bool IsUpdate { get; init; }
}

public static partial class AppList
{
    public static readonly TimeSpan UnusedAge = TimeSpan.FromDays(180);

    /// 지우면 다른 앱이 망가지는 것, Windows 에 딸린 것. 목록에서 뺀다.
    static readonly Regex SystemLike = new(
        @"^(Microsoft Visual C\+\+|Microsoft \.NET|Microsoft ASP\.NET|Microsoft Windows Desktop Runtime|Windows Software Development Kit|Windows SDK|Microsoft Edge|Microsoft Update Health|Update for |Security Update|Hotfix|Microsoft Windows|Windows PC Health|Microsoft GameInput|Microsoft Web Deploy|vs_|Intel\(R\)|Realtek|NVIDIA (Graphics Driver|PhysX|HD Audio|FrameView)|AMD (Software|Chipset))",
        RegexOptions.IgnoreCase);

    /// 목록에 보일 앱인지.
    public static bool Listable(InstalledApp a) =>
        !a.SystemComponent && !a.IsUpdate && a.Name.Trim().Length > 0 && !string.IsNullOrWhiteSpace(a.UninstallString)
        && !SystemLike.IsMatch(a.Name.Trim()) && !a.Name.Contains("Sseuksak", StringComparison.OrdinalIgnoreCase) && !a.Name.Contains("쓱싹");

    /// 이 PC 의 Uninstall 키(HKCU, HKLM 64비트, HKLM 32비트). 읽기만 한다.
    public static List<InstalledApp> Read()
    {
        var list = new List<InstalledApp>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        (RegistryHive hive, RegistryView view, string tag)[] roots =
        [
            (RegistryHive.CurrentUser, RegistryView.Default, "HKCU"),
            (RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM"),
            (RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32"),
        ];
        foreach (var (hive, view, tag) in roots)
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var un = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                if (un == null) continue;
                foreach (var name in un.GetSubKeyNames())
                {
                    try
                    {
                        using var k = un.OpenSubKey(name);
                        if (k?.GetValue("DisplayName") is not string display) continue;
                        var app = new InstalledApp($@"{tag}\{name}", display.Trim())
                        {
                            Publisher = (k.GetValue("Publisher") as string)?.Trim(),
                            InstallLocation = Clean(k.GetValue("InstallLocation") as string),
                            UninstallString = (k.GetValue("UninstallString") as string)?.Trim(),
                            DisplayIcon = (k.GetValue("DisplayIcon") as string)?.Trim(),
                            WindowsInstaller = k.GetValue("WindowsInstaller") is int wi && wi == 1,
                            EstimatedSize = k.GetValue("EstimatedSize") is int kb && kb > 0 ? kb * 1024L : 0,
                            InstallDate = ParseDate(k.GetValue("InstallDate") as string),
                            SystemComponent = k.GetValue("SystemComponent") is int sc && sc == 1,
                            IsUpdate = k.GetValue("ParentKeyName") is string || (k.GetValue("ReleaseType") as string)?.Contains("Update", StringComparison.OrdinalIgnoreCase) == true
                                       || (k.GetValue("ReleaseType") as string)?.Contains("Hotfix", StringComparison.OrdinalIgnoreCase) == true,
                        };
                        // 64비트와 32비트 보기에 같은 키가 둘 다 보이는 경우
                        if (seen.Add(app.Name + "|" + app.UninstallString)) list.Add(app);
                    }
                    catch { }
                }
            }
            catch { }
        }
        return list;
    }

    /// 그 앱이 아직 설치되어 있는지(Uninstall 키가 남아 있는지).
    public static bool StillInstalled(string id)
    {
        var parts = id.Split('\\', 2);
        if (parts.Length != 2) return false;
        var (hive, view) = parts[0] switch
        {
            "HKCU" => (RegistryHive.CurrentUser, RegistryView.Default),
            "HKLM" => (RegistryHive.LocalMachine, RegistryView.Registry64),
            _ => (RegistryHive.LocalMachine, RegistryView.Registry32),
        };
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + parts[1]);
            return k != null;
        }
        catch { return true; }
    }

    static string? Clean(string? p)
    {
        p = p?.Trim().Trim('"').TrimEnd('\\');
        return string.IsNullOrEmpty(p) ? null : p;
    }

    static DateTime? ParseDate(string? s) =>
        s != null && s.Length == 8 && DateTime.TryParseExact(s, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var d) ? d : null;

    // ---------- 제거 프로그램 ----------

    /// UninstallString 을 실행할 파일과 인자로 나눈다. 인식할 수 없으면 null.
    /// Windows Installer 앱은 /I(바꾸기·고치기) 를 /X(제거) 로 바꾼다.
    public static (string File, string Args)? ParseCommand(string? command, bool windowsInstaller = false)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        command = command.Trim();
        string file, args;
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            if (end < 0) return null;
            file = command[1..end];
            args = command[(end + 1)..].Trim();
        }
        else
        {
            var m = Regex.Match(command, @"^(.+?\.exe)(\s+(.*))?$", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            file = m.Groups[1].Value.Trim();
            args = m.Groups[3].Value.Trim();
        }
        if (Path.GetFileName(file).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) || file.Equals("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            args = Regex.Replace(args, @"(?<=^|\s)/I(?=\{)", "/X", RegexOptions.IgnoreCase);
            return ("msiexec.exe", args);
        }
        if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !Path.IsPathFullyQualified(file)) return null;
        return (file, args);
    }

    // ---------- 남은 파일 ----------

    /// 이름이 너무 흔해서 그 폴더를 남은 파일로 볼 수 없는 것.
    public static readonly HashSet<string> CommonNames = new(
    [
        "Microsoft", "Google", "Mozilla", "Adobe", "Apple", "Apple Computer", "JetBrains", "Intel", "NVIDIA", "NVIDIA Corporation", "AMD",
        "Packages", "Programs", "Temp", "Local", "Roaming", "LocalLow", "Common Files", "CrashDumps", "Comms", "ConnectedDevicesPlatform",
        "D3DSCache", "PeerDistRepub", "Publishers", "VirtualStore", "Sseuksak", "Windows", "Steam Library", "Unity", "Oracle", "Python", "Java",
        "Package Cache", "PlaceholderTileLogoFolder", "Programs\\Common", "IconCache", "History", "Application Data", "npm", "npm-cache", "pip", "Yarn",
    ], StringComparer.OrdinalIgnoreCase);

    /// 앱 이름에서 판 번호, (x64), 언어 같은 꼬리를 뗀다. "7-Zip 23.01 (x64)" → "7-Zip".
    public static string BaseName(string name)
    {
        var s = Regex.Replace(name, @"\s*[\(\[].*?[\)\]]", "");
        s = Regex.Replace(s, @"(\s+(v(ersion)?\s*)?\d+([\.\-]\d+)*\w*)+$", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s+(x64|x86|64-bit|32-bit|en-US|ko-KR)$", "", RegexOptions.IgnoreCase);
        return s.Trim().TrimEnd('-', ',', '.').Trim();
    }

    /// 앱이 AppData 에 남겼을 만한 폴더 이름들.
    public static List<string> CandidateNames(InstalledApp a)
    {
        var names = new List<string>();
        void Add(string? n)
        {
            n = n?.Trim();
            if (string.IsNullOrEmpty(n) || n.Length < 3 || CommonNames.Contains(n) || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return;
            if (!names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);
        }
        Add(a.Name);
        Add(BaseName(a.Name));
        if (a.InstallLocation is { } loc) Add(Path.GetFileName(loc));
        return names;
    }

    /// 남은 파일 후보: Roaming·Local·LocalLow 바로 아래의 {이름}, 그리고 {회사}\{이름}.
    /// 다른 설치한 앱도 같은 이름을 쓰면 그 폴더는 함께 쓰는 것이라 뺀다.
    public static List<string> Leftovers(InstalledApp app, UserPaths paths, IEnumerable<InstalledApp> all)
    {
        var mine = CandidateNames(app);
        var others = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in all)
            if (!ReferenceEquals(o, app) && o.Id != app.Id)
                foreach (var n in CandidateNames(o)) others.Add(n);
        var publisher = app.Publisher is { } pub ? BaseName(Regex.Replace(pub, @",?\s+(Inc|LLC|Ltd|Corp|Corporation|Co|GmbH|s\.r\.o|Limited|AB|AG)\.?$", "", RegexOptions.IgnoreCase)) : null;

        var roots = new[] { paths.Roaming, paths.Local, Path.Combine(Path.GetDirectoryName(paths.Local) ?? paths.Local, "LocalLow") };
        var found = new List<string>();
        foreach (var root in roots)
            foreach (var n in mine)
            {
                if (others.Contains(n)) continue;
                var cands = new List<string> { Path.Combine(root, n) };
                if (publisher is { Length: >= 2 } && !publisher.Equals(n, StringComparison.OrdinalIgnoreCase)) cands.Add(Path.Combine(root, publisher, n));
                foreach (var c in cands)
                    if (Directory.Exists(c) && !FileSizes.IsLink(c) && !found.Contains(c, StringComparer.OrdinalIgnoreCase)) found.Add(c);
            }
        return found;
    }

    // ---------- 마지막으로 쓴 때 ----------

    /// 앱을 마지막으로 쓴 때. 시작 메뉴·탐색기로 연 기록(UserAssist)과 설치 폴더 exe 가 마지막으로 열린 때 중 늦은 쪽.
    /// 알 수 없으면 설치한 날. 모두 없으면 null(안 쓴 앱으로 치지 않는다).
    public static DateTime? LastUsed(InstalledApp a, IReadOnlyDictionary<string, DateTime> launches)
    {
        DateTime? best = a.InstallDate;
        void Take(DateTime? t) { if (t is { } v && v.Year > 1990 && (best is null || v > best)) best = v; }
        if (a.InstallLocation is { } loc && Directory.Exists(loc))
        {
            var prefix = Safety.Norm(loc) + "\\";
            foreach (var (exe, when) in launches)
                if (exe.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) Take(when);
            try
            {
                foreach (var exe in Directory.EnumerateFiles(loc, "*.exe"))
                {
                    var fi = new FileInfo(exe);
                    Take(fi.LastAccessTime); Take(fi.LastWriteTime);
                }
            }
            catch { }
        }
        if (IconExe(a) is { } icon)
        {
            if (launches.TryGetValue(icon, out var t)) Take(t);
            try { if (File.Exists(icon)) Take(new FileInfo(icon).LastAccessTime); } catch { }
        }
        return best;
    }

    /// DisplayIcon 이 가리키는 exe ("C:\..\app.exe,0" 꼴).
    public static string? IconExe(InstalledApp a)
    {
        var s = a.DisplayIcon?.Trim().Trim('"');
        if (string.IsNullOrEmpty(s)) return null;
        var comma = s.LastIndexOf(',');
        if (comma > 2 && int.TryParse(s[(comma + 1)..], out _)) s = s[..comma].Trim('"');
        return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(s) ? Safety.Norm(s) : null;
    }

    static readonly Dictionary<string, Environment.SpecialFolder> KnownFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["{6D809377-6AF0-444B-8957-A3773F02200E}"] = Environment.SpecialFolder.ProgramFiles,
        ["{905e63b6-c1bf-494e-b29c-65b732d3d21a}"] = Environment.SpecialFolder.ProgramFiles,
        ["{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}"] = Environment.SpecialFolder.ProgramFilesX86,
        ["{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}"] = Environment.SpecialFolder.LocalApplicationData,
        ["{3EB685DB-65F9-4CF6-A03A-E3EF65729F3D}"] = Environment.SpecialFolder.ApplicationData,
        ["{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}"] = Environment.SpecialFolder.System,
        ["{F38BF404-1D43-42F2-9305-67DE0B28FC23}"] = Environment.SpecialFolder.Windows,
    };

    /// HKCU UserAssist 에서 exe 경로별 마지막 실행 시각을 읽는다. 이름은 ROT13 으로 적혀 있다.
    public static Dictionary<string, DateTime> ReadLaunches()
    {
        var map = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var ua = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist");
            if (ua == null) return map;
            foreach (var guid in ua.GetSubKeyNames())
            {
                using var count = ua.OpenSubKey(guid + @"\Count");
                if (count == null) continue;
                foreach (var raw in count.GetValueNames())
                {
                    if (count.GetValue(raw) is not byte[] data || data.Length < 68) continue;
                    var ft = BitConverter.ToInt64(data, 60);
                    if (ft <= 0) continue;
                    DateTime when;
                    try { when = DateTime.FromFileTime(ft); } catch { continue; }
                    var path = Rot13(raw);
                    if (path.StartsWith('{'))
                    {
                        var close = path.IndexOf('}');
                        if (close > 0 && KnownFolders.TryGetValue(path[..(close + 1)], out var sf))
                            path = Environment.GetFolderPath(sf) + path[(close + 1)..];
                    }
                    if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !Path.IsPathFullyQualified(path)) continue;
                    path = Safety.Norm(path);
                    if (!map.TryGetValue(path, out var old) || when > old) map[path] = when;
                }
            }
        }
        catch { }
        return map;
    }

    public static string Rot13(string s)
    {
        var c = s.ToCharArray();
        for (int i = 0; i < c.Length; i++)
        {
            if (c[i] is >= 'a' and <= 'z') c[i] = (char)('a' + (c[i] - 'a' + 13) % 26);
            else if (c[i] is >= 'A' and <= 'Z') c[i] = (char)('A' + (c[i] - 'A' + 13) % 26);
        }
        return new string(c);
    }

    /// 설치 폴더 안의 exe 가 지금 켜져 있는지.
    public static bool IsRunning(InstalledApp a)
    {
        if (a.InstallLocation is not { } loc || loc.Length < 4) return false;
        var prefix = Safety.Norm(loc) + "\\";
        foreach (var p in System.Diagnostics.Process.GetProcesses())
        {
            try
            {
                var f = p.MainModule?.FileName;
                if (f != null && f.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            finally { p.Dispose(); }
        }
        return false;
    }
}
