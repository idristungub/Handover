using Handover.Web.Data;
using Handover.Web.Models;
using Handover.Web.Support;
using Microsoft.AspNetCore.Mvc;

namespace Handover.Web.Controllers;

public class TicketsController(HandoverDb db, TimeProvider time) : Controller
{
    private DateTime NowUtc => time.GetUtcNow().UtcDateTime;

    /// <summary>The page is empty until board.js fetches BoardData.</summary>
    public IActionResult Index() => View();

    public async Task<IActionResult> BoardData()
    {
        var clock = new TicketClock(await db.GetWorkingHoursAsync());
        var now = NowUtc;
        return Json((await db.GetBoardAsync()).Select(t =>
        {
            var left = clock.TimeLeft(t.Times, now);
            return new
            {
                t.TicketId, t.Title, t.Priority, t.ClientName, t.Status,
                Due = UkTime.Show(t.DueAtUtc),
                TimeLeft = TicketClock.Describe(left),
                IsOverdue = left < TimeSpan.Zero,
                IsWaiting = t.WaitingSinceUtc is not null
            };
        }));
    }

    public async Task<IActionResult> Details(int id)
    {
        if (await db.GetTicketAsync(id) is not { } details) return NotFound();
        var clock = new TicketClock(await db.GetWorkingHoursAsync());
        return View(new TicketPage(details, clock.TimeLeft(details.Ticket.Times, NowUtc)));
    }

    public async Task<IActionResult> Create(int? clientId) => await CreateView(new NewTicketForm { ClientId = clientId });

    [HttpPost]
    public async Task<IActionResult> Create(NewTicketForm form)
    {
        if (!ModelState.IsValid) return await CreateView(form);
        var now = NowUtc;
        var clock = new TicketClock(await db.GetWorkingHoursAsync());
        try
        {
            var id = await db.AddTicketAsync(form, now, clock.DueFor(form.Priority!.Value, now), User.Identity!.Name!);
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (RuleException error)
        {
            ModelState.AddModelError(nameof(form.ClientId), error.Message);
            return await CreateView(form);
        }
    }

    [HttpPost]
    public Task<IActionResult> Wait(int id, TicketUpdateForm form) => Update(id, form, clock => clock.Wait, "Asked the client: ");

    [HttpPost]
    public Task<IActionResult> Resume(int id, TicketUpdateForm form) => Update(id, form, clock => clock.Resume, "Client replied: ");

    [HttpPost]
    public Task<IActionResult> Resolve(int id, TicketUpdateForm form) => Update(id, form, clock => clock.Resolve, "Resolved: ");

    [HttpPost]
    public async Task<IActionResult> AddNote(int id, TicketUpdateForm form)
    {
        if (!ModelState.IsValid) throw new RuleException("Write a note of up to 2,000 characters.");
        await db.AddNoteAsync(id, form.Note.Trim(), NowUtc, User.Identity!.Name!);
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<IActionResult> Update(int id, TicketUpdateForm form,
        Func<TicketClock, Func<TicketTimes, DateTime, TicketTimes>> change, string prefix)
    {
        // The prefix is added to the note, so leave room for it.
        if (!ModelState.IsValid || form.Note.Length + prefix.Length > 2000)
            throw new RuleException("Write a note of up to 1,900 characters explaining the change.");
        if (await db.GetTicketAsync(id) is not { } details) return NotFound();

        var clock = new TicketClock(await db.GetWorkingHoursAsync());
        var now = NowUtc;
        var times = change(clock)(details.Ticket.Times, now);
        await db.UpdateTicketAsync(id, ParseVersion(form.Version), times, prefix + form.Note.Trim(), now, User.Identity!.Name!);
        TempData["Message"] = "Ticket updated.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private static byte[] ParseVersion(string text)
    {
        var bytes = new byte[8];
        return Convert.TryFromBase64String(text, bytes, out var length) && length == 8
            ? bytes : throw new RuleException("Reload the page and try again.");
    }

    private async Task<IActionResult> CreateView(NewTicketForm form)
    {
        ViewBag.Clients = (await db.GetClientsAsync()).Where(c => c.IsLive).ToList();
        return View(form);
    }
}
