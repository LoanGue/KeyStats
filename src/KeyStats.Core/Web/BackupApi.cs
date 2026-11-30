using System.Runtime.CompilerServices;
using KeyStats.Core.Settings;
using KeyStats.Core.Storage;
using Microsoft.Data.Sqlite;

namespace KeyStats.Core.Web;

/// <summary>Sélecteur de dossier du système, ouvert par le tableau de bord.</summary>
public interface IFolderPicker
{
    /// <summary>Dossier choisi, chemin complet ; <c>null</c> si la fenêtre est fermée sans choix.</summary>
    /// <param name="title">Titre de la fenêtre, qui dit à quoi sert le dossier.</param>
    Task<string?> PickAsync(string initialFolder, string title);
}

/// <param name="Folder">Dossier du miroir en vigueur, chemin complet.</param>
/// <param name="Custom">Dossier choisi dans les réglages ; faux pour <c>backup\</c> à côté de la base.</param>
/// <param name="LastMs">Dernière sauvegarde réussie dans ce dossier (ms UTC), nulle sans miroir lisible.</param>
/// <param name="FailedMs">Dernier échec de la sauvegarde nocturne (ms UTC), nul s'il n'y en a pas eu depuis la dernière réussite.</param>
/// <param name="FailureCode">Code de cet échec (<see cref="BackupFailure.Code"/>), jamais un message.</param>
public sealed record BackupView(string Folder, bool Custom, long? LastMs, long? FailedMs = null, string? FailureCode = null);

/// <param name="Outcome">
/// Dossier : <c>saved</c>, <c>cancelled</c> (fenêtre fermée), <c>invalid</c> (dossier absent, ou celui de la base),
/// <c>foreign</c> (le dossier tient déjà un <c>keystats.db</c> qui n'est pas un miroir de cette base),
/// <c>unchecked</c> (la base des données n'a pas pu être lue pour ce contrôle : verrou au-delà du délai, schéma plus
/// récent ; rien n'est écrit), <c>unreadable</c> (<c>settings.json</c> refusé, laissé tel quel), <c>failed</c>
/// (écriture impossible).
/// Sauvegarde : <c>done</c>, <c>busy</c> (une sauvegarde est déjà en cours), <c>failed</c>.
/// </param>
/// <param name="AgentApplied">Après un changement de dossier : l'agent a relu ses réglages.</param>
public sealed record BackupOutcome(string Outcome, bool AgentApplied, BackupView Backup);

/// <summary>
/// Routes de la carte « Dossier de sauvegarde » : <c>GET /api/backup</c>, <c>POST /api/backup/folder</c> (le
/// dossier vient du sélecteur du système, jamais du corps de la requête) et <c>POST /api/backup/run</c>.
/// Les réponses ne donnent que le chemin du dossier et des dates ; une erreur n'est jamais citée.
/// </summary>
public static class BackupApi
{
    public const string Path = "/api/backup", FolderPath = Path + "/folder", RunPath = Path + "/run";

    /// <param name="beforeRun">
    /// Appelé sur le thread de l'interface avant chaque copie : le tableau de bord y retente le vidage du journal
    /// refusé après un changement de clé (<see cref="KeyStatsDb.RetryWalTruncate"/>).
    /// </param>
    public static void Register(WebRouter router, string dbPath, IFolderPicker picker, IAgentControl agent, Func<long> nowMs,
        Action? beforeRun = null)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentException.ThrowIfNullOrEmpty(dbPath);
        ArgumentNullException.ThrowIfNull(picker);
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(nowMs);
        string settingsPath = SettingsStore.PathFor(dbPath);
        // Une sauvegarde à la fois par tableau de bord : un second clic pendant la copie répond busy.
        var running = new StrongBox<int>();
        router.Get(Path, () => WebResponse.Json(View(dbPath), WebJson.Default.BackupView));
        router.Post(FolderPath, async _ =>
        {
            string? picked = await picker.PickAsync(View(dbPath).Folder, "Dossier de sauvegarde").ConfigureAwait(true);
            string outcome = picked is null ? "cancelled" : SaveFolder(dbPath, settingsPath, picked);
            bool applied = outcome == "saved" && await agent.ReloadAsync().ConfigureAwait(true);
            return Respond(outcome, applied, dbPath);
        });
        router.Post(RunPath, async _ => Respond(await RunAsync(dbPath, nowMs, running, beforeRun).ConfigureAwait(true), false, dbPath));
    }

    public static BackupView View(string dbPath)
    {
        string? folder = SettingsStore.Load(SettingsStore.PathFor(dbPath)).Settings.BackupFolder;
        string mirror = BackupMirror.PathFor(dbPath, folder);
        long? last = LastRun(dbPath, mirror);
        // Une sauvegarde réussie depuis le tableau de bord, plus récente que l'échec, le rend caduc.
        var failure = LastFailure(dbPath) is { } f && (last is null || f.FailedMs > last) ? f : (BackupFailure?)null;
        return new BackupView(System.IO.Path.GetDirectoryName(mirror)!, folder is not null, last, failure?.FailedMs, failure?.Code);
    }

    /// <summary>
    /// Écrit <paramref name="folder"/> dans <c>settings.json</c>, s'il existe et n'est pas le dossier de la base
    /// (le miroir y prendrait le nom de la base elle-même), ni un dossier qui tient une autre base du même nom,
    /// dont la sauvegarde viderait les tables.
    /// </summary>
    public static string SaveFolder(string dbPath, string settingsPath, string folder)
    {
        if (!System.IO.Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)) return "invalid";
        string full = System.IO.Path.GetFullPath(folder);
        string mirror = BackupMirror.PathFor(dbPath, full);
        if (FolderIdentity.IsSameFile(dbPath, mirror)) return "invalid";
        bool ours;
        try
        {
            ours = BackupMirror.IsMirrorOf(dbPath, mirror);
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            // La base des données n'a pas pu être lue (verrou, schéma plus récent) : le dossier n'y est pour rien.
            return "unchecked";
        }
        if (!ours) return "foreign";
        try
        {
            var load = SettingsStore.Update(settingsPath, s =>
            {
                s.BackupFolder = full;
                return true;
            });
            return load.Status == SettingsStatus.Invalid ? "unreadable" : "saved";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "failed";
        }
    }

    /// <summary>
    /// Met le miroir à jour hors du thread de l'interface. L'agent peut écrire dans la source pendant ce temps ;
    /// s'il met à jour le même miroir au même moment, l'une des deux copies échoue et le miroir reste entier.
    /// </summary>
    private static async Task<string> RunAsync(string dbPath, Func<long> nowMs, StrongBox<int> running, Action? beforeRun)
    {
        if (Interlocked.Exchange(ref running.Value, 1) != 0) return "busy";
        try
        {
            beforeRun?.Invoke();
            string mirror = BackupMirror.PathFor(dbPath, SettingsStore.Load(SettingsStore.PathFor(dbPath)).Settings.BackupFolder);
            await Task.Run(() => BackupMirror.Run(dbPath, mirror, nowMs())).ConfigureAwait(true);
            return "done";
        }
        catch (Exception)
        {
            // Le message pourrait citer un chemin ou un contenu : seul l'échec est rendu.
            return "failed";
        }
        finally
        {
            Volatile.Write(ref running.Value, 0);
        }
    }

    private static long? LastRun(string dbPath, string mirror)
    {
        try
        {
            // Une autre base du même nom dans le dossier n'est pas une sauvegarde de celle-ci : sa date n'est pas montrée.
            return BackupMirror.IsMirrorOf(dbPath, mirror, acceptKeyless: true) ? BackupMirror.LastRunMs(mirror) : null;
        }
        catch (Exception)
        {
            // Miroir illisible ou verrouillé : pas de date plutôt qu'une page en erreur.
            return null;
        }
    }

    private static BackupFailure? LastFailure(string dbPath)
    {
        try
        {
            using var db = KeyStatsDb.Open(dbPath, readOnly: true);
            return BackupFailure.Read(db);
        }
        catch (Exception)
        {
            // Base verrouillée ou illisible : la carte montre la date de la dernière sauvegarde sans l'échec.
            return null;
        }
    }

    private static WebResponse Respond(string outcome, bool applied, string dbPath) =>
        WebResponse.Json(new BackupOutcome(outcome, applied, View(dbPath)), WebJson.Default.BackupOutcome);
}
