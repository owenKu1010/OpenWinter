using OpenWinter.Game.Scripting;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Illithid Slayer's Illithid Sense, Cerebral Blind and Blast Feedback, and the Elocater's Scorn Earth above a foot, Sidestep
/// Charge and Dimension Spring Attack (Expanded Psionics Handbook 142-147, 51; a fork addition).
/// </summary>
public static class ForkPsiClassRules
{
    public const int FeatIllithidSense = 27069, FeatBlastFeedback = 27323, FeatSidestepCharge = 3505;
    /// <summary>1: the owner of Cerebral Immunity lets what affects the mind through.</summary>
    public const string OpenMindLocal = "OW_CEREBRAL_OPEN";
    const string NearLocal = "ZH_ILLITHID_NEAR";
    const float SenseMetres = 60 * CreatureRules.FeetToMeters;
    /// <summary>The mind blasts of spells.2da.</summary>
    static readonly int[] MindBlasts = { 551, 693, 713, 714, 789 };

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    // ------------------------------------------------------------------ the Illithid Slayer

    /// <summary>Illithid Sense: whether a mind flayer is within 60 feet, whatever lies between, but not where.</summary>
    public static bool SensesIllithid(World w, Creature c) => Has(w, c, FeatIllithidSense) && c.Area is { } area
        && area.Objects.Any(o => o is Creature { IsDead: false, IsDestroyed: false } x && x != c && ForkDeeds.IsIllithid(x) && Vector3.Distance(x.Position, c.Position) <= SenseMetres);

    /// <summary>Looked at with a player's perception: told when the sense wakes and when it fades.</summary>
    public static void Tick(World w, Creature c)
    {
        bool near = SensesIllithid(w, c), was = c.Locals.Ints.GetValueOrDefault(NearLocal) == 1;
        if (near == was) return;
        if (near) c.Locals.Ints[NearLocal] = 1; else c.Locals.Ints.Remove(NearLocal);
        if (Has(w, c, FeatIllithidSense)) w.Output?.FloatingText(c, near ? "You sense an illithid within 60 feet." : "You no longer sense an illithid.", false);
    }

    /// <summary>Cerebral Blind: while focused, nothing that detects or scries finds its owner.</summary>
    public static bool Blind(World w, Creature c) => ForkClassRules.PsionicallyFocused(c) && Has(w, c, ForkClassRules.FeatCerebralBlind);

    /// <summary>Blast Feedback: a mind blast its owner withstands strikes back; the blaster saves against its own DC or is stunned.</summary>
    public static void Withstood(World w, Creature c, int save, int dc, GameObject? versus, int spell)
    {
        if (save != NwRules.SaveWill || !MindBlasts.Contains(spell) || versus is not Creature { IsDead: false } blaster || blaster == c
            || !Has(w, c, FeatBlastFeedback)) return;
        if (CreatureRules.RollSave(w, blaster, NwRules.SaveWill, dc, NwRules.SaveTypeMind, c) != CreatureRules.SaveFailed) return;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_STUNNED"], SubType = k.Supernatural, Creator = c.Id };
        w.System<EffectSystem>().Apply(e, k.Temporary, blaster, 6f * w.System<CombatSystem>().Dice.Roll(3, 4));
    }

    // ------------------------------------------------------------------ the Elocater

    /// <summary>Scorn Earth under the tabletop rules: higher than a foot with nothing to fly by, its owner sinks 10 feet a round.</summary>
    public static bool Sinks(World w, Creature c) => !c.IsDead && c.Feats.Contains(CreatureRules.FeatScornEarth) && ForkPsionics.On(w)
        && c.FlightAltitude > CreatureRules.HoverHeight + 0.01f && c.Locals.Ints.GetValueOrDefault(CreatureRules.FlyLocal) is var fly && (fly < 0 || fly == 0 && !ForkFlight.IsAloft(c));

    public const float SinkRate = 10 * CreatureRules.FeetToMeters / 6;

    sealed class Sway { public int Attacks; public double Last; }

    static readonly ConditionalWeakTable<Creature, Sway> Swaying = new();

    /// <summary>
    /// As under levitate: each attack made while so sinking is a point worse than the last, to -5; a round without one steadies.
    /// </summary>
    public static int Unsteady(World w, Creature c)
    {
        if (!Sinks(w, c)) { Swaying.Remove(c); return 0; }
        var s = Swaying.GetOrCreateValue(c);
        if (w.Time - s.Last >= 6) s.Attacks = 0;
        s.Last = w.Time;
        return -(s.Attacks = Math.Min(5, s.Attacks + 1));
    }

    /// <summary>Sidestep Charge: a dodge bonus of 4 to AC against a charge (none to one who can't dodge).</summary>
    public static int SidestepBonus(World w, AttackContext a) =>
        a.Target is Creature t && !a.TargetDeniedDex && Has(w, t, FeatSidestepCharge) ? 4 : 0;

    /// <summary>OpenWinter DimensionSpring (push the attacker, then the target): 1 when it has struck and is back, 0 when it can't.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "DimensionSpring")]
    static void SpringCall(Nwnx.NwnxCall n)
    {
        var target = n.PopObject();
        n.Push(n.PopObject() is Creature c && target is Creature t && n.World.System<CombatSystem>().DimensionSpring(c, t) ? 1 : 0);
    }
}

public sealed partial class CombatSystem
{
    /// <summary>Dimension Spring Attack: there, one melee attack at the full bonus, and back, all at once. It is the round's attack.</summary>
    public bool DimensionSpring(Creature c, Creature target)
    {
        if (Creature is not { } r || c.IsDead || target.IsDead || c.Area is not { } area || target.Area != area || CombatVision.Helpless(c)) return false;
        if (r.Weapons(c).Main is { } w && r.Stats(w).Ranged) return false;
        var (start, facing) = (c.Position, c.FacingDegrees);
        var way = new Vector2(start.X - target.Position.X, start.Y - target.Position.Y);
        way = way.LengthSquared() < 1e-4f ? Vector2.UnitX : Vector2.Normalize(way);
        float stand = MathF.Min(MeleeReach(c, target) * 0.8f, 2f);
        var there = target.Position + new Vector3(way * stand, 0);
        if (area.Walkmesh.GroundHeight(there.X, there.Y, there.Z) == null) there = area.Walkmesh.NearestWalkable(there, 3f) ?? target.Position;
        ActionQueues.Clear(_world, c);
        _world.Jump(c, new Location(area.Id, there, MathF.Atan2(-way.Y, -way.X) * 180 / MathF.PI));
        SpendRound(c);
        BeginHostility(c, target);
        Resolve(Rules.Context(c, target, NaturalWeapons.Melee(_world, r, c), false, Dice));
        if (!c.IsDead) _world.Jump(c, new Location(area.Id, start, facing));
        return true;
    }
}
