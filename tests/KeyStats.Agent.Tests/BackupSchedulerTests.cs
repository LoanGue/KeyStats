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
    public void Miroir_endommage_mis_de_cote_apres_trois_echecs_puis_refait()
    {
        string source = Path.Combine(_folder, "keystats.db"), backup = Path.Combine(_folder, "backup");
        KeyStatsDb.Open(source).Dispose();
        string mirror = BackupMirror.PathFor(source, backup);
        Directory.CreateDirectory(backup);
        byte[] garbage = new byte[8192];
        new Random(1).NextBytes(garbage);
        File.WriteAllBytes(mirror, garbage);
        string log = Path.Combine(_folder, "agent.log");
        using var scheduler = new BackupScheduler(source, backup, () => TimeZoneInfo.Utc, log);

        const long now = 1_800_000_000_000;
        for (int i = 0; i < BackupScheduler.FailuresBeforeCheck - 1; i++)
        {
            scheduler.Check(now, i * BackupPlan.RetryMs);
            Assert.True(File.Exists(mirror));
        }
        scheduler.Check(now, 2 * BackupPlan.RetryMs);
        Assert.False(File.Exists(mirror));
        Assert.Equal(garbage, File.ReadAllBytes(mirror + DamagedMirror.Suffix));

        // Pas d'attente d'une heure : le miroir neuf est fait à la vérification suivante.
        scheduler.Check(now, 2 * BackupPlan.RetryMs + 1);
        Assert.Equal(now, BackupMirror.LastRunMs(mirror));
        Assert.True(BackupMirror.IsMirrorOf(source, mirror));
        Assert.Contains(File.ReadAllLines(log), l => l.EndsWith(" backup-reset damaged", StringComparison.Ordinal));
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

        for (int i = 0; i < BackupScheduler.FailuresBeforeCheck + 1; i++)
            scheduler.Check(1_800_000_000_000, i * BackupPlan.RetryMs);
        Assert.Equal(before, File.ReadAllBytes(mirror));
        Assert.False(File.Exists(mirror + DamagedMirror.Suffix));
    }
}
