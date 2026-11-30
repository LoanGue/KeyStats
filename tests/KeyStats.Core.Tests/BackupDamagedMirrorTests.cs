using KeyStats.Core.Storage;

namespace KeyStats.Core.Tests;

/// <summary>Un miroir que SQLite déclare endommagé est reconnu, puis écarté avec son journal.</summary>
public sealed class BackupDamagedMirrorTests : IDisposable
{
    private readonly TempDb _tmp = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("keystats-damaged-").FullName;

    public void Dispose()
    {
        _tmp.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private string Mirror => Path.Combine(_folder, "keystats.db");

    private void WriteMirror()
    {
        _tmp.Db.Exec("WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 500) INSERT INTO app (exe) SELECT 'APP' || i || '.EXE' FROM n");
        BackupMirror.Run(_tmp.DbPath, Mirror, 1);
    }

    [Fact]
    public void Miroir_sain_ou_absent_non_endommage()
    {
        Assert.False(DamagedMirror.IsDamaged(Mirror));
        WriteMirror();
        Assert.False(DamagedMirror.IsDamaged(Mirror));
    }

    [Fact]
    public void Fichier_verrouille_ou_absent_illisible_et_pas_sain()
    {
        Assert.Equal(MirrorHealth.Unreadable, DamagedMirror.Inspect(Mirror));
        WriteMirror();
        Assert.Equal(MirrorHealth.Sound, DamagedMirror.Inspect(Mirror));
        using (new FileStream(Mirror, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(MirrorHealth.Unreadable, DamagedMirror.Inspect(Mirror));
    }

    [Fact]
    public void Page_ecrasee_apres_l_en_tete_reconnue()
    {
        WriteMirror();
        byte[] bytes = File.ReadAllBytes(Mirror);
        int pageSize = (bytes[16] << 8) | bytes[17];
        Assert.True(bytes.Length > 3 * pageSize);
        // En-tête et schéma (page 1) intacts : seules les pages de données sont abîmées.
        new Random(2).NextBytes(bytes.AsSpan(pageSize));
        File.WriteAllBytes(Mirror, bytes);
        Assert.True(DamagedMirror.IsDamaged(Mirror));
    }

    [Fact]
    public void Base_en_WAL_non_endommagee_et_laissee_sans_fichiers_ajoutes()
    {
        using (var from = new FileStream(_tmp.DbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var to = File.Create(Mirror))
            from.CopyTo(to);
        Assert.False(DamagedMirror.IsDamaged(Mirror));
        Assert.Equal(["keystats.db"], Directory.GetFiles(_folder).Select(Path.GetFileName));
    }

    /// <summary>2026-11-30 17:15:00,250 UTC.</summary>
    private const long At = 1_796_058_900_250;

    [Fact]
    public void Mise_de_cote_emporte_le_journal_sous_l_heure_UTC()
    {
        File.WriteAllText(Mirror, "miroir");
        File.WriteAllText(Mirror + "-journal", "journal");
        string aside = DamagedMirror.SetAside(Mirror, At);
        Assert.Equal(Mirror + ".20261130T171500Z.damaged", aside);
        Assert.False(File.Exists(Mirror));
        Assert.False(File.Exists(Mirror + "-journal"));
        Assert.Equal("miroir", File.ReadAllText(aside));
        Assert.Equal("journal", File.ReadAllText(aside + "-journal"));
    }

    [Fact]
    public void Chaque_mise_de_cote_garde_son_propre_fichier()
    {
        File.WriteAllText(Mirror, "premier");
        File.WriteAllText(Mirror + "-journal", "journal du premier");
        string first = DamagedMirror.SetAside(Mirror, At);
        // Même seconde : un rang, sans toucher au premier ni à son journal.
        File.WriteAllText(Mirror, "deuxième");
        string second = DamagedMirror.SetAside(Mirror, At + 500);
        File.WriteAllText(Mirror, "troisième");
        string third = DamagedMirror.SetAside(Mirror, At + 86_400_000);

        Assert.Equal(Mirror + ".20261130T171500Z-2.damaged", second);
        Assert.Equal(Mirror + ".20261201T171500Z.damaged", third);
        Assert.Equal("premier", File.ReadAllText(first));
        Assert.Equal("journal du premier", File.ReadAllText(first + "-journal"));
        Assert.Equal("deuxième", File.ReadAllText(second));
        Assert.False(File.Exists(second + "-journal"));
        Assert.Equal("troisième", File.ReadAllText(third));
    }

    [Fact]
    public void Journal_ecarte_seul_garde_son_nom_libre()
    {
        // Un journal resté seul sous le nom de cette seconde (miroir non déplacé après lui) n'est pas remplacé.
        File.WriteAllText(Mirror + ".20261130T171500Z.damaged-journal", "ancien journal");
        File.WriteAllText(Mirror, "miroir");
        Assert.Equal(Mirror + ".20261130T171500Z-2.damaged", DamagedMirror.SetAside(Mirror, At));
        Assert.Equal("ancien journal", File.ReadAllText(Mirror + ".20261130T171500Z.damaged-journal"));
    }
}
