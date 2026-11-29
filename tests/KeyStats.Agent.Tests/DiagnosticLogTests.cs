using KeyStats.Agent.Diagnostics;

namespace KeyStats.Agent.Tests;

public sealed class DiagnosticLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "KeyStats.Agent.Tests." + Guid.NewGuid().ToString("N"));

    public DiagnosticLogTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Journal_a_cote_de_la_base() =>
        Assert.Equal(Path.Combine(_dir, "agent.log"), DiagnosticLog.PathFor(Path.Combine(_dir, "keystats.db")));

    [Fact]
    public void Ligne_horodatee_en_UTC() =>
        Assert.Equal("2026-11-29T10:15:02.123Z fatal InvalidOperationException\n",
            DiagnosticLog.Line(1_795_947_302_123, "fatal", "InvalidOperationException"));

    [Theory]
    [InlineData("mot de passe", "mot?de?passe")]
    [InlineData(@"C:\Users\x\dossier", "C??Users?x?dossier")]
    [InlineData("élan", "?lan")]
    [InlineData("", "-")]
    public void Detail_sans_texte_libre(string detail, string expected) =>
        Assert.Equal(expected, DiagnosticLog.Clean(detail));

    [Fact]
    public void Detail_tronque() =>
        Assert.Equal(80, DiagnosticLog.Clean(new string('a', 500)).Length);

    [Fact]
    public void Les_lignes_s_ajoutent()
    {
        string log = Path.Combine(_dir, "agent.log");
        DiagnosticLog.Append(log, "fatal", "IOException");
        DiagnosticLog.Append(log, "exit", "1");
        string[] lines = File.ReadAllLines(log);
        Assert.Equal(2, lines.Length);
        Assert.EndsWith(" fatal IOException", lines[0]);
        Assert.EndsWith(" exit 1", lines[1]);
    }

    [Fact]
    public void Fichier_plein_garde_les_lignes_recentes()
    {
        string log = Path.Combine(_dir, "agent.log");
        for (int i = 0; i < 2000; i++) DiagnosticLog.Append(log, "event", "n" + i);
        var info = new FileInfo(log);
        Assert.True(info.Length < DiagnosticLog.MaxBytes + 100);
        string[] lines = File.ReadAllLines(log);
        Assert.EndsWith(" event n1999", lines[^1]);
        // Coupé sur une fin de ligne : la première ligne est entière.
        Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z event n\d+$", lines[0]);
    }

    [Fact]
    public void Dossier_absent_sans_exception() =>
        DiagnosticLog.Append(Path.Combine(_dir, "absent", "agent.log"), "fatal", "IOException");

    // Racine, puis caractère interdit dans un chemin : pas de dossier, donc pas de journal, et rien ne lève.
    [Theory]
    [InlineData(@"C:\")]
    [InlineData("C:\\ba\0d.db")]
    public void Base_sans_dossier_sans_journal(string dbPath)
    {
        Assert.Null(DiagnosticLog.PathFor(dbPath));
        DiagnosticLog.Append(DiagnosticLog.PathFor(dbPath), "fatal", "IOException");
    }
}
