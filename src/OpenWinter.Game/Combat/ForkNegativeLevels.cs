using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Negative levels that may become lost levels (request 216; DMG p.293 "Energy Drain and Negative Levels", XPH p.167
/// "Soulbreaker"). <see cref="Give"/> puts a supernatural EFFECT_TYPE_NEGATIVELEVEL on the target, tagged
/// <c>OW_NEGLEVEL:&lt;game hour due&gt;:&lt;DC&gt;</c>, so it is kept in a saved game. 24 game hours later the target makes a
/// Fortitude save against the DC for each of those levels: the negative levels go away either way, and each failed
/// save takes a level away for good. A character with experience drops to the middle of the level below (and loses
/// the levels above it); a creature without a level history loses its last class level and a hit die's worth of hit
/// points. A level that can't be lost (a 1st-level creature) stays as a lasting negative level, untagged. Restoration
/// removing the effect before then ends it all. Both rule sets.
/// </summary>
public sealed class ForkNegativeLevelSystem : IWorldSystem
{
    public const string Tag = "OW_NEGLEVEL";
    public const int HoursToSave = 24;
    const float ScanSeconds = 3f;

    readonly World _world;
    float _scan;

    public ForkNegativeLevelSystem(World world) { _world = world; }
    public int Order => 59;

    /// <summary>
    /// Gives <paramref name="target"/> <paramref name="levels"/> negative levels from <paramref name="creator"/>, each
    /// saved against at <paramref name="fortDc"/> after 24 game hours (DC 0: they simply go away then). How many were
    /// given: 0 when it is immune, dead or not a creature.
    /// </summary>
    public int Give(GameObject target, int levels, int fortDc, GameObject? creator)
    {
        if (target is not Creature c || c.IsDead || c.IsDestroyed || levels <= 0) return 0;
        if (CreatureRules.IsImmune(_world, c, NwRules.ImmunityNegativeLevel, creator)) return 0;
        var k = EffectConstants.Of(_world);
        var e = new Effect { Type = NwRules.EffectNegativeLevel, SubType = k.Supernatural, Creator = creator?.Id ?? GameObject.InvalidId };
        e.Ints[0] = levels;
        e.Tag = $"{Tag}:{_world.Clock.TotalHours + HoursToSave}:{Math.Max(0, fortDc)}";
        _world.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
        return c.Effects.Contains(e) || c.Effects.Any(x => x.Tag == e.Tag) ? levels : 0;
    }

    static bool Parse(Effect e, out long due, out int dc)
    {
        due = 0; dc = 0;
        if (e.Type != NwRules.EffectNegativeLevel || !e.Tag.StartsWith(Tag + ":", StringComparison.Ordinal)) return false;
        var parts = e.Tag.Split(':');
        return parts.Length == 3 && long.TryParse(parts[1], out due) && int.TryParse(parts[2], out dc);
    }

    /// <summary>The negative levels on <paramref name="c"/> still waiting for their save.</summary>
    public int Pending(Creature c) => c.Effects.Where(e => Parse(e, out _, out _)).Sum(e => Math.Max(0, e.Ints[0]));

    /// <summary>Saves for every negative level due on <paramref name="c"/> now; how many levels were lost.</summary>
    public int SaveDue(Creature c)
    {
        long now = _world.Clock.TotalHours;
        var due = c.Effects.Where(e => Parse(e, out long at, out _) && at <= now).ToList();
        if (due.Count == 0) return 0;
        var combat = _world.System<CombatSystem>();
        var effects = _world.System<EffectSystem>();
        int lost = 0, kept = 0;
        foreach (var e in due)
        {
            Parse(e, out _, out int dc);
            var creator = _world.Get<GameObject>(e.Creator);
            int failed = 0;
            for (int i = 0; i < Math.Max(0, e.Ints[0]); i++)
                if (dc > 0 && combat.SavingThrow(c, NwRules.SaveFort, dc, NwRules.SaveTypeAll, creator) == 0) failed++;
            effects.RemoveWhere(c, x => ReferenceEquals(x, e));
            for (int i = 0; i < failed; i++)
                if (LoseLevel(c)) lost++;
                else kept++;
        }
        if (kept > 0)
        {
            var k = EffectConstants.Of(_world);
            var left = new Effect { Type = NwRules.EffectNegativeLevel, SubType = k.Supernatural };
            left.Ints[0] = kept;
            effects.Apply(left, k.Permanent, c, 0);
        }
        return lost;
    }

    /// <summary>One level lost for good. False when it has no level to lose.</summary>
    bool LoseLevel(Creature c)
    {
        int level = c.TotalLevel;
        if (level <= 1) return false;
        var history = c.Template.GetList("LvlStatList");
        if (history.Count == level)
        {
            int below = CreatureRules.XPForLevel(_world, level - 1), at = CreatureRules.XPForLevel(_world, level);
            if (c.Experience >= below && at < int.MaxValue)
            {
                CreatureRules.SetXP(_world, c, below + (at - below) / 2);
                if (c.TotalLevel < level) return true;
            }
            if (CreatureRules.LevelDown(_world, c)) { CreatureRules.SyncHitPoints(_world, c); return true; }
        }
        // A creature built without a level history: its last class loses a level, and a hit die's worth of hit points.
        if (c.Classes.Count == 0) return false;
        var cc = c.Classes[^1];
        CreatureRules.MaxHitPoints(_world, c);   // the template's hit points are read in first
        int perDie = Math.Max(1, c.BaseHitPoints / level);
        cc.Level--;
        if (cc.Level <= 0) c.Classes.RemoveAt(c.Classes.Count - 1);
        c.BaseHitPoints = Math.Max(1, c.BaseHitPoints - perDie);
        CreatureRules.SyncHitPoints(_world, c);
        _world.MarkChanged(c);
        return true;
    }

    public void Step(float dt)
    {
        if ((_scan -= dt) > 0) return;
        _scan = ScanSeconds;
        long now = _world.Clock.TotalHours;
        foreach (var o in _world.AllObjects.ToList())
            if (o is Creature c && !c.IsDead && !c.IsDestroyed && c.Effects.Any(e => Parse(e, out long at, out _) && at <= now))
                SaveDue(c);
    }
}
