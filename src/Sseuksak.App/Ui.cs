// 화면을 코드로 짜는 작은 도구들. 언어를 바꾸면 화면을 다시 그리기만 하면 되도록 글은 모두 그릴 때 T() 로 고른다.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Sseuksak.Core;

namespace Sseuksak.App;

static class Ui
{
    public static T R<T>(string key) where T : class => (T)Application.Current.FindResource(key);
    public static Brush B(string key) => R<Brush>(key);
    public static Brush Hex(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }

    public static TextBlock Text(string s, double size = 14, string color = "Ink", FontWeight? weight = null, TextWrapping wrap = TextWrapping.NoWrap)
        => new()
        {
            Text = s, FontSize = size, Foreground = B(color), FontWeight = weight ?? FontWeights.Normal, TextWrapping = wrap,
            TextTrimming = wrap == TextWrapping.NoWrap ? TextTrimming.CharacterEllipsis : TextTrimming.None, VerticalAlignment = VerticalAlignment.Center,
        };

    public static TextBlock Icon(string glyph, double size = 16, string color = "Sub")
        => new() { Text = glyph, FontFamily = R<FontFamily>("Icons"), FontSize = size, Foreground = B(color), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };

    public static Border Card(UIElement child, double radius = 16, Thickness? pad = null) => new()
    {
        Background = B("Card"), CornerRadius = new CornerRadius(radius), Padding = pad ?? new Thickness(20), Child = child,
        Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 1, Opacity = 0.06, Color = Colors.Black },
    };

    /// "● 청소할 때예요" 같은 둥근 배지.
    public static Border Badge(bool due)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = due ? B("Orange") : B("Teal"), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(Text(due ? L.T("청소할 때예요", "Time to clean") : L.T("깨끗해요", "All clean"), 13, due ? "OrangeText" : "GreenText", FontWeights.SemiBold));
        return new Border { Background = due ? B("OrangeSoft") : B("GreenSoft"), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 5, 14, 5), Child = sp, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    }

    public static Border Pill(string s, string bg, string fg) => new()
    {
        Background = B(bg), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        Child = Text(s, 11.5, fg, FontWeights.SemiBold),
    };

    static BitmapImage? appIcon;
    public static Image AppIcon(double size)
    {
        appIcon ??= new BitmapImage(new Uri("pack://application:,,,/Assets/AppIcon.png"));
        var img = new Image { Source = appIcon, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return img;
    }

    public static Button Button(object content, string style, Action click)
    {
        var b = new Button { Content = content, Style = R<Style>(style) };
        b.Click += (_, _) => click();
        return b;
    }

    /// 아이콘과 글이 함께 있는 단추 내용.
    public static StackPanel IconLabel(string glyph, string label, double size = 15, string color = "Ink", string? iconColor = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (glyph.Length > 0)
        {
            var i = glyph == "✦" ? Text("✦", size + 1, iconColor ?? color) : Icon(glyph, size - 1, iconColor ?? color);
            i.Margin = new Thickness(0, 0, 8, 0);
            sp.Children.Add(i);
        }
        sp.Children.Add(Text(label, size, color));
        return sp;
    }

    public static Grid Columns(params (UIElement el, GridLength width)[] cols)
    {
        var g = new Grid();
        for (int i = 0; i < cols.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = cols[i].width });
            Grid.SetColumn(cols[i].el, i);
            g.Children.Add(cols[i].el);
        }
        return g;
    }

    public static readonly GridLength Auto = GridLength.Auto, Star = new(1, GridUnitType.Star);

    public static T With<T>(this T el, Thickness? margin = null, HorizontalAlignment? h = null, VerticalAlignment? v = null) where T : FrameworkElement
    {
        if (margin is { } m) el.Margin = m;
        if (h is { } hh) el.HorizontalAlignment = hh;
        if (v is { } vv) el.VerticalAlignment = vv;
        return el;
    }

    // 분류마다 아이콘과 색
    public static string Glyph(Category c) => c switch
    {
        Category.System => "",      // 휴지통
        Category.Dev => "",         // </>
        Category.Installers => "",  // 내려받기
        Category.IPhone => "",      // 휴대폰
        Category.BigFiles => "",
        Category.Apps => "",
        _ => "",
    };
    public static (string Bg, string Fg) Tint(Category c) => c switch
    {
        Category.System => ("#D5F5EF", "#0D9488"),
        Category.Dev => ("#DDF0FD", "#0284C7"),
        Category.Installers => ("#E4E7FD", "#4F46E5"),
        Category.IPhone => ("#FCE4EF", "#DB2777"),
        Category.BigFiles => ("#FEF3C7", "#D97706"),
        Category.Apps => ("#FEE2E2", "#DC2626"),
        _ => ("#EDE9FE", "#7C3AED"),
    };
    /// 링 그래프 색
    public static string RingColor(Category c) => c switch
    {
        Category.System => "#14B8A6",
        Category.Dev => "#0EA5E9",
        Category.Installers => "#6366F1",
        Category.BigFiles => "#F59E0B",
        Category.Duplicates => "#8B5CF6",
        _ => "#EC4899",
    };

    public static Border Tile(Category c, double size = 44)
    {
        var (bg, fg) = Tint(c);
        return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(12), Background = Hex(bg), Child = Icon(Glyph(c), size * 0.42, "Ink").Also(t => t.Foreground = Hex(fg)) };
    }

    public static T Also<T>(this T x, Action<T> f) { f(x); return x; }

    /// 크게 보이는 숫자와 작은 단위.
    public static TextBlock BigSize(long bytes, double size, string color = "Ink")
    {
        var (v, u) = Format.SizeParts(bytes);
        var tb = new TextBlock { VerticalAlignment = VerticalAlignment.Bottom };
        tb.Inlines.Add(new System.Windows.Documents.Run(v) { FontSize = size, FontWeight = FontWeights.Bold, Foreground = B(color) });
        tb.Inlines.Add(new System.Windows.Documents.Run(" " + u) { FontSize = size * 0.42, FontWeight = FontWeights.SemiBold, Foreground = B("Sub") });
        return tb;
    }

    public static void Open(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }

    /// 파일 탐색기에서 그 항목을 골라 보인다.
    public static void Reveal(string path)
    {
        try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""); } catch { }
    }
}
