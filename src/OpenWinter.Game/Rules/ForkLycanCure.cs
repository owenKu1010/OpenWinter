using System.Globalization;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 767 item 4: curing afflicted lycanthropy (Monster Manual 3.5, "Lycanthrope", curing). The three ways, tabletop rules:
/// belladonna within an hour of the bite (one try, Fortitude DC 20, a healer's Heal bonus if better; the herb itself poisons,
/// Fortitude DC 13 or 1d6 Strength); remove disease or heal from a cleric of 12th level or higher within three days; remove curse
/// or break enchantment on a day of the full moon (Will DC 20). A cure takes away a template still waiting to set in as well as
/// one already on. The spells work by themselves; the herb and anything else a script does through "LycanCure".
/// Afflicted means a template whose label begins with "LycanAcq"; a natural lycanthrope is never cured.
/// </summary>
public static class ForkLycanCure
{
    public const string Prefix = "LycanAcq";
    /// <summary>Creature local string: when it was bitten, the module calendar's milliseconds; with "|1" once the herb was tried.</summary>
    public const string InfectedLocal = "OW_LYCAN_INFECTED";
    public const int Ask = 0, Belladonna = 1, Treatment = 2, FullMoon = 3, Force = 4;
    public const int Cured = 1, Failed = 0, NotAfflicted = -1, WrongTime = -2, Tried = -3;

    public static bool IsLycanthropy(string label) => label.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The afflicted templates it has or has coming.</summary>
    static List<string> Of(Creature c)
    {
        var found = ForkTemplates.Of(c).Where(IsLycanthropy).ToList();
        foreach (var p in (c.Locals.Strings.GetValueOrDefault(ForkTemplates.PendingLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            if (IsLycanthropy(p)) found.Add(p.Split('@')[0]);
        return found;
    }

    /// <summary>A bite has just given the curse: the hour and the three days are counted from here.</summary>
    internal static void Bitten(World w, Creature c)
    {
        c.Locals.Strings[InfectedLocal] = w.Clock.TotalMs.ToString(CultureInfo.InvariantCulture);
        c.Locals.Touch(InfectedLocal);
    }

    /// <summary>Game hours since the bite; -1 when no bite is remembered (made a lycanthrope some other way).</summary>
    public static double HoursSince(World w, Creature c)
    {
        var text = c.Locals.Strings.GetValueOrDefault(InfectedLocal)?.Split('|')[0];
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long at) ? Math.Max(0, w.Clock.TotalMs - at) / (double)w.Clock.HourMs : -1;
    }

    static void Lift(World w, Creature c)
    {
        if (c.Locals.Strings.TryGetValue(ForkTemplates.PendingLocal, out var waiting))
        {
            var keep = waiting.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(p => !IsLycanthropy(p)).ToList();
            if (keep.Count > 0) c.Locals.Strings[ForkTemplates.PendingLocal] = string.Join(';', keep);
            else c.Locals.Strings.Remove(ForkTemplates.PendingLocal);
            c.Locals.Touch(ForkTemplates.PendingLocal);
        }
        foreach (var label in ForkTemplates.Of(c).Where(IsLycanthropy).ToList()) ForkTemplates.Remove(w, c, label);
        c.Locals.Strings.Remove(InfectedLocal);
        c.Locals.Touch(InfectedLocal);
        w.Output?.SendMessage(c, "兽化诅咒解除了。");
    }

    /// <summary>One try at a cure. <paramref name="healer"/> may be null.</summary>
    public static int Try(World w, Creature c, int way, Creature? healer = null, Func<int, int>? dice = null)
    {
        if (Of(c).Count == 0) return NotAfflicted;
        double since = HoursSince(w, c);
        switch (way)
        {
            case Belladonna:
                if (c.Locals.Strings.GetValueOrDefault(InfectedLocal)?.EndsWith("|1", StringComparison.Ordinal) == true) return Tried;
                Herb(w, c, dice);
                if (since < 0 || since > 1) return WrongTime;
                c.Locals.Strings[InfectedLocal] += "|1";
                c.Locals.Touch(InfectedLocal);
                int own = CreatureRules.SavingThrow(w, c, NwRules.SaveFort, NwRules.SaveTypeDisease);
                int help = healer != null ? CreatureRules.SkillRank(w, healer, SkillIds.Heal) - own : 0;
                if (CreatureRules.RollSave(w, c, NwRules.SaveFort, 20, NwRules.SaveTypeAll, healer, dice, Math.Max(0, help)) == CreatureRules.SaveFailed) return Failed;
                break;
            case Treatment:
                if (since < 0 || since > 72) return WrongTime;
                break;
            case FullMoon:
                if (!ForkMoon.IsFull(w)) return WrongTime;
                if (CreatureRules.RollSave(w, c, NwRules.SaveWill, 20, NwRules.SaveTypeAll, healer, dice) == CreatureRules.SaveFailed) return Failed;
                break;
            case Force:
                break;
            default:
                return Failed;
        }
        Lift(w, c);
        return Cured;
    }

    // belladonna is a poison whether or not it helps
    static void Herb(World w, Creature c, Func<int, int>? dice)
    {
        if (CreatureRules.RollSave(w, c, NwRules.SaveFort, 13, NwRules.SaveTypePoison, null, dice) != CreatureRules.SaveFailed) return;
        var k = EffectConstants.Of(w);
        var harm = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Extraordinary, SpellId = -1 };
        harm.Ints[0] = NwRules.AbilityStr;
        harm.Ints[1] = (dice ?? (n => Random.Shared.Next(n)))(6) + 1;
        w.System<EffectSystem>().Apply(harm, k.Permanent, c, 0);
    }

    /// <summary>A spell has landed: a high cleric's remove disease or heal within three days; remove curse or break enchantment under the full moon.</summary>
    internal static void SpellLanded(World w, GameObject? caster, SpellCastInfo info)
    {
        if (w.Get<Creature>(info.Target) is not { IsDead: false } c || Of(c).Count == 0 || !ForkClassRules.Pnp(w)) return;
        string label = new((w.Resources.TwoDA("spells").Get(info.SpellId, "Label") ?? "").Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());
        var by = caster as Creature;
        int way = label switch { "removedisease" or "heal" => Treatment, "removecurse" or "breakenchantment" => FullMoon, _ => Ask };
        if (way == Ask) return;
        if (way == Treatment && !(by != null && info.ClassType == ForkTurning.ClassCleric && CreatureRules.ClassLevel(by, ForkTurning.ClassCleric) >= 12)) return;
        int done = Try(w, c, way, by);
        // the caster knows whether it worked (MM)
        if (by != null && by != c && done is Cured or Failed) w.Output?.SendMessage(by, done == Cured ? "兽化诅咒解除了。" : "兽化诅咒没有解除，需要重新施术。");
        if (done == Failed) w.Output?.SendMessage(c, "兽化诅咒没有解除。");
    }

    /// <summary>LycanCure (push the patient, the healer, the way: 0 ask, 1 belladonna, 2 treatment, 3 full-moon rite, 4 lift it; pops the result, or for 0 the game hours since the bite, -1 unknown, -2 not afflicted).</summary>
    [NwnxFunc("OpenWinter", "LycanCure")]
    static void Call(NwnxCall n)
    {
        int way = n.PopInt();
        var healer = n.PopObject<Creature>();
        var c = n.PopObject<Creature>();
        if (c == null || !ForkClassRules.Pnp(n.World)) { n.Push(way == Ask ? -2 : NotAfflicted); return; }
        if (way != Ask) { n.Push(Try(n.World, c, way, healer)); return; }
        n.Push(Of(c).Count == 0 ? -2 : (int)Math.Floor(HoursSince(n.World, c)));
    }
}
