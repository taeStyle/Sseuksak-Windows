// 2단계: 앱 지우기, 오래된 큰 파일, 중복, 용량 지도. 모두 임시 폴더와 가짜 앱 목록으로 시험한다.
using Sseuksak.Core;

namespace Sseuksak.Tests;

[Collection("lang")]
public class AppTests
{
    public AppTests() { L.Forced = LangChoice.Ko; }

    static InstalledApp App(string id, string name, string? publisher = null, DateTime? installed = null) =>
        new(id, name) { Publisher = publisher, UninstallString = @"C:\Program Files\X\uninstall.exe", InstallDate = installed };

    [Fact]
    public void 목록에서_빼는_앱()
    {
        Assert.True(AppList.Listable(App("a", "Zoom")));
        Assert.False(AppList.Listable(App("a", "Microsoft Visual C++ 2015-2022 Redistributable (x64)")));
        Assert.False(AppList.Listable(App("a", "Microsoft .NET Runtime - 8.0.1 (x64)")));
        Assert.False(AppList.Listable(App("a", "Zoom") with { SystemComponent = true }));
        Assert.False(AppList.Listable(App("a", "Zoom") with { IsUpdate = true }));
        Assert.False(AppList.Listable(App("a", "Zoom") with { UninstallString = null }));
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\Zoom\\uninstall.exe\" /S", "C:\\Program Files\\Zoom\\uninstall.exe", "/S")]
    [InlineData("C:\\Program Files\\7-Zip\\Uninstall.exe", "C:\\Program Files\\7-Zip\\Uninstall.exe", "")]
    [InlineData("C:\\Program Files (x86)\\App Dir\\unins000.exe /SILENT", "C:\\Program Files (x86)\\App Dir\\unins000.exe", "/SILENT")]
    [InlineData("MsiExec.exe /I{1234-ABCD}", "msiexec.exe", "/X{1234-ABCD}")]
    [InlineData("MsiExec.exe /X{1234-ABCD}", "msiexec.exe", "/X{1234-ABCD}")]
    public void 제거_명령_나누기(string cmd, string file, string args)
    {
        var p = AppList.ParseCommand(cmd);
        Assert.NotNull(p);
        Assert.Equal(file, p!.Value.File);
        Assert.Equal(args, p.Value.Args);
    }

    [Theory]
    [InlineData("uninstall.exe")]        // 상대 경로
    [InlineData("rundll32 foo.dll,Bar")] // exe 아님
    [InlineData("")]
    public void 알수없는_제거_명령은_거절(string cmd) => Assert.Null(AppList.ParseCommand(cmd));

    [Theory]
    [InlineData("7-Zip 23.01 (x64)", "7-Zip")]
    [InlineData("Mozilla Firefox (x64 en-US)", "Mozilla Firefox")]
    [InlineData("Notepad++ (64-bit x64)", "Notepad++")]
    [InlineData("Zoom Workplace", "Zoom Workplace")]
    [InlineData("OBS Studio 30.0.2", "OBS Studio")]
    public void 앱_이름_꼬리_떼기(string name, string expect) => Assert.Equal(expect, AppList.BaseName(name));

    [Fact]
    public void 앱과_남은_파일_찾기()
    {
        using var t = new TestHome();
        t.Write(@"AppData\Roaming\OldApp\settings.json", 5000);
        t.Write(@"AppData\Local\Old Corp\OldApp\cache.bin", 7000);
        t.Write(@"AppData\Roaming\Microsoft\keep.txt", 100);   // 흔한 이름: 건드리지 않는다
        t.Write(@"AppData\Roaming\Shared\a.txt", 100);         // 두 앱이 함께 쓰는 이름
        t.Write(@"AppData\Roaming\NewApp\b.txt", 100);
        var apps = new List<InstalledApp>
        {
            App(@"HKCU\old", "OldApp 2.1 (x64)", "Old Corp, Inc.", t.Now.AddDays(-400)) with { EstimatedSize = 10_000 },
            App(@"HKCU\new", "NewApp", null, t.Now.AddDays(-3)),
            App(@"HKCU\s1", "Shared", null, t.Now.AddDays(-400)),
            App(@"HKCU\s2", "Shared Tool", null, t.Now.AddDays(-400)) with { InstallLocation = @"C:\nowhere\Shared" },
            App(@"HKCU\ms", "Microsoft", null, t.Now.AddDays(-400)),
            App(@"HKLM\vc", "Microsoft Visual C++ 2019 Redistributable", null, t.Now.AddDays(-900)),
        };
        var r = t.Scanner(apps: apps).Scan();

        Assert.Equal(["Microsoft", "NewApp", "OldApp 2.1 (x64)", "Shared", "Shared Tool"], r.Apps.Select(a => a.Name).Order().ToArray());
        Assert.Equal(["Microsoft", "OldApp 2.1 (x64)", "Shared", "Shared Tool"], r.UnusedApps.Select(a => a.Name).Order().ToArray());
        var old = r.Apps.Single(a => a.Name.StartsWith("OldApp"));
        Assert.Equal([@"AppData\Local\Old Corp\OldApp", @"AppData\Roaming\OldApp"], r.LeftoversOf(old).Select(l => l.Title!).Order().ToArray());
        Assert.Single(r.LeftoversOf(r.Apps.Single(a => a.Name == "NewApp")));
        Assert.Empty(r.LeftoversOf(r.Apps.Single(a => a.Name == "Shared")));   // 함께 쓰는 폴더
        Assert.Empty(r.LeftoversOf(r.Apps.Single(a => a.Name == "Microsoft"))); // 흔한 이름
        Assert.All(r.Items.Where(i => i.Kind is Kind.App or Kind.Leftover), i => Assert.False(i.Movable));
        Assert.DoesNotContain(r.Items, i => Due.Preselected(i, t.Now) && i.Kind.Category() == Category.Apps);
    }

    [Fact]
    public void 켜져_있는_앱은_안_쓴_앱이_아니다()
    {
        using var t = new TestHome();
        var apps = new List<InstalledApp> { App(@"HKCU\a", "Busy", null, t.Now.AddDays(-400)) };
        var r = new Scanner(t.Paths) { Now = t.Now, RecycleBin = () => null, InstalledApps = () => apps, Launches = () => [], IsRunning = _ => true }.Scan();
        Assert.Empty(r.UnusedApps);
    }

    [Fact]
    public void 남은_파일_안전_규칙()
    {
        using var t = new TestHome();
        Assert.True(Safety.IsSafeToTrash(t.P(@"AppData\Roaming\Zoom"), Kind.Leftover, t.Home));
        Assert.True(Safety.IsSafeToTrash(t.P(@"AppData\Local\Valve\Steam"), Kind.Leftover, t.Home));
        Assert.True(Safety.IsSafeToTrash(t.P(@"AppData\LocalLow\Unity Game"), Kind.Leftover, t.Home));
        Assert.False(Safety.IsSafeToTrash(t.P(@"AppData\Roaming\Microsoft"), Kind.Leftover, t.Home));
        Assert.False(Safety.IsSafeToTrash(t.P(@"AppData\Local\Microsoft\Windows"), Kind.Leftover, t.Home));
        Assert.False(Safety.IsSafeToTrash(t.P(@"AppData\Local\Packages\Some.App"), Kind.Leftover, t.Home));
        Assert.False(Safety.IsSafeToTrash(t.P(@"AppData\Local\Temp"), Kind.Leftover, t.Home));
        Assert.False(Safety.IsSafeToTrash(t.P(@"AppData\Roaming"), Kind.Leftover, t.Home));
        Assert.False(Safety.IsSafeToTrash(t.P(@"AppData\Roaming\A\B\C"), Kind.Leftover, t.Home));
        Assert.False(Safety.IsSafeToTrash(t.P(@"Documents\Zoom"), Kind.Leftover, t.Home));
        Assert.False(Safety.IsSafeToTrash(@"C:\Program Files\Zoom", Kind.Leftover, t.Home));
        Assert.False(Safety.IsSafeToTrash(t.P(@"AppData\Roaming\Zoom"), Kind.App, t.Home));
    }

    [Fact]
    public void 남은_파일은_앱을_지운_뒤에만_옮긴다()
    {
        using var t = new TestHome();
        var dir = Path.GetDirectoryName(t.Write(@"AppData\Roaming\GoneApp\x.dat", 4000))!;
        var item = new Item(dir, 4000, Kind.Leftover) { Group = @"::App\HKCU\gone" };

        var before = Cleaner.Clean([item], t.Context());
        Assert.Equal(SkipReason.Refused, before.Skipped.Single().Reason);
        Assert.True(Directory.Exists(dir));

        var after = Cleaner.Clean([item], t.Context(removed: new HashSet<string> { @"::App\HKCU\gone" }));
        Assert.Equal(1, after.Count);
        Assert.False(Directory.Exists(dir));

        // 앱 항목 자체는 어떤 경우에도 휴지통으로 옮기지 않는다
        var app = new Item(@"::App\HKCU\gone", 1, Kind.App);
        Assert.Equal(SkipReason.Refused, Cleaner.Clean([app], t.Context(removed: new HashSet<string> { @"::App\HKCU\gone" })).Skipped.Single().Reason);
    }

    [Fact]
    public void UserAssist_이름은_ROT13() => Assert.Equal(@"C:\Program Files\Zoom\Zoom.exe", AppList.Rot13(AppList.Rot13(@"C:\Program Files\Zoom\Zoom.exe")));
}

[Collection("lang")]
public class UserFileTests
{
    public UserFileTests() { L.Forced = LangChoice.Ko; }

    static void Old(string path, double days)
    {
        var when = DateTime.Now.AddDays(-days);
        File.SetLastWriteTime(path, when); File.SetCreationTime(path, when); File.SetLastAccessTime(path, when);
    }

    [Fact]
    public void 오래된_큰_파일과_중복()
    {
        using var t = new TestHome();
        var oldBig = t.Write(@"Videos\old.mp4", 3_100_000, fill: 1); Old(oldBig, 400);
        var newBig = t.Write(@"Videos\new.mp4", 3_200_000, fill: 2); File.SetLastAccessTime(newBig, DateTime.Now);
        Old(t.Write(@"AppData\Local\Game\old.pak", 3_300_000, fill: 3), 400);          // AppData 는 보지 않는다
        Old(t.Write(@"Projects\web\node_modules\big.bin", 3_400_000, fill: 4), 400);   // 도구 폴더
        Old(t.Write(@"Documents\.secret\big.bin", 3_500_000, fill: 5), 400);           // 숨은 폴더

        var a = t.Write(@"Pictures\photo.jpg", 1_200_000, fill: 9); File.SetCreationTime(a, DateTime.Now.AddDays(-30));
        var b = t.Write(@"Documents\photo copy.jpg", 1_200_000, fill: 9); File.SetCreationTime(b, DateTime.Now.AddDays(-2));
        var c = t.Write(@"Desktop\photo (2).jpg", 1_200_000, fill: 9); File.SetCreationTime(c, DateTime.Now.AddDays(-1));
        t.Write(@"Desktop\other.jpg", 1_200_000, fill: 8); // 크기만 같고 내용이 다르다
        t.Write(@"Documents\small.txt", 500_000, fill: 9);

        var r = t.Scanner().Scan();
        Assert.Equal(["old.mp4"], r.Of(Category.BigFiles).Select(i => i.Name).ToArray());

        var groups = r.DuplicateGroups;
        var g = Assert.Single(groups);
        Assert.Equal(3, g.Count);
        Assert.Equal(a, g[0].Path);                 // 먼저 만든 것이 원본
        Assert.False(g[0].Counted);
        Assert.Equal(2_400_000, r.Total(Category.Duplicates));
        Assert.DoesNotContain(r.Items, i => i.Kind is Kind.BigFile or Kind.Duplicate && Due.Preselected(i, t.Now));

        // 모두 고르면 원본은 빼고 고르고, 옮길 때도 하나는 남긴다
        var sel = new Selection();
        sel.Reset(r);
        sel.Toggle(Category.Duplicates);
        Assert.Equal(2, sel.Items(Category.Duplicates).Count());
        var rep = Cleaner.Clean(g, t.Context());
        Assert.Equal(2, rep.Count);
        Assert.True(File.Exists(a));
    }

    [Fact]
    public void 제외한_폴더는_훑지_않는다()
    {
        using var t = new TestHome();
        Old(t.Write(@"Videos\old.mp4", 3_100_000), 400);
        var r = new Scanner(t.Paths) { Now = t.Now, RecycleBin = () => null, InstalledApps = () => [], Launches = () => [], BigMin = 3_000_000, Exclusions = [t.P("Videos")] }.Scan();
        Assert.Empty(r.Of(Category.BigFiles));
    }
}

public class MapTests
{
    [Fact]
    public void 지도_합계와_깊이()
    {
        using var t = new TestHome();
        t.Write(@"Movies\new.mov", 4000);
        t.Write(@"Music\a\b\c\deep.mp3", 3000);
        t.Write(@"Music\top.mp3", 1000);
        var other = t.Write(@"Other\x.bin", 2000);
        var outside = Path.Combine(Path.GetTempPath(), "sseuksak-map-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(outside);
        File.WriteAllBytes(Path.Combine(outside, "far.bin"), new byte[9000]);
        try
        {
            t.Junction("Link", outside); // 바로가기는 따라가지 않는다
            var map = StorageMap.Build(t.Home, depth: 2);
            Assert.Equal(10_000, map.Size);
            Assert.Equal(map.Size, map.Children.Values.Sum(c => c.Size));
            Assert.True(map.Children["Music"].Children["a"].Cut);
            Assert.False(map.Children["Music"].Cut);
            Assert.False(map.Children["Movies"].Children["new.mov"].IsDirectory);
            Assert.Equal("Movies", map.Sorted[0].Name);
            Assert.False(map.Children.ContainsKey("Link"));
        }
        finally { Directory.Delete(outside, true); }
    }

    [Fact]
    public void 사각형은_크기에_비례하고_안에_들어간다()
    {
        double[] sizes = [6, 6, 4, 3, 2, 2, 1, 0];
        var rect = new Box(0, 0, 600, 400);
        var boxes = StorageMap.Squarify(sizes, rect);
        double total = sizes.Sum();
        for (int i = 0; i < sizes.Length; i++)
        {
            Assert.Equal(sizes[i] / total * rect.Area, boxes[i].Area, 3);
            if (sizes[i] == 0) continue;
            Assert.True(boxes[i].X >= -1e-6 && boxes[i].Y >= -1e-6 && boxes[i].X + boxes[i].W <= 600 + 1e-6 && boxes[i].Y + boxes[i].H <= 400 + 1e-6);
        }
        // 겹치지 않는다
        for (int i = 0; i < sizes.Length; i++)
            for (int j = i + 1; j < sizes.Length; j++)
            {
                var (p, q) = (boxes[i], boxes[j]);
                double ox = Math.Min(p.X + p.W, q.X + q.W) - Math.Max(p.X, q.X), oy = Math.Min(p.Y + p.H, q.Y + q.H) - Math.Max(p.Y, q.Y);
                Assert.False(ox > 1e-6 && oy > 1e-6, $"{i}와 {j}가 겹친다");
            }
    }
}
