using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Modding.Custom;

namespace FieldTerminal.Server;

/// <summary>
/// Makes the two PDAs items with room for one battery, lets them into the special slots, and puts them on sale at Mechanic, with batteries and
/// with the USB drives that have their updates.
/// Runs at Preload, because the server refuses new items once the profiles are loaded.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.Preload + 1)]
public class ItemSetup(ISptLogger<ItemSetup> logger, TemplateTable templates, TradersTable traders, CustomItemService items, ItemConfig loot) : IOnLoad
{
    /// <param name="Model">The bundle that it looks like.</param>
    /// <param name="Inside">The battery that a new one comes with.</param>
    /// <param name="Level">The loyalty level at which Mechanic sells it.</param>
    public sealed record Device(string Id, string Grid, string Offer, string Inside, string ItemName, string Name, string ShortName, string Model, double Price, int Level, string Description);

    // Never change the IDs: they are in the profiles of everyone who owns a PDA. The client part knows the first one of each too, see PdaItem.
    public static readonly Device[] Pdas =
    [
        new("6b2fa3d45e81c07b92f4d001", "6b2fa3d45e81c07b92f4d002", "6b2fa3d45e81c07b92f4d0a1", "6b2fa3d45e81c07b92f4d0a4", "item_fieldterminal", "TP-9M Field Terminal", "TP-9M", "assets/content/items/fieldterminal/item_fieldterminal.bundle", 100_000, 1,
            "A worn field PDA with a live map, your tasks, messages and raid statistics. It runs on one battery, which goes inside. It works from anywhere in your gear."),
        new("6b2fa3d45e81c07b92f4d011", "6b2fa3d45e81c07b92f4d012", "6b2fa3d45e81c07b92f4d0b1", "6b2fa3d45e81c07b92f4d0b4", "item_fieldterminal_v2", "TP-9M2 Field Terminal", "TP-9M2", "assets/content/items/fieldterminal/item_fieldterminal_v2.bundle", 200_000, 2,
            "The second version of the field PDA, in a rugged case. It does all that the first one does, and the same battery lasts 50% longer. It runs on one battery, which goes inside. It works from anywhere in your gear."),
    ];

    /// <param name="Offer">Empty: nobody sells it.</param>
    /// <param name="Model">One of the game's own flash drives.</param>
    /// <param name="IsGone">It is not sold any more. It is still made, for those who have one.</param>
    /// <param name="Tape">The game's cassette with the same recording, see HeldTapes.</param>
    public sealed record Drive(string Id, string Offer, string ItemName, string Name, string ShortName, string Model, double Price, string Description, string Tape = "", bool IsGone = false);

    /// <summary>
    /// Only dev builds have the USB drives with games and firmware, see Directory.Build.props. A release still knows their IDs, as empty drives that nobody sells or finds:
    /// the server cannot load a profile that has an item it does not know.
    /// </summary>
    internal static readonly bool AreSold =
#if USB_DRIVES
        true;
    private const string Kind = "dev build, with the USB drives; ";
#else
        false;
    private const string Kind = "";
#endif

    // The same goes for these IDs, also for the first two, which had an update on them that did nothing: they may be in a profile. The client part knows the first one of each, see DriveUpdates.
    public static readonly Drive[] Drives =
    [
#if USB_DRIVES
        new("6b2fa3d45e81c07b92f4d021", "6b2fa3d45e81c07b92f4d0c1", "item_fieldterminal_update1", "Empty USB drive", "Empty", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, EmptyText, IsGone: true),
        new("6b2fa3d45e81c07b92f4d031", "6b2fa3d45e81c07b92f4d0d1", "item_fieldterminal_update2", "Empty USB drive", "Empty", "assets/content/items/infosubject/item_flash_card_slider.bundle", 50_000, EmptyText, IsGone: true),
        new("6b2fa3d45e81c07b92f4d051", "6b2fa3d45e81c07b92f4d0e1", "item_fieldterminal_snake", "USB drive with Snake", "Snake", "assets/content/items/fieldterminal/item_fieldterminal_snake.bundle", 25_000, SnakeText),
        new("6b2fa3d45e81c07b92f4d061", "6b2fa3d45e81c07b92f4d0f1", "item_fieldterminal_blocks", "USB drive with Falling Blocks", "Blocks", "assets/content/items/fieldterminal/item_fieldterminal_blocks.bundle", 25_000, GameText),
        new("6b2fa3d45e81c07b92f4d071", "6b2fa3d45e81c07b92f4d0f2", "item_fieldterminal_thermal", "USB drive with thermal camera", "Thermal", "assets/content/items/fieldterminal/item_fieldterminal_thermal.bundle", 450_000, ThermalText),
#else
        // A release has no games and no firmware. Whoever tested a dev build may still have such a drive, and it is nothing but an empty one then.
        Left("6b2fa3d45e81c07b92f4d021", "item_fieldterminal_update1"),
        Left("6b2fa3d45e81c07b92f4d031", "item_fieldterminal_update2"),
        Left("6b2fa3d45e81c07b92f4d051", "item_fieldterminal_snake"),
        Left("6b2fa3d45e81c07b92f4d061", "item_fieldterminal_blocks"),
        Left("6b2fa3d45e81c07b92f4d071", "item_fieldterminal_thermal"),
#endif
        // With the game's story recordings, see Recordings in the client part. Nobody sells them: they are found on a folder.
        new("6b2fa3d45e81c07b92f4d041", "", "item_fieldterminal_recording1", "USB drive with recording Day 35", "Day 35", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "68889aca77aeb067290816f1"),
        new("6b2fa3d45e81c07b92f4d042", "", "item_fieldterminal_recording2", "USB drive with recording A.P. meeting, part 1", "A.P. 1", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "68109c867807b4d2dd0b5df5"),
        new("6b2fa3d45e81c07b92f4d043", "", "item_fieldterminal_recording3", "USB drive with recording For the BEARs", "BEARs", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "68889a2f94cca0a80b070af1"),
        new("6b2fa3d45e81c07b92f4d044", "", "item_fieldterminal_recording4", "USB drive with recording For the USECs", "USECs", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "68889aab3fcaf13e48003ba7"),
        new("6b2fa3d45e81c07b92f4d045", "", "item_fieldterminal_recording5", "USB drive with recording A.P. meeting, part 2", "A.P. 2", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "68889263ea36baf84d085540"),
        new("6b2fa3d45e81c07b92f4d046", "", "item_fieldterminal_recording6", "USB drive with recording Report from Gnezdo", "Gnezdo", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "6888958794cca0a80b070ae9"),
        new("6b2fa3d45e81c07b92f4d047", "", "item_fieldterminal_recording7", "USB drive with recording Voevoda's thoughts", "Voevoda", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "6888965ac122cae7a20765fa"),
        new("6b2fa3d45e81c07b92f4d048", "", "item_fieldterminal_recording8", "USB drive with recording Mysterious recording", "Mystery", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "688895322f6b5b76380e6af5"),
        new("6b2fa3d45e81c07b92f4d049", "", "item_fieldterminal_recording9", "USB drive with recording Cult victim, part 1", "Victim 1", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "6811e9119b009e592c07a59e"),
        new("6b2fa3d45e81c07b92f4d04a", "", "item_fieldterminal_recording10", "USB drive with recording Cult victim, part 2", "Victim 2", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "688893c5a030f9346505e6d5"),
        new("6b2fa3d45e81c07b92f4d04b", "", "item_fieldterminal_recording11", "USB drive with recording Rus Post, call 1", "Post 1", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "68889451ad1e91bfa40db8fd"),
        new("6b2fa3d45e81c07b92f4d04c", "", "item_fieldterminal_recording12", "USB drive with recording Rus Post, call 2", "Post 2", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "688894da0bc983c31509f32a"),
        new("6b2fa3d45e81c07b92f4d04d", "", "item_fieldterminal_recording13", "USB drive with recording Rus Post, call 3", "Post 3", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "68889504f6192726ac07c66c"),
        new("6b2fa3d45e81c07b92f4d04e", "", "item_fieldterminal_recording14", "USB drive with recording A scientist's last words", "Scientist", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "688897992f6b5b76380e6af9"),
        new("6b2fa3d45e81c07b92f4d04f", "", "item_fieldterminal_recording15", "USB drive with recording Kozlov's evidence", "Evidence", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "688897e094cca0a80b070aed"),
        new("6b2fa3d45e81c07b92f4d081", "", "item_fieldterminal_recording16", "USB drive with recording Boreas scientist", "Boreas", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "69bb4673d6c67f6265004aca"),
        new("6b2fa3d45e81c07b92f4d082", "", "item_fieldterminal_recording17", "USB drive with recording Moreman's recording 1", "Moreman 1", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "688896b3ea36baf84d085544"),
        new("6b2fa3d45e81c07b92f4d083", "", "item_fieldterminal_recording18", "USB drive with recording Moreman's recording 2", "Moreman 2", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, RecordingText, "68889737562720383f0f8548"),
    ];
    private const string RecordingText = "A USB drive with an old voice recording. Take it with you, hold the PDA in both hands and press the key for the USB drive. The PDA saves the recording and plays it, and the drive is used up.";
#if USB_DRIVES
    private const string SnakeText = "A USB drive with a game for one PDA, the TP-9M or the TP-9M2. Somebody has put tape around it and written SNAKE on that. Take it with you, hold the PDA in both hands and press the key for the USB drive. Once the game is installed the drive is used up, so each PDA needs one of its own.";
    private const string GameText = "A USB drive with a game for one PDA, the TP-9M or the TP-9M2. Take it with you, hold the PDA in both hands and press the key for the USB drive. Once the game is installed the drive is used up, so each PDA needs one of its own.";
    private const string ThermalText = "A USB drive with a thermal picture for the camera of one PDA, the TP-9M or the TP-9M2. It shows warm bodies up to 250 m away. The tape around it says \"I see you\". Take it with you, hold the PDA in both hands and press the key for the USB drive. The PDA reboots with it, and the drive is used up, so each PDA needs one of its own.";
#else
    private static Drive Left(string id, string itemName) => new(id, "", itemName, "Empty USB drive", "Empty", "assets/content/items/infosubject/item_flash_card_ironkey.bundle", 50_000, EmptyText, IsGone: true);
#endif
    private const string EmptyText = "A USB drive with nothing on it any more. The PDA has no use for it, so you can sell it.";
    private const string FlashDrive = "590c621186f774138d11ea29", Information = "5448ecbe4bdc2d60728b4568", InformationItems = "5b47574386f77428ca22b341";

    private const string BatteryOffer = "6b2fa3d45e81c07b92f4d0a3";

    private const string SimpleContainer = "5795f317245977243854e041", Wallet = "5783c43d2459774bbe137486", SpecialEquipment = "5b47574386f77428ca22b345";
    private const string GridPrototype = "55d329c24bdc2d892f8b4567";

    // The three batteries that the client part knows. The filter always lets all of them in, and the player chooses in the
    // game which ones the PDA runs on: that needs no restart of the server.
    private const string Cells = "5672cb124bdc2d1a0f8b4568";
    internal static readonly string[] BatteryItems = [Cells, "590a358486f77429692b2790", "5e2aedd986f7746d404f3aa4"];
    private const double Charge = 100;
    // About what they cost on the flea market. The handbook says 652, and at that price they could be sold on with a large profit.
    private const double CellsPrice = 13_000;
    // About 275 roubles for each of the 100 points at Mechanic, so 25,000 for a PDA that is completely worn.
    private const int RepairCost = 65;

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        // The game shows and keeps a charge for everything that has a resource, such as fuel cans.
        int charged = 0;
        foreach (string id in BatteryItems)
        {
            if (!templates.Items.TryGetValue(id, out TemplateItem? battery) || battery.Properties is not { } about) continue;
            about.MaxResource = (int)Charge;
            about.Resource = Charge;
            charged++;
        }
        Trader? mechanic = traders.GetTrader(Traders.MECHANIC);
        // One that fails takes nothing away from the other, and never the whole server: an error that gets out of here stops it.
        string[] ready = [.. Pdas.Select(pda => Safe(pda.Name, () => Make(pda, mechanic)))];
        string[] drives = [.. Drives.Select(drive => Safe(drive.Name, () => Make(drive, mechanic)))];
        bool sold = false;
        Safe("battery offer", () => (sold = mechanic != null && Sell(mechanic, BatteryOffer, Cells, CellsPrice, 1)).ToString());
        string told = $"[FieldTerminal] {Kind}{string.Join("; ", ready)}; {string.Join("; ", drives)}; {charged} batteries with a charge, sold by Mechanic {sold}";
        if (ready.Any(r => r.EndsWith("ready", StringComparison.Ordinal))) logger.Success(told);
        return Task.CompletedTask;
    }

    private string Safe(string name, Func<string> make)
    {
        try { return make(); }
        catch (Exception e)
        {
            logger.Error($"[FieldTerminal] The {name} could not be made: {e}");
            return $"{name} missing";
        }
    }

    private string Make(Device device, Trader? mechanic)
    {
        bool modelled = File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(ItemSetup).Assembly.Location) ?? ".", "bundles", device.Model));
        CreateItemResult made = items.CreateItemFromClone(new NewItemFromCloneDetails
        {
            ItemTplToClone = Wallet, ParentId = SimpleContainer, NewId = device.Id, NewItemName = device.ItemName,
            AddToFleaPriceDb = false, // with a flea price the server would also hand it out as loot
            HandbookPriceRoubles = device.Price, HandbookParentId = SpecialEquipment,
            Locales = new Dictionary<string, LocaleDetails>
            {
                ["en"] = new() { Name = device.Name, ShortName = device.ShortName, Description = device.Description },
            },
        }, typeof(ItemSetup).Assembly);
        if (!made.Success || !templates.Items.TryGetValue(device.Id, out TemplateItem? pda) || pda.Properties is not { } look)
        {
            logger.Error($"[FieldTerminal] The {device.Name} item could not be made: {string.Join(", ", made.Errors ?? [])}");
            return $"{device.Name} missing";
        }

        // Changed on the finished copy: values left out of the details above would be written as zero.
        look.Width = look.Height = 1;
        look.Weight = 0;
        look.BackgroundColor = "orange"; // as the game's special items
        look.CanSellOnRagfair = false;
        look.ExaminedByDefault = true;
        if (modelled) look.Prefab = new Prefab { Path = device.Model, Rcid = "" };
        else logger.Warning($"[FieldTerminal] The model of the {device.Name} is missing, it looks like a wallet");
        look.Grids =
        [
            new Grid
            {
                Name = "main", Id = device.Grid, Parent = device.Id, Prototype = GridPrototype,
                Properties = new GridProperties
                {
                    CellsH = 1, CellsV = 1, MinCount = 0, MaxCount = 0, MaxWeight = 0, IsSortingTable = false,
                    Filters = [new GridFilter { Filter = [.. BatteryItems.Select(b => (MongoId)b)], ExcludedFilter = [] }],
                },
            },
        ];

        // The game's own durability, see PdaWear in the client part. Without these two the server refuses the repair. With zero it does not take anything off the most
        // that the PDA can have. No durability here: the server would then make up some for PDAs that it hands out.
        look.MinRepairDegradation = look.MaxRepairDegradation = 0;
        look.RepairCost = RepairCost;

        int slots = 0;
        foreach (TemplateItem pocket in templates.Items.Values) // every kind of pockets that has them, also those of other mods
            foreach (Slot slot in pocket.Properties?.Slots ?? [])
                if (slot.Name?.StartsWith("SpecialSlot") == true && slot.Properties?.Filters?.FirstOrDefault()?.Filter is { } allowed && allowed.Add(device.Id)) slots++;

        // Else Fence, the scav case and some quests hand it out, without a battery inside.
        loot.RewardItemBlacklist.Add(device.Id);
        loot.LootableItemBlacklist.Add(device.Id);

        bool sold = mechanic != null && Sell(mechanic, device.Offer, device.Id, device.Price, device.Level, device.Inside);
        return $"{device.Name}: own model {modelled}, {slots} special slots, sold by Mechanic {sold} at level {device.Level}, ready";
    }

    private string Make(Drive drive, Trader? mechanic)
    {
        CreateItemResult made = items.CreateItemFromClone(new NewItemFromCloneDetails
        {
            ItemTplToClone = FlashDrive, ParentId = Information, NewId = drive.Id, NewItemName = drive.ItemName,
            AddToFleaPriceDb = false,
            HandbookPriceRoubles = drive.Price, HandbookParentId = InformationItems,
            Locales = new Dictionary<string, LocaleDetails>
            {
                ["en"] = new() { Name = drive.Name, ShortName = drive.ShortName, Description = drive.Description },
            },
        }, typeof(ItemSetup).Assembly);
        if (!made.Success || !templates.Items.TryGetValue(drive.Id, out TemplateItem? item) || item.Properties is not { } look)
        {
            logger.Error($"[FieldTerminal] The {drive.Name} could not be made: {string.Join(", ", made.Errors ?? [])}");
            return $"{drive.ShortName} missing";
        }
        look.Prefab = new Prefab { Path = drive.Model, Rcid = "" };
        look.BackgroundColor = "orange";
        look.CanSellOnRagfair = false;
        // What is on a drive with an update is unknown until the player has examined one. It is the game that remembers.
        look.ExaminedByDefault = drive.IsGone || drive.Offer.Length == 0;
        look.DiscardLimit = -1;
        // One with a recording goes to the task items, as the game's own tapes do.
        look.QuestItem = drive.Tape.Length > 0;
        // Only from Mechanic: anything of this kind would otherwise turn up as loot and as a reward.
        loot.RewardItemBlacklist.Add(drive.Id);
        loot.LootableItemBlacklist.Add(drive.Id);
        if (!AreSold || drive.IsGone || drive.Offer.Length == 0) return $"{drive.ShortName} not sold";
        return $"{drive.ShortName} sold by Mechanic {mechanic != null && Sell(mechanic, drive.Offer, drive.Id, drive.Price, 1)}";
    }

    private static bool Sell(Trader trader, string offer, string item, double price, int level, string? inside = null)
    {
        if (trader.Assort is not { } shop) return false;
        MongoId id = offer;
        if (shop.Items.Any(i => i.Id.Equals(id))) return true;
        shop.Items.Add(new Item { Id = id, Template = item, ParentId = "hideout", SlotId = "hideout", Upd = new Upd { UnlimitedCount = true, StackObjectsCount = 999999 } });
        // Nobody else sells these batteries, so a new PDA has to come with one.
        if (inside != null)
            shop.Items.Add(new Item { Id = inside, Template = Cells, ParentId = offer, SlotId = "main", Location = new ItemLocationOrIndex(new ItemLocation { X = 0, Y = 0, R = ItemRotation.Horizontal }) });
        shop.BarterScheme[id] = [[new BarterScheme { Count = price, Template = Money.ROUBLES }]];
        shop.LoyalLevelItems[id] = level;
        return true;
    }
}

/// <summary>Only Mechanic repairs the PDAs. After all other mods, which may have brought traders of their own.</summary>
[Injectable(TypePriority = OnLoadOrder.PostLoad + 1000)]
public class RepairSetup(ISptLogger<RepairSetup> logger, TradersTable traders) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            int others = 0;
            foreach ((MongoId id, Trader trader) in traders)
            {
                if (id.Equals(Traders.MECHANIC) || trader.Base?.Repair is not { } repair) continue;
                repair.ExcludedCategory ??= [];
                foreach (ItemSetup.Device pda in ItemSetup.Pdas) if (!repair.ExcludedCategory.Contains(pda.Id)) repair.ExcludedCategory.Add(pda.Id);
                others++;
            }
            logger.Info($"[FieldTerminal] Only Mechanic repairs the PDA, {others} other traders do not");
        }
        catch (Exception e) { logger.Warning($"[FieldTerminal] Other traders than Mechanic may offer to repair the PDA: {e.Message}"); }
        return Task.CompletedTask;
    }
}
