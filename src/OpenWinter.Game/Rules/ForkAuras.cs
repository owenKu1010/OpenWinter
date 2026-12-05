using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 156: auras that are always on, true seeing within a range, and the areas of effect a line crosses.
/// <list type="bullet">
/// <item>Auras by feat (Draconomicon p.89–98: awe aura, aura of calm, aura of courage): the table <see cref="Table"/>
/// (Feat Aoe Feet Enter Heartbeat Exit Pnp) keeps an area of effect from vfx_persistent row Aoe on every creature with
/// the feat, following it, Feet ft. in radius (the creature's local <see cref="FeetLocal"/>ROW overrides it: the awe
/// aura's radius the dragon chooses). Its scripts run on entering, every round (the heartbeat, 6 seconds) and on
/// leaving; empty ones fall back to the row's. Checked once a second, so it comes back after loading a game, a
/// change of area, rest, resurrection or being dispelled, and goes when the feat does. Pnp 1: only under the PnP rules.
/// The effect is supernatural and permanent, tagged <see cref="TagPrefix"/>ROW_FEET.</item>
/// <item>True seeing within a range (clear sight, Draconomicon p.95: true seeing to 30 ft. that also sees through
/// mundane disguises): the creature's local <see cref="TrueSightName"/> (feet), or an effect on it tagged
/// OW_TRUESIGHT_FEET, which goes when the effect does. Within it the creature sees as with true seeing (invisible,
/// magical darkness, hiding); <see cref="SeesTrueForm"/> also tells scripts whether a disguise fails.</item>
/// <item><see cref="Between"/>: the areas of effect a straight line crosses (profane burst through a wall of force,
/// a prismatic wall), so a script can destroy them.</item>
/// </list>
/// </summary>
public static class ForkAuras
{
    public const string Table = "fork_aura", FeetLocal = "OW_AURA_FEET_", TagPrefix = "OW_AURA_", TrueSightName = "OW_TRUESIGHT";
    const float Step = 0.1f;

    // ------------------------------------------------------------------ auras

    /// <summary>The radius in feet of row <paramref name="row"/>'s aura on <paramref name="c"/> (its local, or the table's).</summary>
    public static int Feet(World w, Creature c, int row)
    {
        int own = c.Locals.Ints.GetValueOrDefault(FeetLocal + row.ToString(CultureInfo.InvariantCulture));
        return own > 0 ? own : w.Resources.TwoDA(Table).GetInt(row, "Feet", 10);
    }

    static string Prefix(int row) => TagPrefix + row.ToString(CultureInfo.InvariantCulture) + "_";

    /// <summary>The area of effect row <paramref name="row"/>'s aura keeps on the creature, or null.</summary>
    public static AreaOfEffect? Aura(World w, Creature c, int row)
    {
        var e = c.Effects.FirstOrDefault(x => x.Tag.StartsWith(Prefix(row), StringComparison.Ordinal));
        if (e == null || c.Area == null) return null;
        return c.Area.Objects.OfType<AreaOfEffect>().FirstOrDefault(a => !a.IsDestroyed && a.AttachedTo == c.Id && a.EffectId == e.UniqueId);
    }

    /// <summary>Once a second (SpellSystem): every creature with a row's feat has that aura, at its radius; one without loses it.</summary>
    public static void Poll(World w)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return;
        bool pnp = Combat.ForkClassRules.Pnp(w);
        foreach (var area in w.Areas)
            foreach (var c in area.Objects.OfType<Creature>().ToList())
                for (int r = 0; r < t.RowCount; r++)
                {
                    int feat = t.GetInt(r, "Feat", -1);
                    if (feat < 0) continue;
                    bool wants = !c.IsDead && !c.IsDestroyed && (pnp || t.GetInt(r, "Pnp", 0) == 0) && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);
                    Keep(w, c, r, wants);
                }
    }

    static void Keep(World w, Creature c, int row, bool wants)
    {
        string prefix = Prefix(row);
        int feet = wants ? Feet(w, c, row) : 0;
        string tag = prefix + feet.ToString(CultureInfo.InvariantCulture);
        bool has = false;
        foreach (var e in c.Effects)
        {
            if (!e.Tag.StartsWith(prefix, StringComparison.Ordinal)) continue;
            if (wants && e.Tag == tag && !has) { has = true; continue; }
            w.System<EffectSystem>().RemoveWhere(c, x => x.Tag.StartsWith(prefix, StringComparison.Ordinal));
            has = false;
            break;
        }
        if (!wants || has || feet <= 0) return;
        var t = w.Resources.TwoDA(Table);
        var k = EffectConstants.Of(w);
        var aura = new Effect { Type = k.AreaOfEffect, SubType = k.Supernatural, Creator = c.Id, Tag = tag };
        aura.Ints[0] = t.GetInt(row, "Aoe", 0);
        aura.Strings[0] = t.Get(row, "Enter").Trim();
        aura.Strings[1] = t.Get(row, "Heartbeat").Trim();
        aura.Strings[2] = t.Get(row, "Exit").Trim();
        ForkAreaShapes.Shape(aura, ForkAreaShapes.Circle, feet * CreatureRules.FeetToMeters, 0, "");
        w.System<EffectSystem>().Apply(aura, k.Permanent, c, 0);
    }

    // ------------------------------------------------------------------ true seeing within a range

    /// <summary>The feet within which <paramref name="c"/> has true seeing: its local, or its effects tagged OW_TRUESIGHT_FEET (the largest).</summary>
    public static int TrueSightFeet(Creature c)
    {
        int best = c.Locals.Ints.GetValueOrDefault(TrueSightName);
        foreach (var e in c.Effects)
            if (e.SuppressedType == 0 && e.Tag.Length > TrueSightName.Length + 1 && e.Tag.StartsWith(TrueSightName + "_", StringComparison.Ordinal)
                && int.TryParse(e.Tag.AsSpan(TrueSightName.Length + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                best = Math.Max(best, n);
        return Math.Max(0, best);
    }

    /// <summary>Whether <paramref name="observer"/>'s ranged true seeing reaches <paramref name="distance"/> metres.</summary>
    public static bool TrueSightReaches(Creature observer, float distance) =>
        TrueSightFeet(observer) is > 0 and var feet && distance <= feet * CreatureRules.FeetToMeters;

    /// <summary>
    /// Whether <paramref name="observer"/> sees <paramref name="target"/> as it truly is: true seeing (the game's effect,
    /// or ranged true seeing that reaches it), which sees through a mundane disguise (the Disguise skill).
    /// </summary>
    public static bool SeesTrueForm(Creature observer, GameObject target) =>
        observer.Effects.Any(e => e.Type == Combat.CombatK.EffectTrueSeeing)
        || target.Area == observer.Area && TrueSightReaches(observer, Vector3.Distance(observer.Position, target.Position));

    // ------------------------------------------------------------------ areas of effect along a line

    /// <summary>
    /// The areas of effect in <paramref name="area"/> that the straight line from <paramref name="from"/> to
    /// <paramref name="to"/> crosses or touches (flat), nearest <paramref name="from"/> first; with a tag, only those
    /// whose tag starts with it.
    /// </summary>
    public static List<AreaOfEffect> Between(Areas.Area area, Vector3 from, Vector3 to, string tag = "")
    {
        var hits = new List<(AreaOfEffect Aoe, float At)>();
        float length = Vector2.Distance(new(from.X, from.Y), new(to.X, to.Y));
        int steps = Math.Max(1, (int)MathF.Ceiling(length / Step));
        foreach (var aoe in area.Objects.OfType<AreaOfEffect>())
        {
            if (aoe.IsDestroyed || tag.Length > 0 && !aoe.Tag.StartsWith(tag, StringComparison.OrdinalIgnoreCase)) continue;
            for (int i = 0; i <= steps; i++)
            {
                var p = Vector3.Lerp(from, to, i / (float)steps);
                if (aoe.EdgeDistance(p with { Z = aoe.Position.Z }) > 0) continue;
                hits.Add((aoe, i / (float)steps * length));
                break;
            }
        }
        return hits.OrderBy(h => h.At).Select(h => h.Aoe).ToList();
    }
}
