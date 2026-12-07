using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 485 (Eberron Campaign Setting p.20, Monster Manual III "living construct"; tabletop rules only): the tables that say who
/// has light fortification, who does not heal by itself, whose healing spells work by halves, and who goes inert instead of dying.
/// <para><b>fork_fortify.2da</b> (Race Feat Class MinLevel Percent): a creature of the Race (racialtypes row), with the Feat, or with
/// MinLevel levels in the Class (any of those that are filled in) is turned the percent chance of a critical hit or sneak attack
/// becoming an ordinary blow. The best row counts. The Baelnorn's own levels still give theirs (<see cref="BaelnornRules.Fortification"/>);
/// the larger of the two counts.</para>
/// <para><b>fork_heal.2da</b> (Race Feat Class MinLevel Kind Percent, with the spell columns School Descriptor Subschool of <c>fork_magic</c>):
/// Kind NATURAL, the creature recovers no hit points by resting; Kind SPELL, the healing an effect of a spell that matches (no spell column
/// filled in: all of them) gives it is Percent of what it was (50: the "medical" subschool for a warforged; the lowest row counts);
/// Kind INERT, at 0 hit points it is still up (disabled) and from -1 to -9 it is inert: unconscious and helpless, not bleeding, and
/// at its death threshold it dies. A player's character that is dying is held stable at once, a creature of the world falls paralysed
/// (a tagged effect that ends when it is healed to 0 or more or rests).</para>
/// </summary>
public static class ForkConstruct
{
    public const string FortifyTable = "fork_fortify", HealTable = "fork_heal", InertTag = "OW_INERT";
    public const string KindNatural = "NATURAL", KindSpell = "SPELL", KindInert = "INERT";

    static bool On(World w) => Combat.ForkClassRules.Pnp(w);

    /// <summary>Whose the row is: the creature's racial type, the feat or the class levels it names (at least one of them, all that are named).</summary>
    static bool Whose(World w, Creature c, Aurora.Formats.TwoDA t, int r)
    {
        bool named = false;
        if (t.GetInt(r, "Race", -1) is >= 0 and var race) { named = true; if (c.Race != race && ForkRaceOverlay.TraitRace(c) != race) return false; }
        if (t.GetInt(r, "Feat", -1) is >= 0 and var feat) { named = true; if (!CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return false; }
        if (Array.IndexOf(t.Columns, "Class") >= 0 && t.GetInt(r, "Class", -1) is >= 0 and var cls)
        {
            named = true;
            if (CreatureRules.ClassLevel(c, cls) < Math.Max(1, Array.IndexOf(t.Columns, "MinLevel") >= 0 ? t.GetInt(r, "MinLevel", 1) : 1)) return false;
        }
        return named;
    }

    /// <summary>The percent chance (0-100) that a critical hit or sneak attack on this creature is turned.</summary>
    public static int Fortify(World w, Creature c)
    {
        if (!On(w)) return 0;
        int best = BaelnornRules.Fortification(w, c);
        var t = w.Resources.TwoDA(FortifyTable);
        for (int r = 0; r < t.RowCount; r++)
            if (Whose(w, c, t, r)) best = Math.Max(best, Math.Clamp(t.GetInt(r, "Percent", 0), 0, 100));
        return best;
    }

    static IEnumerable<int> Rows(World w, Creature c, string kind)
    {
        if (!On(w)) yield break;
        var t = w.Resources.TwoDA(HealTable);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Kind").Equals(kind, StringComparison.OrdinalIgnoreCase) && Whose(w, c, t, r)) yield return r;
    }

    /// <summary>The creature recovers no hit points by resting (a living construct).</summary>
    public static bool NoNaturalHealing(World w, Creature c) => NoHeal(c) || Rows(w, c, KindNatural).Any();

    /// <summary>Request 734 item 8 (PHB, simulacrum): the creature's integer OW_NO_HEAL: nothing heals it and rest gives back no hit points; its script repairs it.</summary>
    public const string NoHealLocal = "OW_NO_HEAL";

    public static bool NoHeal(Creature c) => c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(NoHealLocal) != 0;

    /// <summary>At exactly 0 hit points an inert-kind creature is disabled: up, but one move or standard action a round (<see cref="Combat.TurnEconomy.Check"/>, one swing); the book has no hit point loss for strenuous acts here, and neither does the engine.</summary>
    public static bool Disabled(World w, Creature c) => !c.IsDead && c.CurrentHitPoints == 0 && Inert(w, c);

    /// <summary>The creature is inert, not dying, from -1 to -9 hit points.</summary>
    public static bool Inert(World w, Creature c) => Rows(w, c, KindInert).Any();

    /// <summary>The row narrows the spells (School, Descriptor or Subschool filled in); an effect with no spell behind it matches only a row that does not.</summary>
    static bool NamesSpells(Aurora.Formats.TwoDA t, int r) => new[] { "School", "Descriptor", "Subschool" }.Any(column => Array.IndexOf(t.Columns, column) >= 0 && !t.IsEmpty(r, column));

    /// <summary>The heal effect as this creature takes it: the amount scaled by the lowest percent of the rows its spell matches.</summary>
    public static Effect Heal(World w, Effect e, GameObject target)
    {
        if (target is not Creature c || e.Ints.Length == 0) return e;
        var t = w.Resources.TwoDA(HealTable);
        int percent = 100;
        foreach (int r in Rows(w, c, KindSpell))
            if (e.SpellId >= 0 ? CreatureRules.SpellMatchesRow(w, w.Get(e.Creator) as Creature, t, r, e.SpellId) : !NamesSpells(t, r))
                percent = Math.Min(percent, Math.Clamp(t.GetInt(r, "Percent", 100), 0, 100));
        if (percent >= 100) return e;
        var copy = e.Clone();
        copy.Ints[0] = copy.Ints[0] * percent / 100;
        return copy;
    }

    /// <summary>A creature of the world at -1 to -9 falls inert (paralysed, its actions dropped); at 0 it is only disabled and stays up.</summary>
    public static void Down(World w, Creature c, bool inert)
    {
        if (!inert) return;
        var fx = w.System<EffectSystem>();
        var k = EffectConstants.Of(w);
        if (!c.Effects.Any(e => e.Tag == InertTag))
            fx.Apply(new Effect { Type = k["EFFECT_TYPE_CUTSCENE_PARALYZE"], SubType = k.Supernatural, Creator = c.Id, Tag = InertTag }, k.Permanent, c, 0);
        ActionQueues.Clear(w, c);
        w.System<Combat.CombatSystem>().Stop(c);
    }

    /// <summary>Healed to 0 or more (or rested): no longer inert.</summary>
    public static void Up(World w, Creature c)
    {
        if (c.Effects.Any(e => e.Tag == InertTag)) w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == InertTag);
    }
}
