using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 363 (G12 lycanthrope forms), tabletop rules: a creature that takes on one of several forms (a werewolf's human,
/// hybrid and animal), table fork_form.2da, a row a form:
/// Label (the name scripts use), Mode ("poly": the form is an EffectPolymorph of polymorph.2da row Poly, gear leaves as with
/// any polymorph; "keep": no polymorph, the creature keeps its gear and its casting, only the looks and the effects change),
/// Poly (polymorph.2da row, poly mode), Appearance (appearance.2da row, keep mode, **** keeps it), Size (creature size,
/// keep mode, **** keeps it), Str Dex Con (ability changes: keep mode adds them as effects; poly mode adds them to the creature's own scores, OW_FORM_ADD with OW_FORM_STR/DEX/CON, over the form's own from polymorph.2da),
/// SetStr SetDex SetCon (request 683, keep mode, optional: the score the form's body has in place of the creature's own, MM
/// "alternate form"; equipment and spells add to it, hit points stay),
/// Speed (request 446: percent of its normal walking speed, 100 or **** unchanged; a dragon in a man's shape walks slower or faster),
/// NatAC (natural armour), DR and DRBypass (as fork_template: banded by Hit Dice, "5/silver"), Resist ("Fire:5;Cold:5"),
/// SkillMod (optional, request 719: "skill:bonus;", added while in the form), Feats (the form's feats, ";" between, taken off with the form), Natural (fork_natural rows, row number or Label, ";"
/// between: natural attacks the form adds), Specials (free text a script reads, kept in OW_FORM_SPECIALS), Cast (text for
/// the casting rules, kept in OW_FORM_CAST: a list such as no verbal;no somatic), Gear (kept in OW_FORM_GEAR), Control (kept in
/// OW_FORM_CONTROL: who steers the form), Variant, Req (request 612, see <see cref="Qualifies"/>), Type ("swarm": no critical hits or sneak attacks, creature int OW_SWARM),
/// Action (text a script reads, kept in OW_FORM_ACTION: "swift", "standard"), and optional Rest ("stay": the form lasts through a rest, as an acquired
/// lycanthrope's does until morning; else a rest changes the creature back).
/// The form's effects are tagged with the prefix in <see cref="TagPrefix"/> and go as a batch when the form ends. The creature local string
/// OW_FORM holds the form it is in now (saved with it, so a keep form is still there after a load). After a change the
/// race_skin script runs with the creature as OBJECT_SELF; a poly form that ends has changed the creature back by then (at once, not
/// after the polymorph's half second), so a script there can set body parts (SetCreatureBodyPart, head, tail) on the creature in its own
/// shape. The engine never saves or restores body parts, wings or tail: a form puts back only the appearance type, size, race, portrait
/// and sound set it changed. OW_ON_FORM_BEFORE (skip it and nothing changes) and
/// OW_ON_FORM_AFTER, with FORM the new label ("" back to normal) and FROM the old one.
/// </summary>
public static class ForkForms
{
    public const string Table = "fork_form";
    public const string FormLocal = "OW_FORM", SpecialsLocal = "OW_FORM_SPECIALS", CastLocal = "OW_FORM_CAST",
        GearLocal = "OW_FORM_GEAR", ControlLocal = "OW_FORM_CONTROL", FeatsLocal = "OW_FORM_FEATS",
        AppearanceWasLocal = "OW_FORM_APPEARANCE_WAS", AddedLocal = "OW_FORM_ADDED", SpecialIntsLocal = "OW_FORM_SPECIAL_INTS", SpecialTextsLocal = "OW_FORM_SPECIAL_TEXTS", RuinedLocal = "OW_FORM_RUINED", DroppedLocal = "OW_FORM_DROPPED", SizeWasLocal = "OW_FORM_SIZE_WAS";
    /// <summary>Creature int OW_NO_NATURAL = 1 (a form's Specials, request 446): its own natural weapons (the creature slots) are not used; those a form grants are.</summary>
    public const string NoNaturalLocal = "OW_NO_NATURAL", NoBreathLocal = "OW_NO_BREATH";
    public const string TagPrefix = "OW_FORM_", GrantPrefix = "form/", ChangeEvent = "OW_ON_FORM";
    /// <summary>Request 742: creature int: the land speed in feet of the form it is in (fork_form SpeedFeet).</summary>
    public const string SpeedLocal = "OW_FORM_SPEED";
    /// <summary>What Shift answers.</summary>
    public const int Done = 1, NotApplicable = 0, NoSuchForm = -1, AlreadyIn = -2, NotAllowed = -3, NotQualified = -4, Classic = -5, Skipped = -6;
    /// <summary>Creature int OW_SWARM = 1 while the form is a swarm (request 612, the form's Type cell "swarm").</summary>
    public const string SwarmLocal = "OW_SWARM", ActionLocal = "OW_FORM_ACTION";

    static string Cell(World w, int row, string column) => w.Resources.TwoDA(Table).Get(row, column) is var s && s != "****" ? s.Trim() : "";
    static int Int(World w, int row, string column) => int.TryParse(Cell(w, row, column), out int v) ? v : 0;
    static IEnumerable<string> List(string cell) => cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The row of the form with that label, or -1.</summary>
    public static int Row(World w, string label)
    {
        var t = w.Resources.TwoDA(Table);
        label = label.Trim();
        for (int r = 0; r < t.RowCount; r++)
            if (string.Equals(t.Get(r, "Label").Trim(), label, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    /// <summary>A creature that dies in a form is in its natural shape again (the book: "when killed, a shapechanged creature reverts to its natural form"); tabletop rules.</summary>
    public static void RevertOnDeath(World w, Creature c)
    {
        if (Current(c).Length > 0) Shift(w, c, "");
    }

    /// <summary>
    /// Request 470 item 4 (a pureblood yuan-ti's Alternate Form, a viper of tiny to large size): fork_form's optional Spell
    /// column, a spells.2da row. When the creature casts that spell (a spell-like ability, at will through fork_spelllike) it
    /// takes the form, or, already in it, changes back. Tabletop rules (Shift answers Classic otherwise). What Shift answered,
    /// or NotApplicable when no form names the spell.
    /// </summary>
    public static int BySpell(World w, Creature c, int spell)
    {
        var t = w.Resources.TwoDA(Table);
        if (spell < 0 || !t.Columns.Any(x => x.Equals("Spell", StringComparison.OrdinalIgnoreCase))) return NotApplicable;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (Int(w, r, "Spell") != spell || Cell(w, r, "Spell").Length == 0) continue;
            string label = Cell(w, r, "Label");
            return Shift(w, c, string.Equals(Current(c), label, StringComparison.OrdinalIgnoreCase) ? "" : label);
        }
        return NotApplicable;
    }

    /// <summary>
    /// Request 742: a spell some form names in its Spell cell is how the creature changes shape: it may use it while polymorphed
    /// (without changing back first) and the form's bars on casting don't stop it.
    /// </summary>
    public static bool Switches(World w, int spell)
    {
        var t = w.Resources.TwoDA(Table);
        if (spell < 0 || t.ColumnIndex("Spell") < 0 || !ForkClassRules.Pnp(w)) return false;
        for (int r = 0; r < t.RowCount; r++)
            if (Cell(w, r, "Spell").Length > 0 && Int(w, r, "Spell") == spell) return true;
        return false;
    }

    /// <summary>
    /// Request 612 (wild shape variants), optional fork_form cells, tabletop rules: Variant (";" between: the creature must have taken
    /// one of these fork_variant labels; a label with "!" in front must not be taken, "!SubHalflingDruidL5"; empty: any creature) and Req
    /// (";" between, all must hold: a class level such as Druid:8, several classes whose levels add as Druid+Ranger:8, HD:5 for the Hit Dice;
    /// the class by its classes.2da Label or row number). Without the cells a form is open to all, as before.
    /// </summary>
    public static bool Qualifies(World w, Creature c, int row)
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var any = new List<string>();
        foreach (var v in List(Cell(w, row, "Variant")))
        {
            if (v.StartsWith('!')) { foreach (var cc in c.Classes) if (Progression.ForkVariants.Taken(c, cc.Class).Contains(v[1..].Trim(), StringComparer.OrdinalIgnoreCase)) return false; }
            else any.Add(v);
        }
        if (any.Count > 0)
        {
            foreach (var cc in c.Classes) foreach (var t in Progression.ForkVariants.Taken(c, cc.Class)) taken.Add(t);
            if (!any.Any(taken.Contains)) return false;
        }
        return ForkReq.Meets(w, c, Cell(w, row, "Req"));
    }

    /// <summary>
    /// The labels (";" between) of every form the creature may take now: its templates' Forms list (if any) and each form's Variant and Req
    /// cells. A script that offers the creature its wild shapes asks this. Classic rules: none.
    /// </summary>
    public static string Available(World w, Creature c)
    {
        if (!ForkClassRules.Pnp(w)) return "";
        var t = w.Resources.TwoDA(Table);
        var allowed = ForkTemplates.FormsOf(w, c);
        var labels = new List<string>();
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = Cell(w, r, "Label");
            if (label.Length == 0 || !Qualifies(w, c, r)) continue;
            if (allowed != null && !allowed.Contains(label, StringComparer.OrdinalIgnoreCase)) continue;
            labels.Add(label);
        }
        return string.Join(';', labels);
    }

    /// <summary>The label of the form the creature is in, "" when in none.</summary>
    public static string Current(Creature c) => c.Locals.Strings.GetValueOrDefault(FormLocal) ?? "";

    /// <summary>fork_form TrackBonus (request 731, 10): added to Survival checks to follow tracks while in the form.</summary>
    public static int TrackBonus(World w, Creature c) =>
        Current(c) is { Length: > 0 } label && w.Resources.TwoDA(Table).ColumnIndex("TrackBonus") >= 0 && Row(w, label) is >= 0 and var row
            ? Int(w, row, "TrackBonus") : 0;

    /// <summary>
    /// Takes the form named <paramref name="label"/> ("" or "none" for the creature's normal shape; the form it is in
    /// goes first). <see cref="Done"/> or why not.
    /// </summary>
    public static int Shift(World w, Creature c, string label)
    {
        if (!ForkClassRules.Pnp(w)) return Classic;
        if (ForkShapechange.Is(c)) ForkShapechange.End(w, c);   // request 455: one change of looks at a time
        label = label.Trim();
        if (label.Equals("none", StringComparison.OrdinalIgnoreCase)) label = "";
        string from = Current(c);
        int row = -1;
        if (label.Length > 0 && (row = Row(w, label)) < 0) return NoSuchForm;
        if (row >= 0) label = Cell(w, row, "Label");
        if (string.Equals(from, label, StringComparison.OrdinalIgnoreCase)) return AlreadyIn;
        // The creature's templates may name the forms it can take (fork_template Forms).
        if (row >= 0 && ForkTemplates.FormsOf(w, c) is { } allowed && !allowed.Contains(label, StringComparer.OrdinalIgnoreCase)) return NotAllowed;
        // Request 612: the form's Variant and Req cells say which creatures may take it (a wild shape variant's forms, a level for each).
        if (row >= 0 && !Qualifies(w, c, row)) return NotQualified;
        var ev = Nwnx.NwnxEvent.Begin(w, ChangeEvent, c)?.Add("FORM", label).Add("FROM", from);
        if (ev != null && ev.Before()) return Skipped;
        if (from.Length > 0)
        {
            Leave(w, c, from);
            // A poly form's end otherwise changes the creature back 0.5 s later (EffectSystem.UnpolymorphDelay), long after the script
            // that asked has gone on: its SetCreatureBodyPart on the "human" creature meets the animal appearance (not part-based) and
            // is dropped. Change back now, so the creature is whole before OW_ON_FORM_AFTER and race_skin run.
            w.System<EffectSystem>().FinishPolymorphEnd(c);
        }
        int sizeBefore = c.Size;
        if (row >= 0) Enter(w, c, row, label);
        if (row >= 0 && UntilDawn(w, row)) ArmDawn(w, c, label);
        if (row >= 0) RuinIfBigger(w, c, row, sizeBefore);
        if (row >= 0) DropWorn(w, c, row);
        ev?.After();
        w.Scripts?.Run(ForkTemplates.SkinScript, c.Id);
        w.MarkChanged(c);
        return Done;
    }

    /// <summary>
    /// A form whose Gear cell says ruin_if_bigger (the book: a creature that grows bursts its armor and clothes) ruins what is
    /// worn on body, head, arms, feet and back when the form's size (its Size cell, else the creature's own after the change)
    /// is larger than before, unless the rule PnpRule.FormGearRuin is left out. Magic items (any property) shift to fit and stay.
    /// Plot items stay. The creature's integer OW_FORM_RUINED says how many were ruined, for the script of the event.
    /// </summary>
    static void RuinIfBigger(World w, Creature c, int row, int sizeBefore)
    {
        if (!w.Pnp(PnpRule.FormGearRuin)) return;
        if (!List(Cell(w, row, "Gear").Replace(',', ';')).Any(x => x.Equals("ruin_if_bigger", StringComparison.OrdinalIgnoreCase))) return;
        int after = Cell(w, row, "Size").Length > 0 ? Math.Max(c.Size, Int(w, row, "Size")) : c.Size;
        if (after <= sizeBefore) return;
        int n = 0;
        foreach (int slot in new[] { EquipSlot.Chest, EquipSlot.Head, EquipSlot.Arms, EquipSlot.Boots, EquipSlot.Cloak })
            if (c.Equipment.GetValueOrDefault(slot) is { Plot: false, IsDestroyed: false } item && item.Properties.Count == 0)
            {
                w.Inventory.Unequip(c, item, force: true);
                w.Inventory.DestroyItem(item);
                n++;
            }
        if (n > 0) SetInt(c, RuinedLocal, n); else Forget(c, RuinedLocal);
    }

    /// <summary>
    /// A form whose Gear cell says drop_worn (a snake, a bird: no body to wear anything on) lets every piece of gear it cannot wear
    /// or carry fall to the ground where the creature stands (MM glossary, Alternate Form: "gear the new form cannot wear or carry
    /// falls to the ground in the creature's space"): body, head, arms, feet, back, hands, rings, belt and ammunition,
    /// magic or not, kept whole (unlike ruin_if_bigger). The amulet (round the neck, it can hang on a snake) and plot items stay. Unless the rule
    /// PnpRule.FormGearRuin is left out. Changing back does not pick it up again.
    /// The creature's integer OW_FORM_DROPPED says how many fell, for the script of the event.
    /// </summary>
    static void DropWorn(World w, Creature c, int row)
    {
        if (!w.Pnp(PnpRule.FormGearRuin)) return;
        if (!List(Cell(w, row, "Gear").Replace(',', ';')).Any(x => x.Equals("drop_worn", StringComparison.OrdinalIgnoreCase))) return;
        int n = 0;
        foreach (int slot in new[] { EquipSlot.Chest, EquipSlot.Head, EquipSlot.Arms, EquipSlot.Boots, EquipSlot.Cloak, EquipSlot.RightHand, EquipSlot.LeftHand,
            EquipSlot.LeftRing, EquipSlot.RightRing, EquipSlot.Belt, EquipSlot.Arrows, EquipSlot.Bullets, EquipSlot.Bolts })
            if (c.Equipment.GetValueOrDefault(slot) is { Plot: false, IsDestroyed: false } item)
            {
                w.Inventory.Unequip(c, item, force: true);
                if (w.Inventory.Drop(item, c.Location, c)) n++;
            }
        if (n > 0) SetInt(c, DroppedLocal, n); else Forget(c, DroppedLocal);
    }

    /// <summary>Whether the form lasts through a rest (the Rest cell "stay"); otherwise a rest changes the creature back to its normal shape.</summary>
    public static bool Stays(World w, int row) => Cell(w, row, "Rest").Equals("stay", StringComparison.OrdinalIgnoreCase);

    /// <summary>The Rest cell "dawn" (request 363): the form lasts through a rest and ends when the morning comes (the module's dawn hour), not before.</summary>
    public static bool UntilDawn(World w, int row) => Cell(w, row, "Rest").Equals("dawn", StringComparison.OrdinalIgnoreCase);

    /// <summary>Changes the creature back at the next dawn hour of the game clock if it is still in this form then. Not kept over a save (a form left over after loading ends at its next rest or shift).</summary>
    static void ArmDawn(World w, Creature c, string label)
    {
        var clock = w.Clock;
        double hours = clock.DawnHour - clock.HourOfDay;
        if (hours <= 0) hours += 24;
        float token = (float)(w.GameTime + hours * clock.HourMs / 1000.0);
        c.Locals.Floats[DawnLocal] = token;
        w.After(hours * clock.HourMs / 1000.0, () =>
        {
            if (c.Locals.Floats.GetValueOrDefault(DawnLocal) != token || !Current(c).Equals(label, StringComparison.OrdinalIgnoreCase)) return;
            c.Locals.Floats.Remove(DawnLocal);
            Shift(w, c, "");
        }, persist: false);
    }

    public const string DawnLocal = "OW_FORM_DAWN";

    /// <summary>A rest has finished: a form that doesn't stay through it ends.</summary>
    public static void Rested(World w, Creature c)
    {
        ForkShift.Rested(c);   // request 660
        if (ForkShapechange.Is(c)) ForkShapechange.End(w, c);
        if (Current(c) is not { Length: > 0 } label || !ForkClassRules.Pnp(w)) return;
        int row = Row(w, label);
        if (row >= 0 && (Stays(w, row) || UntilDawn(w, row))) return;
        Shift(w, c, "");
    }

    static void Enter(World w, Creature c, int row, string label)
    {
        var k = EffectConstants.Of(w);
        var sys = w.System<EffectSystem>();
        string tag = TagPrefix + label.ToUpperInvariant();
        Set(c, FormLocal, label);
        bool poly = Cell(w, row, "Mode").Equals("poly", StringComparison.OrdinalIgnoreCase);
        int hd = Math.Max(1, c.TotalLevel);

        if (poly && Int(w, row, "Poly") is var prow && Cell(w, row, "Poly").Length > 0)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_POLYMORPH"], SubType = (Stays(w, row) || UntilDawn(w, row)) ? k.Supernatural : k.Extraordinary, Creator = c.Id, SpellId = -1, Tag = tag };
            e.Ints[0] = prow;
            // A form that adds to the creature's own scores (a lycanthrope's animal form, MM: bear +16/+2/+8): Str Dex Con are the additions.
            if (Int(w, row, "Str") != 0 || Int(w, row, "Dex") != 0 || Int(w, row, "Con") != 0)
            {
                SetInt(c, CreatureRules.FormAddLocal, 1);
                SetInt(c, "OW_FORM_STR", Int(w, row, "Str"));
                SetInt(c, "OW_FORM_DEX", Int(w, row, "Dex"));
                SetInt(c, "OW_FORM_CON", Int(w, row, "Con"));
                SetInt(c, AddedLocal, 1);
            }
            sys.Apply(e, k.Permanent, c, 0);
        }
        else
        {
            if (Cell(w, row, "Appearance").Length > 0 && Int(w, row, "Appearance") is var app)
            {
                SetInt(c, AppearanceWasLocal, c.AppearanceType + 1);
                c.AppearanceType = app;
            }
            if (Cell(w, row, "Size").Length > 0 && Int(w, row, "Size") is var size)
            {
                SetInt(c, SizeWasLocal, c.Size + 1);
                c.Size = size;
            }
            string[] set = ["SetStr", "SetDex", "SetCon"];
            for (int a = 0; a < 3; a++)
                if (Int(w, row, set[a]) is > 0 and var score) SetInt(c, ForkBodyScores.Locals[a], score);   // request 683
        }

        // request 742: SizeStep (categories from the creature's own size, natural weapons with it) and SpeedFeet (its base land speed)
        if (Int(w, row, "SizeStep") is not 0 and var step) ForkSizeChange.SetFormStep(w, c, step);
        if (Int(w, row, "SpeedFeet") is > 0 and var feet) SetInt(c, SpeedLocal, feet);

        Effect New(string type, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = tag };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }
        var want = new List<Effect>();
        if (!poly)
        {
            string[] abilities = ["Str", "Dex", "Con"];
            for (int a = 0; a < 3; a++)
                if (Int(w, row, abilities[a]) is not 0 and var by) want.Add(New(by > 0 ? "ABILITY_INCREASE" : "ABILITY_DECREASE", a, Math.Abs(by)));
        }
        // Request 612: a swarm (the Type cell) cannot be crit or sneak-attacked (MM Swarm subtype); creature int OW_SWARM tells scripts.
        if (Cell(w, row, "Type").Equals("swarm", StringComparison.OrdinalIgnoreCase))
        {
            want.Add(New("IMMUNITY", NwRules.ImmunityCriticalHit));
            want.Add(New("IMMUNITY", NwRules.ImmunitySneakAttack));
            SetInt(c, SwarmLocal, 1);
        }
        if (Int(w, row, "NatAC") is > 0 and var ac) want.Add(New("AC_INCREASE", ac, NwRules.AcNatural));
        if (Int(w, row, "Speed") is > 0 and not 100 and var pace) want.Add(New(pace > 100 ? "MOVEMENT_SPEED_INCREASE" : "MOVEMENT_SPEED_DECREASE", Math.Abs(pace - 100)));   // request 446
        // A template's FormDR (the book's innate and acquired differ) replaces the form's own: "5/silver", banded like the form's.
        string drCell = Cell(w, row, "DR"), bypassCell = Cell(w, row, "DRBypass");
        if (ForkTemplates.FormCell(w, c, "FormDR") is { } over)
        {
            int slash = over.IndexOf('/');
            drCell = slash < 0 ? over : over[..slash];
            bypassCell = slash < 0 ? "" : over[(slash + 1)..];
        }
        if (ForkTemplates.Banded(drCell, hd) is > 0 and var dr)
        {
            var e = New("DAMAGE_REDUCTION", dr, 1, 0);
            if (bypassCell is { Length: > 0 } bypass && ForkReduction.WithBypass(w, e, bypass).Copy is Effect made)
            {
                made.Tag = tag; made.SubType = k.Supernatural;
                e = made;
            }
            want.Add(e);
        }
        foreach (var pair in List(Cell(w, row, "Resist")))
        {
            var parts = pair.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length != 2) continue;
            int amount = ForkTemplates.Banded(parts[1], hd);
            string key = "DAMAGE_TYPE_" + parts[0].ToUpperInvariant().Replace(' ', '_');
            int type;
            try { type = k[key]; } catch (KeyNotFoundException) { continue; }
            if (amount > 0) want.Add(New("DAMAGE_RESISTANCE", type, amount, 0));
        }
        // request 719, 9: SkillMod, "skill:bonus" (a skills.2da row or Label): the racial skill bonuses of the shape taken
        if (w.Resources.TwoDA(Table).ColumnIndex("SkillMod") >= 0)
            foreach (var pair in List(Cell(w, row, "SkillMod")))
            {
                var parts = pair.Split(':', StringSplitOptions.TrimEntries);
                if (parts.Length == 2 && int.TryParse(parts[1], out int amount) && amount != 0 && ForkTemplates.SkillRow(w, parts[0]) is >= 0 and var skill)
                    want.Add(New(amount > 0 ? "SKILL_INCREASE" : "SKILL_DECREASE", skill, Math.Abs(amount)));
            }
        foreach (var e in want) sys.Apply(e, k.Permanent, c, 0);

        var given = new List<int>();
        foreach (var s in List(Cell(w, row, "Feats")))
            if (int.TryParse(s, out int feat) && feat >= 0 && !c.Feats.Contains(feat)) { c.Feats.Add(feat); given.Add(feat); }
        if (given.Count > 0) Set(c, FeatsLocal, string.Join(';', given));

        GiveNaturals(w, c, row, label);

        foreach (var (column, local) in new[] { ("Specials", SpecialsLocal), ("Cast", CastLocal), ("Gear", GearLocal), ("Control", ControlLocal), ("Action", ActionLocal) })
            if (((column == "Control" ? ForkTemplates.FormCell(w, c, "Control") : null) ?? Cell(w, row, column)) is { Length: > 0 } text) Set(c, local, text);
        foreach (var flag in CastFlags(c)) SetInt(c, flag, 1);
        // Specials written NAME=value;NAME2=value (a bare NAME is 1) are creature ints while the form lasts; a value that is
        // not a number (OW_RAKE=1d8) is a creature string instead.
        var names = new List<string>();
        var texts = new List<string>();
        foreach (var part in List(Cell(w, row, "Specials")))
        {
            var kv = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (kv[0].Length == 0 || kv[0].Contains(' ')) continue;
            if (kv.Length == 2 && kv[1].Length > 0 && !int.TryParse(kv[1], out _)) { Set(c, kv[0], kv[1]); texts.Add(kv[0]); continue; }
            if (kv.Length == 2 && kv[1].Length == 0) continue;
            SetInt(c, kv[0], kv.Length == 1 ? 1 : int.Parse(kv[1]));
            names.Add(kv[0]);
        }
        if (names.Count > 0) Set(c, SpecialIntsLocal, string.Join(';', names));
        if (texts.Count > 0) Set(c, SpecialTextsLocal, string.Join(';', texts));
    }

    /// <summary>The natural weapons of the form's Natural cell.</summary>
    static void GiveNaturals(World w, Creature c, int row, string label)
    {
        var nat = w.Resources.TwoDA(NaturalWeapons.Table);
        int n = 0;
        foreach (var s in List(Cell(w, row, "Natural")))
        {
            int nrow = int.TryParse(s, out int v) ? v : -1;
            for (int r = 0; nrow < 0 && r < nat.RowCount; r++)
                if (string.Equals(nat.Get(r, "Label").Trim(), s, StringComparison.OrdinalIgnoreCase)) nrow = r;
            if (nrow >= 0) ForkCombatGrants.GrantNatural(w, c, GrantPrefix + label + "/" + n++, nrow);
        }
    }

    /// <summary>
    /// What a script or the engine granted is not saved (<see cref="ForkCombatGrants"/>), the shape is: a loaded creature still
    /// in its form gets the form's natural weapons again the first time they are asked for.
    /// </summary>
    internal static void EnsureNaturals(World w, Creature c)
    {
        string label = Current(c);
        if (label.Length == 0 || ForkCombatGrants.HasSource(c, GrantPrefix + label + "/")) return;
        if (Row(w, label) is >= 0 and var row) GiveNaturals(w, c, row, label);
    }

    /// <summary>The casting flags (creature ints OW_NO_VERBAL, OW_NO_SOMATIC, OW_NO_MATERIAL, request 355/363) the form's Cast cell names.</summary>
    static IEnumerable<string> CastFlags(Creature c) =>
        List((c.Locals.Strings.GetValueOrDefault(CastLocal) ?? "").Replace(',', ';')).Select(x => x.ToUpperInvariant()).Where(x => x.StartsWith("OW", StringComparison.Ordinal) && x.Contains("_NO_"));

    static void Leave(World w, Creature c, string label)
    {
        string tag = TagPrefix + label.ToUpperInvariant();
        ForkSizeChange.SetFormStep(w, c, 0);   // request 742: before the shape goes
        Forget(c, SpeedLocal);
        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == tag, includeHidden: true);
        foreach (var s in List(c.Locals.Strings.GetValueOrDefault(FeatsLocal) ?? ""))
            if (int.TryParse(s, out int feat)) c.Feats.Remove(feat);
        ForkCombatGrants.Revoke(c, GrantPrefix + label + "/");
        if (c.Locals.Ints.TryGetValue(AppearanceWasLocal, out int app)) { c.AppearanceType = app - 1; Forget(c, AppearanceWasLocal); }
        if (c.Locals.Ints.TryGetValue(SizeWasLocal, out int size)) { c.Size = size - 1; Forget(c, SizeWasLocal); }
        foreach (var flag in CastFlags(c).ToList()) Forget(c, flag);
        foreach (var name in List(c.Locals.Strings.GetValueOrDefault(SpecialIntsLocal) ?? "")) Forget(c, name);
        foreach (var name in List(c.Locals.Strings.GetValueOrDefault(SpecialTextsLocal) ?? "")) Forget(c, name);
        if (c.Locals.Ints.ContainsKey(AddedLocal))
            foreach (var name in new[] { CreatureRules.FormAddLocal, "OW_FORM_STR", "OW_FORM_DEX", "OW_FORM_CON", AddedLocal }) Forget(c, name);
        foreach (var name in ForkBodyScores.Locals) Forget(c, name);
        foreach (var name in new[] { FormLocal, SwarmLocal, ActionLocal, RuinedLocal, DroppedLocal, FeatsLocal, SpecialIntsLocal, SpecialTextsLocal, SpecialsLocal, CastLocal, GearLocal, ControlLocal }) Forget(c, name);
    }

    static void Set(Creature c, string name, string value) { c.Locals.Strings[name] = value; c.Locals.Touch(name); }
    static void SetInt(Creature c, string name, int value) { c.Locals.Ints[name] = value; c.Locals.Touch(name); }
    static void Forget(Creature c, string name)
    {
        if (c.Locals.Strings.Remove(name) | c.Locals.Ints.Remove(name)) c.Locals.Touch(name);
    }
}
