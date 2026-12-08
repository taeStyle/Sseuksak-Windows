// 설정 창: 정해진 검사, 청소할 때 알리기, 일반(시작 시 실행, 언어), 제외 목록.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Sseuksak.Core;
using static Sseuksak.Core.L;

namespace Sseuksak.App;

sealed class SettingsWindow : Window
{
    readonly AppModel model;
    AppSettings S => model.Settings;

    public SettingsWindow(AppModel model)
    {
        this.model = model;
        Width = 600; Height = 780; MinWidth = 520; MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Ui.B("Bg");
        FontFamily = Ui.R<FontFamily>("Font");
        Icon = Ui.AppIcon(32).Source;
        Render();
    }

    public void Render()
    {
        Title = T("쓱싹 설정", "Sseuksak Settings");
        var sp = new StackPanel { Margin = new Thickness(28, 22, 28, 28) };

        // 정해진 검사
        sp.Children.Add(Header(T("정해진 검사", "Scheduled scan")));
        var rows = new List<UIElement>
        {
            Row(T("얼마나 자주", "How often"), Pick(Enum.GetValues<Every>(), S.Every, e => e.Name(), v => { S.Every = v; Changed(true); })),
        };
        if (S.Every == Every.Weekly)
            rows.Add(Row(T("요일", "Day"), Pick(Enumerable.Range(1, 7), S.Weekday, d => Korean ? Format.WeekdaysKo[d - 1] : Format.WeekdaysEn[d - 1], v => { S.Weekday = v; Changed(); })));
        var time = new StackPanel { Orientation = Orientation.Horizontal };
        time.Children.Add(Pick(Enumerable.Range(0, 24), S.Hour, h => Format.Clock(h, 0).Replace(":00", T("시", "")).Replace(" 12", " 12").Trim(), v => { S.Hour = v; Changed(); }, 110));
        time.Children.Add(Pick(Enumerable.Range(0, 12).Select(i => i * 5), S.Minute - S.Minute % 5, m => $"{m:00}" + T("분", ""), v => { S.Minute = v; Changed(); }, 80).With(new Thickness(8, 0, 0, 0)));
        rows.Add(Row(T("시각", "Time"), time));
        rows.Add(Row(T("다음 검사", "Next scan"), Ui.Text(Format.When(model.NextScan, DateTime.Now), 14, "Sub")));
        sp.Children.Add(Group(rows, T("낮은 우선순위로 조용히 돌아요. 노트북이 배터리로 돌고 20% 아래면 한 시간씩 미뤄요.",
                                      "Runs quietly at low priority. On battery below 20%, it waits an hour at a time.")));

        // 청소할 때 알리기
        sp.Children.Add(Header(T("청소할 때 알리기", "Cleanup reminder")));
        int[] gbs = [1, 2, 3, 5, 10, 20, 50];
        sp.Children.Add(Group([Row(T("정리할 공간이 이만큼 쌓이면", "When this much has piled up"),
                                   Pick(gbs.Contains(S.ThresholdGB) ? gbs : [.. gbs.Append(S.ThresholdGB).Order()], S.ThresholdGB, g => $"{g}GB", v => { S.ThresholdGB = v; Changed(); }))],
                              T("남은 공간이 10% 아래이거나, 마지막 청소 후 30일이 지나고 500MB 넘게 쌓였을 때도 트레이 아이콘에 주황 점이 생겨요.",
                                "The tray icon also gets an orange dot when free space drops below 10%, or 30 days after your last cleanup if over 500MB has piled up.")));

        // 일반
        sp.Children.Add(Header(T("일반", "General")));
        var login = new CheckBox { Style = Ui.R<Style>("Switch"), IsChecked = LaunchAtLogin.Enabled };
        login.Click += (_, _) =>
        {
            try { LaunchAtLogin.Enabled = login.IsChecked == true; }
            catch { login.IsChecked = LaunchAtLogin.Enabled; }
        };
        var langs = new[] { LangChoice.Auto, LangChoice.Ko, LangChoice.En };
        sp.Children.Add(Group([
            Row(T("Windows 시작 시 열기", "Open at sign-in"), login),
            Row(T("언어", "Language"), Pick(langs, S.Language, L.Name, v => { S.Language = v; L.Choice = v; model.Save(); App.Current.Relabel(); }, 200)),
            Row(T("Windows 저장소 센스", "Windows Storage Sense"), Ui.Button(Ui.Text(T("열기  ›", "Open  ›"), 13.5, "TealText", FontWeights.SemiBold), "Link", () => Ui.Open("ms-settings:storagesense"))),
        ], T("관리자 권한이 필요한 Windows 업데이트 찌꺼기는 저장소 센스에서 정리해요. 쓱싹은 관리자 권한을 요청하지 않아요.",
             "Windows Update leftovers need administrator rights; clean them with Storage Sense. Sseuksak never asks for administrator rights.")));

        // 제외 목록
        sp.Children.Add(Header(T("제외 목록", "Exclusions")));
        var ex = new List<UIElement>();
        if (S.Exclusions.Count == 0) ex.Add(Ui.Text(T("없어요", "None"), 14, "Muted").With(new Thickness(0, 4, 0, 4)));
        foreach (var path in S.Exclusions.ToList())
            ex.Add(Ui.Columns((Ui.Text(path, 13.5).Also(t => t.ToolTip = path), Ui.Star),
                              (Ui.Button(Ui.Text(T("빼기", "Remove"), 13, "Sub"), "Link", () => { S.Exclusions.Remove(path); model.Save(); model.Notify(); Render(); }).With(new Thickness(12, 0, 0, 0)), Ui.Auto)));
        var add = new StackPanel { Orientation = Orientation.Horizontal };
        add.Children.Add(Ui.Button(Ui.Text(T("폴더 추가…", "Add folder…"), 13.5), "Secondary", AddFolder).Also(b => b.Padding = new Thickness(14, 7, 14, 7)));
        add.Children.Add(Ui.Button(Ui.Text(T("파일 추가…", "Add file…"), 13.5), "Secondary", AddFile).Also(b => { b.Padding = new Thickness(14, 7, 14, 7); b.Margin = new Thickness(8, 0, 0, 0); }));
        ex.Add(add);
        sp.Children.Add(Group(ex, T("여기 넣은 곳은 찾지도, 옮기지도 않아요.", "Places listed here are never scanned or moved.")));

        Content = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    void Changed(bool rerender = false)
    {
        model.Reschedule();
        Render();
    }

    void AddFolder()
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = T("제외할 폴더", "Folder to exclude"), Multiselect = true };
        if (d.ShowDialog(this) == true) Add(d.FolderNames);
    }

    void AddFile()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = T("제외할 파일", "File to exclude"), Multiselect = true, CheckFileExists = true };
        if (d.ShowDialog(this) == true) Add(d.FileNames);
    }

    void Add(IEnumerable<string> paths)
    {
        foreach (var p in paths) model.Exclude(p);
        Render();
    }

    static TextBlock Header(string s) => Ui.Text(s, 15, "Ink", FontWeights.Bold).With(new Thickness(4, 18, 0, 8));

    static UIElement Row(string label, UIElement value) =>
        Ui.Columns((Ui.Text(label, 14.5), Ui.Star), (value is FrameworkElement fe ? fe.With(v: VerticalAlignment.Center) : value, Ui.Auto)).With(new Thickness(0, 6, 0, 6));

    static UIElement Group(IEnumerable<UIElement> rows, string? note)
    {
        var sp = new StackPanel();
        bool first = true;
        foreach (var r in rows)
        {
            if (!first) sp.Children.Add(new Rectangle { Height = 1, Fill = Ui.B("Line"), Margin = new Thickness(0, 6, 0, 6) });
            sp.Children.Add(r);
            first = false;
        }
        if (note != null)
        {
            sp.Children.Add(new Rectangle { Height = 1, Fill = Ui.B("Line"), Margin = new Thickness(0, 6, 0, 8) });
            sp.Children.Add(Ui.Text(note, 12.5, "Sub", null, TextWrapping.Wrap));
        }
        return Ui.Card(sp, 14, new Thickness(18, 10, 18, 14));
    }

    static ComboBox Pick<V>(IEnumerable<V> values, V current, Func<V, string> label, Action<V> set, double minWidth = 130)
    {
        var cb = new ComboBox { Style = Ui.R<Style>("Pick"), MinWidth = minWidth };
        foreach (var v in values) cb.Items.Add(new ComboBoxItem { Content = label(v), Tag = v });
        cb.SelectedItem = cb.Items.Cast<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, current));
        cb.SelectionChanged += (_, _) => { if (cb.SelectedItem is ComboBoxItem { Tag: V v } && !Equals(v, current)) set(v); };
        return cb;
    }
}
