using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using KeyStats.Core.Analysis;
using KeyStats.Core.Storage;
using KeyStats.Core.Web;

namespace KeyStats.Core.Stats;

/// <summary>
/// Ce que partagent les routes de statistiques : la base, l'heure et le fuseau qui donnent
/// « aujourd'hui », et la lecture des filtres de l'en-tête.
/// </summary>
public sealed class StatsContext(KeyStatsDb db, Func<long> nowMs, TimeZoneInfo? zone = null)
{
    public KeyStatsDb Db => db;

    /// <summary>
    /// Fuseau relu à chaque requête : un changement d'heure ou de fuseau est pris sans redémarrer, pourvu que
    /// l'hôte vide le cache de <see cref="TimeZoneInfo"/> sur <c>WM_TIMECHANGE</c> (le tableau de bord le fait).
    /// </summary>
    public LocalDayClock Clock => new(zone ?? TimeZoneInfo.Local);

    /// <summary>Instant présent, en ms UTC.</summary>
    public long NowMs => nowMs();

    /// <summary>Jour local en cours, au fuseau de <see cref="Clock"/>.</summary>
    public int Today => Clock.DayKey(nowMs());

    /// <summary>Premier jour qui a des statistiques ; null pour une base vide.</summary>
    public int? FirstDay => db.Scalar("SELECT MIN(day) FROM day_metric") is long day ? (int)day : null;

    /// <summary>Filtres de la requête ; le premier jour n'est lu en base que pour <c>period=all</c>.</summary>
    public StatsFilter? Filter(WebQuery query) => StatsFilter.Parse(query, Today, () => FirstDay);

    /// <summary>Réponse JSON de <paramref name="read"/> ; 400 si les filtres sont invalides.</summary>
    public WebResponse Respond<T>(WebQuery query, Func<StatsFilter, T> read, JsonTypeInfo<T> type)
    {
        ArgumentNullException.ThrowIfNull(read);
        return Filter(query) is { } filter ? WebResponse.Json(read(filter), type) : WebResponse.BadRequest();
    }
}

/// <summary>Identifiant et nom affichable (appli, clavier).</summary>
public sealed record NamedId(int Id, string Name);

/// <param name="Apps">
/// Applis qui ont des statistiques dans la période et sur le clavier choisis, exclues comprises (leurs touches sont
/// comptées), plus l'appli choisie ; nom du produit, sinon nom de l'exécutable sans <c>.exe</c>.
/// </param>
/// <param name="Devices">Claviers vus par l'agent.</param>
/// <param name="FirstDay">Premier jour enregistré (aaaa-mm-jj), null pour une base vide.</param>
/// <param name="Today">Aujourd'hui (aaaa-mm-jj) dans le fuseau local.</param>
public sealed record FilterOptions(IReadOnlyList<NamedId> Apps, IReadOnlyList<NamedId> Devices, string? FirstDay, string Today);

/// <summary>Route <c>/api/filters</c> : les choix des listes de l'en-tête.</summary>
public static class FiltersApi
{
    public const string Path = "/api/filters";

    /// <summary>Valeur de <c>device.kind</c> pour un clavier (2 : souris ou pavé tactile).</summary>
    private const int KeyboardKind = 1;

    public static void Register(WebRouter router, StatsContext stats)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(stats);
        router.Get(Path, q => stats.Respond(q, f => Read(stats, f), StatsJson.Default.FilterOptions));
    }

    /// <summary>
    /// Choix pour <paramref name="filter"/> : la liste des applis suit la période et le clavier, pas le filtre
    /// d'appli lui-même, sinon elle se réduirait à l'appli choisie ; celle-ci y reste même sans données. Les sessions
    /// comptent aussi : elles portent l'appli depuis toujours, les tables par jour seulement depuis le schéma v4.
    /// </summary>
    public static FilterOptions Read(StatsContext stats, StatsFilter filter)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(filter);
        var apps = Apps(stats.Db, filter);
        var devices = new List<NamedId>();
        using (var cmd = stats.Db.Command($"SELECT id, label FROM device WHERE kind = {KeyboardKind} ORDER BY label, id"))
        using (var r = cmd.ExecuteReader())
            while (r.Read()) devices.Add(new NamedId(r.GetInt32(0), r.GetString(1)));
        return new FilterOptions(apps, devices, stats.FirstDay is { } first ? StatsFilter.Iso(first) : null, StatsFilter.Iso(stats.Today));
    }

    private static List<NamedId> Apps(KeyStatsDb db, StatsFilter filter)
    {
        var scope = (filter with { AppId = null }).Where(filter.Range);
        var apps = new List<NamedId>();
        using var cmd = db.Command(
            $"SELECT id, exe, name FROM app WHERE id IN (SELECT app_id FROM day_metric WHERE {scope.Sql} "
            + $"UNION SELECT app_id FROM session WHERE {scope.Sql}) OR id = $selected",
            [.. scope.Values, filter.AppId]);
        using var r = cmd.ExecuteReader();
        while (r.Read()) apps.Add(new NamedId(r.GetInt32(0), DisplayName(r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2))));
        apps.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name) is var c && c != 0 ? c : a.Id.CompareTo(b.Id));
        return apps;
    }

    /// <summary>Nom du produit, sinon nom de l'exécutable sans <c>.exe</c>.</summary>
    public static string DisplayName(string exe, string? product)
    {
        ArgumentNullException.ThrowIfNull(exe);
        if (product is { Length: > 0 }) return product;
        return exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && exe.Length > 4 ? exe[..^4] : exe;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(FilterOptions))]
[JsonSerializable(typeof(Overview))]
[JsonSerializable(typeof(Speed))]
[JsonSerializable(typeof(Typos))]
[JsonSerializable(typeof(Keyboard))]
[JsonSerializable(typeof(LettersStats))]
[JsonSerializable(typeof(KeyboardMinutes))]
[JsonSerializable(typeof(Rhythm))]
[JsonSerializable(typeof(Activity))]
[JsonSerializable(typeof(ActivityTitleList))]
[JsonSerializable(typeof(DayTimeline))]
[JsonSerializable(typeof(Shortcuts))]
[JsonSerializable(typeof(DetailSessions))]
[JsonSerializable(typeof(DetailKeys))]
public sealed partial class StatsJson : JsonSerializerContext;
