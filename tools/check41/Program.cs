// Checks a built plugin against an SPT 4.1 folder without starting the game: everything that the compiler cannot see.
//   dotnet run -c Release --project tools/check41 -- "H:\SPT4.1.X" [folder of an unpacked Dynamic Maps release ...]
// It only reads. It says nothing about how things look or whether the timing is right; that needs a raid.
#nullable enable
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

string root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "Directory.Build.props"))) root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("not inside the repository");
string source = Path.Combine(root, "src", "FieldTerminal"), built = Path.Combine(source, "bin", "Release", "TP9M-FieldTerminal");
string game = args[0], data = Path.Combine(game, "EscapeFromTarkov_Data"), managed = Path.Combine(data, "Managed"), bepInEx = Path.Combine(game, "BepInEx", "core");
int good = 0, bad = 0;
void Check(bool fine, string what) { if (fine) good++; else { bad++; Console.WriteLine("  BAD  " + what); } }
void Part(string name, Action run)
{
    (int g, int b) = (good, bad);
    try { run(); } catch (Exception e) { bad++; Console.WriteLine($"  BAD  {name}: {e}"); }
    Console.WriteLine($"{name}: {good - g} right, {bad - b} wrong");
}

var resolver = new DefaultAssemblyResolver();
foreach (string old in resolver.GetSearchDirectories()) resolver.RemoveSearchDirectory(old);
foreach (string folder in new[] { managed, bepInEx, built }) resolver.AddSearchDirectory(folder);
AssemblyDefinition Read(string file) => AssemblyDefinition.ReadAssembly(file, new ReaderParameters { AssemblyResolver = resolver });
AssemblyDefinition plugin = Read(Path.Combine(built, "FieldTerminal.dll")), eft = Read(Path.Combine(managed, "Assembly-CSharp.dll"));
IEnumerable<TypeDefinition> All(AssemblyDefinition a) => a.MainModule.GetTypes();
TypeDefinition Own(string name) => All(plugin).First(t => t.Name == name);

Part("Members of the game, Unity and BepInEx that the plugin uses", () =>
{
    foreach (string file in new[] { "FieldTerminal.dll", "FieldTerminal.Core.dll" })
    foreach (MemberReference member in Read(Path.Combine(built, file)).MainModule.GetMemberReferences())
    {
        // Its own generic types are referred to in the same way as those of others.
        if (member.DeclaringType is ArrayType || member.DeclaringType.GetElementType() is TypeDefinition) continue;
        IMemberDefinition? there = null;
        try { there = member is MethodReference m ? m.Resolve() : member is FieldReference f ? f.Resolve() : null; }
        catch (AssemblyResolutionException e) { Check(false, $"{member.FullName}: {e.Message}"); continue; }
        bool open = there is MethodDefinition method ? method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly : there is FieldDefinition field && (field.IsPublic || field.IsFamily);
        Check(open, $"{member.FullName} {(there == null ? "is not there" : "is not public")}");
    }
});

Part("Harmony patches", () =>
{
    void Fits(TypeDefinition target, string method, MethodDefinition ours)
    {
        MethodDefinition[] found = target.Methods.Where(m => m.Name == method).ToArray();
        Check(found.Length == 1 && found[0].HasBody, $"{target.FullName}.{method} is declared there {found.Length} times");
        if (found.Length != 1) return;
        foreach (ParameterDefinition p in ours.Parameters.Where(p => !p.Name.StartsWith("__", StringComparison.Ordinal)))
            Check(found[0].Parameters.Any(t => t.Name == p.Name && t.ParameterType.FullName.TrimEnd('&') == p.ParameterType.FullName.TrimEnd('&')), $"{ours.Name}: {method} has no {p.ParameterType.Name} {p.Name}");
        if (ours.Parameters.FirstOrDefault(p => p.Name == "__result") is { } result)
            Check(found[0].ReturnType.FullName == result.ParameterType.FullName.TrimEnd('&'), $"{ours.Name}: {method} returns {found[0].ReturnType.FullName}");
        if (ours.Parameters.FirstOrDefault(p => p.Name == "__instance") is { } self)
        {
            TypeDefinition? type = target;
            while (type != null && type.FullName != self.ParameterType.FullName) type = type.BaseType?.Resolve();
            Check(type != null, $"{ours.Name}: {target.Name} is no {self.ParameterType.Name}");
        }
    }
    foreach (TypeDefinition type in All(plugin))
    foreach (CustomAttribute patch in type.CustomAttributes.Where(a => a.AttributeType.Name == "HarmonyPatch"))
        foreach (MethodDefinition ours in type.Methods.Where(m => m.Name is "Prefix" or "Postfix"))
            Fits(((TypeReference)patch.ConstructorArguments[0].Value).Resolve(), (patch.ConstructorArguments.Count > 2 && (int)patch.ConstructorArguments[2].Value == 1 ? "get_" : "") + (string)patch.ConstructorArguments[1].Value, ours); // 1: a property is read
    // The ones that are patched one by one, as they are written.
    foreach (string file in new[] { "HandRequests", "PdaMouse" })
    {
        MatchCollection calls = Regex.Matches(File.ReadAllText(Path.Combine(source, file + ".cs")), @"\bTry\(harmony, (?:typeof\((.+?)\)|(gun)), nameof\((?:\w+\.)*(\w+)\), nameof\((\w+)\)\)");
        Check(calls.Count == (file == "PdaMouse" ? 4 : 20), $"{file} has {calls.Count} patches now: look whether this check still finds all of them, and change the number");
        foreach (Match call in calls)
        {
            string target = call.Groups[2].Success ? "Player/FirearmController" : call.Groups[1].Value.Replace('.', '/');
            TypeDefinition type = All(eft).First(t => t.FullName == "EFT." + target || t.FullName == target);
            Fits(type, call.Groups[3].Value, Own(file).Methods.First(m => m.Name == call.Groups[4].Value));
        }
    }
    MatchCollection items = Regex.Matches(File.ReadAllText(Path.Combine(source, "CarriedPda.cs")), @"\bTry\(harmony, typeof\((.+?)\), nameof\((?:\w+\.)*(\w+)\), .*?nameof\((\w+)\)\)");
    Check(items.Count == 14, $"the PDA as an item has {items.Count} patches now: look whether this check still finds all of them, and change the number");
    foreach (Match call in items)
        Fits(All(eft).First(t => t.FullName == call.Groups[1].Value || t.Name == call.Groups[1].Value), call.Groups[2].Value, Own("PdaInInventory").Methods.First(m => m.Name == call.Groups[3].Value));
    MatchCollection wear = Regex.Matches(File.ReadAllText(Path.Combine(source, "PdaWear.cs")), @"\bTry\(harmony, typeof\((.+?)\), nameof\((?:\w+\.)*(\w+)\), .*?nameof\((\w+)\)\)");
    Check(wear.Count == 4, $"the PDA's wear has {wear.Count} patches now: look whether this check still finds all of them, and change the number");
    foreach (Match call in wear)
        Fits(All(eft).First(t => t.FullName == call.Groups[1].Value || t.Name == call.Groups[1].Value), call.Groups[2].Value, Own("PdaWear").Methods.First(m => m.Name == call.Groups[3].Value));
});

Part("Names that are only looked up at run time", () =>
{
    void Field(string type, string name, string kind)
    {
        FieldDefinition? field = All(eft).First(t => t.FullName == type).Fields.FirstOrDefault(f => f.Name == name);
        Check(field?.FieldType.Name == kind, $"{type}.{name} is {field?.FieldType.FullName ?? "not there"}");
    }
    Field("EFT.Player", "_playerSounds", "Sounds");
    Field("EFT.Player", "_firstPersonLeftHand", "Single");
    Field("EFT.UI.CameraImage", "_renderTexture", "RenderTexture");
    Field("EFT.UI.ItemSpecificationPanel", "_item", "Item");
    void Named(string type, string name, string kind)
    {
        FieldDefinition? field = All(eft).First(t => t.Name == type).Fields.FirstOrDefault(f => f.Name == name);
        Check(field?.FieldType.Name == kind, $"{type}.{name} is {field?.FieldType.FullName ?? "not there"}");
    }
    Named("DistantShadow", "_opticCamera", "Camera");
    foreach (string buffer in new[] { "_enableOpticKeywordsCmdBuf", "_disableOpticKeywordsCmdBuf", "_computeMaskOpticCmdBuf" }) Named("DistantShadow", buffer, "CommandBuffer");
    Named("AmbientLight", "_cameras", "Dictionary`2");
    MethodDefinition set = All(eft).First(t => t.FullName == "EFT.GamePlayerOwner").Methods.Single(m => m.Name == "SetIgnoreInput");
    FieldReference[] written = set.Body.Instructions.Where(i => i.OpCode == OpCodes.Stsfld).Select(i => (FieldReference)i.Operand).ToArray();
    Check(written.Length == 1 && written[0].FieldType.FullName == "System.Boolean" && set.Parameters.Count == 1, $"SetIgnoreInput writes {string.Join(", ", written.Select(f => f.FullName))}");
    MethodDefinition commands = All(eft).First(t => t.FullName == "EFT.GamePlayerOwner").Methods.Single(m => m.Name == "CanTranslateCommand");
    Check(written.Length == 1 && commands.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldsfld && ((FieldReference)i.Operand).FullName == written[0].FullName), "what SetIgnoreInput writes does not stop the player's commands");
});

Part("Shaders and sounds in the game's files", () =>
{
    string[] shaders = Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\"))
        .SelectMany(f => Regex.Matches(File.ReadAllText(f), "(?:Shader\\.Find\\(|ShaderName = )\"(.+?)\"").Cast<Match>()).Select(m => m.Groups[1].Value).Distinct().ToArray();
    // Latin 1 keeps every byte, so a text search works on the whole file.
    string files = string.Concat(new[] { "globalgamemanagers.assets", "resources.assets", @"Resources\unity_builtin_extra" }.Select(f => Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(Path.Combine(data, f)))));
    Check(shaders.Length >= 5, $"only {shaders.Length} shaders found in the sources");
    foreach (string shader in shaders) // with its length in front of it, so not only as a part of another name
        Check(files.Contains((char)shader.Length + "\0\0\0" + shader), $"no shader {shader}");
    foreach (string bundle in new[] { "item_medkit_ai", "item_medkit_grizzly" })
        Check(File.Exists(Path.Combine(data, "StreamingAssets/Windows/assets/content/audio/weapons/usable_items", bundle + ".bundle")), $"no sounds {bundle}");
});

// From here on the plugin's own code runs, on the desktop's .NET Framework instead of the game's Mono.
AppDomain.CurrentDomain.AssemblyResolve += (_, wanted) => new[] { built, managed, bepInEx }
    .Select(f => Path.Combine(f, new AssemblyName(wanted.Name).Name + ".dll")).Where(File.Exists).Select(Assembly.LoadFrom).FirstOrDefault();
const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
Assembly live = Assembly.LoadFrom(Path.Combine(built, "FieldTerminal.dll"));

Part("Files inside the plugin, read by the plugin", () =>
{
    string[] inside = live.GetManifestResourceNames();
    string[] onDisk = Directory.GetFiles(Path.Combine(root, "assets", "model"), "*.*", SearchOption.AllDirectories).Where(f => Path.GetFileName(Path.GetDirectoryName(f)!) == "build" && Path.GetExtension(f) is ".mesh" or ".tex")
        .Concat(Directory.GetFiles(Path.Combine(root, "assets", "screen"), "*.png")).Concat(Directory.GetFiles(Path.Combine(root, "assets", "sounds"), "pda_*.wav")).Select(Path.GetFileName).ToArray()!;
    foreach (string file in onDisk) Check(inside.Contains(file), $"{file} is not in the plugin");
    foreach (string name in Directory.GetFiles(source, "*.cs").SelectMany(f => Regex.Matches(File.ReadAllText(f), "\"(\\w+\\.png)\"").Cast<Match>()).Select(m => m.Groups[1].Value)) Check(inside.Contains(name), $"{name} is asked for and not in the plugin");
    Type model = live.GetType("FieldTerminal.DeviceModel", true)!;
    foreach (string name in inside)
    {
        using Stream stream = live.GetManifestResourceStream(name)!;
        var bytes = new byte[Math.Min(stream.Length, 16)];
        _ = stream.Read(bytes, 0, bytes.Length);
        if (name.EndsWith(".mesh", StringComparison.Ordinal) && (name.StartsWith("pda_battery", StringComparison.Ordinal) || name.StartsWith("pda_usb_", StringComparison.Ordinal)))
        {
            object shape = model.GetMethod("ReadShape", Any)!.Invoke(null, new object[] { name })!;
            int points = ((float[])shape.GetType().GetProperty("Points", Any)!.GetValue(shape)!).Length / 8;
            var corners = (int[])shape.GetType().GetProperty("Corners", Any)!.GetValue(shape)!;
            Check(points > 20 && corners.Length % 3 == 0 && corners.All(c => c < points), $"{name} has {points} points and {corners.Length} corners");
        }
        else if (name.EndsWith(".mesh", StringComparison.Ordinal))
        {
            var shapes = (Array)model.GetMethod("ReadShapes", Any)!.Invoke(null, new object[] { name })!;
            string[] parts = shapes.Cast<object>().Select(s => (string)s.GetType().GetProperty("Name", Any)!.GetValue(s)!).ToArray();
            Check(new[] { "Body", "Power", "Pad", "Ok", "LedRed", "LedGreen" }.All(parts.Contains), $"{name} has the parts {string.Join(", ", parts)}");
        }
        else if (name.EndsWith(".tex", StringComparison.Ordinal))
        {
            object picture = model.GetMethod("ReadPicture", Any)!.Invoke(null, new object[] { name })!;
            T Value<T>(string of) => (T)picture.GetType().GetProperty(of, Any)!.GetValue(picture)!;
            (int width, int height, int block, long size) = (Value<int>("Width"), Value<int>("Height"), picture.GetType().GetProperty("Kind", Any)!.GetValue(picture)!.ToString() == "DXT1" ? 8 : 16, 0L);
            for (int w = width, h = height; ; w = Math.Max(1, w / 2), h = Math.Max(1, h / 2)) { size += (long)((w + 3) / 4) * ((h + 3) / 4) * block; if (w == 1 && h == 1) break; }
            Check(Value<byte[]>("Data").Length == size, $"{name}: {width} x {height} needs {size} bytes and has {Value<byte[]>("Data").Length}");
        }
        else if (name.EndsWith(".png", StringComparison.Ordinal)) Check(bytes[1] == 'P' && bytes[2] == 'N' && bytes[3] == 'G', $"{name} is no picture");
        else if (name.EndsWith(".wav", StringComparison.Ordinal)) Check(Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && Encoding.ASCII.GetString(bytes, 8, 4) == "WAVE", $"{name} is no sound");
    }
});

string stanceFile = Directory.GetFiles(Path.Combine(game, "BepInEx", "plugins"), "spt-stance-overhaul.dll", SearchOption.AllDirectories).FirstOrDefault() ?? "";
if (stanceFile.Length == 0) Console.WriteLine("Stance Overhaul is not in this game: not checked");
else Part("Stance Overhaul: the gun is let go to its own place, but not in the patrol stance", () =>
{
    AppDomain.CurrentDomain.AssemblyResolve += (_, wanted) => Path.Combine(Path.GetDirectoryName(stanceFile)!, new AssemblyName(wanted.Name).Name + ".dll") is var beside && File.Exists(beside) ? Assembly.LoadFrom(beside) : null;
    Assembly its = Assembly.LoadFrom(stanceFile);
    Type ours = live.GetType("FieldTerminal.Compat.StanceOverhaul", true)!;
    Check(((MethodInfo)ours.GetMethod("BaseOffset", Any)!.Invoke(null, new object[] { its })!).ReturnType.FullName == "UnityEngine.Vector3", "the offset of every pistol");
    var level = (Action)ours.GetMethod("Level", Any)!.Invoke(null, new object[] { its })!;
    level(); // before a raid there is nothing to move

    // Its real classes, only without the game around them.
    object Bare(Type type) => System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
    void Put(object on, string name, object value) => (on.GetType().GetField($"<{name}>k__BackingField", Any) ?? on.GetType().GetField(name, Any)!).SetValue(on, value);
    Type controllers = its.GetType("StanceOverhaul.Controllers.StanceController", true)!, springs = its.GetType("StanceOverhaul.SubSystem.Animator.InterpolatedSpring", true)!;
    object controller = Bare(controllers), state = Bare(its.GetType("StanceOverhaul.State.StanceState", true)!);
    string[] names = { "StancePositionSpring", "StanceRotationSpring", "OffsetPositionSpring", "OffsetRotationSpring" };
    PropertyInfo zero = springs.GetProperty("Zero")!;
    object away = Activator.CreateInstance(zero.PropertyType, 1f, 2f, 3f)!, home = Activator.CreateInstance(zero.PropertyType)!;
    foreach (string name in names)
    {
        object spring = Bare(springs);
        Put(spring, "_spring", Bare(springs.GetField("_spring", Any)!.FieldType));
        Put(controller, name, spring);
    }
    void Away() { foreach (string name in names) zero.SetValue(controllers.GetProperty(name)!.GetValue(controller), away); }
    bool All4(object where) => names.All(name => zero.GetValue(controllers.GetProperty(name)!.GetValue(controller))!.Equals(where));
    Put(controller, "_stanceState", state);
    its.GetType("StanceOverhaul.Plugin", true)!.GetField("StanceControllerInstance")!.SetValue(null, controller);
    Away(); level();
    Check(All4(away), "it waits until the other mod is ready");
    Put(controller, "AwakeRan", true);
    level();
    Check(All4(home), "all four springs go to rest");
    foreach ((string stance, bool stays) in new[] { ("PistolCompress", false), ("PatrolStance", true) })
    {
        object slot = Bare(its.GetType("StanceOverhaul.State.StanceSlot", true)!);
        Put(slot, "Stance", Bare(its.GetType("StanceOverhaul.Stances." + stance, true)!));
        Put(state, "_primarySlot", slot);
        Check(controllers.GetProperty("CurrentStanceType")!.GetValue(controller)!.ToString() == stance, "the test is in " + stance);
        Away(); level();
        Check(All4(stays ? away : home), $"{stance} {(stays ? "is left alone" : "is let go")}");
    }
});

Part("The PDA can be bought with its battery inside", () =>
{
    // The game's real classes, only without the game around them.
    Assembly its = Assembly.LoadFrom(Path.Combine(managed, "Assembly-CSharp.dll"));
    Type Its(string name) => its.GetType(name, true)!;
    object Bare(Type type) => System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
    void Put(object on, string name, object value)
    {
        for (Type? type = on.GetType(); type != null; type = type.BaseType)
            if ((type.GetField($"<{name}>k__BackingField", Any) ?? type.GetField(name, Any)) is { } field) { field.SetValue(on, value); return; }
        throw new MissingFieldException(on.GetType().Name, name);
    }
    FieldInfo log = live.GetType("FieldTerminal.Plugin", true)!.GetField("Logger", Any)!;
    log.SetValue(null, Activator.CreateInstance(log.FieldType, "check"));
    MethodInfo keep = live.GetType("FieldTerminal.PdaInInventory", true)!.GetMethod("KeepPrice", Any)!;
    object Sold(string id, string template)
    {
        object item = Bare(Its("EFT.InventoryLogic.CompoundItem")), kind = Bare(Its("EFT.InventoryLogic.ItemTemplate"));
        Type ids = kind.GetType().GetProperty("_id")!.PropertyType;
        Put(kind, "_id", Activator.CreateInstance(ids, template)); Put(item, "Id", id); Put(item, "Template", kind);
        return item;
    }
    const string Offer = "6b2fa3d45e81c07b92f4d0a1", Pda = "6b2fa3d45e81c07b92f4d001", Case = "5783c43d2459774bbe137486";
    object price = Activator.CreateInstance(Its("EFT.BarterScheme"))!, other = Activator.CreateInstance(Its("EFT.BarterScheme"))!;
    object shop = Bare(Its("EFT.Trading.Assortment"));
    object? Asked(object? item, object? answer) { object?[] all = { shop, item, answer }; keep.Invoke(null, all); return all[2]; }
    Check(Asked(Sold(Offer, Pda), null) == null, "a trader without prices");
    var prices = (System.Collections.IDictionary)Activator.CreateInstance(shop.GetType().GetField("_schemes", Any)!.FieldType)!;
    prices.Add(Offer, price);
    Put(shop, "_schemes", prices);
    Check(ReferenceEquals(Asked(Sold(Offer, Pda), null), price), "the PDA has no price");
    Check(ReferenceEquals(Asked(Sold(Offer, Pda), other), other), "a price that is there already is changed");
    Check(Asked(Sold(Offer, Case), null) == null, "another container gets a price");
    Check(Asked(Sold("6b2fa3d45e81c07b92f4d0ff", Pda), null) == null, "the player's own PDA gets a price");
    Check(Asked(null, null) == null, "nothing gets a price");
});

Part("Fields found by the plugin's own code", () =>
{
    Type compat = live.GetType("FieldTerminal.Compat.Game41", true)!;
    var ignores = (FieldInfo)compat.GetMethod("IgnoreField", Any)!.Invoke(null, null)!; // also runs what is next to it: the two private fields
    Check(ignores.IsStatic && ignores.FieldType == typeof(bool), $"it found {ignores.DeclaringType}.{ignores.Name}");
    foreach (string field in new[] { "PlayerSounds", "Picture" }) Check(compat.GetField(field, Any)!.GetValue(null) != null, field);
});

foreach (string release in args.Skip(1))
{
    string file = Directory.GetFiles(release, "DynamicMaps.dll", SearchOption.AllDirectories).Single();
    AssemblyDefinition maps = Read(file);
    Part($"Dynamic Maps {maps.Name.Version}, names for the borrowed map and its colours", () =>
    {
        bool has = All(maps).First(t => t.Name == "ModdedMapScreen").Methods.Any(m => m.Name == "TryRegisterExternalMap");
        Console.WriteLine(has ? "  it has a map for other mods: the PDA uses that" : "  it has no map for other mods: the PDA borrows the one of the raid");
        void Names(string type, params string[] names)
        {
            TypeDefinition? there = All(maps).FirstOrDefault(t => t.Name == type);
            foreach (string name in names) Check(there != null && (there.Fields.Any(f => f.Name == name) || there.Properties.Any(p => p.Name == name)), $"{type}.{name}");
        }
        void Function(string type, string name, params string[] parameters)
        {
            MethodDefinition? there = All(maps).FirstOrDefault(t => t.Name == type)?.Methods.FirstOrDefault(m => m.Name == name);
            Check(there != null && there.Parameters.Select(p => p.ParameterType.Name).SequenceEqual(parameters), $"{type}.{name}({string.Join(", ", there?.Parameters.Select(p => p.ParameterType.Name) ?? ["nothing"])})");
        }
        Names("ModdedMapScreen", "_mapView", "_scrollMask", "_mode", "_mapChanged", "_peekComponent", "_miniController", "_mainController", "IsShowingMapScreen");
        Names("MapLayout", "Size", "Position");
        Names("MapView", "CurrentMapDef", "_layers", "_markers", "_labels");
        Names("MapLayer", "Image"); Names("MapMarker", "Image", "Label"); Names("MapLabel", "Label");
        Names("MapDef", "CoordinateRotation"); Names("MapViewportState", "Center", "Zoom", "Level");
        Names("MainMapViewport", "State", "Initialized", "ZoomMin", "ZoomMax", "Definition"); Names("MiniMapViewport", "State", "Initialized", "ZoomMin", "ZoomMax", "Definition");
        Names("MiniMapController", "_viewport", "_zoomInputActive"); Names("MainMapController", "_viewport", "_zoomInputActive", "_centering", "_autoCenter", "_resetZoom", "_retainPosition");
        Names("MapDisplayMode", "Hidden", "Main", "Peek", "Mini");
        Function("ModdedMapScreen", "RequestMode", "MapDisplayMode", "Boolean", "Boolean");
        Function("ModdedMapScreen", "EnsureInRaidMapAvailable");
        Function("ModdedMapScreen", "ApplyLayout", "MapLayout");
        Function("ModdedMapScreen", "UpdateActiveMap", "Player", "Boolean");
        Function("ModdedMapScreen", "DestinationViewportState");
        Function("ModdedMapScreen", "ApplyDisplayedViewportState", "MapViewportState");
        foreach (string controller in new[] { "MiniMapController", "MainMapController" })
        {
            Function(controller, ".ctor"); Function(controller, "ReadConfig"); Function(controller, "Invalidate", "MapDef");
        }
        Function("MiniMapController", "Open", "MapDef", "Vector2");
        Function("MainMapController", "Open", "MapDef", "Vector2", "Player", "Boolean");
        Function("MiniMapViewport", "SetZoom", "Single"); Function("MainMapViewport", "SetZoom", "Single"); Function("MainMapViewport", "ClampCenter", "Vector2");
        // What the player can hide on the PDA, see MapMarks.
        Names("MapMarker", "Category", "_imagePath"); Names("MapLayer", "Status");
        TypeDefinition? own = All(maps).FirstOrDefault(t => t.Name == "Settings" && t.Fields.Any(f => f.Name == "ShowPlayerMarker"));
        Check(own != null, "the settings of Dynamic Maps");
        TypeDefinition? floors = All(maps).First(t => t.Name == "MapLayer").Properties.FirstOrDefault(p => p.Name == "Status")?.PropertyType.Resolve();
        foreach (string status in new[] { "Hidden", "Underneath" }) Check(floors != null && floors.Fields.Any(f => f.Name == status), $"MapLayer.Status has no {status}");
        Assembly core = Assembly.LoadFrom(Path.Combine(built, "FieldTerminal.Core.dll"));
        Type kinds = core.GetType("FieldTerminal.Core.MapKinds", true)!;
        string[] known = ((IEnumerable<string>)kinds.GetProperty("Categories")!.GetValue(null)!).ToArray();
        string[] texts = All(maps).SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Where(i => i.OpCode == OpCodes.Ldstr).Select(i => (string)i.Operand).ToArray();
        string[] files = Directory.GetFiles(release, "*.json*", SearchOption.AllDirectories).Select(File.ReadAllText).ToArray();
        foreach (string category in known) Check(texts.Contains(category, StringComparer.OrdinalIgnoreCase) || files.Any(f => f.IndexOf($"\"{category}\"", StringComparison.OrdinalIgnoreCase) >= 0), $"no marker has the category {category}");
        var missing = new List<string>();
        foreach (object kind in (System.Collections.IEnumerable)kinds.GetField("All")!.GetValue(null)!)
        {
            string? name = (string?)kind.GetType().GetProperty("Own")!.GetValue(kind);
            if (name != null && own != null && !own.Fields.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))) missing.Add((string)kind.GetType().GetProperty("Name")!.GetValue(kind)!);
        }
        Console.WriteLine($"  kinds of markers it has no switch for, so the PDA does not offer them: {(missing.Count == 0 ? "none" : string.Join(", ", missing))}{(All(maps).Any(t => t.Name == "ContainerLootMarkerProvider") ? "" : ", and loot in containers looks like other loot")}");
        // Not in every version, and then not needed.
        if (All(maps).Any(t => t.Name == "CircleMaskImage")) Names("CircleMaskImage", "Circle");
        AssemblyDefinition drawing = Read(Directory.GetFiles(release, "Unity.VectorGraphics.dll", SearchOption.AllDirectories).Single());
        Check(All(drawing).First(t => t.Name == "SVGImage").Properties.Any(p => p.Name == "sprite"), "SVGImage.sprite");
    });
}
Console.WriteLine($"{good} right, {bad} wrong");
return bad == 0 ? 0 : 1;
