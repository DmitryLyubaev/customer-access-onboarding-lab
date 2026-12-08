using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Npgsql;

public sealed class ScimTests
{
    private const string Users = "/scim/v2/Users";
    private const string Person = "avery@staff.example";
    private const string UserSchema = "urn:ietf:params:scim:schemas:core:2.0:User";
    private const string ListSchema = "urn:ietf:params:scim:api:messages:2.0:ListResponse";
    private const string PatchSchema = "urn:ietf:params:scim:api:messages:2.0:PatchOp";
    private static readonly string Lookup = Users + "?filter=" + Uri.EscapeDataString($"userName eq \"{Person}\"");
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task LookupCreateAndRetryKeepOneRecordForTheCustomer()
    {
        await using var lab = await HttpLab.Start();
        using var client = lab.Directory("morrow");
        using var empty = await ReadList(client, Lookup, 0);
        Assert.Empty(empty.RootElement.GetProperty("Resources").EnumerateArray());

        using var created = await Create(client);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var user = await ReadScim(created);
        var id = user.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(Users + "/" + id, created.Headers.Location?.OriginalString);
        Assert.True(user.RootElement.GetProperty("active").GetBoolean());
        using var atLocation = await client.GetAsync(created.Headers.Location, Cancellation);
        Assert.Equal(HttpStatusCode.OK, atLocation.StatusCode);
        using var returned = await ReadScim(atLocation);
        Assert.Equal(id, returned.RootElement.GetProperty("id").GetGuid());

        using var retry = await ReadList(client, Lookup, 1);
        Assert.Equal(id, retry.RootElement.GetProperty("Resources")[0].GetProperty("id").GetGuid());
        using var duplicate = await Create(client, Person.ToUpperInvariant());
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var conflict = await ReadScim(duplicate);
        Assert.Equal("uniqueness", conflict.RootElement.GetProperty("scimType").GetString());

        await using var db = await lab.DataSource.OpenConnectionAsync(Cancellation);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM portal_user WHERE organisation = 'morrow'", db);
        Assert.Equal(1L, await count.ExecuteScalarAsync(Cancellation));
        using var other = lab.Directory("clover");
        using var foreign = await other.GetAsync(created.Headers.Location, Cancellation);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var existing = await ReadList(other, Lookup, 1);
        Assert.NotEqual(id, existing.RootElement.GetProperty("Resources")[0].GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task OnlyTheOwningDirectoryCanDeactivateAndTheInactiveRecordRemainsFindable()
    {
        await using var lab = await HttpLab.Start();
        using var client = lab.Directory("morrow");
        using var other = lab.Directory("clover");
        using var created = await Create(client);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var user = await ReadScim(created);
        var id = user.RootElement.GetProperty("id").GetGuid();

        using var crossTenant = await Deactivate(other, id);
        Assert.Equal(HttpStatusCode.NotFound, crossTenant.StatusCode);
        using var stillActive = await ReadList(client, Lookup, 1);
        Assert.True(stillActive.RootElement.GetProperty("Resources")[0].GetProperty("active").GetBoolean());
        using var unsupported = await Deactivate(client, id, true);
        Assert.Equal(HttpStatusCode.BadRequest, unsupported.StatusCode);

        using var ended = await Deactivate(client, id);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        using var endedUser = await ReadScim(ended);
        Assert.False(endedUser.RootElement.GetProperty("active").GetBoolean());
        using var repeated = await Deactivate(client, id);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);

        using var readBack = await ReadList(client, Lookup, 1);
        var entry = readBack.RootElement.GetProperty("Resources")[0];
        Assert.Equal(id, entry.GetProperty("id").GetGuid());
        Assert.False(entry.GetProperty("active").GetBoolean());
        using var control = await ReadList(other, Lookup, 1);
        Assert.True(control.RootElement.GetProperty("Resources")[0].GetProperty("active").GetBoolean());
    }

    [Fact]
    public async Task PortalClientsCannotUseDirectoryEndpointsWithoutABearerToken()
    {
        await using var lab = await HttpLab.Start();
        using var anonymous = lab.Directory(null);
        using var response = await anonymous.GetAsync(Lookup, Cancellation);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, value => value.Scheme == "Bearer");
    }

    private static Task<HttpResponseMessage> Create(HttpClient client, string userName = Person) =>
        client.PostAsync(Users, JsonContent.Create(new
        {
            schemas = new[] { UserSchema }, userName, displayName = "Avery Field", active = true
        }, new MediaTypeHeaderValue("application/scim+json")), Cancellation);

    private static Task<HttpResponseMessage> Deactivate(HttpClient client, Guid id, bool active = false) =>
        client.PatchAsync(Users + "/" + id, JsonContent.Create(new
        {
            schemas = new[] { PatchSchema }, Operations = new[] { new { op = "Replace", path = "active", value = active } }
        }, new MediaTypeHeaderValue("application/scim+json")), Cancellation);

    private static async Task<JsonDocument> ReadList(HttpClient client, string url, int count)
    {
        using var response = await client.GetAsync(url, Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var list = await ReadScim(response);
        Assert.Equal(ListSchema, list.RootElement.GetProperty("schemas")[0].GetString());
        Assert.Equal(count, list.RootElement.GetProperty("totalResults").GetInt32());
        return list;
    }

    private static async Task<JsonDocument> ReadScim(HttpResponseMessage response)
    {
        Assert.Equal("application/scim+json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
    }

    private sealed class HttpLab(WebApplication app, string schema) : IAsyncDisposable
    {
        public NpgsqlDataSource DataSource { get; } = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("ConnectionStrings__Lab") ??
            "Host=127.0.0.1;Port=15452;Database=access_lab;Username=access_lab;Password=local-access-demo")
        {
            SearchPath = schema
        }.ConnectionString);

        public static async Task<HttpLab> Start()
        {
            var schema = "access_test_" + Guid.NewGuid().ToString("N");
            var app = AccessApplication.Build(["--urls", "http://127.0.0.1:0", "--Lab:Schema", schema]);
            await app.StartAsync(Cancellation);
            return new HttpLab(app, schema);
        }

        public HttpClient Directory(string? organisation)
        {
            var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            if (organisation is not null)
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", organisation + "-directory-local");
            return client;
        }

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
            await DataSource.DisposeAsync();
        }
    }
}
