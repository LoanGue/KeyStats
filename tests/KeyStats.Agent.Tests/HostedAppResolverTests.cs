using System.Runtime.InteropServices;
using KeyStats.Agent.Capture;
using KeyStats.Agent.Interop;

namespace KeyStats.Agent.Tests;

/// <summary>Minuterie réelle du thread de test, jamais livrée : seul son armement compte.</summary>
public sealed unsafe class HostedAppResolverTests
{
    [Fact]
    public void Cadre_detruit_pendant_les_essais_arrete_la_minuterie_sans_relecture()
    {
        nint frame = CreateFrame();
        bool destroyed = false;
        try
        {
            using var resolver = NewResolver();
            resolver.Reset(frameHost: true);
            Assert.True(resolver.Schedule());
            Assert.True(resolver.Retrying);
            Assert.True(resolver.Tick(frame));

            destroyed = User32.DestroyWindow(frame) != 0;
            Assert.True(destroyed);
            Assert.False(resolver.Tick(frame));
            Assert.False(resolver.Retrying);
        }
        finally
        {
            if (!destroyed) _ = User32.DestroyWindow(frame);
        }
    }

    [Fact]
    public void Essais_epuises_la_minuterie_s_arrete()
    {
        nint frame = CreateFrame();
        try
        {
            using var resolver = NewResolver();
            resolver.Reset(frameHost: true);
            Assert.True(resolver.Schedule());
            int reads = 0;
            for (int i = 0; i < 100 && resolver.Retrying; i++)
                if (resolver.Tick(frame)) reads++;
            Assert.False(resolver.Retrying);
            Assert.Equal(40, reads);
            // Plus d'essai rendu avant un autre processus au premier plan.
            Assert.True(resolver.Schedule());
            Assert.False(resolver.Retrying);
        }
        finally
        {
            _ = User32.DestroyWindow(frame);
        }
    }

    [Fact]
    public void Hors_cadre_aucune_minuterie()
    {
        using var resolver = NewResolver();
        resolver.Reset(frameHost: false);
        Assert.True(resolver.Schedule());
        Assert.False(resolver.Retrying);
        Assert.False(resolver.TryAdopt(0, 0));
    }

    [Fact]
    public void Fenetre_nulle_jugee_morte() => Assert.False(HostedAppResolver.IsAlive(0));

    private static HostedAppResolver NewResolver() =>
        new((nint)(delegate* unmanaged<nint, uint, nuint, uint, void>)&OnTimer);

    [UnmanagedCallersOnly]
    private static void OnTimer(nint hwnd, uint msg, nuint id, uint time)
    {
    }

    /// <summary>Fenêtre de messages d'une classe système : vivante, de ce processus.</summary>
    private static nint CreateFrame()
    {
        fixed (char* cls = "STATIC")
        {
            nint hwnd = User32.CreateWindowEx(0, cls, null, 0, 0, 0, 0, 0, User32.HWND_MESSAGE, 0, 0, 0);
            Assert.NotEqual(0, hwnd);
            Assert.True(HostedAppResolver.IsAlive(hwnd));
            return hwnd;
        }
    }
}
