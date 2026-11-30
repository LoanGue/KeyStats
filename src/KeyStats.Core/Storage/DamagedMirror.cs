using System.Globalization;
using Microsoft.Data.Sqlite;

namespace KeyStats.Core.Storage;

/// <summary>Ce que <c>quick_check</c> a pu dire d'un fichier.</summary>
public enum MirrorHealth
{
    /// <summary>Ouvert et sain (ou base en WAL, laissée fermée).</summary>
    Sound,

    /// <summary>Déclaré endommagé par SQLite.</summary>
    Damaged,

    /// <summary>Absent, verrouillé, sans droits ou d'une version plus récente : rien n'a pu être vérifié.</summary>
    Unreadable,
}

/// <summary>
/// Miroir endommagé : reconnu par SQLite (<c>PRAGMA quick_check</c>, ou une ouverture refusée pour
/// corruption), puis mis de côté sous <c>keystats.db.20261130T171500Z.damaged</c> (heure UTC de la mise de
/// côté) pour qu'une sauvegarde complète reparte d'un fichier neuf. Chaque fichier écarté garde son propre nom
/// et n'est jamais supprimé ; il reste chiffré comme le miroir.
/// </summary>
public static class DamagedMirror
{
    public const string Suffix = ".damaged";

    // SQLITE_CORRUPT et SQLITE_NOTADB : le fichier lui-même est en cause, pas son accès.
    private const int Corrupt = 11, NotADatabase = 26;

    /// <summary>
    /// Vrai seulement si SQLite déclare le fichier endommagé. Un miroir absent, verrouillé, illisible
    /// faute de droits ou d'une version plus récente de KeyStats n'est pas endommagé : il reste en place.
    /// Une base en WAL non plus : ce n'est pas un miroir (toujours en journal DELETE), et l'ouvrir créerait
    /// ses fichiers <c>-shm</c> et <c>-wal</c> à côté d'elle.
    /// </summary>
    public static bool IsDamaged(string backupPath) => Inspect(backupPath) is MirrorHealth.Damaged;

    /// <summary>
    /// Comme <see cref="IsDamaged"/>, en distinguant un fichier sain d'un fichier qui n'a pas pu être lu :
    /// seul le premier est sûr de le rester, le second peut s'abîmer une fois libéré.
    /// </summary>
    public static MirrorHealth Inspect(string backupPath)
    {
        if (!File.Exists(backupPath)) return MirrorHealth.Unreadable;
        try
        {
            if (IsWalSqlite(backupPath)) return MirrorHealth.Sound;
            using var db = KeyStatsDb.Open(backupPath, readOnly: true);
            return db.Scalar("PRAGMA quick_check") is "ok" ? MirrorHealth.Sound : MirrorHealth.Damaged;
        }
        catch (SqliteException e) when (e.SqliteErrorCode is Corrupt or NotADatabase)
        {
            return MirrorHealth.Damaged;
        }
        catch (Exception)
        {
            return MirrorHealth.Unreadable;
        }
    }

    /// <summary>
    /// Renomme le miroir en <c>keystats.db.&lt;heure UTC&gt;.damaged</c>, avec son journal : laissé seul, un
    /// journal restant serait rejoué dans le miroir neuf. Un fichier écarté plus tôt n'est jamais remplacé :
    /// deux mises de côté dans la même seconde prennent un rang (<c>-2</c>, <c>-3</c>…). Le journal part en
    /// premier, pour qu'un échec entre les deux ne le laisse jamais à côté d'un miroir neuf ; le miroir, déjà
    /// endommagé, reste alors en place sans journal jusqu'au prochain essai.
    /// </summary>
    /// <param name="nowMs">Heure murale, ms UTC.</param>
    /// <returns>Chemin du fichier écarté.</returns>
    public static string SetAside(string backupPath, long nowMs)
    {
        string aside = FreeName(backupPath, nowMs);
        string journal = backupPath + "-journal";
        if (File.Exists(journal)) File.Move(journal, aside + "-journal");
        File.Move(backupPath, aside);
        return aside;
    }

    /// <summary>Premier nom libre pour cette seconde, journal compris.</summary>
    private static string FreeName(string backupPath, long nowMs)
    {
        string stamp = DateTimeOffset.FromUnixTimeMilliseconds(nowMs).UtcDateTime
            .ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        for (int rank = 1; ; rank++)
        {
            string name = backupPath + "." + stamp + (rank == 1 ? "" : "-" + rank.ToString(CultureInfo.InvariantCulture)) + Suffix;
            if (!File.Exists(name) && !File.Exists(name + "-journal")) return name;
        }
    }

    /// <summary>En-tête SQLite avec une version d'écriture 2, celle du journal WAL.</summary>
    private static bool IsWalSqlite(string path)
    {
        Span<byte> header = stackalloc byte[19];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
            && header[..16].SequenceEqual("SQLite format 3\0"u8) && header[18] == 2;
    }
}
