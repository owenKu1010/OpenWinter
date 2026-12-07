using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Slippery ground (a fork addition, tabletop rules, request 91 and 124; DMG p.90 icy surfaces): a creature that moves faster
/// than half its speed (running) on frozen ground (<see cref="Terrain.Frozen"/>, the OW_TERRAIN / tileset answer of
/// <see cref="ForkTerrain"/>) makes a Balance check once a round, DC <see cref="DefaultDc"/> (module int
/// <see cref="DcLocal"/> overrides), or falls: the same knockdown that request 91 stands up from, lasting one round.
/// The check uses the skill row labelled "Balance" in skills.2da when there is one, else Tumble; skill effects tagged
/// OW_VS:balance count only here. <see cref="WalkLocal"/> on the creature (ice walking, spiked boots) skips the check;
/// fliers, burrowers, swimmers and those who float are not hampered. The classic rules have no terrain: nothing happens.
/// </summary>
public sealed class ForkIceBalance(World world) : IWorldSystem
{
    /// <summary>Creature int 1: it needn't make the Balance check on ice.</summary>
    public const string WalkLocal = "OW_ICE_WALK";
    /// <summary>Module int: the check's DC (default <see cref="DefaultDc"/>).</summary>
    public const string DcLocal = "OW_ICE_DC";
    public const string Purpose = "balance";
    public const int DefaultDc = 10;
    const double RoundSeconds = 6.0;
    const float Interval = 0.5f;

    float _wait;
    readonly Dictionary<uint, double> _next = [];

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        if (!world.Pnp(PnpRule.Environment)) return;
        foreach (var c in world.AllObjects.OfType<Creature>().Where(x => x.Speed > 0 && x.Area != null && !x.IsDead).ToList())
        {
            ForkBalance.Tick(world, c);      // request 543
            if (_next.TryGetValue(c.Id, out double due) && world.Time < due) continue;
            if (Check(c) >= 0) _next[c.Id] = world.Time + RoundSeconds;
        }
        if (_next.Count > 256) foreach (var id in _next.Where(p => p.Value < world.Time).Select(p => p.Key).ToList()) _next.Remove(id);
    }

    /// <summary>Whether the creature is on slippery ground and moving faster than half speed, so that the check is due.</summary>
    public bool Due(Creature c)
    {
        if (c.Area == null || c.IsDead || c.Speed <= 0 || ForkProne.Prone(c) || !ForkClassRules.Pnp(world)) return false;
        if (c.Locals.Ints.GetValueOrDefault(WalkLocal) == 1 || ForkTerrain.Unhampered(world, c)) return false;
        if (ForkTerrain.Of(world, c) != Terrain.Frozen) return false;
        Movement.MaxSpeed(world, c, out bool walking, rooted: false);
        return !walking;   // a walk is half the run or less
    }

    /// <summary>One check: 1 kept its feet, 0 fell, -1 none was due.</summary>
    public int Check(Creature c, Func<int, int>? random = null)
    {
        if (!Due(c)) return -1;
        int skill = world.System<Skills.SkillSystem>().Found("Balance");
        if (skill < 0) skill = SkillIds.Tumble;
        int dc = world.Module.Locals.Ints.GetValueOrDefault(DcLocal) is > 0 and var own ? own : DefaultDc;
        int rank = Math.Max(0, CreatureRules.SkillRank(world, c, skill, Purpose));
        if ((random ?? (n => Random.Shared.Next(n)))(20) + 1 + rank >= dc) return 1;
        var k = EffectConstants.Of(world);
        var down = new Effect { Type = CombatK.EffectKnockdown, SubType = k.Extraordinary, Creator = c.Id };
        world.System<EffectSystem>().Apply(down, k.Temporary, c, (float)RoundSeconds);
        return 0;
    }
}
