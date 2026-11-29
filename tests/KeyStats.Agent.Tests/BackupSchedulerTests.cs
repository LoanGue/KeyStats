using KeyStats.Agent.Recording;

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
}
