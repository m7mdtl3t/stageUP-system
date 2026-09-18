using System.Text.RegularExpressions;
using VivuqeQRSystem.Models;

namespace VivuqeQRSystem.Helpers;

public static class QuickGuestListParser
{
    // Accept numbers before or after a name, including +20 and spaces inside a number.
    private static readonly Regex PhonePattern = new(
        @"(?<!\d)\+?\d(?:[\s\u00a0]*\d){5,14}(?!\d)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(250));

    private static readonly Regex LeadingListNumber = new(
        @"^\s*\d+[.)]\s*", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static List<QuickGuestImportRow> Parse(string? text)
    {
        var rows = new List<QuickGuestImportRow>();
        QuickGuestImportRow? pendingName = null;
        QuickGuestImportRow? pendingPhone = null;

        var lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].Trim();
            if (line.Length == 0) continue;

            MatchCollection matches;
            try { matches = PhonePattern.Matches(line); }
            catch (RegexMatchTimeoutException)
            {
                rows.Add(new QuickGuestImportRow { LineNumber = index + 1, Name = line, Error = "Could not read this line." });
                continue;
            }

            if (matches.Count > 1)
            {
                FlushPending();
                rows.Add(new QuickGuestImportRow
                {
                    LineNumber = index + 1,
                    Name = CleanName(PhonePattern.Replace(line, string.Empty)),
                    Error = "More than one phone number on this line. Split it into separate lines."
                });
                continue;
            }

            var match = matches.Count == 1 ? matches[0] : null;
            var name = CleanName(match == null ? line : line.Remove(match.Index, match.Length));
            var phone = match == null ? null : NormalizePhone(match.Value);
            var row = new QuickGuestImportRow { LineNumber = index + 1, Name = name, Phone = phone };

            if (name.Length > 0 && phone != null)
            {
                FlushPending();
                rows.Add(row);
            }
            else if (name.Length > 0)
            {
                if (pendingPhone != null)
                {
                    row.Phone = pendingPhone.Phone;
                    rows.Add(row);
                    pendingPhone = null;
                }
                else
                {
                    if (pendingName != null) rows.Add(pendingName);
                    pendingName = row;
                }
            }
            else if (phone != null)
            {
                if (pendingName != null)
                {
                    pendingName.Phone = phone;
                    rows.Add(pendingName);
                    pendingName = null;
                }
                else
                {
                    if (pendingPhone != null)
                    {
                        pendingPhone.Error = "This phone has no name. Add the name beside it.";
                        rows.Add(pendingPhone);
                    }
                    pendingPhone = row;
                }
            }
        }

        FlushPending();

        foreach (var row in rows)
        {
            if (row.Name.Length == 0)
                row.Error ??= "A guest name is required.";
            else if (row.Name.Length > 200)
                row.Error ??= "Guest name is too long (maximum 200 characters).";
            else if (row.Phone == null)
                row.Warning = "No phone number. The guest can still be added.";
            else if (!PhoneNumberNormalizer.IsValidForCheckIn(row.Phone))
                row.Warning = "Phone number looks incomplete or invalid. Add now and correct it before sending.";
        }

        foreach (var group in rows.Where(row => row.Phone != null && row.Error == null)
                     .GroupBy(row => row.Phone).Where(group => group.Count() > 1))
        {
            foreach (var row in group)
                row.Warning = string.IsNullOrEmpty(row.Warning)
                    ? "Repeated phone in this pasted list. Review if intentional."
                    : row.Warning + " Repeated phone in this pasted list. Review if intentional.";
        }

        return rows;

        void FlushPending()
        {
            if (pendingName != null)
            {
                rows.Add(pendingName);
                pendingName = null;
            }
            if (pendingPhone != null)
            {
                pendingPhone.Error = "This phone has no name. Add the name beside it.";
                rows.Add(pendingPhone);
                pendingPhone = null;
            }
        }
    }

    private static string CleanName(string value)
    {
        value = LeadingListNumber.Replace(value, string.Empty);
        return value.Replace("✅", string.Empty)
            .Replace("\u200e", string.Empty).Replace("\u200f", string.Empty)
            .Replace("\u2060", string.Empty)
            .Trim(' ', '\t', '\u00a0', '-', ':', ';', '.', '،');
    }

    private static string? NormalizePhone(string value)
    {
        var local = PhoneNumberNormalizer.Normalize(value);
        return PhoneNumberNormalizer.NormalizeForCheckIn(local);
    }
}
