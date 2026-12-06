using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>TurnLevel (push the creature; pops the turning level fork_turnlevel.2da gives it, 0 without a row): Combat.ForkTurning.TableLevel.</summary>
    [NwnxFunc("OpenWinter", "TurnLevel")]
    static void TurnLevel(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkTurning.TableLevel(n.World, c) : 0);

    /// <summary>LinkedCrystal (push the master; pops its psicrystal while it is linked, or OBJECT_INVALID): Rules.ForkPsicrystal.Linked (request 548).</summary>
    [NwnxFunc("OpenWinter", "LinkedCrystal")]
    static void LinkedCrystal(NwnxCall n) => n.PushObject(n.PopObject<Creature>() is { } m && ForkPsicrystal.Linked(n.World, m) is { } c ? c.Id : GameObject.InvalidId);

    /// <summary>JumpToCrystal (push the master; pops 1 it went to its linked psicrystal, 0 it has none linked): Rules.ForkPsicrystal.JumpToLinked (request 548).</summary>
    [NwnxFunc("OpenWinter", "JumpToCrystal")]
    static void JumpToCrystal(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } m ? ForkPsicrystal.JumpToLinked(n.World, m) : 0);

    /// <summary>RebirthBind (push the creature, the anchor's tag, the dice of days; pops 1 bound, 2 bound but the book rules are off, 3 not for a player's character or no creature): Rules.ForkRebirth.Bind.</summary>
    [NwnxFunc("OpenWinter", "RebirthBind")]
    static void RebirthBind(NwnxCall n)
    {
        string dice = n.PopString(), tag = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkRebirth.Bind(n.World, c, tag, dice) : ForkRebirth.Refused);
    }

    /// <summary>RevenantBind (push the creature, the dice of days, the level check's DC, the home's tag; pops 1 bound, 2 bound but the book rules are off, 3 not for a player's character or no creature): Rules.ForkRebirth.BindFree (request 533c).</summary>
    [NwnxFunc("OpenWinter", "RevenantBind")]
    static void RevenantBind(NwnxCall n)
    {
        string home = n.PopString();
        int dc = n.PopInt();
        string days = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkRebirth.BindFree(n.World, c, days, dc, home) : ForkRebirth.Refused);
    }

    /// <summary>RebirthHours (push the corpse; pops the hours until it rises, 0 when it isn't waiting): Rules.ForkRebirth.Hours.</summary>
    [NwnxFunc("OpenWinter", "RebirthHours")]
    static void RebirthHours(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkRebirth.Hours(n.World, c) : 0);

    /// <summary>RebirthCancel (push the corpse; pops 1 when it was waiting and no longer is, 0 when it wasn't): Rules.ForkRebirth.Cancel.</summary>
    [NwnxFunc("OpenWinter", "RebirthCancel")]
    static void RebirthCancel(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkRebirth.Cancel(n.World, c) ? 1 : 0);

    /// <summary>Project (push the creature, the seconds, the plane layer; pops the spirit or OBJECT_INVALID): Players.ForkProjection.Start.</summary>
    [NwnxFunc("OpenWinter", "Project")]
    static void Project(NwnxCall n)
    {
        int layer = n.PopInt();
        float seconds = n.PopFloat();
        var body = n.PopObject<Creature>();
        n.PushObject(body != null ? n.World.System<ForkProjection>().Start(body, seconds, layer)?.Id ?? GameObject.InvalidId : GameObject.InvalidId);
    }

    /// <summary>Unproject (push the body or its spirit; pops 1 when a projection ended, 2 when there was none): Players.ForkProjection.End.</summary>
    [NwnxFunc("OpenWinter", "Unproject")]
    static void Unproject(NwnxCall n)
    {
        var p = n.World.System<ForkProjection>();
        var o = n.PopObject<Creature>();
        var body = o == null ? null : p.BodyOf(o) ?? o;
        n.Push(body != null && p.End(body) ? 1 : 2);
    }

    /// <summary>ProjectionSpirit (push the body; pops the spirit it has out or OBJECT_INVALID).</summary>
    [NwnxFunc("OpenWinter", "ProjectionSpirit")]
    static void ProjectionSpirit(NwnxCall n) => n.PushObject(n.PopObject<Creature>() is { } b ? n.World.System<ForkProjection>().SpiritOf(b)?.Id ?? GameObject.InvalidId : GameObject.InvalidId);

    /// <summary>ProjectionBody (push the spirit; pops the body it belongs to or OBJECT_INVALID).</summary>
    [NwnxFunc("OpenWinter", "ProjectionBody")]
    static void ProjectionBody(NwnxCall n) => n.PushObject(n.PopObject<Creature>() is { } s ? n.World.System<ForkProjection>().BodyOf(s)?.Id ?? GameObject.InvalidId : GameObject.InvalidId);
}
