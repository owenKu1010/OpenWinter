using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 597 item 20 (psionic and arcane telekinesis: a thing moved by power, not walked): <see cref="Move"/> shifts a creature, a loose item or an unfixed placeable along a line
/// by up to the given distance, as far as the ground lets it go. A creature goes step by step as a pushed creature does (stops at a wall, a closed door, a drop it cannot step down);
/// an object is set down where the ground is, stopping short of where there is none. The caller (the power's script) decides who may be moved, saves and the duration (call it every
/// round for sustained movement).
/// </summary>
public static class ForkTelekinesis
{
    const float Step = 0.5f;

    /// <summary>Moves the thing by (dx, dy) metres; how far it went, in metres (0 when it could not move at all).</summary>
    public static float Move(World w, GameObject target, float dx, float dy)
    {
        var by = new Vector2(dx, dy);
        float total = by.Length();
        if (total <= 0.001f || target.IsDestroyed || target.Area == null) return 0;
        var dir = by / total;
        float moved = 0;
        switch (target)
        {
            case Creature c:
                while (moved < total)
                {
                    float s = Math.Min(Step, total - moved);
                    if (!Movement.StepTo(w, c, dir * s)) break;
                    moved += s;
                }
                break;
            case Item or Placeable { Static: false }:
                for (float s = Step; moved < total; s += Step)
                {
                    float d = Math.Min(s, total);
                    var p = target.Position + new Vector3(dir * (d - moved), 0);
                    if (target.Area.Walkmesh.GroundHeight(p.X, p.Y, p.Z) is not { } z) break;
                    target.Position = new Vector3(p.X, p.Y, z);
                    moved = d;
                }
                if (moved > 0) w.MarkChanged(target);
                break;
        }
        return moved;
    }

    /// <summary>
    /// Request 597 item 11 (a flight that ends lets the creature down slowly: 60 feet a round for the rounds given, as feather fall does): puts the effect tagged
    /// <see cref="ForkFlight.FeatherTag"/> on the creature for that many rounds. A script calls it when the flying effect goes (NWNX_ON_EFFECT_REMOVED); the creature takes no fall damage
    /// while it lasts, and what is left of the fall after it is the ordinary fall. Rounds under 1 do nothing.
    /// </summary>
    public static bool SlowFall(World w, Creature c, int rounds)
    {
        if (rounds < 1 || c.IsDead) return false;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, Creator = c.Id, SpellId = -1, Tag = ForkFlight.FeatherTag };
        w.System<EffectSystem>().Apply(e, k.Temporary, c, rounds * 6f);
        return true;
    }
}
