using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Confusion under the tabletop rules (request 114; PHB p.212, XPH p.112): instead of the statescripts.2da script, the
/// engine rolls d% for the confused creature on each heartbeat (once a round), player or not:
/// 01-10 attack the one who confused it (the effect's creator), 11-20 act normally, 21-50 babble (do nothing),
/// 51-70 flee from the one who confused it, 71-100 attack the nearest creature. When the creator isn't there to attack
/// or flee from, the creature attacks the nearest one instead. One that was attacked since its last turn attacks its attacker instead of rolling (PHB p.210). The roll is left on the creature's local int
/// <see cref="RollLocal"/> for scripts. The classic rules keep the original's script.
/// </summary>
public static class ForkConfusion
{
    /// <summary>Creature int: this round's d% roll (1-100), 0 when it isn't confused.</summary>
    public const string RollLocal = "OW_CONFUSION_ROLL", AttackerLocal = "OW_CONFUSION_ATTACKER";

    /// <summary>
    /// Request 114: a confused creature that is attacked attacks its attacker on its next turn, as long as it is still confused
    /// (PHB p.210; the table's roll is skipped that turn). Called as an attack is resolved; the attacker is kept in a creature int.
    /// </summary>
    public static void NoteAttacked(World w, Creature target, Creature attacker)
    {
        if (target == attacker || !ForkClassRules.Pnp(w) || !target.Effects.Any(e => e.Type == CombatK.EffectConfused)) return;
        target.Locals.Ints[AttackerLocal] = (int)attacker.Id;
    }

    /// <summary>What the confused creature does this round.</summary>
    public enum Choice { AttackCreator, Normal, Babble, Flee, AttackNearest }

    public static Choice Of(int roll) => roll switch
    {
        <= 10 => Choice.AttackCreator,
        <= 20 => Choice.Normal,
        <= 50 => Choice.Babble,
        <= 70 => Choice.Flee,
        _ => Choice.AttackNearest,
    };

    /// <summary>
    /// The confused creature's turn under the tabletop rules. False under the classic rules (the state script runs);
    /// true when the engine has acted for it.
    /// </summary>
    public static bool Act(World w, Creature c)
    {
        if (!ForkClassRules.Pnp(w)) return false;
        var confusion = c.Effects.LastOrDefault(e => e.Type == CombatK.EffectConfused);
        if (confusion == null) return false;
        var combat = w.System<CombatSystem>();
        if (c.Locals.Ints.Remove(AttackerLocal, out int by) && w.Get<Creature>((uint)by) is { IsDead: false, IsDestroyed: false } hitter && hitter != c && hitter.Area == c.Area && c.Area != null)
        {
            c.Locals.Ints.Remove(RollLocal);
            ActionQueues.Clear(w, c);
            c.Actions.Add(new AttackAction { Target = hitter.Id });
            return true;
        }
        int roll = combat.Dice.Roll(100);
        c.Locals.Ints[RollLocal] = roll;
        var choice = Of(roll);
        var creator = w.Get<Creature>(confusion.Creator) is { IsDead: false } k && k != c && k.Area == c.Area && c.Area != null ? k : null;
        if (choice is Choice.AttackCreator or Choice.Flee && creator == null) choice = Choice.AttackNearest;
        if (choice == Choice.Normal) return true;
        ActionQueues.Clear(w, c);
        switch (choice)
        {
            case Choice.AttackCreator:
                c.Actions.Add(new AttackAction { Target = creator!.Id });
                break;
            case Choice.Flee:
                c.Actions.Add(new MoveAction { TargetObject = creator!.Id, Run = true, Range = 40, Away = true });
                break;
            case Choice.AttackNearest:
                if (Nearest(c) is { } near) c.Actions.Add(new AttackAction { Target = near.Id });
                break;
        }
        return true;
    }

    /// <summary>Request 597 item 7: a creature with this local is never picked as "the nearest creature" of a confused one (a psicrystal servant for Mind Shatter).</summary>
    public const string IgnoreLocal = "OW_CONFUSION_IGNORE";

    public static Creature? Nearest(Creature c)
    {
        Creature? best = null;
        float bestD = float.MaxValue;
        if (c.Area == null) return null;
        foreach (var o in c.Area.Objects)
        {
            if (o is not Creature other || other == c || other.IsDead || other.IsDestroyed || other.Locals.Ints.GetValueOrDefault(IgnoreLocal) != 0) continue;
            float d = System.Numerics.Vector3.DistanceSquared(c.Position, other.Position);
            if (d < bestD) { bestD = d; best = other; }
        }
        return best;
    }
}
