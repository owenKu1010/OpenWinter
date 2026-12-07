using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 780 item 8 (web mummy, MM4 "tomb spider"; tabletop rules).
/// <list type="bullet">
/// <item>Adhesive (creature int <see cref="Local"/>: above 1 the DC, 1 for 10 + half its Hit Dice + Strength): a weapon that strikes it in melee
/// sticks to it unless the wielder saves on Reflex; one that struck with a natural weapon or bare hands is held as in a grapple. Pulling free is a
/// Strength check against the same DC: attacking the creature with an empty main hand pulls for the stuck weapon, as does <see cref="Pull"/>.
/// What is stuck goes back to its owner when the creature dies.</item>
/// <item>Brood host (creature string <see cref="BroodLocal"/>, a blueprint): destroyed, a creature of size small or larger lets that creature out,
/// of its faction, a round later.</item>
/// </list>
/// </summary>
public static class ForkAdhesive
{
    public const string Local = "OW_ADHESIVE", BroodLocal = "OW_BROOD", StuckLocal = "OW_STUCK_OWNER";

    static int Dc(World w, Creature host)
    {
        int set = host.Locals.Ints.GetValueOrDefault(Local);
        if (set <= 0 || !ForkClassRules.Pnp(w)) return 0;
        return set > 1 ? set : 10 + host.TotalLevel / 2 + CreatureRules.AbilityModifier(w, host, NwRules.AbilityStr);
    }

    static Item? StuckOn(World w, Creature host, Creature owner) =>
        w.Inventory.Items(host).FirstOrDefault(i => i.Locals.Objects.TryGetValue(StuckLocal, out var id) && id == owner.Id);

    /// <summary>A melee blow landed (<see cref="CombatSystem"/> calls it).</summary>
    public static void Struck(World w, AttackContext a)
    {
        if (a.Ranged || a.Target is not Creature host || a.Attacker == host || a.Attacker.IsDead || host.IsDead) return;
        int dc = Dc(w, host);
        if (dc <= 0) return;
        var combat = w.System<CombatSystem>();
        var c = a.Attacker;
        bool body = a.Unarmed || a.CreatureWeapon || a.Weapon == null || NaturalWeapons.Is(a.Weapon);
        if (combat.SavingThrow(c, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, host) != 0) return;
        if (body)
        {
            if (combat.ForceGrapple(host, c, dc - 10, "sure") == CombatSystem.ManeuverDone)
                ForkManeuvers.Tell(w, c, "你被对方身上的黏网粘住了。");
            return;
        }
        var weapon = a.Weapon!;
        if (!c.Equipment.Values.Contains(weapon)) return;
        weapon.Locals.Objects[StuckLocal] = c.Id;
        if (w.Inventory.MoveTo(weapon, host, merge: false, force: true) == null) { weapon.Locals.Objects.Remove(StuckLocal); return; }
        w.MarkChanged(c);
        ForkManeuvers.Tell(w, c, "你的武器粘在了对方身上。");
    }

    static bool Check(World w, Creature c, int dc) =>
        w.System<CombatSystem>().Dice.Roll(20) + CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr) >= dc;

    static void Back(World w, Item weapon, Creature owner, bool wield)
    {
        weapon.Locals.Objects.Remove(StuckLocal);
        if (w.Inventory.MoveTo(weapon, owner, merge: false, force: true) is not { } got) return;
        if (wield && !owner.Equipment.ContainsKey(EquipSlot.RightHand)) w.Inventory.Equip(owner, got, 4, force: true);   // it was wielded when it stuck
        w.MarkChanged(owner);
    }

    /// <summary>An attack on the creature with nothing in the main hand while a weapon of the attacker's is stuck on it: the attack pulls at it. True when it did.</summary>
    public static bool TakeAttack(World w, Creature c, GameObject target)
    {
        if (target is not Creature host || c.Equipment.ContainsKey(EquipSlot.RightHand) || Dc(w, host) is not (> 0 and var dc) || StuckOn(w, host, c) is not { } weapon) return false;
        bool won = Check(w, c, dc);
        if (won) Back(w, weapon, c, wield: true);
        ForkManeuvers.Tell(w, c, won ? "你把武器拔了下来。" : "你没能把武器拔下来。");
        return true;
    }

    /// <summary>Pulls once at what is stuck: 1 free, 0 still stuck, -1 nothing of this creature's is stuck within 3 m.</summary>
    public static int Pull(World w, Creature c)
    {
        if (c.Area is not { } area) return -1;
        var combat = w.System<CombatSystem>();
        foreach (var host in area.Objects.OfType<Creature>().ToList())
        {
            if (host == c || Dc(w, host) is not (> 0 and var dc) || System.Numerics.Vector3.Distance(host.Position, c.Position) > 3f) continue;
            if (StuckOn(w, host, c) is { } weapon)
            {
                if (!Check(w, c, dc)) return 0;
                Back(w, weapon, c, wield: true);
                return 1;
            }
            if (combat.GrapplingWith(c, host))
            {
                if (!Check(w, c, dc)) return 0;
                return combat.ForceRelease(c, host) ? 1 : -1;
            }
        }
        return -1;
    }

    /// <summary>The creature died: stuck weapons go back, those it holds are let go, and its brood comes out.</summary>
    public static void Died(World w, Creature host)
    {
        if (host.Locals.Ints.GetValueOrDefault(Local) > 0)
        {
            foreach (var item in w.Inventory.Items(host).ToList())
                if (item.Locals.Objects.TryGetValue(StuckLocal, out var id) && w.Get(id) is Creature owner) Back(w, item, owner, wield: false);
            if (host.Area is { } near)
                foreach (var held in near.Objects.OfType<Creature>().ToList()) w.System<CombatSystem>().ForceRelease(held, host);
        }
        if (host.Locals.Strings.GetValueOrDefault(BroodLocal) is not { Length: > 0 } brood || !ForkClassRules.Pnp(w)
            || host.Area is not { } area || CreatureRules.CreatureSize(w, host) < 2) return;
        host.Locals.Strings.Remove(BroodLocal);
        var at = host.Position;
        float facing = host.Facing;
        var faction = w.Factions.FactionOf(host) ?? host.Faction;
        w.After(CombatSystem.RoundSeconds, () =>
        {
            if (Scripting.Functions.ObjectFunctions.Spawn(w, 1, brood, area, at, facing) is not Creature swarm) return;
            CreatureRules.EnsureInit(w, swarm);
            swarm.Faction = faction;
        });
    }

    /// <summary>PullStuck (push the creature; pops 1 free, 0 still stuck, -1 nothing stuck).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "PullStuck")]
    static void PullCall(Nwnx.NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Pull(n.World, c) : -1);
}
