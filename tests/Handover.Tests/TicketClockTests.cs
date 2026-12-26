using Handover.Web.Support;

namespace Handover.Tests;

public class TicketClockTests
{
    private static readonly DateTime TenOClock = new(2026, 1, 13, 10, 0, 0, DateTimeKind.Utc); // A Tuesday.
    private readonly TicketClock _clock = new(new WorkingHours([]));

    private TicketTimes HighPriority => new(_clock.DueFor(1, TenOClock), null, null); // Due at 14:00.

    [Fact]
    public void WaitingMovesTheDeadlineByTheTimeWaited()
    {
        var waiting = _clock.Wait(HighPriority, TenOClock.AddHours(1));
        var resumed = _clock.Resume(waiting, TenOClock.AddHours(3));
        Assert.Equal(TenOClock.AddHours(6), resumed.DueAtUtc);
        Assert.Null(resumed.WaitingSinceUtc);
    }

    [Fact]
    public void WaitingOvernightOnlyCountsWorkingTime()
    {
        var waiting = _clock.Wait(HighPriority, TenOClock.AddHours(3)); // 13:00, with one hour left.
        // Late enough that the last hour runs into the day after. Moving the deadline by plain clock time would give 18:00.
        var nextDayAtFive = TenOClock.AddDays(1).AddHours(7);
        var resumed = _clock.Resume(waiting, nextDayAtFive);
        Assert.Equal(TimeSpan.FromHours(1), _clock.TimeLeft(resumed, nextDayAtFive));
        Assert.Equal(new DateTime(2026, 1, 15, 9, 30, 0), resumed.DueAtUtc);
    }

    [Fact]
    public void WaitingDoesNotHideThatATicketWasAlreadyLate()
    {
        var waiting = _clock.Wait(HighPriority, TenOClock.AddHours(5)); // One hour late.
        Assert.Equal(TimeSpan.FromHours(-1), _clock.TimeLeft(waiting, TenOClock.AddHours(7)));
        Assert.Equal(TimeSpan.FromHours(-1), _clock.TimeLeft(_clock.Resume(waiting, TenOClock.AddHours(7)), TenOClock.AddHours(7)));
    }

    [Fact]
    public void ResolvingStopsTheClock()
    {
        var resolved = _clock.Resolve(_clock.Wait(HighPriority, TenOClock.AddHours(1)), TenOClock.AddHours(2));
        Assert.Null(resolved.WaitingSinceUtc);
        Assert.Equal(TimeSpan.FromHours(3), _clock.TimeLeft(resolved, TenOClock.AddDays(30)));
    }

    [Fact]
    public void ChangesThatMakeNoSenseAreRefused()
    {
        var waiting = _clock.Wait(HighPriority, TenOClock);
        var resolved = _clock.Resolve(HighPriority, TenOClock);
        Assert.Throws<RuleException>(() => _clock.Wait(waiting, TenOClock));
        Assert.Throws<RuleException>(() => _clock.Resume(HighPriority, TenOClock));
        Assert.Throws<RuleException>(() => _clock.Wait(resolved, TenOClock));
        Assert.Throws<RuleException>(() => _clock.Resolve(resolved, TenOClock));
    }

    [Theory]
    [InlineData(135, "2h 15m left")]
    [InlineData(20, "20m left")]
    [InlineData(-61, "1h 1m overdue")]
    public void TimeLeftIsEasyToRead(int minutes, string expected) =>
        Assert.Equal(expected, TicketClock.Describe(TimeSpan.FromMinutes(minutes)));
}
