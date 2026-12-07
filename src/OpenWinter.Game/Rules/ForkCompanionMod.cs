using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 603 (what a class variant changes in the companion, mount or familiar its master calls; tabletop rules): fork_companion_mod.2da, one row a change. Variant (the class variant
/// label the master must have taken), Assoc (Companion, Familiar, or empty for both), Row (a row of the table the creature is called from, fork_companion or the familiar table; empty for any),
/// Stat and Value, Param:
/// <list type="bullet">
/// <item>Str, Dex, Con, Int, Wis, Cha: the ability score changes by Value (may be negative). NatAC: natural armour changes by Value. DR: damage reduction Value, Param the bypass (magic, silver; empty none).</item>
/// <item>Burrow, Swim, Climb: that speed in feet (the creature's own, raised to Value if lower). Immune: Param an immunity (fear, mind, poison, disease...). Feat: feat.2da row Value is added.</item>
/// <item>Type: Param is a creature type name (Elemental, Dragon...): the creature becomes that type. Level: Value is added to the level it is called at (-3: three levels lower than the master's).</item>
/// </list>
/// The changes are put on when it is called (the effects tagged OW_CMOD_), so they hold until the master calls a new one; a master that did not take the variant is not touched. Mounts, spirit
/// companions and cohorts are rows of the companion table like the rest.
/// </summary>
public static class ForkCompanionMod
{
    public const string Table = "fork_companion_mod", TagPrefix = "OW_CMOD_";
    static readonly string[] Abilities = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];

    static bool Applies(World w, Creature master, OpenWinter.Aurora.Formats.TwoDA t, int r, bool familiar, int row)
    {
        string assoc = t.Get(r, "Assoc").Trim();
        if (assoc.Length > 0 && assoc != "****" && !assoc.Equals(familiar ? "Familiar" : "Companion", StringComparison.OrdinalIgnoreCase)) return false;
        string rowCell = t.Get(r, "Row").Trim();
        if (rowCell.Length > 0 && rowCell != "****" && !(int.TryParse(rowCell, out int want) && want == row)) return false;
        return ForkVariants.Has(w, master, t.Get(r, "Variant"));
    }

    /// <summary>How many levels lower or higher than usual the creature is called at.</summary>
    public static int LevelShift(World w, Creature master, bool familiar, int row)
    {
        if (!ForkRaceGaps.Tabletop(w) || w.Resources.TwoDA(Table) is not { RowCount: > 0 } t) return 0;
        int shift = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Stat").Trim().Equals("Level", StringComparison.OrdinalIgnoreCase) && Applies(w, master, t, r, familiar, row)) shift += t.GetInt(r, "Value", 0);
        return shift;
    }

    /// <summary>Puts the variants' changes on a creature just called. How many rows applied.</summary>
    public static int Apply(World w, Creature master, Creature called, bool familiar, int row)
    {
        if (!ForkRaceGaps.Tabletop(w) || w.Resources.TwoDA(Table) is not { RowCount: > 0 } t) return 0;
        var k = EffectConstants.Of(w);
        var sys = w.System<EffectSystem>();
        int count = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!Applies(w, master, t, r, familiar, row)) continue;
            string stat = t.Get(r, "Stat").Trim(), param = t.Get(r, "Param").Trim();
            int value = t.GetInt(r, "Value", 0);
            string tag = TagPrefix + t.Get(r, "Variant").Trim().ToUpperInvariant();
            Effect New(string type, params int[] ints)
            {
                var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = master.Id, SpellId = -1, Tag = tag };
                for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
                return e;
            }
            int ability = Array.FindIndex(Abilities, n => n.Equals(stat, StringComparison.OrdinalIgnoreCase));
            if (ability >= 0 && value != 0) sys.Apply(New(value > 0 ? "ABILITY_INCREASE" : "ABILITY_DECREASE", ability, Math.Abs(value)), k.Permanent, called, 0);
            else if (stat.Equals("NatAC", StringComparison.OrdinalIgnoreCase) && value != 0) sys.Apply(New(value > 0 ? "AC_INCREASE" : "AC_DECREASE", Math.Abs(value), NwRules.AcNatural), k.Permanent, called, 0);
            else if (stat.Equals("DR", StringComparison.OrdinalIgnoreCase) && value > 0) sys.Apply(New("DAMAGE_REDUCTION", value, param.Equals("magic", StringComparison.OrdinalIgnoreCase) ? 1 : 0), k.Permanent, called, 0);
            else if (stat.Equals("Immune", StringComparison.OrdinalIgnoreCase) && ForkTemplates.Constant(k, "IMMUNITY_TYPE_", param) is { } immunity) sys.Apply(New("IMMUNITY", immunity), k.Permanent, called, 0);
            else if (stat.Equals("Feat", StringComparison.OrdinalIgnoreCase) && value >= 0) { if (!called.Feats.Contains(value)) called.Feats.Add(value); }
            else if (stat.Equals("Type", StringComparison.OrdinalIgnoreCase) && param.Length > 0) { called.Locals.Strings[CreatureRules.TypeLocal] = param; called.Locals.Touch(CreatureRules.TypeLocal); }
            else if (stat is "Burrow" or "Swim" or "Climb" && value > 0)
            {
                string local = stat == "Burrow" ? CreatureRules.BurrowSpeedLocal : stat == "Climb" ? CreatureRules.ClimbSpeedLocal : "OW_SWIM";
                if (called.Locals.Ints.GetValueOrDefault(local) < value) { called.Locals.Ints[local] = value; called.Locals.Touch(local); }
            }
            else if (!stat.Equals("Level", StringComparison.OrdinalIgnoreCase)) continue;
            count++;
        }
        return count;
    }
}
