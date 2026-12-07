using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Players;

/// <summary>
/// What a client needs to draw the epic spell window (<see cref="ForkEpicSpells"/>). Nothing here changes a rule.
/// <para>
/// "epic-state" is answered with an "epic-state" notify (docs/NOTIFY.md). "epic-develop" {spell}, "epic-radial"
/// {spell, on: 1 | 0} and "epic-release" (the contingent resurrection) are answered with "epic-result" {op, code, spell,
/// text} (code: the number of <see cref="ForkEpicSpells.Error"/>, 0 done) and a fresh state.
/// </para>
/// </summary>
public static class ForkEpicSpellPanel
{
    static string FeatName(World w, int feat)
    {
        var table = w.Resources.TwoDA("feat");
        int strref = table.GetInt(feat, "FEAT", -1);
        return strref >= 0 ? Progression.ProgressionRules.StripColors(w.Resources.TlkString((uint)strref)) : table.Get(feat, "LABEL");
    }

    /// <summary>What the "epic-state" notify carries.</summary>
    public static object State(World w, Creature c)
    {
        bool enabled = ForkEpicSpells.Enabled(w);
        const int spellcraft = 16;
        return new
        {
            enabled,
            caster = enabled && ForkEpicSpells.Caster(w, c),
            learning = ForkEpicSpells.LearningAllowed(w),
            slotsLeft = c.Locals.Ints.GetValueOrDefault(ClassResources.EpicSlotsLocal),
            slotsMax = ClassResources.EpicSlotLimit(w, c),
            spellcraft = enabled ? CreatureRules.SkillRank(w, c, spellcraft) : 0,
            gold = c.Gold,
            xpSpare = Math.Max(0, c.Experience - ItemCrafting.XpFloor(w, c)),
            radialMax = ForkEpicSpells.RadialMax,
            radialCount = enabled ? ForkEpicSpells.RadialCount(w, c) : 0,
            contingentRez = enabled && ForkEpicSpells.HasContingentRez(c),
            seeds = enabled ? ForkEpicSpells.Seeds(w).Select(s => new
            {
                seed = s.Row,
                feat = s.Feat,
                name = FeatName(w, s.Feat),
                dc = s.Dc,
                known = ForkEpicSpells.KnowsSeed(w, c, s.Row),
            }).ToArray() : [],
            spells = enabled ? ForkEpicSpells.Spells(w).Select(s => new
            {
                spell = s.Row,
                feat = s.Feat,
                name = FeatName(w, s.Feat),
                school = s.School,
                dc = s.Dc,
                castingXp = s.CastingXp,
                gold = ForkEpicSpells.GoldCost(w, s),
                xp = ForkEpicSpells.XpCost(w, s),
                days = ForkEpicSpells.Days(w, s),
                seeds = s.Seeds,
                requires = s.Requires.Select(f => new { feat = f, name = FeatName(w, f) }).ToArray(),
                known = ForkEpicSpells.Knows(w, c, s),
                radial = ForkEpicSpells.OnRadial(w, c, s),
                code = (int)ForkEpicSpells.Check(w, c, s.Row),
            }).ToArray() : [],
        };
    }

    static void Send(World w, Creature pc) => w.Output?.Notify("epic-state", pc, State(w, pc), pc);

    static void Answer(Request r, string op, ForkEpicSpells.Error error, int spell)
    {
        r.World.Output?.Notify("epic-result", r.Player, new { op, code = (int)error, spell, text = ForkEpicSpells.Text(error) }, r.Player);
        Send(r.World, r.Player);
    }

    [ClientRequest("epic-state")]
    static void OnState(Request r) => Send(r.World, r.Player);

    [ClientRequest("epic-develop")]
    static void OnDevelop(Request r)
    {
        int spell = r.Int("spell");
        Answer(r, "develop", ForkEpicSpells.Develop(r.World, r.Player, spell), spell);
    }

    [ClientRequest("epic-radial")]
    static void OnRadial(Request r)
    {
        int spell = r.Int("spell");
        Answer(r, "radial", ForkEpicSpells.SetRadial(r.World, r.Player, spell, r.Int("on") != 0), spell);
    }

    [ClientRequest("epic-release")]
    static void OnRelease(Request r) => Answer(r, "release", ForkEpicSpells.ReleaseContingentRez(r.World, r.Player), -1);
}
