using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The other casters of an epic ritual (SRD epic spells): each gives up one unused slot of the level named, 10 meaning an
/// epic slot. Helpers are the caster's companions and the other players standing close by. The ready-made and the book's
/// rituals ask for them only while <see cref="PnpRule.EpicCompromise"/> is off; a spell of one's own that names helpers
/// to lower its DC always does.
/// </summary>
public static class ForkEpicRitual
{
    public const int Epic = 10, MostHelpers = 40;
    const float Reach = 10f;

    /// <summary>Whether the book is to be followed where the game otherwise takes a shortcut.</summary>
    public static bool Strict(World w) => ForkEpicSpells.Enabled(w) && !w.ClassicRules && !w.Pnp(PnpRule.EpicCompromise);

    /// <summary>What the book's rituals ask for, by epicspells.2da label or <see cref="ForkEpicBookSpells"/> id: slot levels.</summary>
    public static int[] Book(string id) => id.ToUpperInvariant() switch
    {
        "DRG_KNI" => Of(2, 8), "GR_SP_RE" => Of(2, 6), "EP_SP_R" => Of(6, 8), "ET_FREE" => Of(10, 9), "ENSLAVE" => Of(4, 9),
        "PESTIL" => Of(2, Epic), "DRAGONSTRIKE" => Of(11, 9), "TSUNAMI" => [.. Of(11, 6), .. Of(3, 4)], "VAULT" => Of(7, Epic),
        "ACHAIERAI" => [.. Of(11, 9), .. Of(10, 8), .. Of(10, 1)], "ISLAND" => [.. Of(19, Epic), 6],
        _ => [],
    };

    static int[] Of(int count, int level) => Enumerable.Repeat(level, count).ToArray();

    /// <summary>What a helper's slot takes off the DC.</summary>
    public static int Discount(int level) => level == Epic ? 19 : 2 * level - 1;

    static bool CanGive(World w, Creature c, int level)
    {
        if (level == Epic) return ClassResources.EpicSlotsLeft(w, c) > 0;
        CreatureRules.EnsureInit(w, c);
        return Enumerable.Range(0, c.Classes.Count).Any(i => ForkRaceWords.FreeSlots(w, c, i, level) > 0);
    }

    /// <summary>One helper for each slot, the highest levels seated first; null when there are not enough.</summary>
    public static List<(Creature Helper, int Level)>? Gather(World w, Creature caster, int[] levels)
    {
        var free = Society.AssociateService.AllAssociates(w, caster)
            .Concat(w.AllObjects.OfType<Creature>().Where(o => o is { IsPC: true, HasPlayer: true }))
            .Distinct().Where(o => o != caster && !o.IsDead && o.Area == caster.Area && Vector3.Distance(o.Position, caster.Position) <= Reach)
            .ToList();
        var seated = new List<(Creature, int)>();
        foreach (int level in levels.OrderByDescending(x => x))
        {
            if (free.FirstOrDefault(o => CanGive(w, o, level)) is not { } helper) return null;
            free.Remove(helper);
            seated.Add((helper, level));
        }
        return seated;
    }

    public static void Spend(World w, IEnumerable<(Creature Helper, int Level)> seated)
    {
        foreach (var (helper, level) in seated)
            if (level != Epic) ForkRaceWords.SpendSlot(w, helper, level);
            else if (!ForkCheat.NoCost(helper))
            {
                helper.Locals.Ints[ClassResources.EpicSlotsLocal] = ClassResources.EpicSlotsLeft(w, helper) - 1;
                helper.Locals.Touch(ClassResources.EpicSlotsLocal);
            }
    }
}
