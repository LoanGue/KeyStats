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
