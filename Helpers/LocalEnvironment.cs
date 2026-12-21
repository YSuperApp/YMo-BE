using System.Text.RegularExpressions;

namespace YMo_BE.Helpers;

public static class LocalEnvironment
{
    public static void Load(string directory)
    {
        var path = Path.Combine(directory, ".env");
        if (!File.Exists(path)) return;

        var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var lineNumber = 0;
        foreach (var rawLine in File.ReadLines(path))
        {
            lineNumber++;
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var separator = line.IndexOf('=');
            if (separator <= 0) throw InvalidLine(lineNumber);
            var key = line[..separator].Trim();
            if (!Regex.IsMatch(key, "^[A-Za-z_][A-Za-z0-9_]*$")) throw InvalidLine(lineNumber);
            var value = line[(separator + 1)..].Trim();
            if (value.Length > 0 && value[0] is '\'' or '"')
            {
                if (value.Length < 2 || value[^1] != value[0]) throw InvalidLine(lineNumber);
                value = value[1..^1];
            }
            if (value.Contains('\0')) throw InvalidLine(lineNumber);
            entries[key] = value;
        }
        // Validate the complete file before changing state; deployment settings take precedence.
        var existingKeys = Environment.GetEnvironmentVariables().Keys.Cast<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in entries)
            if (!existingKeys.Contains(key)) Environment.SetEnvironmentVariable(key, value);
    }

    private static FormatException InvalidLine(int number) => new($"Định dạng .env không hợp lệ tại dòng {number}. Cần KEY=value, giá trị có dấu nháy phải đóng đủ.");
}
