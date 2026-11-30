using KeyStats.Core.Analysis;
using KeyStats.Core.Input;
using KeyStats.Core.Storage;
using KeyStats.Core.Web;

namespace KeyStats.Core.Stats;

/// <param name="Code">Touche physique (<see cref="KeyCode"/>).</param>
/// <param name="Presses">Appuis, répétitions automatiques non comprises.</param>
/// <param name="ErrorRate">Fautes de prose sur le caractère que produit la touche, rapportées aux caractères de prose qu'elle a tapés ; null sans prose. Null aussi pour les chiffres et opérateurs que le pavé double : le caractère ne dit
/// pas quelle touche l'a tapé.</param>
/// <param name="HoldMs">Durée d'appui médiane ; null sans mesure.</param>
/// <param name="DelayMs">Délai médian entre le caractère précédent et celui de cette touche ; null sans mesure, et pour les
/// caractères que le pavé double.</param>
public sealed record KeyboardKey(int Code, long Presses, double? ErrorRate, double? HoldMs, double? DelayMs);

/// <param name="TopRow">Chiffres tapés sur la rangée du haut.</param>
/// <param name="Numpad">Chiffres tapés sur le pavé numérique.</param>
public sealed record KeyboardDigit(int Digit, long TopRow, long Numpad);

/// <param name="Presses">Appuis sur toutes les touches, y compris celles absentes de <c>Keys</c>.</param>
/// <param name="Keys">Touches qui ont au moins une mesure, par code croissant.</param>
/// <param name="Digits">Chiffres de 0 à 9.</param>
/// <param name="HoldQ1Ms">Premier quartile des durées d'appui des touches qui écrivent, comme <c>hold</c> de
/// <c>/api/rhythm</c> ; null sans mesure.</param>
/// <param name="HoldQ3Ms">Troisième quartile des mêmes durées ; null sans mesure.</param>
public sealed record Keyboard(string From, string To, long Presses, IReadOnlyList<KeyboardKey> Keys,
    IReadOnlyList<KeyboardDigit> Digits, double? HoldQ1Ms, double? HoldQ3Ms);

/// <param name="Minute">Minute de l'horloge murale locale (0 à 1439) : 10 h 05 vaut 605, quel que soit le jour.</param>
public sealed record KeyMinute(int Minute, long Presses);

/// <summary>
/// Appuis d'une touche sur la période, rangés par heure de la journée. Comme les appuis de <see cref="Keyboard"/>, ils
/// viennent de <c>key_minute</c>, qui ne suit que le filtre de clavier : les filtres d'application et de nature ne s'y
/// appliquent pas. Chaque minute est lue à l'heure murale de son instant : l'heure répétée d'un passage à l'heure d'hiver
/// s'ajoute à la première, l'heure sautée au printemps reste vide.
/// </summary>
/// <param name="Days">Jours locaux de la période où la touche a servi ; 0 si elle n'a pas servi.</param>
/// <param name="Minutes">Minutes de la journée qui ont des appuis, sommées sur ces jours, dans l'ordre.</param>
public sealed record KeyboardMinutes(int Code, int Days, IReadOnlyList<KeyMinute> Minutes);

/// <summary>
/// Routes de la page Clavier : <c>/api/keyboard</c> (mesures par touche et origine des chiffres) et
/// <c>/api/keyboard/minutes?key=</c> (appuis d'une touche selon l'heure de la journée).
/// </summary>
public static class KeyboardApi
{
    public const string Path = "/api/keyboard";
    public const string MinutesPath = "/api/keyboard/minutes";

    public static void Register(WebRouter router, StatsContext stats)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(stats);
        router.Get(Path, q => stats.Respond(q, f => Read(stats.Db, stats.Clock, f), StatsJson.Default.Keyboard));
        // TryGetId refuse 0, qui n'est pas un code de touche.
        router.Get(MinutesPath, q => q.TryGetId("key", out int? key) && key < KeyCode.Count
            ? stats.Respond(q, f => Minutes(stats.Db, stats.Clock, f, key.Value), StatsJson.Default.KeyboardMinutes)
            : WebResponse.BadRequest());
    }

    public static Keyboard Read(KeyStatsDb db, LocalDayClock clock, StatsFilter filter)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(filter);
        var range = filter.Range;
        var presses = KeyboardTables.Presses(db, filter.MinuteWhere(clock, range));
        var scope = filter.Where(range);
        var errors = KeyboardTables.ErrorRates(db, scope);
        var byKey = DayHistograms.BySub(db, scope, HistogramKind.HoldMs);
        var holds = KeyboardTables.HoldMedians(byKey);
        var delays = KeyboardTables.DelayMedians(db, scope);
        var codes = new SortedSet<int>(presses.Keys);
        codes.UnionWith(errors.Keys);
        codes.UnionWith(holds.Keys);
        codes.UnionWith(delays.Keys);
        var keys = codes.Select(c => new KeyboardKey(c, presses.GetValueOrDefault(c),
            errors.TryGetValue(c, out double e) ? e : null, holds.TryGetValue(c, out double h) ? h : null,
            delays.TryGetValue(c, out double d) ? d : null)).ToList();
        var hold = KeyLoad.Hold(byKey);
        return new Keyboard(StatsFilter.Iso(range.FromDay), StatsFilter.Iso(range.ToDay), presses.Values.Sum(), keys,
            KeyboardTables.Digits(db, scope), hold.Q1Ms, hold.Q3Ms);
    }

    public static KeyboardMinutes Minutes(KeyStatsDb db, LocalDayClock clock, StatsFilter filter, int key)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(filter);
        // Une ligne peut ne compter que des répétitions (presses = 0) : elle ne compte ni un jour, ni une minute.
        var (where, values) = filter.MinuteWhere(clock, filter.Range);
        where += " AND key = $key AND presses > 0";
        var presses = new long[MinutesPerDay];
        var days = new HashSet<long>();
        using (var cmd = db.Command($"SELECT ts_min, SUM(presses) FROM key_minute WHERE {where} GROUP BY ts_min", [.. values, key]))
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                long utc = r.GetInt64(0);
                long local = utc + clock.UtcOffsetMinutes(utc * 60_000);
                days.Add(Math.DivRem(local, MinutesPerDay, out long minute) - (minute < 0 ? 1 : 0));
                presses[minute < 0 ? minute + MinutesPerDay : minute] += r.GetInt64(1);
            }
        }
        var minutes = new List<KeyMinute>();
        for (int m = 0; m < MinutesPerDay; m++)
            if (presses[m] > 0) minutes.Add(new KeyMinute(m, presses[m]));
        return new KeyboardMinutes(key, days.Count, minutes);
    }

    private const int MinutesPerDay = 1440;
}
