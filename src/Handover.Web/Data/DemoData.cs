using Handover.Web.Models;
using Handover.Web.Support;

namespace Handover.Web.Data;

/// <summary>Invented clients and tickets for trying the program out. Uses the same code as the website, so the deadlines are real.</summary>
public static class DemoData
{
    public static async Task LoadAsync(HandoverDb db, DateTime nowUtc)
    {
        if ((await db.GetClientsAsync()).Count > 0) return;

        var clock = new TicketClock(await db.GetWorkingHoursAsync());
        var today = nowUtc.Date;

        var harbour = await AddClientAsync("Harbour Lettings", "Priya Nair", -60, "Tom Reid",
            "harbour.example.com", "Single sign-on", "Tom Reid, 01632 960111", "Weekly file from their HR system", "7 years", "Blue logo", "Office closes at 3pm on Fridays");
        var northgate = await AddClientAsync("Northgate Training", "Priya Nair", -25, "Alice Moore",
            "northgate.example.com", "Password", "Alice Moore, 01632 960222", "Entered by hand", "3 years");
        await AddClientAsync("Willow Housing", "Sam Okafor", 14, null, "willow.example.com", "Single sign-on", "Jan Patel, 01632 960333");
        await AddClientAsync("Peak Cycles", "Sam Okafor", 40, null);

        // The kind of change support needs to know about.
        await db.SaveSettingsAsync(harbour, [new SettingAnswer { SettingId = 2, Value = "Single sign-on, moved to a new provider" }], nowUtc.AddDays(-6), "sam");

        await AddTicketAsync(harbour, 1, 5, "Nobody can sign in", "All staff see an error page after entering their email address.");
        await AddTicketAsync(harbour, 3, 7, "How do I export a report?", "The new office manager would like a monthly list of tenants.");
        var waiting = await AddTicketAsync(northgate, 2, 4, "Course dates are a day early", "Two courses show the wrong start date. Others look right.");
        await AddTicketAsync(northgate, 3, 1, "Add a second administrator", "Alice needs cover while she is away.");

        var ticket = (await db.GetTicketAsync(waiting))!.Ticket;
        var askedAt = ticket.RaisedAtUtc.AddMinutes(50);
        await db.UpdateTicketAsync(waiting, ticket.Version, clock.Wait(ticket.Times, askedAt), "Asked the client: which two courses, please?", askedAt, "priya");

        async Task<int> AddClientAsync(string name, string manager, int goLiveInDays, string? signedOffBy, params string[] answers)
        {
            var goLive = today.AddDays(goLiveInDays);
            var id = await db.AddClientAsync(new NewClientForm { Name = name, AccountManager = manager, TargetGoLiveOn = goLive });
            await db.SaveSettingsAsync(id, answers.Select((value, i) => new SettingAnswer { SettingId = i + 1, Value = value }), nowUtc.AddDays(Math.Min(goLiveInDays, 0) - 10), "priya");
            if (signedOffBy is not null) await db.GoLiveAsync(id, signedOffBy, goLive);
            return id;
        }

        Task<int> AddTicketAsync(int clientId, int priority, int daysAgo, string title, string description)
        {
            var raisedAt = nowUtc.AddDays(-daysAgo);
            return db.AddTicketAsync(new NewTicketForm { ClientId = clientId, Priority = priority, Title = title, Description = description },
                raisedAt, clock.DueFor(priority, raisedAt), "sam");
        }
    }
}
