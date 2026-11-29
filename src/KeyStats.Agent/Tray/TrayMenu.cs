using KeyStats.Agent.Interop;

namespace KeyStats.Agent.Tray;

internal enum TrayCommand : uint
{
    None = 0,
    Snooze = 1,
    SnoozeUntilResumed = 2,
    ResumeNow = 3,
    Quit = 4,
    OpenStats = 5,
    ToggleCounter = 6,
}

/// <summary>Une ligne du menu : séparateur si <see cref="Command"/> vaut <see cref="TrayCommand.None"/>.</summary>
internal readonly record struct TrayMenuItem(TrayCommand Command, string? Text, bool Enabled = true, bool Checked = false);

/// <summary>Menu du clic droit, construit à chaque ouverture selon l'état de la pause.</summary>
internal static class TrayMenu
{
    /// <summary>Affiche le menu au point donné et renvoie la commande choisie.</summary>
    public static TrayCommand Show(nint hwnd, int x, int y, bool snoozed, bool counterOn)
    {
        nint menu = TrayApi.CreatePopupMenu();
        if (menu == 0) return TrayCommand.None;
        try
        {
            foreach (var item in Items(snoozed, counterOn)) Add(menu, item);
            // Sans premier plan, le menu ne se ferme pas quand on clique ailleurs.
            _ = TrayApi.SetForegroundWindow(hwnd);
            var command = (TrayCommand)TrayApi.TrackPopupMenuEx(menu, TrayApi.TPM_RETURNCMD | TrayApi.TPM_NONOTIFY | TrayApi.TPM_RIGHTBUTTON, x, y, hwnd, 0);
            _ = User32.PostMessage(hwnd, TrayApi.WM_NULL, 0, 0);
            return command;
        }
        finally
        {
            _ = TrayApi.DestroyMenu(menu);
        }
    }

    /// <summary>Les lignes du menu, dans l'ordre : statistiques et compteur, pause, puis sortie.</summary>
    public static TrayMenuItem[] Items(bool snoozed, bool counterOn) =>
    [
        new(TrayCommand.OpenStats, "Ouvrir les statistiques"),
        new(TrayCommand.ToggleCounter, "Compteur en direct", Checked: counterOn),
        new(TrayCommand.None, null),
        new(TrayCommand.Snooze, "Pause : 5 minutes de plus"),
        new(TrayCommand.SnoozeUntilResumed, "Pause jusqu'à reprise manuelle"),
        new(TrayCommand.ResumeNow, "Reprendre maintenant", Enabled: snoozed),
        new(TrayCommand.None, null),
        new(TrayCommand.Quit, "Quitter KeyStats"),
    ];

    private static void Add(nint menu, TrayMenuItem item)
    {
        if (item.Command == TrayCommand.None)
        {
            _ = TrayApi.AppendMenu(menu, TrayApi.MF_SEPARATOR, 0, null);
            return;
        }
        uint flags = TrayApi.MF_STRING | (item.Enabled ? 0 : TrayApi.MF_GRAYED) | (item.Checked ? TrayApi.MF_CHECKED : 0);
        _ = TrayApi.AppendMenu(menu, flags, (nuint)item.Command, item.Text);
    }
}
