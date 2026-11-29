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
    public unsafe void Titre_retenu_publie_par_la_minuterie_puis_arretee()
    {
        bool armed = false, stopped = false;
        FocusCounters counters = default;
        var thread = new Thread(() =>
        {
            var clock = new EventClock();
            using var signal = new EventWaitHandle(false, EventResetMode.AutoReset);
            using var watcher = new ForegroundWatcher(new FocusChannel(), ExclusionList.Default, new EventRing(64), clock, signal);
            watcher.Attach();
            long now = clock.NowMs();
            watcher.Route(new FocusChange { Ms = now, Exe = "app.exe", Title = "A", Flags = FocusState.NewWindow }, now);
            watcher.Route(new FocusChange { Ms = now, Exe = "app.exe", Title = "B", Flags = FocusState.None }, now);
            armed = watcher.TitleTimerRunning;
            MSG msg;
            while (watcher.TitleTimerRunning && User32.GetMessage(&msg, 0, 0, 0) > 0) _ = User32.DispatchMessage(&msg);
            stopped = !watcher.TitleTimerRunning;
            counters = watcher.Counters;
        })
        { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "la minuterie du titre n'a pas abouti");
        Assert.True(armed);
        Assert.True(stopped);
        Assert.Equal(1, counters.TitlesHeld);
        Assert.Equal(2, counters.Changes);
        Assert.Equal(0, counters.CallbackErrors);
        Assert.Equal(0, counters.HookErrors);
    }
}
