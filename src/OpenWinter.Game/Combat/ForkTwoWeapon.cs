using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>What each hand has hit in one round of attacks (for a rend).</summary>
public sealed class HandHits
{
    public readonly HashSet<uint> Main = new(), Off = new();
    public bool Rent, Stepped;
}

/// <summary>
/// fork_twoweapon.2da (Feat, OffAttacks, Shield, ShieldDefend, RendDice, RendWeapon, RendStr): feats of two-weapon fighting
/// a module lists (request 272). OffAttacks: attacks the off hand gets in a round (Greater Two-Weapon Fighting 3; -1 as many
/// as the main hand's own, at the same steps: Perfect Two-Weapon Fighting). Shield: a shield bonus to AC with two weapons or
/// a double weapon (Two-Weapon Defense 1), ShieldDefend: the bonus while fighting defensively or in total defence (blank:
/// Shield). A row with RendDice or RendWeapon rends: once a round, when both hands have hit the same foe, extra damage of
/// RendDice, plus the smaller weapon's dice and enhancement when RendWeapon is 1, plus RendStr percent of the Strength
/// modifier. Rows don't add up: the best of each counts, and the first rend row in the table's order.
/// </summary>
public static class ForkTwoWeapon
{
    public const string Table = "fork_twoweapon";

    static IEnumerable<int> Rows(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) yield return i;
    }

    /// <summary>
    /// The off hand's attacks in a round: <paramref name="usual"/> or what a feat gives, if more; <c>Matched</c> when a feat
    /// gives it as many as the main hand's <paramref name="mainAttacks"/>, which then step down as the main hand's do.
    /// </summary>
    public static (int Count, bool Matched) OffAttacks(World w, Creature c, int usual, int mainAttacks)
    {
        var t = w.Resources.TwoDA(Table);
        int count = usual;
        bool matched = false;
        foreach (int i in Rows(w, c))
        {
            int n = t.GetInt(i, "OffAttacks", 0);
            if (n < 0) matched = true;
            count = Math.Max(count, n < 0 ? mainAttacks : n);
        }
        return (count, matched);
    }

    /// <summary>The two weapons being fought with (the same item twice for a double weapon), or null.</summary>
    static (Item Main, Item Off)? Pair(World w, Creature c) =>
        w.System<CombatSystem>().Rules is CreatureCombatRules rules && rules.Weapons(c) is { Main: { } main, Off: { } off } ? (main, off) : null;

    /// <summary>The shield bonus to AC the creature's feats give it while it holds two weapons; 0 for none.</summary>
    public static int ShieldBonus(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return 0;
        int plain = 0, defend = 0;
        foreach (int i in Rows(w, c))
        {
            int n = t.GetInt(i, "Shield", 0);
            plain = Math.Max(plain, n);
            defend = Math.Max(defend, t.GetInt(i, "ShieldDefend", n));
        }
        if (plain == 0 && defend == 0 || Pair(w, c) == null) return 0;
        return ForkManeuvers.InTotalDefense(c) || ForkStances.DefensiveActive(w, c) ? Math.Max(plain, defend) : plain;
    }

    /// <summary>Whether a held feat's row has SwiftStep 1: hitting one foe with both weapons in a round earns a 5-foot step as a swift action (<see cref="FiveFootStep.GrantSwift"/>).</summary>
    static bool SwiftStepRow(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        return Rows(w, c).Any(i => t.GetInt(i, "SwiftStep", 0) == 1);
    }

    /// <summary>A melee hit of a round attack landed: rends if now both hands have hit this foe and a feat allows it.</summary>
    public static void Landed(World w, AttackOutcome o)
    {
        var a = o.Context;
        if (a.Hands is not { } hands || a.Ranged || a.CreatureWeapon || a.Target is not Creature target) return;
        (a.OffHand ? hands.Off : hands.Main).Add(target.Id);
        if (!hands.Stepped && hands.Main.Contains(target.Id) && hands.Off.Contains(target.Id) && SwiftStepRow(w, a.Attacker))
        {
            hands.Stepped = true;
            FiveFootStep.GrantSwift(w, a.Attacker);
        }
        if (hands.Rent || target.IsDead || !hands.Main.Contains(target.Id) || !hands.Off.Contains(target.Id)) return;
        var att = a.Attacker;
        var t = w.Resources.TwoDA(Table);
        int row = Rows(w, att).Where(i => t.Get(i, "RendDice").Length > 0 || t.GetInt(i, "RendWeapon", 0) == 1).DefaultIfEmpty(-1).First();
        if (row < 0 || Pair(w, att) is not { } pair || w.System<CombatSystem>().Rules is not CreatureCombatRules rules) return;
        hands.Rent = true;
        bool offSmaller = rules.Stats(pair.Off).Size <= rules.Stats(pair.Main).Size;
        var smaller = offSmaller ? pair.Off : pair.Main;
        var stats = rules.Stats(smaller);
        var context = rules.Context(att, target, smaller, offSmaller, a.Dice);
        int amount = RollDice(a.Dice, t.Get(row, "RendDice"));
        if (t.GetInt(row, "RendWeapon", 0) == 1) amount += a.Dice.Roll(stats.NumDice, stats.Die) + rules.Enhancement(context);
        int str = CreatureRules.AbilityModifier(w, att, NwRules.AbilityStr);
        amount += str > 0 ? str * t.GetInt(row, "RendStr", 0) / 100 : t.GetInt(row, "RendStr", 0) > 0 ? str : 0;
        amount = Math.Max(1, amount);
        int type = rules.PhysicalType(context, stats);
        int dealt = HitPoints.Damage(w, target, att.Id, new Dictionary<int, int> { [type] = amount }, o.Damage?.Power ?? 0,
            ignoreReductions: false, ranged: false, combat: true, traits: o.Damage?.Traits);
        o.Killed = HitPoints.IsDead(target);
        o.Feedback.Add("Two-Weapon Rend");
        ForkManeuvers.Tell(w, att, $"Two-Weapon Rend: {dealt} damage.");
    }

    /// <summary>"2d6" rolled; 0 for blank.</summary>
    static int RollDice(IDice dice, string text)
    {
        var parts = text.Split('d', 'D');
        return parts.Length == 2 && int.TryParse(parts[0], out int n) && int.TryParse(parts[1], out int sides) ? dice.Roll(n, sides) : 0;
    }
}
