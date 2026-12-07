using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>Request 508: once a round, a creature wearing a material with <c>DimRegen</c> regains those hit points while it stands in dim light or darkness.</summary>
public sealed class ForkMaterialRegen : IWorldSystem
{
    const double Round = 6;
    readonly World _w;
    double _next;

    public ForkMaterialRegen(World w) => _w = w;

    public void Step(float dt)
    {
        if (_w.Time < _next) return;
        bool first = _next == 0;
        _next = _w.Time + Round;
        if (first) return;
        foreach (var wearer in _w.AllObjects.OfType<Creature>().Where(c => !c.IsDead && c.Area != null).ToList())
        {
            LegacyAbilities.Regenerate(_w, wearer);          // request 718
            LegacyAbilities.XrayRound(_w, wearer);           // request 718
            LegacyAbilities.Mind(_w, wearer);                // request 718: a sentient item
            ForkLivingSpell.Round(_w, wearer);               // request 719
            ForkRegeneration.Round(_w, wearer);              // request 732
            _w.System<EffectSystem>().StabilizeRoll(wearer);   // request 743-1
            _w.System<Combat.CombatSystem>().EncounterRound(wearer);   // request 740-3
        }
        if (ForkMaterial.Sheet(_w) is not { } table || Array.IndexOf(table.Columns, "DimRegen") < 0) return;
        foreach (var o in _w.AllObjects.ToList())
            if (o is Creature { IsDead: true } or not Creature || o.Area == null) continue;
            else if (ForkMaterial.DimRegen(_w, (Creature)o) is > 0 and var hp) HitPoints.Heal(_w, o, hp);
    }
}
