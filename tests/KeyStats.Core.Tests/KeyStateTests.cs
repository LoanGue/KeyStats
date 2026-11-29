using KeyStats.Core.Analysis;
using KeyStats.Core.Input;

namespace KeyStats.Core.Tests;

public sealed class KeyStateTests
{
    private const ushort A = 0x10;

    [Fact]
    public void Second_appui_sans_relachement_est_une_repetition()
    {
        var keys = new KeyState();
        Assert.False(keys.Press(A, 100));
        Assert.True(keys.Press(A, 130));
        Assert.Equal(1, keys.DownCount);
        Assert.Equal(100, keys.DownMs(A));
    }

    [Fact]
    public void Verr_Maj_bascule_a_l_appui_et_se_relit_a_la_reinitialisation()
    {
        var keys = new KeyState();
        keys.Press(KeyCode.CapsLock, 0);
        Assert.True(keys.CapsLock);
        keys.Clear(LockKeys.NumLock);
        Assert.False(keys.CapsLock);
        Assert.True(keys.NumLock);
        Assert.Equal(0, keys.DownCount);
    }

    [Fact]
    public void Touche_tenue_au_changement_de_mode_marquee_jusqu_a_son_relachement()
    {
        var keys = new KeyState();
        keys.Press(A, 0);
        keys.MarkText(A);
        keys.IsolateHeld();

        Assert.True(keys.IsStale(A));
        Assert.Equal(long.MinValue, keys.LastTextUpMs);
        Assert.True(keys.Release(A, 50, forced: false, out bool stale));
        Assert.True(stale);
        Assert.False(keys.IsStale(A));
        Assert.Equal(0, keys.TextDownCount);
    }

    [Fact]
    public void Relachement_force_ne_date_pas_la_fin_de_la_touche_de_texte()
    {
        var keys = new KeyState();
        keys.Press(A, 0);
        keys.MarkText(A);
        Assert.True(keys.Release(A, 50, forced: true, out _));
        Assert.Equal(long.MinValue, keys.LastTextUpMs);

        keys.Press(A, 100);
        keys.MarkText(A);
        Assert.True(keys.Release(A, 180, forced: false, out _));
        Assert.Equal(180, keys.LastTextUpMs);
        Assert.False(keys.Release(A, 200, forced: false, out _));
    }
}
