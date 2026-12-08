using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

internal static class ScimUsers
{
    private const string UsersPath = "/scim/v2/Users";
    private const string UserSchema = "urn:ietf:params:scim:schemas:core:2.0:User";
    private const string ListSchema = "urn:ietf:params:scim:api:messages:2.0:ListResponse";
    private const string PatchSchema = "urn:ietf:params:scim:api:messages:2.0:PatchOp";
    private const string ErrorSchema = "urn:ietf:params:scim:api:messages:2.0:Error";

    public static void MapScimUsers(this WebApplication app)
    {
        var users = app.MapGroup(UsersPath);
        users.AddEndpointFilter(async (invocation, next) =>
        {
            var context = invocation.HttpContext;
            var organisation = DirectoryOrganisation(context.Request);
            if (organisation is null)
            {
                context.Response.Headers.WWWAuthenticate = "Bearer";
                return Error(401, "Supply a valid directory fixture token.");
            }
            context.Items[typeof(Organisation)] = organisation.Key;
            return await next(invocation);
        });
        users.MapGet("", Lookup);
        users.MapGet("/{id:guid}", GetUser);
        users.MapPost("", Create);
        users.MapPatch("/{id:guid}", Deactivate);
    }

    private static async Task<IResult> GetUser(HttpContext context, Guid id, UserStore store)
    {
        var user = await store.FindById(OrganisationKey(context), id, context.RequestAborted);
        return user is null ? Error(404, "User could not be found in this organisation.") : Scim(Resource(user));
    }

    private static async Task<IResult> Lookup(HttpContext context, UserStore store)
    {
        var filters = context.Request.Query["filter"];
        if (filters.Count != 1 || FilterUserName(filters[0]) is not string userName)
            return Error(400, "Use the userName eq filter with one quoted value.", "invalidFilter");

        var user = await store.Find(OrganisationKey(context), userName, context.RequestAborted);
        return Scim(new ListResponse([ListSchema], user is null ? 0 : 1, user is null ? [] : [Resource(user)]));
    }

    private static async Task<IResult> Create(HttpContext context, UserStore store)
    {
        var input = await ReadBody<CreateUser>(context);
        if (input?.Schemas?.Contains(UserSchema) != true || !ValidText(input.UserName) ||
            (input.DisplayName is not null && !ValidText(input.DisplayName)) || input.Active is false)
            return Error(400, "Supply a SCIM User with userName and active true.", "invalidValue");

        var user = await store.Create(OrganisationKey(context), input.UserName!, input.DisplayName ?? input.UserName!,
            context.RequestAborted);
        if (user is null) return Error(409, "This organisation already has that userName.", "uniqueness");
        context.Response.Headers.Location = Location(user.Id);
        return Scim(Resource(user), 201);
    }

    private static async Task<IResult> Deactivate(HttpContext context, Guid id, UserStore store)
    {
        var input = await ReadBody<PatchUser>(context);
        if (input?.Schemas?.Contains(PatchSchema) != true || input.Operations is not [{ } operation] ||
            !string.Equals(operation.Op, "replace", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(operation.Path, "active", StringComparison.OrdinalIgnoreCase) ||
            operation.Value.ValueKind != JsonValueKind.False)
            return Error(400, "Use one PatchOp to replace active with false.", "invalidValue");

        var user = await store.Deactivate(OrganisationKey(context), id, context.RequestAborted);
        return user is null ? Error(404, "User could not be found in this organisation.") : Scim(Resource(user));
    }

    private static Organisation? DirectoryOrganisation(HttpRequest request)
    {
        if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization.ToString(), out var header) ||
            !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase))
            return null;
        return Fixtures.Organisations.SingleOrDefault(organisation => organisation.DirectoryToken == header.Parameter);
    }

    private static string OrganisationKey(HttpContext context) => (string)context.Items[typeof(Organisation)]!;

    private static string? FilterUserName(string? filter)
    {
        const string prefix = "userName eq ";
        if (filter is null || filter.Length > 600 || !filter.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;
        try
        {
            var value = JsonSerializer.Deserialize<string>(filter[prefix.Length..]);
            return ValidText(value) ? value : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool ValidText(string? value) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 254 && !value.Any(char.IsControl);

    private static async Task<T?> ReadBody<T>(HttpContext context) where T : class
    {
        if (!context.Request.HasJsonContentType()) return null;
        try { return await context.Request.ReadFromJsonAsync<T>(context.RequestAborted); }
        catch (JsonException) { return null; }
    }

    private static string Location(Guid id) => $"{UsersPath}/{id}";

    private static object Resource(PortalUser user) => new
    {
        schemas = new[] { UserSchema },
        user.Id,
        user.UserName,
        user.DisplayName,
        user.Active,
        meta = new { resourceType = "User", location = Location(user.Id) }
    };

    private static IResult Scim(object value, int status = 200) =>
        Results.Json(value, contentType: "application/scim+json", statusCode: status);

    private static IResult Error(int status, string detail, string? scimType = null) =>
        Scim(new ScimError([ErrorSchema], status.ToString(System.Globalization.CultureInfo.InvariantCulture), detail, scimType), status);

    private sealed record CreateUser(string[]? Schemas, string? UserName, string? DisplayName, bool? Active);
    private sealed record PatchUser(string[]? Schemas, PatchOperation?[]? Operations);
    private sealed record PatchOperation(string? Op, string? Path, JsonElement Value);
    private sealed record ListResponse(string[] Schemas, int TotalResults,
        [property: JsonPropertyName("Resources")] object[] Resources)
    {
        public int StartIndex => 1;
        public int ItemsPerPage => Resources.Length;
    }
    private sealed record ScimError(string[] Schemas, string Status, string Detail,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ScimType);
}
