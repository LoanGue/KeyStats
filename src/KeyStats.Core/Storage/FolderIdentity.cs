namespace KeyStats.Core.Storage;

/// <summary>
/// Identité réelle des fichiers et des dossiers, sans API propre à Windows : deux chemins différents
/// peuvent mener au même dossier (jonction, lien symbolique, nom court 8.3, partage réseau local).
/// Partagée par la sauvegarde et la lecture des réglages de l'agent.
/// </summary>
public static class FolderIdentity
{
    /// <summary>
    /// Vrai si <paramref name="other"/> désigne le fichier existant <paramref name="path"/>, y compris par un
    /// autre chemin vers le même dossier. Le nom de fichier est comparé tel quel : un même fichier sous un autre
    /// nom, par un lien sur le fichier lui-même, n'est pas reconnu.
    /// </summary>
    public static bool IsSameFile(string path, string other)
    {
        string full = Path.GetFullPath(path), otherFull = Path.GetFullPath(other);
        if (string.Equals(full, otherFull, StringComparison.OrdinalIgnoreCase)) return true;
        // Même fichier sous un autre chemin : il existerait, puisque le premier existe.
        if (!File.Exists(otherFull) || !string.Equals(Path.GetFileName(full), Path.GetFileName(otherFull), StringComparison.OrdinalIgnoreCase))
            return false;
        return SameFolder(Path.GetDirectoryName(full)!, Path.GetDirectoryName(otherFull)!);
    }

    /// <summary>
    /// Vrai si <paramref name="folder"/> est sur un partage ou un lecteur réseau, d'après son chemin et la table
    /// des lecteurs, sans accès au dossier lui-même. Un chemin étendu (<c>\\?\C:\…</c>, <c>\\.\C:\…</c>) est
    /// local, sauf sous <c>UNC\</c>.
    /// </summary>
    public static bool IsRemote(string folder)
    {
        string full = Path.GetFullPath(folder);
        if (full.StartsWith(@"\\?\", StringComparison.Ordinal) || full.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            full = full[4..];
            if (full.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return full.StartsWith(@"\\", StringComparison.Ordinal)
            || new DriveInfo(Path.GetPathRoot(full)!).DriveType is DriveType.Network or DriveType.NoRootDirectory;
    }

    /// <summary>
    /// Un fichier témoin vide créé dans <paramref name="other"/> apparaît-il dans <paramref name="folder"/> ?
    /// Le témoin disparaît à sa fermeture. Un dossier où rien ne peut être créé compte comme distinct : le miroir
    /// n'y serait pas écrit non plus.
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
}
