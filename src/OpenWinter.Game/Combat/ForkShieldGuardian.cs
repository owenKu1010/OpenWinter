using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The shield guardian and its amulet (request 431, MM p.222, tabletop rules only). The crafting line binds them: the amulet's int local
/// <see cref="GolemLocal"/> is the guardian's object id and the guardian's int <see cref="AmuletLocal"/> the amulet's.
/// <list type="bullet">
/// <item>Whoever wears the amulet (in an equipment slot) is its wearer: the guardian serves them (they become its master), and about once a
/// second, idle and fighting no one, it walks to them, or is brought to their side from another area. An amulet that is not worn leaves it
/// where it is.</item>
/// <item>Told to guard (the guard-me command), a guardian within reach of its wearer makes every attack on them a point harder by 2; it also
/// closes in on the wearer even in a fight.</item>
/// <item>Shield other (<see cref="Shield"/>): while the wearer is within 100 feet of the guardian, half of each kind of damage the wearer
/// would take is taken by the guardian instead (no AC or save bonus). It ends when either goes too far, or the guardian dies.</item>
/// <item>Spell storing (<see cref="Store"/>, <see cref="Release"/>): one spell of up to 4th level, kept until a script lets it go at a target,
/// when the guardian may be given another.</item>
/// <item>No amulet to be found (it was destroyed): the guardian does nothing (no walking, no attacking) until an amulet whose
/// <see cref="GolemLocal"/> names it exists, which it then picks up as its own again.</item>
/// </list>
/// </summary>
public sealed class ForkShieldGuardian : IWorldSystem
{
    public const string GolemLocal = "OW_SG_GOLEM", AmuletLocal = "OW_SG_AMULET", ShareLocal = "OW_SG_SHARE", WardLocal = "OW_SG_WARD",
        SpellLocal = "OW_SG_SPELL", SpellLevelLocal = "OW_SG_SPELL_CL", SpellDcLocal = "OW_SG_SPELL_DC", StoppedLocal = "OW_SG_STOPPED";
    public const float ShareFeet = 100f, FeetToMetres = 0.3048f, GuardReach = 2.5f;
    public const int MaxStoredLevel = 4;
    const float Interval = 1f;
    readonly World _world;
    float _wait;

    public ForkShieldGuardian(World world) { _world = world; }

    static uint IdOf(GameObject o, string local) => o.Locals.Ints.TryGetValue(local, out int v) ? unchecked((uint)v) : GameObject.InvalidId;
    static void SetId(GameObject o, string local, uint id) { o.Locals.Ints[local] = unchecked((int)id); o.Locals.Touch(local); }

    public static bool IsGuardian(Creature c) => c.Locals.Ints.ContainsKey(AmuletLocal);

    /// <summary>The amulet bound to the guardian: the one it names, else one that names it (and from then on it is that one).</summary>
    public static Item? AmuletOf(World w, Creature golem)
    {
        if (w.Get<Item>(IdOf(golem, AmuletLocal)) is { } named) return named;
        foreach (var o in w.AllObjects)
            if (o is Item { IsDestroyed: false } item && item.Locals.Ints.TryGetValue(GolemLocal, out int g) && unchecked((uint)g) == golem.Id)
            {
                SetId(golem, AmuletLocal, item.Id);
                return item;
            }
        return null;
    }

    /// <summary>Who wears the guardian's amulet, or null.</summary>
    public static Creature? WearerOf(World w, Creature golem) =>
        AmuletOf(w, golem) is { } amulet && w.Get<Creature>(amulet.Possessor) is { IsDestroyed: false } c && InventorySystem.SlotOf(c, amulet) >= 0 ? c : null;

    /// <summary>The guardian beside this creature that has been told to guard it, or null.</summary>
    static Creature? Guarding(World w, Creature wearer)
    {
        foreach (uint id in wearer.Society.Associates)
            if (w.Get<Creature>(id) is { IsDead: false } g && IsGuardian(g) && g.Area == wearer.Area
                && g.Society.LastAssociateCommand == AssociateService.CommandGuardMaster && Dist(g, wearer) <= GuardReach) return g;
        return null;
    }

    static float Dist(GameObject a, GameObject b) =>
        System.Numerics.Vector2.Distance(new(a.Position.X, a.Position.Y), new(b.Position.X, b.Position.Y));

    /// <summary>What a guardian beside its wearer takes off an attacker's roll against them: 2, else 0.</summary>
    public static int GuardPenalty(World w, AttackContext a) =>
        a.Target is Creature t && ForkClassRules.Pnp(w) && t.Society.Associates.Count > 0 && Guarding(w, t) != null ? 2 : 0;

    /// <summary>Shield other: the wearer's damage, half of each kind going to the guardian. Returns what the wearer takes.</summary>
    public static IReadOnlyDictionary<int, int> Divert(World w, Creature wearer, uint damager, IReadOnlyDictionary<int, int> byType)
    {
        if (!wearer.Locals.Ints.ContainsKey(WardLocal) || !ForkClassRules.Pnp(w)) return byType;
        if (w.Get<Creature>(IdOf(wearer, WardLocal)) is not { IsDead: false } golem || golem.Area != wearer.Area
            || Dist(golem, wearer) > ShareFeet * FeetToMetres || golem.Locals.Ints.GetValueOrDefault(ShareLocal) == 0)
        {
            Unshield(w, wearer);
            return byType;
        }
        var half = new Dictionary<int, int>();
        var rest = new Dictionary<int, int>();
        foreach (var (type, amount) in byType)
        {
            int take = amount > 0 ? amount / 2 : 0;
            if (take > 0) half[type] = take;
            rest[type] = amount - take;
        }
        if (half.Count > 0) HitPoints.Damage(w, golem, damager, half);
        return rest;
    }

    static void Unshield(World w, Creature wearer)
    {
        if (w.Get<Creature>(IdOf(wearer, WardLocal)) is { } golem) { golem.Locals.Ints.Remove(ShareLocal); golem.Locals.Touch(ShareLocal); }
        wearer.Locals.Ints.Remove(WardLocal);
        wearer.Locals.Touch(WardLocal);
    }

    /// <summary>
    /// Starts or ends shield other for the guardian. 1 now on (or off), 0 it can't (no wearer, too far, a guardian that isn't one, or dead),
    /// -1 classic rules.
    /// </summary>
    public static int Shield(World w, Creature golem, bool on)
    {
        if (!ForkClassRules.Pnp(w)) return -1;
        if (!IsGuardian(golem) || golem.IsDead) return 0;
        if (WearerOf(w, golem) is not { } wearer)
        {
            return on ? 0 : 1;
        }
        if (!on) { Unshield(w, wearer); return 1; }
        if (golem.Area != wearer.Area || Dist(golem, wearer) > ShareFeet * FeetToMetres) return 0;
        golem.Locals.Ints[ShareLocal] = 1;
        golem.Locals.Touch(ShareLocal);
        SetId(wearer, WardLocal, golem.Id);
        return 1;
    }

    /// <summary>
    /// Keeps a spell (up to 4th level) in the guardian for later. 1 stored, 0 it already holds one or the spell is above 4th level,
    /// -1 classic rules, -2 not a guardian.
    /// </summary>
    public static int Store(World w, Creature golem, int spell, int casterLevel, int saveDc)
    {
        if (!ForkClassRules.Pnp(w)) return -1;
        if (!IsGuardian(golem)) return -2;
        if (golem.Locals.Ints.GetValueOrDefault(SpellLocal) != 0 || spell < 0 || w.Resources.TwoDA("spells").GetInt(spell, "Innate", 99) > MaxStoredLevel) return 0;
        golem.Locals.Ints[SpellLocal] = spell + 1;
        golem.Locals.Ints[SpellLevelLocal] = Math.Max(1, casterLevel);
        golem.Locals.Ints[SpellDcLocal] = saveDc;
        foreach (var n in new[] { SpellLocal, SpellLevelLocal, SpellDcLocal }) golem.Locals.Touch(n);
        return 1;
    }

    /// <summary>The guardian lets its kept spell go at the target. 1 cast, 0 it holds none or the target isn't there, -1 classic rules, -2 not a guardian.</summary>
    public static int Release(World w, Creature golem, GameObject? target)
    {
        if (!ForkClassRules.Pnp(w)) return -1;
        if (!IsGuardian(golem)) return -2;
        int spell = golem.Locals.Ints.GetValueOrDefault(SpellLocal) - 1;
        if (spell < 0 || target == null || target.IsDestroyed || golem.IsDead) return 0;
        var info = new SpellCastInfo
        {
            SpellId = spell, CasterLevel = golem.Locals.Ints.GetValueOrDefault(SpellLevelLocal, 1), SaveDC = golem.Locals.Ints.GetValueOrDefault(SpellDcLocal),
            SpellLevel = w.Resources.TwoDA("spells").GetInt(spell, "Innate", 0), Target = target.Id, TargetLocation = target.Location,
        };
        golem.Locals.Ints.Remove(SpellLocal);
        golem.Locals.Touch(SpellLocal);
        w.System<SpellSystem>().RunImpact(golem, info);
        return 1;
    }

    public void Step(float dt)
    {
        if ((_wait -= dt) > 0) return;
        _wait = Interval;
        if (!ForkClassRules.Pnp(_world)) return;
        foreach (var o in _world.AllObjects.ToList())
            if (o is Creature { IsDead: false, IsDestroyed: false } golem && IsGuardian(golem) && !golem.IsPC) Tend(golem);
    }

    void Tend(Creature golem)
    {
        if (AmuletOf(_world, golem) == null)
        {
            // The amulet is gone: it stands still and fights no one until a new one names it.
            golem.Locals.Ints[StoppedLocal] = 1;
            if (golem.Actions.Count > 0) golem.Actions.Clear();
            Movement.Stop(golem);
            return;
        }
        golem.Locals.Ints.Remove(StoppedLocal);
        if (WearerOf(_world, golem) is not { } wearer) return;
        if (golem.Master != wearer.Id) AssociateService.Add(_world, wearer, golem, golem.AssociateType == AssociateService.None ? AssociateService.Henchman : golem.AssociateType);
        if (golem.Locals.Ints.GetValueOrDefault(ShareLocal) != 0 && (golem.Area != wearer.Area || Dist(golem, wearer) > ShareFeet * FeetToMetres)) Unshield(_world, wearer);
        if (golem.Area != wearer.Area)
        {
            if (!golem.InCombat && wearer.Area != null) _world.Jump(golem, new Location(wearer.Area.Id, wearer.Position, wearer.FacingDegrees), teleport: false);
            return;
        }
        bool guarding = golem.Society.LastAssociateCommand == AssociateService.CommandGuardMaster;
        bool idle = golem.Actions.Count == 0 && !golem.InCombat;
        if ((idle || guarding) && Dist(golem, wearer) > (guarding ? 2f : 4f) && !golem.Actions.Any(a => a is MoveAction { TargetObject: var t } && t == wearer.Id))
            golem.Actions.Insert(0, new MoveAction { TargetObject = wearer.Id, Range = 1.5f, Run = true });
    }
}
