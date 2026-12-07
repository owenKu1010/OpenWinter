using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 617 (DotU Drow Rogue "Poison Use": training in poison in place of trapfinding, "doesn't poison himself when poisoning a weapon"): the risk of using poison (DMG 3.5 p.297 "Poison use"), now in the engine, and who is spared it.
/// <see cref="Mishap"/> (OW_PoisonMishap) is what a poison item's script calls: when 0 (putting the poison on a weapon), a 5% chance the user poisons himself; when 1 (a natural 1 attacking with a poisoned weapon), a Reflex save DC 15
/// or he poisons himself. A creature with the int local <see cref="TrainedLocal"/> above 0, or one a row of fork_poison.2da with Use 1 fits (Feat, Class, Race as for its poison reduction), is never poisoned this way
/// (that is the training). Poisoned: the poison (poisons.2da row) as an extraordinary effect from the user on him, as a hit would have. Returns 1 when he was. Tabletop rules only; classic: always 0.
/// </summary>
public static class ForkPoisonUse
{
    public const string TrainedLocal = "OW_POISON_USE", UseColumn = "Use";
    public const int WhenApplying = 0, WhenFumbling = 1, DcFumble = 15, ChanceApplying = 5;

    /// <summary>Whether poison can't hurt its own user: the local, or a row of fork_poison with Use 1 whose feat, class and race the creature meets.</summary>
    public static bool Trained(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(TrainedLocal) > 0) return true;
        var t = w.Resources.TwoDA(ForkPoison.Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, UseColumn, 0) != 1) continue;
            int feat = t.GetInt(i, "Feat", -1), cls = t.GetInt(i, "Class", -1), race = t.GetInt(i, "Race", -1);
            if (feat < 0 && cls < 0 && race < 0) continue;
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (cls >= 0 && !c.Classes.Any(x => x.Class == cls && x.Level > 0)) continue;
            if (race >= 0 && c.Race != race) continue;
            return true;
        }
        return false;
    }

    public static bool Mishap(World w, Creature user, int poison, int when, Func<int, int>? random = null)
    {
        if (!Combat.ForkClassRules.Pnp(w) || poison < 0 || Trained(w, user)) return false;
        bool hurt = when == WhenFumbling
            ? CreatureRules.RollSave(w, user, NwRules.SaveReflex, DcFumble, NwRules.SaveTypeAll, null, random) == CreatureRules.SaveFailed
            : (random ?? (n => Random.Shared.Next(n) + 1))(100) <= ChanceApplying;
        if (!hurt) return false;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_POISON"], SubType = k.Extraordinary, Creator = user.Id, SpellId = -1 };
        e.Ints[0] = poison;
        w.System<EffectSystem>().Apply(e, k.Permanent, user, 0);
        return true;
    }

    /// <summary>PoisonMishap (push the user, the poison row, 0 applying or 1 fumbling; pops 1 when he poisoned himself).</summary>
    [NwnxFunc("OpenWinter", "PoisonMishap")]
    static void Call(NwnxCall n)
    {
        int when = n.PopInt(), poison = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } user && Mishap(n.World, user, poison, when) ? 1 : 0);
    }
}
