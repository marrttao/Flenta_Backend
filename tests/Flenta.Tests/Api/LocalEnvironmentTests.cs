using Flenta.Infrastructure.Configuration;

namespace Flenta.Tests.Api;

public sealed class LocalEnvironmentTests
{
    [Fact]
    public void Reads_backend_settings_from_repository_root_without_loading_other_keys()
    {
        var directory = Directory.CreateTempSubdirectory();
        var file = Path.Combine(directory.FullName, ".env");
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
        }
        finally
        {
            File.Delete(file);
            directory.Delete();
        }
    }
}
