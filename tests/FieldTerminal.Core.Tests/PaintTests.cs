using FieldTerminal.Core;

// Stand-ins with the names and shapes of Camo And Stickers 1.22, none of its code.
namespace StandIn.Stickers
{
    public struct Spot { public int X; }
    public class DecalInfo;
    public class Decal { public byte Mark; public void ChangeStencilType(byte stencilType) => Mark = stencilType; }
    public interface IDecalsHost;
    public class SimpleDecalsHost(string needed) : IDecalsHost { public readonly object DecalsRoot = needed.Length; }
    public class ItemDecalsHost(string needed) : SimpleDecalsHost(needed)
    {
        public readonly record struct RendererData(string Renderer, Spot RendererToRoot, int MeshBounds, int SubMeshesCount);
        public readonly List<RendererData> Renderers = [];
    }
    public class ItemWithDecals { public IDecalsHost DecalsHost = null!; public List<Decal> Decals = []; }
    public class ItemsWithDecals { public Dictionary<int, ItemWithDecals> Items = []; public List<DecalInfo> DecalsInfo = []; }
    public class Plugin
    {
        public static Plugin Instance = new();
        private readonly Dictionary<string, ItemsWithDecals> ItemsWithDecals = [];
        public readonly Dictionary<int, string> Known = [];
        public readonly Dictionary<string, string> Clones = [];
        public void Give(string item, ItemsWithDecals with) => ItemsWithDecals[item] = with;
        public string GetOriginalItemId(string itemId) => Clones.GetValueOrDefault(itemId, itemId);
        public void OnDecalsHostCreated(string itemId, int instanceID, IDecalsHost decalsHost, ItemsWithDecals with)
        {
            with.Items.Add(instanceID, new ItemWithDecals { DecalsHost = decalsHost, Decals = [.. with.DecalsInfo.Select(_ => new Decal())] });
            Known.Add(instanceID, itemId);
        }
        public void OnItemDestroyed(string other) => throw new InvalidOperationException(other);
        public void OnItemDestroyed(int instanceID) { if (Known.Remove(instanceID, out string? item)) ItemsWithDecals[item].Items.Remove(instanceID); }
    }
}

namespace StandIn.Camos
{
    public class MaterialsInfo { public string Name = ""; }
    public class TargetMaterial { public List<string> Renderers = []; public string Painted = ""; }
    public class ItemWithMaterials { public Dictionary<string, TargetMaterial> Materials = []; }
    public class ItemsWithMaterials { public Dictionary<int, ItemWithMaterials> Items = []; public MaterialsInfo MaterialsInfo = new(); }
    public class Plugin
    {
        public static Plugin Instance = new();
        private readonly Dictionary<string, ItemsWithMaterials> ItemsWithMaterials = [];
        private readonly Dictionary<int, string> InstanceIdToItemId = [];
        public bool Fails;
        public int Left => InstanceIdToItemId.Count;
        public void Give(string item, ItemsWithMaterials with) => ItemsWithMaterials[item] = with;
        public string GetOriginalItemId(string itemId) => itemId;
        public void BuildRendererOverrides(string renderer, Dictionary<string, TargetMaterial> targets)
        {
            if (!targets.TryGetValue("case", out TargetMaterial? target)) targets.Add("case", target = new());
            target.Renderers.Add(renderer);
        }
        public void PatchItem(ItemWithMaterials item, MaterialsInfo info) { if (Fails) throw new InvalidOperationException("no"); item.Materials["case"].Painted = info.Name; }
        public void OnItemDestroyed(int instanceID) { if (InstanceIdToItemId.Remove(instanceID, out string? item)) ItemsWithMaterials[item].Items.Remove(instanceID); }
    }
}

namespace StandIn.Old
{
    public class ItemsWithDecals { public Dictionary<int, object> Items = []; }
    public class Plugin
    {
        public static Plugin Instance = new();
        private readonly Dictionary<string, ItemsWithDecals> ItemsWithDecals = [];
        public string GetOriginalItemId(string itemId) => itemId;
        public void OnItemDestroyed(int instanceID) => ItemsWithDecals.Clear();
    }
}

/// <summary>The stickers and camos of Camo And Stickers on the PDA in the hands.</summary>
static class PaintTests
{
    private static void Eq<T>(T expected, T actual, string what) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}"); }

    private static readonly PaintedPart[] Parts = [new("Body", new StandIn.Stickers.Spot { X = 1 }, 5), new("Cover", new StandIn.Stickers.Spot { X = 2 }, 6)];

    public static void Run(Action<string, Action> test)
    {
        test("stickers go onto the PDA in the hands, get its mark, and come off", () =>
        {
            var plugin = StandIn.Stickers.Plugin.Instance = new();
            var mod = new StickerMod(typeof(StandIn.Stickers.Plugin));
            Eq(null, mod.Of("pda"), "nothing on it");
            var with = new StandIn.Stickers.ItemsWithDecals { DecalsInfo = [new(), new()] };
            plugin.Give("pda", with);
            object entry = mod.Of("pda")!;
            Eq(false, mod.IsOn(entry, 7), "before");
            mod.PutOn("pda", entry, 7, "root", Parts);
            Eq(true, mod.IsOn(entry, 7), "after");
            mod.Mark(entry, 7, 2);
            Eq(2, with.Items[7].Decals.Count(d => d.Mark == 2), "marked");
            var host = (StandIn.Stickers.ItemDecalsHost)with.Items[7].DecalsHost;
            Eq("root", host.DecalsRoot, "root");
            Eq("Body 1 5 1, Cover 2 6 1", string.Join(", ", host.Renderers.Select(r => $"{r.Renderer} {r.RendererToRoot.X} {r.MeshBounds} {r.SubMeshesCount}")), "parts");
            with.DecalsInfo.Add(new());
            Eq(false, mod.IsOn(entry, 7), "one more sticker");
            mod.TakeOff(7);
            Eq(0, with.Items.Count + plugin.Known.Count, "left over");
            mod.TakeOff(7); // twice does no harm
        });
        test("stickers: a copy of the PDA in the shooting range has those of the real one", () =>
        {
            var plugin = StandIn.Stickers.Plugin.Instance = new();
            var mod = new StickerMod(typeof(StandIn.Stickers.Plugin));
            plugin.Give("pda", new() { DecalsInfo = [new()] });
            plugin.Clones["copy"] = "pda";
            mod.PutOn("copy", mod.Of("copy")!, 7, "root", Parts);
            Eq("pda", plugin.Known[7], "known as");
        });
        test("camos go onto every part of the PDA in the hands and come off", () =>
        {
            var plugin = StandIn.Camos.Plugin.Instance = new();
            var mod = new CamoMod(typeof(StandIn.Camos.Plugin));
            var with = new StandIn.Camos.ItemsWithMaterials { MaterialsInfo = new() { Name = "woodland" } };
            plugin.Give("pda", with);
            object entry = mod.Of("pda")!;
            mod.PutOn("pda", entry, 7, ["Body", "Cover"]);
            Eq(true, mod.IsOn(entry, 7), "on");
            Eq("woodland Body Cover", $"{with.Items[7].Materials["case"].Painted} {string.Join(" ", with.Items[7].Materials["case"].Renderers)}", "painted");
            mod.TakeOff(7);
            Eq(0, with.Items.Count + plugin.Left, "left over");
        });
        test("camos: what fails half way can still be taken off", () =>
        {
            var plugin = StandIn.Camos.Plugin.Instance = new() { Fails = true };
            var mod = new CamoMod(typeof(StandIn.Camos.Plugin));
            var with = new StandIn.Camos.ItemsWithMaterials();
            plugin.Give("pda", with);
            bool threw = false;
            try { mod.PutOn("pda", with, 7, ["Body"]); } catch (Exception) { threw = true; }
            mod.TakeOff(7);
            Eq((true, 0), (threw, with.Items.Count + plugin.Left), "threw, left over");
        });
        test("an older Camo And Stickers is refused and says what it lacks", () =>
        {
            string said = "";
            try { _ = new StickerMod(typeof(StandIn.Old.Plugin)); } catch (TypeLoadException e) { said = e.Message; }
            Eq("StandIn.Old.ItemDecalsHost is missing", said, "said");
        });
        test("the case's material has the name of the item's, or camos are not found", () =>
            Eq("item_fieldterminal item_fieldterminal_v2", $"{PdaItem.MaterialOf(PdaUnit.FieldPda)} {PdaItem.MaterialOf(PdaUnit.RuggedTablet)}", "names"));
    }
}
