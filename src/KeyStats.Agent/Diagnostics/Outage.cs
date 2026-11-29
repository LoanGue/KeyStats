using System.Globalization;

namespace KeyStats.Agent.Diagnostics;

/// <summary>
/// Une panne qui se répète (essai périodique) dans <c>agent.log</c> : une ligne au premier échec, avec son
/// détail (type d'exception, code), puis une au retour, avec le nombre d'échecs. Un essai par heure ne
/// remplit pas le journal, dont la moitié la plus ancienne partirait sinon. Une panne court sur toutes les
/// cibles de l'appelant : après un changement de dossier de sauvegarde, le compte du retour inclut les échecs
/// dans l'ancien. Non thread-safe : l'appelant ne fait qu'un essai à la fois.
/// </summary>
internal sealed class Outage(string? logPath, string failedEvent, string recoveredEvent)
{
    private int _failures;

    public void Failed(string detail)
    {
        if (_failures++ == 0) DiagnosticLog.Append(logPath, failedEvent, detail);
    }

    public void Succeeded()
    {
        if (_failures == 0) return;
        DiagnosticLog.Append(logPath, recoveredEvent, _failures.ToString(CultureInfo.InvariantCulture));
        _failures = 0;
    }
}
