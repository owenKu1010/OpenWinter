using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>The journey through the Astral Plane (request 597 item 13, <see cref="ForkAstralJourney"/>; tabletop rules).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// AstralBegin (push the leader, the flags, the Knowledge (Planes) modifier; pops 1 begun, -2 it is on a journey already, -3 classic
    /// rules, -4 a bad argument). Flag 1: the membrane (no hand-holding, speed 40, a check each 12 hours).
    /// </summary>
    [NwnxFunc("OpenWinter", "AstralBegin")]
    static void AstralBegin(NwnxCall n)
    {
        int modifier = n.PopInt(), flags = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } leader ? ForkAstralJourney.Of(n.World).Begin(leader, flags, modifier) : ForkAstralJourney.BadArgument);
    }

    /// <summary>SilverCordHit (push the attacker or OBJECT_INVALID, the traveller, the damage; pops -1 no cord, 0 hardness took it, 1 damaged, 2 returned to the body, 3 severed).</summary>
    [NwnxFunc("OpenWinter", "SilverCordHit")]
    static void SilverCordHit(NwnxCall n)
    {
        int damage = n.PopInt();
        var traveler = n.PopObject<Creature>();
        var attacker = n.PopObject<Creature>();
        n.Push(traveler != null ? ForkSilverCord.Hit(n.World, attacker, traveler, damage) : ForkSilverCord.NoCord);
    }

    /// <summary>PolymorphAs (push the creature, the blueprint, the most hit dice, the seconds; pops 0 done, 1 classic, 2 no such creature, 3 too many hit dice, 4 not allowed).</summary>
    [NwnxFunc("OpenWinter", "PolymorphAs")]
    static void PolymorphAs(NwnxCall n)
    {
        float seconds = n.PopFloat();
        int maxHd = n.PopInt();
        string resref = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkPolymorphAs.Take(n.World, c, resref, maxHd, seconds) : ForkPolymorphAs.NoSuchForm);
    }

    /// <summary>EffectMuteSounds (pops the effect that takes away its bearer's footsteps and voice).</summary>
    [NwnxFunc("OpenWinter", "EffectMuteSounds")]
    static void EffectMuteSounds(NwnxCall n)
    {
        n.Push(new NwnxValue(NwnxType.Effect, ForkMuteSounds.Make(n.World)));
        n.Push(1);
    }

    /// <summary>AstralEnd (push the leader, the result text; pops 1 ended, 0 it had no journey).</summary>
    [NwnxFunc("OpenWinter", "AstralEnd")]
    static void AstralEnd(NwnxCall n)
    {
        string result = n.PopString();
        n.Push(n.PopObject<Creature>() is { } leader && ForkAstralJourney.Of(n.World).End(leader, result.Length > 0 ? result : "ended") ? 1 : 0);
    }

    /// <summary>AstralProgress (push the leader; pops the checks passed in the last 12 days, -1 when it is on no journey).</summary>
    [NwnxFunc("OpenWinter", "AstralProgress")]
    static void AstralProgress(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } leader ? ForkAstralJourney.Of(n.World).Progress(leader) : -1);

    /// <summary>AstralMemberCount (push the leader; pops how many are on its journey, itself included, 0 none).</summary>
    [NwnxFunc("OpenWinter", "AstralMemberCount")]
    static void AstralMemberCount(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } leader ? ForkAstralJourney.Of(n.World).Members(leader).Count : 0);

    /// <summary>AstralMember (push the leader, the index from 0, the leader first; pops the creature or an invalid object).</summary>
    [NwnxFunc("OpenWinter", "AstralMember")]
    static void AstralMember(NwnxCall n)
    {
        int index = n.PopInt();
        var members = n.PopObject<Creature>() is { } leader ? ForkAstralJourney.Of(n.World).Members(leader) : [];
        n.PushObject(index >= 0 && index < members.Count ? members[index].Id : GameObject.InvalidId);
    }
}
