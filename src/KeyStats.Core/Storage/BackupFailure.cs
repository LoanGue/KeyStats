using System.Buffers.Binary;
using System.Text;
using Microsoft.Data.Sqlite;

namespace KeyStats.Core.Storage;

/// <summary>
/// Dernier échec de la sauvegarde nocturne, gardé dans <c>meta</c> de la base par l'agent et effacé par la
/// sauvegarde réussie suivante. Seulement l'heure et un code court : jamais un chemin ni un message d'erreur.
/// </summary>
/// <param name="FailedMs">Heure de l'échec, ms UTC.</param>
/// <param name="Code">
/// <c>access</c> (accès refusé), <c>missing</c> (dossier introuvable), <c>io</c> (lecture ou écriture du fichier),
/// <c>sqlite</c> (base ou miroir refusé par SQLite), <c>foreign</c> (le dossier tient une autre base du même nom,
/// jamais écrite), <c>other</c>.
/// </param>
public readonly record struct BackupFailure(long FailedMs, string Code)
{
    public const string MetaKey = MetaKeys.BackupFailure;

    /// <summary>Copie refusée : le dossier tient un <c>keystats.db</c> qui n'est pas un miroir de cette base.</summary>
    public const string Foreign = "foreign";

    private const int MaxCode = 16;

    /// <summary>Code d'un échec, d'après le type de l'exception seulement.</summary>
    public static string CodeOf(Exception error) => error switch
    {
        UnauthorizedAccessException => "access",
        DirectoryNotFoundException => "missing",
        IOException => "io",
        SqliteException => "sqlite",
        _ => "other",
    };

    public byte[] Encode()
    {
        var bytes = new byte[8 + Code.Length];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, FailedMs);
        Encoding.ASCII.GetBytes(Code, bytes.AsSpan(8));
        return bytes;
    }

    /// <summary>Nul si la valeur manque (pas d'échec depuis la dernière réussite) ou ne vient pas de ce format.</summary>
    public static BackupFailure? Decode(byte[]? bytes)
    {
        if (bytes is null || bytes.Length <= 8 || bytes.Length > 8 + MaxCode) return null;
        var code = bytes.AsSpan(8);
        foreach (byte b in code)
            if (b is < (byte)'a' or > (byte)'z') return null;
        return new BackupFailure(BinaryPrimitives.ReadInt64LittleEndian(bytes), Encoding.ASCII.GetString(code));
    }

    public static BackupFailure? Read(KeyStatsDb db)
    {
        ArgumentNullException.ThrowIfNull(db);
        return Decode(db.GetMeta(MetaKey));
    }

    /// <summary>Note l'échec, ou l'efface avec <c>null</c>.</summary>
    public static void Write(KeyStatsDb db, BackupFailure? failure)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.SetMeta(MetaKey, failure?.Encode());
    }
}
