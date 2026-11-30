using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Progression;

/// <summary>
/// Languages (a fork addition, tabletop rules; OW_RULES_CLASSIC turns them off). The module's data holds the list
/// (fork_language.2da) and its scripts do the learning; the engine offers it when a player enters or takes a level, and
/// checks cls_pres_* LANG rows. A character's languages are the bits of the local int <see cref="Local"/>.
/// </summary>
public static class ForkLanguages
{
    public const string Local = "ZH_LANG", PickScript = "zh_lang_pick";

    static bool Tabletop(World w) => w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) == 0;

    public static bool Missing(World w, Creature c, int language) =>
        Tabletop(w) && (uint)language < 31 && (c.Locals.Ints.GetValueOrDefault(Local) & (1 << language)) == 0;

    /// <summary>LANGPICK: of the languages in the bit mask, at least <paramref name="count"/> must be known.</summary>
    public static bool TooFew(World w, Creature c, int among, int count) =>
        Tabletop(w) && System.Numerics.BitOperations.PopCount((uint)(c.Locals.Ints.GetValueOrDefault(Local) & among)) < count;

    public static string Name(World w, int language) =>
        w.Resources.TwoDA("fork_language").GetInt(language, "Name", -1) is >= 0 and var strref ? w.Resources.TlkString((uint)strref) : $"#{language}";

    /// <summary>Lets the module's script show what the player can learn now (nothing happens without that script).</summary>
    public static void Offer(World w, Creature c)
    {
        if (c.IsPC && Tabletop(w)) w.Scripts?.Run(PickScript, c.Id);
    }
}
