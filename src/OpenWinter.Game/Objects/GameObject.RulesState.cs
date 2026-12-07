namespace OpenWinter.Game.Objects;

/// <summary>The spell (or feat-granted spell) an object is casting or last cast. Spell-casting code fills it.</summary>
public sealed partial class SpellCastInfo
{
    public int SpellId = -1;
    public int CasterLevel;
    /// <summary>Request 768: energy resistance this one cast gets past (OW_NEXT_IGNORE_RESIST, taken as it was cast).</summary>
    public int IgnoreResist;
    /// <summary>The fork_magic caster level bonus is in <see cref="CasterLevel"/> already (request 637, a natively handled cast).</summary>
    public bool NativeLevelAdded;
    /// <summary>Spell Thematics' +1 is in <see cref="CasterLevel"/> already (request 686, a slot cast).</summary>
    public bool ThematicAdded;
    public int MetaMagic;
    /// <summary>All the metamagic of the cast while its script, which is shown only part of it, runs (else the same as <see cref="MetaMagic"/>).</summary>
    public int MetaMagicCast { get => _fullMeta ?? MetaMagic; set => _fullMeta = value; }
    int? _fullMeta;
    /// <summary>FEAT_* the spell came from, or -1.</summary>
    public int FeatId = -1;
    /// <summary>CLASS_TYPE_* the spell was cast as, or 255 (item, innate ability).</summary>
    public int ClassType = 255;
    /// <summary>Explicit save DC (items, spell-like abilities), or -1 to compute it.</summary>
    public int SaveDC = -1;
    public uint CastItem = GameObject.InvalidId;
    /// <summary>Game time the spell went off (Cooperative Spell looks for partners who cast it this round).</summary>
    public double CastAt = double.NegativeInfinity;
}

/// <summary>Damage bookkeeping (GetLastDamager, GetDamageDealtByType) and spell context shared by all objects.</summary>
public abstract partial class GameObject
{
    /// <summary>The object that last damaged this one.</summary>
    public uint LastDamager = InvalidId;
    /// <summary>Damage of the most recent hit, by DAMAGE_TYPE_* bit. Combat/effects code records it with <see cref="Rules.CreatureRules.RecordDamage"/>.</summary>
    public readonly Dictionary<int, int> LastDamageByType = new();
    /// <summary>Current or last spell cast by this object (or that created this area of effect).</summary>
    public SpellCastInfo? LastSpell;
}
