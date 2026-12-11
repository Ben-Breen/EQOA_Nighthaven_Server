using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace Nighthaven.World.Hosting;

internal sealed class ManagedChildHealth(int port, string token)
{
    private readonly byte[] key = Convert.FromHexString(token);
    public int Port => port;

    public static ManagedChildHealth Load(int servicePort)
    {
        var token = Environment.GetEnvironmentVariable("NIGHTHAVEN_MANAGED_HEALTH_TOKEN");
        if (!int.TryParse(Environment.GetEnvironmentVariable("NIGHTHAVEN_MANAGED_HEALTH_PORT"), NumberStyles.None,
                CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535 || port == servicePort ||
            token is not { Length: 64 } || !token.All(char.IsAsciiHexDigitUpper))
        {
            throw new DevelopmentHostException("Start the service with a configured service plan and a separate health port.");
        }
        return new ManagedChildHealth(port, token);
    }

    public IResult Report(HttpContext context, bool ready)
    {
        context.Response.Headers.CacheControl = "no-store";
        var supplied = context.Request.Headers["X-Nighthaven-Health-Challenge"];
        if (supplied.Count != 1 || supplied[0] is not { Length: 64 } nonce || !nonce.All(char.IsAsciiHexDigitUpper))
        {
            return Results.NotFound();
        }
        if (!ready)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
        context.Response.Headers["X-Nighthaven-Health-Proof"] =
            Convert.ToHexString(HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(nonce)));
        return Results.NoContent();
    }

    public static void WatchInput(IHostApplicationLifetime lifetime) => _ = Task.Run(() =>
    {
        try
        {
            while (Console.ReadLine() is { } command && command != "stop") { }
        }
        catch (IOException)
        {
            // Parent exit can close the inherited pipe.
        }
        lifetime.StopApplication();
    });
}
