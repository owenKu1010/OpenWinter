using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    public const int FeatLycanHybrid = 28470, FeatLycanAnimal = 28471, FeatLycanHuman = 28472;
    /// <summary>What each animal's own form fights with (MM 3.5), for the panel.</summary>
    static readonly Dictionary<string, string> AnimalAttacks = new()
    {
        ["Wolf"] = "Bite 1d6", ["Bear"] = "Claws 1d8 x2, bite 2d6", ["Boar"] = "Gore 1d8", ["Rat"] = "Bite 1d4", ["Tiger"] = "Claws 1d8 x2, bite 2d6",
    };
    static readonly string[] MoonNames = ["New Moon", "Waxing Crescent", "First Quarter", "Waxing Gibbous", "Full Moon", "Waning Gibbous", "Last Quarter", "Waning Crescent"];

    static readonly string[] LycanAnimals = ["Wolf", "Bear", "Boar", "Rat", "Tiger"];

    /// <summary>
    /// What kind of lycanthrope the templates make: the full templates LycanNat.. and LycanAcq.. (stage 3), else the highest stage row of the
    /// template class (request 644, Savage Progressions: ClWere&lt;animal&gt;&lt;Nat|Acq&gt;&lt;level&gt;; level 1 has the animal form only).
    /// </summary>
    public static (string Animal, bool Natural, int Stage)? LycanKind(Creature pc)
    {
        (string, bool, int)? best = null;
        foreach (var label in ForkTemplates.Of(pc))
        {
            if (label.StartsWith("LycanNat", StringComparison.OrdinalIgnoreCase)) return (label[8..], true, 3);
            if (label.StartsWith("LycanAcq", StringComparison.OrdinalIgnoreCase)) return (label[8..], false, 3);
            if (!label.StartsWith("ClWere", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var animal in LycanAnimals)
                foreach (var natural in new[] { true, false })
                    for (int level = 1; level <= 2; level++)
                        if (label.Equals("ClWere" + animal + (natural ? "Nat" : "Acq") + level, StringComparison.OrdinalIgnoreCase)
                            && (best == null || level > best.Value.Item3)) best = (animal, natural, level);
        }
        return best;
    }

    /// <summary>The lycanthrope's forms: where it is now, the moon, what the next change needs, and the three buttons.</summary>
    public static PanelGroup? Lycanthrope(World w, Creature pc)
    {
        if (LycanKind(pc) is not var (animal, natural, stage) || !ForkClassRules.Pnp(w)) return null;
        string form = ForkForms.Current(pc);
        string now = form.Length == 0 ? "Human form" : form.EndsWith("Hybrid", StringComparison.Ordinal) ? "Hybrid form" : "Animal form";
        bool full = ForkMoon.IsFull(w);
        var rows = new List<PanelRow>
        {
            Text("Form", now, form.Length == 0 ? PanelSeverity.Normal : PanelSeverity.Warning),
            Text("Moon", MoonNames[Math.Clamp(ForkMoon.Phase(w), 0, 7)], full ? PanelSeverity.Bad : PanelSeverity.Normal),
        };
        if (natural) rows.Add(Text("Control Shape", "You change at will."));
        else rows.Add(Text("Control Shape", full ? "To hybrid 15, to animal 15, back to human 25" : "To hybrid 15, to animal 20, back to human 20",
            full ? PanelSeverity.Bad : PanelSeverity.Normal, "15", full ? "15" : "20", full ? "25" : "20"));   // the three checks, for the client's medallions
        // For the client's medallions: which animal (its theme colour) and, per form, what the form gives (str, dex, con, DR amount, DR bypass, attacks, casting).
        rows.Add(Text("Animal", animal));
        var table = w.Resources.TwoDA(ForkForms.Table);
        string prefix = natural ? "Nat" : "Acq";
        foreach (var (kind, key) in new[] { ("Human form", ""), ("Hybrid form", "Hybrid"), ("Animal form", "Animal") })
        {
            if (key.Length == 0) { rows.Add(Text("Traits " + kind, "", PanelSeverity.Normal, "", "", "", "", "", "", "Casts normally")); continue; }
            int row = ForkForms.Row(w, prefix + animal + key);
            string Cell(string c) => row < 0 || table.Get(row, c) is not { } v || v == "****" ? "" : v.Trim();
            string attacks = key == "Hybrid" ? "Claws and bite" : AnimalAttacks.GetValueOrDefault(animal, "");
            string cast = key == "Hybrid" ? "Casts without speaking" : "Cannot cast spells";
            rows.Add(Text("Traits " + kind, "", PanelSeverity.Normal, Cell("Str"), Cell("Dex"), Cell("Con"), Cell("DR"), Cell("DRBypass"), attacks, cast));
        }
        rows.Add(Action(w, pc, FeatLycanHybrid, "Hybrid form", disabled: stage < 2 ? "You have not learned that form yet."
            : form.EndsWith("Hybrid", StringComparison.Ordinal) ? "You are already in that form." : ""));
        rows.Add(Action(w, pc, FeatLycanAnimal, "Animal form", disabled: form.EndsWith("Animal", StringComparison.Ordinal) ? "You are already in that form." : ""));
        rows.Add(Action(w, pc, FeatLycanHuman, "Human form", disabled: form.Length == 0 ? "You are already in that form." : ""));
        return new("class:lycanthrope", "Lycanthropy", rows);
    }
}
