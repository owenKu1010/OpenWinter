using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 340, tabletop rules only. Rake: see <see cref="NaturalWeapons.Rake"/> (creature local string OW_RAKE, a charge's pounce
/// too). Rend (MM "Rend"): when two different natural weapons of the creature hit the same foe in one round, the foe takes
/// the creature local string OW_REND dice (such as 2d6) more, slashing, once a round, plus OW_REND_STR percent of the
/// creature's Strength modifier (150 = one and a half times; none = 0). If any of its natural weapons has the item local
/// int OW_REND_CLAW = 1, only the marked ones count (the claws, not the bite). Rake claws don't count.
/// </summary>
public sealed partial class CombatSystem
{
    public const string RendLocal = "OW_REND", RendStrLocal = "OW_REND_STR", RendClawLocal = "OW_REND_CLAW";

    public sealed class RendState
    {
        public uint Target;
        public readonly HashSet<Item> Claws = new();
        public bool Done;
    }

    void Rend(AttackOutcome o)
    {
        // Attach (request 342): a natural weapon that hurt latches on.
        if (o.Dealt > 0 && !o.Context.Ranged && o.Context.Target is Creature victim && !victim.IsDead)
            ForkAttach.OnHurt(_world, o.Context.Attacker, victim, o.Context.Weapon, o.Context.CreatureWeapon || NaturalWeapons.Is(o.Context.Weapon));
        var a = o.Context;
        var att = a.Attacker;
        if (o.Dealt <= 0 || a.Ranged || a.Weapon == null || a.Target is not Creature t || t.IsDead || att == t || !ForkClassRules.Pnp(_world)) return;
        if (att.Locals.Strings.GetValueOrDefault(RendLocal) is not { Length: > 0 } cell || ForkAging.Dice(cell.Trim()) is not { } dice) return;
        if (!(a.CreatureWeapon || NaturalWeapons.Is(a.Weapon)) && !(Creature?.Weapons(att).CreatureWeapons.Contains(a.Weapon) ?? false)) return;
        if (a.Weapon.Locals.Ints.ContainsKey(NaturalWeapons.RakeMark)) return;
        var claws = Creature?.Weapons(att).CreatureWeapons ?? new List<Item>();
        if (claws.Any(i => i.Locals.Ints.GetValueOrDefault(RendClawLocal) == 1) && a.Weapon.Locals.Ints.GetValueOrDefault(RendClawLocal) != 1) return;
        var s = State(att);
        if (s.Rend == null || s.Rend.Target != t.Id) s.Rend = new RendState { Target = t.Id };
        if (s.Rend.Done) return;
        s.Rend.Claws.Add(a.Weapon);
        if (s.Rend.Claws.Count < 2) return;
        s.Rend.Done = true;
        int amount = 0;
        for (int i = 0; i < Math.Min(dice.Count, 100); i++) amount += a.Dice.Roll(dice.Faces);
        int str = CreatureRules.AbilityModifier(_world, att, NwRules.AbilityStr);
        int pct = att.Locals.Ints.GetValueOrDefault(RendStrLocal);
        if (pct > 0) amount += str * pct / 100;
        if (amount <= 0) return;
        o.Feedback.Add("Rend");
        HitPoints.Damage(_world, t, att.Id, amount, CombatK.DamageSlashing);
    }
}
