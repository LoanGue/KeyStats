using KeyStats.Agent.Interop;

namespace KeyStats.Agent.Tests;

public sealed class SessionLockTests
{
    /// <summary>WTSINFOEXW de niveau 1 : Level à l'octet 0, SessionFlags à l'octet 16.</summary>
    private static byte[] Info(uint level, int flags, int length = 24)
    {
        var bytes = new byte[length];
        BitConverter.TryWriteBytes(bytes.AsSpan(0), level);
        if (length >= 20) BitConverter.TryWriteBytes(bytes.AsSpan(16), flags);
        return bytes;
    }

    [Fact]
    public void Session_verrouillee() => Assert.True(Session.LockState(Info(1, 0)));

    [Fact]
    public void Session_deverrouillee() => Assert.False(Session.LockState(Info(1, 1)));

    [Theory]
    [InlineData(1u, -1, 24)] // WTS_SESSIONSTATE_UNKNOWN
    [InlineData(1u, 7, 24)]
    [InlineData(2u, 0, 24)]
    [InlineData(1u, 0, 16)]
    public void Etat_illisible_sans_reponse(uint level, int flags, int length) =>
        Assert.Null(Session.LockState(Info(level, flags, length)));

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, null, false)]
    [InlineData(false, true, false)]
    public void Pause_au_demarrage_seulement_si_le_deverrouillage_sera_notifie(bool lockEvents, bool? locked, bool paused) =>
        Assert.Equal(paused, Session.StartsPaused(lockEvents, locked));

    [Fact]
    [Trait("Category", "integration")]
    public void Session_des_tests_ouverte()
    {
        // Suppose une session interactive ouverte (échoue si la suite tourne poste verrouillé ou sans
        // session) : un décalage dans la structure se verrait ici.
        Assert.False(Session.IsLocked());
    }
}
