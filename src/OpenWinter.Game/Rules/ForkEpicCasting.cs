using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Functions;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using static OpenWinter.Game.Rules.ForkEpicDesign;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Casting a spell of the caster's own (<see cref="ForkEpicDesign"/>): the book's casting time (a minute, an action for
/// the afflict seed, changed by factors), a Concentration check for every hit taken meanwhile (spell level 10), then the
/// XP burnt, the backlash, the slot and the Spellcraft check, and the seeds' effects.
/// </summary>
public static class ForkEpicCasting
{
    public enum Error { None, Off, NotCaster, NoDesign, NoSlot, Experience, Target, Range, Busy, StandIn, Helpers, Material }

    public static string Text(Error e) => e switch
    {
        Error.Off => "The engine's epic spell development is switched off.",
        Error.NotCaster => "You need Epic Spellcasting to develop epic spells.",
        Error.NoDesign => "You have no such spell.",
        Error.NoSlot => "You have no epic spell slot left.",
        Error.Experience => "Casting it would cost you a level.",
        Error.Target => "That is no target for this spell.",
        Error.Range => "The target is too far away.",
        Error.Busy => "You are already casting.",
        Error.Helpers => "The ritual needs more casters close by, each with an unused slot to give.",
        Error.Material => "You can't pay for the material component.",
        Error.StandIn => "The game can only act that spell out in part, and the rules page has that switched off.",
        _ => "",
    };

    const float Feet = 0.3048f;
    const int SkillConcentration = 1, SkillSpellcraft = 16, BurnStep = 100;

    /// <summary>Casting time in seconds. The first seed is the base seed and decides it.</summary>
    public static float CastingSeconds(Design d)
    {
        if (ForkEpicBookSpells.Get(d.Book) is { } book) return book.Seconds;
        var f = d.Factors ?? new Factors();
        if (f.Quickened) return 0.5f;
        if (f.OneAction) return 3f;
        int rounds = d.Parts[0].Seed == Afflict ? 1 : 10;
        return 6f * Math.Max(1, rounds - f.FasterRounds + 10 * f.SlowerMinutes);
    }

    /// <summary>The seed's reach in feet; 0 is touch.</summary>
    static int Reach(int seed) => seed switch
    {
        Destroy or Transport => 12000, Afflict or Energy or Dispel or Slay or Animate or Transform => 300,
        Banish or Compel or Summon or Foresee => 75, _ => 0,
    };

    public static float Range(Design d) =>
        Math.Max(3f, (ForkEpicBookSpells.Get(d.Book)?.Feet ?? Reach(d.Parts[0].Seed) * (1 + (d.Factors?.Range ?? 0))) * Feet);

    /// <summary>Cast on the caster alone, so no target is asked for.</summary>
    static bool Personal(Design d) => d.Factors?.Personal == true || ForkEpicBookSpells.Get(d.Book)?.Personal == true;

    static int Burnt(Design d) => ForkEpicBookSpells.Get(d.Book)?.Xp ?? (d.Factors?.BurnXp ?? 0) * BurnStep;

    public const int MaterialGold = 10_000;

    /// <summary>The slot levels the casting asks of other casters.</summary>
    static int[] Helpers(World w, Design d) =>
        ForkEpicBookSpells.Get(d.Book) is { } book ? ForkEpicRitual.Strict(w) ? ForkEpicRitual.Book(book.Id) : [] : d.Factors?.Helpers ?? [];

    public static Error Check(World w, Creature c, int slot, GameObject? target)
    {
        if (!ForkEpicSpells.Enabled(w)) return Error.Off;
        if (!ForkEpicSpells.Caster(w, c) || c.IsDead) return Error.NotCaster;
        if (Get(c, slot) is not { } d || Dc(d, c.Classes.Sum(k => k.Level)) < 0) return Error.NoDesign;
        if (Compromise(d) && !w.Pnp(PnpRule.EpicCompromise)) return Error.StandIn;
        if (ClassResources.EpicSlotsLeft(w, c) < 1) return Error.NoSlot;
        int burn = Burnt(d);
        if (burn > 0 && c.Experience - burn < ItemCrafting.XpFloor(w, c)) return Error.Experience;
        if (c.Actions.Any(a => a is EpicCastAction)) return Error.Busy;
        if (d.Factors?.Material == true && c.Gold < MaterialGold) return Error.Material;
        if (ForkEpicRitual.Gather(w, c, Helpers(w, d)) == null) return Error.Helpers;
        if (Personal(d)) return Error.None;
        if (target == null || target.Area != c.Area) return Error.Target;
        // The life seed wants a dead creature; the animate dead seed takes either.
        if (target is Creature t && !d.Parts.Any(p => p.Seed == AnimateDead) && t.IsDead != d.Parts.Any(p => p.Seed == Life)) return Error.Target;
        return target != c && Vector3.Distance(c.Position, target.Position) > Range(d) ? Error.Range : Error.None;
    }

    /// <summary>Starts the casting (queued as the creature's action).</summary>
    public static Error Cast(World w, Creature c, int slot, GameObject? target)
    {
        if (Get(c, slot) is { } own && Personal(own)) target = c;
        var error = Check(w, c, slot, target);
        if (error != Error.None) return error;
        c.Actions.Add(new EpicCastAction(slot, target!.Id));
        return Error.None;
    }

    public sealed class EpicCastAction(int slot, uint target) : GameAction
    {
        float _left = -1;
        Vector3 _at;
        bool _broken;

        public override ActionStatus Step(World world, GameObject owner, float dt)
        {
            if (owner is not Creature c || c.IsDead || _broken || Get(c, slot) is not { } d) return ActionStatus.Failed;
            if (_left < 0) { _left = CastingSeconds(d); _at = c.Position; world.Output?.SendMessage(c, $"Casting {d.Name}..."); }
            if (Vector3.Distance(_at, c.Position) > 1f) return ActionStatus.Failed;
            // Words can't be spoken in silence, unless the spell was made without them.
            if (ForkEpicBookSpells.Get(d.Book) == null && d.Factors?.NoVerbal != true
                && c.Effects.Any(e => e.Type == EffectConstants.Of(world)["EFFECT_TYPE_SILENCE"])) return ActionStatus.Failed;
            if ((_left -= dt) > 0) return ActionStatus.InProgress;
            var aim = world.Get(target);
            if (aim == null || aim.Area != c.Area) return ActionStatus.Failed;
            Resolve(world, c, d, aim);
            return ActionStatus.Done;
        }

        public void TookDamage(World w, Creature c, int damage)
        {
            if (_broken || _left < 0 || damage <= 0) return;
            int roll = w.System<Combat.CombatSystem>().Dice.Roll(20) + CreatureRules.SkillRank(w, c, SkillConcentration);
            if (roll >= 10 + damage + ForkEpicSpells.BookLevel) return;
            _broken = true;
            w.Output?.SendMessage(c, "Your concentration is broken.");
        }
    }

    /// <summary>The casting is done: pay what casting costs, check Spellcraft, and act out the seeds.</summary>
    public static bool Resolve(World w, Creature c, Design d, GameObject aim)
    {
        var f = d.Factors ?? new Factors();
        int left = ClassResources.EpicSlotsLeft(w, c);
        if (left < 1) return false;
        if (ForkEpicRitual.Gather(w, c, Helpers(w, d)) is not { } seated) return false;
        if (f.Material && !w.Inventory.ChangeGold(c, -MaterialGold)) return false;
        ForkEpicRitual.Spend(w, seated);
        c.Locals.Ints[ClassResources.EpicSlotsLocal] = left - 1;
        var book = ForkEpicBookSpells.Get(d.Book);
        if (Burnt(d) > 0) CreatureRules.SetXP(w, c, c.Experience - Burnt(d));
        var dice = w.System<Combat.CombatSystem>().Dice;
        int dc = Dc(d, c.Classes.Sum(k => k.Level));
        int bonus = Math.Max(0, CreatureRules.SkillRank(w, c, SkillSpellcraft));
        int roll = !w.System<SkillSystem>().InCombat(c) && bonus + 10 >= dc ? 10 : dice.Roll(20);
        // Backlash cannot be avoided or resisted.
        int backlash = book?.Backlash ?? f.Backlash;
        if (backlash > 0) HitPoints.Damage(w, c, c.Id, Enumerable.Range(0, backlash).Sum(_ => dice.Roll(6)), 8);
        if (c.IsDead) return false;
        // Days of casting pass where one player plays.
        int days = book?.Days ?? f.Days;
        if (days > 0 && w.AllObjects.OfType<Creature>().Count(p => p is { IsPC: true, HasPlayer: true }) <= 1) w.Clock.AddHours(24 * days);
        if (bonus + roll < dc)
        {
            w.Output?.SendMessage(c, $"The epic spell fizzles: Spellcraft {bonus + roll} against {dc}.");
            return false;
        }
        w.Output?.SendMessage(c, $"The epic spell holds: Spellcraft {bonus + roll} against {dc}.");
        if (book != null) ForkEpicBookSpells.Run(w, c, book, aim, aim.Location);
        else if (f.Contingent) ForkEpicShields.Await(w, c, d);
        else new Casting(w, c, d, aim).Run();
        return true;
    }

    /// <summary>A contingent spell goes off: on the creature that hurt the caster, or the caster when the spell is personal.</summary>
    public static void Loose(World w, Creature c, Design d, GameObject aim) => new Casting(w, c, d, Personal(d) ? c : aim).Run();

    /// <summary>The book's save DC of an epic spell: 20 + the modifier of the casting ability.</summary>
    public static int BookSaveDc(World w, Creature c)
    {
        var classes = w.Resources.TwoDA("classes");
        var casting = c.Classes.Where(k => k.Level > 0 && classes.GetInt(k.Class, "SpellCaster", 0) != 0).MaxBy(k => k.Level);
        int mod = casting != null ? CreatureRules.AbilityModifier(w, c, PrcCastingAbility.DC(w, c, casting.Class))
            : Math.Max(CreatureRules.AbilityModifier(w, c, 3), Math.Max(CreatureRules.AbilityModifier(w, c, 4), CreatureRules.AbilityModifier(w, c, 5)));
        return 20 + mod;
    }

    sealed class Casting
    {
        readonly World _w;
        readonly Creature _c;
        readonly Design _d;
        readonly Factors _f;
        readonly GameObject _aim;
        readonly EffectConstants _k;
        readonly SpellCastInfo _info;
        readonly int _saveDc, _level;

        public Casting(World w, Creature c, Design d, GameObject aim)
        {
            _w = w; _c = c; _d = d; _aim = aim; _f = d.Factors ?? new Factors();
            _k = EffectConstants.Of(w);
            _saveDc = BookSaveDc(w, c) + _f.SaveDc;
            _level = c.Classes.Sum(k => k.Level);
            _info = new SpellCastInfo
            {
                SpellId = -1, CasterLevel = _level + _f.SpellResistance, SpellLevel = ForkEpicSpells.BookLevel,
                Target = aim.Id, TargetLocation = aim.Location,
            };
        }

        readonly HashSet<Part> _done = [];
        int _banish = -1;

        public void Run()
        {
            foreach (var aimed in Targets())
            {
                // An epic spell counts as 10th level for the reflect seed.
                var target = aimed != _c && aimed is Creature t && ForkEpicShields.TurnsSpell(_w, t, ForkEpicSpells.BookLevel) ? _c : aimed;
                foreach (var part in _d.Parts)
                    if (!target.IsDestroyed) Apply(part, target);
            }
        }

        IEnumerable<GameObject> Targets()
        {
            if (_f.Personal) return [_c];
            bool bolt = _d.Parts[0].Seed == Energy && _f.Area == "";            // the energy seed's own area
            if (_f.Area == "" && !bolt)
            {
                var more = _w.AllObjects.OfType<Creature>()
                    .Where(o => o != _aim && o != _c && o.Area == _aim.Area && !o.IsDead && Vector3.Distance(o.Position, _aim.Position) <= 300 * Feet
                        && _w.Factions.IsEnemy(_c, o) == (_aim is Creature a && _w.Factions.IsEnemy(_c, a)))
                    .OrderBy(o => Vector3.Distance(o.Position, _aim.Position)).Take(_f.ExtraTargets);
                return [_aim, .. more];
            }
            var (shape, feet) = (bolt ? "bolt" : _f.Area) switch { "bolt" => (0, 300), "cone" => (3, 40), "cylinder" => (4, 10), _ => (4, 20) };
            return ObjectFunctions.ShapeList(_w, _c, shape, feet * Feet * (1 + _f.AreaSize), _aim.Location, 1, _c.Position)
                .Select(_w.Get).OfType<Creature>().Where(o => o != _c && !o.IsDead).ToList<GameObject>();
        }

        int Roll(int count, int die)
        {
            var dice = _w.System<Combat.CombatSystem>().Dice;
            int total = 0;
            for (int i = 0; i < count; i++) total += dice.Roll(die);
            return total;
        }

        /// <summary>d6 moved by the damage die factors (d4 .. d12, then d20).</summary>
        int Die() => _f.DieDown > 0 ? 4 : _f.DieUp switch { 0 => 6, 1 => 8, 2 => 10, _ => 12 };

        bool Saves(GameObject target, int save, int saveType = 0) =>
            _w.System<Combat.CombatSystem>().SavingThrow(target, save, _saveDc, saveType, _c) != 0;

        bool Resisted(GameObject target) => target != _c && SpellDefense.Resist(_w, _c, target, _info) != SpellDefense.NotResisted;

        void Damage(GameObject target, int amount, int type) => HitPoints.Damage(_w, target, _c.Id, amount, type);

        /// <summary>The finished spell lasts as long as its shortest lasting seed, doubled by each duration factor.</summary>
        float Seconds()
        {
            float shortest = _d.Parts.Where(p => !Instant(p.Seed)).Select(p => p.Seed switch
            {
                Afflict or Reveal => 20 * 60f, Conceal => 200 * 60f, Fortify or Compel => 20 * 3600f, Reflect => 12 * 3600f,
                Animate or Summon => 120f,                                       // 20 rounds
                _ => 24 * 3600f,
            }).DefaultIfEmpty(0).Min();
            return shortest * (1 + _f.Duration);
        }

        void Put(GameObject target, string type, params int[] ints) => Put(target, null, type, ints);

        void Put(GameObject target, string? condition, string type, params int[] ints)
        {
            var e = new Effect { Type = _k["EFFECT_TYPE_" + type], SubType = _k.Magical, Creator = _c.Id, SpellId = -1, CasterLevel = _level };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            if (condition != null) e.Strings[0] = condition;
            e.Tag = _f.Dismissible ? DismissTag : EffectTag;
            float seconds = Seconds();
            _w.System<EffectSystem>().Apply(e, _f.Permanent ? _k.Permanent : _k.Temporary, target, seconds);
        }

        void Once(GameObject target, string type, params int[] ints)
        {
            var e = new Effect { Type = _k["EFFECT_TYPE_" + type], SubType = _k.Magical, Creator = _c.Id, SpellId = -1, CasterLevel = _level };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            _w.System<EffectSystem>().Apply(e, _k["DURATION_TYPE_INSTANT"], target, 0);
        }

        static int AbilityOf(string s) => Array.IndexOf(["str", "dex", "con", "int", "wis", "cha"], s);

        static (int Damage, int Save) EnergyOf(string s) => s switch
        {
            "acid" => (16, 6), "cold" => (32, 12), "electrical" => (128, 8), "fire" => (256, 7), _ => (2048, 5),
        };

        void Apply(Part p, GameObject target)
        {
            int n = p.Extra;
            var creature = target as Creature;
            switch (p.Seed)
            {
                case Destroy:
                {
                    if (Resisted(target)) return;
                    int damage = Roll(20 + n, Die());
                    Damage(target, Saves(target, NwRules.SaveFort) ? damage / 2 : damage, 8);
                    return;
                }
                case Energy:
                {
                    if (Resisted(target)) return;
                    var (type, save) = EnergyOf(p.Choice);
                    int damage = SpellDefense.ReflexAdjustedDamage(_w, Roll(10 + n, Die()), target, _saveDc, save, _c);
                    if (damage > 0) Damage(target, damage, type);
                    return;
                }
                case Slay:
                {
                    if (creature == null || Resisted(target)) return;
                    if (p.Choice == "levels")
                    {
                        int levels = Roll(2 + n, 4);
                        Put(creature, "NEGATIVELEVEL", Saves(creature, NwRules.SaveFort, 11) ? levels / 2 : levels, 0);
                    }
                    else if (creature.Classes.Sum(k => k.Level) <= 80 * (1 + n) && !Saves(creature, NwRules.SaveFort, 11))
                        Once(creature, "DEATH", 0, 1);
                    else Damage(creature, Roll(3, 6) + 20, 8);
                    return;
                }
                case Armor:
                    if (p.Choice is "deflection" or "dodge") Put(target, "AC_INCREASE", 1 + n, p.Choice == "dodge" ? 0 : 4, 4103);
                    else Put(target, "AC_INCREASE", 4 + n, p.Choice == "natural" ? 1 : 2, 4103);
                    return;
                case Fortify: Fortified(p, target); return;
                case Afflict:
                {
                    if (creature == null || Resisted(creature) || Saves(creature, NwRules.SaveWill, 4)) return;
                    if (IsAbility(p.Choice)) Put(creature, "ABILITY_DECREASE", AbilityOf(p.Choice), 1 + n);
                    else if (p.Choice == "sr") Put(creature, "SPELL_RESISTANCE_DECREASE", 1 + n);
                    else
                    {
                        // -2 to attacks, checks and saves; the extra steps go to the one chosen.
                        Put(creature, "ATTACK_DECREASE", 2 + (p.Choice is "" or "attack" ? n : 0), 0);
                        Put(creature, "SAVING_THROW_DECREASE", 0, 2 + (p.Choice == "save" ? n : 0), 0);
                        Put(creature, "SKILL_DECREASE", 255, 2 + (p.Choice == "skill" ? n : 0));
                    }
                    return;
                }
                case Heal: Healed(p, creature); return;
                case Life:
                {
                    if (creature is not { IsDead: true }) return;
                    Once(creature, "RESURRECTION");
                    Once(creature, "HEAL", 100_000);
                    // The subject loses one level.
                    int level = creature.Classes.Sum(k => k.Level);
                    if (creature.IsPC && level > 1)
                        CreatureRules.SetXP(_w, creature, (CreatureRules.XPForLevel(_w, level - 1) + CreatureRules.XPForLevel(_w, level)) / 2);
                    return;
                }
                case Ward: Warded(p, target); return;
                case Conjure:
                    if (_done.Add(p)) Create(Conjured[p.Choice]);
                    return;
                case Contact:
                    if (creature != null && creature != _c)
                    {
                        _w.Output?.SendMessage(_c, $"Your mind touches {creature.DisplayName(_w.Resources.Talk)}.");
                        _w.Output?.SendMessage(creature, $"{_c.DisplayName(_w.Resources.Talk)} speaks within your mind.");
                    }
                    return;
                case Delude: if (_done.Add(p)) Figments(1 + n); return;
                case Dispel: Once(target, "DISPELMAGICALL", 10 + n); return;
                case Conceal:
                    if (p.Has("displacement")) Put(target, "CONCEALMENT", 50, 0);
                    else Put(target, "INVISIBILITY", p.Has("lasting") ? 4 : 1);
                    return;
                case AnimateDead: if (_done.Add(p)) Raise(p); return;
                // Animated matter: the game's animated suit of armour stands for the object.
                case Animate: if (_done.Add(p)) Call("nw_helmhorr"); return;
                case Summon: if (_done.Add(p)) Call(Outsider(2 + n)); return;
                case Banish: Banished(p, creature); return;
                case Compel:
                {
                    if (creature == null || creature == _c || !Living(creature) || Resisted(creature) || Saves(creature, NwRules.SaveWill, 1)) return;
                    Put(creature, p.Choice == "dominate" ? "DOMINATED" : "CHARMED", p.Choice == "dominate" ? 7 : 1);
                    return;
                }
                case Foresee: if (creature != null) Foretell(creature, 1 + n); return;
                case Reflect:
                {
                    // One spell of up to the level goes back on its caster; or the next five (+1 a step) melee or ranged blows.
                    string tag = p.Choice == "melee" ? ForkEpicShields.ReflectMelee : p.Choice == "ranged" ? ForkEpicShields.ReflectRanged : ForkEpicShields.ReflectSpell;
                    ForkEpicShields.Hold(_w, _c, tag, _f.Permanent ? 0 : Seconds(), _c.Id, tag == ForkEpicShields.ReflectSpell ? 1 + n : ForkEpicShields.Reflections + n, dismissible: _f.Dismissible);
                    return;
                }
                case Reveal: Put(_c, "TRUESEEING"); return;
                case Transform:
                {
                    if (creature == null || creature == _c || creature.Plot || Resisted(creature) || Saves(creature, NwRules.SaveFort)) return;
                    var e = Of("POLYMORPH", Form(p.Choice));
                    e.Tag = _f.Dismissible ? DismissTag : EffectTag;
                    _w.System<EffectSystem>().Apply(e, _k.Permanent, creature, 0);
                    return;
                }
                case Transport: if (_done.Add(p)) Travel(p); return;
            }
        }

        void Warded(Part p, GameObject target)
        {
            // Magic: spells up to the level can't touch the creature. Creature: its kind can't strike the warded one in melee.
            if (p.Choice == "magic") { Put(target, "SPELLLEVELABSORPTION", 1 + p.Extra, 0, 0); return; }
            float seconds = _f.Permanent ? 0 : Seconds();
            if (p.Choice == "creature")
            {
                if (target is Creature kind) ForkEpicShields.Hold(_w, _c, ForkEpicShields.Hedge, seconds, _c.Id, 0, CreatureRules.CreatureType(_w, kind), _f.Dismissible);
                return;
            }
            if (target is not Creature on) return;
            // A weapon's own damage (4096) counts with the physical kinds.
            int[] types = IsEnergy(p.Choice) ? [EnergyOf(p.Choice).Damage] : p.Has("all") ? [1, 2, 4, 4096] : [2, 4, 4096];
            ForkEpicShields.RaiseWard(_w, on, seconds, _c.Id, 5 + p.Extra, _f.Dismissible, types);
        }

        /// <summary>An object of the conjure seed, in the caster's pack for as long as the spell lasts.</summary>
        void Create(string resref)
        {
            if (_w.Inventory.CreateOn(resref, _c, 1, "") is not { } item) return;
            item.Droppable = false;
            if (_f.Dismissible) item.Locals.Ints[DismissTag] = unchecked((int)_c.Id);
            if (!_f.Permanent) _w.After(Seconds(), () => { if (!item.IsDestroyed) _w.Destroy(item); });
        }

        /// <summary>Figments of the creature aimed at (or of the caster): they only stand there, and vanish when struck.</summary>
        void Figments(int count)
        {
            var like = _aim as Creature ?? _c;
            for (int i = 0; i < count; i++)
            {
                var at = new Location(_aim.Location.Area, _aim.Position + new Vector3(1.2f * (i + 1), 0, 0), _aim.Location.FacingDegrees);
                if (_w.Inventory.CopyObject(like, at, null, ForkEpicShields.Figment, false) is not Creature image) return;
                ForkEpicShields.Unreal(_w, image);
                if (_f.Dismissible) image.Locals.Ints[DismissTag] = unchecked((int)_c.Id);
                if (!_f.Permanent) _w.After(Seconds(), () => { if (!image.IsDestroyed) _w.Destroy(image); });
            }
        }

        bool Living(Creature c) => CreatureRules.CreatureType(_w, c) is not ("Undead" or "Construct");

        /// <summary>Undead of the chosen kind under the caster's command: as many as the Hit Dice buy (four at most), taking
        /// the place of those this seed raised before.</summary>
        void Raise(Part p)
        {
            if (_c.Area is not { } area) return;
            var minions = Society.AssociateService.AllAssociates(_w, _c).Where(a => a.Tag == UndeadTag).ToList();
            foreach (var old in minions) Society.AssociateService.Remove(_w, _c, old);
            string resref = Undead[p.Choice == "" ? "skeleton" : p.Choice].ResRef;
            int budget = 20 + 2 * p.Extra, count = 1;      // as many as the Hit Dice buy, twenty at most
            for (int i = 0; i < count; i++)
            {
                var at = _aim.Position + new Vector3(1.2f * i, 0, 0);
                if (ObjectFunctions.Spawn(_w, 1, resref, area, at, 0) is not Creature minion) return;
                if (i == 0) count = Math.Clamp(budget / Math.Max(1, minion.Classes.Sum(k => k.Level)), 1, 20);
                minion.Tag = UndeadTag;
                Society.AssociateService.Add(_w, _c, minion, Society.AssociateService.Henchman);
            }
        }

        /// <summary>A summoned creature at the target, for the spell's duration.</summary>
        void Call(string resref)
        {
            var e = new Effect { Type = _k.SummonCreature, SubType = _k.Magical, Creator = _c.Id, SpellId = -1, CasterLevel = _level, Tag = _f.Dismissible ? DismissTag : EffectTag };
            e.Strings[0] = resref;
            e.Ints[0] = -1;
            e.Ints[1] = 1;
            e.Ints[2] = -1;
            _w.System<EffectSystem>().ApplyAtLocation(e, _f.Permanent ? _k.Permanent : _k.Temporary, _aim.Location, Seconds());
        }

        static readonly string[] Outsiders =
            ["nw_s_imp", "nw_imp", "nw_dmquasit", "nw_s_slaadred", "nw_slaadred", "nw_s_succubus", "nw_s_slaadgrn", "nw_s_vrock", "nw_demon"];

        /// <summary>The strongest of the game's outsiders within the Challenge Rating, else the weakest there is.</summary>
        string Outsider(int rating)
        {
            var found = Outsiders.Select(r => (ResRef: r, Cr: _w.Resources.ReadGff(r, OpenWinter.Aurora.Resources.ResType.Utc)?.GetFloat("ChallengeRating")))
                .Where(o => o.Cr != null).OrderBy(o => o.Cr).ToList();
            if (found.Count == 0) return Outsiders[0];
            var fits = found.Where(o => o.Cr <= rating).ToList();
            return fits.Count > 0 ? fits[^1].ResRef : found[0].ResRef;
        }

        /// <summary>Up to 14 Hit Dice (+2 a step) of outsiders are gone: the target and, without an area, others of its kind
        /// within 30 feet. Each has spell resistance and a Will save; the sent-away die so a module's death scripts run.</summary>
        void Banished(Part p, Creature? target)
        {
            if (_banish < 0) _banish = 14 + 2 * p.Extra;
            if (target == null) return;
            List<Creature> found = [target];
            if (_f.Area == "" && target == _aim)
                found.AddRange(_w.AllObjects.OfType<Creature>().Where(o => o != target && o != _c && o.Area == target.Area && !o.IsDead
                    && _w.Factions.IsEnemy(_c, o) && Vector3.Distance(o.Position, target.Position) <= 30 * Feet));
            foreach (var one in found)
            {
                int dice = one.Classes.Sum(k => k.Level);
                if (one == _c || one.IsPC || one.Plot || one.IsDead || dice > _banish) continue;
                if (p.Choice != "other" && CreatureRules.CreatureType(_w, one) != "Outsider") continue;
                if (Resisted(one) || Saves(one, NwRules.SaveWill)) continue;
                _banish -= dice;
                Once(one, "DEATH", 0, 1);
            }
        }

        /// <summary>Facts about the target, in the book's order: level, class, alignment, then what else it is.</summary>
        void Foretell(Creature target, int count)
        {
            string law = target.LawfulChaotic >= 70 ? "Lawful" : target.LawfulChaotic <= 30 ? "Chaotic" : "Neutral";
            string good = target.GoodEvil >= 70 ? "Good" : target.GoodEvil <= 30 ? "Evil" : "Neutral";
            string[] facts =
            [
                $"Level: {target.Classes.Sum(k => k.Level)}",
                $"Class: {string.Join(", ", target.Classes.Where(k => k.Level > 0).Select(k => $"{Progression.ProgressionRules.ClassName(_w, k.Class)} {k.Level}"))}",
                $"Alignment: {(law == good ? "Neutral" : law + " " + good)}",
                $"Hit points: {HitPoints.Current(target)}",
                $"Creature type: {CreatureRules.CreatureType(_w, target)}",
                $"Armor class: {CreatureRules.ArmorClass(_w, target).Total}",
            ];
            foreach (string fact in facts.Take(count)) _w.Output?.SendMessage(_c, fact);
        }

        /// <summary>To the target at once, with the companions within reach; or into a faster time stream for 5 rounds.</summary>
        void Travel(Part p)
        {
            if (p.Choice == "timestop")
            {
                var stop = Of("TIMESTOP");
                _w.System<EffectSystem>().Apply(stop, _k.Temporary, _c, 30f);
                return;
            }
            var along = Society.AssociateService.AllAssociates(_w, _c)
                .Where(a => a.Area == _c.Area && !a.IsDead && Vector3.Distance(a.Position, _c.Position) <= 3f).ToList();
            var to = _aim.Location;
            _w.Jump(_c, to);
            foreach (var a in along) _w.Jump(a, to);
        }

        Effect Of(string type, params int[] ints)
        {
            var e = new Effect { Type = _k["EFFECT_TYPE_" + type], SubType = _k.Magical, Creator = _c.Id, SpellId = -1, CasterLevel = _level };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }

        void Fortified(Part p, GameObject target)
        {
            int n = p.Extra, value = 1 + n;
            if (IsAbility(p.Choice)) Put(target, "ABILITY_INCREASE", AbilityOf(p.Choice), value);
            else if (p.Choice is "fort" or "ref" or "will") Put(target, "SAVING_THROW_INCREASE", p.Choice == "fort" ? 1 : p.Choice == "ref" ? 2 : 3, value, 0);
            else if (p.Choice == "natural") Put(target, "AC_INCREASE", value, 1, 4103);
            else if (p.Choice == "temphp") Put(target, "TEMPORARY_HITPOINTS", value);
            else if (p.Choice == "sr") Put(target, "SPELL_RESISTANCE_INCREASE", 25 + n);
            else if (p.Choice == "dr") Put(target, p.Has("epic") ? "epic" : "magic", "DAMAGE_REDUCTION", value, p.Has("epic") ? 7 : 1, 0, 0);
            else Put(target, "DAMAGE_RESISTANCE", EnergyOf(p.Choice[7..]).Damage, value, 0, 0);
        }

        void Healed(Part p, Creature? target)
        {
            if (target == null) return;
            if (_w.Resources.TwoDA("racialtypes").Get(target.Race, "Label").Equals("Undead", StringComparison.OrdinalIgnoreCase))
            {
                // Positive energy: all but 1d4 hit points lost unless the undead makes its Fortitude save.
                if (!Resisted(target) && !Saves(target, NwRules.SaveFort))
                    Damage(target, Math.Max(0, HitPoints.Current(target) - Roll(1, 4)), 1024);
                return;
            }
            string[] cured = ["DISEASE", "POISON", "BLINDNESS", "DEAF", "ABILITY_DECREASE", "CONFUSED", "DAZED", "STUNNED"];
            var types = cured.Select(t => _k["EFFECT_TYPE_" + t]).ToList();
            if (p.Has("levels")) types.Add(_k["EFFECT_TYPE_NEGATIVELEVEL"]);
            var effects = _w.System<EffectSystem>();
            foreach (var e in target.Effects.Where(e => types.Contains(e.Type)).ToList()) effects.Remove(target, e);
            Once(target, "HEAL", 100_000);
        }
    }

    public const string EffectTag = "OW_EPIC_OWN", DismissTag = "OW_EPIC_DISMISS", UndeadTag = "OW_EPIC_UNDEAD";

    /// <summary>Ends the caster's own dismissible epic effects, wherever they are. Returns how many went.</summary>
    public static int Dismiss(World w, Creature c)
    {
        int gone = 0;
        // Conjured things and figments carry their caster's id instead of an effect.
        foreach (var made in w.AllObjects.Where(o => o.Locals.Ints.TryGetValue(DismissTag, out int by) && by == unchecked((int)c.Id)).ToList())
        {
            w.Destroy(made);
            gone++;
        }
        foreach (var o in w.AllObjects.Where(o => o.Effects.Count > 0).ToList())
            foreach (var e in o.Effects.Where(e => (e.Tag == DismissTag || ForkEpicShields.Dismissible(e)) && e.Creator == c.Id).ToList())
            {
                w.System<EffectSystem>().Remove(o, e);
                gone++;
            }
        return gone;
    }
}
