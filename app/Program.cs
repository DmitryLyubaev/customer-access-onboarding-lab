using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Npgsql;

await AccessApplication.Build(args).RunAsync();

public static class AccessApplication
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ApplicationName = typeof(AccessApplication).Assembly.GetName().Name
        });
        var lab = LabDatabase.From(builder.Configuration);
        builder.Services.AddSingleton(lab);
        builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(lab.ConnectionString));
        builder.Services.AddSingleton<UserStore>();
        builder.Services.AddHostedService(services => services.GetRequiredService<UserStore>());
        builder.Services.AddRazorPages();
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Cookie.Name = "AccessLab.Session";
            options.LoginPath = "/SignIn";
            options.ExpireTimeSpan = TimeSpan.FromMinutes(20);
            options.SlidingExpiration = false;
            options.Events.OnValidatePrincipal = async context =>
            {
                var organisation = context.Principal?.FindFirstValue(Fixtures.OrganisationClaim);
                var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var store = context.HttpContext.RequestServices.GetRequiredService<UserStore>();
                if (organisation is not null && Guid.TryParse(id, out var userId) &&
                    await store.IsActive(organisation, userId, context.HttpContext.RequestAborted))
                    return;

                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            };
        });
        builder.Services.AddAuthorization();

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/Portal") || context.Request.Path.StartsWithSegments("/SignIn"))
                context.Response.Headers.CacheControl = "no-store";
            await next();
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/", () => Results.Redirect("/Portal"));
        app.MapRazorPages();
        app.MapScimUsers();
        return app;
    }
}
