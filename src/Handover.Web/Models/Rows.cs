using Handover.Web.Support;

namespace Handover.Web.Models;

// What the stored procedures return.

public class ClientRow
{
    public int ClientId { get; init; }
    public string Name { get; init; } = "";
    public string AccountManager { get; init; } = "";
    public DateTime TargetGoLiveOn { get; init; }
    public DateTime? WentLiveOn { get; init; }
    public string? SignedOffBy { get; init; }
    public int RequiredCount { get; init; }
    public int DoneCount { get; init; }
    public int OpenTickets { get; init; }
    public bool IsLive => WentLiveOn is not null;
}

public class SettingRow
{
    public int SettingId { get; init; }
    public string Name { get; init; } = "";
    public string HelpText { get; init; } = "";
    public bool IsRequired { get; init; }
    public string? Value { get; init; }
}

public class SettingChangeRow
{
    public string SettingName { get; init; } = "";
    public string? OldValue { get; init; }
    public string? NewValue { get; init; }
    public string ChangedBy { get; init; } = "";
    public DateTime ChangedAtUtc { get; init; }
}

public class TicketRow
{
    public int TicketId { get; init; }
    public int ClientId { get; init; }
    public string ClientName { get; init; } = "";
    public string AccountManager { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public int Priority { get; init; }
    public string RaisedBy { get; init; } = "";
    public DateTime RaisedAtUtc { get; init; }
    public DateTime DueAtUtc { get; init; }
    public DateTime? WaitingSinceUtc { get; init; }
    public DateTime? ResolvedAtUtc { get; init; }
    public byte[] Version { get; init; } = [];

    public TicketTimes Times => new(DueAtUtc, WaitingSinceUtc, ResolvedAtUtc);
    public string Status => ResolvedAtUtc is not null ? "Resolved" : WaitingSinceUtc is not null ? "Waiting for client" : "Open";
}

public class NoteRow
{
    public string Body { get; init; } = "";
    public string Author { get; init; } = "";
    public DateTime CreatedAtUtc { get; init; }
}

public record ClientDetails(ClientRow Client, IReadOnlyList<SettingRow> Settings, IReadOnlyList<SettingChangeRow> Changes, IReadOnlyList<TicketRow> Tickets);

public record TicketDetails(TicketRow Ticket, IReadOnlyList<SettingRow> Settings, IReadOnlyList<SettingChangeRow> Changes, IReadOnlyList<NoteRow> Notes);

public record TicketPage(TicketDetails Details, TimeSpan TimeLeft);
