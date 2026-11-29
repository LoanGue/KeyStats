using KeyStats.Core.Storage;
using Microsoft.Data.Sqlite;

namespace KeyStats.Core.Input;

/// <summary>Clavier ou souris vu par la capture : empreinte de son chemin matériel, libellé lisible, genre (1 clavier, 2 souris).</summary>
public sealed record DeviceInfo(byte[] HwHash, string Label, int Kind);

/// <summary>
/// Passe des numéros d'appareil de la capture, propres à une exécution, aux lignes de la table <c>device</c>,
/// stables d'un démarrage à l'autre. La capture publie un appareil à sa première frappe, avant de pousser
/// l'événement ; le thread d'analyse le résout à sa première lecture, puis par un simple tableau.
/// </summary>
/// <param name="db">Base en cours, relue à chaque appareil nouveau : elle peut avoir été rouverte entre-temps.</param>
public sealed class DeviceRegistry(Func<KeyStatsDb> db)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<ushort, DeviceInfo> _published = [];
    // Thread d'analyse seul : numéro de la capture vers id de la table, 0 tant que non résolu.
    private ushort[] _ids = new ushort[8];

    /// <summary>Thread de capture, à la première frappe d'un appareil.</summary>
    public void Publish(ushort captureId, DeviceInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        lock (_gate) _published[captureId] = info;
    }

    /// <summary>Thread d'analyse : id de la table <c>device</c>, ou 0 si l'appareil est inconnu ou pas encore enregistré.</summary>
    public ushort Resolve(ushort captureId)
    {
        if (captureId == 0) return 0;
        if (captureId < _ids.Length && _ids[captureId] != 0) return _ids[captureId];
        DeviceInfo? info;
        lock (_gate) _published.TryGetValue(captureId, out info);
        if (info is null) return 0;
        int id = Add(db(), info);
        if (id is <= 0 or > ushort.MaxValue) return 0;
        if (captureId >= _ids.Length) Array.Resize(ref _ids, Math.Max(captureId + 1, _ids.Length * 2));
        return _ids[captureId] = (ushort)id;
    }

    /// <summary>L'événement avec l'id de la table à la place du numéro de la capture.</summary>
    public InputEvent Persist(in InputEvent e)
    {
        var persisted = e;
        persisted.Device = Resolve(e.Device);
        return persisted;
    }

    /// <summary>0 si la base est en faute ou refuse l'écriture : l'événement passe sans appareil, et un nouvel essai suit.</summary>
    private static int Add(KeyStatsDb db, DeviceInfo info)
    {
        if (db.IsFaulted) return 0;
        try
        {
            return db.GetOrAddDevice(info.HwHash, info.Label, info.Kind);
        }
        catch (SqliteException)
        {
            return 0;
        }
    }
}
