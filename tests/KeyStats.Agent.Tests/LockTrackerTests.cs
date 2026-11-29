using KeyStats.Agent.Capture;
using KeyStats.Core.Input;

namespace KeyStats.Agent.Tests;

public class LockTrackerTests
{
    private const ushort Caps = LockTracker.VK_CAPITAL, Num = LockTracker.VK_NUMLOCK;

    [Fact]
    public void Etat_de_depart_garde_sans_appui()
    {
        var t = new LockTracker(LockKeys.NumLock);
        t.Observe(0x41, keyUp: false);
        t.Observe(0x41, keyUp: true);
        Assert.Equal(LockKeys.NumLock, t.Current);
    }

    [Fact]
    public void Appui_sur_verr_maj_bascule_le_verrou()
    {
        var t = new LockTracker(LockKeys.None);
        t.Observe(Caps, keyUp: false);
        t.Observe(Caps, keyUp: true);
        Assert.Equal(LockKeys.CapsLock, t.Current);
        t.Observe(Caps, keyUp: false);
        t.Observe(Caps, keyUp: true);
        Assert.Equal(LockKeys.None, t.Current);
    }

    [Fact]
    public void Repetition_de_l_appui_ne_rebascule_pas()
    {
        var t = new LockTracker(LockKeys.None);
        for (int i = 0; i < 5; i++) t.Observe(Caps, keyUp: false);
        Assert.Equal(LockKeys.CapsLock, t.Current);
        t.Observe(Caps, keyUp: true);
        Assert.Equal(LockKeys.CapsLock, t.Current);
    }

    [Fact]
    public void Verrous_independants()
    {
        var t = new LockTracker(LockKeys.CapsLock);
        t.Observe(Num, keyUp: false);
        t.Observe(Caps, keyUp: false);
        t.Observe(Num, keyUp: true);
        t.Observe(Caps, keyUp: true);
        Assert.Equal(LockKeys.NumLock, t.Current);
    }
}

public class LockedWriterTests
{
    private static InputEvent Caps(long ms) => new(ms, EventKind.KeyDown, 0x3A, 1);

    [Fact]
    public void Remise_devant_verr_maj_porte_l_etat_d_avant()
    {
        var ring = new EventRing(16);
        var w = new LockedWriter(ring);
        w.Seed(LockKeys.None);
        w.MarkLost();
        Assert.True(w.Write(Caps(1), LockTracker.VK_CAPITAL));
        var read = new InputEvent[4];
        Assert.Equal(2, ring.Read(read));
        Assert.Equal(EventKind.Reset, read[0].Kind);
        Assert.Equal((byte)LockKeys.None, read[0].Flags);
        Assert.Equal(LockKeys.CapsLock, w.Locks);
    }

    [Fact]
    public void Remise_suivante_porte_le_verrou_bascule()
    {
        var ring = new EventRing(16);
        var w = new LockedWriter(ring);
        w.Seed(LockKeys.None);
        w.Skip(LockTracker.VK_CAPITAL, keyUp: false); // appui injecté, non écrit
        w.MarkLost();
        Assert.True(w.Write(new InputEvent(2, EventKind.KeyDown, 0x10, 1), 0x41));
        var read = new InputEvent[4];
        Assert.Equal(2, ring.Read(read));
        Assert.Equal((byte)LockKeys.CapsLock, read[0].Flags);
    }
}
