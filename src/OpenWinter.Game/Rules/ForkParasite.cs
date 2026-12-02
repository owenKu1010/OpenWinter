using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A second mind in a creature that manifests its powers against it (a fork addition, request 245; XPH personality
/// parasite). Tabletop rules. A script gives any effect the tag OW_PSI_PARASITE (or OW_PSI_PARASITE:n) and applies it
/// to the subject for as long as it should last. Once a round (6 seconds) the engine then has the subject manifest
/// one of its own powers, paid from its own points and taking none of its actions: the highest-level power it can
/// pay for among those at least n levels (3 when not stated) below the highest it can manifest. A hostile power
/// (spells.2da HostileSetting 1) is manifested on the subject itself, any other on the effect's creator when that one
/// is in range; with nothing to manifest the round passes.
/// </summary>
public sealed class ForkParasite : IWorldSystem
{
    public const string Tag = "OW_PSI_PARASITE";
    public const int Below = 3;
    const float Round = 6f, Every = 1f;

    readonly World _world;
    readonly Dictionary<uint, float> _due = [];
    float _wait, _since;

    /// <summary>Told each time a parasite manifests: the subject, the power, the target.</summary>
    public Action<Creature, int, GameObject>? Manifested;

    public ForkParasite(World world) => _world = world;

    static Effect? Of(Creature c)
    {
        if (c.Effects.Count == 0) return null;
        foreach (var e in c.Effects)
            if (e.Tag.StartsWith(Tag, StringComparison.Ordinal) && (e.Tag.Length == Tag.Length || e.Tag[Tag.Length] == ':')) return e;
        return null;
    }

    static int BelowOf(Effect e) =>
        e.Tag.Length > Tag.Length + 1 && int.TryParse(e.Tag.AsSpan(Tag.Length + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Max(0, n) : Below;

    public void Step(float dt)
    {
        _since += dt;
        if ((_wait -= dt) > 0) return;
        float passed = _since;
        _since = 0;
        _wait = Every;
        if (!Combat.ForkClassRules.Pnp(_world)) { _due.Clear(); return; }
        var seen = new HashSet<uint>();
        foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
        {
            if (c.Area == null || c.IsDestroyed || c.IsDead || Of(c) == null) continue;
            seen.Add(c.Id);
            float left = _due.GetValueOrDefault(c.Id, Round) - passed;   // the first a round after it took hold
            if (left <= 0) { Act(_world, c); left += Round; }
            _due[c.Id] = left;
        }
        foreach (uint id in _due.Keys.Where(id => !seen.Contains(id)).ToList()) _due.Remove(id);
    }

    /// <summary>
    /// The parasite in the creature manifests now (the engine does once a round; a script may ask for more). Returns
    /// the power, or -1 when the creature carries none, the rules are classic, or it has nothing it can manifest.
    /// </summary>
    public static int Act(World w, Creature c)
    {
        if (!Combat.ForkClassRules.Pnp(w) || c.IsDead || c.Area == null || Of(c) is not { } e) return -1;
        int below = BelowOf(e);
        var maker = w.Get(e.Creator) as Creature;
        var spells = w.Resources.TwoDA("spells");
        var powers = w.Resources.TwoDA("fork_powers");
        var best = (Slot: (Spells.SpellSlot?)null, Spell: -1, Target: (GameObject?)null);
        foreach (int cls in ForkPsionics.ClassesOf(w, c).ToList())
        {
            int most = ForkPsionics.MaxPowerLevel(w, c, cls) - below;
            var known = c.Classes.FirstOrDefault(k => k.Class == cls)?.KnownSpells.SelectMany(l => l).ToList() ?? new List<int>();
            known.AddRange(ForkPsionics.ExtraPowers(w, c, cls).Select(p => p.Spell));
            foreach (int power in known.Distinct().ToList())
            {
                // A power's forms (energy bolt's four energies) are manifested, not the power that stands for them.
                var forms = ForkPsionics.Forms(w, power).ToList();
                foreach (int spell in forms.Count > 0 ? forms : new List<int> { power })
                {
                    int level = ForkPsionics.PowerLevel(w, c, cls, power);
                    if (level < 1 || level > most || best.Slot != null && level < best.Slot.SpellLevel) continue;
                    bool hostile = spells.GetInt(spell, "HostileSetting") == 1;
                    if (best.Slot != null && level == best.Slot.SpellLevel && !(hostile && best.Target != c)) continue;   // the deadliest to the subject first
                    GameObject? on = hostile ? c : maker;
                    if (on == null || on.Area != c.Area || on is Creature { IsDead: true }) continue;
                    if (on != c && Vector3.Distance(on.Position, c.Position) > Spells.SpellTable.Range(w, spell, c, ForkPsionics.ManifesterLevel(w, c, cls)) + 0.5f) continue;
                    if (ForkPsionics.FindPowerOf(w, c, cls, spell) is not { } slot) continue;
                    best = (slot, spell, on);
                }
            }
        }
        if (best.Slot is not { } with || best.Target is not { } target) return -1;
        ForkPsionics.Spend(w, c, with.Points);
        ForkPsionics.Publish(w, c, with);
        var info = new SpellCastInfo
        {
            SpellId = best.Spell, CasterLevel = Math.Max(1, with.CasterLevel), MetaMagic = NwRules.MetaNone, SaveDC = -1, FeatId = -1,
            ClassType = with.Class, SpellLevel = with.SpellLevel, Instant = true, PowerPoints = with.Points,
            Target = target.Id, TargetLocation = target.Location,
        };
        w.System<Spells.SpellSystem>().RunImpact(c, info, impactScript: with.Script);
        w.System<ForkParasite>().Manifested?.Invoke(c, best.Spell, target);
        return best.Spell;
    }
}
