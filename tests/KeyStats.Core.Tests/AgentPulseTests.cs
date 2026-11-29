using KeyStats.Core.Analysis;
using KeyStats.Core.Recording;
using KeyStats.Core.Stats;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Tests;

public sealed class AgentPulseTests
{
    private const long T = Typist.Start;
    private const long Minute = 60_000;

    [Fact]
    public void Pouls_relu_tel_qu_ecrit_et_valeur_etrangere_ignoree()
    {
        var pulse = new AgentPulse(T, T - 5000, PauseReason.Snooze);
        Assert.Equal(pulse, AgentPulse.Decode(pulse.Encode()));
        Assert.Null(AgentPulse.Decode(null));
        Assert.Null(AgentPulse.Decode(new byte[8]));
        var bad = pulse.Encode();
        bad[16] = 99;
        Assert.Null(AgentPulse.Decode(bad));
    }

    [Fact]
    public void Au_demarrage_la_pause_en_cours_jusqu_au_pouls_puis_l_arret_jusqu_a_maintenant()
    {
        var pulse = new AgentPulse(T, T - 10 * Minute, PauseReason.Locked);
        Assert.Equal([new PendingPause(T - 10 * Minute, T, PauseReason.Locked), new PendingPause(T, T + 60 * Minute, PauseReason.Stopped)],
            pulse.Recovered(T + 60 * Minute));
        // Horloge revenue en arrière : pas de période à l'envers.
        Assert.Equal([new PendingPause(T - 10 * Minute, T, PauseReason.Locked)], pulse.Recovered(T - Minute));
    }

    [Fact]
    public void Arret_propre_compte_comme_arrete_des_maintenant()
    {
        var closed = new AgentPulse(T, T, PauseReason.Stopped);
        Assert.Equal([new PendingPause(T, T + Minute, PauseReason.Stopped)], closed.Pending(T + Minute));
        Assert.Equal([new PendingPause(T, T + 60 * Minute, PauseReason.Stopped)], closed.Recovered(T + 60 * Minute));
    }

    [Fact]
    public void Agent_vivant_seule_la_pause_en_cours_agent_muet_compte_comme_arrete()
    {
        Assert.Empty(new AgentPulse(T).Pending(T + Minute));
        var paused = new AgentPulse(T, T - Minute, PauseReason.Snooze);
        Assert.Equal([new PendingPause(T - Minute, T + Minute, PauseReason.Snooze)], paused.Pending(T + Minute));
        long late = T + AgentPulse.StaleMs + 1;
        Assert.Equal([new PendingPause(T - Minute, T, PauseReason.Snooze), new PendingPause(T, late, PauseReason.Stopped)],
            paused.Pending(late));
    }

    [Fact]
    public void Enregistreur_ecrit_le_temps_arrete_et_son_pouls()
    {
        using var tmp = new TempDb();
        tmp.Db.SetMeta(AgentPulse.MetaKey, new AgentPulse(T - 30 * Minute, T - 40 * Minute, PauseReason.Locked).Encode());
        var rec = new Recorder(tmp.Db, null, new LocalDayClock(TimeZoneInfo.Utc), T);

        Assert.True(rec.RecordStart(T));
        Assert.Equal(1, tmp.Count($"SELECT COUNT(*) FROM pause WHERE reason = 2 AND start_ms = {T - 40 * Minute} AND end_ms = {T - 30 * Minute}"));
        Assert.Equal(1, tmp.Count($"SELECT COUNT(*) FROM pause WHERE reason = 5 AND start_ms = {T - 30 * Minute} AND end_ms = {T}"));
        Assert.Equal(new AgentPulse(T), AgentPulse.Read(tmp.Db));

        // Le pouls suit la pause en cours, même sans rien d'autre à écrire.
        rec.BeginPause(PauseReason.Snooze, T + Minute);
        rec.Tick(T + Minute + Recorder.FlushIntervalMs);
        Assert.Equal(new AgentPulse(T + Minute + Recorder.FlushIntervalMs, T + Minute, PauseReason.Snooze), AgentPulse.Read(tmp.Db));

        Assert.True(rec.Close(T + 5 * Minute));
        Assert.Equal(new AgentPulse(T + 5 * Minute, T + 5 * Minute, PauseReason.Stopped), AgentPulse.Read(tmp.Db));
        Assert.Equal(1, tmp.Count($"SELECT COUNT(*) FROM pause WHERE reason = 1 AND end_ms = {T + 5 * Minute}"));
    }

    private static Recorder StoppedSince(TempDb tmp, long aliveMs)
    {
        tmp.Db.SetMeta(AgentPulse.MetaKey, new AgentPulse(aliveMs).Encode());
        return new Recorder(tmp.Db, null, new LocalDayClock(TimeZoneInfo.Utc), T);
    }

    private static void Fail(TempDb tmp) =>
        tmp.Db.Exec("CREATE TEMP TRIGGER fail_pause BEFORE INSERT ON pause BEGIN SELECT RAISE(ABORT, 'x'); END");

    private static void Heal(TempDb tmp) => tmp.Db.Exec("DROP TRIGGER fail_pause");

    [Fact]
    public void Demarrage_refuse_le_temps_arrete_part_avec_le_lot_suivant()
    {
        using var tmp = new TempDb();
        var rec = StoppedSince(tmp, T - 30 * Minute);
        Fail(tmp);
        Assert.False(rec.RecordStart(T));
        Assert.Equal(new AgentPulse(T - 30 * Minute), AgentPulse.Read(tmp.Db));
        Heal(tmp);

        Assert.True(rec.Flush(T + Minute));
        Assert.Equal(1, tmp.Count($"SELECT COUNT(*) FROM pause WHERE reason = 5 AND start_ms = {T - 30 * Minute} AND end_ms = {T}"));
        Assert.Equal(new AgentPulse(T + Minute), AgentPulse.Read(tmp.Db));
    }

    [Fact]
    public void Refus_trop_long_le_temps_arrete_rattrape_n_est_pas_abandonne()
    {
        using var tmp = new TempDb();
        var rec = StoppedSince(tmp, T - 30 * Minute);
        Fail(tmp);
        Assert.False(rec.RecordStart(T));
        Assert.False(rec.Flush(T + Recorder.MaxFailingMs));
        Assert.Equal(1, rec.Counters.StatsDropped);
        Heal(tmp);

        Assert.True(rec.Flush(T + Recorder.MaxFailingMs + 1));
        Assert.Equal(1, tmp.Count($"SELECT COUNT(*) FROM pause WHERE reason = 5 AND start_ms = {T - 30 * Minute} AND end_ms = {T}"));
    }

    [Fact]
    public void Lot_sans_rien_que_le_pouls_n_est_pas_compte()
    {
        using var tmp = new TempDb();
        var rec = new Recorder(tmp.Db, null, new LocalDayClock(TimeZoneInfo.Utc), T);
        Assert.True(rec.RecordStart(T));
        long batches = rec.Counters.Batches;
        rec.Tick(T + Recorder.FlushIntervalMs);

        Assert.Equal(new AgentPulse(T + Recorder.FlushIntervalMs), AgentPulse.Read(tmp.Db));
        Assert.Equal(batches, rec.Counters.Batches);
    }

    [Fact]
    public void Premier_demarrage_sans_pouls_rien_d_arrete()
    {
        using var tmp = new TempDb();
        var rec = new Recorder(tmp.Db, null, new LocalDayClock(TimeZoneInfo.Utc), T);
        Assert.True(rec.RecordStart(T));
        Assert.Equal(0, tmp.Count("SELECT COUNT(*) FROM pause"));
        Assert.Equal(new AgentPulse(T), AgentPulse.Read(tmp.Db));
    }

    [Fact]
    public void Journee_compte_la_pause_en_cours_et_l_agent_arrete_comme_non_observes()
    {
        using var tmp = new TempDb();
        var clock = new LocalDayClock(TimeZoneInfo.Utc);
        int today = clock.DayKey(T);
        long midnight = clock.MidnightUtcMs(LocalDayClock.DateOf(today));
        // Pause par l'icône en cours depuis 30 min, agent vivant : non observée jusqu'à maintenant.
        tmp.Db.SetMeta(AgentPulse.MetaKey, new AgentPulse(T - Minute, T - 30 * Minute, PauseReason.Snooze).Encode());
        tmp.Db.AddPause(T - 40 * Minute, T - 20 * Minute, PauseReason.Locked);
        var live = ActivityTimeline.Read(tmp.Db, clock, today, T, today);
        Assert.Equal([new TimeSpanMs(T - 40 * Minute, T)], live.Unobserved);

        // Agent muet depuis une heure : arrêté depuis son dernier pouls.
        tmp.Db.SetMeta(AgentPulse.MetaKey, new AgentPulse(T - 60 * Minute).Encode());
        var stopped = ActivityTimeline.Read(tmp.Db, clock, today, T, today);
        Assert.Equal(new TimeSpanMs(Math.Max(midnight, T - 60 * Minute), T), stopped.Unobserved[0]);
        Assert.Equal(T - Math.Max(midnight, T - 60 * Minute), stopped.UnobservedMs);
    }
}
