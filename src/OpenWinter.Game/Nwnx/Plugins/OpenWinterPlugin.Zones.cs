using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>接口 260、262、263: zones of truth, zones of light, and what one creature takes a thing for.</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>TruthAreaOfEffect (push the effect, the DC, the save 1–3, the save type; pops OW_YES then the marked effect, or OW_NO).</summary>
    [NwnxFunc("OpenWinter", "TruthAreaOfEffect")]
    static void TruthAreaOfEffect(NwnxCall n)
    {
        int saveType = n.PopInt(), save = n.PopInt(), dc = n.PopInt();
        var e = n.PopEffect();
        if (e != null && Rules.ForkTruthZones.Truth(e, dc, save, saveType) is { } marked)
        {
            n.Push(new NwnxValue(NwnxType.Effect, marked));
            n.Push(1);
        }
        else n.Push(2);
    }

    /// <summary>TruthZoneResistance (push the effect, the caster level, the spell or power row or -1; pops OW_YES then the effect marked so that each who comes in rolls spell resistance first, or OW_NO). 接口 260, 追加五.</summary>
    [NwnxFunc("OpenWinter", "TruthZoneResistance")]
    static void TruthZoneResistance(NwnxCall n)
    {
        int spell = n.PopInt(), level = n.PopInt();
        var e = n.PopEffect();
        if (e != null && level > 0) { n.Push(new NwnxValue(NwnxType.Effect, Rules.ForkTruthZones.Resistible(e, level, spell))); n.Push(1); }
        else n.Push(2);
    }

    /// <summary>TruthZoneHolds (push the area of effect, the creature; pops OW_YES it failed the zone's save and can't lie, OW_NO otherwise).</summary>
    [NwnxFunc("OpenWinter", "TruthZoneHolds")]
    static void TruthZoneHolds(NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        if (n.PopObject() is not AreaOfEffect { TruthDC: > 0 } aoe || c == null) { n.Push(2); return; }
        if (aoe.Inside.Contains(c.Id)) Rules.ForkTruthZones.Entered(n.World, aoe, c.Id);
        n.Push(aoe.TruthHeld.Contains(c.Id) ? 1 : 2);
    }

    /// <summary>LightAreaOfEffect (push the effect, the light in percent 0–300; pops OW_YES then the marked effect, or OW_NO).</summary>
    [NwnxFunc("OpenWinter", "LightAreaOfEffect")]
    static void LightAreaOfEffect(NwnxCall n)
    {
        int percent = n.PopInt();
        var e = n.PopEffect();
        if (e != null && Rules.ForkAreaLight.Light(e, percent) is { } marked)
        {
            n.Push(new NwnxValue(NwnxType.Effect, marked));
            n.Push(1);
        }
        else n.Push(2);
    }

    /// <summary>AreaLight (push the area of effect, the light in percent 0–300 or -1 for none; pops OW_YES, or OW_NO).</summary>
    [NwnxFunc("OpenWinter", "AreaLight")]
    static void AreaLight(NwnxCall n)
    {
        int percent = n.PopInt();
        n.Push(n.PopObject() is AreaOfEffect aoe && Rules.ForkAreaLight.Set(n.World, aoe, percent) ? 1 : 2);
    }

    /// <summary>LightAt (push the area, x, y, z; pops the light there in percent, 100 where nothing changes it).</summary>
    [NwnxFunc("OpenWinter", "LightAt")]
    static void LightAt(NwnxCall n)
    {
        float z = n.PopFloat(), y = n.PopFloat(), x = n.PopFloat();
        n.Push(Rules.ForkAreaLight.At(n.World, n.PopObject() as Areas.Area, new System.Numerics.Vector3(x, y, z)));
    }

    /// <summary>
    /// SeenAs (push the observer, the thing, the appearance row or -1, the name or "", the size in percent or 0, open
    /// 1 / shut 0 / -1; pops OW_YES, or OW_NO). All four left at "its own" makes the observer see it as it is.
    /// </summary>
    [NwnxFunc("OpenWinter", "SeenAs")]
    static void SeenAs(NwnxCall n)
    {
        int open = n.PopInt(), scale = n.PopInt();
        string name = n.PopString();
        int appearance = n.PopInt();
        var thing = n.PopObject();
        n.Push(n.PopObject<Creature>() is { } observer && thing != null
            && Rules.ForkSeenAs.Set(n.World, observer, thing, appearance, name, scale, open) ? 1 : 2);
    }

    /// <summary>SenseAs (push the observer, the thing, the sense 1 hearing 2 smell 3 touch, the text or "" to take it away; pops OW_YES, or OW_NO). 接口 263, 追加五.</summary>
    [NwnxFunc("OpenWinter", "SenseAs")]
    static void SenseAs(NwnxCall n)
    {
        string text = n.PopString();
        int sense = n.PopInt();
        var thing = n.PopObject();
        n.Push(n.PopObject<Creature>() is { } observer && thing != null && Rules.ForkSeenAs.SetSense(n.World, observer, thing, sense, text) ? 1 : 2);
    }

    /// <summary>SenseAsWhat (push the observer, the thing, the sense 1–3; pops what the observer takes it to sound, smell or feel like, "" when it senses it truly).</summary>
    [NwnxFunc("OpenWinter", "SenseAsWhat")]
    static void SenseAsWhat(NwnxCall n)
    {
        int sense = n.PopInt();
        var thing = n.PopObject();
        n.Push(n.PopObject<Creature>() is { } observer && thing != null ? Rules.ForkSeenAs.Sense(n.World, observer.Id, thing.Id, sense) : "");
    }

    /// <summary>SeenAsClear (push the observer, the thing or OBJECT_INVALID for everything; pops how many were cleared).</summary>
    [NwnxFunc("OpenWinter", "SeenAsClear")]
    static void SeenAsClear(NwnxCall n)
    {
        var thing = n.PopObject();
        n.Push(n.PopObject<Creature>() is { } observer ? Rules.ForkSeenAs.Clear(n.World, observer, thing) : 0);
    }

    /// <summary>SeenAsWhat (push the observer, the thing, what: 0 appearance, 1 size percent, 2 open; pops the value, -1 as it is (0 for size)).</summary>
    [NwnxFunc("OpenWinter", "SeenAsWhat")]
    static void SeenAsWhat(NwnxCall n)
    {
        int what = n.PopInt();
        var thing = n.PopObject();
        var seen = n.PopObject<Creature>() is { } observer && thing != null ? Rules.ForkSeenAs.Of(n.World, observer.Id, thing.Id) : null;
        n.Push(what switch { 0 => seen?.Appearance ?? -1, 1 => seen?.ScalePercent ?? 0, 2 => seen?.Open ?? -1, _ => -1 });
    }

    /// <summary>SeenAsName (push the observer, the thing; pops the false name, "" when it sees the true one).</summary>
    [NwnxFunc("OpenWinter", "SeenAsName")]
    static void SeenAsName(NwnxCall n)
    {
        var thing = n.PopObject();
        n.Push(n.PopObject<Creature>() is { } observer && thing != null ? Rules.ForkSeenAs.Of(n.World, observer.Id, thing.Id)?.Name ?? "" : "");
    }
}
