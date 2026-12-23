using System.Reflection;

namespace FwAssist.App.Browser;

internal static class BuildInfo
{
    /// <summary>What INFO shows as the version: the build of the test site.</summary>
    public static string Version { get; } =
        typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "web";
}
