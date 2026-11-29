using System.Globalization;
using KeyStats.Core.Recording;

namespace KeyStats.Agent.Diagnostics;

/// <summary>Détail de la ligne <c>db-reopened</c> d'<c>agent.log</c> : les pertes cumulées avant la réouverture.</summary>
internal static class ReopenLog
{
    public const string EventName = "db-reopened";

    /// <summary>
    /// <c>we3.rd0.sd1</c> : écritures en échec, lots de brut perdus, statistiques perdues. Rien que des
    /// caractères que <see cref="DiagnosticLog.Clean"/> garde, et au plus 65 caractères, sous sa limite.
    /// </summary>
    public static string Detail(RecorderCounters lost) => string.Create(CultureInfo.InvariantCulture,
        $"we{lost.WriteErrors}.rd{lost.RawDropped}.sd{lost.StatsDropped}");
}
