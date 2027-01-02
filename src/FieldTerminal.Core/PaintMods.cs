using System.Collections;
using System.Reflection;

namespace FieldTerminal.Core;

/// <summary>
/// The two halves of Camo And Stickers by 7Bpencil, as far as the PDA in the hands needs them. That mod paints the things the game makes from items, and the PDA
/// in the hands is not one of those, so it is handed over here. Nothing of it is copied: its own members are found by name, and it loads and draws everything.
/// Things of the game are only passed on, so this can be tested without it.
/// </summary>
public abstract class PaintMod
{
    protected const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private readonly FieldInfo _instance, _entries;
    private readonly MethodInfo _original, _remove;
    private readonly FieldInfo _items;
    protected readonly Type Entry;

    /// <exception cref="MissingMemberException">It is another version than those known here.</exception>
    protected PaintMod(Type plugin, string entries)
    {
        _instance = Field(plugin, "Instance");
        _entries = Field(plugin, entries);
        _original = Method(plugin, "GetOriginalItemId", typeof(string));
        _remove = Method(plugin, "OnItemDestroyed", typeof(int));
        Entry = Inner(plugin, entries);
        _items = Field(Entry, "Items");
    }

    protected object Mod => _instance.GetValue(null) ?? throw new InvalidOperationException("the mod has not started");

    /// <summary>What was painted on this item, or null. The shooting range works with copies of items, which that mod knows.</summary>
    public object? Of(string item) => ((IDictionary)_entries.GetValue(Mod)!)[Original(item)];

    protected string Original(string item) => (string)_original.Invoke(Mod, [item])!;

    protected IDictionary Items(object entry) => (IDictionary)_items.GetValue(entry)!;

    /// <summary>Forgets a thing, and gives back the pictures it used.</summary>
    public void TakeOff(int thing) => _remove.Invoke(Mod, [thing]);

    protected static FieldInfo Field(Type type, string name)
    {
        for (Type? at = type; at != null; at = at.BaseType) if (at.GetField(name, Any) is { } field) return field;
        throw new MissingFieldException(type.FullName, name);
    }

    protected static MethodInfo Method(Type type, string name, params Type[] takes) => type.GetMethod(name, Any, null, takes, null) ?? throw new MissingMethodException(type.FullName, name);

    /// <summary>By the number of what it takes, where only that mod knows the types.</summary>
    protected static MethodInfo Method(Type type, string name, Func<ParameterInfo[], bool> takes) =>
        type.GetMethods(Any).FirstOrDefault(m => m.Name == name && takes(m.GetParameters())) ?? throw new MissingMethodException(type.FullName, name);

    protected static Type Inner(Type plugin, string name) => plugin.Assembly.GetType($"{plugin.Namespace}.{name}") ?? throw new TypeLoadException($"{plugin.Namespace}.{name} is missing");
}

/// <summary>A part of the case that stickers can be on.</summary>
/// <param name="ToRoot">From the part to the place the item has its stickers in.</param>
public readonly record struct PaintedPart(object Renderer, object ToRoot, object Bounds);

/// <summary>The stickers, which are drawn over the case.</summary>
public sealed class StickerMod : PaintMod
{
    private readonly Type _host;
    private readonly FieldInfo _root, _renderers, _infos, _stickers;
    private readonly ConstructorInfo _part;
    private readonly MethodInfo _add, _mark;

    public StickerMod(Type plugin) : base(plugin, "ItemsWithDecals")
    {
        // Older versions only know boxes, and those would paint the gloves as well.
        _host = Inner(plugin, "ItemDecalsHost");
        _root = Field(_host, "DecalsRoot");
        _renderers = Field(_host, "Renderers");
        Type part = _renderers.FieldType.GetGenericArguments()[0];
        _part = part.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == 4) ?? throw new MissingMethodException(part.FullName, ".ctor");
        _infos = Field(Entry, "DecalsInfo");
        _stickers = Field(Inner(plugin, "ItemWithDecals"), "Decals");
        _add = Method(plugin, "OnDecalsHostCreated", p => p.Length == 4 && p[0].ParameterType == typeof(string) && p[1].ParameterType == typeof(int) && p[2].ParameterType.IsAssignableFrom(_host) && p[3].ParameterType == Entry);
        _mark = Method(Inner(plugin, "Decal"), "ChangeStencilType", typeof(byte));
    }

    /// <summary>Whether this thing has all stickers of the item.</summary>
    public bool IsOn(object entry, int thing) => Items(entry)[thing] is { } on && ((IList)_stickers.GetValue(on)!).Count == ((IList)_infos.GetValue(entry)!).Count;

    public void PutOn(string item, object entry, int thing, object root, IEnumerable<PaintedPart> parts)
    {
        // Its constructor asks for a thing of the game's, and it does no more than fill these in.
        object host = Bare.Make(_host);
        var all = (IList)Activator.CreateInstance(_renderers.FieldType)!;
        foreach (PaintedPart part in parts) all.Add(_part.Invoke([part.Renderer, part.ToRoot, part.Bounds, 1]));
        _root.SetValue(host, root);
        _renderers.SetValue(host, all);
        _add.Invoke(Mod, [Original(item), thing, host, entry]);
    }

    /// <summary>Stickers are only drawn on what has their mark in the picture. The item has that of things, the PDA in the hands that of hands.</summary>
    public void Mark(object entry, int thing, byte mark)
    {
        if (Items(entry)[thing] is not { } on) return;
        foreach (object? sticker in (IList)_stickers.GetValue(on)!) if (sticker != null) _mark.Invoke(sticker, [mark]);
    }
}

/// <summary>The camos, which take the place of the case's own picture and colours.</summary>
public sealed class CamoMod : PaintMod
{
    private readonly FieldInfo _info, _materials;
    private readonly MethodInfo _read, _paint;
    private readonly Type _item;
    private readonly FieldInfo _known;

    public CamoMod(Type plugin) : base(plugin, "ItemsWithMaterials")
    {
        _item = Inner(plugin, "ItemWithMaterials");
        _materials = Field(_item, "Materials");
        _info = Field(Entry, "MaterialsInfo");
        _known = Field(plugin, "InstanceIdToItemId");
        _read = Method(plugin, "BuildRendererOverrides", p => p.Length == 2 && p[1].ParameterType == _materials.FieldType);
        _paint = Method(plugin, "PatchItem", p => p.Length == 2 && p[0].ParameterType == _item && p[1].ParameterType == _info.FieldType);
    }

    public bool IsOn(object entry, int thing) => Items(entry).Contains(thing);

    /// <summary>It finds the case by the name of its material, which has to be that of the item's.</summary>
    public void PutOn(string item, object entry, int thing, IEnumerable<object> renderers)
    {
        object painted = Activator.CreateInstance(_item)!;
        object materials = Activator.CreateInstance(_materials.FieldType)!;
        foreach (object renderer in renderers) _read.Invoke(Mod, [renderer, materials]);
        _materials.SetValue(painted, materials);
        // Known first: if painting fails half way, TakeOff still cleans up.
        Items(entry).Add(thing, painted);
        ((IDictionary)_known.GetValue(Mod)!)[thing] = Original(item);
        _paint.Invoke(Mod, [painted, _info.GetValue(entry)]);
    }
}

internal static class Bare
{
    /// <summary>An object whose constructor has not run.</summary>
    public static object Make(Type type) =>
#if NETFRAMEWORK
        System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
#else
        System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
#endif
}
