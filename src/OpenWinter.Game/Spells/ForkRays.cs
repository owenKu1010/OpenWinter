using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Ray spells by the 3.5 rules (a fork addition), from the module's fork_rays.2da: how many rays a spell fires, each with a ranged touch attack
/// of its own. Off under the classic rules and for a spell without a row: the spell's script then does what it always did.
///
/// Columns: Spell (the spell itself, not a spellbook's row for it), Count (the number the caster chose; ****: as many as the level allows),
/// From, Every and Max (one ray, one more for every Every caster levels past From, Max at most), Touch (ENGINE: the script rolls no touch attack, so the
/// engine does), Script (fires one ray; run once for each instead of the spell's own, which fires them all) and Interval (seconds between rays; 0: all at once).
/// </summary>
public static class ForkRays
{
    public const string Table = "fork_rays";

    public sealed record Rays(int Count, bool EngineTouch, string? Script, float Interval);

    public static Rays? Of(World w, int spell, int casterLevel)
    {
        if (ForkMetaMagic.Classic(w)) return null;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Spell", -1) != spell) continue;
            string own = t.Get(r, "Script");
            int every = t.GetInt(r, "Every", 0), max = Math.Max(1, t.GetInt(r, "Max", 1));
            int count = every <= 0 ? max : Math.Clamp(1 + (casterLevel - t.GetInt(r, "From", 1)) / every, 1, max);
            if (t.GetInt(r, "Count", 0) is > 0 and var chosen) count = Math.Min(count, chosen);
            return new Rays(count, t.Get(r, "Touch").Equals("ENGINE", StringComparison.OrdinalIgnoreCase), own.Length > 0 ? own : null, MathF.Max(0, t.GetFloat(r, "Interval", 0)));
        }
        return null;
    }
}

public sealed partial class SpellSystem
{
    // PRC8's touch attack: a hit it has rolled already (a spell channelled through a weapon), and the hit it remembers for a target for a second.
    const string TouchHasHit = "AttackHasHit";

    // What the next impact is run with: a ray that is not the spell's first (one smite goes with a spell), and one whose touch attack was a critical hit.
    bool _laterRay, _rayCritical;

    /// <summary>The spell takes effect once: a ray spell of <see cref="ForkRays"/> fires its rays (and <paramref name="extra"/> more), any other runs its script.</summary>
    void Volley(GameObject caster, SpellCastInfo info, Item? item, int extra, string? own = null)
    {
        var rays = caster is Creature && own == null ? ForkRays.Of(_world, info.SpellId, info.CasterLevel) : null;
        if (rays == null || caster is not Creature c || _world.Get(info.Target) is not { } aimed)
        {
            RunImpactOnce(caster, info, item, own);
            if (extra > 0 && caster is Creature again) RunImpactOnce(again, Retarget(again, info, OtherTarget(again, info)), item, own);
            return;
        }
        string? script = rays.Script != null && _world.Scripts?.Exists(rays.Script) == true ? rays.Script : null;
        // Without a script for one ray the spell's own fires them all, and an extra ray is one more run of it.
        int count = script == null ? 1 : rays.Count;
        var next = extra > 0 ? OtherTarget(c, info) : null;
        int energy = EnergyOverride;
        for (int i = 0; i < count + extra; i++)
        {
            bool split = i >= count, later = i > 0;
            var ray = i == 0 ? info : info.Copy();
            var at = Listed(info, i) ?? (split ? next : aimed);
            if (split || rays.Interval <= 0 || i == 0) { Ray(c, ray, item, rays, script, at, later); continue; }
            float range = SpellTable.Range(_world, info.SpellId);
            _world.After(i * rays.Interval, () =>
            {
                if (_world.Get(c.Id) is not Creature { IsDestroyed: false, IsDead: false } still || still.Area != at?.Area) return;
                if (range > 0 && Vector3.Distance(still.Position, at.Position) > range + 1f) return;
                int outer = EnergyOverride;
                EnergyOverride = energy;
                try { Ray(still, ray, item, rays, script, at, true); }
                finally { EnergyOverride = outer; }
            });
        }
    }

    // The caster aimed the later rays (PnP): ray i (from 1) goes to the (i-1)-th listed target, or the first one (PHB p.274: within 30 ft of each other).
    GameObject? Listed(SpellCastInfo info, int i)
    {
        if (i <= 0 || info.ExtraTargets == null) return null;
        uint id = Rules.ForkCastTargets.Pick(_world, new ForkCasts.Cast { Target = info.Target, Targets = info.ExtraTargets.ToArray() }, i - 1, 30);
        return _world.Get(id);
    }

    void Ray(Creature c, SpellCastInfo info, Item? item, ForkRays.Rays rays, string? script, GameObject? at, bool later)
    {
        // A target the spell's first rays killed needs no more of them: the others go to the next one within 30 feet,
        // unless the caster named the targets (a dead one is then the first target again, and a dead first target takes no ray).
        if (later && info.ExtraTargets != null && at is Creature { IsDead: true }) return;
        if (later && info.ExtraTargets == null && at is Creature { IsDead: true } dead && SpellTable.Hostile(_world, info.SpellId))
        {
            var copy = info.Copy();
            copy.Target = dead.Id;
            at = OtherTarget(c, copy);
            if (at is null or Creature { IsDead: true }) return;
        }
        if (at != null && at.Id != info.Target) info = Retarget(c, info, at);
        if (at != null) c.Locals.Ints.Remove($"{TouchHasHit}_{at.Id:x}");                    // each ray is its own touch attack
        int touch = 1;
        if (rays.EngineTouch && at != null && at != c)
        {
            touch = c.Locals.Ints.GetValueOrDefault(TouchHasHit);
            if (touch == 0) touch = _world.System<Combat.CombatSystem>().TouchAttack(c, at, ranged: true, feedback: true);
        }
        if (touch == 0)
        {
            bool hostile = SpellTable.Hostile(_world, info.SpellId);
            if (hostile) BreakConcealment(c);
            Scripting.Functions.CommandFunctions.SpellCastAt(_world, at!, c.Id, info.SpellId, hostile);
            return;
        }
        (_laterRay, _rayCritical) = (later, touch == 2);
        try { RunImpactOnce(c, info, item, script); }
        finally { (_laterRay, _rayCritical) = (false, false); }
    }
}
