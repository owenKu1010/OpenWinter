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
            slotsLeft = ClassResources.EpicSlotsLeft(w, c),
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
                name = ForkEpicSpells.InBook(w, s) ? FeatName(w, s.Feat) : FeatName(w, s.Feat) + " (PRC)",
                prc = !ForkEpicSpells.InBook(w, s),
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
    static void OnKineticRelease(Request r) => Answer(r, "release", ForkEpicSpells.ReleaseContingentRez(r.World, r.Player), -1);

    // -------------------------------------------------------- spells of the caster's own

    static void SendDesigns(World w, Creature pc) => w.Output?.Notify("epic-designs", pc, new
    {
        seeds = ForkEpicSpells.Seeds(w).Where(s => ForkEpicDesign.Seed(s.Row) > 0)
            .Select(s => new { seed = s.Row, name = FeatName(w, s.Feat), dc = ForkEpicDesign.Seed(s.Row), known = ForkEpicSpells.KnowsSeed(w, pc, s.Row) }).ToArray(),
        designs = ForkEpicDesign.All(pc).Select(d => new { slot = d.Slot, design = d.Design, dc = ForkEpicDesign.Dc(d.Design) }).ToArray(),
        books = ForkEpicBookSpells.All.Select(b => new
        {
            book = b.Id, name = b.Name, dc = b.Dc, xp = b.Xp, personal = b.Personal, standIn = b.StandIn,
            known = b.Seeds.All(s => ForkEpicSpells.KnowsSeed(w, pc, s)),
        }).ToArray(),
        max = ForkEpicDesign.MaxDesigns,
    }, pc);

    static ForkEpicDesign.Design? Asked(Request r) =>
        r.Data.ValueKind == System.Text.Json.JsonValueKind.Object && r.Data.TryGetProperty("design", out var v) ? ForkEpicDesign.Parse(v.GetRawText()) : null;

    static void AnswerDesign(Request r, string op, ForkEpicDesign.Design? design, ForkEpicDesign.Error error, int slot)
    {
        int dc = design == null ? -1 : ForkEpicDesign.Dc(design, r.Player.Classes.Sum(k => k.Level));
        r.World.Output?.Notify("epic-design-result", r.Player, new
        {
            op, code = (int)error, text = ForkEpicDesign.Text(error), slot, dc,
            gold = dc < 0 ? 0 : ForkEpicDesign.GoldCost(r.World, dc),
            xp = dc < 0 ? 0 : ForkEpicDesign.XpCost(r.World, dc),
            days = dc < 0 ? 0 : ForkEpicDesign.Days(r.World, dc),
        }, r.Player);
    }

    [ClientRequest("epic-designs")]
    static void OnDesigns(Request r) => SendDesigns(r.World, r.Player);

    [ClientRequest("epic-design-price")]
    static void OnPrice(Request r)
    {
        var d = Asked(r);
        AnswerDesign(r, "price", d, ForkEpicDesign.Check(r.World, r.Player, d), -1);
    }

    [ClientRequest("epic-design-develop")]
    static void OnDesignDevelop(Request r)
    {
        var d = Asked(r);
        var (error, slot) = ForkEpicDesign.Develop(r.World, r.Player, d);
        AnswerDesign(r, "develop", d, error, slot);
        SendDesigns(r.World, r.Player);
    }

    /// <summary>"epic-cast" {slot, target: object id}; no target for a personal spell. Answered with "epic-design-result" (op cast).</summary>
    [ClientRequest("epic-cast")]
    static void OnCast(Request r)
    {
        int slot = r.Int("slot", -1);
        var target = r.Data.ValueKind == System.Text.Json.JsonValueKind.Object && r.Data.TryGetProperty("target", out var v) && v.TryGetUInt32(out var id)
            ? r.World.Get(id) : r.Player;
        var error = ForkEpicCasting.Cast(r.World, r.Player, slot, target);
        r.World.Output?.Notify("epic-design-result", r.Player, new { op = "cast", code = (int)error, text = ForkEpicCasting.Text(error), slot }, r.Player);
    }

    /// <summary>"epic-dismiss": ends the caster's dismissible epic effects. Answered with "epic-design-result" (op dismiss; slot is how many went).</summary>
    [ClientRequest("epic-dismiss")]
    static void OnDismiss(Request r) => AnswerDesign(r, "dismiss", null, ForkEpicDesign.Error.None, ForkEpicCasting.Dismiss(r.World, r.Player));

    /// <summary>"epic-discharge" {target: object id}: lets Kinetic Control's stored force out on a creature in reach (op discharge; slot is the damage).</summary>
    [ClientRequest("epic-discharge")]
    static void OnRelease(Request r)
    {
        var target = r.Data.ValueKind == System.Text.Json.JsonValueKind.Object && r.Data.TryGetProperty("target", out var v) && v.TryGetUInt32(out var id)
            ? r.World.Get(id) as Creature : null;
        AnswerDesign(r, "discharge", null, ForkEpicDesign.Error.None, target == null ? 0 : ForkEpicShields.Release(r.World, r.Player, target));
    }

    [ClientRequest("epic-design-forget")]
    static void OnForget(Request r)
    {
        int slot = r.Int("slot", -1);
        AnswerDesign(r, "forget", null, ForkEpicDesign.Forget(r.World, r.Player, slot), slot);
        SendDesigns(r.World, r.Player);
    }
}
