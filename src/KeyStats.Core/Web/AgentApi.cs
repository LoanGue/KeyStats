namespace KeyStats.Core.Web;

/// <param name="Outcome"><c>started</c> (lancé par cette demande), <c>running</c> (tournait déjà) ou <c>failed</c>.</param>
/// <param name="AgentRunning">Un agent tourne sur cette base après la demande.</param>
public sealed record AgentStart(string Outcome, bool AgentRunning);

/// <summary>Route <c>POST /api/agent/start</c> : le bouton Relancer de l'état « agent arrêté ».</summary>
public static class AgentApi
{
    public const string StartPath = "/api/agent/start";

    /// <param name="isRunning">Un agent tourne sur cette base.</param>
    /// <param name="start">Lance l'agent de cette base ; vrai si un agent tourne ensuite.</param>
    public static void Register(WebRouter router, Func<bool> isRunning, Func<Task<bool>> start)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(isRunning);
        ArgumentNullException.ThrowIfNull(start);
        router.Post(StartPath, async _ => Respond(await Start(isRunning, start).ConfigureAwait(true)));
    }

    /// <summary>Un agent qui tourne déjà n'est pas relancé : la demande ne lance jamais un second agent.</summary>
    public static async Task<AgentStart> Start(Func<bool> isRunning, Func<Task<bool>> start)
    {
        ArgumentNullException.ThrowIfNull(isRunning);
        ArgumentNullException.ThrowIfNull(start);
        if (isRunning()) return new("running", true);
        return await start().ConfigureAwait(true) ? new("started", true) : new("failed", isRunning());
    }

    private static WebResponse Respond(AgentStart result) => WebResponse.Json(result, WebJson.Default.AgentStart);
}
