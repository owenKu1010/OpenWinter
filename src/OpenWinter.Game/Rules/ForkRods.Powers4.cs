using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 397, last batch (DMG 3.5 p.236-239), tabletop rules only.
/// <list type="bullet">
/// <item>Flame Extinguishing (ApiLevel 113, 137): ten charges a day (the row's Uses; item ints OW_ROD_USED and OW_ROD_USED_DAY). Used, it
/// offers what is within 3 m that it can put out (prompt-choice): a creature on fire or a non-magical fire of Medium size or smaller costs
/// nothing; a non-magical fire of Large size or more and a magical one of Medium or smaller (the fire of a burning weapon, a fire spell
/// on a creature, a fire creature's own flames) 1 (2 for a Large fire creature); a magical fire of Large or more (an area of a fire spell) 2;
/// a blow with the rod on a creature of the Fire subtype 6d6 for 3. A lasting magical flame is held down six rounds and burns again
/// (<see cref="ForkRodFlame"/>: a weapon's flame, the fire effects of a spell on a creature, a fire creature's natural fire damage and its auras),
/// not dispelled. A fire spell cast while the holder, rod in the pack, waits in a counterspell action (<see cref="CounterFire"/>) and she stands within
/// 20 feet of where it lands is put out for 2 shots. Areas of effect count as fire when their vfx_persistent label holds FIRE or FLAME, as magical when a
/// spell placed them and as Large when the radius is over 1.5 m (5 feet).</item>
/// <item>Wonder (ApiLevel 114): used, d% on the table fork_rod_wonder (Min Max Kind Spell DC Arg; the engine has its own, see
/// <see cref="WonderTable"/>, a module may bring one). Arg: where (self, target, ahead:metres), cl:n (caster level), more per Kind.
/// Kinds not done as the book are marked in docs/FORK_API.md.</item>
/// </list>
/// </summary>
public static partial class ForkRods
{
    public const string EffectFlame = "flame", EffectWonder = "wonder", WonderTable = "fork_rod_wonder";
    public const string UsedLocal = "OW_ROD_USED", UsedDayLocal = "OW_ROD_USED_DAY";
    public const float FlameReach = 3.05f, LargeFire = 1.5f;
    public const int FlameLevel = 12, MediumSize = 3;

    [ModuleInitializer]
    internal static void RegisterWonder() => ResMan.BuiltInTables.TryAdd(WonderTable, BuiltInWonder);

    /// <summary>The wonder table the engine has of its own (DMG p.239): every d% range, what it does and with what.</summary>
    public static string BuiltInWonder(ResMan r)
    {
        // Kind Spell: Spell is its spells.2da Label, DC its save DC (0: the spell's own), Arg "where;cl:n"
        string[] rows =
        [
            "1 5 Spell Slow 15 target;cl:10",
            "6 10 Spell Faerie_Fire 0 target;cl:10",
            "11 15 Delude **** 0 ****",
            "16 20 Spell Gust_of_Wind 14 ahead:9;cl:10",
            "21 25 Thoughts **** 0 ****",
            "26 30 Spell Stinking_Cloud 15 ahead:9;cl:10",
            "31 33 Rain **** 0 18.3",
            "34 36 Summon **** 0 zh_wonder_rhino;zh_wonder_eleph;zh_wonder_rat",
            "37 46 Spell Lightning_Bolt 15 ahead:21;cl:6",
            "47 49 Blind **** 14 7.6;2",
            "50 53 Size **** 13 enlarge",
            "54 58 Spell Darkness 0 ahead:9;cl:10",
            "59 62 Nothing **** 0 grass",
            "63 65 Nothing **** 0 gaseous",
            "66 69 Size **** 0 shrink",
            "70 79 Spell Fireball 15 ahead:30;cl:6",
            "80 84 Spell Invisibility 0 self;cl:10",
            "85 87 Nothing **** 0 leaves",
            "88 90 Gems **** 0 9.15",
            "91 95 Blind **** 15 12.2;6",
            "96 97 Nothing **** 0 colour",
            "98 100 Petrify **** 18 target",
        ];
        var sb = new StringBuilder("2DA V2.0\n\n   Min Max Kind Spell DC Arg\n");
        for (int i = 0; i < rows.Length; i++) sb.Append(i).Append(' ').Append(rows[i]).Append('\n');
        return sb.ToString();
    }

    static bool? Power4(World w, Creature holder, Item rod, string effect, GameObject? target) => effect switch
    {
        EffectFlame => Flame(w, holder, rod),
        EffectWonder => Wonder(w, holder, rod, target, w.System<CombatSystem>().Dice.Roll(100)),
        _ => null,
    };

    // ------------------------------------------------------------------ flame extinguishing

    /// <summary>The shots the rod has today.</summary>
    public static int Charges(World w, Item rod)
    {
        int row = RowOf(rod);
        int max = row >= 0 ? w.Resources.TwoDA(Table).GetInt(row, "Uses", 10) : 10;
        int used = rod.Locals.Ints.GetValueOrDefault(UsedDayLocal, -1) == (int)w.Clock.DayNumber ? rod.Locals.Ints.GetValueOrDefault(UsedLocal) : 0;
        return Math.Max(0, max - used);
    }

    static void SpendCharges(World w, Item rod, int n)
    {
        if (n <= 0 || w.Inventory.Owner(rod) is Creature holder && ForkCheat.NoCost(holder)) return;
        int left = Charges(w, rod);
        int row = RowOf(rod);
        int max = row >= 0 ? w.Resources.TwoDA(Table).GetInt(row, "Uses", 10) : 10;
        rod.Locals.Ints[UsedLocal] = max - left + n;
        rod.Locals.Ints[UsedDayLocal] = (int)w.Clock.DayNumber;
        rod.Locals.Touch(UsedLocal); rod.Locals.Touch(UsedDayLocal);
    }

    public enum FlameKind { Creature, Area, WeaponFire, SpellFire, FireCreature, OwnFlames }

    public readonly record struct FlameOption(string Text, FlameKind Kind, uint Id, int Cost);

    static bool IsFireArea(AreaOfEffect a) => a.Tag.Contains("FIRE", StringComparison.OrdinalIgnoreCase) || a.Tag.Contains("FLAME", StringComparison.OrdinalIgnoreCase);

    static bool BurningWeapon(Item i) => i.Properties.Any(p => p.Type == 16 && p.SubType == 10);

    /// <summary>What the rod could put out within reach of the user, with its cost in shots (only what the rod still has the shots for).</summary>
    public static List<FlameOption> FlameOptions(World w, Creature user, Item rod)
    {
        var list = new List<FlameOption>();
        int charges = Charges(w, rod);
        var fire = w.System<ForkBurning>();
        foreach (var c in (user.Area?.Objects.OfType<Creature>() ?? []).Where(c => !c.IsDestroyed && !c.IsDead && Vector3.Distance(c.Position, user.Position) <= FlameReach).ToList())
        {
            string name = c == user ? "yourself" : c.Name.Resolve(w.Resources.Talk);
            if (fire.IsBurning(c)) list.Add(new($"Put out the fire on {name}", FlameKind.Creature, c.Id, 0));
            if (charges >= 1 && c.Equipment.Values.Any(BurningWeapon)) list.Add(new($"Smother the flames of {name}'s weapon (6 rounds)", FlameKind.WeaponFire, c.Id, 1));
            if (charges >= 1 && c.Effects.Any(e => e.SpellId >= 0 && (ForkDescriptorResistance.Descriptors(w, null, e.SpellId) & ForkElementals.FireDescriptor) != 0))
                list.Add(new($"Put out the magical fire on {name}", FlameKind.SpellFire, c.Id, 1));
            if (c != user && ForkRaceGaps.HasSubtype(w, c, "Fire"))
            {
                int own = c.Size > MediumSize ? 2 : 1;                                   // Large or more: two shots
                if (charges >= own && !ForkRodFlame.Out(w, c)) list.Add(new($"Smother the flames of {name} (6 rounds)", FlameKind.OwnFlames, c.Id, own));
                if (charges >= 3) list.Add(new($"Strike {name}, a creature of fire (6d6)", FlameKind.FireCreature, c.Id, 3));
            }
        }
        foreach (var a in (user.Area?.Objects.OfType<AreaOfEffect>() ?? []).Where(a => !a.IsDestroyed && IsFireArea(a) && a.EdgeDistance(user.Position) <= FlameReach).ToList())
        {
            int cost = AreaCost(a);
            if (cost <= charges) list.Add(new($"Put out the fire ({a.Tag})", FlameKind.Area, a.Id, cost));
        }
        return list;
    }

    /// <summary>The shots a fire area costs: non-magical Medium or smaller 0, Large or more 1; magical Medium or smaller 1, Large or more 2.</summary>
    public static int AreaCost(AreaOfEffect a)
    {
        bool magical = a.SpellId >= 0;
        float size = a.Shape == 'C' ? a.Radius : Math.Max(a.Width, a.Length) / 2;
        return (magical ? 1 : 0) + (size > LargeFire ? 1 : 0);
    }

    public static bool Flame(World w, Creature user, Item rod)
    {
        var options = FlameOptions(w, user, rod);
        if (options.Count == 0) { w.Output?.SendMessage(user, "There is no fire here the rod can put out."); return false; }
        return Ask(w, user, "Rod of Flame Extinguishing", options.Select(o => o.Cost > 0 ? $"{o.Text} [{o.Cost}]" : o.Text).ToList(), i => Quench(w, user, rod, options[i]));
    }

    /// <summary>Does what the option said and takes its shots; false when the rod hasn't the shots now or the thing is gone.</summary>
    public static bool Quench(World w, Creature user, Item rod, FlameOption o)
    {
        if (rod.IsDestroyed || o.Cost > Charges(w, rod) || w.Get(o.Id) is not { IsDestroyed: false } thing) return false;
        var combat = w.System<CombatSystem>();
        switch (o.Kind)
        {
            case FlameKind.Creature when thing is Creature burning:
                w.System<ForkBurning>().Extinguish(burning);
                break;
            case FlameKind.Area when thing is AreaOfEffect area:
                w.Destroy(area);
                break;
            case FlameKind.SpellFire when thing is Creature c:
                if (w.System<ForkRodFlame>().Smother(c, own: false) == 0) return false;      // held down six rounds, not dispelled
                break;
            case FlameKind.OwnFlames when thing is Creature fiery:
                if (w.System<ForkRodFlame>().Smother(fiery, own: true) == 0) return false;
                break;
            case FlameKind.WeaponFire when thing is Creature holder:
                Smother(w, holder);
                break;
            case FlameKind.FireCreature when thing is Creature fiery:
                if (combat.TouchAttack(user, fiery, ranged: false, feedback: true) == 0) { SpendCharges(w, rod, o.Cost); return true; }
                HitPoints.Damage(w, fiery, user.Id, combat.Dice.Roll(6, 6), CombatK.DamageMagical);
                break;
            default: return false;
        }
        SpendCharges(w, rod, o.Cost);
        return true;
    }

    /// <summary>
    /// "To put out an instantaneous fire spell the rod must be within its area, and the holder counters it with a readied action": a fire-descriptor spell is
    /// cast and the holder of a rod waits in a counterspell action aimed at its caster (<see cref="CounterSpellAction"/>), within 20 feet of where it lands
    /// (the target's place), and the rod has two shots left. The shots are spent and the spell is countered; no slot, no Spellcraft. True when it was.
    /// </summary>
    public static bool CounterFire(World w, Creature c, SpellCastInfo info, Vector3 landing)
    {
        if (ForkMetaMagic.Classic(w) || (ForkDescriptorResistance.Descriptors(w, null, info.SpellId) & ForkElementals.FireDescriptor) == 0 || Vector3.Distance(c.Position, landing) > 6.1f) return false;
        var rod = w.Inventory.AllItems(c).FirstOrDefault(i => !i.IsDestroyed && RowEffect(w, i, out var e) >= 0 && e == EffectFlame && Charges(w, i) >= 2);
        if (rod == null) return false;
        SpendCharges(w, rod, 2);
        w.Output?.SendMessage(c, "The rod puts out the flames of the spell.");
        return true;
    }

    /// <summary>The fire of the weapons the creature holds is held down six rounds, then burns again.</summary>
    static void Smother(World w, Creature holder)
    {
        var held = new List<(Item Item, List<ItemProperty> Props)>();
        foreach (var item in holder.Equipment.Values.Distinct())
        {
            var props = item.Properties.Where(p => p.Type == 16 && p.SubType == 10).ToList();
            if (props.Count == 0) continue;
            foreach (var p in props) item.Properties.Remove(p);
            item.Reprice();
            w.MarkChanged(item);
            held.Add((item, props));
        }
        w.MarkChanged(holder);
        w.After(36, () =>
        {
            foreach (var (item, props) in held)
            {
                if (item.IsDestroyed) continue;
                item.Properties.AddRange(props);
                item.Reprice();
                w.MarkChanged(item);
            }
            if (!holder.IsDestroyed) w.MarkChanged(holder);
        });
    }

    // ------------------------------------------------------------------ wonder

    /// <summary>The row of the wonder table a d% roll falls in (-1: none).</summary>
    public static int WonderRow(World w, int roll)
    {
        var t = w.Resources.TwoDA(WonderTable);
        for (int r = 0; r < t.RowCount; r++) if (roll >= t.GetInt(r, "Min", 1) && roll <= t.GetInt(r, "Max", 0)) return r;
        return -1;
    }

    static (Vector3 At, float Facing) Aim(Creature user, GameObject? target, string where)
    {
        if (where == "self") return (user.Position, user.Facing);
        if (target != null && where.StartsWith("target")) return (target.Position, user.Facing);
        float metres = where.StartsWith("ahead:") && float.TryParse(where[6..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float m) ? m : 9f;
        var dir = target != null && target != user ? Vector3.Normalize(target.Position - user.Position with { Z = target.Position.Z }) : new Vector3(MathF.Cos(user.Facing * MathF.PI / 180), MathF.Sin(user.Facing * MathF.PI / 180), 0);
        return (user.Position + dir * (target != null ? Math.Min(metres, Vector3.Distance(target.Position, user.Position)) : metres), user.Facing);
    }

    public const float PatternHalfWidth = 4.57f;

    /// <summary>A servant (a summoned creature from the blueprint) serves the user for the seconds, then is gone. Null when the module has no such creature.</summary>
    public static Creature? Servant(World w, Creature user, string resref, Vector3 at, float seconds)
    {
        if (user.Area is not { } area || resref.Length == 0 || w.Creatures.FromBlueprint(resref.ToLowerInvariant()) is not { } servant) return null;
        servant.Master = user.Id;
        servant.AssociateType = Society.AssociateService.Summoned;
        servant.Faction = w.Factions.FactionOf(user) ?? user.Faction;
        if (area.Walkmesh.GroundHeight(at.X, at.Y, at.Z, 2f) is { } z) at.Z = z;
        w.Inventory.FireSpawnAcquires(servant);
        w.AddToArea(servant, area, at, user.Facing);
        w.RunEvent(servant, "ScriptSpawn", new Scripting.EventContext());
        w.After(seconds, () => { if (!servant.IsDestroyed) w.Destroy(servant); });
        return servant;
    }

    /// <summary>The gems of the rod fall where they flew: a stack of gold pieces (a gem is worth one) on the ground there.</summary>
    static void GemsFall(World w, Creature user, Areas.Area area, Vector3 at, int count)
    {
        var coins = w.Items.FromBlueprint("nw_it_gold001");
        if (coins == null) return;
        coins.StackSize = count;
        w.Register(coins);
        if (!w.Inventory.Drop(coins, new Location(area.Id, at, 0), user)) w.Destroy(coins);
    }

    /// <summary>The weather of the area is rain for a round, then what it was (where there is weather: not indoors).</summary>
    static void Downpour(World w, Areas.Area area)
    {
        if (area.IsInterior) return;
        var env = WorldObjects.AreaSettings.Of(w, area);
        int was = env.WeatherOverride;
        env.WeatherOverride = 1;
        w.Output?.Notify("weather", area, WorldObjects.WeatherSystem.Data(area, env));
        w.After(6, () =>
        {
            if (env.WeatherOverride == 1) env.WeatherOverride = was;
            w.Output?.Notify("weather", area, WorldObjects.WeatherSystem.Data(area, env));
        });
    }

    public const string DyedLocal = "OW_ROD_DYED";
    /// <summary>How long a thing turned to mist by the rod of wonder stays see-through, seconds.</summary>
    public const float GhostSeconds = 60f;

    /// <summary>The creature's skin and hair take a colour (a palette number) for the seconds, then go back to what they were; everyone who sees it is shown the change.</summary>
    public static void Recolour(World w, Creature c, byte colour, float seconds)
    {
        if (c.Colors.Length < 2) return;
        if (!c.Locals.Strings.ContainsKey(DyedLocal)) c.Locals.Strings[DyedLocal] = c.Colors[0] + "," + c.Colors[1];   // what to go back to (kept if dyed again meanwhile)
        c.Locals.Touch(DyedLocal);
        c.Colors[0] = colour; c.Colors[1] = colour;
        Reshow(w, c);
        w.After(seconds, () =>
        {
            if (c.IsDestroyed || !c.Locals.Strings.Remove(DyedLocal, out string? was)) return;
            var parts = was.Split(',');
            if (parts.Length == 2 && byte.TryParse(parts[0], out byte skin) && byte.TryParse(parts[1], out byte hair)) { c.Colors[0] = skin; c.Colors[1] = hair; }
            Reshow(w, c);
        });
    }

    static void Reshow(World w, Creature c)
    {
        w.MarkChanged(c);
        if (w.Output is GameServer server && c.Area != null)
            foreach (var viewer in c.Area.Objects.OfType<Creature>().Where(v => v.HasPlayer).ToList()) server.Reshow(viewer, c);
    }

    /// <summary>What a mind has on its surface: whom it means to strike, or how it feels about the one reading it (hostile, wary, easy, friendly), as one line.</summary>
    public static string SurfaceThoughts(World w, Creature reader, Creature mind)
    {
        string name = mind.Name.Resolve(w.Resources.Talk);
        if (mind.IsDead) return $"{name} thinks nothing: it is dead.";
        if (CreatureRules.AbilityScore(w, mind, NwRules.AbilityInt) < 3) return $"{name} has no thoughts a mind could read: only hunger and fear.";
        var goal = w.Get(w.System<CombatSystem>().AttemptedTarget(mind));
        if (goal != null) return goal == reader ? $"{name} thinks only of striking you down." : $"{name} thinks of fighting {goal.Name.Resolve(w.Resources.Talk)}.";
        int feeling = w.Factions.ReputationOf(mind, reader);
        string how = feeling < 0 ? "no feeling" : feeling <= 10 ? "hatred" : feeling <= 89 ? "no great feeling" : "good will";
        return $"{name} has {how} toward you and no plan beyond the moment.";
    }

    /// <summary>The rod of wonder works the d% roll (at the user's own target, or in front of her). True when it did something (or told what).</summary>
    public static bool Wonder(World w, Creature user, Item rod, GameObject? target, int roll, bool delusion = false)
    {
        int row = WonderRow(w, roll);
        if (row < 0 || user.Area is not { } area) return false;
        var t = w.Resources.TwoDA(WonderTable);
        string kind = t.Get(row, "Kind"), spell = t.Get(row, "Spell"), arg = t.Get(row, "Arg");
        int dc = t.GetInt(row, "DC", 0);
        var args = arg.Split(';');
        var combat = w.System<CombatSystem>();
        var k = EffectConstants.Of(w);
        switch (kind)
        {
            case "Spell":
            {
                int id = SpellNamed(w, spell);
                if (id < 0) { w.Output?.SendMessage(user, "The rod hums, and nothing comes of it."); return true; }
                string where = args[0];
                int cl = args.Length > 1 && args[1].StartsWith("cl:") && int.TryParse(args[1][3..], out int n) ? n : 10;
                var (at, facing) = Aim(user, target, where);
                var loc = new Location(area.Id, at, facing);
                var tgt = where == "self" ? user : target is Creature && where.StartsWith("target") ? target : null;
                w.System<SpellSystem>().RunImpact(user, new SpellCastInfo { SpellId = id, CasterLevel = cl, SaveDC = dc > 0 ? dc : -1, Target = tgt?.Id ?? GameObject.InvalidId, TargetLocation = tgt?.Location ?? loc, SpellLevel = SpellTable.Innate(w, id), CastItem = rod.Id });
                return true;
            }
            case "Delude":
                if (delusion) return true;
                int believed = WonderRow(w, combat.Dice.Roll(100));
                w.Output?.SendMessage(user, $"You believe the rod did something else: {(believed >= 0 ? t.Get(believed, "Kind") : "nothing")}.");
                // The false picture is the user's alone, for one round (ForkSeenAs): a size change she believes she saw is shown on the target; the rest is only told.
                if (believed >= 0 && t.Get(believed, "Kind") == "Size" && t.Get(believed, "Arg") == "enlarge" && target is Creature seen && seen != user)
                {
                    ForkSeenAs.Set(w, user, seen, -1, "", ForkSeenAs.MaxScale, -1);
                    w.After(6, () => { if (!seen.IsDestroyed && !user.IsDestroyed) ForkSeenAs.Set(w, user, seen, -1, "", 0, -1); }, persist: false);
                }
                return true;
            case "Thoughts":
                // Detect thoughts as the book has it for the rod: the surface thoughts of the target (its fight and how it feels about the user; not the deep mind).
                w.Output?.SendMessage(user, target is Creature mind ? SurfaceThoughts(w, user, mind) : "The rod finds no mind to read.");
                return true;
            case "Rain":
            {
                float range = float.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r) ? r : 18.3f;
                var fire = w.System<ForkBurning>();
                foreach (var c in area.Objects.OfType<Creature>().Where(c => Vector3.Distance(c.Position, user.Position) <= range)) fire.Extinguish(c);
                foreach (var a in area.Objects.OfType<AreaOfEffect>().Where(a => IsFireArea(a) && Vector3.Distance(a.Position, user.Position) <= range && AreaCost(a) == 0).ToList()) w.Destroy(a);
                Downpour(w, area);
                w.Output?.SendMessage(user, "A heavy rain falls for a round.");
                return true;
            }
            case "Summon":
            {
                int pick = combat.Dice.Roll(100);
                string resref = pick <= 25 ? args[0] : pick <= 50 ? args[Math.Min(1, args.Length - 1)] : args[^1];   // a rhino, an elephant or a rat
                var (at, facing) = Aim(user, null, "ahead:3");
                if (Servant(w, user, resref, at, 60f) == null) w.Output?.SendMessage(user, "The rod calls, and nothing answers.");
                return true;
            }
            case "Blind":
            {
                float reach = float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);
                int rounds = args.Length > 1 ? int.Parse(args[1]) : 2;
                bool pattern = reach > 10;                            // the rainbow pattern: 40 x 30 feet in front, 1d6 rounds (Fortitude); the butterflies: 25 feet all round, 2 rounds (Reflex), the user too
                var dir = Aim(user, target, "ahead:1").At - user.Position;
                var way = dir.LengthSquared() > 0.01f ? new Vector2(dir.X, dir.Y) : new Vector2(MathF.Cos(user.Facing * MathF.PI / 180), MathF.Sin(user.Facing * MathF.PI / 180));
                way = Vector2.Normalize(way);
                foreach (var c in area.Objects.OfType<Creature>().Where(c => !c.IsDead && !c.IsDestroyed).ToList())
                {
                    var rel = new Vector2(c.Position.X - user.Position.X, c.Position.Y - user.Position.Y);
                    if (pattern)
                    {
                        float along = Vector2.Dot(rel, way), across = MathF.Abs(way.X * rel.Y - way.Y * rel.X);
                        if (c == user || along < 0 || along > reach || across > PatternHalfWidth) continue;
                    }
                    else if (rel.Length() > reach) continue;
                    int save = pattern ? NwRules.SaveFort : NwRules.SaveReflex;
                    if (combat.SavingThrow(c, save, dc, NwRules.SaveTypeAll, user) != 0) continue;
                    int secs = (pattern ? combat.Dice.Roll(rounds) : rounds) * 6;
                    w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_BLINDNESS"], SubType = k.Magical, Creator = user.Id, SpellId = -1 }, k.Temporary, c, secs);
                }
                return true;
            }
            case "Size":
            {
                var who = arg == "shrink" ? user : target as Creature;
                if (who == null) return true;
                if (arg != "shrink" && combat.SavingThrow(who, NwRules.SaveFort, dc, NwRules.SaveTypeAll, user) != 0) return true;   // a passed Fortitude save keeps it away
                if (ForkSizeChange.Change(w, who, arg == "shrink" ? -4 : 1, 600f, user.Id, 10, arg == "shrink" ? 1f / 12f : 0f) != ForkSizeChange.Done) w.Output?.SendMessage(user, "The rod's magic finds no change to make in that size.");
                return true;
            }
            case "Gems":
            {
                float reach = float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture);
                var dir = Aim(user, target, "ahead:1").At - user.Position;
                var way = dir.LengthSquared() > 0.01f ? Vector2.Normalize(new Vector2(dir.X, dir.Y)) : new Vector2(MathF.Cos(user.Facing * MathF.PI / 180), MathF.Sin(user.Facing * MathF.PI / 180));
                var hit = area.Objects.OfType<Creature>().Where(c => c != user && !c.IsDead && !c.IsDestroyed && Vector2.Dot(new Vector2(c.Position.X - user.Position.X, c.Position.Y - user.Position.Y), way) is > 0 and var along && along <= reach
                    && Math.Abs(way.X * (c.Position.Y - user.Position.Y) - way.Y * (c.Position.X - user.Position.X)) <= 1.5f).ToList();
                GemsFall(w, user, area, user.Position + new Vector3(way.X, way.Y, 0) * reach, combat.Dice.Roll(31) + 9);   // ten to forty gems, a gold piece each
                if (hit.Count == 0) return true;
                int total = combat.Dice.Roll(5, 4);                    // the hits (a point each) of the gems, shared among those in their way
                foreach (var c in hit) HitPoints.Damage(w, c, user.Id, Math.Max(1, total / hit.Count), CombatK.DamagePiercing);
                return true;
            }
            case "Petrify":
            {
                if (target is not Creature stone || stone == user) { w.Output?.SendMessage(user, "The rod finds no target."); return true; }
                if (combat.SavingThrow(stone, NwRules.SaveFort, dc, NwRules.SaveTypeAll, user) != 0) return true;
                var petrified = stone.Effects.FirstOrDefault(e => e.Type == k["EFFECT_TYPE_PETRIFY"]);
                if (petrified != null) w.System<EffectSystem>().Remove(stone, petrified);
                else w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_PETRIFY"], SubType = k.Magical, Creator = user.Id, SpellId = -1 }, k.Permanent, stone, 0);
                return true;
            }
            case "Nothing" when arg == "gaseous":
            {
                // The nearest small thing (an item on the ground or a placeable within 30 feet) turns ghostly and see-through for a minute (ten rounds): the notify obj-alpha {id, alpha, seconds}
                // tells the clients (they draw it as they can: a client without the transparency interface shows no change), and it is told again at 1 when the time is up.
                var thing = area.Objects.Where(o => o is Item { IsDestroyed: false } or Placeable { IsDestroyed: false } && o != rod && Vector3.Distance(o.Position, user.Position) <= 9.144f)
                    .OrderBy(o => Vector3.Distance(o.Position, user.Position)).FirstOrDefault();
                if (thing == null) { w.Output?.SendMessage(user, "A small thing nearby turns to mist, but there is nothing near."); return true; }
                w.Output?.Notify("obj-alpha", thing, new { id = thing.Id, alpha = 0.25f, seconds = GhostSeconds });
                w.Output?.SendMessage(user, "A small thing nearby turns to mist.");
                w.After(GhostSeconds, () => { if (!thing.IsDestroyed) w.Output?.Notify("obj-alpha", thing, new { id = thing.Id, alpha = 1f, seconds = 0f }); }, persist: false);
                return true;
            }
            case "Nothing" when arg == "colour":
            {
                // The target (the user when there is none) turns a bright new colour, skin and hair, for an hour (DMG: "the target's skin and hair change colour"); everyone sees it.
                var dyed = target as Creature ?? user;
                var pick = combat.Dice.Roll(176) - 1;
                Recolour(w, dyed, (byte)pick, 3600f);
                w.Output?.SendMessage(user, "A strange colour washes over " + (dyed == user ? "you" : dyed.Name.Resolve(w.Resources.Talk)) + ".");
                return true;
            }
            default:   // Nothing: what the game has no picture for (grass, a ghostly object, leaves, a new colour) is only told
                w.Output?.SendMessage(user, arg switch
                {
                    "grass" => "Grass sprouts before you.", "gaseous" => "A small thing nearby turns to mist.", "leaves" => "Leaves sprout on the target.", _ => "A strange colour washes over you.",
                });
                return true;
        }
    }
}
