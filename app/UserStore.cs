using System.Text.RegularExpressions;
using Npgsql;

internal sealed record LabDatabase(string ConnectionString, string Schema)
{
    public static LabDatabase From(IConfiguration configuration)
    {
        var schema = configuration["Lab:Schema"] ?? "access_demo";
        if (!Regex.IsMatch(schema, @"\A[a-z][a-z0-9_]{0,62}\z", RegexOptions.CultureInvariant))
            throw new InvalidOperationException("Lab:Schema must be a simple lowercase identifier.");

        var connectionString = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("Lab") ??
            "Host=127.0.0.1;Port=15452;Database=access_lab;Username=access_lab;Password=local-access-demo")
        {
            SearchPath = schema
        };
        return new LabDatabase(connectionString.ConnectionString, schema);
    }
}

internal sealed record PortalUser(Guid Id, string UserName, string DisplayName, bool Active);

internal sealed class UserStore(NpgsqlDataSource dataSource, LabDatabase lab) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellation)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellation);
        await using var transaction = await connection.BeginTransactionAsync(cancellation);
        await using var advisoryLock = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext($1))", connection, transaction);
        AddParameters(advisoryLock, "access-lab:" + lab.Schema);
        await advisoryLock.ExecuteNonQueryAsync(cancellation);

        // The schema is a validated lowercase identifier.
        await using var create = new NpgsqlCommand($"""
            CREATE SCHEMA IF NOT EXISTS "{lab.Schema}";
            CREATE TABLE IF NOT EXISTS portal_user (
                organisation text NOT NULL,
                id uuid NOT NULL,
                user_name text NOT NULL,
                user_name_key text NOT NULL,
                display_name text NOT NULL,
                active boolean NOT NULL,
                PRIMARY KEY (organisation, id),
                UNIQUE (organisation, user_name_key)
            );
            """, connection, transaction);
        await create.ExecuteNonQueryAsync(cancellation);

        await using var seed = new NpgsqlCommand("""
            INSERT INTO portal_user (organisation, id, user_name, user_name_key, display_name, active)
            VALUES ($1, $2, $3, $4, $5, true)
            ON CONFLICT (organisation, user_name_key) DO NOTHING
            """, connection, transaction);
        AddParameters(seed, Fixtures.Clover.Key, Guid.Parse("32ca3e76-0d50-4e97-b568-751a6fbc7f59"),
            Fixtures.UserName, UserNameKey(Fixtures.UserName), "Avery Reed");
        await seed.ExecuteNonQueryAsync(cancellation);
        await transaction.CommitAsync(cancellation);
    }

    public Task StopAsync(CancellationToken cancellation) => Task.CompletedTask;

    public Task<PortalUser?> Find(string organisation, string userName, CancellationToken cancellation) =>
        ReadUser("""
            SELECT id, user_name, display_name, active
            FROM portal_user WHERE organisation = $1 AND user_name_key = $2
            """, cancellation, organisation, UserNameKey(userName));

    public Task<PortalUser?> Create(string organisation, string userName, string displayName, CancellationToken cancellation) =>
        ReadUser("""
            INSERT INTO portal_user (organisation, id, user_name, user_name_key, display_name, active)
            VALUES ($1, $2, $3, $4, $5, true)
            ON CONFLICT (organisation, user_name_key) DO NOTHING
            RETURNING id, user_name, display_name, active
            """, cancellation, organisation, Guid.NewGuid(), userName.Trim(), UserNameKey(userName), displayName.Trim());

    public Task<PortalUser?> FindById(string organisation, Guid id, CancellationToken cancellation) =>
        ReadUser("""
            SELECT id, user_name, display_name, active
            FROM portal_user WHERE organisation = $1 AND id = $2
            """, cancellation, organisation, id);

    public Task<PortalUser?> Deactivate(string organisation, Guid id, CancellationToken cancellation) =>
        ReadUser("""
            UPDATE portal_user SET active = false WHERE organisation = $1 AND id = $2
            RETURNING id, user_name, display_name, active
            """, cancellation, organisation, id);

    public async Task<bool> IsActive(string organisation, Guid id, CancellationToken cancellation)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT EXISTS (SELECT 1 FROM portal_user WHERE organisation = $1 AND id = $2 AND active)
            """);
        AddParameters(command, organisation, id);
        return await command.ExecuteScalarAsync(cancellation) is true;
    }

    private async Task<PortalUser?> ReadUser(string sql, CancellationToken cancellation, params object[] values)
    {
        await using var command = dataSource.CreateCommand(sql);
        AddParameters(command, values);
        await using var row = await command.ExecuteReaderAsync(cancellation);
        return await row.ReadAsync(cancellation)
            ? new PortalUser(row.GetGuid(0), row.GetString(1), row.GetString(2), row.GetBoolean(3))
            : null;
    }

    private static string UserNameKey(string userName) => userName.Trim().ToUpperInvariant();

    private static void AddParameters(NpgsqlCommand command, params object[] values)
    {
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value });
    }
}
