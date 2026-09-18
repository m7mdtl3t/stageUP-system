namespace VivuqeQRSystem.Helpers;

public static class PhoneNumberNormalizer
{
    private static readonly Dictionary<char, char> ArabicDigits = new()
    {
        ['٠'] = '0', ['١'] = '1', ['٢'] = '2', ['٣'] = '3', ['٤'] = '4',
        ['٥'] = '5', ['٦'] = '6', ['٧'] = '7', ['٨'] = '8', ['٩'] = '9'
    };

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        var converted = new string(value.Trim().Select(c => ArabicDigits.TryGetValue(c, out var digit) ? digit : c).ToArray());
        var digits = new string(converted.Where(char.IsDigit).ToArray());

        if (digits.StartsWith("0020") && digits.Length > 4)
            digits = digits[2..];
        if (digits.StartsWith("20") && digits.Length == 12)
            digits = "0" + digits[2..];
        if (digits.Length == 10 && digits.StartsWith('1'))
            digits = "0" + digits;

        return digits;
    }

    public static bool IsValid(string normalized) => normalized.Length is >= 10 and <= 15;

    public static bool IsValidForCheckIn(string? normalized) =>
        !string.IsNullOrEmpty(normalized)
        && IsValid(normalized)
        && (!normalized.StartsWith("20", StringComparison.Ordinal) || normalized.Length == 12);

    public static string? NormalizeForCheckIn(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        var converted = new string(value.Trim().Select(c => ArabicDigits.TryGetValue(c, out var digit) ? digit : c).ToArray());
        var normalized = new string(converted.Where(char.IsDigit).ToArray());
        if (normalized.StartsWith("00", StringComparison.Ordinal))
            normalized = normalized[2..];
        if (normalized.StartsWith('0'))
            normalized = "2" + normalized;

        return normalized.Length == 0 ? null : normalized;
    }
}
