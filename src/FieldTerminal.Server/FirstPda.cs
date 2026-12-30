using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Commerce;

namespace FieldTerminal.Server;

/// <summary>
/// Every player gets one PDA. New characters start with it in the place of the game's audio recorder, because it plays the recordings. Characters that are there already
/// find it in a free special slot, once. Only with the USB drives: without them the PDA has no player.
/// Runs after all other mods, which may have brought editions of their own, and when the profiles are loaded.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.PostLoad + 1001)]
public class FirstPda(ISptLogger<FirstPda> logger, TemplateTable templates, SaveServer profiles, MailSendService mail) : IOnLoad
{
    public enum Gift { NoCharacter, HadItBefore, OwnsOne, InSlot, NoRoom }

    /// <summary>Kept in the profile, so that a PDA which was sold or lost does not come back. Never change it.</summary>
    private const string Mark = "TP9M-FieldTerminal first PDA";
    private const string Recorder = "6526909b539ee574cb624991", Rechargeable = "590a358486f77429692b2790";
    private const long MailStays = 365 * 24 * 3600;
    private static string Pda => ItemSetup.Pdas[0].Id;

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        if (!ItemSetup.AreSold || !templates.Items.ContainsKey(Pda)) return Task.CompletedTask;
        try { logger.Info($"[FieldTerminal] New players start with a PDA: {Start()}"); }
        catch (Exception e) { logger.Error($"[FieldTerminal] New players do not start with a PDA: {e}"); }
        foreach ((MongoId id, SptProfile profile) in profiles.GetProfiles())
        {
            if (profiles.IsProfileInvalidOrUnloadable(id)) continue;
            string name = profile.ProfileInfo?.Username ?? id.ToString();
            try
            {
                Gift given = Give(profile, templates.Items);
                if (given == Gift.NoRoom)
                    mail.SendSystemMessageToPlayer(id, "Here is your Field PDA-7M. Your special slots are full, so it comes by mail.", New(new MongoId().ToString(), "main"), MailStays);
                if (given is Gift.InSlot or Gift.NoRoom) logger.Success($"[FieldTerminal] {name} got a PDA {(given == Gift.InSlot ? "in a special slot" : "by mail, the special slots are full")}");
                if (given is Gift.OwnsOne or Gift.InSlot or Gift.NoRoom) (profile.SptData!.ReceivedGifts ??= []).Add(new ReceivedGift { GiftId = Mark, Current = 1, TimestampLastAccepted = DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
            }
            catch (Exception e) { logger.Error($"[FieldTerminal] {name} did not get a PDA: {e}"); }
        }
        return Task.CompletedTask;
    }

    /// <summary>The gear of the tutorial is only lent, the server throws it away afterwards. What a player keeps is in the character that each edition starts with.</summary>
    private string Start()
    {
        int lent = 0, kept = 0;
        foreach (List<Item> gear in templates.TutorialLoadout?.Values ?? Enumerable.Empty<List<Item>>()) lent += Swap(gear);
        foreach (ProfileSides edition in templates.Profiles.Values)
            foreach (TemplateSide? side in new[] { edition.Bear, edition.Usec })
                if (side?.Character?.Inventory?.Items is { } gear) kept += Swap(gear);
        return $"{lent} in the tutorial, {kept} characters";
    }

    /// <summary>Puts the first PDA with a rechargeable battery in the place of a recorder that is worn. It keeps the recorder's own ID.</summary>
    public static int Swap(List<Item> gear)
    {
        Item[] worn = [.. gear.Where(i => i.Template.Equals((MongoId)Recorder) && IsSpecial(i.SlotId))];
        foreach (Item one in worn)
        {
            one.Template = Pda;
            gear.Add(Battery(one));
        }
        return worn.Length;
    }

    /// <summary>A PDA in the first free special slot of a character that has none. Nothing of the player's is moved or taken away.</summary>
    public static Gift Give(SptProfile profile, Dictionary<MongoId, TemplateItem> known)
    {
        if (profile.SptData is not { } spt || profile.CharacterData?.PmcData?.Inventory is not { Items: { Count: > 0 } items } inventory) return Gift.NoCharacter;
        if (spt.ReceivedGifts?.Any(g => g.GiftId == Mark) == true) return Gift.HadItBefore;
        if (items.Any(i => ItemSetup.Pdas.Any(p => i.Template.Equals((MongoId)p.Id)))) return Gift.OwnsOne;
        // Equipment stands have pockets too.
        if (items.FirstOrDefault(i => i.SlotId == "Pockets" && i.ParentId == inventory.Equipment?.ToString()) is not { } pockets || !known.TryGetValue(pockets.Template, out TemplateItem? kind)) return Gift.NoRoom;
        string? free = kind.Properties?.Slots?
            .Where(s => IsSpecial(s.Name) && s.Properties?.Filters?.FirstOrDefault()?.Filter?.Contains(Pda) == true)
            .Select(s => s.Name).FirstOrDefault(slot => !items.Any(i => i.ParentId == pockets.Id.ToString() && i.SlotId == slot));
        if (free == null) return Gift.NoRoom;
        items.AddRange(New(pockets.Id.ToString(), free));
        return Gift.InSlot;
    }

    private static bool IsSpecial(string? slot) => slot?.StartsWith("SpecialSlot") == true;

    private static List<Item> New(string parent, string slot)
    {
        var pda = new Item { Id = new MongoId(), Template = Pda, ParentId = parent, SlotId = slot };
        return [pda, Battery(pda)];
    }

    private static Item Battery(Item pda) => new() { Id = new MongoId(), Template = Rechargeable, ParentId = pda.Id.ToString(), SlotId = "main", Location = new ItemLocationOrIndex(new ItemLocation { X = 0, Y = 0, R = ItemRotation.Horizontal }) };
}
