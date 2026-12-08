// 같은 내용의 파일 찾기. 크기가 같은 것끼리 묶고, 앞부분을 비교하고, 마지막에 전체 내용을 비교한다.
using System.Security.Cryptography;

namespace Sseuksak.Core;

public static class Duplicates
{
    public const long MinSize = 1_000_000;

    /// 하드 링크처럼 같은 파일을 가리키는 두 이름은 사본으로 치지 않는다.
    /// OneDrive 처럼 아직 내려받지 않은 파일(클라우드 자리표시)은 읽으면 내려받기가 시작되므로 뺀다.
    public static List<List<string>> Find(IEnumerable<string> paths)
    {
        var bySize = new Dictionary<long, List<string>>();
        var ids = new HashSet<string>();
        foreach (var p in paths)
        {
            var fi = new FileInfo(p);
            if (!fi.Exists || fi.Length == 0) continue;
            if ((fi.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x00400000 /* RECALL_ON_DATA_ACCESS */)) != 0) continue;
            if (!ids.Add(FileId(p) ?? p.ToLowerInvariant())) continue;
            (bySize.TryGetValue(fi.Length, out var l) ? l : bySize[fi.Length] = []).Add(p);
        }
        var groups = new List<List<string>>();
        foreach (var same in bySize.Values.Where(v => v.Count > 1))
            foreach (var head in same.GroupBy(p => Hash(p, 64 * 1024) ?? Guid.NewGuid().ToString()).Where(g => g.Count() > 1))
                foreach (var full in head.GroupBy(p => Hash(p, null) ?? Guid.NewGuid().ToString()).Where(g => g.Count() > 1))
                    groups.Add([.. full.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)]);
        return [.. groups.OrderBy(g => g[0], StringComparer.OrdinalIgnoreCase)];
    }

    static string? Hash(string path, int? limit)
    {
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buf = new byte[1 << 16];
            long left = limit ?? long.MaxValue;
            int n;
            while (left > 0 && (n = f.Read(buf, 0, (int)Math.Min(buf.Length, left))) > 0) { sha.AppendData(buf, 0, n); left -= n; }
            return Convert.ToHexString(sha.GetHashAndReset());
        }
        catch { return null; }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct BY_HANDLE_FILE_INFORMATION
    {
        public uint Attributes; public long Created, Accessed, Written;
        public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);

    /// 드라이브 번호와 파일 번호. 하드 링크는 같은 값을 갖는다.
    static string? FileId(string path)
    {
        try
        {
            using var h = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return GetFileInformationByHandle(h, out var i) ? $"{i.VolumeSerial}-{i.IndexHigh}-{i.IndexLow}" : null;
        }
        catch { return null; }
    }
}
