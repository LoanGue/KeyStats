using KeyStats.Core.Analysis;
using KeyStats.Core.Input;
using KeyStats.Core.Storage;
using KeyStats.Core.Text;

namespace KeyStats.Core.Stats;

/// <summary>Parties de <c>/api/typos</c> lues dans les tables par jour, sur une période et ses filtres.</summary>
internal static class TypoDayTables
{
    /// <summary>
    /// Les <see cref="TyposApi.MaxPairs"/> substitutions les plus fréquentes de chaque genre, voisines et non voisines,
    /// mêlées par fréquence décroissante : un genre qui domine ne vide pas le filtre de l'autre.
    /// </summary>
    public static List<TyposPair> Pairs(KeyStatsDb db, DayScope scope)
    {
        // Le voisinage se calcule ici, pas en SQL : la lecture parcourt les paires jusqu'à remplir les deux genres.
        using var cmd = db.Command(
            $"SELECT typed, wanted, TOTAL(n) AS c FROM day_error_pair WHERE {scope.Sql} AND type = {(int)ErrorType.Substitution} "
            + "GROUP BY typed, wanted ORDER BY c DESC, typed, wanted", scope.Values);
        using var r = cmd.ExecuteReader();
        var list = new List<TyposPair>();
        int near = 0, far = 0;
        while ((near < TyposApi.MaxPairs || far < TyposApi.MaxPairs) && r.Read())
        {
            char typed = (char)r.GetInt32(0), wanted = (char)r.GetInt32(1);
            bool neighbors = AreNeighbors(typed, wanted);
            ref int kept = ref neighbors ? ref near : ref far;
            if (kept >= TyposApi.MaxPairs) continue;
            kept++;
            list.Add(new TyposPair(typed.ToString(), wanted.ToString(), neighbors, (long)r.GetDouble(2)));
        }
        return list;
    }

    /// <summary>Touches voisines sur l'AZERTY français, quelle que soit la case (Maj, AltGr) de chaque caractère.</summary>
    public static bool AreNeighbors(char a, char b) =>
        LayoutTable.FrenchAzerty.TryFindKey(a, out ushort ka, out _) && LayoutTable.FrenchAzerty.TryFindKey(b, out ushort kb, out _)
        && KeyboardGeometry.AreNeighbors(ka, kb);

    /// <summary>
    /// Caractères accentués tapés en prose et leurs fautes. Une ligne <c>day_char</c> d'avant le schéma v4 garde sa
    /// nature mais pas l'appli ni le clavier, alors que les fautes du même jour sont passées sous la nature 0 : sous un
    /// filtre, elle est écartée, sinon un filtre de nature compterait ses frappes sans leurs fautes.
    /// Une ligne d'après v4 rangée sous l'appli et le clavier inconnus (0) est écartée de même ; ce cas reste marginal.
    /// </summary>
    public static List<TyposChar> Accents(KeyStatsDb db, DayScope scope)
    {
        string dated = scope.Filtered ? " AND (app_id <> 0 OR device_id <> 0)" : "";
        var typed = CountByChar(db,
            $"SELECT ch, TOTAL(n) FROM day_char WHERE {scope.Sql} AND kind = {(int)SessionKind.Prose}{dated} GROUP BY ch", scope);
        var errors = CountByChar(db, $"SELECT wanted, TOTAL(n) FROM day_error_pair WHERE {scope.Sql} GROUP BY wanted", scope);
        return [.. TyposApi.AccentedChars.Select(c =>
            new TyposChar(c.ToString(), typed.GetValueOrDefault(c), errors.GetValueOrDefault(c)))];
    }

    private static Dictionary<char, long> CountByChar(KeyStatsDb db, string sql, DayScope scope)
    {
        var map = new Dictionary<char, long>();
        using var cmd = db.Command(sql, scope.Values);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            char c = (char)r.GetInt32(0);
            if (TyposApi.AccentedChars.Contains(c)) map[c] = (long)r.GetDouble(1);
        }
        return map;
    }

    public static TyposTypes Types(Dictionary<DayMetric, long> m) =>
        new(m.GetValueOrDefault(DayMetric.Substitutions), m.GetValueOrDefault(DayMetric.Omissions),
            m.GetValueOrDefault(DayMetric.Insertions), m.GetValueOrDefault(DayMetric.Transpositions));

    public static TyposDeletion Deletion(Dictionary<DayMetric, long> m)
    {
        long presses = m.GetValueOrDefault(DayMetric.Backspaces), held = m.GetValueOrDefault(DayMetric.BackspaceRepeats);
        long words = m.GetValueOrDefault(DayMetric.WordBackspaces), unknown = m.GetValueOrDefault(DayMetric.WordBackspaceUnknown);
        return new TyposDeletion(Math.Max(0, presses - held), held, m.GetValueOrDefault(DayMetric.WordBackspaceChars),
            Math.Max(0, words - unknown), unknown);
    }

    public static Dictionary<DayMetric, long> Metrics(KeyStatsDb db, DayScope scope)
    {
        var map = new Dictionary<DayMetric, long>();
        using var cmd = db.Command($"SELECT metric, TOTAL(value) FROM day_metric WHERE {scope.Sql} GROUP BY metric", scope.Values);
        using var r = cmd.ExecuteReader();
        while (r.Read()) map[(DayMetric)r.GetInt32(0)] = (long)r.GetDouble(1);
        return map;
    }

    // Le délai de détection n'est écrit que sous la sous-clé 0 : la somme de toutes revient à celle-ci.
    public static TimeDistribution Delay(KeyStatsDb db, DayScope scope) =>
        TimeDistribution.Of(LogScale.DetectionDelay, DayHistograms.Sum(db, scope, HistogramKind.DetectionDelayMs));
}
