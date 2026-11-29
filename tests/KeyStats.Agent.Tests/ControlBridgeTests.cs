using System.IO.Pipes;
using KeyStats.Agent.Interop;
using KeyStats.Agent.Lifecycle;
using KeyStats.Core.Control;

namespace KeyStats.Agent.Tests;

public sealed class ControlBridgeTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("keystats-bridge-").FullName;
    private readonly string _pipe = "keystats-test-" + Guid.NewGuid().ToString("N");

    private string LogPath => Path.Combine(_folder, "agent.log");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Nom_pris_puis_libere_le_tube_ouvre_au_nouvel_essai()
    {
        using var squatter = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1);
        using var bridge = new ControlBridge(0, _pipe, LogPath, TimeSpan.FromMilliseconds(50));
        Assert.False(bridge.Listening);
        Assert.Matches(@" pipe-unavailable 0x[0-9A-F]{8}\n$", File.ReadAllText(LogPath));

        squatter.Dispose();
        Assert.True(Eventually(() => bridge.Listening));
        Assert.Matches(@" pipe-open [1-9][0-9]*\n$", File.ReadAllText(LogPath));
    }

    [Fact]
    public void Un_echec_repete_ne_s_ecrit_qu_une_fois()
    {
        using var squatter = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1);
        using var bridge = new ControlBridge(0, _pipe, LogPath, TimeSpan.FromMilliseconds(20));
        Thread.Sleep(300);
        Assert.False(bridge.Listening);
        Assert.Single(File.ReadAllLines(LogPath));
    }

    [Fact]
    public void Nom_libre_le_tube_ouvre_sans_rien_ecrire()
    {
        using var bridge = new ControlBridge(0, _pipe, LogPath, TimeSpan.FromMilliseconds(50));
        Assert.True(bridge.Listening);
        Assert.False(File.Exists(LogPath));
    }

    [Fact]
    public void Ferme_plus_aucun_essai()
    {
        using var squatter = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1);
        var bridge = new ControlBridge(0, _pipe, LogPath, TimeSpan.FromMilliseconds(20));
        bridge.Dispose();
        squatter.Dispose();
        Thread.Sleep(200);
        Assert.False(bridge.Listening);
        // Le nom reste libre : un autre serveur peut le prendre.
        using var other = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.FirstPipeInstance);
    }

    [Fact]
    public async Task Tube_perdu_le_bridge_ecoute_de_nouveau_au_nouvel_essai()
    {
        var pipes = new List<NamedPipeServerStream>();
        NamedPipeServerStream Create(string name)
        {
            var pipe = PipeApi.Create(name);
            lock (pipes) pipes.Add(pipe);
            return pipe;
        }
        using var bridge = new ControlBridge(0, _pipe, LogPath, TimeSpan.FromMilliseconds(50), Create);
        Assert.True(bridge.Listening);

        // Tube fermé sous la boucle, comme un tube perdu que Reset n'a pas pu recréer : la boucle s'arrête.
        lock (pipes) pipes[0].Dispose();
        Assert.True(Eventually(() => { lock (pipes) return pipes.Count >= 2; }));
        Assert.True(Eventually(() => bridge.Listening));
        // Le nouveau serveur répond (la fenêtre 0 n'existe pas : la commande échoue, mais une réponse part).
        Assert.NotNull(await ControlClient.SendAsync(_pipe, AgentCommand.Flush, TimeSpan.FromSeconds(5)));
        Assert.False(File.Exists(LogPath));
    }

    private static bool Eventually(Func<bool> condition)
    {
        for (int i = 0; i < 100; i++)
        {
            if (condition()) return true;
            Thread.Sleep(50);
        }
        return condition();
    }
}
