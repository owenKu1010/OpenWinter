using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    static readonly string[] DragonAges =
    [
        "Wyrmling", "Very young", "Young", "Juvenile", "Young adult", "Adult", "Mature adult", "Old", "Very old", "Ancient", "Wyrm", "Great wyrm",
    ];
    static readonly string[] DragonSizes = ["", "Tiny", "Small", "Medium", "Large", "Huge", "Gargantuan", "Colossal"];

    /// <summary>
    /// A true dragon (a fork player race): which age it is, the Dragon levels that put it there, and what the next Dragon
    /// level that crosses into the next age gives (size, innate sorcerer level). Dragon Hit Dice are the Dragon class's levels,
    /// taken at a level-up like any class.
    /// </summary>
    public static PanelGroup? TrueDragon(World w, Creature pc)
    {
        if (ForkDragons.StageOf(w, pc) is not { } s || s.Age >= DragonAges.Length) return null;
        int dice = CreatureRules.ClassLevel(pc, ForkDragons.DragonClass);
        var rows = new List<PanelRow>
        {
            Text("Age", "{0}, {1}", PanelSeverity.Good, DragonAges[s.Age], DragonSizes[Math.Clamp(s.Size, 0, 7)]),
            Text("Dragon Hit Dice", "{0}", PanelSeverity.Normal, dice.ToString()),
            Text("Innate caster level", s.Caster > 0 ? "Sorcerer {0}" : "None yet", PanelSeverity.Normal, s.Caster.ToString()),
        };
        if (s.NextDice > 0)
        {
            rows.Add(Text("Next age", "{0} at {1} Dragon Hit Dice ({2} more)", PanelSeverity.Normal, DragonAges[Math.Clamp(s.NextAge, 0, 11)], s.NextDice.ToString(), Math.Max(0, s.NextDice - dice).ToString()));
            if (s.NextSize != s.Size) rows.Add(Text("Then grows to", "{0}", PanelSeverity.Normal, DragonSizes[Math.Clamp(s.NextSize, 0, 7)]));
            if (s.NextCaster != s.Caster) rows.Add(Text("Then caster level", "Sorcerer {0}", PanelSeverity.Normal, s.NextCaster.ToString()));
        }
        else rows.Add(Text("Next age", "You are as old as a dragon gets", PanelSeverity.Good));
        return new("class:truedragon", "True Dragon", rows);
    }
}
