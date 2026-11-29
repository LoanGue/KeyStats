using KeyStats.Agent.Lifecycle;
using KeyStats.Agent.Tray;
using KeyStats.Core.Settings;

namespace KeyStats.Agent.Tests;

public class TrayMenuItemsTests
{
    [Fact]
    public void Statistiques_et_compteur_en_tete()
    {
        var items = TrayMenu.Items(snoozed: false, counterOn: true);
        Assert.Equal(TrayCommand.OpenStats, items[0].Command);
        Assert.Equal("Ouvrir les statistiques", items[0].Text);
        Assert.Equal(TrayCommand.ToggleCounter, items[1].Command);
        Assert.True(items[1].Checked);
        Assert.Equal(TrayCommand.Quit, items[^1].Command);
    }

    [Fact]
    public void Compteur_decoche_et_reprise_grisee_hors_pause()
    {
        var items = TrayMenu.Items(snoozed: false, counterOn: false);
        Assert.False(items.Single(i => i.Command == TrayCommand.ToggleCounter).Checked);
        Assert.False(items.Single(i => i.Command == TrayCommand.ResumeNow).Enabled);
        Assert.True(TrayMenu.Items(snoozed: true, counterOn: false).Single(i => i.Command == TrayCommand.ResumeNow).Enabled);
    }
}

public sealed class TrayEntriesFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("keystats-tray-").FullName;

    private string DbPath => Path.Combine(_folder, "keystats.db");
    private string LogPath => Path.Combine(_folder, "agent.log");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Choix_du_compteur_enregistre_sans_toucher_au_reste()
    {
        var settings = KeyStatsSettings.Default;
        settings.LiveCounter.Opacity = 60;
        SettingsStore.Save(SettingsStore.PathFor(DbPath), settings);
        Assert.True(CounterSetting.Store(DbPath, enabled: false));
        var load = SettingsStore.Load(SettingsStore.PathFor(DbPath));
        Assert.False(load.Settings.LiveCounter.Enabled);
        Assert.Equal(60, load.Settings.LiveCounter.Opacity);
    }

    [Fact]
    public async Task Choix_relu_apres_l_ecriture_du_tableau_de_bord()
    {
        string path = SettingsStore.PathFor(DbPath);
        File.WriteAllText(path, "{}");
        // Le tableau de bord tient le verrou, écrit sa liste puis le rend.
        var held = new FileStream(path + ".lock", FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        var dashboard = Task.Run(async () =>
        {
            await Task.Delay(150);
            File.WriteAllText(path, """{ "excludedApps": ["Signal.exe"] }""");
            held.Dispose();
        }, TestContext.Current.CancellationToken);
        Assert.True(CounterSetting.Store(DbPath, enabled: false));
        await dashboard;
        var load = SettingsStore.Load(path);
        Assert.False(load.Settings.LiveCounter.Enabled);
        Assert.Equal(["Signal.exe"], load.Settings.ExcludedApps!);
    }

    [Fact]
    public void Verrou_tenu_par_le_tableau_de_bord_choix_non_enregistre_et_note()
    {
        string path = SettingsStore.PathFor(DbPath);
        File.WriteAllText(path, "{}");
        using (new FileStream(path + ".lock", FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            Assert.False(CounterSetting.Store(DbPath, enabled: false));
        Assert.Equal("{}", File.ReadAllText(path));
        Assert.Contains(" settings-save-failed ", File.ReadAllText(LogPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Fichier_refuse_pas_ecrase()
    {
        string path = SettingsStore.PathFor(DbPath);
        File.WriteAllText(path, "{ cassé");
        Assert.False(CounterSetting.Store(DbPath, enabled: false));
        Assert.Equal("{ cassé", File.ReadAllText(path));
    }

    [Fact]
    public void Tableau_de_bord_absent_note_sans_chemin()
    {
        Assert.False(DashboardLauncher.Open(Path.Combine(_folder, "KeyStats.exe"), DbPath, LogPath));
        string log = File.ReadAllText(LogPath);
        Assert.EndsWith(" dashboard-missing open\n", log, StringComparison.Ordinal);
        Assert.DoesNotContain(_folder, log, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Meme_executable_compare_sans_casse()
    {
        string exe = Path.Combine(_folder, "KeyStats.exe");
        Assert.True(DashboardLauncher.IsSameExe(exe.ToUpperInvariant(), exe));
        Assert.False(DashboardLauncher.IsSameExe(Path.Combine(_folder, "autre", "KeyStats.exe"), exe));
        Assert.False(DashboardLauncher.IsSameExe(null, exe));
    }
}
