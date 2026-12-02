using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    static readonly (int Feat, string Label)[] IncantatrixAbilities =
    [
        (ForkIncantatrix.FeatCooperative, "Cooperative metamagic"), (ForkIncantatrix.FeatMetamagicEffect, "Metamagic effect"),
        (ForkIncantatrix.FeatSpellTrigger, "Metamagic spell trigger"), (ForkIncantatrix.FeatInstant1, "Instant metamagic"),
        (ForkIncantatrix.FeatInstant2, "Instant metamagic"), (ForkIncantatrix.FeatSnatchSpell, "Snatch spell"),
    ];

    /// <summary>The name of metamagic bits as the incantatrix's choices show it (the feat's name, and "+2" or the shape after it).</summary>
    static string MetaName(World w, Creature c, int meta) =>
        ForkIncantatrix.Owned(w, c).FirstOrDefault(m => m.Meta == meta) is { Feat: > 0 } m ? FeatName(w, m.Feat) + m.Suffix : meta.ToString();

    /// <summary>
    /// The incantatrix's panel: which metamagic waits on her next spell (instant metamagic), which her next wand or staff gets
    /// (spell trigger), the cooperative metamagic an ally lent her, the uses left of each ability, and a button for each ability
    /// with the metamagic it may take as its options. Classic rules have none of it, and the panel says so.
    /// </summary>
    public static PanelGroup? Incantatrix(World w, Creature pc)
    {
        var owned = IncantatrixAbilities.Where(a => Has(w, pc, a.Feat)).ToList();
        if (owned.Count == 0 && !Has(w, pc, ForkIncantatrix.FeatImprovedMetamagic)) return null;
        var rows = new List<PanelRow>();
        if (ForkMetaMagic.Classic(w))
        {
            rows.Add(Text("Rules", NotInClassic, PanelSeverity.Warning));
            return new("class:incantatrix", "Incantatrix", rows);
        }

        var ints = pc.Locals.Ints;
        if (ints.GetValueOrDefault(ForkIncantatrix.InstantLocal) is > 0 and var instant)
            rows.Add(Text("On your next spell", "{0}", PanelSeverity.Good, MetaName(w, pc, instant)));
        if (ints.GetValueOrDefault(ForkIncantatrix.TriggerLocal) is > 0 and var trigger)
            rows.Add(Text("On your next wand or staff", "{0}", PanelSeverity.Good, MetaName(w, pc, trigger)));
        // Cooperative metamagic sits on the one it was lent to, for a round.
        if (ints.GetValueOrDefault(ForkIncantatrix.CoopMetaLocal) is > 0 and var coop
            && pc.Locals.Floats.GetValueOrDefault(ForkIncantatrix.CoopUntilLocal) is var until && until > w.Time
            && w.Get(pc.Locals.Objects.GetValueOrDefault(ForkIncantatrix.CoopByLocal)) is Creature helper)
        {
            rows.Add(Text("Lent by {0}", "{1}", PanelSeverity.Good, helper.Name.Resolve(w.Resources.Talk), MetaName(w, helper, coop)));
            rows.Add(new(PanelRowKind.Timer, "Cooperative metamagic ends in") { Until = until });
        }

        foreach (var (feat, label) in owned)
        {
            var choices = ForkIncantatrix.Choices(w, pc, feat).ToList();
            bool needs = ForkIncantatrix.NeedsMetamagic(feat);
            int max = CreatureRules.MaxFeatUses(w, pc, feat);
            rows.Add(new(PanelRowKind.Action, label)
            {
                Feat = feat, Max = Math.Max(0, max), Current = max < 0 ? 0 : Math.Min(max, CreatureRules.RemainingFeatUses(w, pc, feat)),
                Items = choices.Select(m => FeatName(w, m.Feat) + m.Suffix).ToArray(),
                Disabled = needs && choices.Count == 0 ? "You have no metamagic feat it can use."
                    : max >= 0 && CreatureRules.RemainingFeatUses(w, pc, feat) <= 0 ? NoUsesLeft : "",
            });
        }
        if (Has(w, pc, ForkIncantatrix.FeatImprovedMetamagic))
            rows.Add(Text("Improved metamagic", "Each metamagic costs one level less (never below one)", PanelSeverity.Good));
        return new("class:incantatrix", "Incantatrix", rows);
    }

    // Complete Arcane's Sudden feats (the Candlekeep arcane scholar gets them) and the three metamagic feats that aren't prepared.
    static readonly (int Feat, int Bit, string Label)[] Sudden =
    [
        (27440, 1, "Sudden Empower"), (27441, 4, "Sudden Maximize"), (27442, 2, "Sudden Extend"), (27443, 8, "Sudden Quicken"),
        (27444, 16, "Sudden Silent"), (27445, 32, "Sudden Still"), (27446, 128, "Sudden Widen"), (27447, 256, "Sudden Enlarge"),
    ];

    /// <summary>
    /// Sudden metamagic and its kin: each Sudden feat as a switch that shows whether it waits on the next spell and how many uses
    /// are left today, Nonlethal Substitution's switch, and whether the caster stands in her sanctum.
    /// </summary>
    public static PanelGroup? SuddenMetamagic(World w, Creature pc)
    {
        var owned = Sudden.Where(s => Has(w, pc, s.Feat)).ToList();
        bool nonlethal = Has(w, pc, ForkMetaMagic.FeatNonlethal), sanctum = Has(w, pc, ForkMetaMagic.FeatSanctum),
            cooperative = Has(w, pc, ForkMetaMagic.FeatCooperative);
        if (owned.Count == 0 && !nonlethal && !sanctum && !cooperative) return null;
        var rows = new List<PanelRow>();
        if (ForkMetaMagic.Classic(w))
        {
            rows.Add(Text("Rules", NotInClassic, PanelSeverity.Warning));
            return new("feats:sudden", "Sudden metamagic", rows);
        }

        int pending = pc.Locals.Ints.GetValueOrDefault(ForkMetaMagic.SuddenLocal);
        foreach (var (feat, bit, label) in owned)
        {
            int max = CreatureRules.MaxFeatUses(w, pc, feat);
            int left = max < 0 ? 0 : Math.Min(max, CreatureRules.RemainingFeatUses(w, pc, feat));
            bool on = (pending & bit) != 0;
            rows.Add(new(PanelRowKind.Toggle, label)
            {
                On = on, Feat = feat, Max = Math.Max(0, max), Current = left,
                Value = on ? "On your next spell" : "", Severity = on ? PanelSeverity.Good : PanelSeverity.Normal,
                Disabled = !on && max >= 0 && left <= 0 ? NoUsesLeft : "",
            });
        }
        if (nonlethal)
            rows.Add(new(PanelRowKind.Toggle, "Nonlethal Substitution")
            {
                On = pc.Locals.Ints.GetValueOrDefault(ForkMetaMagic.NonlethalSwitch) != 0, Feat = ForkMetaMagic.FeatNonlethal,
                Value = pc.Locals.Ints.GetValueOrDefault(ForkMetaMagic.NonlethalSwitch) != 0 ? "Your energy spells deal nonlethal damage" : "",
            });
        if (sanctum)
        {
            bool marked = pc.Locals.Strings.ContainsKey(ForkMetaMagic.SanctumArea), inside = ForkMetaMagic.InSanctum(w, pc);
            long wait = 3 - (w.Clock.DayNumber - pc.Locals.Ints.GetValueOrDefault(ForkMetaMagic.SanctumDay));
            rows.Add(!marked ? Text("Sanctum", "Not marked yet")
                : inside ? Text("Sanctum", "You stand in it (+1 save DC)", PanelSeverity.Good)
                : wait > 0 ? Text("Sanctum", "Settling in: {0} more days", PanelSeverity.Warning, wait.ToString())
                : Text("Sanctum", "You are outside it"));
            rows.Add(Action(w, pc, ForkMetaMagic.FeatSanctum, "Mark your sanctum here"));
        }
        if (cooperative)
            rows.Add(Text("Cooperative Spell", "Works by itself beside a caster who has it and casts the same spell"));
        return new("feats:sudden", "Sudden metamagic", rows);
    }
    /// <summary>
    /// Metamagic the spellbook arms before a cast (the Sudden feats and Instant Metamagic): each Sudden feat with whether it
    /// waits on the next spell and its uses, each Instant Metamagic feat with the metamagic it may take (its sub), and what
    /// Instant Metamagic holds now. Null when the character has none of it or the classic rules are on.
    /// </summary>
    public static object? ArmMetamagic(World w, Creature pc)
    {
        if (ForkMetaMagic.Classic(w)) return null;
        var feats = w.Resources.TwoDA("feat");
        int pending = pc.Locals.Ints.GetValueOrDefault(ForkMetaMagic.SuddenLocal);
        var sudden = Sudden.Where(s => Has(w, pc, s.Feat)).Select(s =>
        {
            int max = CreatureRules.MaxFeatUses(w, pc, s.Feat);
            return new { feat = s.Feat, bit = s.Bit, name = FeatName(w, s.Feat) is { Length: > 0 } fn ? fn : s.Label, icon = feats.Get(s.Feat, "ICON").ToLowerInvariant(), on = (pending & s.Bit) != 0,
                max, left = max < 0 ? -1 : Math.Min(max, CreatureRules.RemainingFeatUses(w, pc, s.Feat)) };
        }).ToArray();
        var instant = new[] { ForkIncantatrix.FeatInstant1, ForkIncantatrix.FeatInstant2 }.Where(f => Has(w, pc, f)).Select(f =>
        {
            int max = CreatureRules.MaxFeatUses(w, pc, f);
            return new { feat = f, name = FeatName(w, f), max, left = max < 0 ? -1 : Math.Min(max, CreatureRules.RemainingFeatUses(w, pc, f)),
                choices = ForkIncantatrix.Choices(w, pc, f).Select(m => new { sub = ForkIncantatrix.SubMeta + m.Meta, name = FeatName(w, m.Feat) + m.Suffix }).ToArray() };
        }).ToArray();
        if (sudden.Length == 0 && instant.Length == 0) return null;
        int held = pc.Locals.Ints.GetValueOrDefault(ForkIncantatrix.InstantLocal);
        return new { sudden, instant, instantSub = held > 0 ? ForkIncantatrix.SubMeta + held : 0, instantName = held > 0 ? MetaName(w, pc, held) : "" };
    }

    /// <summary>What <see cref="ArmMetamagic"/> shows, as a short key: the spellbook is sent again when it changes.</summary>
    public static string ArmSignature(World w, Creature pc)
    {
        var sb = new System.Text.StringBuilder("arm:");
        sb.Append(pc.Locals.Ints.GetValueOrDefault(ForkMetaMagic.SuddenLocal)).Append('/').Append(pc.Locals.Ints.GetValueOrDefault(ForkIncantatrix.InstantLocal));
        foreach (var (feat, _, _) in Sudden)
            if (Has(w, pc, feat)) sb.Append(',').Append(CreatureRules.RemainingFeatUses(w, pc, feat));
        foreach (int f in new[] { ForkIncantatrix.FeatInstant1, ForkIncantatrix.FeatInstant2 })
            if (Has(w, pc, f)) sb.Append(',').Append(CreatureRules.RemainingFeatUses(w, pc, f));
        return sb.Append(';').ToString();
    }
}
