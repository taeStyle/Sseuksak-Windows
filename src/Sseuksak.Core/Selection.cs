// 고른 항목. 분류 단위로 켜고 끄며, 중복은 원본을 남긴다.
namespace Sseuksak.Core;

public enum Check { All, Some, None }

public sealed class Selection
{
    public HashSet<string> Paths { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
    public ScanResult? Result { get; private set; }

    /// 새 검사 결과를 받으면 안전한 것만 미리 고른다.
    public void Reset(ScanResult r)
    {
        Result = r;
        Paths = new(r.Items.Where(i => Due.Preselected(i, r.Date)).Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
    }

    public IEnumerable<Item> Items(Category? c = null) =>
        Result?.Items.Where(i => Paths.Contains(i.Path) && i.Movable && (c is null || i.Kind.Category() == c)) ?? [];

    public long Bytes(Category? c = null) => Items(c).Sum(i => i.Size);

    /// 분류의 체크 상태는 합계에 들어가는 옮길 수 있는 항목으로 정한다.
    public Check State(Category c)
    {
        var movable = Result?.Of(c).Where(i => i.Movable && i.Counted).ToList() ?? [];
        var n = movable.Count(i => Paths.Contains(i.Path));
        return movable.Count == 0 || n == 0 ? Check.None : n == movable.Count ? Check.All : Check.Some;
    }

    public void Toggle(Category c)
    {
        var items = Result?.Of(c).ToList() ?? [];
        var paths = items.Where(i => i.Movable && i.Counted).Select(i => i.Path);
        if (State(c) == Check.All) Paths.ExceptWith(paths);
        else
        {
            Paths.UnionWith(paths);
            // 중복은 원본을 남긴다
            Paths.ExceptWith(items.Where(i => i.Kind == Kind.Duplicate && !i.Counted).Select(i => i.Path));
        }
    }

    public bool CanToggle(Item item) => Result != null && (Paths.Contains(item.Path) || Cleaner.CanSelect(item, Paths, Result));

    public void Toggle(Item item)
    {
        if (Paths.Contains(item.Path)) Paths.Remove(item.Path);
        else if (CanToggle(item)) Paths.Add(item.Path);
    }

    /// 제외 목록에 넣은 곳은 결과와 선택에서 바로 뺀다.
    public void Exclude(string path)
    {
        if (Result == null) return;
        Result.Items.RemoveAll(i => Safety.IsExcluded(i.Path, [path]));
        Paths.RemoveWhere(p => Safety.IsExcluded(p, [path]));
    }
}
