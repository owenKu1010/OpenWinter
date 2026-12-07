using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Thirst and hunger, where there is no water (OW_DRY on an area or trigger) or no food (OW_BARREN) to be had.
/// Without water a creature goes a day and as many hours as its Constitution (24 hours more for each in its local int
/// OW_DRY_DAYS or the racialtypes.2da column ForkPnpDryDays); in marked heat (Sandstorm) 12, 6 or 3 hours and its Constitution in
/// hours, in unearthly heat its Constitution alone, in burning heat half of that, and it drinks a portion more for each step of heat.
/// Then each hour a Constitution check, DC 10 and 1 more for each one before, or 1d6 nonlethal damage; once that has knocked it out,
/// 1d6 lethal damage each time with no check. Without food it goes three days, and then makes the same checks each day. The damage fatigues it, and doesn't heal until it has had what it lacked. Who has taken it from thirst is dehydrated
/// (Sandstorm): that damage stays, water or not, and so do the hit points thirst has cost it (not even magic gives them back), until a Heal check (long-term care, DC 15) and a day of care with twice the water,
/// or DC 20 and two days if thirst or heat has also cost it hit points; or until a script sets its local int OW_REHYDRATE (the
/// hydrate and heal spells).
/// It helps itself when it must from an item it carries with the local int OW_WATER or OW_FOOD (so many portions, and
/// OW_WATER_MAX again where there is water; a Small creature takes half a portion, a Large or bigger three); when a script sets its local int OW_DRINK or
/// OW_EAT; where the thing is not lacking; and by resting where it, or an ally, can find enough (Survival taking 10 against DC 10,
/// one other for every 2 points over it).
/// Create Water and Create Food and Water: their scripts set the caster's local int OW_CREATE_WATER (gallons) or OW_CREATE_FOOD
/// (people), and OW_CREATE_LEVEL (the caster level: close range, 25 feet and 5 more for every two levels). The caster's band in that
/// range drinks, or eats and drinks, a Small creature half as much and a Large three times, while it lasts; water that is left fills
/// what they carry. Food that is left is kept (the caster's local ints OW_MADE_FOOD, in half portions, and OW_MADE_FOOD_HOURS) and
/// spoils in a day; till then the band near the caster eat and drink of it when they must.
/// </summary>
public sealed partial class ForkWeatherSystem
{
    public const string DryAreaLocal = "OW_DRY", DryLocal = "OW_DRY_HOURS", DryDaysLocal = "OW_DRY_DAYS", WaterLocal = "OW_WATER",
        WaterMaxLocal = "OW_WATER_MAX", DrinkLocal = "OW_DRINK", ThirstDamageLocal = "OW_THIRST_NL",
        BarrenLocal = "OW_BARREN", HungerLocal = "OW_HUNGER_HOURS", FoodLocal = "OW_FOOD", EatLocal = "OW_EAT", HungerDamageLocal = "OW_HUNGER_NL",
        CreateWaterLocal = "OW_CREATE_WATER", CreateFoodLocal = "OW_CREATE_FOOD", CreateLevelLocal = "OW_CREATE_LEVEL",
        MadeFoodLocal = "OW_MADE_FOOD", MadeFoodHoursLocal = "OW_MADE_FOOD_HOURS",
        WorseLocal = "OW_DEHYDRATED_LETHAL", CareLocal = "OW_DEHYDRATION_CARE", RehydrateLocal = "OW_REHYDRATE",
        ThirstWoundLocal = "OW_THIRST_HP";
    const string RestedLocal = "OW_UNTIL_REST_DRY";
    /// <summary>The hours beside the Constitution score, by the severity of the heat.</summary>
    static readonly int[] DryHours = [Day, 12, 6, 3, 0, 0];
    const int CareDc = 15, WorseDc = 5, Day = 24, FoodLimit = 3 * Day, NeedDc = 10, ForageDc = 10, ForagePer = 2, SizeSmall = 2, SizeLarge = 4, Whole = 2;
    const float Foot = 0.3048f;

    /// <summary>One of the two needs: where it goes unmet, what counts it, what meets it.</summary>
    sealed record Need(string Mark, string Hours, string Portions, string Given, string Damage, int Minutes, string Took, string Suffers)
    {
        public readonly Dictionary<uint, Want> Wants = new();
    }

    sealed class Want
    {
        public double SinceCheck;
        public int Checks;
    }

    readonly Need _thirst = new(DryAreaLocal, DryLocal, WaterLocal, DrinkLocal, ThirstDamageLocal, 60,
        "You drink some of your water.", "You are parched with thirst.");
    readonly Need _hunger = new(BarrenLocal, HungerLocal, FoodLocal, EatLocal, HungerDamageLocal, 24 * 60,
        "You eat some of your provisions.", "You are weak with hunger.");

    /// <summary>Hours the creature can go without water, in heat of a severity.</summary>
    public int DryLimit(Creature c, int heat = 0) => DryHours[heat] + CreatureRules.AbilityScore(_world, c, NwRules.AbilityCon) / (heat >= Burning ? 2 : 1)
        + Day * (c.Locals.Ints.GetValueOrDefault(DryDaysLocal) + _world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkPnpDryDays", 0));

    /// <summary>
    /// Whether the creature needs food and drink: not elementals and outsiders (they needn't eat; by creature type, so a monster race or
    /// a race with ForkPnpType counts too), nor constructs and the undead, nor warforged (they needn't eat,
    /// Eberron Campaign Setting p. 20). The books' "needn't eat" is taken as needing no sustenance at all, water included.
    /// </summary>
    public bool NeedsFood(Creature c) => CreatureRules.CreatureType(_world, c) is not ("Elemental" or "Outsider" or "Construct" or "Undead")
        && !ForkFatigue.LivingConstruct(_world, c);

    /// <summary>Whether the creature needs water: the same as <see cref="NeedsFood"/>.</summary>
    public bool NeedsWater(Creature c) => NeedsFood(c);

    /// <summary>Time without food and water: whether the creature has gone without either for too long.</summary>
    (bool Parched, bool Starved) Needs(Creature c, double seconds, int heat)
    {
        var ints = c.Locals.Ints;
        // Where time doesn't pass, neither need grows; what it would have grown comes all at once on leaving.
        if (ForkPlaneTraits.Timeless(_world, c))
        {
            c.Locals.Floats[ForkPlaneTraits.OwedLocal] = c.Locals.Floats.GetValueOrDefault(ForkPlaneTraits.OwedLocal) + (float)seconds;
            c.Locals.Touch(ForkPlaneTraits.OwedLocal);
            return (Hurt(c, _thirst.Damage) > 0, Hurt(c, _hunger.Damage) > 0);
        }
        if (c.Locals.Floats.Remove(ForkPlaneTraits.OwedLocal, out float owed))
        {
            c.Locals.Touch(ForkPlaneTraits.OwedLocal);
            seconds += owed;
        }
        Serve(c, seconds);
        bool without = c.Locals.Floats.ContainsKey(DryLocal) || c.Locals.Floats.ContainsKey(HungerLocal);
        bool fed = without && !ints.ContainsKey(RestedLocal) && Forages(c);
        bool caring = c.Locals.Floats.ContainsKey(CareLocal);
        bool parched = NeedsWater(c) && Go(c, _thirst, seconds, (1 + heat) * (caring ? 2 : 1), DryLimit(c, heat), fed),
            starved = NeedsFood(c) && Go(c, _hunger, seconds, 1, FoodLimit, fed);
        Recover(c, seconds, parched);
        KeepWounds(c);
        parched |= Hurt(c, ThirstDamageLocal) > 0;
        without = c.Locals.Floats.ContainsKey(DryLocal) || c.Locals.Floats.ContainsKey(HungerLocal);
        if (without == ints.ContainsKey(RestedLocal)) return (parched, starved);
        if (without) ints[RestedLocal] = 1;
        else ints.Remove(RestedLocal);
        c.Locals.Touch(RestedLocal);
        return (parched, starved);
    }

    /// <summary>Lets time pass for a need that takes so many <paramref name="portions"/> to last the <paramref name="limit"/> in hours.</summary>
    bool Go(Creature c, Need need, double seconds, int portions, int limit, bool fed)
    {
        var floats = c.Locals.Floats;
        bool given = c.Locals.Ints.Remove(need.Given);
        if (given) c.Locals.Touch(need.Given);
        if (Mark(c, need.Mark) == 0 || Combat.SavantForm.Shaped(c))
        {
            if (!floats.ContainsKey(need.Hours)) return false;
            Meet(c, need);
            if (need == _thirst) Fill(c, int.MaxValue);
            return false;
        }
        if (given || fed) Meet(c, need);
        floats[need.Hours] = floats.GetValueOrDefault(need.Hours) + (float)(seconds * 1000 / _world.Clock.HourMs);
        c.Locals.Touch(need.Hours);
        if (floats[need.Hours] <= limit) return false;
        if (Consume(c, need.Portions) || Provided(c))
        {
            float left = floats[need.Hours] - (float)limit / portions;
            Meet(c, need);
            if (portions > 1 && left > 0) floats[need.Hours] = left;
            Tell(c, need.Took);
            return false;
        }
        if (!need.Wants.TryGetValue(c.Id, out var want)) need.Wants[c.Id] = want = new Want();
        if ((want.SinceCheck += seconds) < Seconds(need.Minutes)) return true;
        want.SinceCheck = 0;
        bool out_ = Hurt(c, need.Damage) > 0 && Senseless(c);       // knocked out by it: no check, the damage is lethal
        if (!out_ && ConstitutionCheck(c, NeedDc + want.Checks++)) return true;
        int amount = Dice(6);
        if (out_)
        {
            int lost = HitPoints.Damage(_world, c, GameObject.InvalidId, new Dictionary<int, int> { [1] = amount }, 0, ignoreReductions: true);
            if (need != _thirst) return true;
            SetHurt(c, ThirstWoundLocal, Hurt(c, ThirstWoundLocal) + lost);
            Worsen(c);
            return true;
        }
        SetHurt(c, need.Damage, Hurt(c, need.Damage) + amount);
        Nonlethal.Add(_world, c, amount);
        Tell(c, need.Suffers);
        return true;
    }

    /// <summary>Half portions the creature needs at a time.</summary>
    static int Halves(Creature c) => c.Size <= SizeSmall ? Whole / 2 : c.Size >= SizeLarge ? 3 * Whole : Whole;

    /// <summary>Takes a portion from what the creature carries; an item's half portion left over is in its local int with _HALF.</summary>
    static bool Consume(Creature c, string local)
    {
        int needs = Halves(c);
        foreach (var item in c.Inventory)
        {
            int left = Stock(item, local);
            if (left < needs) continue;
            SetStock(item, local, left - needs);
            return true;
        }
        return false;
    }

    /// <summary>Half portions in an item.</summary>
    static int Stock(Item item, string local) =>
        Math.Max(0, item.Locals.Ints.GetValueOrDefault(local)) * Whole + (item.Locals.Ints.GetValueOrDefault(local + "_HALF") != 0 ? 1 : 0);

    static void SetStock(Item item, string local, int halves)
    {
        item.Locals.Ints[local] = halves / Whole;
        if (halves % Whole != 0) item.Locals.Ints[local + "_HALF"] = 1;
        else item.Locals.Ints.Remove(local + "_HALF");
        item.Locals.Touch(local);
        item.Locals.Touch(local + "_HALF");
    }

    /// <summary>Fills what the creature carries for water from so many half portions; what is left of them.</summary>
    static int Fill(Creature c, int halves)
    {
        foreach (var skin in c.Inventory)
        {
            int room = Math.Max(0, skin.Locals.Ints.GetValueOrDefault(WaterMaxLocal)) * Whole - Stock(skin, WaterLocal);
            if (room <= 0 || halves <= 0) continue;
            int poured = Math.Min(room, halves);
            SetStock(skin, WaterLocal, Stock(skin, WaterLocal) + poured);
            halves -= poured;
        }
        return halves;
    }

    /// <summary>Shares out what a spell of the creature's has made.</summary>
    void Serve(Creature c, double seconds)
    {
        Spoil(c, seconds);
        int water = Taken(c, CreateWaterLocal) * Whole, food = Taken(c, CreateFoodLocal) * Whole;
        int level = Taken(c, CreateLevelLocal);
        if (water <= 0 && food <= 0) return;
        float range = level > 0 ? (25 + 5 * (level / 2)) * Foot : HelperRange;
        var near = Band(c).Where(o => o.Area == c.Area && System.Numerics.Vector3.Distance(o.Position, c.Position) <= range)
            .OrderBy(o => o == c ? 0 : 1).ThenBy(o => o.Id).ToList();
        foreach (var o in near)
        {
            if (food > 0 && !o.Locals.Floats.ContainsKey(DryLocal) && !o.Locals.Floats.ContainsKey(HungerLocal)) continue;   // eats when it must
            int needs = Halves(o);
            if (food >= needs)
            {
                food -= needs;
                Meet(o, _hunger);
                Meet(o, _thirst);
            }
            else if (water >= (needs *= 1 + Heat(o, out _)) && o.Locals.Floats.ContainsKey(DryLocal))
            {
                water -= needs;
                Meet(o, _thirst);
            }
        }
        if (water > 0)
            foreach (var o in near) water = Fill(o, water);
        if (food <= 0) return;
        SetHurt(c, MadeFoodLocal, Hurt(c, MadeFoodLocal) + food);
        c.Locals.Floats[MadeFoodHoursLocal] = Day;
        c.Locals.Touch(MadeFoodHoursLocal);
    }

    /// <summary>The food a spell made goes bad in a day.</summary>
    void Spoil(Creature c, double seconds)
    {
        if (!c.Locals.Floats.TryGetValue(MadeFoodHoursLocal, out float left)) return;
        left -= (float)(seconds * 1000 / _world.Clock.HourMs);
        if (left > 0 && Hurt(c, MadeFoodLocal) > 0) c.Locals.Floats[MadeFoodHoursLocal] = left;
        else
        {
            c.Locals.Floats.Remove(MadeFoodHoursLocal);
            SetHurt(c, MadeFoodLocal, 0);
        }
        c.Locals.Touch(MadeFoodHoursLocal);
    }

    /// <summary>Eats and drinks of the food a spell of somebody near in the band made; whether there was enough.</summary>
    bool Provided(Creature c)
    {
        int needs = Halves(c);
        var cook = Band(c).FirstOrDefault(o => Near(o, c) && Hurt(o, MadeFoodLocal) >= needs);
        if (cook == null) return false;
        SetHurt(cook, MadeFoodLocal, Hurt(cook, MadeFoodLocal) - needs);
        Meet(c, _hunger);
        Meet(c, _thirst);
        return true;
    }

    static int Taken(Creature c, string local)
    {
        if (!c.Locals.Ints.Remove(local, out int amount)) return 0;
        c.Locals.Touch(local);
        return Math.Max(0, amount);
    }

    bool Forages(Creature c) => Survival(c) >= ForageDc || Survives(c, ForageDc, ForagePer) != null;

    static void Meet(Creature c, Need need)
    {
        need.Wants.Remove(c.Id);
        if (c.Locals.Floats.Remove(need.Hours)) c.Locals.Touch(need.Hours);
    }

    /// <summary>Whether the creature is dehydrated.</summary>
    public static bool Dehydrated(Creature c) => Hurt(c, ThirstDamageLocal) > 0 || Hurt(c, ThirstWoundLocal) > 0;

    /// <summary>The hit points thirst has cost a dehydrated creature don't come back, not even by magic, until it is treated.</summary>
    void KeepWounds(Creature c)
    {
        int cap = HitPoints.Maximum(c) - Hurt(c, ThirstWoundLocal);
        if (Hurt(c, ThirstWoundLocal) == 0 || cap <= 0 || c.CurrentHitPoints <= cap) return;
        c.CurrentHitPoints = cap;
        _world.MarkChanged(c);
    }

    /// <summary>Whether thirst or heat has cost the dehydrated creature hit points.</summary>
    static bool Worse(Creature c) => Hurt(c, WorseLocal) > 0 || Hurt(c, ThirstWoundLocal) > 0;

    /// <summary>Thirst or heat has cost a dehydrated creature hit points: harder and longer to treat.</summary>
    void Worsen(Creature c)
    {
        if (!Dehydrated(c) || Hurt(c, WorseLocal) > 0) return;
        SetHurt(c, WorseLocal, 1);
        if (c.Locals.Floats.ContainsKey(CareLocal)) c.Locals.Floats[CareLocal] = 2 * Day;
    }

    /// <summary>The DC of the Heal check to treat the creature's dehydration; 0 when it isn't dehydrated, or being treated.</summary>
    public int DehydrationDc(Creature c) => Dehydrated(c) && !c.Locals.Floats.ContainsKey(CareLocal) && _world.Pnp(PnpRule.HungerAndThirst)
        ? CareDc + (Worse(c) ? WorseDc : 0) : 0;

    /// <summary>A Heal check on a dehydrated creature: the care begins.</summary>
    void Tend(Creature c, int total)
    {
        if (DehydrationDc(c) is not (> 0 and var dc) || total < dc) return;
        c.Locals.Floats[CareLocal] = Day * (Worse(c) ? 2 : 1);
        c.Locals.Touch(CareLocal);
        Tell(c, "You are being cared for. Drink plenty.");
    }

    /// <summary>The care goes on while the creature has water; a script may rehydrate it at once.</summary>
    void Recover(Creature c, double seconds, bool parched)
    {
        var floats = c.Locals.Floats;
        bool now = c.Locals.Ints.Remove(RehydrateLocal);
        if (now) c.Locals.Touch(RehydrateLocal);
        if (!Dehydrated(c))
        {
            if (floats.Remove(CareLocal)) c.Locals.Touch(CareLocal);
            if (c.Locals.Ints.ContainsKey(WorseLocal)) SetHurt(c, WorseLocal, 0);
            return;
        }
        if (!now && floats.TryGetValue(CareLocal, out float left) && !parched)
        {
            floats[CareLocal] = left -= (float)(seconds * 1000 / _world.Clock.HourMs);
            c.Locals.Touch(CareLocal);
            now = left <= 0;
        }
        if (!now) return;
        SetHurt(c, ThirstDamageLocal, 0);             // it heals as any does from now on
        SetHurt(c, ThirstWoundLocal, 0);
        SetHurt(c, WorseLocal, 0);
        if (floats.Remove(CareLocal)) c.Locals.Touch(CareLocal);
        Tell(c, "You are no longer dehydrated.");
    }

    /// <summary>The creature has had enough to drink.</summary>
    public void Drink(Creature c) => Meet(c, _thirst);

    /// <summary>The creature has had enough to eat.</summary>
    public void Eat(Creature c) => Meet(c, _hunger);
}
