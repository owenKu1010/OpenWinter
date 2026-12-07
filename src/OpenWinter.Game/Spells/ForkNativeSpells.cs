using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting.Functions;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Request 621: spells a ForkSystems system resolves in C# instead of the PRC impact script.
/// A system registers a handler for spell numbers; while that system is on, <see cref="SpellSystem"/> hands the
/// cast to the handler first. The handler returns true when it dealt with the spell; false lets the original script run.
/// Everything the handler applies goes through the normal effect and damage paths, so Persist, Extend,
/// Widen, Smite and ForkTraces see it like a script's work.
/// </summary>
public static class ForkNativeSpells
{
    sealed record Entry(string System, Func<NativeSpell, bool> Handler);
    static readonly Dictionary<int, Entry> _entries = new();
    static readonly object _lock = new();

    /// <summary>Register a handler for the spells while <paramref name="system"/> (a ForkSystems code) is on. A later registration of the same spell replaces the earlier.</summary>
    public static void Register(string system, Func<NativeSpell, bool> handler, params int[] spells)
    {
        lock (_lock) foreach (var s in spells) _entries[s] = new Entry(system, handler);
    }

    public static void Unregister(params int[] spells)
    {
        lock (_lock) foreach (var s in spells) _entries.Remove(s);
    }

    public static bool Has(int spell) { lock (_lock) return _entries.ContainsKey(spell); }

    /// <summary>True when a handler took the cast (the script must not run).</summary>
    public static bool Handle(World w, GameObject caster, SpellCastInfo info, int meta, Scripting.EventContext? ctx = null)
    {
        Entry? e;
        lock (_lock) _entries.TryGetValue(info.SpellId, out e);
        if (e == null || !ForkSystems.On(w, e.System)) return false;
        if (!PreCast(w, caster, info, ctx)) return true;   // the module's own spell hook stopped the cast: nothing for the script either
        // Request 637: the caster level fork_magic adds (Kind CL), which PRC scripts get through PRC_CASTERLEVEL_ADJUSTMENT and so
        // is not in the level of a cast otherwise. It stays on a cast the handler took (GetCasterLevel); a script that runs instead adds its own.
        int plain = info.CasterLevel, bonus = info.NativeLevelAdded ? 0 : CasterLevelBonus(w, caster, info);
        info.CasterLevel = plain + bonus;
        info.NativeLevelAdded |= bonus != 0;
        if (e.Handler(new NativeSpell(w, caster, info, meta))) return true;
        if (bonus != 0) { info.CasterLevel = plain; info.NativeLevelAdded = false; }
        return false;
    }

    /// <summary>What fork_magic.2da's CL rows and Spell Thematics add to this cast; 0 for a spell from an item.</summary>
    public static int CasterLevelBonus(World w, GameObject caster, SpellCastInfo info) =>
        caster is Creature c && info.CastItem == GameObject.InvalidId
            ? CreatureRules.ForkMagicBonus(w, c, CreatureRules.MagicCasterLevel, info.SpellId, casterLevel: info.CasterLevel)
                + (info.ThematicAdded ? 0 : ForkSpellThematics.Bonus(w, c, info.SpellId)) : 0;   // request 686

    /// <summary>The module's spell hook (module string X2_S_UD_SPELLSCRIPT), which the PRC spell scripts ran at their start and a native
    /// handler would skip. Runs it with the caster as OBJECT_SELF; false when it asked to stop this cast by setting the module int
    /// <see cref="HookStopLocal"/> (SetModuleOverrideSpellScriptFinished's job). The grapple concentration check and the
    /// component/focus/pouch checks are ForkPreCast's, done before the cast starts, so they are not repeated here.</summary>
    public static bool PreCast(World w, GameObject caster, SpellCastInfo info, Scripting.EventContext? ctx = null)
    {
        var hook = w.Module.Locals.Strings.GetValueOrDefault(HookLocal);
        if (string.IsNullOrEmpty(hook) || w.Scripts == null) return true;
        ctx ??= new Scripting.EventContext().Set("SpellId", info.SpellId).Set("CasterLevel", info.CasterLevel).Set("SpellCast", info);
        w.Module.Locals.Ints.Remove(HookStopLocal);
        w.Scripts.Run(hook, caster.Id, ctx);
        bool stop = w.Module.Locals.Ints.GetValueOrDefault(HookStopLocal) != 0;
        w.Module.Locals.Ints.Remove(HookStopLocal);
        return !stop;
    }

    public const string HookLocal = "X2_S_UD_SPELLSCRIPT", HookStopLocal = "OW_SPELLHOOK_STOP";
}

/// <summary>What a native spell handler works with.</summary>
public sealed class NativeSpell
{
    public const int Fortitude = 1, Reflex = 2, Will = 3;
    public const int ShapeSphere = 4, ShapeCone = 3, ShapeLine = 0;   // SHAPE_SPHERE 4, SHAPE_SPELLCONE 3 (from the caster at the target), SHAPE_SPELLCYLINDER 0

    public World World { get; }
    public GameObject Caster { get; }
    public SpellCastInfo Info { get; }
    /// <summary>Metamagic of this cast (ForkMetaMagic flags).</summary>
    public int Meta { get; }

    /// <summary>Run the pre-cast hook again by hand (a handler that casts a second spell inside itself); false = the hook stopped it.</summary>
    public bool PreCast() => ForkNativeSpells.PreCast(World, Caster, Info);

    internal NativeSpell(World w, GameObject caster, SpellCastInfo info, int meta) { World = w; Caster = caster; Info = info; Meta = meta; }

    public int SpellId => Info.SpellId;
    public int CasterLevel => Info.CasterLevel;
    /// <summary>The save DC of this cast (what GetSpellSaveDC gives the impact script).</summary>
    public int Dc => CreatureRules.SpellSaveDC(World, Caster);
    public GameObject? Target => World.Get(Info.Target);
    public Location TargetLocation => Info.TargetLocation;
    public bool Widened => (Meta & ForkMetaMagic.Widen) != 0;

    /// <summary>
    /// Request 637: summons the creature of blueprint <paramref name="resref"/> for so many rounds at the target location, as
    /// EffectSummonCreature does (it takes the place of the caster's summon unless OW_SUMMON_KEEP; Augment Summoning, fork_summon
    /// and consecration count; Extend Spell doubles it). <paramref name="vfx"/> is the arrival effect (-1 none).
    /// </summary>
    public void Summon(string resref, int rounds, int vfx = -1) => SummonFor(resref, ScriptSeconds(rounds), vfx);

    /// <summary>
    /// As <see cref="Summon(string,int,int)"/> with the player picking from a list (blueprint, name shown); a caster that is no
    /// player, or a list of one, gets the first. False for an empty list. A cancelled choice summons nothing.
    /// </summary>
    public bool Summon(IReadOnlyList<(string Resref, string Name)> options, int rounds, int vfx = -1, string prompt = "Summon which creature?")
    {
        if (options.Count == 0) return false;
        float seconds = ScriptSeconds(rounds);
        // the engine's own stretch (Extend with Empower or Maximize, Extended Summoning) only reaches what is applied during the cast
        float later = ForkSummoning.Stretch(World, Caster, Info, Meta);
        if (options.Count > 1 && Caster is Creature player
            && ForkPrompt.Choose(World, player, prompt, options.Select(o => o.Name).ToList(), i =>
            {
                if (i >= 0 && i < options.Count && !player.IsDestroyed && !HitPoints.IsDead(player)) SummonFor(options[i].Resref, seconds * later, vfx);
            }))
            return true;
        SummonFor(options[0].Resref, seconds, vfx);
        return true;
    }

    float ScriptSeconds(int rounds) => Math.Max(1, rounds) * 6f * ((Meta & 2) != 0 && !ForkMetaMagic.EngineExtends(Meta) ? 2 : 1);

    void SummonFor(string resref, float seconds, int vfx)
    {
        var k = Scripting.EffectConstants.Of(World);
        var e = new Scripting.Effect { Type = k.SummonCreature, Creator = Caster.Id, SpellId = SpellId, CasterLevel = CasterLevel };
        e.Strings[0] = resref;
        e.Ints[0] = vfx;
        e.Ints[1] = 1;
        e.Ints[2] = -1;
        var at = Info.TargetLocation.Area == GameObject.InvalidId ? Caster.Location : Info.TargetLocation;
        World.System<EffectSystem>().ApplyAtLocation(e, k.Temporary, at, seconds);
    }

    /// <summary>The target and the extra targets the caster picked.</summary>
    public IEnumerable<GameObject> Targets()
    {
        if (Target is { } t) yield return t;
        foreach (var id in Info.ExtraTargets ?? []) if (World.Get(id) is { } x) yield return x;
    }

    /// <summary>The creature is the caster's enemy, for spells that only hurt foes.</summary>
    public bool Hostile(GameObject o) => o is Creature c && Caster is Creature me && World.Factions.IsEnemy(me, c);

    /// <summary>Spell resistance, immunity, globes and mantles: true when the spell does not work on the target (feedback is sent like the script function does).</summary>
    public bool Resisted(GameObject target) => SpellDefense.Resist(World, Caster, target, Info) != SpellDefense.NotResisted;

    /// <summary>Saving throw against this spell's DC: 0 failed, 1 succeeded, 2 immune. Save is <see cref="Fortitude"/>, <see cref="Reflex"/> or <see cref="Will"/>; saveType is a SAVING_THROW_TYPE_* number.</summary>
    public int Save(GameObject target, int save, int saveType = 0, int? dc = null) =>
        World.System<Combat.CombatSystem>().SavingThrow(target, save, dc ?? Dc, saveType, Caster);

    /// <summary>Ranged (or melee) touch attack: 0 miss, 1 hit, 2 critical.</summary>
    public int Touch(GameObject target, bool ranged = true) =>
        Caster is Creature me ? World.System<Combat.CombatSystem>().TouchAttack(me, target, ranged, true) : 1;

    /// <summary>Damage through the full pipeline (resistance, immunity, reduction). Returns what was dealt.</summary>
    public int Damage(GameObject target, int amount, int damageType, int power = 0) =>
        HitPoints.Damage(World, target, Caster.Id, amount, damageType, power);

    /// <summary>The objects a spell shape reaches (Sculpt, Widen, plane layers and burrowing cover already applied).</summary>
    public IReadOnlyList<GameObject> Creatures(int shape, float size, Location at, Vector3 origin = default, bool creaturesOnly = true) =>
        ObjectFunctions.ShapeList(World, Caster, shape, size, at, creaturesOnly ? 1 : 0x7F, origin)
            .Select(World.Get).OfType<GameObject>().ToList();

    /// <summary>Burst: creatures within a radius (metres) of the target location; Widen Spell doubles it.</summary>
    public IReadOnlyList<GameObject> Burst(float radius) => Creatures(ShapeSphere, radius, Info.TargetLocation);

    /// <summary>Cone of the given length starting at the caster and pointing at the target location.</summary>
    public IReadOnlyList<GameObject> Cone(float length) => Creatures(ShapeCone, length, Info.TargetLocation, Caster.Position);

    /// <summary>Line (spell cylinder) of the given length from the caster towards the target location.</summary>
    public IReadOnlyList<GameObject> Line(float length) => Creatures(ShapeLine, length, Info.TargetLocation, Caster.Position);

    /// <summary>Chain: the first target, then up to <paramref name="more"/> others each within <paramref name="reach"/> metres of the first, nearest first. Targets already hit are not repeated.</summary>
    public IReadOnlyList<GameObject> Chain(int more, float reach)
    {
        var list = new List<GameObject>();
        if (Target is not { } first) return list;
        list.Add(first);
        var near = World.AllObjects.OfType<Creature>()
            .Where(c => c.Area == first.Area && c != first && c != Caster && Vector3.Distance(c.Position, first.Position) <= reach && !HitPoints.IsDead(c))
            .OrderBy(c => Vector3.Distance(c.Position, first.Position)).Take(more);
        list.AddRange(near);
        return list;
    }
}
