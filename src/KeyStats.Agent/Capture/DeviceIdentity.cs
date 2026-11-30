using System.Security.Cryptography;
using System.Text;
using KeyStats.Agent.Interop;
using KeyStats.Core.Input;

namespace KeyStats.Agent.Capture;

/// <summary>
/// Identité persistante d'un appareil Raw Input : empreinte SHA-256 de son chemin matériel (le même d'un démarrage
/// à l'autre pour le même branchement) et libellé lisible. Lu à la première frappe d'un appareil, hors du chemin chaud.
/// </summary>
internal static unsafe class DeviceIdentity
{
    public const int Keyboard = 1, Mouse = 2;
    private const uint RIDI_DEVICENAME = 0x20000007;

    /// <returns>Nul si Windows ne donne pas le chemin (appareil débranché entre-temps).</returns>
    public static DeviceInfo? Read(nint handle, int kind)
    {
        uint size = 0;
        if (User32.GetRawInputDeviceInfo(handle, RIDI_DEVICENAME, null, &size) != 0 || size is 0 or > 1024) return null;
        char* name = stackalloc char[(int)size];
        uint got = User32.GetRawInputDeviceInfo(handle, RIDI_DEVICENAME, name, &size);
        if (got is 0 or uint.MaxValue || got > size) return null;
        return For(new string(name, 0, (int)got).TrimEnd('\0'), kind);
    }

    internal static DeviceInfo For(string path, int kind) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())), Label(path, kind), kind);

    /// <summary><c>Clavier intégré</c>, <c>Clavier USB 046D:C31C</c>, <c>Souris Bluetooth 046D:B342</c>…</summary>
    internal static string Label(string path, int kind)
    {
        string what = kind == Keyboard ? "Clavier" : "Souris";
        string upper = path.ToUpperInvariant();
        if (upper.Contains(@"\ACPI#", StringComparison.Ordinal) || upper.StartsWith("ACPI#", StringComparison.Ordinal))
            return kind == Keyboard ? "Clavier intégré" : "Pavé tactile ou souris intégrée";
        string? vid = Hex4(upper, "VID"), pid = Hex4(upper, "PID");
        if (vid is null || pid is null) return what;
        string bus = upper.Contains("{00001124-", StringComparison.Ordinal) || upper.Contains("BTHENUM", StringComparison.Ordinal) ? "Bluetooth" : "USB";
        return $"{what} {bus} {vid}:{pid}";
    }

    /// <summary>Les 4 chiffres d'un <c>VID_046D</c> (USB) ou d'un <c>VID&amp;0002046D</c> (Bluetooth, source puis identifiant ; <c>PID&amp;B342</c> sans source).</summary>
    private static string? Hex4(string upper, string tag)
    {
        int at = upper.IndexOf(tag, StringComparison.Ordinal);
        if (at < 0 || at + tag.Length >= upper.Length) return null;
        int start = at + tag.Length + 1;
        int digits = 0;
        while (start + digits < upper.Length && char.IsAsciiHexDigit(upper[start + digits])) digits++;
        return upper[at + tag.Length] switch
        {
            '_' when digits >= 4 => upper.Substring(start, 4),
            '&' when digits >= 8 => upper.Substring(start + 4, 4),
            '&' when digits >= 4 => upper.Substring(start, 4),
            _ => null,
        };
    }
}
