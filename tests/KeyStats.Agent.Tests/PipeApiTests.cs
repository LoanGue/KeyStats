using System.IO.Pipes;
using KeyStats.Agent.Interop;
using KeyStats.Core.Control;

namespace KeyStats.Agent.Tests;

public sealed class PipeApiTests
{
    private readonly string _name = "keystats-test-" + Guid.NewGuid().ToString("N");

    [Fact]
    public void Descripteur_reserve_au_proprietaire() =>
        Assert.Equal("O:S-1-5-21-1D:P(A;;FA;;;S-1-5-21-1)", PipeApi.Sddl("S-1-5-21-1"));

    [Fact]
    public async Task Un_client_CurrentUserOnly_obtient_sa_reponse()
    {
        using var server = new ControlServer(_name, _ => AgentReply.Ok, PipeApi.Create);
        server.Start();
        Assert.Equal(AgentReply.Ok, await ControlClient.SendAsync(_name, AgentCommand.Flush, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Nom_deja_pris_refuse()
    {
        using var squatter = new NamedPipeServerStream(_name, PipeDirection.InOut, 1);
        var e = Assert.ThrowsAny<IOException>(() => PipeApi.Create(_name));
        Assert.Equal(unchecked((int)0x8007_0000), e.HResult & unchecked((int)0xFFFF_0000));
    }

    // Par 127.0.0.1, la connexion passe par SMB et compte comme distante : sans PIPE_REJECT_REMOTE_CLIENTS,
    // ce client se connecte (vérifié en retirant le drapeau). Sans le service Serveur, il échoue de toute façon.
    [Fact]
    public void Client_par_le_reseau_refuse()
    {
        using var pipe = PipeApi.Create(_name);
        var wait = pipe.WaitForConnectionAsync(TestContext.Current.CancellationToken);
        using var client = new NamedPipeClientStream("127.0.0.1", _name, PipeDirection.InOut);
        Assert.ThrowsAny<Exception>(() => client.Connect(3000));
        Assert.False(wait.IsCompleted);
    }
}
