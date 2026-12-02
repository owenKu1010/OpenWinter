using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>The older name of <see cref="Initiative"/>.</summary>
    public int InitiativeModifier(Creature c) => Initiative(c) + InitiativeOnce(c);
}
