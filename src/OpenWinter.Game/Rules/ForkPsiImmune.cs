using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 665 item 4 (XPH, Psion-Killer), tabletop rules.
/// Immunity to psionics: creature int OW_POWER_IMMUNE: no psionic effect that power resistance answers touches it (spells work as on anything).
/// Dispel psionics: a burst that dispels powers only, d20 + bonus against 11 + manifester level, as an area dispel: at most one power on each creature (the highest manifester level first), and each
/// power's standing area. Creature int OW_DISPEL_PSIONICS (the bonus, 10): the creature uses it by itself, once a round at most, when an enemy within 30 feet has a power on it or one stands there.
/// </summary>
public static class ForkPsiImmune
{
    public const string ImmuneLocal = "OW_POWER_IMMUNE", BurstLocal = "OW_DISPEL_PSIONICS";
    public const float BurstRadius = 9.144f;   // 30 feet

    public static bool Immune(World w, GameObject target, int spell) =>
        target is Creature c && c.Locals.Ints.GetValueOrDefault(ImmuneLocal) != 0 && ForkPowerResistance.Answers(w, spell);

    static bool Near(Area area, GameObject o, Vector3 at, float radius) => o.Area == area && Vector2.Distance(new(o.Position.X, o.Position.Y), new(at.X, at.Y)) <= radius;

    /// <summary>The burst around <paramref name="source"/> (itself left alone). Returns how many powers ended.</summary>
    public static int Burst(World w, GameObject source, float radius, int bonus)
    {
        if (source.Area is not Area area || radius <= 0) return 0;
        var fx = w.System<EffectSystem>();
        int ended = 0;
        foreach (var c in area.Objects.OfType<Creature>().Where(c => c != source && !c.IsDead && Near(area, c, source.Position, radius)).ToList())
            ended += fx.DispelSpells(c, bonus, spell => SoulbowRules.IsPower(w, spell), onlyOne: true);
        foreach (var aoe in area.Objects.OfType<AreaOfEffect>().Where(a => SoulbowRules.IsPower(w, a.SpellId) && a.EdgeDistance(source.Position) <= radius).ToList())
            if (Random.Shared.Next(1, 21) + bonus >= 11 + aoe.CasterLevel) { fx.DestroyAreaOfEffect(aoe); ended++; }
        return ended;
    }

    static bool WorthIt(World w, Creature user, Area area) =>
        area.Objects.OfType<Creature>().Any(c => c != user && !c.IsDead && Near(area, c, user.Position, BurstRadius) && w.Factions.IsEnemyOf(user, c)
            && c.Effects.Any(e => SoulbowRules.Suppressible(w, e)))
        || area.Objects.OfType<AreaOfEffect>().Any(a => SoulbowRules.IsPower(w, a.SpellId) && a.EdgeDistance(user.Position) <= BurstRadius
            && w.Get<Creature>(a.Creator) is { } by && w.Factions.IsEnemyOf(user, by));

    static readonly ConditionalWeakTable<Creature, StrongBox<double>> Next = new();

    /// <summary>Once a second: those with OW_DISPEL_PSIONICS use it.</summary>
    public static void Poll(World w)
    {
        if (!ForkPowerResistance.On(w)) return;
        foreach (var area in w.Areas)
            foreach (var c in area.Objects.OfType<Creature>().Where(c => c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(BurstLocal) > 0 && !c.IsDead).ToList())
            {
                var next = Next.GetOrCreateValue(c);
                if (w.RuleTime < next.Value || !WorthIt(w, c, area)) continue;
                next.Value = w.RuleTime + 6;
                Burst(w, c, BurstRadius, c.Locals.Ints[BurstLocal]);
            }
    }

    /// <summary>DispelPsionics (push the source, the radius in metres, the check bonus; pops how many powers ended).</summary>
    [NwnxFunc("OpenWinter", "DispelPsionics")]
    static void BurstCall(NwnxCall n)
    {
        int bonus = n.PopInt();
        float radius = n.PopFloat();
        n.Push(n.PopObject<GameObject>() is { } source ? Burst(n.World, source, radius, bonus) : 0);
    }
}
