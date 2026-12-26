namespace Handover.Web.Support;

/// <summary>The three times that decide whether a ticket is on time.</summary>
public record TicketTimes(DateTime DueAtUtc, DateTime? WaitingSinceUtc, DateTime? ResolvedAtUtc);

public class RuleException(string message) : Exception(message);

/// <summary>The rules for deadlines. The clock stops while we wait for the client, so the deadline moves back by the same amount.</summary>
public class TicketClock(WorkingHours hours)
{
    public static TimeSpan TargetFor(int priority) => priority switch
    {
        1 => TimeSpan.FromHours(4),
        2 => WorkingHours.Day,
        3 => WorkingHours.Day * 3,
        _ => throw new ArgumentOutOfRangeException(nameof(priority))
    };

    public DateTime DueFor(int priority, DateTime raisedAtUtc) => hours.Add(raisedAtUtc, TargetFor(priority));

    public TicketTimes Wait(TicketTimes ticket, DateTime nowUtc)
    {
        if (ticket.ResolvedAtUtc is not null) throw new RuleException("That ticket is already resolved.");
        if (ticket.WaitingSinceUtc is not null) throw new RuleException("That ticket is already waiting for the client.");
        return ticket with { WaitingSinceUtc = nowUtc };
    }

    public TicketTimes Resume(TicketTimes ticket, DateTime nowUtc)
    {
        if (ticket.WaitingSinceUtc is not { } since) throw new RuleException("That ticket is not waiting for the client.");
        return ticket with { DueAtUtc = hours.Add(ticket.DueAtUtc, hours.Between(since, nowUtc)), WaitingSinceUtc = null };
    }

    public TicketTimes Resolve(TicketTimes ticket, DateTime nowUtc)
    {
        if (ticket.ResolvedAtUtc is not null) throw new RuleException("That ticket is already resolved.");
        if (ticket.WaitingSinceUtc is not null) ticket = Resume(ticket, nowUtc);
        return ticket with { ResolvedAtUtc = nowUtc };
    }

    /// <summary>Working time left before the deadline. Negative means overdue.</summary>
    public TimeSpan TimeLeft(TicketTimes ticket, DateTime nowUtc)
    {
        // A stopped clock shows the time that was left when it stopped.
        var at = ticket.ResolvedAtUtc ?? ticket.WaitingSinceUtc ?? nowUtc;
        return at <= ticket.DueAtUtc ? hours.Between(at, ticket.DueAtUtc) : -hours.Between(ticket.DueAtUtc, at);
    }

    public static string Describe(TimeSpan timeLeft)
    {
        var minutes = (int)Math.Abs(timeLeft.TotalMinutes);
        var amount = minutes >= 60 ? $"{minutes / 60}h {minutes % 60}m" : $"{minutes}m";
        return timeLeft < TimeSpan.Zero ? $"{amount} overdue" : $"{amount} left";
    }
}
