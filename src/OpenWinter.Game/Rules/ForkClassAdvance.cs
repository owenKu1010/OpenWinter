using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 693 (the Legacy Champion, Weapons of Legacy; both rule sets): a class whose levels raise an earlier class's class
/// features. classes.2da ForkClassAdvance lists the levels of the class that do ("2,3,4,5,6,8,9,10"). Each such level picks one
/// of the creature's other classes, recorded in the level history (so losing the level takes it back); that class then counts one
/// level higher wherever its features go by level (<see cref="CreatureRules.EffectiveClassLevel"/>): the feats of its table, its
/// bonus feats, turning, the fork_* tables and so on. Hit Dice, attack, saves and skill points stay, and so does GetLevelByClass.
/// Spellcasting is ForkCastAdvance's and follows the same choice when the class chosen casts.
/// </summary>
public static class ForkClassAdvance
{
    public const string Column = "ForkClassAdvance", Field = "OwClassAdvance";

    /// <summary>Whether this level of the class raises another class's features.</summary>
    public static bool Raises(World w, int cls, int classLevel) =>
        w.Resources.TwoDA("classes").Get(cls, Column).Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => int.TryParse(x, out int l) && l == classLevel);

    /// <summary>The classes a level of <paramref name="provider"/> may raise, the highest level first (what an NPC takes).</summary>
    public static List<int> Targets(World w, Creature c, int provider)
    {
        var classes = w.Resources.TwoDA("classes");
        return c.Classes.Where(k => k.Class != provider && k.Level > 0 && classes.Get(k.Class, Column).Length == 0)
            .OrderByDescending(k => k.Level).Select(k => k.Class).ToList();
    }

    /// <summary>The levels other classes have given <paramref name="cls"/> by choice.</summary>
    public static int Given(Creature c, int cls)
    {
        if (c.Classes.FirstOrDefault(k => k.Class == cls) is not { } mine) return 0;
        return mine.FeatureLevels ??= c.Template.GetList("LvlStatList").Count(e => e.Has(Field) && (int)e.GetInt(Field) == cls);
    }

    public static void Forget(Creature c)
    {
        foreach (var k in c.Classes) k.FeatureLevels = null;
    }
}
