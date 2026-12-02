using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

public sealed partial class EffectSystem
{
    /// <summary>
    /// 接口 298: the type of an effect held still by a null field. It stays in the list (its time runs on, it can be
    /// removed and dispelled, a save keeps it) but no rule knows its type, so it does nothing.
    /// </summary>
    public const int Suppressed = 30000;
    /// <summary>An effect with this tag is never held still (the field's own effects).</summary>
    public const string NoSuppressTag = "OW_NO_SUPPRESS";

    /// <summary>
    /// Whether a null field can hold the effect still: a listed magical or supernatural effect a spell or ability made.
    /// What is left behind by something over and done (negative levels, petrification, disease, poison) stays, as do
    /// polymorphs and the effects that keep a summoned creature (the creature itself winks out instead).
    /// </summary>
    public bool CanSuppress(Effect e)
    {
        var k = K;
        if (e.SuppressedType != 0 || e.Hidden || e.Innate || e.Tag == NoSuppressTag) return false;
        // An always-on aura (fork_aura) has no spell of its own.
        if (e.SpellId < 0 && !e.Tag.StartsWith(ForkAuras.TagPrefix, StringComparison.Ordinal)) return false;
        if ((e.SubType & ~7) != k.Magical && (e.SubType & ~7) != k["SUBTYPE_SUPERNATURAL"]) return false;
        if (e.Type == k.SummonCreature || e.Type == k.HitPointChangeWhenDying || e.Type == k.Disappear
            || e.Type == k.DisappearAppear || e.Type == NwRules.EffectNegativeLevel || e.Type == NwRules.EffectPetrify
            || Is(k, e.Type, ["POLYMORPH", "DISEASE", "POISON", "TIMESTOP", "SWARM"])) return false;
        // The area of effect that is itself a null field.
        return !(e.Type == k.AreaOfEffect && _world.Get(e.AreaObject) is { } own && own.Locals.Ints.GetValueOrDefault(NullField.Local) > 0);
    }

    /// <summary>Holds an applied effect still, or lets it work again.</summary>
    public void SetSuppressed(Creature target, Effect e, bool suppressed)
    {
        if (suppressed == (e.SuppressedType != 0) || !target.Effects.Contains(e)) return;
        var k = K;
        if (suppressed)
        {
            var was = e.Copy(false);
            if (!e.Hidden) Notify("effect-removed", target, new { id = e.UniqueId, type = e.Type, linkId = e.LinkId, icon = IconOf(k, e) });
            e.SuppressedType = e.Type;
            e.Type = Suppressed;
            e.NextTick = 0;
            Unlock(k, was, target);
            if (was.Type == k.AreaOfEffect && _world.Get(e.AreaObject) is AreaOfEffect aoe)
            {
                e.AreaObject = GameObject.InvalidId;
                aoe.EffectId = 0;                       // the effect stays
                DestroyAreaOfEffect(aoe);
            }
            if (AffectsHitPoints(k, was)) CreatureRules.SyncHitPoints(_world, target);
        }
        else
        {
            e.Type = e.SuppressedType;
            e.SuppressedType = 0;
            _tracked.Add(target);
            // A script effect goes on with its intervals; it is not applied a second time.
            if (e.Type == k.RunScript)
            {
                if (e.Strings[3].Length > 0 && e.Floats[0] > 0) e.NextTick = _world.RuleTime + e.Floats[0];
            }
            else
            {
                // Visuals are shown for the time left.
                float whole = e.Duration;
                if (e.DurationType == k.Temporary) e.Duration = (float)Math.Max(0, e.ExpiresAt - _world.RuleTime);
                WhileApplying(e, () => OnApplied(e, target));
                e.Duration = whole;
            }
            if (!e.Hidden) Notify("effect-applied", target, Describe(k, e));
        }
        ForkSizeChange.Sync(_world, target);
        _world.MarkChanged(target);
    }
}
