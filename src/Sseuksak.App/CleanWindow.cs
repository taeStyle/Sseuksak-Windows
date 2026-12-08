// 청소 창(시안 s2). 왼쪽은 사이드바, 오른쪽은 요약 또는 분류 하나의 자세한 목록, 아래는 선택한 크기와 단추.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Sseuksak.Core;
using static Sseuksak.Core.L;

namespace Sseuksak.App;

sealed partial class CleanWindow : Window
{
    readonly AppModel model;
    /// null 이면 요약, 아니면 그 분류의 목록
    Category? page;
    /// 용량 지도를 보고 있는지
    bool mapPage;
    TextBlock? footerSize;
    Button? goButton;
    ScrollViewer? scroller;
    readonly Dictionary<Category, (CheckBox box, TextBlock size)> pageHeader = [];

    public CleanWindow(AppModel model)
    {
        this.model = model;
        Width = 1080; Height = 740; MinWidth = 880; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Ui.B("Bg");
        FontFamily = Ui.R<FontFamily>("Font");
        Icon = Ui.AppIcon(32).Source;
        model.Changed += OnChanged;
        Closed += (_, _) => model.Changed -= OnChanged;
        Render();
    }

    /// 휴지통 단추로 옮길 수 있는 분류
    static readonly Category[] Trashable = [.. Categories.Cleanup, Category.BigFiles, Category.Duplicates];

    void OnChanged() => Render(keepScroll: true);

    public void Render() => Render(false);

    void Render(bool keepScroll)
    {
        var offset = keepScroll ? scroller?.VerticalOffset ?? 0 : 0;
        Title = T("쓱싹", "Sseuksak");
        pageHeader.Clear();
        var grid = Ui.Columns((Sidebar(), new GridLength(270)), (Main(), Ui.Star));
        Content = grid;
        if (offset > 0 && scroller != null)
        {
            var s = scroller;
            Dispatcher.BeginInvoke(() => s.ScrollToVerticalOffset(offset), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    void Go(Category? c) { page = c; mapPage = false; Render(); }

    void GoMap()
    {
        page = null; mapPage = true; Render();
        if (model.MapTrail.Count == 0 && !model.Mapping) model.BuildMap();
    }

    // ---------- 사이드바 ----------

    UIElement Sidebar()
    {
        var r = model.Result;
        var sp = new StackPanel { Margin = new Thickness(18, 22, 18, 0) };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 20) };
        brand.Children.Add(new Border { CornerRadius = new CornerRadius(10), Child = Ui.AppIcon(38) });
        brand.Children.Add(Ui.Text(T("쓱싹", "Sseuksak"), 19, "Ink", FontWeights.Bold).With(new Thickness(12, 0, 0, 0)));
        sp.Children.Add(brand);

        sp.Children.Add(NavRow("", T("요약", "Summary"), r == null ? "" : Format.Size(r.All), page == null && !mapPage, () => Go(null), accent: true));
        sp.Children.Add(Ui.Text(T("정리", "Clean up"), 12.5, "Muted").With(new Thickness(12, 16, 0, 6)));
        foreach (var c in Categories.Cleanup)
            sp.Children.Add(NavRow(Ui.Glyph(c), c.Name(), r == null ? "" : Format.Size(r.Total(c)), page == c && !mapPage, () => Go(c)));
        sp.Children.Add(Ui.Text(T("직접 골라요", "You pick"), 12.5, "Muted").With(new Thickness(12, 16, 0, 6)));
        foreach (var c in Categories.Picks)
        {
            var value = r == null ? "" : c == Category.Apps ? T($"{r.UnusedApps.Count}개", $"{r.UnusedApps.Count}") : Format.Size(r.Total(c));
            sp.Children.Add(NavRow(Ui.Glyph(c), c == Category.Apps ? T("앱 지우기", "Uninstall apps") : c.Name(), value, page == c && !mapPage, () => Go(c)));
        }
        sp.Children.Add(Ui.Text(T("살펴보기", "Explore"), 12.5, "Muted").With(new Thickness(12, 16, 0, 6)));
        sp.Children.Add(NavRow("", T("용량 지도", "Storage map"), "", mapPage, GoMap));

        // 지금까지 확보한 공간
        var saved = new StackPanel();
        saved.Children.Add(Ui.Text(T("지금까지 쓱싹으로 확보한 공간", "Freed with Sseuksak so far"), 12.5, "Sub"));
        saved.Children.Add(Ui.BigSize(model.Settings.ReclaimedTotal, 28).With(new Thickness(0, 6, 0, 10)));
        saved.Children.Add(new Border { Height = 5, CornerRadius = new CornerRadius(3), Background = Ui.B("Brand"), Width = 160, HorizontalAlignment = HorizontalAlignment.Left });
        var savedCard = Ui.Card(saved, 14, new Thickness(18, 16, 18, 18));
        savedCard.Margin = new Thickness(18, 0, 18, 20);

        var dock = new DockPanel { Background = Ui.B("Side") };
        DockPanel.SetDock(savedCard, Dock.Bottom);
        dock.Children.Add(savedCard);
        dock.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        return new Border { BorderBrush = Ui.B("Line"), BorderThickness = new Thickness(0, 0, 1, 0), Child = dock };
    }

    static Button NavRow(string glyph, string label, string value, bool selected, Action go, bool accent = false)
    {
        var content = Ui.Columns(
            (Ui.Icon(glyph, 16, selected || accent ? "TealText" : "Sub").With(new Thickness(0, 0, 12, 0)), Ui.Auto),
            (Ui.Text(label, 14.5, "Ink", selected ? FontWeights.SemiBold : FontWeights.Normal), Ui.Star),
            (Ui.Text(value, 13, accent ? "TealText" : "Muted", accent ? FontWeights.SemiBold : FontWeights.Normal), Ui.Auto));
        var b = Ui.Button(content, "Row", go);
        b.Padding = new Thickness(12, 10, 12, 10);
        if (selected)
        {
            b.Background = Ui.B("Card");
            b.Tag = "selected";
            b.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = 0.06 };
        }
        return b;
    }

    // ---------- 오른쪽 ----------

    UIElement Main()
    {
        UIElement body = mapPage ? MapPage() : page switch { Category.Apps => AppsPage(), Category.Duplicates => DupPage(), { } c => Detail(c), null => Summary() };
        scroller = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(40, 30, 40, 30) };
        UIElement? footer = mapPage ? null : page == Category.Apps ? AppsFooter() : Footer();
        var dock = new DockPanel();
        if (footer != null) { DockPanel.SetDock(footer, Dock.Bottom); dock.Children.Add(footer); }
        dock.Children.Add(scroller);
        return dock;
    }

    UIElement Summary()
    {
        var r = model.Result;
        var sp = new StackPanel();
        var d = model.Disk;
        int pct = d.Total > 0 ? (int)Math.Round(100.0 * d.Free / d.Total) : 0;
        var reasons = model.Reasons;

        var head = new StackPanel();
        if (r != null) head.Children.Add(Ui.Badge(reasons.Count > 0).With(new Thickness(0, 0, 0, 12)));
        string title = r == null
            ? (model.Scanning ? T("검사하고 있어요…", "Scanning…") : T("아직 검사하지 않았어요", "Not scanned yet"))
            : model.Settings.LastClean != null && reasons.Count > 0
                ? T($"지난 청소 후 {Format.Size(r.All)}가 쌓였어요", $"{Format.Size(r.All)} has piled up since your last cleanup")
                : T($"정리할 수 있는 공간이 {Format.Size(r.All)} 있어요", $"You can free up {Format.Size(r.All)}");
        head.Children.Add(Ui.Text(title, 28, "Ink", FontWeights.Bold, TextWrapping.Wrap));
        var free = reasons.Contains(DueReason.LowDisk) ? T($"남은 공간이 {pct}%까지 줄었어요.", $"Free space is down to {pct}%.") : T($"남은 공간은 {pct}%예요.", $"{pct}% of your disk is free.");
        head.Children.Add(Ui.Text(free + " " + T("안전한 항목은 미리 골라 두었고, 직접 확인해야 하는 것은 고른 뒤에만 정리해요.",
                                                 "Safe items are already selected; anything that needs a look is only cleaned after you pick it."),
                                  14.5, "Sub", null, TextWrapping.Wrap).With(new Thickness(0, 10, 0, 0)));
        if (model.Scanning) head.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 14, 40, 0), Foreground = Ui.B("Teal"), Background = Ui.Hex("#E2E8F0"), BorderThickness = new Thickness(0) });
        sp.Children.Add(Ui.Columns((head, Ui.Star), (Ring(), Ui.Auto)).With(new Thickness(0, 0, 0, 24)));

        if (model.LastReport is { } rep) sp.Children.Add(ReportBanner(rep));
        if (model.Cleaning) sp.Children.Add(Banner("", T("휴지통으로 옮기고 있어요…", "Moving to the Recycle Bin…"), "", "GreenSoft", "GreenText"));

        // 분류 카드
        var cards = new UniformGrid2(2, 14);
        foreach (var c in Categories.Cleanup) cards.Add(CategoryCard(c));
        sp.Children.Add(cards.Panel);

        // 저장소 센스 안내
        var tip = new StackPanel();
        tip.Children.Add(Ui.Text(T("Windows 업데이트 찌꺼기와 시스템 임시 파일은 관리자 권한이 필요해서 쓱싹이 건드리지 않아요.",
                                   "Windows Update leftovers and system temp files need administrator rights, so Sseuksak leaves them alone."), 13.5, "Ink", FontWeights.SemiBold, TextWrapping.Wrap));
        tip.Children.Add(Ui.Text(T("Windows 기본 기능인 ‘저장소 센스’에서 정리할 수 있어요.", "Windows’ built-in Storage Sense can clean them."), 13, "Sub", null, TextWrapping.Wrap).With(new Thickness(0, 3, 0, 0)));
        var tipRow = Ui.Columns(
            (new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = Ui.Hex("#EEF2F6"), Child = Ui.Icon("", 17) }.With(new Thickness(0, 0, 14, 0)), Ui.Auto),
            (tip, Ui.Star),
            (Ui.Button(Ui.IconLabel("", T("저장소 센스 열기  ›", "Open Storage Sense  ›"), 13, "TealText"), "Link", () => Ui.Open("ms-settings:storagesense")).With(new Thickness(16, 0, 0, 0)), Ui.Auto));
        sp.Children.Add(Ui.Card(tipRow, 16, new Thickness(18, 14, 20, 14)).With(new Thickness(0, 14, 0, 0)));
        return sp;
    }

    /// 분류 카드: 체크, 아이콘, 이름과 설명, 크기, 화살표. 누르면 자세한 목록으로.
    UIElement CategoryCard(Category c)
    {
        var r = model.Result;
        var sel = model.Selection;
        var items = r?.Of(c).ToList() ?? [];
        long total = r?.Total(c) ?? 0, chosen = sel.Bytes(c);
        var state = sel.State(c);
        var movable = items.Any(i => i.Movable && i.Counted);

        var box = new CheckBox { Style = Ui.R<Style>("Check"), IsThreeState = false, IsEnabled = movable && !model.Cleaning, VerticalAlignment = VerticalAlignment.Center };
        box.IsChecked = state switch { Check.All => true, Check.Some => null, _ => false };
        box.Click += (_, _) => { sel.Toggle(c); Render(true); };

        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0) };
        // 이름이 길면 이름 쪽을 줄이고 "직접 골라요" 표시는 늘 보이게
        var nameRow = new DockPanel { LastChildFill = false };
        if (c.UserPicks())
        {
            var pill = Ui.Pill(T("직접 골라요", "You pick"), "OrangeSoft", "OrangeText");
            DockPanel.SetDock(pill, Dock.Right);
            nameRow.Children.Add(pill);
            nameRow.LastChildFill = true;
        }
        nameRow.Children.Add(Ui.Text(c.Name(), 15.5, "Ink", FontWeights.SemiBold));
        names.Children.Add(nameRow);
        names.Children.Add(Ui.Text(Subline(c, items), 12.5, "Sub").With(new Thickness(0, 3, 0, 0)));

        var sizes = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        var shown = state == Check.Some ? chosen : total;
        sizes.Children.Add(Ui.Text(r == null ? "—" : Format.Size(shown), 17, "Ink", FontWeights.Bold).With(h: HorizontalAlignment.Right));
        string caption = r == null ? "" : total == 0 ? T("없어요", "None")
            : state == Check.Some ? T($"{Format.Size(total)} 중", $"of {Format.Size(total)}")
            : c.UserPicks() ? T("확인 필요", "Review") : T("안전", "Safe");
        sizes.Children.Add(Ui.Text(caption, 12, "Muted").With(h: HorizontalAlignment.Right));

        var row = Ui.Columns((box, Ui.Auto), (Ui.Tile(c).With(new Thickness(14, 0, 0, 0)), Ui.Auto), (names, Ui.Star), (sizes, Ui.Auto),
                             (Ui.Icon("", 12, "Muted").With(new Thickness(14, 0, 0, 0)), Ui.Auto));
        var btn = Ui.Button(row, "Row", () => Go(c));
        btn.Padding = new Thickness(18, 16, 16, 16);
        btn.Background = Ui.B("Card");
        btn.BorderThickness = new Thickness(1.5);
        btn.BorderBrush = state == Check.None ? Ui.Hex("#00FFFFFF") : Ui.B("TealSoft");
        return btn;
    }

    static string Subline(Category c, List<Item> items)
    {
        int n = items.Count(i => i.Movable);
        return c switch
        {
            Category.Installers when n > 0 => T($"다 쓴 .exe · .msi {n}개", $"{n} leftover .exe · .msi"),
            Category.IPhone when n > 0 => T($"기기 백업 {n}개", $"{n} device backups"),
            _ => c.Detail(),
        };
    }

    /// 선택한 크기 / 전체 크기 링. 분류마다 색을 나눠 그린다.
    UIElement Ring()
    {
        var r = model.Result;
        const double size = 170, thick = 16;
        var g = new Grid { Width = size, Height = size, Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        g.Children.Add(new Ellipse { Stroke = Ui.Hex("#E2E8F0"), StrokeThickness = thick, Margin = new Thickness(thick / 2) });
        double total = Math.Max(r?.All ?? 0, 1), start = 0;
        foreach (var c in Trashable)
        {
            var part = model.Selection.Bytes(c) / total;
            if (part <= 0.0005) continue;
            g.Children.Add(Arc(size, thick, start, Math.Min(part, 0.9999), Ui.Hex(Ui.RingColor(c))));
            start += part;
        }
        var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        mid.Children.Add(Ui.Text(T("선택한 항목", "Selected"), 12, "Sub").With(h: HorizontalAlignment.Center));
        mid.Children.Add(Ui.Text(Format.Size(model.Selection.Bytes()), 26, "Ink", FontWeights.Bold).With(h: HorizontalAlignment.Center));
        mid.Children.Add(Ui.Text("/ " + Format.Size(r?.All ?? 0), 12, "Sub").With(h: HorizontalAlignment.Center));
        g.Children.Add(mid);
        return g;
    }

    static Path Arc(double size, double thick, double from, double part, Brush brush)
    {
        double rad = (size - thick) / 2, cx = size / 2, cy = size / 2;
        Point P(double f) => new(cx + rad * Math.Sin(f * 2 * Math.PI), cy - rad * Math.Cos(f * 2 * Math.PI));
        var fig = new PathFigure { StartPoint = P(from), IsClosed = false };
        fig.Segments.Add(new ArcSegment(P(from + part), new Size(rad, rad), 0, part > 0.5, SweepDirection.Clockwise, true));
        return new Path { Data = new PathGeometry([fig]), Stroke = brush, StrokeThickness = thick, StrokeStartLineCap = PenLineCap.Flat, StrokeEndLineCap = PenLineCap.Flat };
    }

    UIElement ReportBanner(CleanReport rep)
    {
        var title = rep.Count > 0
            ? T($"{Format.Size(rep.Moved)}를 휴지통으로 옮겼어요", $"Moved {Format.Size(rep.Moved)} to the Recycle Bin")
            : T("휴지통으로 옮긴 것이 없어요", "Nothing was moved");
        var lines = rep.SkipLines();
        var detail = string.Join(" · ", lines);
        if (rep.Count > 0) detail = (detail.Length > 0 ? detail + " · " : "") + T("휴지통에서 언제든 되돌릴 수 있어요.", "You can restore anything from the Recycle Bin.");
        var b = Banner(rep.Count > 0 ? "" : "", title, detail, lines.Count > 0 && rep.Count == 0 ? "OrangeSoft" : "GreenSoft", lines.Count > 0 && rep.Count == 0 ? "OrangeText" : "GreenText",
                       (T("휴지통 열기", "Open Recycle Bin"), () => Ui.Open("shell:RecycleBinFolder")));
        return b;
    }

    static UIElement Banner(string glyph, string title, string detail, string bg, string fg, (string, Action)? link = null)
    {
        var text = new StackPanel();
        text.Children.Add(Ui.Text(title, 14.5, fg, FontWeights.SemiBold, TextWrapping.Wrap));
        if (detail.Length > 0) text.Children.Add(Ui.Text(detail, 13, fg, null, TextWrapping.Wrap).With(new Thickness(0, 3, 0, 0)));
        UIElement right = link is { } l ? Ui.Button(Ui.Text(l.Item1 + "  ›", 13, fg, FontWeights.SemiBold), "Link", l.Item2).With(new Thickness(14, 0, 0, 0)) : new Border();
        var row = Ui.Columns((Ui.Icon(glyph, 18, fg).With(new Thickness(0, 0, 14, 0)), Ui.Auto), (text, Ui.Star), (right, Ui.Auto));
        return new Border { Background = Ui.B(bg), CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 14, 20, 14), Margin = new Thickness(0, 0, 0, 16), Child = row };
    }

    // ---------- 분류 하나의 목록 ----------

    UIElement Detail(Category c)
    {
        var r = model.Result;
        var sel = model.Selection;
        var sp = new StackPanel();
        sp.Children.Add(Ui.Button(Ui.Text("‹  " + T("요약", "Summary"), 13.5, "TealText", FontWeights.SemiBold), "Link", () => Go(null)).With(new Thickness(0, 0, 0, 14), HorizontalAlignment.Left));

        var box = new CheckBox { Style = Ui.R<Style>("Check"), IsEnabled = !model.Cleaning && (r?.Of(c).Any(i => i.Movable) ?? false) };
        box.IsChecked = sel.State(c) switch { Check.All => true, Check.Some => null, _ => false };
        box.Click += (_, _) => { sel.Toggle(c); Render(true); };
        var titles = new StackPanel { Margin = new Thickness(16, 0, 0, 0) };
        titles.Children.Add(Ui.Text(c.Name(), 26, "Ink", FontWeights.Bold));
        titles.Children.Add(Ui.Text(c.Detail(), 14, "Sub"));
        var sizeText = Ui.Text(Format.Size(sel.Bytes(c)) + " / " + Format.Size(r?.Total(c) ?? 0), 15, "Ink", FontWeights.SemiBold);
        pageHeader[c] = (box, sizeText);
        sp.Children.Add(Ui.Columns((box, Ui.Auto), (Ui.Tile(c, 52).With(new Thickness(16, 0, 0, 0)), Ui.Auto), (titles, Ui.Star), (sizeText, Ui.Auto)).With(new Thickness(0, 0, 0, 18)));

        string? note = c switch
        {
            Category.System => T("브라우저 캐시는 그 브라우저가 켜져 있으면 건너뛰어요(창을 닫아도 시작 부스트로 뒤에서 돌면 마찬가지예요). 휴지통은 크기만 세고, 비우기는 직접 해 주세요.",
                                 "Browser caches are skipped while that browser is running, even in the background (Startup boost). The Recycle Bin is only counted — empty it yourself."),
            Category.Dev => T("지워도 다음에 필요할 때 다시 내려받아요. 처음 빌드가 조금 느려질 수 있어요.", "They are downloaded again when needed. Your next build may be a little slower."),
            Category.Installers => T("다운로드 폴더 바로 아래의 설치 파일이에요. 2주가 지난 것만 미리 골라 두었어요.", "Installers directly in Downloads. Only ones older than two weeks are preselected."),
            Category.IPhone => T("백업을 옮기면 그 기기를 이 백업으로 되돌릴 수 없어요. 직접 확인하고 골라 주세요.", "Without a backup you can’t restore that device from it. Check before you pick."),
            _ => null,
        };
        if (note != null) sp.Children.Add(Ui.Text(note, 13, "Sub", null, TextWrapping.Wrap).With(new Thickness(0, 0, 0, 14)));

        var items = r?.Of(c).ToList() ?? [];
        if (items.Count == 0)
        {
            sp.Children.Add(Ui.Card(Ui.Text(r == null ? T("아직 검사하지 않았어요", "Not scanned yet") : T("찾은 것이 없어요. 깨끗해요!", "Nothing found. All clean!"), 14, "Sub"), 14));
            return sp;
        }
        var list = new StackPanel();
        foreach (var item in items) list.Children.Add(ItemRow(item, c));
        sp.Children.Add(Ui.Card(list, 14, new Thickness(8)));
        return sp;
    }

    UIElement ItemRow(Item item, Category c)
    {
        var sel = model.Selection;
        UIElement lead;
        if (item.Movable)
        {
            var box = new CheckBox { Style = Ui.R<Style>("Check"), IsChecked = sel.Paths.Contains(item.Path), IsEnabled = !model.Cleaning && sel.CanToggle(item), VerticalAlignment = VerticalAlignment.Center };
            box.Click += (_, _) => { sel.Toggle(item); box.IsChecked = sel.Paths.Contains(item.Path); RefreshTotals(c); };
            lead = box;
        }
        else lead = new Border { Width = 22 };

        var text = new StackPanel { Margin = new Thickness(14, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Text(item.Name, 14, "Ink", FontWeights.SemiBold));
        var sub = item.Info ?? (item.Kind == Kind.Temp || item.Kind == Kind.ErrorReport || item.Kind == Kind.CrashDump ? item.Kind.Name() : null);
        var where = item.Movable ? item.Path : "";
        text.Children.Add(Ui.Text(string.Join("  ·  ", new[] { sub, where }.Where(s => !string.IsNullOrEmpty(s))), 12, "Muted").Also(t => t.ToolTip = item.Path));

        var links = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (item.Movable)
        {
            links.Children.Add(Ui.Button(Ui.Text(T("보기", "Show"), 12.5, "TealText"), "Link", () => Ui.Reveal(item.Path)).With(new Thickness(0, 0, 12, 0)));
            links.Children.Add(Ui.Button(Ui.Text(T("제외", "Exclude"), 12.5, "Sub"), "Link", () =>
            {
                var ok = MessageBox.Show(this, T($"“{item.Name}” 을(를) 제외 목록에 넣을까요?\n앞으로 찾지도, 옮기지도 않아요. 설정에서 다시 뺄 수 있어요.",
                                                  $"Add “{item.Name}” to the exclusion list?\nIt won’t be scanned or moved. You can remove it in Settings."),
                                         T("쓱싹", "Sseuksak"), MessageBoxButton.OKCancel, MessageBoxImage.Question);
                if (ok == MessageBoxResult.OK) model.Exclude(item.Path);
            }).With(new Thickness(0, 0, 16, 0)));
        }
        else if (item.Kind == Kind.RecycleBin)
            links.Children.Add(Ui.Button(Ui.Text(T("휴지통 열기", "Open Recycle Bin"), 12.5, "TealText"), "Link", () => Ui.Open("shell:RecycleBinFolder")).With(new Thickness(0, 0, 16, 0)));

        var row = Ui.Columns((lead, Ui.Auto), (text, Ui.Star), (links, Ui.Auto), (Ui.Text(Format.Size(item.Size), 14, "Ink", FontWeights.SemiBold).With(new Thickness(0, 0, 6, 0)), Ui.Auto));
        return new Border { Padding = new Thickness(12, 10, 12, 10), BorderBrush = Ui.B("Line"), BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
    }

    /// 목록에서 하나를 켜고 끌 때는 창을 다시 그리지 않고 숫자만 바꾼다.
    void RefreshTotals(Category c)
    {
        var sel = model.Selection;
        if (pageHeader.TryGetValue(c, out var h))
        {
            h.box.IsChecked = sel.State(c) switch { Check.All => true, Check.Some => null, _ => false };
            h.size.Text = Format.Size(sel.Bytes(c)) + " / " + Format.Size(model.Result?.Total(c) ?? 0);
        }
        if (footerSize != null) footerSize.Text = Format.Size(sel.Bytes());
        if (goButton != null) goButton.IsEnabled = !model.Scanning && !model.Cleaning && sel.Bytes() > 0;
    }

    // ---------- 아래 ----------

    UIElement Footer()
    {
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var line = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        line.Inlines.Add(new System.Windows.Documents.Run(T("선택한 항목  ", "Selected  ")) { FontSize = 15, Foreground = Ui.B("Sub") });
        footerSize = new TextBlock { Text = Format.Size(model.Selection.Bytes()), FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Ui.B("Ink") };
        line.Inlines.Add(new System.Windows.Documents.InlineUIContainer(footerSize) { BaselineAlignment = BaselineAlignment.Center });
        left.Children.Add(line);
        var safe = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        safe.Children.Add(Ui.Icon("", 12, "Muted"));
        safe.Children.Add(Ui.Text(T("모두 휴지통으로 옮겨서, 언제든 되돌릴 수 있어요", "Everything goes to the Recycle Bin, so you can always restore it"), 12.5, "Muted").With(new Thickness(6, 0, 0, 0)));
        left.Children.Add(safe);

        var busy = model.Scanning || model.Cleaning;
        var rescan = Ui.Button(Ui.IconLabel("", model.Scanning ? T("검사 중…", "Scanning…") : T("다시 검사", "Scan again"), 14), "Secondary", () => model.Scan());
        rescan.IsEnabled = !busy;
        var go = Ui.Button(Ui.IconLabel("✦", T("휴지통으로 옮기기", "Move to Recycle Bin"), 15, "Card"), "Primary", Confirm);
        go.IsEnabled = !busy && model.Selection.Bytes() > 0;
        go.Margin = new Thickness(12, 0, 0, 0);
        goButton = go;

        var row = Ui.Columns((left, Ui.Star), (rescan, Ui.Auto), (go, Ui.Auto));
        return new Border { Background = Ui.Hex("#FBFCFD"), BorderBrush = Ui.B("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(40, 16, 32, 16), Child = row };
    }

    /// 옮기기 전에 무엇을 옮길지 보여 주고 묻는다.
    void Confirm()
    {
        var items = model.ToMove;
        if (items.Count == 0) return;
        var lines = Trashable.Select(c => (c, list: items.Where(i => i.Kind.Category() == c).ToList()))
                                      .Where(x => x.list.Count > 0)
                                      .Select(x => $"•  {x.c.Name()}  —  {T($"{x.list.Count}개", $"{x.list.Count} items")}, {Format.Size(x.list.Sum(i => i.Size))}");
        var (browsers, background) = model.RunningBrowsers(items);
        var msg = T($"{Format.Size(items.Sum(i => i.Size))}를 휴지통으로 옮길까요?", $"Move {Format.Size(items.Sum(i => i.Size))} to the Recycle Bin?") + "\n\n" + string.Join("\n", lines) + "\n\n"
                + T("영구 삭제하지 않아요. 휴지통에서 언제든 되돌릴 수 있어요.\n사용 중인 파일과 휴지통에 들어가지 않는 것은 건너뛰어요.",
                    "Nothing is permanently deleted. You can restore everything from the Recycle Bin.\nFiles in use and anything too big for the Recycle Bin are skipped.");
        if (browsers.Count > 0)
            msg += "\n\n" + T($"{string.Join(", ", browsers)} 이(가) 켜져 있어서 그 캐시는 건너뛰어요. 브라우저를 닫으면 함께 정리할 수 있어요.",
                              $"{string.Join(", ", browsers)} is open, so its cache will be skipped. Close it to include the cache.");
        if (background.Count > 0)
            msg += "\n\n" + CleanReport.BackgroundLine(background, before: true);
        var ok = MessageBox.Show(this, msg, T("휴지통으로 옮기기", "Move to Recycle Bin"), MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        if (ok != MessageBoxResult.OK) return;
        page = null;
        model.CleanSelected(new WindowInteropHelper(this).Handle);
    }
}

/// 열 수가 정해진 격자. 줄 사이 간격을 둔다.
sealed class UniformGrid2(int columns, double gap)
{
    public Grid Panel { get; } = new Grid().Also(g => { for (int i = 0; i < columns; i++) g.ColumnDefinitions.Add(new ColumnDefinition()); });
    int n;
    public void Add(UIElement el)
    {
        int row = n / columns, col = n % columns;
        if (col == 0) Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (el is FrameworkElement fe) fe.Margin = new Thickness(col == 0 ? 0 : gap / 2, row == 0 ? 0 : gap, col == columns - 1 ? 0 : gap / 2, 0);
        Grid.SetRow(el, row); Grid.SetColumn(el, col);
        Panel.Children.Add(el);
        n++;
    }
}
