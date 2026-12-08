// 크기와 시각을 짧은 글로.
using System.Globalization;
using static Sseuksak.Core.L;

namespace Sseuksak.Core;

public static class Format
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// 맥 파인더처럼 1000 단위로 센다. 숫자와 단위를 따로 돌려준다.
    public static (string Value, string Unit) SizeParts(long bytes)
    {
        double b = Math.Max(bytes, 0);
        if (b < 1_000_000) return (((long)Math.Round(b / 1_000, MidpointRounding.AwayFromZero)).ToString(Inv), "KB");
        if (b < 1_000_000_000)
        {
            var mb = Math.Round(b / 1_000_000, MidpointRounding.AwayFromZero);
            return mb >= 1000 ? ("1.0", "GB") : (((long)mb).ToString(Inv), "MB");
        }
        var gb = b / 1_000_000_000;
        if (gb >= 100) return (((long)Math.Round(gb, MidpointRounding.AwayFromZero)).ToString(Inv), "GB");
        return (gb.ToString("0.0", Inv), "GB");
    }

    public static string Size(long bytes) { var p = SizeParts(bytes); return p.Value + p.Unit; }

    public static int DaysBetween(DateTime a, DateTime b) => Math.Max(0, (int)((b - a).TotalSeconds / 86_400));

    public static string Ago(DateTime? date, DateTime now)
    {
        if (date is null) return T("기록 없음", "Never");
        var d = DaysBetween(date.Value, now);
        return d == 0 ? T("오늘", "Today") : T($"{d}일 전", $"{d} days ago");
    }

    public static readonly string[] WeekdaysKo = ["일요일", "월요일", "화요일", "수요일", "목요일", "금요일", "토요일"];
    public static readonly string[] WeekdaysEn = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    static readonly string[] MonthsEn = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    /// 시각만. "밤 10:00", "10:00 PM".
    public static string Clock(int h, int m)
    {
        var h12 = h % 12 == 0 ? 12 : h % 12;
        var clock = $"{h12}:{m:00}";
        return Korean ? $"{(h < 12 ? "오전" : h < 18 ? "오후" : "밤")} {clock}" : $"{clock} {(h < 12 ? "AM" : "PM")}";
    }

    /// "오늘 오전 3:00", "일요일 밤 10:00", "Today 3:00 AM" 처럼 짧게.
    public static string When(DateTime date, DateTime now)
    {
        var time = Clock(date.Hour, date.Minute);
        var days = (int)(date.Date - now.Date).TotalDays;
        string day = days switch
        {
            0 => T("오늘", "Today"),
            -1 => T("어제", "Yesterday"),
            1 => T("내일", "Tomorrow"),
            >= -6 and <= 6 => Korean ? WeekdaysKo[(int)date.DayOfWeek] : WeekdaysEn[(int)date.DayOfWeek],
            _ => Korean ? $"{date.Month}월 {date.Day}일" : $"{MonthsEn[date.Month - 1]} {date.Day}",
        };
        return $"{day} {time}";
    }
}
