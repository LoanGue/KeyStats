namespace KeyStats.Core.Storage;

/// <summary>Noms des entrées de la table <c>meta</c> partagées entre l'agent et le tableau de bord.</summary>
public static class MetaKeys
{
    /// <summary>Clé publique maîtresse (ECDH P-256), écrite par l'assistant de première installation.</summary>
    public const string MasterPublicKey = "master_pub";

    /// <summary>Clé HMAC des empreintes de titres, protégée par DPAPI du compte courant.</summary>
    public const string TitleKey = "title_key_dpapi";

    /// <summary>Dans un miroir de sauvegarde seulement : heure de la dernière mise à jour réussie (ms UTC, int64).</summary>
    public const string BackupMs = "backup_ms";

    /// <summary>Pouls de l'agent (<see cref="Recording.AgentPulse"/>) : dernière heure où il tournait, pause en cours.</summary>
    public const string AgentPulse = "agent_pulse";

    /// <summary>Dernier échec de la sauvegarde nocturne (<see cref="BackupFailure"/>) : heure et code, effacé par la réussite suivante.</summary>
    public const string BackupFailure = "backup_failure";
}
