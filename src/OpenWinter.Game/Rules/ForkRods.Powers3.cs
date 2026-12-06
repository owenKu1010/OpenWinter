using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 397, fourth batch (3.5 DMG p.237-239), tabletop rules only.
/// <list type="bullet">
/// <item>The Python (a +1 quarterstaff): only a good holder can use it. Used, it becomes a giant constrictor snake (the row's Summon
/// column, <c>zh_rod_python</c>) that serves the holder; used again, the snake is a rod again, and so it is when it goes more than 100 feet
/// from the holder or to another area. Slain, it is a rod again that can't be used for three days (item int <see cref="NextLocal"/>).
/// Not as the book: the rod stays in the pack while the snake is out (item int OW_ROD_SNAKE, the snake's id).</item>
/// <item>The Immovable Rod: used, it is set down where the holder stands, a meter up, and stays there whatever holds it up (item int
/// OW_ROD_FIXED; it can't be picked up). The requests "rod-release" {item} (within 3 m: it falls to the ground and can be taken) and
/// "rod-push" {item} (a DC 30 Strength check moves it 10 feet the pusher's way) and the notify "rod-fixed" {item, fixed, x, y, z} to
/// those who see it. Not done: the 8,000 pounds it holds (what stands on it is the client's to draw and the engine doesn't know).</item>
/// <item>Security: once a week (seven days; item int OW_ROD_WEEK), used, it opens a paradise of its own (a new rural area, not a demiplane: it doesn't grow, no one else can
/// come in, it is gone when it is left) and takes the holder and her party in the area within 30 feet, at most 199 others. They stay
/// 200 days divided by how many went (game days), heal twice the natural rate (2 hit points a Hit Die a day) and are reached by nothing
/// outside; when the time is up, or the holder uses it again inside, everyone is back where they stood. Creature string OW_ROD_SAFE_FROM
/// (area id, x, y, z, facing) is where each came from; the area's int OW_ROD_SAFE_UNTIL the world day it ends.</item>
/// </list>
/// </summary>
public static partial class ForkRods
{
    public const string EffectPython = "python", EffectImmovable = "immovable", EffectSecurity = "security";
    public const string SnakeLocal = "OW_ROD_SNAKE", FixedLocal = "OW_ROD_FIXED", SafeFromLocal = "OW_ROD_SAFE_FROM", SafeUntilLocal = "OW_ROD_SAFE_UNTIL", SafeRodLocal = "OW_ROD_SAFE_ROD";
    public const float SnakeLeash = 30.5f, PartyReach = 9.15f, Push = 3.05f;
    public const int SafeDays = 200, SafeOthers = 199, ImmovableDc = 30;

    static bool? Power3(World w, Creature holder, Item rod, string effect) => effect switch
    {
        EffectPython => Python(w, holder, rod),
        EffectImmovable => Fix(w, holder, rod),
        EffectSecurity => Secure(w, holder, rod),
        _ => null,
    };

    // ------------------------------------------------------------------ the python

    public static bool Python(World w, Creature c, Item rod)
    {
        if (w.Get<Creature>((uint)rod.Locals.Ints.GetValueOrDefault(SnakeLocal)) is { IsDestroyed: false } out_)
        {
            Recall(w, rod, out_);
            w.Output?.SendMessage(c, "The snake is a rod again.");
            return true;
        }
        if (c.GoodEvil < 70) { w.Output?.SendMessage(c, "Only a good creature can use this rod."); return false; }
        if (rod.Locals.Ints.GetValueOrDefault(NextLocal) > (int)w.Clock.DayNumber) { w.Output?.SendMessage(c, "The rod's snake was slain; it can't be roused yet."); return false; }
        int row = RowOf(rod);
        string resref = w.Resources.TwoDA(Table).Get(row, "Summon");
        if (resref.Length == 0 || resref == "****" || c.Area is not { } area || w.Creatures.FromBlueprint(resref.ToLowerInvariant()) is not { } snake)
        {
            w.Output?.SendMessage(c, "The rod stays a rod."); return false;
        }
        snake.Master = c.Id;
        snake.AssociateType = Society.AssociateService.Summoned;
        snake.Faction = w.Factions.FactionOf(c) ?? c.Faction;
        var pos = c.Position + new Vector3(MathF.Cos(c.Facing * MathF.PI / 180), MathF.Sin(c.Facing * MathF.PI / 180), 0) * 2f;
        if (area.Walkmesh.GroundHeight(pos.X, pos.Y, pos.Z, 2f) is { } z) pos.Z = z; else pos = c.Position;
        w.Inventory.FireSpawnAcquires(snake);
        w.AddToArea(snake, area, pos, c.Facing);
        w.RunEvent(snake, "ScriptSpawn", new Scripting.EventContext());
        rod.Locals.Ints[SnakeLocal] = (int)snake.Id;
        rod.Locals.Touch(SnakeLocal);
        w.Output?.SendMessage(c, "The rod becomes a great snake.");
        Watch(w, c.Id, rod.Id, snake.Id);
        return true;
    }

    static void Recall(World w, Item rod, Creature? snake)
    {
        if (snake is { IsDestroyed: false }) w.Destroy(snake);
        if (rod.Locals.Ints.Remove(SnakeLocal)) rod.Locals.Touch(SnakeLocal);
    }

    /// <summary>Every round while the snake is out: it is a rod again when slain (three days unusable), far, or in another area.</summary>
    static void Watch(World w, uint holderId, uint rodId, uint snakeId)
    {
        w.After(6, () =>
        {
            if (w.Get<Item>(rodId) is not { IsDestroyed: false } rod || rod.Locals.Ints.GetValueOrDefault(SnakeLocal) != (int)snakeId) return;
            var snake = w.Get<Creature>(snakeId);
            if (snake == null || snake.IsDestroyed || snake.IsDead)
            {
                rod.Locals.Ints[NextLocal] = (int)w.Clock.DayNumber + 3;
                rod.Locals.Touch(NextLocal);
                Recall(w, rod, snake);
                return;
            }
            var holder = w.Get<Creature>(holderId);
            if (holder == null || holder.Area != snake.Area || Vector3.Distance(holder.Position, snake.Position) > SnakeLeash)
            {
                Recall(w, rod, snake);
                if (holder != null) w.Output?.SendMessage(holder, "The snake is a rod again.");
                return;
            }
            Watch(w, holderId, rodId, snakeId);
        });
    }

    // ------------------------------------------------------------------ the immovable rod

    public static bool Fix(World w, Creature c, Item rod)
    {
        if (c.Area is not { } area) return false;
        var at = c.Position + new Vector3(MathF.Cos(c.Facing * MathF.PI / 180), MathF.Sin(c.Facing * MathF.PI / 180), 0) * 0.5f + new Vector3(0, 0, 1f);
        if (!w.Inventory.Drop(rod, new Location(area.Id, at, c.Facing), c)) return false;
        rod.Position = at;
        rod.Locals.Ints[FixedLocal] = 1;
        rod.Locals.Touch(FixedLocal);
        ForkItemLock.Set(w, rod, true);
        Tell(w, rod);
        w.Output?.SendMessage(c, "The rod stays where you let it go.");
        return true;
    }

    static void Tell(World w, Item rod) =>
        w.Output?.Notify("rod-fixed", rod, new { item = rod.Id, @fixed = rod.Locals.Ints.GetValueOrDefault(FixedLocal) != 0, x = rod.Position.X, y = rod.Position.Y, z = rod.Position.Z });

    static Item? FixedNear(World w, Creature c, uint id) =>
        w.Get<Item>(id) is { IsDestroyed: false } rod && rod.Locals.Ints.GetValueOrDefault(FixedLocal) != 0 && rod.Area == c.Area && Vector3.Distance(rod.Position, c.Position) <= 4f ? rod : null;

    /// <summary>The button is pushed again: the rod falls to the ground and can be taken. False when there is no fixed rod within reach.</summary>
    public static bool ReleaseFixed(World w, Creature c, uint id)
    {
        if (FixedNear(w, c, id) is not { } rod) return false;
        rod.Locals.Ints.Remove(FixedLocal); rod.Locals.Touch(FixedLocal);
        ForkItemLock.Set(w, rod, false);
        if (rod.Area?.Walkmesh.GroundHeight(rod.Position.X, rod.Position.Y, rod.Position.Z, 5f) is { } ground) rod.Position = rod.Position with { Z = ground };
        w.MarkChanged(rod);
        Tell(w, rod);
        return true;
    }

    /// <summary>A creature pushes a fixed rod: a Strength check against DC 30 moves it 10 feet its way. 1 moved, 0 it didn't, -1 no rod in reach.</summary>
    public static int PushFixed(World w, Creature c, uint id)
    {
        if (FixedNear(w, c, id) is not { } rod) return -1;
        int roll = w.System<CombatSystem>().Dice.Roll(20) + CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr);
        if (roll < ImmovableDc) { w.Output?.SendMessage(c, $"The rod doesn't move ({roll} against {ImmovableDc})."); return 0; }
        var way = new Vector3(MathF.Cos(c.Facing * MathF.PI / 180), MathF.Sin(c.Facing * MathF.PI / 180), 0);
        rod.Position += way * Push;
        w.MarkChanged(rod);
        Tell(w, rod);
        return 1;
    }

    // ------------------------------------------------------------------ security

    /// <summary>Uses the Rod of Security: opens the paradise and takes them in, or (inside it) brings them all back.</summary>
    public static bool Secure(World w, Creature c, Item rod)
    {
        if (c.Area is { } inside && inside.Locals.Ints.GetValueOrDefault(SafeRodLocal) == (int)rod.Id) { Leave(w, inside); return true; }
        if (rod.Locals.Ints.GetValueOrDefault(WeekLocal) > (int)w.Clock.DayNumber) { w.Output?.SendMessage(c, "That power of the rod is spent for now."); return false; }   // once a week
        if (c.Area is not { } here) return false;
        var going = new List<Creature> { c };
        going.AddRange(here.Objects.OfType<Creature>()
            .Where(o => o != c && !o.IsDead && !o.IsDestroyed && Vector3.Distance(o.Position, c.Position) <= PartyReach && (o.Master == c.Id || w.Factions.FactionOf(o) == w.Factions.FactionOf(c) && o.IsPC || o.Master != GameObject.InvalidId && w.Get<Creature>(o.Master) is { } m && m.IsPC && w.Factions.FactionOf(m) == w.Factions.FactionOf(c)))
            .OrderBy(o => Vector3.Distance(o.Position, c.Position)).Take(SafeOthers));
        if (AreaInstancing.CreateTerrain(w, "ttr01", 4, 4, "", "ow_paradise_" + rod.Id, "Paradise") is not { } paradise)
        {
            w.Output?.SendMessage(c, "The rod finds no paradise to open."); return false;
        }
        rod.Locals.Ints[WeekLocal] = (int)w.Clock.DayNumber + 7;
        rod.Locals.Touch(WeekLocal);
        int days = Math.Max(1, SafeDays / going.Count);
        paradise.Locals.Ints[SafeRodLocal] = (int)rod.Id;
        paradise.Locals.Ints[SafeUntilLocal] = (int)w.Clock.DayNumber + days;
        foreach (var k in new[] { SafeRodLocal, SafeUntilLocal }) paradise.Locals.Touch(k);
        var centre = new Vector3(paradise.Width * 5f, paradise.Height * 5f, 0);
        if (paradise.Walkmesh.GroundHeight(centre.X, centre.Y, 50f, 100f) is { } z) centre.Z = z;
        int i = 0;
        foreach (var o in going)
        {
            o.Locals.Strings[SafeFromLocal] = string.Join(",", new[] { (double)here.Id, o.Position.X, o.Position.Y, o.Position.Z, o.Facing }.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            o.Locals.Touch(SafeFromLocal);
            double a = i * 2.4;
            var spot = centre + new Vector3((float)Math.Cos(a), (float)Math.Sin(a), 0) * (0.6f * MathF.Sqrt(i++));
            ActionQueues.Clear(w, o);
            Movement.Stop(o);
            w.Jump(o, new Location(paradise.Id, spot, o.Facing));
        }
        w.Output?.SendMessage(c, $"The rod opens a paradise for {going.Count}: {days} days.");
        Keep(w, paradise.Id, (int)w.Clock.DayNumber);
        return true;
    }

    /// <summary>Every minute while the paradise stands: a new day heals those in it; the last day sends them home.</summary>
    static void Keep(World w, uint areaId, int healedDay)
    {
        w.After(60, () =>
        {
            if (w.Get(areaId) is not Area paradise || paradise.IsDestroyed) return;
            int today = (int)w.Clock.DayNumber;
            if (today > healedDay)
                foreach (var o in paradise.Objects.OfType<Creature>().Where(o => !o.IsDead).ToList())
                    HitPoints.Heal(w, o, 2 * Math.Max(1, o.TotalLevel) * (today - healedDay));
            if (today >= paradise.Locals.Ints.GetValueOrDefault(SafeUntilLocal) || !paradise.Objects.OfType<Creature>().Any()) { Leave(w, paradise); return; }
            Keep(w, areaId, today);
        });
    }

    static bool F(string s, out float v) => float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);

    /// <summary>Everyone in the paradise is back where they stood when it opened; the paradise is gone.</summary>
    public static void Leave(World w, Area paradise)
    {
        foreach (var o in paradise.Objects.OfType<Creature>().ToList())
        {
            var f = (o.Locals.Strings.GetValueOrDefault(SafeFromLocal) ?? "").Split(',');
            if (f.Length == 5 && uint.TryParse(f[0], out uint id) && w.Get(id) is Area home
                && F(f[1], out float x) && F(f[2], out float y) && F(f[3], out float z) && F(f[4], out float facing))
            {
                ActionQueues.Clear(w, o);
                Movement.Stop(o);
                w.Jump(o, new Location(home.Id, new Vector3(x, y, z), facing));
            }
            if (o.Locals.Strings.Remove(SafeFromLocal)) o.Locals.Touch(SafeFromLocal);
        }
        w.After(0, () => { if (!paradise.Objects.OfType<Creature>().Any()) AreaInstancing.Destroy(w, paradise); });
    }
}
