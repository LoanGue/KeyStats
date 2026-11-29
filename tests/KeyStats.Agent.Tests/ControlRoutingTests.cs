using KeyStats.Agent.Lifecycle;
using KeyStats.Agent.Tray;
using KeyStats.Core.Control;

namespace KeyStats.Agent.Tests;

public sealed class ControlRoutingTests
{
    [Theory]
    // TrayCommand est interne à l'agent : sa valeur passe par uint dans les données du test.
    [InlineData(AgentCommand.Snooze, (uint)TrayCommand.Snooze)]
    [InlineData(AgentCommand.PauseUntilResumed, (uint)TrayCommand.SnoozeUntilResumed)]
    [InlineData(AgentCommand.Resume, (uint)TrayCommand.ResumeNow)]
    [InlineData(AgentCommand.Quit, (uint)TrayCommand.Quit)]
    [InlineData(AgentCommand.Flush, (uint)TrayCommand.None)]
    [InlineData(AgentCommand.Reload, (uint)TrayCommand.None)]
    public void Chaque_commande_va_a_son_action(AgentCommand command, uint expected) =>
        Assert.Equal((TrayCommand)expected, ControlRouting.TrayAction(command));

    [Fact]
    public void Toute_commande_du_protocole_a_un_traitement()
    {
        // Une commande ajoutée au protocole sans entrée ici tomberait sur « unknown ».
        var handledByHost = new[] { AgentCommand.Flush, AgentCommand.Reload };
        foreach (var command in Enum.GetValues<AgentCommand>())
            Assert.True(ControlRouting.TrayAction(command) != TrayCommand.None || handledByHost.Contains(command), command.ToString());
    }

    [Fact]
    public void Commande_inconnue_sans_action() =>
        Assert.Equal(TrayCommand.None, ControlRouting.TrayAction((AgentCommand)250));

    [Fact]
    public void Chaque_reponse_envoyee_est_relue()
    {
        foreach (var reply in Enum.GetValues<AgentReply>())
            Assert.Equal(reply, ControlRouting.Decode(true, (nint)(byte)reply));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 200)]
    [InlineData(true, 256 + 1)]
    [InlineData(true, -1)]
    public void Envoi_rate_ou_valeur_hors_protocole_donne_un_echec(bool sent, long result) =>
        Assert.Equal(AgentReply.Failed, ControlRouting.Decode(sent, (nint)result));
}
