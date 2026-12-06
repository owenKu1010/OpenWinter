using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>
    /// EyeRay (push the creature, the ray 0-9, the target; pops 1 fired, 2 the touch attack missed, 0 no such ray or
    /// target, -1 the eye is a spell stalk, -2 used this round, -3 three eyes already bear that way, -4 magic doesn't
    /// work there, -5 out of range, -6 can't act, -7 stalks are owed, -8 a script skipped it): Rules.ForkBeholder.Fire.
    /// </summary>
    [NwnxFunc("OpenWinter", "EyeRay")]
    static void EyeRay(NwnxCall n)
    {
        var target = n.PopObject<GameObject>();
        int ray = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkBeholder.Fire(n.World, c, ray, target) : 0);
    }

    /// <summary>EyeRayState (push the creature, the ray; pops 1 ready, else EyeRay's reason: 0, -1, -2 or -7).</summary>
    [NwnxFunc("OpenWinter", "EyeRayState")]
    static void EyeRayState(NwnxCall n)
    {
        int ray = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkBeholder.RayState(n.World, c, ray) : 0);
    }

    /// <summary>EyeArcUsed (push the creature, the arc 0 front, 1 left, 2 back, 3 right, 4 above, 5 below; pops how many eyes bore on it this round).</summary>
    [NwnxFunc("OpenWinter", "EyeArcUsed")]
    static void EyeArcUsed(NwnxCall n)
    {
        int arc = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && arc is >= 0 and < 6 ? ForkBeholder.ArcUsed(n.World, c, arc) : 0);
    }

    /// <summary>Stalk (push the creature, the ray 0-9, 1 to make its eye a spell stalk or 0 to give the ray back; pops 1, or 2 for no such eye).</summary>
    [NwnxFunc("OpenWinter", "Stalk")]
    static void Stalk(NwnxCall n)
    {
        bool on = n.PopInt() != 0;
        int ray = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkBeholder.SetStalk(c, ray, on) ? 1 : 2);
    }

    /// <summary>IsStalk (push the creature, the ray; pops 1 when that eye is a spell stalk, else 2).</summary>
    [NwnxFunc("OpenWinter", "IsStalk")]
    static void IsStalk(NwnxCall n)
    {
        int ray = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkBeholder.IsStalk(c, ray) ? 1 : 2);
    }

    /// <summary>StalkCount (push the creature; pops how many of its eyes are spell stalks).</summary>
    [NwnxFunc("OpenWinter", "StalkCount")]
    static void StalkCount(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkBeholder.StalkCount(c) : 0);

    /// <summary>StalksOwed (push the creature; pops how many eyes it has yet to give up for the spell levels it casts).</summary>
    [NwnxFunc("OpenWinter", "StalksOwed")]
    static void StalksOwed(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkBeholder.StalksOwed(n.World, c) : 0);

    /// <summary>StalkSang (push the creature; pops 1 when it sang a spell this round and can't bite or speak, else 2).</summary>
    [NwnxFunc("OpenWinter", "StalkSang")]
    static void StalkSang(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkBeholder.Sang(n.World, c) ? 1 : 2);

    /// <summary>
    /// CentralEye (push the creature, 1 open, 0 shut, -1 the other way; pops 1 done, 0 its race has no such eye, -1 the
    /// eye was given up, -2 already changed this round, -6 can't act): Rules.ForkBeholder.CentralEye.
    /// </summary>
    [NwnxFunc("OpenWinter", "CentralEye")]
    static void CentralEye(NwnxCall n)
    {
        int open = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkBeholder.CentralEye(n.World, c, open) : 0);
    }

    /// <summary>EyeOpen (push the creature; pops 1 when its antimagic cone is on, else 2).</summary>
    [NwnxFunc("OpenWinter", "EyeOpen")]
    static void EyeOpen(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkBeholder.EyeOpen(c) ? 1 : 2);

    /// <summary>NullCone (push the object, the kind (0 none, 1 magic, 2 psionics, 3 both), the length in feet): Rules.NullField.SetCone.</summary>
    [NwnxFunc("OpenWinter", "NullCone")]
    static void NullCone(NwnxCall n)
    {
        float feet = n.PopFloat();
        int kind = n.PopInt();
        if (n.PopObject<GameObject>() is { } source) NullField.SetCone(n.World, source, kind, feet);
    }

    /// <summary>HandStrength (push the creature; pops the Strength of its arcane hands, 0 without them).</summary>
    [NwnxFunc("OpenWinter", "HandStrength")]
    static void HandStrength(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkBeholder.HandStrength(n.World, c) : 0);

    /// <summary>HandsMayUse (push the creature, the item; pops 1 when its arcane hands can hold and use the item, else 2).</summary>
    [NwnxFunc("OpenWinter", "HandsMayUse")]
    static void HandsMayUse(NwnxCall n)
    {
        var item = n.PopObject<Item>();
        n.Push(n.PopObject<Creature>() is { } c && item != null && ForkBeholder.HandsMayUse(n.World, c, item) ? 1 : 2);
    }

    /// <summary>AbsorbSpell (push the creature; pops the hit points healed, -1 when it isn't glowing, -2 without a full-round action): Rules.ForkAbsorbSR.Absorb.</summary>
    [NwnxFunc("OpenWinter", "AbsorbSpell")]
    static void AbsorbSpell(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkAbsorbSR.Absorb(n.World, c) : ForkAbsorbSR.NotGlowing);

    /// <summary>ComponentCost (push the spell, the class or -1, 1 for the XP or 0 for the gold; pops what a caster of that class pays).</summary>
    [NwnxFunc("OpenWinter", "ComponentCost")]
    static void ComponentCost(NwnxCall n)
    {
        bool xp = n.PopInt() != 0;
        int cls = n.PopInt(), spell = n.PopInt();
        var cost = ForkPreCast.Cost(n.World, spell, cls);
        n.Push(xp ? cost.Xp : cost.Gold);
    }
}
