using System.Text;
using KeyStats.Core.Crypto;
using KeyStats.Core.Storage;
using KeyStats.Core.Web;

namespace KeyStats.Core.Tests;

public sealed class KeyChangeTests : IDisposable
{
    private const string Phrase = "cheval agrafe batterie";
    private const string NewPhrase = "lampe girafe parapluie";
    private const int Iterations = 100_000; // minimum accepté par KeyWrap
    private static readonly byte[] Signature = [.. Enumerable.Range(0, 256).Select(i => (byte)(i * 3))];
    private static readonly byte[] OtherSignature = [.. Enumerable.Range(0, 256).Select(i => (byte)(i * 7 + 1))];

    private readonly TempDb _temp = new();
    private readonly KeySession _session = new();
    private readonly WebRouter _router = new(Path.GetTempPath());
    private readonly FakeHello _hello = new(Signature);
    private byte[] _publicKey = [];

    public KeyChangeTests() =>
        KeyChangeApi.Register(_router, _temp.Db, _session, _hello, _hello, () => 9, Iterations);

    /// <summary>Hello simulé : la signature donnée, pour toute clé et tout défi ; null comme une annulation.</summary>
    private sealed class FakeHello(byte[]? signature) : IHelloEnroller, IHelloSigner
    {
        public byte[]? Signature { get; set; } = signature;
        public List<string> Created { get; } = [];
        public Action? DuringPrompt { get; set; }
        public bool Available { get; set; } = true;

        public Task<bool> IsAvailableAsync() => Task.FromResult(Available);

        public Task<byte[]?> CreateAndSignAsync(string credentialId, byte[] challenge)
        {
            Created.Add(credentialId);
            DuringPrompt?.Invoke();
            return Task.FromResult(Signature?.ToArray());
        }

        public Task<byte[]?> SignAsync(string credentialId, byte[] challenge) => Task.FromResult(Signature?.ToArray());

        /// <summary>Clés supprimées, avec la clé Hello enregistrée dans la base au moment de la suppression.</summary>
        public List<(string Deleted, string? Stored)> Deleted { get; } = [];
        public Func<string?>? StoredId { get; set; }

        public Task DeleteAsync(string credentialId)
        {
            Deleted.Add((credentialId, StoredId?.Invoke()));
            return Task.CompletedTask;
        }
    }

    private void SetUp(bool withHello)
    {
        var hello = withHello ? new HelloEnrollment("KeyStats-old", KeyWrap.NewHelloChallenge(), Signature.ToArray()) : null;
        using var key = KeySetup.TryWrite(_temp.Db, Phrase, hello, 1, Iterations)!;
        _publicKey = key.PublicKey;
    }

    [Fact]
    public void Nouvelle_phrase_remplace_l_ancienne_sans_changer_la_cle()
    {
        SetUp(withHello: true);
        Assert.Throws<InvalidOperationException>(() => KeyRewrap.SetPassphrase(_temp.Db, _session, NewPhrase, 2, Iterations));
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        Assert.Throws<ArgumentException>(() => KeyRewrap.SetPassphrase(_temp.Db, _session, "trop court", 2, Iterations));

        KeyRewrap.SetPassphrase(_temp.Db, _session, NewPhrase, 2, Iterations);
        Assert.Equal([KeyStoreKind.WindowsHello, KeyStoreKind.Passphrase], _temp.Db.GetKeyStore().Select(e => e.Kind));
        Assert.Equal(_publicKey, _temp.Db.GetMeta(MetaKeys.MasterPublicKey));
        using var other = new KeySession();
        Assert.False(other.TryUnlockWithPassphrase(_temp.Db, Phrase));
        Assert.True(other.TryUnlockWithPassphrase(_temp.Db, NewPhrase));
        Assert.Equal(_publicKey, other.Use(k => k.PublicKey));
    }

    [Theory]
    [InlineData(KeyStoreKind.Passphrase)]
    [InlineData(KeyStoreKind.WindowsHello)]
    public void Ancienne_enveloppe_effacee_du_fichier(KeyStoreKind kind)
    {
        SetUp(withHello: true);
        var old = Assert.Single(_temp.Db.GetKeyStore(), e => e.Kind == kind);
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));

        Rewrap(kind);

        // Base ouverte (l'agent la garde ouverte) : ni le fichier ni son journal WAL ne gardent l'ancienne enveloppe.
        Assert.False(Contains(ReadFilesOpen(), old.Wrapped));
        Assert.False(Contains(_temp.ReadAllBytesClosed(), old.Wrapped));
        Assert.True(new KeySession().TryUnlockWithPassphrase(_temp.Db, kind == KeyStoreKind.Passphrase ? NewPhrase : Phrase));
    }

    [Fact]
    public void Lecture_de_l_agent_retarde_seulement_l_effacement_du_journal()
    {
        SetUp(withHello: true);
        var old = Assert.Single(_temp.Db.GetKeyStore(), e => e.Kind == KeyStoreKind.Passphrase);
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        _temp.Db.Exec("PRAGMA busy_timeout = 100");

        using (var agent = KeyStatsDb.Open(_temp.DbPath))
        {
            agent.Exec("BEGIN");
            Assert.Equal(2L, agent.Scalar("SELECT count(*) FROM key_store"));
            Rewrap(KeyStoreKind.Passphrase);
            Assert.False(_temp.Db.TruncateWal());
            using var other = new KeySession();
            Assert.False(other.TryUnlockWithPassphrase(_temp.Db, Phrase));
            Assert.True(other.TryUnlockWithPassphrase(_temp.Db, NewPhrase));
            agent.Exec("COMMIT");
        }
        Assert.True(_temp.Db.TruncateWal());
        Assert.False(Contains(ReadFilesOpen(), old.Wrapped));
    }

    [Fact]
    public void Journal_refuse_retente_a_la_fermeture_du_tableau_de_bord()
    {
        SetUp(withHello: false);
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        _temp.Db.Exec("PRAGMA busy_timeout = 100");
        string wal = _temp.DbPath + "-wal";

        using var agent = KeyStatsDb.Open(_temp.DbPath);
        agent.Exec("BEGIN");
        Assert.Equal(1L, agent.Scalar("SELECT count(*) FROM key_store"));
        Rewrap(KeyStoreKind.Passphrase);
        Assert.True(_temp.Db.WalTruncatePending);
        Assert.Equal(1, _temp.Db.WalTruncateRefusals);
        agent.Exec("COMMIT");

        // L'agent garde la base ouverte : seul le tableau de bord peut vider le journal en fermant la sienne.
        Assert.NotEqual(0, new FileInfo(wal).Length);
        KeyStatsDb dashboard = _temp.Db;
        _temp.Reopen();
        Assert.Equal(0, new FileInfo(wal).Length);
        dashboard.Dispose(); // second Dispose : sans effet, sans exception
    }

    [Fact]
    public async Task Journal_refuse_retente_au_verrouillage_du_tableau_de_bord()
    {
        SetUp(withHello: false);
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        _temp.Db.Exec("PRAGMA busy_timeout = 100");
        string wal = _temp.DbPath + "-wal";
        var router = new WebRouter(Path.GetTempPath());
        KeyApi.Register(router, _temp.Db, _session, _hello);
        string lockUrl = WebRouter.Origin + KeyApi.Path + "/lock";

        using var agent = KeyStatsDb.Open(_temp.DbPath);
        agent.Exec("BEGIN");
        Assert.Equal(1L, agent.Scalar("SELECT count(*) FROM key_store"));
        Rewrap(KeyStoreKind.Passphrase);
        // L'agent lit encore : le verrouillage retente, essuie un second refus et le compte.
        Assert.Equal(200, (await router.HandleAsync("POST", lockUrl, [])).Status);
        Assert.True(_temp.Db.WalTruncatePending);
        Assert.Equal(2, _temp.Db.WalTruncateRefusals);
        agent.Exec("COMMIT");

        // L'agent garde la base ouverte, le tableau de bord aussi : le verrouillage suivant vide le journal.
        Assert.Equal(200, (await router.HandleAsync("POST", lockUrl, [])).Status);
        Assert.False(_temp.Db.WalTruncatePending);
        Assert.Equal(0, new FileInfo(wal).Length);
        Assert.Equal(2, _temp.Db.WalTruncateRefusals);
        Assert.True(_temp.Db.RetryWalTruncate()); // plus rien en attente : sans effet
    }

    [Fact]
    public void Journal_vide_du_premier_coup_ne_laisse_rien_en_attente()
    {
        SetUp(withHello: false);
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        Rewrap(KeyStoreKind.Passphrase);
        Assert.False(_temp.Db.WalTruncatePending);
        Assert.Equal(0, _temp.Db.WalTruncateRefusals);
    }

    private void Rewrap(KeyStoreKind kind)
    {
        if (kind == KeyStoreKind.Passphrase) KeyRewrap.SetPassphrase(_temp.Db, _session, NewPhrase, 2, Iterations);
        else KeyRewrap.SetHello(_temp.Db, _session, new HelloEnrollment("KeyStats-new", KeyWrap.NewHelloChallenge(), OtherSignature.ToArray()), 2);
    }

    private byte[] ReadFilesOpen()
    {
        var bytes = new List<byte>();
        foreach (string f in Directory.GetFiles(Path.GetDirectoryName(_temp.DbPath)!))
        {
            using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[s.Length];
            s.ReadExactly(buffer);
            bytes.AddRange(buffer);
        }
        return [.. bytes];
    }

    private static bool Contains(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle) >= 0;

    [Fact]
    public async Task Nouvelle_cle_hello_remplace_l_ancienne()
    {
        SetUp(withHello: true);
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        KeyRewrap.SetHello(_temp.Db, _session, new HelloEnrollment("KeyStats-new", KeyWrap.NewHelloChallenge(), OtherSignature.ToArray()), 2);

        var hello = Assert.Single(_temp.Db.GetKeyStore(), e => e.Kind == KeyStoreKind.WindowsHello);
        Assert.Equal("KeyStats-new", hello.CredentialId);
        using var other = new KeySession();
        Assert.False(await other.TryUnlockWithHelloAsync(_temp.Db, new FakeHello(Signature)));
        Assert.True(await other.TryUnlockWithHelloAsync(_temp.Db, new FakeHello(OtherSignature)));
    }

    [Fact]
    public async Task Route_de_la_phrase()
    {
        string url = WebRouter.Origin + KeyChangeApi.PassphrasePath;
        Assert.Equal("setup", Outcome(await Post(url, Change("passphrase", Phrase, NewPhrase))));
        SetUp(withHello: true);

        Assert.Equal(400, (await Post(url, "{")).Status);
        Assert.Equal(400, (await Post(url, """{"method":"passphrase","newPassphrase":"lampe girafe parapluie"}""")).Status);
        Assert.Equal(400, (await Post(url, """{"method":"autre","newPassphrase":"lampe girafe parapluie"}""")).Status);
        Assert.Equal("phrase", Outcome(await Post(url, Change("passphrase", Phrase, "court"))));
        Assert.Equal("proof", Outcome(await Post(url, Change("passphrase", "mauvaise phrase longue", NewPhrase))));
        _hello.Signature = null;
        Assert.Equal("proof", Outcome(await Post(url, Change("hello", null, NewPhrase))));
        Assert.False(_session.IsUnlocked);
        Assert.True(new KeySession().TryUnlockWithPassphrase(_temp.Db, Phrase));

        var done = Body(await Post(url, Change("passphrase", Phrase, NewPhrase)));
        Assert.Equal("""{"outcome":"done","key":{"setup":true,"unlocked":true,"hello":true,"passphrase":true}}""", done);
        Assert.DoesNotContain("girafe", done, StringComparison.Ordinal);
        _hello.Signature = Signature;
        Assert.Equal("done", Outcome(await Post(url, Change("hello", null, "encore une autre phrase"))));
        using var other = new KeySession();
        Assert.True(other.TryUnlockWithPassphrase(_temp.Db, "encore une autre phrase"));
    }

    [Fact]
    public async Task Route_de_windows_hello()
    {
        string url = WebRouter.Origin + KeyChangeApi.HelloPath;
        Assert.Equal("setup", Outcome(await Post(url, "{}")));
        SetUp(withHello: false);
        Assert.Equal("locked", Outcome(await Post(url, "{}")));
        Assert.Empty(_hello.Created);

        // Session verrouillée pendant l'invite de Windows : rien n'est écrit.
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        _hello.DuringPrompt = _session.Lock;
        Assert.Equal("locked", Outcome(await Post(url, "{}")));
        Assert.DoesNotContain(_temp.Db.GetKeyStore(), e => e.Kind == KeyStoreKind.WindowsHello);
        _hello.DuringPrompt = null;

        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        _hello.Signature = null;
        Assert.Equal("hello", Outcome(await Post(url, "{}")));
        _hello.Signature = new byte[16];
        Assert.Equal("hello", Outcome(await Post(url, "{}")));
        Assert.DoesNotContain(_temp.Db.GetKeyStore(), e => e.Kind == KeyStoreKind.WindowsHello);

        _hello.Signature = OtherSignature;
        Assert.Equal("""{"outcome":"done","key":{"setup":true,"unlocked":true,"hello":true,"passphrase":true}}""",
            Body(await Post(url, "{}")));
        var entry = Assert.Single(_temp.Db.GetKeyStore(), e => e.Kind == KeyStoreKind.WindowsHello);
        Assert.Equal(_hello.Created[^1], entry.CredentialId);
        // Clés des essais manqués supprimées ; aucune clé remplacée, donc rien d'autre.
        Assert.Equal(_hello.Created[..^1], _hello.Deleted.Select(d => d.Deleted));
        Assert.StartsWith("KeyStats-", entry.CredentialId, StringComparison.Ordinal);
        using var other = new KeySession();
        Assert.True(await other.TryUnlockWithHelloAsync(_temp.Db, _hello));
    }

    [Fact]
    public async Task Hello_indisponible_sur_la_machine_repond_unavailable_sans_invite()
    {
        string url = WebRouter.Origin + KeyChangeApi.HelloPath;
        SetUp(withHello: false);
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        _hello.Available = false;
        Assert.Equal("unavailable", Outcome(await Post(url, "{}")));
        Assert.Empty(_hello.Created);
        Assert.DoesNotContain(_temp.Db.GetKeyStore(), e => e.Kind == KeyStoreKind.WindowsHello);
    }

    [Fact]
    public async Task Ancienne_cle_hello_supprimee_seulement_apres_l_ecriture_de_la_nouvelle()
    {
        string url = WebRouter.Origin + KeyChangeApi.HelloPath;
        SetUp(withHello: true);
        _hello.StoredId = () => _temp.Db.GetKeyStore().SingleOrDefault(e => e.Kind == KeyStoreKind.WindowsHello)?.CredentialId;
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));

        // Échecs après la création : la nouvelle clé, rattachée à rien, est supprimée ; l'ancienne reste.
        _hello.DuringPrompt = _session.Lock;
        Assert.Equal("locked", Outcome(await Post(url, "{}")));
        _hello.DuringPrompt = null;
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        _hello.Signature = null;
        Assert.Equal("hello", Outcome(await Post(url, "{}")));
        _hello.Signature = new byte[16];
        Assert.Equal("hello", Outcome(await Post(url, "{}")));
        Assert.Equal(3, _hello.Created.Count);
        Assert.Equal(_hello.Created, _hello.Deleted.Select(d => d.Deleted));
        Assert.All(_hello.Deleted, d => Assert.Equal("KeyStats-old", d.Stored));

        _hello.Deleted.Clear();
        _hello.Signature = OtherSignature;
        Assert.Equal("done", Outcome(await Post(url, "{}")));
        Assert.Equal(("KeyStats-old", _hello.Created[^1]), Assert.Single(_hello.Deleted));
    }

    [Fact]
    public async Task Exception_avant_l_ecriture_supprime_seulement_la_nouvelle_cle()
    {
        var router = new WebRouter(Path.GetTempPath());
        KeyChangeApi.Register(router, _temp.Db, _session, _hello, _hello, () => throw new InvalidOperationException("horloge"), Iterations);
        SetUp(withHello: true);
        _hello.StoredId = () => _temp.Db.GetKeyStore().SingleOrDefault(e => e.Kind == KeyStoreKind.WindowsHello)?.CredentialId;
        Assert.True(_session.TryUnlockWithPassphrase(_temp.Db, Phrase));
        _hello.Signature = OtherSignature;

        var response = await router.HandleAsync("POST", WebRouter.Origin + KeyChangeApi.HelloPath, "{}"u8.ToArray());

        Assert.Equal(500, response.Status);
        Assert.Equal((_hello.Created[^1], "KeyStats-old"), Assert.Single(_hello.Deleted));
    }

    private static string Change(string method, string? current, string next) =>
        $$"""{"method":"{{method}}","passphrase":{{(current is null ? "null" : $"\"{current}\"")}},"newPassphrase":"{{next}}"}""";

    private Task<WebResponse> Post(string url, string json) => _router.HandleAsync("POST", url, Encoding.UTF8.GetBytes(json));

    private static string Body(WebResponse response) => Encoding.UTF8.GetString(response.Body);

    private static string Outcome(WebResponse response) =>
        System.Text.Json.JsonDocument.Parse(response.Body).RootElement.GetProperty("outcome").GetString()!;

    public void Dispose()
    {
        _session.Dispose();
        _temp.Dispose();
    }
}
