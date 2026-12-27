namespace Flenta.Infrastructure.Configuration;

public static class LocalEnvironment
{
    // .env.local holds personal overrides, .env the shared local setup. Only the first one found is used.
    private static readonly string[] FileNames = [".env.local", ".env"];

    public const string DisableVariable = "FLENTA_DISABLE_LOCAL_ENV";

    /// <summary>Copies local settings into the process environment without replacing variables that are already set.</summary>
    public static void Load(string directory)
    {
        // Tests set this switch so that personal settings can never reach them.
        if (Environment.GetEnvironmentVariable(DisableVariable) == "true") return;
        foreach (var (key, value) in Read(directory))
            Environment.SetEnvironmentVariable(key.Replace(":", "__"), value);
    }

    // Load simple KEY=value entries only. Never execute shell expressions.
    public static Dictionary<string, string?> Read(string directory)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (Find(directory) is not { } path) return values;
        foreach (var line in File.ReadLines(path))
        {
            var pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || pair[1].Length == 0 || pair[0].StartsWith('#')) continue;
            if (!pair[0].Contains("__") && pair[0] is not ("ASPNETCORE_ENVIRONMENT" or "ASPNETCORE_URLS")) continue;
            if (Environment.GetEnvironmentVariable(pair[0]) != null) continue;
            var value = pair[1];
            if (value.Length >= 2 && value[0] == value[^1] && value[0] is '\'' or '"') value = value[1..^1];
            values[pair[0].Replace("__", ":")] = value;
        }
        return values;
    }

    // Looks from the starting folder up to the one with the solution, never above the repository.
    private static string? Find(string directory)
    {
        for (var folder = new DirectoryInfo(directory); folder is not null; folder = folder.Parent)
        {
            if (FileNames.Select(name => Path.Combine(folder.FullName, name)).FirstOrDefault(File.Exists) is { } path) return path;
            if (folder.Exists && folder.EnumerateFiles("*.sln").Any()) return null;
        }
        return null;
    }
}
