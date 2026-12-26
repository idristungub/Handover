using System.Globalization;
using Handover.Web.Support;

namespace Handover.Tests;

public class WorkingHoursTests
{
    // 25 May 2026 is a bank holiday Monday.
    private readonly WorkingHours _hours = new([new DateOnly(2026, 5, 25)]);

    // Written in UTC. The UK is one hour ahead in summer.
    private static DateTime Utc(string text) =>
        DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    [Theory]
    [InlineData("2026-01-13 10:00", 4, "2026-01-13 14:00")]   // Fits in one day.
    [InlineData("2026-01-13 13:30", 4, "2026-01-13 17:30")]   // Ends exactly at closing time.
    [InlineData("2026-01-13 16:00", 4, "2026-01-14 11:30")]   // Carries on the next morning.
    [InlineData("2026-01-16 16:30", 4, "2026-01-19 12:00")]   // Friday to Monday.
    [InlineData("2026-01-13 06:00", 4, "2026-01-13 13:00")]   // Raised before opening.
    [InlineData("2026-01-13 20:00", 4, "2026-01-14 13:00")]   // Raised after closing.
    [InlineData("2026-01-17 12:00", 4, "2026-01-19 13:00")]   // Raised on a Saturday.
    [InlineData("2026-05-22 15:30", 4, "2026-05-26 11:00")]   // Over a bank holiday weekend, in summer time.
    [InlineData("2026-03-27 16:30", 4, "2026-03-30 11:00")]   // Over the weekend when the clocks go forward.
    [InlineData("2026-01-12 09:00", 25.5, "2026-01-14 17:30")] // Three whole days.
    public void AddCountsOnlyWorkingTime(string from, double hours, string expected) =>
        Assert.Equal(Utc(expected), _hours.Add(Utc(from), TimeSpan.FromHours(hours)));

    [Theory]
    [InlineData("2026-01-13 10:00", "2026-01-13 12:15", 2.25)]
    [InlineData("2026-01-16 16:30", "2026-01-19 10:00", 2)]
    [InlineData("2026-01-17 10:00", "2026-01-18 15:00", 0)]
    [InlineData("2026-05-22 15:30", "2026-05-26 09:00", 2)]
    public void BetweenCountsOnlyWorkingTime(string from, string to, double hours) =>
        Assert.Equal(TimeSpan.FromHours(hours), _hours.Between(Utc(from), Utc(to)));

    [Fact]
    public void AddAndBetweenAgree()
    {
        var random = new Random(1); // The same "random" values every time.
        for (var i = 0; i < 2000; i++)
        {
            var from = Utc("2026-01-01").AddMinutes(random.Next(60 * 24 * 365));
            var amount = TimeSpan.FromMinutes(random.Next(1, 60 * 60));
            Assert.Equal(amount, _hours.Between(from, _hours.Add(from, amount)));
        }
    }
}
