using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ConsumeStation.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ConsumeStation.Services;

internal static class MobileQuotaServer
{
    public const int Port = 47833;

    public static WebApplication Create(Func<long, IReadOnlyList<ProviderSnapshot>> getProviders, string? lanAddress)
    {
        var lan = lanAddress is null ? null : ResolveLan(lanAddress);
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Listen(IPAddress.Loopback, Port);
            if (lan is not null)
            {
                options.Listen(lan.Address, Port);
            }
        });

        var app = builder.Build();
        app.MapMethods("/", [HttpMethods.Get, HttpMethods.Head], (HttpContext context) =>
        {
            var clientAddress = context.Connection.RemoteIpAddress;
            if (clientAddress is null ||
                (!IPAddress.IsLoopback(clientAddress) && lan?.Subnet.Contains(clientAddress) != true))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.ContentSecurityPolicy =
                "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";

            var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return Results.Content(MobileQuotaPage.Render(getProviders(nowUnix), nowUnix), "text/html; charset=utf-8");
        });
        return app;
    }

    private static LanBinding ResolveLan(string value)
    {
        if (!IPAddress.TryParse(value, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
        {
            throw new ArgumentException("Indica una dirección IPv4 local válida.", nameof(value));
        }

        var bytes = address.GetAddressBytes();
        var isPrivate = bytes[0] == 10 ||
            (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
            (bytes[0] == 192 && bytes[1] == 168);
        var binding = NetworkInterface.GetAllNetworkInterfaces()
            .Where(network => network.OperationalStatus == OperationalStatus.Up)
            .SelectMany(network => network.GetIPProperties().UnicastAddresses)
            .FirstOrDefault(candidate => candidate.Address.Equals(address));
        if (!isPrivate || binding is null || binding.PrefixLength is <= 0 or >= 32)
        {
            throw new ArgumentException("La dirección debe pertenecer a una red privada activa.", nameof(value));
        }

        var networkAddress = new byte[4];
        var mask = uint.MaxValue << (32 - binding.PrefixLength);
        BinaryPrimitives.WriteUInt32BigEndian(networkAddress, BinaryPrimitives.ReadUInt32BigEndian(bytes) & mask);
        return new LanBinding(address, new System.Net.IPNetwork(new IPAddress(networkAddress), binding.PrefixLength));
    }

    private sealed record LanBinding(IPAddress Address, System.Net.IPNetwork Subnet);
}
