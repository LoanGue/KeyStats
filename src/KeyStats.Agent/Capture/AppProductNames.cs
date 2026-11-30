using System.Collections.Concurrent;
using KeyStats.Agent.Interop;

namespace KeyStats.Agent.Capture;

/// <summary>
/// Noms de produit des exécutables, par chemin. Le thread de capture ne fait que consulter : la première demande
/// d'un chemin lance la lecture des informations de version sur le pool de threads, et le nom accompagne les
/// changements de fenêtre suivants. Une lecture par exécutable et par exécution de l'agent.
/// </summary>
internal sealed class AppProductNames(Func<string, string?>? read = null)
{
    private readonly Func<string, string?> _read = read ?? VersionInfo.ProductName;
    private readonly ConcurrentDictionary<string, string?> _names = new(StringComparer.OrdinalIgnoreCase);
    private long _failures;

    /// <summary>Lectures qui ont levé une exception (compteur seulement).</summary>
    public long Failures => Interlocked.Read(ref _failures);

    /// <summary>Nom connu pour ce chemin, ou nul : pas encore lu, en cours de lecture, ou absent.</summary>
    public string? Lookup(string path)
    {
        if (path.Length == 0) return null;
        if (_names.TryGetValue(path, out string? name)) return name;
        if (_names.TryAdd(path, null))
            ThreadPool.UnsafeQueueUserWorkItem(static s => s.Self.Read(s.Path), (Self: this, Path: path), preferLocal: false);
        return null;
    }

    private void Read(string path)
    {
        try
        {
            _names[path] = _read(path);
        }
        catch (Exception)
        {
            Interlocked.Increment(ref _failures);
        }
    }
}
