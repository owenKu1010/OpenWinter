using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 677 item H (PHB Veil on objects; DrM Perilous Veil; tabletop rules): an object looks like something else while a marker effect on it lasts. A placeable takes another placeables.2da appearance;
/// any object may take another name. A creature that examines or uses it gets one Will save to see through the glamer; one that does knows what it really is, and takes the veil's damage dice (d6) unless
/// its spell resistance holds (which does nothing against seeing through). The others still see the disguise: the engine shows one look to everyone.
/// </summary>
public static class ForkVeil
{
    /// <summary>On the veiled object: its serial number (0 or absent: not veiled).</summary>
    public const string Local = "OW_VEIL";
    /// <summary>On a creature, followed by a veil's serial: 1 it failed to see through, 2 it saw through.</summary>
    public const string TriedPrefix = "OW_VEIL_T_";
    const string DcLocal = "OW_VEIL_DC", LevelLocal = "OW_VEIL_CL", DiceLocal = "OW_VEIL_DICE", CasterLocal = "OW_VEIL_CASTER", LookLocal = "OW_VEIL_LOOK", RealLocal = "OW_VEIL_REAL", NameLocal = "OW_VEIL_NAME",
        RenamedLocal = "OW_VEIL_RENAMED";
    const string Mark = "OW_VEIL";

    public static bool Is(GameObject o) => o.Locals.Ints.GetValueOrDefault(Local) != 0;

    /// <summary>Veils an object (an earlier veil on it ends). <paramref name="look"/> below 0 keeps the appearance, an empty <paramref name="name"/> the name; seconds 0 or less: until removed.</summary>
    public static bool Apply(World w, GameObject target, GameObject? caster, int look, string name, int dc, int casterLevel, int dice, float seconds, int spell = -1)
    {
        if (!ForkRaceGaps.Tabletop(w) || target is not (Placeable or Door or Item)) return false;
        Remove(w, target);
        var talk = w.Resources.Talk;
        var ints = target.Locals.Ints;
        ints[Local] = Random.Shared.Next(1, int.MaxValue);
        ints[DcLocal] = dc;
        ints[LevelLocal] = casterLevel;
        ints[DiceLocal] = Math.Max(0, dice);
        target.Locals.Objects[CasterLocal] = caster?.Id ?? GameObject.InvalidId;
        target.Locals.Strings[RealLocal] = target.DisplayName(talk);
        if (look >= 0 && target is Placeable p)
        {
            ints[LookLocal] = p.Appearance + 1;
            p.Appearance = look;
            WorldObjects.WalkmeshBuilder.Refresh(w, p);
        }
        if (name.Length > 0)
        {
            ints[RenamedLocal] = target.OriginalName == null ? 1 : 2;
            if (target.OriginalName != null) target.Locals.Strings[NameLocal] = target.Name.Resolve(talk);
            target.OriginalName ??= target.Name;
            target.Name = new LocString(name);
        }
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical, Creator = caster?.Id ?? GameObject.InvalidId, SpellId = spell, Tag = Mark };
        e.Ints[0] = 0;   // no icon
        w.System<EffectSystem>().Apply(e, seconds > 0 ? k.Temporary : k.Permanent, target, Math.Max(0, seconds));
        w.MarkChanged(target);
        return true;
    }

    /// <summary>Ends a veil: the object looks and is named as before. False when it had none.</summary>
    public static bool Remove(World w, GameObject target)
    {
        if (!Is(target)) return false;
        var ints = target.Locals.Ints;
        if (ints.TryGetValue(LookLocal, out int look) && target is Placeable p)
        {
            p.Appearance = look - 1;
            WorldObjects.WalkmeshBuilder.Refresh(w, p);
        }
        switch (ints.GetValueOrDefault(RenamedLocal))
        {
            case 1 when target.OriginalName != null: target.Name = target.OriginalName; target.OriginalName = null; break;
            case 2: target.Name = new LocString(target.Locals.Strings.GetValueOrDefault(NameLocal, "")); break;
        }
        foreach (var key in new[] { Local, DcLocal, LevelLocal, DiceLocal, LookLocal, RenamedLocal }) ints.Remove(key);
        target.Locals.Objects.Remove(CasterLocal);
        target.Locals.Strings.Remove(RealLocal);
        target.Locals.Strings.Remove(NameLocal);
        if (target.Effects.Any(e => e.Tag == Mark)) w.System<EffectSystem>().RemoveWhere(target, e => e.Tag == Mark);
        w.MarkChanged(target);
        return true;
    }

    public static bool SawThrough(Creature viewer, GameObject o) => Is(o) && viewer.Locals.Ints.GetValueOrDefault(TriedPrefix + o.Locals.Ints[Local]) == 2;

    /// <summary>A creature examines or uses the object: its one Will save. True when it has just seen through.</summary>
    public static bool Interact(World w, Creature viewer, GameObject o, Func<int, int>? random = null)
    {
        if (!Is(o) || !ForkRaceGaps.Tabletop(w) || o.Locals.Objects.GetValueOrDefault(CasterLocal, GameObject.InvalidId) == viewer.Id) return false;
        string key = TriedPrefix + o.Locals.Ints[Local];
        if (viewer.Locals.Ints.ContainsKey(key)) return false;
        var caster = w.Get(o.Locals.Objects.GetValueOrDefault(CasterLocal, GameObject.InvalidId));
        bool saw = CreatureRules.RollSave(w, viewer, NwRules.SaveWill, o.Locals.Ints.GetValueOrDefault(DcLocal), NwRules.SaveTypeSpell, caster, random) != CreatureRules.SaveFailed;
        viewer.Locals.Ints[key] = saw ? 2 : 1;
        viewer.Locals.Touch(key);
        if (!saw) return false;
        if (viewer.HasPlayer) w.Output?.SendMessage(viewer, "你看穿了幻象：这其实是「" + o.Locals.Strings.GetValueOrDefault(RealLocal, "") + "」。");
        int dice = o.Locals.Ints.GetValueOrDefault(DiceLocal);
        if (dice > 0 && !(caster != null && SpellDefense.ResistanceRoll(w, viewer, caster, o.Locals.Ints.GetValueOrDefault(LevelLocal), -1, feedback: true)))
        {
            int total = 0;
            for (int i = 0; i < dice; i++) total += (random ?? (n => Random.Shared.Next(n)))(6) + 1;
            HitPoints.Damage(w, viewer, caster?.Id ?? GameObject.InvalidId, total, CombatK.DamageMagical);
        }
        return true;
    }

    /// <summary>What the examine window adds for one who has seen through.</summary>
    public static string Note(Creature viewer, GameObject o) => SawThrough(viewer, o) ? "（幻象之下：" + o.Locals.Strings.GetValueOrDefault(RealLocal, "") + "）" : "";

    /// <summary>Once a second: a veil whose effect has run out or was dispelled is taken off.</summary>
    public static void Poll(World w)
    {
        foreach (var area in w.Areas)
            foreach (var o in area.Objects.Where(x => x is not Creature && Is(x) && !x.Effects.Any(e => e.Tag == Mark)).ToList())
                Remove(w, o);
    }

    /// <summary>Veil: pushes the object, the caster, the placeable appearance (-1 keeps it), the name ("" keeps it), the Will DC, the caster level, the damage dice, the seconds, the spell; pops 1 when veiled.</summary>
    [NwnxFunc("OpenWinter", "Veil")]
    static void VeilCall(NwnxCall n)
    {
        int spell = n.PopInt();
        float seconds = n.PopFloat();
        int dice = n.PopInt(), level = n.PopInt(), dc = n.PopInt();
        string name = n.PopString();
        int look = n.PopInt();
        var caster = n.PopObject<GameObject>();
        n.Push(n.PopObject<GameObject>() is { } target && Apply(n.World, target, caster, look, name, dc, level, dice, seconds, spell) ? 1 : 0);
    }

    /// <summary>Unveil: pushes the object; pops 1 when it had a veil.</summary>
    [NwnxFunc("OpenWinter", "Unveil")]
    static void UnveilCall(NwnxCall n) => n.Push(n.PopObject<GameObject>() is { } target && Remove(n.World, target) ? 1 : 0);

    /// <summary>SawThrough: pushes the creature and the object; pops 1 when the creature has seen through its veil.</summary>
    [NwnxFunc("OpenWinter", "SawThrough")]
    static void SawThroughCall(NwnxCall n)
    {
        var o = n.PopObject<GameObject>();
        n.Push(n.PopObject<Creature>() is { } viewer && o != null && SawThrough(viewer, o) ? 1 : 0);
    }
}
