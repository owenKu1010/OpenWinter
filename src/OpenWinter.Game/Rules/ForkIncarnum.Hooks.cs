using System.Globalization;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 630: the incarnum feats a player has to set off (Magic of Incarnum, chapter 3). Acts of fork_meld_act.2da whose Meld is
/// F&lt;feat&gt;, with these shapes: SOULTOUCH (Divine Soultouch: a use of turn undead, one temporary essentia and every receptacle
/// holds one more for a round; Cooldown 6, Action Free), PSIBLADE (Psycarnum Blade: the psionic focus; the next mind blade
/// attack deals the essentia in the feat in d6 more), AUGMENT (Midnight Augmentation: the next augmented power without
/// metapsionics expends the focus and its augmentation costs as many points less as the essentia, never below 1 nor more than
/// the power's level; the first power so manifested is the day's), META (Midnight Metamagic: Spell = the METAMAGIC bit, Flat =
/// the essentia it takes, optional Needs = the metamagic feat; the next spell from a slot that can take it gets it free, and the
/// essentia comes back), INFUSE (Psycarnum Infusion: the focus; shown once for each receptacle, which counts as full for a round).
/// </summary>
public static partial class ForkIncarnum
{
    public const string FullLocal = "OW_INC_FULL", FullUntilLocal = "OW_INC_FULL_UNTIL", BoostUntilLocal = "OW_INC_BOOST_UNTIL",
        PsiBladeLocal = "OW_INC_PSIBLADE", AugmentLocal = "OW_INC_AUGMENT", AugmentPowerLocal = "OW_INC_AUGMENT_POWER",
        MetaLocal = "OW_INC_META_", MetaFeatLocal = "OW_INC_METAFEAT";

    static bool IsHookShape(string shape) => shape is "SOULTOUCH" or "PSIBLADE" or "AUGMENT" or "META" or "INFUSE";

    /// <summary>One more on every capacity while Divine Soultouch lasts.</summary>
    static int SoulBoost(World w, Creature c) => c.Locals.Floats.GetValueOrDefault(BoostUntilLocal) > w.GameTime ? 1 : 0;

    /// <summary>The receptacle Psycarnum Infusion fills now, or "".</summary>
    static string Infused(World w, Creature c) =>
        c.Locals.Floats.GetValueOrDefault(FullUntilLocal) > w.GameTime ? c.Locals.Strings.GetValueOrDefault(FullLocal) ?? "" : "";

    /// <summary>What counts as invested in a receptacle other than a soulmeld.</summary>
    static int Held(World w, Creature c, string container) =>
        Infused(w, c).Equals(container, StringComparison.OrdinalIgnoreCase) ? Math.Max(OtherCapacity(w, c), Others(c).GetValueOrDefault(container))
            : Others(c).GetValueOrDefault(container);

    /// <summary>The receptacles Psycarnum Infusion may choose from.</summary>
    static IEnumerable<string> Receptacles(World w, Creature c) =>
        FeatContainers(w, c).Select(f => f.Container).Concat(ShapedMelds(c).Select(s => MeldOf(w, s.Meld)?.Label ?? "").Where(l => l.Length > 0));

    static ActError UseHook(World w, Creature c, string shape, int row, string label, int essentia, string pick)
    {
        var t = w.Resources.TwoDA(ActTable);
        int feat = int.TryParse(t.Get(row, "Meld").TrimStart('F'), out int f) ? f : -1;
        int bit = 0, cost = 0;
        switch (shape)
        {
            case "SOULTOUCH":
                if (!CreatureRules.HasFeat(w, c, NwRules.FeatTurnUndead, ignoreUses: true) || CreatureRules.RemainingFeatUses(w, c, NwRules.FeatTurnUndead) < 1) return ActError.NoUses;
                break;
            case "PSIBLADE":
                if (essentia <= 0) return ActError.NoEssentia;
                if (!PsionicFocus.Has(c)) return ActError.NoFocus;
                break;
            case "INFUSE":
                if (!Receptacles(w, c).Contains(pick, StringComparer.OrdinalIgnoreCase)) return ActError.NoTarget;
                if (!PsionicFocus.Has(c)) return ActError.NoFocus;
                break;
            case "AUGMENT":
                if (essentia <= 0) return ActError.NoEssentia;
                break;
            case "META":
                bit = t.GetInt(row, "Spell", 0);
                cost = Math.Max(1, t.GetInt(row, "Flat", 1));
                if (bit <= 0) return ActError.NoSuchAct;
                if (t.GetInt(row, "Needs", -1) is >= 0 and var needs && !CreatureRules.HasFeat(w, c, needs, ignoreUses: true)) return ActError.NoSuchAct;
                if ((c.Locals.Ints.GetValueOrDefault(ForkMetaMagic.SuddenLocal) & bit) != 0) return ActError.Cooling;
                int pending = c.Locals.Ints.Where(p => p.Key.StartsWith(MetaLocal, StringComparison.Ordinal)).Sum(p => p.Value);
                if (pending + cost > essentia) return ActError.NoEssentia;
                break;
        }
        if (!TurnEconomy.Spend(w, c, ActionOf(t.Get(row, "Action")))) return ActError.NoAction;
        if (int.TryParse(t.Get(row, "Cooldown"), out int secs) && secs > 0) c.Locals.Strings[LocalActCool + label] = (w.GameTime + secs).ToString(CultureInfo.InvariantCulture);
        else if (t.Get(row, "Cooldown").Equals("DAY", StringComparison.OrdinalIgnoreCase)) c.Locals.Ints[LocalActDay + label] = 1;
        switch (shape)
        {
            case "SOULTOUCH":
                CreatureRules.AdjustFeatUses(w, c, NwRules.FeatTurnUndead, -1);
                c.Locals.Floats[BoostUntilLocal] = (float)(w.GameTime + 6);
                ForkSoulborn.Give(w, c, 1, 6);
                break;
            case "PSIBLADE":
                PsionicFocus.Expend(w, c);
                c.Locals.Ints[PsiBladeLocal] = essentia;
                break;
            case "INFUSE":
                PsionicFocus.Expend(w, c);
                c.Locals.Strings[FullLocal] = pick;
                c.Locals.Floats[FullUntilLocal] = (float)(w.GameTime + 6);
                ApplyBonuses(w, c);
                w.After(6.1, () => { if (!c.IsDestroyed) ApplyBonuses(w, c); }, persist: false);
                break;
            case "AUGMENT":
                c.Locals.Ints[AugmentLocal] = feat;
                break;
            case "META":
                c.Locals.Ints[MetaLocal + bit] = cost;
                c.Locals.Ints[MetaFeatLocal] = feat;
                c.Locals.Ints[ForkMetaMagic.SuddenLocal] = c.Locals.Ints.GetValueOrDefault(ForkMetaMagic.SuddenLocal) | bit;
                c.Locals.Touch(ForkMetaMagic.SuddenLocal);
                break;
        }
        w.MarkChanged(c);
        return ActError.None;
    }

    /// <summary>A spell took these METAMAGIC bits for free: what Midnight Metamagic put in for them returns to the pool.</summary>
    public static void MetaSpent(World w, Creature c, int bits)
    {
        int back = 0;
        for (int bit = 1; bit > 0 && bit <= bits; bit <<= 1)
            if ((bits & bit) != 0 && c.Locals.Ints.Remove(MetaLocal + bit, out int cost)) back += cost;
        if (back == 0) return;
        string name = ContainerOf(c.Locals.Ints.GetValueOrDefault(MetaFeatLocal));
        int left = Others(c).GetValueOrDefault(name) - back;
        if (left > 0) c.Locals.Ints[OtherPrefix + name] = left; else c.Locals.Ints.Remove(OtherPrefix + name);
        c.Locals.Ints.Remove(FeatLockPrefix + name);
        ApplyBonuses(w, c);
        w.MarkChanged(c);
    }

    /// <summary>Points Midnight Augmentation takes off this manifestation's augmentation (0 when it isn't armed or can't).</summary>
    public static int AugmentCut(World w, Creature c, int spell, int level, int augmented)
    {
        int feat = c.Locals.Ints.GetValueOrDefault(AugmentLocal);
        if (feat <= 0 || augmented <= 1 || !Enabled(w) || !PsionicFocus.Has(c)) return 0;
        if (c.Locals.Ints.GetValueOrDefault(AugmentPowerLocal) is > 0 and var chosen && chosen != spell + 1) return 0;
        return Math.Max(0, Math.Min(Math.Min(Held(w, c, ContainerOf(feat)), level), augmented - 1));
    }

    /// <summary>The cheaper augmentation was manifested: the focus goes, and the power is the day's.</summary>
    public static void AugmentUsed(World w, Creature c, int spell)
    {
        PsionicFocus.Expend(w, c);
        c.Locals.Ints.Remove(AugmentLocal);
        c.Locals.Ints[AugmentPowerLocal] = spell + 1;
    }

    /// <summary>The d6s a mind blade attack made now carries (Psycarnum Blade), used up hit or miss.</summary>
    public static int TakePsiBlade(Creature c) => c.Locals.Ints.Remove(PsiBladeLocal, out int dice) ? dice : 0;

    static void HooksRested(Creature c)
    {
        c.Locals.Ints.Remove(AugmentLocal);
        c.Locals.Ints.Remove(AugmentPowerLocal);
        c.Locals.Ints.Remove(PsiBladeLocal);
        foreach (var key in c.Locals.Ints.Keys.Where(x => x.StartsWith(MetaLocal, StringComparison.Ordinal)).ToList())
        {
            if (int.TryParse(key[MetaLocal.Length..], out int bit))
                c.Locals.Ints[ForkMetaMagic.SuddenLocal] = c.Locals.Ints.GetValueOrDefault(ForkMetaMagic.SuddenLocal) & ~bit;
            c.Locals.Ints.Remove(key);
        }
    }
}
