using KeyStats.Core.Analysis;
using KeyStats.Core.Crypto;
using KeyStats.Core.Focus;
using KeyStats.Core.Input;
using KeyStats.Core.Recording;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Tests;

public sealed class RingWriterTests
{
    private static InputEvent Key(long ms) => new(ms, EventKind.KeyDown, KeyCode.Space);

    private static InputEvent[] Drain(EventRing ring)
    {
        var buf = new InputEvent[ring.Capacity];
        return buf[..ring.Read(buf)];
    }

    [Fact]
    public void Apres_une_perte_la_remise_a_zero_prend_la_place_du_trou()
    {
        var ring = new EventRing(4);
        var writer = new RingWriter(ring, () => LockKeys.CapsLock);
        for (int i = 0; i < 4; i++) Assert.True(writer.Write(Key(i)));
        Assert.False(writer.Write(Key(4)));
        Assert.True(writer.ResetOwed);

        Assert.Equal(4, Drain(ring).Length);
        Assert.True(writer.Write(Key(5)));
        var events = Drain(ring);

        Assert.Equal([EventKind.Reset, EventKind.KeyDown], events.Select(e => e.Kind));
        Assert.Equal(5, events[0].Ms);
        Assert.Equal((byte)LockKeys.CapsLock, events[0].Flags);
        Assert.False(writer.ResetOwed);
    }

    [Fact]
    public void Une_seule_place_l_evenement_est_perdu_et_la_remise_reste_due()
    {
        var ring = new EventRing(2);
        var writer = new RingWriter(ring, () => LockKeys.None);
        writer.MarkLost();
        Assert.True(writer.Write(Key(1))); // remise + événement : file pleine
        Assert.False(writer.Write(Key(2)));
        Assert.Equal(1, ring.Read(new InputEvent[1]));

        Assert.False(writer.Write(Key(3))); // une place, il en faut deux
        Assert.True(writer.ResetOwed);
        Assert.Equal(2, ring.Dropped);
        Assert.Equal(1, ring.Count); // rien d'écrit : pas de remise orpheline
    }

    [Fact]
    public void Marqueur_perdu_remise_a_zero_avant_la_frappe_suivante()
    {
        var ring = new EventRing(8);
        var writer = new RingWriter(ring, () => LockKeys.NumLock);
        writer.MarkLost();
        writer.Write(Key(7));

        Assert.Equal([EventKind.Reset, EventKind.KeyDown], Drain(ring).Select(e => e.Kind));
    }
}

public sealed class EventClockPeekTests
{
    private long _ticks, _utc = 1_000_000;

    [Fact]
    public void Lecture_d_un_autre_thread_sur_la_meme_echelle()
    {
        var clock = new EventClock(() => _ticks, () => _utc, frequency: 10_000);
        _ticks += 20_000;
        Assert.Equal(1_002_000, clock.PeekMs());
        Assert.Equal(1_002_000, clock.NowMs());

        _utc = 5_000_000;
        clock.Resync();
        Assert.Equal(5_000_000, clock.PeekMs());
        Assert.Equal(5_000_000, clock.NowMs());
    }

    [Fact]
    public void Recalage_en_arriere_apres_une_lecture_sans_frappe_le_temps_ne_recule_pas()
    {
        var clock = new EventClock(() => _ticks, () => _utc, frequency: 10_000);
        _ticks += 360_000; // 36 s sans frappe, lues par l'autre thread
        long peek = clock.PeekMs();
        Assert.Equal(1_036_000, peek);

        _utc = 1_000_000; // horloge système reculée
        clock.Resync();
        Assert.True(clock.PeekMs() >= peek);
        Assert.True(clock.NowMs() >= peek);
    }
}

public sealed class RingPumpTests
{
    private const string Text = "bonjour tout le monde, ceci est un essai de frappe assez long ";

    private static FocusChange Focus(long ms, string exe, FocusState flags = FocusState.NewWindow) =>
        new() { Ms = ms, Exe = exe, Title = null, Flags = flags };

    private static (EventRing Ring, FocusChannel Channel, Recorder Recorder, RingPump Pump) Setup(TempDb tmp)
    {
        var ring = new EventRing(512);
        var channel = new FocusChannel();
        var rec = new Recorder(tmp.Db, null, new LocalDayClock(TimeZoneInfo.Utc), Typist.Start);
        return (ring, channel, rec, new RingPump(ring, channel, rec));
    }

    private static long Write(EventRing ring, string text, long startMs)
    {
        var typist = new Typist(startMs).Type(text);
        foreach (var e in typist.Events) Assert.True(ring.TryWrite(e));
        return typist.Ms;
    }

    [Fact]
    public void Marqueurs_remplaces_par_la_fenetre_et_inconnus_comptes()
    {
        using var tmp = new TempDb();
        var (ring, channel, rec, pump) = Setup(tmp);
        Assert.True(channel.Publish(Focus(Typist.Start, "winword.exe"), ring));
        long end = Write(ring, Text, Typist.Start + 10);
        ring.TryWrite(new InputEvent(end, EventKind.Focus, 999));
        int written = ring.Count;
        pump.Drain();
        Assert.True(pump.Close(end + 1000));

        Assert.Equal(new PumpCounters(written, 0, 1), pump.Counters);
        Assert.Equal(1, tmp.Count("SELECT COUNT(*) FROM focus"));
        Assert.Equal(1, tmp.Count("SELECT COUNT(*) FROM session"));
    }

    [Fact]
    public void Session_rangee_sous_la_ligne_device_du_clavier_et_non_sous_le_numero_de_la_capture()
    {
        using var tmp = new TempDb();
        tmp.Db.GetOrAddDevice([9], "Clavier déjà connu", 1);
        var ring = new EventRing(512);
        var channel = new FocusChannel();
        var rec = new Recorder(tmp.Db, null, new LocalDayClock(TimeZoneInfo.Utc), Typist.Start);
        var devices = new DeviceRegistry(() => tmp.Db);
        var pump = new RingPump(ring, channel, rec, devices: devices);
        devices.Publish(1, new DeviceInfo([1, 2, 3], "Clavier intégré", 1));
        Assert.True(channel.Publish(Focus(Typist.Start, "winword.exe"), ring));
        long end = Write(ring, Text, Typist.Start + 10);
        pump.Drain();
        Assert.True(pump.Close(end + 1000));

        long device = tmp.Count("SELECT id FROM device WHERE label = 'Clavier intégré'");
        Assert.NotEqual(1, device);
        Assert.Equal(device, tmp.Count("SELECT device_id FROM session"));
    }

    [Fact]
    public void Erreur_comptee_pour_l_evenement_fautif_seul()
    {
        using var tmp = new TempDb();
        var (ring, channel, rec, pump) = Setup(tmp);
        channel.Publish(Focus(Typist.Start, "winword.exe"), ring);
        pump.Drain();
        // Écriture refusée par une transaction ouverte : OnFocus lève, les frappes suivantes passent.
        channel.Publish(Focus(Typist.Start + 1, "chrome.exe", FocusState.NewWindow | FocusState.Secret), ring);
        long end = Write(ring, Text, Typist.Start + 10);
        using (tmp.Db.BeginTransaction())
            pump.Drain();
        Assert.True(pump.Close(end + 1000));

        Assert.Equal(1, pump.Counters.Errors);
        Assert.True(tmp.Count("SELECT SUM(excluded_keys) FROM minute_total") > 0);
        Assert.Equal(0, tmp.Count("SELECT COUNT(*) FROM session"));
    }

    [Fact]
    public void Tick_en_retard_et_jamais_avant_le_dernier_evenement()
    {
        using var tmp = new TempDb();
        var (ring, channel, rec, pump) = Setup(tmp);
        channel.Publish(Focus(Typist.Start, "winword.exe"), ring);
        Write(ring, Text, Typist.Start + 10);
        pump.Drain();
        long batches = rec.Counters.Batches;

        pump.Tick(Typist.Start + Recorder.FlushIntervalMs + RingPump.TickLagMs - 1);
        Assert.Equal(batches, rec.Counters.Batches);
        pump.Tick(Typist.Start + Recorder.FlushIntervalMs + RingPump.TickLagMs);
        Assert.Equal(batches + 1, rec.Counters.Batches);
        // Horloge en arrière : l'heure reste celle du dernier événement, le Recorder ne recule pas
        // et n'écrit pas 60 s après l'heure reculée.
        Write(ring, Text, Typist.Start + Recorder.FlushIntervalMs + 100);
        pump.Drain();
        pump.Tick(Typist.Start);
        pump.Tick(Typist.Start + Recorder.FlushIntervalMs);
        Assert.Equal(batches + 1, rec.Counters.Batches);
    }

    private sealed class Reopener(TempDb tmp, LocalDayClock clock, MasterKey? master = null) : IDisposable
    {
        private readonly List<KeyStatsDb> _opened = [];
        public int Calls;
        public bool Fail;

        public static RawArchiveWriter? Archive(KeyStatsDb db, MasterKey? master) =>
            master is null ? null : new RawArchiveWriter(db, master.PublicKey, new TitleHasher(TitleHasher.NewKey()));

        public Recorder Open(long nowMs)
        {
            Calls++;
            if (Fail) throw new IOException();
            var db = KeyStatsDb.Open(tmp.DbPath);
            _opened.Add(db);
            return new Recorder(db, Archive(db, master), clock, nowMs);
        }

        public void Dispose() => _opened.ForEach(db => db.Dispose());
    }

    [Fact]
    public void Base_en_faute_rouverte_avec_la_fenetre_et_la_pause_en_cours()
    {
        using var tmp = new TempDb();
        var clock = new LocalDayClock(TimeZoneInfo.Utc);
        using var reopener = new Reopener(tmp, clock);
        var ring = new EventRing(512);
        var channel = new FocusChannel();
        var rec = new Recorder(tmp.Db, null, clock, Typist.Start);
        var pump = new RingPump(ring, channel, rec, reopen: reopener.Open);
        Assert.True(rec.RecordStart(Typist.Start));
        channel.Publish(Focus(Typist.Start, "winword.exe"), ring);
        pump.Drain();
        rec.BeginPause(PauseReason.Snooze, Typist.Start + 10);
        tmp.Db.MarkFaultedForTests();
        long now = Typist.Start + RingPump.TickLagMs + 1000;
        pump.Tick(now);

        Assert.Equal(1, reopener.Calls);
        Assert.NotSame(rec, pump.Recorder);
        Assert.False(pump.Recorder.IsFaulted);
        Assert.Equal(PauseReason.Snooze, AgentPulse.Read(tmp.Db)?.PauseReason);
        // Depuis le dernier pouls réussi, rien n'a été écrit : ce temps devient une pause Stopped.
        Assert.Equal(1, tmp.Count($"SELECT COUNT(*) FROM pause WHERE reason = 5 AND start_ms = {Typist.Start} AND end_ms = {now - RingPump.TickLagMs}"));
        pump.Recorder.EndPause(now + 10);
        long end = Write(ring, Text, now + 20);
        pump.Drain();
        Assert.True(pump.Close(end + 1000));
        Assert.Equal(2, tmp.Count("SELECT COUNT(*) FROM focus"));
        Assert.Equal(1, tmp.Count("SELECT COUNT(*) FROM session"));
    }

    [Fact]
    public void Reouverture_comptee_et_compteurs_de_l_enregistrement_en_faute_gardes()
    {
        using var tmp = new TempDb();
        var clock = new LocalDayClock(TimeZoneInfo.Utc);
        using var reopener = new Reopener(tmp, clock);
        var ring = new EventRing(512);
        var rec = new Recorder(tmp.Db, null, clock, Typist.Start);
        var pump = new RingPump(ring, new FocusChannel(), rec, reopen: reopener.Open);
        long end = Write(ring, Text, Typist.Start + 10);
        pump.Drain();
        tmp.Db.MarkFaultedForTests();
        Assert.False(rec.Flush(end));
        var faulted = rec.Counters;
        Assert.Equal(1, faulted.WriteErrors);
        Assert.Equal(1, faulted.StatsDropped);

        pump.Tick(end + RingPump.TickLagMs + 1000);
        Assert.NotSame(rec, pump.Recorder);
        Assert.Equal(1, pump.Counters.Reopens);
        Assert.Equal(faulted + pump.Recorder.Counters, pump.RecorderCounters);
        Assert.Equal(1, pump.RecorderCounters.WriteErrors);
        Assert.Equal(1, pump.RecorderCounters.StatsDropped);
    }

    [Fact]
    public void Reouverture_ratee_comptee_puis_retentee_une_minute_plus_tard()
    {
        using var tmp = new TempDb();
        var clock = new LocalDayClock(TimeZoneInfo.Utc);
        using var reopener = new Reopener(tmp, clock) { Fail = true };
        var rec = new Recorder(tmp.Db, null, clock, Typist.Start);
        var pump = new RingPump(new EventRing(16), new FocusChannel(), rec, reopen: reopener.Open);
        tmp.Db.MarkFaultedForTests();
        long now = Typist.Start + RingPump.TickLagMs;
        pump.Tick(now);
        pump.Tick(now + RingPump.ReopenIntervalMs - 1);
        Assert.Equal(1, reopener.Calls);
        Assert.Equal(1, pump.Counters.Errors);
        Assert.Same(rec, pump.Recorder);
        Assert.Equal(0, pump.Counters.Reopens);

        reopener.Fail = false;
        pump.Tick(now + RingPump.ReopenIntervalMs);
        Assert.Equal(2, reopener.Calls);
        Assert.NotSame(rec, pump.Recorder);
        Assert.Equal(1, pump.Counters.Reopens);
    }

    [Fact]
    public void Verr_Maj_appuye_dans_une_appli_exclue_reporte_apres_une_reouverture()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        var clock = new LocalDayClock(TimeZoneInfo.Utc);
        using var reopener = new Reopener(tmp, clock, master);
        var ring = new EventRing(512);
        var channel = new FocusChannel();
        var rec = new Recorder(tmp.Db, Reopener.Archive(tmp.Db, master), clock, Typist.Start);
        var pump = new RingPump(ring, channel, rec, reopen: reopener.Open);
        Assert.True(rec.RecordStart(Typist.Start));
        channel.Publish(Focus(Typist.Start, "winword.exe"), ring);
        long end = Write(ring, Text, Typist.Start + 10);
        channel.Publish(Focus(end + 100, "keepass.exe", FocusState.NewWindow | FocusState.Excluded), ring);
        var caps = new Typist(end + 200).Key(KeyCode.CapsLock);
        foreach (var e in caps.Events) Assert.True(ring.TryWrite(e));
        pump.Drain();
        tmp.Db.MarkFaultedForTests();
        pump.Tick(caps.Ms + RingPump.TickLagMs + 100);
        Assert.NotSame(rec, pump.Recorder);

        long now = caps.Ms + 1000;
        channel.Publish(Focus(now, "winword.exe"), ring);
        end = Write(ring, Text, now + 10);
        pump.Drain();
        Assert.True(pump.Close(end + 1000));

        string capitals = $"SELECT coalesce(SUM(value), 0) FROM day_metric WHERE metric = {(int)DayMetric.CapsLockCapitals}";
        long live = tmp.Count(capitals);
        Assert.True(live > 0);
        // Le rejeu relit le report des verrous dans le brut, sur une connexion saine.
        using var db = KeyStatsDb.Open(tmp.DbPath);
        Assert.Equal(DayReplay.Done, new HistoryReplay(db, clock, AnalysisSettings.Default).Replay(20261102, master).Outcome);
        Assert.Equal(live, tmp.Count(capitals));
    }

    [Fact]
    public void Base_rouverte_sur_un_autre_fichier_appareils_relus_dans_celui_ci()
    {
        using var tmp = new TempDb();
        using var restored = new TempDb();
        var clock = new LocalDayClock(TimeZoneInfo.Utc);
        var db = tmp.Db;
        var devices = new DeviceRegistry(() => db);
        devices.Publish(1, new DeviceInfo([1, 2, 3], "Clavier intégré", 1));
        var ring = new EventRing(512);
        var channel = new FocusChannel();
        var rec = new Recorder(tmp.Db, null, clock, Typist.Start);
        // Restauration pendant que l'agent tourne : la base rouverte est un autre fichier.
        var pump = new RingPump(ring, channel, rec, reopen: ms =>
        {
            db = restored.Db;
            return new Recorder(restored.Db, null, clock, ms);
        }, devices: devices);
        channel.Publish(Focus(Typist.Start, "winword.exe"), ring);
        long end = Write(ring, Text, Typist.Start + 10);
        pump.Drain();
        tmp.Db.MarkFaultedForTests();
        pump.Tick(end + RingPump.TickLagMs + 1000);
        Assert.NotSame(rec, pump.Recorder);

        end = Write(ring, Text, end + 10_000);
        pump.Drain();
        Assert.True(pump.Close(end + 1000));

        Assert.Equal(1, restored.Count("SELECT COUNT(*) FROM session s JOIN device d ON d.id = s.device_id WHERE d.label = 'Clavier intégré'"));
    }

    [Fact]
    public void Verr_Maj_appuye_dans_une_fenetre_enregistree_dont_le_brut_est_perdu_releve_apres_la_reouverture()
    {
        using var tmp = new TempDb();
        using var master = MasterKey.Generate();
        var clock = new LocalDayClock(TimeZoneInfo.Utc);
        using var reopener = new Reopener(tmp, clock, master);
        var ring = new EventRing(512);
        var channel = new FocusChannel();
        var rec = new Recorder(tmp.Db, Reopener.Archive(tmp.Db, master), clock, Typist.Start);
        var pump = new RingPump(ring, channel, rec, reopen: reopener.Open);
        Assert.True(rec.RecordStart(Typist.Start));
        channel.Publish(Focus(Typist.Start, "winword.exe"), ring);
        // Verr. Maj dans une fenêtre enregistrée, puis faute avant l'écriture du lot : ce brut est perdu.
        var caps = new Typist(Typist.Start + 10).Key(KeyCode.CapsLock);
        foreach (var e in caps.Events) Assert.True(ring.TryWrite(e));
        pump.Drain();
        tmp.Db.MarkFaultedForTests();
        pump.Tick(caps.Ms + RingPump.TickLagMs + 100);
        Assert.NotSame(rec, pump.Recorder);

        long end = Write(ring, Text, caps.Ms + 1000);
        pump.Drain();
        Assert.True(pump.Close(end + 1000));

        string capitals = $"SELECT coalesce(SUM(value), 0) FROM day_metric WHERE metric = {(int)DayMetric.CapsLockCapitals}";
        long live = tmp.Count(capitals);
        Assert.True(live > 0);
        using var db = KeyStatsDb.Open(tmp.DbPath);
        Assert.Equal(DayReplay.Done, new HistoryReplay(db, clock, AnalysisSettings.Default).Replay(20261102, master).Outcome);
        Assert.Equal(live, tmp.Count(capitals));
    }
}
