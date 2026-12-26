using System.ComponentModel.DataAnnotations;
using Handover.Web.Data;
using Handover.Web.Models;
using Handover.Web.Support;
using Microsoft.AspNetCore.Mvc;

namespace Handover.Web.Controllers;

/// <summary>Setting clients up, and handing them over to support when they go live.</summary>
public class ClientsController(HandoverDb db, TimeProvider time) : Controller
{
    private DateTime NowUtc => time.GetUtcNow().UtcDateTime;

    public async Task<IActionResult> Index() => View(await db.GetClientsAsync());

    public async Task<IActionResult> Details(int id) =>
        await db.GetClientAsync(id) is { } client ? View(client) : NotFound();

    public IActionResult Create() => View(new NewClientForm());

    [HttpPost]
    public async Task<IActionResult> Create(NewClientForm form)
    {
        if (!ModelState.IsValid) return View(form);
        try
        {
            return RedirectToAction(nameof(Details), new { id = await db.AddClientAsync(form) });
        }
        catch (RuleException error)
        {
            ModelState.AddModelError(nameof(form.Name), error.Message);
            return View(form);
        }
    }

    [HttpPost]
    public async Task<IActionResult> SaveSettings(int id, List<SettingAnswer> settings)
    {
        if (!ModelState.IsValid) throw new RuleException("An answer can be up to 200 characters.");
        await db.SaveSettingsAsync(id, settings, NowUtc, User.Identity!.Name!);
        TempData["Message"] = "Settings saved.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> GoLive(int id, [Required, StringLength(100)] string signedOffBy)
    {
        if (!ModelState.IsValid) throw new RuleException("Enter the name of the person at the client who signed it off.");
        await db.GoLiveAsync(id, signedOffBy.Trim(), UkTime.From(NowUtc).Date);
        TempData["Message"] = "The client is live and support can see their settings.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
