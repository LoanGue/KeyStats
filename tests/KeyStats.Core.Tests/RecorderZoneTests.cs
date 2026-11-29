using KeyStats.Core.Analysis;
using KeyStats.Core.Focus;
using KeyStats.Core.Recording;

namespace KeyStats.Core.Tests;

/// <summary>Décalage du fuseau noté avec chaque session (#186) : une session garde celui de sa frappe.</summary>
public sealed class RecorderZoneTests
{
    private const string Text = "bonjour tout le monde, ceci est un essai de frappe assez long ";

    private static long Feed(Recorder rec, string text, long startMs)
    {
        var typist = new Typist(startMs).Type(text);
        foreach (var e in typist.Events) rec.OnEvent(e);
        return typist.Ms;
    }

    private static object? Offsets(TempDb tmp) =>
        tmp.Db.Scalar("SELECT group_concat(utc_offset_min, ',') FROM (SELECT utc_offset_min FROM session ORDER BY start_ms)");

    [Fact]
    public void Deux_sessions_de_part_et_d_autre_d_un_changement_de_fuseau_gardent_leur_decalage()
    {
        using var tmp = new TempDb();
        var rec = new Recorder(tmp.Db, null, new LocalDayClock(TimeZoneInfo.Utc), Typist.Start);
        rec.OnFocus(new FocusChange { Ms = Typist.Start, Exe = "winword.exe", Title = null, Flags = FocusState.NewWindow });
        long end = Feed(rec, Text, Typist.Start + 10);
        rec.SetZone(TimeZoneInfo.CreateCustomTimeZone("Essai +5:30", TimeSpan.FromMinutes(330), "Essai", "Essai"), end);
        // Au-delà de l'écart qui coupe une session : la seconde commence dans le nouveau fuseau.
        Assert.True(rec.Close(Feed(rec, Text, end + AnalysisSettings.Default.SessionGapMs + 1_000)));

        Assert.Equal("0,330", Offsets(tmp));
    }

    [Fact]
    public void Deux_sessions_de_part_et_d_autre_du_passage_a_l_heure_d_hiver_gardent_leur_decalage()
    {
        using var tmp = new TempDb();
        var paris = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");
        // 25 octobre 2026, 00:30 UTC (02:30 heure d'été) ; le passage a lieu à 01:00 UTC.
        long before = DateTimeOffset.Parse("2026-10-25T00:30:00Z", System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();
        var rec = new Recorder(tmp.Db, null, new LocalDayClock(paris), before);
        rec.OnFocus(new FocusChange { Ms = before, Exe = "winword.exe", Title = null, Flags = FocusState.NewWindow });
        Feed(rec, Text, before + 10);
        Assert.True(rec.Close(Feed(rec, Text, before + 3_600_000)));

        Assert.Equal("120,60", Offsets(tmp));
    }
}
