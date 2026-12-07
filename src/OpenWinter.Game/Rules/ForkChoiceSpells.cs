using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The spells whose PRC8 script opens a conversation to make a choice, done by the engine instead (system
/// <see cref="ForkSystems.ChoiceSpells"/>, tabletop rules): True Resurrection (which dead ally, PHB 3.5 p.296), Gate's
/// calling (which creature, p.234, 1000 XP), Blood of the Martyr (how many hit points, BoED) and Limited Wish (PHB p.248).
/// A caster with no player, or the system off, keeps PRC8's script. The first three ask with the choice window
/// (<see cref="ForkPrompt.Choose"/>); Limited Wish needs its own window (notify <see cref="WishNotify"/>, answered by the
/// request <c>wish-answer</c>; see <see cref="WishWindowReady"/>).
/// </summary>
public static class ForkChoiceSpells
{
    public const int Gate = 63, TrueResurrection = 1855, BloodOfTheMartyr = 3099, LimitedWish = 17236;
    public const string WishNotify = "wish-pick", WishDoneNotify = "wish-done";
    public const int WishXp = 300, GateXp = 1000, MartyrLeast = 20;
    /// <summary>A material component of the duplicated spell worth more than this must be paid too (PHB p.248).</summary>
    const int WishFreeGold = 1000;
    /// <summary>The save DC of a duplicated spell is that of a 7th-level spell.</summary>
    const int WishLevel = 7;

    /// <summary>The client has the wish window (client/UI/WishWindow.cs); false would leave Limited Wish to PRC8's script.</summary>
    public static bool WishWindowReady = true;

    /// <summary>The creatures PRC8's Gate conversation offers (blueprint, English name).</summary>
    public static readonly IReadOnlyList<(string Resref, string Name)> GateCreatures =
    [
        ("true_deva", "Astral Deva"), ("true_bralan", "Bralani Eladrin"), ("nw_s_ctrumpet", "Celestial Avenger"), ("nw_s_chound", "Hound Archon"),
        ("nw_s_clantern", "Lantern Archon"), ("true_wordarch", "Word Archon"), ("nw_s_balor", "Balor"), ("prc_doa_hellcat", "Bezekira"),
        ("prc_sum_cornugon", "Cornugon"), ("erinyes", "Erinyes"), ("prc_sum_gelugon", "Gelugon"), ("prc_sum_glabrezu", "Glabrezu"),
        ("prc_sum_hamatula", "Hamatula"), ("nw_s_imp", "Imp"), ("prc_sum_osyluth", "Osyluth"), ("nw_s_succubus", "Succubus"), ("nw_s_vrock", "Vrock"),
        ("nw_s_airelder", "Elder Air Elemental"), ("nw_s_earthelder", "Elder Earth Elemental"), ("nw_s_fireelder", "Elder Fire Elemental"),
        ("nw_s_waterelder", "Elder Water Elemental"), ("nw_s_mepsteam", "Steam Mephit"), ("nw_s_slaadgrn", "Green Slaad"),
        ("nw_s_slaadred", "Red Slaad"), ("nw_s_slaaddeth", "Death Slaad"),
    ];

    [ModuleInitializer]
    internal static void Register()
    {
        ForkNativeSpells.Register(ForkSystems.ChoiceSpells, Resurrect, TrueResurrection);
        ForkNativeSpells.Register(ForkSystems.ChoiceSpells, Call, Gate);
        ForkNativeSpells.Register(ForkSystems.ChoiceSpells, Martyr, BloodOfTheMartyr);
        ForkNativeSpells.Register(ForkSystems.ChoiceSpells, Wish, LimitedWish);
    }

    static bool Asks(NativeSpell n, out Creature c)
    {
        c = (n.Caster as Creature)!;
        return c != null && c.HasPlayer && n.World.Output != null;
    }

    static void Tell(World w, Creature c, string text) => w.Output?.SendMessage(c, text);

    // ------------------------------------------------------------------ True Resurrection

    /// <summary>The dead this caster may call back: players, its party and their associates; no undead or constructs.</summary>
    public static List<Creature> DeadAllies(World w, Creature caster)
    {
        var parties = w.System<PartyService>();
        var near = new HashSet<Creature>(w.ConnectedPCs);
        foreach (var member in parties.Members(parties.Ensure(caster))) near.Add(member);
        var owners = near.Select(m => m.Id).Append(caster.Id).ToHashSet();
        foreach (var other in w.AllObjects.OfType<Creature>())
            if (owners.Contains(other.Master)) near.Add(other);
        return near.Where(d => d != caster && d.IsDead && !d.IsDestroyed && Raisable(d)).OrderByDescending(d => d.IsPC).ThenBy(d => d.Id).ToList();
    }

    const int RacialTypeConstruct = 10;

    static bool Raisable(Creature d) => d.Race != NwRules.RacialTypeUndead && d.Race != RacialTypeConstruct;

    static bool Resurrect(NativeSpell n)
    {
        if (!Asks(n, out var c)) return false;
        var w = n.World;
        if (n.Target is Creature { IsDead: true } aimed && Raisable(aimed)) { Raise(w, c, aimed.Id); return true; }
        var dead = DeadAllies(w, c);
        if (dead.Count == 0) { Tell(w, c, "There is no dead ally to resurrect."); return true; }
        var ids = dead.Select(d => d.Id).ToList();
        ForkPrompt.Choose(w, c, "Which ally would you like to resurrect?", dead.Select(d => d.DisplayName(w.Resources.Talk)).ToList(), i => Raise(w, c, ids[i]));
        return true;
    }

    static void Raise(World w, Creature c, uint id)
    {
        if (w.Get<Creature>(id) is not { IsDead: true } dead) return;
        if (ForkSoulBind.IsBound(w, dead)) { ForkSoulBind.Refuse(w, dead, c.Id); return; }
        HitPoints.Resurrect(w, dead);
        if (dead.IsDead) return;   // died of old age: nothing brings it back
        HitPoints.Heal(w, dead, HitPoints.Maximum(dead));
        w.Scripts?.Run("prc_pw_res", dead.Id);
        if (c.Area != null) w.Jump(dead, c.Location);
    }

    // ------------------------------------------------------------------ Gate (calling)

    static bool Call(NativeSpell n)
    {
        if (!Asks(n, out var c)) return false;
        var w = n.World;
        if (c.Locals.Ints.GetValueOrDefault("DimAnchor") != 0) { Tell(w, c, "You are under a Dimensional Anchor. Gate fails."); return true; }
        int perLevel = Math.Max(1, w.Module.Locals.Ints.GetValueOrDefault("PRC_SUMMON_ROUND_PER_LEVEL"));
        float seconds = Combat.CombatSystem.RoundSeconds * Math.Max(1, n.CasterLevel) * perLevel * ((n.Meta & NwRules.MetaExtend) != 0 ? 2 : 1);
        int spell = n.SpellId;
        int price = FromItem(n) ? 0 : GateXp;
        ForkPrompt.Choose(w, c, "Which creature do you call through the gate?" + (price > 0 ? " (1000 XP)" : ""), GateCreatures.Select(g => g.Name).ToList(), i =>
        {
            if (!SpendXp(w, c, price)) return;
            var k = EffectConstants.Of(w);
            var summon = new Effect { Type = k.SummonCreature, SubType = k.Magical, Creator = c.Id, SpellId = spell };
            summon.Ints[0] = k["VFX_FNF_SUMMON_GATE"];
            summon.Strings[0] = GateCreatures[i].Resref;
            w.System<EffectSystem>().Apply(summon, k.Temporary, c, seconds);
        });
        return true;
    }

    /// <summary>Cast from a scroll, wand or other item: its XP was paid when it was made (DMG 3.5), so the caster pays none.</summary>
    static bool FromItem(NativeSpell n) => n.Info.CastItem != GameObject.InvalidId;

    /// <summary>Pays an XP cost chosen after the cast, for a caster that pays components; false (with a line) when it would lose a level.</summary>
    static bool SpendXp(World w, Creature c, int xp)
    {
        if (xp <= 0 || ForkCheat.NoCost(c) || !ForkPreCast.Pays(w, c) || !ForkSystems.On(w, ForkSystems.Components)) return true;
        if (c.Experience - xp < CreatureRules.XPForLevel(w, c.TotalLevel))
        {
            Tell(w, c, $"You lack the experience this spell needs: {xp} XP.");
            return false;
        }
        CreatureRules.SetXP(w, c, c.Experience - xp);
        return true;
    }

    // ------------------------------------------------------------------ Blood of the Martyr

    /// <summary>The amounts offered: round numbers from 20 up to the caster's hit points, and all of them.</summary>
    public static List<int> MartyrAmounts(int hitPoints)
    {
        var list = new List<int> { 20, 30, 40, 50, 75, 100, 150, 200, 300 };
        list.RemoveAll(a => a >= hitPoints);
        if (hitPoints >= MartyrLeast) list.Add(hitPoints);
        return list;
    }

    static bool Martyr(NativeSpell n)
    {
        if (!Asks(n, out var c)) return false;
        var w = n.World;
        if (n.Target is not Creature ally || ally == c || n.Hostile(ally)) { Tell(w, c, "Blood of the Martyr needs an ally as its target."); return true; }
        var amounts = MartyrAmounts(HitPoints.Current(c));
        if (amounts.Count == 0) { Tell(w, c, "You need at least 20 hit points to give."); return true; }
        uint target = ally.Id;
        ForkPrompt.Choose(w, c, "How many of your hit points do you give?", amounts.Select(a => a.ToString()).ToList(), i =>
        {
            if (w.Get<Creature>(target) is not { IsDead: false } to || c.IsDead) return;
            int amount = Math.Min(amounts[i], HitPoints.Current(c));
            if (amount < MartyrLeast) return;
            HitPoints.Heal(w, to, amount);
            HitPoints.Damage(w, c, c.Id, amount, EffectConstants.Of(w).DamageMagical);
        });
        return true;
    }

    // ------------------------------------------------------------------ Limited Wish

    static readonly string[] OtherLists = ["Bard", "Cleric", "Druid", "Paladin", "Ranger"];

    static int ColumnLevel(World w, int spell, string column) =>
        int.TryParse(SpellTable.Get(w, spell, column), out int level) ? level : -1;

    /// <summary>Whether the caster gave up the school of this spell with the casting class.</summary>
    static bool Barred(World w, Creature c, int cls, int spell)
    {
        var cc = c.Classes.FirstOrDefault(x => x.Class == cls);
        if (cc == null) return false;
        if (!ForkSchools.MayLearn(w, c, cls, spell)) return true;
        int school = SpellTable.School(w, spell);
        return school > 0 && cc.Barred.Count == 0 && cc.School > 0
            && w.Resources.TwoDA("spellschools").GetInt(cc.School, "Opposition", -1) == school;
    }

    /// <summary>
    /// The level at which a wish may duplicate this spell, or -1: a sorcerer/wizard spell of 6th or lower, any other of
    /// 5th or lower; one level less from a school the caster gave up.
    /// </summary>
    public static int WishableLevel(int wizardLevel, int otherLevel, bool barred)
    {
        if (wizardLevel >= 0 && wizardLevel <= (barred ? 5 : 6)) return wizardLevel;
        if (otherLevel >= 0 && otherLevel <= (barred ? 4 : 5)) return otherLevel;
        return -1;
    }

    /// <summary>Every spell this caster's wish may duplicate, radial spells given as their choices.</summary>
    public static List<(int Spell, int Level)> WishList(World w, Creature c, int cls)
    {
        var table = w.Resources.TwoDA("spells");
        var list = new List<(int, int)>();
        for (int spell = 0; spell < table.RowCount; spell++)
        {
            if (spell == LimitedWish || table.Get(spell, "UserType") != "1" || table.GetInt(spell, "Master", -1) >= 0) continue;
            int wizard = ColumnLevel(w, spell, "Wiz_Sorc");
            int other = OtherLists.Select(o => ColumnLevel(w, spell, o)).Where(l => l >= 0).DefaultIfEmpty(-1).Min();
            if (wizard < 0 && other < 0) continue;
            int level = WishableLevel(wizard, other, Barred(w, c, cls, spell));
            if (level < 0) continue;
            var subs = Enumerable.Range(1, 8).Select(i => table.GetInt(spell, "SubRadSpell" + i, -1)).Where(s => s >= 0).ToList();
            foreach (int s in subs.Count > 0 ? subs : [spell])
                if (SpellTable.ImpactScript(w, s).Length > 0) list.Add((s, level));
        }
        return list;
    }

    sealed class Pending
    {
        public int Id, Caster, Class, CasterLevel;
        /// <summary>The wish's own XP: none when an item cast it.</summary>
        public int Xp;
        public List<(int Spell, int Level)> Spells = new();
    }

    static readonly ConditionalWeakTable<Creature, Pending> Waiting = new();
    static int _next;

    /// <summary>The id of the wish asked last (what the client echoes back).</summary>
    public static int LastWishId => _next;

    static bool Wish(NativeSpell n)
    {
        if (!WishWindowReady || !Asks(n, out var c)) return false;
        Ask(n.World, c, n.Info.ClassType, n.CasterLevel, FromItem(n));
        return true;
    }

    /// <summary>Opens the wish window for a caster.</summary>
    public static void Ask(World w, Creature c, int cls, int casterLevel, bool fromItem = false)
    {
        var p = new Pending { Id = ++_next, Class = cls, CasterLevel = casterLevel, Xp = fromItem ? 0 : WishXp, Spells = WishList(w, c, cls) };
        Waiting.AddOrUpdate(c, p);
        w.Output?.Notify(WishNotify, c, new
        {
            id = p.Id, xp = p.Xp,
            spells = p.Spells.Select(s => new
            {
                spell = s.Spell, level = s.Level,
                range = SpellTable.Get(w, s.Spell, "Range"), targets = SpellTable.Get(w, s.Spell, "TargetType"),
            }).ToList(),
        }, c);
    }

    /// <summary>The wish is spent: its window may close (a cancel that follows answers nothing).</summary>
    static void Done(World w, Creature c, int id)
    {
        Waiting.Remove(c);
        w.Output?.Notify(WishDoneNotify, c, new { id }, c);
    }

    static float RangeMetres(string range) => range.ToUpperInvariant() switch { "T" => 3f, "S" => 8f, "M" => 20f, "L" => 40f, _ => 0f };

    /// <summary>
    /// The wish window's answer. <paramref name="spell"/> -1 undoes the harmful magic on the target (confusion, curses,
    /// charm, domination, fear). False: nothing waits under that id, or the wish was refused (the window stays answerable).
    /// </summary>
    public static bool Answer(World w, Creature c, int id, int spell, GameObject? target, Vector3? at, bool cancel)
    {
        if (!Waiting.TryGetValue(c, out var p) || p.Id != id) return false;
        if (cancel) { Waiting.Remove(c); return true; }
        if (c.IsDead || c.Area == null) return false;
        if (spell < 0)
        {
            if (target is not Creature who || who.Area != c.Area || !SpendXp(w, c, p.Xp)) return false;
            Done(w, c, id);
            var k = EffectConstants.Of(w);
            int[] harm = [k["EFFECT_TYPE_CONFUSED"], k["EFFECT_TYPE_CURSE"], k["EFFECT_TYPE_CHARMED"], k["EFFECT_TYPE_DOMINATED"], k["EFFECT_TYPE_FRIGHTENED"]];
            w.System<EffectSystem>().RemoveWhere(who, e => e.SubType == k.Magical && harm.Contains(e.Type));
            return true;
        }
        if (!p.Spells.Any(s => s.Spell == spell)) return false;
        string range = SpellTable.Get(w, spell, "Range");
        var aim = range.Equals("P", StringComparison.OrdinalIgnoreCase) ? c : target;
        Vector3 point = aim?.Position ?? at ?? c.Position;
        if (aim != null && aim.Area != c.Area) return false;
        float reach = RangeMetres(range);
        if (reach > 0 && Vector3.Distance(c.Position, point) > reach + 1.5f) { Tell(w, c, "Out of range."); return false; }
        var (gold, xp) = ForkPreCast.Cost(w, spell, -1, c, aim?.Id ?? GameObject.InvalidId);
        if (gold <= WishFreeGold || !ForkPreCast.Pays(w, c) || !ForkSystems.On(w, ForkSystems.Components)) gold = 0;
        if (gold > c.Gold) { Tell(w, c, $"You lack the material this spell needs: {gold} gold."); return false; }
        if (!SpendXp(w, c, p.Xp + xp)) return false;
        if (gold > 0) w.Inventory.ChangeGold(c, -gold);
        Done(w, c, id);
        return ForkCastAs.Cast(w, c, spell, aim, new Location(c.Area.Id, point, c.Location.FacingDegrees), p.CasterLevel, p.Class, WishLevel);
    }
}
