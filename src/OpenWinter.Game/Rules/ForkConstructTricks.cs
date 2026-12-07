using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Functions;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 665 (three constructs' book abilities; tabletop rules only), each turned on by creature locals a blueprint sets:
/// <list type="bullet">
/// <item><see cref="PoolLocal"/> (string): creatures with the same word within 100 feet share their hit points (MM5 scourges):
/// damage is spread evenly among them, and they are destroyed together when the pool is empty.</item>
/// <item><see cref="HurlLocal"/> (string, a blueprint) and <see cref="HurlCountLocal"/> (int, default 6): a monster in combat
/// throws them as a standard action (ranged touch, 250 feet) around an enemy, with attack and saves by the thrower's Hit Dice,
/// for a day or until the thrower is destroyed; later it grows them again with a move action, 10 damage to itself apiece.</item>
/// <item><see cref="PlanarLocal"/> (int, the Will DC): every 7 rounds, ethereal creatures within 120 feet are pulled back and
/// stunned 1d4 rounds on a failed save.</item>
/// </list>
/// </summary>
public sealed class ForkConstructTricks(World world) : IWorldSystem
{
    public const string PoolLocal = "OW_LINKPOOL";
    public const string HurlLocal = "OW_HURL_RESREF", HurlCountLocal = "OW_HURL_COUNT", HurlSpentLocal = "OW_HURL_SPENT";
    /// <summary>On what was thrown: the thrower, and the game time it ends.</summary>
    public const string HurlOwnerLocal = "OW_HURL_OWNER", HurlUntilLocal = "OW_HURL_UNTIL";
    public const string PlanarLocal = "OW_PLANARBURST", PlanarNextLocal = "OW_PLANARBURST_NEXT";
    const float Feet = 0.3048f, RoundSeconds = 6f;

    float _wait;
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    // ------------------------------------------------------------------ the shared pool

    /// <summary>The creatures sharing <paramref name="c"/>'s pool, itself first; only itself when it has none.</summary>
    public static List<Creature> Sharers(World w, Creature c)
    {
        var list = new List<Creature> { c };
        if (c.Area == null || !ForkClassRules.Pnp(w) || !c.Locals.Strings.TryGetValue(PoolLocal, out var word) || word.Length == 0) return list;
        var near = new List<Creature>();
        c.Area.CreatureGrid.Near(c.Position, 100 * Feet, near);
        list.AddRange(near.Where(o => o != c && !o.IsDead && !o.IsDestroyed && o.Locals.Strings.GetValueOrDefault(PoolLocal) == word
            && Vector3.Distance(o.Position, c.Position) <= 100 * Feet));
        return list;
    }

    /// <summary>
    /// Spreads a loss of <paramref name="loss"/> hit points to <paramref name="c"/> over its pool: sets the others' hit points
    /// and returns what <paramref name="c"/>'s own become. An empty pool destroys them all.
    /// </summary>
    public static int Share(World w, Creature c, int loss, uint damager)
    {
        var all = Sharers(w, c);
        if (all.Count < 2) return c.CurrentHitPoints - loss;
        foreach (var o in all) CreatureRules.EnsureInit(w, o);
        int pool = all.Sum(o => Math.Max(0, o.CurrentHitPoints)) - loss;
        if (pool <= 0)
        {
            foreach (var o in all.Skip(1)) w.After(0, () => HitPoints.Die(w, o, damager));
            return Math.Min(0, c.CurrentHitPoints - loss);
        }
        // The damage the pool has taken, split evenly; a smaller body keeps at least 1 and the rest falls on the others.
        var now = all.ToDictionary(o => o, o => o.MaxHitPoints);
        int owed = all.Sum(o => o.MaxHitPoints) - pool;
        while (owed > 0)
        {
            var can = all.Where(o => now[o] > 1).ToList();
            if (can.Count == 0) break;
            int each = Math.Max(1, owed / can.Count);
            foreach (var o in can)
            {
                int take = Math.Min(Math.Min(each, now[o] - 1), owed);
                now[o] -= take;
                owed -= take;
            }
        }
        foreach (var o in all.Skip(1)) { o.CurrentHitPoints = now[o]; w.MarkChanged(o); }
        return now[c];
    }

    // ------------------------------------------------------------------ hurling and the planar burst

    public void Step(float dt)
    {
        if ((_wait += dt) < 1f) return;
        _wait = 0;
        if (!ForkClassRules.Pnp(world)) return;
        foreach (var c in world.AllObjects.OfType<Creature>().Where(c => c.Area != null && !c.IsDestroyed).ToList())
        {
            if (c.Locals.Objects.TryGetValue(HurlOwnerLocal, out uint owner)) { Expire(c, owner); continue; }
            if (c.IsDead) continue;
            if (c.Locals.Ints.GetValueOrDefault(PlanarLocal) is > 0 and var dc) Burst(c, dc);
            if (!c.IsPC && c.InCombat && c.Locals.Strings.GetValueOrDefault(HurlLocal) is { Length: > 0 }) HurlTurn(c);
        }
    }

    void Expire(Creature thrown, uint owner)
    {
        if (world.Get<Creature>(owner) is not { IsDead: false, IsDestroyed: false }
            || thrown.Locals.Floats.TryGetValue(HurlUntilLocal, out float until) && world.GameTime >= until) world.Destroy(thrown);
    }

    void HurlTurn(Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(HurlSpentLocal) != 0)
        {
            Regrow(c);
            return;
        }
        if (TurnEconomy.Check(world, c, TurnEconomy.Standard, pnp: true) != null) return;
        var near = new List<Creature>();
        c.Area!.CreatureGrid.Near(c.Position, 250 * Feet, near);
        var target = near.Where(o => o != c && !o.IsDead && !o.IsDestroyed && world.Factions.IsEnemyOf(c, o) && Vector3.Distance(o.Position, c.Position) <= 250 * Feet)
            .OrderBy(o => Vector3.Distance(o.Position, c.Position)).FirstOrDefault();
        if (target == null) return;
        TurnEconomy.Note(world, c, TurnEconomy.Standard);
        c.Locals.Ints[HurlSpentLocal] = 1;
        if (world.System<CombatSystem>().TouchAttack(c, target, ranged: true, feedback: true) > 0) Hurl(c, target);
    }

    static int Count(Creature c) => c.Locals.Ints.GetValueOrDefault(HurlCountLocal) is > 0 and var n ? n : 6;

    /// <summary>The thrown creatures appear around the target; returns them.</summary>
    public List<Creature> Hurl(Creature thrower, Creature target)
    {
        var made = new List<Creature>();
        if (target.Area is not { } area) return made;
        string resref = thrower.Locals.Strings.GetValueOrDefault(HurlLocal, "");
        int count = Count(thrower), hd = thrower.TotalLevel;
        for (int i = 0; i < count; i++)
        {
            float a = i * MathF.Tau / count;
            var pos = target.Position + new Vector3(MathF.Cos(a), MathF.Sin(a), 0) * 1.5f;
            if (area.Walkmesh.GroundHeight(pos.X, pos.Y, pos.Z, 2f) is { } z) pos.Z = z; else pos = target.Position;
            if (ObjectFunctions.Spawn(world, 1, resref, area, pos, a + MathF.PI) is not Creature s) continue;
            CreatureRules.EnsureInit(world, s);
            s.Faction = world.Factions.FactionOf(thrower) ?? thrower.Faction;
            // Attack and saves by the thrower's Hit Dice (a construct: base attack 3/4, saves 1/3).
            s.BaseAttackOverride = hd * 3 / 4;
            int better = Math.Max(0, hd / 3 - s.TotalLevel / 3);
            s.FortBonus += better;
            s.RefBonus += better;
            s.WillBonus += better;
            s.Locals.Objects[HurlOwnerLocal] = thrower.Id;
            s.Locals.Floats[HurlUntilLocal] = (float)(world.GameTime + 24 * 3600);
            made.Add(s);
        }
        return made;
    }

    /// <summary>A move action grows them back, at 10 damage apiece; not when that would destroy the thrower.</summary>
    public bool Regrow(Creature c)
    {
        int cost = 10 * Count(c);
        if (c.CurrentHitPoints <= cost || TurnEconomy.Check(world, c, TurnEconomy.Move, pnp: true) != null) return false;
        TurnEconomy.Note(world, c, TurnEconomy.Move);
        c.CurrentHitPoints -= cost;
        world.MarkChanged(c);
        c.Locals.Ints.Remove(HurlSpentLocal);
        return true;
    }

    void Burst(Creature c, int dc)
    {
        if (c.Locals.Floats.TryGetValue(PlanarNextLocal, out float next) && world.GameTime < next) return;
        int ethereal = EffectConstants.Of(world)["EFFECT_TYPE_ETHEREAL"];
        var near = new List<Creature>();
        c.Area!.CreatureGrid.Near(c.Position, 120 * Feet, near);
        var caught = near.Where(o => o != c && !o.IsDead && !o.IsDestroyed && o.Effects.Any(e => e.Type == ethereal) && Vector3.Distance(o.Position, c.Position) <= 120 * Feet).ToList();
        if (caught.Count == 0) return;
        c.Locals.Floats[PlanarNextLocal] = (float)(world.GameTime + 7 * RoundSeconds);
        var k = EffectConstants.Of(world);
        var effects = world.System<EffectSystem>();
        foreach (var target in caught)
        {
            if (world.System<CombatSystem>().SavingThrow(target, NwRules.SaveWill, dc, NwRules.SaveTypeAll, c) != 0) continue;
            effects.RemoveWhere(target, e => e.Type == ethereal);
            effects.Apply(new Effect { Type = k["EFFECT_TYPE_STUNNED"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1 }, k.Temporary, target, Dice(4) * RoundSeconds);
        }
    }
}
