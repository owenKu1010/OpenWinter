using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A fallen class (request 420; Complete Psionic "fallen divine mind": a creature that turns from its deity or breaks what
/// the deity asks). The script decides the fall and calls <c>OpenWinter.Fallen</c>; the engine only keeps the state, a creature
/// local int <c>OW_FALLEN_&lt;classes.2da row&gt;</c> = 1 (saved with the creature). While it stands every ability the class gives
/// stops (the feats its feat table grants, the powers it manifests, its power points), the class takes no more levels, and
/// the weapon and armor proficiency feats and the general feats PRC puts in every class's table (<see cref="ProgressionRules.IsUniversalClassFeat"/>) stay. Restoring it (atonement, by script) brings everything back. Tabletop rules only.
/// </summary>
public static partial class ForkFallen
{
    /// <summary>Local-name prefix; the class row follows.</summary>
    public const string Prefix = "OW_FALLEN_";

    /// <summary>Armor, shield and weapon proficiency feats of the base game; any feat.2da label with "prof" in it counts too.</summary>
    static readonly HashSet<int> ProficiencyFeats = new() { 2, 3, 4, 5, 44, 45, 46 };

    public static void Set(Creature c, int cls, bool fallen)
    {
        string key = Prefix + cls;
        if (fallen) c.Locals.Ints[key] = 1; else c.Locals.Ints.Remove(key);
        c.Locals.Touch(key);
    }

    /// <summary>Whether the class is fallen on the creature (tabletop rules; classic rules never know a fall).</summary>
    public static bool Is(World w, Creature c, int cls) =>
        cls >= 0 && ForkRaceGaps.Tabletop(w) && (c.Locals.Ints.GetValueOrDefault(Prefix + cls) != 0 || LostItsDeity(w, c, cls) || Lapsed(w, c, cls));

    /// <summary>
    /// A class whose mantles come from a deity (the divine mind, <see cref="ForkMantles.ByDeity"/>) with no deity left to draw on is the book's
    /// "ex-divine mind" (CPsi: one who goes against the deity's demands loses all the class's abilities and cannot advance until an atonement):
    /// a creature that has levels in it and no deity counts as fallen, and is whole again the moment it is given one.
    /// </summary>
    static bool LostItsDeity(World w, Creature c, int cls) =>
        c.Deity.Length == 0 && c.Classes.Any(k => k.Class == cls && k.Level > 0) && ForkMantles.ByDeity(w, cls);

    /// <summary>Whether any class of the creature is fallen.</summary>
    public static bool Any(World w, Creature c)
    {
        foreach (var k in c.Classes)
            if (Is(w, c, k.Class)) return true;
        return false;
    }

    static bool Proficiency(World w, int feat)
    {
        if (ProficiencyFeats.Contains(feat)) return true;
        var t = w.Resources.TwoDA("feat");
        return feat >= 0 && feat < t.RowCount && t.Get(feat, "LABEL").Contains("prof", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether a fallen class takes the feat away: its feat table grants it (the granted list, or at a class level) and no class
    /// still standing does. Proficiency feats are never lost.
    /// </summary>
    public static bool Lost(World w, Creature c, int feat)
    {
        if (AlignmentTakes(w, c, feat)) return true;
        if (!Any(w, c) || Proficiency(w, feat) || ProgressionRules.IsUniversalClassFeat(w, feat)) return false;   // request 477: the general feats every class table grants stay
        bool fallenGives = false;
        foreach (var k in c.Classes)
        {
            if (k.Level <= 0 || !ProgressionRules.ClassFeats(w, k.Class).TryGetValue(feat, out var g)) continue;
            if ((g.Lists & 8) == 0 && g.Granted <= 0) continue;   // not one the class grants
            if (!Is(w, c, k.Class)) return false;
            fallenGives = true;
        }
        return fallenGives;
    }
}
