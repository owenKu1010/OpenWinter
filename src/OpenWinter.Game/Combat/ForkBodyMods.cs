using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// What a creature's race, feats, class levels, form and spells add to the opposed checks of the maneuvers (tabletop
/// rules). fork_bodymod.2da: who (Feat, Race, Class with Level, Appearance, Spell: all that are filled must hold; Local, a
/// creature local that must not be 0), which checks (Moves, letters of g grapple, b bull rush, o overrun, t trip,
/// d disarm), which side (Side 0 both, 1 making it, 2 resisting it) and what: Bonus (with Local and no Bonus, the
/// local's own value), Ability (0-5, that ability's modifier), Size (counts as so many sizes larger: Powerful Build),
/// Each times the value of the creature local EachLocal (a soulmeld's +1 for each point of essentia in it).
/// fork_charge.2da: what the same kinds of rows add to a charge (Attack, AC as a further penalty, Dice like 2d6, Flat,
/// Powerful for the dice of Powerful Charge by size, Pounce 1 a full attack or 2 one with each weapon and no +2, Need
/// 1 a target denied its Dexterity, 2 a light weapon, 3 a light weapon and no weapon in the off hand, 4 bare hands;
/// Npc 1 for a creature nobody plays to open a fight with a charge; Group, of whose rows only the first that fits counts;
/// EachAttack and EachFlat times the value of the creature local EachLocal).
/// </summary>
public static class ForkBodyMods
{
    public const char Grapple = 'g', BullRush = 'b', Overrun = 'o', Trip = 't', Disarm = 'd';
    const string Table = "fork_bodymod", ChargeTable = "fork_charge";

    /// <summary>Whether the row's Feat, Race, Class and Level, Appearance and Spell (those filled in) all fit the creature; a row naming none fits nobody unless it names a Local.</summary>
    public static bool Fits(World w, TwoDA t, int i, Creature c)
    {
        bool any = false;
        if (t.ColumnIndex("ForkSystemOnly") >= 0 && !ForkSystems.Allows(w, t.Get(i, "ForkSystemOnly"))) return false;   // request 535: a row of one version of a system only
        if (t.GetInt(i, "Feat", -1) is >= 0 and var feat) { any = true; if (!CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return false; }
        if (t.GetInt(i, "Race", -1) is >= 0 and var race) { any = true; if (c.Race != race) return false; }
        if (t.GetInt(i, "Class", -1) is >= 0 and var cls) { any = true; if (CreatureRules.ClassLevel(c, cls) < Math.Max(1, t.GetInt(i, "Level", 1))) return false; }
        if (t.GetInt(i, "Appearance", -1) is >= 0 and var look) { any = true; if (c.AppearanceType != look) return false; }
        if (t.GetInt(i, "Spell", -1) is >= 0 and var spell) { any = true; if (!c.Effects.Any(e => e.SpellId == spell)) return false; }
        string local = t.Get(i, "Local");
        if (local.Length > 0) { any = true; if (c.Locals.Ints.GetValueOrDefault(local) == 0) return false; }
        return any;
    }

    /// <summary>The sum of what the creature's rows add to this check, making it or resisting it.</summary>
    public static int Bonus(World w, Creature c, char move, bool resisting)
    {
        var t = w.Resources.TwoDA(Table);
        int sum = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!t.Get(i, "Moves").Contains(move, StringComparison.OrdinalIgnoreCase)) continue;
            int side = t.GetInt(i, "Side", 0);
            if (side == 1 && resisting || side == 2 && !resisting || !Fits(w, t, i, c)) continue;
            string local = t.Get(i, "Local");
            sum += t.IsEmpty(i, "Bonus") && local.Length > 0 ? c.Locals.Ints.GetValueOrDefault(local) : t.GetInt(i, "Bonus", 0);
            if (t.GetInt(i, "Ability", -1) is >= 0 and <= 5 and var ability) sum += CreatureRules.AbilityModifier(w, c, ability);
            if (t.Get(i, "EachLocal") is { Length: > 0 } each) sum += t.GetInt(i, "Each", 1) * c.Locals.Ints.GetValueOrDefault(each);
        }
        if (resisting) sum += ForkCombatFocus.Stability(w, c);   // PHB2 Combat Stability
        return sum + ForkBonuses.ToManeuver(w, c, move);   // request 396: what OW_Grant gave (Grapple, Trip, Bullrush, Disarm)
    }

    /// <summary>How many sizes larger the creature counts as for this check (the most of its rows).</summary>
    public static int SizeStep(World w, Creature c, char move)
    {
        var t = w.Resources.TwoDA(Table);
        int best = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Size", 0) is > 0 and var step && step > best && t.Get(i, "Moves").Contains(move, StringComparison.OrdinalIgnoreCase) && Fits(w, t, i, c)) best = step;
        return best;
    }

    /// <summary>What a creature's charge has beyond the +2 and the -2 AC.</summary>
    public sealed class Charge
    {
        public int Attack, Armor, Flat, Powerful, Pounce;
        public readonly List<(int Count, int Die)> Dice = new();
        public bool Npc;
    }

    /// <summary>The dice Powerful Charge adds by size from Medium up: 1d8, 2d6, 3d6, 4d6, 6d6.</summary>
    static readonly (int, int)[] PowerfulDice = { (1, 8), (2, 6), (3, 6), (4, 6), (6, 6) };
    const int MediumSize = 3;

    /// <summary>A smite (evil or good) is called for the creature's next attack: a charge with it (fork_charge Need 5).</summary>
    static bool SmiteCalled(World w, Creature c) =>
        w.System<CombatSystem>().State(c).PendingFeat is NwRules.FeatSmiteEvil or NwRules.FeatSmiteGood or AntiPaladinRules.FeatSmite;

    /// <summary>The creature's charge against this target with this weapon in its main hand (null = bare hands) and that one in the other.</summary>
    public static Charge ChargeOf(World w, Creature c, Creature? target, bool deniedDex, bool unarmed, bool light, bool offWeapon)
    {
        var t = w.Resources.TwoDA(ChargeTable);
        var charge = new Charge();
        HashSet<string>? groups = null;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!Fits(w, t, i, c)) continue;
            // Rows of one Group are one thing named twice (the minotaur by its race and by its form): the first counts.
            if (t.Get(i, "Group") is { Length: > 0 } group && !(groups ??= new()).Add(group)) continue;
            bool met = t.GetInt(i, "Need", 0) switch { 1 => deniedDex, 2 => light, 3 => light && !offWeapon, 4 => unarmed, 5 => SmiteCalled(w, c), _ => true };
            if (!met) continue;
            charge.Attack += t.GetInt(i, "Attack", 0);
            charge.Armor += t.GetInt(i, "AC", 0);
            charge.Flat += t.GetInt(i, "Flat", 0);
            if (t.GetInt(i, "StrHalves", 0) is > 0 and var halves) charge.Flat += CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr) * halves / 2;   // request 572: 3 = one and a half times the Strength modifier
            if (t.GetInt(i, "LevelClass", -1) is >= 0 and var levelClass) charge.Flat += t.GetInt(i, "EachLevelFlat", 0) * CreatureRules.ClassLevel(c, levelClass);
            if (t.Get(i, "EachLocal") is { Length: > 0 } each && c.Locals.Ints.GetValueOrDefault(each) is var points and not 0)
            {
                charge.Attack += t.GetInt(i, "EachAttack", 0) * points;
                charge.Flat += t.GetInt(i, "EachFlat", 0) * points;
            }
            charge.Powerful += t.GetInt(i, "Powerful", 0);
            // A full attack is better than one with each weapon.
            if (t.GetInt(i, "Pounce", 0) is > 0 and var pounce && (charge.Pounce == 0 || pounce < charge.Pounce) && (pounce == 1 || offWeapon)) charge.Pounce = pounce;
            if (t.GetInt(i, "Npc", 0) == 1) charge.Npc = true;
            var dice = t.Get(i, "Dice").ToLowerInvariant().Split('d');
            if (dice.Length == 2 && int.TryParse(dice[0], out int n) && int.TryParse(dice[1], out int die)) charge.Dice.Add((n, die));
        }
        if (charge.Powerful > 0 && c.Size + charge.Powerful - 1 - MediumSize is >= 0 and var step) charge.Dice.Add(PowerfulDice[Math.Min(step, PowerfulDice.Length - 1)]);
        return charge;
    }
}
