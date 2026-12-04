using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The crush and the tail sweep of the Monster Manual's biggest creatures, the dragons first of all (request 409; tabletop rules
/// only, nothing under OW_RULES_CLASSIC). fork_bigattack.2da, a row for each: Kind (crush or sweep), who has it as fork_bodymod.2da
/// names them (Feat, Race, Class and Level, Appearance, Spell, Local; at least one), MinSize (the creature's size must be this
/// or more; CREATURE_SIZE_ 1 Tiny to 7 Colossal; default 1), FoeSmaller (how many sizes smaller than the creature a foe must be
/// to be hurt; default 2), Dice7 (the damage for each of the seven sizes, "2d6/2d8/..."; see <see cref="NaturalWeapons.BySize"/>),
/// StrHalves (Strength in halves of the modifier added to the damage; 0 none), Reach7 (the radius in feet, for each size or one
/// number; default 10 for a crush, 20 for a sweep), Arc (the degrees of the circle around it that is struck: 360 all round, the
/// default of a crush; the default of a sweep is 180, the half behind its back), Half (1: a foe that saves takes half, 0: nothing)
/// and Prone (1: a foe that fails is thrown down).
/// A creature's script calls <see cref="Use"/> (the include's OW_BigAttack); it is a standard action. Every enemy within the reach
/// and the arc, small enough, makes a Reflex save, DC 10 + half its Hit Dice + its Strength modifier, or takes the damage as
/// bludgeoning.
/// </summary>
public static class ForkBigAttacks
{
    public const string Table = "fork_bigattack";
    public const int Classic = -5, None = 0;
    const float FeetToMetres = 0.3048f;

    /// <summary>The first row of the kind ("crush", "sweep") that fits the creature, or -1.</summary>
    public static int Row(World w, Creature c, string kind)
    {
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!kind.Equals(t.Get(i, "Kind"), StringComparison.OrdinalIgnoreCase) || c.Size < t.GetInt(i, "MinSize", 1)) continue;
            if (ForkBodyMods.Fits(w, t, i, c)) return i;
        }
        return -1;
    }

    /// <summary>
    /// The creature crushes or sweeps ("crush", "sweep"): how many enemies were caught in it (they save or not), 0 when it
    /// has no such attack or none is near, -5 under the classic rules.
    /// </summary>
    public static int Use(World w, Creature c, string kind)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return Classic;
        if (c.IsDead || c.Area is not { } area) return None;
        int row = Row(w, c, kind);
        if (row < 0) return None;
        var t = w.Resources.TwoDA(Table);
        bool sweep = kind.Equals("sweep", StringComparison.OrdinalIgnoreCase);
        int size = Math.Clamp(c.Size, 1, 7);
        string dice = NaturalWeapons.BySize(t.Get(row, "Dice7") ?? "", size);
        string reachCell = NaturalWeapons.BySize(t.Get(row, "Reach7") ?? "", size);
        float reach = (int.TryParse(reachCell, out int feet) && feet > 0 ? feet : sweep ? 20 : 10) * FeetToMetres;
        int arc = t.GetInt(row, "Arc", sweep ? 180 : 360), smaller = Math.Max(0, t.GetInt(row, "FoeSmaller", 2));
        bool half = t.GetInt(row, "Half", 0) != 0, prone = t.GetInt(row, "Prone", 0) != 0;
        int str = CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr);
        int dc = 10 + Math.Max(ForkMonsterClass.HitDice(w, c), 0) / 2 + str;
        int plus = t.GetInt(row, "StrHalves", 0) is > 0 and var halves ? (str > 0 ? str * halves / 2 : str) : 0;
        // the sweep is behind it: the arc is centred on the way opposite to where it faces
        var back = new Vector2(-MathF.Cos(c.Facing), -MathF.Sin(c.Facing));
        float cosHalf = MathF.Cos(Math.Clamp(arc, 1, 360) * MathF.PI / 360f);
        var origin = new Vector2(c.Position.X, c.Position.Y);
        int caught = 0;
        foreach (var o in area.Objects.ToArray())
        {
            if (o is not Creature v || v == c || v.IsDead || c.Size - v.Size < smaller || !w.Factions.IsEnemyOf(c, v)) continue;
            var to = new Vector2(v.Position.X, v.Position.Y) - origin;
            float d = to.Length();
            if (d > reach) continue;
            if (arc < 360 && sweep && d > 0.05f && Vector2.Dot(to / d, back) < cosHalf) continue;
            if (arc < 360 && !sweep && d > 0.05f && Vector2.Dot(to / d, new Vector2(MathF.Cos(c.Facing), MathF.Sin(c.Facing))) < cosHalf) continue;
            caught++;
            bool saved = CreatureRules.RollSave(w, v, 2, dc, NwRules.SaveTypeAll, c, ForkGraft.Die is { } die ? n => die(n) - 1 : null) != CreatureRules.SaveFailed;
            if (saved && !half) continue;
            int amount = ForkGraft.Roll(dice) + plus;
            if (saved) amount /= 2;
            if (amount > 0) HitPoints.Damage(w, v, c.Id, amount, CombatK.DamageBludgeoning);
            if (!saved && prone && !v.IsDead) w.System<CombatSystem>().Knockdown(c, v);
        }
        return caught;
    }
}
