using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace FieldTerminal.Server;

/// <summary>
/// With Batteries Recharged: it lets all of its batteries and packs into everything that takes an AA battery, also into the PDAs, which do not run on them. So this
/// runs right after it and leaves only what the PDA runs on: the three batteries, and its rechargeable AA.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.SaveCallbacks - 90)]
public class BatteryRoom(ISptLogger<BatteryRoom> logger, TemplateTable templates) : IOnLoad
{
    /// <summary>Its rechargeable AA. The client part knows it too, see Batteries.</summary>
    public const string NiMhCells = "5095364572822821c3033f4c";

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            int taken = Clear(templates.Items);
            if (taken >= 0) logger.Info($"[FieldTerminal] Batteries Recharged found: the PDA runs on its rechargeable AA too, {taken} other kinds do not go in");
        }
        catch (Exception e) { logger.Warning($"[FieldTerminal] Batteries of Batteries Recharged may go into the PDA that it does not run on: {e.Message}"); }
        return Task.CompletedTask;
    }

    /// <summary>How many kinds cannot go in any more, or -1 without that mod. Then nothing is changed.</summary>
    public static int Clear(IReadOnlyDictionary<MongoId, TemplateItem> items)
    {
        if (!items.ContainsKey(NiMhCells)) return -1;
        HashSet<MongoId> runsOn = [.. ItemSetup.BatteryItems.Select(b => (MongoId)b), NiMhCells], taken = [];
        foreach (ItemSetup.Device device in ItemSetup.Pdas)
        {
            if (!items.TryGetValue(device.Id, out TemplateItem? pda)) continue;
            foreach (Grid grid in pda.Properties?.Grids ?? [])
                foreach (GridFilter filter in grid.Properties?.Filters ?? [])
                {
                    taken.UnionWith((filter.Filter ?? []).Where(b => !runsOn.Contains(b)));
                    filter.Filter = [.. runsOn];
                }
        }
        return taken.Count;
    }
}
