// 2단계 화면: 앱 지우기(시안 s3), 중복 파일, 용량 지도.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sseuksak.Core;
using static Sseuksak.Core.L;

namespace Sseuksak.App;

sealed partial class CleanWindow
{
    // ---------- 앱 지우기 ----------

    bool appsUnusedOnly = true, appsBySize = true;
    string appSearch = "";
    readonly HashSet<string> expanded = new(StringComparer.OrdinalIgnoreCase);
    StackPanel? appRows;
    TextBlock? appFooterText;
    Button? appGoButton;

    UIElement AppsPage()
    {
        var r = model.Result;
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(T("앱 지우기", "Uninstall apps"), 28, "Ink", FontWeights.Bold));
        sp.Children.Add(Ui.Text(T("앱의 제거 프로그램을 실행하고, 앱이 남긴 설정·캐시 폴더까지 찾아 휴지통으로 옮겨요.",
                                  "Runs each app’s own uninstaller, then moves the settings and cache folders it left behind to the Recycle Bin."),
                                14.5, "Sub", null, TextWrapping.Wrap).With(new Thickness(0, 6, 0, 18)));

        if (model.LastRemoval is { } rep) sp.Children.Add(RemovalBanner(rep));
        if (model.Removing)
            sp.Children.Add(Banner("", T($"{model.RemovingName} 제거 프로그램을 기다리고 있어요…", $"Waiting for the {model.RemovingName} uninstaller…"),
                                   T("제거 프로그램 창에서 진행해 주세요. 관리자 확인 창이 뜨면 직접 눌러 주세요.", "Follow the uninstaller’s window. If Windows asks for permission, answer it yourself."),
                                   "OrangeSoft", "OrangeText", (T("그만 기다리기", "Stop waiting"), model.StopWaiting)));

        var apps = r?.Apps ?? [];
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 14), LastChildFill = false };
        bar.Children.Add(Chip(T($"180일 넘게 안 씀 · {r?.UnusedApps.Count ?? 0}", $"Unused 180+ days · {r?.UnusedApps.Count ?? 0}"), appsUnusedOnly, () => { appsUnusedOnly = true; Render(true); }));
        bar.Children.Add(Chip(T($"모든 앱 · {apps.Count}", $"All apps · {apps.Count}"), !appsUnusedOnly, () => { appsUnusedOnly = false; Render(true); }));
        bar.Children.Add(Chip(appsBySize ? T("큰 앱 순", "Largest first") : T("오래된 순", "Oldest first"), false, () => { appsBySize = !appsBySize; Render(true); }));
        var search = new TextBox { Text = appSearch, Width = 220, Padding = new Thickness(10, 7, 10, 7), FontSize = 13.5, BorderBrush = Ui.B("Line"), VerticalContentAlignment = VerticalAlignment.Center };
        var hint = Ui.Text(T("앱 이름으로 찾기", "Search apps"), 13.5, "Muted").Also(h => { h.IsHitTestVisible = false; h.Margin = new Thickness(12, 0, 0, 0); h.Visibility = appSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed; });
        search.TextChanged += (_, _) => { appSearch = search.Text; hint.Visibility = appSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed; FillAppRows(); };
        var searchBox = new Grid { VerticalAlignment = VerticalAlignment.Center };
        searchBox.Children.Add(search); searchBox.Children.Add(hint);
        DockPanel.SetDock(searchBox, Dock.Right);
        bar.Children.Add(searchBox);
        sp.Children.Add(bar);

        if (r == null)
        {
            sp.Children.Add(Ui.Card(Ui.Text(model.Scanning ? T("검사하고 있어요…", "Scanning…") : T("아직 검사하지 않았어요", "Not scanned yet"), 14, "Sub"), 14));
            return sp;
        }
        var table = new StackPanel();
        table.Children.Add(new Border
        {
            Padding = new Thickness(16, 12, 16, 10), BorderBrush = Ui.B("Line"), BorderThickness = new Thickness(0, 0, 0, 1),
            Child = AppColumns(new Border(), Ui.Text(T("앱", "App"), 12.5, "Muted"), Ui.Text(T("마지막 사용", "Last used"), 12.5, "Muted"),
                               Ui.Text(T("앱 크기", "App size"), 12.5, "Muted").With(h: HorizontalAlignment.Right),
                               Ui.Text(T("남은 파일", "Leftovers"), 12.5, "Muted").With(h: HorizontalAlignment.Right), new Border()),
        });
        appRows = new StackPanel();
        table.Children.Add(appRows);
        FillAppRows();
        sp.Children.Add(Ui.Card(table, 16, new Thickness(0, 4, 0, 4)));
        sp.Children.Add(Ui.Text(T("Microsoft Store 앱과 Windows 구성 요소, 다른 앱이 쓰는 런타임(Visual C++, .NET)은 목록에 넣지 않았어요.",
                                  "Microsoft Store apps, Windows components and shared runtimes (Visual C++, .NET) are not listed."),
                                12.5, "Muted", null, TextWrapping.Wrap).With(new Thickness(4, 12, 0, 0)));
        return sp;
    }

    void FillAppRows()
    {
        if (appRows == null || model.Result is not { } r) return;
        IEnumerable<Item> apps = r.Apps;
        if (appsUnusedOnly) apps = apps.Where(a => a.Counted);
        if (appSearch.Trim().Length > 0) apps = apps.Where(a => a.Name.Contains(appSearch.Trim(), StringComparison.OrdinalIgnoreCase) || (a.Info ?? "").Contains(appSearch.Trim(), StringComparison.OrdinalIgnoreCase));
        apps = appsBySize ? apps.OrderByDescending(a => a.Size + r.LeftoverSize(a)) : apps.OrderBy(a => a.LastUsed ?? DateTime.MaxValue);
        appRows.Children.Clear();
        var list = apps.ToList();
        if (list.Count == 0)
            appRows.Children.Add(Ui.Text(appsUnusedOnly && appSearch.Length == 0 ? T("180일 넘게 안 쓴 앱이 없어요.", "No apps unused for 180 days.") : T("찾는 앱이 없어요.", "No matching apps."), 14, "Sub").With(new Thickness(20, 18, 20, 18)));
        foreach (var a in list) appRows.Children.Add(AppRow(a, r));
    }

    static Grid AppColumns(UIElement box, UIElement name, UIElement used, UIElement size, UIElement left, UIElement chevron) =>
        Ui.Columns((box, new GridLength(40)), (name, Ui.Star), (used, new GridLength(130)), (size, new GridLength(100)), (left, new GridLength(110)), (chevron, new GridLength(36)));

    UIElement AppRow(Item app, ScanResult r)
    {
        var picked = model.AppPicks.Contains(app.Path);
        var leftovers = r.LeftoversOf(app);
        var box = new CheckBox { Style = Ui.R<Style>("Check"), IsChecked = picked, IsEnabled = !model.Removing, VerticalAlignment = VerticalAlignment.Center };
        box.Click += (_, _) =>
        {
            if (!model.AppPicks.Remove(app.Path)) { model.AppPicks.Add(app.Path); if (leftovers.Count > 0) expanded.Add(app.Path); }
            Render(true);
        };
        var names = new StackPanel { Margin = new Thickness(14, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(Ui.Text(app.Name, 14.5, "Ink", FontWeights.SemiBold));
        if (!string.IsNullOrEmpty(app.Info)) names.Children.Add(Ui.Text(app.Info!, 12.5, "Sub"));
        var name = Ui.Columns((AppIconTile(app), Ui.Auto), (names, Ui.Star));
        var used = Ui.Text(Format.Ago(app.LastUsed, r.Date), 14, app.Counted ? "OrangeText" : "Sub", app.Counted ? FontWeights.SemiBold : FontWeights.Normal);
        var leftSize = r.LeftoverSize(app);
        var isOpen = expanded.Contains(app.Path) && leftovers.Count > 0;
        UIElement chevron = leftovers.Count == 0 ? new Border()
            : Ui.Button(Ui.Icon(isOpen ? "" : "", 11, "Muted"), "Link", () => { if (!expanded.Remove(app.Path)) expanded.Add(app.Path); Render(true); }).With(h: HorizontalAlignment.Right);
        var row = AppColumns(box, name, used, Ui.Text(Format.Size(app.Size), 14, "Ink").With(h: HorizontalAlignment.Right),
                             Ui.Text(leftovers.Count == 0 ? "—" : Format.Size(leftSize), 14, "Ink", leftSize >= 1_000_000_000 ? FontWeights.SemiBold : FontWeights.Normal).With(h: HorizontalAlignment.Right), chevron);

        var sp = new StackPanel();
        sp.Children.Add(row);
        if (isOpen)
        {
            var pickedLeft = model.PickedLeftovers(app).ToList();
            var inner = new StackPanel { Margin = new Thickness(54, 12, 0, 0) };
            inner.Children.Add(Ui.Text(T($"함께 옮길 남은 파일 {pickedLeft.Count}개 · {Format.Size(pickedLeft.Sum(l => l.Size))}", $"Leftovers to move: {pickedLeft.Count} · {Format.Size(pickedLeft.Sum(l => l.Size))}"), 12.5, "Sub").With(new Thickness(0, 0, 0, 6)));
            foreach (var l in leftovers)
            {
                var lb = new CheckBox { Style = Ui.R<Style>("Check"), IsChecked = !model.LeftoverSkips.Contains(l.Path), IsEnabled = !model.Removing, VerticalAlignment = VerticalAlignment.Center };
                lb.Click += (_, _) => { if (!model.LeftoverSkips.Remove(l.Path)) model.LeftoverSkips.Add(l.Path); Render(true); };
                var path = Ui.Text(@"~\" + (l.Title ?? l.Path), 13, "Ink").Also(t => { t.FontFamily = new FontFamily("Cascadia Mono, Consolas"); t.ToolTip = l.Path; });
                var lr = Ui.Columns((lb, Ui.Auto), (path.With(new Thickness(12, 0, 8, 0)), Ui.Star),
                                    (Ui.Button(Ui.Text(T("보기", "Show"), 12.5, "TealText"), "Link", () => Ui.Open(l.Path)).With(new Thickness(0, 0, 14, 0)), Ui.Auto),
                                    (Ui.Text(Format.Size(l.Size), 13, "Ink", FontWeights.SemiBold), Ui.Auto));
                inner.Children.Add(new Border { Background = Ui.B("Card"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 14, 8), Margin = new Thickness(0, 0, 0, 6), Child = lr });
            }
            inner.Children.Add(Ui.Text(T("앱 제거가 끝난 것을 확인한 뒤에만 옮겨요. 앱이 남아 있으면 그대로 둬요.", "Moved only after the app is confirmed removed. If the app is still installed, they stay."), 12, "Muted").With(new Thickness(0, 2, 0, 0)));
            sp.Children.Add(inner);
        }
        return new Border
        {
            Padding = new Thickness(16, 12, 16, 12), BorderBrush = Ui.B("Line"), BorderThickness = new Thickness(0, 0, 0, 1),
            Background = picked ? Ui.Hex("#F0FBF9") : Brushes.Transparent, Child = sp,
        };
    }

    static readonly Dictionary<string, ImageSource?> iconCache = new(StringComparer.OrdinalIgnoreCase);

    static UIElement AppIconTile(Item app)
    {
        var exe = app.App is { } a ? AppList.IconExe(a) : null;
        ImageSource? src = null;
        if (exe != null && !iconCache.TryGetValue(exe, out src))
        {
            try
            {
                if (System.IO.File.Exists(exe))
                {
                    using var ico = System.Drawing.Icon.ExtractAssociatedIcon(exe);
                    if (ico != null)
                    {
                        src = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                    }
                }
            }
            catch { src = null; }
            iconCache[exe] = src;
        }
        if (src != null)
            return new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = Ui.Hex("#F1F5F9"), Child = new Image { Source = src, Width = 28, Height = 28 } };
        string[] tints = ["#4F46E5", "#0EA5E9", "#8B5CF6", "#14B8A6", "#EC4899", "#F59E0B"];
        var letter = app.Name.TrimStart().FirstOrDefault(char.IsLetterOrDigit);
        var tint = tints[Math.Abs(app.Name.GetHashCode() % tints.Length)];
        return new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = Ui.Hex(tint),
            Child = Ui.Text(letter == default ? "?" : char.ToUpperInvariant(letter).ToString(), 17, "Card", FontWeights.Bold).With(h: HorizontalAlignment.Center),
        };
    }

    static Button Chip(string label, bool on, Action click)
    {
        var b = Ui.Button(Ui.Text(label, 13.5, on ? "Card" : "Ink", FontWeights.SemiBold), "Row", click);
        b.Padding = new Thickness(16, 8, 16, 8);
        b.Margin = new Thickness(0, 0, 10, 0);
        b.Background = on ? Ui.B("Ink") : Ui.B("Card");
        b.BorderBrush = Ui.B("Line");
        b.BorderThickness = new Thickness(on ? 0 : 1);
        b.Tag = on ? "selected" : null;
        return b;
    }

    UIElement RemovalBanner(AppRemovalReport rep)
    {
        var title = rep.Removed.Count > 0
            ? T($"앱 {rep.Removed.Count}개를 지우고 {Format.Size(rep.Freed)}를 확보했어요", $"Removed {rep.Removed.Count} app(s) and freed {Format.Size(rep.Freed)}")
            : T("지운 앱이 없어요", "No apps were removed");
        var parts = new List<string>();
        if (rep.Leftovers > 0) parts.Add(T($"남은 파일 {rep.Leftovers}개는 휴지통으로 옮겼어요", $"{rep.Leftovers} leftover folder(s) moved to the Recycle Bin"));
        if (rep.NotRemoved.Count > 0) parts.Add(T($"{string.Join(", ", rep.NotRemoved)}: 아직 설치되어 있어서 남은 파일을 그대로 뒀어요", $"{string.Join(", ", rep.NotRemoved)}: still installed, leftovers kept"));
        parts.AddRange(rep.Skipped);
        var ok = rep.Removed.Count > 0;
        return Banner(ok ? "" : "", title, string.Join(" · ", parts), ok ? "GreenSoft" : "OrangeSoft", ok ? "GreenText" : "OrangeText");
    }

    UIElement AppsFooter()
    {
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var n = model.PickedApps.Count();
        appFooterText = Ui.Text(T($"선택한 앱 {n}개 · {Format.Size(model.PickedAppBytes)}", $"{n} app(s) selected · {Format.Size(model.PickedAppBytes)}"), 17, "Ink", FontWeights.Bold);
        left.Children.Add(appFooterText);
        var safe = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        safe.Children.Add(Ui.Icon("", 12, "Muted"));
        safe.Children.Add(Ui.Text(T("앱이 켜져 있으면 먼저 끄라고 알려 드려요. 남은 파일은 휴지통에서 되돌릴 수 있어요",
                                    "We’ll ask you to close apps that are open. Leftovers can be restored from the Recycle Bin"), 12.5, "Muted").With(new Thickness(6, 0, 0, 0)));
        left.Children.Add(safe);
        var go = Ui.Button(Ui.IconLabel("", T("앱과 남은 파일 지우기", "Uninstall with leftovers"), 15, "Card"), "Primary", ConfirmRemove);
        go.Background = new LinearGradientBrush(Color.FromRgb(0xF9, 0x73, 0x16), Color.FromRgb(0xEF, 0x44, 0x44), 0);
        go.IsEnabled = n > 0 && !model.Removing && !model.Scanning && !model.Cleaning;
        appGoButton = go;
        var row = Ui.Columns((left, Ui.Star), (go, Ui.Auto));
        return new Border { Background = Ui.Hex("#FBFCFD"), BorderBrush = Ui.B("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(40, 16, 32, 16), Child = row };
    }

    void ConfirmRemove()
    {
        var apps = model.PickedApps.ToList();
        if (apps.Count == 0) return;
        var running = apps.Where(a => a.App is { } i && AppList.IsRunning(i)).Select(a => a.Name).ToList();
        if (running.Count > 0)
        {
            MessageBox.Show(this, T($"{string.Join(", ", running)} 이(가) 켜져 있어요.\n먼저 앱을 끈 다음 다시 눌러 주세요.", $"{string.Join(", ", running)} is open.\nPlease quit it first, then try again."),
                            T("앱 지우기", "Uninstall apps"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var lines = apps.Select(a =>
        {
            var l = model.PickedLeftovers(a).ToList();
            return $"•  {a.Name}  —  {Format.Size(a.Size)}" + (l.Count > 0 ? T($", 남은 파일 {l.Count}개 {Format.Size(l.Sum(x => x.Size))}", $", {l.Count} leftover(s) {Format.Size(l.Sum(x => x.Size))}") : "");
        });
        var msg = T($"앱 {apps.Count}개를 지울까요?", $"Uninstall {apps.Count} app(s)?") + "\n\n" + string.Join("\n", lines) + "\n\n"
                + T("앱마다 그 앱의 제거 프로그램이 차례로 열려요. 관리자 확인 창이 뜨면 직접 눌러 주세요.\n제거가 끝난 앱의 남은 파일만 휴지통으로 옮겨요. 영구 삭제하지 않아요.",
                    "Each app’s own uninstaller opens in turn. If Windows asks for permission, answer it yourself.\nLeftovers are moved to the Recycle Bin only for apps that were removed. Nothing is permanently deleted.");
        if (MessageBox.Show(this, msg, T("앱 지우기", "Uninstall apps"), MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        model.RemoveApps(new WindowInteropHelper(this).Handle);
    }

    // ---------- 중복 파일 ----------

    UIElement DupPage()
    {
        var r = model.Result;
        var sel = model.Selection;
        var sp = new StackPanel();
        sp.Children.Add(Ui.Button(Ui.Text("‹  " + T("요약", "Summary"), 13.5, "TealText", FontWeights.SemiBold), "Link", () => Go(null)).With(new Thickness(0, 0, 0, 14), HorizontalAlignment.Left));
        sp.Children.Add(Ui.Text(T("중복 파일", "Duplicates"), 28, "Ink", FontWeights.Bold));
        sp.Children.Add(Ui.Text(T("내용이 똑같은 파일이에요. 먼저 만든 것을 원본으로 보고, 묶음마다 하나는 꼭 남겨요.",
                                  "Files with identical contents. The oldest is treated as the original, and one copy in every group is always kept."),
                                14.5, "Sub", null, TextWrapping.Wrap).With(new Thickness(0, 6, 0, 16)));
        var groups = r?.DuplicateGroups ?? [];
        var copies = groups.Sum(g => g.Count(i => i.Counted));

        var box = new CheckBox { Style = Ui.R<Style>("Check"), IsEnabled = !model.Cleaning && copies > 0, VerticalAlignment = VerticalAlignment.Center };
        box.IsChecked = sel.State(Category.Duplicates) switch { Check.All => true, Check.Some => null, _ => false };
        box.Click += (_, _) => { sel.Toggle(Category.Duplicates); Render(true); };
        var head = Ui.Columns((box, Ui.Auto), (Ui.Text(T("원본만 남기고 모두 고르기", "Select all but the originals"), 14.5, "Ink", FontWeights.SemiBold).With(new Thickness(12, 0, 0, 0)), Ui.Star),
                              (Ui.Text(T($"{groups.Count}묶음 · 사본 {copies}개 · {Format.Size(r?.Total(Category.Duplicates) ?? 0)}", $"{groups.Count} groups · {copies} copies · {Format.Size(r?.Total(Category.Duplicates) ?? 0)}"), 13.5, "Sub"), Ui.Auto));
        pageHeader[Category.Duplicates] = (box, new TextBlock());
        sp.Children.Add(head.With(new Thickness(0, 0, 0, 16)));

        if (groups.Count == 0)
        {
            sp.Children.Add(Ui.Card(Ui.Text(r == null ? T("아직 검사하지 않았어요", "Not scanned yet") : T("중복 파일이 없어요.", "No duplicates found."), 14, "Sub"), 14));
            return sp;
        }
        const int MaxGroups = 100;
        foreach (var g in groups.OrderByDescending(g => g.Sum(i => i.Counted ? i.Size : 0)).Take(MaxGroups))
        {
            var card = new StackPanel();
            var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 10) };
            title.Children.Add(Ui.Icon(Ui.Glyph(Category.Duplicates), 17, "Ink").Also(i => i.Foreground = Ui.Hex("#7C3AED")));
            title.Children.Add(Ui.Text(g[0].Name, 15.5, "Ink", FontWeights.SemiBold).With(new Thickness(10, 0, 10, 0)));
            title.Children.Add(Ui.Text(T($"{g.Count}개 · 하나에 {Format.Size(g[0].Size)}", $"{g.Count} files · {Format.Size(g[0].Size)} each"), 13, "Sub"));
            card.Children.Add(title);
            foreach (var item in g)
            {
                var cb = new CheckBox { Style = Ui.R<Style>("Check"), IsChecked = sel.Paths.Contains(item.Path), IsEnabled = !model.Cleaning && sel.CanToggle(item), VerticalAlignment = VerticalAlignment.Center };
                cb.Click += (_, _) => { sel.Toggle(item); Render(true); };
                var nm = new StackPanel { Orientation = Orientation.Horizontal };
                nm.Children.Add(Ui.Text(item.Name, 14, "Ink", FontWeights.SemiBold));
                if (!item.Counted) nm.Children.Add(Ui.Pill(T("원본", "Original"), "GreenSoft", "GreenText"));
                var text = new StackPanel { Margin = new Thickness(14, 0, 10, 0) };
                text.Children.Add(nm);
                var folder = System.IO.Path.GetDirectoryName(item.Path) ?? "";
                var home = model.Paths.Home;
                if (folder.StartsWith(home, StringComparison.OrdinalIgnoreCase)) folder = "~" + folder[home.Length..];
                text.Children.Add(Ui.Text(folder, 12.5, "Sub").Also(t => t.ToolTip = item.Path));
                var row = Ui.Columns((cb, Ui.Auto), (text, Ui.Star),
                                     (Ui.Button(Ui.Text(T("보기", "Show"), 12.5, "TealText"), "Link", () => Ui.Reveal(item.Path)).With(new Thickness(0, 0, 16, 0)), Ui.Auto),
                                     (Ui.Text(Format.Ago(item.Modified, r!.Date), 12.5, "Muted"), Ui.Auto));
                card.Children.Add(new Border { Background = Ui.Hex("#F6F8FA"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 16, 10), Margin = new Thickness(0, 0, 0, 8), Child = row });
            }
            sp.Children.Add(Ui.Card(card, 16, new Thickness(18, 16, 18, 10)).With(new Thickness(0, 0, 0, 14)));
        }
        if (groups.Count > MaxGroups)
            sp.Children.Add(Ui.Text(T($"사본이 큰 {MaxGroups}묶음만 보여 줘요. 나머지 {groups.Count - MaxGroups}묶음은 '원본만 남기고 모두 고르기'로 함께 고를 수 있어요.",
                                      $"Showing the {MaxGroups} groups with the largest copies. The other {groups.Count - MaxGroups} are included in 'Select all but the originals'."), 13, "Muted", null, TextWrapping.Wrap).With(new Thickness(4, 0, 0, 0)));
        return sp;
    }

    // ---------- 용량 지도 ----------

    static readonly string[] MapColors = ["#74C3B6", "#6CB2E8", "#8488EC", "#EEB35F", "#E47BA9", "#A27EEC", "#76C49B", "#EE975B"];

    UIElement MapPage()
    {
        var sp = new StackPanel();
        var rescan = Ui.Button(Ui.IconLabel("", model.Mapping ? T("훑는 중…", "Scanning…") : T("다시 훑기", "Rescan"), 14), "Secondary", () => model.BuildMap());
        rescan.IsEnabled = !model.Mapping;
        var titles = new StackPanel();
        titles.Children.Add(Ui.Text(T("용량 지도", "Storage map"), 28, "Ink", FontWeights.Bold));
        titles.Children.Add(Ui.Text(T("사용자 폴더에서 무엇이 공간을 차지하는지 보여 줘요. 보기만 하고 아무것도 옮기지 않아요.",
                                      "Shows what takes up space in your user folder. It only looks — nothing is moved."), 14.5, "Sub", null, TextWrapping.Wrap).With(new Thickness(0, 6, 0, 0)));
        sp.Children.Add(Ui.Columns((titles, Ui.Star), (rescan.With(v: VerticalAlignment.Top), Ui.Auto)).With(new Thickness(0, 0, 0, 18)));

        var trail = model.MapTrail;
        if (trail.Count == 0)
        {
            var wait = new StackPanel();
            wait.Children.Add(Ui.Text(T("사용자 폴더를 훑고 있어요… 파일이 많으면 1~2분 걸려요.", "Scanning your user folder… This can take a minute or two."), 14, "Sub"));
            wait.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 14, 0, 0), Foreground = Ui.B("Teal"), Background = Ui.Hex("#E2E8F0"), BorderThickness = new Thickness(0) });
            sp.Children.Add(Ui.Card(wait, 14));
            return sp;
        }
        var cur = trail[^1];
        // 홈 › 폴더 › 폴더
        var crumbs = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < trail.Count; i++)
        {
            var keep = i + 1;
            var label = i == 0 ? T("홈", "Home") : trail[i].Name;
            if (i > 0) crumbs.Children.Add(Ui.Text("  ›  ", 14, "Muted"));
            if (i == trail.Count - 1) crumbs.Children.Add(Ui.Text(label, 15, "Ink", FontWeights.Bold));
            else crumbs.Children.Add(Ui.Button(Ui.Text(label, 15, "TealText", FontWeights.SemiBold), "Link", () => model.MapBack(keep)));
        }
        sp.Children.Add(Ui.Columns((crumbs, Ui.Star), (Ui.Text(Format.Size(cur.Size), 20, "Ink", FontWeights.Bold), Ui.Auto)).With(new Thickness(0, 0, 0, 12)));
        if (model.Mapping) sp.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 3, Margin = new Thickness(0, 0, 0, 10), Foreground = Ui.B("Teal"), Background = Ui.Hex("#E2E8F0"), BorderThickness = new Thickness(0) });

        var kids = cur.Sorted.Where(k => k.Size > 0).ToList();
        if (kids.Count == 0)
        {
            sp.Children.Add(Ui.Card(Ui.Text(T("비어 있어요.", "Empty."), 14, "Sub"), 14));
            return sp;
        }
        // 너무 작은 것은 "그 밖의 것" 하나로 묶는다
        var shown = kids.Take(40).Where(k => k.Size >= cur.Size * 0.002).ToList();
        var rest = cur.Size - shown.Sum(k => k.Size);

        var canvas = new Canvas { Height = 500, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top };
        void Draw()
        {
            canvas.Children.Clear();
            double w = canvas.ActualWidth, h = canvas.ActualHeight;
            if (w <= 0) return;
            var sizes = shown.Select(k => (double)k.Size).ToList();
            if (rest > 0) sizes.Add(rest);
            var boxes = StorageMap.Squarify(sizes, new Box(0, 0, w, h));
            for (int i = 0; i < boxes.Length; i++)
            {
                var b = boxes[i];
                if (b.W < 1 || b.H < 1) continue;
                var node = i < shown.Count ? shown[i] : null;
                var color = node == null ? "#CBD5E1" : MapColors[i % MapColors.Length];
                var tile = new Border
                {
                    Width = Math.Max(b.W - 4, 1), Height = Math.Max(b.H - 4, 1), CornerRadius = new CornerRadius(Math.Min(10, Math.Min(b.W, b.H) / 4)),
                    Background = Ui.Hex(color), Padding = new Thickness(12, 8, 8, 8),
                    ToolTip = (node?.Name ?? T("그 밖의 것", "Everything else")) + " · " + Format.Size(node?.Size ?? rest),
                    Cursor = node != null ? System.Windows.Input.Cursors.Hand : null,
                };
                if (b.W > 70 && b.H > 44)
                {
                    var label = new StackPanel();
                    label.Children.Add(Ui.Text(node?.Name ?? T("그 밖의 것", "Everything else"), 14, "Card", FontWeights.SemiBold));
                    label.Children.Add(Ui.Text(Format.Size(node?.Size ?? rest), 12.5, "Card").Also(t => t.Opacity = 0.85));
                    tile.Child = label;
                }
                if (node != null)
                    tile.MouseLeftButtonUp += (_, _) => { if (node.IsDirectory) model.OpenMapNode(node); else Ui.Reveal(node.Path); };
                Canvas.SetLeft(tile, b.X + 2); Canvas.SetTop(tile, b.Y + 2);
                canvas.Children.Add(tile);
            }
        }
        canvas.SizeChanged += (_, _) => Draw();

        // 오른쪽 목록
        var list = new StackPanel();
        for (int i = 0; i < Math.Min(shown.Count, 12); i++)
        {
            var k = shown[i];
            var head = Ui.Columns(
                (new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = Ui.Hex(MapColors[i % MapColors.Length]) }, Ui.Auto),
                (Ui.Icon(k.IsDirectory ? "" : "", 14, "Sub").With(new Thickness(10, 0, 8, 0)), Ui.Auto),
                (Ui.Text(k.Name, 13.5, "Ink", FontWeights.SemiBold), Ui.Star),
                (Ui.Text(Format.Size(k.Size), 13, "Ink", FontWeights.SemiBold), Ui.Auto));
            var track = new Grid { Height = 4, Margin = new Thickness(0, 6, 0, 0) };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(k.Size, 1), GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(cur.Size - k.Size, 1), GridUnitType.Star) });
            track.Children.Add(new Border { Background = Ui.Hex("#E2E8F0"), CornerRadius = new CornerRadius(2) }.Also(x => Grid.SetColumnSpan(x, 2)));
            track.Children.Add(new Border { Background = Ui.Hex(MapColors[i % MapColors.Length]), CornerRadius = new CornerRadius(2) });
            var cell = new StackPanel();
            cell.Children.Add(head); cell.Children.Add(track);
            var node = k;
            var btn = Ui.Button(cell, "Row", () => { if (node.IsDirectory) model.OpenMapNode(node); else Ui.Reveal(node.Path); });
            btn.Padding = new Thickness(10, 8, 10, 8);
            btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            list.Children.Add(btn);
        }
        var grid = Ui.Columns((canvas, Ui.Star), (Ui.Card(list, 16, new Thickness(8, 10, 8, 10)).With(new Thickness(16, 0, 0, 0), v: VerticalAlignment.Top), new GridLength(300)));
        sp.Children.Add(grid);
        sp.Children.Add(Ui.Text(T("폴더를 누르면 안으로 들어가요. 파일을 누르면 파일 탐색기에서 보여 줘요.", "Click a folder to go inside. Click a file to show it in File Explorer."), 12.5, "Muted").With(new Thickness(2, 12, 0, 0)));
        return sp;
    }
}

sealed partial class CleanWindow
{
    /// 화면 확인용(--snapshot): 한 페이지를 바로 연다. 앱 지우기는 하나를 골라 펼쳐 보인다. 아무것도 실행하거나 옮기지 않는다.
    internal void ShowForSnapshot(Category? c, bool map = false)
    {
        page = c; mapPage = map;
        if (c == Category.Apps && model.Result is { } all && all.UnusedApps.Count == 0) appsUnusedOnly = false;
        if (c == Category.Apps && model.Result is { } r && r.Apps.FirstOrDefault(a => a.Counted && r.LeftoversOf(a).Count > 0) is { } demo)
        {
            model.AppPicks.Add(demo.Path);
            expanded.Add(demo.Path);
        }
        Render();
    }
}
