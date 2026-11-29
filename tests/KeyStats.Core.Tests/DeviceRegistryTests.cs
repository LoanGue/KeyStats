using KeyStats.Core.Input;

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

        ushort laptop = registry.Resolve(1), external = registry.Resolve(2);

        Assert.NotEqual(0, laptop);
        Assert.NotEqual(0, external);
        Assert.NotEqual(laptop, external);
        Assert.Equal(laptop, registry.Resolve(1));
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
        Assert.NotEqual(0, first.Resolve(1));
        ushort external = first.Resolve(2);

        // Nouvelle exécution : le clavier externe tape le premier et reçoit le numéro 1 de la capture.
        var second = new DeviceRegistry(() => tmp.Db);
        second.Publish(1, External);

        Assert.Equal(external, second.Resolve(1));
        Assert.Equal(2, tmp.Count("SELECT COUNT(*) FROM device"));
    }

    [Fact]
    public void Appareil_inconnu_ou_non_publie_reste_a_zero()
    {
        using var tmp = new TempDb();
        var registry = new DeviceRegistry(() => tmp.Db);

        Assert.Equal(0, registry.Resolve(0));
        Assert.Equal(0, registry.Resolve(3));
        Assert.Equal(0, tmp.Count("SELECT COUNT(*) FROM device"));
    }

    [Fact]
    public void Base_qui_refuse_l_ecriture_zero_puis_nouvel_essai()
    {
        using var tmp = new TempDb();
        var registry = new DeviceRegistry(() => tmp.Db);
        registry.Publish(1, Laptop);
        tmp.Db.Exec("CREATE TEMP TRIGGER fail_device BEFORE INSERT ON device BEGIN SELECT RAISE(ABORT, 'x'); END");

        Assert.Equal(0, registry.Resolve(1));

        tmp.Db.Exec("DROP TRIGGER fail_device");
        Assert.NotEqual(0, registry.Resolve(1));
    }

    [Fact]
    public void Numero_de_capture_eleve_resolu()
    {
        using var tmp = new TempDb();
        var registry = new DeviceRegistry(() => tmp.Db);
        registry.Publish(300, External);

        var e = registry.Persist(new InputEvent(5, EventKind.KeyDown, 30, 300));

        Assert.Equal(registry.Resolve(300), e.Device);
        Assert.NotEqual(0, e.Device);
        Assert.Equal(30, e.Key);
    }
}
