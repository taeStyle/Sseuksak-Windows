// 트레이 아이콘을 누르면 뜨는 메뉴(시안 s1). 작업 표시줄 위, 화면 오른쪽 아래에 붙어 뜨고 다른 곳을 누르면 닫힌다.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Sseuksak.Core;
using static Sseuksak.Core.L;

namespace Sseuksak.App;

sealed class MenuPopup : Window
{
    readonly AppModel model;
    DateTime hiddenAt;

    public MenuPopup(AppModel model)
    {
        this.model = model;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = Ui.R<FontFamily>("Font");
        Deactivated += (_, _) => { if (IsVisible) { Hide(); hiddenAt = DateTime.Now; } };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Hide();
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.O) App.Current.ShowClean();
                if (e.Key == Key.R) { model.Scan(); }
                if (e.Key == Key.OemComma) App.Current.ShowSettings();
                if (e.Key == Key.Q) App.Current.Quit();
            }
        };
    }

    public void Toggle()
    {
        // 아이콘을 다시 눌러 닫은 것이면(방금 숨겨졌으면) 다시 열지 않는다
        if (IsVisible) { Hide(); return; }
        if ((DateTime.Now - hiddenAt).TotalMilliseconds < 250) return;
        Render();
        Opacity = 0;
        Show();
        UpdateLayout();
        Place();
        Opacity = 1;
        Activate();
    }

    /// 마우스가 있는 화면의 작업 영역 오른쪽 아래(작업 표시줄이 다른 쪽이면 그쪽)에 붙인다.
    void Place()
    {
        var cursor = System.Windows.Forms.Cursor.Position;
        var screen = System.Windows.Forms.Screen.FromPoint(cursor);
        var src = PresentationSource.FromVisual(this);
        double sx = src?.CompositionTarget.TransformToDevice.M11 ?? 1, sy = src?.CompositionTarget.TransformToDevice.M22 ?? 1;
        var wa = screen.WorkingArea; var b = screen.Bounds;
        double w = ActualWidth, h = ActualHeight, gap = 10;
        double left = wa.Right / sx - w - gap, top = wa.Bottom / sy - h - gap;
        if (wa.Top > b.Top) top = wa.Top / sy + gap;                  // 작업 표시줄이 위
        if (wa.Left > b.Left) left = wa.Left / sx + gap;              // 왼쪽
        Left = left; Top = top;
    }

    public void Render()
    {
        var due = model.IsDue;
        var root = new StackPanel { Width = 340 };

        // 머리: 아이콘, 이름, 배지
        var title = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(Ui.Text(T("쓱싹", "Sseuksak"), 18, "Ink", FontWeights.Bold));
        title.Children.Add(Ui.Text(T("Windows 청소 도우미", "Windows cleanup helper"), 12.5, "Sub"));
        var icon = new Border { CornerRadius = new CornerRadius(12), Child = Ui.AppIcon(46), Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.18, Color = Color.FromRgb(0x0E, 0xA5, 0xE9) } };
        var badge = model.Result == null && model.Settings.LastScan == null ? (UIElement)new Border() : Ui.Badge(due);
        root.Children.Add(Ui.Columns((icon, Ui.Auto), (title, Ui.Star), (badge, Ui.Auto)).With(new Thickness(0, 0, 0, 14)));

        // 정리할 수 있는 용량과 디스크 막대
        var card = new StackPanel();
        card.Children.Add(Ui.Text(model.Scanning ? T("검사하고 있어요…", "Scanning…") : T("정리할 수 있는 용량", "Space you can free"), 13, "Sub"));
        card.Children.Add(Ui.BigSize(model.Reclaimable, 40).With(new Thickness(0, 2, 0, 10)));
        card.Children.Add(DiskBar());
        var d = model.Disk;
        var pct = d.Total > 0 ? (int)Math.Round(100.0 * d.Free / d.Total) : 0;
        var low = d.Total > 0 && (double)d.Free / d.Total < Due.LowDiskFraction;
        card.Children.Add(Ui.Columns(
            (Ui.Text(T($"남은 공간 {Format.Size(d.Free)} ({pct}%)", $"{Format.Size(d.Free)} free ({pct}%)"), 12.5, low ? "OrangeText" : "Sub", low ? FontWeights.SemiBold : FontWeights.Normal), Ui.Star),
            (Ui.Text(T($"전체 {Format.Size(d.Total)}", $"{Format.Size(d.Total)} total"), 12.5, "Sub"), Ui.Auto)).With(new Thickness(0, 8, 0, 6)));
        var legend = new StackPanel { Orientation = Orientation.Horizontal };
        legend.Children.Add(Dot("Dark")); legend.Children.Add(Ui.Text(T("사용 중", "Used"), 12, "Sub").With(new Thickness(5, 0, 14, 0)));
        legend.Children.Add(Dot("Teal")); legend.Children.Add(Ui.Text(T("정리할 수 있음", "Can free"), 12, "Sub").With(new Thickness(5, 0, 0, 0)));
        card.Children.Add(legend);
        root.Children.Add(Ui.Card(card, 14, new Thickness(18, 16, 18, 16)));

        // 지금 청소하기
        var clean = Ui.Button(Ui.IconLabel("✦", T("지금 청소하기", "Clean now"), 15, "Card"), "Primary", () => App.Current.ShowClean());
        clean.Margin = new Thickness(0, 14, 0, 10);
        root.Children.Add(clean);

        // 마지막·다음 검사
        root.Children.Add(Line(T("마지막 검사", "Last scan"), model.Settings.LastScan is { } ls ? Format.When(ls, DateTime.Now) : T("기록 없음", "Never")));
        root.Children.Add(Line(T("다음 검사", "Next scan"), Format.When(model.NextScan, DateTime.Now)));

        root.Children.Add(new Rectangle { Height = 1, Fill = Ui.B("Line"), Margin = new Thickness(0, 8, 0, 6) });
        root.Children.Add(Row("", T("청소 창 열기", "Open cleanup window"), "Ctrl+O", () => App.Current.ShowClean()));
        root.Children.Add(Row("", T("지금 검사하기", "Scan now"), "Ctrl+R", () => { model.Scan(); }, enabled: !model.Scanning && !model.Cleaning));
        root.Children.Add(Row("", T("설정…", "Settings…"), "Ctrl+,", () => App.Current.ShowSettings()));
        root.Children.Add(new Rectangle { Height = 1, Fill = Ui.B("Line"), Margin = new Thickness(0, 6, 0, 6) });
        root.Children.Add(Row("", T("쓱싹 종료", "Quit Sseuksak"), "Ctrl+Q", () => App.Current.Quit()));

        Content = new Border
        {
            Margin = new Thickness(16), Padding = new Thickness(18), CornerRadius = new CornerRadius(18),
            Background = Ui.Hex("#F6F8FB"), BorderBrush = Ui.Hex("#DDE3EA"), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.22 },
            Child = root,
        };
    }

    static Border Dot(string color) => new() { Width = 9, Height = 9, CornerRadius = new CornerRadius(2.5), Background = Ui.B(color), VerticalAlignment = VerticalAlignment.Center };

    /// 사용 중(진한 색)과 그중 정리할 수 있는 몫(청록)을 한 막대에.
    UIElement DiskBar()
    {
        var d = model.Disk;
        double total = Math.Max(d.Total, 1), used = Math.Max(0, d.Total - d.Free), can = Math.Min(model.Reclaimable, used);
        var g = new Grid { Height = 10 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, used - can) / total, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(can / total, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(d.Free / total, GridUnitType.Star) });
        var a = new Border { Background = Ui.B("Dark") }; Grid.SetColumn(a, 0);
        var b = new Border { Background = Ui.B("Teal") }; Grid.SetColumn(b, 1);
        g.Children.Add(a); g.Children.Add(b);
        return Rounded(g, 5);
    }

    /// 안쪽까지 둥글게 자른다.
    public static Grid Rounded(Grid g, double r)
    {
        g.Background = Ui.Hex("#E2E8F0");
        g.SizeChanged += (_, e) => g.Clip = new RectangleGeometry(new Rect(e.NewSize), r, r);
        return g;
    }

    static UIElement Line(string label, string value) =>
        Ui.Columns((Ui.Text(label, 13, "Sub"), Ui.Star), (Ui.Text(value, 13, "Ink", FontWeights.SemiBold), Ui.Auto)).With(new Thickness(6, 3, 6, 3));

    Button Row(string glyph, string label, string shortcut, Action act, bool enabled = true)
    {
        var content = Ui.Columns((Ui.Icon(glyph, 16, "Sub").With(new Thickness(0, 0, 12, 0)), Ui.Auto), (Ui.Text(label, 14), Ui.Star), (Ui.Text(shortcut, 11.5, "Muted"), Ui.Auto));
        var b = Ui.Button(content, "Row", () => { Hide(); act(); });
        b.Padding = new Thickness(10, 8, 10, 8);
        b.IsEnabled = enabled;
        return b;
    }
}
