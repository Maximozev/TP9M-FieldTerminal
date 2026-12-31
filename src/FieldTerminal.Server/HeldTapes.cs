using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;

namespace FieldTerminal.Server;

/// <summary>
/// A cassette that a player found and did not listen to yet becomes the USB drive with the same recording, in the task items. The server itself takes found cassettes
/// out of the inventory and only keeps a note in the profile, and the game does not put one down again that has this note. So the note is what counts here. It stays as
/// it is: the PDA marks it as heard when it plays the drive, and from then on there is nothing to do. A drive that was lost comes back, as the cassette would still be there.
/// </summary>
[Injectable(InjectionType.Singleton)]
public class HeldTapes(ISptLogger<HeldTapes> logger, TemplateTable templates, SaveServer profiles, InventoryHelper inventories)
{
    /// <summary>Which places of a grid are taken: its width and height, all items, and the container.</summary>
    public delegate int[,] Map(int width, int height, IEnumerable<Item> items, MongoId container);

    /// <returns>Whether the profile has something new.</returns>
    public bool Look(MongoId id)
    {
        if (profiles.IsProfileInvalidOrUnloadable(id) || profiles.GetProfile(id) is not { } profile) return false;
        string name = profile.ProfileInfo?.Username ?? id.ToString();
        try
        {
            List<string> given = Change(profile.CharacterData?.PmcData, templates.Items, inventories.GetContainerMap);
            if (given.Count > 0) logger.Success($"[FieldTerminal] {name} has USB drives in place of cassettes, in the task items: {string.Join(", ", given)}");
            return given.Count > 0;
        }
        catch (Exception e)
        {
            logger.Error($"[FieldTerminal] {name} did not get USB drives in place of cassettes: {e}");
            return false;
        }
    }

    /// <summary>Nothing of the player's is moved or taken away.</summary>
    public static List<string> Change(PmcData? pmc, Dictionary<MongoId, TemplateItem> known, Map map)
    {
        List<string> given = [];
        if (pmc?.Inventory is not { Items: { } items } inventory) return given;
        MongoId?[] tasks = [inventory.QuestRaidItems, inventory.QuestStashItems]; // those on the character first: only they can be played in a raid
        foreach (ItemSetup.Drive drive in ItemSetup.Drives)
        {
            if (drive.Tape.Length == 0 || !known.ContainsKey(drive.Id)) continue;
            bool heard = false;
            bool found = pmc.CompletableItems?.TryGetValue(drive.Tape, out heard) == true;
            if (heard || items.Any(i => i.Template.Equals((MongoId)drive.Id))) continue;
            // One that the server did not get to yet: it takes it out and makes the note when the player comes in.
            if (!found && !items.Any(i => i.Template.Equals((MongoId)drive.Tape) && tasks.Any(t => t != null && i.ParentId == t.ToString()))) continue;
            if (tasks.Any(t => t is { } container && Put(drive, items, container, known, map))) given.Add(drive.ShortName);
        }
        return given;
    }

    private static bool Put(ItemSetup.Drive drive, List<Item> items, MongoId container, Dictionary<MongoId, TemplateItem> known, Map map)
    {
        if (Free(items, container, known, map) is not { } free) return false;
        items.Add(new Item
        {
            Id = new MongoId(), Template = drive.Id, ParentId = container.ToString(), SlotId = free.Grid,
            Location = new ItemLocationOrIndex(new ItemLocation { X = free.X, Y = free.Y, R = ItemRotation.Horizontal }),
        });
        return true;
    }

    /// <summary>A place for something of one cell in the first grid of a container, or null.</summary>
    public static (string? Grid, int X, int Y)? Free(List<Item> items, MongoId container, Dictionary<MongoId, TemplateItem> known, Map map)
    {
        if (items.FirstOrDefault(i => i.Id.Equals(container)) is not { } root || !known.TryGetValue(root.Template, out TemplateItem? kind)) return null;
        if (kind.Properties?.Grids?.FirstOrDefault() is not { Properties: { CellsH: { } width, CellsV: { } height } } grid) return null;
        return map(width, height, items, container).FindSlotForItem(1, 1) is { Success: true, X: { } x, Y: { } y } ? (grid.Name, x, y) : null;
    }
}

/// <summary>For cassettes from before this mod. After FirstPda, when the profiles are loaded.</summary>
[Injectable(TypePriority = OnLoadOrder.PostLoad + 1002)]
public class HeldTapesAtStart(HeldTapes tapes, SaveServer profiles) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        foreach (MongoId id in profiles.GetProfiles().Keys.ToList()) tapes.Look(id);
        return Task.CompletedTask;
    }
}

/// <summary>
/// For cassettes from the raid that just ended: one that stayed because others were in the raid or no PDA was along, and the one that everybody has after the tutorial.
/// The server asks all routers with the same address one after the other, so this one comes after its own and hands on its answer.
/// </summary>
[Injectable(TypePriority = int.MaxValue)]
public class HeldTapesAfterRaid(JsonUtil json, HeldTapes tapes, SaveServer profiles) : StaticRouter(json,
[
    new RouteAction<EndLocalRaidRequestData>("/client/match/local/end", async (_, _, session, output, cancellationToken) =>
    {
        if (tapes.Look(session)) await profiles.SaveProfileAsync(session, cancellationToken);
        return output!;
    }),
]);
