using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 417 item 11 (secret doors and hidden objects; detect secret doors): a door or placeable whose local int
/// <see cref="DcLocal"/> is above zero is a secret one: it is not told to players' clients at all (as a hidden creature isn't),
/// yet it stays where it is, so a secret door shut in a wall stops whoever walks into it. Players on the side of the
/// party search for it as they do for a trap (the engine's trap search: every round within reach, half the Search skill
/// outside detect mode, DCs over MAX_NON_ROGUE_DETECT_LEVEL rogues only). Once one of them finds it, or a script shows
/// it (<c>OpenWinter.SecretFound</c>, a detect spell), <see cref="FoundLocal"/> is set and every player sees it from then
/// on; the local is saved with the object. DMs always see it. Both rule sets.
/// </summary>
public sealed class ForkHiddenThings : IWorldSystem
{
    public const string DcLocal = "OW_SECRET", FoundLocal = "OW_SECRET_FOUND";
    const float Every = 2f;

    /// <summary>Test hook: the Search check (creature, DC).</summary>
    public static Func<Creature, int, bool>? Check;

    readonly World _world;
    readonly Dictionary<(uint Creature, uint Object), double> _next = new();
    float _wait;

    public ForkHiddenThings(World world) => _world = world;

    static bool Eligible(GameObject o) => o is Door or Placeable;

    /// <summary>A secret object nobody has found yet: the players' clients are not told of it.</summary>
    public static bool IsHidden(GameObject o) =>
        Eligible(o) && o.Locals.Ints.GetValueOrDefault(DcLocal) > 0 && o.Locals.Ints.GetValueOrDefault(FoundLocal) == 0;

    /// <summary>Makes the object secret behind Search DC <paramref name="dc"/> (0 or less makes it plain again). False when it is not a door or placeable.</summary>
    public bool Mark(GameObject o, int dc)
    {
        if (!Eligible(o)) return false;
        if (dc <= 0) { o.Locals.Ints.Remove(DcLocal); o.Locals.Ints.Remove(FoundLocal); }
        else { o.Locals.Ints[DcLocal] = dc; o.Locals.Ints.Remove(FoundLocal); }
        _world.MarkChanged(o);
        return true;
    }

    /// <summary>The object is found: every player sees it now. 1 newly found, 2 it was already, -1 it is not a secret one.</summary>
    public int Found(GameObject o, Creature? by)
    {
        if (!Eligible(o) || o.Locals.Ints.GetValueOrDefault(DcLocal) <= 0) return -1;
        if (o.Locals.Ints.GetValueOrDefault(FoundLocal) != 0) return 2;
        o.Locals.Ints[FoundLocal] = 1;
        _world.MarkChanged(o);
        if (by != null && TrapSystem.PlayerOf(_world, by) is { } pc)
            _world.Output?.SendFeedback(pc, "发现了一处隐藏的暗门或机关。", FeedbackKind.UseSkill);
        return 1;
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < Every) return;
        _wait = 0;
        Skills.SkillSystem? skills = null;
        foreach (var area in _world.Areas)
        {
            List<GameObject>? secrets = null;
            foreach (var o in area.Objects)
                if (!o.IsDestroyed && IsHidden(o)) (secrets ??= new()).Add(o);
            if (secrets == null) continue;
            foreach (var o in area.Objects.ToArray())
            {
                if (o is not Creature { IsDead: false, IsDestroyed: false } c || !TrapSystem.IsPlayerSide(_world, c)) continue;
                skills ??= _world.System<Skills.SkillSystem>();
                float reach = Skills.SkillSystem.ActiveDetect(_world, c) ? skills.ActiveSearchRange : skills.PassiveSearchRange;
                foreach (var s in secrets)
                {
                    if (!IsHidden(s) || System.Numerics.Vector2.Distance(new(c.Position.X, c.Position.Y), new(s.Position.X, s.Position.Y)) > reach) continue;
                    var key = (c.Id, s.Id);
                    if (_next.TryGetValue(key, out double next) && _world.Time < next) continue;
                    _next[key] = _world.Time + Skills.SkillSystem.RoundSeconds;
                    if (Check?.Invoke(c, s.Locals.Ints[DcLocal]) ?? skills.SearchCheck(c, s.Locals.Ints[DcLocal])) Found(s, c);
                }
            }
        }
        if (_next.Count > 2000) _next.Clear();
    }

    /// <summary>SecretMark (push the door or placeable, the Search DC; pops 1, -1 not a door or placeable). DC 0 makes it plain again.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "SecretMark")]
    static void MarkCall(Nwnx.NwnxCall n)
    {
        int dc = n.PopInt();
        n.Push(n.PopObject<GameObject>() is { } o && n.World.System<ForkHiddenThings>().Mark(o, dc) ? 1 : -1);
    }

    /// <summary>SecretFound (push the secret object, the creature that found it or the invalid object; pops 1 newly found, 2 already, -1 not a secret object).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "SecretFound")]
    static void FoundCall(Nwnx.NwnxCall n)
    {
        var by = n.PopObject<Creature>();
        n.Push(n.PopObject<GameObject>() is { } o ? n.World.System<ForkHiddenThings>().Found(o, by) : -1);
    }

    /// <summary>SecretKnown (push the object; pops 1 found or not secret at all, 2 still hidden).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "SecretKnown")]
    static void KnownCall(Nwnx.NwnxCall n) => n.Push(n.PopObject<GameObject>() is { } o && IsHidden(o) ? 2 : 1);

    /// <summary>HiddenFromClients reason bits.</summary>
    public const int ByScript = 1, ByAppearance = 2, BySecret = 4;

    /// <summary>
    /// 接口 422: why players' clients are not told of the object now (0 = they are). 1 a script hides it from players
    /// (NWNX_Visibility global override HIDDEN, DM_ONLY or ALWAYS_VISIBLE_DM_ONLY), 2 its appearance is the invisible
    /// one (placeables.2da "Invisible Object", model plc_invisobj; a generic door with an empty model), 4 a secret
    /// object nobody found yet.
    /// </summary>
    public static int HiddenBits(World world, GameObject o)
    {
        int bits = 0;
        var vis = world.System<Players.VisibilityOverrides>();
        if (vis.Any && vis.Get(GameObject.InvalidId, o.Id) is Players.VisibilityOverrides.HiddenAlways or Players.VisibilityOverrides.DMOnly
                or Players.VisibilityOverrides.AlwaysVisibleDMOnly) bits |= ByScript;
        if (AppearanceInvisible(world, o)) bits |= ByAppearance;
        if (IsHidden(o)) bits |= BySecret;
        return bits;
    }

    static bool AppearanceInvisible(World world, GameObject o)
    {
        try
        {
            if (o is Placeable p)
            {
                var t = world.Resources.TwoDA("placeables");
                if (p.Appearance < 0 || p.Appearance >= t.RowCount) return false;
                // Rows 157 and 479 (label InvisObj), 15105/15106 (Invisible Barrier/Ground); not the "Light, ..." rows that merely have no model.
                return string.Equals(t.Get(p.Appearance, "ModelName"), "plc_inv", StringComparison.OrdinalIgnoreCase)
                    || t.Get(p.Appearance, "Label").StartsWith("Invis", StringComparison.OrdinalIgnoreCase);
            }
            if (o is Door d && d.GenericType > 0)
            {
                var t = world.Resources.TwoDA("genericdoors");
                return d.GenericType < t.RowCount && t.IsEmpty(d.GenericType, "ModelName");
            }
        }
        catch (Exception) { }
        return false;
    }

    /// <summary>HiddenFromClients (push the object; pops the reason bits, 0 = shown to players; 0 also for an invalid object).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "HiddenFromClients")]
    static void HiddenCall(Nwnx.NwnxCall n) => n.Push(n.PopObject<GameObject>() is { } o ? HiddenBits(n.World, o) : 0);
}
