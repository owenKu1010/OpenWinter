using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    // ------------------------------------------------------------------ exotic weapon master (restore_exotic_weapon_master.toml)
    public const int FeatEwmFlurry = 27017, FeatEwmShow = 27019, FeatEwmThrow = 27021, FeatOtherEnd = 27075, FeatTripDrop = 27073;
    static readonly int[] EwmStunts = [27013, 27014, 27015, 27016, 27017, 27018, 27019, 27020, 27021, 27022, 27023, 27024];

    /// <summary>
    /// The exotic weapon master's switches: flurry of strikes, which end of a double weapon makes the extra attacks, whether a
    /// failed trip drops the weapon, and turning the weapon round. The two ends differ only under tabletop rules.
    /// </summary>
    public static PanelGroup? ExoticWeaponMaster(World w, Creature pc)
    {
        if (!EwmStunts.Any(f => Has(w, pc, f))) return null;
        bool pnp = ForkClassRules.Pnp(w);
        var ints = pc.Locals.Ints;
        var rows = new List<PanelRow>();
        var weapon = pc.Equipment.GetValueOrDefault(EquipSlot.RightHand);

        if (Has(w, pc, FeatEwmFlurry))
        {
            bool on = pc.ActionModes.Contains(CombatK.ModeFlurry), fits = ForkClassRules.StrikesFlurry(w, pc, weapon);
            rows.Add(new(PanelRowKind.Toggle, "Flurry of Strikes")
            {
                On = on, Feat = FeatEwmFlurry,
                Value = !on ? "Off" : fits ? "On: one more attack, every attack at -2" : "On, but not with the weapon in your hand",
                Severity = !on ? PanelSeverity.Normal : fits ? PanelSeverity.Good : PanelSeverity.Warning,
            });
        }
        if (Has(w, pc, FeatOtherEnd))
            rows.Add(new(PanelRowKind.Toggle, "Extra attacks and throws use the other end")
            {
                On = pnp && ints.GetValueOrDefault(ForkClassRules.EndLocal) == 1, Feat = pnp ? FeatOtherEnd : -1,
                Disabled = pnp ? "" : "The classic rules don't tell a weapon's two ends apart.",
            });
        if (Has(w, pc, ForkClassRules.FeatTurnDoubleWeapon))
        {
            if (pnp && weapon != null)
            {
                int other = weapon.Properties.Count(p => p.Valid && ForkClassRules.OnOtherEnd(p)), first = weapon.Properties.Count(p => p.Valid) - other;
                rows.Add(Text("Weapon in hand", "This end has {0} properties, the other {1}", PanelSeverity.Normal, first.ToString(), other.ToString()));
            }
            rows.Add(Action(w, pc, ForkClassRules.FeatTurnDoubleWeapon, "Turn the double weapon round",
                disabled: pnp ? "" : "The classic rules don't tell a weapon's two ends apart."));
        }
        if (Has(w, pc, FeatTripDrop))
            rows.Add(new(PanelRowKind.Toggle, "Drop the weapon when a trip fails")
            {
                On = ints.GetValueOrDefault(ForkClassRules.TripDropLocal) != 0, Feat = FeatTripDrop,
                Value = ints.GetValueOrDefault(ForkClassRules.TripDropLocal) != 0 ? "You drop it instead of being tripped back" : "You keep it and may be tripped back",
            });
        if (Has(w, pc, FeatEwmShow)) rows.Add(Action(w, pc, FeatEwmShow, "Show Off"));
        if (Has(w, pc, FeatEwmThrow)) rows.Add(Action(w, pc, FeatEwmThrow, "Throw Exotic Weapon"));
        var known = EwmStunts.Where(f => Has(w, pc, f)).Select(f => FeatName(w, f)).ToArray();
        rows.Add(new(PanelRowKind.List, "Stunts known") { Items = known });
        return new("class:exoticweaponmaster", "Exotic Weapon Master", rows);
    }

    // ------------------------------------------------------------------ bear warrior (restore_bear_warrior.toml)
    static readonly (int Feat, string Label)[] BearForms = [(27025, "Black bear form"), (27026, "Brown bear form"), (27027, "Dire bear form")];

    /// <summary>
    /// The bear warrior: rages left, how long the rage (and so the form) still lasts, and what the form adds. Tabletop rules add the
    /// form's Strength, Dexterity and Constitution to the warrior's own; classic rules use the game's bear shapes as they are.
    /// </summary>
    public static PanelGroup? BearWarrior(World w, Creature pc)
    {
        var forms = BearForms.Where(f => Has(w, pc, f.Feat)).ToArray();
        if (forms.Length == 0) return null;
        var rows = new List<PanelRow>();
        if (Uses(w, pc, ForkClassRules.FeatBarbarianRage, "Rages left today") is { } rages) rows.Add(rages);

        double rageEnds = pc.Effects.Where(e => e.SpellId == CreatureRules.BarbarianRageSpell).Select(e => e.ExpiresAt).DefaultIfEmpty(0).Max();
        bool raging = pc.Effects.Any(e => e.SpellId == CreatureRules.BarbarianRageSpell), shaped = pc.PolymorphForm != null;
        if (raging && rageEnds > w.Time) rows.Add(new(PanelRowKind.Timer, shaped ? "Rage and bear form end in" : "Rage ends in") { Until = rageEnds });
        else rows.Add(Text("Rage", raging ? "Raging" : "Not raging", raging ? PanelSeverity.Good : PanelSeverity.Normal));

        var ints = pc.Locals.Ints;
        if (shaped && ints.GetValueOrDefault(CreatureRules.FormAddLocal) == 1)
            rows.Add(Text("Bear form", "Strength +{0}, Dexterity +{1}, Constitution +{2}", PanelSeverity.Good,
                ints.GetValueOrDefault("OW_FORM_STR").ToString(), ints.GetValueOrDefault("OW_FORM_DEX").ToString(), ints.GetValueOrDefault("OW_FORM_CON").ToString()));
        else if (shaped) rows.Add(Text("Bear form", "In another shape", PanelSeverity.Warning));
        else rows.Add(Text("Bear form", "In your own shape"));
        if (shaped && ints.GetValueOrDefault(ForkClassRules.GrabLocal) == 1) rows.Add(Text("Improved Grab", "A claw that hits a smaller creature grapples it", PanelSeverity.Good));

        string why = shaped ? "You are already in another shape." : !raging ? "Only while you rage." : "";
        foreach (var f in forms) rows.Add(Action(w, pc, f.Feat, f.Label, disabled: why));
        return new("class:bearwarrior", "Bear Warrior", rows);
    }

    // ------------------------------------------------------------------ elocater (restore_elocater.toml)
    public const int FeatDimensionStep = 27032, FeatDimensionSpring = 27033, FeatAcceleratedAction = 27034, FeatCapricious = 27072, FeatFiveFootStep = 27076;
    static readonly (int Feat, int Bonus)[] Opportunistic = [(27031, 6), (27030, 4), (27029, 2)];

    /// <summary>The elocater: dimension steps and accelerated actions left, the opportunistic strike it has, and its buttons.</summary>
    public static PanelGroup? Elocater(World w, Creature pc)
    {
        int strike = Opportunistic.Where(o => Has(w, pc, o.Feat)).Select(o => o.Bonus).FirstOrDefault();
        if (strike == 0 && !Has(w, pc, FeatDimensionStep) && !Has(w, pc, FeatAcceleratedAction)) return null;
        var rows = new List<PanelRow>();
        if (strike > 0)
            rows.Add(Text("Opportunistic strike", "+{0} to hit and damage on your first attack at a foe an ally has hurt in melee since your last turn", PanelSeverity.Normal, strike.ToString()));
        if (Has(w, pc, CreatureRules.FeatScornEarth)) rows.Add(Text("Scorn Earth", "You float a foot above the ground", PanelSeverity.Good));
        if (Has(w, pc, FeatCapricious))
            rows.Add(Text("Capricious Step", ForkClassRules.Pnp(w) ? "Two 5-foot steps a round" : "One 5-foot step a round (others have none under the classic rules)"));
        if (Has(w, pc, FeatFiveFootStep)) rows.Add(Action(w, pc, FeatFiveFootStep, "5-foot step"));

        if (Has(w, pc, FeatDimensionStep))
        {
            if (Uses(w, pc, FeatDimensionStep, "Dimension steps left today") is { } steps) rows.Add(steps);
            rows.Add(Action(w, pc, FeatDimensionStep, "Dimension Step"));
            // Dimension Spring Attack spends a dimension step.
            if (Has(w, pc, FeatDimensionSpring))
                rows.Add(Action(w, pc, FeatDimensionSpring, "Dimension Spring Attack",
                    disabled: CreatureRules.RemainingFeatUses(w, pc, FeatDimensionStep) <= 0 ? "You have no dimension steps left today." : ""));
        }
        if (Has(w, pc, FeatAcceleratedAction))
        {
            if (Uses(w, pc, FeatAcceleratedAction, "Accelerated actions left today") is { } fast) rows.Add(fast);
            rows.Add(Action(w, pc, FeatAcceleratedAction, "Accelerated Action"));
        }
        return new("class:elocater", "Elocater", rows);
    }

    // ------------------------------------------------------------------ kensai (KensaiRules, kensai.py)
    public const int FeatKensaiSurge = 27291, FeatKensaiInstill = 27294;
    const string KsItem = "ZH_KS_ITEM", KsEnh = "ZH_KS_ENH", KsSurges = "ZH_KS_SURGES", KsSurgeTag = "ZH_KS_SURGE", KsSurgeAt = "ZH_KS_SURGE_AT";

    /// <summary>
    /// The kensai: whether the oath holds (every ability needs a lawful kensai), whether the signature weapon is in hand, the power
    /// surge and its next Concentration check, and what Instill has given away or brought.
    /// </summary>
    public static PanelGroup? Kensai(World w, Creature pc)
    {
        if (!Has(w, pc, KensaiRules.FeatSignature)) return null;
        var rows = new List<PanelRow>();
        bool oath = KensaiRules.Has(w, pc, KensaiRules.FeatSignature);
        rows.Add(oath ? Text("Oath", "Kept", PanelSeverity.Good) : Text("Oath", "Broken: you are no longer lawful, and none of this works", PanelSeverity.Bad));

        var skin = pc.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour);
        string chosen = pc.Locals.Strings.GetValueOrDefault(KsItem) ?? skin?.Locals.Strings.GetValueOrDefault(KsItem) ?? "";
        var weapon = pc.Equipment.GetValueOrDefault(EquipSlot.RightHand);
        if (chosen == "fists")
        {
            int enh = pc.Locals.Ints.TryGetValue(KsEnh, out int v) ? v : skin?.Locals.Ints.GetValueOrDefault(KsEnh) ?? 0;
            rows.Add(Text("Signature weapon", "Your bare hands, +{0}", weapon == null ? PanelSeverity.Good : PanelSeverity.Warning, enh.ToString()));
        }
        else if (KensaiRules.IsSignature(w, pc, weapon))
            rows.Add(Text("Signature weapon", "{0}, in your hand", PanelSeverity.Good, weapon!.DisplayName(w.Resources.Talk)));
        else rows.Add(chosen.Length > 0 ? Text("Signature weapon", "Not in your hand", PanelSeverity.Warning) : Text("Signature weapon", "None chosen yet"));
        rows.Add(Action(w, pc, KensaiRules.FeatSignature, "Signature weapon: choose or imbue", disabled: oath ? "" : "Your oath is broken."));
        if (oath) rows.AddRange(KensaiPicks(w, pc));

        if (Has(w, pc, FeatKensaiSurge))
        {
            double ends = pc.Effects.Where(e => e.Tag == KsSurgeTag).Select(e => e.ExpiresAt).DefaultIfEmpty(0).Max();
            if (ends > w.Time) rows.Add(new(PanelRowKind.Timer, "Power Surge (+8 Strength) ends in") { Until = ends });
            rows.Add(Text("Power Surge check", "Concentration check DC {0} (15, +5 for each success in the day after the first)", PanelSeverity.Normal,
                (15 + 5 * KensaiSurges(w, pc)).ToString()));
            rows.Add(Action(w, pc, FeatKensaiSurge, "Power Surge", disabled: oath ? "" : "Your oath is broken."));
        }
        if (Has(w, pc, FeatKensaiInstill))
        {
            int attack = KensaiRules.Instilled(pc, 0), fort = KensaiRules.Instilled(pc, 1), reflex = KensaiRules.Instilled(pc, 2), will = KensaiRules.Instilled(pc, 3);
            if ((attack | fort | reflex | will) != 0)
                rows.Add(Text("Instilled", "Base attack {0}, Fortitude {1}, Reflex {2}, Will {3}", attack < 0 ? PanelSeverity.Warning : PanelSeverity.Good,
                    attack.ToString("+0;-0;0"), fort.ToString("+0;-0;0"), reflex.ToString("+0;-0;0"), will.ToString("+0;-0;0")));
            rows.Add(Action(w, pc, FeatKensaiInstill, "Instill", disabled: oath ? "" : "Your oath is broken."));
        }
        return new("class:kensai", "Kensai", rows);
    }

    /// <summary>
    /// One button per weapon the signature ritual could work on, with the number zh_cl_ks_sig reads from OW_UI_ARG
    /// (line A, 2026-12-02): 1 the main hand, 2 the off hand, 3 bare hands, 4 on each kind of natural weapon in the order of the
    /// creature slots (left, right, bite).
    /// </summary>
    static IEnumerable<PanelRow> KensaiPicks(World w, Creature pc)
    {
        int feat = KensaiRules.FeatSignature;
        if (pc.Equipment.GetValueOrDefault(EquipSlot.RightHand) != null)
            yield return Action(w, pc, feat, "Signature weapon: the main-hand weapon") with { Arg = 1 };
        if (pc.Equipment.GetValueOrDefault(EquipSlot.LeftHand) is { } off && ((CreatureCombatRules)w.System<CombatSystem>().Rules).IsWeapon(off))
            yield return Action(w, pc, feat, "Signature weapon: the off-hand weapon") with { Arg = 2 };
        yield return Action(w, pc, feat, "Signature weapon: bare hands") with { Arg = 3 };
        var kinds = new List<int>();
        foreach (int slot in new[] { EquipSlot.CreatureLeft, EquipSlot.CreatureRight, EquipSlot.CreatureBite })
            if (pc.Equipment.GetValueOrDefault(slot) is { } n && !kinds.Contains(n.BaseItem)) kinds.Add(n.BaseItem);
        for (int i = 0; i < kinds.Count; i++)
            yield return Action(w, pc, feat, $"Signature weapon: natural weapon {i + 1}") with { Arg = 4 + i };
    }

    /// <summary>Successful surges that still raise the DC: zh_cl_ks_surge forgets them 24 game hours after the first.</summary>
    static int KensaiSurges(World w, Creature pc)
    {
        int times = pc.Locals.Ints.GetValueOrDefault(KsSurges);
        var k = w.Clock;
        int now = ((k.Year * 12 + k.Month) * 28 + k.Day) * 24 + k.Hour;
        return times > 0 && now - pc.Locals.Ints.GetValueOrDefault(KsSurgeAt) >= 24 ? 0 : times;
    }
}
