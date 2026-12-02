namespace OpenWinter.Game.Objects;

public sealed partial class SpellCastInfo
{
    /// <summary>The number <see cref="Spells.ForkCasts"/> keeps this impact under; 0 before it took effect.</summary>
    public int CastId;
    /// <summary>Power points a psionic power was paid for with.</summary>
    public int PowerPoints;
    /// <summary>Spell turning sent this back on its caster (<see cref="Rules.ForkSpellTurning"/>).</summary>
    public bool Turned;
    /// <summary>The creature or object the spell came out of instead of its caster (<see cref="Rules.ForkSpellEmitter"/>).</summary>
    public uint Emitter = GameObject.InvalidId;
}
