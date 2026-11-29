using KeyStats.Agent.Capture;
using KeyStats.Agent.Interop;
using KeyStats.Core.Analysis;
using KeyStats.Core.Focus;
using KeyStats.Core.Input;

namespace KeyStats.Agent.Tests;

/// <summary>Minuterie réelle du thread, sans fenêtre ni crochet : livrée par une boucle de messages de test.</summary>
public class ForegroundWatcherTitleTests
{
    [Fact]
    [Trait("Category", "integration")]
    public unsafe void Titre_retenu_publie_par_la_minuterie_puis_arretee()
    {
        bool armed = false, stopped = false;
        long routedMs = 0;
        FocusCounters counters = default;
        Exception? failure = null;
        var channel = new FocusChannel();
        var ring = new EventRing(64);
        var thread = new Thread(() =>
        {
            try
            {
                Pump();
            }
            catch (Exception e)
            {
                failure = e;
            }
        })
        { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "la minuterie du titre n'a pas abouti");
        Assert.Null(failure);
        Assert.True(armed);
        Assert.True(stopped);
        Assert.Equal(1, counters.TitlesHeld);
        Assert.Equal(2, counters.Changes);
        Assert.Equal(0, counters.CallbackErrors);
        Assert.Equal(0, counters.HookErrors);

        var markers = new InputEvent[4];
        Assert.Equal(2, ring.Read(markers));
        Assert.Equal("A", channel.Take(markers[0])?.Title);
        var stable = channel.Take(markers[1]);
        Assert.NotNull(stable);
        Assert.Equal("B", stable.Title);
        Assert.True(stable.Ms >= routedMs + 2000, "le titre stable est daté de sa sortie de l'attente");

        void Pump()
        {
            var clock = new EventClock();
            using var signal = new EventWaitHandle(false, EventResetMode.AutoReset);
            using var watcher = new ForegroundWatcher(channel, ExclusionList.Default, ring, clock, signal);
            watcher.Attach();
            long now = routedMs = clock.NowMs();
            watcher.Route(new FocusChange { Ms = now, Exe = "app.exe", Title = "A", Flags = FocusState.NewWindow }, now);
            watcher.Route(new FocusChange { Ms = now, Exe = "app.exe", Title = "B", Flags = FocusState.None }, now);
            armed = watcher.TitleTimerRunning;
            MSG msg;
            while (watcher.TitleTimerRunning && User32.GetMessage(&msg, 0, 0, 0) > 0) _ = User32.DispatchMessage(&msg);
            stopped = !watcher.TitleTimerRunning;
            counters = watcher.Counters;
        }
    }
}
