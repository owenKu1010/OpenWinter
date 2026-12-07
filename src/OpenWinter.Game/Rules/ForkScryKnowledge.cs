using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 655: how well a creature knows another it scries on, and what that does to the target's Will save (PHB p.274
/// Scrying: no knowledge +10, secondhand +5, firsthand +0, familiar -5; a likeness -2, a possession -4, a body part -10).
/// Unless a script says otherwise (<see cref="Set"/>), a party member is familiar, a creature on the character's list of
/// known creatures is known firsthand, anyone else is not known. Classic rules: no modifier. Other spells that ask how
/// well a place or creature is known (642 item 5) use <see cref="Level"/>.
/// </summary>
public static class ForkScryKnowledge
{
    public const int None = 0, Secondhand = 1, Firsthand = 2, Familiar = 3;
    public const int NoConnection = 0, Likeness = 1, Possession = 2, BodyPart = 3;
    public const string LocalPrefix = "OW_SCRYKNOW_";

    static string Key(World w, Creature target) => LocalPrefix + target.Tag + "/" + ForkKnownCreatures.NameOf(w, target);

    public static int Level(World w, Creature viewer, Creature target)
    {
        if (viewer == target) return Familiar;
        if (viewer.Locals.Ints.GetValueOrDefault(Key(w, target)) is > 0 and var set) return Math.Min(set - 1, Familiar);
        if (Society.PartyService.Of(w).PartyOf(viewer).Contains(target)) return Familiar;
        return ForkKnownCreatures.List(viewer).Any(k => ForkKnownCreatures.Find(w, k) == target) ? Firsthand : None;
    }

    /// <summary>Sets what the viewer knows of the target (None to Familiar); -1 goes back to what the engine works out.</summary>
    public static void Set(World w, Creature viewer, Creature target, int level)
    {
        string key = Key(w, target);
        if (level < 0) viewer.Locals.Ints.Remove(key);
        else viewer.Locals.Ints[key] = Math.Min(level, Familiar) + 1;
        viewer.Locals.Touch(key);
    }

    /// <summary>What is added to the target's Will save against the viewer's scrying.</summary>
    public static int SaveModifier(World w, Creature viewer, Creature target, int connection)
    {
        if (w.ClassicRules || viewer == target) return 0;
        int knows = Level(w, viewer, target) switch { None => 10, Secondhand => 5, Firsthand => 0, _ => -5 };
        return knows + connection switch { Likeness => -2, Possession => -4, BodyPart => -10, _ => 0 };
    }

    /// <summary>ScryKnowledge (push the viewer, the target, a level to set or -2 to only ask, the connection; pops the level, the save modifier, then 1; 2 for no creature).</summary>
    [NwnxFunc("OpenWinter", "ScryKnowledge")]
    static void Call(NwnxCall n)
    {
        int connection = n.PopInt(), set = n.PopInt();
        var target = n.PopObject<Creature>();
        var viewer = n.PopObject<Creature>();
        if (viewer == null || target == null) { n.Push(2); return; }
        if (set >= -1) Set(n.World, viewer, target, set);
        n.Push(SaveModifier(n.World, viewer, target, connection));
        n.Push(Level(n.World, viewer, target));
        n.Push(1);
    }
}
