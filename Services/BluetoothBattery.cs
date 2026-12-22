using System.Runtime.InteropServices;

namespace DynamicIsland.Services;

/// <summary>
/// Own: the charge of Bluetooth devices (headphones, a mouse, a gamepad) as Windows itself knows it — the number its own
/// settings show beside a device. Read from the tree of devices; nothing is asked of the device, nothing is written.
/// </summary>
public static class BluetoothBattery
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Key(string id, uint pid)
    {
        public Guid Id = new(id);
        public uint Pid = pid;
    }

    private static readonly Key Charge = new("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2), IsConnected = new("83DA6326-97A6-4088-9453-A1923F573B29", 15),
        ContainerId = new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C", 2), FriendlyName = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
    private const uint TypeByte = 0x03, TypeGuid = 0x0D, TypeBool = 0x11, TypeString = 0x12;
    private const uint OfEnumerator = 0x1, Present = 0x100;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_List_SizeW(out uint length, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_DevNode_PropertyW(uint node, in Key key, out uint type, [Out] byte[] buffer, ref uint size, uint flags);

    /// <summary>One entry of the tree. A device has several (its sound, its buttons…); they share a container.</summary>
    internal sealed record Node(string Id, Guid Container, string? Name, int? Percent, bool? Connected);

    /// <summary>The connected Bluetooth devices whose charge Windows knows. Off the UI thread.</summary>
    public static List<HeadsetBattery.Reading> Read()
    {
        try { return Merge(new[] { "BTHENUM", "BTHLE", "BTHLEDEVICE", "BTHHFENUM" }.SelectMany(Nodes)); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or ExternalException) { Log.Write("bluetooth charge: " + e.GetType().Name + ": " + e.Message); return []; }
    }

    /// <summary>The entries of one kind that are there now.</summary>
    internal static List<Node> Nodes(string enumerator)
    {
        if (CM_Get_Device_ID_List_SizeW(out uint length, enumerator, OfEnumerator | Present) != 0 || length < 2) return [];
        var ids = new char[length];
        if (CM_Get_Device_ID_ListW(enumerator, ids, length, OfEnumerator | Present) != 0) return [];
        var found = new List<Node>();
        foreach (var id in new string(ids).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (CM_Locate_DevNodeW(out uint node, id, 0) != 0) continue;
            found.Add(new(id,
                Property(node, ContainerId, TypeGuid) is { Length: 16 } g ? new Guid(g) : Guid.Empty,
                Property(node, FriendlyName, TypeString) is { Length: > 2 } s ? System.Text.Encoding.Unicode.GetString(s).TrimEnd('\0') : null,
                Property(node, Charge, TypeByte) is { Length: 1 } b ? b[0] : null,
                Property(node, IsConnected, TypeBool) is { Length: 1 } c ? c[0] != 0 : null));
        }
        return found;
    }

    private static byte[]? Property(uint node, in Key key, uint type)
    {
        var buffer = new byte[512];
        uint size = (uint)buffer.Length;
        return CM_Get_DevNode_PropertyW(node, key, out uint is_, buffer, ref size, 0) == 0 && is_ == type ? buffer[..(int)size] : null;
    }

    /// <summary>A line for each device: its own name (not "… Hands-Free AG", the name of one of its parts), its charge. One that isn't connected keeps an old number: left out.</summary>
    internal static List<HeadsetBattery.Reading> Merge(IEnumerable<Node> nodes) => nodes
        .GroupBy(n => n.Container != Guid.Empty ? n.Container.ToString() : n.Id)
        .Select(parts =>
        {
            var percent = parts.Select(n => n.Percent).FirstOrDefault(p => p is >= 0 and <= 100);
            bool gone = parts.Any(n => n.Connected == false) && parts.All(n => n.Connected != true);
            if (percent == null || gone) return null;
            var self = parts.FirstOrDefault(n => n.Name != null && n.Id.Contains(@"\DEV_", StringComparison.OrdinalIgnoreCase)) ?? parts.FirstOrDefault(n => n.Name != null && n.Percent != null) ?? parts.FirstOrDefault(n => n.Name != null);
            var name = self?.Name ?? "Bluetooth";
            foreach (var part in new[] { " Hands-Free AG Audio", " Hands-Free AG", " Hands-Free", " Stereo", " Avrcp Transport" })
                if (name.EndsWith(part, StringComparison.OrdinalIgnoreCase)) { name = name[..^part.Length]; break; }
            return new HeadsetBattery.Reading(name, percent.Value, false, "Windows");
        })
        .OfType<HeadsetBattery.Reading>().OrderBy(r => r.Device, StringComparer.CurrentCultureIgnoreCase).ToList();
}
