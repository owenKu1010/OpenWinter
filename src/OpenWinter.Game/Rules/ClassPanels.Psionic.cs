using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    // The soulknife's ability bits: fork_weaponability.2da's Soulknife column; the soulbow's: its Soulbow column (fork_soulbow before).
    static WeaponAbilities.Set SoulknifeSet(World w) => WeaponAbilities.Of(w, SoulknifeRules.Column);
    static WeaponAbilities.Set SoulbowSet(World w) => WeaponAbilities.Of(w, "Soulbow", "fork_soulbow");

    /// <summary>A number kept on the creature, or on its skin when the creature has lost it (variables don't travel between modules).</summary>
    static int KeptInt(Creature c, string name) =>
        c.Locals.Ints.TryGetValue(name, out int v) ? v : c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour)?.Locals.Ints.GetValueOrDefault(name) ?? 0;

    /// <summary>The labels of the abilities a mask has chosen (English keys from the table's Label column).</summary>
    static string[] AbilityLabels(WeaponAbilities.Set set, int mask)
    {
        var labels = new List<string>();
        for (int bit = 0; bit < set.RowCount && bit < WeaponAbilities.MaxBits; bit++)
            if (set.Chosen(mask, bit)) labels.Add(set.Get(bit, "Label").Replace('_', ' '));
        return labels.ToArray();
    }

    /// <summary>The psychic strike, the soulknife's and the soulbow's alike: charged or not, its dice, and what Knife to the Soul takes.</summary>
    static void Strike(World w, Creature pc, List<PanelRow> rows)
    {
        int dice = SoulknifeRules.StrikeDice(w, pc);
        if (dice <= 0) return;
        var (strike, knife, own) = SoulknifeRules.Locals(w, pc);
        bool charged = pc.Locals.Ints.GetValueOrDefault(strike) != 0;
        rows.Add(charged ? Text("Psychic strike", "Charged: +{0}d8 on your next hit against a creature with a mind", PanelSeverity.Good, dice.ToString())
            : Text("Psychic strike", "Not charged (+{0}d8 once charged)", PanelSeverity.Normal, dice.ToString()));
        if (Has(w, pc, SoulknifeRules.FeatKnifeToTheSoul))
        {
            // The strike holds the setting it was charged with (+1); the next charge takes what is set now.
            int set = own ? (charged ? pc.Locals.Ints.GetValueOrDefault(strike) - 1 : pc.Locals.Ints.GetValueOrDefault(knife)) : pc.Locals.Ints.GetValueOrDefault(knife);
            string value = (set & 3) switch
            {
                1 => "{0} dice given up for {0} points of Intelligence", 2 => "{0} dice given up for {0} points of Wisdom",
                3 => "{0} dice given up for {0} points of Charisma", _ => "",
            };
            int points = Math.Clamp(set >> 2, 0, dice);
            rows.Add(value.Length == 0 || points == 0 ? Text("Knife to the Soul", "Not used: every die is damage")
                : Text("Knife to the Soul", value, PanelSeverity.Normal, points.ToString()));
        }
        if (Has(w, pc, SoulknifeRules.FeatPsychicStrike))
            rows.Add(Action(w, pc, SoulknifeRules.FeatPsychicStrike, "Charge psychic strike", disabled: charged ? "Already charged." : ""));
    }

    /// <summary>
    /// The soulknife: the mind blade's bonus, its shape, the abilities Mind Blade Enhancement put on it (and what they may cost
    /// in all), the psychic strike, and what a null psionics field leaves of it.
    /// </summary>
    public static PanelGroup? Soulknife(World w, Creature pc)
    {
        if (!Has(w, pc, SoulknifeRules.FeatMindBlade)) return null;
        var rows = new List<PanelRow>();
        bool nulled = SoulknifeRules.Nulled(w, pc);
        if (nulled) rows.Add(Text("Null psionics field", "Your mind blade is a plain weapon here: no bonus, no abilities", PanelSeverity.Bad));
        var main = pc.Equipment.GetValueOrDefault(EquipSlot.RightHand);
        bool drawn = SoulknifeRules.IsBlade(w, pc, main) || SoulknifeRules.IsBlade(w, pc, pc.Equipment.GetValueOrDefault(EquipSlot.LeftHand));
        rows.Add(Text("Mind blade", drawn ? "In hand, +{0}" : "Not formed (+{0} once formed)", drawn ? PanelSeverity.Good : PanelSeverity.Normal,
            SoulknifeRules.Bonus(w, pc).ToString()));
        rows.Add(Action(w, pc, SoulknifeRules.FeatMindBlade, drawn ? "Form the mind blade again" : "Form the mind blade"));
        if (Has(w, pc, SoulknifeRules.FeatShape)) rows.Add(Action(w, pc, SoulknifeRules.FeatShape, "Shape the mind blade"));

        int budget = SoulknifeRules.Budget(w, pc);
        if (budget > 0)
        {
            int chosen = SoulknifeRules.Chosen(w, pc);
            var set = SoulknifeSet(w);
            int cost = set.Cost(chosen);
            var labels = AbilityLabels(set, chosen);
            rows.Add(labels.Length == 0 ? Text("Blade abilities", "None chosen ({0} to spend)", PanelSeverity.Warning, budget.ToString())
                : new(PanelRowKind.List, "Blade abilities") { Value = "Worth {0} of {1}", Args = [cost.ToString(), budget.ToString()], Items = labels });
            if (set.HasFlag(chosen, SoulknifeRules.FlagLucky))
                rows.Add(pc.Locals.Ints.GetValueOrDefault(SoulknifeRules.LuckyLocal) != 0 ? Text("Lucky", "Reroll spent until you rest", PanelSeverity.Warning)
                    : Text("Lucky", "One reroll left until you rest", PanelSeverity.Good));
            if (set.HasFlag(chosen, SoulknifeRules.FlagDefending))
                rows.Add(Text("Defending", "+{0} armour class from the blade's bonus", PanelSeverity.Normal, SoulknifeRules.Defending(w, pc).ToString()));
            rows.Add(Action(w, pc, SoulknifeRules.FeatEnhancement, "Choose blade abilities (8 hours)"));
        }
        Strike(w, pc, rows);
        if (Has(w, pc, SoulknifeRules.FeatBladewind)) rows.Add(Action(w, pc, SoulknifeRules.FeatBladewind, "Bladewind"));
        return new("class:soulknife", "Soulknife", rows);
    }

    /// <summary>
    /// The soulbow: the bow of the mind and its arrows' bonus, the abilities chosen for them, what they hold back, the arrows a day
    /// that suppress or dislocate, a phase arrow nocked, and the psychic strike a mind arrow carries.
    /// </summary>
    public static PanelGroup? Soulbow(World w, Creature pc)
    {
        if (!Has(w, pc, SoulbowRules.FeatMindArrow)) return null;
        var rows = new List<PanelRow>();
        var ints = pc.Locals.Ints;
        if (SoulbowRules.Nulled(w, pc)) rows.Add(Text("Null psionics field", "Your bow of the mind is a plain bow here: no bonus, no abilities, no phase arrow", PanelSeverity.Bad));
        bool drawn = SoulbowRules.IsBow(w, pc, pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));
        rows.Add(Text("Bow of the mind", drawn ? "In hand, arrows +{0}" : "Not formed (arrows +{0} once formed)", drawn ? PanelSeverity.Good : PanelSeverity.Normal,
            (SoulbowRules.OwnBonus(w, pc) + SoulbowRules.SoulknifeBonus(w, pc)).ToString()));
        rows.Add(Action(w, pc, SoulbowRules.FeatMindArrow, drawn ? "Form the bow again" : "Form the bow of the mind"));

        int budget = SoulbowRules.Budget(w, pc);
        if (budget > 0)
        {
            int chosen = SoulbowRules.Chosen(w, pc);
            var set = SoulbowSet(w);
            var labels = AbilityLabels(set, chosen);
            rows.Add(labels.Length == 0 ? Text("Arrow abilities", "None chosen ({0} to spend)", PanelSeverity.Warning, budget.ToString())
                : new(PanelRowKind.List, "Arrow abilities") { Value = "Worth {0} of {1}", Args = [set.Cost(chosen).ToString(), budget.ToString()], Items = labels });
            int held = KeptInt(pc, SoulbowRules.HeldLocal);
            if (set.HasFlag(chosen, SoulbowRules.FlagBane) && KeptInt(pc, SoulbowRules.BaneLocal) is > 0 and var bane)
            {
                var races = w.Resources.TwoDA("racialtypes");
                rows.Add(Text("Bane against", "{0}", PanelSeverity.Normal, Tlk(w, races.GetInt(bane - 1, "NamePlural", races.GetInt(bane - 1, "Name", -1)), races.Get(bane - 1, "Label"))));
            }
            if (set.HasFlag(chosen, SoulbowRules.FlagMerciful))
                rows.Add(Text("Merciful", (held & SoulbowRules.HeldMerciful) != 0 ? "Held back: arrows deal lethal damage" : "On: arrows deal nonlethal damage"));
            if (set.HasFlag(chosen, SoulbowRules.FlagLucky))
                rows.Add((held & SoulbowRules.HeldLucky) != 0 ? Text("Lucky", "Held back: the reroll waits", PanelSeverity.Normal)
                    : ints.GetValueOrDefault(SoulbowRules.LuckyLocal) != 0 ? Text("Lucky", "Reroll spent until you rest", PanelSeverity.Warning)
                    : Text("Lucky", "One reroll left until you rest", PanelSeverity.Good));
            if (set.HasFlag(chosen, SoulbowRules.FlagSuppression))
            {
                int used = ints.GetValueOrDefault(SoulbowRules.SuppressLocal);
                rows.Add(new(PanelRowKind.Bar, "Suppression arrows today") { Current = Math.Max(0, SoulbowRules.SuppressionsADay - used), Max = SoulbowRules.SuppressionsADay });
            }
            if (set.HasFlag(chosen, SoulbowRules.FlagDislocator))
            {
                int used = ints.GetValueOrDefault(SoulbowRules.DislocateUsedLocal);
                rows.Add(new(PanelRowKind.Bar, "Dislocator arrows today") { Current = Math.Max(0, SoulbowRules.DislocationsADay - used), Max = SoulbowRules.DislocationsADay });
                if (ints.GetValueOrDefault(SoulbowRules.DislocateLocal) == 1)
                    rows.Add(Text("Next arrow", "Dislocates its target (Will DC {0})", PanelSeverity.Good, SoulbowRules.DislocatorDc.ToString()));
            }
            rows.Add(Action(w, pc, SoulbowRules.FeatArrowEnhancement, "Choose arrow abilities"));
        }
        if (Has(w, pc, SoulbowRules.FeatPhaseArrow))
        {
            int phase = ints.GetValueOrDefault(SoulbowRules.PhaseLocal);
            rows.Add(Text("Phase arrow", phase == 1 ? "Nocked: the next arrow passes through walls and cover" : phase == 2 ? "Spent" : "Not nocked",
                phase == 1 ? PanelSeverity.Good : PanelSeverity.Normal));
            rows.Add(Action(w, pc, SoulbowRules.FeatPhaseArrow, "Phase arrow"));
        }
        Strike(w, pc, rows);
        return new("class:soulbow", "Soulbow", rows);
    }

    /// <summary>
    /// The hunter of the dead: the Scar of Unlife it was made by, smites and turnings left, Sealed Life by the rules in force,
    /// and the lingering undead auras in front of it.
    /// </summary>
    public static PanelGroup? HunterOfTheDead(World w, Creature pc)
    {
        int[] feats = [HunterOfTheDeadRules.FeatSmite, HunterOfTheDeadRules.FeatSpurn, HunterOfTheDeadRules.FeatTrueDeath, HunterOfTheDeadRules.FeatTurning, HunterOfTheDeadRules.FeatSealed];
        if (!feats.Any(f => Has(w, pc, f))) return null;
        var rows = new List<PanelRow>();
        rows.Add(HunterOfTheDeadRules.Scarred(w, pc) ? Text("Scar of Unlife", "Borne", PanelSeverity.Good) : Text("Scar of Unlife", "Not borne"));
        if (Uses(w, pc, HunterOfTheDeadRules.FeatSmite, "Smite Undead left today") is { } smite) rows.Add(smite);
        if (Has(w, pc, HunterOfTheDeadRules.FeatSmite)) rows.Add(Action(w, pc, HunterOfTheDeadRules.FeatSmite, "Smite Undead"));
        if (HunterOfTheDeadRules.TurningUses(w, pc) is > 0 and var turns)
            rows.Add(Text("Extra Turning", "+{0} turn undead a day", PanelSeverity.Normal, turns.ToString()));
        if (Has(w, pc, HunterOfTheDeadRules.FeatSpurn)) rows.Add(Text("Spurn Death's Touch", "Saves against undead's touches and drains are better"));
        if (Has(w, pc, HunterOfTheDeadRules.FeatTrueDeath)) rows.Add(Text("True Death", "Undead you destroy can't rise again"));
        if (Has(w, pc, HunterOfTheDeadRules.FeatSealed))
            rows.Add(Text("Sealed Life", ForkClassRules.Pnp(w) ? "Negative levels go after a day, never made lasting" : "Negative levels don't take hold"));
        var auras = HunterOfTheDeadRules.Lingering(w, pc);
        if (auras.Count > 0) rows.Add(Text("Lingering undead auras ahead", "{0} in sight", PanelSeverity.Warning, auras.Count.ToString()));
        foreach (var (metres, off) in auras.OrderBy(a => a.Metres).Take(4))
            rows.Add(Text("Aura", off >= 0 ? "{0} ft away, {1}° to the left" : "{0} ft away, {1}° to the right", PanelSeverity.Normal,
                (metres * 3.281f).ToString("0"), Math.Abs(off).ToString("0")));
        return new("class:hunterofthedead", "Hunter of the Dead", rows);
    }

    /// <summary>
    /// The dragon ascendant (Draconomicon 91-92): what its steps have given it, with the numbers they come to now.
    /// </summary>
    public static PanelGroup? DragonAscendant(World w, Creature pc)
    {
        bool steps = Enumerable.Range(ForkDragons.FeatMoreHitPoints, ForkDragons.FeatMoreHitPointsLast - ForkDragons.FeatMoreHitPoints + 1).Any(f => Has(w, pc, f));
        int[] feats = [ForkDragons.FeatLifewarding, ForkDragons.FeatEpicReduction, ForkDragons.FeatMoreReduction, ForkDragons.FeatDeflection,
            ForkDragons.FeatIronMind, ForkDragons.FeatAscendantResistance, ForkDragons.FeatFullHitPoints, ForkDragons.FeatTransmutationImmunity, ForkDragons.FeatImmortality];
        if (!steps && !feats.Any(f => Has(w, pc, f))) return null;
        var rows = new List<PanelRow>();
        if (ForkDragons.HitPoints(w, pc) is > 0 and var hp)
            rows.Add(Text("Extra hit points", Has(w, pc, ForkDragons.FeatFullHitPoints) ? "+{0} (every Hit Die at its most)" : "+{0}", PanelSeverity.Good, hp.ToString()));
        if (ForkDragons.DamageReduction(w, pc) is > 0 and var dr)
            rows.Add(Text("Damage reduction", Has(w, pc, ForkDragons.FeatEpicReduction) ? "{0}/epic" : "{0}/magic", PanelSeverity.Normal, dr.ToString()));
        if (Has(w, pc, ForkDragons.FeatAscendantResistance) || ForkDragons.SpellResistance(w, pc) > 0)
            rows.Add(Text("Spell resistance", "{0}", PanelSeverity.Normal, ForkDragons.SpellResistance(w, pc).ToString()));
        if (Has(w, pc, ForkDragons.FeatDeflection))
            rows.Add(Text("Deflection", "+{0} armour class (your Charisma bonus)", PanelSeverity.Normal, ForkDragons.Deflection(w, pc).ToString()));
        var immune = new List<string>();
        if (Has(w, pc, ForkDragons.FeatLifewarding)) immune.Add("Energy drain and ability loss");
        if (Has(w, pc, ForkDragons.FeatIronMind)) immune.Add("Mind-affecting effects");
        if (Has(w, pc, ForkDragons.FeatTransmutationImmunity)) immune.Add("Polymorph and petrification by others");
        if (Has(w, pc, ForkDragons.FeatImmortality)) immune.Add("No need to breathe");
        if (immune.Count > 0) rows.Add(new(PanelRowKind.List, "Immune to") { Items = immune.ToArray() });
        return new("class:dragonascendant", "Dragon Ascendant", rows);
    }

    /// <summary>
    /// Levels one class adds to what another gives (fork_stack.2da; the arcane hierophant's, Races of the Wild 108-109): the
    /// animal companion's level, the familiar's, a companion that is a familiar too, and wild shape.
    /// </summary>
    public static PanelGroup? StackedLevels(World w, Creature pc)
    {
        var rows = new List<PanelRow>();
        if (ForkStack.Levels(w, pc, ForkStack.Companion) is > 0 and var comp)
            rows.Add(Text("Animal companion", "+{0} levels from your other classes", PanelSeverity.Normal, comp.ToString()));
        if (ForkStack.Levels(w, pc, ForkStack.Familiar) is > 0 and var fam)
            rows.Add(Text("Familiar", "+{0} levels from your other classes", PanelSeverity.Normal, fam.ToString()));
        if (ForkStack.Levels(w, pc, ForkStack.CompanionFamiliar) is > 0 and var both)
            rows.Add(Text("Companion familiar", "Your animal companion is also your familiar (+{0} levels)", PanelSeverity.Good, both.ToString()));
        if (ForkStack.Levels(w, pc, ForkStack.Feats) is > 0 and var shape)
            rows.Add(Text("Wild shape", "+{0} levels count toward it", PanelSeverity.Normal, shape.ToString()));
        return rows.Count == 0 ? null : new("class:stack", "Levels that add up", rows);
    }
}
