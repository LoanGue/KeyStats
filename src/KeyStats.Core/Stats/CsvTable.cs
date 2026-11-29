using System.Globalization;
using System.Text;

namespace KeyStats.Core.Stats;

/// <summary>
/// Fichier CSV tel que l'ouvre un tableur réglé en français : séparateur <c>;</c>, virgule décimale, UTF-8 avec
/// BOM, fins de ligne CRLF. Un champ qui contient <c>;</c>, un guillemet ou un saut de ligne est mis entre
/// guillemets ; un texte qui commence comme une formule (<c>= + - @</c>, tabulation, retour chariot) est précédé d'une apostrophe.
/// Le fichier se construit en mémoire (<see cref="ToBytes"/>), ou s'écrit au fil de l'eau dans un <see cref="TextWriter"/>.
/// </summary>
public sealed class CsvTable
{
    private readonly TextWriter _text;
    private readonly int _columns;
    private int _cell;

    public CsvTable(params string[] headers)
        : this(new StringWriter(CultureInfo.InvariantCulture), headers)
    {
    }

    /// <summary>Table écrite directement dans <paramref name="writer"/>, sans copie en mémoire ; le BOM revient à l'appelant.</summary>
    public CsvTable(TextWriter writer, params string[] headers)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(headers);
        _text = writer;
        _columns = headers.Length;
        foreach (string h in headers) Text(h);
    }

    public CsvTable Text(string? value)
    {
        string v = value ?? "";
        if (v.Length > 0 && v[0] is '=' or '+' or '-' or '@' or '\t' or '\r') v = "'" + v;
        if (v.AsSpan().IndexOfAny(";\"\r\n") >= 0) v = "\"" + v.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        return Cell(v);
    }

    public CsvTable Number(long value) => Cell(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Nombre arrondi à <paramref name="decimals"/> chiffres, virgule décimale ; vide pour null.</summary>
    public CsvTable Number(double? value, int decimals = 1) =>
        // Format invariant, puis virgule : le résultat ne dépend pas des cultures installées.
        Cell(value is { } v ? v.ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture).Replace('.', ',') : "");

    /// <summary>Le fichier, BOM compris.</summary>
    public byte[] ToBytes()
    {
        if (_cell != 0) throw new InvalidOperationException("Ligne incomplète.");
        if (_text is not StringWriter memory) throw new InvalidOperationException("Table écrite dans un flux.");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(memory.ToString())];
    }

    private CsvTable Cell(string v)
    {
        if (_cell > 0) _text.Write(';');
        _text.Write(v);
        if (++_cell == _columns)
        {
            _text.Write("\r\n");
            _cell = 0;
        }
        return this;
    }
}
