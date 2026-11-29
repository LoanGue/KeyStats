using System.Runtime.InteropServices;
using KeyStats.Agent.Interop;

namespace KeyStats.Agent.Capture;

/// <summary>
/// Appli du Store (UWP) : sa fenêtre au premier plan est un cadre d'<c>ApplicationFrameHost.exe</c>, et
/// l'appli elle-même tient une fenêtre enfant d'un autre processus. Les exclusions se jugent sur ce
/// processus hébergé, sinon un gestionnaire de mots de passe du Store y échapperait.
/// </summary>
internal static unsafe class HostedApp
{
    public const string FrameHost = "ApplicationFrameHost.exe";

    public static bool IsFrameHost(string exe) => exe.Equals(FrameHost, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Nom sous lequel juger un processus au premier plan avant de connaître l'appli hébergée : vide pour
    /// un cadre, donc inconnu et exclu (seulement les compteurs) tant que l'appli n'est pas trouvée.
    /// </summary>
    public static string Judged(string exe) => IsFrameHost(exe) ? "" : exe;

    /// <summary>
    /// Un enfant d'un autre processus que le cadre est l'appli hébergée (sa CoreWindow). Un processus qui
    /// rattacherait sa propre fenêtre au cadre serait pris pour elle : le premier trouvé l'emporte.
    /// </summary>
    public static bool IsHosted(uint framePid, uint childPid) => childPid != 0 && childPid != framePid;

    /// <summary>Processus de l'appli hébergée dans le cadre, 0 tant qu'aucun enfant ne l'est (appli en lancement).</summary>
    public static uint Find(nint frame, uint framePid)
    {
        var search = new Search { Frame = framePid };
        _ = WinEvents.EnumChildWindows(frame, &OnChild, (nint)(&search));
        return search.Found;
    }

    [UnmanagedCallersOnly]
    private static int OnChild(nint hwnd, nint state)
    {
        var search = (Search*)state;
        uint pid;
        _ = WinEvents.GetWindowThreadProcessId(hwnd, &pid);
        if (!IsHosted(search->Frame, pid)) return 1;
        search->Found = pid;
        return 0;
    }

    private struct Search
    {
        public uint Frame, Found;
    }
}
