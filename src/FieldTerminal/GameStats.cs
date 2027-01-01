using Comfort.Common;
using EFT;
using EFT.Counters;
using EFT.HandBook;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// Collects the numbers of this raid from the game: what the player carries is worth, and what the game itself counts.
/// Items are priced a few per frame, once at the start of the raid and then only while the page is shown.
/// </summary>
internal sealed class GameStats(Player player)
{
    private const double MostMilliseconds = 0.4;

    private readonly SinceStart _headshots = new(), _shots = new(), _hits = new(), _damage = new(), _armor = new(), _healed = new(), _fractures = new(), _medicines = new(), _meals = new(),
        _bodies = new(), _containers = new(), _safes = new(), _found = new(), _cash = new(), _experience = new();
    private readonly Dictionary<string, double> _prices = [];
    private readonly System.Diagnostics.Stopwatch _watch = new();
    private readonly List<Kill> _kills = [];
    private readonly List<Valued> _valued = [];
    private Il2CppSystem.Collections.Generic.List<Item>? _items;
    private int _next, _victims = -1;
    private float _nextCount, _nextItems;
    private bool _reportedError;
    private double? _startValue;
    private double _value, _bestValue, _walked, _healthLost;
    private float _health = -1f, _nextHealth;
    private readonly float _start = Time.time;
    private bool _listed, _shown;
    private float _noCountBefore;
    private Brought? _brought;
    private string _best = "";
    private Vector3? _lastPlace;

    public StatsPage Page { get; private set; } = new();

    /// <param name="shown">The page is in view, so the worth of the items is kept up to date.</param>
    public void Step(bool shown)
    {
        try
        {
            Walk();
            WatchHealth();
            if (shown || _startValue == null) CountItems();
            bool comes = shown && !_shown;
            _shown = shown;
            if (Time.time < _nextCount && !(comes && Time.time >= _noCountBefore)) return;
            // Nobody sees it: seldom, but never not at all, or the game's own start from zero would be missed.
            _nextCount = Time.time + (shown || Time.time < _start + 60f ? 1f : 10f);
            Count();
        }
        catch (Exception e)
        {
            _nextCount = _nextItems = _noCountBefore = Time.time + 5f;
            _items = null;
            if (!_reportedError) Plugin.Logger.LogWarning($"Raid statistics could not be read: {e}");
            _reportedError = true;
        }
    }

    private void Walk()
    {
        Vector3 place = player.Position;
        if (_lastPlace is { } last)
        {
            float step = new Vector2(place.x - last.x, place.z - last.z).magnitude;
            if (step < 2f) _walked += step; // more than that in one frame is being moved, not walking
        }
        _lastPlace = place;
    }

    /// <summary>Adds up what was lost, whatever took it: bullets, bleeding, a fall, thirst.</summary>
    private void WatchHealth()
    {
        if (Time.time < _nextHealth) return;
        _nextHealth = Time.time + 0.2f;
        float health = player.HealthController.GetBodyPartHealth(EBodyPart.Common).Current;
        if (health < _health) _healthLost += _health - health;
        _health = health;
    }

    private void Count()
    {
        ProfileStats stats = player.Profile.EftStats;
        CountersCollection counters = stats.SessionCounters;
        if (!_listed && Time.time > _start + 120f) List(counters);
        double Sum(params CountersCollection.Identifier[] keys) => keys.Sum(k => counters.Get(k));

        // The list can still hold the last raid at the very start, until the game clears it.
        var victims = stats.Victims;
        int count = victims?.Count ?? 0;
        if (_victims < 0) _victims = count;
        if (count < _victims) { _victims = 0; _kills.Clear(); }
        for (; _victims < count; _victims++) _kills.Add(Read(victims![_victims]));

        IHealthController health = player.HealthController;
        Page = new StatsPage
        {
            Value = _value, Gained = _value - (_startValue ?? _value), BestName = _best, BestValue = _bestValue, Kills = _kills.ToArray(),
            Headshots = (int)_headshots.Read(Sum(PredefinedCounters.HeadShots)), Shots = (int)_shots.Read(Sum(PredefinedCounters.AmmoUsed)),
            Hits = (int)_hits.Read(Sum(PredefinedCounters.HitCount)), Damage = _damage.Read(Sum(PredefinedCounters.CauseBodyDamage)),
            ArmorDamage = _armor.Read(Sum(PredefinedCounters.CauseArmorDamage)),
            Health = health.GetBodyPartHealth(EBodyPart.Common).Current, MostHealth = health.GetBodyPartHealth(EBodyPart.Common).Maximum,
            HealthLost = _healthLost, Energy = health.Energy.Current, Water = health.Hydration.Current,
            Healed = _healed.Read(Sum(PredefinedCounters.Heal)), Fractures = (int)_fractures.Read(Sum(PredefinedCounters.Fractures)),
            Medicines = (int)_medicines.Read(Sum(PredefinedCounters.Medicines)), Meals = (int)_meals.Read(Sum(PredefinedCounters.UsedFoods, PredefinedCounters.UsedDrinks)),
            Bodies = (int)_bodies.Read(Sum(PredefinedCounters.BodiesLooted)), Containers = (int)_containers.Read(Sum(PredefinedCounters.LockableContainers)),
            Safes = (int)_safes.Read(Sum(PredefinedCounters.SafeLooted)), Cash = _cash.Read(Sum(PredefinedCounters.MoneyRub)),
            Items = (int)_found.Read(Sum(PredefinedCounters.Weapons, PredefinedCounters.Ammunitions, PredefinedCounters.Mods, PredefinedCounters.ThrowWeapons, PredefinedCounters.SpecialItems,
                PredefinedCounters.FoodDrinks, PredefinedCounters.Keys, PredefinedCounters.BartItems, PredefinedCounters.Equipments)),
            Walked = _walked, Weight = player.Inventory.TotalWeight.Value, Experience = _experience.Read(stats.TotalSessionExperience), Seconds = Time.time - _start,
        };
    }

    /// <summary>Once per raid: what the game counts, to compare the page with.</summary>
    private void List(CountersCollection counters)
    {
        _listed = true;
        (string, CountersCollection.Identifier)[] all = [("Hits", PredefinedCounters.HitCount), ("AmmoUsed", PredefinedCounters.AmmoUsed), ("AmmoReached", PredefinedCounters.AmmoReached),
            ("BodyDamage", PredefinedCounters.CauseBodyDamage), ("ArmorDamage", PredefinedCounters.CauseArmorDamage), ("Heal", PredefinedCounters.Heal), ("Pedometer", PredefinedCounters.Pedometer),
            ("Bodies", PredefinedCounters.BodiesLooted), ("Safes", PredefinedCounters.SafeLooted), ("Lockable", PredefinedCounters.LockableContainers), ("MobContainers", PredefinedCounters.MobContainers),
            ("Rubles", PredefinedCounters.MoneyRub), ("Barter", PredefinedCounters.BartItems), ("LongestKill", PredefinedCounters.LongestKillShot)];
        Plugin.Logger.LogInfo($"Game counters after two minutes: {string.Join(", ", all.Select(c => $"{c.Item1} {counters.Get(c.Item2):F1}"))}");
    }

    private static Kill Read(VictimStats v)
    {
        KillKind kind = RaidStats.Kind(v.Side.ToString(), v.Role.ToString(), WildSpawnTypeExtension.IsBoss(v.Role), WildSpawnTypeExtension.IsFollower(v.Role));
        // Only players and bosses have a name that means something.
        string name = kind is KillKind.Pmc or KillKind.Boss ? TaskPage.Plain(Text(v.Name)) : "", weapon = Text(v.Weapon);
        if (weapon.Length > 24 && !weapon.Contains(' ')) weapon = ""; // still an id: the game has no name for it
        Plugin.Logger.LogInfo($"Kill: {kind}, role {v.Role}, side {v.Side}, {weapon}, {v.Distance:F0} m, {v.BodyPart}");
        return new Kill(kind, name, TaskPage.Plain(weapon), v.Distance, v.BodyPart == EBodyPart.Head);
    }

    private static string Text(string? key) => string.IsNullOrEmpty(key) ? "" : LocalizationExtensions.Localized(key, EStringCase.None) ?? key;

    private void CountItems()
    {
        if (_items == null)
        {
            if (Time.time < _nextItems) return;
            Handbook? book = Book();
            if (book == null) { _nextItems = Time.time + 2f; return; }
            _items = new Il2CppSystem.Collections.Generic.List<Item>();
            player.Inventory.GetPlayerItemsNonAlloc(_items, EPlayerItems.Equipment);
            _valued.Clear();
            _next = 0;
        }
        _watch.Restart();
        while (_next < _items.Count)
        {
            Item item = _items[_next++];
            // A secure container is never lost and never loot. What lies in it is in this list by itself.
            if (item != null && item.TryCast<MobContainer>() == null)
            {
                int amount = Math.Max(1, item.StackObjectsCount);
                _valued.Add(new Valued(item.Id, Owner(item), Price(item) * amount, item.StringTemplateId, amount, item.StackMaxSize > 1));
            }
            if (_watch.Elapsed.TotalMilliseconds > MostMilliseconds) return;
        }

        _brought ??= new Brought(_valued);
        _value = RaidStats.Worth(_valued).Total;
        (_, string best, _bestValue) = RaidStats.Worth(_brought.Found(_valued));
        string before = _best;
        _best = "";
        for (int i = 0; i < _items.Count && best.Length > 0; i++)
            if (_items[i]?.Id == best) { _best = TaskPage.Plain(Text(_items[i].Name)); break; }
        if (_startValue == null)
        {
            _startValue = _value;
            Plugin.Logger.LogInfo($"Carried at the start: {_items.Count} items, worth {_value:F0}");
        }
        if (_best != before && _best.Length > 0) Plugin.Logger.LogInfo($"Most valuable find: {_best} {_bestValue:F0}");
        _items = null;
        _nextItems = Time.time + 2f;
        _nextCount = 0f;
    }

    private static Handbook? Book() => Singleton<Handbook>.Instance ?? ItemUiContext.Instance?.Handbook;

    private double Price(Item item)
    {
        string id = item.StringTemplateId;
        if (_prices.TryGetValue(id, out double price)) return price;
        try { price = Book()!.GetBasePrice(item.TemplateId); }
        catch (Exception) { price = 0; } // pockets and the like are not in the handbook
        return _prices[id] = price;
    }

    /// <summary>What an attachment, a plate or a cartridge belongs to. Things lying in a bag or rig belong to themselves.</summary>
    private static string Owner(Item item)
    {
        for (int depth = 0; depth < 12; depth++)
        {
            ItemAddress? place = item.Parent;
            if (place == null || place.TryCast<GridItemAddress>() != null) break;
            Item? parent = place.Container?.ParentItem;
            if (parent == null || parent.TryCast<InventoryEquipment>() != null) break;
            // Special slots and the like sit in the pockets, which are not worth anything themselves.
            if (parent.Parent?.Container?.ID == "Pockets") break;
            item = parent;
        }
        return item.Id;
    }
}
