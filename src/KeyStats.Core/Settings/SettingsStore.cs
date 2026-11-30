using System.Text.Json;
using System.Text.Json.Serialization;
using KeyStats.Core.Analysis;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Settings;

public enum SettingsStatus
{
    /// <summary>Fichier lu et valide.</summary>
    Loaded,
    /// <summary>Pas de fichier : valeurs par défaut.</summary>
    Missing,
    /// <summary>Fichier illisible, mal formé, trop gros, d'une version future ou hors bornes : valeurs par défaut, fichier laissé tel quel.</summary>
    Invalid,
}

public readonly record struct SettingsLoad(KeyStatsSettings Settings, SettingsStatus Status);

/// <summary>Lecture et écriture de <c>settings.json</c>, par sérialisation générée à la compilation (NativeAOT).</summary>
public static class SettingsStore
{
    public const string FileName = "settings.json";
    internal const int MaxBytes = 1 << 20;

    /// <summary>Remplacement retenté pendant au plus <c>MoveAttempts × MoveDelayMs</c>, soit une demi-seconde.</summary>
    internal const int MoveAttempts = 10, MoveDelayMs = 50;

    /// <summary>À côté de la base.</summary>
    public static string PathFor(string dbPath) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dbPath))!, FileName);

    /// <summary>Ne lève jamais, chemin vide compris : un fichier refusé donne les valeurs par défaut, sans être réécrit.</summary>
    public static SettingsLoad Load(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return new(KeyStatsSettings.Default, SettingsStatus.Missing);
            if (info.Length > MaxBytes) return Invalid();
            var settings = JsonSerializer.Deserialize(File.ReadAllBytes(path), SettingsJson.Default.KeyStatsSettings);
            return settings is not null && IsValid(settings) ? new(settings, SettingsStatus.Loaded) : Invalid();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return Invalid();
        }
    }

    /// <summary>
    /// Réglages de l'agent de <paramref name="dbPath"/> : comme <see cref="Load"/>, et un <c>backupFolder</c> où le
    /// miroir serait la base elle-même (le dossier des données, même par une jonction ou un nom court) refuse le
    /// fichier. Le tableau de bord lit avec <see cref="Load"/>, pour pouvoir y choisir un autre dossier.
    /// </summary>
    public static SettingsLoad LoadFor(string dbPath)
    {
        var load = Load(PathFor(dbPath));
        return load.Settings.BackupFolder is { } folder && IsDataFolder(dbPath, folder) ? Invalid() : load;
    }

    /// <remarks>
    /// Un dossier réseau (UNC ou lecteur réseau) n'est pas sondé : hors ligne, l'accès attendrait le délai du réseau
    /// sur le thread de l'agent, avant le début de la capture. <see cref="BackupMirror.Run"/>, sur le thread de la
    /// sauvegarde, refuse encore d'y écrire si c'est la base.
    /// </remarks>
    private static bool IsDataFolder(string dbPath, string folder)
    {
        try
        {
            if (IsRemote(folder)) return false;
            return BackupMirror.IsSource(dbPath, BackupMirror.PathFor(dbPath, folder));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Chemin que le système refuse : le miroir y échouerait, sans jamais toucher à la base.
            return false;
        }
    }

    /// <summary>
    /// Type du lecteur lu dans la table des lecteurs, sans accès au dossier lui-même. Un chemin étendu
    /// (<c>\\?\C:\…</c>, <c>\\.\C:\…</c>) est local, sauf sous <c>UNC\</c>.
    /// </summary>
    private static bool IsRemote(string folder)
    {
        string full = Path.GetFullPath(folder);
        if (full.StartsWith(@"\\?\", StringComparison.Ordinal) || full.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            full = full[4..];
            if (full.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return full.StartsWith(@"\\", StringComparison.Ordinal)
            || new DriveInfo(Path.GetPathRoot(full)!).DriveType is DriveType.Network or DriveType.NoRootDirectory;
    }

    /// <summary>
    /// Écrit <paramref name="settings"/> en entier, sous le verrou des écrivains, sans relire le fichier : les
    /// écrivains de l'application passent par <see cref="Update"/>, qui garde les modifications de l'autre.
    /// Écrit dans un fichier temporaire puis le met à la place : un lecteur, ou le disque après une coupure, voit l'ancien fichier ou le nouveau, jamais un fichier tronqué.
    /// En cas d'échec, le temporaire est supprimé.
    /// Le remplacement est refusé tant qu'un lecteur tient le fichier ouvert (l'agent sur <c>reload</c>) :
    /// il est retenté quelques fois, sur une demi-seconde au plus, avant de lever l'erreur.
    /// </summary>
    public static void Save(string path, KeyStatsSettings settings)
    {
        if (!IsValid(settings)) throw new ArgumentException("Réglages hors bornes.", nameof(settings));
        using (Lock(path)) Write(path, settings);
    }

    /// <summary>
    /// Relit le fichier, applique <paramref name="change"/> et réécrit, sans qu'un autre écrivain passe entre la
    /// lecture et l'écriture. Deux écrivains : le tableau de bord (pages Réglages et Sauvegarde) et l'agent
    /// (« Compteur en direct » du menu). Chacun relit le fichier sous le verrou : la modification de l'autre est gardée,
    /// et le temporaire n'est jamais écrit par les deux à la fois.
    /// </summary>
    /// <param name="change">Modifie les réglages lus ; faux pour ne rien écrire. Pas appelé sur un fichier refusé.</param>
    /// <returns>La lecture, avec les réglages modifiés : un fichier <see cref="SettingsStatus.Invalid"/> est laissé tel quel.</returns>
    /// <exception cref="IOException">Verrou tenu trop longtemps par l'autre écrivain, ou écriture impossible.</exception>
    /// <exception cref="ArgumentException">Réglages hors bornes après <paramref name="change"/> : rien d'écrit.</exception>
    public static SettingsLoad Update(string path, Func<KeyStatsSettings, bool> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        using (Lock(path))
        {
            var load = Load(path);
            if (load.Status == SettingsStatus.Invalid || !change(load.Settings)) return load;
            if (!IsValid(load.Settings)) throw new ArgumentException("Réglages hors bornes.", nameof(change));
            Write(path, load.Settings);
            return new(load.Settings, SettingsStatus.Loaded);
        }
    }

    /// <summary>
    /// Verrou entre processus : <c>settings.json.lock</c>, vide, ouvert sans partage et supprimé à la fermeture.
    /// Attendu au plus une seconde, deux fois le remplacement qu'il couvre.
    /// </summary>
    private static FileStream Lock(string path)
    {
        string name = path + ".lock";
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return new FileStream(name, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            // Ouvert par l'autre écrivain, ou en cours de suppression après sa fermeture.
            catch (Exception e) when (IsHeldOpen(e) && attempt < 2 * MoveAttempts)
            {
                Thread.Sleep(MoveDelayMs);
            }
        }
    }

    private static void Write(string path, KeyStatsSettings settings)
    {
        string tmp = path + ".tmp";
        try
        {
            using (var file = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(JsonSerializer.SerializeToUtf8Bytes(settings, SettingsJson.Default.KeyStatsSettings));
                // Données sur le disque avant le renommage : après une coupure, l'ancien fichier ou le nouveau complet.
                file.Flush(flushToDisk: true);
            }
            Replace(tmp, path);
        }
        catch
        {
            // L'erreur d'origine compte : un temporaire impossible à supprimer ne la masque pas.
            try { File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private static void Replace(string tmp, string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(tmp, path, overwrite: true);
                return;
            }
            // Fichier ouvert sans partage en suppression : refus d'accès (MoveFileEx) ou violation de partage.
            // Toute autre erreur (disque plein, temporaire absent) est levée tout de suite.
            catch (Exception e) when (IsHeldOpen(e) && attempt < MoveAttempts)
            {
                Thread.Sleep(MoveDelayMs);
            }
        }
    }

    private const int ErrorSharingViolation = 32, ErrorLockViolation = 33;

    private static bool IsHeldOpen(Exception e) =>
        e is UnauthorizedAccessException
        || (e is IOException && (e.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation);

    private static SettingsLoad Invalid() => new(KeyStatsSettings.Default, SettingsStatus.Invalid);

    internal static bool IsValid(KeyStatsSettings s) =>
        s.Version is >= 1 and <= KeyStatsSettings.CurrentVersion
        && s.Analysis is { } a && IsValid(a)
        && s.LiveCounter is { } live && live.IsValid()
        && (s.ExcludedApps is null || s.ExcludedApps.All(e => !string.IsNullOrWhiteSpace(e)))
        && (s.BackupFolder is null || Path.IsPathFullyQualified(s.BackupFolder));

    /// <summary>
    /// Bornes incluses de chaque seuil entier, reprises dans <c>docs/settings.md</c>. Les bornes hautes tiennent
    /// les tableaux dimensionnés par un seuil (correction), les anneaux à taille fixe qu'une fenêtre doit couvrir (pointe,
    /// compteur en direct) et les conversions en <c>short</c> (latences) dans leurs limites.
    /// </summary>
    internal static readonly (string Key, Func<AnalysisSettings, int> Get, int Min, int Max)[] IntBounds =
    [
        ("sessionGapMs", a => a.SessionGapMs, 1, 600_000),
        ("activeGapMs", a => a.ActiveGapMs, 1, 600_000),
        ("minNetChars", a => a.MinNetChars, 0, 100_000),
        ("minSpaces", a => a.MinSpaces, 0, 100_000),
        ("minDurationMs", a => a.MinDurationMs, 1, 3_600_000),
        ("minDistinctChars", a => a.MinDistinctChars, 0, 1_000),
        ("peakWindowMs", a => a.PeakWindowMs, 1, 120_000),
        ("holdCapMs", a => a.HoldCapMs, 1, 10_000),
        ("bigramMaxLatencyMs", a => a.BigramMaxLatencyMs, 1, 10_000),
        ("fakeCtrlMs", a => a.FakeCtrlMs, 0, 100),
        ("maxCorrectionLength", a => a.MaxCorrectionLength, 1, CorrectionAnalyzer.BufferSize / 2),
        ("maxSessionChars", a => a.MaxSessionChars, 1, 100_000),
        ("liveShowMinChars", a => a.LiveShowMinChars, 0, 1_000),
        ("liveShowMinSpaces", a => a.LiveShowMinSpaces, 0, 1_000),
        ("liveShowWindowMs", a => a.LiveShowWindowMs, 1, 30_000),
        ("liveSpeedWindowMs", a => a.LiveSpeedWindowMs, 1, 30_000),
    ];

    private static bool IsValid(AnalysisSettings a) =>
        IntBounds.All(b => b.Get(a) >= b.Min && b.Get(a) <= b.Max)
        && a.ActiveGapMs <= a.SessionGapMs
        // Sinon aucune session, coupée avant, ne compterait jamais comme de l'écriture.
        && a.MinNetChars <= a.MaxSessionChars && a.MinSpaces <= a.MaxSessionChars
        && Ratio(a.MinTextRatio) && Ratio(a.MaxRepeatRatio) && Ratio(a.ProseMaxSymbolRatio) && Ratio(a.CodeMinSymbolRatio)
        && a.ProseMaxSymbolRatio <= a.CodeMinSymbolRatio;

    private static bool Ratio(double r) => r is >= 0 and <= 1;
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    NumberHandling = JsonNumberHandling.Strict)]
[JsonSerializable(typeof(KeyStatsSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
