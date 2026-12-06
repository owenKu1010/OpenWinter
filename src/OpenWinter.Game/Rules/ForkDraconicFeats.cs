using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// F8-81 (the user, 12-07: "都做了吧", after hearing PRC8 has 11 of the book's 13 draconic feats): the two Races of the Dragon draconic
/// feats PRC8 never made, as the engine's own (Races of the Dragon, chapter 6). Both are found by their feat.2da LABEL and do nothing
/// while the row isn't there; both ask for a Draconic Heritage like the others (<see cref="ProgressionRules"/>.DraconicErrors). Both
/// rule sets play them alike (they are the book's feats; there is no classic version).
/// <list type="bullet">
/// <item>Draconic Toughness (<see cref="Toughness"/>): 2 hit points for every draconic feat the creature has, this one included, so each
/// later draconic feat adds 2 more (<see cref="HitPoints"/>, part of CreatureRules.HitPointBonus).</item>
/// <item>Draconic Flight (<see cref="Flight"/>): after casting a spell (not from an item, not a spell-like ability) the caster has a fly
/// speed of 10 feet per level of that spell for the rest of the round: OW_FLY_SPEED for <see cref="ForkFlight"/>, which then offers
/// its Fly mode, given back as it was when the round is over (a slower speed of its own comes back; a faster one is never lowered).
/// The book's "casting time of 1 standard action" isn't checked: the game's spells all take one action.</item>
/// </list>
/// What counts as a draconic feat is PRC8's own count (prc_dracfeat CalculateDraconic: a heritage once, the draconic feats, the four
/// dragonfire feats) plus these two. PRC8's scripts that count (Draconic Resistance's energy resistance) don't see these two.
/// </summary>
public sealed class ForkDraconicFeats : IWorldSystem
{
    public const string Toughness = "ZH_DraconicToughness", Flight = "ZH_DraconicFlight";
    public const int HitPointsPerFeat = 2, FeetPerSpellLevel = 10;
    /// <summary>The caster's own OW_FLY_SPEED before the flight (absent: none), while one is going on.</summary>
    public const string KeptSpeedLocal = "OW_DRAC_FLY_KEPT";

    /// <summary>PRC8's draconic feats besides the heritages (Draconic Skin 3887 to Breath 3899 without Dragontouched 3889, a general
    /// feat), and the dragonfire feats.</summary>
    static readonly int[] PrcDraconic = [3887, 3888, 3890, 3891, 3892, 3893, 3894, 3895, 3896, 3897, 3898, 3899, 3949, 1842, 1843, 1844];

    readonly World _world;
    readonly Dictionary<uint, double> _until = new();

    public ForkDraconicFeats(World world) { _world = world; }

    /// <summary>The feat.2da row of one of the two (-1: not in this game's data).</summary>
    public static int FeatOf(World w, string label) => w.Resources.TwoDA("feat").Find("LABEL", label);

    /// <summary>One of the two engine draconic feats (they ask for a heritage).</summary>
    public static bool IsOwn(World w, int feat) => feat >= 0 && (feat == FeatOf(w, Toughness) || feat == FeatOf(w, Flight));

    static bool Has(World w, Creature c, int feat) => feat >= 0 && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>How many draconic feats the creature has (a heritage counts once).</summary>
    public static int Count(World w, Creature c)
    {
        int n = Enumerable.Range(ProgressionRules.FirstDraconicHeritage, ProgressionRules.LastDraconicHeritage - ProgressionRules.FirstDraconicHeritage + 1)
            .Any(f => Has(w, c, f)) ? 1 : 0;
        foreach (int f in PrcDraconic) if (Has(w, c, f)) n++;
        if (Has(w, c, FeatOf(w, Toughness))) n++;
        if (Has(w, c, FeatOf(w, Flight))) n++;
        return n;
    }

    /// <summary>Draconic Toughness's hit points: 2 for each draconic feat, itself included.</summary>
    public static int HitPoints(World w, Creature c) => Has(w, c, FeatOf(w, Toughness)) ? HitPointsPerFeat * Count(w, c) : 0;

    /// <summary>A spell of the caster's has taken effect (SpellSystem.Land): Draconic Flight lifts it for the rest of the round.</summary>
    public static void SpellLanded(World w, GameObject caster, SpellCastInfo info)
    {
        if (caster is not Creature c || info.CastItem != GameObject.InvalidId || info.SpellLike || info.Copied || info.SpellLevel <= 0) return;
        if (!Has(w, c, FeatOf(w, Flight))) return;
        int feet = FeetPerSpellLevel * info.SpellLevel;
        var me = w.System<ForkDraconicFeats>();
        bool going = me._until.ContainsKey(c.Id);
        int own = going ? c.Locals.Ints.GetValueOrDefault(KeptSpeedLocal, 0) : c.Locals.Ints.GetValueOrDefault(ForkFlight.SpeedLocal, 0);
        if (!going)
        {
            if (own >= feet) return;   // it flies as fast already
            if (c.Locals.Ints.ContainsKey(ForkFlight.SpeedLocal)) c.Locals.Ints[KeptSpeedLocal] = own;
            else c.Locals.Ints.Remove(KeptSpeedLocal);
        }
        int now = c.Locals.Ints.GetValueOrDefault(ForkFlight.SpeedLocal, 0);
        if (feet > now) { c.Locals.Ints[ForkFlight.SpeedLocal] = feet; c.Locals.Touch(ForkFlight.SpeedLocal); }
        // The rest of the round: the round the cast fell in ends on the next six-second mark of the creature's clock.
        double clock = w.ActionClock(c), left = ForkFlight.RoundSeconds - clock % ForkFlight.RoundSeconds;
        me._until[c.Id] = w.Time + (left <= 0.01 ? ForkFlight.RoundSeconds : left);
    }

    /// <summary>The creature is flying on Draconic Flight now.</summary>
    public bool Lifting(uint creature) => _until.ContainsKey(creature);

    public void Step(float dt)
    {
        if (_until.Count == 0) return;
        foreach (var (id, until) in _until.ToArray())
        {
            if (until > _world.Time && _world.Get(id) is Creature) continue;
            _until.Remove(id);
            if (_world.Get(id) is not Creature c) continue;
            if (c.Locals.Ints.TryGetValue(KeptSpeedLocal, out int kept)) { c.Locals.Ints[ForkFlight.SpeedLocal] = kept; c.Locals.Ints.Remove(KeptSpeedLocal); }
            else c.Locals.Ints.Remove(ForkFlight.SpeedLocal);
            c.Locals.Touch(ForkFlight.SpeedLocal);
        }
    }
}

/// <summary>
/// F8-81: characters made before F8-79 that took a draconic feat without a Draconic Heritage (a gold dragon's Draconic Armor at
/// creation) are refused every later level by PRC8's prc_enforce_feat. Opening the level-up (or taking a level) takes those feats
/// away, from the feat list and the level history, and the level being taken gets a general feat to choose for each (<see cref="Owed"/>,
/// LevelPlanner's GeneralFeatSlots). Nothing is lost: a heritage can't be had without a sorcerer level or Dragontouched, and the
/// feats did nothing without one. Only while their rule applies (PRC8's feats under its scripts; the engine's own always).
/// </summary>
public static class ForkDraconicRepair
{
    /// <summary>Creature int: general feats owed to the next level for draconic feats taken away.</summary>
    public const string Owed = "OW_DRAC_FEATS_OWED";
    public const string Message = "Draconic feats taken without a Draconic Heritage were taken away; this level-up gives a feat to choose for each.";

    /// <summary>The draconic feats the creature has that ask for a heritage it doesn't have.</summary>
    public static List<int> Stray(World w, Creature c)
    {
        bool heritage = c.Feats.Any(f => f is >= ProgressionRules.FirstDraconicHeritage and <= ProgressionRules.LastDraconicHeritage);
        if (heritage) return [];
        bool prc = PrcRecommend.Applies(w);
        return c.Feats.Where(f => prc && ProgressionRules.NeedHeritage.Contains(f) || ForkDraconicFeats.IsOwn(w, f)).Distinct().ToList();
    }

    /// <summary>Takes the stray feats away and owes a feat for each; the number taken (0: nothing to do).</summary>
    public static int Repair(World w, Creature c)
    {
        var stray = Stray(w, c);
        if (stray.Count == 0) return 0;
        foreach (int f in stray)
        {
            c.Feats.RemoveAll(x => x == f);
            c.FeatUses.Remove(f);
        }
        foreach (var entry in c.Template.GetList("LvlStatList"))
            entry.GetList("FeatList").RemoveAll(x => stray.Contains((int)x.GetInt("Feat")));
        c.Locals.Ints[Owed] = c.Locals.Ints.GetValueOrDefault(Owed) + stray.Count;
        c.Locals.Touch(Owed);
        if (c.IsPC) w.Output?.SendMessage(c, Message);
        return stray.Count;
    }

    /// <summary>General feats owed to the level being planned.</summary>
    public static int OwedTo(Creature c) => Math.Max(0, c.Locals.Ints.GetValueOrDefault(Owed));

    /// <summary>The level was taken: the owed feats were chosen in it.</summary>
    public static void Paid(Creature c)
    {
        if (c.Locals.Ints.Remove(Owed)) c.Locals.Touch(Owed);
    }
}
