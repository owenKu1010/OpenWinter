using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Spells;

/// <summary>
/// The save DC a spell gains from the engine's rules (Heighten Spell, Naenkrau), as PRC's scripts read it: a local on the caster
/// while the spell's impact script runs, and while the scripts of the areas of effect it made run. It is what the spell had when it
/// was cast, and only the innermost script's counts.
/// </summary>
public sealed partial class SpellSystem
{
    const string DcLocal = "PRC_DC_ADJUSTMENT";
    readonly Dictionary<uint, int> _dcShown = new();

    sealed class ShownDc : IDisposable
    {
        readonly Dictionary<uint, int> _shown; readonly uint _id; readonly int _before; readonly IDisposable? _local;
        public ShownDc(Dictionary<uint, int> shown, Creature c, int amount)
        {
            (_shown, _id, _before) = (shown, c.Id, shown.GetValueOrDefault(c.Id));
            if (amount == _before) return;
            _local = CreatureRules.AddToLocal(c, DcLocal, amount - _before);
            _shown[_id] = amount;
        }
        public void Dispose()
        {
            if (_local == null) return;
            _local.Dispose();
            if (_before != 0) _shown[_id] = _before; else _shown.Remove(_id);
        }
    }

    IDisposable ShowDc(Creature c, int amount) => new ShownDc(_dcShown, c, amount);

    /// <summary>The DC the spell gains, for the area of effect it makes; none from an item.</summary>
    int AreaDc(GameObject creator, SpellCastInfo info) => creator is Creature c && info.CastItem == GameObject.InvalidId
        ? ForkRaceWords.ImpactLocals(_world, c, info, info.MetaMagicCast).Where(l => l.Local == DcLocal).Sum(l => l.Amount) : 0;

    /// <summary>Runs an area of effect's event with its spell's DC gain in force for its creator.</summary>
    internal void RunAreaEvent(AreaOfEffect aoe, string field, EventContext ctx)
    {
        using var dc = _world.Get(aoe.Creator) is Creature c ? ShowDc(c, aoe.LastSpell?.AreaDc ?? 0) : null;
        _world.RunEvent(aoe, field, ctx);
    }
}
