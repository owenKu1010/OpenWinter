using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// PRC's scripts work out a spell's save DC themselves (PRCGetSaveDC): the spell's level comes from a spells.2da column
/// named in the script for the classes it knows, and from the class's cls_spell_* table for the rest. A class that casts
/// from its own spells.2da column (classes.2da SpellTableColumn) and has no such table gets level 0 there, and often the
/// wrong ability too. While such a class's spell runs its script the engine's own DC goes into the local PRC leaves to
/// builders for this (PRC_DC_BASE_OVERRIDE: PRC still adds its feats and the target's part on top), so the scripts
/// needn't change. Under both rule sets.
/// ponytail: only the impact script itself sees it, like <see cref="CreatureRules.PrcCasterLevelAdjustment"/>; a delayed
/// command or an area's heartbeat should ask OW_CastDC.
/// </summary>
public static class PrcSpellDc
{
    public const string BaseOverride = "PRC_DC_BASE_OVERRIDE", TotalOverride = "PRC_DC_TOTAL_OVERRIDE";

    /// <summary>The spells.2da columns PRCGetSpellSaveDC reads for the classes written into it.</summary>
    static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        "Bard", "Assassin", "Cleric", "Druid", "Ranger", "Paladin", "Cultist", "Nentyar", "Telflammar", "Domiel", "Sohei",
        "Bahamut", "Blackguard", "Chalice", "MiddleCircle", "SoLight", "Blighter", "Healer", "Shaman", "Wiz_Sorc",
    };

    /// <summary>Whether PRC's scripts can't find this class's spell levels: its own column, and no cls_spell_* table.</summary>
    public static bool Unknown(World w, int cls)
    {
        if (cls < 0 || !CreatureRules.IsSpellCaster(w, cls)) return false;
        string column = CreatureRules.SpellColumn(w, cls);
        if (column.Length == 0 || Known.Contains(column)) return false;
        // GetFileForClass: "cls_spell" + the feats table's name past its first eight characters.
        string feats = w.Resources.TwoDA("classes").Get(cls, "FeatsTable");
        return feats.Length <= 8 || !w.Resources.Contains("cls_spell" + feats[8..], ResType.TwoDA);
    }

    /// <summary>Puts the DC of the caster's current spell where PRC reads it, until disposed; null when PRC gets it right or the module set its own.</summary>
    public static IDisposable? Override(World w, GameObject caster, SpellCastInfo info)
    {
        if (caster is not Creature c || info.CastItem != GameObject.InvalidId || !Unknown(w, info.ClassType)) return null;
        if (c.Locals.Ints.GetValueOrDefault(BaseOverride) != 0 || c.Locals.Ints.GetValueOrDefault(TotalOverride) != 0) return null;
        return new Held(c, CreatureRules.SpellSaveDC(w, c));
    }

    sealed class Held : IDisposable
    {
        readonly Creature _c; readonly int _dc;
        public Held(Creature c, int dc) { (_c, _dc) = (c, dc); c.Locals.Ints[BaseOverride] = dc; }
        // A script that changed it keeps what it put there.
        public void Dispose() { if (_c.Locals.Ints.GetValueOrDefault(BaseOverride) == _dc) _c.Locals.Ints.Remove(BaseOverride); }
    }
}
