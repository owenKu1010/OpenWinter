using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>
/// OpenWinter's own script functions (NWNXCall "NWNX_OpenWinter"). An engine without them pushes nothing, so a script
/// that pops 0 falls back to what it did before. So 0 always means "an engine without this function": one that answers no
/// pushes something else (2, as HearsVoice does). Names don't start with Set or Get: an engine without the function would
/// store what SetX was given and hand it back from GetX. docs/FORK_API.md lists the functions, variables and tables;
/// ForkApiTests checks that it is complete.
/// </summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Raised by one whenever docs/FORK_API.md gains something scripts may rely on; never lowered. 12 is the homes (HasHome, ClaimHome, EnterHome, SaveHome, LeaveHome,
    /// GiveFurniture) and the template rows they were given.</summary>
    public const int ApiLevel = 118;

    /// <summary>ApiLevel (pops the level, at least 1).</summary>
    [NwnxFunc("OpenWinter", "ApiLevel")]
    static void Level(NwnxCall n) => n.Push(ApiLevel);

    /// <summary>
    /// Supports (push a name; pops 1 supported, 2 not): "HearsVoice" is a function of this plugin, "NWNX_Creature.SetBaseAC"
    /// one of another. A function whose engine behaviour is missing isn't supported.
    /// </summary>
    [NwnxFunc("OpenWinter", "Supports")]
    static void Supports(NwnxCall n) => n.Push(IsSupported(n.PopString()) ? 1 : 2);

    static bool IsSupported(string name)
    {
        int dot = name.IndexOf('.');
        if (dot < 0) return NwnxRegistry.IsImplemented("OpenWinter", name);
        string plugin = "NWNX_" + NwnxRegistry.PluginKey(name[..dot]);
        return CorePlugin.PluginExists(plugin) && NwnxRegistry.IsImplemented(plugin, name[(dot + 1)..]);
    }

    /// <summary>
    /// JumpArc (push the destination location, then the creature; pops the flight time in seconds, 0 if refused):
    /// clients draw the creature flying there in an arc, and it moves there when the flight ends. The creature's
    /// position for the rules changes only then. The destination must be in the creature's area.
    /// </summary>
    [NwnxFunc("OpenWinter", "JumpArc")]
    static void JumpArc(NwnxCall n)
    {
        var o = n.PopObject();
        var dest = n.PopLocation();
        var w = n.World;
        if (o is not Creature { Area: { } area } c || dest.Area != area.Id) { n.Push(0f); return; }
        var from = c.Position;
        var to = dest.Position;
        var flat = new Vector2(to.X - from.X, to.Y - from.Y);
        float distance = flat.Length();
        float duration = Math.Clamp(0.4f + distance * 0.05f, 0.5f, 1.2f);
        float height = Math.Clamp(0.6f + distance * 0.12f, 0.8f, 2.5f);
        float facing = distance > 0.01f ? MathF.Atan2(flat.Y, flat.X) * 180f / MathF.PI : c.FacingDegrees;
        c.FacingDegrees = facing < 0 ? facing + 360f : facing;
        w.Output?.Notify("jump-arc", c, new { to = new[] { to.X, to.Y, to.Z }, duration, height });
        uint id = c.Id;
        var landing = new Location(dest.Area, to, c.FacingDegrees);
        w.After(duration, () =>
        {
            // Gone, dead or taken elsewhere in flight: it does not land.
            if (w.Get(id) is Creature { IsDead: false } flyer && flyer.Area == area) w.Jump(flyer, landing, teleport: false);
        });
        n.Push(duration);
    }

    /// <summary>
    /// NearestTree (push the place, the furthest distance in metres, then which one, 1 the nearest; pops the tree, a
    /// placeable whose appearance fork_trees.2da lists, or OBJECT_INVALID).
    /// </summary>
    [NwnxFunc("OpenWinter", "NearestTree")]
    static void NearestTree(NwnxCall n)
    {
        int nth = n.PopInt();
        float radius = n.PopFloat();
        var trees = ForkTrees.Within(n.World, n.PopLocation(), radius);
        n.PushObject(nth >= 1 && nth <= trees.Count ? trees[nth - 1].Id : GameObject.InvalidId);
    }

    /// <summary>TreesWithin (push the place, then the radius in metres; pops the status, then how many trees).</summary>
    [NwnxFunc("OpenWinter", "TreesWithin")]
    static void TreesWithin(NwnxCall n)
    {
        float radius = n.PopFloat();
        Answer(n, ForkTrees.Within(n.World, n.PopLocation(), radius).Count);
    }

    /// <summary>
    /// SkillBonusFor (push the creature, the skill, then the item the check is about; pops the status, then what the
    /// creature's race adds to a check about that item on top of GetSkillRank: fork_race_skill.2da rows with a Material).
    /// </summary>
    /// <summary>
    /// LanguageUnderstands (push the creature, the fork_language row, then 1 for writing; pops the status, then 1 if
    /// it understands: one it speaks, tongues, comprehend languages; always 1 under classic rules).
    /// </summary>
    [NwnxFunc("OpenWinter", "LanguageUnderstands")]
    static void LanguageUnderstands(NwnxCall n)
    {
        bool written = n.PopInt() != 0;
        int language = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c ? (Progression.ForkLanguages.Understands(n.World, c, language, written) ? 1 : 0) : null);
    }

    /// <summary>LanguageKnown (push the creature, the fork_language row; pops the status, then 1 if it is one it speaks; always 1 under classic rules).</summary>
    [NwnxFunc("OpenWinter", "LanguageKnown")]
    static void LanguageKnown(NwnxCall n)
    {
        int language = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c && (uint)language < Progression.ForkLanguages.MaxLanguages
            ? (Progression.ForkLanguages.Knows(n.World, c, language) ? 1 : 0) : null);
    }

    /// <summary>LanguageLearn (push the creature, the fork_language row; pops the status, then 1 if newly learnt, 0 if it already had it).</summary>
    [NwnxFunc("OpenWinter", "LanguageLearn")]
    static void LanguageLearn(NwnxCall n)
    {
        int language = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c && (uint)language < Progression.ForkLanguages.MaxLanguages
            ? (Progression.ForkLanguages.Teach(c, language) ? 1 : 0) : null);
    }

    /// <summary>LanguageCanTalk (push the speaker, then the listener; pops the status, then 1 if the speaker can make itself understood: a shared language, tongues, telepathy).</summary>
    [NwnxFunc("OpenWinter", "LanguageCanTalk")]
    static void LanguageCanTalk(NwnxCall n)
    {
        var listener = n.PopObject<Creature>();
        Answer(n, n.PopObject<Creature>() is { } c && listener != null ? (Progression.ForkLanguages.CanTalk(n.World, c, listener) ? 1 : 0) : null);
    }

    /// <summary>LanguageForeign (push the fork_language row, then the words; pops what one who doesn't understand that language sees of them).</summary>
    [NwnxFunc("OpenWinter", "LanguageForeign")]
    static void LanguageForeign(NwnxCall n)
    {
        string text = n.PopString();
        int language = n.PopInt();
        n.Push(language >= 0 ? Progression.ForkSpeech.Foreign(n.World, text, language) : text);
    }

    /// <summary>
    /// Bluff (push the liar, the one lied to, then how hard the lie is to believe: 0, 5, 10, 20, -5 if it wants to
    /// believe; pops the status, then 1 if the lie is believed). The liar has lied this round either way.
    /// </summary>
    [NwnxFunc("OpenWinter", "Bluff")]
    static void Bluff(NwnxCall n)
    {
        int doubt = n.PopInt();
        var listener = n.PopObject<Creature>();
        Answer(n, n.PopObject<Creature>() is { } c && listener != null ? (Rules.ForkLies.Bluff(n.World, c, listener, doubt) ? 1 : 0) : null);
    }

    /// <summary>
    /// DetectLie (push the target, then the caster level; pops the status, then 1 if it has lied this round and the
    /// magic gets past glibness (OW_GLIB): discern lies, zone of truth).
    /// </summary>
    [NwnxFunc("OpenWinter", "DetectLie")]
    static void DetectLie(NwnxCall n)
    {
        int casterLevel = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c ? (Rules.ForkLies.Detect(n.World, casterLevel, c) ? 1 : 0) : null);
    }

    /// <summary>HasHead (push the creature; pops the status, then 1 if it has a head to cut off: OW_NO_HEAD, appearance or racialtypes ForkNoHead, oozes have none).</summary>
    [NwnxFunc("OpenWinter", "HasHead")]
    static void HasHead(NwnxCall n) => Answer(n, n.PopObject<Creature>() is { } c ? (ForkRaceGaps.HasHead(n.World, c) ? 1 : 0) : null);

    /// <summary>SawThrough (push the liar, then the listener; pops the status, then 1 if the listener once saw through the liar's bluff and trust has not been won back).</summary>
    [NwnxFunc("OpenWinter", "SawThrough")]
    static void SawThrough(NwnxCall n)
    {
        var listener = n.PopObject<Creature>();
        Answer(n, n.PopObject<Creature>() is { } liar && listener != null ? (Rules.ForkLies.Doubts(liar, listener) ? 1 : 0) : null);
    }

    /// <summary>MarkSawThrough (push the liar, the listener, then 1 to mark that the listener saw through a bluff or feint, 0 to give trust back; pops the status).</summary>
    [NwnxFunc("OpenWinter", "MarkSawThrough")]
    static void MarkSawThrough(NwnxCall n)
    {
        bool mark = n.PopInt() != 0;
        var listener = n.PopObject<Creature>();
        if (n.PopObject<Creature>() is not { } liar || listener == null) { Answer(n, null); return; }
        if (mark) Rules.ForkLies.SawThrough(liar, listener); else Rules.ForkLies.Trust(liar, listener);
        Answer(n, 1);
    }

    /// <summary>HasSubtype (push the creature, then the subtype's name, "Fire"; pops the status, then 1 if it has it: OW_SUBTYPE, racialtypes ForkSubtype, fork_subtype, an elemental's or outsider's appearance).</summary>
    [NwnxFunc("OpenWinter", "HasSubtype")]
    static void HasSubtype(NwnxCall n)
    {
        string subtype = n.PopString();
        Answer(n, n.PopObject<Creature>() is { } c ? (ForkRaceGaps.HasSubtype(n.World, c, subtype) ? 1 : 0) : null);
    }

    /// <summary>Desiccate (push the creature, the damage, then who deals it; pops the status, then the hit points lost). Desiccation damage: no resistance stops it, and it is kept apart for what cures only it.</summary>
    [NwnxFunc("OpenWinter", "Desiccate")]
    static void Desiccate(NwnxCall n)
    {
        var by = n.PopObject<GameObject>();
        int amount = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c ? ForkDesiccation.Deal(n.World, c, by?.Id ?? c.Id, amount) : null);
    }

    /// <summary>CureDesiccation (push the creature, then the most to cure; pops the status, then the hit points restored: desiccation damage only).</summary>
    [NwnxFunc("OpenWinter", "CureDesiccation")]
    static void CureDesiccation(NwnxCall n)
    {
        int amount = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c ? ForkDesiccation.Cure(n.World, c, amount) : null);
    }

    [NwnxFunc("OpenWinter", "SkillBonusFor")]
    static void SkillBonusFor(NwnxCall n)
    {
        var item = n.PopObject<Item>();
        int skill = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c && item != null ? ForkRaceSkill.Bonus(n.World, c, skill, item) : null);
    }

    /// <summary>
    /// SizeChange (push the creature, +1 or -1, the seconds, and optionally the caster and its caster level; pops 1 done,
    /// 2 it can't be (not a creature, polymorphed, no such size), 3 the opposite change was on it and both ended).
    /// </summary>
    [NwnxFunc("OpenWinter", "SizeChange")]
    static void SizeChange(NwnxCall n)
    {
        int level = 0;
        uint caster = GameObject.InvalidId;
        if (n.Args.Peek()?.Type == NwnxType.Int)                           // the caster and its level were pushed after the seconds
        {
            level = n.PopInt();
            caster = n.PopObject()?.Id ?? GameObject.InvalidId;
        }
        float seconds = n.PopFloat();
        int step = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkSizeChange.Change(n.World, c, step, seconds, caster, level) : ForkSizeChange.NotApplicable);
    }

    /// <summary>
    /// TempSpellLike (push the creature, the spells.2da row, the uses, the seconds, and optionally the caster level and a
    /// source name; pops 1 granted, 2 not a creature or nothing to grant): that many ready uses of the spell-like ability
    /// until the time is up (<see cref="ForkTempSpellLike"/>). Caster level 0: the creature's hit dice.
    /// </summary>
    [NwnxFunc("OpenWinter", "TempSpellLike")]
    static void TempSpellLike(NwnxCall n)
    {
        string source = "";
        int level = 0;
        if (n.Args.Peek()?.Type == NwnxType.String) source = n.PopString();   // pushed last, so popped first
        if (n.Args.Peek()?.Type == NwnxType.Int) level = n.PopInt();
        float seconds = n.PopFloat();
        int uses = n.PopInt(), spell = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkTempSpellLike.Give(n.World, c, spell, uses, seconds, level, source) : ForkTempSpellLike.NotApplicable);
    }

    /// <summary>
    /// NoAir (push the creature, then the seconds; pops 1 done, 2 not applicable: not a creature, or one that doesn't breathe
    /// air): request 411, for that long nothing can be breathed where the creature is (a slime cloud). It holds its breath
    /// twice its Constitution in rounds, then suffocates by the checks of an area with OW_NO_AIR (<see cref="SwimmingSystem.NoAir"/>).
    /// Seconds 0 or less: it breathes again.
    /// </summary>
    [NwnxFunc("OpenWinter", "NoAir")]
    static void NoAir(NwnxCall n)
    {
        float seconds = n.PopFloat();
        n.Push(n.PopObject<Creature>() is { } c ? SwimmingSystem.NoAir(n.World, c, seconds) : SwimmingSystem.NoAirNotApplicable);
    }

    /// <summary>
    /// TempAbility (push the creature, the spells.2da row, the uses per round, the seconds, the caster level (0: its hit
    /// dice) and a source name; pops 1 granted, 2 not a creature or nothing to grant): 接口 242, uses that are ready again
    /// every round, each a swift action (<see cref="ForkTempSpellLike.GiveEachRound"/>). EndTempSpellLike ends them too.
    /// </summary>
    [NwnxFunc("OpenWinter", "TempAbility")]
    static void TempAbility(NwnxCall n)
    {
        string source = n.PopString();
        int level = n.PopInt();
        float seconds = n.PopFloat();
        int uses = n.PopInt(), spell = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkTempSpellLike.GiveEachRound(n.World, c, spell, uses, seconds, level, source) : ForkTempSpellLike.NotApplicable);
    }

    /// <summary>EndTempSpellLike (push the creature, then the source name, "" for all; pops the status, then how many granted uses were taken off).</summary>
    [NwnxFunc("OpenWinter", "EndTempSpellLike")]
    static void EndTempSpellLike(NwnxCall n)
    {
        string source = n.PopString();
        Answer(n, n.PopObject<Creature>() is { } c ? ForkTempSpellLike.End(n.World, c, source) : null);
    }

    /// <summary>
    /// Light (push the creature, bright feet, shadowy feet, colour 0xRRGGBB, source; pops 1 done, 2 not a creature): the
    /// creature's own light from that source, replaced if set again, both feet 0 to take it away (<see cref="ForkLight"/>).
    /// </summary>
    [NwnxFunc("OpenWinter", "Light")]
    static void Light(NwnxCall n)
    {
        string source = n.PopString();
        int rgb = n.PopInt(), shadowy = n.PopInt(), bright = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkLight.Set(n.World, c, bright, shadowy, rgb, source) : 2);
    }

    /// <summary>
    /// RaceOverlay (push the creature, then the racialtypes.2da row; pops 1 done, 2 not a creature, classic rules or it
    /// has one already, -1 no such row). It can't be undone.
    /// </summary>
    [NwnxFunc("OpenWinter", "RaceOverlay")]
    static void RaceOverlay(NwnxCall n)
    {
        int race = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkRaceOverlay.Lay(n.World, c, race) : 2);
    }
}
