using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rpms.Infrastructure.Persistence;

/// <summary>Converts PascalCase names to the snake_case names used by the SRS.</summary>
public static partial class SnakeCase
{
    /// <summary>"CoiConfirmedAt" → "coi_confirmed_at".</summary>
    public static string ToLower(string name) => WordBoundary().Replace(name, "$1_$2").ToLowerInvariant();

    /// <summary>"UnderReview" → "UNDER_REVIEW".</summary>
    public static string ToUpper(string name) => WordBoundary().Replace(name, "$1_$2").ToUpperInvariant();

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex WordBoundary();
}

/// <summary>
/// Stores enums as upper snake case strings, e.g. ProposalStatus.UnderReview → "UNDER_REVIEW",
/// so the database uses the exact status names of the SRS.
/// </summary>
public sealed class UpperSnakeEnumConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => ToProvider(value),
    value => FromProvider(value))
    where TEnum : struct, Enum
{
    private static readonly Dictionary<TEnum, string> ToName =
        Enum.GetValues<TEnum>().ToDictionary(v => v, v => SnakeCase.ToUpper(v.ToString()));

    private static readonly Dictionary<string, TEnum> FromName =
        ToName.ToDictionary(p => p.Value, p => p.Key);

    public static string ToProvider(TEnum value) => ToName[value];

    public static TEnum FromProvider(string value) =>
        FromName.TryGetValue(value, out var result)
            ? result
            : throw new InvalidOperationException($"'{value}' is not a valid {typeof(TEnum).Name} value.");
}
