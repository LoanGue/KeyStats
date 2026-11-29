using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Web.WebView2.Core;

namespace KeyStats.Dashboard;

/// <summary>
/// Rapports de plantage de la WebView2 : un vidage mémoire du moteur de rendu peut contenir la phrase
/// de secours ou du texte déchiffré. Rien n'est envoyé à Microsoft, Crashpad ne peut pas écrire dans ses
/// dossiers de rapports, et ce qui y serait quand même arrivé est supprimé.
/// </summary>
/// <remarks>
/// Aucun réglage de WebView2 ne coupe Crashpad (<c>--disable-breakpad</c> et <c>--disable-crash-reporter</c>
/// sont sans effet). Vérifié par <c>Page.crash</c> : sans refus d'écriture, un <c>.dmp</c> de 6 Mo apparaît
/// dans <c>EBWebView\Crashpad\reports</c> ; avec, plus rien.
/// Sur un volume sans droits d'accès (FAT, certains partages réseau, choisis par <c>--db</c>), le refus ne peut pas
/// être posé : le tableau de bord ne démarre pas (<see cref="LockRefusedException"/>), plutôt que de compter sur la
/// seule suppression, qui laisserait un vidage sur le disque entre le plantage et son passage.
/// </remarks>
internal static class CrashReports
{
    private static readonly string[] Folders = ["reports", "attachments"];

    /// <summary>Compte courant, lu une fois : <see cref="WindowsIdentity"/> tient un jeton à libérer.</summary>
    private static readonly SecurityIdentifier CurrentUser = ReadCurrentUser();

    public static CoreWebView2EnvironmentOptions Options() => new() { IsCustomCrashReportingEnabled = true };

    /// <summary>À appeler avant de créer l'environnement : Crashpad ouvre ses dossiers au démarrage du navigateur.</summary>
    public static void Lock(string profileFolder)
    {
        string crashpad = Path.Combine(profileFolder, "EBWebView", "Crashpad");
        foreach (string name in Folders) DenyWrites(Path.Combine(crashpad, name));
    }

    public static void Watch(CoreWebView2Environment env, CoreWebView2 core)
    {
        string folder = env.FailureReportFolderPath;
        DenyWrites(folder);
        Purge(folder);
        // Filet de sécurité si le refus n'a pas pris : passages à 0, 5 et 30 s après le plantage.
        core.ProcessFailed += async (_, _) =>
        {
            foreach (int wait in (int[])[0, 5, 25])
            {
                await Task.Delay(TimeSpan.FromSeconds(wait));
                Purge(folder);
            }
        };
    }

    /// <summary>
    /// Refuse à l'utilisateur courant (donc à Crashpad) d'y créer fichiers et dossiers ; la suppression reste permise.
    /// Le refus reste sur le disque après la fermeture, dans le profil (<c>webview\</c> du dossier des données).
    /// </summary>
    /// <exception cref="LockRefusedException">Le volume ou le système refuse la règle.</exception>
    private static void DenyWrites(string folder)
    {
        if (string.IsNullOrEmpty(folder)) return;
        // Hors du bloc : un disque plein ou un dossier en lecture seule n'est pas un volume sans droits d'accès.
        var dir = Directory.CreateDirectory(folder);
        try
        {
            var acl = dir.GetAccessControl();
            acl.AddAccessRule(new FileSystemAccessRule(CurrentUser, FileSystemRights.WriteData | FileSystemRights.AppendData,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Deny));
            dir.SetAccessControl(acl);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            // Le message pourrait citer le chemin : seul le refus est rendu.
            throw new LockRefusedException();
        }
    }

    private static SecurityIdentifier ReadCurrentUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User!;
    }

    /// <summary>Supprime tout le contenu de <paramref name="folder"/> ; un fichier encore ouvert est laissé au passage suivant.</summary>
    public static void Purge(string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return;
        try
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                try
                {
                    if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                    else File.Delete(path);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Verrouillé par Crashpad : repris au prochain passage.
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Dossier absent ou disparu pendant l'énumération : rien à supprimer.
        }
    }
}

/// <summary>Le dossier des rapports de plantage ne peut pas refuser l'écriture : le tableau de bord ne démarre pas.</summary>
internal sealed class LockRefusedException : Exception;
