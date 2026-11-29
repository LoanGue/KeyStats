using KeyStats.Agent.Diagnostics;
using KeyStats.Core.Settings;

namespace KeyStats.Agent.Lifecycle;

/// <summary>
/// « Compteur en direct » du menu : le choix est gardé dans <c>liveCounter.enabled</c> de <c>settings.json</c>,
/// le reste du fichier relu et réécrit tel quel, sous le verrou partagé avec le tableau de bord
/// (<see cref="SettingsStore.Update"/>). Un fichier refusé n'est pas écrasé : le choix vaut alors
/// jusqu'à l'arrêt de l'agent seulement.
/// </summary>
internal static class CounterSetting
{
    /// <summary>
    /// Bloque le thread du menu jusqu'à une seconde et demie quand le tableau de bord écrit au même moment
    /// (attente du verrou, puis du remplacement).
    /// </summary>
    /// <returns>Vrai si le choix est enregistré.</returns>
    public static bool Store(string dbPath, bool enabled)
    {
        // Refus propres à l'agent (dossier de sauvegarde qui serait celui des données), notés dans le journal. Vérifié
        // hors verrou : le tableau de bord refuse déjà d'enregistrer un tel dossier.
        if (AgentSettings.Load(dbPath, "counter").Status == SettingsStatus.Invalid) return false;
        try
        {
            var load = SettingsStore.Update(SettingsStore.PathFor(dbPath), s =>
            {
                s.LiveCounter.Enabled = enabled;
                return true;
            });
            return load.Status != SettingsStatus.Invalid;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Append(DiagnosticLog.PathFor(dbPath), "settings-save-failed", e.HResult.ToString("x8", System.Globalization.CultureInfo.InvariantCulture));
            return false;
        }
    }
}
