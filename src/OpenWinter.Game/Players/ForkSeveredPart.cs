using System.Numerics;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Players;

/// <summary>
/// Request 677 item D (CM Crawling Eye, Disembodied Hand; tabletop rules): an eye or a hand leaves its owner and is a small creature of its own: a copy of the owner (its levels, abilities and skills) with armour class 20,
/// 2 or 5 hit points, Hide and Move Silently equal to the caster level, at a fraction of the size. The player takes control of it as of a companion (the view goes with it; the owner's body stands by) and gives it back
/// the same way. While it is out the owner's maximum hit points are 2 or 5 less. It goes back when it is within 2 metres of its owner (a move action). Destroyed, it takes 1d4 hours to grow back: the hit points
/// stay lost until then and it can't be sent out again; an owner that lost an eye is dazzled for that long. The hand takes the weapon its owner held in that hand with it, and gives it back.
/// </summary>
public static class ForkSeveredPart
{
    public const int Eye = 0, Hand = 1;
    static readonly string[] Names = ["EYE", "HAND"];
    static readonly int[] HitPoints = [2, 5];
    static readonly string[] Titles = ["之眼", "之手"];
    /// <summary>On the part: its owner (object), and which it is (int: 1 eye, 2 hand).</summary>
    public const string OwnerLocal = "OW_SEVERED_OWNER", KindLocal = "OW_SEVERED_KIND";
    /// <summary>On the owner, followed by EYE or HAND: the part (object), and that it is still missing (int).</summary>
    public const string PartPrefix = "OW_SEVERED_", MissingPrefix = "OW_SEVERED_MISSING_";
    const string WeaponLocal = "OW_SEVERED_WEAPON", RegrowTag = "OW_REGROW_";
    const int ArmorClassOfPart = 20;
    const float Reach = 2f;

    static string Source(int kind) => "severed/" + Names[kind].ToLowerInvariant();
    static bool Regrowing(Creature c, int kind) => c.Effects.Any(e => e.Tag == RegrowTag + Names[kind]);

    public static Creature? PartOf(World w, Creature owner, int kind) =>
        kind is Eye or Hand && owner.Locals.Objects.TryGetValue(PartPrefix + Names[kind], out uint id) && w.Get<Creature>(id) is { IsDestroyed: false } part
        && part.Locals.Ints.GetValueOrDefault(KindLocal) == kind + 1 ? part : null;

    public static Creature? OwnerOf(World w, Creature part) =>
        part.Locals.Ints.GetValueOrDefault(KindLocal) != 0 && part.Locals.Objects.TryGetValue(OwnerLocal, out uint id) ? w.Get<Creature>(id) : null;

    public static bool CanSever(World w, Creature owner, int kind) =>
        kind is Eye or Hand && ForkRaceGaps.Tabletop(w) && !owner.IsDead && owner.Area != null && FamiliarPossession.SessionOf(owner) != null && !ForkPartyControlled(owner)
        && PartOf(w, owner, kind) == null && owner.Locals.Ints.GetValueOrDefault(MissingPrefix + Names[kind]) == 0 && !Regrowing(owner, kind);

    // a companion a player happens to drive is not its owner's own character
    static bool ForkPartyControlled(Creature c) => FamiliarPossession.Driven(c);

    /// <summary>Sends the part out beside its owner. <paramref name="appearance"/> (appearance.2da) below 0: the owner's own, made small.</summary>
    public static Creature? Sever(World w, Creature owner, int kind, int casterLevel, int appearance = -1)
    {
        if (!CanSever(w, owner, kind)) return null;
        var at = owner.Position + new Vector3(MathF.Cos(owner.Facing), MathF.Sin(owner.Facing), 0) * 0.8f;
        var where = new Location(owner.Area!.Id, at, owner.Facing * 180f / MathF.PI);
        if (w.Inventory.CopyObject(owner, where, null, "OW_SEVERED_" + Names[kind], copyLocalState: false) is not Creature part) return null;
        foreach (var item in part.Equipment.Values.Concat(part.Inventory).ToList()) w.Destroy(item);
        part.Equipment.Clear();
        part.Inventory.Clear();
        part.Gold = 0;
        part.Scripts.Clear();
        part.Faction = owner.Faction;
        // the owner's own numbers, whatever its template says
        part.Classes.Clear();
        foreach (var k in owner.Classes) part.Classes.Add(new CreatureClass { Class = k.Class, Level = k.Level });
        part.Feats.Clear();
        foreach (int feat in owner.Feats) part.Feats.Add(feat);
        Array.Copy(owner.Abilities, part.Abilities, Math.Min(owner.Abilities.Length, part.Abilities.Length));
        part.Name = new Aurora.Formats.LocString(owner.DisplayName(w.Resources.Talk) + Titles[kind]);
        if (appearance >= 0) part.AppearanceType = appearance;
        else ForkLook.SetTransform(w, part, 10, kind == Eye ? 0.15f : 0.25f);   // OBJECT_VISUAL_TRANSFORM_SCALE
        part.Locals.Ints[KindLocal] = kind + 1;
        part.Locals.Objects[OwnerLocal] = owner.Id;
        foreach (int skill in new[] { Society.PerceptionSystem.SkillHide, Society.PerceptionSystem.SkillMoveSilently })
            if (skill < part.Skills.Length) part.Skills[skill] = (byte)Math.Clamp(casterLevel, 0, 127);

        var k2 = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        int ac = CreatureRules.ArmorClass(w, part).Total;
        if (ac != ArmorClassOfPart)
        {
            var e = new Effect { Type = k2[ac < ArmorClassOfPart ? "EFFECT_TYPE_AC_INCREASE" : "EFFECT_TYPE_AC_DECREASE"], SubType = k2.Supernatural };
            e.Ints[0] = Math.Abs(ArmorClassOfPart - ac);
            e.Ints[1] = NwRules.AcDodge;
            effects.Apply(e, k2.Permanent, part, 0);
        }
        int full = HitPoints[kind];
        part.HitPointOffset += full - CreatureRules.MaxHitPoints(w, part);
        CreatureRules.SyncHitPoints(w, part);
        part.MaxHitPoints = part.CurrentHitPoints = full;

        if (kind == Hand && owner.Equipment.TryGetValue(EquipSlot.RightHand, out var weapon) && w.Inventory.Unequip(owner, weapon, force: true))
        {
            if (w.Inventory.MoveTo(weapon, part, merge: false, force: true) is { } carried)
            {
                part.Locals.Objects[WeaponLocal] = carried.Id;
                w.Inventory.Equip(part, carried, EquipSlot.RightHand, force: true);
            }
        }
        owner.Locals.Objects[PartPrefix + Names[kind]] = part.Id;
        owner.Locals.Ints[MissingPrefix + Names[kind]] = 1;
        ForkBonuses.Grant(w, owner, Source(kind), "HP", "untyped", -HitPoints[kind], "Keep");
        w.MarkChanged(owner);
        w.MarkChanged(part);
        return part;
    }

    /// <summary>The owner's player takes control of the part (the view goes with it).</summary>
    public static bool Control(World w, Creature owner, int kind) =>
        PartOf(w, owner, kind) is { IsDead: false } part && FamiliarPossession.SessionOf(owner) is { } session && w.System<FamiliarPossession>().ControlCompanion(session, part);

    public static bool CanRejoin(World w, Creature owner, Creature part) =>
        OwnerOf(w, part) == owner && !part.IsDead && !owner.IsDead && part.Area != null && part.Area == owner.Area && Vector3.Distance(part.Position, owner.Position) <= Reach;

    /// <summary>The part is back where it belongs.</summary>
    public static bool Rejoin(World w, Creature owner, Creature part)
    {
        if (!CanRejoin(w, owner, part)) return false;
        int kind = part.Locals.Ints[KindLocal] - 1;
        Gone(w, owner, part);
        Restore(w, owner, kind);
        return true;
    }

    // control goes home, what it carried goes back to the owner, and the creature goes
    static void Gone(World w, Creature owner, Creature part)
    {
        w.System<FamiliarPossession>().ReleaseControl(part);
        foreach (var item in part.Equipment.Values.Concat(part.Inventory).ToList())
        {
            bool held = part.Locals.Objects.GetValueOrDefault(WeaponLocal, GameObject.InvalidId) == item.Id;
            if (part.Equipment.ContainsValue(item)) w.Inventory.Unequip(part, item, force: true);
            if (w.Inventory.MoveTo(item, owner, merge: false, force: true) is { } back && held && !owner.Equipment.ContainsKey(EquipSlot.RightHand) && !part.IsDead)
                w.Inventory.Equip(owner, back, EquipSlot.RightHand, force: true);
        }
        w.Destroy(part);
    }

    static void Restore(World w, Creature owner, int kind)
    {
        owner.Locals.Objects.Remove(PartPrefix + Names[kind]);
        owner.Locals.Ints.Remove(MissingPrefix + Names[kind]);
        ForkBonuses.Revoke(w, owner, Source(kind));
        w.MarkChanged(owner);
    }

    static void Destroyed(World w, Creature owner, Creature part, int kind, int hours)
    {
        Gone(w, owner, part);
        owner.Locals.Objects.Remove(PartPrefix + Names[kind]);
        var k = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        float seconds = hours * w.Clock.MinutesPerHour * 60f;
        Effect Lasting(Effect e)
        {
            e.SubType = k.Supernatural;
            e.Tag = RegrowTag + Names[kind];
            effects.Apply(e, k.Temporary, owner, seconds);
            return e;
        }
        var marker = new Effect { Type = k.Icon };
        marker.Ints[0] = 0;
        Lasting(marker);
        if (kind == Eye)
        {
            // dazzled: -1 on attack rolls and on Search and Spot
            var attack = new Effect { Type = k["EFFECT_TYPE_ATTACK_DECREASE"] };
            attack.Ints[0] = 1;
            attack.Ints[1] = Combat.CombatK.AttackBonusMisc;
            Lasting(attack);
            foreach (int skill in new[] { Society.PerceptionSystem.SkillSpot })
            {
                var spot = new Effect { Type = k["EFFECT_TYPE_SKILL_DECREASE"] };
                spot.Ints[0] = skill;
                spot.Ints[1] = 1;
                Lasting(spot);
            }
        }
        if (owner.HasPlayer || FamiliarPossession.SessionOf(owner) != null) w.Output?.SendMessage(owner, "你的" + (kind == Eye ? "蠕行之眼" : "无形之手") + "被摧毁了，要 " + hours + " 小时才能长回来。");
    }

    /// <summary>Once a second: a destroyed part starts to grow back, and one that has grown back (or is lost for good) gives the hit points back.</summary>
    public static void Poll(World w)
    {
        foreach (var owner in FamiliarPossession.Players(w).ToList())
            for (int kind = Eye; kind <= Hand; kind++)
            {
                if (owner.Locals.Ints.GetValueOrDefault(MissingPrefix + Names[kind]) == 0) continue;
                var part = PartOf(w, owner, kind);
                if (part is { IsDead: true }) Destroyed(w, owner, part, kind, Random.Shared.Next(1, 5));
                else if (part == null && !Regrowing(owner, kind)) Restore(w, owner, kind);
            }
    }

    /// <summary>The player's own character behind whoever it is driving, and the part a request means.</summary>
    static (Creature? Owner, Creature? Part) Meant(Request r)
    {
        var owner = r.Player.Player is { FamiliarMaster: { } master } ? master : r.Player;
        int kind = r.Int("kind");
        return (owner, kind is Eye or Hand ? PartOf(r.World, owner, kind) : null);
    }

    [ClientRequest("part-control")]
    static void ControlRequest(Request r)
    {
        var (owner, part) = Meant(r);
        if (owner != null && part != null) Control(r.World, owner, r.Int("kind"));
    }

    [ClientRequest("part-rejoin")]
    static void RejoinRequest(Request r)
    {
        var (owner, part) = Meant(r);
        if (owner == null || part == null) return;
        if (!CanRejoin(r.World, owner, part)) { r.World.Output?.SendMessage(r.Player, "它要回到你身边（2 米内）才能接回。"); return; }
        if (Combat.TurnEconomy.Spend(r.World, r.Player, Combat.TurnEconomy.Move)) Rejoin(r.World, owner, part);
    }

    /// <summary>SeverPart: pushes the owner, which (0 eye, 1 hand), the caster level, the appearance (-1: the owner's, small); pops the part, or OBJECT_INVALID.</summary>
    [NwnxFunc("OpenWinter", "SeverPart")]
    static void SeverCall(NwnxCall n)
    {
        int appearance = n.PopInt(), level = n.PopInt(), kind = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } owner && Sever(n.World, owner, kind, level, appearance) is { } part ? part.Id : GameObject.InvalidId);
    }
}
