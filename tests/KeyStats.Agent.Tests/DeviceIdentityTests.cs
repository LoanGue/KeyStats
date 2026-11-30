using KeyStats.Agent.Capture;

namespace KeyStats.Agent.Tests;

public sealed class DeviceIdentityTests
{
    [Theory]
    [InlineData(@"\?\ACPI#MSF0001#4&1a2b3c&0#{884b96c3-56ef-11d1-bc8c-00a0c91405dd}", 1, "Clavier intégré")]
    [InlineData(@"\?\HID#VID_046D&PID_C31C&MI_00#7&2b3c&0&0000#{884b96c3-56ef-11d1-bc8c-00a0c91405dd}", 1, "Clavier USB 046D:C31C")]
    [InlineData(@"\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&0002046d_PID&b342&Col01#8&1d2e&0&0000#{378de44c-56ef-11d1-bc8c-00a0c91405dd}", 2, "Souris Bluetooth 046D:B342")]
    [InlineData(@"\?\HID#{00001812-0000-1000-8000-00805f9b34fb}_Dev_VID&02046d_PID&b35b_REV&0012_d4c8e1a2b3c4&Col01#9&2a&0&0000#{884b96c3-56ef-11d1-bc8c-00a0c91405dd}", 1, "Clavier Bluetooth 046D:B35B")]
    [InlineData(@"\?\HID#PROVIDPAD#VIDEO&VID_046D&PID_C31C#7&2b3c&0&0000#{884b96c3-56ef-11d1-bc8c-00a0c91405dd}", 1, "Clavier USB 046D:C31C")]
    [InlineData(@"\?\ACPI#PNP0F13#4&1a2b&0#{378de44c-56ef-11d1-bc8c-00a0c91405dd}", 2, "Pavé tactile ou souris intégrée")]
    [InlineData(@"\?\HID#ELAN0001&Col01#5&1a&0&0000#{884b96c3-56ef-11d1-bc8c-00a0c91405dd}", 1, "Clavier")]
    public void Libelle_lisible(string path, int kind, string expected) =>
        Assert.Equal(expected, DeviceIdentity.Label(path, kind));

    [Fact]
    public void Meme_chemin_meme_empreinte_sans_le_chemin_en_clair()
    {
        const string path = @"\?\HID#VID_046D&PID_C31C&MI_00#7&2b3c&0&0000#{884b96c3-56ef-11d1-bc8c-00a0c91405dd}";
        var first = DeviceIdentity.For(path, DeviceIdentity.Keyboard);
        var again = DeviceIdentity.For(path.ToLowerInvariant(), DeviceIdentity.Keyboard);
        var other = DeviceIdentity.For(path.Replace("C31C", "C52B", StringComparison.Ordinal), DeviceIdentity.Keyboard);

        Assert.Equal(32, first.HwHash.Length);
        Assert.Equal(first.HwHash, again.HwHash);
        Assert.NotEqual(first.HwHash, other.HwHash);
        Assert.Equal(DeviceIdentity.Keyboard, first.Kind);
    }

    [Fact]
    public void Handle_invalide_aucune_identite() =>
        Assert.Null(DeviceIdentity.Read(0, DeviceIdentity.Keyboard));
}
