using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Extra damage on the next spell that deals damage (both rule sets): the hellbred's Smiting Spell (Heroes of Horror
/// p.102-103: as a free action, the next spell deals class level + Charisma modifier more damage), and the like.
/// <para>
/// The local int <see cref="Local"/> on the caster holds the amount; <see cref="UntilLocal"/>, when set, the rule time in
/// whole seconds after which it is gone (<see cref="Arm"/> sets both from rounds). The first spell of the caster's whose
/// damage passes <see cref="Spells.SpellSystem.AdjustDamage"/> uses it up: for <see cref="Spells.SpellSystem.ContextSeconds"/>
/// after that, the first piece of that spell's damage on each target gets the amount added, of the same damage type as
/// that piece. Healing and damage without a spell don't use it. Request 345: the local string <see cref="NotLocal"/>
/// ("Good;Lawful") makes it not count against creatures of those alignments, whom the spell still reaches. A psionic power is a spell here, so it counts.
/// </para>
/// </summary>
public static class ForkNextSpellDamage
{
    public const string Local = "OW_NEXT_SPELL_DAMAGE", UntilLocal = "OW_NEXT_SPELL_DAMAGE_UNTIL", NotLocal = "OW_NEXT_SPELL_DAMAGE_NOT";
    const double RoundSeconds = 6;

    sealed class Armed
    {
        public uint Creator;
        public int Spell, Amount;
        public string Not = "";
        public double Until;
        public readonly HashSet<uint> Hit = new();
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, List<Armed>> Live = new();

    /// <summary>Sets the amount for the creature's next damaging spell, gone after rounds (0: until used; amount 0 clears).</summary>
    public static void Arm(World w, Creature c, int amount, int rounds)
    {
        if (amount <= 0) { c.Locals.Ints.Remove(Local); c.Locals.Ints.Remove(UntilLocal); c.Locals.Strings.Remove(NotLocal); return; }
        c.Locals.Ints[Local] = amount;
        if (rounds > 0) c.Locals.Ints[UntilLocal] = (int)Math.Ceiling(w.RuleTime + rounds * RoundSeconds);
        else c.Locals.Ints.Remove(UntilLocal);
    }

    /// <summary>The amount waiting for the creature's next damaging spell (0 none, or gone by time).</summary>
    public static int Waiting(World w, GameObject c)
    {
        int amount = c.Locals.Ints.GetValueOrDefault(Local);
        if (amount <= 0) return 0;
        if (c.Locals.Ints.GetValueOrDefault(UntilLocal) is > 0 and var until && w.RuleTime > until)
        {
            c.Locals.Ints.Remove(Local);
            c.Locals.Ints.Remove(UntilLocal);
            if (c is Creature) c.Locals.Strings.Remove(NotLocal);
            return 0;
        }
        return amount;
    }

    /// <summary>The damage to add to one piece of a spell's damage on the target (0 none); arms it on the first.</summary>
    public static int Extra(World w, uint creator, int spell, uint target, double window)
    {
        if (spell < 0) return 0;
        var list = Live.GetOrCreateValue(w);
        list.RemoveAll(a => a.Until <= w.RuleTime);
        var armed = list.Find(a => a.Creator == creator && a.Spell == spell);
        if (armed == null)
        {
            if (w.Get(creator) is not Creature c) return 0;
            int amount = Waiting(w, c);
            if (amount <= 0) return 0;
            c.Locals.Ints.Remove(Local);
            c.Locals.Ints.Remove(UntilLocal);
            armed = new Armed { Creator = creator, Spell = spell, Amount = amount, Until = w.RuleTime + window, Not = c.Locals.Strings.GetValueOrDefault(NotLocal) ?? "" };
            c.Locals.Strings.Remove(NotLocal);
            list.Add(armed);
        }
        if (armed.Not.Length > 0 && Combat.ForkNextAttack.Excluded(armed.Not, w.Get(target))) return 0;   // request 345: not against these alignments
        return armed.Hit.Add(target) ? armed.Amount : 0;
    }
}
