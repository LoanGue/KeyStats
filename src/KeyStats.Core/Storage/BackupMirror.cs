namespace KeyStats.Core.Storage;

/// <summary>Bilan d'une sauvegarde : des compteurs seulement.</summary>
public readonly record struct BackupResult(long Appended, long Replaced, long DurationMs);

/// <summary>
/// Copie miroir de <c>keystats.db</c>, mise à jour en une transaction sur un instantané cohérent de
/// la source, qui n'est que lue : l'agent continue d'y écrire pendant ce temps. Le miroir a le même
/// schéma ; son journal est en mode DELETE (jamais WAL) pour qu'il tienne en un seul fichier, copiable tel quel.
/// Le brut et les titres y restent chiffrés comme dans la source.
/// </summary>
public static class BackupMirror
{
    /// <summary>Tables où une ligne n'est jamais modifiée ni supprimée : copiées à partir du dernier id.</summary>
    internal static readonly string[] AppendOnly = ["key_epoch", "window_title", "focus", "raw_block"];

    /// <summary>
    /// Tables petites, ou réécrites par les cumuls et le recalcul : remplacées entières. Appareils et
    /// dispositions aussi : d'une base recréée à l'autre, leurs lignes peuvent être identiques à des ids différents.
    /// </summary>
    internal static readonly string[] Replaced =
    [
        "meta", "app", "device", "layout", "pause", "key_store", "session",
        "key_minute", "minute_total", "app_hour",
        "day_char", "day_bigram", "day_wordlen", "day_shortcut", "day_error_pair", "day_metric", "day_hist",
    ];

    /// <summary>
    /// Miroir de <paramref name="dbPath"/> : dans <paramref name="folder"/>, ou à défaut dans <c>backup\</c>
    /// à côté de la base, sous le même nom.
    /// </summary>
    public static string PathFor(string dbPath, string? folder)
    {
        string full = Path.GetFullPath(dbPath);
        return Path.Combine(folder ?? Path.Combine(Path.GetDirectoryName(full)!, "backup"), Path.GetFileName(full));
    }

    /// <summary>Crée ou met à jour le miroir <paramref name="backupPath"/> de <paramref name="sourcePath"/>.</summary>
    public static BackupResult Run(string sourcePath, string backupPath, long nowMs)
    {
        // ATTACH créerait une base vide à la place d'une source absente.
        if (!File.Exists(sourcePath)) throw new FileNotFoundException("Base source absente.");
        if (IsSource(sourcePath, backupPath))
            throw new ArgumentException("Le miroir ne peut pas être la base elle-même.", nameof(backupPath));
        long started = Environment.TickCount64;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(backupPath))!);
        using var db = KeyStatsDb.Open(backupPath, wal: false);
        // Les tables sont remplacées l'une après l'autre : les références sont vérifiées dans la source.
        db.Exec("PRAGMA foreign_keys = OFF");
        // Lignes supprimées mises à zéro dans leur page, sans écriture de plus : une enveloppe de clé
        // remplacée (ancienne phrase de secours) ne survit pas dans le miroir.
        db.Exec("PRAGMA secure_delete = FAST");
        using (var attach = db.Command("ATTACH $p AS src", sourcePath)) attach.ExecuteNonQuery();
        try
        {
            if ((long)db.Scalar("PRAGMA src.user_version")! != db.UserVersion)
                throw new InvalidOperationException("Schéma de la source différent de celui du miroir.");
            long appended = 0, replaced = 0;
            // Différée, pas IMMEDIATE : celle-ci prendrait aussi le verrou d'écriture de la source attachée
            // et bloquerait l'agent. Ainsi seul le miroir est verrouillé ; la source est lue sur un
            // instantané (WAL) qui tient jusqu'à la fin de la transaction.
            using (var tx = db.BeginTransaction(deferred: true))
            {
                foreach (string t in AppendOnly) appended += Append(db, t);
                foreach (string t in Replaced) replaced += Replace(db, t);
                db.SetMeta(MetaKeys.BackupMs, BitConverter.GetBytes(nowMs));
                tx.Commit();
            }
            return new BackupResult(appended, replaced, Environment.TickCount64 - started);
        }
        finally
        {
            db.Exec("DETACH src");
        }
    }

    /// <summary>
    /// Vrai si <paramref name="backupPath"/> désigne le fichier <paramref name="sourcePath"/>, y compris par un
    /// autre chemin vers le même dossier : jonction, lien symbolique, nom court 8.3, partage réseau local.
    /// Le nom de fichier est comparé tel quel : les appelants passent un miroir de <see cref="PathFor"/>, qui
    /// reprend le nom de la source.
    /// </summary>
    public static bool IsSource(string sourcePath, string backupPath)
    {
        string source = Path.GetFullPath(sourcePath), backup = Path.GetFullPath(backupPath);
        if (string.Equals(source, backup, StringComparison.OrdinalIgnoreCase)) return true;
        // Même fichier sous un autre chemin : il existerait, puisque la source existe.
        if (!File.Exists(backup) || !string.Equals(Path.GetFileName(source), Path.GetFileName(backup), StringComparison.OrdinalIgnoreCase))
            return false;
        return SameFolder(Path.GetDirectoryName(source)!, Path.GetDirectoryName(backup)!);
    }

    /// <summary>
    /// Identité réelle de deux dossiers, sans API propre à Windows : un fichier témoin vide créé dans
    /// <paramref name="other"/> apparaît-il dans <paramref name="folder"/> ? Le témoin disparaît à sa fermeture.
    /// Un dossier où rien ne peut être créé compte comme distinct : le miroir n'y serait pas écrit non plus.
    /// </summary>
    private static bool SameFolder(string folder, string other)
    {
        string name = ".keystats-probe-" + Guid.NewGuid().ToString("N");
        try
        {
            using var probe = new FileStream(Path.Combine(other, name), FileMode.CreateNew, FileAccess.Write,
                FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.DeleteOnClose);
            return File.Exists(Path.Combine(folder, name));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Heure de la dernière sauvegarde réussie dans ce miroir (ms UTC), nulle sans miroir.</summary>
    public static long? LastRunMs(string backupPath)
    {
        if (!File.Exists(backupPath)) return null;
        using var db = KeyStatsDb.Open(backupPath, readOnly: true);
        return LastRunMs(db);
    }

    private static long? LastRunMs(KeyStatsDb db)
    {
        if (db.Scalar("SELECT count(*) FROM sqlite_master WHERE name = 'meta'") is not 1L) return null;
        return db.GetMeta(MetaKeys.BackupMs) is { Length: 8 } v ? BitConverter.ToInt64(v) : null;
    }

    /// <summary>
    /// Vrai si <paramref name="backupPath"/> est absent, vide, ou déjà un miroir de <paramref name="sourcePath"/> :
    /// il porte une date de sauvegarde et la même clé publique que la source (aucune si la source n'en a pas).
    /// Une autre base, ou un fichier illisible, compte comme étranger : la sauvegarde viderait ses tables. Un miroir
    /// sans clé reste refusé pour une source qui en a une : rien ne le relie à ces données, et la sauvegarde horaire
    /// de l'agent le complète : elle passe <paramref name="acceptKeyless"/>, car son propre miroir fait avant la création
    /// de la clé n'en porte pas. Un miroir sans clé d'une autre installation passe alors aussi : risque accepté,
    /// puisqu'il n'a jamais été relié à une clé.
    /// </summary>
    /// <exception cref="Microsoft.Data.Sqlite.SqliteException">Source verrouillée au-delà du délai d'attente.</exception>
    /// <exception cref="InvalidOperationException">Source d'un schéma plus récent.</exception>
    public static bool IsMirrorOf(string sourcePath, string backupPath, bool acceptKeyless = false)
    {
        var file = new FileInfo(backupPath);
        if (!file.Exists || file.Length == 0) return true;
        // Lue hors du bloc gardé : une source illisible n'est pas un défaut du dossier choisi.
        byte[]? key;
        using (var source = KeyStatsDb.Open(sourcePath, readOnly: true)) key = source.GetMeta(MetaKeys.MasterPublicKey);
        try
        {
            // Un miroir est toujours en journal DELETE : une base en WAL n'en est pas un, et l'ouvrir
            // créerait ses fichiers -shm et -wal à côté d'elle.
            if (!IsDeleteJournalSqlite(backupPath)) return false;
            using var backup = KeyStatsDb.Open(backupPath, readOnly: true);
            if (LastRunMs(backup) is null) return false;
            byte[]? other = backup.GetMeta(MetaKeys.MasterPublicKey);
            return key is null ? other is null : other is null ? acceptKeyless : key.AsSpan().SequenceEqual(other);
        }
        catch (Exception)
        {
            // Pas une base SQLite, schéma plus récent ou fichier verrouillé : rien n'y est écrit.
            return false;
        }
    }

    /// <summary>En-tête SQLite (« SQLite format 3 ») avec la version d'écriture 1, celle du journal DELETE.</summary>
    private static bool IsDeleteJournalSqlite(string path)
    {
        Span<byte> header = stackalloc byte[19];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
            && header[..16].SequenceEqual("SQLite format 3\0"u8) && header[18] == 1;
    }

    /// <summary>
    /// Lignes de la source au-delà du dernier id du miroir. Si la ligne de ce dernier id diffère dans la
    /// source (base recréée depuis), le miroir de la table est d'abord vidé : ses ids ne désignent plus
    /// les mêmes lignes.
    /// </summary>
    private static long Append(KeyStatsDb db, string table)
    {
        long last = (long)db.Scalar($"SELECT coalesce(max(id), 0) FROM main.{table}")!;
        using (var check = db.Command($"SELECT count(*) FROM (SELECT * FROM main.{table} WHERE id = $l EXCEPT SELECT * FROM src.{table} WHERE id = $l)", last))
        {
            if ((long)check.ExecuteScalar()! != 0)
            {
                db.Exec($"DELETE FROM main.{table}");
                last = 0;
            }
        }
        using var cmd = db.Command($"INSERT INTO main.{table} SELECT * FROM src.{table} WHERE id > $last", last);
        return cmd.ExecuteNonQuery();
    }

    private static long Replace(KeyStatsDb db, string table)
    {
        db.Exec($"DELETE FROM main.{table}");
        using var cmd = db.Command($"INSERT INTO main.{table} SELECT * FROM src.{table}");
        return cmd.ExecuteNonQuery();
    }
}
