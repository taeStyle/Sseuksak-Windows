// 언제 검사할지, 청소할 때인지.
using static Sseuksak.Core.L;

namespace Sseuksak.Core;

public enum Every { Daily, Weekly, Monthly }

public static class Everys
{
    public static string Name(this Every e) => e switch
    {
        Every.Daily => T("매일", "Every day"),
        Every.Weekly => T("매주", "Every week"),
        _ => T("매달 1일", "Monthly (1st)"),
    };
}

public sealed record Schedule(Every Every = Every.Weekly, int Weekday = 1, int Hour = 22, int Minute = 0)
{
    /// Weekday: 1 = 일요일 … 7 = 토요일 (맥과 같다).
    /// date 보다 뒤(같은 시각은 제외)의 가장 가까운 검사 시각.
    public DateTime Next(DateTime after)
    {
        var day = after.Date;
        for (int i = 0; i < 400; i++, day = day.AddDays(1))
        {
            bool ok = Every switch
            {
                Every.Daily => true,
                Every.Weekly => (int)day.DayOfWeek == Math.Clamp(Weekday, 1, 7) - 1,
                _ => day.Day == 1,
            };
            if (!ok) continue;
            var t = day.AddHours(Hour).AddMinutes(Minute);
            if (t > after) return t;
        }
        return after.AddDays(1);
    }

    public string Signature => $"{Every}-{Weekday}-{Hour}-{Minute}";
}

public enum DueReason { PiledUp, LowDisk, LongTime }

public static class Due
{
    public const double LowDiskFraction = 0.10;
    public const double StaleDays = 30;
    /// 한 달이 지났어도 이만큼은 쌓여야 알린다.
    public const long StaleMinimum = 500_000_000;

    /// 정리할 공간이 기준을 넘거나, 남은 공간이 10% 아래이거나, 마지막 청소 후 30일이 지나고 뭔가 쌓였을 때.
    /// lastClean 이 없으면 처음 켠 날부터 센다.
    public static List<DueReason> Reasons(long reclaimable, long free, long total, DateTime? lastClean, DateTime firstRun, DateTime now, long threshold)
    {
        var r = new List<DueReason>();
        if (reclaimable >= threshold) r.Add(DueReason.PiledUp);
        if (total > 0 && (double)free / total < LowDiskFraction) r.Add(DueReason.LowDisk);
        var since = lastClean ?? firstRun;
        if ((now - since).TotalSeconds > StaleDays * 86_400 && reclaimable >= StaleMinimum) r.Add(DueReason.LongTime);
        return r;
    }

    /// 배터리로 돌고 20% 아래면 검사를 미룬다.
    public static bool ShouldPostpone(int? battery, bool charging) => battery is { } b && !charging && b < 20;

    /// 처음부터 골라 둘 항목. 임시 파일·캐시·개발 도구는 다시 생기는 것이라 안전하고,
    /// 설치 파일은 2주가 지나 이미 설치했을 만한 것만 고른다. 휴지통, 직접 골라야 하는 것은 고르지 않는다.
    public static bool Preselected(Item item, DateTime now) => item.Kind switch
    {
        Kind.RecycleBin => false,
        Kind.Installer => (item.Modified ?? now) < now.AddDays(-14),
        _ => !item.Kind.Category().UserPicks(),
    };
}

public enum TickAction { None, Rescheduled, Postponed, Scan }

public static class Ticker
{
    /// 1분마다 부른다. 일정을 바꿨으면 다시 정하고, 정한 시각이 지났으면 검사하되 배터리가 모자라면 한 시간 미룬다.
    public static TickAction Tick(AppSettings s, DateTime now, Power power)
    {
        if (s.ScheduleSig != s.Schedule.Signature || s.NextScan is null)
        {
            s.ScheduleSig = s.Schedule.Signature;
            s.NextScan = s.Schedule.Next(now);
            return TickAction.Rescheduled;
        }
        if (now < s.NextScan) return TickAction.None;
        if (Due.ShouldPostpone(power.Battery, power.Charging))
        {
            s.NextScan = now.AddHours(1);
            return TickAction.Postponed;
        }
        s.NextScan = s.Schedule.Next(now);
        return TickAction.Scan;
    }
}
