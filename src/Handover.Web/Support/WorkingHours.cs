namespace Handover.Web.Support;

/// <summary>
/// Does sums in working time: 9:00 to 17:30 UK time, Monday to Friday, except bank holidays.
/// Times go in and come out in UTC.
/// </summary>
public class WorkingHours(IEnumerable<DateOnly> bankHolidays)
{
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
    private static readonly TimeSpan Opens = new(9, 0, 0);
    private static readonly TimeSpan Closes = new(17, 30, 0);
    private readonly HashSet<DateOnly> _bankHolidays = [.. bankHolidays];

    public static readonly TimeSpan Day = Closes - Opens;

    /// <summary>The moment when this much working time has passed.</summary>
    public DateTime Add(DateTime utc, TimeSpan workingTime)
    {
        if (workingTime <= TimeSpan.Zero) return utc;

        var local = ToLocal(utc);
        while (true)
        {
            if (IsWorkingDay(local) && local.TimeOfDay < Closes)
            {
                if (local.TimeOfDay < Opens) local = local.Date + Opens;
                var leftToday = Closes - local.TimeOfDay;
                if (workingTime <= leftToday) return ToUtc(local + workingTime);
                workingTime -= leftToday;
            }
            local = local.Date.AddDays(1);
        }
    }

    /// <summary>How much working time lies between two moments.</summary>
    public TimeSpan Between(DateTime fromUtc, DateTime toUtc)
    {
        DateTime from = ToLocal(fromUtc), to = ToLocal(toUtc);
        var total = TimeSpan.Zero;
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
        {
            if (!IsWorkingDay(day)) continue;
            var start = from > day + Opens ? from : day + Opens;
            var end = to < day + Closes ? to : day + Closes;
            if (end > start) total += end - start;
        }
        return total;
    }

    private bool IsWorkingDay(DateTime local) =>
        local.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !_bankHolidays.Contains(DateOnly.FromDateTime(local));

    // The clocks change at 1am on a Sunday, which is never working time, so these conversions are safe.
    private static DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), London);
    private static DateTime ToUtc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), London);
}
