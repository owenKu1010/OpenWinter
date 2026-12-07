using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    /// <summary>
    /// What a covered class gives the panel to show, by class (<see cref="NameKey"/> of its English name): the feats whose
    /// abilities the section lists. A character of the class that has none of them yet gets a locked section naming each as
    /// not there yet. Classes that show state rather than feats (Lycanthropy, Arcane Hierophant, True Dragon) list their
    /// state rows from <see cref="StateAbilities"/>. Add the class's feats here when its panel is made.
    /// </summary>
    static readonly Dictionary<string, int[]> ClassFeats = new()
    {
        ["Dragonkith"] = [FeatDragonMetallic, FeatDragonChromatic, FeatDragonMindLink, FeatDragonGem],
        ["Incantatrix"] = [ForkIncantatrix.FeatCooperative, ForkIncantatrix.FeatMetamagicEffect, ForkIncantatrix.FeatSpellTrigger, ForkIncantatrix.FeatInstant1, ForkIncantatrix.FeatSnatchSpell],
        ["War Chanter"] = [27006, 27007, 27008, 27009, 27010, 27011, FeatRecklessPoints],
        ["Exotic Weapon Master"] = [FeatEwmFlurry, FeatEwmShow, FeatEwmThrow, FeatTripDrop, FeatOtherEnd],
        ["Bear Warrior"] = [27025, 27026, 27027],
        ["Elocater"] = [FeatDimensionStep, FeatDimensionSpring, FeatAcceleratedAction],
        ["Kensai"] = [KensaiRules.FeatSignature, FeatKensaiSurge, FeatKensaiInstill],
        ["Sacred Exorcist"] = [FeatExorcism, FeatExDetectEvil, FeatDispelEvil, FeatConsecratedPresence],
        ["Rainbow Servant"] = [FeatRsDetectChaos, FeatRsDetectThoughts, FeatRainbowWings],
        ["Dispassionate Watcher"] = [FeatDwRebuke, FeatDwClearSight, FeatDwTrueSeeing],
        ["Savant Aboleth"] = [FeatEnslave, FeatGlyph, FeatFarEnslave, FeatTrueEnslave],
        ["Soulknife"] = [SoulknifeRules.FeatMindBlade],
        ["Soulbow"] = [SoulbowRules.FeatMindArrow],
        ["Hunter of the Dead"] = [HunterOfTheDeadRules.FeatSmite, HunterOfTheDeadRules.FeatSpurn, HunterOfTheDeadRules.FeatTrueDeath, HunterOfTheDeadRules.FeatTurning, HunterOfTheDeadRules.FeatSealed],
        ["Occult Slayer"] = [OccultSlayerRules.FeatDefense, OccultSlayerRules.FeatBond, FeatOccultAura, FeatOccultBlank],
        ["Dragon Ascendant"] = [ForkDragons.FeatLifewarding, ForkDragons.FeatEpicReduction, ForkDragons.FeatDeflection, ForkDragons.FeatIronMind, ForkDragons.FeatAscendantResistance, ForkDragons.FeatImmortality],
        ["Bowman"] = [FeatBowmanFocus],
        ["Blood Archer"] = [FeatBloodPoison],
        ["Alaghar"] = [FeatAlagStrike, FeatAlagMight, FeatAlagRockburst],
        ["Vigilant"] = [FeatVgSprint],
    };

    /// <summary>Classes whose panel shows state, not feats: what they would show, named (existing panel labels), for a locked section.</summary>
    static readonly Dictionary<string, string[]> StateAbilities = new()
    {
        ["Lycanthropy"] = ["Hybrid form", "Animal form", "Human form"],
        ["Arcane Hierophant"] = ["Animal companion", "Familiar powers"],
        ["True Dragon"] = ["Age", "Dragon Hit Dice", "Innate caster level"],
    };

    public const string MissingAbility = "You don't have this ability yet.";

    /// <summary>The rows of a locked section: each ability of the class, named, as not there yet; null for a class listed no feats.</summary>
    static List<PanelRow>? MissingRows(World w, string coveredKey)
    {
        if (StateAbilities.FirstOrDefault(p => NameKey(p.Key) == coveredKey).Value is { } labels)
            return [.. labels.Select(l => Text(l, MissingAbility, PanelSeverity.Warning))];
        var feats = ClassFeats.FirstOrDefault(p => NameKey(p.Key) == coveredKey).Value;
        if (feats == null) return null;
        var table = w.Resources.TwoDA("feat");
        var rows = new List<PanelRow>();
        foreach (int feat in feats.Distinct())
            if (feat >= 0 && feat < table.RowCount && FeatName(w, feat) is { Length: > 0 } name) rows.Add(Text(name, MissingAbility, PanelSeverity.Warning));
        return rows.Count > 0 ? rows : null;
    }

    /// <summary>Feats that are a choice between several (the dragon's colour): lacking one is no gap.</summary>
    static readonly HashSet<int> ChoiceFeats = [FeatDragonMetallic, FeatDragonChromatic, FeatDragonGem];

    /// <summary>
    /// A section of a class the character has, with each ability of that class it has no feat for yet added at the end as not there
    /// yet. Left as it is for a section that isn't a class's, or when the character has none of the class's levels.
    /// </summary>
    static PanelGroup WithMissing(World w, Creature pc, PanelGroup g)
    {
        var entry = ClassFeats.FirstOrDefault(p => { string k = NameKey(p.Key), t = NameKey(g.Title); return k == t || SameName(k, t); });
        if (entry.Value == null || !HasClassNamed(w, pc, entry.Key)) return g;
        var table = w.Resources.TwoDA("feat");
        var more = new List<PanelRow>();
        foreach (int feat in entry.Value.Distinct())
            if (!ChoiceFeats.Contains(feat) && feat >= 0 && feat < table.RowCount && !Has(w, pc, feat) && FeatName(w, feat) is { Length: > 0 } name)
                more.Add(Text(name, MissingAbility, PanelSeverity.Warning));
        return more.Count == 0 ? g : g with { Rows = [.. g.Rows, .. more] };
    }

    static bool HasClassNamed(World w, Creature pc, string english)
    {
        var classes = w.Resources.TwoDA("classes");
        string want = NameKey(english);
        foreach (var c in pc.Classes)
        {
            if (c.Level <= 0 || c.Class < 0 || c.Class >= classes.RowCount) continue;
            string label = NameKey(classes.Get(c.Class, "Label")), name = NameKey(Tlk(w, classes.GetInt(c.Class, "Name", -1), classes.Get(c.Class, "Label")));
            if (SameName(label, want) || SameName(name, want) || label == want || name == want) return true;
        }
        return false;
    }
}
