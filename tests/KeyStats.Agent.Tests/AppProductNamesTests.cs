using KeyStats.Agent.Capture;
using KeyStats.Agent.Interop;
using KeyStats.Core.Analysis;
using KeyStats.Core.Focus;

namespace KeyStats.Agent.Tests;

public class AppProductNamesTests
{
    [Fact]
    public void Nom_lu_dans_les_informations_de_version_d_un_executable_de_Windows()
    {
        string notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
        Assert.False(string.IsNullOrWhiteSpace(VersionInfo.ProductName(notepad)));
        Assert.Null(VersionInfo.ProductName(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".exe")));
    }

    [Theory]
    [InlineData("  Visual Studio Code \0", "Visual Studio Code")]
    [InlineData("Bloc\r\n-notes", "Bloc-notes")]
    [InlineData(" \t ", null)]
    public void Nom_nettoye(string raw, string? expected) => Assert.Equal(expected, VersionInfo.Clean(raw));

    [Fact]
    public void Nom_long_tronque() => Assert.Equal(128, VersionInfo.Clean(new string('a', 300))!.Length);

    [Fact]
    public void Premiere_demande_sans_nom_puis_nom_lu_une_seule_fois_hors_du_thread_appelant()
    {
        int reads = 0, caller = Environment.CurrentManagedThreadId, reader = caller;
        var names = new AppProductNames(path =>
        {
            Interlocked.Increment(ref reads);
            reader = Environment.CurrentManagedThreadId;
            return path.EndsWith("code.exe", StringComparison.Ordinal) ? "Visual Studio Code" : null;
        });

        Assert.Null(names.Lookup(@"C:\Apps\code.exe"));
        var until = DateTime.UtcNow.AddSeconds(10);
        string? name = null;
        while (name is null && DateTime.UtcNow < until)
        {
            Thread.Yield();
            name = names.Lookup(@"C:\Apps\code.exe");
        }
        Assert.Equal("Visual Studio Code", name);
        Assert.Equal(1, reads);
        Assert.NotEqual(caller, reader);
        Assert.Null(names.Lookup(""));
    }

    [Fact]
    public void Lecture_en_echec_comptee_sans_nom()
    {
        var names = new AppProductNames(_ => throw new IOException());
        Assert.Null(names.Lookup(@"C:\Apps\x.exe"));
        var until = DateTime.UtcNow.AddSeconds(10);
        while (names.Failures == 0 && DateTime.UtcNow < until) Thread.Yield();
        Assert.Equal(1, names.Failures);
        Assert.Null(names.Lookup(@"C:\Apps\x.exe"));
    }

    [Fact]
    public void Titre_retenu_garde_le_nom_du_produit()
    {
        var d = new TitleDebounce();
        _ = d.Offer(new FocusChange { Ms = 0, Exe = "code.exe", Title = "a", Flags = FocusState.NewWindow, Product = "Code" }, 0);
        _ = d.Offer(new FocusChange { Ms = 10, Exe = "code.exe", Title = "b", Flags = FocusState.None, Product = "Code" }, 10);
        Assert.Equal("Code", d.Due(10 + TitleDebounce.StableMs)!.Product);
    }
}
