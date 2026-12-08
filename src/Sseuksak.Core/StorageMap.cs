// 용량 지도. 폴더마다 크기를 더하고, 크기에 비례하는 사각형으로 나눈다(맥 buildMap, squarify).
// 보기만 한다. 아무것도 옮기지 않는다. 바로가기(정션·심볼릭 링크)는 따라가지 않는다.
namespace Sseuksak.Core;

public sealed class MapNode(string path, bool isDirectory)
{
    public string Path { get; } = path;
    public bool IsDirectory { get; } = isDirectory;
    public long Size { get; set; }
    public Dictionary<string, MapNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// 이 단계에서 멈춰서 안쪽은 아직 나누지 않았다. 누르면 다시 훑는다.
    public bool Cut { get; set; }
    public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } n ? n : Path;
    public List<MapNode> Sorted => [.. Children.Values.OrderByDescending(c => c.Size)];
}

public readonly record struct Box(double X, double Y, double W, double H)
{
    public double Area => W * H;
}

public static class StorageMap
{
    static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true, ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// root 아래를 훑어 depth 단계까지 나눈다. 더 깊은 곳은 Cut 으로 표시하고 크기만 더한다.
    public static MapNode Build(string root, int depth = 3, CancellationToken ct = default)
    {
        var rootPath = Safety.Norm(root);
        var node = new MapNode(rootPath, true);
        if (!Directory.Exists(rootPath) || FileSizes.IsLink(rootPath)) return node;
        IEnumerable<FileInfo> files;
        try { files = new DirectoryInfo(rootPath).EnumerateFiles("*", Walk); } catch { return node; }
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            long s;
            try
            {
                // 아직 내려받지 않은 클라우드 파일은 디스크를 차지하지 않는다
                if ((f.Attributes & (FileAttributes.Offline | (FileAttributes)0x00400000)) != 0) continue;
                s = f.Length;
            }
            catch { continue; }
            if (s <= 0) continue;
            var full = f.FullName;
            if (!full.StartsWith(rootPath + "\\", StringComparison.OrdinalIgnoreCase)) continue;
            var comps = full[(rootPath.Length + 1)..].Split('\\');
            node.Size += s;
            var cur = node;
            var curPath = rootPath;
            for (int i = 0; i < Math.Min(depth, comps.Length); i++)
            {
                curPath += "\\" + comps[i];
                bool last = i == comps.Length - 1;
                if (!cur.Children.TryGetValue(comps[i], out var next))
                    cur.Children[comps[i]] = next = new MapNode(curPath, !last);
                next.Size += s;
                if (i == depth - 1 && !last) next.Cut = true;
                cur = next;
            }
        }
        return node;
    }

    /// 크기에 비례하는 사각형들로 나눈다(squarified treemap). 결과는 sizes 와 같은 순서.
    public static Box[] Squarify(IReadOnlyList<double> sizes, Box rect)
    {
        var outp = new Box[sizes.Count];
        double total = sizes.Where(s => s > 0).Sum();
        if (total <= 0 || rect.W <= 0 || rect.H <= 0) return outp;
        double scale = rect.Area / total;
        var order = Enumerable.Range(0, sizes.Count).Where(i => sizes[i] > 0).OrderByDescending(i => sizes[i]).ToList();
        var free = rect;
        var row = new List<int>();

        double Worst(List<int> r, double side)
        {
            if (r.Count == 0) return double.PositiveInfinity;
            var areas = r.Select(i => sizes[i] * scale).ToList();
            double s = areas.Sum(), mx = areas.Max(), mn = areas.Min();
            if (s <= 0 || mn <= 0) return double.PositiveInfinity;
            return Math.Max(side * side * mx / (s * s), s * s / (side * side * mn));
        }
        void Layout(List<int> r)
        {
            double area = r.Sum(i => sizes[i] * scale);
            if (free.W >= free.H)
            {
                double w = area / free.H, y = free.Y;
                foreach (var i in r) { double h = sizes[i] * scale / Math.Max(w, 1e-4); outp[i] = new Box(free.X, y, w, h); y += h; }
                free = new Box(free.X + w, free.Y, Math.Max(free.W - w, 0), free.H);
            }
            else
            {
                double h = area / free.W, x = free.X;
                foreach (var i in r) { double w = sizes[i] * scale / Math.Max(h, 1e-4); outp[i] = new Box(x, free.Y, w, h); x += w; }
                free = new Box(free.X, free.Y + h, free.W, Math.Max(free.H - h, 0));
            }
        }
        foreach (var i in order)
        {
            double side = Math.Min(free.W, free.H);
            if (row.Count == 0 || Worst([.. row, i], side) <= Worst(row, side)) row.Add(i);
            else { Layout(row); row = [i]; }
        }
        if (row.Count > 0) Layout(row);
        return outp;
    }
}
