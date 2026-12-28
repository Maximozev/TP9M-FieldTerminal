using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Modding.Custom;

namespace FieldTerminal.Server;

/// <summary>
/// Makes the PDA an item with room for one battery, lets it into the special slots, and puts it on sale at Prapor.
/// Runs at Preload, because the server refuses new items once the profiles are loaded.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.Preload + 1)]
public class ItemSetup(ISptLogger<ItemSetup> logger, TemplateTable templates, TradersTable traders, CustomItemService items) : IOnLoad
{
    // Never change these: they are in the profiles of everyone who owns a PDA. The client part knows the first one too.
    private const string Pda = "6b2fa3d45e81c07b92f4d001", Grid = "6b2fa3d45e81c07b92f4d002", PdaOffer = "6b2fa3d45e81c07b92f4d0a1", BatteryOffer = "6b2fa3d45e81c07b92f4d0a3", BatteryInside = "6b2fa3d45e81c07b92f4d0a4";

    private const string SimpleContainer = "5795f317245977243854e041", Wallet = "5783c43d2459774bbe137486", Electronics = "5b47574386f77428ca22b2ef";
    private const string GridPrototype = "55d329c24bdc2d892f8b4567";

    // The three batteries that the client part knows. The filter always lets all of them in, and the player chooses in the
    // game which ones the PDA runs on: that needs no restart of the server.
    private const string Cells = "5672cb124bdc2d1a0f8b4568";
    private static readonly string[] BatteryItems = [Cells, "590a358486f77429692b2790", "5e2aedd986f7746d404f3aa4"];
    private static readonly string[] PocketsWithSpecialSlots = ["627a4e6b255f7527fb05a0f6", "65e080be269cbd5c5005e529"];
    private const string Model = "assets/content/items/fieldterminal/item_fieldterminal.bundle";
    private const double Price = 100_000, Charge = 100;
    // About what they cost on the flea market. The handbook says 652, and at that price they could be sold on with a large profit.
    private const double CellsPrice = 13_000;

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        bool modelled = File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(ItemSetup).Assembly.Location) ?? ".", "bundles", Model));
        CreateItemResult made = items.CreateItemFromClone(new NewItemFromCloneDetails
        {
            ItemTplToClone = Wallet, ParentId = SimpleContainer, NewId = Pda, NewItemName = "item_fieldterminal",
            AddToFleaPriceDb = false, // with a flea price the server would also hand it out as loot
            HandbookPriceRoubles = Price, HandbookParentId = Electronics,
            Locales = new Dictionary<string, LocaleDetails>
            {
                ["en"] = new()
                {
                    Name = "TP-9M Field Terminal", ShortName = "PDA",
                    Description = "A rugged field terminal with a live map, your tasks, notifications and raid statistics. It runs on one battery, which goes inside. "
                        + "Carry it in a special slot, a pocket or your rig.",
                },
            },
        }, typeof(ItemSetup).Assembly);
        if (!made.Success || !templates.Items.TryGetValue(Pda, out TemplateItem? pda) || pda.Properties is not { } look)
        {
            logger.Error($"[FieldTerminal] The PDA item could not be made: {string.Join(", ", made.Errors ?? [])}");
            return Task.CompletedTask;
        }

        // Changed on the finished copy: values left out of the details above would be written as zero.
        look.Width = look.Height = 1;
        look.Weight = 0.8;
        look.BackgroundColor = "blue";
        look.CanSellOnRagfair = false;
        look.ExaminedByDefault = true;
        if (modelled) look.Prefab = new Prefab { Path = Model, Rcid = "" };
        else logger.Warning("[FieldTerminal] The PDA's model is missing, it looks like a wallet");
        look.Grids =
        [
            new Grid
            {
                Name = "main", Id = Grid, Parent = Pda, Prototype = GridPrototype,
                Properties = new GridProperties
                {
                    CellsH = 1, CellsV = 1, MinCount = 0, MaxCount = 0, MaxWeight = 0, IsSortingTable = false,
                    Filters = [new GridFilter { Filter = [.. BatteryItems.Select(b => (MongoId)b)], ExcludedFilter = [] }],
                },
            },
        ];

        int slots = 0;
        foreach (string pockets in PocketsWithSpecialSlots)
        {
            if (!templates.Items.TryGetValue(pockets, out TemplateItem? pocket)) continue;
            foreach (Slot slot in pocket.Properties?.Slots ?? [])
                if (slot.Name?.StartsWith("SpecialSlot") == true && slot.Properties?.Filters?.FirstOrDefault()?.Filter is { } allowed && allowed.Add(Pda)) slots++;
        }

        // The game shows and keeps a charge for everything that has a resource, such as fuel cans.
        int charged = 0;
        foreach (string id in BatteryItems)
        {
            if (!templates.Items.TryGetValue(id, out TemplateItem? battery) || battery.Properties is not { } about) continue;
            about.MaxResource = (int)Charge;
            about.Resource = Charge;
            charged++;
        }

        bool sold = traders.GetTrader(Traders.PRAPOR) is { } prapor && Sell(prapor, PdaOffer, Pda, Price, Cells) && Sell(prapor, BatteryOffer, Cells, CellsPrice);
        logger.Success($"[FieldTerminal] PDA item ready: own model {modelled}, {slots} special slots, {charged} batteries with a charge, sold by Prapor {sold}");
        return Task.CompletedTask;
    }

    private static bool Sell(Trader trader, string offer, string item, double price, string? inside = null)
    {
        if (trader.Assort is not { } shop) return false;
        MongoId id = offer;
        if (shop.Items.Any(i => i.Id.Equals(id))) return true;
        shop.Items.Add(new Item { Id = id, Template = item, ParentId = "hideout", SlotId = "hideout", Upd = new Upd { UnlimitedCount = true, StackObjectsCount = 999999 } });
        // No other trader sells batteries, so a new PDA has to come with one.
        if (inside != null)
            shop.Items.Add(new Item { Id = BatteryInside, Template = inside, ParentId = offer, SlotId = "main", Location = new ItemLocationOrIndex(new ItemLocation { X = 0, Y = 0, R = ItemRotation.Horizontal }) });
        shop.BarterScheme[id] = [[new BarterScheme { Count = price, Template = Money.ROUBLES }]];
        shop.LoyalLevelItems[id] = 1;
        return true;
    }
}
