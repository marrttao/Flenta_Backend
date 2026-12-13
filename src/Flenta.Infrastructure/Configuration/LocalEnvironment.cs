namespace Flenta.Infrastructure.Configuration;

public static class LocalEnvironment
{
    // Load simple KEY=value entries only. Never execute shell expressions.
    public static Dictionary<string, string?> Read(string contentRoot)
    {
        var root = new DirectoryInfo(contentRoot);
        var path = Path.Combine(root.FullName, ".env");
        if (!File.Exists(path) && (root.Name == "Flenta.Api" || root.Name == "Flenta.Infrastructure") && root.Parent?.Name == "src" && root.Parent.Parent != null)
            path = Path.Combine(root.Parent.Parent.FullName, ".env");
        if (!File.Exists(path)) return [];
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(path))
        {
            var pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || pair[1].Length == 0 || pair[0].StartsWith('#')) continue;
            if (pair[0].Split("__")[0] is not ("Supabase" or "Admin" or "Banking" or "Didit" or "Cors")) continue;
            if (Environment.GetEnvironmentVariable(pair[0]) != null) continue;
            var value = pair[1];
            if (value.Length >= 2 && value[0] == value[^1] && value[0] is '\'' or '"') value = value[1..^1];
            values[pair[0].Replace("__", ":")] = value;
        }
        return values;
    }
}
