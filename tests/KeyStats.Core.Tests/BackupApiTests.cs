using System.Text;
using System.Text.Json;
using KeyStats.Core.Settings;
using KeyStats.Core.Storage;
using KeyStats.Core.Web;
using Microsoft.Data.Sqlite;

namespace KeyStats.Core.Tests;

public sealed class BackupApiTests : IDisposable
{
    private readonly TempDb _tmp = new();
    private readonly string _elsewhere = Directory.CreateTempSubdirectory("keystats-backup-api-").FullName;
    private readonly FakePicker _picker = new();
    private readonly FakeAgent _agent = new();
    private readonly WebRouter _router = new(Path.GetTempPath());

    public BackupApiTests() => BackupApi.Register(_router, _tmp.DbPath, _picker, _agent, () => 42_000);

    public void Dispose()
    {
        _tmp.Dispose();
        Directory.Delete(_elsewhere, recursive: true);
    }

    private string DataDir => Path.GetDirectoryName(_tmp.DbPath)!;

    private sealed class FakePicker : IFolderPicker
    {
        public string? Answer;
        public string? Initial;

        public Task<string?> PickAsync(string initialFolder, string title)
        {
            Initial = initialFolder;
            return Task.FromResult(Answer);
        }
    }

    private sealed class FakeAgent : IAgentControl
    {
        public int Reloads;

        public Task<bool> ReloadAsync()
        {
            Reloads++;
            return Task.FromResult(true);
        }

        public Task<AgentRestart> RestartAsync() => Task.FromResult(AgentRestart.NotStopped);
    }

    private async Task<JsonElement> Post(string path)
    {
        var response = await _router.HandleAsync("POST", WebRouter.Origin + path, "{}"u8.ToArray());
        Assert.Equal(200, response.Status);
        return JsonDocument.Parse(response.Body).RootElement;
    }

    private async Task<JsonElement> Get()
    {
        var response = await _router.HandleAsync("GET", WebRouter.Origin + BackupApi.Path, []);
        return JsonDocument.Parse(response.Body).RootElement;
    }

    [Fact]
    public async Task Dossier_par_defaut_a_cote_de_la_base_sans_sauvegarde()
    {
        var view = await Get();
        Assert.Equal(Path.Combine(DataDir, "backup"), view.GetProperty("folder").GetString());
        Assert.False(view.GetProperty("custom").GetBoolean());
        Assert.Equal(JsonValueKind.Null, view.GetProperty("lastMs").ValueKind);
    }

    [Fact]
    public async Task Echec_de_l_agent_montre_jusqu_a_une_sauvegarde_plus_recente()
    {
        BackupFailure.Write(_tmp.Db, new BackupFailure(41_000, "access"));
        var view = await Get();
        Assert.Equal(41_000, view.GetProperty("failedMs").GetInt64());
        Assert.Equal("access", view.GetProperty("failureCode").GetString());

        var after = (await Post(BackupApi.RunPath)).GetProperty("backup");
        Assert.Equal(JsonValueKind.Null, after.GetProperty("failedMs").ValueKind);
        Assert.Equal(JsonValueKind.Null, after.GetProperty("failureCode").ValueKind);
    }

    [Fact]
    public async Task Date_d_une_autre_base_du_dossier_jamais_montree_et_son_refus_reste_visible()
    {
        _tmp.Db.SetMeta(MetaKeys.MasterPublicKey, [1, 2, 3]);
        string mirror = Path.Combine(DataDir, "backup", "keystats.db");
        Directory.CreateDirectory(Path.GetDirectoryName(mirror)!);
        using (var other = KeyStatsDb.Open(mirror, wal: false))
        {
            other.SetMeta(MetaKeys.MasterPublicKey, [9, 9, 9]);
            other.SetMeta(MetaKeys.BackupMs, BitConverter.GetBytes(41_500L));
        }
        BackupFailure.Write(_tmp.Db, new BackupFailure(41_000, BackupFailure.Foreign));

        var view = await Get();
        Assert.Equal(JsonValueKind.Null, view.GetProperty("lastMs").ValueKind);
        Assert.Equal("foreign", view.GetProperty("failureCode").GetString());
    }

    [Theory]
    [InlineData(new byte[] { 1, 2, 3 })]
    [InlineData(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, (byte)'C', (byte)':' })]
    public void Valeur_d_echec_hors_format_ignoree(byte[] value) => Assert.Null(BackupFailure.Decode(value));

    [Fact]
    public void Echec_relu_tel_qu_ecrit()
    {
        var failure = new BackupFailure(1_800_000_000_000, "missing");
        Assert.Equal(failure, BackupFailure.Decode(failure.Encode()));
        Assert.Equal("access", BackupFailure.CodeOf(new UnauthorizedAccessException()));
        Assert.Equal("missing", BackupFailure.CodeOf(new DirectoryNotFoundException()));
        Assert.Equal("io", BackupFailure.CodeOf(new IOException()));
        Assert.Equal("sqlite", BackupFailure.CodeOf(new SqliteException("busy", 5)));
        Assert.Equal("other", BackupFailure.CodeOf(new InvalidOperationException()));
    }

    [Fact]
    public async Task Sauvegarder_maintenant_cree_le_miroir_et_donne_sa_date()
    {
        var result = await Post(BackupApi.RunPath);
        Assert.Equal("done", result.GetProperty("outcome").GetString());
        Assert.Equal(42_000, result.GetProperty("backup").GetProperty("lastMs").GetInt64());
        Assert.True(File.Exists(Path.Combine(DataDir, "backup", "keystats.db")));
    }

    [Fact]
    public async Task Dossier_choisi_est_enregistre_et_l_agent_relit_ses_reglages()
    {
        _picker.Answer = _elsewhere;
        var result = await Post(BackupApi.FolderPath);
        Assert.Equal("saved", result.GetProperty("outcome").GetString());
        Assert.True(result.GetProperty("agentApplied").GetBoolean());
        Assert.Equal(Path.Combine(DataDir, "backup"), _picker.Initial);
        Assert.Equal(_elsewhere, result.GetProperty("backup").GetProperty("folder").GetString());
        Assert.True(result.GetProperty("backup").GetProperty("custom").GetBoolean());
        Assert.Equal(_elsewhere, SettingsStore.Load(SettingsStore.PathFor(_tmp.DbPath)).Settings.BackupFolder);
        Assert.Equal(1, _agent.Reloads);

        Assert.Equal("done", (await Post(BackupApi.RunPath)).GetProperty("outcome").GetString());
        Assert.True(File.Exists(Path.Combine(_elsewhere, "keystats.db")));
    }

    [Fact]
    public async Task Fenetre_fermee_sans_choix_ne_change_rien()
    {
        var result = await Post(BackupApi.FolderPath);
        Assert.Equal("cancelled", result.GetProperty("outcome").GetString());
        Assert.False(File.Exists(SettingsStore.PathFor(_tmp.DbPath)));
        Assert.Equal(0, _agent.Reloads);
    }

    [Theory]
    [InlineData("data")]
    [InlineData("missing")]
    [InlineData("relative")]
    public void Dossier_refuse_sans_rien_ecrire(string kind)
    {
        string folder = kind switch
        {
            // Le miroir y aurait le nom de la base elle-même.
            "data" => DataDir,
            "missing" => Path.Combine(_elsewhere, "absent"),
            _ => "backup",
        };
        string settings = SettingsStore.PathFor(_tmp.DbPath);
        Assert.Equal("invalid", BackupApi.SaveFolder(_tmp.DbPath, settings, folder));
        Assert.False(File.Exists(settings));
    }

    [Fact]
    public void Reglages_illisibles_laisses_tels_quels()
    {
        string settings = SettingsStore.PathFor(_tmp.DbPath);
        File.WriteAllText(settings, "{ pas du json");
        Assert.Equal("unreadable", BackupApi.SaveFolder(_tmp.DbPath, settings, _elsewhere));
        Assert.Equal("{ pas du json", File.ReadAllText(settings, Encoding.UTF8));
    }

    [Fact]
    public async Task Sauvegarde_impossible_repond_failed_sans_citer_l_erreur()
    {
        // Un fichier à la place du dossier backup : la création du dossier du miroir échoue.
        File.WriteAllText(Path.Combine(DataDir, "backup"), "");
        var result = await Post(BackupApi.RunPath);
        Assert.Equal("failed", result.GetProperty("outcome").GetString());
        Assert.Equal(["outcome", "agentApplied", "backup"], result.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["folder", "custom", "lastMs", "failedMs", "failureCode"], result.GetProperty("backup").EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task Sauvegarde_appelle_beforeRun_avant_la_copie()
    {
        int calls = 0;
        bool mirrorBefore = true;
        string mirror = BackupMirror.PathFor(_tmp.DbPath, null);
        var router = new WebRouter(Path.GetTempPath());
        BackupApi.Register(router, _tmp.DbPath, _picker, _agent, () => 42_000, () =>
        {
            calls++;
            mirrorBefore = File.Exists(mirror);
        });
        var response = await router.HandleAsync("POST", WebRouter.Origin + BackupApi.RunPath, "{}"u8.ToArray());
        Assert.Equal("done", JsonDocument.Parse(response.Body).RootElement.GetProperty("outcome").GetString());
        Assert.Equal(1, calls);
        Assert.False(mirrorBefore);
        Assert.True(File.Exists(mirror));
    }

    [Fact]
    public async Task Second_clic_pendant_une_sauvegarde_repond_busy()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var router = new WebRouter(Path.GetTempPath());
        // L'heure est lue pendant la copie : la retenir garde la première sauvegarde en cours.
        BackupApi.Register(router, _tmp.DbPath, _picker, _agent, () =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(30));
            return 42_000;
        });
        var first = router.HandleAsync("POST", WebRouter.Origin + BackupApi.RunPath, "{}"u8.ToArray());
        Assert.True(entered.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        var second = await router.HandleAsync("POST", WebRouter.Origin + BackupApi.RunPath, "{}"u8.ToArray());
        Assert.Equal("busy", JsonDocument.Parse(second.Body).RootElement.GetProperty("outcome").GetString());
        // Un autre routeur a son propre verrou : il sauvegarde pendant que la première copie est retenue.
        Assert.Equal("done", (await Post(BackupApi.RunPath)).GetProperty("outcome").GetString());
        release.Set();
        Assert.Equal("done", JsonDocument.Parse((await first).Body).RootElement.GetProperty("outcome").GetString());
    }

    [Fact]
    public void Reglages_impossibles_a_ecrire_repondent_failed()
    {
        string settings = SettingsStore.PathFor(_tmp.DbPath);
        // Un dossier à la place du fichier temporaire : l'écriture échoue.
        Directory.CreateDirectory(settings + ".tmp");
        Assert.Equal("failed", BackupApi.SaveFolder(_tmp.DbPath, settings, _elsewhere));
        Assert.False(File.Exists(settings));
    }

    [Fact]
    public void Dossier_enregistre_garde_le_choix_fait_entre_temps_dans_le_menu()
    {
        string settings = SettingsStore.PathFor(_tmp.DbPath);
        File.WriteAllText(settings, "{}");
        // L'agent tient le verrou, écrit son choix puis le rend. Sur son propre thread : SaveFolder n'attend le verrou
        // qu'une seconde, et une tâche du pool peut démarrer plus tard quand la suite complète l'occupe (#643).
        var held = new FileStream(settings + ".lock", FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        Exception? agentError = null;
        var agent = new Thread(() =>
        {
            try
            {
                Thread.Sleep(150);
                File.WriteAllText(settings, """{ "liveCounter": { "enabled": false } }""");
            }
            catch (Exception e)
            {
                agentError = e; // relevée après Join : une exception sur ce thread arrêterait l'hôte des tests
            }
            finally
            {
                held.Dispose();
            }
        });
        agent.Start();
        string result = BackupApi.SaveFolder(_tmp.DbPath, settings, _elsewhere);
        agent.Join();
        Assert.Null(agentError);
        Assert.Equal("saved", result);
        var load = SettingsStore.Load(settings);
        Assert.False(load.Settings.LiveCounter.Enabled);
        Assert.Equal(_elsewhere, load.Settings.BackupFolder);
    }

    [Fact]
    public void Dossier_qui_tient_deja_le_miroir_de_cette_base_est_accepte()
    {
        _tmp.Db.SetMeta(MetaKeys.MasterPublicKey, [1, 2, 3]);
        BackupMirror.Run(_tmp.DbPath, Path.Combine(_elsewhere, "keystats.db"), 42_000);
        Assert.Equal("saved", BackupApi.SaveFolder(_tmp.DbPath, SettingsStore.PathFor(_tmp.DbPath), _elsewhere));
    }

    [Theory]
    [InlineData("live")]
    [InlineData("otherMirror")]
    [InlineData("notSqlite")]
    public void Dossier_qui_tient_une_autre_base_est_refuse_sans_rien_ecrire(string kind)
    {
        _tmp.Db.SetMeta(MetaKeys.MasterPublicKey, [1, 2, 3]);
        string target = Path.Combine(_elsewhere, "keystats.db");
        if (kind == "notSqlite") File.WriteAllText(target, "pas une base");
        else if (kind == "live")
        {
            // La base d'un autre profil, avec sa propre clé publique.
            using var live = KeyStatsDb.Open(target);
            live.SetMeta(MetaKeys.MasterPublicKey, [9, 9, 9]);
        }
        else
        {
            using var other = new TempDb();
            other.Db.SetMeta(MetaKeys.MasterPublicKey, [9, 9, 9]);
            BackupMirror.Run(other.DbPath, target, 42_000);
        }
        byte[] before = File.ReadAllBytes(target);
        string settings = SettingsStore.PathFor(_tmp.DbPath);
        Assert.Equal("foreign", BackupApi.SaveFolder(_tmp.DbPath, settings, _elsewhere));
        Assert.False(File.Exists(settings));
        Assert.Equal(before, File.ReadAllBytes(target));
        // Lue en lecture seule : ni journal ni mémoire partagée créés à côté d'une base en WAL.
        Assert.Equal([target], Directory.GetFiles(_elsewhere));
    }

    [Fact]
    public void Source_illisible_repond_unchecked_et_pas_foreign()
    {
        string target = Path.Combine(_elsewhere, "keystats.db");
        BackupMirror.Run(_tmp.DbPath, target, 42_000);
        byte[] before = File.ReadAllBytes(target);
        // Source d'un schéma plus récent : elle ne s'ouvre pas, le miroir n'y est pour rien.
        _tmp.Db.Exec("PRAGMA user_version = 9999");
        string settings = SettingsStore.PathFor(_tmp.DbPath);

        Assert.Equal("unchecked", BackupApi.SaveFolder(_tmp.DbPath, settings, _elsewhere));
        Assert.False(File.Exists(settings));
        Assert.Equal(before, File.ReadAllBytes(target));
        Assert.Throws<InvalidOperationException>(() => BackupMirror.IsMirrorOf(_tmp.DbPath, target));
    }

    [Fact]
    public void Base_sans_cle_accepte_seulement_un_miroir_sans_cle()
    {
        string target = Path.Combine(_elsewhere, "keystats.db");
        Assert.True(BackupMirror.IsMirrorOf(_tmp.DbPath, target));
        BackupMirror.Run(_tmp.DbPath, target, 42_000);
        Assert.True(BackupMirror.IsMirrorOf(_tmp.DbPath, target));
        using (var keyed = KeyStatsDb.Open(target, wal: false)) keyed.SetMeta(MetaKeys.MasterPublicKey, [7]);
        Assert.False(BackupMirror.IsMirrorOf(_tmp.DbPath, target));
    }
}
