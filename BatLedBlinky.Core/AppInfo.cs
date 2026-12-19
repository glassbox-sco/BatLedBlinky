using System;
using System.Reflection;

namespace BatLedBlinky.Core;

/// <summary>Name, author and version shown on the About tab.</summary>
public static class AppInfo
{
    public const string Name = "BatLedBlinky";
    public const string Author = "Calum Roberts";
    public const string BuiltWith = "Built with Claude, an AI model made by Anthropic";
    public const string Stage = "beta";
    public const int YearMade = 2026;
    public const string Description =
        "BatLedBlinky connects RetroBat to LEDBlinky. When a game starts or stops, it tells LEDBlinky which game " +
        "it is, so your arcade buttons light in the colours you set up in LEDBlinky.";

    // If the GitHub repository is renamed, change these two lines.
    public const string RepositoryUrl = "https://github.com/glassbox-sco/BatLedBlinky";
    public const string WebsiteUrl = "https://glassbox-sco.github.io/BatLedBlinky/";
    public static string IssuesUrl => RepositoryUrl + "/issues";

    public static string Copyright => "\u00a9 " + YearMade + " " + Author;

    /// <summary>The version set in Directory.Build.props, without the build metadata the SDK appends.</summary>
    public static string GetVersion(Assembly assembly)
    {
        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info)) return info.Split('+')[0];
        var v = assembly.GetName().Version;
        return v == null ? "unknown" : $"{v.Major}.{v.Minor}.{v.Build}";
    }

    public static string Version => GetVersion(Assembly.GetEntryAssembly() ?? typeof(AppInfo).Assembly);
}
