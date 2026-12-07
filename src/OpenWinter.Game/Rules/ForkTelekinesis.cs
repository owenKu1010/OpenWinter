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

    /// <summary>
    /// Moves the thing by (dx, dy) metres; how far it went, in metres (0 when it could not move at all). <paramref name="up"/>
    /// (request 706-7) raises or lowers a loose item or unfixed placeable, never under the ground; it keeps its height as it
    /// moves along. A creature takes no height (flight does that). A move straight up or down answers the change of height.
    /// </summary>
    public static float Move(World w, GameObject target, float dx, float dy, float up = 0)
    {
        if (up != 0 || Height(target) > Aloft)
        {
            if (target is Item or Placeable { Static: false } && !target.IsDestroyed && target.Area != null) return MoveAloft(w, target, dx, dy, up);
        }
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

    const float Aloft = 0.5f, Reach = 200f;

    static float Height(GameObject o) =>
        o.Area?.Walkmesh.GroundHeight(o.Position.X, o.Position.Y, o.Position.Z, Reach) is { } z ? o.Position.Z - z : 0;

    static float MoveAloft(World w, GameObject o, float dx, float dy, float up)
    {
        var mesh = o.Area!.Walkmesh;
        float had = Math.Max(0, Height(o)), height = Math.Max(0, had + up), moved = 0;
        var by = new Vector2(dx, dy);
        float total = by.Length();
        var at = o.Position;
        while (moved < total)
        {
            float s = Math.Min(Step, total - moved);
            var p = at + new Vector3(by / total * s, 0);
            if (mesh.GroundHeight(p.X, p.Y, p.Z, Reach) == null) break;
            at = p;
            moved += s;
        }
        if (mesh.GroundHeight(at.X, at.Y, at.Z, Reach) is not { } ground) return 0;
        o.Position = new Vector3(at.X, at.Y, ground + height);
        w.MarkChanged(o);
        return total > 0.001f ? moved : Math.Abs(height - had);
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
