using SPTarkov.Server.Core.Models.Spt.Mod;

namespace FieldTerminal.Server;

public record ModMetadata : IModMetadata
{
    /// <summary>The same as the id of the plugin: the game's part asks for the server's part by it.</summary>
    public string ModGuid { get; init; } = "com.maximozev.fieldterminal";
    public string Name { get; init; } = "FieldTerminal";
    public string Author { get; init; } = "Maximozev";
    public List<string>? Contributors { get; init; } = ["JoelHauser"];
    /// <summary>Written out here: the Forge reads it from the DLL without running it. tools/package.py checks that it is the same everywhere.</summary>
    public SemanticVersioning.Version Version { get; init; } = new("1.1.1");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.0");
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/JoelHauser/TP9M-FieldTerminal";
    public string License { get; init; } = "MIT";
}
