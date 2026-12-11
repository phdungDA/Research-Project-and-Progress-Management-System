using System.Globalization;

namespace Rpms.Wpf.Calls;

/// <summary>
/// Number input that does not depend on the Windows region: in a Vietnamese region "40.5" would otherwise be read
/// as 405.
/// </summary>
public static class NumberText
{
    /// <summary>A weight or score: "40", "40.5" or "40,5"; at most 2 decimals.</summary>
    public static bool TryParseDecimal(string text, out decimal value) =>
        decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
        && decimal.Round(value, 2) == value;

    /// <summary>Whole VND, with or without separators: "500000000", "500,000,000" or "500.000.000".</summary>
    public static bool TryParseMoney(string text, out decimal value) =>
        decimal.TryParse(
            text.Replace(",", string.Empty).Replace(".", string.Empty).Replace(" ", string.Empty),
            NumberStyles.None, CultureInfo.InvariantCulture, out value);

    public static string Money(decimal value) => value.ToString("#,0", CultureInfo.InvariantCulture);

    public static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
