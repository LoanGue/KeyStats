using KeyStats.Core.Analysis;
using KeyStats.Core.Storage;
using KeyStats.Core.Text;

namespace KeyStats.Core.Stats;

/// <summary>Mesures par touche de <c>/api/keyboard</c>, indexées par code de touche.</summary>
internal static class KeyboardTables
{
    /// <summary>Appuis par touche dans <c>key_minute</c>, sous la condition <paramref name="scope"/>.</summary>
    public static Dictionary<int, long> Presses(KeyStatsDb db, DayScope scope)
    {
        var map = new Dictionary<int, long>();
        using var cmd = db.Command($"SELECT key, SUM(presses) FROM key_minute WHERE {scope.Sql} GROUP BY key HAVING SUM(presses) > 0", scope.Values);
        using var r = cmd.ExecuteReader();
        while (r.Read()) map[r.GetInt32(0)] = r.GetInt64(1);
        return map;
    }

    /// <summary>
    /// Fautes de prose dont le caractère tapé à tort vient de la touche (substitution, lettre en trop), rapportées aux
    /// caractères de prose tapés par cette touche, toutes cases confondues (e et E). Sous un filtre, les lignes de
    /// <c>day_char</c> sans appli ni clavier (antérieures au schéma v4, qui y gardaient la nature) sont écartées comme
    /// leurs fautes, que <c>day_error_pair</c> range sous la nature inconnue ; une ligne récente rangée sous appli et
    /// clavier inconnus l'est aussi.
    /// </summary>
    public static Dictionary<int, double> ErrorRates(KeyStatsDb db, DayScope scope)
    {
        string dated = scope.Filtered ? " AND (app_id <> 0 OR device_id <> 0)" : "";
        var typed = ByKey(db,
            $"SELECT ch, TOTAL(n) FROM day_char WHERE {scope.Sql} AND kind = {(int)SessionKind.Prose}{dated} GROUP BY ch", scope);
        var errors = ByKey(db, $"SELECT typed, TOTAL(n) FROM day_error_pair WHERE {scope.Sql} AND type IN "
            + $"({(int)ErrorType.Substitution}, {(int)ErrorType.Insertion}) GROUP BY typed", scope);
        return typed.Where(kv => kv.Value > 0)
            .ToDictionary(kv => kv.Key, kv => (double)errors.GetValueOrDefault(kv.Key) / kv.Value);
    }

    private static Dictionary<int, long> ByKey(KeyStatsDb db, string sql, DayScope scope)
    {
        var map = new Dictionary<int, long>();
        using var cmd = db.Command(sql, scope.Values);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (!TryFindKey((char)r.GetInt32(0), out ushort key)) continue;
            map[key] = map.GetValueOrDefault(key) + (long)r.GetDouble(1);
        }
        return map;
    }

    /// <summary>Touche du caractère si une seule le produit : un chiffre que le pavé double n'a pas de touche.</summary>
    private static bool TryFindKey(char c, out ushort key)
    {
        key = 0;
        return LayoutTable.FrenchAzerty.HasSingleKey(c) && LayoutTable.FrenchAzerty.TryFindKey(c, out key, out _);
    }

    /// <summary>Durée d'appui médiane par touche, sur les histogrammes de <see cref="DayHistograms.BySub"/> (sous-clé = code de touche).</summary>
    public static Dictionary<int, double> HoldMedians(Dictionary<int, int[]> holds) => MediansOf(LogScale.Hold, holds);

    /// <summary>Délai médian avant la touche : latence des bigrammes (<c>day_bigram</c>) rangée par touche du second caractère.</summary>
    public static Dictionary<int, double> DelayMedians(KeyStatsDb db, DayScope scope) => Medians(db, scope, LogScale.BigramLatency,
        $"SELECT b, lat FROM day_bigram WHERE {scope.Sql} AND lat IS NOT NULL", b => TryFindKey((char)b, out ushort key) ? key : -1);

    /// <summary>Médiane des histogrammes de <paramref name="sql"/> (clé, histogramme), regroupés par <paramref name="keyOf"/> (-1 : ignoré).</summary>
    private static Dictionary<int, double> Medians(KeyStatsDb db, DayScope scope, LogScale scale, string sql, Func<int, int> keyOf)
    {
        var sums = new Dictionary<int, int[]>();
        using (var cmd = db.Command(sql, scope.Values))
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                int key = keyOf(r.GetInt32(0));
                if (key < 0) continue;
                if (!sums.TryGetValue(key, out var counts)) sums[key] = counts = new int[LogScale.Buckets];
                HistogramCodec.AddTo(KeyStatsDb.Blob(r, 1), counts);
            }
        }
        return MediansOf(scale, sums);
    }

    private static Dictionary<int, double> MediansOf(LogScale scale, Dictionary<int, int[]> sums) =>
        sums.Select(kv => (kv.Key, Median: scale.Median(kv.Value))).Where(m => !double.IsNaN(m.Median))
            .ToDictionary(m => m.Key, m => m.Median);

    /// <summary>Chiffres de 0 à 9, selon la rangée du haut ou le pavé (compteurs journaliers).</summary>
    public static List<KeyboardDigit> Digits(KeyStatsDb db, DayScope scope)
    {
        var metrics = TypoDayTables.Metrics(db, scope);
        return [.. Enumerable.Range(0, 10).Select(d => new KeyboardDigit(d,
            metrics.GetValueOrDefault(DayMetric.TopRowDigit0 + d), metrics.GetValueOrDefault(DayMetric.NumpadDigit0 + d)))];
    }
}
