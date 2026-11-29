using KeyStats.Agent.Diagnostics;
using KeyStats.Core.Recording;

namespace KeyStats.Agent.Tests;

public sealed class ReopenLogTests
{
    [Fact]
    public void Detail_lisible_tel_quel_dans_le_journal()
    {
        string detail = ReopenLog.Detail(new RecorderCounters(Batches: 9, WriteErrors: 3, RawDropped: 0, PausedEvents: 5, StatsDropped: 1));
        Assert.Equal("we3.rd0.sd1", detail);
        Assert.Equal(detail, DiagnosticLog.Clean(detail));
    }

    [Fact]
    public void Detail_aux_compteurs_maximaux_ni_altere_ni_tronque()
    {
        string detail = ReopenLog.Detail(new RecorderCounters(long.MaxValue, long.MaxValue, long.MaxValue, long.MaxValue, long.MaxValue));
        Assert.Equal(detail, DiagnosticLog.Clean(detail));
    }
}
