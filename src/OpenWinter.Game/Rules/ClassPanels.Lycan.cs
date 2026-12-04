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

    /// <summary>The lycanthrope's forms: where it is now, the moon, what the next change needs, and the three buttons.</summary>
    public static PanelGroup? Lycanthrope(World w, Creature pc)
    {
        var label = ForkTemplates.Of(pc).FirstOrDefault(l => l.StartsWith("LycanNat", StringComparison.OrdinalIgnoreCase) || l.StartsWith("LycanAcq", StringComparison.OrdinalIgnoreCase));
        if (label == null || !ForkClassRules.Pnp(w)) return null;
        bool natural = label.StartsWith("LycanNat", StringComparison.OrdinalIgnoreCase);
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
        string animal = label.Substring(8);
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
        rows.Add(Action(w, pc, FeatLycanHybrid, "Hybrid form", disabled: form.EndsWith("Hybrid", StringComparison.Ordinal) ? "You are already in that form." : ""));
        rows.Add(Action(w, pc, FeatLycanAnimal, "Animal form", disabled: form.EndsWith("Animal", StringComparison.Ordinal) ? "You are already in that form." : ""));
        rows.Add(Action(w, pc, FeatLycanHuman, "Human form", disabled: form.Length == 0 ? "You are already in that form." : ""));
        return new("class:lycanthrope", "Lycanthropy", rows);
    }
}
