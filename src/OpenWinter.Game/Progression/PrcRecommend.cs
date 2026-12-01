using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// What PRC8's level-up check (prc_enforce_feat, prc_enforce_psi) asks of some classes beyond the 2DAs: it takes back a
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
    /// <paramref name="owned"/> holds the feats the character has and those already picked.
    /// </summary>
    public static int Weigh(int cls, int level, int feat, IReadOnlyCollection<int> owned, bool caster, (int Minor, int Major) auras,
        int dexterity = int.MaxValue)
    {
        foreach (var (group, want) in Groups(cls, level, auras))
        {
            if (!group(feat)) continue;
            int have = owned.Count(group);
            if (cls == DragonShaman && IsDragonAura(feat) && owned.Contains(ShamanicInvocation)) have++; // it takes an aura's place
            return have < want ? 1 : -1;
        }
        // Azure Enmity needs a favoured enemy; item creation feats a caster level.
        if (feat == AzureEnmity && !owned.Any(f => f is >= 261 and < 287)) return -1;
        if (!caster && IsItemCreation(feat)) return -1;
        // PRC's 3.5 two-weapon switch.
        if (feat == TwoWeaponFighting && dexterity < 15 || feat == ImprovedTwoWeaponFighting && dexterity < 17) return -1;
        return 0;
    }

    /// <summary>The dexterity PRC's 3.5 two-weapon rules look at: the base score, or no limit while its switch is off.</summary>
    public static int TwoWeaponDexterity(World w, Creature c) =>
        w.Module.Locals.Ints.GetValueOrDefault("PRC_35_TWO_WEAPON_FIGHTING") != 0 ? CreatureRules.BaseAbility(w, c, NwRules.AbilityDex) : int.MaxValue;

    static bool IsDragonAura(int f) => f is >= 3953 and <= 3959 or >= 1895 and <= 1898 or 1837 or 1838;

    /// <summary>Brew Potion, Scribe Scroll, Craft Wand; PRC: wondrous items, arms and armor, rods, staves, rings.</summary>
    static bool IsItemCreation(int f) => f is >= 944 and <= 946 or >= 2925 and <= 2929;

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
