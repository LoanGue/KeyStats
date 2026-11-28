namespace KeyStats.Core.Analysis;

public enum LiveMode : byte
{
    Hidden,
    /// <summary>Frappe en cours : vitesse sur les dernières secondes.</summary>
    Typing,
    /// <summary>Juste après une rafale : bilan affiché quelques secondes.</summary>
    Summary,
}

/// <param name="Wpm">Vitesse brute : caractères tapés par minute de frappe active, divisés par 5.</param>
/// <param name="Accuracy">Entre 0 et 1 ; en mode frappe, celle de la rafale en cours.</param>
/// <param name="NetWpm">Bilan seulement : même mesure, caractères de la rafale effacés ensuite retranchés.</param>
public readonly record struct LiveReading(LiveMode Mode, double Wpm, double Cpm, double Accuracy, double NetWpm = 0);

/// <summary>
/// Données du compteur en direct. Alimenté par le thread d'analyse, lu par l'interface : protégé
/// par un verrou, sans allocation. Ne garde que des horodatages, jamais les caractères.
/// </summary>
public sealed class LiveMeter
{
    public const int IdleMs = 4000, SummaryMs = 3000;
    private const int Ring = 512;

    private readonly AnalysisSettings _s;
    private readonly Lock _lock = new();
    private readonly long[] _ms = new long[Ring];
    private readonly bool[] _space = new bool[Ring];
    private int _head, _count;
    private long _lastMs = long.MinValue;
    private bool _visible;

    // Rafale en cours (pour le bilan) : suite d'activité sans arrêt de 4 s. _alive : caractères de la rafale
    // pas encore effacés ; seuls ceux-là sont retranchés, effacer un texte plus ancien n'est pas une faute de frappe.
    private int _chars, _counted, _deleted, _alive, _typos;
    private long _activeMs;

    public LiveMeter(AnalysisSettings? settings = null) => _s = settings ?? AnalysisSettings.Default;

    /// <summary>
    /// Appelé, hors du verrou et sur le thread d'analyse, quand une vraie frappe commence : l'interface
    /// n'interroge le compteur que pendant qu'il est affiché. Le gestionnaire revient tout de suite et ne
    /// lève jamais d'exception (poster un message de fenêtre, par exemple) : il retarderait ou arrêterait l'analyse.
    /// </summary>
    public Action? Shown { get; set; }

    public void OnChar(long ms, char c)
    {
        bool shown = false;
        lock (_lock)
        {
            long gap = Touch(ms);
            _chars++;
            _alive++;
            if (gap >= 0 && gap <= _s.ActiveGapMs) _counted++;
            _ms[_head] = ms;
            _space[_head] = CharClass.IsWhitespace(c);
            _head = (_head + 1) % Ring;
            if (_count < Ring) _count++;
            if (!_visible && ShouldShow(ms)) _visible = shown = true;
        }
        if (shown) Shown?.Invoke();
    }

    public void OnDelete(long ms, int n)
    {
        lock (_lock)
        {
            Touch(ms);
            int own = Math.Min(n, _alive);
            _alive -= own;
            _deleted += own;
        }
    }

    public void OnTypos(int n)
    {
        lock (_lock) _typos += n;
    }

    /// <summary>Pause, verrouillage, appli exclue : tout est oublié.</summary>
    public void Reset()
    {
        lock (_lock)
        {
            _count = _head = 0;
            _lastMs = long.MinValue;
            _visible = false;
            ResetStretch();
        }
    }

    public LiveReading Read(long now)
    {
        lock (_lock)
        {
            if (!_visible) return default;
            long idle = now - _lastMs;
            double accuracy = _chars > 0 ? Math.Clamp(1 - (double)_typos / _chars, 0, 1) : 1;
            if (idle < IdleMs)
            {
                double cpm = WindowCpm(now);
                return new LiveReading(LiveMode.Typing, cpm / 5, cpm, accuracy);
            }
            if (idle < IdleMs + SummaryMs)
            {
                double cpm = PerMinute(_counted), net = PerMinute(Math.Max(0, _counted - _deleted));
                return new LiveReading(LiveMode.Summary, cpm / 5, cpm, accuracy, net / 5);
            }
            _visible = false;
            return default;
        }
    }

    /// <summary>Note une activité ; renvoie l'écart avec la précédente (-1 s'il n'y en a pas).</summary>
    private long Touch(long ms)
    {
        long gap = _lastMs == long.MinValue ? -1 : ms - _lastMs;
        if (gap < 0 || gap >= IdleMs)
        {
            ResetStretch();
            // Reprise pendant le bilan : le compteur reste affiché.
            if (gap < 0 || gap >= IdleMs + SummaryMs) _visible = false;
        }
        else if (gap <= _s.ActiveGapMs) _activeMs += gap;
        _lastMs = ms;
        return gap;
    }

    private void ResetStretch()
    {
        _chars = _counted = _deleted = _alive = _typos = 0;
        _activeMs = 0;
    }

    private double PerMinute(int chars) => _activeMs > 0 ? chars * 60000.0 / _activeMs : 0;

    /// <summary>Vraie frappe : assez de caractères et d'espaces dans les dernières secondes.</summary>
    private bool ShouldShow(long now)
    {
        int chars = 0, spaces = 0;
        for (int i = 0; i < _count; i++)
        {
            int idx = (_head - 1 - i + Ring) % Ring;
            if (_ms[idx] <= now - _s.LiveShowWindowMs) break;
            chars++;
            if (_space[idx]) spaces++;
        }
        return chars >= _s.LiveShowMinChars && spaces >= _s.LiveShowMinSpaces;
    }

    /// <summary>Caractères par minute de frappe active sur la fenêtre glissante, pauses exclues.</summary>
    private double WindowCpm(long now)
    {
        long from = now - _s.LiveSpeedWindowMs, active = 0;
        int counted = 0;
        for (int i = 0; i < _count - 1; i++)
        {
            int cur = (_head - 1 - i + Ring) % Ring, prev = (cur - 1 + Ring) % Ring;
            if (_ms[prev] <= from) break;
            long gap = _ms[cur] - _ms[prev];
            if (gap >= 0 && gap <= _s.ActiveGapMs)
            {
                counted++;
                active += gap;
            }
        }
        return active > 0 ? counted * 60000.0 / active : 0;
    }
}
