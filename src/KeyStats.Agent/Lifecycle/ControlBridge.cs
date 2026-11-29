using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using KeyStats.Agent.Diagnostics;
using KeyStats.Agent.Interop;
using KeyStats.Core.Control;

namespace KeyStats.Agent.Lifecycle;

/// <summary>
/// Tube de commande de l'agent. Chaque commande reçue est passée au thread de la fenêtre de session
/// par <c>SendMessageTimeout</c>, puisque <see cref="Core.Recording.PauseSources"/> n'a qu'un thread appelant.
/// </summary>
internal sealed class ControlBridge : IDisposable
{
    /// <summary>Après <see cref="Tray.TrayIcon.CallbackMessage"/> dans la plage <c>WM_APP</c>.</summary>
    public const uint ControlMessage = 0x8000 + 3;

    // Le serveur laisse 2 s par client : la réponse doit partir avant.
    private const uint WindowTimeoutMs = 1500;

    // Nom pris : nouvel essai régulier, le tube s'ouvre dès que l'autre programme le libère.
    private static readonly TimeSpan RetryPeriod = TimeSpan.FromSeconds(30);

    private readonly nint _hwnd;
    private readonly string _pipeName;
    private readonly Func<string, NamedPipeServerStream> _createPipe;
    private readonly Lock _gate = new();
    private readonly Timer _retry;

    // Sous _gate : Outage n'admet qu'un essai à la fois.
    private readonly Outage _outage;
    private ControlServer? _server;
    private bool _closed;

    /// <param name="logPath">Journal de diagnostic : code d'erreur au premier échec, nombre d'essais à l'ouverture.</param>
    /// <param name="createPipe">Création du tube, <see cref="PipeApi.Create"/> par défaut ; les tests y gardent la main.</param>
    internal ControlBridge(nint hwnd, string pipeName, string? logPath, TimeSpan retryPeriod,
        Func<string, NamedPipeServerStream>? createPipe = null)
    {
        _hwnd = hwnd;
        _pipeName = pipeName;
        _createPipe = createPipe ?? PipeApi.Create;
        _outage = new Outage(logPath, "pipe-unavailable", "pipe-open");
        lock (_gate)
        {
            Open();
            _retry = new Timer(_ => Retry(), null, retryPeriod, retryPeriod);
        }
    }

    /// <summary>
    /// Le mutex garantit déjà un seul agent par base : un nom pris vient d'un autre programme ou d'un autre
    /// compte (l'espace des tubes est commun à la machine). L'agent tourne alors sans tube jusqu'à ce qu'il le libère.
    /// </summary>
    public static ControlBridge Start(nint hwnd, string dbPath) =>
        new(hwnd, ControlProtocol.PipeName(Process.GetCurrentProcess().SessionId, dbPath),
            DiagnosticLog.PathFor(dbPath), RetryPeriod);

    public bool Listening
    {
        get
        {
            lock (_gate) return _server?.Running == true;
        }
    }

    /// <summary>
    /// Sans attente : un gestionnaire en cours attend la fenêtre de session, dont le thread fait justement
    /// l'arrêt. Sa réponse (un échec, l'agent s'arrêtant) part quand même, et le serveur libère alors le tube.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _closed = true;
            _retry.Dispose();
            _server?.Close(TimeSpan.Zero);
            _server = null;
        }
    }

    // Aussi quand le tube a été perdu et n'a pas pu être recréé : la boucle du serveur s'est alors arrêtée.
    private void Retry()
    {
        lock (_gate)
        {
            if (_closed || _server?.Running == true) return;
            _server?.Close(TimeSpan.Zero);
            _server = null;
            Open();
        }
    }

    private void Open()
    {
        ControlServer? server = null;
        try
        {
            server = new ControlServer(_pipeName, Forward, _createPipe);
            server.Start();
            _server = server;
            _outage.Succeeded();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            server?.Dispose();
            // Une seule ligne par panne : un essai toutes les 30 s ne doit pas remplir le journal.
            _outage.Failed("0x" + e.HResult.ToString("X8", CultureInfo.InvariantCulture));
        }
    }

    private AgentReply Forward(AgentCommand command)
    {
        bool sent = ControlApi.SendMessageTimeout(_hwnd, ControlMessage, (nint)command, 0,
            ControlApi.SMTO_ABORTIFHUNG, WindowTimeoutMs, out nint result) != 0;
        return ControlRouting.Decode(sent, result);
    }
}
