using KeyStats.Agent.Diagnostics;
using KeyStats.Core.Settings;

namespace KeyStats.Agent.Lifecycle;

/// <summary>
/// Lecture de <c>settings.json</c> par l'agent (<see cref="SettingsStore.LoadFor"/> : un dossier de sauvegarde qui est celui des
/// données refuse le fichier) : un fichier refusé laisse une ligne dans <c>agent.log</c>, sans rien de son contenu.
/// </summary>
internal static class AgentSettings
{
    /// <param name="when"><c>start</c> ou <c>reload</c>, écrit tel quel dans le journal.</param>
    public static SettingsLoad Load(string dbPath, string when)
    {
        var load = SettingsStore.LoadFor(dbPath);
        if (load.Status == SettingsStatus.Invalid) DiagnosticLog.Append(DiagnosticLog.PathFor(dbPath), "settings-refused", when);
        return load;
    }
}
