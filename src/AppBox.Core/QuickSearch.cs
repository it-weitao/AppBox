using System.Globalization;
using System.Text.RegularExpressions;

namespace AppBox.Core;

public static class QuickSearch
{
    public static string Key(string name)
    {
        if (!name.Any(c => c is >= '\u4e00' and <= '\u9fff')) return name;
        return name + "\n" + NPinyin.Pinyin.GetPinyin(name).Replace(" ", "") + "\n" + NPinyin.Pinyin.GetInitials(name);
    }
    public static string? Calculate(string query)
    {
        var text = query.Trim().TrimStart('=');
        if (text.Length is 0 or > 128 || !Regex.IsMatch(text, @"^[0-9.+*/() \-]+$") ||
            !text.Any(c => "+-*/".Contains(c))) return null;
        try
        {
            using var table = new System.Data.DataTable { Locale = CultureInfo.InvariantCulture };
            var n = Convert.ToDouble(table.Compute(text, ""), CultureInfo.InvariantCulture);
            return double.IsFinite(n) ? n.ToString("G14", CultureInfo.InvariantCulture) : null;
        }
        catch (Exception e) when (e is System.Data.DataException or ArithmeticException or FormatException or ArgumentException or InvalidCastException) { return null; }
    }
    public static IEnumerable<string> LocalFiles(string query, CancellationToken token)
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(profile, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4,
            IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System };
        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root)) continue;
            foreach (var path in Directory.EnumerateFileSystemEntries(root, "*", options).Take(6000))
            {
                token.ThrowIfCancellationRequested();
                if (Key(Path.GetFileName(path)).Contains(query, StringComparison.OrdinalIgnoreCase)) yield return path;
            }
        }
    }
}
