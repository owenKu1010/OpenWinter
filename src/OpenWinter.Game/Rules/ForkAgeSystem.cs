using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Years going by (a fork addition; the age system of request 157, <see cref="IAgeRules"/>). Under the tabletop rules, while a
/// player character is in the game, each hour of the campaign calendar that passes adds an hour to its year; a year makes it a
/// year older, and <see cref="ForkAging"/> settles what that comes to. Only what passes while it is played counts: a module
/// that starts its calendar over adds nothing, a script that jumps the calendar ahead ages everyone by that much.
/// The module's float OW_AGE_RATE (default 1) makes years pass that many times as fast, a creature's own OW_AGE_FACTOR (request
/// 157) makes its years that many times as long. Crossing a category is told to the player and the module's OW_AGE_SCRIPT.
/// Death of old age is the module's choice (OW_AGE_DEATH, default off): a character that reaches venerable age is given a number of
/// years more (the race's MaxDice, rolled once and kept), and dies when they are spent, unless it is spared. Nothing raises it.
/// </summary>
public sealed class ForkAgeSystem : IWorldSystem, IAgeRules
{
    /// <summary>Module local int: death of old age is played. Module local float: how many times as fast years pass.</summary>
    public const string DeathVariable = "OW_AGE_DEATH", RateVariable = "OW_AGE_RATE";
    /// <summary>Creature local int: it died of old age.</summary>
    public const string ExpiredVariable = "OW_AGE_EXPIRED";
    public const float HoursPerYear = 365 * 24;
    public const string NoRaiseMessage = "Its years are done: nothing brings it back.";
    static readonly string[] Reached = { "", "You have reached middle age.", "You have grown old.", "You have reached venerable age." };
    public const string DiedMessage = "You have died of old age.";

    readonly World _world;
    long _last = -1;

    public ForkAgeSystem(World world) { _world = world; }
    public int Order => 60;

    public void Step(float dt)
    {
        long now = _world.CampaignHours;
        long hours = _last < 0 ? 0 : now - _last;
        _last = now;
        if (hours <= 0 || !_world.Pnp(PnpRule.Aging)) return;
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(p => p is { IsPC: true, IsDead: false, IsDestroyed: false, IsDMAvatar: false }).ToList())
            Pass(c, hours);
    }

    /// <summary>Whether the creature died of its years.</summary>
    public static bool DiedOfAge(Creature c) => c.IsDead && c.Locals.Ints.GetValueOrDefault(ExpiredVariable) != 0;

    void Pass(Creature c, long hours)
    {
        if (!ForkAging.Applies(_world, c)) return;
        float rate = _world.Module.Locals.Floats.GetValueOrDefault(RateVariable) is > 0 and var r ? r : 1f;
        float factor = c.Locals.Floats.GetValueOrDefault(ForkAgeRules.FactorVariable) is > 0 and var f ? f : 1f;
        c.AgeHours += hours * rate / factor;
        int years = (int)(c.AgeHours / HoursPerYear);
        if (years <= 0) return;
        c.AgeHours -= years * HoursPerYear;
        Advance(c, years);
    }

    /// <summary>The creature grows this many years older; what that comes to is settled, told, and (if its time is up) ends it.</summary>
    void Advance(Creature c, int years)
    {
        int before = ForkAging.Stage(_world, c);
        c.Age = (int)Math.Clamp((long)c.Age + years, 0, int.MaxValue);
        ForkAging.Settle(_world, c);
        int after = ForkAging.Stage(_world, c);
        if (after != before)
        {
            _world.Output?.SendMessage(c, Reached[Math.Clamp(after, 0, 3)]);
            ForkAgeRules.Raise(_world, c, ForkAgeRules.CategoryChanged, before, after);
        }
        CheckEnd(c);
    }

    void CheckEnd(Creature c)
    {
        if (_world.Module.Locals.Ints.GetValueOrDefault(DeathVariable) == 0 || c.IsDead) return;
        if (ForkAging.Stage(_world, c) < ForkAging.Venerable || (ForkAging.Ageless(_world, c) & ForkAging.NoOldAgeDeath) != 0) return;
        if (c.AgeLife == 0) { c.AgeLife = ForkAging.LifeRoll(_world, c); }
        if (c.AgeLife < 0 || c.Age < ForkAging.VenerableAt(_world, c) + c.AgeLife) return;
        c.Locals.Ints[ExpiredVariable] = 1;
        c.Locals.Touch(ExpiredVariable);
        _world.Output?.SendMessage(c, DiedMessage);
        ForkAgeRules.Raise(_world, c, ForkAgeRules.DiedOfAge, ForkAging.Venerable, ForkAging.Venerable);
        HitPoints.Kill(_world, c, GameObject.InvalidId);
    }

    public AgeInfo Info(Creature c)
    {
        bool on = ForkAging.Applies(_world, c);
        return new AgeInfo(c.Age, on ? ForkAging.Stage(_world, c) : -1, on ? c.AgePhysical : 0, on ? c.AgeMental : 0,
            ForkAging.Ageless(_world, c), DiedOfAge(c));
    }

    public int AgeBy(Creature c, int years, bool magical)
    {
        if (years == 0) return ForkAgeRules.Done;
        if (magical && years > 0 && (ForkAging.Ageless(_world, c) & ForkAgeRules.NoMagicalAgeing) != 0) return ForkAgeRules.Refused;
        if (!ForkAging.Applies(_world, c))
        {
            c.Age = (int)Math.Clamp((long)c.Age + years, 0, int.MaxValue);
            return ForkAgeRules.NotApplicable;
        }
        if (years > 0) { Advance(c, years); return ForkAgeRules.Done; }
        ForkAging.SetAge(_world, c, (int)Math.Max(0, (long)c.Age + years));   // younger: that age's, and no more
        c.AgeHours = 0;
        if (c.AgeLife > 0 && c.Age < ForkAging.VenerableAt(_world, c)) c.AgeLife = 0;
        return ForkAgeRules.Done;
    }

    public void SetAgeless(Creature c, int bits, float factor)
    {
        if (bits != 0) c.Locals.Ints[ForkAgeRules.AgelessVariable] = bits; else c.Locals.Ints.Remove(ForkAgeRules.AgelessVariable);
        c.Locals.Touch(ForkAgeRules.AgelessVariable);
        if (factor > 0)
        {
            if (factor != 1f) c.Locals.Floats[ForkAgeRules.FactorVariable] = factor; else c.Locals.Floats.Remove(ForkAgeRules.FactorVariable);
            c.Locals.Touch(ForkAgeRules.FactorVariable);
        }
    }
}
