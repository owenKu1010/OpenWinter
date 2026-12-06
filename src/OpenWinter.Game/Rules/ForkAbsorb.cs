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
/// and its total ranks stay what they were: what it gains is paid for with ranks taken from other skills it has: first the ones the script names (the book lets
/// it choose which to lose; the script asks the player, e.g. with the prompt-choice), then the highest. Abilities: one at a time; the one it has from before is kept
/// unless the script asks for the new one. The body must be a humanoid, alive or dead no longer than the optional Fresh column of the row (game seconds, 600 when
/// empty: the book only says "newly dead"). Adding a part is a full-round action: the golem does nothing else for the next six seconds. Under the classic rules nothing happens.
/// </summary>
public static class ForkAbsorb
{
    public const string Table = "fork_absorb", GolemLocal = "OW_ABSORB_FLESH", FeatLocal = "OW_ABSORB_FEAT", EatenLocal = "OW_ABSORBED";
    /// <summary>The answers: 1 done; negative: no row for the part, not a body it can take, classic rules, can't act, not an absorbing creature.</summary>
    public const int Done = 1, NoRow = -1, NotBody = -2, Classic = -3, Cannot = -4, NotAbsorber = -5;

    static IEnumerable<string> Split(string v) => v.Split(',', ';').Select(x => x.Trim()).Where(x => x.Length > 0 && x != "****");

    static int Row(World w, string table, string column, string v) =>
        int.TryParse(v, out int n) ? n : w.Resources.TwoDA(table).Find("LABEL", v);

    static readonly int[] Humanoids = [0, 1, 2, 3, 4, 5, 6, 12, 14, 15];

    public static int Absorb(World w, Creature golem, Creature? body, string part, bool takeNewAbility, string lose = "")
    {
        if (w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) return Classic;
        if (golem.Locals.Ints.GetValueOrDefault(GolemLocal) == 0) return NotAbsorber;
        if (golem.IsDead || golem.IsDestroyed) return Cannot;
        if (body == null || body == golem || body.IsDestroyed || body.Race is CombatK.RaceUndead or CombatK.RaceConstruct || body.Locals.Ints.GetValueOrDefault(EatenLocal) != 0) return NotBody;
        if (!Humanoids.Any(body.IsRace)) return NotBody;                                   // "a humanoid"
        var t = w.Resources.TwoDA(Table);
        int row = Enumerable.Range(0, t.RowCount).FirstOrDefault(r => string.Equals(t.Get(r, "Part"), part, StringComparison.OrdinalIgnoreCase), -1);
        if (row < 0) return NoRow;
        if (body.IsDead)                                                                    // "newly dead"
        {
            float fresh = t.Get(row, "Fresh") is { Length: > 0 } f && f != "****" && float.TryParse(f, out float seconds) ? seconds : 600f;
            if (!body.Locals.Floats.TryGetValue(HitPoints.DiedAt, out float at) || w.GameTime - at > fresh) return NotBody;
        }

        // skills: up to what the owner had, and Hit Dice + 3, paid for out of the golem's other ranks
        var wanted = Split(t.Get(row, "Skills")).Select(s => Row(w, "skills", "LABEL", s)).Where(s => s >= 0 && s < golem.Skills.Length).Distinct().ToList();
        int cap = golem.TotalLevel + 3;
        var chosen = Split(lose).Select(s => Row(w, "skills", "LABEL", s)).Where(s => s >= 0 && s < golem.Skills.Length && !wanted.Contains(s)).Distinct().ToList();
        foreach (int s in wanted)
        {
            int target = Math.Min(s < body.Skills.Length ? body.Skills[s] : 0, cap);
            int need = target - golem.Skills[s];
            while (need > 0)
            {
                int donor = chosen.FirstOrDefault(i => golem.Skills[i] > 0, -1);              // the ones it chose to lose first
                for (int i = 0; i < golem.Skills.Length && donor < 0; i++)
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
        golem.Actions.Insert(Math.Min(1, golem.Actions.Count), new WaitAction { Remaining = 6f });   // a full-round action
        w.MarkChanged(golem);
        return Done;
    }
}
