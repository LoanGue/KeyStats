using KeyStats.Agent.Recording;
using KeyStats.Core.Storage;

namespace KeyStats.Agent.Tests;

public sealed class BackupSchedulerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("keystats-backup-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Sauvegarde_echouee_notee_avec_son_type()
    {
        string log = Path.Combine(_folder, "agent.log");
        // Le « dossier » du miroir est un fichier : la copie ne peut pas s'y faire.
        string notAFolder = Path.Combine(_folder, "occupé");
        File.WriteAllText(notAFolder, "");
        using var scheduler = new BackupScheduler(Path.Combine(_folder, "keystats.db"), notAFolder, () => TimeZoneInfo.Utc, log);
        scheduler.Check();
        scheduler.Check();
        string[] lines = File.ReadAllLines(log);
        Assert.Single(lines);
        Assert.Matches(@" backup-failed [A-Za-z]+Exception$", lines[0]);
    }

    [Fact]
    public void Echec_note_dans_la_base_sans_chemin_puis_efface_par_la_reussite()
    {
        string source = Source(null);
        // Le « dossier » du miroir est un fichier : la copie ne peut pas s'y faire.
        string notAFolder = Path.Combine(_folder, "occupé");
        File.WriteAllText(notAFolder, "");
        using var scheduler = new BackupScheduler(source, notAFolder, () => TimeZoneInfo.Utc, null);
        scheduler.Check(Now, 0);
        using (var db = KeyStatsDb.Open(source))
        {
            Assert.Equal(new BackupFailure(Now, "io"), BackupFailure.Read(db));
        }

        scheduler.SetFolder(Path.Combine(_folder, "backup"));
        scheduler.Check(Now + 1, 1);
        using (var db = KeyStatsDb.Open(source))
            Assert.Null(BackupFailure.Read(db));
    }

    [Fact]
    public void Base_qui_refuse_l_etat_de_la_sauvegarde_notee_une_seule_fois()
    {
        string source = Source(null), log = Path.Combine(_folder, "agent.log");
        // Schéma plus récent : ni la copie ni l'écriture de l'échec ne peuvent se faire.
        using (var db = KeyStatsDb.Open(source)) db.Exec("PRAGMA user_version = 9999");
        using var scheduler = new BackupScheduler(source, Path.Combine(_folder, "backup"), () => TimeZoneInfo.Utc, log);
        scheduler.Check(Now, 0);
        scheduler.Check(Now, BackupPlan.RetryMs);
        Assert.Single(File.ReadAllLines(log), l => l.Contains(" backup-state-failed ", StringComparison.Ordinal));
    }

    [Fact]
    public void Miroir_endommage_mis_de_cote_apres_trois_echecs_puis_refait()
    {
        string source = Path.Combine(_folder, "keystats.db"), backup = Path.Combine(_folder, "backup");
        KeyStatsDb.Open(source).Dispose();
        string mirror = BackupMirror.PathFor(source, backup);
        string log = Path.Combine(_folder, "agent.log");
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, log);
        scheduler.Check(Now, 0);
        // Le miroir, déjà reconnu, s'abîme pendant que l'agent tourne.
        byte[] garbage = Garbage(mirror);

        const long later = Now + 86_400_000;
        for (int i = 0; i < BackupScheduler.FailuresBeforeReset - 1; i++)
        {
            scheduler.Check(later, i * BackupPlan.RetryMs);
            Assert.True(File.Exists(mirror));
        }
        scheduler.Check(later, 2 * BackupPlan.RetryMs);
        Assert.False(File.Exists(mirror));
        Assert.Equal(garbage, File.ReadAllBytes(Assert.Single(SetAside(mirror))));

        // Pas d'attente d'une heure : le miroir neuf est fait à la vérification suivante.
        scheduler.Check(later, 2 * BackupPlan.RetryMs + 1);
        Assert.Equal(later, BackupMirror.LastRunMs(mirror));
        Assert.True(BackupMirror.IsMirrorOf(source, mirror));
        Assert.Contains(File.ReadAllLines(log), l => l.EndsWith(" backup-reset damaged", StringComparison.Ordinal));
    }

    [Fact]
    public void Fichier_endommage_trouve_au_depart_renomme_sans_ecriture()
    {
        string source = Source(null), backup = Path.Combine(_folder, "choisi");
        string mirror = BackupMirror.PathFor(source, backup);
        Directory.CreateDirectory(backup);
        byte[] garbage = Garbage(mirror);
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, null);

        // Le premier essai écarte le fichier, puis copie : pas d'heure perdue à lire sa date.
        scheduler.Check(Now, 0);

        Assert.Equal(garbage, File.ReadAllBytes(Assert.Single(SetAside(mirror))));
        Assert.Equal(Now, BackupMirror.LastRunMs(mirror));
    }

    [Fact]
    public void Fichier_verrouille_puis_endommage_ecarte_sans_redemarrage()
    {
        string source = Source(null), backup = Path.Combine(_folder, "choisi"), log = Path.Combine(_folder, "agent.log");
        string mirror = BackupMirror.PathFor(source, backup);
        Directory.CreateDirectory(backup);
        using (var db = KeyStatsDb.Open(mirror)) db.Exec("PRAGMA journal_mode = DELETE");
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, log);

        // Verrouillé (antivirus, synchronisation) : rien n'est lu ni écrit, deux essais, un seul refus noté.
        using (new FileStream(mirror, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            scheduler.Check(Now, 0);
            scheduler.Check(Now, BackupPlan.RetryMs);
        }
        Assert.Single(File.ReadAllLines(log), l => l.EndsWith(" backup-refused foreign", StringComparison.Ordinal));

        // Libéré mais abîmé entre-temps : quick_check est relancé, le fichier écarté, puis le miroir refait.
        byte[] garbage = Garbage(mirror);
        scheduler.Check(Now, 2 * BackupPlan.RetryMs);

        Assert.Equal(garbage, File.ReadAllBytes(Assert.Single(SetAside(mirror))));
        Assert.Equal(Now, BackupMirror.LastRunMs(mirror));
    }

    [Fact]
    public void Miroir_sain_garde_quand_les_echecs_viennent_de_la_source()
    {
        string source = Path.Combine(_folder, "keystats.db"), backup = Path.Combine(_folder, "backup");
        KeyStatsDb.Open(source).Dispose();
        string mirror = BackupMirror.PathFor(source, backup);
        BackupMirror.Run(source, mirror, 1);
        byte[] before = File.ReadAllBytes(mirror);
        File.Delete(source);
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, null);

        for (int i = 0; i < BackupScheduler.FailuresBeforeReset + 1; i++)
            scheduler.Check(1_800_000_000_000, i * BackupPlan.RetryMs);
        Assert.Equal(before, File.ReadAllBytes(mirror));
        Assert.Empty(SetAside(mirror));
    }

    [Fact]
    public void Base_etrangere_dans_le_dossier_jamais_ecrasee()
    {
        string source = Source([1, 2, 3]), other = Path.Combine(_folder, "autre", "keystats.db"), backup = Path.Combine(_folder, "choisi");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        using (var db = KeyStatsDb.Open(other)) db.SetMeta(MetaKeys.MasterPublicKey, [9, 9, 9]);
        string mirror = BackupMirror.PathFor(source, backup);
        BackupMirror.Run(other, mirror, 1);
        byte[] before = File.ReadAllBytes(mirror);
        string log = Path.Combine(_folder, "agent.log");
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, log);

        scheduler.Check(Now, 0);
        scheduler.Check(Now, BackupPlan.RetryMs);

        Assert.Equal(before, File.ReadAllBytes(mirror));
        string[] lines = File.ReadAllLines(log);
        Assert.Single(lines);
        Assert.EndsWith(" backup-refused foreign", lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Dossier_refuse_note_dans_la_base_pour_les_reglages()
    {
        string source = Source([1, 2, 3]), backup = Path.Combine(_folder, "choisi");
        string mirror = BackupMirror.PathFor(source, backup);
        Directory.CreateDirectory(backup);
        using (var db = KeyStatsDb.Open(mirror)) db.SetMeta(MetaKeys.MasterPublicKey, [9, 9, 9]);
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, null);

        scheduler.Check(Now, 0);

        using var read = KeyStatsDb.Open(source);
        Assert.Equal(new BackupFailure(Now, BackupFailure.Foreign), BackupFailure.Read(read));
    }

    [Fact]
    public void Miroir_d_une_autre_installation_tenu_a_jour_ailleurs_refuse_quand_meme()
    {
        string source = Source([1, 2, 3]), backup = Path.Combine(_folder, "choisi");
        string mirror = BackupMirror.PathFor(source, backup);
        Directory.CreateDirectory(backup);
        using (var db = KeyStatsDb.Open(mirror, wal: false))
        {
            db.SetMeta(MetaKeys.MasterPublicKey, [9, 9, 9]);
            db.SetMeta(MetaKeys.BackupMs, BitConverter.GetBytes(Now));
        }
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, null);

        scheduler.Check(Now, 0);

        using var read = KeyStatsDb.Open(source);
        Assert.Equal(new BackupFailure(Now, BackupFailure.Foreign), BackupFailure.Read(read));
    }

    [Fact]
    public void Dossier_nettoye_a_la_main_repris_sans_redemarrage()
    {
        string source = Source([1, 2, 3]), other = Path.Combine(_folder, "autre", "keystats.db"), backup = Path.Combine(_folder, "choisi");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        using (var db = KeyStatsDb.Open(other)) db.SetMeta(MetaKeys.MasterPublicKey, [9, 9, 9]);
        string mirror = BackupMirror.PathFor(source, backup);
        BackupMirror.Run(other, mirror, 1);
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, null);
        scheduler.Check(Now, 0);
        Assert.Equal(1, BackupMirror.LastRunMs(mirror));

        File.Delete(mirror);
        scheduler.Check(Now, BackupPlan.RetryMs);

        Assert.Equal(Now, BackupMirror.LastRunMs(mirror));
        Assert.True(BackupMirror.IsMirrorOf(source, mirror));
    }

    [Fact]
    public void Miroir_d_avant_la_cle_toujours_complete()
    {
        string source = Source(null), backup = Path.Combine(_folder, "choisi");
        string mirror = BackupMirror.PathFor(source, backup);
        BackupMirror.Run(source, mirror, 1);
        using (var db = KeyStatsDb.Open(source)) db.SetMeta(MetaKeys.MasterPublicKey, [1, 2, 3]);
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, null);

        scheduler.Check(Now, 0);

        Assert.Equal(Now, BackupMirror.LastRunMs(mirror));
    }

    [Fact]
    public void Source_illisible_reessayee_et_pas_refusee()
    {
        string source = Source([1, 2, 3]), backup = Path.Combine(_folder, "choisi");
        string mirror = BackupMirror.PathFor(source, backup);
        BackupMirror.Run(source, mirror, 1);
        string log = Path.Combine(_folder, "agent.log");
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, log);
        using (var live = KeyStatsDb.Open(source))
        {
            // Source d'un schéma plus récent le temps d'un essai : elle ne s'ouvre pas, le dossier n'y est pour rien.
            live.Exec("PRAGMA user_version = 9999");
            scheduler.Check(Now, 0);
            live.Exec($"PRAGMA user_version = {Schema.CurrentVersion}");
        }
        Assert.Equal(1, BackupMirror.LastRunMs(mirror));
        scheduler.Check(Now, BackupPlan.RetryMs);

        Assert.Equal(Now, BackupMirror.LastRunMs(mirror));
        Assert.DoesNotContain(File.ReadAllLines(log), l => l.Contains("backup-refused", StringComparison.Ordinal));
        Assert.Contains(File.ReadAllLines(log), l => l.Contains(" backup-failed ", StringComparison.Ordinal));
    }

    private const long Now = 1_800_000_000_000;

    private static byte[] Garbage(string path)
    {
        byte[] garbage = new byte[8192];
        new Random(1).NextBytes(garbage);
        File.WriteAllBytes(path, garbage);
        return garbage;
    }

    private string Source(byte[]? key)
    {
        string source = Path.Combine(_folder, "keystats.db");
        using var db = KeyStatsDb.Open(source);
        if (key is not null) db.SetMeta(MetaKeys.MasterPublicKey, key);
        return source;
    }

    /// <summary>Fichiers écartés à côté du miroir (<c>keystats.db.&lt;heure UTC&gt;.damaged</c>).</summary>
    private static string[] SetAside(string mirror) =>
        Directory.GetFiles(Path.GetDirectoryName(mirror)!, Path.GetFileName(mirror) + ".*" + DamagedMirror.Suffix);
}
