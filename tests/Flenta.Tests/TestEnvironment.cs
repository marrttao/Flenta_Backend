using System.Runtime.CompilerServices;
using Flenta.Infrastructure.Configuration;

namespace Flenta.Tests;

internal static class TestEnvironment
{
    // Hosts started by tests must not read the developer's .env files or reach real services.
    [ModuleInitializer]
    internal static void IgnoreLocalSettings() => Environment.SetEnvironmentVariable(LocalEnvironment.DisableVariable, "true");
}
