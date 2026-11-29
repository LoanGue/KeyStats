using System.ComponentModel;
using System.Diagnostics;
using KeyStats.Agent.Diagnostics;
using KeyStats.Agent.Interop;

namespace KeyStats.Agent.Lifecycle;

/// <summary>
/// « Ouvrir les statistiques » : ramène devant la fenêtre du tableau de bord déjà ouvert dans cette session,
/// sinon le lance depuis le dossier de l'agent, sur la même base. Un échec laisse une ligne dans
/// <c>agent.log</c>, avec un code d'erreur et sans chemin.
/// </summary>
internal static class DashboardLauncher
{
    private const int SW_RESTORE = 9;

    /// <summary>Le tableau de bord installé à côté de l'agent (<c>tools/install.ps1</c>).</summary>
    public static string ExePath => Path.Combine(AppContext.BaseDirectory, "KeyStats.exe");

    /// <returns>Faux si rien n'a pu être ouvert.</returns>
    public static bool Open(string exePath, string dbPath, string? logPath)
    {
        nint window = FindWindow(exePath);
        if (window != 0)
        {
            if (TrayApi.IsIconic(window) != 0) _ = OverlayApi.ShowWindow(window, SW_RESTORE);
            _ = TrayApi.SetForegroundWindow(window);
            return true;
        }
        if (!File.Exists(exePath))
        {
            DiagnosticLog.Append(logPath, "dashboard-missing", "open");
            return false;
        }
        try
        {
            var start = new ProcessStartInfo(exePath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exePath) };
            start.ArgumentList.Add("--db");
            start.ArgumentList.Add(dbPath);
            using var process = Process.Start(start);
            return process is not null;
        }
        catch (Win32Exception e)
        {
            DiagnosticLog.Append(logPath, "dashboard-start-failed", e.NativeErrorCode.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return false;
        }
    }

    /// <summary>Fenêtre principale d'un tableau de bord de cette session lancé depuis <paramref name="exePath"/>, 0 sinon.</summary>
    private static nint FindWindow(string exePath)
    {
        int session;
        using (var self = Process.GetCurrentProcess()) session = self.SessionId;
        nint found = 0;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exePath)))
        {
            using (p)
            {
                try
                {
                    if (found == 0 && p.SessionId == session && IsSameExe(p.MainModule?.FileName, exePath)) found = p.MainWindowHandle;
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // Processus d'un autre compte ou déjà sorti : pas le nôtre.
                }
            }
        }
        return found;
    }

    public static bool IsSameExe(string? candidate, string exePath) =>
        candidate is not null && string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase);
}
