namespace OpenWinter.Game.Objects;

public sealed partial class AreaOfEffect
{
    /// <summary>接口 260: a zone of truth: the save DC those who come in roll against (0 none), which save, and its save type.</summary>
    public int TruthDC, TruthSave = 3, TruthSaveType;
    /// <summary>接口 260 (不照书清单·追加五): when above 0 each who comes in first rolls spell resistance against this caster level (TruthSpell: the spell or power row, for power resistance); one that resists is not held.</summary>
    public int TruthResistLevel, TruthSpell = -1;
    /// <summary>接口 260: who failed the save and can't lie while inside, and who made it.</summary>
    public readonly HashSet<uint> TruthHeld = new(), TruthFree = new();
    /// <summary>接口 262: how bright it is inside, in percent of the usual light (0 pitch dark, 100 unchanged, 200 twice as bright); -1 not set.</summary>
    public int LightPercent = -1;
}
