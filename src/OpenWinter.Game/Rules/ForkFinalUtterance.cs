using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Final Utterance (Races of Destiny p. 55; racialtypes.2da ForkUtterance 1), a fork addition, off under OW_RULES_CLASSIC: when the
/// creature dies, everyone within hearing (talking distance) hears its voice murmur, one round for each Hit Die. The body need not be
/// there any more; raising the creature ends it.
/// </summary>
public static class ForkFinalUtterance
{
    const double Round = 6.0;

    public static void Begin(World w, Creature c)
    {
        if (c.Area is not { } area || w.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkUtterance", 0) <= 0 || !ForkRaceWords.Tabletop(w)) return;
        Murmur(w, c, c.DisplayName(w.Resources.Talk) is { Length: > 0 } n ? n : c.Tag, area, c.Position, Math.Max(1, c.Classes.Sum(x => x.Level)));
    }

    static void Murmur(World w, Creature c, string name, Areas.Area area, Vector3 at, int rounds)
    {
        w.After(0, () =>
        {
            if ((!c.IsDestroyed && !c.IsDead) || !ForkRaceWords.Tabletop(w)) return;
            foreach (var o in area.Objects.OfType<Creature>().ToList())
                if (o.IsPC && o.Id != c.Id && !o.IsDead && Vector3.Distance(o.Position, at) <= Society.SocietyService.TalkRange)
                    w.Output?.SendMessage(o, $"The voice of {name} murmurs in Illumian.");
            if (rounds > 1) w.After(Round, () => Murmur(w, c, name, area, at, rounds - 1));
        });
    }
}
