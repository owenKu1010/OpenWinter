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
}
