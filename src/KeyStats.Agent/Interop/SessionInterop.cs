using System.Runtime.InteropServices;

namespace KeyStats.Agent.Interop;

/// <summary>Messages et appels Win32 du cycle de vie : verrouillage, veille, heure, fin de session.</summary>
internal static unsafe partial class Session
{
    public const uint WM_QUERYENDSESSION = 0x0011, WM_ENDSESSION = 0x0016, WM_TIMECHANGE = 0x001E;
    public const uint WM_POWERBROADCAST = 0x0218, WM_WTSSESSION_CHANGE = 0x02B1;
    public const nint PBT_APMSUSPEND = 0x4, PBT_APMRESUMESUSPEND = 0x7, PBT_APMRESUMEAUTOMATIC = 0x12;
    public const nint WTS_SESSION_LOCK = 0x7, WTS_SESSION_UNLOCK = 0x8;
    public const uint WS_POPUP = 0x80000000, WS_EX_TOOLWINDOW = 0x80;
    private const uint NOTIFY_FOR_THIS_SESSION = 0;
    private const int WTS_CURRENT_SESSION = -1, WTSSessionInfoEx = 25;
    // WTSINFOEXW : Level (DWORD), puis l'union alignée sur 8 ; dans WTSINFOEX_LEVEL1_W, SessionFlags
    // suit SessionId et SessionState.
    private const int LevelOffset = 0, FlagsOffset = 16;
    private const int WTS_SESSIONSTATE_LOCK = 0, WTS_SESSIONSTATE_UNLOCK = 1;

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    private static partial int WTSRegisterSessionNotification(nint hwnd, uint flags);
    [LibraryImport("wtsapi32.dll")]
    private static partial int WTSUnRegisterSessionNotification(nint hwnd);

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
    private static partial int WTSQuerySessionInformation(nint server, int sessionId, int infoClass, byte** buffer, uint* bytes);
    [LibraryImport("wtsapi32.dll")]
    private static partial void WTSFreeMemory(void* memory);

    /// <summary>
    /// Session verrouillée maintenant ? Nul si Windows ne le dit pas : l'agent fait alors comme si elle
    /// ne l'était pas, comme avant cette lecture.
    /// </summary>
    public static bool? IsLocked()
    {
        byte* buffer = null;
        uint bytes = 0;
        if (WTSQuerySessionInformation(0, WTS_CURRENT_SESSION, WTSSessionInfoEx, &buffer, &bytes) == 0 || buffer is null) return null;
        try
        {
            return LockState(new ReadOnlySpan<byte>(buffer, (int)bytes));
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    /// <summary>Lit <c>SessionFlags</c> dans un <c>WTSINFOEXW</c> de niveau 1 (Windows 8 et après).</summary>
    public static bool? LockState(ReadOnlySpan<byte> info)
    {
        if (info.Length < FlagsOffset + sizeof(int) || BitConverter.ToUInt32(info[LevelOffset..]) != 1) return null;
        return BitConverter.ToInt32(info[FlagsOffset..]) switch
        {
            WTS_SESSIONSTATE_LOCK => true,
            WTS_SESSIONSTATE_UNLOCK => false,
            _ => null,
        };
    }

    /// <summary>
    /// Démarrer en pause ? Seulement si la session est verrouillée et que son déverrouillage sera notifié :
    /// sinon la pause ne se lèverait jamais.
    /// </summary>
    public static bool StartsPaused(bool lockEvents, bool? locked) => lockEvents && locked == true;

    public static bool Register(nint hwnd) => WTSRegisterSessionNotification(hwnd, NOTIFY_FOR_THIS_SESSION) != 0;

    public static void Unregister(nint hwnd) => _ = WTSUnRegisterSessionNotification(hwnd);
}
