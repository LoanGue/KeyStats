using Microsoft.Data.Sqlite;

namespace KeyStats.Core.Storage;

/// <summary>
/// Miroir endommagé : reconnu par SQLite (<c>PRAGMA quick_check</c>, ou une ouverture refusée pour
/// corruption), puis mis de côté sous <c>keystats.db.damaged</c> pour qu'une sauvegarde complète reparte
/// d'un fichier neuf. Le fichier écarté n'est jamais supprimé ; il reste chiffré comme le miroir.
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
    public static bool IsDamaged(string backupPath)
    {
        if (!File.Exists(backupPath)) return false;
        try
        {
            if (IsWalSqlite(backupPath)) return false;
            using var db = KeyStatsDb.Open(backupPath, readOnly: true);
            return db.Scalar("PRAGMA quick_check") is not "ok";
        }
        catch (SqliteException e) when (e.SqliteErrorCode is Corrupt or NotADatabase)
        {
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Renomme le miroir en <c>keystats.db.damaged</c>, à la place d'un fichier écarté plus tôt, avec son
    /// journal : laissé seul, un journal restant serait rejoué dans le miroir neuf. Le journal part en
    /// premier, pour qu'un échec entre les deux ne le laisse jamais à côté d'un miroir neuf ; le miroir, déjà
    /// endommagé, reste alors en place sans journal jusqu'au prochain essai.
    /// </summary>
    public static void SetAside(string backupPath)
    {
        string aside = backupPath + Suffix;
        string journal = backupPath + "-journal", asideJournal = aside + "-journal";
        if (File.Exists(journal)) File.Move(journal, asideJournal, overwrite: true);
        else File.Delete(asideJournal);
        File.Move(backupPath, aside, overwrite: true);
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
