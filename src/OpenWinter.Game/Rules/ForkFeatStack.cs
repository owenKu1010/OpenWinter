using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 637 item 2 (Complete Mage p.43, the heritage feats' Fey Skin and Fiendish Resistance; tabletop rules only):
/// damage reduction and energy resistance a feat gives by how many feats the creature holds, which add to what its race,
/// subtype and class give and not to what spells and items give. Rows of fork_feat_stack.2da: Feat, Kind (DR or Resist),
/// Type (Resist: Acid Cold Fire Electrical Sonic), Bypass (DR: what overcomes it, such as coldiron), Base, PerFeat,
/// CountPrereq (the feats counted: those whose PREREQFEAT1 or PREREQFEAT2 is that feat). The amount is Base + PerFeat x count.
/// The result is the row's amount plus the best class or race source (the class table, fork_resist, and effects whose tag holds
/// <see cref="ClassSourceTag"/>); the larger of that and anything else applies as usual.
/// </summary>
public static class ForkFeatStack
{
    public const string Table = "fork_feat_stack", ClassSourceTag = "OW_CLASS_SOURCE";

    /// <summary>The feats the creature holds that name <paramref name="prereq"/> as a prerequisite.</summary>
    public static int Count(World w, Creature c, int prereq)
    {
        var feats = w.Resources.TwoDA("feat");
        return c.Feats.Distinct().Count(f => feats.GetInt(f, "PREREQFEAT1", -1) == prereq || feats.GetInt(f, "PREREQFEAT2", -1) == prereq);
    }

    static IEnumerable<(int Row, int Amount)> Rows(World w, Creature c, string kind)
    {
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!t.Get(i, "Kind").Equals(kind, StringComparison.OrdinalIgnoreCase) || !CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) continue;
            int amount = t.GetInt(i, "Base", 0) + t.GetInt(i, "PerFeat", 0) * Count(w, c, t.GetInt(i, "CountPrereq", -1));
            if (amount > 0) yield return (i, amount);
        }
    }

    /// <summary>The stacked damage reduction against this blow, or 0 when no row gives any.</summary>
    public static int Reduction(World w, GameObject o, ReductionBlow blow)
    {
        if (o is not Creature c || !ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA(Table);
        int own = 0;
        foreach (var (row, amount) in Rows(w, c, "DR"))
            if (ReductionBypass.Parse(t.Get(row, "Bypass")) is { } bypass && blow.StoppedBy(bypass)) own = Math.Max(own, amount);
        if (own == 0) return 0;
        int ofClass = Math.Max(ForkReduction.OfClass(w, c, blow), ForkReduction.Innate(w, c, blow));
        foreach (var e in c.Effects)
            if (e.Type == EffectConstants.Of(w)["EFFECT_TYPE_DAMAGE_REDUCTION"] && e.Tag.Contains(ClassSourceTag, StringComparison.Ordinal) && blow.StoppedBy(e))
                ofClass = Math.Max(ofClass, e.Ints[0]);
        return own + ofClass;
    }

    /// <summary>The stacked resistance to a damage type, or 0 when no row gives any.</summary>
    public static int Resistance(World w, GameObject o, int damageType)
    {
        if (o is not Creature c || !ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA(Table);
        int own = 0;
        foreach (var (row, amount) in Rows(w, c, "Resist"))
            if ((ForkSneak.Type(t.Get(row, "Type")) & damageType) != 0) own = Math.Max(own, amount);
        if (own == 0) return 0;
        int ofClass = ForkClassRules.FeatResistance(w, c, damageType);
        foreach (var e in c.Effects)
            if (e.Type == EffectConstants.Of(w)["EFFECT_TYPE_DAMAGE_RESISTANCE"] && e.Tag.Contains(ClassSourceTag, StringComparison.Ordinal) && (e.Ints[0] & damageType) != 0)
                ofClass = Math.Max(ofClass, e.Ints[1]);
        return own + ofClass;
    }
}
