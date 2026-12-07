using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;
using System.Numerics;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Sigil, the City of Doors, and the Lady of Pain's rule over it (DMG 3.5 p.166–167; Planescape's In the Cage p.15, 54,
/// 62–65, 73; Planar Handbook 3.5 p.142). Under any rules. An area with the local int OW_SIGIL is part of the city:
/// <list type="bullet">
/// <item>Sealed: no plane travel leads in or out of it (plane shift, gate, astral projection and the like), whatever
/// the traveller; only its portals do (<see cref="PlaneTravelFlags.Portal"/>, <see cref="ForkPlanePortals"/>).
/// Teleporting within the city is untouched.</item>
/// <item>Who worships the Lady (a creature whose deity names "Lady of Pain" or 痛苦女士) is flayed by her shadow: killed.</item>
/// <item>Who attacks or hurts a dabus (a creature with the local int OW_SIGIL_DABUS), or hurts one of the city's portals
/// (a placeable with the local string OW_PLANE_PORTAL), is mazed: sent alone into a maze of its own, a copy of the area
/// owp_sig_maze (area local int OW_SIGIL_MAZE_AREA). A script mazes a creature by setting its local int OW_SIGIL_MAZE.</item>
/// <item>The books give no way out of a maze, only that some got out by a wish. Here wish or miracle cast in a maze frees
/// the caster, and a script does so by setting the prisoner's local int OW_SIGIL_FREE: back to Sigil's entry
/// (OW_SIGIL_ENTRY in owp_sigil), and the empty maze is destroyed.</item>
/// <item>So that a lone character is not held for ever with no DM (a rule of this game, on the maze spell's Intelligence
/// DC 20, PH p.252): somewhere far off in the maze is a way out. A player who comes within 4 m of it makes an
/// Intelligence check DC 20, +2 for each time it has failed; passing frees, failing moves the way elsewhere.</item>
/// </list>
/// </summary>
public static class ForkSigil
{
    public const string SigilLocal = "OW_SIGIL", MazeAreaLocal = "OW_SIGIL_MAZE_AREA", DabusLocal = "OW_SIGIL_DABUS";
    public const string MazeLocal = "OW_SIGIL_MAZE", FreeLocal = "OW_SIGIL_FREE", MazedLocal = "OW_SIGIL_MAZED";
    public const string MazeBlueprint = "owp_sig_maze", SigilBlueprint = "owp_sigil", SigilEntry = "OW_SIGIL_ENTRY";
    public const string ExitLocal = "OW_SIGIL_EXIT", TriesLocal = "OW_SIGIL_TRIES";
    /// <summary>The maze spell's Intelligence DC, how much each failed try adds, and how near the way out is felt.</summary>
    public const int ExitDc = 20, TryBonus = 2;
    public const float ExitReach = 4f;
    static readonly string[] HerNames = { "lady of pain", "痛苦女士", "痛苦夫人" };
    static readonly string[] Wishes = { "wish", "miracle" };

    /// <summary>Whether the area is part of Sigil (its mazes too).</summary>
    public static bool InSigil(Area? a) => a != null && a.Locals.Ints.GetValueOrDefault(SigilLocal) != 0;

    /// <summary>Whether the area is one of the Lady's mazes.</summary>
    public static bool IsMaze(Area? a) => a != null && a.Locals.Ints.GetValueOrDefault(MazeAreaLocal) != 0;

    /// <summary>Whether the creature's deity is the Lady of Pain.</summary>
    public static bool WorshipsHer(Creature c) =>
        c.Deity.Length > 0 && HerNames.Any(n => c.Deity.Contains(n, StringComparison.OrdinalIgnoreCase));

    /// <summary>Once a second (from <see cref="ForkPlaneSystem"/>): worshippers, those who hurt dabus or portals, scripts' marks.</summary>
    public static void Step(World w)
    {
        var combat = w.System<CombatSystem>();
        foreach (var o in w.AllObjects.Where(x => !x.IsDestroyed && InSigil(x.Area)).ToList())
        {
            if (o is Creature c && !c.IsDead)
            {
                if (WorshipsHer(c)) { Flay(w, c); continue; }
                if (c.Locals.Ints.GetValueOrDefault(FreeLocal) != 0) { Free(w, c); continue; }
                if (c.Locals.Ints.GetValueOrDefault(MazeLocal) != 0) { Maze(w, c); continue; }
                if (c.IsPC && IsMaze(c.Area)) Seek(w, c, n => Random.Shared.Next(1, n + 1));
                if (c.Locals.Ints.GetValueOrDefault(DabusLocal) == 0) continue;
                foreach (uint id in new[] { c.LastDamager, combat.TryState(c)?.LastAttacker ?? GameObject.InvalidId })
                    if (w.Get<Creature>(id) is { IsDead: false } foe && foe != c && foe.Locals.Ints.GetValueOrDefault(DabusLocal) == 0) Maze(w, foe);
                c.LastDamager = GameObject.InvalidId;
                if (combat.TryState(c) is { } s) s.LastAttacker = GameObject.InvalidId;
            }
            else if (o is Placeable p && p.Locals.Strings.GetValueOrDefault(ForkPlanePortals.PortalLocal) is { Length: > 0 }
                && p.LastDamager != GameObject.InvalidId)
            {
                if (w.Get<Creature>(p.LastDamager) is { IsDead: false } foe) Maze(w, foe);
                p.LastDamager = GameObject.InvalidId;
            }
        }
    }

    /// <summary>The Lady's shadow falls on the creature.</summary>
    public static void Flay(World w, Creature c)
    {
        Tell(w, c, "The Lady of Pain suffers no worship. Her shadow falls across you, and you are flayed.");
        HitPoints.Kill(w, c, GameObject.InvalidId, spectacular: true);
    }

    /// <summary>Sends the creature alone into a new maze; the maze, or null when the module has no maze to copy.</summary>
    public static Area? Maze(World w, Creature c)
    {
        if (c.Locals.Ints.Remove(MazeLocal)) c.Locals.Touch(MazeLocal);
        if (IsMaze(c.Area)) return c.Area;
        if (AreaInstancing.Create(w, MazeBlueprint, "OW_SIGIL_MAZE_" + c.Id, "") is not { } maze) return null;
        maze.Locals.Ints[SigilLocal] = 1; maze.Locals.Touch(SigilLocal);
        maze.Locals.Ints[MazeAreaLocal] = 1; maze.Locals.Touch(MazeAreaLocal);
        var mark = maze.Objects.OfType<Waypoint>().FirstOrDefault(o => !o.IsDestroyed);
        var to = new Location(maze.Id, mark?.Position ?? new System.Numerics.Vector3(10, 10, 0), 0);
        c.Locals.Ints[MazedLocal] = (int)maze.Id; c.Locals.Touch(MazedLocal);
        Tell(w, c, "You have angered the Lady of Pain. The streets twist about you, and you find yourself alone in her maze.");
        Tell(w, c, "Every maze has a seam somewhere. Search the alleys for the way out.");
        c.Locals.Ints.Remove(TriesLocal); c.Locals.Touch(TriesLocal);
        c.Locals.Locations.Remove(ExitLocal); c.Locals.Touch(ExitLocal);
        ActionQueues.Clear(w, c);
        Movement.Stop(c);
        w.Jump(c, to);
        return maze;
    }

    /// <summary>
    /// A prisoner's search for the way out: hides one when there is none, and on coming to it makes the check with the
    /// die given. True when it got out.
    /// </summary>
    public static bool Seek(World w, Creature c, Func<int, int> die)
    {
        if (c.Area is not { } maze || !IsMaze(maze)) return false;
        if (!c.Locals.Locations.TryGetValue(ExitLocal, out var exit) || exit.Area != maze.Id) { Hide(w, c, maze); return false; }
        if (Vector2.Distance(new(c.Position.X, c.Position.Y), new(exit.Position.X, exit.Position.Y)) > ExitReach) return false;
        int tries = c.Locals.Ints.GetValueOrDefault(TriesLocal);
        int roll = die(20), bonus = CreatureRules.AbilityModifier(w, c, NwRules.AbilityInt) + TryBonus * tries;
        if (roll + bonus >= ExitDc) return Free(w, c);
        c.Locals.Ints[TriesLocal] = tries + 1; c.Locals.Touch(TriesLocal);
        Tell(w, c, "You lose the seam: the walls close, and the way out is now somewhere else.");
        Hide(w, c, maze);
        return false;
    }

    /// <summary>Puts the way out on ground the prisoner can walk to, among the farthest such spots.</summary>
    static void Hide(World w, Creature c, Area maze)
    {
        var spots = new List<Vector3>();
        for (float x = 2.5f; x < maze.Width * 10f; x += 2.5f)
            for (float y = 2.5f; y < maze.Height * 10f; y += 2.5f)
                if (maze.Walkmesh.HighestGround(x, y) is { } z && Vector2.Distance(new(x, y), new(c.Position.X, c.Position.Y)) > ExitReach * 2)
                    spots.Add(new Vector3(x, y, z));
        if (spots.Count == 0) return;
        var finder = maze.MovementPathfinder;
        var far = spots.OrderByDescending(s => Vector3.DistanceSquared(s, c.Position)).Where(s => finder.FindPath(c.Position, s) != null).Take(6).ToList();
        if (far.Count == 0) return;
        c.Locals.Locations[ExitLocal] = new Location(maze.Id, far[Random.Shared.Next(far.Count)], 0);
        c.Locals.Touch(ExitLocal);
    }

    /// <summary>Takes the creature out of its maze to Sigil's entry and destroys the empty maze; false when it is in none.</summary>
    public static bool Free(World w, Creature c)
    {
        if (c.Locals.Ints.Remove(FreeLocal)) c.Locals.Touch(FreeLocal);
        if (c.Area is not { } maze || !IsMaze(maze)) return false;
        if (ForkPlanePortals.Place(w, SigilBlueprint, ForkPlanes.Of(w, maze)) is not { } sigil) return false;
        var mark = sigil.Objects.OfType<Waypoint>().FirstOrDefault(o => !o.IsDestroyed && o.Tag.Equals(SigilEntry, StringComparison.OrdinalIgnoreCase))
            ?? sigil.Objects.OfType<Waypoint>().FirstOrDefault(o => !o.IsDestroyed);
        var to = new Location(sigil.Id, mark?.Position ?? new System.Numerics.Vector3(sigil.Width * 5f, sigil.Height * 5f, 0), 0);
        if (c.Locals.Ints.Remove(MazedLocal)) c.Locals.Touch(MazedLocal);
        c.Locals.Locations.Remove(ExitLocal); c.Locals.Touch(ExitLocal);
        c.Locals.Ints.Remove(TriesLocal); c.Locals.Touch(TriesLocal);
        Tell(w, c, "The maze unravels, and you stand again in the streets of Sigil.");
        ActionQueues.Clear(w, c);
        Movement.Stop(c);
        w.Jump(c, to);
        w.After(0, () => { if (!maze.Objects.Any(o => o is Creature { IsPC: true })) AreaInstancing.Destroy(w, maze); });
        return true;
    }

    /// <summary>A spell being cast: wish or miracle in a maze frees the caster (the spell's label in spells.2da).</summary>
    public static void Cast(World w, Creature caster, int spell)
    {
        if (IsMaze(caster.Area) && IsWish(w, spell)) w.After(0, () => Free(w, caster));
    }

    /// <summary>Whether the spell is wish or miracle, by its label in spells.2da.</summary>
    public static bool IsWish(World w, int spell)
    {
        if (spell < 0) return false;
        string label = w.Resources.TwoDA("spells").Get(spell, "Label").Replace('_', ' ').Trim();
        return Wishes.Any(x => label.Equals(x, StringComparison.OrdinalIgnoreCase));
    }

    static void Tell(World w, Creature c, string text)
    {
        if (c.IsPC) w.Output?.SendMessage(c, text);
    }
}
