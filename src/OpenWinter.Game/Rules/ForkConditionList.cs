using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>One condition a creature is under. Value: levels of a negative level, points of ability damage or drain, else 0. Seconds -1: until removed.</summary>
public sealed record ConditionRow(string Key, string Name, int Value, double Seconds, string Source, int Spell = -1);

/// <summary>Request 772 item 4: the conditions a creature is under, whatever they come from, for the character page.</summary>
public static class ForkConditionList
{
    static readonly string[] Abilities = { "str", "dex", "con", "int", "wis", "cha" };
    static readonly string[] AbilityNames = { "力量", "敏捷", "体质", "智力", "感知", "魅力" };

    public static IReadOnlyList<ConditionRow> Of(World w, Creature c)
    {
        // Read only when there is an effect to look at: a sheet of a creature under none needs no script constants.
        EffectConstants? constants = null;
        EffectConstants K() => constants ??= EffectConstants.Of(w);
        var rows = new List<ConditionRow>();
        string SpellName(Effect e)
        {
            int strref = e.SpellId >= 0 ? w.Resources.TwoDA("spells").GetInt(e.SpellId, "Name", -1) : -1;
            return strref >= 0 ? w.Resources.TlkString(unchecked((uint)strref)) : "";
        }
        double Left(Effect e) => e.DurationType == K().Permanent || e.ExpiresAt <= 0 ? -1 : Math.Max(0, e.ExpiresAt - w.RuleTime);
        // One row for a condition however many effects give it: the longest of them.
        void Effects(string key, string name, Func<Effect, bool> match)
        {
            Effect? longest = null;
            double most = 0;
            foreach (var e in c.Effects)
            {
                if (!match(e)) continue;
                double left = Left(e);
                if (longest == null || most >= 0 && (left < 0 || left > most)) (longest, most) = (e, left);
            }
            if (longest != null) rows.Add(new ConditionRow(key, name, 0, most, SpellName(longest), longest.SpellId));
        }

        int levels = c.Effects.Where(e => e.Type == NwRules.EffectNegativeLevel).Sum(e => e.Ints[0]);
        if (levels > 0) rows.Add(new ConditionRow("negativeLevel", "负向等级", levels, -1, ""));
        int fatigue = ForkFatigue.Level(w, c);
        if (fatigue > 0) rows.Add(fatigue >= ForkFatigue.Exhausted ? new ConditionRow("exhausted", "力竭", 0, -1, "") : new ConditionRow("fatigued", "疲乏", 0, -1, ""));
        if (ForkConditions.Has(c, ForkConditions.Nauseated)) rows.Add(new ConditionRow("nauseated", "恶心欲呕", 0, -1, ""));
        if (ForkConditions.Has(c, ForkConditions.Sickened)) rows.Add(new ConditionRow("sickened", "反胃", 0, -1, ""));
        if (ForkConditions.IsShaken(c)) rows.Add(new ConditionRow("shaken", "颤栗", 0, -1, ""));
        Effects("frightened", "恐惧", e => e.Type == NwRules.EffectFrightened);
        Effects("turned", "被驱散", e => e.Type == NwRules.EffectTurned);
        Effects("blind", "目盲", e => e.Type is NwRules.EffectBlindness or NwRules.EffectDarkness);
        Effects("deaf", "耳聋", e => e.Type == K()["EFFECT_TYPE_DEAF"]);
        Effects("dazed", "晕眩", e => e.Type == K()["EFFECT_TYPE_DAZED"]);
        Effects("stunned", "震慑", e => e.Type == NwRules.EffectStunned);
        Effects("confused", "混乱", e => e.Type == K()["EFFECT_TYPE_CONFUSED"]);
        Effects("paralyzed", "麻痹", e => e.Type == NwRules.EffectParalyze);
        Effects("asleep", "睡眠", e => e.Type == NwRules.EffectSleep);
        Effects("petrified", "石化", e => e.Type == NwRules.EffectPetrify);
        Effects("entangled", "纠缠", e => e.Type == NwRules.EffectEntangle);
        Effects("prone", "倒地", e => e.Type == CombatK.EffectKnockdown);
        if (w.System<CombatSystem>().InGrapple(c)) rows.Add(new ConditionRow("grappled", "擒抱中", 0, -1, ""));
        Effects("bleeding", "流血", e => e.Tag == ForkClassRules.BleedTag);
        Effects("poisoned", "中毒", e => e.Type == K()["EFFECT_TYPE_POISON"]);
        Effects("diseased", "疾病", e => e.Type == K()["EFFECT_TYPE_DISEASE"]);
        for (int a = 0; a < 6; a++)
        {
            if (ForkAbilityRecovery.Points(c, a, drain: false) is > 0 and var damage) rows.Add(new ConditionRow("damage:" + Abilities[a], AbilityNames[a] + "伤害", damage, -1, ""));
            if (ForkAbilityRecovery.Points(c, a, drain: true) is > 0 and var drain) rows.Add(new ConditionRow("drain:" + Abilities[a], AbilityNames[a] + "吸取", drain, -1, ""));
        }
        return rows;
    }
}
