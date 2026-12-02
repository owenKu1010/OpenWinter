using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules
{
    /// <summary>
    /// A creature sent away for a while and back when it is up (request 93: the dislocator weapon's 1-100 miles off, XPH;
    /// anything that takes a creature out of play for a time). Players and other creatures alike: the creature stays where
    /// it stood, so a player keeps the area and the camera, but nobody sees or perceives it (DMs still do; a player sees
    /// themselves), it takes no damage (plot), and it can't act (its actions and movement are dropped every step). The time
    /// left is the creature's local float <see cref="LeftLocal"/>, counted down as the world runs: it is kept in a saved
    /// game and in a player's character, so a player away who logs out is still away for the rest of it when back (the
    /// time doesn't run while logged out). GetArea still answers the area it stands in.
    /// </summary>
    public sealed class ForkSendAwaySystem : IWorldSystem
    {
        /// <summary>Creature local float: the seconds left away (public; scripts may read it).</summary>
        public const string LeftLocal = "OW_AWAY_LEFT";
        /// <summary>Internal: the plot flag before (1 off, 2 on), put back on return.</summary>
        internal const string PlotLocal = "OW_AWAY_PLOT";
        const float ScanSeconds = 1f;

        readonly World _world;
        readonly HashSet<uint> _away = new();
        readonly HashSet<uint> _told = new();
        float _scan;

        public ForkSendAwaySystem(World world) { _world = world; }
        public int Order => 58;

        /// <summary>Sends a creature away for <paramref name="seconds"/> (again while away: the time is set anew). False for a dead, destroyed or DM creature, or no time.</summary>
        public bool Send(GameObject o, float seconds)
        {
            if (o is not Creature c || c.IsDestroyed || c.IsDead || c.IsDMAvatar || !(seconds > 0)) return false;
            if (!c.Locals.Floats.ContainsKey(LeftLocal)) c.Locals.Ints[PlotLocal] = c.Plot ? 2 : 1;
            c.Locals.Floats[LeftLocal] = seconds;
            Apply(c);
            return true;
        }

        /// <summary>The seconds the creature is still away; 0 when it isn't.</summary>
        public static float Left(GameObject? o) => o is Creature c && c.Locals.Floats.TryGetValue(LeftLocal, out float left) ? Math.Max(0, left) : 0;

        /// <summary>Brings a creature back now. False when it wasn't away.</summary>
        public bool Return(GameObject? o)
        {
            if (o is not Creature c || !c.Locals.Floats.Remove(LeftLocal)) return false;
            int plot = c.Locals.Ints.GetValueOrDefault(PlotLocal);
            c.Locals.Ints.Remove(PlotLocal);
            if (plot > 0) c.Plot = plot == 2;
            c.SentAway = false;
            _away.Remove(c.Id);
            if (_told.Remove(c.Id) && c.IsPC) _world.Output?.Notify("cutscene", c, new { enabled = c.InCutscene, leftClick = c.CutsceneLeftClick }, c);
            _world.MarkChanged(c);
            return true;
        }

        void Apply(Creature c)
        {
            c.SentAway = true;
            c.Plot = true;
            _away.Add(c.Id);
            Hold(c);
            Tell(c);
            _world.MarkChanged(c);
        }

        void Hold(Creature c)
        {
            if (c.Actions.Count > 0) ActionQueues.Clear(_world, c);
            c.MoveDirection = Vector3.Zero;
        }

        /// <summary>A player loses control while away (the client's cutscene mode), once they are in an area.</summary>
        void Tell(Creature c)
        {
            if (c.IsPC && c.Area != null && _told.Add(c.Id)) _world.Output?.Notify("cutscene", c, new { enabled = true, leftClick = false }, c);
        }

        public void Step(float dt)
        {
            // Creatures away from a saved game or a player's character that just came in.
            if ((_scan -= dt) <= 0)
            {
                _scan = ScanSeconds;
                foreach (var area in _world.Areas)
                    foreach (var o in area.Objects)
                        if (o is Creature c && !c.SentAway && c.Locals.Floats.ContainsKey(LeftLocal)) Apply(c);
            }
            if (_away.Count == 0) return;
            foreach (uint id in _away.ToList())
            {
                if (_world.Get<Creature>(id) is not { } c || c.IsDestroyed) { _away.Remove(id); _told.Remove(id); continue; }
                if (c.Area == null) continue;
                Tell(c);
                Hold(c);
                float left = Left(c) - dt;
                if (left <= 0) Return(c);
                else c.Locals.Floats[LeftLocal] = left;
            }
        }
    }
}

namespace OpenWinter.Game.Objects
{
    public sealed partial class Creature
    {
        /// <summary>Sent away for a while (<see cref="Rules.ForkSendAwaySystem"/>): unseen, unperceived, unharmed, unable to act.</summary>
        public bool SentAway;
    }
}

namespace OpenWinter.Game
{
    public sealed partial class World
    {
        /// <summary>Sends a creature away for some seconds and back where it stood when they are up (request 93; <see cref="Rules.ForkSendAwaySystem"/>).</summary>
        public bool SendAway(GameObject creature, float seconds) => System<Rules.ForkSendAwaySystem>().Send(creature, seconds);
    }
}
