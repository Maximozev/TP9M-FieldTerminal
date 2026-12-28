using SPTarkov.Server.Core.Models.Spt.Mod;

namespace FieldTerminal.Server;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.maximozev.fieldterminal.server";
    public string Name { get; init; } = "FieldTerminal";
    public string Author { get; init; } = "Maximozev";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("1.0.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/Maximozev/TP9M-FieldTerminal";
    public string License { get; init; } = "MIT";
}
