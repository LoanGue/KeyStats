using System.Security.Cryptography;
using System.Text.Json;
using KeyStats.Core.Crypto;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Web;

/// <param name="Hello">Activer aussi Windows Hello.</param>
public sealed record SetupRequest(string? Passphrase, bool Hello);

/// <param name="Outcome">
/// <c>done</c>, <c>already</c> (déjà configuré), <c>phrase</c> (trop courte), <c>hello</c> (refusé) ou <c>unavailable</c>
/// (Windows Hello pas configuré sur la machine : aucune invite ouverte, rien d'écrit).
/// </param>
/// <param name="AgentRestarted">Un agent tourne avec la nouvelle clé publique.</param>
public sealed record SetupResult(string Outcome, bool AgentRestarted);

/// <summary>
/// <c>POST /api/setup</c> : l'assistant de première installation. En cas de succès, la clé reste
/// déverrouillée dans la session, et l'agent est relancé pour lire <c>master_pub</c>.
/// </summary>
public static class SetupApi
{
    public const string Path = "/api/setup";

    /// <param name="restartAgent">Relance l'agent de cette base ; vrai si un agent tourne ensuite.</param>
    public static void Register(WebRouter router, KeyStatsDb db, KeySession session, IHelloEnroller enroller,
        Func<Task<bool>> restartAgent, Func<long> nowMs, int iterations = KeyWrap.PassphraseIterations)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(enroller);
        ArgumentNullException.ThrowIfNull(restartAgent);
        ArgumentNullException.ThrowIfNull(nowMs);
        router.Post(Path, async body =>
        {
            if (Parse(body) is not { Passphrase: { } phrase } request) return WebResponse.BadRequest();
            if (KeySetup.IsSetUp(db)) return Result("already");
            if (!KeySetup.IsAcceptable(phrase)) return Result("phrase");
            // Hello absent de la machine : l'invite échouerait sans rien dire de ce qu'il faut configurer.
            if (request.Hello && !await enroller.IsAvailableAsync().ConfigureAwait(true)) return Result("unavailable");
            string? created = null;
            MasterKey? key = null;
            try
            {
                HelloEnrollment? hello = null;
                if (request.Hello)
                {
                    created = KeySetup.NewCredentialId();
                    byte[] challenge = KeyWrap.NewHelloChallenge();
                    // Reprise sur le thread de l'interface : la base et la session y sont utilisées.
                    if (await enroller.CreateAndSignAsync(created, challenge).ConfigureAwait(true) is not { } signature)
                        return Result("hello");
                    hello = new HelloEnrollment(created, challenge, signature);
                }
                key = Write(db, phrase, hello, nowMs(), iterations);
                if (key is null) return Result(hello is not null && !KeySetup.IsSetUp(db) ? "hello" : "already");
            }
            finally
            {
                // Clé Hello créée mais non enregistrée (refus après la création, signature inutilisable,
                // autre tableau de bord plus rapide) : supprimée, pour ne rien laisser rattaché à rien.
                if (created is not null && key is null) await enroller.DeleteAsync(created).ConfigureAwait(true);
            }
            session.Adopt(key);
            return Result("done", await TryRestart(restartAgent).ConfigureAwait(true));
        });
    }

    /// <summary>Null si rien n'a été écrit : déjà configuré, ou signature Hello inutilisable.</summary>
    private static MasterKey? Write(KeyStatsDb db, string phrase, HelloEnrollment? hello, long nowMs, int iterations)
    {
        try
        {
            return KeySetup.TryWrite(db, phrase, hello, nowMs, iterations);
        }
        catch (ArgumentException) when (hello is not null)
        {
            // Signature Hello trop courte : rien n'a été écrit.
            return null;
        }
        finally
        {
            if (hello is not null) CryptographicOperations.ZeroMemory(hello.Signature);
        }
    }

    /// <summary>
    /// La clé est écrite et la session déverrouillée : une relance qui échoue ne change pas le résultat,
    /// l'agent lira la clé publique à son prochain démarrage.
    /// </summary>
    private static async Task<bool> TryRestart(Func<Task<bool>> restartAgent)
    {
        try
        {
            return await restartAgent().ConfigureAwait(true);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static WebResponse Result(string outcome, bool restarted = false) =>
        WebResponse.Json(new SetupResult(outcome, restarted), WebJson.Default.SetupResult);

    private static SetupRequest? Parse(byte[] body)
    {
        try
        {
            return JsonSerializer.Deserialize(body, WebJson.Default.SetupRequest);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
