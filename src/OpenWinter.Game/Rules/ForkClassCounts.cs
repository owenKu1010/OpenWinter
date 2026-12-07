using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Class numbers the engine works out itself, with the fork_classextend.2da rows that carry them past the class
/// table (request 251; PHB 3.5 classes, DMG ch.6 epic classes). Tabletop rules only: the classic rules keep NWN's.
/// Trap sense (barbarian, rogue: +1 on Reflex saves against traps every three levels to 18th, then the TRAP_SENSE
/// rows of any class); the monk's speed (MONK_SPEED rows, feet); Smite Evil a day (paladin: one, one more every five
/// levels to 20th, then SMITE_PER_DAY); Remove Disease a week (paladin: one at 6th, one more every three levels to
/// 18th, then REMOVE_DISEASE_PER_WEEK); blindsense (BLINDSENSE rows, feet).
/// fork_extenduses.2da (Feat, Class, Effect, Week): the feat's uses grow by the class's fork_classextend number for
/// the Effect (a delver's augury: AUGURY_PER_DAY); Week 1 makes the feat's uses come back a week (168 game hours)
/// after the first one was spent instead of at rest.
/// </summary>
public static class ForkClassCounts
{
    public const string UsesTable = "fork_extenduses";
    /// <summary>Creature local ints: OW_WEEK_ plus the feat, the campaign hour the week began at; OW_WEEKUSED_ plus the feat, the uses spent in it.</summary>
    public const string WeekLocal = "OW_WEEK_", WeekUsedLocal = "OW_WEEKUSED_";
    public const int FeatRemoveDisease = 302, WeekHours = 168;
    public const string TrapSenseEffect = "TRAP_SENSE", MonkSpeedEffect = "MONK_SPEED", SmiteEffect = "SMITE_PER_DAY",
        DiseaseEffect = "REMOVE_DISEASE_PER_WEEK", BlindsenseEffect = "BLINDSENSE";
    const int ClassRogue = 8, TableTop = 20;

    static bool On(World w) => Combat.ForkClassRules.Pnp(w);

    static int Extend(World w, Creature c, int cls, string effect) => ForkClassExtend.Value(w, c, cls, effect) ?? 0;

    /// <summary>The Effect's fork_classextend number over all the creature's classes.</summary>
    public static int ExtendAll(World w, Creature c, string effect)
    {
        if (!ForkClassExtend.Active(w)) return 0;
        int n = 0;
        foreach (var cc in c.Classes) n += Extend(w, c, cc.Class, effect);
        return n;
    }

    /// <summary>Trap sense: the bonus on Reflex saves against traps (classes stack). (No trap here makes an attack roll.)</summary>
    public static int TrapSense(World w, Creature c)
    {
        if (!On(w)) return 0;
        int n = ExtendAll(w, c, TrapSenseEffect) + Progression.ForkVariantEffects.TrapSense(w, c);          // 378: a variant adds
        foreach (var cc in c.Classes)
            if (cc.Class is NwRules.ClassBarbarian or ClassRogue && !Progression.ForkVariants.ReplacesSlot(w, c, cc.Class, TrapSenseEffect)) n += Math.Min(cc.Level, TableTop) / 3;   // 447: a variant may take it away
        return n;
    }

    /// <summary>The feet a monk's unarmoured speed gains past its table.</summary>
    public static int MonkSpeed(World w, Creature c) => On(w) ? Extend(w, c, NwRules.ClassMonk, MonkSpeedEffect) : 0;

    /// <summary>The feet of blindsense the rows add to a class's own.</summary>
    public static int Blindsense(World w, Creature c) => On(w) ? ExtendAll(w, c, BlindsenseEffect) : 0;

    /// <summary>A feat's uses by these rules; the given number for any other feat.</summary>
    public static int Uses(World w, Creature c, int feat, int uses)
    {
        if (!On(w)) return uses;
        int paladin = CreatureRules.EffectiveClassLevel(c, NwRules.ClassPaladin);
        if (paladin > 0 && feat == NwRules.FeatSmiteEvil)
            uses = 1 + Math.Min(paladin, TableTop) / 5 + Extend(w, c, NwRules.ClassPaladin, SmiteEffect);
        else if (paladin > 0 && feat == FeatRemoveDisease)
            uses = Math.Max(1, (Math.Min(paladin, TableTop) - 3) / 3) + Extend(w, c, NwRules.ClassPaladin, DiseaseEffect);
        var t = w.Resources.TwoDA(UsesTable);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Feat", -1) == feat && t.GetInt(i, "Class", -1) is >= 0 and var cls)
                uses += Extend(w, c, cls, t.Get(i, "Effect").Trim());
        return uses;
    }

    /// <summary>Whether the feat's uses come back by the week for this creature.</summary>
    public static bool Weekly(World w, Creature c, int feat)
    {
        if (!On(w)) return false;
        if (feat == FeatRemoveDisease && CreatureRules.EffectiveClassLevel(c, NwRules.ClassPaladin) > 0) return true;
        var t = w.Resources.TwoDA(UsesTable);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Feat", -1) == feat && t.GetInt(i, "Week", 0) == 1 && CreatureRules.EffectiveClassLevel(c, t.GetInt(i, "Class", -1)) > 0) return true;
        return false;
    }

    /// <summary>The uses spent in the running week; a week that is over is forgotten.</summary>
    public static int WeekUsed(World w, Creature c, int feat)
    {
        int used = c.Locals.Ints.GetValueOrDefault(WeekUsedLocal + feat);
        if (used <= 0) return 0;
        if (w.CampaignHours - c.Locals.Ints.GetValueOrDefault(WeekLocal + feat) < WeekHours) return used;
        c.Locals.Ints.Remove(WeekUsedLocal + feat);
        c.Locals.Ints.Remove(WeekLocal + feat);
        return 0;
    }

    /// <summary>Spends (or gives back) uses of a weekly feat; the week runs from the first use spent.</summary>
    public static void WeekAdjust(World w, Creature c, int feat, int delta, int max)
    {
        int used = WeekUsed(w, c, feat);
        int now = Math.Clamp(used - delta, 0, max);
        if (now == used) return;
        if (now == 0)
        {
            c.Locals.Ints.Remove(WeekUsedLocal + feat);
            c.Locals.Ints.Remove(WeekLocal + feat);
        }
        else
        {
            if (used == 0) c.Locals.Ints[WeekLocal + feat] = (int)Math.Min(int.MaxValue, w.CampaignHours);
            c.Locals.Ints[WeekUsedLocal + feat] = now;
        }
        w.MarkChanged(c);
    }

    // ------------------------------------------------------------------ languages a class owes
    public const string LanguageEffect = "BONUS_LANGUAGE";

    /// <summary>The bonus languages the creature's classes still owe it (fork_classextend BONUS_LANGUAGE rows with Pick 1).</summary>
    public static int LanguagesOwed(World w, Creature c)
    {
        if (!ForkClassExtend.Active(w)) return 0;
        int n = 0;
        foreach (var cc in c.Classes) n += ForkClassExtend.OwedPicks(c, cc.Class, LanguageEffect);
        return n;
    }

    /// <summary>The script gave one owed language: the first class that owes one owes one less. 1 done, -1 when none was owed.</summary>
    public static int LanguagePaid(World w, Creature c)
    {
        if (!ForkClassExtend.Active(w)) return -1;
        foreach (var cc in c.Classes)
            if (ForkClassExtend.Paid(w, c, cc.Class, LanguageEffect) == 1) return 1;
        return -1;
    }
}
