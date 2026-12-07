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
/// dies or is helpless, leaves the area or gets more than 4 m apart (<see cref="ReachLocal"/>). A player held may use Escape Artist at once
/// (<see cref="Skills.SkillSystem"/>); the holder releases by trying to Escape. The holder always crushes here: the
/// choices of a round (pin, drag, ...) belong to PRC8's own grapple, which every character has on its radial menu and
/// which paralyses both sides. The two systems never hold the same creature (<see cref="PrcLocal"/>), and this one
/// carries out what PRC8's scripts can't: the radial choices of a paralysed grappler (<see cref="Choose"/>) and moving
/// both of them (<see cref="Drag"/>). It also gives netted creatures their tries (<see cref="NetWeapon"/>).
/// Where the tabletop grapple of <see cref="Combat.CombatSystem.GrappleReplaced"/> is in use, the holds are that one's
/// (several on one creature, pins, a choice with each attack) and this class only passes the questions on.
/// </summary>
public sealed class GrappleSystem : IWorldSystem
{
    public const string HoldTag = "OW_GRAPPLE", RequestLocal = "OW_GRAPPLE_REQ";
    public const double RoundSeconds = 6.0;
    /// <summary>
    /// PRC8's own grapple (prc_inc_combmove) marks both sides with this local; a hold of this system sets it too (and
    /// the mark, so that it only takes back what it set).
    /// </summary>
    public const string PrcLocal = "IsGrappled", PrcTargetLocal = "GrappleTarget", PrcMarkLocal = "OW_GRAPPLE_MARK";
    /// <summary>Set by prc_grapple on a grappler who won the check to drag (the object dragged), and the spot chosen.</summary>
    public const string DragLocal = "OW_GRAPPLE_DRAG", DragToLocal = "OW_GRAPPLE_TO";
    /// <summary>
    /// Set by a script on a creature that lets go of a weapon in hand (a tripper with a spiked chain): dropped at once. PRC8's
    /// ForcePutDown starts its put-down action over every second, which a player's takes longer than.
    /// </summary>
    public const string DropLocal = "OW_DROP_WEAPON";
    /// <summary>The same for a creature whose weapon is knocked out of its hand (PRC8's DoDisarm); the two differ in what it is told.</summary>
    public const string DisarmLocal = "OW_DISARM_WEAPON";
    /// <summary>On a creature held in PRC8's grapple that chose to pin its holder instead of trying to get free: the holder. Read by prc_grapple.</summary>
    public const string HeldPinLocal = "OW_HELD_PIN";
    const int FeatImprovedGrapple = 2804;
    const float Reach = 4f, Interval = 0.5f, MetresPerFoot = 0.3048f;
    /// <summary>
    /// Creature int local on the one asking for a grapple (request 710): how many feet apart a grapple it starts by script may
    /// be before it ends (a chain devil's chains); never less than the usual 4 m.
    /// </summary>
    public const string ReachLocal = "OW_GRAPPLE_REACH_FT";

    sealed class Hold { public required Creature Holder, Held; public double NextRound; public float Reach; }

    readonly World _world;
    readonly Dictionary<uint, Hold> _byHeld = new();
    float _wait;
    double _nextNets;

    public GrappleSystem(World world) { _world = world; }

    static bool Tabletop(World w) => w.Pnp(PnpRule.Grapple);

    Combat.CombatSystem Fights => _world.System<Combat.CombatSystem>();
    /// <summary>The tabletop grapple of the maneuvers has the holds.</summary>
    bool Replaced => Fights.GrappleReplaced;

    public Creature? HolderOf(Creature held) => _byHeld.TryGetValue(held.Id, out var h) ? h.Holder : Fights.GrappleHolderOf(held);
    public Creature? HeldBy(Creature holder) => _byHeld.Values.FirstOrDefault(h => h.Holder == holder)?.Held ?? Fights.GrappleHeldBy(holder);
    public bool IsHolding(Creature c) => HeldBy(c) != null;

    /// <summary>The size modifier of a grapple check: tiny -8, small -4, medium 0, large +4, huge +8, gargantuan +12, colossal +16.</summary>
    public static int SizeModifier(int size) => size switch { <= 1 => -8, 2 => -4, 4 => 4, 5 => 8, 6 => 12, >= 7 => 16, _ => 0 };

    /// <summary>The grapple check's modifier: base attack bonus, Strength modifier and size.</summary>
    public static int Bonus(World w, Creature c) =>
        CreatureRules.BaseAttackBonus(w, c) + CreatureRules.Modifier(c.Abilities[NwRules.AbilityStr]) + SizeModifier(CreatureRules.CreatureSize(w, c))
        + (OwnsImprovedGrapple(w, c) ? 4 : 0) + Combat.ForkClassRules.AbilityCheckPenalty(c);

    /// <summary>PRC8's Improved Grapple, if the module has it at its row: +4 to grapple checks.</summary>
    static bool OwnsImprovedGrapple(World w, Creature c) =>
        w.Resources.TwoDA("feat").Get(FeatImprovedGrapple, "LABEL") == "ImprovedGrapple" && CreatureRules.OwnsFeat(w, c, FeatImprovedGrapple);

    /// <summary>A holder who wins the opposed check holds the target; ties go to the creature that was attacked. Rolls of 0 are rolled here.</summary>
    public bool Begin(Creature holder, Creature target, int holderRoll = 0, int heldRoll = 0)
    {
        if (holder == target || holder.IsDead || target.IsDead || holder.Area == null || holder.Area != target.Area) return false;
        // Asked for by a script after its touch attack hit: no touch, no attack of opportunity.
        // The holder's own fork_grab row goes with it (a constricting tail).
        float reach = Math.Max(Reach, holder.Locals.Ints.GetValueOrDefault(ReachLocal) * MetresPerFoot);
        if (Replaced)
        {
            if (!Fights.GrappleAttempt(holder, target, 0, 1f, Fights.GrabAsked(holder))) return false;
            Fights.HoldFrom(holder, target, reach);
            return true;
        }
        if (!Tabletop(_world) || _byHeld.ContainsKey(target.Id) || IsHolding(holder) || HolderOf(holder) != null) return false;
        Unmark(holder); Unmark(target);   // a mark without a hold is left over from a save
        if (holder.Locals.Ints.GetValueOrDefault(PrcLocal) != 0 || target.Locals.Ints.GetValueOrDefault(PrcLocal) != 0) return false;
        int mine = (holderRoll > 0 ? holderRoll : Random.Shared.Next(1, 21)) + Bonus(_world, holder);
        int theirs = (heldRoll > 0 ? heldRoll : Random.Shared.Next(1, 21)) + Bonus(_world, target);
        if (mine <= theirs) { Say(holder, "You fail to grab your opponent."); return false; }
        var fx = _world.System<EffectSystem>();
        foreach (var c in new[] { holder, target })
            fx.Apply(new Effect { Type = NwRules.EffectEntangle, Tag = HoldTag, Creator = holder.Id }, EffectConstants.Of(_world).Permanent, c, 0);
        foreach (var c in new[] { holder, target }) { c.Locals.Ints[PrcLocal] = 1; c.Locals.Ints[PrcMarkLocal] = 1; }
        _byHeld[target.Id] = new Hold { Holder = holder, Held = target, NextRound = _world.Time + RoundSeconds, Reach = reach };
        Say(holder, "You grab your opponent!");
        Say(target, "You are grabbed!");
        return true;
    }

    /// <summary>Lets go: the holder releases, or the held creature breaks free.</summary>
    public void Release(Creature c, bool brokeFree = false)
    {
        var hold = _byHeld.Values.FirstOrDefault(h => h.Holder == c || h.Held == c);
        if (hold == null) { if (brokeFree) Fights.EndGrapple(c, "escape"); else Fights.ReleaseGrapple(c); return; }
        _byHeld.Remove(hold.Held.Id);
        var fx = _world.System<EffectSystem>();
        foreach (var x in new[] { hold.Holder, hold.Held })
        {
            fx.RemoveWhere(x, e => e.Type == NwRules.EffectEntangle && e.Tag == HoldTag && e.Creator == hold.Holder.Id);
            Unmark(x);
        }
        Say(hold.Held, brokeFree ? "You break free of the grapple." : "Your opponent lets you go.");
        Say(hold.Holder, brokeFree ? "Your opponent breaks free of your grapple." : "You let your opponent go.");
    }

    static void Unmark(Creature c)
    {
        if (c.Locals.Ints.Remove(PrcMarkLocal)) c.Locals.Ints.Remove(PrcLocal);
    }

    static readonly string[] ChoiceScripts = { "prc_grappleend", "zh_grap_pin", "zh_grap_drag", "zh_grap_auto" };

    /// <summary>
    /// A grappler's radial choice (stop, pin, drag, automatic), carried out at once: PRC8's grapple paralyses the grappler,
    /// who could never get to a queued action. False when the spell isn't such a choice or the character isn't grappling.
    /// </summary>
    public bool Choose(Creature c, int spell, Location location)
    {
        if (Replaced)
        {
            // Not grappling: left to the feat, which says so.
            if (Combat.ForkManeuvers.GrappleOptionOf(Combat.ForkManeuvers.KindOf(_world, -1, spell)) is not { } option || !Fights.InGrapple(c)) return false;
            return Fights.ChooseGrapple(c, option, location.Area == c.Area?.Id ? location.Position : null);
        }
        string script = _world.Resources.TwoDA("spells").Get(spell, "ImpactScript").ToLowerInvariant();
        if (!ChoiceScripts.Contains(script)) return false;
        if (IsHolding(c))
        {
            if (script != ChoiceScripts[0]) return false;
            Release(c);
            return true;
        }
        if (c.Locals.Ints.GetValueOrDefault(PrcLocal) == 0) return false;
        if (script != ChoiceScripts[0] && !Tabletop(_world)) return false;
        if (script != ChoiceScripts[0] && PrcHolderOf(c) is { } holder)   // the held side: pin the holder, or try to get free
        {
            if (script == "zh_grap_pin") { c.Locals.Objects[HeldPinLocal] = holder.Id; Say(c, "You will try to pin your opponent."); }
            else if (script == "zh_grap_auto") { c.Locals.Objects.Remove(HeldPinLocal); Say(c, "You will try to break free."); }
            else Say(c, "You can't drag your opponent while you are held.");
            return true;
        }
        if (script == "zh_grap_drag")
        {
            if (c.Area == null || location.Area != c.Area.Id) return false;
            c.Locals.Locations[DragToLocal] = location;
        }
        _world.Scripts?.Run(script, c.Id);
        return true;
    }

    /// <summary>The creature that holds this one in PRC8's grapple: only the holder remembers the other side.</summary>
    Creature? PrcHolderOf(Creature c) =>
        c.Area?.Objects.OfType<Creature>().FirstOrDefault(o => o != c && !o.IsDead && o.Locals.Ints.GetValueOrDefault(PrcLocal) != 0
            && o.Locals.Objects.TryGetValue(PrcTargetLocal, out uint held) && held == c.Id);

    /// <summary>
    /// Moves a grappler and the creature it holds straight toward a spot, at most half the grappler's speed (one move in a
    /// round). False when the ground doesn't let both through.
    /// </summary>
    public bool Drag(Creature holder, Creature held, Vector3 to) =>
        holder.Area != null && holder.Area == held.Area && Vector3.Distance(holder.Position, held.Position) <= Reach && MoveTogether(holder, new[] { held }, to);

    /// <summary>Moves a creature and everyone it drags the same step toward a spot, at most half its speed. False when the ground stops any of them.</summary>
    public bool MoveTogether(Creature lead, IReadOnlyCollection<Creature> others, Vector3 to)
    {
        var way = new Vector2(to.X - lead.Position.X, to.Y - lead.Position.Y);
        float length = way.Length();
        if (length < 0.05f) return false;
        var step = way / length * MathF.Min(length, CreatureRules.LandSpeedFeet(_world, lead) / 2f * MetresPerFoot);
        var landings = new List<(Creature, Vector3)>();
        foreach (var c in others.Prepend(lead))
        {
            if (Landing(c, step) is not { } at) return false;
            landings.Add((c, at));
        }
        foreach (var (c, at) in landings) Place(c, at);
        return true;
    }

    /// <summary>Pulls a held creature after the one holding it, to where that stands. False when the way isn't open.</summary>
    public bool Bring(Creature held, Vector3 to)
    {
        var way = new Vector2(to.X - held.Position.X, to.Y - held.Position.Y);
        float length = way.Length();
        if (length < 1f || Landing(held, way / length * (length - 1f)) is not { } at) return false;
        Place(held, at);
        return true;
    }

    void Place(Creature c, Vector3 at)
    {
        c.Position = at;
        c.Area!.CreatureGrid.Update(c);
        _world.MarkChanged(c);
    }

    Vector3? Landing(Creature c, Vector2 step)
    {
        var ground = CreatureRules.GroundFor(_world, c);
        var end = c.Position + new Vector3(step, 0);
        if (ground.ClosedDoorBetween(c.Position, end, Movement.MaxStep) != 0 || ground.Trace(c.Position, end, Movement.MaxStep) < 0.999f) return null;
        // The whole way is open, so its end is ground at whatever height the slope leads to.
        return ground.GroundHeight(end.X, end.Y, c.Position.Z, 2f) is { } z ? end with { Z = z } : null;
    }

    void Dragged(Creature holder)
    {
        uint id = holder.Locals.Objects[DragLocal];
        holder.Locals.Objects.Remove(DragLocal);
        if (!Tabletop(_world) || holder.IsDead || _world.Get(id) is not Creature held || held.IsDead
            || holder.Locals.Ints.GetValueOrDefault(PrcLocal) == 0 || holder.Locals.Objects.GetValueOrDefault(PrcTargetLocal) != id
            || !holder.Locals.Locations.TryGetValue(DragToLocal, out var to) || to.Area != holder.Area?.Id) return;
        if (!_world.System<Combat.CombatSystem>().MayBeMoved(held, holder)) return;
        Say(holder, Drag(holder, held, to.Position) ? "You drag your opponent along." : "You can't drag your opponent there.");
    }

    /// <summary>The held creature's own try to get free (Escape Artist's modifier if it has the skill and it is better than the grapple check).</summary>
    public bool TryEscape(Creature held, int escapeBonus = int.MinValue, int heldRoll = 0, int holderRoll = 0)
    {
        if (!_byHeld.TryGetValue(held.Id, out var hold)) return Fights.GrappleEscape(held, 0, standard: true, out _, escapeBonus);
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
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => x.Locals.Objects.ContainsKey(DragLocal)).ToList()) Dragged(c);
        LoseWeapons(DropLocal, "You drop your weapon rather than fall.");
        LoseWeapons(DisarmLocal, "Your weapon is knocked out of your hand.");
        // ponytail: one shared beat for every netted creature; give each its own clock if the timing ever matters.
        Fights.GrappleStep();
        if (_world.Time >= _nextNets)
        {
            _nextNets = _world.Time + RoundSeconds;
            Fights.RestoreForceGrapples();   // a hold by force is saved with the one held
            // Any other hold isn't: what a loaded game still carries of one (the mark, the entanglement) goes.
            foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => x.Locals.Ints.ContainsKey(PrcMarkLocal)).ToList())
            {
                if (_byHeld.ContainsKey(c.Id) || IsHolding(c) || Fights.InGrapple(c)) continue;
                Unmark(c);
                _world.System<EffectSystem>().RemoveWhere(c, e => e.Type == NwRules.EffectEntangle && e.Tag == HoldTag);
            }
            var skills = _world.System<Skills.SkillSystem>();
            int row = skills.Added("EscapeArtist");
            if (Tabletop(_world))
                foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => !x.IsPC && !x.IsDead && NetWeapon.IsNetted(x)).ToList())
                    NetWeapon.TryFree(_world, c, row >= 0 && skills.Rank(c, row) is var rank and >= 0 ? rank : int.MinValue);
        }
        foreach (var hold in _byHeld.Values.ToList())
        {
            if (!_byHeld.ContainsKey(hold.Held.Id)) continue;
            var (a, b) = (hold.Holder, hold.Held);
            if (a.IsDestroyed || b.IsDestroyed || a.IsDead || b.IsDead || a.Area == null || a.Area != b.Area
                || Vector3.Distance(a.Position, b.Position) > hold.Reach || Combat.CombatVision.Helpless(a))
            { Release(a); continue; }
            if (_world.Time >= hold.NextRound) { hold.NextRound = _world.Time + RoundSeconds; Round(b); }
        }
    }

    void LoseWeapons(string local, string text)
    {
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => x.Locals.Objects.ContainsKey(local)).ToList())
        {
            uint id = c.Locals.Objects[local];
            c.Locals.Objects.Remove(local);
            if (_world.Get<Item>(id) is not { } weapon || c.Equipment.GetValueOrDefault(EquipSlot.RightHand) != weapon) continue;
            _world.System<Combat.CombatSystem>().Disarm(c, weapon);
            Say(c, text);
        }
    }

    void Say(Creature c, string text) { if (c.HasPlayer) _world.Output?.SendMessage(c, text); }
}
