using System.Globalization;
using Treasury.BuildingBlocks.Domain;

namespace Treasury.Cashflow.Domain.Reports;

/// <summary>
/// A list of codes typed in a report condition, as on the accounting system's «گزارشات انتخابی» screen («فقط این حساب‌ها»,
/// «به‌جز این حساب‌ها», «برچسب رقم (مثل ۰۵؟؟)», "هر کد حساب‌های زیرمجموعه‌اش را هم شامل می‌شود. چند کد را با ویرگول یا فاصله جدا کنید").
/// Used for the تفصیل codes of payers (docs/domain/treasury-report-filters.md, panel B).
/// Each entry is one of:
/// <list type="bullet">
/// <item>a code — matches that code and every code that starts with it (its sub-codes);</item>
/// <item>a pattern with «؟» or "?" — each one stands for exactly one character, and the code must have the pattern's length;</item>
/// <item>a range "12-20" of whole numbers — matches every numeric code between them, both included.</item>
/// </list>
/// Persian and Arabic digits count as Latin digits; entries are separated by commas («،» or ","), semicolons or spaces.
/// </summary>
public sealed class CodeSet
{
    private readonly List<Func<string, bool>> _tests;

    private CodeSet(List<Func<string, bool>> tests, string text)
    {
        _tests = tests;
        Text = text;
    }

    /// <summary>What the user typed, cleaned; printed with the report's conditions.</summary>
    public string Text { get; }

    /// <summary>Null for an empty text (no condition). Throws <c>Report.CodeListInvalid</c> for an entry it cannot read.</summary>
    public static CodeSet? Parse(string? text)
    {
        var clean = Digits(text ?? string.Empty).Trim();
        if (clean.Length == 0)
        {
            return null;
        }

        var tests = new List<Func<string, bool>>();
        foreach (var entry in clean.Split([',', '،', ';', '؛', ' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
        {
            tests.Add(Entry(entry));
        }

        return new CodeSet(tests, string.Join("، ", clean.Split([',', '،', ';', '؛', ' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)));
    }

    public bool Contains(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var c = Digits(code).Trim();
        return _tests.Exists(t => t(c));
    }

    /// <summary>Persian (۰–۹) and Arabic-Indic (٠–٩) digits as Latin digits; «؟» as "?".</summary>
    public static string Digits(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = chars[i] switch
            {
                >= '۰' and <= '۹' => (char)('0' + (chars[i] - '۰')),
                >= '٠' and <= '٩' => (char)('0' + (chars[i] - '٠')),
                '؟' => '?',
                _ => chars[i],
            };
        }

        return new string(chars);
    }

    private static Func<string, bool> Entry(string entry)
    {
        if (entry.Contains('?', StringComparison.Ordinal))
        {
            var pattern = entry;
            return code => code.Length == pattern.Length && pattern.Zip(code).All(p => p.First == '?' || p.First == p.Second);
        }

        var dash = entry.IndexOf('-', 1);
        if (dash > 0)
        {
            if (!long.TryParse(entry.AsSpan(0, dash), NumberStyles.None, CultureInfo.InvariantCulture, out var from)
                || !long.TryParse(entry.AsSpan(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var to)
                || from > to)
            {
                throw new DomainException("Report.CodeListInvalid", $"Cannot read the range \"{entry}\": write it as 12-20.");
            }

            return code => long.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= from && n <= to;
        }

        if (entry.Contains('-', StringComparison.Ordinal))
        {
            throw new DomainException("Report.CodeListInvalid", $"Cannot read \"{entry}\".");
        }

        return code => code.StartsWith(entry, StringComparison.Ordinal);
    }
}
