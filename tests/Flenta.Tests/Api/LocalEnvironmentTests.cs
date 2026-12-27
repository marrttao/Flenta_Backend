using Flenta.Infrastructure.Configuration;

namespace Flenta.Tests.Api;

public sealed class LocalEnvironmentTests
{
    [Fact]
    public void Reads_backend_settings_from_repository_root_without_loading_other_keys()
    {
        var directory = Directory.CreateTempSubdirectory();
        var file = Path.Combine(directory.FullName, ".env");
        var personal = Path.Combine(directory.FullName, ".env.local");
        try
        {
            File.WriteAllText(file, "# Settings\nSupabase__Example='value=123'\nCors__Example=origin\nOTHER=ignored\n");
            foreach (var project in new[] { "Flenta.Api", "Flenta.Infrastructure" })
            {
                var values = LocalEnvironment.Read(Path.Combine(directory.FullName, "src", project));
                Assert.Equal("value=123", values["Supabase:Example"]);
                Assert.Equal("origin", values["Cors:Example"]);
                Assert.DoesNotContain("OTHER", values.Keys);
            }
            File.WriteAllText(personal, "Telegram__Example=personal\nCors__Example=\n");
            var overrides = LocalEnvironment.Read(directory.FullName);
            Assert.Equal("personal", overrides["Telegram:Example"]);
            Assert.Single(overrides);
        }
        finally
        {
            File.Delete(file);
            File.Delete(personal);
            directory.Delete();
        }
    }
}
