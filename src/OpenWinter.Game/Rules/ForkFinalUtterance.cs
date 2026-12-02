using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Final Utterance (Races of Destiny p. 55; racialtypes.2da ForkUtterance 1), a fork addition, off under OW_RULES_CLASSIC: when the
/// creature dies, everyone within hearing (talking distance) hears its voice murmur, one round for each Hit Die. The body need not be
/// there any more; raising the creature ends it. The words are mostly babble and now and then sound like a prophecy or a curse
/// (the book gives them no effect). A player who died hears their own voice too, and while the body is there the words show over it
/// to the player and the party.
/// </summary>
public static class ForkFinalUtterance
{
    const double Round = 6.0;
    /// <summary>One round in this many sounds like a prophecy or a curse rather than babble.</summary>
    public const int OmenOneIn = 6;

    public static readonly string[] Babble =
    {
        "\"...ash upon the fourth stair, and the ink still wet...\"",
        "\"...count the lamps, count them again, one is missing...\"",
        "\"...the word under the word, the page under the page...\"",
        "\"...nine doors, none of them mine...\"",
        "\"...salt, vellum, a name I never wrote...\"",
        "\"...the shelf is longer than the hall, longer than the hall...\"",
    };
    public static readonly string[] Omens =
    {
        "\"...what was sealed will be read aloud before the year turns...\"",
        "\"...the one who closed my eyes will not close their own in peace...\"",
        "\"...three will go down the stair, and two will come back...\"",
        "\"...the library remembers every hand that tore a page...\"",
    };

    /// <summary>The words of one round: an omen when <paramref name="omen"/> is 0, babble otherwise.</summary>
    public static string Words(int omen, int pick) => omen == 0 ? Omens[pick % Omens.Length] : Babble[pick % Babble.Length];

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
            string words = Words(Random.Shared.Next(OmenOneIn), Random.Shared.Next(Babble.Length * Omens.Length));
            foreach (var o in area.Objects.OfType<Creature>().ToList())
                if (o.IsPC && o.Id != c.Id && !o.IsDead && Vector3.Distance(o.Position, at) <= Society.SocietyService.TalkRange)
                {
                    w.Output?.SendMessage(o, $"The voice of {name} murmurs in Illumian.");
                    w.Output?.SendMessage(o, words);
                }
            if (!c.IsDestroyed && c.IsPC && c.Area == area)
            {
                w.Output?.SendMessage(c, "Your voice murmurs on in Illumian.");
                w.Output?.FloatingText(c, words, true);
            }
            if (rounds > 1) w.After(Round, () => Murmur(w, c, name, area, at, rounds - 1));
        });
    }
}
