using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// What PRC8's level-up check (prc_enforce_feat, prc_enforce_mark, prc_enforce_psi) asks of some classes beyond the 2DAs: it takes back a
/// level whose feats don't fit. The "Recommended" choices follow it; a player's own choices are left alone.
/// </summary>
public static class PrcRecommend
{
    public const int Marshal = 59, Incarnate = 76, DragonShaman = 143, Psion = 145, Wilder = 148, FavouredSoul = 225, Truenamer = 228, Swordsage = 235;
    /// <summary>The Truespeak skill a truenamer lives on (its recitations need nine ranks).</summary>
    public const int Truespeak = 29;
    const int AzureEnmity = 8869, ShamanicInvocation = 3963, TwoWeaponFighting = 41, ImprovedTwoWeaponFighting = 20;

    /// <summary>Whether the game carries PRC8.</summary>
    public static bool Applies(World w) => w.Resources.Contains("prc_onenter", ResType.Ncs);

    /// <summary>The auras a marshal knows at a class level (cls_aukn_marsh.2da).</summary>
    public static (int Minor, int Major) MarshalAuras(World w, int level)
    {
        var t = w.Resources.TwoDA("cls_aukn_marsh");
        return level < 1 || level > t.RowCount ? (0, 0) : (t.GetInt(level - 1, "Minor", 0), t.GetInt(level - 1, "Major", 0));
    }

    /// <summary>Skills the recommended choices fill first.</summary>
    public static IEnumerable<int> FirstSkills(int cls) => cls == Truenamer ? new[] { Truespeak } : Array.Empty<int>();

    /// <summary>
    /// Whether a feat should be picked first (1), left out (-1) or neither (0) for the class level being taken.
    /// <paramref name="owned"/> holds the feats the character has and those already picked; <paramref name="casterLevel"/>
    /// and <paramref name="spellLevel"/> are the highest caster level and spell level the character has after the level.
    /// </summary>
    public static int Weigh(int cls, int level, int feat, IReadOnlyCollection<int> owned, int casterLevel, (int Minor, int Major) auras,
        int dexterity = int.MaxValue, int spellLevel = 9, Markers? markers = null)
    {
        // A prestige class that advances another class's casting takes one marker feat naming it (prc_enforce_mark).
        if (markers is { } m && m.All.Contains(feat)) return owned.Any(m.All.Contains) || feat != m.Best ? -1 : 1;
        foreach (var (group, want) in Groups(cls, level, auras))
        {
            if (!group(feat)) continue;
            int have = owned.Count(group);
            if (cls == DragonShaman && IsDragonAura(feat) && owned.Contains(ShamanicInvocation)) have++; // it takes an aura's place
            return have < want ? 1 : -1;
        }
        // Azure Enmity needs a favoured enemy; item creation feats a caster level.
        if (feat == AzureEnmity && !owned.Any(f => f is >= 261 and < 287)) return -1;
        if (CraftingLevel(feat) is > 0 and var craft && craft > casterLevel) return -1;
        // Complete Mage's reserve feats need a spell level (prc_enforce_feat ReserveFeats).
        if (ReserveSpellLevel(feat) is > 0 and var reserve && reserve > spellLevel) return -1;
        // PRC's 3.5 two-weapon switch.
        if (feat == TwoWeaponFighting && dexterity < 15 || feat == ImprovedTwoWeaponFighting && dexterity < 17) return -1;
        return 0;
    }


    /// <summary>What <see cref="Weigh"/> measures a level against: the caster level and spell level the character has after the level
    /// (prestige advancement left out), its markers, the marshal's auras, the dexterity PRC's two-weapon rules look at.</summary>
    public static (int CasterLevel, int SpellLevel, Markers? Markers, (int Minor, int Major) Auras, int Dexterity) Inputs(World w, Creature c, int cls, int newClassLevel)
    {
        var castLevels = c.Classes.Select(k => (k.Class, Level: k.Class == cls ? k.Level + 1 : k.Level)).ToList();
        if (!castLevels.Any(k => k.Class == cls)) castLevels.Add((cls, 1));
        castLevels = castLevels.Where(k => CreatureRules.IsSpellCaster(w, k.Class)).ToList();
        return (castLevels.Select(k => k.Level).DefaultIfEmpty(0).Max(),
            castLevels.Select(k => ProgressionRules.MaxSpellLevel(w, k.Class, k.Level)).DefaultIfEmpty(-1).Max(),
            MarkersOf(w, c, cls), MarshalAuras(w, newClassLevel), TwoWeaponDexterity(w, c));
    }

    /// <summary>The feats picked for a level that PRC's level-up check would take the level back for (what the recommended choices avoid).</summary>
    public static List<int> Conflicts(World w, Creature c, LevelChoice ch, int newClassLevel)
    {
        var (casterLevel, spellLevel, markers, auras, dexterity) = Inputs(w, c, ch.Class, newClassLevel);
        var held = c.Feats.Concat(ch.Feats).ToList();
        return ch.Feats.Distinct().Where(f => Weigh(ch.Class, newClassLevel, f, held.Where(o => o != f).ToHashSet(), casterLevel, auras, dexterity, spellLevel, markers) < 0).ToList();
    }

    /// <summary>The dexterity PRC's 3.5 two-weapon rules look at: the base score, or no limit while its switch is off.</summary>
    public static int TwoWeaponDexterity(World w, Creature c) =>
        w.Module.Locals.Ints.GetValueOrDefault("PRC_35_TWO_WEAPON_FIGHTING") != 0 ? CreatureRules.BaseAbility(w, c, NwRules.AbilityDex) : int.MaxValue;

    static bool IsDragonAura(int f) => f is >= 3953 and <= 3959 or >= 1895 and <= 1898 or 1837 or 1838;

    /// <summary>
    /// The caster level an item creation feat needs (prc_enforce_feat CraftingFeats): Brew Potion, Scribe Scroll, Craft Wand;
    /// PRC: wondrous items, arms and armor, rods, staves, rings. 0 for other feats.
    /// </summary>
    static int CraftingLevel(int f) => f switch
    {
        945 => 1, 944 or 2925 => 3, 946 or 2926 => 5, 2927 => 9, 2928 or 2929 => 12, _ => 0,
    };

    /// <summary>The spell level a reserve feat needs (prc_enforce_feat ReserveFeats; Holy Warrior also wants the War domain). 0 for other feats.</summary>
    static int ReserveSpellLevel(int f) => f switch
    {
        24738 or 24739 or 24741 or 24744 or 24746 or 24749 or 24750 or 24758 => 2,
        24740 or 24742 or 24743 or 24751 or 24752 or 24755 or 24757 or 24760 => 3,
        24736 or 24745 or 24754 or 24756 or 24759 => 4,
        24737 or 24747 => 5,
        _ => 0,
    };

    /// <summary>A prestige class's marker feats, and the one that advances the character's best class of those it names.</summary>
    public sealed record Markers(IReadOnlySet<int> All, int Best);

    /// <summary>
    /// The marker feats of a prestige class (its feat table's bonus-only FEAT_&lt;class&gt;_SPELLCASTING_/_INVOKING_/_MYSTERY_/_MANIFEST_
    /// feats, each needing a level of the class it advances), or null where it has none. Best is the marker of the
    /// character's class with the most levels, or -1.
    /// </summary>
    public static Markers? MarkersOf(World w, Creature c, int cls)
    {
        var table = CreatureRules.ClassTable(w, cls, "FeatsTable");
        var feats = w.Resources.TwoDA("feat");
        var all = new HashSet<int>();
        int best = -1, bestLevel = 0;
        for (int r = 0; r < table.RowCount; r++)
        {
            if (table.GetInt(r, "List", -1) != 2 || !ProgressionRules.RowApplies(w, table, r)) continue;
            int f = table.GetInt(r, "FeatIndex", -1);
            var label = feats.Get(f, "LABEL");
            int target = feats.GetInt(f, "MinLevelClass", -1);
            if (f < 0 || target < 0 || !MarkerTags.Any(t => label.Contains(t, StringComparison.OrdinalIgnoreCase))) continue;
            all.Add(f);
            int have = CreatureRules.ClassLevel(c, target);
            if (have >= Math.Max(1, feats.GetInt(f, "MinLevel", 1)) && have > bestLevel) (best, bestLevel) = (f, have);
        }
        return all.Count > 0 ? new Markers(all, best) : null;
    }

    static readonly string[] MarkerTags = { "_SPELLCASTING_", "_INVOKING_", "_MYSTERY_", "_MANIFEST_" };

    /// <summary>Feats of which the class knows an exact number at a level.</summary>
    static IEnumerable<(Func<int, bool> Group, int Want)> Groups(int cls, int level, (int Minor, int Major) auras)
    {
        switch (cls)
        {
            case Marshal:
                yield return (f => f is >= 1919 and <= 1929, auras.Minor);
                // The check doesn't count the energy and magic power auras as major ones, though the class may pick them.
                yield return (f => f is >= 1832 and <= 1835 or 1839, 0);
                yield return (f => f is >= 1930 and <= 1936 or >= 1872 and <= 1882, auras.Major);
                break;
            case DragonShaman:
                yield return (IsDragonAura, level >= 9 ? 7 : 3 + Math.Max(0, level - 1) / 2);
                yield return (f => f == ShamanicInvocation, 0);
                yield return (f => f is >= 3968 and <= 3977, 1);
                break;
            case Psion:
                yield return (f => f is >= 3554 and <= 3559, 1);
                break;
            case Wilder:
                // At 5 and every four levels after: the Volatile Mind or the Expanded Knowledge feat of that number.
                for (int n = 1; n <= Math.Min(10, (level - 1) / 4); n++)
                {
                    int volatileMind = n == 1 ? 3570 : 26048 + n, knowledge = 4866 + n;
                    yield return (f => f == volatileMind || f == knowledge, 1);
                }
                break;
            case FavouredSoul:
                yield return (f => f is >= 2237 and <= 2241, Math.Min(3, level / 5));
                break;
            case Truenamer:
                yield return (f => f is >= 2167 and <= 2171, level >= 15 ? 2 : level >= 8 ? 1 : 0);
                break;
            case Swordsage:
                yield return (f => f is >= 2195 and <= 2200, 1);
                yield return (f => f is >= 2201 and <= 2206, level >= 12 ? 2 : level >= 4 ? 1 : 0);
                yield return (f => f is >= 2207 and <= 2212, level >= 16 ? 2 : level >= 8 ? 1 : 0);
                break;
        }
    }
}
