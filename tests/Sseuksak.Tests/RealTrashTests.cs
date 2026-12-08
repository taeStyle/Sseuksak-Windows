// 진짜 휴지통 시험. REAL_TRASH=1 일 때만 돈다.
// 임시 폴더에 만든 시험 파일 하나만 IFileOperation 으로 진짜 휴지통에 보내고, 휴지통에서 다시 꺼낸 뒤 임시 폴더와 함께 치운다.
using System.Security.Principal;
using System.Text;
using Sseuksak.Core;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Sseuksak.Tests;

public class RealTrashTests : IDisposable
{
    readonly TestHome t = new();
    public void Dispose() => t.Dispose();

    [Fact]
    public void 진짜_휴지통으로_옮기고_되돌린다()
    {
        if (Environment.GetEnvironmentVariable("REAL_TRASH") != "1") return;
        var name = $"sseuksak-trash-test-{Guid.NewGuid():N}"[..30] + ".exe";
        var file = t.Write($@"Downloads\{name}", 120_000);
        var item = t.Scanner().Scan().Items.Single(i => i.Path.Equals(file, StringComparison.OrdinalIgnoreCase));

        var rep = Cleaner.Clean([item], new CleanContext { Home = t.Home });
        Assert.Equal(1, rep.Count);
        Assert.False(File.Exists(file));

        // 휴지통 안에서 찾는다: $I 파일에 원래 경로가 적혀 있고, 짝인 $R 파일이 내용이다
        var bin = Path.Combine(Path.GetPathRoot(file)!, "$Recycle.Bin", WindowsIdentity.GetCurrent().User!.Value);
        string? info = null, data = null;
        foreach (var i in Directory.EnumerateFiles(bin, "$I*"))
        {
            var bytes = File.ReadAllBytes(i);
            if (bytes.Length < 28 || BitConverter.ToInt64(bytes, 0) != 2) continue;
            var len = BitConverter.ToInt32(bytes, 24);
            var original = Encoding.Unicode.GetString(bytes, 28, Math.Min(len * 2, bytes.Length - 28)).TrimEnd('\0');
            if (!original.Equals(file, StringComparison.OrdinalIgnoreCase)) continue;
            info = i; data = Path.Combine(bin, "$R" + Path.GetFileName(i)[2..]);
        }
        Assert.NotNull(info);
        Assert.True(File.Exists(data), "휴지통에 들어 있다");

        // 시험 파일만 다시 꺼낸다
        File.Move(data!, file);
        File.Delete(info!);
        Assert.True(File.Exists(file), "휴지통에서 되돌릴 수 있다");
    }
}
