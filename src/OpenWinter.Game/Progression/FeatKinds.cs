using System.Text.RegularExpressions;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Progression;

/// <summary>
/// The kind of a feat for the level-up feat list's folding groups: "meta" (a metamagic feat: the six of the game and
/// those fork_metamagic.2da adds), "divine" (turning, domain powers, divine grace...), "incarnum" (soulmelds, essentia),
/// "psionic" (psionic feats), or "" for the rest (those fall back on feat.2da TOOLSCATEGORIES). feat.2da has no column
/// for any of these, so the label and the name decide; the first match wins in that order.
/// </summary>
public static class FeatKinds
{
    public const string Meta = "meta", Divine = "divine", Incarnum = "incarnum", Psionic = "psionic";

    static readonly Regex MetaLabel = new("metamagic|empower|maximi[sz]e|quicken|extend|silent|still ?spell|enlarge|widen|persistent|heighten|energy ?sub",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex DivineLabel = new("divine|turn(?!ing out)|domain|_dom_|cleric", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex IncarnumLabel = new("incarn|soulmeld|meld|essentia", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex PsionicLabel = new("psi(?!c?e)|psionic|manifest", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The feats of the module that are metamagic: compute once, then ask <see cref="Of"/> with it.</summary>
    public static HashSet<int> MetaFeats(World w) => SpellbookRequests.MetaFeatsOf(w).Select(m => m.Feat).ToHashSet();

    public static string Of(World w, int feat, string name, HashSet<int> metaFeats)
    {
        string label = w.Resources.TwoDA("feat").Get(feat, "LABEL");
        if (metaFeats.Contains(feat) || name.Contains("超魔") || MetaLabel.IsMatch(label) && name.Contains("法术")) return Meta;
        if (name.Contains("魂能") || name.Contains("魂器") || IncarnumLabel.IsMatch(label)) return Incarnum;
        if (name.Contains("灵能") || PsionicLabel.IsMatch(label)) return Psionic;
        if (name.Contains("神圣") || name.Contains("神术") || name.Contains("领域") || name.Contains("驱散亡灵") || DivineLabel.IsMatch(label)) return Divine;
        return "";
    }
}
