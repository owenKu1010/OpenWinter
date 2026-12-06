using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Ability checks through one door (request 64).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// AbilityCheckBonus (push a creature, an ability 0-5, and 1 when the die is being thrown now; pops what the
    /// creature adds to that ability's check besides the ability modifier: see ForkClassRules.AbilityCheck). 0 for what
    /// is not a creature or not an ability.
    /// </summary>
    [NwnxFunc("OpenWinter", "AbilityCheckBonus")]
    static void AbilityCheckBonus(NwnxCall n)
    {
        bool rolled = n.PopInt() != 0;
        int ability = n.PopInt();
        if (n.PopObject<Creature>() is not { } c || ability is < 0 or > 5) { n.Push(0); return; }
        n.Push(Combat.ForkClassRules.AbilityCheck(n.World, c, ability, rolled));
    }

    /// <summary>
    /// AbilityCheckRoll (push a creature and an ability 0-5; pops d20 + the ability's modifier + what the creature adds to
    /// that check, spent: <see cref="AbilityCheckBonus"/> with the die thrown now). 0 for what is not a creature or not an ability.
    /// </summary>
    [NwnxFunc("OpenWinter", "AbilityCheckRoll")]
    static void AbilityCheckRoll(NwnxCall n)
    {
        int ability = n.PopInt();
        if (n.PopObject<Creature>() is not { } c || ability is < 0 or > 5) { n.Push(0); return; }
        int die = Rules.ForkConditions.D20?.Invoke() ?? Random.Shared.Next(1, 21);
        n.Push(die + Rules.CreatureRules.Modifier(Rules.CreatureRules.AbilityScore(n.World, c, ability)) + Combat.ForkClassRules.AbilityCheck(n.World, c, ability, rolled: true));
    }
}
