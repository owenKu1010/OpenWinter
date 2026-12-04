using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What a master's class variant or feats add to the creatures it calls (request 380's E30, E46, E73; tabletop rules, nothing
/// under OW_RULES_CLASSIC). fork_summon.2da, one row for each bonus: Feat (the master has it; empty: any), Class and MinLevel
/// (the master has that many levels of the class; empty: any), Spell (spells.2da row the creature was called by; empty: any),
/// ForUndead (1: only an undead creature gets it: the dead a necromancer raises or animates), Kind and Value:
/// <list type="bullet">
/// <item>STR DEX CON INT WIS CHA: an ability bonus of Value (the creature's Constitution is what its hit points follow);</item>
/// <item>HP: Value more maximum hit points, and as many more now;</item>
/// <item>AC: a natural armour bonus of Value; ATTACK: an attack bonus of Value;</item>
/// <item>FEAT: the creature gets the feat Value (a feats.2da row);</item>
/// <item>TEMPLATE: the fork_template Label in Value is laid on the creature.</item>
/// </list>
/// It is given as the summoning effect (EffectSummonCreature) puts the creature in the world, once, next to Augment Summoning.
/// A creature that came by another way (a script's CreateObject) is no summon and gets nothing.
/// </summary>
public static class ForkSummonBonus
{
    public const string Table = "fork_summon";
    static readonly string[] Abilities = ["STR", "DEX", "CON", "INT", "WIS", "CHA"];

    /// <summary>The master's rows that apply to this creature, as (Kind, Value).</summary>
    public static List<(string Kind, string Value)> Rows(World w, Creature master, Creature summoned, int spell)
    {
        var list = new List<(string, string)>();
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            string kind = t.Get(r, "Kind").Trim().ToUpperInvariant();
            if (kind.Length == 0 || kind == "****") continue;
            int feat = t.GetInt(r, "Feat", -1), cls = t.GetInt(r, "Class", -1), sp = t.GetInt(r, "Spell", -1);
            if (feat < 0 && cls < 0 && sp < 0 && t.GetInt(r, "ForUndead", 0) == 0) continue;           // a row that names nothing is no one's
            if (feat >= 0 && !CreatureRules.HasFeat(w, master, feat, ignoreUses: true)) continue;
            if (cls >= 0 && CreatureRules.ClassLevel(master, cls) < Math.Max(1, t.GetInt(r, "MinLevel", 1))) continue;
            if (sp >= 0 && sp != spell) continue;
            if (t.GetInt(r, "ForUndead", 0) != 0 && summoned.Race != NwRules.RacialTypeUndead) continue;
            list.Add((kind, t.Get(r, "Value").Trim()));
        }
        return list;
    }

    /// <summary>Gives the creature a master has just called what its rows say; the number of bonuses given.</summary>
    public static int Apply(World w, Creature master, Creature summoned, int spell)
    {
        if (ForkMetaMagic.Classic(w) || w.Resources.TwoDA(Table).RowCount == 0) return 0;
        var k = EffectConstants.Of(w);
        int given = 0;
        foreach (var (kind, value) in Rows(w, master, summoned, spell))
        {
            int amount = int.TryParse(value, out int n) ? n : 0;
            int ability = Array.IndexOf(Abilities, kind);
            Effect? e = null;
            if (ability >= 0 && amount != 0)
            {
                e = new Effect { Type = k["EFFECT_TYPE_ABILITY_INCREASE"], Creator = master.Id, SubType = k["SUBTYPE_SUPERNATURAL"] };
                e.Ints[0] = ability; e.Ints[1] = amount;
            }
            else if (kind == "AC" && amount != 0)
            {
                e = new Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], Creator = master.Id, SubType = k["SUBTYPE_SUPERNATURAL"] };
                e.Ints[0] = amount; e.Ints[1] = k["AC_NATURAL_BONUS"]; e.Ints[2] = k["AC_VS_DAMAGE_TYPE_ALL"];
            }
            else if (kind == "ATTACK" && amount != 0)
            {
                e = new Effect { Type = k["EFFECT_TYPE_ATTACK_INCREASE"], Creator = master.Id, SubType = k["SUBTYPE_SUPERNATURAL"] };
                e.Ints[0] = amount;
            }
            else if (kind == "HP" && amount > 0)
            {
                summoned.HitPointOffset += amount;                       // the maximum follows it, and so do the current hit points
                CreatureRules.SyncHitPoints(w, summoned);
                given++;
                continue;
            }
            else if (kind == "FEAT" && amount >= 0 && value.Length > 0)
            {
                if (!summoned.Feats.Contains(amount)) summoned.Feats.Add(amount);
                given++;
                continue;
            }
            else if (kind == "TEMPLATE" && value.Length > 0)
            {
                if (ForkTemplates.Apply(w, summoned, value) == ForkTemplates.Done) given++;
                continue;
            }
            if (e == null) continue;
            w.System<EffectSystem>().Apply(e, k.Permanent, summoned, 0);
            given++;
        }
        return given;
    }
}
