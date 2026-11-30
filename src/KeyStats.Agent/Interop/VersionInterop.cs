using System.Runtime.InteropServices;

namespace KeyStats.Agent.Interop;

/// <summary>
/// Informations de version d'un exécutable (<c>version.dll</c>). Lues hors du thread de capture : la lecture touche
/// au fichier.
/// </summary>
internal static unsafe partial class VersionInfo
{
    private const uint FILE_VER_GET_LOCALISED = 0x01;
    private const int NameMax = 128;
    // Tables essayées après celles que déclare le fichier : anglais US en Unicode, puis en Windows-1252, puis neutre.
    private static readonly string[] s_fallbacks = ["040904B0", "040904E4", "000004B0"];

    [LibraryImport("version.dll", EntryPoint = "GetFileVersionInfoSizeExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetFileVersionInfoSizeEx(uint flags, string file, uint* handle);
    [LibraryImport("version.dll", EntryPoint = "GetFileVersionInfoExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetFileVersionInfoEx(uint flags, string file, uint handle, uint length, void* data);
    [LibraryImport("version.dll", EntryPoint = "VerQueryValueW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int VerQueryValue(void* block, string subBlock, void** buffer, uint* length);

    /// <summary>
    /// Nom du produit à afficher : <c>FileDescription</c>, sinon <c>ProductName</c>, de la première table de chaînes
    /// qui en a un ; nul si le fichier n'a pas d'informations de version lisibles.
    /// </summary>
    public static string? ProductName(string path)
    {
        uint ignored;
        uint size = GetFileVersionInfoSizeEx(FILE_VER_GET_LOCALISED, path, &ignored);
        if (size == 0) return null;
        byte[] data = new byte[size];
        fixed (byte* block = data)
        {
            if (GetFileVersionInfoEx(FILE_VER_GET_LOCALISED, path, 0, size, block) == 0) return null;
            foreach (string table in Tables(block))
            {
                if ((Query(block, table, "FileDescription") ?? Query(block, table, "ProductName")) is { } name) return name;
            }
        }
        return null;
    }

    private static List<string> Tables(byte* block)
    {
        var tables = new List<string>();
        ushort* pairs;
        uint length;
        if (VerQueryValue(block, @"\VarFileInfo\Translation", (void**)&pairs, &length) != 0)
        {
            for (uint i = 0; i + 1 < length / sizeof(ushort); i += 2) tables.Add($"{pairs[i]:X4}{pairs[i + 1]:X4}");
        }
        foreach (string table in s_fallbacks)
        {
            if (!tables.Contains(table)) tables.Add(table);
        }
        return tables;
    }

    private static string? Query(byte* block, string table, string key)
    {
        char* text;
        uint length;
        if (VerQueryValue(block, $@"\StringFileInfo\{table}\{key}", (void**)&text, &length) == 0 || length == 0) return null;
        return Clean(new string(text, 0, (int)length));
    }

    /// <summary>Sans caractère de contrôle, espaces retirés, tronqué à <see cref="NameMax"/> ; nul s'il ne reste rien.</summary>
    internal static string? Clean(string raw)
    {
        int nul = raw.IndexOf('\0', StringComparison.Ordinal);
        string text = nul >= 0 ? raw[..nul] : raw;
        text = string.Concat(text.Where(c => !char.IsControl(c))).Trim();
        if (text.Length > NameMax) text = text[..NameMax].TrimEnd();
        return text.Length > 0 ? text : null;
    }
}
