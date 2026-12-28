using System.Reflection;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace FieldTerminal.Server;

public record ModMetadata : IModMetadata
{
    /// <summary>The same as the id of the plugin: the game's part asks for the server's part by it.</summary>
    public string ModGuid { get; init; } = "com.maximozev.fieldterminal";
    public string Name { get; init; } = "FieldTerminal";
    public string Author { get; init; } = "Maximozev";
    public List<string>? Contributors { get; init; } = ["JoelHauser"];
    /// <summary>The number in Directory.Build.props, so that it is written down once.</summary>
    public SemanticVersioning.Version Version { get; init; } = new(typeof(ModMetadata).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion);
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/Maximozev/TP9M-FieldTerminal";
    public string License { get; init; } = "MIT";
}
