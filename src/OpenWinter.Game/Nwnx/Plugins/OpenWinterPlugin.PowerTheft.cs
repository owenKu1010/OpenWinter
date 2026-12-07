using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Stolen feats and powers, metaconcert and the personality parasite (requests 239, 244, 245).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>FeatOfKind (push creature, kinds, index; pops the index-th feat it has of the fork_featkind.2da kinds, -1 past the last).</summary>
    [NwnxFunc("OpenWinter", "FeatOfKind")]
    static void FeatOfKind(NwnxCall n)
    {
        int index = n.PopInt();
        string kinds = n.PopString();
        var c = n.PopObject<Creature>();
        var feats = c == null ? new List<int>() : ForkPowerTheft.FeatsOfKind(n.World, c, kinds);
        n.Push(index >= 0 && index < feats.Count ? feats[index] : -1);
    }

    /// <summary>PowerKnown (push creature, index; pops the index-th power it learnt, lowest levels first, -1 past the last).</summary>
    [NwnxFunc("OpenWinter", "PowerKnown")]
    static void PowerKnown(NwnxCall n)
    {
        int index = n.PopInt();
        var c = n.PopObject<Creature>();
        var known = c == null ? new List<(int Class, int Spell, int Level)>() : ForkPowerTheft.Known(n.World, c);
        n.Push(index >= 0 && index < known.Count ? known[index].Spell : -1);
    }

    /// <summary>FeatCount (push creature, feat; pops how many times it took the feat, 0 without it).</summary>
    [NwnxFunc("OpenWinter", "FeatCount")]
    static void FeatCount(NwnxCall n)
    {
        int feat = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? 0 : CreatureRules.FeatCount(n.World, c, feat));
    }

    /// <summary>PowerLevelOf (push creature, power; pops the level it learnt the power at, -1 when it didn't).</summary>
    [NwnxFunc("OpenWinter", "PowerLevelOf")]
    static void PowerLevelOf(NwnxCall n)
    {
        int spell = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? -1 : ForkPowerTheft.LevelOf(n.World, c, spell));
    }

    /// <summary>PowerForget (push creature, level, count; pops how many learnt powers it lost for good).</summary>
    [NwnxFunc("OpenWinter", "PowerForget")]
    static void PowerForget(NwnxCall n)
    {
        int count = n.PopInt(), level = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? 0 : ForkPowerTheft.Forget(n.World, c, level, count).Count);
    }

    /// <summary>
    /// MetaconcertJoin (push conductor, member, points, seconds; pops 1 joined, 2 classic rules, 3 not psionic or dead,
    /// 4 more than 20 feet away, 5 ten members already, 6 too few points, 7 in another concert, -1 not a creature).
    /// </summary>
    [NwnxFunc("OpenWinter", "MetaconcertJoin")]
    static void MetaconcertJoin(NwnxCall n)
    {
        float seconds = n.PopFloat();
        int points = n.PopInt();
        var member = n.PopObject<Creature>();
        var conductor = n.PopObject<Creature>();
        n.Push(member == null || conductor == null ? ForkMetaconcert.NotCreature : ForkMetaconcert.Join(n.World, conductor, member, points, seconds));
    }

    /// <summary>MetaconcertLeave (push creature; pops 1 when it left its concert - a conductor ends it - 0 when it was in none).</summary>
    [NwnxFunc("OpenWinter", "MetaconcertLeave")]
    static void MetaconcertLeave(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c && ForkMetaconcert.Leave(n.World, c) ? 1 : 0);

    /// <summary>MetaconcertPool (push creature, what; pops of the concert it is in: 0 the points in the pool, 1 the members, 2 whether it conducts).</summary>
    [NwnxFunc("OpenWinter", "MetaconcertPool")]
    static void MetaconcertPool(NwnxCall n)
    {
        int what = n.PopInt();
        var c = n.PopObject<Creature>();
        var conductor = c == null ? null : ForkMetaconcert.ConductorOf(n.World, c);
        n.Push(conductor == null ? 0 : what switch
        {
            1 => ForkMetaconcert.Count(conductor),
            2 => conductor == c ? 1 : 0,
            _ => ForkMetaconcert.Pool(n.World, conductor),
        });
    }

    /// <summary>MetaconcertMember (push creature, index; pops the nth member of the concert it is in, 0 its conductor, or OBJECT_INVALID). 接口 244 追加五.</summary>
    [NwnxFunc("OpenWinter", "MetaconcertMember")]
    static void MetaconcertMember(NwnxCall n)
    {
        int index = n.PopInt();
        var m = n.PopObject<Creature>() is { } c ? ForkMetaconcert.MemberAt(n.World, c, index) : null;
        n.PushObject(m?.Id ?? GameObject.InvalidId);
    }

    /// <summary>MetaconcertSpendXp (push creature, the experience cost; pops what was spent, split among the members of its concert, or -1 when one could not pay without losing a level, 0 when it is in no concert of two or more). 接口 244 追加五.</summary>
    [NwnxFunc("OpenWinter", "MetaconcertSpendXp")]
    static void MetaconcertSpendXp(NwnxCall n)
    {
        int xp = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkMetaconcert.SpendXp(n.World, c, xp) : 0);
    }

    /// <summary>ParasiteAct (push creature; pops the power its personality parasite manifested now, -1 for none).</summary>
    [NwnxFunc("OpenWinter", "ParasiteAct")]
    static void ParasiteAct(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c ? ForkParasite.Act(n.World, c) : -1);
}
