using KeyStats.Core.Analysis;
using KeyStats.Core.Crypto;
using KeyStats.Core.Focus;
using KeyStats.Core.Recording;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Tests;

public sealed class HistoryReplayTests
{
    private const int Day = 20261102;
    private const string Text = "bonjour tout le monde, ceci est un essai de frappe assez long ";
    private static readonly LocalDayClock Clock = new(TimeZoneInfo.Utc);

    private static FocusChange Focus(long ms, string exe, FocusState flags = FocusState.NewWindow) =>
        new() { Ms = ms, Exe = exe, Title = "Brouillon", Flags = flags };

    private static Recorder Recorder(TempDb tmp, MasterKey? master) =>
        new(tmp.Db, master is null ? null : new RawArchiveWriter(tmp.Db, master.PublicKey, new TitleHasher(TitleHasher.NewKey())),
            Clock, Typist.Start);

    private static long Feed(Recorder rec, string text, long startMs)
    {
        var typist = new Typist(startMs).Type(text);
        foreach (var e in typist.Events) rec.OnEvent(e);
        return typist.Ms;
    }

    /// <summary>Deux phrases séparées de 3 s : une session avec l'écart par défaut (5 s).</summary>
    private static long RecordTwoPhrases(Recorder rec, long startMs)
    {
        rec.OnFocus(Focus(startMs, "winword.exe"));
        long end = Feed(rec, Text, startMs + 10);
        return Feed(rec, Text, end + 3_000);
    }

    [Fact]
    public void Seuils_actuels_appliques_au_brut_du_jour()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        var rec = Recorder(tmp, master);
        Assert.True(rec.Close(RecordTwoPhrases(rec, Typist.Start)));
        Assert.Equal(1, tmp.Count("SELECT COUNT(*) FROM session"));
        long keys = tmp.Count("SELECT SUM(keys) FROM minute_total");

        var replay = new HistoryReplay(tmp.Db, Clock, new AnalysisSettings { SessionGapMs = 2_000 });
        Assert.Equal(DayReplay.Done, replay.Replay(Day, master).Outcome);

        Assert.Equal(2, tmp.Count("SELECT COUNT(*) FROM session"));
        Assert.Equal(keys, tmp.Count("SELECT SUM(keys) FROM minute_total"));
        Assert.Equal(DayReplay.Done, replay.Replay(Day, master).Outcome);
        Assert.Equal(2, tmp.Count("SELECT COUNT(*) FROM session"));
        Assert.Equal(keys, tmp.Count("SELECT SUM(keys) FROM minute_total"));
    }

    [Fact]
    public void Compteurs_des_applis_exclues_gardes()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        var rec = Recorder(tmp, master);
        long end = RecordTwoPhrases(rec, Typist.Start);
        rec.OnFocus(Focus(end + 100, "keepass.exe", FocusState.NewWindow | FocusState.Excluded));
        Assert.True(rec.Close(Feed(rec, "motdepasse", end + 200)));
        long excluded = tmp.Count("SELECT SUM(excluded_keys) FROM minute_total");
        Assert.True(excluded > 0);

        Assert.Equal(DayReplay.Done, new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default).Replay(Day, master).Outcome);

        Assert.Equal(excluded, tmp.Count("SELECT SUM(excluded_keys) FROM minute_total"));
    }

    [Fact]
    public void Verr_Maj_appuye_dans_une_appli_exclue_rejoue_comme_en_direct()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        var rec = Recorder(tmp, master);
        long end = RecordTwoPhrases(rec, Typist.Start);
        rec.OnFocus(Focus(end + 100, "keepass.exe", FocusState.NewWindow | FocusState.Excluded));
        var caps = new Typist(end + 200).Key(Input.KeyCode.CapsLock);
        foreach (var e in caps.Events) rec.OnEvent(e);
        rec.OnFocus(Focus(caps.Ms + 100, "winword.exe"));
        Assert.True(rec.Close(Feed(rec, Text, caps.Ms + 200)));
        string capitals = $"SELECT coalesce(SUM(value), 0) FROM day_metric WHERE metric = {(int)DayMetric.CapsLockCapitals}";
        long live = tmp.Count(capitals);
        Assert.True(live > 0);

        Assert.Equal(DayReplay.Done, new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default).Replay(Day, master).Outcome);

        Assert.Equal(live, tmp.Count(capitals));
    }

    [Fact]
    public void Verr_Num_appuye_dans_une_appli_exclue_rejoue_comme_en_direct()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        var rec = Recorder(tmp, master);
        long end = RecordTwoPhrases(rec, Typist.Start);
        rec.OnFocus(Focus(end + 100, "keepass.exe", FocusState.NewWindow | FocusState.Excluded));
        var num = new Typist(end + 200).Key(Input.KeyCode.NumLock);
        foreach (var e in num.Events) rec.OnEvent(e);
        rec.OnFocus(Focus(num.Ms + 100, "winword.exe"));
        Assert.True(rec.Close(FeedNumpad(rec, num.Ms + 200)));

        AssertReplayMatchesLive(tmp, master, DayMetric.CharsTyped);
    }

    [Fact]
    public void Verr_Maj_appuye_dans_une_appli_exclue_ligne_focus_ratee_reporte_a_la_fenetre_suivante()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        var rec = Recorder(tmp, master);
        long end = RecordTwoPhrases(rec, Typist.Start);
        rec.OnFocus(Focus(end + 100, "keepass.exe", FocusState.NewWindow | FocusState.Excluded));
        var caps = new Typist(end + 200).Key(Input.KeyCode.CapsLock);
        foreach (var e in caps.Events) rec.OnEvent(e);
        tmp.Db.Exec("CREATE TEMP TRIGGER fail_focus BEFORE INSERT ON focus BEGIN SELECT RAISE(ABORT, 'x'); END");
        rec.OnFocus(Focus(caps.Ms + 100, "winword.exe"));
        tmp.Db.Exec("DROP TRIGGER fail_focus");
        rec.OnFocus(Focus(caps.Ms + 200, "notepad.exe"));
        Assert.True(rec.Close(Feed(rec, Text, caps.Ms + 300)));

        AssertReplayMatchesLive(tmp, master, DayMetric.CapsLockCapitals);
    }

    [Fact]
    public void Verr_Maj_appuye_dans_une_appli_exclue_pause_en_cours_reporte_a_la_fenetre_suivante()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        var rec = Recorder(tmp, master);
        long end = RecordTwoPhrases(rec, Typist.Start);
        rec.OnFocus(Focus(end + 100, "keepass.exe", FocusState.NewWindow | FocusState.Excluded));
        var caps = new Typist(end + 200).Key(Input.KeyCode.CapsLock);
        foreach (var e in caps.Events) rec.OnEvent(e);
        // Sans le Reset que l'agent pousse après la reprise : seul le report du Recorder est en jeu ici.
        rec.BeginPause(PauseReason.Snooze, caps.Ms + 50);
        rec.OnFocus(Focus(caps.Ms + 100, "winword.exe"));
        rec.EndPause(caps.Ms + 150);
        rec.OnFocus(Focus(caps.Ms + 200, "notepad.exe"));
        Assert.True(rec.Close(Feed(rec, Text, caps.Ms + 300)));

        AssertReplayMatchesLive(tmp, master, DayMetric.CapsLockCapitals);
    }

    private static long FeedNumpad(Recorder rec, long startMs)
    {
        var typist = new Typist(startMs);
        for (int i = 0; i < 20; i++) typist.Key(Input.KeyCode.Num1).Key(Input.KeyCode.Num2);
        foreach (var e in typist.Events) rec.OnEvent(e);
        return typist.Ms;
    }

    private static void AssertReplayMatchesLive(TempDb tmp, MasterKey master, DayMetric metric)
    {
        string query = $"SELECT coalesce(SUM(value), 0) FROM day_metric WHERE metric = {(int)metric}";
        long live = tmp.Count(query);
        Assert.True(live > 0);
        Assert.Equal(DayReplay.Done, new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default).Replay(Day, master).Outcome);
        Assert.Equal(live, tmp.Count(query));
    }

    /// <summary>Par jour : sessions, caractères des sessions, caractères du jour et touches par minute.</summary>
    private static string Snapshot(TempDb tmp, long midnight) =>
        $"{tmp.Count("SELECT COUNT(*) FROM session WHERE day = 20261102")} {tmp.Count("SELECT COUNT(*) FROM session WHERE day = 20261103")}"
        + $" {tmp.Count("SELECT coalesce(SUM(chars), 0) FROM session WHERE day = 20261102")} {tmp.Count("SELECT coalesce(SUM(chars), 0) FROM session WHERE day = 20261103")}"
        + $" {tmp.Count("SELECT coalesce(SUM(n), 0) FROM day_char WHERE day = 20261102")} {tmp.Count("SELECT coalesce(SUM(n), 0) FROM day_char WHERE day = 20261103")}"
        + $" {tmp.Count($"SELECT coalesce(SUM(keys), 0) FROM minute_total WHERE ts_min < {midnight / 60_000}")} {tmp.Count($"SELECT coalesce(SUM(keys), 0) FROM minute_total WHERE ts_min >= {midnight / 60_000}")}";

    [Fact]
    public void Session_a_cheval_sur_minuit_rejouee_avec_la_veille()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        long midnight = Clock.MidnightUtcMs(new DateTime(2026, 11, 3));
        var rec = Recorder(tmp, master);
        rec.OnFocus(Focus(midnight - 20_000, "winword.exe"));
        Assert.True(rec.Close(Feed(rec, Text + Text, midnight - 15_000)));
        Assert.Equal(1, tmp.Count($"SELECT COUNT(*) FROM session WHERE start_ms < {midnight} AND end_ms > {midnight}"));
        Assert.True(tmp.Count($"SELECT COUNT(*) FROM raw_block WHERE start_ms < {midnight} AND end_ms >= {midnight}") > 0);
        string before = Snapshot(tmp, midnight);

        var replay = new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default);
        Assert.Equal(new ReplayResult(DayReplay.Done, 20261102, 20261103), replay.Replay(20261103, master));
        Assert.Equal(before, Snapshot(tmp, midnight));
        Assert.Equal(new ReplayResult(DayReplay.Done, 20261102, 20261103), replay.Replay(20261102, master));
        Assert.Equal(before, Snapshot(tmp, midnight));
    }

    [Fact]
    public void Brut_perdu_annule_le_rejeu()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        var rec = Recorder(tmp, master);
        long end = RecordTwoPhrases(rec, Typist.Start);
        rec.OnFocus(Focus(end + 100, "notepad.exe"));
        Assert.True(rec.Close(Feed(rec, Text, end + 200)));
        Assert.True(tmp.Count("SELECT COUNT(*) FROM raw_block") > 1);
        tmp.Db.Exec("DELETE FROM raw_block WHERE id = (SELECT max(id) FROM raw_block)");
        long keys = tmp.Count("SELECT SUM(keys) FROM minute_total");
        long ids = tmp.Count("SELECT SUM(id) FROM session");

        var replay = new HistoryReplay(tmp.Db, Clock, new AnalysisSettings { SessionGapMs = 2_000 });
        Assert.Equal(DayReplay.Incomplete, replay.Replay(Day, master).Outcome);

        Assert.Equal(ids, tmp.Count("SELECT SUM(id) FROM session"));
        Assert.Equal(keys, tmp.Count("SELECT SUM(keys) FROM minute_total"));
    }

    [Fact]
    public void Groupe_sans_bord_libre_refuse()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        long midnight = Clock.MidnightUtcMs(new DateTime(2026, 11, 3));
        var rec = Recorder(tmp, master);
        rec.OnFocus(Focus(midnight - 20_000, "winword.exe"));
        Assert.True(rec.Close(Feed(rec, Text + Text, midnight - 15_000)));
        string before = Snapshot(tmp, midnight);

        // Plafond à zéro jour : la session qui traverse minuit touche déjà le bord du groupe.
        var replay = new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default, maxSpreadDays: 0);
        Assert.Equal(new ReplayResult(DayReplay.TooWide, 20261103, 20261103), replay.Replay(20261103, master));
        Assert.Equal(before, Snapshot(tmp, midnight));
        var wide = new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default, maxSpreadDays: 1);
        Assert.Equal(DayReplay.Done, wide.Replay(20261103, master).Outcome);
    }

    [Fact]
    public void Groupe_qui_touche_le_jour_en_cours_refuse()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        long midnight = Clock.MidnightUtcMs(new DateTime(2026, 11, 3));
        var rec = Recorder(tmp, master);
        rec.OnFocus(Focus(midnight - 20_000, "winword.exe"));
        Assert.True(rec.Close(Feed(rec, Text + Text, midnight - 15_000)));
        string before = Snapshot(tmp, midnight);

        // Le 3 est le jour en cours : la session de la veille qui y déborde ne permet pas de rejouer le 2.
        var replay = new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default);
        Assert.Equal(new ReplayResult(DayReplay.Current, 20261102, 20261103), replay.Replay(20261102, master, beforeDay: 20261103));
        Assert.Equal(before, Snapshot(tmp, midnight));
    }

    [Fact]
    public void Session_encore_ouverte_dans_l_agent_bloque_la_veille()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        long midnight = Clock.MidnightUtcMs(new DateTime(2026, 11, 3));
        var rec = Recorder(tmp, master);
        rec.OnFocus(Focus(midnight - 20_000, "winword.exe"));
        // L'agent a écrit le brut et les compteurs, mais la session commencée la veille continue après minuit.
        Assert.True(rec.Flush(Feed(rec, Text + Text, midnight - 15_000)));
        Assert.Equal(0, tmp.Count("SELECT COUNT(*) FROM session"));
        string before = Snapshot(tmp, midnight);

        var replay = new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default);
        Assert.Equal(new ReplayResult(DayReplay.Current, 20261102, 20261102), replay.Replay(20261102, master, beforeDay: 20261103));
        Assert.Equal(before, Snapshot(tmp, midnight));

        // Une fois la session close, elle traverse minuit : le groupe touche le jour en cours.
        Assert.True(rec.Close(midnight + 60_000));
        Assert.Equal(1, tmp.Count("SELECT COUNT(*) FROM session WHERE day = 20261102"));
        Assert.Equal(DayReplay.Current, replay.Replay(20261102, master, beforeDay: 20261103).Outcome);
        // La session est rangée au jour de son début, les caractères tapés après minuit au lendemain.
        Assert.True(tmp.Count("SELECT SUM(n) FROM day_char WHERE day = 20261103") > 0);
        Assert.True(tmp.Count("SELECT COUNT(*) FROM day_bigram WHERE day = 20261103") > 0);
        Assert.Equal(tmp.Count("SELECT SUM(typed) FROM session"), tmp.Count("SELECT SUM(n) FROM day_char"));
    }

    [Fact]
    public void Session_ouverte_sans_brut_ecrit_apres_minuit_bloque_la_veille()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        long midnight = Clock.MidnightUtcMs(new DateTime(2026, 11, 3));
        var rec = Recorder(tmp, master);
        rec.OnFocus(Focus(midnight - 60_000, "winword.exe"));
        // Dernière écriture de l'agent 30 s avant minuit ; la frappe continue, rien d'autre n'est encore écrit.
        long last = Feed(rec, Text, midnight - 55_000);
        Assert.True(rec.Flush(last));
        Feed(rec, Text + Text, last + 300);
        Assert.Equal(0, tmp.Count("SELECT COUNT(*) FROM session"));
        string before = Snapshot(tmp, midnight);

        var replay = new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default);
        Assert.Equal(DayReplay.Current, replay.Replay(20261102, master, beforeDay: 20261103).Outcome);
        Assert.Equal(before, Snapshot(tmp, midnight));
        // Les jours plus anciens ne sont pas concernés : l'agent ne tient que la session en cours.
        Assert.Equal(DayReplay.Done, replay.Replay(20261102, master, beforeDay: 20261104).Outcome);
    }

    [Fact]
    public void Session_ecrite_plusieurs_fois_apres_minuit_bloque_la_veille()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        long midnight = Clock.MidnightUtcMs(new DateTime(2026, 11, 3));
        var rec = Recorder(tmp, master);
        rec.OnFocus(Focus(midnight - 60_000, "winword.exe"));
        // Frappe continue de 23:59 à 00:02, écrite à 00:00:30 et à 00:01:30 : la session est toujours ouverte.
        long ms = midnight - 55_000;
        foreach (long flushAt in new[] { midnight + 30_000, midnight + 90_000, midnight + 150_000 })
        {
            while (ms < flushAt) ms = Feed(rec, Text, ms) + 300;
            Assert.True(rec.Flush(ms));
        }
        Assert.Equal(0, tmp.Count("SELECT COUNT(*) FROM session"));

        var replay = new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default);
        Assert.Equal(DayReplay.Current, replay.Replay(20261102, master, beforeDay: 20261103).Outcome);
    }

    [Fact]
    public void Caracteres_d_une_session_trop_courte_ranges_au_jour_de_leur_frappe()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        long midnight = Clock.MidnightUtcMs(new DateTime(2026, 11, 3));
        var rec = Recorder(tmp, master);
        rec.OnFocus(Focus(midnight - 5_000, "winword.exe"));
        long end = Feed(rec, "bonjour", midnight - 1_000);
        rec.Tick(end + 6_000);
        Assert.True(rec.Flush(end + 6_000));

        Assert.Equal(0, tmp.Count("SELECT COUNT(*) FROM session"));
        Assert.True(tmp.Count("SELECT SUM(n) FROM day_char WHERE day = 20261102") > 0);
        Assert.True(tmp.Count("SELECT SUM(n) FROM day_char WHERE day = 20261103") > 0);

        // Rien d'écrit après le silence qui la clôt : la veille attend. Une frappe écrite plus tard le prouve.
        var replay = new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default);
        Assert.Equal(DayReplay.Current, replay.Replay(20261102, master, beforeDay: 20261103).Outcome);
        Assert.True(rec.Close(Feed(rec, "salut", end + 600_000)));
        Assert.Equal(DayReplay.Done, replay.Replay(20261102, master, beforeDay: 20261103).Outcome);
    }

    [Fact]
    public void Session_close_juste_avant_minuit_ne_bloque_pas_la_veille()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        long midnight = Clock.MidnightUtcMs(new DateTime(2026, 11, 3));
        var rec = Recorder(tmp, master);
        rec.OnFocus(Focus(midnight - 45_000, "winword.exe"));
        long end = Feed(rec, Text + Text, midnight - 40_000);
        Assert.True(end < midnight && end > midnight - 5_000);
        Assert.True(rec.Close(end + 6_000));

        var replay = new HistoryReplay(tmp.Db, Clock, AnalysisSettings.Default);
        Assert.Equal(DayReplay.Done, replay.Replay(20261102, master, beforeDay: 20261103).Outcome);
        Assert.Equal(1, tmp.Count("SELECT COUNT(*) FROM session WHERE day = 20261102"));
    }

    [Fact]
    public void Jour_sans_brut_garde_tel_quel()
    {
        using var tmp = new TempDb();
        var plain = Recorder(tmp, null);
        Assert.True(plain.Close(RecordTwoPhrases(plain, Typist.Start)));
        using var master = MasterKey.Generate();
        var replay = new HistoryReplay(tmp.Db, Clock, new AnalysisSettings { SessionGapMs = 2_000 });

        Assert.Equal(DayReplay.NoRaw, replay.Replay(Day, master).Outcome);

        var rec = new Recorder(tmp.Db, new RawArchiveWriter(tmp.Db, master.PublicKey, new TitleHasher(TitleHasher.NewKey())),
            Clock, Typist.Start + 3_600_000);
        Assert.True(rec.Close(RecordTwoPhrases(rec, Typist.Start + 3_600_000)));
        Assert.Equal(DayReplay.NoRaw, replay.Replay(Day, master).Outcome);
        Assert.Equal(2, tmp.Count("SELECT COUNT(*) FROM session"));
    }
}
