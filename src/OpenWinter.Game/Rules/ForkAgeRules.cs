using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>What a creature's age comes to (request 157): the years, the age category, the steps of ability changes already applied, and what it is spared.</summary>
/// <param name="Years">The age in years.</param>
/// <param name="Category">0 adult or younger, 1 middle age, 2 old, 3 venerable; -1 where age has no effect (no age system, classic rules, a race without ages).</param>
/// <param name="Physical">How many categories' worth of physical penalties are applied.</param>
/// <param name="Mental">How many categories' worth of mental bonuses are applied.</param>
/// <param name="Ageless">The <see cref="ForkAgeRules"/> ageless bits it has.</param>
/// <param name="Expired">Whether it has reached the end of its years.</param>
public readonly record struct AgeInfo(int Years, int Category, int Physical, int Mental, int Ageless, bool Expired);

/// <summary>
/// What the script functions about age ask (a fork addition, request 157). The age system is a world system that
/// implements this; the functions find it through <see cref="ForkAgeRules.Of"/>. Without one the answers come from the
/// creature's age and variables alone (<see cref="ForkAgeRules.Bare"/>): the years change, nothing follows from them.
/// </summary>
public interface IAgeRules
{
    AgeInfo Info(Creature c);
    /// <summary>
    /// Makes a creature older (or with a negative number younger) by so many years, crossing the categories as the
    /// rules say. Magical ageing can be refused by what the creature is spared. Returns a <see cref="ForkAgeRules"/> result.
    /// </summary>
    int AgeBy(Creature c, int years, bool magical);
    /// <summary>
    /// What a creature is spared (the ageless bits) and how many times as long its categories take (1: as its race's;
    /// 0 or less: leave as it is). The system works out anew what follows.
    /// </summary>
    void SetAgeless(Creature c, int bits, float factor);
}

public static class ForkAgeRules
{
    /// <summary>Creature local int: the ageless bits. Creature local float: how many times as long its age categories take.</summary>
    public const string AgelessVariable = "OW_AGELESS", FactorVariable = "OW_AGE_FACTOR";
    /// <summary>Module local string: the script run on a creature that crosses an age category or reaches the end of its years.</summary>
    public const string ScriptVariable = "OW_AGE_SCRIPT";
    /// <summary>Creature local ints the script reads: what happened, and the category before and after.</summary>
    public const string EventVariable = "OW_AGE_EVENT", FromVariable = "OW_AGE_FROM", ToVariable = "OW_AGE_TO";

    /// <summary>Ageless bits: no further penalties to the physical abilities (those it has stay; the bonuses still come); no death of old age; magical ageing does nothing.</summary>
    public const int NoPenalties = 1, NoAgeDeath = 2, NoMagicalAgeing = 4;

    /// <summary>Results of <see cref="IAgeRules.AgeBy"/> (0 is left to mean an engine without the function).</summary>
    public const int Done = 1, Refused = 2, NotApplicable = -1;

    /// <summary>What <see cref="Raise"/> tells: a category crossed, the end of its years.</summary>
    public const int CategoryChanged = 1, DiedOfAge = 2;

    /// <summary>The age system of this world, or the answers the creature's own numbers give.</summary>
    public static IAgeRules Of(World w) => w.Systems.OfType<IAgeRules>().FirstOrDefault() ?? Bare;

    public static readonly IAgeRules Bare = new YearsOnly();

    /// <summary>
    /// The age system tells the module that a creature crossed a category or reached the end of its years: the module's
    /// OW_AGE_SCRIPT runs on the creature, which carries OW_AGE_EVENT, OW_AGE_FROM and OW_AGE_TO while it does.
    /// </summary>
    public static void Raise(World w, Creature c, int what, int from, int to)
    {
        if (w.Module.Locals.Strings.GetValueOrDefault(ScriptVariable) is not { Length: > 0 } script || w.Scripts == null) return;
        var ints = c.Locals.Ints;
        ints[EventVariable] = what; ints[FromVariable] = from; ints[ToVariable] = to;
        try { w.Scripts.Run(script, c.Id); }
        finally { ints.Remove(EventVariable); ints.Remove(FromVariable); ints.Remove(ToVariable); }
    }

    sealed class YearsOnly : IAgeRules
    {
        public AgeInfo Info(Creature c) => new(c.Age, -1, 0, 0, c.Locals.Ints.GetValueOrDefault(AgelessVariable), false);

        public int AgeBy(Creature c, int years, bool magical)
        {
            if (magical && years > 0 && (c.Locals.Ints.GetValueOrDefault(AgelessVariable) & NoMagicalAgeing) != 0) return Refused;
            c.Age = (int)Math.Clamp((long)c.Age + years, 0, int.MaxValue);
            return NotApplicable;
        }

        public void SetAgeless(Creature c, int bits, float factor)
        {
            if (bits != 0) c.Locals.Ints[AgelessVariable] = bits; else c.Locals.Ints.Remove(AgelessVariable);
            c.Locals.Touch(AgelessVariable);
            if (factor > 0)
            {
                if (factor != 1f) c.Locals.Floats[FactorVariable] = factor; else c.Locals.Floats.Remove(FactorVariable);
                c.Locals.Touch(FactorVariable);
            }
        }
    }
}
