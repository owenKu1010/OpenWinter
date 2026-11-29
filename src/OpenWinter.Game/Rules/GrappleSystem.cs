using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Grappling (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it off). A script asks for a grapple
/// by setting the object local OW_GRAPPLE_REQ on the attacker (after its touch attack hit); the system makes the opposed
/// grapple check (d20 + base attack bonus + Strength modifier + size modifier: tiny -8, small -4, medium 0, large +4,
/// huge +8) and, if the attacker wins, holds the target: both are entangled (they cannot move) for as long as it lasts.
/// Every round (6 seconds) the holder crushes for 1d3 + Strength modifier, and the held creature tries to break free:
/// its own grapple check, or Escape Artist if that is better, against the holder's. A hold also ends when either side
/// dies or is helpless, leaves the area or gets more than 4 m apart. A player held may use Escape Artist at once
/// (<see cref="Skills.SkillSystem"/>); the holder releases by trying to Escape. The fork keeps the choice of what the
/// holder does each round to the system (always damage; pinning and the like are not modelled).
/// </summary>
public sealed class GrappleSystem : IWorldSystem
{
    public const string HoldTag = "OW_GRAPPLE", RequestLocal = "OW_GRAPPLE_REQ";
    public const double RoundSeconds = 6.0;
    const float Reach = 4f, Interval = 0.5f;

    sealed class Hold { public required Creature Holder, Held; public double NextRound; }

    readonly World _world;
    readonly Dictionary<uint, Hold> _byHeld = new();
    float _wait;

    public GrappleSystem(World world) { _world = world; }

    static bool Tabletop(World w) => w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) == 0;

    public Creature? HolderOf(Creature held) => _byHeld.TryGetValue(held.Id, out var h) ? h.Holder : null;
    public Creature? HeldBy(Creature holder) => _byHeld.Values.FirstOrDefault(h => h.Holder == holder)?.Held;
    public bool IsHolding(Creature c) => HeldBy(c) != null;

    /// <summary>The size modifier of a grapple check: tiny -8, small -4, medium 0, large +4, huge +8.</summary>
    public static int SizeModifier(int size) => size switch { <= 1 => -8, 2 => -4, 4 => 4, >= 5 => 8, _ => 0 };

    /// <summary>The grapple check's modifier: base attack bonus, Strength modifier and size.</summary>
    public static int Bonus(World w, Creature c) =>
        CreatureRules.BaseAttackBonus(w, c) + CreatureRules.Modifier(c.Abilities[NwRules.AbilityStr]) + SizeModifier(CreatureRules.CreatureSize(w, c))
        + Combat.ForkClassRules.AbilityCheckPenalty(c);

    /// <summary>A holder who wins the opposed check holds the target; ties go to the creature that was attacked. Rolls of 0 are rolled here.</summary>
    public bool Begin(Creature holder, Creature target, int holderRoll = 0, int heldRoll = 0)
    {
        if (holder == target || holder.IsDead || target.IsDead || holder.Area == null || holder.Area != target.Area) return false;
        if (!Tabletop(_world) || _byHeld.ContainsKey(target.Id) || IsHolding(holder) || HolderOf(holder) != null) return false;
        int mine = (holderRoll > 0 ? holderRoll : Random.Shared.Next(1, 21)) + Bonus(_world, holder);
        int theirs = (heldRoll > 0 ? heldRoll : Random.Shared.Next(1, 21)) + Bonus(_world, target);
        if (mine <= theirs) { Say(holder, "You fail to grab your opponent."); return false; }
        var fx = _world.System<EffectSystem>();
        foreach (var c in new[] { holder, target })
            fx.Apply(new Effect { Type = NwRules.EffectEntangle, Tag = HoldTag, Creator = holder.Id }, EffectConstants.Of(_world).Permanent, c, 0);
        _byHeld[target.Id] = new Hold { Holder = holder, Held = target, NextRound = _world.Time + RoundSeconds };
        Say(holder, "You grab your opponent!");
        Say(target, "You are grabbed!");
        return true;
    }

    /// <summary>Lets go: the holder releases, or the held creature breaks free.</summary>
    public void Release(Creature c, bool brokeFree = false)
    {
        var hold = _byHeld.Values.FirstOrDefault(h => h.Holder == c || h.Held == c);
        if (hold == null) return;
        _byHeld.Remove(hold.Held.Id);
        var fx = _world.System<EffectSystem>();
        foreach (var x in new[] { hold.Holder, hold.Held }) fx.RemoveWhere(x, e => e.Type == NwRules.EffectEntangle && e.Tag == HoldTag && e.Creator == hold.Holder.Id);
        Say(hold.Held, brokeFree ? "You break free of the grapple." : "Your opponent lets you go.");
        Say(hold.Holder, brokeFree ? "Your opponent breaks free of your grapple." : "You let your opponent go.");
    }

    /// <summary>The held creature's own try to get free (Escape Artist's modifier if it has the skill and it is better than the grapple check).</summary>
    public bool TryEscape(Creature held, int escapeBonus = int.MinValue, int heldRoll = 0, int holderRoll = 0)
    {
        if (!_byHeld.TryGetValue(held.Id, out var hold)) return false;
        int theirs = (heldRoll > 0 ? heldRoll : Random.Shared.Next(1, 21)) + Math.Max(Bonus(_world, held), escapeBonus);
        int mine = (holderRoll > 0 ? holderRoll : Random.Shared.Next(1, 21)) + Bonus(_world, hold.Holder);
        if (theirs <= mine) return false;
        Release(held, brokeFree: true);
        return true;
    }

    /// <summary>One round of a hold: the held creature tries to break free, else the holder crushes for 1d3 + Strength.</summary>
    public void Round(Creature held, int heldRoll = 0, int holderRoll = 0, int damageRoll = 0)
    {
        if (!_byHeld.TryGetValue(held.Id, out var hold)) return;
        int escape = int.MinValue;
        var skills = _world.System<Skills.SkillSystem>();
        if (skills.Added("EscapeArtist") is var row and >= 0 && skills.Rank(held, row) is var rank and >= 0) escape = rank;
        if (TryEscape(held, escape, heldRoll, holderRoll)) return;
        int hurt = Math.Max(1, (damageRoll > 0 ? damageRoll : Random.Shared.Next(1, 4)) + CreatureRules.Modifier(hold.Holder.Abilities[NwRules.AbilityStr]));
        HitPoints.Damage(_world, held, hold.Holder.Id, hurt, 1);
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => x.Locals.Objects.ContainsKey(RequestLocal)).ToList())
        {
            uint id = c.Locals.Objects[RequestLocal];
            c.Locals.Objects.Remove(RequestLocal);
            if (_world.Get(id) is Creature target) Begin(c, target);
        }
        foreach (var hold in _byHeld.Values.ToList())
        {
            if (!_byHeld.ContainsKey(hold.Held.Id)) continue;
            var (a, b) = (hold.Holder, hold.Held);
            if (a.IsDestroyed || b.IsDestroyed || a.IsDead || b.IsDead || a.Area == null || a.Area != b.Area
                || Vector3.Distance(a.Position, b.Position) > Reach || Combat.CombatVision.Helpless(a))
            { Release(a); continue; }
            if (_world.Time >= hold.NextRound) { hold.NextRound = _world.Time + RoundSeconds; Round(b); }
        }
    }

    void Say(Creature c, string text) { if (c.IsPC) _world.Output?.SendMessage(c, text); }
}
