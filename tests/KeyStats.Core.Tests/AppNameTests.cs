using KeyStats.Core.Analysis;
using KeyStats.Core.Focus;
using KeyStats.Core.Recording;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Tests;

public sealed class AppNameTests
{
    private static object? Name(KeyStatsDb db, int app) => db.Scalar($"SELECT name FROM app WHERE id = {app}") is var v && v is DBNull ? null : v;

    [Fact]
    public void Nom_de_produit_ecrit_une_fois_par_ouverture_et_remplace_a_la_suivante()
    {
        using var tmp = new TempDb();
        int app = tmp.Db.GetOrAddApp("Code.exe");
        Assert.Null(Name(tmp.Db, app));

        Assert.Equal(app, tmp.Db.GetOrAddApp("code.exe", "Visual Studio Code"));
        Assert.Equal("Visual Studio Code", Name(tmp.Db, app));
        tmp.Db.GetOrAddApp("code.exe", "Autre");
        tmp.Db.GetOrAddApp("code.exe");
        Assert.Equal("Visual Studio Code", Name(tmp.Db, app));

        Assert.Equal(app, tmp.Reopen().GetOrAddApp("code.exe", "Code"));
        Assert.Equal("Code", Name(tmp.Db, app));
        Assert.Equal("code.exe", tmp.Db.GetApps()[app]);
    }

    [Fact]
    public void Nom_ecrit_dans_une_transaction_annulee_reecrit_au_passage_suivant()
    {
        using var tmp = new TempDb();
        int app = tmp.Db.GetOrAddApp("code.exe");
        using (tmp.Db.BeginTransaction()) tmp.Db.GetOrAddApp("code.exe", "Visual Studio Code");
        Assert.Null(Name(tmp.Db, app));

        tmp.Db.GetOrAddApp("code.exe", "Visual Studio Code");
        Assert.Equal("Visual Studio Code", Name(tmp.Db, app));
    }

    [Fact]
    public void Migration_5_ajoute_le_nom_vide_aux_applis_connues()
    {
        using var tmp = new TempDb();
        string path = Path.Combine(Path.GetDirectoryName(tmp.DbPath)!, "v4.db");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = string.Concat(Schema.Migrations[..4]) + "INSERT INTO app(exe) VALUES ('winword.exe'); PRAGMA user_version = 4;";
            cmd.ExecuteNonQuery();
        }

        using var db = KeyStatsDb.Open(path);
        Assert.Equal(Schema.CurrentVersion, db.UserVersion);
        Assert.Equal(1L, db.Scalar("SELECT COUNT(*) FROM app WHERE exe = 'winword.exe' AND name IS NULL"));
    }

    [Fact]
    public void Le_changement_de_fenetre_porte_le_nom_jusqu_a_la_base()
    {
        using var tmp = new TempDb();
        var tracker = new FocusTracker(ExclusionList.Default);
        var change = tracker.Observe(new ForegroundWindow(1_000, 7, 42, "WINWORD.EXE", "Rapport", false, "Microsoft Word"))!;
        Assert.Equal("Microsoft Word", change.Product);

        var rec = new Recorder(tmp.Db, null, new LocalDayClock(TimeZoneInfo.Utc), 1_000);
        rec.OnFocus(change);
        Assert.Equal("Microsoft Word", tmp.Db.Scalar("SELECT name FROM app WHERE exe = 'winword.exe'"));
    }
}
