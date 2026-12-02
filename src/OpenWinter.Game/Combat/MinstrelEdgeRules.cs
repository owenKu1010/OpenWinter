using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Minstrel of the Edge (a prestige class of the old class pack, restored): Light Armor Spellcasting and the
/// levels it lends to the Bard Song and the Curse Song. Its own songs are a script (zh_cl_me_song).
/// The class is the one its first feat follows (fork_classfeat.2da, <see cref="DervishRules.Level"/>).
/// </summary>
public static class MinstrelEdgeRules
{
    public const int FeatLightArmor = 27822;
    const int LightArmour = 3;
    const string BardSongScript = "nw_s2_bardsong", CurseSongScript = "x2_s2_cursesong";

    public static int Level(World w, Creature c) => DervishRules.Level(w, c, FeatLightArmor);

    /// <summary>Light Armor Spellcasting: the arcane spell failure of light armour itself does not count (a shield's, an item property's and heavier armour's do).</summary>
    public static bool IgnoresArmourFailure(World w, Creature c, int armourAc) =>
        armourAc >= 1 && armourAc <= LightArmour && Level(w, c) > 0;

    /// <summary>
    /// The levels added to the bard levels a song script reads: half the class (rounded down). Under the classic rules
    /// the Bard Song takes the whole class, as the old class pack's script did; its Curse Song took half.
    /// </summary>
    public static int SongLevels(World w, Creature c, string? script)
    {
        bool bard = string.Equals(script, BardSongScript, StringComparison.OrdinalIgnoreCase);
        if (!bard && !string.Equals(script, CurseSongScript, StringComparison.OrdinalIgnoreCase)) return 0;
        int level = Level(w, c);
        return bard && ForkMetaMagic.Classic(w) ? level : level / 2;
    }
}
