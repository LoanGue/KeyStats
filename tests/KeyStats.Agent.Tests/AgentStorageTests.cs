using KeyStats.Agent.Recording;
using KeyStats.Core.Crypto;
using KeyStats.Core.Storage;

namespace KeyStats.Agent.Tests;

public sealed class AgentStorageTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("keystats-storage-").FullName;

    private string DbPath => Path.Combine(_folder, "keystats.db");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Base_en_faute_fermee_avant_la_reouverture_qui_doit_ecrire()
    {
        using (var master = MasterKey.Generate())
        using (var db = KeyStatsDb.Open(DbPath))
            db.SetMeta(MetaKeys.MasterPublicKey, master.PublicKey);
        var faulted = AgentStorage.Open(DbPath);
        // Clé des titres devenue illisible : la réouverture en écrit une neuve.
        using (var db = KeyStatsDb.Open(DbPath))
            db.SetMeta(MetaKeys.TitleKey, [1, 2, 3]);
        // Transaction restée ouverte, comme après une annulation ratée : le verrou d'écriture est gardé.
        _ = faulted.Db.BeginTransaction();

        using var reopened = AgentStorage.Reopen(faulted, DbPath);

        Assert.True(reopened.TitleKeyReplaced);
        Assert.NotNull(reopened.Archive);
        reopened.Db.SetMeta("essai", [1]);
        // Déjà fermée : l'arrêt de l'agent peut la libérer une seconde fois.
        faulted.Dispose();
    }

    [Fact]
    public void Reouverture_ratee_l_ancienne_base_reste_fermee()
    {
        var faulted = AgentStorage.Open(DbPath);
        // Le dossier de la base est un fichier : l'ouverture ne peut pas se faire.
        string notAFolder = Path.Combine(_folder, "occupé");
        File.WriteAllText(notAFolder, "");

        Assert.ThrowsAny<IOException>(() => AgentStorage.Reopen(faulted, Path.Combine(notAFolder, "keystats.db")));
        Assert.ThrowsAny<InvalidOperationException>(() => faulted.Db.GetMeta("essai"));
        faulted.Dispose();
    }
}
