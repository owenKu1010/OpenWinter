namespace OpenWinter.Game.Objects;

/// <summary>Spell-casting additions: the target, spell level and how the spell was cast.</summary>
public sealed partial class SpellCastInfo
{
    /// <summary>GetSpellTargetObject (InvalidId for spells cast at a location).</summary>
    public uint Target = GameObject.InvalidId;
    /// <summary>GetSpellTargetLocation (the target object's location for spells cast at an object).</summary>
    public Location TargetLocation = Location.Invalid;
    /// <summary>GetLastSpellLevel: the level the spell was cast at (class spell level, domain level, or innate level); -1 unknown.</summary>
    public int SpellLevel = -1;
    /// <summary>GetSpellCastSpontaneously.</summary>
    public bool Spontaneous;
    /// <summary>Domain level when cast from a domain slot, else 0.</summary>
    public int DomainLevel;
    /// <summary>Cast instantly (ActionCastSpell bInstantSpell).</summary>
    public bool Instant;
    /// <summary>For an area of effect: what its spell's save DC gained when it was cast (SpellSystem.ShowArea).</summary>
    public int AreaDc;

    /// <summary>The level of the slot the spell was cast from (its metamagic included); -1 when it used none.</summary>
    public int SlotLevel = -1;
    /// <summary>A Spellthief's stolen spell: the class it was taken from (the cast itself belongs to no class), else -1.</summary>
    public int StolenClass = -1;
    /// <summary>Creatures that absorbed this cast (a Spellthief's Absorb Spell): nothing of it affects them.</summary>
    public HashSet<uint>? AbsorbedBy;

    public SpellCastInfo Copy()
    {
        var copy = (SpellCastInfo)MemberwiseClone();
        copy.AbsorbedBy = null;   // each twin or arc is saved against by itself
        return copy;
    }
}
