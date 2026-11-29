using System.IO.Pipes;

namespace KeyStats.Core.Control;

/// <summary>
/// Côté agent du tube : un client à la fois, une commande par connexion. Le tube n'accepte que
/// l'utilisateur courant, et sa création échoue si une instance du même nom existe déjà (autre agent,
/// ou autre programme qui s'en serait emparé). Le gestionnaire tourne sur un thread du pool ; il ne doit
/// pas attendre l'arrêt du serveur, qui attendrait lui-même la fin du gestionnaire.
/// </summary>
public sealed class ControlServer : IDisposable
{
    private const int MaxBackoffMs = 1000;

    private readonly string _name;
    private readonly Func<string, NamedPipeServerStream> _create;
    private readonly Func<AgentCommand, AgentReply> _handler;
    private readonly TimeSpan _clientTimeout;
    // Jamais libéré : sans minuterie, une source d'annulation ne tient aucune ressource.
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private NamedPipeServerStream? _pipe;
    private Task? _loop;
    // Sous _gate : le tube est fermé par Close si la boucle est finie, sinon par la boucle en sortant.
    private bool _closed, _loopDone;

    /// <exception cref="IOException">Le tube existe déjà.</exception>
    public ControlServer(string pipeName, Func<AgentCommand, AgentReply> handler)
        : this(pipeName, handler, TimeSpan.FromSeconds(2), Create)
    {
    }

    /// <param name="createPipe">
    /// Crée le tube, à la création du serveur puis à chaque recréation, sous le nom donné. Pour un tube que
    /// <see cref="NamedPipeServerStream"/> ne sait pas ouvrir (refus des clients distants, par exemple) ; il
    /// doit garder les garanties du tube par défaut : utilisateur courant seul, première instance.
    /// </param>
    /// <exception cref="IOException">Le tube existe déjà.</exception>
    public ControlServer(string pipeName, Func<AgentCommand, AgentReply> handler, Func<string, NamedPipeServerStream> createPipe)
        : this(pipeName, handler, TimeSpan.FromSeconds(2), createPipe)
    {
    }

    /// <param name="clientTimeout">Délai laissé à un client pour envoyer sa commande, puis pour lire la réponse.</param>
    internal ControlServer(string pipeName, Func<AgentCommand, AgentReply> handler, TimeSpan clientTimeout)
        : this(pipeName, handler, clientTimeout, Create)
    {
    }

    private ControlServer(string pipeName, Func<AgentCommand, AgentReply> handler, TimeSpan clientTimeout,
        Func<string, NamedPipeServerStream> createPipe)
    {
        _name = pipeName;
        _handler = handler;
        _clientTimeout = clientTimeout;
        _create = createPipe;
        _pipe = createPipe(pipeName);
    }

    /// <summary>Faux une fois la boucle terminée : arrêt, ou tube perdu et impossible à recréer.</summary>
    public bool Running => Volatile.Read(ref _loop) is { IsCompleted: false };

    public void Start()
    {
        if (_loop is not null) throw new InvalidOperationException("Déjà démarré.");
        Volatile.Write(ref _loop, Task.Run(RunAsync));
    }

    /// <returns>Vrai si la boucle s'est arrêtée dans le délai (un gestionnaire en cours la retient).</returns>
    public bool Stop(TimeSpan timeout)
    {
        _stop.Cancel();
        try
        {
            return _loop is null || _loop.Wait(timeout);
        }
        catch (AggregateException)
        {
            return true;
        }
    }

    public void Dispose() => Close(TimeSpan.FromMilliseconds(500));

    /// <summary>
    /// Arrête le serveur en attendant la boucle au plus <paramref name="wait"/>. Une boucle encore retenue
    /// par un gestionnaire garde le tube : la réponse en cours part quand même, puis la boucle le ferme
    /// en sortant, sans servir d'autre client.
    /// </summary>
    public void Close(TimeSpan wait)
    {
        _ = Stop(wait);
        lock (_gate)
        {
            _closed = true;
            if (_loop is null || _loopDone) ReleasePipe();
        }
    }

    private static NamedPipeServerStream Create(string name) =>
        new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);

    private async Task RunAsync()
    {
        try
        {
            await ServeClientsAsync().ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _loopDone = true;
                if (_closed) ReleasePipe();
            }
        }
    }

    /// <summary>Sous <c>_gate</c>.</summary>
    private void ReleasePipe()
    {
        _pipe?.Dispose();
        _pipe = null;
    }

    private async Task ServeClientsAsync()
    {
        var token = _stop.Token;
        byte[] buffer = new byte[ControlProtocol.MaxLine];
        int failures = 0;
        while (!token.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe;
            lock (_gate) pipe = _pipe;
            if (pipe is null) return;
            try
            {
                await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                await ServeAsync(pipe, buffer, token).ConfigureAwait(false);
                failures = 0;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (Exception)
            {
                // Client parti, trop lent, ou tube cassé avant même la connexion.
                failures++;
            }
            if (!Reset(pipe)) return;
            if (failures > 0)
            {
                try
                {
                    await Task.Delay(Math.Min(MaxBackoffMs, 25 << Math.Min(failures, 6)), token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Remet le tube en écoute. Un client parti avant la fin de la connexion laisse le tube dans un état
    /// que <c>Disconnect</c> refuse : il est alors recréé, sous le même nom.
    /// </summary>
    /// <returns>Faux si le tube est perdu (arrêt, ou nom repris entre-temps par un autre programme).</returns>
    private bool Reset(NamedPipeServerStream pipe)
    {
        try
        {
            pipe.Disconnect();
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
        }
        lock (_gate)
        {
            // Fermé entre-temps : le tube reste à la sortie de la boucle, qui le libère.
            if (_pipe != pipe || _closed) return false;
            pipe.Dispose();
            try
            {
                _pipe = _create(_name);
                return true;
            }
            catch (Exception)
            {
                _pipe = null;
                return false;
            }
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, byte[] buffer, CancellationToken token)
    {
        int length;
        using (var read = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            read.CancelAfter(_clientTimeout);
            length = await ControlProtocol.ReadLineAsync(pipe, buffer, read.Token).ConfigureAwait(false);
        }
        // Ligne trop longue : le client écrit peut-être encore, une réponse pourrait l'attendre sans fin. On coupe.
        if (length < 0) return;
        var reply = ControlProtocol.TryParse(buffer.AsSpan(0, length), out AgentCommand command)
            ? Handle(command)
            : AgentReply.Unknown;
        // Délai à part pour la réponse : le temps du gestionnaire (écriture du lot pour flush) n'y compte pas.
        // Il ne dépend pas de l'arrêt : une réponse déjà calculée part même si Close est en cours.
        using var client = new CancellationTokenSource(_clientTimeout);
        await pipe.WriteAsync(ControlProtocol.Encode(reply), client.Token).ConfigureAwait(false);
        // Couper tout de suite effacerait la réponse pas encore lue : on attend que le client ferme.
        while (await pipe.ReadAsync(buffer, client.Token).ConfigureAwait(false) > 0)
        {
        }
    }

    private AgentReply Handle(AgentCommand command)
    {
        try
        {
            return _handler(command);
        }
        catch (Exception)
        {
            // Pas de message : il pourrait citer une valeur.
            return AgentReply.Failed;
        }
    }
}
