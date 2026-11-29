using KeyStats.Agent.Lifecycle;
using KeyStats.Core.Settings;

namespace KeyStats.Agent.Tests;

public sealed class AgentSettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("keystats-settings-").FullName;

    private string DbPath => Path.Combine(_folder, "keystats.db");
    private string LogPath => Path.Combine(_folder, "agent.log");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Fichier_refuse_note_sans_son_contenu()
    {
        File.WriteAllText(SettingsStore.PathFor(DbPath), "{ secret");
        Assert.Equal(SettingsStatus.Invalid, AgentSettings.Load(DbPath, "reload").Status);
        string log = File.ReadAllText(LogPath);
        Assert.EndsWith(" settings-refused reload\n", log, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", log, StringComparison.Ordinal);
    }

    [Fact]
    public void Fichier_absent_rien_a_noter()
    {
        Assert.NotEqual(SettingsStatus.Invalid, AgentSettings.Load(DbPath, "start").Status);
        Assert.False(File.Exists(LogPath));
    }
}
