using KeyStats.Agent.Diagnostics;
using KeyStats.Core.Settings;

namespace KeyStats.Agent.Lifecycle;

/// <summary>
/// « Compteur en direct » du menu : le choix est gardé dans <c>liveCounter.enabled</c> de <c>settings.json</c>,
/// le reste du fichier relu et réécrit tel quel. Un fichier refusé n'est pas écrasé : le choix vaut alors
/// jusqu'à l'arrêt de l'agent seulement.
/// </summary>
internal static class CounterSetting
{
    /// <returns>Vrai si le choix est enregistré.</returns>
    public static bool Store(string dbPath, bool enabled)
    {
        var load = AgentSettings.Load(dbPath, "counter");
        if (load.Status == SettingsStatus.Invalid) return false;
        load.Settings.LiveCounter.Enabled = enabled;
        try
        {
            SettingsStore.Save(SettingsStore.PathFor(dbPath), load.Settings);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Append(DiagnosticLog.PathFor(dbPath), "settings-save-failed", e.HResult.ToString("x8", System.Globalization.CultureInfo.InvariantCulture));
            return false;
        }
    }
}
