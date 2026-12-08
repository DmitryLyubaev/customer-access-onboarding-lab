using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccessLab.Pages;

[Authorize]
public sealed class PortalModel : PageModel
{
    public string OrganisationName => Fixtures.Organisations.Single(
        organisation => organisation.Key == User.FindFirstValue(Fixtures.OrganisationClaim)).Name;
}
