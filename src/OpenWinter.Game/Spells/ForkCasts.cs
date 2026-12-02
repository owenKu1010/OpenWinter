using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Spells;

/// <summary>
/// What each spell was when it took effect, kept under a number scripts can hold on to: GetCasterLevel and the like read
/// the caster's last spell, which by the time a delayed command runs may be another one. Every run of an impact script
/// has its own number (a twinned spell has two); the areas of effect it makes carry that number. Nothing here changes
/// what the native functions answer. The fields are saved with the game like any system's.
/// </summary>
public sealed class ForkCasts : IWorldSystem
{
    /// <summary>How many a caster keeps; older ones go, except those an area of effect still uses.</summary>
    public const int KeptPerCaster = 64;
    /// <summary>World seconds after which a number may go whoever cast it.</summary>
    public const double KeptSeconds = 7200;
    public const int SweepEvery = 256;

    /// <summary>The event value under which a running impact script finds its number.</summary>
    public const string EventKey = "CastId";

    /// <summary>One impact; written once, never changed.</summary>
    public sealed class Cast
    {
        public uint Caster;
        public int Spell, CasterLevel, SpellLevel, Class, MetaMagic, BaseDC, Feat, DomainLevel, PowerPoints;
        public bool FromItem, Spontaneous;
        /// <summary>The first target, and the ones the caster picked beyond it (null: none named; <see cref="Rules.ForkCastTargets"/>).</summary>
        public uint Target = GameObject.InvalidId;
        public uint[]? Targets;
        public double At;
    }

    readonly World _world;
    readonly Dictionary<int, Cast> _casts = new();
    readonly Dictionary<uint, List<int>> _byCaster = new();
    int _last;

    public ForkCasts(World world) { _world = world; }
    public void Step(float dt) { }

    public int Last => _last;
    public Cast? Find(int id) => _casts.GetValueOrDefault(id);

    /// <summary>Records the spell that is the caster's <see cref="GameObject.LastSpell"/> now, and numbers it.</summary>
    /// <param name="meta">The metamagic it was cast with (the script may be shown less of it).</param>
    public int Record(GameObject caster, SpellCastInfo info, int meta)
    {
        int id = info.CastId = ++_last;
        _casts[id] = new Cast
        {
            Caster = caster.Id, Spell = info.SpellId, CasterLevel = info.CasterLevel, SpellLevel = info.SpellLevel, Class = info.ClassType,
            MetaMagic = meta, BaseDC = CreatureRules.SpellSaveDC(_world, caster), Feat = info.FeatId, DomainLevel = info.DomainLevel,
            PowerPoints = info.PowerPoints, FromItem = info.CastItem != GameObject.InvalidId, Spontaneous = info.Spontaneous, At = _world.Time,
            Target = info.Target, Targets = info.ExtraTargets?.ToArray(),
        };
        if (!_byCaster.TryGetValue(caster.Id, out var own)) _byCaster[caster.Id] = own = new();
        own.Add(id);
        if (own.Count > KeptPerCaster)
        {
            var used = InUse();
            for (int i = 0; i < own.Count && own.Count > KeptPerCaster;)
                if (used.Contains(own[i])) i++;
                else { _casts.Remove(own[i]); own.RemoveAt(i); }
        }
        if (id % SweepEvery == 0) Sweep();
        return id;
    }

    /// <summary>The number of the cast a running script belongs to: its area of effect's, else the impact script's it runs in; 0 none.</summary>
    public int Current(GameObject? self, EventContext? ev) =>
        self is AreaOfEffect { LastSpell.CastId: > 0 } area ? area.LastSpell.CastId : ev?.Int(EventKey) ?? 0;

    HashSet<int> InUse() => _world.AllObjects.OfType<AreaOfEffect>().Select(a => a.LastSpell?.CastId ?? 0).ToHashSet();

    void Sweep()
    {
        var used = InUse();
        foreach (var (id, cast) in _casts.ToList())
            if (_world.Time - cast.At > KeptSeconds && !used.Contains(id))
            {
                _casts.Remove(id);
                if (_byCaster.TryGetValue(cast.Caster, out var own) && own.Remove(id) && own.Count == 0) _byCaster.Remove(cast.Caster);
            }
    }
}
