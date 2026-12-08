using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccessLab.Pages;

public sealed class SignInModel : PageModel
{
    [BindProperty] public string? Organisation { get; set; } = "morrow";
    [BindProperty] public string? UserName { get; set; }
    [BindProperty] public string? Password { get; set; }
    public string? Message { get; private set; }

    public async Task<IActionResult> OnPostAsync()
    {
        var organisation = Fixtures.Organisations.SingleOrDefault(item => item.Key == Organisation);
        var store = HttpContext.RequestServices.GetRequiredService<UserStore>();
        var user = organisation is not null && organisation.DemoPassword == Password &&
            string.Equals(UserName?.Trim(), Fixtures.UserName, StringComparison.OrdinalIgnoreCase)
            ? await store.Find(organisation.Key, Fixtures.UserName, HttpContext.RequestAborted)
            : null;
        if (organisation is null || user is not { Active: true })
        {
            Message = "No active portal access for this demo sign-in.";
            return Page();
        }

        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.DisplayName),
            new Claim(Fixtures.OrganisationClaim, organisation.Key),
        ], CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
        return RedirectToPage("/Portal");
    }
}
