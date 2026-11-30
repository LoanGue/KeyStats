using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using KeyStats.Core.Control;

namespace KeyStats.Core.Tests;

[Collection(TimingSensitive.Name)]
public sealed class ControlServerTests
{
    /// <summary>Attente maximale d'une réponse ou d'un arrêt : large, elle ne coûte qu'en cas d'échec.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Borne d'un arrêt qui n'attend pas le gestionnaire : sous <see cref="Timeout"/>, qu'une attente
    /// complète atteindrait, mais assez large pour une machine chargée.
    /// </summary>
    private static readonly TimeSpan NoWait = TimeSpan.FromSeconds(3);

    private static string NewPipe() => "KeyStats.Tests." + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Chaque_commande_arrive_et_sa_reponse_revient()
    {
        string name = NewPipe();
        var seen = new ConcurrentQueue<AgentCommand>();
        using var server = new ControlServer(name, c => { seen.Enqueue(c); return c == AgentCommand.Quit ? AgentReply.Failed : AgentReply.Ok; });
        server.Start();
        foreach (var command in Enum.GetValues<AgentCommand>())
            Assert.Equal(command == AgentCommand.Quit ? AgentReply.Failed : AgentReply.Ok, await ControlClient.SendAsync(name, command, Timeout));
        Assert.Equal(Enum.GetValues<AgentCommand>(), seen.ToArray());
    }

    [Fact]
    public async Task Exception_du_gestionnaire_donne_un_echec()
    {
        string name = NewPipe();
        using var server = new ControlServer(name, _ => throw new InvalidOperationException("secret"));
        server.Start();
        Assert.Equal(AgentReply.Failed, await ControlClient.SendAsync(name, AgentCommand.Quit, Timeout));
        // Le serveur sert encore le client suivant.
        Assert.Equal(AgentReply.Failed, await ControlClient.SendAsync(name, AgentCommand.Quit, Timeout));
    }

    [Theory]
    [InlineData("bonjour\n", "unknown")]
    [InlineData("flushflushflushflushflushflushflush\n", "")]
    public async Task Ligne_illisible_sans_appel_au_gestionnaire(string line, string expected)
    {
        string name = NewPipe();
        int calls = 0;
        using var server = new ControlServer(name, _ => { Interlocked.Increment(ref calls); return AgentReply.Ok; });
        server.Start();
        Assert.Equal(expected, await Raw(name, Encoding.ASCII.GetBytes(line)));
        Assert.Equal(0, calls);
        // Le serveur sert encore le client suivant.
        Assert.Equal(AgentReply.Ok, await ControlClient.SendAsync(name, AgentCommand.Flush, Timeout));
    }

    [Fact]
    public async Task Client_muet_ne_bloque_pas_les_suivants()
    {
        string name = NewPipe();
        using var server = new ControlServer(name, _ => AgentReply.Ok, TimeSpan.FromMilliseconds(300));
        server.Start();
        using var mute = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await mute.ConnectAsync(TestContext.Current.CancellationToken);
        Assert.Equal(AgentReply.Ok, await ControlClient.SendAsync(name, AgentCommand.Flush, Timeout));
    }

    [Fact]
    public async Task Client_parti_avant_le_demarrage_ne_casse_pas_le_serveur()
    {
        string name = NewPipe();
        using var server = new ControlServer(name, _ => AgentReply.Ok);
        using (var gone = new NamedPipeClientStream(".", name, PipeDirection.InOut))
            gone.Connect(1000);
        server.Start();
        Assert.Equal(AgentReply.Ok, await ControlClient.SendAsync(name, AgentCommand.Flush, Timeout));
        Assert.True(server.Running);
    }

    [Fact]
    public async Task Tube_recree_par_la_fabrique_donnee()
    {
        string name = NewPipe();
        int created = 0;
        NamedPipeServerStream Create(string pipe)
        {
            Interlocked.Increment(ref created);
            return new NamedPipeServerStream(pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);
        }
        using var server = new ControlServer(name, _ => AgentReply.Ok, Create);
        // Un client parti avant le démarrage laisse le tube à recréer : la fabrique sert aussi là.
        using (var gone = new NamedPipeClientStream(".", name, PipeDirection.InOut))
            gone.Connect(1000);
        server.Start();
        Assert.Equal(AgentReply.Ok, await ControlClient.SendAsync(name, AgentCommand.Flush, Timeout));
        Assert.True(Volatile.Read(ref created) >= 2);
    }

    [Fact]
    public async Task Gestionnaire_plus_lent_que_le_delai_client_repond_quand_meme()
    {
        string name = NewPipe();
        using var server = new ControlServer(name, _ => { Thread.Sleep(600); return AgentReply.Ok; }, TimeSpan.FromMilliseconds(300));
        server.Start();
        Assert.Equal(AgentReply.Ok, await ControlClient.SendAsync(name, AgentCommand.Flush, Timeout));
    }

    [Fact]
    public async Task Arret_pendant_un_gestionnaire()
    {
        string name = NewPipe();
        using var entered = new ManualResetEventSlim();
        var server = new ControlServer(name, _ => { entered.Set(); Thread.Sleep(300); return AgentReply.Ok; });
        server.Start();
        var send = ControlClient.SendAsync(name, AgentCommand.Quit, Timeout);
        Assert.True(entered.Wait(Timeout, TestContext.Current.CancellationToken));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        server.Dispose();
        server.Dispose();
        Assert.True(watch.Elapsed < NoWait);
        Assert.Equal(AgentReply.Ok, await send);
        Assert.True(await Stopped(server));
    }

    [Fact]
    public async Task Gestionnaire_plus_long_que_l_attente_de_l_arret_repond_quand_meme()
    {
        string name = NewPipe();
        using var entered = new ManualResetEventSlim();
        var server = new ControlServer(name, _ => { entered.Set(); Thread.Sleep(800); return AgentReply.Ok; });
        server.Start();
        var send = ControlClient.SendAsync(name, AgentCommand.Flush, Timeout);
        Assert.True(entered.Wait(Timeout, TestContext.Current.CancellationToken));
        server.Dispose();
        Assert.Equal(AgentReply.Ok, await send);
        Assert.True(await Stopped(server));
    }

    [Fact]
    public async Task Fermeture_sans_attente_laisse_partir_la_reponse()
    {
        string name = NewPipe();
        using var entered = new ManualResetEventSlim();
        var server = new ControlServer(name, _ => { entered.Set(); Thread.Sleep(300); return AgentReply.Ok; });
        server.Start();
        var send = ControlClient.SendAsync(name, AgentCommand.Flush, Timeout);
        Assert.True(entered.Wait(Timeout, TestContext.Current.CancellationToken));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        server.Close(TimeSpan.Zero);
        Assert.True(watch.Elapsed < NoWait);
        Assert.Equal(AgentReply.Ok, await send);
        // Plus aucun client servi : la boucle libère le tube en sortant.
        Assert.Null(await ControlClient.SendAsync(name, AgentCommand.Flush, TimeSpan.FromMilliseconds(300)));
        Assert.True(await Stopped(server));
    }

    [Fact]
    public async Task Sans_agent_pas_de_reponse()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Null(await ControlClient.SendAsync(NewPipe(), AgentCommand.Flush, TimeSpan.FromMilliseconds(300)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void Second_serveur_du_meme_nom_refuse()
    {
        string name = NewPipe();
        using var first = new ControlServer(name, _ => AgentReply.Ok);
        Assert.ThrowsAny<IOException>(() => new ControlServer(name, _ => AgentReply.Ok));
    }

    [Fact]
    public async Task Arret_rapide_en_attente_de_client()
    {
        string name = NewPipe();
        var server = new ControlServer(name, _ => AgentReply.Ok);
        server.Start();
        Assert.True(server.Stop(TimeSpan.FromSeconds(2)));
        server.Dispose();
        Assert.Null(await ControlClient.SendAsync(name, AgentCommand.Flush, TimeSpan.FromMilliseconds(300)));
    }

    /// <summary>
    /// La boucle sort après le départ du client, sur un thread du pool qui peut tarder sous charge :
    /// une échéance plutôt qu'une lecture immédiate.
    /// </summary>
    private static async Task<bool> Stopped(ControlServer server)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (server.Running && DateTime.UtcNow < deadline) await Task.Delay(20, TestContext.Current.CancellationToken);
        return !server.Running;
    }

    /// <summary>Envoie des octets bruts et rend la ligne de réponse, vide si le serveur a coupé.</summary>
    private static async Task<string> Raw(string name, byte[] bytes)
    {
        var token = TestContext.Current.CancellationToken;
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(token);
        try
        {
            await pipe.WriteAsync(bytes, token);
            using var reader = new StreamReader(pipe, Encoding.ASCII);
            return await reader.ReadLineAsync(token) ?? "";
        }
        catch (IOException)
        {
            return "";
        }
    }
}
