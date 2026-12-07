using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Functions;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The ready-made epic spells whose effect PRC8 changed, as the book has them (SRD epic spells). Keyed by the label in
/// epicspells.2da; a spell listed here no longer runs its script while the engine's epic spells are on.
/// </summary>
public static class ForkEpicReadyMade
{
    const float Feet = 0.3048f;
    public const string EffectTag = "OW_EPIC_BOOK", MinionTag = "OW_EPIC_BOOK_MINION";

    static readonly Dictionary<string, Action<Cast>> Spells = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HELBALL"] = Hellball, ["RUIN"] = c => c.Ruin(20), ["GR_RUIN"] = c => c.Ruin(35), ["MORI"] = MomentoMori,
        ["ANBLAST"] = c => c.Animus(10, "nw_skeleton", 20), ["ANBLIZZ"] = c => c.Animus(30, "nw_wight", 5), ["MUMDUST"] = MummyDust,
        ["MASSPEN"] = MassFrog, ["EP_M_AR"] = MageArmor, ["EP_SP_R"] = Reflection, ["NAILSKY"] = NailedToTheSky,
        ["PESTIL"] = Pestilence, ["RAINFIR"] = RainOfFire, ["ET_FREE"] = EternalFreedom, ["ENSLAVE"] = Enslave,
        ["EP_RPLS"] = Repulsion, ["DIREWIN"] = DireWinter, ["SP_WORM"] = SpellWorm, ["SUP_DIS"] = SuperbDispelling,
    };

    public static bool Has(string label) => Spells.ContainsKey(label);

    /// <summary>The book's own backlash (d6) of a spell acted out here, where the table's script dealt it before.</summary>
    public static int OwnBacklash(string label) => label.ToUpperInvariant() is "HELBALL" or "SUP_DIS" ? 10 : 0;

    /// <summary>Ready-made spells the game can only act out in part: not to be had while the book is followed.</summary>
    public static bool StandIn(string label) => label.ToUpperInvariant() is "MASSPEN" or "DREAMSC" or "CON_RES";

    /// <summary>Gold the casting uses up (Mummy Dust's specially prepared dust).</summary>
    public static int Material(string label) => label.Equals("MUMDUST", StringComparison.OrdinalIgnoreCase) ? 10_000 : 0;

    /// <summary>The effect of the spell; the caster has already paid and passed the check.</summary>
    public static void Run(World w, Creature caster, string label, GameObject? target, Location at)
    {
        if (Spells.TryGetValue(label, out var spell)) spell(new Cast(w, caster, target, at));
    }

    internal sealed class Cast(World w, Creature caster, GameObject? target, Location at)
    {
        public readonly World W = w;
        public readonly Creature Caster = caster;
        public readonly GameObject? Target = target;
        public readonly Location At = at;
        public readonly EffectConstants K = EffectConstants.Of(w);
        public readonly int Level = caster.Classes.Sum(k => k.Level);
        public readonly int Dc = ForkEpicCasting.BookSaveDc(w, caster);

        public int Roll(int count, int die)
        {
            var dice = W.System<Combat.CombatSystem>().Dice;
            int total = 0;
            for (int i = 0; i < count; i++) total += dice.Roll(die);
            return total;
        }

        public bool Resisted(GameObject o) =>
            o != Caster && SpellDefense.Resist(W, Caster, o, new SpellCastInfo
            {
                SpellId = -1, CasterLevel = Level, SpellLevel = ForkEpicSpells.BookLevel, Target = o.Id, TargetLocation = o.Location,
            }) != SpellDefense.NotResisted;

        public bool Saves(GameObject o, int save, int saveType = 0, int dc = 0) =>
            W.System<Combat.CombatSystem>().SavingThrow(o, save, dc > 0 ? dc : Dc, saveType, Caster) != 0;

        public void Damage(GameObject o, int amount, int type) => HitPoints.Damage(W, o, Caster.Id, amount, type);

        public Effect Of(string type, params int[] ints)
        {
            var e = new Effect
            {
                Type = K["EFFECT_TYPE_" + type], SubType = K.Magical, Creator = Caster.Id, SpellId = -1, CasterLevel = Level, Tag = EffectTag,
            };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }

        public void Apply(Effect e, GameObject o, int duration, float seconds = 0) =>
            W.System<EffectSystem>().Apply(e, duration, o, seconds);

        /// <summary>Living or not, everything with hit points in a sphere around the target spot.</summary>
        public List<Creature> Burst(float feet) =>
            ObjectFunctions.ShapeList(W, Caster, 4, feet * Feet, At, 1, At.Position)
                .Select(W.Get).OfType<Creature>().Where(o => !o.IsDead).ToList();

        public bool Living(Creature c) => CreatureRules.CreatureType(W, c) is not ("Undead" or "Construct");

        /// <summary>Damage to one target: spell resistance, Fortitude half.</summary>
        public void Ruin(int dice)
        {
            if (Target == null || Resisted(Target)) return;
            int damage = Roll(dice, 6);
            Damage(Target, Saves(Target, NwRules.SaveFort) ? damage / 2 : damage, 8);
        }

        /// <summary>Cold on the enemies within 20 feet; living ones it kills rise as the caster's undead.</summary>
        public void Animus(int dice, string undead, int most)
        {
            var fallen = new List<Vector3>();
            foreach (var o in Burst(20).Where(o => o != Caster && W.Factions.IsEnemy(Caster, o)))
            {
                if (Resisted(o)) continue;
                int damage = SpellDefense.ReflexAdjustedDamage(W, Roll(dice, 6), o, Dc, 12, Caster);
                bool lived = Living(o);
                if (damage > 0) Damage(o, damage, 32);
                if (o.IsDead && lived && fallen.Count < most) fallen.Add(o.Position);
            }
            Raise(undead, fallen);
        }

        /// <summary>Undead that follow the caster until destroyed.</summary>
        public void Raise(string resref, IEnumerable<Vector3> places)
        {
            if (Caster.Area is not { } area) return;
            foreach (var place in places)
            {
                if (ObjectFunctions.Spawn(W, 1, resref, area, place, 0) is not Creature minion) return;
                minion.Tag = MinionTag;
                Society.AssociateService.Add(W, Caster, minion, Society.AssociateService.Henchman);
            }
        }

        /// <summary>Does <paramref name="each"/> every round while the creature lives and keeps the effect named.</summary>
        public void EveryRound(Creature o, Effect mark, int rounds, Action each) =>
            W.After(6f, () =>
            {
                if (rounds <= 0 || o.IsDestroyed || o.IsDead || !o.Effects.Contains(mark)) return;
                each();
                EveryRound(o, mark, rounds - 1, each);
            });
    }

    /// <summary>Permanently immune to entangle, hold and paralysis, petrification, sleep, slow, stunning and web; what of
    /// those is on the subject now ends.</summary>
    static void EternalFreedom(Cast c)
    {
        var o = c.Target ?? c.Caster;
        // Will negates, and spell resistance applies, even though the spell does no harm.
        if (o != c.Caster && o is Creature other && c.W.Factions.IsEnemy(c.Caster, other) && (c.Resisted(o) || c.Saves(o, NwRules.SaveWill))) return;
        var effects = c.W.System<EffectSystem>();
        string[] ended = ["PARALYZE", "ENTANGLE", "SLOW", "MOVEMENT_SPEED_DECREASE", "PETRIFY", "SLEEP", "STUNNED"];
        var types = ended.Select(t => c.K["EFFECT_TYPE_" + t]).ToList();
        foreach (var e in o.Effects.Where(e => types.Contains(e.Type)).ToList()) effects.Remove(o, e);
        foreach (string immunity in new[] { "PARALYSIS", "ENTANGLE", "SLOW", "MOVEMENT_SPEED_DECREASE", "SLEEP", "STUN" })
        {
            var e = c.Of("IMMUNITY", c.K["IMMUNITY_TYPE_" + immunity]);
            e.SubType = c.K.Supernatural;
            c.Apply(e, o, c.K.Permanent);
        }
    }

    /// <summary>A permanent thrall of any living creature: spell resistance and Will negate. Each casting takes another.</summary>
    static void Enslave(Cast c)
    {
        if (c.Target is not Creature o || o == c.Caster || o.IsPC || o.Plot || !c.Living(o) || c.Resisted(o) || c.Saves(o, NwRules.SaveWill, 1)) return;
        var e = c.Of("DOMINATED", 7);
        e.SubType = c.K.Supernatural;
        c.Apply(e, o, c.K.Permanent);
    }

    static void Hellball(Cast c)
    {
        // 10d6 each of acid, fire, electricity and sonic to every creature in a 40-foot spread; one Reflex save halves all.
        foreach (var o in c.Burst(40))
        {
            if (c.Resisted(o)) continue;
            bool half = c.Saves(o, NwRules.SaveReflex);
            foreach (int type in new[] { 16, 256, 128, 2048 })
                if (!o.IsDead) c.Damage(o, c.Roll(10, 6) / (half ? 2 : 1), type);
        }
    }

    static void MomentoMori(Cast c)
    {
        if (c.Target is not Creature o || !c.Living(o) || c.Resisted(o)) return;
        // Fortitude DC 30 + the ability modifier; a creature of more than 160 Hit Dice is not slain.
        if (o.Classes.Sum(k => k.Level) <= 160 && !c.Saves(o, NwRules.SaveFort, 11, c.Dc + 10))
            c.Apply(c.Of("DEATH", 0, 1), o, c.K["DURATION_TYPE_INSTANT"]);
        else c.Damage(o, c.Roll(3, 6) + 20, 8);
    }

    static void MummyDust(Cast c) =>
        c.Raise("x2_s_mummywarr", [c.At.Position, c.At.Position + new Vector3(1.5f, 0, 0)]);

    /// <summary>The book turns them into frogs for good; the game's shape is PRC8's penguin.</summary>
    static void MassFrog(Cast c)
    {
        foreach (var o in c.Burst(40).Where(o => o != c.Caster && !o.Plot && c.W.Factions.IsEnemy(c.Caster, o)))
            if (!c.Resisted(o) && !c.Saves(o, NwRules.SaveFort))
                c.Apply(c.Of("POLYMORPH", 26), o, c.K.Permanent);
    }

    static float Hours(World w, int hours) => hours * w.Clock.MinutesPerHour * 60f;

    static void MageArmor(Cast c)
    {
        var o = c.Target ?? c.Caster;
        // +20 armour bonus for 24 hours.
        c.Apply(c.Of("AC_INCREASE", 20, 2, 4103), o, c.K.Temporary, Hours(c.W, 24));
    }

    /// <summary>Permanent. Spells of up to 9th level are taken in: the game has no effect that sends them back.</summary>
    // A permanent ward against one kind of creature. Cast on a foe, the caster is warded against its kind; cast on
    // oneself or a friend, that one is warded against the kind of the nearest foe.
    static void Repulsion(Cast c)
    {
        var aimed = c.Target as Creature ?? c.Caster;
        bool foe = aimed != c.Caster && c.W.Factions.IsEnemy(c.Caster, aimed);
        var warded = foe ? c.Caster : aimed;
        var kind = foe ? aimed : c.W.AllObjects.OfType<Creature>()
            .Where(o => o != warded && o.Area == warded.Area && !o.IsDead && c.W.Factions.IsEnemy(warded, o))
            .OrderBy(o => System.Numerics.Vector3.Distance(o.Position, warded.Position)).FirstOrDefault();
        if (kind == null) { c.W.Output?.SendMessage(c.Caster, "There is no creature whose kind to ward against."); return; }
        string type = CreatureRules.CreatureType(c.W, kind);
        ForkEpicShields.Hold(c.W, warded, ForkEpicShields.Hedge, 0, c.Caster.Id, c.Caster.Classes.Sum(k => k.Level), type);
        c.W.Output?.SendMessage(c.Caster, $"Warded against: {type}.");
    }

    // Spells of up to 9th level aimed at the subject go back on their caster, for good.
    static void Reflection(Cast c) => ForkEpicShields.Hold(c.W, c.Target as Creature ?? c.Caster, ForkEpicShields.ReflectAlways, 0, c.Caster.Id, 9);

    /// <summary>Into orbit: unable to act, 2d6 cold, 2d6 fire and 1d4 of vacuum every round until dead or dispelled.</summary>
    static void NailedToTheSky(Cast c)
    {
        if (c.Target is not Creature o || o.Plot || c.Resisted(o) || c.Saves(o, NwRules.SaveWill)) return;
        var held = c.Of("CUTSCENE_PARALYZE", 20);
        c.Apply(held, o, c.K.Permanent);
        c.EveryRound(o, held, 1000, () =>
        {
            c.Damage(o, c.Roll(2, 6), 32);
            if (!o.IsDead) c.Damage(o, c.Roll(2, 6), 256);
            if (!o.IsDead) c.Damage(o, c.Roll(1, 4), 8);
        });
    }

    /// <summary>The creature or object aimed at gives off cold 1,000 feet around for 20 hours: 2d6 a round, no save.</summary>
    static void DireWinter(Cast c)
    {
        var heart = c.Target ?? c.Caster;
        int rounds = (int)(Hours(c.W, 20) / 6f);
        void Blow()
        {
            if (rounds-- <= 0 || heart.IsDestroyed || heart.Area == null) return;
            foreach (var o in c.W.AllObjects.OfType<Creature>().Where(o => o.Area == heart.Area && !o.IsDead && !o.Plot
                         && Vector3.Distance(o.Position, heart.Position) <= 1000 * Feet).ToList())
                c.Damage(o, c.Roll(2, 6), 32);
            c.W.After(6f, Blow);
        }
        c.W.After(6f, Blow);
    }

    /// <summary>Will negates: for 20 hours the subject gives up its highest spell or slot every round.</summary>
    static void SpellWorm(Cast c)
    {
        if (c.Target is not Creature o || o == c.Caster || o.Plot || !c.Living(o) || c.Resisted(o) || c.Saves(o, NwRules.SaveWill, 1)) return;
        var mark = c.Of("VISUALEFFECT");
        c.Apply(mark, o, c.K.Temporary, Hours(c.W, 20));
        c.EveryRound(o, mark, (int)(Hours(c.W, 20) / 6f), () =>
        {
            if (!Gnaw(c.W, o)) c.W.System<EffectSystem>().Remove(o, mark);      // nothing left: the spell is complete
        });
    }

    static bool Gnaw(World w, Creature o)
    {
        CreatureRules.EnsureInit(w, o);
        for (int level = 9; level >= 1; level--)
        {
            foreach (var cc in o.Classes)
                foreach (var held in cc.Memorized[level])
                    if (held.Spell >= 0 && held.Ready) { CreatureRules.SpendSpell(w, o, held.Spell); return true; }
            if (ForkRaceWords.SpendSlot(w, o, level)) return true;
        }
        return false;
    }

    /// <summary>One creature or object: every spell on it meets a dispel check with the caster level, +40 at most.</summary>
    static void SuperbDispelling(Cast c)
    {
        if (c.Target is { } o) c.Apply(c.Of("DISPELMAGICALL", Math.Min(40, c.Level)), o, c.K["DURATION_TYPE_INSTANT"]);
    }

    /// <summary>Slimy doom on every living thing within 1,000 feet of the caster; Fortitude negates.</summary>
    static void Pestilence(Cast c)
    {
        foreach (var o in c.W.AllObjects.OfType<Creature>().Where(o => o != c.Caster && o.Area == c.Caster.Area && !o.IsDead
                     && !o.Plot && Vector3.Distance(o.Position, c.Caster.Position) <= 1000 * Feet && c.Living(o)).ToList())
        {
            if (c.Resisted(o) || c.Saves(o, NwRules.SaveFort)) continue;
            var disease = c.Of("DISEASE", 9);
            disease.SubType = c.K.Supernatural;
            c.Apply(disease, o, c.K.Permanent);
        }
    }

    /// <summary>20 hours of burning rain over the whole area (the book's two miles): 1 fire damage a round to everyone,
    /// the caster too; a Reflex save each round keeps it off.</summary>
    static void RainOfFire(Cast c)
    {
        var area = c.Caster.Area;
        int rounds = (int)(Hours(c.W, 20) / 6f);
        void Fall()
        {
            if (rounds-- <= 0 || area == null) return;
            foreach (var o in c.W.AllObjects.OfType<Creature>().Where(o => o.Area == area && !o.IsDead && !o.Plot).ToList())
                if (!c.Resisted(o) && !c.Saves(o, NwRules.SaveReflex, 7)) c.Damage(o, 1, 256);
            c.W.After(6f, Fall);
        }
        c.W.After(6f, Fall);
    }
}
