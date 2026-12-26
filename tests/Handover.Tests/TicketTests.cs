using System.Net.Http.Json;
using System.Text.Json;

namespace Handover.Tests;

public class TicketTests(TestSite site) : IClassFixture<TestSite>
{
    private string VersionOf(int ticket) =>
        Convert.ToBase64String(site.Query<byte[]>("SELECT CAST(Version AS BINARY(8)) FROM dbo.Ticket WHERE TicketId = @ticket", new { ticket }));

    private async Task<string> Submit(int ticket, string action, string? version = null, string note = "A note") =>
        await TestSite.TextOf(await TestSite.PostAsync(await site.SamAsync(), $"/Tickets/Details/{ticket}", $"/Tickets/{action}/{ticket}",
            ("Version", version ?? VersionOf(ticket)), ("Note", note)));

    [Fact]
    public async Task ANewTicketGetsItsDeadlineAndShowsHowTheClientIsSetUp()
    {
        var client = site.AddClient("Tickets Ltd", isLive: true);
        site.Query<int>("INSERT dbo.ClientSetting VALUES (@client, 7, 'Closed on Fridays'); SELECT 1", new { client });

        var page = await TestSite.TextOf(await TestSite.PostAsync(await site.SamAsync(), "/Tickets/Create", "/Tickets/Create",
            ("ClientId", $"{client}"), ("Title", "Broken"), ("Description", "It broke"), ("Priority", "1")));

        Assert.Contains("4h 0m left", page);
        Assert.Contains("Due Tue 13 Jan, 14:00", page);
        Assert.Contains("Closed on Fridays", page);
    }

    [Fact]
    public async Task ATicketNeedsALiveClient()
    {
        var client = site.AddClient("Not Live Ltd");
        var page = await TestSite.TextOf(await TestSite.PostAsync(await site.SamAsync(), "/Tickets/Create", "/Tickets/Create",
            ("ClientId", $"{client}"), ("Title", "Early"), ("Description", "Too early"), ("Priority", "1")));
        Assert.Contains("only be raised for live clients", page);
    }

    [Fact]
    public async Task ATicketCanWaitResumeAndBeResolved()
    {
        var ticket = site.AddTicket(site.AddClient("Steps Ltd", isLive: true));
        Assert.Contains("The clock is stopped", await Submit(ticket, "Wait", note: "Which page?"));
        Assert.Contains("Client replied: The home page", await Submit(ticket, "Resume", note: "The home page"));
        Assert.Contains("Resolved: Fixed it", await Submit(ticket, "Resolve", note: "Fixed it"));
        Assert.Contains("already resolved", await Submit(ticket, "Resolve"));
    }

    [Fact]
    public async Task AChangeMadeFromAnOldPageIsRefused()
    {
        var ticket = site.AddTicket(site.AddClient("Two People Ltd", isLive: true));
        var seenByBoth = VersionOf(ticket);

        Assert.Contains("Ticket updated.", await Submit(ticket, "Wait", seenByBoth));
        Assert.Contains("Someone else changed this ticket", await Submit(ticket, "Resolve", seenByBoth, "Overwrites the first person"));

        Assert.Equal(1, site.Query<int>("SELECT COUNT(*) FROM dbo.TicketNote WHERE TicketId = @ticket", new { ticket }));
        Assert.Equal(1, site.Query<int>("SELECT COUNT(*) FROM dbo.Ticket WHERE TicketId = @ticket AND ResolvedAtUtc IS NULL", new { ticket }));
    }

    [Fact]
    public async Task ChangingATicketNeedsANote()
    {
        var ticket = site.AddTicket(site.AddClient("Notes Ltd", isLive: true));
        Assert.Contains("explaining the change", await Submit(ticket, "Resolve", note: ""));
        Assert.Contains("Reload the page", await Submit(ticket, "Resolve", version: "nonsense"));
    }

    [Fact]
    public async Task TheBoardListsUnresolvedTicketsWithTimeLeft()
    {
        var client = site.AddClient("Board Ltd", isLive: true);
        int open = site.AddTicket(client), resolved = site.AddTicket(client);
        await Submit(resolved, "Resolve");

        var tickets = await (await site.SamAsync()).GetFromJsonAsync<JsonElement[]>("/Tickets/BoardData");
        Assert.DoesNotContain(tickets!, t => t.GetProperty("ticketId").GetInt32() == resolved);
        var row = tickets!.Single(t => t.GetProperty("ticketId").GetInt32() == open);
        Assert.Equal("3h 0m left", row.GetProperty("timeLeft").GetString());
        Assert.False(row.GetProperty("isOverdue").GetBoolean());
    }

    [Fact]
    public async Task TextFromUsersIsNeverRunAsHtml()
    {
        var ticket = site.AddTicket(site.AddClient("Html Ltd", isLive: true), "<script>alert(1)</script>");
        Assert.DoesNotContain("<script>alert", await (await site.SamAsync()).GetStringAsync($"/Tickets/Details/{ticket}"));
    }
}
