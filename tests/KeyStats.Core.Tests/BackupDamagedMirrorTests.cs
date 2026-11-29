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

    [Fact]
    public void Mise_de_cote_emporte_le_journal_et_remplace_l_ancienne()
    {
        File.WriteAllText(Mirror, "miroir");
        File.WriteAllText(Mirror + "-journal", "journal");
        File.WriteAllText(Mirror + ".damaged", "ancien");
        File.WriteAllText(Mirror + ".damaged-journal", "ancien journal");
        DamagedMirror.SetAside(Mirror);
        Assert.False(File.Exists(Mirror));
        Assert.False(File.Exists(Mirror + "-journal"));
        Assert.Equal("miroir", File.ReadAllText(Mirror + ".damaged"));
        Assert.Equal("journal", File.ReadAllText(Mirror + ".damaged-journal"));
    }

    [Fact]
    public void Mise_de_cote_sans_journal_retire_l_ancien_journal_ecarte()
    {
        File.WriteAllText(Mirror, "miroir");
        File.WriteAllText(Mirror + ".damaged-journal", "ancien journal");
        DamagedMirror.SetAside(Mirror);
        Assert.Equal("miroir", File.ReadAllText(Mirror + ".damaged"));
        Assert.False(File.Exists(Mirror + ".damaged-journal"));
    }
}
