using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting.Functions;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The book's ready-made epic spells the game's tables lack (SRD epic spells). They are developed and cast like the
/// caster's own (<see cref="ForkEpicDesign.Design.Book"/>), at the book's DC and cost. Only those the engine can act out
/// are here: not the living vault, eclipse, eidolon, epic counterspell, lord of nightmares, the achaierai, raise
/// island, soul scry, summon behemoth or time duplicate.
/// </summary>
public static class ForkEpicBookSpells
{
    const float Feet = 0.3048f;

    /// <summary>Feet is the range (0 touch); Backlash counts d6; Seconds is the casting time.</summary>
    public sealed record BookSpell(string Id, string Name, int Dc, int Xp, int Backlash, float Seconds, int Feet, bool Personal, int[] Seeds)
    {
        internal Action<ForkEpicReadyMade.Cast> Act { get; init; } = _ => { };
    }

    // seeds: 1 animate dead, 5 compel, 7 conjure, 8 contact, 9 delude, 10 destroy, 12 energy, 13 foresee, 14 fortify,
    // 16 life, 20 reveal, 22 slay, 23 summon, 26 transport
    public static readonly IReadOnlyList<BookSpell> All =
    [
        new("CROWN", "Crown of Vermin", 56, 0, 0, 60, 0, true, [23, 14]) { Act = Crown },
        new("DAMNATION", "Damnation", 97, 2000, 0, 3, 0, false, [13, 26, 5]) { Act = Damnation },
        new("DEMISE", "Demise Unseen", 80, 0, 0, 3, 300, false, [22, 1, 9]) { Act = DemiseUnseen },
        new("DRAGONSTRIKE", "Dragon Strike", 50, 2000, 0, 3, 75, false, [23]) { Act = DragonStrike },
        new("LETGO", "Let Go of Me", 43, 0, 10, 0.5f, 0, false, [10]) { Act = c => c.Ruin(20) },
        new("LIGHTNING", "Living Lightning", 140, 0, 0, 3, 300, false, [16, 12]) { Act = Lightning },
        new("SOULDOMINION", "Soul Dominion", 72, 0, 0, 600, 12000, false, [8, 20, 5]) { Act = SoulDominion },
        new("VENGEFUL", "Vengeful Gaze of God", 419, 0, 200, 3, 12000, false, [10]) { Act = c => c.Ruin(305) },
        new("VERDIGRIS", "Verdigris", 58, 0, 0, 60, 300, false, [7]) { Act = c => Overgrow(c, 100, 10) },
        new("TSUNAMI", "Verdigris Tsunami", 170, 10000, 0, 600, 1500, false, [7]) { Act = c => Overgrow(c, 1000, 40) },
        // the three that wait on a blow (ForkEpicShields)
        new("SAFETIME", "Safe Time", 64, 0, 0, 60, 0, false, [26]) { Act = c => Wait(c, ForkEpicShields.SafeTime, 0) },
        new("PERIPETY", "Peripety", 27, 0, 0, 60, 0, true, [19]) { Act = c => Wait(c, ForkEpicShields.Peripety, 12) },
        new("KINETIC", "Kinetic Control", 100, 0, 0, 60, 0, true, [27, 19]) { Act = c => Wait(c, ForkEpicShields.Kinetic, 12) },
    ];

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
