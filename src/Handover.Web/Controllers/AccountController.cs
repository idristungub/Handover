using System.Security.Claims;
using Handover.Web.Data;
using Handover.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Handover.Web.Controllers;

public class AccountController(HandoverDb db) : Controller
{
    private static readonly PasswordHasher<string> Hasher = new();
    private static readonly string UnknownUserHash = Hasher.HashPassword("", Guid.NewGuid().ToString());

    [AllowAnonymous]
    public IActionResult Login(string? returnUrl) => View(new LoginForm());

    [HttpPost, AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginForm form, string? returnUrl)
    {
        if (!ModelState.IsValid) return View(form);

        var hash = await db.GetPasswordHashAsync(form.UserName);
        // Unknown names check a hash too, so they take as long as a wrong password.
        var result = Hasher.VerifyHashedPassword("", hash ?? UnknownUserHash, form.Password);
        if (hash is null || result == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError("", "The user name or password is wrong.");
            return View(form);
        }

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, form.UserName)], CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity));
        // LocalRedirect refuses other websites, so a link cannot use our login page to send people somewhere else.
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Tickets");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }
}
