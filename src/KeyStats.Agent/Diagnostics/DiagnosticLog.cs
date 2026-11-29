using System.Globalization;
using System.Text;

namespace KeyStats.Agent.Diagnostics;

/// <summary>
/// Journal de diagnostic de l'agent, <c>agent.log</c> à côté de la base : sous <c>WinExe</c>, sans console,
/// c'est la seule trace d'un arrêt anormal. Une ligne par événement : heure UTC, nom de l'événement, détail.
/// Le détail ne garde que des lettres ASCII, chiffres, points, tirets et soulignés (codes d'erreur, noms
/// de types ou d'exécutables) : un texte tapé ou un titre de fenêtre ne peut pas y passer.
/// </summary>
internal static class DiagnosticLog
{
    public const string FileName = "agent.log";
    /// <summary>Au-delà, la moitié la plus ancienne est retirée : le fichier reste petit sans rotation.</summary>
    internal const int MaxBytes = 64 * 1024;
    private const int MaxField = 80;
    // Appelé du thread principal, du tube et de la sauvegarde : un ajout ne doit pas croiser un Trim.
    private static readonly Lock s_gate = new();

    /// <returns>Nul si le chemin de la base ne donne pas de dossier (racine, chemin invalide) : pas de journal.</returns>
    public static string? PathFor(string dbPath)
    {
        try
        {
            return Path.GetDirectoryName(Path.GetFullPath(dbPath)) is { Length: > 0 } folder ? Path.Combine(folder, FileName) : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>Ajoute une ligne ; ne lève jamais, un journal impossible à écrire ne doit pas arrêter l'agent.</summary>
    public static void Append(string? logPath, string eventName, string detail)
    {
        if (logPath is null) return;
        try
        {
            string line = Line(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), eventName, detail);
            lock (s_gate)
            {
                Trim(logPath);
                File.AppendAllText(logPath, line, Encoding.ASCII);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
        }
    }

    /// <summary><c>2026-11-29T10:15:02.123Z fatal InvalidOperationException</c>, fin de ligne comprise.</summary>
    internal static string Line(long utcMs, string eventName, string detail)
    {
        string when = DateTimeOffset.FromUnixTimeMilliseconds(utcMs)
            .ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        return $"{when} {Clean(eventName)} {Clean(detail)}\n";
    }

    internal static string Clean(string value)
    {
        var chars = new char[Math.Min(value.Length, MaxField)];
        for (int i = 0; i < chars.Length; i++)
        {
            char c = value[i];
            chars[i] = char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '?';
        }
        return chars.Length == 0 ? "-" : new string(chars);
    }

    private static void Trim(string logPath)
    {
        var info = new FileInfo(logPath);
        if (!info.Exists || info.Length < MaxBytes) return;
        byte[] bytes = File.ReadAllBytes(logPath);
        int start = Array.IndexOf(bytes, (byte)'\n', bytes.Length / 2) + 1;
        File.WriteAllBytes(logPath, start <= 0 ? [] : bytes[start..]);
    }
}
