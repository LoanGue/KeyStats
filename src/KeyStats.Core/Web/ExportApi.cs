using System.Globalization;
using System.Text.Json;
using KeyStats.Core.Analysis;
using KeyStats.Core.Crypto;
using KeyStats.Core.Stats;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Web;

/// <param name="Filters">Filtres de l'en-tête, comme dans l'adresse des routes de statistiques (<c>period=all</c> pour tout l'historique).</param>
/// <param name="From">Premier jour d'une période personnalisée (aaaa-mm-jj), avec <paramref name="To"/> ; remplace celle des filtres.</param>
/// <param name="To">Dernier jour d'une période personnalisée, au plus aujourd'hui.</param>
/// <param name="Detail">Fichier touche par touche, déchiffré depuis le brut ; après déverrouillage seulement.</param>
public sealed record ExportRequest(string? Filters, string? From, string? To, bool Days, bool Sessions, bool Keys, bool Detail = false);

/// <param name="Outcome">
/// <c>done</c>, <c>cancelled</c> (fenêtre fermée), <c>invalid</c> (dossier inutilisable), <c>locked</c> (détail
/// demandé, tableau de bord verrouillé avant ou pendant l'export : rien n'est écrit) ou <c>failed</c> (sans fichier,
/// sauf un détail en clair qui n'a pas pu être effacé, nommé avec son dossier).
/// </param>
/// <param name="Folder">Dossier choisi, après <c>done</c>, ou celui du détail laissé après <c>failed</c>.</param>
/// <param name="Files">Noms des fichiers écrits, après <c>done</c>, ou du détail en clair laissé après <c>failed</c>.</param>
/// <param name="Unreadable">Blocs du brut illisibles, absents du fichier touche par touche.</param>
public sealed record ExportOutcome(string Outcome, string? Folder, IReadOnlyList<string> Files, int Unreadable = 0);

/// <summary>
/// <c>POST /api/export</c> : export CSV des statistiques en clair dans un dossier choisi dans la fenêtre du
/// système, jamais donné par la requête. La requête ne choisit que la période, les filtres et les fichiers. Le
/// détail touche par touche demande la clé de <see cref="KeySession"/> : verrouillé, la fenêtre ne s'ouvre pas.
/// </summary>
public static class ExportApi
{
    public const string Path = "/api/export";

    /// <param name="initialFolder">Dossier proposé à l'ouverture de la fenêtre (Documents).</param>
    public static void Register(WebRouter router, StatsContext stats, string dbPath, KeySession session, IFolderPicker picker, string initialFolder)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentException.ThrowIfNullOrEmpty(dbPath);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(picker);
        router.Post(Path, async body =>
        {
            if (Parse(body) is not { } request || Plan(stats, request) is not { } plan) return WebResponse.BadRequest();
            if (plan.Detail && !session.IsUnlocked) return WebResponse.Json(new ExportOutcome("locked", null, []), WebJson.Default.ExportOutcome);
            string? folder = await picker.PickAsync(initialFolder, "Dossier de l'export CSV").ConfigureAwait(true);
            ExportOutcome outcome = folder is null ? new("cancelled", null, [])
                : !System.IO.Path.IsPathFullyQualified(folder) || !Directory.Exists(folder) ? new("invalid", null, [])
                : await WriteAsync(dbPath, stats.Clock, plan, plan.Detail ? session : null, folder).ConfigureAwait(true);
            return WebResponse.Json(outcome, WebJson.Default.ExportOutcome);
        });
    }

    /// <summary>Filtre et fichiers demandés ; null si un filtre, une date ou le choix des fichiers est invalide.</summary>
    public static (StatsFilter Filter, CsvTables Tables, bool Detail)? Plan(StatsContext stats, ExportRequest request)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(request);
        var tables = (request.Days ? CsvTables.Days : 0) | (request.Sessions ? CsvTables.Sessions : 0) | (request.Keys ? CsvTables.Keys : 0);
        if ((tables == CsvTables.None && !request.Detail) || stats.Filter(WebQuery.Parse(request.Filters)) is not { } filter) return null;
        if (request.From is null && request.To is null) return (filter, tables, request.Detail);
        if (Day(request.From) is not { } from || Day(request.To) is not { } to || from > to || to > stats.Today) return null;
        return (filter with { Range = new DayRange(from, to), Previous = null }, tables, request.Detail);
    }

    /// <summary>
    /// Lecture sur une connexion à part, hors du thread de l'interface ; une erreur n'est jamais citée. Le détail
    /// s'écrit d'abord, la clé prise sous le verrou de <paramref name="session"/> un jour à la fois : verrouillée
    /// entre-temps, le détail commencé est effacé. Un échec des statistiques efface ensuite le détail ; s'il ne
    /// peut pas l'être, la réponse <c>failed</c> nomme le dossier et le fichier laissés.
    /// </summary>
    /// <param name="erase">Effacement d'un détail interrompu, faux s'il est refusé ; <see cref="KeystrokeExport.TryErase"/> par défaut.</param>
    internal static async Task<ExportOutcome> WriteAsync(string dbPath, LocalDayClock clock,
        (StatsFilter Filter, CsvTables Tables, bool Detail) plan, KeySession? session, string folder, Func<string, bool>? erase = null)
    {
        erase ??= KeystrokeExport.TryErase;
        try
        {
            return await Task.Run(() =>
            {
                using var db = KeyStatsDb.Open(dbPath, readOnly: true);
                KeystrokeFile? detail = null;
                if (session is not null)
                {
                    switch (KeystrokeExport.Write(db, session.TryUse<KeystrokeExport.Totals>, clock, plan.Filter.Range, folder, erase))
                    {
                        case null: return new ExportOutcome("locked", null, []);
                        case KeystrokeLeft left: return Left(folder, left.Name);
                        case KeystrokeFile file: detail = file; break;
                    }
                }
                IReadOnlyList<string> files;
                try
                {
                    files = plan.Tables == CsvTables.None ? [] : CsvExport.Write(db, clock, plan.Filter, plan.Tables, folder);
                }
                catch when (detail is not null)
                {
                    // Le détail en clair ne reste pas à l'insu de l'utilisateur : effacé, ou nommé dans la réponse.
                    if (!erase(System.IO.Path.Combine(folder, detail.Name))) return Left(folder, detail.Name);
                    throw;
                }
                return new ExportOutcome("done", System.IO.Path.GetFullPath(folder),
                    detail is null ? files : [.. files, detail.Name], detail?.Unreadable ?? 0);
            }).ConfigureAwait(true);
        }
        catch (Exception)
        {
            // Le message pourrait citer un chemin ou un contenu : seul l'échec est rendu.
            return new ExportOutcome("failed", null, []);
        }
    }

    /// <summary>Échec dont le détail en clair n'a pas pu être effacé : la réponse le nomme.</summary>
    private static ExportOutcome Left(string folder, string name) => new("failed", System.IO.Path.GetFullPath(folder), [name]);

    private static int? Day(string? iso) =>
        DateTime.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? LocalDayClock.KeyOf(date) : null;

    private static ExportRequest? Parse(byte[] body)
    {
        try
        {
            return JsonSerializer.Deserialize(body, WebJson.Default.ExportRequest);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
