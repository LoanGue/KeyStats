using KeyStats.Core.Analysis;
using KeyStats.Core.Focus;
using KeyStats.Core.Input;
using KeyStats.Core.Recording;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Tests;

public sealed class DeviceRegistryTests
{
    private static readonly DeviceInfo Laptop = new([1, 2, 3], "Clavier intégré", 1);
    private static readonly DeviceInfo External = new([4, 5, 6], "Clavier USB 046D:C31C", 1);

    [Fact]
    public void Deux_appareils_deux_lignes_device()
    {
        using var tmp = new TempDb();
        var registry = new DeviceRegistry(() => tmp.Db);
        registry.Publish(1, Laptop);
        registry.Publish(2, External);

        ushort laptop = registry.Resolve(1, 0), external = registry.Resolve(2, 0);

        Assert.NotEqual(0, laptop);
        Assert.NotEqual(0, external);
        Assert.NotEqual(laptop, external);
        Assert.Equal(laptop, registry.Resolve(1, 0));
        Assert.Equal(2, tmp.Count("SELECT COUNT(*) FROM device"));
        Assert.Equal(1, tmp.Count($"SELECT COUNT(*) FROM device WHERE id = {external} AND label = 'Clavier USB 046D:C31C' AND kind = 1"));
    }

    [Fact]
    public void Meme_materiel_apres_redemarrage_meme_ligne()
    {
        using var tmp = new TempDb();
        var first = new DeviceRegistry(() => tmp.Db);
        first.Publish(1, Laptop);
        first.Publish(2, External);
        Assert.NotEqual(0, first.Resolve(1, 0));
        ushort external = first.Resolve(2, 0);

        // Nouvelle exécution : le clavier externe tape le premier et reçoit le numéro 1 de la capture.
        var second = new DeviceRegistry(() => tmp.Db);
        second.Publish(1, External);

        Assert.Equal(external, second.Resolve(1, 0));
        Assert.Equal(2, tmp.Count("SELECT COUNT(*) FROM device"));
    }

    [Fact]
    public void Appareil_inconnu_ou_non_publie_reste_a_zero()
    {
        using var tmp = new TempDb();
        var registry = new DeviceRegistry(() => tmp.Db);

        Assert.Equal(0, registry.Resolve(0, 0));
        Assert.Equal(0, registry.Resolve(3, 0));
        Assert.Equal(0, tmp.Count("SELECT COUNT(*) FROM device"));
    }

    [Fact]
    public void Base_qui_refuse_l_ecriture_zero_puis_nouvel_essai()
    {
        using var tmp = new TempDb();
        var registry = new DeviceRegistry(() => tmp.Db);
        registry.Publish(1, Laptop);
        tmp.Db.Exec("CREATE TEMP TRIGGER fail_device BEFORE INSERT ON device BEGIN SELECT RAISE(ABORT, 'x'); END");

        Assert.Equal(0, registry.Resolve(1, 0));

        tmp.Db.Exec("DROP TRIGGER fail_device");
        Assert.Equal(0, registry.Resolve(1, DeviceRegistry.RetryMs - 1));
        Assert.NotEqual(0, registry.Resolve(1, DeviceRegistry.RetryMs));
    }

    [Fact]
    public void Appareil_refuse_ne_retarde_pas_les_autres()
    {
        using var tmp = new TempDb();
        var registry = new DeviceRegistry(() => tmp.Db);
        registry.Publish(1, Laptop);
        tmp.Db.Exec("CREATE TEMP TRIGGER fail_device BEFORE INSERT ON device BEGIN SELECT RAISE(ABORT, 'x'); END");
        Assert.Equal(0, registry.Resolve(1, 0));

        tmp.Db.Exec("DROP TRIGGER fail_device");
        registry.Publish(2, External);

        Assert.NotEqual(0, registry.Resolve(2, 1));
        Assert.Equal(0, registry.Resolve(1, 1));
    }

    [Fact]
    public void Numero_de_capture_eleve_resolu()
    {
        using var tmp = new TempDb();
        var registry = new DeviceRegistry(() => tmp.Db);
        registry.Publish(300, External);

        var e = registry.Persist(new InputEvent(5, EventKind.KeyDown, 30, 300));

        Assert.Equal(registry.Resolve(300, 0), e.Device);
        Assert.NotEqual(0, e.Device);
        Assert.Equal(30, e.Key);
    }

    [Fact]
    public void Historique_d_avant_l_identification_garde_sa_propre_ligne()
    {
        using var tmp = new TempDb();
        long end = RecordSession(tmp, null, Typist.Start);
        tmp.Db.Exec("INSERT INTO key_minute(ts_min, key, device_id, presses, repeats) VALUES (1, 30, 2, 4, 0)");
        Assert.Equal(0, tmp.Count("SELECT COUNT(*) FROM device"));

        var devices = new DeviceRegistry(() => tmp.Db);
        devices.Publish(1, Laptop);
        RecordSession(tmp, devices, end + 60_000);

        Assert.Equal(1, tmp.Count("SELECT COUNT(*) FROM device WHERE id = 1 AND label = 'Clavier 1 (avant identification)'"));
        Assert.Equal(1, tmp.Count("SELECT COUNT(*) FROM device WHERE id = 2 AND label = 'Clavier 2 (avant identification)'"));
        long laptop = tmp.Count("SELECT id FROM device WHERE label = 'Clavier intégré'");
        Assert.True(laptop > 2);
        Assert.Equal(1, tmp.Count("SELECT COUNT(*) FROM session WHERE device_id = 1"));
        Assert.Equal(1, tmp.Count($"SELECT COUNT(*) FROM session WHERE device_id = {laptop}"));
    }

    [Fact]
    public void Premier_appareil_identifie_au_dessus_des_anciens_numeros_de_la_capture()
    {
        // Les clics de l'ancien brut gardent leur numéro d'exécution (souvent 2) : aucun appareil identifié ne le reprend.
        using var tmp = new TempDb();
        var registry = new DeviceRegistry(() => tmp.Db);
        registry.Publish(1, Laptop);
        registry.Publish(2, External);

        Assert.Equal(KeyStatsDb.FirstDeviceId, registry.Resolve(1, 0));
        Assert.Equal(KeyStatsDb.FirstDeviceId + 1, registry.Resolve(2, 0));
    }

    [Fact]
    public void Apres_remise_a_zero_les_appareils_sont_relus_dans_la_base_en_cours()
    {
        using var first = new TempDb();
        using var restored = new TempDb();
        var db = first.Db;
        var registry = new DeviceRegistry(() => db);
        registry.Publish(1, Laptop);
        Assert.NotEqual(0, registry.Resolve(1, 0));

        // Base remplacée par une restauration pendant que l'agent tourne : l'ancien id n'y désigne rien.
        db = restored.Db;
        registry.Reset();

        ushort id = registry.Resolve(1, 0);
        Assert.Equal(1, restored.Count($"SELECT COUNT(*) FROM device WHERE id = {id} AND label = 'Clavier intégré'"));
    }

    private static long RecordSession(TempDb tmp, DeviceRegistry? devices, long startMs)
    {
        var ring = new EventRing(512);
        var channel = new FocusChannel();
        var rec = new Recorder(tmp.Db, null, new LocalDayClock(TimeZoneInfo.Utc), startMs);
        var pump = new RingPump(ring, channel, rec, devices: devices);
        Assert.True(channel.Publish(new FocusChange { Ms = startMs, Exe = "winword.exe", Title = null, Flags = FocusState.NewWindow }, ring));
        var typist = new Typist(startMs + 10).Type("bonjour tout le monde, ceci est un essai de frappe assez long ");
        foreach (var e in typist.Events) Assert.True(ring.TryWrite(e));
        pump.Drain();
        Assert.True(pump.Close(typist.Ms + 1000));
        return typist.Ms;
    }
}
