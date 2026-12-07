using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Deeds a prestige class asks for (a fork addition): the Invisible Blade's duel (Complete Warrior 44; prerequisite type BLADEDUEL),
/// the Illithid Slayer's kill (Expanded Psionics Handbook 146; ILLITHIDSLAIN) and the Dungeon Delver's ordeal (Complete Adventurer 42;
/// UNDERGROUND). Only player characters do them and are asked for them. A deed done stays with the character, on its skin too
/// (variables don't travel between modules).
/// </summary>
public static class ForkDeeds
{
    public const string Duel = "ZH_DEED_DUEL", Illithid = "ZH_DEED_ILLITHID", Ordeal = "ZH_DEED_UNDER";
    const string DiveDay = "ZH_DEED_DIVE_DAY", DiveXP = "ZH_DEED_DIVE_XP", SunDay = "ZH_DEED_SUN_DAY", Calendar = "ZH_DEED_CALENDAR";
    public const int LargestParty = 6, ExpeditionDays = 7, SunlessDays = 336;

    public static bool Has(Creature c, string deed)
    {
        var skin = HunterOfTheDeadRules.Skin(c);
        if (c.Locals.Ints.GetValueOrDefault(deed) != 1) return skin?.Locals.Ints.GetValueOrDefault(deed) == 1;
        if (skin != null) skin.Locals.Ints[deed] = 1;
        return true;
    }

    internal static void Done(Creature c, string deed)
    {
        c.Locals.Ints[deed] = 1;
        if (HunterOfTheDeadRules.Skin(c) is { } skin) skin.Locals.Ints[deed] = 1;
    }

    // ------------------------------------------------------------------ the duel

    /// <summary>Who alone has hurt a creature since it was last whole, and only with daggers, kukris or punching daggers.</summary>
    sealed class Wounds { public uint By; public bool Spoiled; }

    static readonly ConditionalWeakTable<Creature, Wounds> Fights = new();
    [ThreadStatic] static AttackContext? _blow;

    /// <summary>A weapon's blow is about to do its damage (the damage itself is told to <see cref="Hurt"/>).</summary>
    public static void Blow(AttackContext? a) => _blow = a;

    /// <summary>A creature takes damage, from a blow or from anything else.</summary>
    public static void Hurt(World w, GameObject target, uint damager, bool combat)
    {
        if (target is not Creature victim) return;
        ForkDeedTable.Fought(w, victim, w.Get(damager));
        if (Fights.TryGetValue(victim, out var f) && victim.CurrentHitPoints >= victim.MaxHitPoints) { Fights.Remove(victim); f = null; }
        bool fair = combat && _blow is { } a && a.Target == victim && a.Attacker.Id == damager && a.Attacker.IsPC && ForkClassRules.IsBlade(w, a.Weapon);
        if (f == null)
        {
            if (w.Get(damager) is not Creature && !fair) return;       // a trap's or the weather's scratch isn't anybody's fight yet
            Fights.Add(victim, new Wounds { By = damager, Spoiled = !fair });
        }
        else if (!fair || f.By != damager) f.Spoiled = true;
    }

    static bool SingleCombat(World w, Creature pc, Creature victim)
    {
        var combat = w.System<CombatSystem>();
        foreach (var o in pc.Area?.Objects ?? [])
            if (o is Creature x && x != pc && x != victim && !x.IsDead && combat.TargetOf(x) is var at && (at == victim.Id || at == pc.Id)) return false;
        return true;
    }

    // ------------------------------------------------------------------ deaths

    public static bool IsIllithid(Creature c) => c.AppearanceType is 413 or 414 or 415;

    public static void Died(World w, Creature victim, uint killer)
    {
        ForkDeedTable.PlayerDied(w, victim);   // request 623
        Fights.TryGetValue(victim, out var f);
        Fights.Remove(victim);
        if (AssociateService.PlayerMaster(w, w.Get<Creature>(killer)) is not { } pc || pc == victim) return;
        if (f is { Spoiled: false } && f.By == pc.Id && killer == pc.Id
            && (victim.IsPC ? victim.TotalLevel : victim.ChallengeRating) >= pc.TotalLevel && SingleCombat(w, pc, victim)) Done(pc, Duel);
        ForkDeedTable.Killed(w, victim, pc);
        if (!IsIllithid(victim)) return;
        var party = PartyService.Of(w).PartyOf(pc);
        if (party.Sum(m => 1 + AssociateService.AllAssociates(w, m).Count(x => !x.IsDead)) > LargestParty) return;
        foreach (var m in party)
            if (m == pc || m.Area == pc.Area && !m.IsDead) Done(m, Illithid);
    }

    // ------------------------------------------------------------------ the Dungeon Delver's ordeal

    static bool Alone(World w, Creature c) => PartyService.Of(w).PartyOf(c).Count <= 1 && AssociateService.AllAssociates(w, c).Count == 0;

    /// <summary>A mark that a day count came from this module's calendar: another's dates mean nothing here.</summary>
    static int CalendarOf(World w) => w.Module.Tag.Aggregate(17, (h, ch) => unchecked(h * 31 + ch));

    /// <summary>The experience of each of the last days' delving alone, by day number modulo a week.</summary>
    static void Forget(Creature c)
    {
        for (int i = 0; i < ExpeditionDays; i++) c.Locals.Ints.Remove(DiveXP + i);
    }

    /// <summary>Looked at with a player's perception: where it is, with whom, and whether the sun reaches it.</summary>
    public static void Tick(World w, Creature c)
    {
        if (c.Area is not { } area || Has(c, Ordeal)) return;
        var ints = c.Locals.Ints;
        int today = (int)w.Clock.DayNumber;
        if (ints.GetValueOrDefault(Calendar) != CalendarOf(w) || ints.GetValueOrDefault(SunDay) > today)
        {
            ints[Calendar] = CalendarOf(w);
            ints[SunDay] = today;
            Forget(c);
        }
        if (area.IsUnderground)
        {
            if (!Alone(w, c)) Forget(c);
        }
        else if (!area.IsInterior && w.Clock.IsDay) ints[SunDay] = today;
        if (today - ints.GetValueOrDefault(SunDay) >= SunlessDays) Done(c, Ordeal);
    }

    /// <summary>
    /// Experience earned: half of what the next level takes, alone underground within a week (coming up for a while is allowed).
    /// </summary>
    public static void Gained(World w, Creature c, int before, int after)
    {
        if (!c.IsPC || after <= before || c.Area is not { IsUnderground: true }) return;
        Tick(w, c);
        if (Has(c, Ordeal) || !Alone(w, c)) return;
        var ints = c.Locals.Ints;
        int today = (int)w.Clock.DayNumber, slot = today % ExpeditionDays;
        if (ints.GetValueOrDefault(DiveDay + slot, -1) != today) (ints[DiveDay + slot], ints[DiveXP + slot]) = (today, 0);
        ints[DiveXP + slot] = ints.GetValueOrDefault(DiveXP + slot) + after - before;
        if (2 * WeekOfDelving(c, today) >= NextLevelXP(w, c)) Done(c, Ordeal);
    }

    static int WeekOfDelving(Creature c, int today)
    {
        var ints = c.Locals.Ints;
        int sum = 0;
        for (int i = 0; i < ExpeditionDays; i++)
            if (today - ints.GetValueOrDefault(DiveDay + i, -ExpeditionDays) < ExpeditionDays) sum += ints.GetValueOrDefault(DiveXP + i);
        return sum;
    }

    static int NextLevelXP(World w, Creature c) => CreatureRules.XPForLevel(w, c.TotalLevel + 1) - CreatureRules.XPForLevel(w, c.TotalLevel);

    /// <summary>
    /// How far the Dungeon Delver's ordeal has come, for the class panel (nothing is changed): the week's experience alone
    /// underground and what it must come to, the days without the sun, and whether company keeps the tally from growing.
    /// </summary>
    public static (int Experience, int Needed, int SunlessDays, bool Accompanied) OrdealProgress(World w, Creature c)
    {
        var ints = c.Locals.Ints;
        int today = (int)w.Clock.DayNumber, sun = ints.GetValueOrDefault(SunDay);
        bool ours = ints.GetValueOrDefault(Calendar) == CalendarOf(w) && sun <= today;
        return (ours ? WeekOfDelving(c, today) : 0, (NextLevelXP(w, c) + 1) / 2, ours ? today - sun : 0, !Alone(w, c));
    }
}
