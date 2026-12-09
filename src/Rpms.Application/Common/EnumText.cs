using System.Text.Json;

namespace Rpms.Application.Common;

/// <summary>Converts status/category enums to and from the API text form (<c>UnderReview</c> ⇄ <c>UNDER_REVIEW</c>, SRS 7.1).</summary>
public static class EnumText
{
    public static string ToApi<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        JsonNamingPolicy.SnakeCaseUpper.ConvertName(value.ToString());

    /// <summary>Parses "PUBLISHED" or "UNDER_REVIEW" (case-insensitive); used for query-string filters.</summary>
    public static bool TryParse<TEnum>(string? text, out TEnum value)
        where TEnum : struct, Enum
    {
        value = default;
        return !string.IsNullOrWhiteSpace(text)
               && Enum.TryParse(text.Replace("_", string.Empty), ignoreCase: true, out value)
               && Enum.IsDefined(value)
               && !text.Contains(',')
               && !char.IsDigit(text.Trim()[0]);
    }
}
