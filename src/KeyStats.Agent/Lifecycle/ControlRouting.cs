using KeyStats.Agent.Tray;
using KeyStats.Core.Control;

namespace KeyStats.Agent.Lifecycle;

/// <summary>Règles pures du tube de commande, sans fenêtre ni thread : testables hors de l'agent.</summary>
internal static class ControlRouting
{
    /// <summary>
    /// Action du menu de l'icône qui exécute la commande, <see cref="TrayCommand.None"/> pour celles
    /// que l'agent traite lui-même (flush, reload) ou ne connaît pas.
    /// </summary>
    public static TrayCommand TrayAction(AgentCommand command) => command switch
    {
        AgentCommand.Snooze => TrayCommand.Snooze,
        AgentCommand.PauseUntilResumed => TrayCommand.SnoozeUntilResumed,
        AgentCommand.Resume => TrayCommand.ResumeNow,
        AgentCommand.Quit => TrayCommand.Quit,
        _ => TrayCommand.None,
    };

    /// <summary>
    /// Réponse tirée de <c>SendMessageTimeout</c> : un envoi raté (délai, fenêtre bloquée ou détruite)
    /// et toute valeur hors de <see cref="AgentReply"/> donnent un échec.
    /// </summary>
    public static AgentReply Decode(bool sent, nint result) =>
        sent && (ulong)result <= byte.MaxValue && Enum.IsDefined((AgentReply)(byte)result)
            ? (AgentReply)(byte)result
            : AgentReply.Failed;
}
