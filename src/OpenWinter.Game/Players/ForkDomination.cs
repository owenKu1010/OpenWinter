using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting.Functions;

namespace OpenWinter.Game.Players;

/// <summary>
/// A player character under another creature's will (a fork addition, request 151; MM p.8 Enslave, PHB dominate
/// person): under the tabletop rules its player still sees through it but cannot order it, and it keeps by its lord
/// and attacks the lord's enemies - its own friends, when the lord is theirs. It casts nothing and uses no item.
/// It ends when the lord dies or is gone, when the effect it hangs on is gone (dispelled, removed, run out), when it
/// dies, or when a script ends it. What it stands on is two locals on the character, so a save keeps it.
/// Classic rules: nothing (a player character is not dominated there).
/// </summary>
public sealed class ForkDomination : IWorldSystem
{
    /// <summary>Creature local object: the lord of a dominated player character.</summary>
    public const string LordLocal = "OW_DOMINATED_BY";
    /// <summary>
    /// Creature local string: what the domination hangs on. Not set: until a script ends it. <see cref="ByEffect"/>:
    /// while it has an EffectDominated made by its lord. Anything else: while it has an effect with that tag.
    /// </summary>
    public const string TagLocal = "OW_DOMINATED_TAG";
    public const string ByEffect = "*";
    public const string BeginMessage = "Your will is not your own: you cannot act.";
    public const string RefusedMessage = "You cannot act: you are dominated.";
    public const string EndMessage = "Your will is your own again.";
    public const int Done = 1, Classic = 2, NotPlayerCharacter = 3, BadLord = 4;

    /// <summary>How far from itself the dominated character looks for the lord's enemies, in metres.</summary>
    public const float Reach = 15f;
    const float Every = 0.5f, FindEvery = 5f;

    readonly World _world;
    readonly HashSet<uint> _thralls = [];
    float _wait, _find;

    public ForkDomination(World world) => _world = world;

    /// <summary>Whether the creature is a dominated player character (its player's orders are refused).</summary>
    public static bool Is(Creature c) => c.Locals.Objects.ContainsKey(LordLocal);

    /// <summary>The lord of a dominated player character, or null.</summary>
    public static Creature? Lord(World w, Creature c) =>
        c.Locals.Objects.TryGetValue(LordLocal, out uint id) ? w.Get(id) as Creature : null;

    /// <summary>
    /// Puts a player character under <paramref name="lord"/>'s will. <paramref name="tag"/>: see <see cref="TagLocal"/>
    /// (apply the effect first). Returns <see cref="Done"/>, <see cref="Classic"/>, <see cref="NotPlayerCharacter"/>
    /// (dominate anything else with EffectDominated) or <see cref="BadLord"/> (itself, dead, gone).
    /// </summary>
    public int Begin(Creature thrall, Creature? lord, string tag = "")
    {
        if (!ForkRaceGaps.Tabletop(_world)) return Classic;
        if (!thrall.IsPC || thrall.IsDMAvatar) return NotPlayerCharacter;
        if (lord == null || lord == thrall || lord.IsDestroyed || lord.IsDead || thrall.IsDead) return BadLord;
        bool was = Is(thrall);
        thrall.Locals.Objects[LordLocal] = lord.Id;
        if (tag.Length > 0) thrall.Locals.Strings[TagLocal] = tag; else thrall.Locals.Strings.Remove(TagLocal);
        _thralls.Add(thrall.Id);
        if (!was)
        {
            thrall.DriveInput = null;
            ActionQueues.Clear(_world, thrall);
            _world.Output?.SendMessage(thrall, BeginMessage);
        }
        return Done;
    }

    /// <summary>Gives a dominated player character back to its player. False: it was not dominated.</summary>
    public bool End(Creature thrall)
    {
        _thralls.Remove(thrall.Id);
        if (!thrall.Locals.Objects.Remove(LordLocal)) return false;
        thrall.Locals.Strings.Remove(TagLocal);
        if (!thrall.IsDestroyed)
        {
            ActionQueues.Clear(_world, thrall);
            _world.Output?.SendMessage(thrall, EndMessage);
        }
        return true;
    }

    public void Step(float dt)
    {
        // After a load the list is empty and the locals are not: look for them now and then.
        if ((_find -= dt) <= 0)
        {
            _find = FindEvery;
            foreach (var c in _world.AllObjects.OfType<Creature>())
                if (c.IsPC && Is(c)) _thralls.Add(c.Id);
        }
        if (_thralls.Count == 0 || (_wait -= dt) > 0) return;
        _wait = Every;
        foreach (uint id in _thralls.ToList())
        {
            if (_world.Get(id) is not Creature c || c.IsDestroyed || !Is(c)) { _thralls.Remove(id); continue; }
            var lord = Lord(_world, c);
            if (lord == null || lord.IsDestroyed || lord.IsDead || c.IsDead || !Holds(c, lord) || !ForkRaceGaps.Tabletop(_world)) { End(c); continue; }
            if (c.Area != null && ActionQueues.Accepts(c)) Think(c, lord);
        }
    }

    static bool Holds(Creature c, Creature lord)
    {
        if (!c.Locals.Strings.TryGetValue(TagLocal, out var tag) || tag.Length == 0) return true;
        return tag == ByEffect
            ? c.Effects.Any(e => e.Type == CombatK.EffectDominated && e.Creator == lord.Id)
            : c.Effects.Any(e => e.Tag == tag);
    }

    void Think(Creature c, Creature lord)
    {
        var current = c.Actions.FirstOrDefault();
        if (current is AttackAction) return;
        if ((c.InCombat || lord.InCombat) && Enemy(c, lord) is { } foe)
        {
            ActionQueues.Clear(_world, c);
            c.Actions.Add(new AttackAction { Target = foe.Id });
            _world.System<CombatSystem>().EnterCombat(c, foe);
            return;
        }
        if (lord.Area != c.Area) return;
        if (current is CommandFunctions.FollowAction { } follow && follow.Leader == lord.Id) return;
        if (current != null) ActionQueues.Clear(_world, c);
        c.Actions.Add(new CommandFunctions.FollowAction { Leader = lord.Id, Distance = 3f });
    }

    /// <summary>The nearest living enemy of the lord that the dominated character can see within <see cref="Reach"/>.</summary>
    Creature? Enemy(Creature c, Creature lord)
    {
        Creature? best = null; float bestDistance = Reach;
        foreach (var other in c.Area!.Objects.OfType<Creature>())
        {
            if (other == c || other == lord || other.IsDestroyed || HitPoints.IsDead(other) || !_world.Factions.IsEnemyOf(lord, other)) continue;
            float d = Vector3.Distance(c.Position, other.Position);
            if (d >= bestDistance || !CombatVision.CanSee(_world, c, other)) continue;
            best = other; bestDistance = d;
        }
        return best;
    }
}
