using System.Diagnostics;
using KeyStats.Core.Settings;
using KeyStats.Core.Storage;
using KeyStats.Core.Web;

namespace KeyStats.Core.Tests;

/// <summary>Un dossier de sauvegarde qui mène au dossier des données par un autre chemin est refusé partout.</summary>
public sealed class BackupFolderIdentityTests : IDisposable
{
    private readonly TempDb _tmp = new();
    private readonly string _elsewhere = Directory.CreateTempSubdirectory("keystats-identity-").FullName;
    private readonly string _junction = Path.Combine(Path.GetTempPath(), "keystats-junction-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        // Sans récursion : seule la jonction est supprimée, jamais le dossier qu'elle désigne.
        if (Directory.Exists(_junction)) Directory.Delete(_junction);
        _tmp.Dispose();
        Directory.Delete(_elsewhere, recursive: true);
    }

    private string DataDir => Path.GetDirectoryName(_tmp.DbPath)!;

    private string SettingsPath => SettingsStore.PathFor(_tmp.DbPath);

    /// <summary>Jonction vers le dossier des données (permise sans droits d'administrateur, contrairement au lien symbolique).</summary>
    private string JunctionToData()
    {
        using var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{_junction}\" \"{DataDir}\"")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        })!;
        mklink.WaitForExit();
        Assert.Equal(0, mklink.ExitCode);
        Assert.True(File.Exists(Path.Combine(_junction, "keystats.db")));
        return _junction;
    }

    [Fact]
    public void Miroir_par_une_jonction_vers_les_donnees_est_la_source()
    {
        string mirror = BackupMirror.PathFor(_tmp.DbPath, JunctionToData());
        Assert.NotEqual(_tmp.DbPath, mirror, StringComparer.OrdinalIgnoreCase);
        Assert.True(BackupMirror.IsSource(_tmp.DbPath, mirror));
        long before = new FileInfo(_tmp.DbPath).Length;
        Assert.Throws<ArgumentException>(() => BackupMirror.Run(_tmp.DbPath, mirror, 1));
        Assert.Equal(before, new FileInfo(_tmp.DbPath).Length);
        // Le fichier témoin ne reste ni d'un côté ni de l'autre.
        Assert.DoesNotContain(Directory.GetFiles(DataDir), f => Path.GetFileName(f).StartsWith(".keystats-probe-", StringComparison.Ordinal));
    }

    [Fact]
    public void Autre_dossier_n_est_pas_la_source()
    {
        Assert.False(BackupMirror.IsSource(_tmp.DbPath, BackupMirror.PathFor(_tmp.DbPath, _elsewhere)));
        // Un miroir déjà là, sous le même nom, dans un vrai autre dossier.
        BackupMirror.Run(_tmp.DbPath, BackupMirror.PathFor(_tmp.DbPath, _elsewhere), 1);
        Assert.False(BackupMirror.IsSource(_tmp.DbPath, BackupMirror.PathFor(_tmp.DbPath, _elsewhere)));
        Assert.Single(Directory.GetFiles(_elsewhere));
    }

    [Fact]
    public void Tableau_de_bord_refuse_la_jonction_sans_rien_ecrire()
    {
        Assert.Equal("invalid", BackupApi.SaveFolder(_tmp.DbPath, SettingsPath, JunctionToData()));
        Assert.False(File.Exists(SettingsPath));
    }

    [Theory]
    [InlineData("data")]
    [InlineData("junction")]
    public void Agent_refuse_des_reglages_dont_le_miroir_serait_la_base(string kind)
    {
        string folder = kind == "data" ? DataDir : JunctionToData();
        SettingsStore.Save(SettingsPath, new KeyStatsSettings { ExcludedApps = ["Signal.exe"], BackupFolder = folder });
        Assert.Equal(SettingsStatus.Loaded, SettingsStore.Load(SettingsPath).Status);
        var load = SettingsStore.LoadFor(_tmp.DbPath);
        Assert.Equal(SettingsStatus.Invalid, load.Status);
        Assert.Null(load.Settings.BackupFolder);
    }

    [Fact]
    public void Agent_ne_sonde_pas_un_partage_reseau()
    {
        // Adresse de documentation (RFC 5737), jamais joignable : un sondage attendrait le délai du réseau.
        SettingsStore.Save(SettingsPath, new KeyStatsSettings { BackupFolder = @"\\192.0.2.1\partage" });
        var watch = Stopwatch.StartNew();
        var load = SettingsStore.LoadFor(_tmp.DbPath);
        watch.Stop();
        Assert.Equal(SettingsStatus.Loaded, load.Status);
        Assert.InRange(watch.ElapsedMilliseconds, 0, 2000);
    }

    [Fact]
    public void Agent_accepte_un_autre_dossier()
    {
        SettingsStore.Save(SettingsPath, new KeyStatsSettings { BackupFolder = _elsewhere });
        var load = SettingsStore.LoadFor(_tmp.DbPath);
        Assert.Equal(SettingsStatus.Loaded, load.Status);
        Assert.Equal(_elsewhere, load.Settings.BackupFolder);
        Assert.Equal(SettingsStatus.Missing, SettingsStore.LoadFor(Path.Combine(_elsewhere, "sans-reglages", "keystats.db")).Status);
    }
}
