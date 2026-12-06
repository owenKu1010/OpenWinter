using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 397, fourth batch (3.5 DMG p.237-239), tabletop rules only.
/// <list type="bullet">
/// <item>The Python (a +1 quarterstaff): only a good holder can use it. Used (thrown on the ground, a standard action) the rod itself lies down
/// where it falls, locked, and at the end of the round it is a giant constrictor snake (the row's Summon column, <c>zh_rod_python</c>, with the rod's +1 to
/// attack and damage) that serves the holder (<see cref="ForkRodSnakes"/>). The holder calls it back by the request "rod-recall" (a full round); it is the rod
/// again, where it stands, when called, when it goes more than 100 feet from the holder or to another area, and when slain, and then the rod can't be
/// used for three days (item int <see cref="NextLocal"/>). Item ints OW_ROD_SNAKE (the snake's id), OW_ROD_SNAKE_AT (when it comes), OW_ROD_HOLDER, OW_ROD_RECALL.</item>
/// <item>The Immovable Rod: used, it is set down where the holder stands, a meter up, and stays there whatever holds it up (item int
/// OW_ROD_FIXED; it can't be picked up). The requests "rod-release" {item} (within 3 m: it falls to the ground and can be taken) and
/// "rod-push" {item} (a DC 30 Strength check moves it 10 feet the pusher's way) and the notify "rod-fixed" {item, fixed, x, y, z} to
/// those who see it, with the load it holds (<see cref="ImmovableLoad"/>, 8,000 pounds) and the push DC; it is pushed ten feet a round at most (item int OW_ROD_PUSHED).
/// The load is counted by <see cref="ForkRodLoad"/>: creatures standing on the rod (body by size and what they carry) and the item int OW_ROD_HANGS, pounds hung from it; over the load the rod drops (notify <c>overload</c> is the pounds).</item>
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
    public const string SnakeLocal = "OW_ROD_SNAKE", FixedLocal = "OW_ROD_FIXED", SafeFromLocal = "OW_ROD_SAFE_FROM", SafeUntilLocal = "OW_ROD_SAFE_UNTIL", SafeRodLocal = "OW_ROD_SAFE_ROD", SafeAgeLocal = "OW_ROD_SAFE_AGE";
    public const string SnakeAtLocal = "OW_ROD_SNAKE_AT", HolderLocal = "OW_ROD_HOLDER", RecallLocal = "OW_ROD_RECALL";
    public const float SnakeLeash = 30.5f, ChainReach = 2f, Push = 3.05f;
    public const int WillDc = 17;
    public const int SafeDays = 200, SafeOthers = 199, ImmovableDc = 30, ImmovableLoad = 8000;
    public const string PushedLocal = "OW_ROD_PUSHED";

    static bool? Power3(World w, Creature holder, Item rod, string effect) => effect switch
    {
        EffectPython => Python(w, holder, rod),
        EffectImmovable => Ask(w, holder, "Immovable Rod", HeightOptions.Select(h => h.Text).ToList(), i => Fix(w, holder, rod, HeightOptions[i].Metres)),
        EffectSecurity => Secure(w, holder, rod),
        _ => null,
    };

    // ------------------------------------------------------------------ the python

    /// <summary>
    /// Used (the book: thrown on the ground, a standard action): the rod leaves the pack and lies where it is thrown, locked; at the end of the round it
    /// is the snake (<see cref="ForkRodSnakes"/> makes it, so that a saved game picks up where it was). The rod stays the snake until it is called back
    /// (<see cref="RecallSnake"/>, a full round), goes beyond 100 feet or to another area (it is the rod again where the snake stood), or is slain
    /// (the rod again where it fell, and not to be used for three days).
    /// </summary>
    public static bool Python(World w, Creature c, Item rod)
    {
        if (rod.Locals.Ints.GetValueOrDefault(SnakeAtLocal) != 0 || rod.Locals.Ints.GetValueOrDefault(SnakeLocal) != 0) return false;   // it is the snake already
        if (c.GoodEvil < 70) { w.Output?.SendMessage(c, "Only a good creature can use this rod."); return false; }
        if (rod.Locals.Ints.GetValueOrDefault(NextLocal) > (int)w.Clock.DayNumber) { w.Output?.SendMessage(c, "The rod's snake was slain; it can't be roused yet."); return false; }
        string resref = w.Resources.TwoDA(Table).Get(RowOf(rod), "Summon");
        if (resref.Length == 0 || resref == "****" || c.Area is not { } area || w.Creatures.FromBlueprint(resref.ToLowerInvariant()) is not { } check)
        {
            w.Output?.SendMessage(c, "The rod stays a rod."); return false;
        }
        w.Destroy(check);
        var pos = c.Position + new Vector3(MathF.Cos(c.Facing * MathF.PI / 180), MathF.Sin(c.Facing * MathF.PI / 180), 0) * 2f;
        if (!w.Inventory.Drop(rod, new Location(area.Id, pos, c.Facing), c)) return false;
        rod.Locals.Ints[HolderLocal] = (int)c.Id;
        rod.Locals.Ints[SnakeAtLocal] = (int)w.Time + 6;
        foreach (var k in new[] { HolderLocal, SnakeAtLocal }) rod.Locals.Touch(k);
        ForkItemLock.Set(w, rod, true);
        w.System<ForkRodSnakes>().Watch(rod);
        w.Output?.SendMessage(c, "You throw the rod to the ground.");
        return true;
    }

    /// <summary>
    /// The holder calls her snake back (a full round, the request "rod-recall"): it is the rod again where it stands. False when she has no snake out.
    /// </summary>
    public static bool RecallSnake(World w, Creature c)
    {
        var rod = w.System<ForkRodSnakes>().Of(c);
        if (rod == null || rod.Locals.Ints.GetValueOrDefault(SnakeLocal) == 0 || rod.Locals.Ints.GetValueOrDefault(RecallLocal) != 0) return false;
        rod.Locals.Ints[RecallLocal] = (int)w.Time + 6;
        rod.Locals.Touch(RecallLocal);
        c.Actions.Insert(Math.Min(1, c.Actions.Count), new WaitAction { Remaining = 6f });
        w.Output?.SendMessage(c, "You call the snake back.");
        return true;
    }

    /// <summary>The snake is the rod again where it stood (or lay): unlocked, on the ground; <paramref name="slain"/> bars the rod for three days.</summary>
    public static void Revert(World w, Item rod, bool slain)
    {
        var snake = w.Get<Creature>((uint)rod.Locals.Ints.GetValueOrDefault(SnakeLocal));
        var holder = w.Get<Creature>((uint)rod.Locals.Ints.GetValueOrDefault(HolderLocal));
        if (snake is { IsDestroyed: false })
        {
            if (snake.Area is { } where && rod.Area == where) { rod.Position = snake.Position; w.MarkChanged(rod); }
            else if (snake.Area is { } other) w.AddToArea(rod, other, snake.Position, rod.Facing);
            w.Destroy(snake);
        }
        foreach (var k in new[] { SnakeLocal, SnakeAtLocal, HolderLocal, RecallLocal })
            if (rod.Locals.Ints.Remove(k)) rod.Locals.Touch(k);
        if (slain)
        {
            rod.Locals.Ints[NextLocal] = (int)w.Clock.DayNumber + 3;
            rod.Locals.Touch(NextLocal);
        }
        ForkItemLock.Set(w, rod, false);
        w.MarkChanged(rod);
        if (holder != null) w.Output?.SendMessage(holder, slain ? "The snake is slain: it is a rod again." : "The snake is a rod again.");
    }

    /// <summary>The snake comes up where the rod lies: it serves the holder; it has the rod's +1 to attack and damage.</summary>
    internal static void Spawn(World w, Item rod, Creature holder)
    {
        string resref = w.Resources.TwoDA(Table).Get(RowOf(rod), "Summon");
        if (rod.Area is not { } area || resref.Length == 0 || resref == "****" || w.Creatures.FromBlueprint(resref.ToLowerInvariant()) is not { } snake)
        {
            Revert(w, rod, slain: false); return;
        }
        snake.Master = holder.Id;
        snake.AssociateType = Society.AssociateService.Summoned;
        snake.Faction = w.Factions.FactionOf(holder) ?? holder.Faction;
        var pos = rod.Position;
        if (area.Walkmesh.GroundHeight(pos.X, pos.Y, pos.Z, 2f) is { } z) pos.Z = z;
        w.Inventory.FireSpawnAcquires(snake);
        w.AddToArea(snake, area, pos, holder.Facing);
        w.RunEvent(snake, "ScriptSpawn", new Scripting.EventContext());
        var k = EffectConstants.Of(w);
        var attack = new Effect { Type = k["EFFECT_TYPE_ATTACK_INCREASE"], Creator = holder.Id, SubType = k.Supernatural, SpellId = -1 };
        attack.Ints[0] = 1;
        w.System<EffectSystem>().Apply(attack, k.Permanent, snake, 0);
        var damage = new Effect { Type = CombatK.EffectDamageIncrease, Creator = holder.Id, SubType = k.Supernatural, SpellId = -1 };
        damage.Ints[0] = 1; damage.Ints[1] = CombatK.DamageBaseWeapon;
        w.System<EffectSystem>().Apply(damage, k.Permanent, snake, 0);
        rod.Locals.Ints[SnakeLocal] = (int)snake.Id;
        rod.Locals.Touch(SnakeLocal);
        w.Output?.SendMessage(holder, "The rod becomes a great snake.");
    }

    // ------------------------------------------------------------------ the immovable rod

    /// <summary>Where the holder lets the rod stay: the height above the ground, chosen when she sets it down (the book leaves it to her).</summary>
    public static readonly (string Text, float Metres)[] HeightOptions =
        [("At the ground", 0f), ("Knee height", 0.5f), ("Waist height", 1f), ("Head height", 1.7f), ("Overhead, at arm's reach", 2.2f)];

    public static bool Fix(World w, Creature c, Item rod, float height = 1f)
    {
        if (c.Area is not { } area) return false;
        var at = c.Position + new Vector3(MathF.Cos(c.Facing * MathF.PI / 180), MathF.Sin(c.Facing * MathF.PI / 180), 0) * 0.5f + new Vector3(0, 0, height);
        if (!w.Inventory.Drop(rod, new Location(area.Id, at, c.Facing), c)) return false;
        rod.Position = at;
        rod.Locals.Ints[FixedLocal] = 1;
        rod.Locals.Touch(FixedLocal);
        ForkItemLock.Set(w, rod, true);
        w.System<ForkRodLoad>().Watch(rod);
        Tell(w, rod);
        w.Output?.SendMessage(c, "The rod stays where you let it go.");
        return true;
    }

    static void Tell(World w, Item rod, int overload = 0) =>
        w.Output?.Notify("rod-fixed", rod, new { item = rod.Id, @fixed = rod.Locals.Ints.GetValueOrDefault(FixedLocal) != 0, x = rod.Position.X, y = rod.Position.Y, z = rod.Position.Z, load = ImmovableLoad, pushDc = ImmovableDc, overload });

    static Item? FixedNear(World w, Creature c, uint id) =>
        w.Get<Item>(id) is { IsDestroyed: false } rod && rod.Locals.Ints.GetValueOrDefault(FixedLocal) != 0 && rod.Area == c.Area && Vector3.Distance(rod.Position, c.Position) <= 4f ? rod : null;

    /// <summary>The button is pushed again: the rod falls to the ground and can be taken. False when there is no fixed rod within reach.</summary>
    public static bool ReleaseFixed(World w, Creature c, uint id)
    {
        if (FixedNear(w, c, id) is not { } rod) return false;
        Drop(w, rod, 0);
        return true;
    }

    /// <summary>The rod lets go (released, or <paramref name="overload"/> pounds were more than it holds): it falls to the ground and can be taken. The notify says <c>overload</c> when that was why.</summary>
    internal static void Drop(World w, Item rod, int overload)
    {
        rod.Locals.Ints.Remove(FixedLocal); rod.Locals.Touch(FixedLocal);
        ForkItemLock.Set(w, rod, false);
        if (rod.Area?.Walkmesh.GroundHeight(rod.Position.X, rod.Position.Y, rod.Position.Z, 5f) is { } ground) rod.Position = rod.Position with { Z = ground };
        w.MarkChanged(rod);
        Tell(w, rod, overload);
    }

    /// <summary>A creature pushes a fixed rod: a Strength check against DC 30 moves it 10 feet its way. 1 moved, 0 it didn't, -1 no rod in reach.</summary>
    public static int PushFixed(World w, Creature c, uint id)
    {
        if (FixedNear(w, c, id) is not { } rod) return -1;
        if (rod.Locals.Ints.TryGetValue(PushedLocal, out int last) && (int)w.Time < last + 6 && (int)w.Time >= last) { w.Output?.SendMessage(c, "The rod has been pushed this round: it moves no more."); return 0; }   // at most ten feet a round
        int roll = w.System<CombatSystem>().Dice.Roll(20) + CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr);
        if (roll < ImmovableDc) { w.Output?.SendMessage(c, $"The rod doesn't move ({roll} against {ImmovableDc})."); return 0; }
        var way = new Vector3(MathF.Cos(c.Facing * MathF.PI / 180), MathF.Sin(c.Facing * MathF.PI / 180), 0);
        rod.Position += way * Push;
        rod.Locals.Ints[PushedLocal] = (int)w.Time;
        rod.Locals.Touch(PushedLocal);
        w.MarkChanged(rod);
        Tell(w, rod);
        return 1;
    }

    // ------------------------------------------------------------------ security

    /// <summary>
    /// Who goes into the paradise: the holder and the creatures that touch the rod or hold on to each other in a ring or a line back to the holder
    /// (each within <see cref="ChainReach"/> of one already in it, up to 199 besides the holder). A creature that is not the holder's friend (party,
    /// companion, summon) is unwilling and goes only if it fails a Will save (DC <see cref="WillDc"/>); one that saves stays out, and the chain goes on through it.
    /// </summary>
    public static List<Creature> Chain(World w, Creature holder, Area here)
    {
        var all = here.Objects.OfType<Creature>().Where(o => o != holder && !o.IsDead && !o.IsDestroyed).ToList();
        var linked = new List<Creature> { holder };
        for (int i = 0; i < linked.Count && linked.Count < SafeOthers + 1; i++)
            foreach (var o in all.Where(o => !linked.Contains(o) && Vector3.Distance(o.Position, linked[i].Position) <= ChainReach).OrderBy(o => Vector3.Distance(o.Position, linked[i].Position)).ToList())
            {
                if (linked.Count > SafeOthers) break;
                linked.Add(o);
            }
        var going = new List<Creature> { holder };
        foreach (var o in linked.Skip(1))
        {
            bool friend = o.Master == holder.Id || w.Factions.FactionOf(o) == w.Factions.FactionOf(holder) && o.IsPC
                || o.Master != GameObject.InvalidId && w.Get<Creature>(o.Master) is { } m && m.IsPC && w.Factions.FactionOf(m) == w.Factions.FactionOf(holder);
            if (friend || w.System<CombatSystem>().SavingThrow(o, NwRules.SaveWill, WillDc, NwRules.SaveTypeAll, holder) == 0) going.Add(o);
            else w.Output?.SendMessage(o, "You will not be taken into the rod's paradise.");
        }
        return going;
    }

    /// <summary>Uses the Rod of Security: opens the paradise and takes them in, or (inside it) brings them all back.</summary>
    public static bool Secure(World w, Creature c, Item rod)
    {
        if (c.Area is { } inside && inside.Locals.Ints.GetValueOrDefault(SafeRodLocal) == (int)rod.Id) { Leave(w, inside); return true; }
        if (rod.Locals.Ints.GetValueOrDefault(WeekLocal) > (int)w.Clock.DayNumber) { w.Output?.SendMessage(c, "That power of the rod is spent for now."); return false; }   // once a week
        if (c.Area is not { } here) return false;
        var going = Chain(w, c, here);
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
            o.Locals.Ints[SafeAgeLocal] = ForkAgeRules.Of(w).Info(o).Years;           // no ageing in there: the years are given back on the way out
            o.Locals.Touch(SafeAgeLocal);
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
                {
                    HitPoints.Heal(w, o, 2 * Math.Max(1, o.TotalLevel) * (today - healedDay));
                    ForkAbilityRecovery.Recover(w, o, 2 * (today - healedDay));   // natural healing twice as quick: two points of ability damage a day
                }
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
            if (o.Locals.Ints.Remove(SafeAgeLocal, out int years) && ForkAgeRules.Of(w).Info(o).Years - years is > 0 and var older) ForkAgeRules.Of(w).AgeBy(o, -older, magical: false);
        }
        w.After(0, () => { if (!paradise.Objects.OfType<Creature>().Any()) AreaInstancing.Destroy(w, paradise); });
    }
}
