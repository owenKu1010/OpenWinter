using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Conditions a blow puts on its target, from data (request 393, E59; tabletop rules only). Rows of fork_onhit.2da: Feat (the
/// attacker has it), Effect (an EFFECT_TYPE_ name such as DAZED, FRIGHTENED, SLEEP, PARALYZE, or NAUSEATED = dazed and tagged
/// nauseated, or SHAKEN = -2 on attacks, saves and skills and on ability checks), Save (1 Fortitude, 2 Reflex, 3 Will, blank = none),
/// SaveType (SAVING_THROW_TYPE_*, blank = all), DC (blank = 10), Rounds (blank = 1), Chance (percent, blank = 100), Melee (1 = melee
/// blows only). It goes on when the blow dealt damage and the target does not make the save; a target immune to the save's kind
/// is not touched.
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
            if (chance < 100 && Dice.Roll(100) > chance) continue;
            int save = table.GetInt(i, "Save", 0);
            if (save > 0 && SavingThrow(t, save, table.GetInt(i, "DC", 10), table.GetInt(i, "SaveType", 0), a.Attacker) != 0) continue;
            float seconds = Math.Max(1, table.GetInt(i, "Rounds", 1)) * RoundSeconds;
            var att = a.Attacker;
            switch (effect)
            {
                case "NAUSEATED":
                    var nauseated = MakeEffect("DAZED", att);
                    nauseated.Tag = NauseatedTag;
                    ApplyEffect(nauseated, t, seconds);
                    break;
                case "SHAKEN":
                    var shaken = MakeEffect("ATTACK_DECREASE", att, 2, CombatK.AttackBonusMisc);
                    shaken.Tag = ForkClassRules.ShakenTag;
                    ApplyEffect(shaken, t, seconds);
                    ApplyEffect(MakeEffect("SAVING_THROW_DECREASE", att, NwRules.SaveAll, 2, NwRules.SaveTypeAll), t, seconds);
                    ApplyEffect(MakeEffect("SKILL_DECREASE", att, NwRules.SkillAll, 2), t, seconds);
                    break;
                default:
                    Effect named;
                    try { named = MakeEffect(effect, att); }
                    catch (KeyNotFoundException) { continue; }            // a name nwscript.nss does not know: the row does nothing
                    ApplyEffect(named, t, seconds);
                    break;
            }
            o.Feedback.Add(effect);
        }
    }
}
