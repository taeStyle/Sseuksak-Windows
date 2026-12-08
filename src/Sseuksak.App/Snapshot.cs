// 개발용: `Sseuksak.exe --snapshot <폴더> [--en]` 은 메뉴, 청소 창의 각 페이지, 설정 창, 용량 지도를 PNG 로 저장하고 끝난다.
// 화면을 직접 눌러 보기 어려울 때 모양을 확인하는 데 쓴다. 검사만 하고 아무것도 옮기거나 실행하지 않는다.
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Sseuksak.Core;

namespace Sseuksak.App;

static class Snapshot
{
    public static void Run(string dir, bool english)
    {
        Directory.CreateDirectory(dir);
        var model = new AppModel();
        if (english) L.Choice = LangChoice.En;
        int stage = 0;
        CleanWindow Clean(Category? c, bool map = false)
        {
            var w = new CleanWindow(model) { Left = -4000, Top = 0, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            w.ShowForSnapshot(c, map);
            return w;
        }
        model.Changed += () =>
        {
            if (stage == 0 && !model.Scanning && model.Result != null)
            {
                stage = 1;
                var menu = new MenuPopup(model);
                menu.Render();
                Save(menu, Path.Combine(dir, "menu.png"));
                Save(Clean(null), Path.Combine(dir, "clean.png"));
                Save(Clean(Category.BigFiles), Path.Combine(dir, "bigfiles.png"));
                Save(Clean(Category.Apps), Path.Combine(dir, "apps.png"));
                Save(Clean(Category.Duplicates), Path.Combine(dir, "dups.png"));
                model.AppPicks.Clear();
                var settings = new SettingsWindow(model) { Left = -4000, Top = 0, Height = 1180, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
                Save(settings, Path.Combine(dir, "settings.png"));
                model.BuildMap();
            }
            else if (stage == 1 && !model.Mapping && model.MapTrail.Count > 0)
            {
                stage = 2;
                Save(Clean(null, map: true), Path.Combine(dir, "map.png"));
                Application.Current.Shutdown();
            }
        };
        model.Scan();
    }

    static void Save(Window w, string file)
    {
        w.Left = -4000; w.Top = 0; w.ShowActivated = false; w.ShowInTaskbar = false;
        w.Show();
        w.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        var el = (FrameworkElement)w.Content;
        var dpi = VisualTreeHelper.GetDpi(el);
        var bmp = new RenderTargetBitmap((int)(el.ActualWidth * dpi.DpiScaleX), (int)(el.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen()) dc.DrawRectangle(w.Background is SolidColorBrush s && s.Color.A > 0 ? s : Brushes.LightGray, null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
        bmp.Render(bg);
        bmp.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(file);
        enc.Save(f);
        w.Close();
    }
}
