using KeyStats.Agent.Tray;

namespace KeyStats.Agent.Tests;

public sealed class TrayIconSizeTests
{
    // La petite icône de Windows suit l'échelle : 16 px à 100 %, 24 px à 150 %, 32 px à 200 %.
    [Theory]
    [InlineData(96u, 16)]
    [InlineData(120u, 20)]
    [InlineData(144u, 24)]
    [InlineData(192u, 32)]
    public void Taille_a_l_echelle_de_l_ecran(uint dpi, int expected) =>
        Assert.Equal(expected, TrayIcon.SizeFor(dpi));

    [Fact]
    public void Ecran_principal_au_moins_16_px() =>
        Assert.True(TrayIcon.SizeForPrimary() >= 16);
}
