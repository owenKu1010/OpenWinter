using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 597 item 10 (Psionic Resonance, the group of minds joined under a leader; tabletop rules only): <see cref="Join"/> and <see cref="Leave"/> make the
/// group, a member may leave when it likes, the whole group moves at 10 feet a round while it lasts (a speed decrease on each member, tag
/// <see cref="SpeedTag"/>), experience a member of it would get is shared evenly among all of them (<see cref="Split"/>, called by
/// <c>CreatureRules.GiveXP</c>), and the leader may give ability damage one member has to another (<see cref="Assign"/>). The group is kept in
/// creature integers and objects (saved with them): the leader's <see cref="MembersLocal"/> (ids separated by ';'), a member's <see cref="LeaderLocal"/>.
/// </summary>
public static class ForkResonance
{
    public const string MembersLocal = "OW_RES_MEMBERS", LeaderLocal = "OW_RES_LEADER", SpeedTag = "RESONANCE_SPEED";
    public const int GroupFeet = 10;

    public static Creature? LeaderOf(World w, Creature c)
    {
        if (c.Locals.Strings.GetValueOrDefault(MembersLocal) is { Length: > 0 }) return c;
        return c.Locals.Objects.TryGetValue(LeaderLocal, out uint id) && w.Get(id) is Creature l && !l.IsDestroyed ? l : null;
    }

    /// <summary>The members, the leader first; just the creature when it is in no group.</summary>
    public static List<Creature> Group(World w, Creature c)
    {
        var leader = LeaderOf(w, c);
        if (leader == null) return [c];
        var list = new List<Creature> { leader };
        foreach (var s in (leader.Locals.Strings.GetValueOrDefault(MembersLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            if (uint.TryParse(s, out uint id) && w.Get(id) is Creature m && !m.IsDestroyed && m != leader) list.Add(m);
        return list;
    }

    static void SetMembers(Creature leader, IEnumerable<Creature> members)
    {
        string text = string.Join(';', members.Select(m => m.Id));
        if (text.Length == 0) leader.Locals.Strings.Remove(MembersLocal); else leader.Locals.Strings[MembersLocal] = text;
        leader.Locals.Touch(MembersLocal);
    }

    /// <summary>The member joins the leader's group. False under the classic rules, when either is in another group, or when they are the same.</summary>
    public static bool Join(World w, Creature leader, Creature member)
    {
        if (!ForkRaceGaps.Tabletop(w) || leader == member || LeaderOf(w, member) != null) return false;
        if (LeaderOf(w, leader) is { } other && other != leader) return false;
        var members = Group(w, leader).Skip(1).Append(member).ToList();
        SetMembers(leader, members);
        member.Locals.Objects[LeaderLocal] = leader.Id; member.Locals.Touch(LeaderLocal);
        Slow(w, leader); Slow(w, member);
        return true;
    }

    /// <summary>A member leaves of its own will; the leader leaving ends the group.</summary>
    public static bool Leave(World w, Creature c)
    {
        var leader = LeaderOf(w, c);
        if (leader == null) return false;
        if (leader == c) { Disband(w, c); return true; }
        SetMembers(leader, Group(w, leader).Skip(1).Where(m => m != c));
        c.Locals.Objects.Remove(LeaderLocal); c.Locals.Touch(LeaderLocal);
        Unslow(w, c);
        if (Group(w, leader).Count == 1) { Unslow(w, leader); SetMembers(leader, []); }
        return true;
    }

    public static void Disband(World w, Creature leader)
    {
        foreach (var m in Group(w, leader))
        {
            m.Locals.Objects.Remove(LeaderLocal); m.Locals.Touch(LeaderLocal);
            Unslow(w, m);
        }
        SetMembers(leader, []);
    }

    static void Slow(World w, Creature c)
    {
        Unslow(w, c);
        var k = EffectConstants.Of(w);
        int speed = Math.Max(1, CreatureRules.LandSpeedFeet(w, c));
        if (speed <= GroupFeet) return;
        var e = new Effect { Type = k["EFFECT_TYPE_MOVEMENT_SPEED_DECREASE"], SubType = k.Extraordinary, Creator = c.Id, SpellId = -1, Tag = SpeedTag, IgnoreImmunity = true };
        e.Ints[0] = 100 - GroupFeet * 100 / speed;
        w.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
    }

    static void Unslow(World w, Creature c)
    {
        var sys = w.System<EffectSystem>();
        foreach (var e in c.Effects.Where(e => e.Tag == SpeedTag).ToList()) sys.RemoveOnly(c, e);
    }

    /// <summary>Experience given to a member goes in equal shares to every member (rounded down); true when it was shared.</summary>
    public static bool Split(World w, Creature c, int amount)
    {
        if (!ForkRaceGaps.Tabletop(w) || LeaderOf(w, c) == null) return false;
        var group = Group(w, c);
        if (group.Count < 2) return false;
        int share = amount / group.Count;
        foreach (var m in group) CreatureRules.AddXP(w, m, share);
        return true;
    }

    /// <summary>The leader moves up to <paramref name="points"/> of one ability's damage from one member to another (any two in the group, itself included); how many moved.</summary>
    public static int Assign(World w, Creature leader, Creature from, Creature to, int ability, int points)
    {
        if (LeaderOf(w, leader) != leader || LeaderOf(w, from) != leader || LeaderOf(w, to) != leader || from == to || points <= 0) return 0;
        var k = EffectConstants.Of(w);
        var sys = w.System<EffectSystem>();
        int moved = 0;
        foreach (var e in from.Effects.Where(e => e.Type == k["EFFECT_TYPE_ABILITY_DECREASE"] && e.Ints[0] == ability).ToList())
        {
            if (moved >= points) break;
            int take = Math.Min(e.Ints[1], points - moved);
            if (take <= 0) continue;
            sys.RemoveOnly(from, e);
            if (e.Ints[1] > take) { var rest = e.Copy(false); rest.Ints[1] = e.Ints[1] - take; sys.Apply(rest, k.Permanent, from, 0); }
            var given = e.Copy(false); given.Ints[1] = take; given.Creator = leader.Id;
            sys.Apply(given, k.Permanent, to, 0);
            moved += take;
        }
        return moved;
    }
}
