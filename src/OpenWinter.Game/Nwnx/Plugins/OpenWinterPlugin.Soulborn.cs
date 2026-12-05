using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>The soulborn cleric's channel, soul touch weapon and share (request 428, fork_inc_act.2da).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Soulborn (push creature, feat, kind 0 channel / 1 touch / 2 share, spell; pops "Result:Amount": Result the <see cref="ForkSoulborn.Result"/> number, 0 done; Amount the essentia gained, the rounds, or the slot's level; share also takes the spell of the slot given up and the friends within 30 feet).</summary>
    [NwnxFunc("OpenWinter", "Soulborn")]
    static void Soulborn(NwnxCall n)
    {
        int spell = n.PopInt(), kind = n.PopInt(), feat = n.PopInt();
        var c = n.PopObject<Creature>();
        if (c == null) { n.Push("1:0"); return; }
        var w = n.World;
        var (r, amount) = kind switch
        {
            0 => ForkSoulborn.Channel(w, c, feat),
            1 => ForkSoulborn.Touch(w, c, feat),
            _ => ForkSoulborn.Share(w, c, feat, spell, c.Area?.Objects.OfType<Creature>().Where(o => o != c && !o.IsDead
                && w.Factions.IsFriendOf(c, o) && (o.Position - c.Position).Length() <= 9.144f) ?? []),
        };
        n.Push($"{(int)r}:{amount}");
    }

    /// <summary>Shapechange (push creature, appearance row, creature resref ("" for the row), most hit dice (0 = any), seconds (0 = until it ends), plants only; pops 0 done, 1 classic, 2 no such form, 3 too many hit dice, 4 not a plant form, 5 in a fork_form form, 6 already in it). Request 455.</summary>
    [NwnxFunc("OpenWinter", "Shapechange")]
    static void Shapechange(NwnxCall n)
    {
        bool plants = n.PopInt() != 0;
        double seconds = n.PopFloat();
        int maxHd = n.PopInt();
        string resref = n.PopString();
        int appearance = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? 2 : (int)ForkShapechange.Take(n.World, c, appearance, resref, maxHd, seconds, plants));
    }

    /// <summary>ShapechangeEnd (push creature; pops 1 when it had taken another's looks and has its own again, else 0).</summary>
    [NwnxFunc("OpenWinter", "ShapechangeEnd")]
    static void ShapechangeEnd(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkShapechange.End(n.World, c) ? 1 : 0);

    /// <summary>ShapechangePlants (pops how many forms fork_plantforms gives; push an index first for ShapechangePlant).</summary>
    [NwnxFunc("OpenWinter", "ShapechangePlants")]
    static void ShapechangePlants(NwnxCall n) => n.Push(ForkShapechange.PlantForms(n.World).Count);

    /// <summary>ShapechangePlant (push index; pops "Appearance:MaxHD:Name", empty past the last).</summary>
    [NwnxFunc("OpenWinter", "ShapechangePlant")]
    static void ShapechangePlant(NwnxCall n)
    {
        int i = n.PopInt();
        var l = ForkShapechange.PlantForms(n.World);
        n.Push(i >= 0 && i < l.Count ? $"{l[i].Appearance}:{l[i].MaxHd}:{l[i].Name}" : "");
    }

    /// <summary>Madness (push the reader, the save DC (0 = 19), the source object; pops 1 when the reader is now cursed, 0 when the save held, it was already cursed or the rules are classic). The book golem's scrolls, request 438.</summary>
    [NwnxFunc("OpenWinter", "Madness")]
    static void Madness(NwnxCall n)
    {
        var source = n.PopObject<GameObject>();
        int dc = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkMadness.Read(n.World, c, dc > 0 ? dc : ForkMadness.Dc, source) ? 1 : 0);
    }

    /// <summary>MadnessCure (push creature; pops 1 when a curse of madness was lifted).</summary>
    [NwnxFunc("OpenWinter", "MadnessCure")]
    static void MadnessCure(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkMadness.Cure(n.World, c) ? 1 : 0);
}
