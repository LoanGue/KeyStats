using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using KeyStats.Core.Recording;
using KeyStats.Core.Stats;
using KeyStats.Core.Web;

namespace KeyStats.Core.Tests;

/// <summary>
/// Les données d'exemple de <c>tools/sample-site/api</c> suivent les réponses de Core : chaque fichier
/// se relit strictement avec le contexte JSON généré, sans champ inconnu ni champ requis absent.
/// Un paramètre de constructeur qui a une valeur par défaut n'est pas requis : son absence passe.
/// </summary>
public sealed class SampleSiteFixturesTests
{
    /// <summary>Fichier sous <c>tools/sample-site/api</c> (route sans <c>/api/</c>) et type de la réponse.</summary>
    private static readonly (string Route, Type Type)[] Table =
    [
        ("activity", typeof(Activity)),
        ("activity/day", typeof(DayTimeline)),
        ("activity/titles", typeof(ActivityTitleList)),
        ("backup", typeof(BackupView)),
        ("detail", typeof(DetailSessions)),
        ("detail/keys", typeof(DetailKeys)),
        ("filters", typeof(FilterOptions)),
        ("key", typeof(Web.KeyState)),
        ("keyboard", typeof(Keyboard)),
        ("keyboard/minutes", typeof(KeyboardMinutes)),
        ("letters", typeof(LettersStats)),
        ("overview", typeof(Overview)),
        ("recompute", typeof(RecomputeView)),
        ("rhythm", typeof(Rhythm)),
        ("settings", typeof(SettingsView)),
        ("shortcuts", typeof(Shortcuts)),
        ("speed", typeof(Speed)),
        ("status", typeof(DashboardStatus)),
        ("typos", typeof(Typos)),
    ];

    public static TheoryData<string, Type> Routes()
    {
        var data = new TheoryData<string, Type>();
        foreach (var (route, type) in Table) data.Add(route, type);
        return data;
    }

    private static readonly JsonSerializerOptions Strict = new()
    {
        TypeInfoResolver = JsonTypeInfoResolver.Combine(StatsJson.Default, WebJson.Default),
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    private static readonly string ApiFolder = Path.Combine(RepoRoot(), "tools", "sample-site", "api");

    [Theory]
    [MemberData(nameof(Routes))]
    public void Fichier_d_exemple_relu_strictement(string route, Type type)
    {
        var json = File.ReadAllText(Path.Combine(ApiFolder, route + ".json"));
        Assert.NotNull(JsonSerializer.Deserialize(json, type, Strict));
    }

    [Fact]
    public void Chaque_fichier_d_exemple_a_son_type()
    {
        var files = Directory.EnumerateFiles(ApiFolder, "*.json", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(ApiFolder, f)[..^".json".Length].Replace('\\', '/'))
            .Order(StringComparer.Ordinal);
        var routes = Table.Select(row => row.Route).Order(StringComparer.Ordinal);
        Assert.Equal(routes, files);
    }

    /// <summary>Routes de Core servies seulement en POST : elles n'ont pas de fichier d'exemple.</summary>
    private static readonly string[] PostOnly =
    [
        "agent/start",
        "backup/folder",
        "backup/run",
        "export",
        "key/hello",
        "key/passphrase",
        "recompute/cancel",
        "setup",
    ];

    /// <summary>
    /// Chaque constante <c>/api/…</c> de Core est soit une route GET qui a son fichier d'exemple, soit
    /// une route POST listée dans <see cref="PostOnly"/> : une nouvelle route GET sans donnée d'exemple
    /// fait échouer ce test.
    /// </summary>
    [Fact]
    public void Chaque_route_de_Core_a_son_fichier_d_exemple()
    {
        var routes = typeof(WebRouter).Assembly.GetTypes()
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Where(v => v.StartsWith("/api/", StringComparison.Ordinal))
            .Select(v => v["/api/".Length..])
            .Distinct()
            .Order(StringComparer.Ordinal);
        var known = Table.Select(row => row.Route).Concat(PostOnly).Order(StringComparer.Ordinal);
        Assert.Equal(known, routes);
    }

    [Fact]
    public void Champ_inconnu_refuse()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<DashboardStatus>("""{"setup":true,"agentRunning":false,"extra":1}""", Strict));
    }

    [Fact]
    public void Champ_requis_absent_refuse()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<DashboardStatus>("""{"setup":true}""", Strict));
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "KeyStats.slnx"))) return dir.FullName;
        throw new DirectoryNotFoundException("KeyStats.slnx introuvable au-dessus du dossier de test.");
    }
}
