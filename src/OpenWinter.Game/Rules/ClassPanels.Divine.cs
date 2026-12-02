using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    // ------------------------------------------------------------------ sacred exorcist (restore_sacred_exorcist.toml)
    public const int FeatExorcism = 27045, FeatExDetectEvil = 27046, FeatDispelEvil = 27047, FeatConsecratedPresence = 27048;
    static readonly (int Feat, int Bonus)[] ChosenFoe = [(27044, 3), (27043, 2), (27042, 1)];
    const string LedgerTag = "ZH_QUEST_LEDGER", DispelPeriodLocal = "ZX_DE_PERIOD", DispelUsedLocal = "ZX_DE_USED";

    /// <summary>
    /// The sacred exorcist: Dispel Evil is counted by the week under tabletop rules and by the day under classic ones (the count
    /// lives on the quest ledger in the pack, so it survives a rest); the rest are the bonus against its chosen foes and buttons.
    /// </summary>
    public static PanelGroup? SacredExorcist(World w, Creature pc)
    {
        if (!Has(w, pc, FeatExorcism) && !Has(w, pc, FeatExDetectEvil) && !Has(w, pc, FeatDispelEvil)) return null;
        bool pnp = ForkClassRules.Pnp(w);
        var rows = new List<PanelRow>();
        int foe = ChosenFoe.Where(f => Has(w, pc, f.Feat)).Select(f => f.Bonus).FirstOrDefault();
        if (foe > 0) rows.Add(Text("Chosen foe", "+{0} against evil outsiders and undead", PanelSeverity.Normal, foe.ToString()));
        if (Has(w, pc, FeatExorcism)) rows.Add(Action(w, pc, FeatExorcism, "Exorcism"));
        if (Has(w, pc, FeatExDetectEvil)) { rows.Add(Action(w, pc, FeatExDetectEvil, "Detect Evil")); Detected(rows, pc, 19722, "Evil found"); }

        if (Has(w, pc, FeatDispelEvil))
        {
            int level = DervishRules.Level(w, pc, FeatDispelEvil), most = level >= 10 ? 3 : level >= 7 ? 2 : 1;
            int today = w.Clock.Year * 336 + (w.Clock.Month - 1) * 28 + w.Clock.Day - 1, period = pnp ? today / 7 : today;
            var ledger = w.System<InventorySystem>().FindByTag(pc, LedgerTag);
            int used = ledger != null && ledger.Locals.Ints.GetValueOrDefault(DispelPeriodLocal) == period + 1 ? ledger.Locals.Ints.GetValueOrDefault(DispelUsedLocal) : 0;
            int left = Math.Max(0, most - used);
            rows.Add(new(PanelRowKind.Bar, pnp ? "Dispel Evil left this week" : "Dispel Evil left today") { Current = left, Max = most });
            if (pnp && left < most) rows.Add(Text("Next week starts in", "{0} days", PanelSeverity.Normal, (7 - today % 7).ToString()));
            rows.Add(Action(w, pc, FeatDispelEvil, "Dispel Evil", disabled: left > 0 ? "" : pnp ? "You have none left this week." : NoUsesLeft));
        }
        if (Has(w, pc, FeatConsecratedPresence))
        {
            if (Uses(w, pc, FeatConsecratedPresence, "Consecrated Presence left today") is { } uses) rows.Add(uses);
            rows.Add(Action(w, pc, FeatConsecratedPresence, "Consecrated Presence"));
        }
        return new("class:sacredexorcist", "Sacred Exorcist", rows);
    }

    // ------------------------------------------------------------------ rainbow servant (restore_rainbow_servant.toml)
    /// <summary>
    /// What a detection found the last time it was used, if its script wrote it down: OW_DET&lt;spell&gt;N = how many + 1 (0 = never
    /// used), OW_DET&lt;spell&gt;_&lt;i&gt; = the first eight names. The scripts do not write these yet (draft: a8_ui/detect_scripts.md).
    /// </summary>
    static void Detected(List<PanelRow> rows, Creature pc, int spell, string label)
    {
        int n = pc.Locals.Ints.GetValueOrDefault("OW_DET" + spell + "N") - 1;
        if (n < 0) return;
        if (n == 0) { rows.Add(Text(label, "Nothing within 60 feet")); return; }
        var names = Enumerable.Range(0, Math.Min(n, 8)).Select(i => pc.Locals.Strings.GetValueOrDefault("OW_DET" + spell + "_" + i) ?? "").Where(x => x.Length > 0).ToList();
        if (n > names.Count) names.Add("...");
        rows.Add(new(PanelRowKind.List, label) { Items = names.ToArray(), Value = "{0} within 60 feet", Args = [n.ToString()] });
    }

    public const int FeatRsDetectChaos = 27051, FeatRsDetectThoughts = 27052, FeatRainbowWings = 27053;
    const string WingsTag = "ZH_Wings";

    /// <summary>The rainbow servant: the wings are a switch with a clock (using them again lands), the detections are buttons.</summary>
    public static PanelGroup? RainbowServant(World w, Creature pc)
    {
        if (!Has(w, pc, FeatRsDetectChaos) && !Has(w, pc, FeatRsDetectThoughts) && !Has(w, pc, FeatRainbowWings)) return null;
        var rows = new List<PanelRow>();
        if (Has(w, pc, FeatRainbowWings))
        {
            double ends = pc.Effects.Where(e => e.Tag == WingsTag).Select(e => e.ExpiresAt).DefaultIfEmpty(0).Max();
            bool flying = ends > w.Time;
            int left = CreatureRules.RemainingFeatUses(w, pc, FeatRainbowWings);
            if (Uses(w, pc, FeatRainbowWings, "Rainbow Wings left today") is { } uses) rows.Add(uses);
            rows.Add(new(PanelRowKind.Toggle, "Rainbow Wings")
            {
                On = flying, Feat = FeatRainbowWings, Value = flying ? "Flying; use again to land" : "On the ground",
                Severity = flying ? PanelSeverity.Good : PanelSeverity.Normal,
                Disabled = !flying && CreatureRules.MaxFeatUses(w, pc, FeatRainbowWings) >= 0 && left <= 0 ? NoUsesLeft : "",
            });
            if (flying) rows.Add(new(PanelRowKind.Timer, "Wings fade in") { Until = ends });
        }
        if (Has(w, pc, FeatRsDetectChaos)) { rows.Add(Action(w, pc, FeatRsDetectChaos, "Detect Chaos")); Detected(rows, pc, 19725, "Chaos found"); }
        if (Has(w, pc, FeatRsDetectThoughts)) { rows.Add(Action(w, pc, FeatRsDetectThoughts, "Detect Thoughts")); Detected(rows, pc, 19726, "Minds found"); }
        return new("class:rainbowservant", "Rainbow Servant", rows);
    }

    // ------------------------------------------------------------------ dispassionate watcher
    public const int FeatDwRebuke = 27356, FeatDwClearSight = 27357, FeatDwTrueSeeing = 27358;

    /// <summary>The dispassionate watcher: its three abilities and the true seeings left.</summary>
    public static PanelGroup? DispassionateWatcher(World w, Creature pc)
    {
        if (!Has(w, pc, FeatDwRebuke) && !Has(w, pc, FeatDwClearSight) && !Has(w, pc, FeatDwTrueSeeing)) return null;
        var rows = new List<PanelRow>();
        if (Has(w, pc, FeatDwRebuke)) rows.Add(Action(w, pc, FeatDwRebuke, "Stunning Rebuke"));
        if (Has(w, pc, FeatDwClearSight)) rows.Add(Action(w, pc, FeatDwClearSight, "Clear Sight"));
        if (Has(w, pc, FeatDwTrueSeeing))
        {
            if (Uses(w, pc, FeatDwTrueSeeing, "True Seeing left today") is { } uses) rows.Add(uses);
            rows.Add(Action(w, pc, FeatDwTrueSeeing, "True Seeing"));
        }
        return new("class:dispassionatewatcher", "Dispassionate Watcher", rows);
    }

    // ------------------------------------------------------------------ savant aboleth
    public const int FeatEnslave = 27342, FeatGlyph = 27347, FeatFarEnslave = 27350, FeatTrueEnslave = 27351;
    const string EnslavedTag = "ZH_ENSLAVED";

    /// <summary>The savant aboleth: enslavements left, who is enslaved to it now and where they are, and the glyph button.</summary>
    public static PanelGroup? SavantAboleth(World w, Creature pc)
    {
        if (!Has(w, pc, FeatEnslave) && !Has(w, pc, FeatGlyph)) return null;
        var rows = new List<PanelRow>();
        if (Has(w, pc, FeatEnslave))
        {
            if (Uses(w, pc, FeatEnslave, "Enslavements left today") is { } uses) rows.Add(uses);
            rows.Add(Text("Enslavement", Has(w, pc, FeatTrueEnslave) ? "Within {0} feet; a thrall gets no new saving throw" : "Within {0} feet; a thrall saves again every day",
                PanelSeverity.Normal, Has(w, pc, FeatFarEnslave) ? "60" : "30"));
            // Each thrall with its hit points and, when it isn't here, where it is; a click on one selects it.
            var thralls = w.AllObjects.OfType<Creature>().Where(c => c.Effects.Any(e => e.Tag == EnslavedTag && e.Creator == pc.Id)).ToArray();
            var names = thralls.Select(c => c.DisplayName(w.Resources.Talk) + "  " + c.CurrentHitPoints + "/" + CreatureRules.MaxHitPoints(w, c)
                + (c.Area == pc.Area ? "" : " (" + (c.Area?.Name.Resolve(w.Resources.Talk) ?? "?") + ")")).ToArray();
            rows.Add(thralls.Length > 0
                ? new(PanelRowKind.List, "Your thralls") { Items = names, Objects = thralls.Select(c => c.Area == pc.Area ? c.Id : 0u).ToArray() }
                : Text("Your thralls", "None"));
            rows.Add(Action(w, pc, FeatEnslave, "Enslave"));
        }
        if (Has(w, pc, FeatGlyph)) rows.Add(Action(w, pc, FeatGlyph, "Guardian Glyph"));
        return new("class:savantaboleth", "Savant Aboleth", rows);
    }
}
