using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 261: an effect that counts only against one creature (CPsi Attraction, charm-style: Bluff, Diplomacy,
/// Intimidate and Sense Motive bonuses only toward the creature charmed). OW_VersusCreature(e, oTarget) sets
/// <see cref="Effect.VersusCreature"/> on every part of e that VersusRacialTypeEffect would take (skills, saves,
/// attack, damage, AC, concealment, immunity and the like): it then counts only where that creature is the other side,
/// as a race versus does (<see cref="EffectQueries.AppliesVersus"/>), and not in the plain rank shown on the sheet.
/// Skill checks know the other side from the script that asks (GetIsSkillSuccessful: OBJECT_SELF, as a conversation's
/// speaker) or from the engine's own checks against someone. Both rule sets. Saved with the effect.
/// </summary>
public static class ForkVersusCreature
{
    /// <summary>A copy of <paramref name="e"/> whose parts count only against <paramref name="target"/> (InvalidId: against anyone again).</summary>
    public static Effect Mark(Effect e, uint target)
    {
        var copy = e.Copy();
        foreach (var leaf in copy.Leaves)
            if (Scripting.Functions.EffectFunctions.TakesVersus(leaf)) leaf.VersusCreature = target;
        return copy;
    }

    /// <summary>Skill effects meant for this one creature, in a check against it.</summary>
    public static int SkillBonus(World w, Creature c, int skill, GameObject? versus)
    {
        if (versus is not Creature || versus == c) return 0;
        int total = 0;
        foreach (var e in CreatureRules.Effects(c))
        {
            if (e.VersusCreature != versus.Id || !EffectQueries.AppliesVersus(e, versus)) continue;
            if (e.Ints[0] != skill && e.Ints[0] != NwRules.SkillAll) continue;
            if (e.Type == NwRules.EffectSkillIncrease) total += e.Ints[1];
            else if (e.Type == NwRules.EffectSkillDecrease) total -= e.Ints[1];
        }
        return total;
    }

    /// <summary>VersusCreature (push the effect, the creature; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "VersusCreature")]
    static void VersusCall(Nwnx.NwnxCall n)
    {
        uint target = n.PopObjectId();
        var e = n.PopEffect() ?? new Effect();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Mark(e, target)));
        n.Push(1);
    }
}
