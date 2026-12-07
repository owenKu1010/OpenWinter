using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Targets the caster picks beyond the first (PnP rules only): scorching ray's rays at targets no two more than 30 ft
/// apart (PHB 3.5 p.274), split ray's second ray and chain spell's secondary targets (Complete Arcane), and the like.
/// <para>
/// A player's cast request may carry a list of further targets ("targets", object ids); a script names them before it
/// orders the cast (<see cref="Queue"/>). The list is checked as the cast starts (same area as the caster, not items,
/// at most <see cref="Max"/>), kept with the cast in <see cref="ForkCasts"/>, and read back by the impact script with
/// <see cref="Pick"/>: the n-th listed target, or the first target where the list ran out (the player pressed Esc for
/// the rest), is gone, or lies beyond the spacing the spell allows. A cast without a list keeps the engine's own
/// picking (Pick answers no target), and so do all casts under the classic rules.
/// </para>
/// </summary>
public static class ForkCastTargets
{
    public const int Max = 16;
    /// <summary>Local string on the caster: ids a script named for its next cast, "|"-separated; taken by that cast.</summary>
    public const string LocalNext = "OW_CAST_TARGETS";
    const float Foot = 0.3048f;

    /// <summary>The list checked: kept when in the caster's area and not an item, up to <see cref="Max"/>. Null under the classic rules.</summary>
    public static List<uint>? Check(World w, GameObject caster, IEnumerable<uint>? ids)
    {
        if (ids == null || !Combat.ForkClassRules.Pnp(w)) return null;
        var kept = new List<uint>();
        foreach (uint id in ids)
        {
            if (kept.Count >= Max) break;
            if (w.Get(id) is { } o && o is not Item && o.Area != null && o.Area == caster.Area) kept.Add(id);
        }
        return kept;
    }

    /// <summary>Names one more target for the caster's next cast (InvalidId clears the list).</summary>
    public static void Queue(GameObject caster, uint target)
    {
        if (target == GameObject.InvalidId) { caster.Locals.Strings.Remove(LocalNext); return; }
        string had = caster.Locals.Strings.GetValueOrDefault(LocalNext) ?? "";
        caster.Locals.Strings[LocalNext] = had.Length == 0 ? target.ToString(CultureInfo.InvariantCulture) : had + "|" + target.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Takes the list a script named for this cast, or null when it named none.</summary>
    public static List<uint>? TakeQueued(GameObject caster)
    {
        if (!caster.Locals.Strings.Remove(LocalNext, out string? text)) return null;
        return text.Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => uint.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint u) ? u : GameObject.InvalidId).ToList();
    }

    /// <summary>Local string on a player: the targets picked while using a feat, waiting for the ray spell the feat leads to.</summary>
    public const string LocalPicked = "OW_FEAT_TARGETS";

    /// <summary>
    /// Request 781 (4): "use-feat" with targets. A psionic power's feat casts a spell whose script orders the power itself, so
    /// the list waits for the first cast of a spell in fork_rays.2da. Null or empty: forget any list still waiting.
    /// </summary>
    public static void Picked(GameObject caster, IReadOnlyList<uint>? ids)
    {
        if (ids is not { Count: > 0 }) caster.Locals.Strings.Remove(LocalPicked);
        else caster.Locals.Strings[LocalPicked] = string.Join("|", ids.Take(Max).Select(i => i.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>The waiting list, taken when this cast is one of a spell in fork_rays.2da; else null.</summary>
    public static List<uint>? TakePicked(World w, GameObject caster, int spell)
    {
        if (!caster.Locals.Strings.TryGetValue(LocalPicked, out var text)) return null;
        var rays = w.Resources.TwoDA("fork_rays");
        if (!Enumerable.Range(0, rays.RowCount).Any(r => rays.GetInt(r, "Spell", -1) == spell)) return null;
        caster.Locals.Strings.Remove(LocalPicked);
        return text.Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => uint.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint u) ? u : GameObject.InvalidId).ToList();
    }

    /// <summary>
    /// The target the cast's n-th extra ray or secondary target goes to (n from 0). InvalidId when the cast carries no
    /// list (the script picks as before); else the listed one, or the cast's first target when the list has no n-th,
    /// that object is gone or dead, or it lies more than feet from the first target (0: no limit).
    /// </summary>
    public static uint Pick(World w, ForkCasts.Cast? cast, int n, float feet = 0)
    {
        if (cast?.Targets == null || n < 0) return GameObject.InvalidId;
        uint first = cast.Target;
        if (n >= cast.Targets.Length) return first;
        var o = w.Get(cast.Targets[n]);
        if (o == null || o is Creature { IsDead: true }) return first;
        if (feet > 0 && w.Get(first) is { } f && f.Area == o.Area && Vector3.Distance(f.Position, o.Position) > feet * Foot) return first;
        return o.Id;
    }
}
