using System.Net.NetworkInformation;

namespace DynamicIsland.Services;

/// <summary>
/// Own: how many bytes went through the network cards. Listing the cards takes Windows tens of milliseconds (more with
/// a VPN's and a virtual machine's among them), so the list is kept, and all of it is read off the island's thread.
/// </summary>
public static class NetCounters
{
    private static readonly object Lock = new();
    private static List<NetworkInterface>? _cards;
    private static long _listedAt;

    static NetCounters()
    {
        try
        {
            NetworkChange.NetworkAddressChanged += (_, _) => { lock (Lock) _cards = null; };
        }
        catch (NetworkInformationException) { /* the list is made again every 20 s anyway */ }
    }

    /// <summary>All cards that are up, together, since they came up.</summary>
    public static (long Down, long Up) Read()
    {
        lock (Lock)
        {
            if (_cards == null || Environment.TickCount64 - _listedAt > 20_000)
            {
                _cards = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)).ToList();
                _listedAt = Environment.TickCount64;
            }
            long down = 0, up = 0;
            foreach (var n in _cards)
            {
                try { var s = n.GetIPStatistics(); down += s.BytesReceived; up += s.BytesSent; }
                catch (NetworkInformationException) { _listedAt = 0; }   // unplugged meanwhile
            }
            return (down, up);
        }
    }
}
