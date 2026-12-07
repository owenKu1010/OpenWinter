using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>
    /// SpellEmitter (push the caster, the creature or placeable its spells come out of, how many spells, the seconds
    /// it lasts or 0, 1 when the emitter's own senses find the target, a tag; pops 1, or 2 when refused): names the
    /// caster's emitter (Rules.ForkSpellEmitter), in place of any it had.
    /// </summary>
    [NwnxFunc("OpenWinter", "SpellEmitter")]
    static void SpellEmitter(NwnxCall n)
    {
        string tag = n.PopString();
        bool senses = n.PopInt() != 0;
        float seconds = n.PopFloat();
        int uses = n.PopInt();
        var emitter = n.PopObject();
        var caster = n.PopObject();
        n.Push(caster != null && emitter != null && Rules.ForkSpellEmitter.Set(n.World, caster, emitter, uses, seconds, senses, tag) ? 1 : 2);
    }

    /// <summary>SpellEmitterOf (push the caster; pops the status, then the spells left, the tag and the emitter): the caster's emitter; status 2 with none.</summary>
    [NwnxFunc("OpenWinter", "SpellEmitterOf")]
    static void SpellEmitterOf(NwnxCall n)
    {
        var ch = n.PopObject() is { } caster ? Rules.ForkSpellEmitter.Get(n.World, caster) : null;
        n.PushObject(ch?.Emitter ?? GameObject.InvalidId);
        n.Push(ch?.Tag ?? "");
        n.Push(ch?.Uses ?? 0);
        n.Push(ch != null ? 1 : 2);
    }

    /// <summary>SpellEmitterEnd (push the caster, a tag or ""; pops 1 when one ended, 2 otherwise).</summary>
    [NwnxFunc("OpenWinter", "SpellEmitterEnd")]
    static void SpellEmitterEnd(NwnxCall n)
    {
        string tag = n.PopString();
        n.Push(n.PopObject() is { } caster && Rules.ForkSpellEmitter.Clear(n.World, caster, tag) ? 1 : 2);
    }

    /// <summary>HeldCharge (push the holder; pops the status, then the spell, the tag and the caster): the touch spell the holder holds the charge of; status 2 with none.</summary>
    [NwnxFunc("OpenWinter", "HeldCharge")]
    static void HeldCharge(NwnxCall n)
    {
        var c = n.PopObject() is { } holder ? Rules.ForkSpellEmitter.Held(n.World, holder) : null;
        n.PushObject(c?.Caster ?? GameObject.InvalidId);
        n.Push(c?.Tag ?? "");
        n.Push(c?.Info.SpellId ?? -1);
        n.Push(c != null ? 1 : 2);
    }

    /// <summary>
    /// HeldChargeEnd (push the holder, the creature it touches or OBJECT_INVALID; pops 1 when done, 2 otherwise): with
    /// a target the held spell takes effect on it, without one the charge is lost.
    /// </summary>
    [NwnxFunc("OpenWinter", "HeldChargeEnd")]
    static void HeldChargeEnd(NwnxCall n)
    {
        var target = n.PopObject();
        var holder = n.PopObject();
        n.Push(holder != null && (target != null ? Rules.ForkSpellEmitter.Deliver(n.World, holder, target) : Rules.ForkSpellEmitter.Drop(n.World, holder)) ? 1 : 2);
    }
}

public static partial class OpenWinterPlugin
{
    /// <summary>LongCastLeft (push the caster; pops the status, then the seconds its long casting still takes, 0 with none): Rules.ForkCastTimes.</summary>
    [NwnxFunc("OpenWinter", "LongCastLeft")]
    static void LongCastLeft(NwnxCall n) =>
        Answer(n, n.PopObject<Creature>() is { } c ? (int)MathF.Ceiling(Rules.ForkCastTimes.Casting(c)?.LongLeft ?? 0f) : null);

    /// <summary>
    /// LongCastSkip (push the caster, 1 to pass it whatever the table and the players say; pops 1 when the time was
    /// passed, 2 when refused): the rest of the caster's long casting passes at once and the module's clock moves on.
    /// </summary>
    [NwnxFunc("OpenWinter", "LongCastSkip")]
    static void LongCastSkip(NwnxCall n)
    {
        bool force = n.PopInt() != 0;
        n.Push(n.PopObject<Creature>() is { } c && Rules.ForkCastTimes.Skip(n.World, c, force) ? 1 : 2);
    }
}

public static partial class OpenWinterPlugin
{
    /// <summary>
    /// ContingencyStore (push the creature, a tag, the spell, the condition and its number, the seconds it keeps or
    /// 0, the caster level or 0, the DC or 0, the metamagic, the class or -1, the spell level or -1, the area of the
    /// place it goes to or OBJECT_INVALID for the creature itself, and the point; pops 1, or 2 when refused): stores
    /// a spell the engine lets off when the condition comes true (Rules.ForkContingency), in place of one of the tag.
    /// </summary>
    [NwnxFunc("OpenWinter", "ContingencyStore")]
    static void ContingencyStore(NwnxCall n)
    {
        var point = n.PopVector();
        var area = n.PopObject();
        int spellLevel = n.PopInt(), cls = n.PopInt(), meta = n.PopInt(), dc = n.PopInt(), casterLevel = n.PopInt();
        float seconds = n.PopFloat();
        int value = n.PopInt(), condition = n.PopInt(), spell = n.PopInt();
        string tag = n.PopString();
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        var e = new Rules.ForkContingency.Entry
        {
            Tag = tag, Spell = spell, Class = cls, SpellLevel = spellLevel, CasterLevel = casterLevel, SaveDC = dc, MetaMagic = meta,
            Condition = condition, Value = value, AtPlace = area is Areas.Area, Area = area?.Id ?? GameObject.InvalidId, Position = point,
        };
        n.Push(Rules.ForkContingency.Store(n.World, c, e, seconds) ? 1 : 2);
    }

    /// <summary>
    /// ContingencyInfo (push the creature, a tag, what: Spell, CasterLevel, SaveDC, MetaMagic, Class, SpellLevel,
    /// Condition, Value, Left (seconds, 0 for no limit); pops the status, then the number): the spell stored under
    /// the tag; status 2 with none.
    /// </summary>
    [NwnxFunc("OpenWinter", "ContingencyInfo")]
    static void ContingencyInfo(NwnxCall n)
    {
        string what = n.PopString(), tag = n.PopString();
        var e = n.PopObject<Creature>() is { } c ? Rules.ForkContingency.Get(n.World, c, tag) : null;
        Answer(n, e == null ? null : what.ToLowerInvariant() switch
        {
            "spell" => e.Spell, "casterlevel" => e.CasterLevel, "savedc" => e.SaveDC, "metamagic" => e.MetaMagic, "class" => e.Class,
            "spelllevel" => e.SpellLevel, "condition" => e.Condition, "value" => e.Value,
            "left" => e.Until > 0 ? Math.Max(1, (int)Math.Ceiling(e.Until - n.World.GameTime)) : 0,
            _ => null,
        });
    }

    /// <summary>ContingencyEnd (push the creature, a tag or "" for all; pops 1 when one was lost, 2 otherwise).</summary>
    [NwnxFunc("OpenWinter", "ContingencyEnd")]
    static void ContingencyEnd(NwnxCall n)
    {
        string tag = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && Rules.ForkContingency.Clear(c, tag) ? 1 : 2);
    }

    /// <summary>ContingencyFire (push the creature, a tag; pops 1 when the spell went off, 2 otherwise): lets the stored spell off now.</summary>
    [NwnxFunc("OpenWinter", "ContingencyFire")]
    static void ContingencyFire(NwnxCall n)
    {
        string tag = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && Rules.ForkContingency.Fire(n.World, c, tag) ? 1 : 2);
    }
}

public static partial class OpenWinterPlugin
{
    /// <summary>
    /// PowerPointsOf (push the creature and what: 0 the points left, 1 the most it can have, 2 those that need no
    /// manifesting class, 3 its highest manifester level (接口 197), 4 the caster level bonus the OW_CL_BONUS effects give now, 5 the manifester level bonus of OW_PSI_ML_BONUS (212); pops the number and 1, or 2 for no creature): the
    /// fork's psionics (tabletop rules).
    /// </summary>
    [NwnxFunc("OpenWinter", "PowerPointsOf")]
    static void PowerPointsOf(NwnxCall n)
    {
        int what = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c
            ? what switch { 1 => Rules.ForkPsionics.MaxPoints(n.World, c), 2 => Rules.ForkPsionics.InnatePoints(n.World, c),
                3 => Rules.ForkPsionics.HighestManifesterLevel(n.World, c),
                4 => Rules.ForkLevelBoost.Caster(c), 5 => Rules.ForkLevelBoost.Manifester(c), _ => Rules.ForkPsionics.PointsLeft(n.World, c) }
            : null);
    }

    /// <summary>DeadRounds (push the creature; pops the whole rounds since it died, -1 alive, and 1; or 2 for no creature). 接口 197.</summary>
    [NwnxFunc("OpenWinter", "DeadRounds")]
    static void DeadRounds(NwnxCall n) =>
        Answer(n, n.PopObject<Creature>() is { } c ? Rules.HitPoints.DeadRounds(n.World, c) : null);

    /// <summary>
    /// PowerPointsSpend (push the creature and the points; pops 1 when taken, 2 when it has too few and none were
    /// taken): spends power points from a script (a racial psi-like ability, a psionic feat). A negative number gives
    /// that many spent points back.
    /// </summary>
    [NwnxFunc("OpenWinter", "PowerPointsSpend")]
    static void PowerPointsSpend(NwnxCall n)
    {
        int points = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        if (points < 0) { Rules.ForkPsionics.GiveBack(c, -points); n.Push(1); return; }
        n.Push(Rules.ForkPsionics.Spend(n.World, c, points) ? 1 : 2);
    }

    /// <summary>
    /// PowerPointsDrain (push the victim, the taker (invalid: the points are only lost), the points and the seconds temporary
    /// points last; pops the points taken and 1, or 2 for no victim; request 396): takes power points from a creature and gives
    /// them to another, spent points first, the rest as temporary points.
    /// </summary>
    [NwnxFunc("OpenWinter", "PowerPointsDrain")]
    static void PowerPointsDrain(NwnxCall n)
    {
        float seconds = n.PopFloat();
        int points = n.PopInt();
        var taker = n.PopObject<Creature>();
        if (n.PopObject<Creature>() is not { } victim) { Answer(n, null); return; }
        Answer(n, Rules.ForkPsionics.Drain(n.World, victim, taker, points, seconds));
    }

    /// <summary>
    /// PsionicFocus (push the creature and what to do: 0 ask, 1 expend, 2 gain without a check, 3 gain by the
    /// Concentration check against DC 20, 4 lose it unpaid; pops 1 for focused / expended / gained / lost, else 2).
    /// </summary>
    [NwnxFunc("OpenWinter", "PsionicFocus")]
    static void PsionicFocusCall(NwnxCall n)
    {
        int what = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        bool yes = what switch
        {
            1 => Rules.PsionicFocus.Expend(n.World, c),
            2 => Rules.PsionicFocus.Gain(n.World, c),
            3 => Rules.PsionicFocus.Meditate(n.World, c),
            4 => Rules.PsionicFocus.Lose(c, n.World),
            _ => Rules.PsionicFocus.Has(c),
        };
        n.Push(yes ? 1 : 2);
    }

    /// <summary>
    /// NullField (push the object, the kind (0 none, 1 magic, 2 psionics, 3 both) and the radius in feet): makes the
    /// object a place where magic or psionics fail, or ends it.
    /// </summary>
    [NwnxFunc("OpenWinter", "NullField")]
    static void NullFieldSet(NwnxCall n)
    {
        float feet = n.PopFloat();
        int kind = n.PopInt();
        if (n.PopObject<GameObject>() is { } source) Rules.NullField.Set(n.World, source, kind, feet);
    }

    /// <summary>
    /// SpellRange (push the creature, the spell and the caster level, -1 for the creature's highest; pops the range in
    /// metres it casts that spell at: fork_spellrange or the tabletop close/medium/long ranges, else ranges.2da).
    /// </summary>
    [NwnxFunc("OpenWinter", "SpellRange")]
    static void SpellRangeOf(NwnxCall n)
    {
        int level = n.PopInt();
        int spell = n.PopInt();
        var c = n.PopObject<Creature>();
        if (level < 0 && c != null) level = c.Classes.Select(k => Rules.CreatureRules.CasterLevel(n.World, c, k.Class)).DefaultIfEmpty(0).Max();
        n.Push(Spells.SpellTable.Range(n.World, spell, c, level));
    }

    /// <summary>
    /// SpellDurationPercent (push the creature and the spell; pops the percent its fork_magic DURATION rows add to the
    /// duration of that spell, 0 for none).
    /// </summary>
    [NwnxFunc("OpenWinter", "SpellDurationPercent")]
    static void SpellDurationPercent(NwnxCall n)
    {
        int spell = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? Rules.CreatureRules.ForkMagicBonus(n.World, c, Rules.CreatureRules.MagicDuration, spell) : 0);
    }

    /// <summary>InNullField (push the creature and the kind: 1 magic, 2 psionics; pops 1 when that fails where it stands, else 2).</summary>
    [NwnxFunc("OpenWinter", "InNullField")]
    static void InNullField(NwnxCall n)
    {
        int kind = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && (kind == 2 ? Rules.NullField.Psionic(n.World, c) : Rules.NullField.Magic(n.World, c)) ? 1 : 2);
    }

    /// <summary>
    /// Place (push the creature, what, an index, a name and a location; what: 0 count, 1 add under the name, 2 remove
    /// the index, 3 pick the index, 4 the picked index. Pops the number, the place's name and its location (of the
    /// index asked, added or picked; invalid when its area is not in the module), then 1, or 2 for no creature).
    /// </summary>
    [NwnxFunc("OpenWinter", "Place")]
    static void PlaceCall(NwnxCall n)
    {
        var at = n.PopLocation();
        string name = n.PopString();
        int index = n.PopInt(), what = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        int answer = what switch
        {
            1 => index = Rules.ForkPlaces.Add(n.World, c, name, at),
            2 => Rules.ForkPlaces.Remove(c, index) ? 1 : 0,
            3 => Rules.ForkPlaces.Pick(c, index) ? 1 : 0,
            4 => index = Rules.ForkPlaces.Picked(c),
            _ => Rules.ForkPlaces.List(c).Count,
        };
        var list = Rules.ForkPlaces.List(c);
        bool has = what != 2 && index >= 0 && index < list.Count;
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Location, has ? Rules.ForkPlaces.Where(n.World, list[index]) : Location.Invalid));
        n.Push(has ? list[index].Name : "");
        n.Push(answer);
        n.Push(1);
    }

    /// <summary>
    /// PlaceFamiliar (push the creature, the index (-1: the chosen place) and a new familiarity (-1: only ask); pops the
    /// familiarity 0 very familiar to 3 viewed once, -1 for no such place, then 1; 2 for no creature).
    /// </summary>
    [NwnxFunc("OpenWinter", "PlaceFamiliar")]
    static void PlaceFamiliar(NwnxCall n)
    {
        int set = n.PopInt(), index = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        if (index < 0) index = Rules.ForkPlaces.Picked(c);
        n.Push(Rules.ForkPlaces.Familiarity(c, index, set));
        n.Push(1);
    }

    /// <summary>
    /// TeleportRoll (push a familiarity 0 very familiar, 1 studied carefully, 2 seen casually, 3 viewed once, 4 a false
    /// destination; pops the outcome 0 on target, 1 off target, 2 a similar area, 3 never left as a mishap is rolled
    /// again; then the number of mishaps and the damage each traveller takes; then 1). The classic rules: on target.
    /// </summary>
    [NwnxFunc("OpenWinter", "TeleportRoll")]
    static void TeleportRoll(NwnxCall n)
    {
        var (outcome, mishaps, damage) = Rules.ForkTeleport.Settle(n.World.System<Combat.CombatSystem>().Dice, n.PopInt(), n.World.ClassicRules);
        n.Push(damage);
        n.Push(mishaps);
        n.Push(outcome);
        n.Push(1);
    }

    /// <summary>
    /// TeleportOffset (push the trip in miles; pops the step in metres to add to where it was aimed (a random
    /// one of eight directions, 2d10 multiplied percent of the trip), the percent, then 1). Asked, it rolls under both
    /// rule sets; the script decides whether it asks.
    /// </summary>
    [NwnxFunc("OpenWinter", "TeleportOffset")]
    static void TeleportOffset(NwnxCall n)
    {
        var (percent, step) = Rules.ForkTeleport.OffTargetStep(n.World.System<Combat.CombatSystem>().Dice, n.PopFloat());
        n.Push(percent);
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Vector, step));
        n.Push(1);
    }

    /// <summary>PlaneShiftMiles (pops how far from where it was aimed a plane shift lands, five percentile dice, 5–500; 0 under the classic rules; then 1).</summary>
    [NwnxFunc("OpenWinter", "PlaneShiftMiles")]
    static void PlaneShiftMiles(NwnxCall n)
    {
        n.Push(Rules.ForkTeleport.PlaneShiftMiles(n.World.System<Combat.CombatSystem>().Dice, n.World.ClassicRules));
        n.Push(1);
    }

    /// <summary>IsPsionic (push the creature; pops 1 for a psionic creature, else 2).</summary>
    [NwnxFunc("OpenWinter", "IsPsionic")]
    static void IsPsionic(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && Rules.ForkPsionics.IsPsionic(n.World, c) ? 1 : 2);

    /// <summary>
    /// PowerChoose (push the creature, the power's spell and the value; pops 1, or 2 when the power has no such
    /// choice): what the creature manifests that power with from now on (fork_powers.2da Choices).
    /// </summary>
    [NwnxFunc("OpenWinter", "PowerChoose")]
    static void PowerChoose(NwnxCall n)
    {
        int value = n.PopInt(), spell = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && Rules.ForkPsionics.Choose(n.World, c, spell, value) ? 1 : 2);
    }
    /// <summary>Concentrate (push the creature, tag, spell, spell level, round script, lingering rounds; pops 1 when it is kept up, 0 under the classic rules or with no tag).</summary>
    [NwnxFunc("OpenWinter", "Concentrate")]
    static void Concentrate(NwnxCall n)
    {
        int linger = n.PopInt();
        string script = n.PopString();
        int level = n.PopInt(), spell = n.PopInt();
        string tag = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && Rules.ForkConcentration.Begin(n.World, c, tag, spell, level, script, linger) ? 1 : 0);
    }

    /// <summary>ConcentrationTag (push the creature; pops the tag of the spell it keeps up, "" for none).</summary>
    [NwnxFunc("OpenWinter", "ConcentrationTag")]
    static void ConcentrationTag(NwnxCall n) => n.Push(n.PopObject<GameObject>() is { } c ? Rules.ForkConcentration.Current(c)?.Tag ?? "" : "");

    /// <summary>ConcentrationSpell (push the creature; pops the spell it keeps up, -1 for none).</summary>
    [NwnxFunc("OpenWinter", "ConcentrationSpell")]
    static void ConcentrationSpell(NwnxCall n) => n.Push(n.PopObject<GameObject>() is { } c ? Rules.ForkConcentration.Current(c)?.Spell ?? -1 : -1);

    /// <summary>EndConcentration (push the creature; pops 1 when it kept something up).</summary>
    [NwnxFunc("OpenWinter", "EndConcentration")]
    static void EndConcentration(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c && Rules.ForkConcentration.End(n.World, c) ? 1 : 0);

    /// <summary>TakeOverConcentration (push the taker, then the creature keeping it up; pops 1 when taken over).</summary>
    [NwnxFunc("OpenWinter", "TakeOverConcentration")]
    static void TakeOverConcentration(NwnxCall n)
    {
        var from = n.PopObject<Creature>();
        var taker = n.PopObject<Creature>();
        n.Push(taker != null && from != null && Rules.ForkConcentration.TakeOver(n.World, taker, from, reclaimable: true) ? 1 : 0);
    }
    /// <summary>
    /// CastAs (push the caster, spell, target object (invalid: the location), location, caster level, class (-1: none),
    /// spell level (-1: the class list's, else innate), save DC (0 or less: the usual one), seconds (0 or less: the spell's own); pops 1 when it goes off): a copy of the spell, cast at once for
    /// nothing (Rules.ForkCastAs, 接口 259).
    /// </summary>
    [NwnxFunc("OpenWinter", "CastAs")]
    static void CastAs(NwnxCall n)
    {
        float seconds = n.PopFloat();
        int dc = n.PopInt(), level = n.PopInt(), cls = n.PopInt(), cl = n.PopInt();
        var at = n.PopLocation();
        var target = n.PopObject();
        int spell = n.PopInt();
        var caster = n.PopObject();
        n.Push(caster != null && Rules.ForkCastAs.Cast(n.World, caster, spell, target is Areas.Area ? null : target, at, cl, cls, level, dc, seconds) ? 1 : 0);
    }

    /// <summary>
    /// TelepathyLink (push one creature, the other, the seconds (0 or less: end both their links); pops 1 when done):
    /// what either says reaches the other wherever it is (Rules.ForkTelepathyLink, 接口 258).
    /// </summary>
    [NwnxFunc("OpenWinter", "TelepathyLink")]
    static void TelepathyLink(NwnxCall n)
    {
        float seconds = n.PopFloat();
        var b = n.PopObject<Creature>();
        var a = n.PopObject<Creature>();
        n.Push(n.World.System<Rules.ForkTelepathyLink>().Link(a, b, seconds) ? 1 : 0);
    }

    /// <summary>MindLink (push one creature, the other, 1 link or 0 unlink; pops 1 when done): a psionic mind link kept in both creatures' locals (Rules.ForkMindLink, request 421).</summary>
    [NwnxFunc("OpenWinter", "MindLink")]
    static void MindLink(NwnxCall n)
    {
        bool on = n.PopInt() != 0;
        var b = n.PopObject<Creature>();
        var a = n.PopObject<Creature>();
        n.Push(Rules.ForkMindLink.Set(a, b, on) ? 1 : 0);
    }

    /// <summary>TelepathyPartner (push the creature; pops the one at the other end of its telepathic link, or invalid).</summary>
    [NwnxFunc("OpenWinter", "TelepathyPartner")]
    static void TelepathyPartner(NwnxCall n) =>
        n.PushObject(n.PopObject() is { } c && Rules.ForkTelepathyLink.Partner(n.World, c) is { } o ? o.Id : GameObject.InvalidId);

    /// <summary>PsicrystalBond (push the psicrystal, its master (invalid: break the bond); pops 1 when done): Rules.ForkPsicrystal, 接口 257.</summary>
    [NwnxFunc("OpenWinter", "PsicrystalBond")]
    static void PsicrystalBond(NwnxCall n)
    {
        var master = n.PopObject<Creature>();
        n.Push(n.PopObject<Creature>() is { } crystal && Rules.ForkPsicrystal.Bond(n.World, crystal, master) ? 1 : 0);
    }

    /// <summary>PsicrystalOf (push a creature; pops its psicrystal if it is a master, its master if it is a psicrystal, else invalid).</summary>
    [NwnxFunc("OpenWinter", "PsicrystalOf")]
    static void PsicrystalOf(NwnxCall n) =>
        n.PushObject(n.PopObject<Creature>() is { } c && (Rules.ForkPsicrystal.Of(n.World, c) ?? Rules.ForkPsicrystal.MasterOf(n.World, c)) is { } o ? o.Id : GameObject.InvalidId);

    /// <summary>PsicrystalConcentrate (push the master; pops 1 when its psicrystal took over what it kept up).</summary>
    [NwnxFunc("OpenWinter", "PsicrystalConcentrate")]
    static void PsicrystalConcentrate(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } m && Rules.ForkPsicrystal.Concentrate(n.World, m) ? 1 : 0);

    /// <summary>ActNext (push the creature, 1 or 0 to take it back; pops 1, or 0: no creature). It acts first next round (接口 256).</summary>
    [NwnxFunc("OpenWinter", "ActNext")]
    static void ActNext(NwnxCall n)
    {
        bool on = n.PopInt() != 0;
        n.Push(n.PopObject<Creature>() is { } c && Combat.ForkTurnBased.ActNext(n.World, c, on) ? 1 : 0);
    }

    /// <summary>ActNow (push the creature; pops 1 it acts now, 2 first next round, 0 no creature). Request 706.</summary>
    [NwnxFunc("OpenWinter", "ActNow")]
    static void ActNow(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Combat.ForkTurnBased.ActNow(n.World, c) : 0);

    /// <summary>TimeRewindTurn (push the creature; pops how many creatures of its area went back to before its previous turn). Request 706.</summary>
    [NwnxFunc("OpenWinter", "TimeRewindTurn")]
    static void TimeRewindTurn(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? n.World.System<Rules.ForkTimeRewind>().RewindTurn(c) : 0);

    /// <summary>TimeRewind (push the area or an object in it; pops how many creatures went back a round). 接口 256.</summary>
    [NwnxFunc("OpenWinter", "TimeRewind")]
    static void TimeRewind(NwnxCall n) =>
        n.Push(n.World.System<Rules.ForkTimeRewind>().Rewind(AreaOf(n.PopObject<GameObject>())));

    /// <summary>TimeSnapshot (push the area or an object in it; pops 1, or 0: no area). Notes the area now, as each round does. 接口 256.</summary>
    [NwnxFunc("OpenWinter", "TimeSnapshot")]
    static void TimeSnapshot(NwnxCall n) =>
        n.Push(n.World.System<Rules.ForkTimeRewind>().Snapshot(AreaOf(n.PopObject<GameObject>())) ? 1 : 0);

    /// <summary>RemoveTaggedEffects (push the object, the tag, the creator (invalid: anyone); pops how many effects went).</summary>
    [NwnxFunc("OpenWinter", "RemoveTaggedEffects")]
    static void RemoveTaggedEffects(NwnxCall n)
    {
        var creator = n.PopObject<GameObject>();
        string tag = n.PopString();
        var target = n.PopObject<GameObject>();
        n.Push(target == null ? 0 : Rules.ForkTaggedEffects.Remove(n.World, target, tag, creator?.Id ?? GameObject.InvalidId));
    }
    /// <summary>SpellComponent (push the spell, what: 1 gold of the costly material component, 2 XP; pops the amount, 0 for none).</summary>
    [NwnxFunc("OpenWinter", "SpellComponent")]
    static void SpellComponent(NwnxCall n)
    {
        int what = n.PopInt(), spell = n.PopInt();
        n.Push(what == 2 ? Spells.SpellTable.ComponentXp(n.World, spell) : what == 1 ? Spells.SpellTable.ComponentGold(n.World, spell) : 0);
    }
    /// <summary>
    /// Interfere (push the object, tag, radius in feet (0 removes the aura; "" tag with 0 removes all), kinds, who, skill,
    /// DC, add the spell level, opposed skill (-1 none), only those who hear; pops 1 when done).
    /// </summary>
    [NwnxFunc("OpenWinter", "Interfere")]
    static void Interfere(NwnxCall n)
    {
        bool hearing = n.PopInt() != 0;
        int opposed = n.PopInt();
        bool addLevel = n.PopInt() != 0;
        int dc = n.PopInt(), skill = n.PopInt(), who = n.PopInt(), kinds = n.PopInt();
        float feet = n.PopFloat();
        string tag = n.PopString();
        if (n.PopObject<GameObject>() is not { } o) { n.Push(0); return; }
        if (feet <= 0) { n.Push(Rules.ForkInterference.Remove(o, tag) ? 1 : 0); return; }
        n.Push(Rules.ForkInterference.Add(o, new Rules.ForkInterference.Aura
        {
            Tag = tag, Feet = feet, Kinds = kinds, Who = who, Skill = skill, Dc = dc, AddLevel = addLevel, Opposed = opposed, Hearing = hearing,
        }) ? 1 : 0);
    }

    /// <summary>InterferenceCheck (push the creature, kind (1 spell, 2 performance), spell, spell level; pops 1 when an aura disrupts it, else 0).</summary>
    [NwnxFunc("OpenWinter", "InterferenceCheck")]
    static void InterferenceCheck(NwnxCall n)
    {
        int level = n.PopInt(), spell = n.PopInt(), kind = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && Rules.ForkInterference.Check(n.World, c, kind, spell, level) ? 1 : 0);
    }

    /// <summary>QueueCastTarget (push the caster, then a target; InvalidId clears): names one more target for its next cast.</summary>
    [NwnxFunc("OpenWinter", "QueueCastTarget")]
    static void QueueCastTarget(NwnxCall n)
    {
        uint target = n.PopObject()?.Id ?? GameObject.InvalidId;
        if (n.PopObject() is { } caster) Rules.ForkCastTargets.Queue(caster, target);
    }

    /// <summary>CastTargetCount (push the cast's number; pops how many targets the caster picked beyond the first, -1 none named).</summary>
    [NwnxFunc("OpenWinter", "CastTargetCount")]
    static void CastTargetCount(NwnxCall n) =>
        n.Push(n.World.System<Spells.ForkCasts>().Find(n.PopInt())?.Targets?.Length ?? -1);

    /// <summary>CastTarget (push the cast's number, the index from 0, then the spacing in feet; pops the target: see ForkCastTargets.Pick).</summary>
    [NwnxFunc("OpenWinter", "CastTarget")]
    static void CastTarget(NwnxCall n)
    {
        float feet = n.PopFloat();
        int index = n.PopInt();
        n.PushObject(Rules.ForkCastTargets.Pick(n.World, n.World.System<Spells.ForkCasts>().Find(n.PopInt()), index, feet));
    }

    /// <summary>NextSpellDamage (push the creature, the amount, then rounds, 0 until used): more damage on its next damaging spell, once on each target.</summary>
    [NwnxFunc("OpenWinter", "NextSpellDamage")]
    static void NextSpellDamage(NwnxCall n)
    {
        int rounds = n.PopInt(), amount = n.PopInt();
        if (n.PopObject() is Creature c) Rules.ForkNextSpellDamage.Arm(n.World, c, amount, rounds);
    }

    /// <summary>DetectAlignment (push the viewer, the target, the axis 0 law/chaos 1 good/evil; pops the ALIGNMENT_* it sees, -1 for no creature).</summary>
    [NwnxFunc("OpenWinter", "DetectAlignment")]
    static void DetectAlignment(NwnxCall n)
    {
        int axis = n.PopInt();
        var target = n.PopObject();
        var viewer = n.PopObject();
        n.Push(target is Creature c ? Rules.ForkDivination.ShownAlignment(n.World, viewer, c, axis == 0 ? 0 : 1) : -1);
    }

    /// <summary>CanDivine (push the diviner, the target, the caster level, the spell caster; pops 1 when the divination works).</summary>
    [NwnxFunc("OpenWinter", "CanDivine")]
    static void CanDivine(NwnxCall n)
    {
        var spellCaster = n.PopObject();
        int level = n.PopInt();
        var target = n.PopObject();
        var diviner = n.PopObject();
        n.Push(target == null || Rules.ForkDivination.CanDivine(n.World, diviner, target, level, spellCaster) ? 1 : 0);
    }

    /// <summary>WildEmpathy (push the user, the target, 1 rushed; pops the new attitude 1-5, 0 not possible, -1 tried today).</summary>
    [NwnxFunc("OpenWinter", "WildEmpathy")]
    static void WildEmpathy(NwnxCall n)
    {
        bool rushed = n.PopInt() != 0;
        var target = n.PopObject();
        var user = n.PopObject();
        if (user is not Creature u || target is not Creature t) { n.Push(0); return; }
        var r = Rules.ForkNature.WildEmpathy(n.World, u, t, rushed);
        n.Push(r.Code == 1 ? r.To : r.Code);
    }

    /// <summary>NatureTalk (push the speaker, the target, the topic; pops the answer, "" when the speaker can't talk with it).</summary>
    [NwnxFunc("OpenWinter", "NatureTalk")]
    static void NatureTalk(NwnxCall n)
    {
        int topic = n.PopInt();
        var target = n.PopObject();
        var speaker = n.PopObject();
        n.Push(speaker is Creature s && target != null ? Rules.ForkNature.Answer(n.World, s, target, topic) : "");
    }

    // 接口 109: songs (fork_song, fork_songpool, fork_songfeat).
    [NwnxFunc("OpenWinter", "StartSong")]
    static void StartSong(NwnxCall n)
    {
        int row = n.PopInt();
        n.Push(n.PopObject() is Creature c ? Rules.ForkSongs.Start(n.World, c, row) : Rules.ForkSongs.NoSong);
    }

    [NwnxFunc("OpenWinter", "StopSong")]
    static void StopSong(NwnxCall n)
    {
        int row = n.PopInt();
        n.Push(n.PopObject() is Creature c && Rules.ForkSongs.Stop(n.World, c, row) ? 1 : 0);
    }

    [NwnxFunc("OpenWinter", "SongRefrain")]
    static void SongRefrain(NwnxCall n)
    {
        int row = n.PopInt();
        n.Push(n.PopObject() is Creature c ? Rules.ForkSongs.Refrain(n.World, c, row) : Rules.ForkSongs.NoSong);
    }

    [NwnxFunc("OpenWinter", "SongList")]
    static void SongList(NwnxCall n) =>
        n.Push(n.PopObject() is Creature c ? string.Join(",", Rules.ForkSongs.Songs(n.World, c).Select(s => s.Row)) : "");

    /// <summary>OpenWinter.WildShapeSizeAdjust(creature): what the creature's variants add to the size limit of its wild shape, in size classes (−1: one class smaller).</summary>
    [NwnxFunc("OpenWinter", "WildShapeSizeAdjust")]
    static void WildShapeSizeAdjust(NwnxCall n) =>
        n.Push(n.PopObject() is Creature c ? Progression.ForkVariantEffects.WildShapeSizeAdjust(n.World, c) : 0);

    /// <summary>OpenWinter.SpontaneousCureLimit(creature): the lowest spell level the creature's variant forbids giving up for a cure spell (0: none).</summary>
    [NwnxFunc("OpenWinter", "SpontaneousCureLimit")]
    static void SpontaneousCureLimit(NwnxCall n) =>
        n.Push(n.PopObject() is Creature c ? Progression.ForkVariantEffects.SpontaneousCureLimit(n.World, c) : 0);

    /// <summary>OpenWinter.PowersCheck(creature, percent): a Ravenloft powers check for a dubious act; 1 failed, 0 passed (or not tabletop rules).</summary>
    [NwnxFunc("OpenWinter", "PowersCheck")]
    static void PowersCheck(NwnxCall n)
    {
        int percent = n.PopInt();
        n.Push(n.PopObject() is Creature c && Combat.ForkTurning.PowersCheckFor(n.World, c, percent) ? 1 : 0);
    }

    /// <summary>OpenWinter.PowersChance(creature, percent): the failure chance in percent of a powers check at that percent for the creature (doubled for a good or neutral Ravenloft cleric).</summary>
    [NwnxFunc("OpenWinter", "PowersChance")]
    static void PowersChance(NwnxCall n)
    {
        int percent = n.PopInt();
        n.Push(n.PopObject() is Creature c ? Combat.ForkTurning.PowersChance(n.World, c, percent) : 0);
    }

    [NwnxFunc("OpenWinter", "SongHears")]
    static void SongHears(NwnxCall n)
    {
        int row = n.PopInt();
        var listener = n.PopObject();
        n.Push(n.PopObject() is Creature c && listener != null && Rules.ForkSongs.Hears(n.World, c, listener, row) ? 1 : 0);
    }

    [NwnxFunc("OpenWinter", "SongUses")]
    static void SongUses(NwnxCall n)
    {
        string pool = n.PopString();
        n.Push(n.PopObject() is Creature c ? Rules.ForkSongs.Uses(n.World, c, pool.Length == 0 ? Rules.ForkSongs.Bardic : pool) : 0);
    }

    [NwnxFunc("OpenWinter", "SongLevel")]
    static void SongLevel(NwnxCall n)
    {
        string pool = n.PopString();
        n.Push(n.PopObject() is Creature c ? Rules.ForkSongs.Level(n.World, c, pool.Length == 0 ? Rules.ForkSongs.Bardic : pool) : 0);
    }

    [NwnxFunc("OpenWinter", "SpellRite")]
    static void SpellRite(NwnxCall n)
    {
        int spell = n.PopInt();
        n.Push(n.PopObject() is Creature c ? Rules.ForkSpellRites.Check(n.World, c, spell) switch { null => 0, "celestial" => 1, _ => 2 } : 0);
    }

    [NwnxFunc("OpenWinter", "CountsAsCelestial")]
    static void CountsAsCelestial(NwnxCall n)
    {
        string kind = n.PopString();
        n.Push(n.PopObject() is Creature c && kind.Length > 0 && Rules.ForkSpellRites.Is(n.World, c, kind) ? 1 : 0);
    }

    /// <summary>
    /// Ward (push the owner, tag, radius in feet (0 removes it; "" tag with 0 removes all), race (-1 any), fewer than
    /// this many HD (0 any), alignment, summoned only, script; pops 1 when done).
    /// </summary>
    [NwnxFunc("OpenWinter", "Ward")]
    static void Ward(NwnxCall n)
    {
        string script = n.PopString();
        bool summoned = n.PopInt() != 0;
        int align = n.PopInt(), maxHd = n.PopInt(), race = n.PopInt();
        float feet = n.PopFloat();
        string tag = n.PopString();
        if (n.PopObject<GameObject>() is not { } o) { n.Push(0); return; }
        if (feet <= 0) { n.Push(Rules.ForkWards.Remove(n.World, o, tag) ? 1 : 0); return; }
        n.Push(Rules.ForkWards.Add(n.World, o, new Rules.ForkWards.Ward
        {
            Tag = tag, Feet = feet, Race = race, MaxHD = maxHd, Align = align, SummonedOnly = summoned, Script = script,
        }) ? 1 : 0);
    }

    /// <summary>接口 524: WardTypes (push the owner, the ward's tag, the creature types it bars, ";" apart or "Living", "" for any; pops 1 when done, 0 when the owner has no such ward).</summary>
    [NwnxFunc("OpenWinter", "WardTypes")]
    static void WardTypes(NwnxCall n)
    {
        string types = n.PopString(), tag = n.PopString();
        n.Push(n.PopObject<GameObject>() is { } o && Rules.ForkWards.SetTypes(o, tag, types) ? 1 : 0);
    }

    /// <summary>WardBars (push the owner, tag, a creature; pops 1 when that ward keeps it out).</summary>
    [NwnxFunc("OpenWinter", "WardBars")]
    static void WardBars(NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        string tag = n.PopString();
        n.Push(n.PopObject<GameObject>() is { } o && c != null && Rules.ForkWards.Get(o, tag) is { } ward && ward.Bars(n.World, o, c) ? 1 : 0);
    }

    /// <summary>SensedDirection (push the creature; pops where the last spell or jump it felt was, as a compass word).</summary>
    [NwnxFunc("OpenWinter", "SensedDirection")]
    static void SensedDirection(NwnxCall n) =>
        n.Push(n.PopObject() is Creature c && c.Locals.Locations.TryGetValue(Rules.ForkSenseSpells.AtLocal, out var at)
            ? Rules.ForkSenseSpells.Direction(c, at.Position) : "");

    /// <summary>MarkCondition (push the effect, the kind, the DC, the save; pops OW_YES, then the marked effect).</summary>
    [NwnxFunc("OpenWinter", "MarkCondition")]
    static void MarkCondition(NwnxCall n)
    {
        int save = n.PopInt(), dc = n.PopInt();
        string kind = n.PopString();
        var e = n.PopEffect() ?? new Scripting.Effect();
        n.Push(new NwnxValue(NwnxType.Effect, Rules.ForkConditions.MarkEffect(e, kind, dc, save)));
        n.Push(1);
    }

    /// <summary>MarkBonusType (push the effect, the type; pops OW_YES then the marked effect, or OW_NO when the type is not one of the book's).</summary>
    [NwnxFunc("OpenWinter", "MarkBonusType")]
    static void MarkBonusType(NwnxCall n)
    {
        string type = n.PopString();
        var e = n.PopEffect() ?? new Scripting.Effect();
        var marked = Rules.ForkBonusTypes.MarkEffect(e, type);
        if (marked == null) { n.Push(0); return; }
        n.Push(new NwnxValue(NwnxType.Effect, marked));
        n.Push(1);
    }

    /// <summary>ShapeAreaOfEffect (push the effect, the shape, two sizes in metres, the cells; pops OW_YES then the sized effect, or OW_NO).</summary>
    [NwnxFunc("OpenWinter", "ShapeAreaOfEffect")]
    static void ShapeAreaOfEffect(NwnxCall n)
    {
        string cells = n.PopString();
        float b = n.PopFloat(), a = n.PopFloat();
        int shape = n.PopInt();
        var e = n.PopEffect();
        if (e != null && Rules.ForkAreaShapes.Shape(e, shape, a, b, cells) is { } sized)
        {
            n.Push(new NwnxValue(NwnxType.Effect, sized));
            n.Push(1);
        }
        else n.Push(2);
    }

    /// <summary>HideAreaOfEffect (push the effect, the Search DC; pops OW_YES then the marked effect, or OW_NO).</summary>
    [NwnxFunc("OpenWinter", "HideAreaOfEffect")]
    static void HideAreaOfEffect(NwnxCall n)
    {
        int dc = n.PopInt();
        var e = n.PopEffect();
        if (e != null && Rules.ForkHiddenAreas.Hide(e, dc) is { } hidden)
        {
            n.Push(new NwnxValue(NwnxType.Effect, hidden));
            n.Push(1);
        }
        else n.Push(2);
    }

    /// <summary>AreaOfEffectKnown (push the area of effect, the creature; pops OW_YES when its side knows it is there).</summary>
    [NwnxFunc("OpenWinter", "AreaOfEffectKnown")]
    static void AreaOfEffectKnown(NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        n.Push(n.PopObject() is AreaOfEffect a && c != null && Rules.ForkHiddenAreas.Known(n.World, a, c) ? 1 : 2);
    }

    /// <summary>RevealAreaOfEffect (push the area of effect, the creature; pops OW_YES when it didn't know it before).</summary>
    [NwnxFunc("OpenWinter", "RevealAreaOfEffect")]
    static void RevealAreaOfEffect(NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        n.Push(n.PopObject() is AreaOfEffect a && c != null && Rules.ForkHiddenAreas.Found(n.World, a, c) ? 1 : 2);
    }

    /// <summary>ShieldAreaOfEffect (push the effect, the shared points; pops OW_YES then the marked effect, or OW_NO).</summary>
    [NwnxFunc("OpenWinter", "ShieldAreaOfEffect")]
    static void ShieldAreaOfEffect(NwnxCall n)
    {
        int points = n.PopInt();
        var e = n.PopEffect();
        if (e != null && Rules.ForkAreaShields.Shield(e, points) is { } shield)
        {
            n.Push(new NwnxValue(NwnxType.Effect, shield));
            n.Push(1);
        }
        else n.Push(2);
    }

    /// <summary>AreaOfEffectAbsorbLeft (push the area of effect; pops the points its shared pool still soaks up, 0 for none).</summary>
    [NwnxFunc("OpenWinter", "AreaOfEffectAbsorbLeft")]
    static void AreaOfEffectAbsorbLeft(NwnxCall n) =>
        n.Push(n.PopObject() is AreaOfEffect a && !a.IsDestroyed ? a.AbsorbLeft : 0);

    /// <summary>CanSpeakWith (push the talker, the target; pops OW_YES when they can talk through OW_SPEAK_KIND or the bond).</summary>
    [NwnxFunc("OpenWinter", "CanSpeakWith")]
    static void CanSpeakWith(NwnxCall n)
    {
        var target = n.PopObject<Creature>();
        var talker = n.PopObject<Creature>();
        n.Push(talker != null && target != null && Rules.ForkFamiliarBond.CanSpeakWith(talker, target) ? 1 : 2);
    }

    /// <summary>HasCondition (push the creature, the kind; pops OW_YES or OW_NO).</summary>
    [NwnxFunc("OpenWinter", "HasCondition")]
    static void HasCondition(NwnxCall n)
    {
        string kind = n.PopString();
        n.Push(n.PopObject() is { } o && Rules.ForkConditions.Has(o, kind) ? 1 : 2);
    }

    /// <summary>EndCondition (push the creature, the kind, who ends it; pops OW_YES when one went, else OW_NO).</summary>
    [NwnxFunc("OpenWinter", "EndCondition")]
    static void EndCondition(NwnxCall n)
    {
        var by = n.PopObject();
        string kind = n.PopString();
        n.Push(n.PopObject() is { } o && Rules.ForkConditions.End(n.World, o, kind, "SCRIPT", by) ? 1 : 2);
    }

    /// <summary>AbilityDcBonus (push the creature, the special ability's name; pops what fork_abilityfocus and OW_ABILITY_DC_ add to its DC).</summary>
    [NwnxFunc("OpenWinter", "AbilityDcBonus")]
    static void AbilityDcBonus(NwnxCall n)
    {
        string ability = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkAboleth.DcBonus(n.World, c, ability) : 0);
    }

    /// <summary>AbolethSlime (push the target, the source, the DC, quick; pops 1 afflicted, 0 saved, -1 no effect).</summary>
    [NwnxFunc("OpenWinter", "AbolethSlime")]
    static void AbolethSlime(NwnxCall n)
    {
        bool quick = n.PopInt() != 0;
        int dc = n.PopInt();
        var source = n.PopObject();
        n.Push(n.PopObject<Creature>() is { } t ? Rules.ForkAboleth.Afflict(n.World, t, source, dc, quick) : -1);
    }

    /// <summary>CureAbolethSlime (push the creature, complete; pops OW_YES when cured).</summary>
    [NwnxFunc("OpenWinter", "CureAbolethSlime")]
    static void CureAbolethSlime(NwnxCall n)
    {
        bool complete = n.PopInt() != 0;
        n.Push(n.PopObject<Creature>() is { } c && Rules.ForkAboleth.Cure(n.World, c, complete) ? 1 : 2);
    }

    /// <summary>AbolethSlimeStage (push the creature; pops 0 none, 1 transforming, 2 transformed).</summary>
    [NwnxFunc("OpenWinter", "AbolethSlimeStage")]
    static void AbolethSlimeStage(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkAboleth.SlimeStage(c) : 0);

    /// <summary>CraftCostPercent (push the creature, the kind; pops the percent of the usual gold and XP it pays).</summary>
    [NwnxFunc("OpenWinter", "CraftCostPercent")]
    static void CraftCostPercent(NwnxCall n)
    {
        string kind = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkAboleth.CostPercent(n.World, c, kind) : 100);
    }

    /// <summary>AbolethGlyphCost (push the crafter, caster level, spell level, xp; pops the gold, or with xp the XP, it costs).</summary>
    [NwnxFunc("OpenWinter", "AbolethGlyphCost")]
    static void AbolethGlyphCost(NwnxCall n)
    {
        bool xp = n.PopInt() != 0;
        int spellLevel = n.PopInt(), casterLevel = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c != null ? Rules.ForkAboleth.GlyphCost(n.World, c, casterLevel, spellLevel, xp)
            : (int)Math.Ceiling(Rules.ForkAboleth.GlyphPrice(casterLevel, spellLevel) / (xp ? 25.0 : 2.0)));
    }

    // ---------------------------------------------------------------- 接口 156: auras, ranged true seeing, areas along a line

    /// <summary>AuraAreaOfEffect (push the creature, the fork_aura row; pops the area of effect it keeps, or OBJECT_INVALID).</summary>
    [NwnxFunc("OpenWinter", "AuraAreaOfEffect")]
    static void AuraAreaOfEffect(NwnxCall n)
    {
        int row = n.PopInt();
        n.PushObject(n.PopObject<Creature>() is { } c && Rules.ForkAuras.Aura(n.World, c, row) is { } a ? a.Id : GameObject.InvalidId);
    }

    /// <summary>AuraFeet (push the creature, the fork_aura row; pops the aura's radius in feet).</summary>
    [NwnxFunc("OpenWinter", "AuraFeet")]
    static void AuraFeet(NwnxCall n)
    {
        int row = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkAuras.Feet(n.World, c, row) : 0);
    }

    /// <summary>TrueSightFeet (push the creature; pops the feet of its ranged true seeing, 0 none).</summary>
    [NwnxFunc("OpenWinter", "TrueSightFeet")]
    static void TrueSightFeet(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkAuras.TrueSightFeet(c) : 0);

    /// <summary>SeesTrueForm (push the observer, the target; pops 1 when true seeing reaches the target, 2 when not).</summary>
    [NwnxFunc("OpenWinter", "SeesTrueForm")]
    static void SeesTrueForm(NwnxCall n)
    {
        var target = n.PopObject();
        n.Push(n.PopObject<Creature>() is { } c && target != null && Rules.ForkAuras.SeesTrueForm(c, target) ? 1 : 2);
    }

    /// <summary>AreaOfEffectBetween (push the area, from, to, the tag prefix, the index; pops that area of effect along the line, nearest first, or OBJECT_INVALID).</summary>
    [NwnxFunc("OpenWinter", "AreaOfEffectBetween")]
    static void AreaOfEffectBetween(NwnxCall n)
    {
        int index = n.PopInt();
        string tag = n.PopString();
        var to = n.PopVector();
        var from = n.PopVector();
        var list = n.PopObject() is Areas.Area area ? Rules.ForkAuras.Between(area, from, to, tag) : new();
        n.PushObject(index >= 0 && index < list.Count ? list[index].Id : GameObject.InvalidId);
    }

    /// <summary>EffectSaveDC (push the effect; pops the save DC of the spell cast that made it, -1 when it did not come from a cast or the cast is not known): request 456 item 28.</summary>
    [NwnxFunc("OpenWinter", "EffectSaveDC")]
    static void EffectSaveDC(NwnxCall n) => n.Push(n.PopEffect() is { SpellCast: { } cast } ? cast.SaveDC : -1);
}
