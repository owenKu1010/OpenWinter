using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Player housing: a home of one's own to fill (<see cref="ForkHomes"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>HasHome (push the creature; pops 1 it has a home, 2 it has none).</summary>
    [NwnxFunc("OpenWinter", "HasHome")]
    static void HasHome(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkHomes.Owned(n.World, c) ? 1 : 2);

    /// <summary>ClaimHome (push the creature; pops 1 it now has a home, 2 it had one already).</summary>
    [NwnxFunc("OpenWinter", "ClaimHome")]
    static void ClaimHome(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkHomes.Claim(n.World, c) ? 1 : 2);

    /// <summary>
    /// EnterHome (push the creature; pops the status, then the home area): opens the creature's home, restores what was
    /// saved in it and puts it there; status 1 in its home, 2 when the module has no home area to copy.
    /// </summary>
    [NwnxFunc("OpenWinter", "EnterHome")]
    static void EnterHome(NwnxCall n)
    {
        var home = n.PopObject<Creature>() is { } c ? ForkHomes.Enter(n.World, c) : null;
        n.PushObject(home?.Id ?? GameObject.InvalidId);
        n.Push(home != null ? 1 : 2);
    }

    /// <summary>SaveHome (push the creature; pops 1 saved, 2 it is not standing in a home of its own).</summary>
    [NwnxFunc("OpenWinter", "SaveHome")]
    static void SaveHome(NwnxCall n)
    {
        if (n.PopObject<Creature>() is not { Area: { } home } c || !ForkHomes.Owns(n.World, c, home)) { n.Push(2); return; }
        ForkHomes.Save(n.World, c, home);
        n.Push(1);
    }

    /// <summary>LeaveHome (push the creature; pops 1 it left, 2 it was not in its home).</summary>
    [NwnxFunc("OpenWinter", "LeaveHome")]
    static void LeaveHome(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkHomes.Leave(n.World, c) ? 1 : 2);

    /// <summary>
    /// ForgetHome (push the creature; pops 1 its home record was deleted, 2 it was refused: somebody else is in the home).
    /// For an admin script clearing out a deleted character; nothing calls it by itself.
    /// </summary>
    [NwnxFunc("OpenWinter", "ForgetHome")]
    static void ForgetHome(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkHomes.Forget(n.World, c) ? 1 : 2);

    /// <summary>
    /// GiveFurniture (push the creature, then a piece of furniture: an item of its pack to set down where it stands, or
    /// a placeable to take back into its pack; pops 1 done, 2 not furniture or the module lacks the template it names).
    /// </summary>
    [NwnxFunc("OpenWinter", "GiveFurniture")]
    static void GiveFurniture(NwnxCall n)
    {
        var furniture = n.PopObject();
        n.Push(n.PopObject<Creature>() is { } c && ForkHomes.Furnish(n.World, c, furniture) ? 1 : 2);
    }
}
