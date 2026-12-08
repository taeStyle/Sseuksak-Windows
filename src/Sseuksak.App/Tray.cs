// 작업 표시줄 알림 영역의 아이콘. 청소할 때가 되면 주황 점을 얹는다.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Sseuksak.Core;

namespace Sseuksak.App;

sealed class Tray : IDisposable
{
    readonly NotifyIcon icon;
    readonly AppModel model;
    Icon? current;
    bool? shownDue;

    public Tray(AppModel model, Action open)
    {
        this.model = model;
        icon = new NotifyIcon { Visible = true };
        icon.MouseUp += (_, e) => { if (e.Button is MouseButtons.Left or MouseButtons.Right) open(); };
        icon.BalloonTipClicked += (_, _) => open();
        Update();
    }

    public void Update()
    {
        bool due = model.IsDue;
        var text = due ? L.T($"쓱싹 — 청소할 때예요 ({Format.Size(model.Reclaimable)})", $"Sseuksak — time to clean ({Format.Size(model.Reclaimable)})")
                       : L.T("쓱싹 — 깨끗해요", "Sseuksak — all clean");
        if (model.Scanning) text = L.T("쓱싹 — 검사하고 있어요…", "Sseuksak — scanning…");
        icon.Text = text.Length > 63 ? text[..63] : text;
        if (shownDue == due && current != null) return;
        shownDue = due;
        var old = current;
        current = Draw(due);
        icon.Icon = current;
        if (old != null) DestroyIcon(old.Handle);
    }

    public void Balloon(string text) => icon.ShowBalloonTip(5000, L.T("쓱싹", "Sseuksak"), text, ToolTipIcon.None);

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);

    /// 앱 아이콘에 주황 점(흰 테두리)을 얹은 트레이 아이콘.
    static Icon Draw(bool dot)
    {
        int size = Math.Max(16, GetSystemMetrics(49 /* SM_CXSMICON */));
        using var stream = typeof(Tray).Assembly.GetManifestResourceStream("AppIcon.ico")!;
        using var src = new Icon(stream, new Size(size, size));
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawIcon(src, new Rectangle(0, 0, size, size));
            if (dot)
            {
                float d = size * 0.5f, x = size - d, y = 0;
                using var white = new SolidBrush(Color.White);
                using var orange = new SolidBrush(Color.FromArgb(0xF5, 0x9E, 0x0B));
                g.FillEllipse(white, x - 0.5f, y - 0.5f, d + 1, d + 1);
                float inset = Math.Max(1.5f, size / 14f);
                g.FillEllipse(orange, x + inset, y + inset, d - 2 * inset, d - 2 * inset);
            }
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
    }
}
