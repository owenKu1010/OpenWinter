using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The engine's warlock invocations (A13, a fork addition): the numbers of Complete Arcane's warlock (CAr p.5–9, errata) that
/// the native version of the invocation system works by — eldritch blast dice, its equivalent spell level with an essence
/// and a shape on it, invocation save DCs, the grades a level opens, and the class features that grow with level.
/// The system is chosen by itself (<see cref="ForkSystems"/> code <see cref="System"/>, tabletop rules only, PRC8's version
/// by default); while PRC8's is played nothing here is used. The effects themselves wait on request 621 (spells handled
/// by C#); until then these are the rules the effects and the book's numbers are written against.
/// </summary>
public static class ForkInvocations
{
    /// <summary>The ForkSystems code of the native invocations.</summary>
    public const string System = "INVOCATIONS";
    /// <summary>The invocations the native version knows: Label Name Class Grade SpellLevel Kind Spell PrcSpell Book.</summary>
    public const string InvocationTable = "fork_invocation";

    /// <summary>Invocation grades, least to dark (CAr p.7).</summary>
    public enum Grade { Least = 1, Lesser = 2, Greater = 3, Dark = 4 }

    /// <summary>What an invocation does to the eldritch blast (CAr p.130): an essence changes its damage or adds an effect, a shape its reach or targets.</summary>
    public enum Kind { Other = 0, Essence = 1, Shape = 2 }

    /// <summary>The spell an invocation row is known and cast as: PRC8's real spell, else our own (a row PRC8 does not have).</summary>
    public static int SpellOfRow(Aurora.Formats.TwoDA t, int row) => t.GetInt(row, "PrcSpell", -1) is > 0 and var prc ? prc : t.GetInt(row, "Spell", -1);

    /// <summary>Whether the native version is played in this game.</summary>
    public static bool On(World w) => ForkSystems.On(w, System);

    /// <summary>
    /// Eldritch blast d6 at an invoker level (warlock levels plus the caster levels prestige classes add, CAr p.18):
    /// 1d6 at 1st, one more every odd level to 6d6 at 11th, then 7d6 at 14th, 8d6 at 17th, 9d6 at 20th (table 1-1).
    /// Past 20th the epic feats add dice (<see cref="PrcKnownControls.BlastDice"/> counts those).
    /// </summary>
    public static int BlastDice(int invokerLevel) => invokerLevel switch
    {
        <= 0 => 0,
        < 13 => (invokerLevel + 1) / 2,
        < 20 => (invokerLevel + 7) / 3,
        _ => 9,
    };

    /// <summary>
    /// The blast's equivalent spell level (CAr errata p.7): 1st, or the level of the essence or shape on it, whichever is
    /// highest. (The printed book had half the warlock level; the errata replaced it.)
    /// </summary>
    public static int BlastSpellLevel(int essenceLevel = 0, int shapeLevel = 0) => Math.Clamp(Math.Max(1, Math.Max(essenceLevel, shapeLevel)), 1, 9);

    /// <summary>An invocation's save DC (CAr p.7): 10 + its equivalent spell level + Charisma modifier; Ability Focus on it adds 2 (MM p.303).</summary>
    public static int SaveDc(int spellLevel, int charismaModifier, bool abilityFocus = false) => 10 + spellLevel + charismaModifier + (abilityFocus ? 2 : 0);

    /// <summary>The highest grade a warlock of this invoker level can learn (table 1-1): lesser at 6th, greater at 11th, dark at 16th.</summary>
    public static Grade MaxGrade(int invokerLevel) => invokerLevel switch
    {
        >= 16 => Grade.Dark,
        >= 11 => Grade.Greater,
        >= 6 => Grade.Lesser,
        _ => Grade.Least,
    };

    /// <summary>Invocations known at a warlock level (table 1-1).</summary>
    public static int KnownAt(int invokerLevel) => invokerLevel <= 0 ? 0 : KnownTable[Math.Min(invokerLevel, 20) - 1];
    static readonly int[] KnownTable = [1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 7, 7, 8, 8, 9, 10, 10, 11, 11, 12];

    /// <summary>
    /// The levels at which a known invocation may be swapped for another of the same or a lower grade (CAr p.7): 6th
    /// (a least one), 11th (least or lesser), 16th (least, lesser or greater). Returns the highest grade that may go, or null.
    /// </summary>
    public static Grade? SwapAt(int warlockLevel) => warlockLevel switch
    {
        6 => Grade.Least,
        11 => Grade.Lesser,
        16 => Grade.Greater,
        _ => null,
    };

    /// <summary>Damage reduction x/cold iron (Su, table 1-1): 1 at 3rd, +1 every four levels after (2 at 7th … 5 at 19th).</summary>
    public static int ColdIronReduction(int warlockLevel) => warlockLevel < 3 ? 0 : 1 + (warlockLevel - 3) / 4;

    /// <summary>Fiendish resilience (Su, CAr p.8): once a day for 2 minutes, fast healing 1 from 8th, 2 from 13th, 5 from 18th.</summary>
    public static int FiendishResilience(int warlockLevel) => warlockLevel switch
    {
        >= 18 => 5,
        >= 13 => 2,
        >= 8 => 1,
        _ => 0,
    };

    /// <summary>Fiendish resilience lasts 2 minutes (20 rounds).</summary>
    public const int FiendishResilienceSeconds = 120;

    /// <summary>Energy resistance (Su, CAr p.8): 5 against two energies chosen at 10th, 10 at 20th.</summary>
    public static int EnergyResistance(int warlockLevel) => warlockLevel >= 20 ? 10 : warlockLevel >= 10 ? 5 : 0;

    /// <summary>The blast's range in feet (CAr p.7): a 60-foot ray; Eldritch Spear makes it 250.</summary>
    public const int BlastRangeFeet = 60, SpearRangeFeet = 250;

    /// <summary>
    /// Whether a blast may carry these invocations (CAr p.130): at most one essence and at most one shape; other
    /// invocations don't go on a blast at all.
    /// </summary>
    public static bool BlastAllows(IEnumerable<Kind> applied)
    {
        int essences = 0, shapes = 0;
        foreach (var k in applied)
            switch (k)
            {
                case Kind.Essence: essences++; break;
                case Kind.Shape: shapes++; break;
                default: return false;
            }
        return essences <= 1 && shapes <= 1;
    }

    /// <summary>Whether a creature's armor lets it invoke without arcane spell failure (CAr p.6): light armor yes; medium or heavy armor, or a shield, use the normal chance.</summary>
    public static bool IgnoresSpellFailure(int armorCategory, bool shield) => !shield && armorCategory <= 1;
}
