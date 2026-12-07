using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The runescarred berserker's runescars by the book (Unapproachable East, Scribe Runescar), in place of PRC8's scripts
/// while <see cref="ForkSystems.Runescars"/> is on. A scar stores one spell of the class's list on one of seven places of
/// the body. Scribing takes an hour, 5 gp x spell level x caster level, 1/25 of that in XP and 1d6 damage per spell
/// level; the class's table says how many of each level can be scribed between rests. The caster level is the scribe's
/// choice, from the lowest class level that knows the level up to the class level. Activating a scar is a standard action
/// (the place's own feat), affects only the scribe or an item the scribe carries, and uses the scar up; the save DC is
/// 10 + spell level + Wisdom modifier.
/// Low-light vision, air walk and spell immunity are on the list once the data has their spells (see <see cref="Added"/>).
/// </summary>
public static class ForkRunescars
{
    public const int Class = 134, ScribeFeat = 2361, Places = 7, Tiers = 5;
    /// <summary>The feat spell of Scribe Runescar.</summary>
    public const int ScribeSpell = 2777;
    const int GreaterMagicWeapon = 545, KeenEdge = 539, RuneDimensionDoor = 2053, RuneDimensionDoorSelf = 2054;
    const int DamageMagical = 8;
    public const string ScarLocal = "OW_RS_", ScarLevelLocal = "OW_RS_CL_", UsedLocal = "OW_RS_USED_",
        PresetLocal = "OW_RS_P_", PresetLevelLocal = "OW_RS_PCL_", PickLocal = "OW_RS_PICK_", PickItemLocal = "OW_RS_ITEM_";

    /// <summary>The places in the order of their numbers (1-7): the activating feat and the spell that feat casts.</summary>
    public static readonly IReadOnlyList<(string Name, int Feat, int FeatSpell)> Place =
    [
        ("Face", 2368, 2784), ("Left arm", 2366, 2780), ("Left chest", 2364, 2782), ("Left hand", 2362, 2778),
        ("Right arm", 2367, 2781), ("Right chest", 2365, 2783), ("Right hand", 2363, 2779),
    ];

    /// <summary>The class's runescar list by spell level (index 0 = level 1), as rows of spells.2da.</summary>
    public static readonly IReadOnlyList<int[]> SpellList =
    [
        [34, 414, 136, 138, 139, 140, 150, 157, 415],
        [49, 9, 35, 365, 90, KeenEdge, 137],
        [31, 38, 42, 62, 78, GreaterMagicWeapon],
        [88, 126, 152, 3139, 172],
        [2076, RuneDimensionDoor, 79, 130, 168],
    ];

    /// <summary>The spells of the book's list the base data lacks, found by their spells.2da label: (label, spell level).</summary>
    public static readonly IReadOnlyList<(string Label, int Tier)> Added =
        [("ZH_LowLightVision", 1), ("ZH_AirWalk", 3), ("ZH_SpellImmunity", 4)];

    /// <summary>The list of one spell level as the loaded data has it: <see cref="SpellList"/> and what is there of <see cref="Added"/>.</summary>
    public static IEnumerable<int> ListOf(World w, int tier)
    {
        if (tier is < 1 or > Tiers) yield break;
        foreach (int spell in SpellList[tier - 1]) yield return spell;
        var spells = w.Resources.TwoDA("spells");
        foreach (var (label, level) in Added)
            if (level == tier && spells.Find("Label", label) is >= 0 and var row) yield return row;
    }

    /// <summary>Runescars of each spell level (1-5) a class level can scribe between rests.</summary>
    static readonly int[][] PerDay =
    [
        [1, 0, 0, 0, 0], [2, 0, 0, 0, 0], [2, 1, 0, 0, 0], [3, 2, 0, 0, 0], [3, 2, 1, 0, 0],
        [3, 3, 2, 0, 0], [4, 3, 2, 1, 0], [4, 3, 3, 2, 0], [4, 4, 3, 2, 1], [4, 4, 3, 3, 2],
    ];

    public enum Error { None, Off, NotScribe, Place, Occupied, Spell, Tier, NoUses, Wisdom, CasterLevel, Gold, Experience, InCombat, Empty, SubSpell, Item }

    public static string Text(Error e) => e switch
    {
        Error.Off => "The new runescars are not in play.",
        Error.NotScribe => "Only a runescarred berserker can scribe runescars.",
        Error.Place => "There is no such place on the body.",
        Error.Occupied => "That place already carries a runescar.",
        Error.Spell => "That spell can't be scribed as a runescar.",
        Error.Tier => "You can't scribe runescars of that spell level yet.",
        Error.NoUses => "You have no runescar of that spell level left to scribe until you rest.",
        Error.Wisdom => "Your Wisdom is too low for that spell level.",
        Error.CasterLevel => "That caster level is not possible for this runescar.",
        Error.Gold => "You don't have the gold for the materials.",
        Error.Experience => "Scribing it would cost you a level.",
        Error.InCombat => "You can't scribe a runescar while fighting.",
        Error.Empty => "You don't have a runescar there.",
        Error.SubSpell => "Choose which form of the spell the runescar releases.",
        Error.Item => "The runescar needs a weapon you carry.",
        _ => "",
    };

    public static bool Enabled(World w) => ForkSystems.On(w, ForkSystems.Runescars);

    public static int Level(Creature c) => CreatureRules.ClassLevel(c, Class);

    public static bool CanScribe(World w, Creature c) => Level(c) > 0 && CreatureRules.HasFeat(w, c, ScribeFeat, ignoreUses: true);

    /// <summary>The spell level a spell has on the runescar list (1-5), or 0.</summary>
    public static int TierOf(World w, int spell)
    {
        for (int tier = 1; tier <= Tiers; tier++)
            if (ListOf(w, tier).Contains(spell)) return tier;
        return 0;
    }

    public static int UsesPerDay(int classLevel, int tier) =>
        classLevel <= 0 || tier is < 1 or > Tiers ? 0 : PerDay[Math.Min(classLevel, PerDay.Length) - 1][tier - 1];

    public static int UsesLeft(Creature c, int tier) =>
        Math.Max(0, UsesPerDay(Level(c), tier) - c.Locals.Ints.GetValueOrDefault(UsedLocal + tier));

    /// <summary>The lowest caster level a runescar of a spell level can have: the class level that first scribes it.</summary>
    public static int MinCasterLevel(int tier) => tier * 2 - 1;

    public static int GoldCost(int tier, int casterLevel) => 5 * tier * casterLevel;

    public static int XpCost(int tier, int casterLevel) => GoldCost(tier, casterLevel) / 25;

    /// <summary>The scar on a place (1-7): the spell and its caster level, or null.</summary>
    public static (int Spell, int CasterLevel)? Scar(Creature c, int place) =>
        c.Locals.Ints.GetValueOrDefault(ScarLocal + place) is > 0 and var s
            ? (s - 1, c.Locals.Ints.GetValueOrDefault(ScarLevelLocal + place)) : null;

    public static (int Spell, int CasterLevel)? Preset(Creature c, int place) =>
        c.Locals.Ints.GetValueOrDefault(PresetLocal + place) is > 0 and var s
            ? (s - 1, c.Locals.Ints.GetValueOrDefault(PresetLevelLocal + place)) : null;

    public static Error Check(World w, Creature c, int place, int spell, int casterLevel)
    {
        if (!Enabled(w)) return Error.Off;
        if (!CanScribe(w, c) || c.IsDead) return Error.NotScribe;
        if (place is < 1 or > Places) return Error.Place;
        if (Scar(c, place) != null) return Error.Occupied;
        int tier = TierOf(w, spell);
        if (tier == 0) return Error.Spell;
        if (UsesPerDay(Level(c), tier) == 0) return Error.Tier;
        if (UsesLeft(c, tier) == 0) return Error.NoUses;
        if (CreatureRules.AbilityScore(w, c, NwRules.AbilityWis) < 10 + tier) return Error.Wisdom;
        if (casterLevel < MinCasterLevel(tier) || casterLevel > Level(c)) return Error.CasterLevel;
        if (c.Gold < GoldCost(tier, casterLevel)) return Error.Gold;
        int xp = XpCost(tier, casterLevel);
        if (xp > 0 && c.Experience - xp < ItemCrafting.XpFloor(w, c)) return Error.Experience;
        if (w.System<SkillSystem>().InCombat(c)) return Error.InCombat;
        return Error.None;
    }

    /// <summary>
    /// Scribes a runescar: pays for it, lets the hour pass (only where one player plays: the calendar is everyone's),
    /// marks the place and then deals the pain.
    /// </summary>
    public static Error Scribe(World w, Creature c, int place, int spell, int casterLevel)
    {
        var error = Check(w, c, place, spell, casterLevel);
        if (error != Error.None) return error;
        int tier = TierOf(w, spell), gold = GoldCost(tier, casterLevel), xp = XpCost(tier, casterLevel);
        bool unpaid = ForkCheat.NoCost(c);
        if (!unpaid && !w.Inventory.ChangeGold(c, -gold)) return Error.Gold;
        if (!unpaid && xp > 0) CreatureRules.SetXP(w, c, c.Experience - xp);
        if (w.AllObjects.OfType<Creature>().Count(p => p is { IsPC: true, HasPlayer: true }) <= 1) w.Clock.AddHours(1);
        Set(c, ScarLocal + place, spell + 1);
        Set(c, ScarLevelLocal + place, casterLevel);
        if (!unpaid) Set(c, UsedLocal + tier, c.Locals.Ints.GetValueOrDefault(UsedLocal + tier) + 1);
        var k = Scripting.EffectConstants.Of(w);
        var pain = new Scripting.Effect { Type = k.Damage, Creator = c.Id };
        var dice = w.System<Combat.CombatSystem>().Dice;
        pain.Ints[0] = Enumerable.Range(0, tier).Sum(_ => dice.Roll(6));
        pain.Ints[1] = DamageMagical;
        w.System<EffectSystem>().Apply(pain, k.Instant, c, 0);
        return Error.None;
    }

    /// <summary>Remembers the scars carried now as the preset.</summary>
    public static void SavePreset(Creature c)
    {
        for (int place = 1; place <= Places; place++)
        {
            var scar = Scar(c, place);
            Set(c, PresetLocal + place, scar is { } s ? s.Spell + 1 : 0);
            Set(c, PresetLevelLocal + place, scar?.CasterLevel ?? 0);
        }
    }

    public static void ClearPreset(Creature c)
    {
        for (int place = 1; place <= Places; place++)
        {
            Set(c, PresetLocal + place, 0);
            Set(c, PresetLevelLocal + place, 0);
        }
    }

    /// <summary>Scribes what the preset has on the empty places; stops at the first one that can't be made.</summary>
    public static (Error Error, int Place, int Made) ScribePreset(World w, Creature c)
    {
        int made = 0;
        for (int place = 1; place <= Places; place++)
        {
            if (Preset(c, place) is not { } p || Scar(c, place) != null) continue;
            var error = Scribe(w, c, place, p.Spell, p.CasterLevel);
            if (error != Error.None) return (error, place, made);
            made++;
        }
        return (Error.None, 0, made);
    }

    /// <summary>The forms a scar's spell can be released as (spells.2da SubRadSpell1-5); empty when it has only one.</summary>
    public static List<int> Forms(World w, int spell)
    {
        var forms = new List<int>();
        if (spell == RuneDimensionDoor) return forms;   // a runescar only ever moves its bearer
        for (int i = 1; i <= 5; i++)
            if (int.TryParse(SpellTable.Get(w, spell, "SubRadSpell" + i), out int sub) && sub > 0) forms.Add(sub);
        return forms;
    }

    public static bool NeedsWeapon(int spell) => spell is GreaterMagicWeapon or KeenEdge;

    /// <summary>Whether a scar can go off as things stand, with the form and the item picked (or none).</summary>
    public static Error CheckUse(World w, Creature c, int place, int form, Item? item, out int cast, out GameObject target)
    {
        cast = -1;
        target = c;
        if (!Enabled(w)) return Error.Off;
        if (place is < 1 or > Places) return Error.Place;
        if (Scar(c, place) is not { } scar) return Error.Empty;
        cast = scar.Spell == RuneDimensionDoor ? RuneDimensionDoorSelf : scar.Spell;
        var forms = Forms(w, scar.Spell);
        if (forms.Count > 0)
        {
            if (!forms.Contains(form)) return Error.SubSpell;
            cast = form;
        }
        if (NeedsWeapon(scar.Spell))
        {
            item ??= c.Equipment.GetValueOrDefault(EquipSlot.RightHand);
            if (item == null || w.Inventory.Owner(item) != c) return Error.Item;
            target = item;
        }
        return Error.None;
    }

    /// <summary>Releases the scar's spell and uses the scar up. The caller has spent the action.</summary>
    public static Error Release(World w, Creature c, int place, int form = -1, Item? item = null)
    {
        var error = CheckUse(w, c, place, form, item, out int cast, out var target);
        if (error != Error.None) return error;
        var scar = Scar(c, place)!.Value;
        int tier = TierOf(w, scar.Spell);
        int dc = 10 + tier + CreatureRules.AbilityModifier(w, c, NwRules.AbilityWis);
        if (!ForkCastAs.Cast(w, c, cast, target, default, scar.CasterLevel, Class, tier, dc)) return Error.Spell;
        Set(c, ScarLocal + place, 0);
        Set(c, ScarLevelLocal + place, 0);
        return Error.None;
    }

    /// <summary>A full rest lets the class's runescars of the day be scribed again; the scars stay.</summary>
    public static void Rested(Creature c)
    {
        for (int tier = 1; tier <= Tiers; tier++) Set(c, UsedLocal + tier, 0);
    }

    static void Set(Creature c, string name, int value)
    {
        if (value != 0) c.Locals.Ints[name] = value;
        else if (!c.Locals.Ints.Remove(name)) return;
        c.Locals.Touch(name);
    }

    [ModuleInitializer]
    internal static void Register() => ForkNativeSpells.Register(ForkSystems.Runescars, Handle,
        [ScribeSpell, .. Place.Select(p => p.FeatSpell)]);

    /// <summary>The class's own feats: Scribe Runescar opens the window, a place's feat sets its scar off.</summary>
    static bool Handle(NativeSpell s)
    {
        if (s.Caster is not Creature c) return false;
        if (s.SpellId == ScribeSpell)
        {
            Players.ForkRunescarPanel.Open(s.World, c);
            return true;
        }
        int place = 1;
        while (place <= Places && Place[place - 1].FeatSpell != s.SpellId) place++;
        if (place > Places) return false;
        int form = c.Locals.Ints.GetValueOrDefault(PickLocal + place) - 1;
        var item = c.Locals.Ints.GetValueOrDefault(PickItemLocal + place) is not 0 and var id ? s.World.Get<Item>(unchecked((uint)id)) : null;
        Set(c, PickLocal + place, 0);
        Set(c, PickItemLocal + place, 0);
        var error = Release(s.World, c, place, form, item);
        Players.ForkRunescarPanel.Released(s.World, c, error, place);
        if (error == Error.None) return true;
        s.World.Output?.SendMessage(c, Text(error));
        if (error == Error.SubSpell) Players.ForkRunescarPanel.Open(s.World, c);
        return true;
    }
}
