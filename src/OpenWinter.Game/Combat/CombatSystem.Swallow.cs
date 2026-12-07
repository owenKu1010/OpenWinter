using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Swallow Whole (request 231; MM p.211 purple worm, p.214 remorhaz, p.313 "Swallow Whole"). A creature with the local
/// int <see cref="SwallowLocal"/> = n (at least 1) swallows a creature at least n sizes smaller that it grabbed: in the
/// tabletop grapple, its first choice of a round (left to Auto) is a grapple check to swallow what it holds; any
/// script may also swallow with OW_Swallow, with no check. Inside, the victim (its local object
/// <see cref="SwallowedByLocal"/> = the swallower):
/// <list type="bullet">
/// <item>stays where the swallower is, out of every grapple;</item>
/// <item>takes the damage of <see cref="SwallowDamageLocal"/> (bludgeoning) and <see cref="SwallowDamage2Local"/> (of
/// <see cref="SwallowType2Local"/>, acid by default) every round, dice strings like 2d8+12;</item>
/// <item>can't be attacked from outside and attacks nobody but its swallower, in melee only, against
/// <see cref="SwallowArmorLocal"/> (10 when unset); the damage of its hits with a light slashing or piercing weapon (a
/// natural one counts) adds up, and at <see cref="SwallowCutLocal"/> (a tenth of the swallower's hit points when unset)
/// it cuts its way out. The hole closes behind it: the next one starts again from 0;</item>
/// <item>casts as usual (the Concentration of being swallowed is the module's business).</item>
/// </list>
/// The swallower holds <see cref="SwallowHoldLocal"/> Medium creatures (four Small for one Medium, one Large for four
/// Medium; unset: two of the size below its own). It spits out everyone inside when it dies or is gone, and a victim
/// whose swallower is not found after loading a game is let out. Both rule sets.
/// </summary>
public sealed partial class CombatSystem
{
    public const string SwallowLocal = "OW_SWALLOW";
    public const string SwallowDamageLocal = "OW_SWALLOW_DAMAGE";
    public const string SwallowDamage2Local = "OW_SWALLOW_DAMAGE2";
    public const string SwallowType2Local = "OW_SWALLOW_TYPE2";
    public const string SwallowArmorLocal = "OW_SWALLOW_AC";
    public const string SwallowCutLocal = "OW_SWALLOW_CUT";
    public const string SwallowHoldLocal = "OW_SWALLOW_HOLD";
    /// <summary>Swallower int: non-zero = engulfing (MM3 mud golem) instead of swallowing whole: see <see cref="Engulf"/>.</summary>
    public const string SwallowEngulfLocal = "OW_ENGULF";
    /// <summary>
    /// Request 780: <see cref="SwallowEngulfLocal"/> 2 is the ice beast's engulfing (Frostburn): one victim at a time, pinned inside
    /// (<see cref="EngulfPinLocal"/>), taking the swallow damage each round; to get out it first breaks the pin and then the grapple,
    /// a grapple check or Escape Artist if that is better.
    /// </summary>
    public const int EngulfPinning = 2;
    public const string EngulfPinLocal = "OW_ENGULF_PINNED";
    /// <summary>Swallower int: non-zero = whoever is inside has no air (the mud golem); the victim counts its breath in <see cref="SwallowBreathLocal"/>.</summary>
    public const string SwallowSuffocateLocal = "OW_SWALLOW_SUFFOCATE", SwallowBreathLocal = "OW_SWALLOW_BREATH";
    /// <summary>Victim local object: who swallowed it (set and cleared by the engine).</summary>
    public const string SwallowedByLocal = "OW_SWALLOWED_BY";
    /// <summary>Victim local int: how much of the way out it has cut so far.</summary>
    public const string SwallowCutDoneLocal = "OW_SWALLOW_CUT_DONE";
    const int DamageAcid = 16;
    const int MediumSizeUnits = 16;

    /// <summary>Who swallowed <paramref name="c"/>, or null.</summary>
    public Creature? SwallowedBy(Creature c) =>
        c.Locals.Objects.TryGetValue(SwallowedByLocal, out uint id) && _world.Get(id) is Creature s && s != c ? s : null;

    /// <summary>Everyone inside <paramref name="swallower"/>.</summary>
    public IEnumerable<Creature> Swallowed(Creature swallower) =>
        _world.System<ForkSwallowSystem>().Inside.Select(id => _world.Get(id)).OfType<Creature>()
            .Where(v => v.Locals.Objects.GetValueOrDefault(SwallowedByLocal) == swallower.Id).ToList();

    /// <summary>Room a creature takes in a gut: a Tiny one 1, Small 4, Medium 16, Large 64...</summary>
    static int SizeUnits(int size) => (int)Math.Pow(4, Math.Clamp(size, 1, 8) - 1);

    /// <summary>Why <paramref name="c"/> can't swallow <paramref name="v"/> now, or null when it can.</summary>
    public string? SwallowRefusal(Creature c, Creature v)
    {
        int by = c.Locals.Ints.GetValueOrDefault(SwallowLocal);
        if (by <= 0) return "It can't swallow.";
        if (c == v || c.IsDead || v.IsDead || HitPoints.IsDead(v) || c.Area == null || v.Area != c.Area) return "Not there.";
        if (SwallowedBy(c) != null || SwallowedBy(v) != null) return "Already swallowed.";
        if (v.Size > c.Size - by) return "Too big to swallow.";
        int room = c.Locals.Ints.TryGetValue(SwallowHoldLocal, out int hold) ? hold * MediumSizeUnits : 2 * SizeUnits(c.Size - 1);
        if (Swallowed(c).Sum(x => SizeUnits(x.Size)) + SizeUnits(v.Size) > room) return "Its gut is full.";
        if (c.Locals.Ints.GetValueOrDefault(SwallowEngulfLocal) == EngulfPinning && Swallowed(c).Any()) return "It holds one already.";
        return null;
    }

    /// <summary>Swallows <paramref name="v"/> at once (no check). False when it can't.</summary>
    public bool Swallow(Creature c, Creature v)
    {
        if (SwallowRefusal(c, v) != null) return false;
        EndGrapple(v, "swallow");
        v.Locals.Objects[SwallowedByLocal] = c.Id;
        v.Locals.Ints.Remove(SwallowCutDoneLocal);
        v.Locals.Ints.Remove(SwallowBreathLocal);
        if (c.Locals.Ints.GetValueOrDefault(SwallowEngulfLocal) == EngulfPinning) v.Locals.Ints[EngulfPinLocal] = 1;
        else v.Locals.Ints.Remove(EngulfPinLocal);
        Movement.Stop(v);
        _world.System<ForkSwallowSystem>().Take(v);
        PlaceInside(v, c);
        TellBoth(c, v, "Swallowed whole.");
        return true;
    }

    /// <summary>The swallower's first choice of a round: a grapple check to swallow what it holds. False when it doesn't try.</summary>
    bool TrySwallow(Creature c, Creature foe, int penalty)
    {
        if (SwallowRefusal(c, foe) != null) return false;
        if (GrappleCheck(c, foe, penalty, 0, out int mine, out int theirs)) Swallow(c, foe);
        else TellBoth(c, foe, $"Grapple: not swallowed ({mine} vs. {theirs}).");
        return true;
    }

    /// <summary>Lets <paramref name="v"/> out (cut free, spat out, or the swallower is gone).</summary>
    public void Expel(Creature v)
    {
        var by = SwallowedBy(v);
        v.Locals.Objects.Remove(SwallowedByLocal);
        v.Locals.Ints.Remove(SwallowCutDoneLocal);
        v.Locals.Ints.Remove(SwallowBreathLocal);
        v.Locals.Ints.Remove(EngulfPinLocal);
        _world.System<ForkSwallowSystem>().Drop(v.Id);
        if (by != null) ForkManeuvers.Tell(_world, v, "You are out.");
    }

    internal void PlaceInside(Creature v, Creature c)
    {
        if (v.Area != c.Area || c.Area == null) return;
        if (v.Position == c.Position) return;
        v.Position = c.Position;
        c.Area.CreatureGrid.Update(v);
        _world.MarkChanged(v);
    }

    /// <summary>Every round inside: the swallower's damage.</summary>
    public void Digest(Creature v, Creature c)
    {
        Suffocate(v, c);
        int engulf = c.Locals.Ints.GetValueOrDefault(SwallowEngulfLocal);
        if (engulf != 0 && engulf != EngulfPinning) { Engulf(v, c); return; }
        var byType = new Dictionary<int, int>();
        void Add(string dice, int type)
        {
            int n = RollDice(dice);
            if (n > 0) byType[type] = byType.GetValueOrDefault(type) + n;
        }
        Add(c.Locals.Strings.GetValueOrDefault(SwallowDamageLocal) ?? "", DamageBludgeoning);
        Add(c.Locals.Strings.GetValueOrDefault(SwallowDamage2Local) ?? "", c.Locals.Ints.TryGetValue(SwallowType2Local, out int t2) && t2 > 0 ? t2 : DamageAcid);
        if (byType.Count > 0)
        {
            int dealt = HitPoints.Damage(_world, v, c.Id, byType);
            ForkManeuvers.Tell(_world, v, $"Swallowed: {dealt} damage.");
        }
        if (engulf == EngulfPinning && !HitPoints.IsDead(v)) EngulfStruggle(v, c);
    }

    /// <summary>The pinned victim's try this round: the pin first, the grapple after (a grapple check, or Escape Artist when better).</summary>
    void EngulfStruggle(Creature v, Creature c)
    {
        int check = GrappleBonus(v, escaping: true, foe: c);
        var skills = _world.System<Skills.SkillSystem>();
        if (skills.Added("EscapeArtist") is var row and >= 0 && skills.Rank(v, row) is var rank && rank > check) check = rank;
        bool free = ForkFreeMove.Has(_world, v);
        int mine = Dice.Roll(20) + check, theirs = Dice.Roll(20) + GrappleBonus(c, resisting: true, foe: v);
        bool pinned = v.Locals.Ints.GetValueOrDefault(EngulfPinLocal) != 0;
        if (!free && mine <= theirs) { TellBoth(c, v, $"Grapple: still held inside ({mine} vs. {theirs})."); return; }
        if (pinned && !free)
        {
            v.Locals.Ints.Remove(EngulfPinLocal);
            TellBoth(c, v, $"Grapple: the pin is broken ({mine} vs. {theirs}).");
            return;
        }
        TellBoth(c, v, $"Grapple: escapes the engulfing ({mine} vs. {theirs}).");
        Expel(v);
    }

    /// <summary>
    /// Request 440 (MM3 mud golem, Engulf): with the swallower int <see cref="SwallowEngulfLocal"/> non-zero a round inside is not a fixed
    /// digestion: the engulfer attacks what it holds with its main weapon at +4, and the engulfed can do nothing but try to escape, an opposed
    /// grapple check against the engulfer each round (a win lets it out). Blows at the engulfer are shared (see <see cref="EngulfShare"/>).
    /// </summary>
    void Engulf(Creature v, Creature c)
    {
        if (!ForkClassRules.Pnp(_world) || Creature is not { } r) return;
        if (GrappleCheck(v, c, 0, 0, out int mine, out int theirs))
        {
            TellBoth(c, v, $"Grapple: escapes the engulfing ({mine} vs. {theirs}).");
            Expel(v);
            return;
        }
        var a = Rules.Context(c, v, OpportunityWeapon(r, c), false, Dice);
        a.Kind = AttackKind.Opportunity;
        a.Modifier += 4;
        Resolve(a);
    }

    /// <summary>After a hit on an engulfer: half the damage goes to the creature it holds instead (the first one inside) and the engulfer is healed that much.</summary>
    void EngulfShare(AttackOutcome o)
    {
        if (!o.Hit || o.Dealt <= 0 || o.Context.Target is not Creature c || c.Locals.Ints.GetValueOrDefault(SwallowEngulfLocal) is 0 or EngulfPinning) return;
        if (SwallowedBy(o.Context.Attacker) == c) return;
        if (Swallowed(c).FirstOrDefault() is not { } v) return;
        int half = o.Dealt / 2;
        if (half <= 0) return;
        HitPoints.Heal(_world, c, half);
        HitPoints.Damage(_world, v, o.Context.Attacker.Id, half, DamageBludgeoning);
    }

    /// <summary>
    /// Request 440 (MM3 mud golem: "a swallowed creature has no air to breathe and may drown", DMG p.304): when the swallower has the int
    /// <see cref="SwallowSuffocateLocal"/> non-zero, a victim that needs air holds its breath for <see cref="CreatureRules.BreathRounds"/> rounds
    /// (twice its Constitution), then makes a Constitution check each round, DC 10 and 1 more each time, and drowns on a failure
    /// (as in deep water). The count is the victim's own <see cref="SwallowBreathLocal"/>, cleared when it comes out.
    /// </summary>
    void Suffocate(Creature v, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(SwallowSuffocateLocal) == 0 || !CreatureRules.NeedsBreath(_world, v)) return;
        int breath = v.Locals.Ints[SwallowBreathLocal] = v.Locals.Ints.GetValueOrDefault(SwallowBreathLocal) + 1;
        int over = breath - CreatureRules.BreathRounds(_world, v);
        if (breath == 1) ForkManeuvers.Tell(_world, v, "Swallowed: there is no air here, you hold your breath.");
        if (over <= 0) return;
        int roll = Dice.Roll(20) + CreatureRules.Modifier(CreatureRules.AbilityScore(_world, v, NwRules.AbilityCon));
        if (roll >= 9 + over) return;
        ForkManeuvers.Tell(_world, v, "Swallowed: you cannot breathe.");
        _world.System<SwimmingSystem>().Drown(v);
    }

    /// <summary>A dice string: "2d8+12", "8d6", "12" (0 for anything else).</summary>
    int RollDice(string text)
    {
        text = text.Replace(" ", "").ToLowerInvariant();
        if (text.Length == 0) return 0;
        int plus = 0, sign = text.IndexOfAny(new[] { '+', '-' }, 1);
        if (sign > 0)
        {
            if (!int.TryParse(text[sign..], out plus)) return 0;
            text = text[..sign];
        }
        var parts = text.Split('d');
        if (parts.Length == 1) return int.TryParse(parts[0], out int flat) ? Math.Max(0, flat + plus) : 0;
        if (parts.Length != 2 || !int.TryParse(parts[0].Length == 0 ? "1" : parts[0], out int count) || !int.TryParse(parts[1], out int die)) return 0;
        int total = plus;
        for (int i = 0; i < count; i++) total += Dice.Roll(Math.Max(1, die));
        return Math.Max(0, total);
    }

    /// <summary>
    /// Before the roll: an attack that crosses a gut's wall fails (feedback "Swallowed"); one from inside on the
    /// swallower is made against the gut's armour class instead.
    /// </summary>
    bool SwallowBlocks(AttackOutcome o, Creature target)
    {
        var a = o.Context;
        if (a.Attacker is not Creature att || _world.System<ForkSwallowSystem>().Inside.Count == 0) return false;
        var inside = SwallowedBy(att);
        if (inside != null && inside.Locals.Ints.GetValueOrDefault(SwallowEngulfLocal) != 0) { o.Feedback.Add("Swallowed"); return true; }   // an engulfed creature only tries to escape
        if (SwallowedBy(target) is { } engulfer && engulfer == att && engulfer.Locals.Ints.GetValueOrDefault(SwallowEngulfLocal) != 0) return false;
        if (inside == target)
        {
            if (a.Ranged) { o.Feedback.Add("Swallowed"); return true; }
            o.ArmorClass = target.Locals.Ints.TryGetValue(SwallowArmorLocal, out int ac) ? ac : 10;
            return false;
        }
        if (inside != null || SwallowedBy(target) != null) { o.Feedback.Add("Swallowed"); return true; }
        return false;
    }

    /// <summary>After a hit from inside: a light slashing or piercing weapon cuts the way out.</summary>
    void SwallowCut(AttackOutcome o)
    {
        var a = o.Context;
        if (!o.Hit || o.Damage is not { } d || a.Target is not Creature c || SwallowedBy(a.Attacker) != c || Creature is not { } r) return;
        var s = r.Stats(a.Weapon);
        if (a.Weapon == null || s.Type == 2 || !(s.Creature || ForkWeapons.GripOf(_world, a.Attacker, a.Weapon) == ForkSunder.Grip.Light)) return;
        int done = a.Attacker.Locals.Ints.GetValueOrDefault(SwallowCutDoneLocal) + Math.Max(0, d.Total);
        int need = c.Locals.Ints.TryGetValue(SwallowCutLocal, out int cut) && cut > 0 ? cut : Math.Max(1, CreatureRules.MaxHitPoints(_world, c) / 10);
        if (done < need) { a.Attacker.Locals.Ints[SwallowCutDoneLocal] = done; return; }
        o.Feedback.Add("Cut Free");
        Expel(a.Attacker);
    }
}

/// <summary>The clock of <see cref="CombatSystem"/>'s Swallow Whole: keeps victims inside, hurts them each round, lets them out.</summary>
public sealed class ForkSwallowSystem : IWorldSystem
{
    readonly World _world;
    readonly Dictionary<uint, double> _next = new();
    bool _scanned;

    public ForkSwallowSystem(World world) { _world = world; }
    public int Order => 58;

    /// <summary>The ids of the creatures inside someone.</summary>
    public IReadOnlyCollection<uint> Inside => _next.Keys;

    internal void Take(Creature v) => _next[v.Id] = _world.Time + CombatSystem.RoundSeconds;
    internal void Drop(uint id) => _next.Remove(id);

    public void Step(float dt)
    {
        if (!_scanned)
        {
            // After loading a game: whoever is still marked as swallowed.
            _scanned = true;
            foreach (var o in _world.AllObjects.ToList())
                if (o is Creature c && c.Locals.Objects.ContainsKey(CombatSystem.SwallowedByLocal)) _next.TryAdd(c.Id, _world.Time + CombatSystem.RoundSeconds);
        }
        if (_next.Count == 0) return;
        var combat = _world.System<CombatSystem>();
        foreach (var (id, due) in _next.ToList())
        {
            if (_world.Get(id) is not Creature v || v.IsDestroyed) { _next.Remove(id); continue; }
            var by = combat.SwallowedBy(v);
            if (v.IsDead || HitPoints.IsDead(v) || by == null || by.IsDestroyed || by.IsDead || HitPoints.IsDead(by) || by.Area != v.Area)
            {
                combat.Expel(v);
                continue;
            }
            combat.PlaceInside(v, by);
            if (_world.Time < due) continue;
            _next[id] = due + CombatSystem.RoundSeconds;
            combat.Digest(v, by);
        }
    }
}
