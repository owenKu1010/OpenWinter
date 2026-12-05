using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules
{
    /// <summary>
    /// Command Plants' second use (request 415 item 6): an ordinary plant (a tree, a bush, a vine: a placeable) or a plant
    /// creature acts for a while as a creature that the caster commands, and is a plant again when the time is up.
    /// A plant creature (racial type Plant) is put into the caster's service as a dominated associate (follow, attack, guard
    /// like any other associate) and let go when the time ends. A placeable plant is swapped for a creature made from the
    /// blueprint the script names (the animated plant's stats: the script picks them by the plant's size, as the book's
    /// hit-dice limit asks), put in the caster's service the same way; the placeable is kept (its whole state, in the
    /// creature's local string <see cref="PlantLocal"/>) and stands again where the creature is when time is up. A creature
    /// that dies stays dead: the plant is gone with it. A rooted plant may be given a leash (metres from where it was rooted;
    /// 0 = free to walk, a tiny number = it can only lash out): it is held there however it is told to go. Both rule sets.
    /// </summary>
    public sealed class ForkPlantsSystem : IWorldSystem
    {
        /// <summary>Creature local float: seconds left animated (public).</summary>
        public const string LeftLocal = "OW_ANIM_LEFT";
        /// <summary>Creature local float: the leash in metres, 0 = none (public).</summary>
        public const string LeashLocal = "OW_ANIM_LEASH";
        /// <summary>Creature local string: "x,y,z" where the plant is rooted (public).</summary>
        public const string RootLocal = "OW_ANIM_ROOT";
        /// <summary>Creature local string: the animated placeable plant, saved to stand again (internal).</summary>
        internal const string PlantLocal = "OW_ANIM_PLANT";

        public const int Done = 1, NotPlant = 2, BadTarget = -1, TooBig = -3, NoBlueprint = -4, Taken = -6;
        const float ScanSeconds = 0.5f;

        readonly World _world;
        readonly HashSet<uint> _active = new();
        float _scan, _rescan;

        public ForkPlantsSystem(World world) { _world = world; }
        public int Order => 59;

        static readonly string[] PlantWords = { "tree", "bush", "shrub", "vine", "plant", "flower", "mushroom", "fern", "hedge", "weed", "sapling", "stump" };

        /// <summary>Whether a thing is a plant: a plant creature, anything marked OW_PLANT, or a placeable shaped like one.</summary>
        public static bool IsPlant(World w, GameObject o)
        {
            if (ForkNature.IsPlant(w, o)) return true;
            if (o is not Placeable p) return false;
            string label = "";
            try { label = w.Resources.TwoDA("placeables").Get(p.Appearance, "Label") ?? ""; } catch (Exception) { }
            foreach (string word in PlantWords) if (label.Contains(word, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool IsAnimated(Creature c) => c.Locals.Floats.ContainsKey(LeftLocal);

        public static float Left(GameObject? o) => o is Creature c && c.Locals.Floats.TryGetValue(LeftLocal, out float f) ? Math.Max(0, f) : 0;

        /// <summary>
        /// Animates <paramref name="target"/> for <paramref name="seconds"/> under <paramref name="master"/>. A placeable needs
        /// <paramref name="resref"/>, the creature blueprint it becomes; <paramref name="maxHitDice"/> above 0 refuses a creature with more
        /// hit dice. Returns <see cref="Done"/> or the reason; the second result is the commanded creature.
        /// </summary>
        public (int Status, Creature? Plant) Animate(GameObject target, float seconds, Creature master, string resref, float leash, int maxHitDice)
        {
            if (master.IsDestroyed || master.IsDead || master.Area == null || !(seconds > 0)) return (BadTarget, null);
            if (target is not (Creature or Placeable) || target.IsDestroyed) return (BadTarget, null);
            if (!IsPlant(_world, target)) return (NotPlant, null);
            if (target is Creature existing)
            {
                if (existing.IsDead || existing.IsPC || existing == master || existing.Area == null) return (BadTarget, null);
                if (IsAnimated(existing)) { existing.Locals.Floats[LeftLocal] = seconds; existing.Locals.Touch(LeftLocal); return (Done, existing); }
                if (existing.Master != GameObject.InvalidId) return (Taken, null);
                if (maxHitDice > 0 && existing.TotalLevel > maxHitDice) return (TooBig, null);
                Begin(existing, master, seconds, leash, existing.Position);
                return (Done, existing);
            }
            if (target is not Placeable p || p.Area is not { } area) return (BadTarget, null);
            if (resref.Length == 0 || _world.Creatures.FromBlueprint(resref) is not { } probe) return (NoBlueprint, null);
            int hd = probe.TotalLevel;
            _world.Destroy(probe);
            if (maxHitDice > 0 && hd > maxHitDice) return (TooBig, null);
            if (ObjectSerializer.ToBytes(_world, p, saveObjectState: true) is not { } bytes) return (BadTarget, null);
            var at = p.Position;
            float facing = p.FacingDegrees;
            _world.Destroy(p);
            if (Scripting.Functions.ObjectFunctions.Spawn(_world, 1, resref, area, at, facing * MathF.PI / 180f) is not Creature plant)
            {
                Stand(bytes, new Location(area.Id, at, facing));
                return (NoBlueprint, null);
            }
            plant.Locals.Strings[PlantLocal] = Convert.ToBase64String(bytes);
            plant.Locals.Touch(PlantLocal);
            Begin(plant, master, seconds, leash, at);
            return (Done, plant);
        }

        void Stand(byte[] bytes, Location at)
        {
            if (ObjectSerializer.FromBytes(_world, bytes, at, null, loadObjectState: true) is Placeable p)
                WorldObjects.WalkmeshBuilder.Refresh(_world, p);
        }

        void Begin(Creature plant, Creature master, float seconds, float leash, Vector3 root)
        {
            plant.Locals.Floats[LeftLocal] = seconds;
            plant.Locals.Floats[LeashLocal] = Math.Max(0, leash);
            plant.Locals.Strings[RootLocal] = string.Create(CultureInfo.InvariantCulture, $"{root.X:0.###},{root.Y:0.###},{root.Z:0.###}");
            plant.Locals.Touch(LeftLocal); plant.Locals.Touch(LeashLocal); plant.Locals.Touch(RootLocal);
            AssociateService.Add(_world, master, plant, AssociateService.Dominated);
            _active.Add(plant.Id);
            _world.MarkChanged(plant);
        }

        /// <summary>Ends it now: the plant is let go (a plant creature) or stands again as the placeable (an animated one). False when it wasn't animated.</summary>
        public bool End(GameObject? o)
        {
            if (o is not Creature c || !IsAnimated(c)) return false;
            _active.Remove(c.Id);
            if (_world.Get<Creature>(c.Master) is { } master) AssociateService.Remove(_world, master, c);
            c.Locals.Floats.Remove(LeftLocal);
            c.Locals.Floats.Remove(LeashLocal);
            c.Locals.Strings.Remove(RootLocal);
            if (c.Locals.Strings.Remove(PlantLocal, out string? saved))
            {
                if (!c.IsDead && c.Area is { } area && saved.Length > 0)
                {
                    var back = new Location(area.Id, c.Position, c.FacingDegrees);
                    _world.Destroy(c);
                    Stand(Convert.FromBase64String(saved), back);
                }
                return true;
            }
            if (!c.IsDestroyed) { ActionQueues.Clear(_world, c); _world.MarkChanged(c); }
            return true;
        }

        static bool TryRoot(Creature c, out Vector3 root)
        {
            root = default;
            var parts = (c.Locals.Strings.GetValueOrDefault(RootLocal) ?? "").Split(',');
            if (parts.Length != 3) return false;
            var ci = CultureInfo.InvariantCulture;
            if (!float.TryParse(parts[0], ci, out float x) || !float.TryParse(parts[1], ci, out float y) || !float.TryParse(parts[2], ci, out float z)) return false;
            root = new Vector3(x, y, z);
            return true;
        }

        public void Step(float dt)
        {
            _scan += dt; _rescan += dt;
            if (_scan < ScanSeconds) return;
            float elapsed = _scan;
            _scan = 0;
            if (_rescan >= 2f)
            {
                // Animated plants from a saved game that just came in.
                _rescan = 0;
                foreach (var area in _world.Areas)
                    foreach (var o in area.Objects)
                        if (o is Creature c && IsAnimated(c)) _active.Add(c.Id);
            }
            foreach (uint id in _active.ToList())
            {
                if (_world.Get<Creature>(id) is not { } c) { _active.Remove(id); continue; }
                if (c.IsDead) { End(c); continue; }
                if (c.Area == null) continue;
                float left = Left(c) - elapsed;
                if (left <= 0 || _world.Get<Creature>(c.Master) == null) { End(c); continue; }
                c.Locals.Floats[LeftLocal] = left;
                float leash = c.Locals.Floats.GetValueOrDefault(LeashLocal);
                if (leash > 0 && TryRoot(c, out var root))
                {
                    var off = c.Position - root; off.Z = 0;
                    if (off.Length() > leash)
                    {
                        var held = root + Vector3.Normalize(off) * leash;
                        held.Z = c.Position.Z;
                        c.Position = held;
                        c.Area.CreatureGrid.Update(c);
                        ActionQueues.Clear(_world, c);
                        c.MoveDirection = Vector3.Zero;
                        _world.MarkChanged(c);
                    }
                }
            }
        }
    }
}
