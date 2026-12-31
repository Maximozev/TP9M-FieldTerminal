using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Hideout;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Quests;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;

namespace FieldTerminal.Server;

/// <summary>
/// The two recordings that are made in the hideout out of Moreman's phone come out as USB drives. The craft is the same one, so whoever has it unlocked or running
/// keeps it. The quest that unlocks it finds it by what it makes, and the notes show that, so they change with it.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.Preload + 2)]
public class CraftedTapes(ISptLogger<CraftedTapes> logger, TemplateTable templates, HideoutTable hideout) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            int made = Change(hideout.Production.Recipes, templates.Quests.Values, templates.MainQuestNotes, templates.Items);
            logger.Success($"[FieldTerminal] {made} crafts make a USB drive in place of a cassette");
        }
        catch (Exception e) { logger.Error($"[FieldTerminal] The crafts still make cassettes: {e}"); }
        return Task.CompletedTask;
    }

    /// <returns>How many crafts were changed.</returns>
    public static int Change(IEnumerable<HideoutProduction> recipes, IEnumerable<Quest> quests, IEnumerable<MainQuestNotes> notes, Dictionary<MongoId, TemplateItem> known)
    {
        Dictionary<MongoId, MongoId> drives = [];
        foreach (ItemSetup.Drive drive in ItemSetup.Drives) if (drive.Tape.Length > 0 && known.ContainsKey(drive.Id)) drives[drive.Tape] = drive.Id;
        int made = 0;
        foreach (HideoutProduction recipe in recipes)
        {
            if (!drives.TryGetValue(recipe.EndProduct, out MongoId drive)) continue;
            recipe.EndProduct = drive;
            made++;
        }
        if (made == 0) return 0;
        foreach (Reward reward in quests.SelectMany(q => q.Rewards?.Values.SelectMany(r => r) ?? []))
            if (reward.Type == RewardType.ProductionScheme)
                foreach (Item item in reward.Items ?? []) if (drives.TryGetValue(item.Template, out MongoId drive)) item.Template = drive;
        foreach (MainQuestNotes note in notes)
            foreach (QuestCraftLink craft in note.Links?.Crafts ?? [])
                foreach (QuestLinkedItem item in craft.Item ?? []) if (drives.TryGetValue(item.TemplateId, out MongoId drive)) item.TemplateId = drive.ToString();
        return made;
    }
}

/// <summary>
/// The server puts a crafted drive into the task items of the stash, where nobody can plug it in during a raid. It goes to those on the character instead, and is noted
/// as found, as the cassette would be: HeldTapes gives it back when it is lost. The client is told both in the same answer.
/// </summary>
[Injectable(TypePriority = int.MaxValue)]
public class CraftedTapesTaken(JsonUtil json, ISptLogger<CraftedTapesTaken> logger, TemplateTable templates, SaveServer profiles, InventoryHelper inventories) : StaticRouter(json,
[
    new RouteAction<ItemEventRouterRequest>("/client/game/profile/items/moving", (_, _, session, output, _) =>
    {
        // Asked for everything that is moved, so the most of it is only this.
        if (output == null || !ItemSetup.Drives.Any(d => d.Tape.Length > 0 && output.Contains(d.Id, StringComparison.Ordinal))) return new ValueTask<string>(output!);
        try { return new ValueTask<string>(Told(output, session, profiles.GetProfile(session)?.CharacterData?.PmcData, templates.Items, inventories.GetContainerMap)); }
        catch (Exception e)
        {
            logger.Error($"[FieldTerminal] A crafted USB drive stays in the stash: {e}");
            return new ValueTask<string>(output);
        }
    }),
])
{
    /// <returns>The answer, with the new places in it.</returns>
    public static string Told(string output, MongoId session, PmcData? pmc, Dictionary<MongoId, TemplateItem> known, HeldTapes.Map map)
    {
        if (pmc?.Inventory is not { Items: { } items, QuestRaidItems: { } carried, QuestStashItems: { } stashed }) return output;
        JsonNode? answer = JsonNode.Parse(output);
        // With or without what the server wraps around it.
        JsonNode? change = (answer?["data"]?["profileChanges"] ?? answer?["profileChanges"])?[session.ToString()];
        if (change?["items"]?["new"] is not JsonArray fresh) return output;
        bool moved = false;
        foreach (JsonNode? told in fresh)
        {
            if (told is not JsonObject one || one["_tpl"]?.GetValue<string>() is not { } template || ItemSetup.Drives.FirstOrDefault(d => d.Id == template && d.Tape.Length > 0) is not { } drive) continue;
            if (one["_id"]?.GetValue<string>() is not { } id || items.FirstOrDefault(i => i.Id.ToString() == id) is not { } item || item.ParentId != stashed.ToString()) continue;
            if (HeldTapes.Free(items, carried, known, map) is not { } free) continue;
            (item.ParentId, item.SlotId, item.Location) = (carried.ToString(), free.Grid, new ItemLocationOrIndex(new ItemLocation { X = free.X, Y = free.Y, R = ItemRotation.Horizontal }));
            (one["parentId"], one["slotId"]) = (carried.ToString(), free.Grid);
            one["location"] = new JsonObject { ["x"] = free.X, ["y"] = free.Y, ["r"] = 0 };
            moved = true;
            if (!(pmc.CompletableItems ??= []).TryAdd(drive.Tape, false)) continue;
            if (change["completableItems"] is JsonObject notes) notes[drive.Tape] = false;
            else change["completableItems"] = new JsonObject { [drive.Tape] = false };
        }
        return moved ? answer!.ToJsonString() : output;
    }
}
