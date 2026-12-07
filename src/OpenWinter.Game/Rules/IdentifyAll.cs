using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The handbook's "identify everything" (PRC8's options card 4, TryToIDItems): one Lore try on every unidentified item carried or worn,
/// each by the same rules as a single try (<see cref="SkillSystem.TryIdentify"/>).
/// </summary>
public static class IdentifyAll
{
    public static (int Identified, int Left) Try(World w, Creature pc)
    {
        var skills = w.System<SkillSystem>();
        int done = 0, left = 0;
        foreach (var item in w.Inventory.AllItems(pc).Where(i => !i.IsDestroyed && !i.Identified).ToList())
            if (skills.TryIdentify(pc, item)) done++;
            else left++;
        return (done, left);
    }
}
