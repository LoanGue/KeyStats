using KeyStats.Agent.Interop;
using KeyStats.Agent.Lifecycle;
using KeyStats.Agent.Tray;

namespace KeyStats.Agent.Tests;

public sealed class IconScaleTests
{
    [Fact]
    public void Redessin_a_la_premiere_mesure_puis_seulement_quand_la_taille_change()
    {
        int measured = 16;
        var scale = new IconScale(() => measured);
        Assert.True(scale.Update());
        Assert.Equal(16, scale.Size);
        // Un WM_SETTINGCHANGE sans rapport avec l'échelle : rien à redessiner.
        Assert.False(scale.Update());
        // Écran principal passé à 150 %.
        measured = 24;
        Assert.True(scale.Update());
        Assert.Equal(24, scale.Size);
        Assert.False(scale.Update());
    }

    [Theory]
    [InlineData(TrayApi.WM_DPICHANGED)]
    [InlineData(TrayApi.WM_DISPLAYCHANGE)]
    [InlineData(TrayApi.WM_SETTINGCHANGE)]
    public void Changement_d_affichage_remesure_l_icone(uint msg) =>
        Assert.True(SessionWindow.IsDisplayChange(msg));

    [Theory]
    [InlineData(Session.WM_TIMECHANGE)]
    [InlineData(Session.WM_POWERBROADCAST)]
    [InlineData(TrayIcon.CallbackMessage)]
    public void Autres_messages_sans_remesure(uint msg) =>
        Assert.False(SessionWindow.IsDisplayChange(msg));
}
