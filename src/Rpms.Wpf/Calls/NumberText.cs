using System.Globalization;
using System.Text.RegularExpressions;

namespace Rpms.Wpf.Calls;

/// <summary>
/// Number input that does not depend on the Windows region: in a Vietnamese region "40.5" would otherwise be read
/// as 405.
/// </summary>
public static partial class NumberText
{
    /// <summary>A weight or score: "40", "40.5" or "40,5"; at most 2 decimals.</summary>
    public static bool TryParseDecimal(string text, out decimal value) =>
        decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
        && decimal.Round(value, 2) == value;

    /// <summary>
    /// VND with or without separators: "500000000", "500,000,000" or "500.000.000". A last group of 1 or 2 digits is
    /// a decimal part ("100.50"), so pasting "500,000,000.00" does not multiply the amount by 100.
    /// </summary>
    public static bool TryParseMoney(string text, out decimal value)
    {
        value = 0;
        var match = MoneyPattern().Match(text.Replace(" ", string.Empty));
        if (!match.Success)
        {
            return false;
        }

        var whole = match.Groups["whole"].Value.Replace(",", string.Empty).Replace(".", string.Empty);
        var fraction = match.Groups["fraction"] is { Success: true } group ? "." + group.Value : string.Empty;
        return decimal.TryParse(whole + fraction, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    public static string Money(decimal value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);

    public static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^(?<whole>\d+|\d{1,3}([.,]\d{3})+)([.,](?<fraction>\d{1,2}))?$")]
    private static partial Regex MoneyPattern();
}
