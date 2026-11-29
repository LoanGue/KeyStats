using KeyStats.Agent.Interop;

namespace KeyStats.Agent.Tray;

/// <summary>
/// L'icône de la zone de notification, posée sur la fenêtre de session. Ses clics arrivent en
/// <see cref="CallbackMessage"/> ; elle est reposée quand l'Explorateur redémarre.
/// </summary>
internal sealed unsafe class TrayIcon : IDisposable
{
    public const uint CallbackMessage = 0x8000 + 2;
    /// <summary>Diffusé quand la barre des tâches est recréée (Explorateur relancé).</summary>
    public static readonly uint TaskbarCreated = TrayApi.RegisterWindowMessage("TaskbarCreated");

    private readonly nint _hwnd;
    private readonly IconScale _scale = new(SizeForPrimary);
    private nint _activeIcon, _pausedIcon;
    private bool _added, _paused;
    private string _tip = "KeyStats";

    public TrayIcon(nint hwnd)
    {
        _hwnd = hwnd;
        _ = Rescale();
    }

    /// <summary>
    /// Écran principal passé à une autre échelle (ou autre écran principal) : l'icône est redessinée
    /// en pixels réels, sinon l'Explorateur l'étirerait et elle serait floue.
    /// </summary>
    /// <param name="notify">Faux quand l'icône va de toute façon être reposée.</param>
    public void OnScaleChange(bool notify = true)
    {
        if (Rescale() && notify && _added)
        {
            var data = Data(TrayApi.NIF_ICON);
            _ = TrayApi.Shell_NotifyIcon(TrayApi.NIM_MODIFY, &data);
        }
    }

    /// <summary>Met à jour l'icône et l'infobulle ; sans effet si rien n'a changé.</summary>
    public void Show(bool paused, string tip)
    {
        if (_added && paused == _paused && tip == _tip) return;
        _paused = paused;
        _tip = tip;
        var data = Data(TrayApi.NIF_MESSAGE | TrayApi.NIF_ICON | TrayApi.NIF_TIP | TrayApi.NIF_SHOWTIP);
        if (_added)
        {
            _ = TrayApi.Shell_NotifyIcon(TrayApi.NIM_MODIFY, &data);
            return;
        }
        // Échoue tant que la barre des tâches n'est pas prête : TaskbarCreated suivra.
        if (TrayApi.Shell_NotifyIcon(TrayApi.NIM_ADD, &data) == 0) return;
        data.uVersion = TrayApi.NOTIFYICON_VERSION_4;
        if (TrayApi.Shell_NotifyIcon(TrayApi.NIM_SETVERSION, &data) == 0)
        {
            // Sans la version 4, les clics arriveraient sous une autre forme : on retire et on réessaiera.
            _ = TrayApi.Shell_NotifyIcon(TrayApi.NIM_DELETE, &data);
            return;
        }
        _added = true;
    }

    /// <summary>
    /// L'Explorateur a oublié l'icône : on la repose telle quelle. Le message peut aussi arriver alors
    /// qu'elle existe encore ; sans retrait préalable, l'ajout échouerait et l'icône ne serait plus mise à jour.
    /// </summary>
    public void Recreate()
    {
        var data = Data(0);
        _ = TrayApi.Shell_NotifyIcon(TrayApi.NIM_DELETE, &data);
        _added = false;
        Show(_paused, _tip);
    }

    public void Dispose()
    {
        if (_added)
        {
            var data = Data(0);
            _ = TrayApi.Shell_NotifyIcon(TrayApi.NIM_DELETE, &data);
            _added = false;
        }
        DestroyIcons();
    }

    /// <summary>Petite icône à l'échelle de l'écran principal, celui de la zone de notification.</summary>
    public static int SizeForPrimary()
    {
        nint monitor = TrayApi.MonitorFromPoint(default, TrayApi.MONITOR_DEFAULTTOPRIMARY);
        uint dpi = 0, unused = 0;
        bool read = monitor != 0 && OverlayApi.GetDpiForMonitor(monitor, OverlayApi.MDT_EFFECTIVE_DPI, &dpi, &unused) == 0;
        return SizeFor(read ? dpi : 96);
    }

    /// <summary>Côté de la petite icône du système à cette densité, 16 px au moins.</summary>
    public static int SizeFor(uint dpi) => Math.Max(16, TrayApi.GetSystemMetricsForDpi(TrayApi.SM_CXSMICON, dpi));

    /// <returns>Vrai si les icônes ont été redessinées à une nouvelle taille.</returns>
    private bool Rescale()
    {
        if (!_scale.Update()) return false;
        DestroyIcons();
        _activeIcon = IconArt.Create(_scale.Size, paused: false);
        _pausedIcon = IconArt.Create(_scale.Size, paused: true);
        return true;
    }

    private void DestroyIcons()
    {
        if (_activeIcon != 0) _ = TrayApi.DestroyIcon(_activeIcon);
        if (_pausedIcon != 0) _ = TrayApi.DestroyIcon(_pausedIcon);
        _activeIcon = _pausedIcon = 0;
    }

    private NOTIFYICONDATAW Data(uint flags)
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = _hwnd,
            uID = 1,
            uFlags = flags,
            uCallbackMessage = CallbackMessage,
            hIcon = _paused ? _pausedIcon : _activeIcon,
        };
        var tip = _tip.AsSpan(0, Math.Min(_tip.Length, 127));
        tip.CopyTo(new Span<char>(data.szTip, 128));
        data.szTip[tip.Length] = '\0';
        return data;
    }
}
