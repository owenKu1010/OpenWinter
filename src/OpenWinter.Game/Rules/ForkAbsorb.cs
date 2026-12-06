using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 469 (3), the cadaver golem's Absorb Flesh (HoH, "Golem, Cadaver"; tabletop rules): the golem replaces one of its parts (eye, ear, tongue, hand,
/// brain, heart, leg) with the same part of a living or newly dead creature, gaining skills and one ability that part gave its owner, and heals 2d8+5.
/// fork_absorb.2da, one row for each part: Part (eye, ear, tongue, hand, brain, heart, leg, or any name a script uses), Skills (the skills.2da rows or LABELs,
/// separated by commas, that the part teaches), Feat (the feat.2da row or LABEL of the one ability it can give; empty: none), NeedClass, NeedFeat, NeedRace
/// (commas: the owner must have one of the classes, feats or races for the ability, as the book says "by the right class levels or race"; empty: no condition).
/// The golem is a creature with the integer OW_ABSORB_FLESH set to 1. Skills: it can never have more ranks in a skill than the owner had, nor than its Hit Dice + 3,
/// and its total ranks stay what they were: what it gains is paid for with ranks taken from the other skills it has (the highest first: the book lets it choose,
/// 不照书). Abilities: one at a time; the one it has from before is kept unless the script asks for the new one. Under the classic rules nothing happens.
/// </summary>
public static class ForkAbsorb
{
    public const string Table = "fork_absorb", GolemLocal = "OW_ABSORB_FLESH", FeatLocal = "OW_ABSORB_FEAT", EatenLocal = "OW_ABSORBED";
    /// <summary>The answers: 1 done; negative: no row for the part, not a body it can take, classic rules, can't act, not an absorbing creature.</summary>
    public const int Done = 1, NoRow = -1, NotBody = -2, Classic = -3, Cannot = -4, NotAbsorber = -5;

    static IEnumerable<string> Split(string v) => v.Split(',', ';').Select(x => x.Trim()).Where(x => x.Length > 0 && x != "****");

    static int Row(World w, string table, string column, string v) =>
        int.TryParse(v, out int n) ? n : w.Resources.TwoDA(table).Find("LABEL", v);

    public static int Absorb(World w, Creature golem, Creature? body, string part, bool takeNewAbility)
    {
        if (w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) return Classic;
        if (golem.Locals.Ints.GetValueOrDefault(GolemLocal) == 0) return NotAbsorber;
        if (golem.IsDead || golem.IsDestroyed) return Cannot;
        if (body == null || body == golem || body.IsDestroyed || body.Race is CombatK.RaceUndead or CombatK.RaceConstruct || body.Locals.Ints.GetValueOrDefault(EatenLocal) != 0) return NotBody;
        var t = w.Resources.TwoDA(Table);
        int row = Enumerable.Range(0, t.RowCount).FirstOrDefault(r => string.Equals(t.Get(r, "Part"), part, StringComparison.OrdinalIgnoreCase), -1);
        if (row < 0) return NoRow;

        // skills: up to what the owner had, and Hit Dice + 3, paid for out of the golem's other ranks
        var wanted = Split(t.Get(row, "Skills")).Select(s => Row(w, "skills", "LABEL", s)).Where(s => s >= 0 && s < golem.Skills.Length).Distinct().ToList();
        int cap = golem.TotalLevel + 3;
        foreach (int s in wanted)
        {
            int target = Math.Min(s < body.Skills.Length ? body.Skills[s] : 0, cap);
            int need = target - golem.Skills[s];
            while (need > 0)
            {
                int donor = -1;
                for (int i = 0; i < golem.Skills.Length; i++)
                    if (!wanted.Contains(i) && golem.Skills[i] > 0 && (donor < 0 || golem.Skills[i] > golem.Skills[donor])) donor = i;
                if (donor < 0) break;
                golem.Skills[donor]--; golem.Skills[s]++; need--;
            }
        }

        // the ability, when the owner has what it asks for
        string feat = t.Get(row, "Feat");
        if (takeNewAbility && feat.Length > 0 && feat != "****" && Row(w, "feat", "LABEL", feat) is >= 0 and var featRow
            && (!Split(t.Get(row, "NeedClass")).Any() || Split(t.Get(row, "NeedClass")).Any(c => body.Classes.Any(x => x.Class == Row(w, "classes", "Label", c))))
            && (!Split(t.Get(row, "NeedFeat")).Any() || Split(t.Get(row, "NeedFeat")).Any(f => CreatureRules.HasFeat(w, body, Row(w, "feat", "LABEL", f), ignoreUses: true)))
            && (!Split(t.Get(row, "NeedRace")).Any() || Split(t.Get(row, "NeedRace")).Any(r => body.IsRace(Row(w, "racialtypes", "Label", r)))))
        {
            int old = golem.Locals.Ints.GetValueOrDefault(FeatLocal) - 1;
            if (old >= 0 && old != featRow) golem.Feats.Remove(old);
            if (!golem.Feats.Contains(featRow)) golem.Feats.Add(featRow);
            golem.Locals.Ints[FeatLocal] = featRow + 1; golem.Locals.Touch(FeatLocal);
        }

        var dice = w.System<CombatSystem>().Dice;
        HitPoints.Heal(w, golem, dice.Roll(2, 8) + 5);
        body.Locals.Ints[EatenLocal] = 1;
        if (!body.HasPlayer) w.Destroy(body);
        w.MarkChanged(golem);
        return Done;
    }
}
