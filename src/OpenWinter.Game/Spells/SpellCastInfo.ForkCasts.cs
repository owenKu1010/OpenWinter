namespace OpenWinter.Game.Objects;

public sealed partial class SpellCastInfo
{
    /// <summary>The number <see cref="Spells.ForkCasts"/> keeps this impact under; 0 before it took effect.</summary>
    public int CastId;
    /// <summary>Power points a psionic power was paid for with.</summary>
    public int PowerPoints;
    /// <summary>Points of energy resistance this cast's damage ignores (request 768 (1)).</summary>
    public int IgnoreResist;
    /// <summary>Spell turning sent this back on its caster (<see cref="Rules.ForkSpellTurning"/>).</summary>
    public bool Turned;
    /// <summary>The creature or object the spell came out of instead of its caster (<see cref="Rules.ForkSpellEmitter"/>).</summary>
    public uint Emitter = GameObject.InvalidId;
    /// <summary>Targets the caster picked beyond the first (<see cref="Rules.ForkCastTargets"/>); null: none named.</summary>
    public List<uint>? ExtraTargets;
    /// <summary>The engine's own pre-cast checks were asked and passed (<see cref="Rules.ForkPreCast"/>).</summary>
    public bool PreCastDone;
    /// <summary>A copy of a spell cast by a script (<see cref="Rules.ForkCastAs"/>): its save DC takes <see cref="SpellLevel"/> as given.</summary>
    public bool Copied;
    /// <summary>A spell-like-ability cast (<see cref="Rules.ForkSpellLikeAbility"/>): its save DC may use another ability than Charisma.</summary>
    public bool SpellLike;
    /// <summary>The ability an ability entry names for its save DC (<see cref="SpellAbility.DcAbility"/>), or -1.</summary>
    public int SlaDcAbility = -1;
}
