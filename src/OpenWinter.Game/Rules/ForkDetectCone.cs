using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>One thing a detection found: where, how strong (1 faint, 2 moderate, 3 strong, 4 overwhelming), of what kind (a school, a discipline, a word), at what level.</summary>
public sealed record DetectedAura(GameObject Source, int Strength, string Kind, int Level, bool Important = true);

/// <summary>
/// Request 597 items 14, 15, 16 (the detection cone of Detect Magic, Aura Sight, Detect Psionics, Detect Hostile Intent, Analyze Spell, Sense Psychic Event and
/// their like; tabletop rules only): one framework, each spell only says what it looks for. PHB p.219 and XPH: a cone, quarter circle, in front of the caster, kept up by
/// concentration (<see cref="ForkConcentration"/>, so a hit or a distraction asks for the check), the result growing each round:
/// round 1 whether any aura is there; round 2 how many and the strongest; round 3 and on each aura's place, strength and, to one who passes a Spellcraft check
/// (DC 15 + the aura's level), its kind. <see cref="Turn"/> points the cone elsewhere and starts again from round 1. An overwhelming aura (4) dazzles the one who looks: a
/// Will save (DC 10 + the aura's level) or stunned for a round. Options: ImportantOnly (only the auras the provider calls important, Sense Psychic Event) and Merge
/// (auras of one kind and strength in one line, a group). A provider is a function from the creature looked at to its auras; <see cref="Register"/> adds one. Built in:
/// Magic (spell effects not manifested), Psionic (manifested powers), Hostile (creatures with an attack order against the caster's side), Life (every living creature, hidden or not).
/// </summary>
public sealed class ForkDetectCone(World world) : IWorldSystem
{
    public const string Tag = "DETECT_CONE", Prefix = "DETECTCONE_";
    const float Round = 6f;
    public static readonly string[] StrengthNames = ["dim", "faint", "moderate", "strong", "overwhelming"];
    static readonly Dictionary<string, Func<World, Creature, Creature, IEnumerable<DetectedAura>>> Providers = new(StringComparer.OrdinalIgnoreCase);

    public sealed class Watch
    {
        public string Kind = "";
        public int Spell = -1, Rounds, Round;
        public float Range = 18f, Cone = 90f, Facing;
        public bool ImportantOnly, Merge, SkipHidden;
        public List<DetectedAura> Last = [];
        public double Next;
    }
    readonly Dictionary<uint, Watch> _watches = new();

    /// <summary>What is left of a spell or power that has ended on a creature (request 706-6, PHB p.219): a dim aura until <see cref="Until"/>. Not saved.</summary>
    public sealed record Faded(int Spell, int Level, bool Power, double Until);
    readonly Dictionary<uint, List<Faded>> _faded = new();
    /// <summary>Test hook for the d6 of how long an aura lingers.</summary>
    public static Func<int> LingerDie = () => Random.Shared.Next(1, 7);

    /// <summary>An effect has left a creature: when it was the last of a magical spell or power, its aura lingers: faint 1d6 rounds, moderate 1d6 minutes, strong 1d6 x 10 minutes, overwhelming 1d6 days.</summary>
    public void Linger(Creature c, Effect e)
    {
        if (!ForkClassRules.Pnp(world) || e.SpellId < 0 || e.SubType != EffectConstants.Of(world).Magical || c.IsDestroyed) return;
        if (c.Effects.Any(x => x.SpellId == e.SpellId)) return;
        int level = Math.Max(1, e.CasterLevel), die = LingerDie();
        double seconds = Strength(level) switch { 1 => die * Round, 2 => die * 60, 3 => die * 600, _ => die * 24 * world.Clock.HourMs / 1000.0 };
        if (!_faded.TryGetValue(c.Id, out var list)) _faded[c.Id] = list = [];
        list.RemoveAll(f => f.Spell == e.SpellId || f.Until <= world.GameTime);
        list.Add(new Faded(e.SpellId, level, SoulbowRules.IsPower(world, e.SpellId), world.GameTime + seconds));
    }

    /// <summary>The auras still lingering on a creature.</summary>
    public IEnumerable<Faded> Lingering(Creature c) => _faded.TryGetValue(c.Id, out var list) ? list.Where(f => f.Until > world.GameTime).ToList() : [];

    public static void Register(string kind, Func<World, Creature, Creature, IEnumerable<DetectedAura>> provider) { lock (Providers) Providers[kind] = provider; }

    public Watch? Of(Creature c) => _watches.GetValueOrDefault(c.Id);

    static ForkDetectCone()
    {
        Register("Magic", (w, me, who) => Spells(w, who, power: false));
        Register("Psionic", (w, me, who) => Spells(w, who, power: true));
        Register("Hostile", (w, me, who) =>
        {
            uint t = w.System<CombatSystem>().AttemptedTarget(who);
            if (w.Get(t) is Creature victim && w.Factions.IsEnemy(who, me) && (victim == me || !w.Factions.IsEnemy(me, victim)))
                return [new DetectedAura(who, Strength(Math.Max(1, who.TotalLevel)), "hostile", who.TotalLevel)];
            return [];
        });
        Register("Life", (w, me, who) => who.IsDead ? [] : [new DetectedAura(who, Strength(Math.Max(1, who.TotalLevel) / 2 * 2), "life", who.TotalLevel)]);
    }

    /// <summary>faint up to level 5, moderate to 10, strong to 15, overwhelming above.</summary>
    public static int Strength(int level) => level <= 5 ? 1 : level <= 10 ? 2 : level <= 15 ? 3 : 4;

    static IEnumerable<DetectedAura> Spells(World w, Creature who, bool power)
    {
        var seen = new HashSet<int>();
        foreach (var e in who.Effects)
        {
            if (e.SpellId < 0 || !seen.Add(e.SpellId) || SoulbowRules.IsPower(w, e.SpellId) != power) continue;
            int level = Math.Max(1, e.CasterLevel);
            yield return new DetectedAura(who, Strength(level), SchoolName(SpellTable.SchoolLetter(w, e.SpellId, null)), level);
        }
        foreach (var f in w.System<ForkDetectCone>().Lingering(who))
            if (f.Power == power && !seen.Contains(f.Spell)) yield return new DetectedAura(who, 0, SchoolName(SpellTable.SchoolLetter(w, f.Spell, null)), f.Level);
    }

    static string SchoolName(string letter) => (letter ?? "").ToUpperInvariant() switch
    {
        "A" => "abjuration", "C" => "conjuration", "D" => "divination", "E" => "enchantment", "V" => "evocation",
        "I" => "illusion", "N" => "necromancy", "T" => "transmutation", _ => "general",
    };

    /// <summary>Starts a detection: false when the caster is not a creature in an area, or the kind has no provider.</summary>
    public bool Begin(Creature c, string kind, int spell, int rounds, float rangeMetres, float coneDegrees = 90f, bool importantOnly = false, bool merge = false, bool skipHidden = false)
    {
        lock (Providers) if (!Providers.ContainsKey(kind)) return false;
        if (c.Area == null || c.IsDead) return false;
        ForkConcentration.Begin(world, c, Tag, spell);
        _watches[c.Id] = new Watch { Kind = kind, Spell = spell, Rounds = Math.Max(1, rounds), Range = rangeMetres, Cone = coneDegrees, Facing = c.FacingDegrees, ImportantOnly = importantOnly, Merge = merge, SkipHidden = skipHidden, Next = world.GameTime + Round };
        return true;
    }

    /// <summary>The caster points the cone to <paramref name="facing"/> (degrees); the rounds start again.</summary>
    public bool Turn(Creature c, float facing)
    {
        if (!_watches.TryGetValue(c.Id, out var w)) return false;
        w.Facing = facing; w.Round = 0; w.Next = world.GameTime + Round;
        return true;
    }

    public void End(Creature c)
    {
        if (_watches.Remove(c.Id) && ForkConcentration.Current(c)?.Tag == Tag) ForkConcentration.End(world, c);
    }

    public void Step(float dt)
    {
        if (_watches.Count == 0) return;
        foreach (var (id, w) in _watches.ToList())
        {
            if (world.Get(id) is not Creature c || c.IsDestroyed || c.IsDead || ForkConcentration.Current(c)?.Tag != Tag) { _watches.Remove(id); continue; }
            if (world.GameTime < w.Next) continue;
            w.Next += Round;
            Tick(c, w);
            if (w.Round >= w.Rounds) End(c);
        }
    }

    /// <summary>The creatures in the cone: within range, within half the angle of where it points.</summary>
    public IEnumerable<Creature> Subjects(Creature c, Watch w)
    {
        if (c.Area is not { } area) yield break;
        double face = w.Facing * Math.PI / 180;
        var dir = new Vector2((float)Math.Cos(face), (float)Math.Sin(face));
        float limit = (float)Math.Cos(Math.Clamp(w.Cone, 1f, 360f) / 2 * Math.PI / 180);
        foreach (var o in area.Objects.OfType<Creature>())
        {
            if (o == c || o.IsDestroyed) continue;
            var d = new Vector2(o.Position.X - c.Position.X, o.Position.Y - c.Position.Y);
            float len = d.Length();
            if (len > w.Range) continue;
            if (len > 0.01f && Vector2.Dot(d / len, dir) < limit) continue;
            yield return o;
        }
    }

    public void Tick(Creature c, Watch w)
    {
        w.Round++;
        Func<World, Creature, Creature, IEnumerable<DetectedAura>> provider;
        lock (Providers) provider = Providers[w.Kind];
        var found = Subjects(c, w).Where(s => !w.SkipHidden || !ForkLifeSigns.Hidden(s)).SelectMany(s => provider(world, c, s)).Where(a => !w.ImportantOnly || a.Important).ToList();
        w.Last = found;
        var lines = new List<string>();
        if (w.Round == 1) lines.Add(found.Count > 0 ? "An aura is here." : "No aura.");
        else if (w.Round == 2) lines.Add(found.Count == 0 ? "No aura." : $"{found.Count} aura{(found.Count > 1 ? "s" : "")}; the strongest is {StrengthNames[found.Max(a => a.Strength)]}.");
        else
        {
            var shown = w.Merge ? found.GroupBy(a => (a.Kind, a.Strength)).Select(g => (g.First(), g.Count())).ToList() : found.Select(a => (a, 1)).ToList();
            foreach (var (a, n) in shown)
            {
                string where = $"{Math.Round(Vector3.Distance(a.Source.Position, c.Position))} m {Compass(c.Position, a.Source.Position)}";
                bool known = CreatureRules.SkillCheck(world, c, Skills.SkillIds.Spellcraft, 15 + a.Level);
                lines.Add($"{(n > 1 ? n + " x " : "")}{StrengthNames[a.Strength]} {(known ? a.Kind : "unknown")} aura, {where}.");
            }
            if (shown.Count == 0) lines.Add("No aura.");
        }
        foreach (var line in lines) if (c.HasPlayer) world.Output?.SendFeedback(c, line, FeedbackKind.Message);
        if (w.Round >= 1 && found.Any(a => a.Strength == 4) && world.System<CombatSystem>().SavingThrow(c, NativeSpellWill, 10 + found.Where(a => a.Strength == 4).Max(a => a.Level), 0, null) == 0)
            Dazzle(c);
    }

    const int NativeSpellWill = 3;

    void Dazzle(Creature c)
    {
        var k = EffectConstants.Of(world);
        var e = new Effect { Type = k["EFFECT_TYPE_STUN"], SubType = k.Extraordinary, Creator = c.Id, SpellId = -1, Tag = Prefix + "DAZZLE" };
        world.System<EffectSystem>().Apply(e, k.Temporary, c, Round);
        if (c.HasPlayer) world.Output?.SendFeedback(c, "An overwhelming aura dazzles you.", FeedbackKind.Message);
    }

    static string Compass(Vector3 from, Vector3 to)
    {
        double a = Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI;
        string[] names = ["east", "north-east", "north", "north-west", "west", "south-west", "south", "south-east"];
        return names[(int)Math.Round(((a + 360) % 360) / 45) % 8];
    }
}
