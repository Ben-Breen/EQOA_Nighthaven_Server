using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Nighthaven.World.Hosting;

internal static class ClientEndpoint
{
    public static IPAddress Parse(string address)
    {
        if (!IPAddress.TryParse(address, out var value) || address != value.ToString())
        {
            throw new DevelopmentHostException("The client listener needs an IPv4 address literal, such as 127.0.0.1.");
        }
        Validate(value);
        return value;
    }

    public static bool IsPrivateAddress(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
            (bytes[0] == 192 && bytes[1] == 168);
    }

    public static void Validate(IPAddress address)
    {
        if (address.Equals(IPAddress.Loopback))
        {
            return;
        }
        if (!IsPrivateAddress(address) || !NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
            .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
            .Any(unicast => unicast.Address.Equals(address)))
        {
            throw new DevelopmentHostException("The client listener requires loopback or a private IPv4 address assigned to this host.");
        }
    }

    public static bool IsLocalPeer(IPAddress listenAddress, IPAddress? peer) =>
        peer is not null && (IPAddress.IsLoopback(peer) || peer.Equals(listenAddress));
}
