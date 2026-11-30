using KeyStats.Core.Input;
using KeyStats.Core.Recording;

namespace KeyStats.Core.Tests;

public sealed class LockReportTests
{
    [Fact]
    public void Fenetre_enregistree_sans_changement_ne_doit_rien()
    {
        var report = new LockReport();
        report.Enter(countersOnly: false, LockKeys.None);
        Assert.False(report.TakeOwed(accepted: true, LockKeys.CapsLock));
    }

    [Fact]
    public void Changement_dans_une_fenetre_exclue_reporte_a_la_sortie()
    {
        var report = new LockReport();
        report.Enter(countersOnly: true, LockKeys.None);
        Assert.False(report.TakeOwed(accepted: false, LockKeys.CapsLock));
        report.Enter(countersOnly: false, LockKeys.CapsLock);
        Assert.True(report.TakeOwed(accepted: true, LockKeys.CapsLock));
        report.Enter(countersOnly: false, LockKeys.CapsLock);
        Assert.False(report.TakeOwed(accepted: true, LockKeys.CapsLock));
    }

    [Fact]
    public void Sortie_d_une_fenetre_exclue_sans_changement_ne_doit_rien()
    {
        var report = new LockReport();
        report.Enter(countersOnly: true, LockKeys.NumLock);
        report.Enter(countersOnly: false, LockKeys.NumLock);
        Assert.False(report.TakeOwed(accepted: true, LockKeys.NumLock));
    }

    [Fact]
    public void Changement_dans_une_fenetre_exclue_garde_quand_la_ligne_de_sortie_est_refusee()
    {
        var report = new LockReport();
        report.Enter(countersOnly: true, LockKeys.None);
        report.Enter(countersOnly: false, LockKeys.CapsLock);
        Assert.False(report.TakeOwed(accepted: false, LockKeys.CapsLock));
        report.Enter(countersOnly: false, LockKeys.CapsLock);
        Assert.True(report.TakeOwed(accepted: true, LockKeys.CapsLock));
    }

    [Fact]
    public void Report_apres_reouverture_garde_tant_que_la_ligne_est_refusee()
    {
        // Réouverture pendant une pause : la ligne de focus n'est pas acceptée, le report attend la suivante.
        var report = new LockReport();
        report.OweAfterReopen();
        report.Enter(countersOnly: false, LockKeys.None);
        Assert.False(report.TakeOwed(accepted: false, LockKeys.None));
        report.Enter(countersOnly: false, LockKeys.None);
        Assert.True(report.TakeOwed(accepted: true, LockKeys.None));
    }
}
