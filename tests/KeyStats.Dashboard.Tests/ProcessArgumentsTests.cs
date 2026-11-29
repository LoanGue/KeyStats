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
        string[] arguments = ["/d", "/k", "rem", "--db", @"C:\a b\keystats.db"];
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        using var child = Process.Start(info)!;
        try
        {
            string[]? read = ProcessArguments.Of(child.Id);
            Assert.NotNull(read);
            Assert.Equal(arguments, read);
        }
        finally
        {
            child.Kill();
            child.WaitForExit();
        }
    }
}
