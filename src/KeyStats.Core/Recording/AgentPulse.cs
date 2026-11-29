using System.Buffers.Binary;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Recording;

/// <summary>Période non observée qui n'est pas (encore) dans la table <c>pause</c>.</summary>
public readonly record struct PendingPause(long StartMs, long EndMs, PauseReason Reason);

/// <summary>
/// Pouls de l'agent, gardé dans <c>meta</c> et réécrit à chaque lot : dernière heure où il tournait et pause
/// extérieure en cours (verrouillage, veille, pause par l'icône). Au démarrage suivant, l'agent en tire le
/// temps où il était arrêté ; le tableau de bord, ce qui manque encore à la table <c>pause</c>.
/// </summary>
public readonly record struct AgentPulse(long AliveMs, long PauseStartMs = 0, PauseReason PauseReason = 0)
{
    public const string MetaKey = MetaKeys.AgentPulse;

    /// <summary>
    /// Au-delà, l'agent est tenu pour arrêté : il réécrit son pouls toutes les
    /// <see cref="Recorder.FlushIntervalMs"/>, cette marge couvre un lot en retard.
    /// </summary>
    public const long StaleMs = 2 * Recorder.FlushIntervalMs + 30_000;

    private const int Size = 17;

    /// <summary>
    /// Pouls écrit à <paramref name="nowMs"/>. Arrêt propre : marqué comme une pause Stopped déjà commencée,
    /// que le tableau de bord voit tout de suite.
    /// </summary>
    internal static AgentPulse Of(long nowMs, bool closing, PauseLog pauses) =>
        closing ? new(nowMs, nowMs, PauseReason.Stopped)
        : pauses.External ? new(nowMs, pauses.ExternalStart, pauses.ExternalReason)
        : new(nowMs);

    public byte[] Encode()
    {
        var bytes = new byte[Size];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, AliveMs);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(8), PauseStartMs);
        bytes[16] = (byte)PauseReason;
        return bytes;
    }

    /// <summary>Nul si la valeur manque ou ne vient pas de ce format.</summary>
    public static AgentPulse? Decode(byte[]? bytes)
    {
        if (bytes is not { Length: Size }) return null;
        var reason = (PauseReason)bytes[16];
        if (reason != 0 && !Enum.IsDefined(reason)) return null;
        return new AgentPulse(BinaryPrimitives.ReadInt64LittleEndian(bytes),
            BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(8)), reason);
    }

    public static AgentPulse? Read(KeyStatsDb db)
    {
        ArgumentNullException.ThrowIfNull(db);
        return Decode(db.GetMeta(MetaKey));
    }

    /// <summary>
    /// Ce que l'agent arrêté n'a pas écrit, vu au démarrage suivant (<paramref name="nowMs"/>) : la pause
    /// qui courait encore, jusqu'au dernier pouls, puis le temps arrêté jusqu'à maintenant.
    /// </summary>
    public List<PendingPause> Recovered(long nowMs)
    {
        var spans = new List<PendingPause>(2);
        if (PauseReason != 0 && AliveMs > PauseStartMs) spans.Add(new(PauseStartMs, AliveMs, PauseReason));
        if (nowMs > AliveMs) spans.Add(new(AliveMs, nowMs, PauseReason.Stopped));
        return spans;
    }

    /// <summary>
    /// Ce que le tableau de bord ajoute à la table <c>pause</c> : la pause en cours jusqu'à maintenant si
    /// l'agent tourne, sinon ce que son prochain démarrage écrira.
    /// </summary>
    public List<PendingPause> Pending(long nowMs)
    {
        if (nowMs - AliveMs > StaleMs) return Recovered(nowMs);
        var spans = new List<PendingPause>(1);
        if (PauseReason != 0 && nowMs > PauseStartMs) spans.Add(new(PauseStartMs, nowMs, PauseReason));
        return spans;
    }
}
