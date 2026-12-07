using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting.Functions;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The book's ready-made epic spells the game's tables lack (SRD epic spells). They are developed and cast like the
/// caster's own (<see cref="ForkEpicDesign.Design.Book"/>), at the book's DC and cost. Those marked
/// <see cref="BookSpell.StandIn"/> are played only in part (<see cref="PnpRule.EpicCompromise"/>).
/// </summary>
public static class ForkEpicBookSpells
{
    const float Feet = 0.3048f;

    /// <summary>Feet is the range (0 touch); Backlash counts d6; Seconds is the casting time.</summary>
    public sealed record BookSpell(string Id, string Name, int Dc, int Xp, int Backlash, float Seconds, int Feet, bool Personal, int[] Seeds)
    {
        internal Action<ForkEpicReadyMade.Cast> Act { get; init; } = _ => { };
        public bool StandIn { get; init; }
        /// <summary>Days of casting beyond <see cref="Seconds"/>.</summary>
        public int Days { get; init; }
    }

    // seeds: 1 animate dead, 5 compel, 7 conjure, 8 contact, 9 delude, 10 destroy, 12 energy, 13 foresee, 14 fortify,
    // 16 life, 20 reveal, 22 slay, 23 summon, 26 transport
    public static readonly IReadOnlyList<BookSpell> All =
    [
        new("CROWN", "Crown of Vermin", 56, 0, 0, 60, 0, true, [23, 14]) { Act = Crown },
        new("DAMNATION", "Damnation", 97, 2000, 0, 3, 0, false, [13, 26, 5]) { Act = Damnation, StandIn = true },
        new("DEMISE", "Demise Unseen", 80, 0, 0, 3, 300, false, [22, 1, 9]) { Act = DemiseUnseen },
        new("DRAGONSTRIKE", "Dragon Strike", 50, 2000, 0, 3, 75, false, [23]) { Act = DragonStrike },
        new("LETGO", "Let Go of Me", 43, 0, 10, 0.5f, 0, false, [10]) { Act = c => c.Ruin(20) },
        new("LIGHTNING", "Living Lightning", 140, 0, 0, 3, 300, false, [16, 12]) { Act = Lightning, StandIn = true },
        new("SOULDOMINION", "Soul Dominion", 72, 0, 0, 600, 12000, false, [8, 20, 5]) { Act = SoulDominion },
        new("VENGEFUL", "Vengeful Gaze of God", 419, 0, 200, 3, 12000, false, [10]) { Act = c => c.Ruin(305) },
        new("VERDIGRIS", "Verdigris", 58, 0, 0, 60, 300, false, [7]) { Act = c => Overgrow(c, 100, 10) },
        new("TSUNAMI", "Verdigris Tsunami", 170, 10000, 0, 600, 1500, false, [7]) { Act = c => Overgrow(c, 1000, 40) },
        // the three that wait on a blow (ForkEpicShields)
        new("SAFETIME", "Safe Time", 64, 0, 0, 60, 0, false, [26]) { Act = c => Wait(c, ForkEpicShields.SafeTime, 0) },
        new("PERIPETY", "Peripety", 27, 0, 0, 60, 0, true, [19]) { Act = c => Wait(c, ForkEpicShields.Peripety, 12) },
        new("KINETIC", "Kinetic Control", 100, 0, 0, 60, 0, true, [27, 19]) { Act = c => Wait(c, ForkEpicShields.Kinetic, 12) },
        new("COUNTER", "Epic Counterspell", 69, 0, 0, 3, 300, false, [11]) { Act = Counterspell },
        // played with stand-ins
        new("BEHEMOTH", "Summon Behemoth", 72, 0, 0, 3, 75, false, [23]) { Act = c => Minion(c, Strongest(c, 21), 120), StandIn = true },
        new("NIGHTMARE", "Lord of Nightmares", 50, 1000, 12, 3, 0, true, [23]) { Act = Nightmares, StandIn = true },
        new("EIDOLON", "Eidolon", 79, 2500, 0, 60, 0, true, [7, 25, 26]) { Act = Eidolon, StandIn = true },
        new("DUPLICATE", "Time Duplicate", 71, 0, 0, 0.5f, 0, true, [26]) { Act = c => Double(c, 6), StandIn = true },
        new("ECLIPSE", "Eclipse", 42, 4000, 0, 600, 0, true, [7, 26]) { Act = Eclipse, StandIn = true },
        new("SOULSCRY", "Soul Scry", 55, 0, 0, 600, 12000, false, [8, 20, 6]) { Act = SoulScry, StandIn = true },
        new("ACHAIERAI", "Origin of Species: Achaierai", 38, 10000, 50, 660, 0, true, [7, 16, 14]) { Act = Achaierai, StandIn = true, Days = 100 },
        new("VAULT", "Create Living Vault", 58, 20000, 9, 660, 0, true, [2, 14]) { Act = Vault, StandIn = true, Days = 100 },
        new("ISLAND", "Raise Island", 38, 2000, 0, 660, 0, true, [7]) { Act = Island, StandIn = true, Days = 65 },
    ];

    /// <summary>The first of these placeables the game has, set down beside the caster.</summary>
    static GameObject? Set(ForkEpicReadyMade.Cast c, params string[] blueprints)
    {
        if (c.Caster.Area is not { } area
            || blueprints.FirstOrDefault(r => c.W.Resources.ReadGff(r, OpenWinter.Aurora.Resources.ResType.Utp) != null) is not { } resref) return null;
        return ObjectFunctions.Spawn(c.W, 64, resref, area, c.Caster.Position + new Vector3(2f, 0, 0), 0);
    }

    /// <summary>The living vault: a chest of the caster's own, where it was made.</summary>
    static void Vault(ForkEpicReadyMade.Cast c) => Set(c, "plc_chest4", "plc_chest3", "plc_chest1");

    /// <summary>New ground can't be made: a great rock rises where the island would.</summary>
    static void Island(ForkEpicReadyMade.Cast c) => Set(c, "plc_boulder", "x0_boulder", "plc_rock", "plc_stone");

    /// <summary>Readied on a creature: its next spell within a round meets a dispel check of d20+40.</summary>
    static void Counterspell(ForkEpicReadyMade.Cast c)
    {
        if (c.Target is Creature foe && foe != c.Caster) ForkEpicShields.Hold(c.W, foe, ForkEpicShields.Counter, 6f, c.Caster.Id, 40);
    }

    /// <summary>The strongest of a few great beasts of the game within the Challenge Rating.</summary>
    static string Strongest(ForkEpicReadyMade.Cast c, int rating)
    {
        string[] beasts = ["nw_beardire", "nw_elemental001", "nw_golmit001", "nw_golad001", "nw_demon"];
        var found = beasts.Select(r => (ResRef: r, Cr: c.W.Resources.ReadGff(r, OpenWinter.Aurora.Resources.ResType.Utc)?.GetFloat("ChallengeRating")))
            .Where(b => b.Cr != null).OrderBy(b => b.Cr).ToList();
        var fits = found.Where(b => b.Cr <= rating).ToList();
        return fits.Count > 0 ? fits[^1].ResRef : "nw_beardire";
    }

    /// <summary>A creature that follows the caster, for so many seconds (0: for good).</summary>
    static Creature? Minion(ForkEpicReadyMade.Cast c, string resref, float seconds)
    {
        if (c.Caster.Area is not { } area) return null;
        var at = c.At.Position + new Vector3(1.5f, 0, 0);
        if (ObjectFunctions.Spawn(c.W, 1, resref, area, at, 0) is not Creature one) return null;
        one.Tag = ForkEpicReadyMade.MinionTag;
        Society.AssociateService.Add(c.W, c.Caster, one, Society.AssociateService.Henchman);
        if (seconds > 0) c.W.After(seconds, () => { if (!one.IsDestroyed) c.W.Destroy(one); });
        return one;
    }

    /// <summary>A larva takes the caster's place for 20 rounds: the caster is out of reach and helpless while the stand-in
    /// (a balor, which fights for the caster) is there.</summary>
    static void Nightmares(ForkEpicReadyMade.Cast c)
    {
        if (Minion(c, "nw_demon", 120) == null) return;
        ForkEpicShields.Raise(c.W, c.Caster, ForkEpicShields.Safe, 120f, c.Caster.Id);
        var still = c.Of("CUTSCENE_PARALYZE", 20);
        c.Apply(still, c.Caster, c.K.Temporary, 120f);
    }

    /// <summary>A copy of the caster that follows for so many seconds; its things stay with it.</summary>
    static Creature? Double(ForkEpicReadyMade.Cast c, float seconds)
    {
        var at = new Location(c.Caster.Location.Area, c.Caster.Position + new Vector3(1.2f, 0, 0), c.Caster.Location.FacingDegrees);
        if (c.W.Inventory.CopyObject(c.Caster, at, null, ForkEpicReadyMade.MinionTag, false) is not Creature twin) return null;
        ForkEpicShields.Strip(twin);
        Society.AssociateService.Add(c.W, c.Caster, twin, Society.AssociateService.Henchman);
        c.W.After(seconds, () => { if (!twin.IsDestroyed) c.W.Destroy(twin); });
        return twin;
    }

    /// <summary>A copy of 21st level for 8 hours; the caster bears one negative level while it lasts.</summary>
    static void Eidolon(ForkEpicReadyMade.Cast c)
    {
        float seconds = 8 * c.W.Clock.MinutesPerHour * 60f;
        if (Double(c, seconds) is not { } twin) return;
        int over = twin.Classes.Sum(k => k.Level) - 21;
        if (over > 0) c.Apply(c.Of("NEGATIVELEVEL", over, 0), twin, c.K.Permanent);
        c.Apply(c.Of("NEGATIVELEVEL", 1, 0), c.Caster, c.K.Temporary, seconds);
    }

    /// <summary>The sun is darkened over the caster's area for 8 hours.</summary>
    static void Eclipse(ForkEpicReadyMade.Cast c)
    {
        if (c.Caster.Area is not { } area) return;
        var env = OpenWinter.Game.WorldObjects.AreaSettings.Of(c.W, area);
        int sun = env.SunFog, moon = env.MoonFog;
        void Set(int day, int night)
        {
            env.SunFog = day; env.MoonFog = night;
            c.W.Output?.Notify("area-fog", area, new { sun = day, moon = night });
        }
        Set(100, 100);
        c.W.After(8 * c.W.Clock.MinutesPerHour * 60f, () => Set(sun, moon));
    }

    /// <summary>Will negates, and the subject never knows: what it senses is told to the caster once.</summary>
    static void SoulScry(ForkEpicReadyMade.Cast c)
    {
        if (c.Target is not Creature o || o == c.Caster || !c.Living(o) || c.Saves(o, NwRules.SaveWill, 1)) return;
        var near = c.W.AllObjects.OfType<Creature>().Where(x => x != o && x.Area == o.Area && !x.IsDead && Vector3.Distance(x.Position, o.Position) <= 20f)
            .OrderBy(x => Vector3.Distance(x.Position, o.Position)).Take(8).Select(x => x.DisplayName(c.W.Resources.Talk)).ToList();
        c.W.Output?.SendMessage(c.Caster, $"Through {o.DisplayName(c.W.Resources.Talk)}'s senses: {o.Area?.DisplayName(c.W.Resources.Talk)}, {HitPoints.Current(o)} hit points.");
        c.W.Output?.SendMessage(c.Caster, near.Count == 0 ? "No one is near." : "Near: " + string.Join(", ", near));
    }

    /// <summary>A new creature, for good: the cockatrice stands for the achaierai, with its added Hit Dice, armour and spell resistance.</summary>
    static void Achaierai(ForkEpicReadyMade.Cast c)
    {
        if (Minion(c, "nw_cockatrice", 0) is not { } bird) return;
        c.Apply(c.Of("AC_INCREASE", 6, 1, 4103), bird, c.K.Permanent);
        c.Apply(c.Of("SPELL_RESISTANCE_INCREASE", 19), bird, c.K.Permanent);
    }

    public static BookSpell? Get(string? id) => All.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static void Run(World w, Creature caster, BookSpell spell, GameObject? target, Location at) =>
        spell.Act(new ForkEpicReadyMade.Cast(w, caster, target, at));

    /// <summary>On the target (the caster for a personal one) for so many game hours; 0 until it goes off.</summary>
    static void Wait(ForkEpicReadyMade.Cast c, string tag, int hours) =>
        ForkEpicShields.Raise(c.W, c.Target as Creature ?? c.Caster, tag, hours * c.W.Clock.MinutesPerHour * 60f, c.Caster.Id);

    /// <summary>1,000 biting vermin around the caster for 20 rounds. Each round those within 10 feet, the weakest first,
    /// are bitten to death by as many as it takes; a Reflex save keeps it to 10d10 bites.</summary>
    static void Crown(ForkEpicReadyMade.Cast c)
    {
        int vermin = 1000, rounds = 20;
        void Bite()
        {
            if (rounds-- <= 0 || vermin <= 0 || c.Caster.IsDestroyed || c.Caster.IsDead) return;
            foreach (var o in c.W.AllObjects.OfType<Creature>()
                         .Where(o => o != c.Caster && o.Area == c.Caster.Area && !o.IsDead && !o.Plot && c.W.Factions.IsEnemy(c.Caster, o)
                             && Vector3.Distance(o.Position, c.Caster.Position) <= 10 * Feet)
                         .OrderBy(HitPoints.Current).ToList())
            {
                if (vermin <= 0) break;
                int need = HitPoints.Current(o) + 10;
                if (c.Saves(o, NwRules.SaveReflex)) need = Math.Min(need, c.Roll(10, 10));
                int bites = Math.Min(vermin, Math.Max(1, need));
                vermin -= bites;
                c.Damage(o, bites, 2);
            }
            c.W.After(6f, Bite);
        }
        Bite();
    }

    /// <summary>Melee touch; Will at DC +15, else sent to hell: gone from the game (it dies, so a module's death scripts run).</summary>
    static void Damnation(ForkEpicReadyMade.Cast c)
    {
        if (c.Target is not Creature o || o == c.Caster || o.IsPC || o.Plot || c.Resisted(o) || c.Saves(o, NwRules.SaveWill, 1, c.Dc + 15)) return;
        c.Apply(c.Of("DEATH", 0, 1), o, c.K["DURATION_TYPE_INSTANT"]);
    }

    /// <summary>Up to 80 Hit Dice, Fortitude negates: slain, and up again as the caster's ghoul.</summary>
    static void DemiseUnseen(ForkEpicReadyMade.Cast c)
    {
        if (c.Target is not Creature o || o == c.Caster || o.Plot || !c.Living(o) || o.Classes.Sum(k => k.Level) > 80
            || c.Resisted(o) || c.Saves(o, NwRules.SaveFort, 11)) return;
        var place = o.Position;
        c.Apply(c.Of("DEATH", 0, 1), o, c.K["DURATION_TYPE_INSTANT"]);
        if (o.IsDead) c.Raise("nw_ghoul", [place]);
    }

    /// <summary>Ten adult red dragons for 20 rounds.</summary>
    static void DragonStrike(ForkEpicReadyMade.Cast c)
    {
        if (c.Caster.Area is not { } area) return;
        var dragons = new List<Creature>();
        for (int i = 0; i < 10; i++)
        {
            var at = c.At.Position + new Vector3(3f * MathF.Cos(i * MathF.PI / 5), 3f * MathF.Sin(i * MathF.PI / 5), 0);
            if (ObjectFunctions.Spawn(c.W, 1, "x2_s_drgred001", area, at, 0) is not Creature dragon) break;
            dragon.Tag = ForkEpicReadyMade.MinionTag;
            Society.AssociateService.Add(c.W, c.Caster, dragon, Society.AssociateService.Henchman);
            dragons.Add(dragon);
        }
        c.W.After(120f, () =>
        {
            foreach (var dragon in dragons.Where(d => !d.IsDestroyed)) c.W.Destroy(dragon);
        });
    }

    /// <summary>10d6 electricity to each creature in a bolt 300 feet long; Reflex half. The spell's own life is not acted out.</summary>
    static void Lightning(ForkEpicReadyMade.Cast c)
    {
        foreach (var o in ObjectFunctions.ShapeList(c.W, c.Caster, 0, 300 * Feet, c.At, 1, c.Caster.Position)
                     .Select(c.W.Get).OfType<Creature>().Where(o => o != c.Caster && !o.IsDead).ToList())
        {
            if (c.Resisted(o)) continue;
            int damage = SpellDefense(c, c.Roll(10, 6), o, 8);
            if (damage > 0) c.Damage(o, damage, 128);
        }
    }

    static int SpellDefense(ForkEpicReadyMade.Cast c, int damage, GameObject o, int saveType) =>
        Spells.SpellDefense.ReflexAdjustedDamage(c.W, damage, o, c.Dc, saveType, c.Caster);

    /// <summary>Will negates (no spell resistance): the target is the caster's to command for 20 minutes.</summary>
    static void SoulDominion(ForkEpicReadyMade.Cast c)
    {
        if (c.Target is not Creature o || o == c.Caster || o.Plot || !c.Living(o) || c.Saves(o, NwRules.SaveWill, 1)) return;
        c.Apply(c.Of("DOMINATED", 7), o, c.K.Temporary, 20 * 60f);
    }

    /// <summary>A wave of growth: crushing damage in the radius, Reflex half, no spell resistance.</summary>
    static void Overgrow(ForkEpicReadyMade.Cast c, int feet, int dice)
    {
        foreach (var o in c.Burst(feet).Where(o => o != c.Caster && !o.Plot))
        {
            int damage = SpellDefense(c, c.Roll(dice, 6), o, 0);
            if (damage > 0) c.Damage(o, damage, 1);
        }
    }
}
