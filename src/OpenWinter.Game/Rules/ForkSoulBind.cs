using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 205: Soul Bind (PHB 3.5 p.281). Both rule sets. A corpse with the local int OW_SOUL_BOUND 1 and the local
/// object OW_SOUL_GEM (an item) can't be brought back while its soul is held: every resurrection effect fails (spell
/// scripts, PRC raise scripts and the module's respawn script all raise through EffectResurrection) and the death
/// panel's Respawn button refuses. The soul goes free when the gem is gone, or when the gem was bound through
/// OW_SoulBind and the hidden magical effect it put on the gem is dispelled or removed; the corpse's two locals are
/// then cleared (it stays dead). A DM can still raise it.
/// </summary>
public static class ForkSoulBind
{
    public const string LocalBound = "OW_SOUL_BOUND", LocalGem = "OW_SOUL_GEM";
    /// <summary>On the gem: 1 when it was bound through OW_SoulBind (the soul then needs its effect to stay held).</summary>
    public const string LocalWard = "OW_SOUL_WARD";
    /// <summary>The fourth string of the effect on the gem, followed by the corpse's object id.</summary>
    public const string Mark = "OW_SOUL_BIND|";
    public const string Refusal = "这个灵魂被困住了。";

    /// <summary>Request 564 item 14: on a creature whose soul is destroyed (an astral seed's crystal broken): nothing but a DM brings it back.</summary>
    public const string LocalDestroyed = "OW_SOUL_DESTROYED";
    public const string Gone = "这个灵魂已经毁灭了。";

    /// <summary>Whether the creature's soul is held in a gem now (clearing the locals when it has gone free) or destroyed.</summary>
    public static bool IsBound(World w, GameObject corpse)
    {
        if (corpse.Locals.Ints.GetValueOrDefault(LocalDestroyed) == 1 || corpse.Locals.Ints.GetValueOrDefault(ForkElemBound.KeptLocal) == 1) return true;
        if (corpse.Locals.Ints.GetValueOrDefault(LocalBound) != 1) return false;
        if (Held(w, corpse)) return true;
        Release(corpse);
        return false;
    }

    /// <summary>The creature has been raised: the mark of a destroyed soul comes off.</summary>
    public static void Restore(GameObject creature)
    {
        if (creature.Locals.Ints.Remove(LocalDestroyed)) creature.Locals.Touch(LocalDestroyed);
    }

    static bool Held(World w, GameObject corpse)
    {
        if (!corpse.Locals.Objects.TryGetValue(LocalGem, out var id) || w.Get(id) is not Item { IsDestroyed: false } gem) return false;
        if (gem.Locals.Ints.GetValueOrDefault(LocalWard) != 1) return true;
        string mark = Mark + corpse.Id;
        return gem.Effects.Any(e => e.Strings.Length > 3 && e.Strings[3] == mark);
    }

    static void Release(GameObject corpse)
    {
        corpse.Locals.Ints.Remove(LocalBound);
        corpse.Locals.Objects.Remove(LocalGem);
        corpse.Locals.Touch(LocalBound);
        corpse.Locals.Touch(LocalGem);
    }

    /// <summary>
    /// Holds the corpse's soul in the gem: sets the corpse's locals and puts on the gem a permanent magical effect that
    /// shows nothing (its caster level and spell from <paramref name="carrier"/>, the effect the script made), which
    /// dispelling or removing frees the soul.
    /// </summary>
    public static bool Bind(World w, GameObject corpse, Item gem, Effect carrier)
    {
        if (corpse.IsDestroyed || gem.IsDestroyed) return false;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical, CasterLevel = carrier.CasterLevel, SpellId = carrier.SpellId, Creator = carrier.Creator };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = Mark + corpse.Id;
        gem.Locals.Ints[LocalWard] = 1;
        gem.Locals.Touch(LocalWard);
        w.System<EffectSystem>().Apply(e, k.Permanent, gem, 0);
        corpse.Locals.Ints[LocalBound] = 1;
        corpse.Locals.Objects[LocalGem] = gem.Id;
        corpse.Locals.Touch(LocalBound);
        corpse.Locals.Touch(LocalGem);
        return true;
    }

    /// <summary>Tells whoever tried to raise the corpse that its soul is held.</summary>
    public static void Refuse(World w, GameObject corpse, uint by)
    {
        string why = corpse.Locals.Ints.GetValueOrDefault(LocalDestroyed) == 1 ? Gone : Refusal;
        if (w.Get(by) is Creature { IsPC: true } caster) w.Output?.SendMessage(caster, why);
        if (corpse is Creature { IsPC: true } pc && pc.Id != by) w.Output?.SendMessage(pc, why);
    }

    /// <summary>SoulBind (push the corpse, the gem, an effect for its caster level and spell; pops OW_YES, then 1 bound or 0).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "SoulBind")]
    static void BindCall(Nwnx.NwnxCall n)
    {
        var carrier = n.PopEffect() ?? new Effect();
        var gem = n.PopObject<Item>();
        var corpse = n.PopObject();
        n.Push(corpse != null && gem != null && Bind(n.World, corpse, gem, carrier) ? 1 : 0);
        n.Push(1);
    }

    /// <summary>SoulBound (push the corpse; pops OW_YES, then 1 held or 0).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "SoulBound")]
    static void BoundCall(Nwnx.NwnxCall n)
    {
        var corpse = n.PopObject();
        n.Push(corpse != null && IsBound(n.World, corpse) ? 1 : 0);
        n.Push(1);
    }
}
