using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Conditions a blow puts on its target, from data (request 393, E59; tabletop rules only). Rows of fork_onhit.2da: Feat (the
/// attacker has it), Effect (an EFFECT_TYPE_ name such as DAZED, FRIGHTENED, SLEEP, PARALYZE, or NAUSEATED = dazed and tagged
/// nauseated, or SHAKEN = -2 on attacks, saves and skills and on ability checks), Save (1 Fortitude, 2 Reflex, 3 Will, blank = none),
/// SaveType (SAVING_THROW_TYPE_*, blank = all), DC (blank = 10), Rounds (blank = 1), Chance (percent, blank = 100), Melee (1 = melee
/// blows only). Effect POISON:row (request 696) poisons with that poison.2da row, DC replacing the row's Save_DC (leave Save empty: the poison has its own). It goes on when the blow dealt damage and the target does not make the save; a target immune to the save's kind
/// is not touched. Optional columns (request 456, 5): Uses (1: each trigger spends a daily use of the Feat, none left = the row does
/// nothing), Armed (the name of an integer on the attacker that must be set: a declared blow; it is cleared when the row triggers),
/// DC may be a sum of terms split by +: a number, LEVEL (character level), HALF (half of it), CLASS:n (levels in class n), HALFCLASS:n,
/// ABILITY:STR|DEX|CON|INT|WIS|CHA (the modifier); OnSave (an effect name as Effect's, put on when the target made the save instead of none).
/// </summary>
public sealed partial class CombatSystem
{
    public const string FeatOnHitTable = "fork_onhit";

    void FeatOnHit(AttackOutcome o)
    {
        var a = o.Context;
        if (o.Dealt <= 0 || !ForkClassRules.Pnp(_world) || a.Target is not Creature t || t == a.Attacker || t.IsDead) return;
        var table = _world.Resources.TwoDA(FeatOnHitTable);
        for (int i = 0; i < table.RowCount; i++)
        {
            if (!HasFeat(a.Attacker, table.GetInt(i, "Feat", -1))) continue;
            if (a.Ranged && table.GetInt(i, "Melee", 0) == 1) continue;
            string effect = table.Get(i, "Effect").Trim().ToUpperInvariant();
            if (effect.Length == 0 || effect == "****") continue;
            int chance = table.GetInt(i, "Chance", 100);
            string armed = table.Get(i, "Armed");
            bool needsArmed = armed.Length > 0 && armed != "****";
            if (needsArmed && a.Attacker.Locals.Ints.GetValueOrDefault(armed) == 0) continue;
            if (chance < 100 && Dice.Roll(100) > chance) continue;
            int feat = table.GetInt(i, "Feat", -1);
            bool uses = table.GetInt(i, "Uses", 0) > 0;
            if (uses && CreatureRules.RemainingFeatUses(_world, a.Attacker, feat) <= 0) continue;
            if (uses) CreatureRules.AdjustFeatUses(_world, a.Attacker, feat, -1);
            if (needsArmed) a.Attacker.Locals.Ints[armed] = 0;
            int save = table.GetInt(i, "Save", 0);
            float seconds = Math.Max(1, table.GetInt(i, "Rounds", 1)) * RoundSeconds;
            var att = a.Attacker;
            if (save > 0 && SavingThrow(t, save, Dc(table.Get(i, "DC"), att), table.GetInt(i, "SaveType", 0), att) != 0)
            {
                string onSave = table.Get(i, "OnSave").Trim().ToUpperInvariant();
                if (onSave.Length > 0 && onSave != "****" && PutCondition(onSave, att, t, seconds)) o.Feedback.Add(onSave);
                continue;
            }
            if (effect.StartsWith("POISON:", StringComparison.OrdinalIgnoreCase))   // request 696: a poison.2da row, its save DC the row's DC cell
            {
                if (int.TryParse(effect[7..], out int poison))
                {
                    var venom = MakeEffect("POISON", att, poison);
                    venom.Ints[5] = table.Get(i, "DC").Trim() is "" or "****" ? 0 : Dc(table.Get(i, "DC"), att);
                    ApplyEffect(venom, t, -1);
                    o.Feedback.Add(effect);
                }
                continue;
            }
            if (PutCondition(effect, att, t, seconds)) o.Feedback.Add(effect);
        }
    }

    /// <summary>A DC cell: a number, or terms split by + (see the class summary). Blank = 10.</summary>
    int Dc(string cell, Creature att)
    {
        cell = cell.Trim();
        if (cell.Length == 0 || cell == "****") return 10;
        int total = 0, level = att.Classes.Sum(x => x.Level);
        foreach (var raw in cell.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var term = raw.ToUpperInvariant();
            if (int.TryParse(term, out int n)) total += n;
            else if (term == "LEVEL") total += level;
            else if (term == "HALF") total += level / 2;
            else if (term.StartsWith("CLASS:") && int.TryParse(term[6..], out int c1)) total += CreatureRules.ClassLevel(att, c1);
            else if (term.StartsWith("HALFCLASS:") && int.TryParse(term[10..], out int c2)) total += CreatureRules.ClassLevel(att, c2) / 2;
            else if (term.StartsWith("ABILITY:") && Array.IndexOf(new[] { "STR", "DEX", "CON", "INT", "WIS", "CHA" }, term[8..]) is >= 0 and var ab)
                total += CreatureRules.AbilityModifier(_world, att, ab);
        }
        return total;
    }

    bool PutCondition(string effect, Creature att, Creature t, float seconds)
    {
        {
            switch (effect)
            {
                case "NAUSEATED":
                    var nauseated = MakeEffect("DAZED", att);
                    nauseated.Tag = NauseatedTag;
                    ApplyEffect(nauseated, t, seconds);
                    break;
                case "SHAKEN":
                    ApplyShaken(att, t, seconds);
                    break;
                default:
                    Effect named;
                    try { named = MakeEffect(effect, att); }
                    catch (KeyNotFoundException) { return false; }        // a name nwscript.nss does not know: the row does nothing
                    ApplyEffect(named, t, seconds);
                    break;
            }
            return true;
        }
    }
}
