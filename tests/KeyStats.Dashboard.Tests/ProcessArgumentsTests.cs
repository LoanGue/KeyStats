using System.Diagnostics;

namespace KeyStats.Dashboard.Tests;

public sealed class ProcessArgumentsTests
{
    [Fact]
    public void Lit_les_arguments_d_un_autre_processus_avec_un_chemin_a_espace()
    {
        // cmd /k attend ses commandes sur l'entrée standard, gardée ouverte : le processus vit le temps du test.
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            CreateNoWindow = true,
        };
        foreach (string argument in (string[])["/d", "/k", "rem", "--db", @"C:\a b\keystats.db"])
            info.ArgumentList.Add(argument);
        using var child = Process.Start(info)!;
        try
        {
            Assert.Equal(["/d", "/k", "rem", "--db", @"C:\a b\keystats.db"], ProcessArguments.Of(child.Id) ?? []);
        }
        finally
        {
            child.Kill();
            child.WaitForExit();
        }
    }
}
