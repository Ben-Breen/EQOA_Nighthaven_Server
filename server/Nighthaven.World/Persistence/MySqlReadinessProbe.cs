using System.Net;
using System.Security.Authentication;
using MySqlConnector;
using Nighthaven.World.Configuration;

namespace Nighthaven.World.Persistence;

internal sealed class MySqlReadinessProbe(WorldConfiguration settings, IPAddress address)
{
    public const string Ready = "ready";
    private const int SchemaVersion = 1;
    private const string ReadMetadata = """
        SELECT DATABASE(), CURRENT_USER(), world_id, schema_version
        FROM world_metadata
        WHERE singleton_id = 1
        """;

    public static bool TryGetLoopbackAddress(string host, out IPAddress address)
    {
        if (host == "localhost")
        {
            address = IPAddress.Loopback;
            return true;
        }

        if (IPAddress.TryParse(host, out var parsed) && IPAddress.IsLoopback(parsed))
        {
            address = parsed;
            return true;
        }

        address = IPAddress.None;
        return false;
    }

    public async Task<string> CheckAsync(CancellationToken stopping)
    {
        var database = settings.Database;
        var password = Environment.GetEnvironmentVariable(database.PasswordEnv);
        if (string.IsNullOrEmpty(password))
        {
            return "missing_credentials";
        }

        var connectionSettings = new MySqlConnectionStringBuilder
        {
            Server = address.ToString(),
            Port = (uint)database.Port,
            Database = database.Name,
            UserID = database.User,
            Password = password,
            SslMode = MySqlSslMode.Required,
            Pooling = false,
            ConnectionTimeout = 2,
            DefaultCommandTimeout = 2,
            CancellationTimeout = 1
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        var token = timeout.Token;

        try
        {
            await using var connection = new MySqlConnection(connectionSettings.ConnectionString);
            await connection.OpenAsync(token);
            await using var command = new MySqlCommand(ReadMetadata, connection);
            await using var row = await command.ExecuteReaderAsync(token);
            if (!await row.ReadAsync(token) || row.IsDBNull(0) || row.IsDBNull(1) || row.IsDBNull(2) || row.IsDBNull(3))
            {
                return "schema_mismatch";
            }

            var actualUser = row.GetString(1);
            var separator = actualUser.LastIndexOf('@');
            if (row.GetString(0) != database.Name || separator < 0 ||
                !actualUser.AsSpan(0, separator).Equals(database.User, StringComparison.Ordinal) ||
                row.GetString(2) != settings.WorldId)
            {
                return "identity_mismatch";
            }

            return row.GetInt64(3) == SchemaVersion && !await row.ReadAsync(token) ? Ready : "schema_mismatch";
        }
        catch (MySqlException error)
        {
            // Keep SQL diagnostics, connection details and credentials out of health and logs.
            return error.Number switch
            {
                1044 or 1045 => "authentication_failed",
                1054 or 1142 or 1143 or 1146 => "schema_mismatch",
                _ => "database_unavailable"
            };
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        {
            return "database_unavailable";
        }
        catch (Exception error) when (error is IOException or AuthenticationException or TimeoutException)
        {
            return "database_unavailable";
        }
        catch (Exception error) when (error is InvalidCastException or OverflowException or FormatException)
        {
            return "schema_mismatch";
        }
    }
}
