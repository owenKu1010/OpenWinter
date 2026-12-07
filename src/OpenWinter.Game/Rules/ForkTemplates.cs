using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Templates (Monster Manual 3.5 ch.5: celestial, fiendish, half-celestial, half-fiend, lycanthrope, vampire, lich...;
/// Races of the Dragon: half-dragon), the engine's own (request 332, tabletop rules; the classic rules keep PRC8's
/// templates.2da). fork_template.2da, a row a template:
/// <list type="bullet">
/// <item>Label (its name in scripts and on the creature), Name and Desc (a strref, or the text itself), LA, Kind (1 inherited:
/// may be chosen at character creation; 2 acquired; 3 given by an event).</item>
/// <item>Who may take it: Races (racialtypes.2da rows, ";"), Types (creature types, <see cref="CreatureRules.TypeNames"/>
/// names, ";"), Excludes (labels it can't stand beside, ";"); empty: any. A template can't be taken twice.</item>
/// <item>What it gives, as supernatural effects tagged <see cref="EffectTagPrefix"/> + label that the engine puts back
/// while the template is on (after death, a rest that cleared them): Str Dex Con Int Wis Cha (adjustments, negative
/// too), NatAC (natural armour), DR and DRBypass (amount, and what overcomes it as ForkReduction reads it: "magic",
/// "silver+good", "-"), Resist (damage type and amount, "fire:10;cold:10"), Immune (immunity types, "disease;poison",
/// or damage types: wholly immune, "fire"), SR and SRPerHD (spell resistance: SR + SRPerHD × Hit Dice, at most SRMax
/// when set; the higher of it and what else the creature has counts as the game does). DR, SR and Resist amounts may
/// grow with Hit Dice: "5@4,10@12" (<see cref="Banded"/>). Forms, FormDR, Control (<see cref="FormsOf"/>). Vfx (";"): visual effects it wears, rows or names made for
/// each head ("EYES_RED_FLAME", <see cref="Visual"/>). RacialClass＋RacialHD: Hit Dice it adds, to a player's creature as to any other (<see cref="GiveRacial"/>).</item>
/// <item>Feats (feat.2da rows, ";"): special qualities and attacks, given while it is on (only those the creature
/// didn't have are taken away with it). Natural weapons come through fork_natural's Feat rows.</item>
/// <item>Type (a racialtypes.2da row the creature now counts as, <see cref="ForkCreatureType.Local"/>; put back when
/// the template goes).</item>
/// </list>
/// The creature's templates are its local string <see cref="ListLocal"/> (labels, ";"), saved with it. Their level
/// adjustment is added to PRC8's persistent "template_LA" (the one its experience and ECL count, inc_ecl GetTotalLA),
/// what was added remembered in <see cref="PrcLaLocal"/>, so PRC's own templates still count beside them.
/// </summary>
public sealed partial class ForkTemplates(World world) : IWorldSystem
{
    public const string Table = "fork_template";
    public const string ListLocal = "OW_TEMPLATES", EffectTagPrefix = "OW_TEMPLATE_", PrcLaLocal = "OW_TEMPLATE_LA_SENT";
    /// <summary>Creature local string per template: the feats it gave that the creature didn't have (";").</summary>
    public const string FeatsLocalPrefix = "OW_TEMPLATE_FEATS_";
    /// <summary>Creature local int: <see cref="ForkCreatureType.Local"/> as it was before a template changed the type, plus one.</summary>
    public const string TypeBeforeLocal = "OW_TEMPLATE_TYPE_WAS", TypeKeptPrefix = "OW_TEMPLATE_TKEEP_";
    public const string PrcLaName = "template_LA";
    public const int KindInherited = 1, KindAcquired = 2, KindEvent = 3;
    /// <summary>A stage of a template class (request 549, <see cref="ForkTemplateClass"/>): not in the handbook's list, not offered to pick.</summary>
    public const int KindStage = 4;
    /// <summary>What <see cref="Apply"/> answers.</summary>
    public const int Done = 1, NotApplicable = 0, NoSuchTemplate = -1, AlreadyHas = -2, Excluded = -3, WrongRace = -4, Classic = -5;
    /// <summary>
    /// The event sent when a creature takes a template or loses one (request 338): OW_ON_TEMPLATE_BEFORE (skip it and the
    /// change isn't made) and OW_ON_TEMPLATE_AFTER, OBJECT_SELF the creature, TEMPLATE the label, ADDED 1 or 0. A script
    /// keeping the creature's looks (race_skin) puts them back from it.
    /// </summary>
    public const string ChangeEvent = "OW_ON_TEMPLATE";
    /// <summary>What ApplyTemplate answers when a script skipped OW_ON_TEMPLATE_BEFORE.</summary>
    public const int Skipped = -6, WrongAlignment = -7;
    /// <summary>The creature lacks the class levels the template asks of whoever takes it (ReqClass, request 707).</summary>
    public const int WrongClass = -8;
    /// <summary>Request 767: the Req column does not hold (an ability score, size or kind the template needs).</summary>
    public const int NotMet = -9;

    /// <summary>Creature local int: PRC8's templates were looked at and moved (<see cref="MovePrc"/>).</summary>
    public const string MovedLocal = "OW_TEMPLATE_PRC_MOVED";

    /// <summary>
    /// Whether the engine's templates are played: the tabletop rules with the new templates chosen
    /// (<see cref="ForkSystems.Templates"/>, request 285); else PRC8's templates.2da, as the classic rules always.
    /// </summary>
    public static bool On(World w) => ForkSystems.On(w, ForkSystems.Templates);

    /// <summary>
    /// The templates the creature may take, of that Kind (0 any): for character creation, inherited ones (Kind 1).
    /// Labels in the table's order.
    /// </summary>
    public static List<string> Available(World w, Creature c, int kind = 0)
    {
        var list = new List<string>();
        if (!On(w)) return list;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = Label(w, r);
            if (label.Length == 0 || Kind(w, r) == KindStage || kind != 0 && Kind(w, r) != kind) continue;
            if (CanTake(w, c, label) == Done) list.Add(label);
        }
        return list;
    }

    /// <summary>The template's name for a player: Name as a strref, or the text itself, or its label.</summary>
    public static string Name(World w, int row) => Text(w, Cell(w, row, "Name"), Label(w, row));
    public static string Description(World w, int row) => Text(w, Cell(w, row, "Desc"), "");
    static string Text(World w, string cell, string otherwise) =>
        cell.Length == 0 ? otherwise : int.TryParse(cell, out int strref) ? w.Resources.TlkString(unchecked((uint)strref)) : cell.Replace('_', ' ');

    /// <summary>
    /// A player's character from a game played with PRC8's templates (request 332 point 6): each of PRC's templates.2da rows
    /// it has (persistent int template_N) that a fork_template row names in PrcRow becomes that template. PRC's mark goes,
    /// with its level adjustment (templates.2da LA) out of template_LA, so PRC's scripts stop keeping it up; the engine's
    /// takes its place, prerequisites unasked (it had it). Once a character (<see cref="MovedLocal"/>).
    /// </summary>
    public static void MovePrc(World w, Creature c)
    {
        if (!On(w)) return;
        var t = w.Resources.TwoDA(Table);
        var prc = w.Resources.TwoDA("templates");
        bool moved = false;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!int.TryParse(Cell(w, r, "PrcRow"), out int n) || n < 0) continue;
            string mark = "template_" + n;
            if (ReadPrc(w, c, mark) == 0) continue;
            WritePrc(w, c, mark, 0);
            WritePrc(w, c, PrcLaName, ReadPrc(w, c, PrcLaName) - prc.GetInt(n, "LA", 0));
            if (!Has(c, Label(w, r)))
            {
                var ev = Nwnx.NwnxEvent.Begin(w, ChangeEvent, c)?.Add("TEMPLATE", Label(w, r)).Add("ADDED", 1);
                ev?.Before();                                       // PRC's template was already there: not to be refused
                Lay(w, c, r);
                ev?.After();
                moved = true;
            }
        }
        SetInt(c, MovedLocal, 1);
        if (moved) Skin(w, c);
    }
    // ------------------------------------------------------------------ PRC8's templates under the classic rules (request 400)

    /// <summary>Creature local string: PRC8 templates.2da rows chosen at creation (",") that aren't laid on yet.</summary>
    public const string PrcPendingLocal = "OW_PRC_TEMPLATE";
    /// <summary>The module script run for a player (OBJECT_SELF) once PRC's OnEnter is over: it calls ApplyTemplateToObject(row, OBJECT_SELF) for every row of <see cref="PrcPendingLocal"/>. Source: tools/nwscript/ow_prc_templ.nss.</summary>
    public const string PrcApplyScript = "ow_prc_templ";

    static string PrcCell(World w, int row, string column) => w.Resources.TwoDA("templates").Get(row, column) is var s && s != "****" ? s.Trim() : "";

    /// <summary>Whether PRC8's own template dialog (prc_switchesc AddTemplates) lists the row: it has a MaintainScript.</summary>
    public static bool PrcListed(World w, int row) =>
        row >= 0 && row < w.Resources.TwoDA("templates").RowCount && PrcCell(w, row, "MaintainScript").Length > 0;

    /// <summary>The PRC template a creation choice names: its row number, or its Label. -1 if none that PRC lists.</summary>
    public static int PrcRow(World w, string choice)
    {
        choice = choice.Trim();
        var t = w.Resources.TwoDA("templates");
        int row = int.TryParse(choice, out int n) ? n : -1;
        if (row < 0)
            for (int r = 0; r < t.RowCount; r++)
                if (string.Equals(PrcCell(w, r, "Label"), choice, StringComparison.OrdinalIgnoreCase)) { row = r; break; }
        return PrcListed(w, row) ? row : -1;
    }

    /// <summary>The PRC template list character creation shows under the classic rules, as the client reads it.</summary>
    public static object[] PrcChoices(World w, Func<int, (bool Can, string Reason)>? test = null)
    {
        var t = w.Resources.TwoDA("templates");
        var list = new List<object>();
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!PrcListed(w, r)) continue;
            string label = PrcCell(w, r, "Label");
            int type = int.TryParse(PrcCell(w, r, "Type"), out int ty) ? ty : 0;
            var entry = new Dictionary<string, object>
            {
                ["label"] = r.ToString(System.Globalization.CultureInfo.InvariantCulture),   // what NewCharacter.Templates holds
                ["prcLabel"] = label,
                ["row"] = r,
                ["prc"] = true,
                ["name"] = Text(w, PrcCell(w, r, "Name"), label),
                ["description"] = Text(w, PrcCell(w, r, "Description"), ""),
                ["la"] = int.TryParse(PrcCell(w, r, "LA"), out int la) ? la : 0,
                ["kind"] = type,
                ["races"] = Array.Empty<string>(), ["types"] = Array.Empty<string>(), ["excludes"] = Array.Empty<string>(),
                ["align"] = Array.Empty<string>(), ["forceAlign"] = "",
            };
            if (test != null) { var (can, why) = test(r); entry["canTake"] = can; entry["reason"] = can ? "" : why; }
            list.Add(entry);
        }
        return list.ToArray();
    }

    /// <summary>The module script that is PRC's dry run (<c>ApplyTemplateToObject(row, OBJECT_SELF, FALSE)</c>). Source: tools/nwscript/ow_prc_ttest.nss.</summary>
    public const string PrcTestScript = "ow_prc_ttest";
    /// <summary>Locals on the probe creature: the row asked (int), the answer (int, 1 = can be taken), the reason a script gave (string).</summary>
    public const string PrcTestRowLocal = "OW_PRC_TROW", PrcTestOkLocal = "OW_PRC_TOK", PrcTestWhyLocal = "OW_PRC_TWHY";

    /// <summary>
    /// Runs PRC's dry run of every listed row on a probe (a throwaway creature with the race, alignment and class chosen so far).
    /// Without the module script nothing can be said, so every row can be taken, with no reason. The probe is registered only
    /// while the scripts run and destroyed after, whatever happens.
    /// </summary>
    public static object[] PrcChoicesFor(World w, Func<Creature?> makeProbe)
    {
        if (w.Scripts == null || !w.Scripts.Exists(PrcTestScript)) return PrcChoices(w, _ => (true, ""));
        var probe = makeProbe();
        if (probe == null) return PrcChoices(w, _ => (true, ""));
        w.Register(probe);
        try
        {
            return PrcChoices(w, row =>
            {
                probe.Locals.Ints[PrcTestRowLocal] = row;
                probe.Locals.Ints.Remove(PrcTestOkLocal);
                probe.Locals.Strings.Remove(PrcTestWhyLocal);
                w.Scripts.Run(PrcTestScript, probe.Id);
                // A script that failed or never answered says nothing against the row.
                bool ok = w.Scripts.LastRunFailed || !probe.Locals.Ints.TryGetValue(PrcTestOkLocal, out int v) || v != 0;
                return (ok, probe.Locals.Strings.GetValueOrDefault(PrcTestWhyLocal, ""));
            });
        }
        finally { w.Destroy(probe); }
    }

    /// <summary>Remember the PRC rows chosen at creation on the character; they are laid on at the first entry (<see cref="LayPrc"/>).</summary>
    public static void RecordPrc(Creature c, IEnumerable<int> rows)
    {
        string list = string.Join(",", rows);
        if (list.Length == 0) return;
        c.Locals.Strings[PrcPendingLocal] = list; c.Locals.Touch(PrcPendingLocal);
    }

    /// <summary>
    /// A player who entered under the classic rules with PRC rows to take, once PRC's OnEnter is done (its local ONENTER gone):
    /// run <see cref="PrcApplyScript"/> and clear the list. Without that script in the module nothing is run and the list stays.
    /// </summary>
    public static void LayPrc(World w, Creature c)
    {
        if (!c.Locals.Strings.TryGetValue(PrcPendingLocal, out var list)) return;
        if (list.Length == 0) { c.Locals.Strings.Remove(PrcPendingLocal); return; }
        if (c.Locals.Ints.GetValueOrDefault("ONENTER") != 0 || !w.Resources.Contains(PrcApplyScript, OpenWinter.Aurora.Resources.ResType.Ncs)) return;
        w.Scripts?.Run(PrcApplyScript, c.Id);
        c.Locals.Strings.Remove(PrcPendingLocal); c.Locals.Touch(PrcPendingLocal);
    }

    /// <summary>The module script run for the creature after its templates changed (request 357): its looks follow them. Skipped when the module has none.</summary>
    public const string SkinScript = "race_skin";

    static void Skin(World w, Creature c) => w.Scripts?.Run(SkinScript, c.Id);

    const float Interval = 3f;
    float _wait;

    public void Step(float dt)
    {
        MadnessStep(dt);                                          // request 536
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        if (ForkMetaMagic.Classic(world))
        {
            foreach (var c in world.AllObjects.OfType<Creature>().Where(x => x.IsPC && !x.IsDead && x.Area != null && x.Locals.Strings.ContainsKey(PrcPendingLocal)).ToList())
                LayPrc(world, c);
            return;
        }
        if (!On(world)) return;
        RiseStep(world);   // request 707
        foreach (var c in world.AllObjects.OfType<Creature>().Where(x => !x.IsDead && x.Area != null).ToList())
        {
            if (c.IsPC && !c.Locals.Ints.ContainsKey(MovedLocal)) MovePrc(world, c);
            if (c.Locals.Strings.ContainsKey(ListLocal)) Refresh(world, c);
            if (c.Locals.Strings.ContainsKey(PendingLocal)) CatchPending(world, c);
            if (IsDown(c)) DownStep(world, c);                      // request 767
            if (TaintTemplate(world, c) == TaintedRaver) TaintApply(world, c, TaintedRaver);   // request 779
        }
    }

    // ------------------------------------------------------------------ spreading (request 358)

    /// <summary>Creature local string: templates a blow has given and that take hold later, "label@gameSeconds;..." (Spread with SpreadDelay).</summary>
    public const string PendingLocal = "OW_TEMPLATE_PENDING";
    /// <summary>Weapon item local string: what the creature weapon is called for SpreadHit ("drain"); without it a piercing creature weapon is a "bite" and a slashing one a "claw".</summary>
    public const string HitKindLocal = "OW_NATURAL_KIND";

    /// <summary>Does a blow with this weapon count for a Spread row's SpreadHit: "natural" (a creature weapon; empty means this), "bite", "claw", a word the weapon's OW_NATURAL_KIND carries ("drain"), or "any" (every melee blow).</summary>
    public static bool SpreadHitMatches(string hit, Item? weapon, bool creatureWeapon, Creature? striker = null)
    {
        hit = hit.Trim().ToLowerInvariant();
        if (hit == "any") return true;
        if (!creatureWeapon) return false;
        if (hit is "" or "natural") return true;
        if (weapon?.Locals.Strings.GetValueOrDefault(HitKindLocal) is { Length: > 0 } kind) return string.Equals(kind, hit, StringComparison.OrdinalIgnoreCase);
        int b = weapon?.BaseItem ?? -1;                                // baseitems.2da: 69 slashing, 70 piercing, 71 bludgeoning, 72 slashing and piercing
        // Request 767 item 5: claws are often the 72 that bites are too. Whose it is tells them apart: the bite slot is a bite; a claw
        // slot beside a filled bite slot, or a 72 that is a natural weapon the engine gave (a template's claws), is not.
        if (striker != null && weapon != null)
        {
            var bite = striker.Equipment.GetValueOrDefault(EquipSlot.CreatureBite);
            if (bite == weapon) return hit == "bite";
            bool claw = bite != null && (striker.Equipment.GetValueOrDefault(EquipSlot.CreatureLeft) == weapon || striker.Equipment.GetValueOrDefault(EquipSlot.CreatureRight) == weapon)
                || b == 72 && Combat.NaturalWeapons.Is(weapon);
            if (claw) return hit == "claw";
        }
        return hit == "bite" ? b is 70 or 72 : hit == "claw" && b is 69 or 72;
    }

    /// <summary>
    /// A blow of a creature with a template that spreads: the target makes a Fortitude save against SpreadDC ("15" or "15+dmg",
    /// the damage the blow dealt added) and when it fails takes the template named in Spread, at once or after SpreadDelay game
    /// hours. The target's own CanTake still decides (races, exclusions, one it has already). Returns the labels given or set.
    /// </summary>
    public static List<string> SpreadFrom(World w, Creature att, Creature target, Item? weapon, bool creatureWeapon, int dealt, Func<int, bool> savedAgainst)
    {
        var given = new List<string>();
        if (!On(w) || att == target || dealt <= 0) return given;
        foreach (var label in Of(att))
        {
            if (SpreadRules(w, label).FirstOrDefault(r => !r.Hit.StartsWith("killed_by_drain", StringComparison.OrdinalIgnoreCase)
                    && SpreadHitMatches(r.Hit, weapon, creatureWeapon, att) && SpreadFits(w, target, r) && CanTake(w, target, r.Spread) == Done) is not { } rule) continue;
            string spread = rule.Spread;
            if (Has(target, spread)) continue;
            // Request 767 item 5 (MM): the curse of lycanthropy does not cross more than one size.
            if (ForkLycanCure.IsLycanthropy(spread) && Math.Abs(CreatureRules.CreatureSize(w, att) - CreatureRules.CreatureSize(w, target)) > 1) continue;
            string dc = rule.Dc.Replace(" ", "").ToLowerInvariant();
            bool plusDmg = dc.EndsWith("+dmg");
            if (plusDmg) dc = dc[..^4];
            if (!int.TryParse(dc, out int baseDc)) baseDc = 15;
            bool bound = MaySpawn(w, att, target, rule.SpawnMax);    // request 672: SpawnMax; one over it rises free-willed (MM p.253)
            if (savedAgainst(baseDc + (plusDmg ? dealt : 0))) continue;
            if (bound) target.Locals.Objects[SpawnMasterLocal] = att.Id; else target.Locals.Objects.Remove(SpawnMasterLocal);
            target.Locals.Touch(SpawnMasterLocal);
            double hours = double.TryParse(rule.Delay, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var h) ? h : 0;
            if (hours <= 0)
            {
                if (Apply(w, target, spread, bound ? att : null) != Done) continue;
                if (ForkLycanCure.IsLycanthropy(spread)) ForkLycanCure.Bitten(w, target);
                given.Add(spread);
                continue;
            }
            var pending = (target.Locals.Strings.GetValueOrDefault(PendingLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (pending.Any(p => p.StartsWith(spread + "@", StringComparison.OrdinalIgnoreCase))) continue;
            pending.Add(spread + "@" + (w.GameTime + hours * w.Clock.HourMs / 1000.0).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            target.Locals.Strings[PendingLocal] = string.Join(";", pending); target.Locals.Touch(PendingLocal);
            if (ForkLycanCure.IsLycanthropy(spread)) ForkLycanCure.Bitten(w, target);
            given.Add(spread);
        }
        return given;
    }

    /// <summary>Creature local object: whose blow gave it a spreading template (a vampire's spawn).</summary>
    public const string SpawnMasterLocal = "OW_SPAWN_MASTER";

    /// <summary>SpawnMax: "4", no more spawn than that at a time; "1HD" or "2HD", their Hit Dice together no more than that many times its own.</summary>
    static bool MaySpawn(World w, Creature att, Creature target, string spawnMax)
    {
        if (spawnMax.ToUpperInvariant() is not { Length: > 0 } cell) return true;
        bool perDie = cell.EndsWith("HD");
        if (!int.TryParse(perDie ? cell[..^2] : cell, out int n)) return true;
        var spawn = w.AllObjects.OfType<Creature>().Where(o => o != target && !o.IsDead && !o.IsDestroyed && o.Locals.Objects.GetValueOrDefault(SpawnMasterLocal) == att.Id);
        return perDie ? spawn.Sum(o => o.TotalLevel) + target.TotalLevel <= n * att.TotalLevel : spawn.Count() < n;
    }

    static void CatchPending(World w, Creature c)
    {
        var keep = new List<string>();
        foreach (var p in c.Locals.Strings[PendingLocal].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int at = p.IndexOf('@');
            if (at > 0 && double.TryParse(p[(at + 1)..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var due) && due > w.GameTime) { keep.Add(p); continue; }
            if (at > 0) Apply(w, c, p[..at], w.Get<Creature>(c.Locals.Objects.GetValueOrDefault(SpawnMasterLocal, GameObject.InvalidId)));
        }
        if (keep.Count > 0) c.Locals.Strings[PendingLocal] = string.Join(";", keep);
        else c.Locals.Strings.Remove(PendingLocal);
        c.Locals.Touch(PendingLocal);
    }

    // ------------------------------------------------------------------ the table

    /// <summary>The row of the template with that label, or -1.</summary>
    public static int Row(World w, string label)
    {
        var t = w.Resources.TwoDA(Table);
        label = label.Trim();
        for (int r = 0; r < t.RowCount; r++)
            if (string.Equals(t.Get(r, "Label").Trim(), label, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    static string Cell(World w, int row, string column) => w.Resources.TwoDA(Table).Get(row, column) is var s && s != "****" ? s.Trim() : "";
    /// <summary>WingsMinSize (a creature size): the row's wings carry only a creature at least that big (the half-dragon's: 4, Large).</summary>
    static bool WingsGrow(World w, Creature c, int row) => Int(w, row, "WingsMinSize") is not (> 0 and var size) || CreatureRules.CreatureSize(w, c) >= size;

    static int Int(World w, int row, string column) => int.TryParse(Cell(w, row, column), out int v) ? v : 0;
    static IEnumerable<string> List(string cell) => cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The template's level adjustment.</summary>
    public static int LA(World w, int row) => row < 0 ? 0 : Int(w, row, "LA");
    public static int Kind(World w, int row) => row < 0 ? 0 : Int(w, row, "Kind");
    public static string Label(World w, int row) => Cell(w, row, "Label");

    // ------------------------------------------------------------------ on a creature

    /// <summary>The labels of the creature's templates.</summary>
    public static List<string> Of(Creature c) =>
        List(c.Locals.Strings.GetValueOrDefault(ListLocal) ?? "").ToList();

    /// <summary>
    /// Request 592 ClassBan: fork_template's ClassBan (classes.2da rows, ";", or "arcane" / "divine" for every class that casts so) names the classes a creature
    /// with the template can't take levels in. Null for allowed (and for the classic rules), else the refusal text.
    /// </summary>
    public static string? ClassRefusal(World w, Creature c, int cls)
    {
        if (Combat.ForkClassRules.Pnp(w) == false || w.Resources.TwoDA(Table).RowCount == 0) return null;
        var classes = w.Resources.TwoDA("classes");
        foreach (var label in Of(c))
        {
            int row = Row(w, label);
            if (row < 0) continue;
            foreach (var part in List(Cell(w, row, "ClassBan")))
            {
                if (part.Equals("all", StringComparison.OrdinalIgnoreCase)) return $"A {Cell(w, row, "Label")} creature cannot take any more class levels.";   // request 696
                bool arcane = classes.GetInt(cls, "Arcane") != 0, divine = !arcane && classes.GetInt(cls, "SpellCaster") != 0;
                bool bans = int.TryParse(part, out int banned) ? banned == cls
                    : part.Equals("arcane", StringComparison.OrdinalIgnoreCase) ? arcane : part.Equals("divine", StringComparison.OrdinalIgnoreCase) && divine;
                if (bans) return $"A {Cell(w, row, "Label")} creature cannot take levels in this class.";
            }
        }
        return null;
    }

    /// <summary>Request 592 NoMagicItems: a template with fork_template NoMagicItems = 1 can't equip or use magic items (a property beyond material and quality).</summary>
    public static bool BarsMagicItem(World w, Creature c, Item item)
    {
        if (Combat.ForkClassRules.Pnp(w) == false || w.Resources.TwoDA(Table).RowCount == 0) return false;
        if (!item.Properties.Any(p => p.Valid && p.Type != 85 && p.Type != 86)) return false;
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row && Int(w, row, "NoMagicItems") == 1) return true;
        return false;
    }

    /// <summary>
    /// Request 592 StripKind: fork_template's StripKind ("SU;SP", or "NATURAL" for EX, SU and SP) takes away the creature's feats of those kinds, by
    /// fork_featkind.2da (Feat, Kind), while it has the template; the feats the template itself gives (Feats) stay. Tabletop rules.
    /// </summary>
    public static bool Strips(World w, Creature c, int feat)
    {
        if (!c.Locals.Strings.ContainsKey(ListLocal) || !Combat.ForkClassRules.Pnp(w) || w.Resources.TwoDA(Table).RowCount == 0) return false;
        TwoDA? kinds = null;
        foreach (var label in Of(c))
        {
            if (Row(w, label) is not (>= 0 and var row)) continue;
            // StripFeats (request 731): these feats whatever fork_featkind says of them
            bool Names(string column) => List(Cell(w, row, column)).Any(s => int.TryParse(s, out int f) && f == feat);
            if (Names("StripFeats") && !Names("Feats")) return true;
            if (Cell(w, row, "StripKind") is not { Length: > 0 } strip) continue;
            if (Names("Feats") || Names("StripKeep")) return false;   // StripKeep: request 663
            // request 731: a race's feat that casts a spell is a spell-like ability, listed or not
            if (Covers(strip, "SP") && w.Resources.TwoDA("feat").GetInt(feat, "SPELLID", -1) >= 0 && Progression.ProgressionRules.RaceFeats(w, c.Race).Contains(feat)) return true;
            kinds ??= w.Resources.TwoDA(ForkPowerTheft.KindTable);
            for (int r = 0; r < kinds.RowCount; r++)
                if (kinds.GetInt(r, "Feat", -1) == feat && Covers(strip, kinds.Get(r, "Kind"))) return true;
        }
        return false;
    }

    /// <summary>Whether one of the creature's templates strips this kind (EX, SU or SP).</summary>
    public static bool StripsKind(World w, Creature c, string kind)
    {
        if (!c.Locals.Strings.ContainsKey(ListLocal) || !Combat.ForkClassRules.Pnp(w) || w.Resources.TwoDA(Table).RowCount == 0) return false;
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row && Covers(Cell(w, row, "StripKind"), kind)) return true;
        return false;
    }

    static bool Covers(string strip, string kind)
    {
        kind = kind.Trim().ToUpperInvariant();
        return kind is "EX" or "SU" or "SP" && List(strip).Any(s => s.Equals(kind, StringComparison.OrdinalIgnoreCase) || s.Equals("NATURAL", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Request 593 SkillAs: fork_template's SkillAs (a classes.2da row) names the class whose skill list a template's creature's skills follow: those are
    /// class skills for every class the creature has (the half-fiend's skills as an outsider's). Whether skill is one of them; false for the classic rules and no template.
    /// </summary>
    public static bool SkillAsClassSkill(World w, Creature c, int skill)
    {
        if (Combat.ForkClassRules.Pnp(w) == false || w.Resources.TwoDA(Table).RowCount == 0) return false;
        var skills = w.Resources.TwoDA("skills");
        foreach (var label in Of(c))
        {
            if (Row(w, label) is not (>= 0 and var row)) continue;
            if (int.TryParse(Cell(w, row, "SkillAs"), out int cls) && cls >= 0 && Progression.ProgressionRules.IsClassSkill(w, cls, skill)) return true;
            // request 719, 9: ClassSkills, skill rows or Labels, "Know*" every one whose Label starts so
            if (w.Resources.TwoDA(Table).ColumnIndex("ClassSkills") >= 0
                && List(Cell(w, row, "ClassSkills")).Any(s => int.TryParse(s, out int one) ? one == skill
                    : s.EndsWith('*') ? skills.Get(skill, "Label").StartsWith(s[..^1], StringComparison.OrdinalIgnoreCase) : skills.Get(skill, "Label").Equals(s, StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }

    public static bool Has(Creature c, string label) => Of(c).Contains(label.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>The level adjustment of the creature's templates.</summary>
    public static int TemplateLA(World w, Creature c) => Of(c).Where(l => !ForkTemplateClass.FromClass(c, l)).Sum(l => LA(w, Row(w, l)) + LaIfOf(c, l));   // a template class's levels are its adjustment (request 549)

    /// <summary>The creature's whole level adjustment: its race's and its templates', less what it bought off.</summary>
    public static int TotalLA(World w, Creature c) => Math.Max(0, ForkLevelAdjustment.Of(w, c) + TemplateLA(w, c) - ForkLaBuyoff.Bought(w, c));

    /// <summary>Request 782: the heading the creation and handbook lists file a template under (fork_template Category); empty without one.</summary>
    public static string Category(World w, int row)
    {
        var t = w.Resources.TwoDA(Table);
        string v = Array.IndexOf(t.Columns, "Category") >= 0 ? t.Get(row, "Category").Trim() : "";
        return v == "****" ? "" : v;
    }

    /// <summary>Request 782: fork_template Partial 1, some of what the template gives isn't in the game yet (its description says which).</summary>
    public static bool Partial(World w, int row)
    {
        var t = w.Resources.TwoDA(Table);
        return Array.IndexOf(t.Columns, "Partial") >= 0 && t.GetInt(row, "Partial", 0) != 0;
    }

    /// <summary>
    /// F8-81 (the user, 12-07: the handbook's template card should explain itself): every template of fork_template with how it is
    /// gained in play — Kind 1 at creation only; a Kind 2 one from the blows of the templates whose Spread names it (with that hit:
    /// bite, drain); Kind 3 by the module's own events — and whether this creature could take it now (<see cref="CanTake"/>).
    /// Empty while the tabletop templates aren't played.
    /// </summary>
    public static object[] Catalog(World w, Creature c)
    {
        if (!On(w)) return [];
        var t = w.Resources.TwoDA(Table);
        var from = new Dictionary<string, List<(string Name, string Hit)>>(StringComparer.OrdinalIgnoreCase);
        for (int r = 0; r < t.RowCount; r++)
            if (Kind(w, r) != KindEvent)
                foreach (var rule in SpreadRules(w, Label(w, r)))
                {
                    if (!from.TryGetValue(rule.Spread, out var list)) from[rule.Spread] = list = [];
                    if (!list.Any(x => x.Name == Name(w, r))) list.Add((Name(w, r), rule.Hit.ToLowerInvariant()));
                }
        var all = new List<object>();
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = Label(w, r);
            if (label.Length == 0) continue;
            var sources = from.GetValueOrDefault(label) ?? [];
            all.Add(new
            {
                label, name = Name(w, r), kind = Kind(w, r), la = LA(w, r), category = Category(w, r), partial = Partial(w, r),
                from = sources.Select(s => s.Name).ToArray(), hit = sources.Select(s => s.Hit).FirstOrDefault(h => h.Length > 0) ?? "",
                can = CanTake(w, c, label),
            });
        }
        return all.ToArray();
    }

    /// <summary>
    /// F8-82 (the user, 12-07, chose "丙": a host switch, off by default): the module variable — 1 a player may take any template
    /// it can (<see cref="CanTake"/>) from the handbook's template list, -1 never, unset leaves it to the host
    /// (<see cref="FreeHostChoice"/>, a module variable so that it goes with saved games). Off, the tabletop rules stand:
    /// an inherited template at creation only, an acquired one from what happens in play.
    /// </summary>
    public const string FreeSwitch = "OW_TEMPLATE_FREE", FreeHostChoice = "OW_TEMPLATE_FREE_HOST";

    /// <summary>Whether players may take templates freely from the handbook (tabletop templates only).</summary>
    public static bool FreePick(World w)
    {
        if (!On(w)) return false;
        int v = w.Module.Locals.Ints.GetValueOrDefault(FreeSwitch);
        return v == 1 || v == 0 && w.Module.Locals.Ints.GetValueOrDefault(FreeHostChoice) == 1;
    }

    /// <summary>The module decides (1 or -1), so the host can't.</summary>
    public static bool FreeFixedByModule(World w) => w.Module.Locals.Ints.GetValueOrDefault(FreeSwitch) != 0;

    /// <summary>The host turns free template picking on or off where the module leaves it open.</summary>
    public static void ChooseFree(World w, bool on)
    {
        if (on) w.Module.Locals.Ints[FreeHostChoice] = 1;
        else w.Module.Locals.Ints.Remove(FreeHostChoice);
        w.Module.Locals.Touch(FreeHostChoice);
    }

    /// <summary>The campaign's next module keeps the host's choice, unless that module sets the switch itself.</summary>
    public static void CarryFree(World old, World next)
    {
        if (!FreeFixedByModule(next) && old.Module.Locals.Ints.GetValueOrDefault(FreeHostChoice) == 1) ChooseFree(next, true);
    }

    /// <summary>Who may flip the switch from the game: the single player, or a DM.</summary>
    public static bool CanSetFree(World w, Creature pc) => !FreeFixedByModule(w) && ForkMaterials.CanSet(w, pc);

    [ClientRequest("template-free")]
    static void AskFree(Request r)
    {
        if (CanSetFree(r.World, r.Player)) ChooseFree(r.World, r.Int("on") != 0);
        r.World.System<ForkRulesInfo>().Send(r.Player, true);
    }

    /// <summary>The player takes a template from the handbook's list while <see cref="FreePick"/>; it is laid as any other (<see cref="Apply"/>).</summary>
    public const string PickedMessage = "You now have the template; its level adjustment counts from now on.",
        RefusedMessage = "That template can't be taken now.";

    [ClientRequest("template-pick")]
    static void AskPick(Request r)
    {
        var w = r.World;
        string label = r.Str("label");
        if (FreePick(w))
        {
            int done = Apply(w, r.Player, label);
            w.Output?.SendMessage(r.Player, done == Done ? PickedMessage : RefusedMessage);
        }
        w.System<ForkRulesInfo>().Send(r.Player, true);
    }

    /// <summary>Whether the creature may take the template; <see cref="Done"/> or why not.</summary>
    public static int CanTake(World w, Creature c, string label)
    {
        if (!On(w)) return Classic;
        int row = Row(w, label);
        if (row < 0) return NoSuchTemplate;
        if (Has(c, label)) return AlreadyHas;
        var mine = Of(c);
        if (List(Cell(w, row, "Excludes")).Any(x => mine.Contains(x, StringComparer.OrdinalIgnoreCase))) return Excluded;
        if (mine.Any(m => Row(w, m) is >= 0 and var other && List(Cell(w, other, "Excludes")).Contains(Label(w, row), StringComparer.OrdinalIgnoreCase)))
            return Excluded;
        var races = List(Cell(w, row, "Races")).Select(s => int.TryParse(s, out int r) ? r : -1).ToList();
        if (races.Count > 0 && !races.Contains(c.Race) && !races.Contains(ForkRaceOverlay.Of(c))) return WrongRace;
        var types = List(Cell(w, row, "Types")).ToList();
        if (types.Count > 0 && !types.Contains(CreatureRules.CreatureType(w, c), StringComparer.OrdinalIgnoreCase)) return WrongRace;
        if (!AlignmentOk(Cell(w, row, "Align"), c)) return WrongAlignment;   // 需求 393, 539
        if (!ClassMet(Cell(w, row, "ReqClass"), c)) return WrongClass;   // request 707
        if (!ForkReq.Meets(w, c, Cell(w, row, "Req"))) return NotMet;     // request 767
        return Done;
    }

    /// <summary>ReqClass (request 707): "class:level" (classes.2da row), "|" between any one of which will do; "ANY:3" counts all class levels. Nothing: anyone.</summary>
    static bool ClassMet(string cell, Creature c)
    {
        if (cell.Length == 0) return true;
        return cell.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(part =>
            part.Split(':', StringSplitOptions.TrimEntries) is [var who, var text] && int.TryParse(text, out int level)
            && (who.Equals("ANY", StringComparison.OrdinalIgnoreCase) ? c.Classes.Sum(x => x.Level) : int.TryParse(who, out int cls) ? CreatureRules.ClassLevel(c, cls) : 0) >= level);
    }

    /// <summary>
    /// 需求 539: the Align column names the alignments the template may go on: Good, Neutral, Evil for the good-evil axis and Lawful,
    /// Chaotic, Balanced (the law-chaos axis's middle) for the other; a creature fits an axis if it is one of the names given for it,
    /// and has to fit every axis the column names. Nothing: any.
    /// </summary>
    public static bool AlignmentOk(string cell, Creature c)
    {
        var words = List(cell).Select(s => s.ToLowerInvariant()).ToList();
        if (words.Count == 0) return true;
        var ge = words.Where(s => s is "good" or "neutral" or "evil").ToList();
        var lc = words.Where(s => s is "lawful" or "chaotic" or "balanced").ToList();
        if (ge.Count > 0 && !ge.Contains(AxisName(c.GoodEvil).ToLowerInvariant())) return false;
        return lc.Count == 0 || lc.Contains(LawAxisName(c.LawfulChaotic));
    }

    /// <summary>The law-chaos axis of a value as the Align column writes it: lawful (70 and up), chaotic (30 and down) or balanced.</summary>
    public static string LawAxisName(int lawfulChaotic) => lawfulChaotic >= 70 ? "lawful" : lawfulChaotic <= 30 ? "chaotic" : "balanced";

    /// <summary>The good-evil axis of a value as the Align column writes it: Good, Neutral or Evil.</summary>
    public static string AxisName(int goodEvil) => CreatureRules.GoodEvil(goodEvil) switch { NwRules.AlignGood => "Good", NwRules.AlignEvil => "Evil", _ => "Neutral" };

    /// <summary>Lays the template on the creature (tabletop rules); <see cref="Done"/> or why not.</summary>
    public static int Apply(World w, Creature c, string label, Creature? by = null)
    {
        int can = CanTake(w, c, label);
        if (can != Done) return can;
        int row = Row(w, label);
        var ev = Nwnx.NwnxEvent.Begin(w, ChangeEvent, c)?.Add("TEMPLATE", Label(w, row)).Add("ADDED", 1);
        if (ev != null && ev.Before()) return Skipped;
        Lay(w, c, row);
        if (c.IsPC && ForkTemplatePick.Open(w, c)) Requests.RacePickRequests.Notify(w, c);   // request 591: asks which
        if (by != null && by != c) { string byKey = ByPrefix + Label(w, row).ToUpperInvariant(); c.Locals.Objects[byKey] = by.Id; c.Locals.Touch(byKey); }   // request 594: who laid it on
        ev?.After();
        Skin(w, c);
        return Done;
    }

    /// <summary>Lays a template a template class gives at its next stage: without CanTake (the first level asked it; the type has changed since). <see cref="Done"/> or why not.</summary>
    public static int ApplyStage(World w, Creature c, string label)
    {
        if (!On(w)) return Classic;
        int row = Row(w, label);
        if (row < 0) return NoSuchTemplate;
        if (Has(c, label)) return AlreadyHas;
        var ev = Nwnx.NwnxEvent.Begin(w, ChangeEvent, c)?.Add("TEMPLATE", Label(w, row)).Add("ADDED", 1);
        if (ev != null && ev.Before()) return Skipped;
        Lay(w, c, row);
        ev?.After();
        Skin(w, c);
        return Done;
    }

    static void Lay(World w, Creature c, int row)
    {
        string own = Label(w, row);
        var list = Of(c);
        list.Add(own);
        SetList(c, list);
        ReplaceFeats(w, c, own, row);                             // request 533a: FeatsReplace, only its own feats are left
        // Feats: those it gives that the creature hadn't, so that taking it away leaves the creature's own.
        var given = new List<int>();
        foreach (var s in List(Cell(w, row, "Feats")))
            if (int.TryParse(s, out int feat) && feat >= 0 && !c.Feats.Contains(feat)) { c.Feats.Add(feat); given.Add(feat); }
        if (given.Count > 0) SetString(c, FeatsLocalPrefix + own.ToUpperInvariant(), string.Join(';', given));
        if (Int(w, row, "Type") is > 0 and var type && TypeUnless(w, c, row))
            SetInt(c, TypeKeptPrefix + own.ToUpperInvariant(), 1);     // 需求 539: a creature of such a type keeps its type, noted so that going doesn't give it
        else if (Int(w, row, "Type") is > 0 and var type2)
        {
            type = type2;
            if (!c.Locals.Ints.ContainsKey(TypeBeforeLocal)) SetInt(c, TypeBeforeLocal, c.Locals.Ints.GetValueOrDefault(ForkCreatureType.Local) + 1);
            SetInt(c, ForkCreatureType.Local, type);
        }
        if (Int(w, row, "Incorporeal") == 1 && c.Locals.Ints.GetValueOrDefault(OpenWinter.Game.Combat.ForkIncorporeal.Local) == 0)
            SetInt(c, OpenWinter.Game.Combat.ForkIncorporeal.Local, 1);   // request 533b: it is incorporeal while it carries the template
        ForceAlignment(w, c, own, row);                           // 需求 393, 536: the axes it fixes
        GiveRacial(w, c, own, row);
        GiveLanguages(w, c, own, row);                            // request 719, 9: LanguagePicks
        RebuildHitDice(w, c, own, row);                           // request 533a: HitDie, HDDrop, HDMult of a creature that isn't a player's
        GrowOnLay(w, c, own, row);                                // request 685: SizeAdd
        Refresh(w, c);
        LayLaIf(w, c, row, own);                                  // request 622: the score-dependent part of the level adjustment, measured with the template on
    }

    const string LanguagesPrefix = "OW_TEMPLATE_LANG_";

    /// <summary>LanguagePicks (a number, or INT for the Intelligence modifier): that many languages more to choose, as those a new character left unchosen.</summary>
    static void GiveLanguages(World w, Creature c, string label, int row)
    {
        if (w.Resources.TwoDA(Table).ColumnIndex("LanguagePicks") < 0 || Cell(w, row, "LanguagePicks") is not { Length: > 0 } cell) return;
        int n = cell.Equals("INT", StringComparison.OrdinalIgnoreCase) ? CreatureRules.AbilityModifier(w, c, NwRules.AbilityInt) : int.TryParse(cell, out int v) ? v : 0;
        if (n <= 0) return;
        SetInt(c, Progression.ForkLanguages.FreeLocal, Math.Max(0, c.Locals.Ints.GetValueOrDefault(Progression.ForkLanguages.FreeLocal)) + n);
        SetInt(c, LanguagesPrefix + label.ToUpperInvariant(), n);
    }

    /// <summary>Those not yet chosen go with the template; a language already learnt stays.</summary>
    static void TakeLanguages(Creature c, string label)
    {
        string key = LanguagesPrefix + label.ToUpperInvariant();
        if (!c.Locals.Ints.TryGetValue(key, out int n)) return;
        int free = c.Locals.Ints.GetValueOrDefault(Progression.ForkLanguages.FreeLocal) - n;
        if (free > 0) SetInt(c, Progression.ForkLanguages.FreeLocal, free); else ForgetInt(c, Progression.ForkLanguages.FreeLocal);
        ForgetInt(c, key);
    }

    /// <summary>
    /// What the creature's templates say about its forms (fork_template Forms, FormDR, Control; request 363): Forms, the labels of
    /// fork_form the templates let it take (null when none of its templates names any: no limit); FormDR, a damage reduction
    /// that replaces the form's own ("5/silver", innate and acquired differ); Control, what replaces the form's Control
    /// (the difficulty of changing into it; "0" for none).
    /// </summary>
    public static List<string>? FormsOf(World w, Creature c)
    {
        List<string>? all = null;
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row && List(Cell(w, row, "Forms")).ToList() is { Count: > 0 } forms) (all ??= []).AddRange(forms);
        return all;
    }

    /// <summary>The last non-empty FormDR (or Control) cell of the creature's templates, or null.</summary>
    public static string? FormCell(World w, Creature c, string column)
    {
        string? found = null;
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row && Cell(w, row, column) is { Length: > 0 } text) found = text;
        return found;
    }

    const string AlignGivenPrefix = "OW_TEMPLATE_ALN_";
    const string ClimbGivenPrefix = "OW_TEMPLATE_CLB_";
    const string RacialLevelsPrefix = "OW_TEMPLATE_RHD_", RacialHitPointsPrefix = "OW_TEMPLATE_RHP_";

    /// <summary>
    /// RacialClass (a classes.2da row) and RacialHD (levels): the Hit Dice a template adds (lycanthropy: the animal's), taken as
    /// that many levels of the class, so hit points, attack, saves and skill points are the class's (request 363). A level is
    /// marked in the level history (<see cref="CreatureRules.TemplateLevelField"/>), so it isn't one the player chose: the
    /// experience that lets a player take the next level counts it (its level is the higher one, as the book's), but losing
    /// experience doesn't take it away, and the legal-character check doesn't hold it to the class's entry rules. Stops at the
    /// highest level. What it gave is remembered to take away again.
    /// </summary>
    static void GiveRacial(World w, Creature c, string label, int row)
    {
        int cls = Int(w, row, "RacialClass"), dice = Int(w, row, "RacialHD");
        if (dice <= 0 || Cell(w, row, "RacialClass") == "" || cls < 0) return;
        CreatureRules.EnsureInit(w, c);
        int before = c.BaseHitPoints, done = 0;
        for (int i = 0; i < dice && c.TotalLevel < CreatureRules.MaxLevel; i++)
        {
            if (Progression.PackageBuilder.LevelUpNpc(w, c, cls, -1, false, checkVariables: false) == 0) break;
            var history = c.Template.GetList("LvlStatList");
            if (history.Count == c.TotalLevel) history[^1].SetString(CreatureRules.TemplateLevelField, label);
            done++;
        }
        if (done == 0) return;
        SetInt(c, RacialLevelsPrefix + label.ToUpperInvariant(), done);
        SetInt(c, RacialHitPointsPrefix + label.ToUpperInvariant(), Math.Max(0, c.BaseHitPoints - before));
    }

    /// <summary>Takes back the levels <see cref="GiveRacial"/> gave: from the level history, with what each gave (hit points, skill points, feats); a creature without one loses the levels and hit points it recorded.</summary>
    static void TakeRacial(World w, Creature c, string label)
    {
        string key = RacialLevelsPrefix + label.ToUpperInvariant();
        int done = c.Locals.Ints.GetValueOrDefault(key), row = Row(w, label);
        if (done <= 0 || row < 0) { ForgetInt(c, key); return; }
        var history = c.Template.GetList("LvlStatList");
        bool recorded = history.Count == c.TotalLevel && history.Any(e => string.Equals(e.GetString(CreatureRules.TemplateLevelField), label, StringComparison.OrdinalIgnoreCase));
        if (recorded)
        {
            for (int i = history.Count - 1; i >= 0; i--)
                if (string.Equals(history[i].GetString(CreatureRules.TemplateLevelField), label, StringComparison.OrdinalIgnoreCase))
                    CreatureRules.RemoveLevelAt(w, c, i);
            CreatureRules.SyncHitPoints(w, c);
            w.MarkChanged(c);
        }
        else if (CreatureRules.ClassIndex(c, Int(w, row, "RacialClass")) is >= 0 and var index)
        {
            var cc = c.Classes[index];
            cc.Level -= done;
            if (cc.Level <= 0) c.Classes.RemoveAt(index);
            c.BaseHitPoints = Math.Max(1, c.BaseHitPoints - c.Locals.Ints.GetValueOrDefault(RacialHitPointsPrefix + label.ToUpperInvariant()));
            CreatureRules.SyncHitPoints(w, c);
            w.MarkChanged(c);
        }
        ForgetInt(c, key);
        ForgetInt(c, RacialHitPointsPrefix + label.ToUpperInvariant());
    }

    /// <summary>Takes the template off: its effects, the feats it gave, the type it made. 1 done, 0 it hadn't it.</summary>
    public static int Remove(World w, Creature c, string label, string? successor = null)
    {
        var list = Of(c);
        string? own = list.FirstOrDefault(l => string.Equals(l, label.Trim(), StringComparison.OrdinalIgnoreCase));
        if (own == null) return 0;
        var ev = Nwnx.NwnxEvent.Begin(w, ChangeEvent, c)?.Add("TEMPLATE", own).Add("ADDED", 0);
        if (ev != null && ev.Before()) return 0;
        list.Remove(own);
        SetList(c, list);
        int row = Row(w, own);
        RemoveEffects(w, c, own);
        ClassRelease(w, c, own);                                  // request 719, 8
        ReleaseMaster(w, c, own);                                 // request 594
        ForkTemplatePick.Release(w, c, own, successor);           // request 591; 696: the next stage keeps its groups' picks
        ReleaseAlignment(w, c, own, row, list);                   // only if nothing has moved it since
        string featsKey = FeatsLocalPrefix + own.ToUpperInvariant();
        foreach (var s in List(c.Locals.Strings.GetValueOrDefault(featsKey) ?? ""))
            if (int.TryParse(s, out int feat)) c.Feats.Remove(feat);
        Forget(c, featsKey);
        RestoreFeats(c, own);                                     // request 533a
        RestoreHitDice(w, c, own);
        TakeRacial(w, c, own);
        TakeLanguages(c, own);                                    // request 719, 9
        // The type: the one before the first template that changed it, once no template left changes it.
        ForgetInt(c, TypeKeptPrefix + own.ToUpperInvariant());
        ForgetInt(c, LaIfPrefix + own.ToUpperInvariant());        // request 622
        ForgetSize(w, c, own);                                    // request 685
        int stillTyped = list.Where(l => !c.Locals.Ints.ContainsKey(TypeKeptPrefix + l.ToUpperInvariant())).Select(l => Row(w, l)).Where(r => r >= 0).Select(r => Int(w, r, "Type")).LastOrDefault(t => t > 0);
        if (stillTyped > 0) SetInt(c, ForkCreatureType.Local, stillTyped);
        else if (c.Locals.Ints.TryGetValue(TypeBeforeLocal, out int was))
        {
            if (was - 1 > 0) SetInt(c, ForkCreatureType.Local, was - 1);
            else ForgetInt(c, ForkCreatureType.Local);
            ForgetInt(c, TypeBeforeLocal);
        }
        if (Int(w, row, "Incorporeal") == 1 && !list.Select(l => Row(w, l)).Any(r => r >= 0 && Int(w, r, "Incorporeal") == 1)) ForgetInt(c, OpenWinter.Game.Combat.ForkIncorporeal.Local);
        SyncPrc(w, c);
        Sync(w, c);
        ev?.After();
        Skin(w, c);
        return 1;
    }

    /// <summary>Puts back what the creature's templates give and tells PRC their level adjustment.</summary>
    public static void Refresh(World w, Creature c)
    {
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row) Effects(w, c, label, row);
        ClassSync(w, c);                                          // request 719, 8
        SyncPrc(w, c);
        Sync(w, c);                                               // request 533a: SetAbility, NoSkills, SingleAction
    }

    // ------------------------------------------------------------------ effects

    /// <summary>Creature local ints set only on the copy a legal-character replay levels up: it has no template effects of its own.</summary>
    public const string ReplayAbilityPrefix = "OW_TEMPLATE_REPLAY_";

    /// <summary>A score once the templates' lowest scores (AbilityMin) are counted: for feat and skill point rules that add to the base score.</summary>
    public static int Floored(Creature c, int ability, int score) => Math.Max(AbilityFloor(c, ability), score);

    /// <summary>
    /// What the templates add to an ability score (their tagged ability effects, summed). A template is part of what the
    /// character is, so the sheet counts it as the character's own, white like the creature skin; only effects and items colour a score.
    /// </summary>
    public static int AbilityBonus(World w, Creature c, int ability)
    {
        int sum = c.Locals.Ints.GetValueOrDefault(ReplayAbilityPrefix + ability);
        // No template effect, nothing to add: leave the script constants (nwscript.nss) unread.
        if (!c.Effects.Any(e => e.Tag?.StartsWith(EffectTagPrefix, StringComparison.Ordinal) == true)) return sum;
        var k = EffectConstants.Of(w);
        int inc = k["EFFECT_TYPE_ABILITY_INCREASE"], dec = k["EFFECT_TYPE_ABILITY_DECREASE"];
        foreach (var e in c.Effects)
            if (e.Tag is { } tag && tag.StartsWith(EffectTagPrefix, StringComparison.Ordinal) && e.Ints.Length > 1 && e.Ints[0] == ability)
                sum += e.Type == inc ? e.Ints[1] : e.Type == dec ? -e.Ints[1] : 0;
        return sum;
    }

    static void Effects(World w, Creature c, string label, int row)
    {
        var k = EffectConstants.Of(w);
        var sys = w.System<EffectSystem>();
        string tag = EffectTagPrefix + label.ToUpperInvariant();
        var want = new List<Effect>();
        Effect New(string type, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = tag };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            want.Add(e);
            return e;
        }
        string[] abilities = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];
        for (int a = 0; a < 6; a++)
            if (Int(w, row, abilities[a]) is not 0 and var by && AbilityNeedMet(w, c, row, a)) New(by > 0 ? "ABILITY_INCREASE" : "ABILITY_DECREASE", a, Math.Abs(by));
        // request 780, 4: AbilityEnh "Con:10;Str:4", an enhancement bonus (it doesn't stack with other enhancement bonuses) that goes with the template
        foreach (var (a, by) in AbilityPairs(Cell(w, row, "AbilityEnh")))
            if (by > 0)
            {
                var e = New("ABILITY_INCREASE", a, by);
                if (ForkBonusTypes.MarkEffect(e, "enhancement") is { } typed) want[^1] = typed;
            }
        // NatACClear 1 (需求 539): the base natural armour goes (a penalty as big as it is), and DeflectCha 1 gives the Charisma modifier as a deflection bonus instead;
        // NatACMin N: the natural armour is N or what it was, whichever is more, so it is made up to N.
        if (Int(w, row, "NatACClear") == 1 && c.NaturalAC > 0) New("AC_DECREASE", c.NaturalAC, NwRules.AcNatural);
        // NatACMul (request 663): the base natural armour counts that percent, rounded down
        if (Int(w, row, "NatACMul") is > 0 and < 100 and var part && c.NaturalAC > 0 && Int(w, row, "NatACClear") != 1)
            New("AC_DECREASE", c.NaturalAC - c.NaturalAC * part / 100, NwRules.AcNatural);
        if (Int(w, row, "DeflectCha") == 1 && CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha) is > 0 and var deflect) New("AC_INCREASE", deflect, NwRules.AcDeflection);
        int natural = Int(w, row, "NatAC") + BySize(Cell(w, row, "NatACBySize"), c.Size) + Growth(c, label).Natural;
        if (Int(w, row, "NatACMin") is > 0 and var atLeast && Int(w, row, "NatACClear") != 1) natural += Math.Max(0, atLeast - c.NaturalAC - natural);
        if (natural > 0) New("AC_INCREASE", natural, NwRules.AcNatural);   // NatACBySize: request 533a
        foreach (var (skill, amount) in SkillMods(w, row)) New(amount > 0 ? "SKILL_INCREASE" : "SKILL_DECREASE", skill, Math.Abs(amount));
        foreach (var (save, amount) in SaveKindMods(w, row)) New(amount > 0 ? "SAVING_THROW_INCREASE" : "SAVING_THROW_DECREASE", save, Math.Abs(amount), NwRules.SaveTypeAll);   // request 696
        int hd = Math.Max(1, c.TotalLevel);
        if (Banded(Cell(w, row, "DR"), hd) is > 0 and var dr)
        {
            var e = New("DAMAGE_REDUCTION", dr, 1, 0);
            if (BandedText(Cell(w, row, "DRBypass"), hd) is { Length: > 0 } bypass && ForkReduction.WithBypass(w, e, bypass).Copy is Effect made)
            {
                made.Tag = tag; made.SubType = k.Supernatural;
                want[^1] = made;
            }
        }
        foreach (var pair in List(Cell(w, row, "Resist")))
        {
            var parts = pair.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && Banded(parts[1], hd) is > 0 and var amount && Constant(k, "DAMAGE_TYPE_", parts[0]) is { } type)
                New("DAMAGE_RESISTANCE", type, amount, 0);
        }
        foreach (var (type, amount) in SaveTypeMods(w, k, row)) New(amount > 0 ? "SAVING_THROW_INCREASE" : "SAVING_THROW_DECREASE", 0, Math.Abs(amount), type);   // request 649
        foreach (var name in List(Cell(w, row, "Immune")))
        {
            // request 780: "ability_decrease@Undead", only against what such a creature does
            var of = name.Split('@', 2, StringSplitOptions.TrimEntries);
            if (of.Length == 2)
            {
                if (Constant(k, "IMMUNITY_TYPE_", of[0]) is { } only && RaceRow(w, of[1]) is >= 0 and var foe) New("IMMUNITY", only).VersusRace = foe;
            }
            else if (Constant(k, "IMMUNITY_TYPE_", name) is { } type) New("IMMUNITY", type);
            else if (Constant(k, "DAMAGE_TYPE_", name) is { } energy) New("DAMAGE_IMMUNITY_INCREASE", energy, 100);   // immunity to an energy
        }
        if (Int(w, row, "SpeedMul") is > 0 and var mul && mul != 100) New(mul > 100 ? "MOVEMENT_SPEED_INCREASE" : "MOVEMENT_SPEED_DECREASE", Math.Abs(mul - 100));   // request 590
        foreach (var pair in List(Cell(w, row, "Vuln")))        // request 550: damage taken more of, "fire:50"
        {
            var parts = pair.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && int.TryParse(parts[1], out int more) && more > 0 && Constant(k, "DAMAGE_TYPE_", parts[0]) is { } kind) New("DAMAGE_IMMUNITY_DECREASE", kind, more);
        }
        if (RegenAt(w, row, hd, c) is > 0 and var regen) New("REGENERATE", regen).Floats[0] = World.HeartbeatInterval;   // fast healing: that many points a round (需求 390)
        if (Int(w, row, "TurnRes") is not 0 and var turn) New(turn > 0 ? "TURN_RESISTANCE_INCREASE" : "TURN_RESISTANCE_DECREASE", Math.Abs(turn));   // 需求 391
        if (Int(w, row, "Climb") is not 0 and var climb && c.Locals.Ints.GetValueOrDefault(CreatureRules.ClimbLocal) == 0
            && !c.Locals.Ints.ContainsKey(ClimbGivenPrefix + label.ToUpperInvariant()))
        {
            c.Locals.Ints[CreatureRules.ClimbLocal] = climb; c.Locals.Touch(CreatureRules.ClimbLocal);   // 需求 392: spider climbing, noted so it is taken back only if the template gave it
            c.Locals.Ints[ClimbGivenPrefix + label.ToUpperInvariant()] = 1; c.Locals.Touch(ClimbGivenPrefix + label.ToUpperInvariant());
        }
        foreach (var name in List(Cell(w, row, "Vfx")))
            if (Visual(w, k, c, name) is > 0 and var vfx) New("VISUALEFFECT", vfx, 0).Floats[0] = 1f;
        int sr = Banded(Cell(w, row, "SR"), hd) + Int(w, row, "SRPerHD") * hd;
        if (Int(w, row, "SRMax") is > 0 and var most) sr = Math.Min(sr, most);
        // request 780, 4: SRPerCR 1 adds the creature's base challenge rating (its Hit Dice when it has none)
        if (Int(w, row, "SRPerCR") > 0) sr += c.ChallengeRating > 0 ? (int)c.ChallengeRating : hd;
        if (Cell(w, row, "SR").Length + Cell(w, row, "SRPerHD").Length + Cell(w, row, "SRPerCR").Length > 0 && sr > 0) New("SPELL_RESISTANCE_INCREASE", sr);

        // request 685: UndeadTraits "all" (or ForkUndeadTraits' part bits); the other undead immunities are the Immune column's
        if (Cell(w, row, "UndeadTraits") is { Length: > 0 } undead)
        {
            var e = ForkUndeadTraits.Make(w, int.TryParse(undead, out int parts) ? parts : ForkUndeadTraits.All | ForkUndeadTraits.PhysicalAbility);
            e.SubType = k.Supernatural; e.Creator = c.Id; e.SpellId = -1; e.Tag = tag;
            want.Add(e);
        }

        // Keep what is there and still wanted; put back what is missing; take away what is no longer wanted.
        var have = c.Effects.Where(e => e.Tag == tag).ToList();
        foreach (var e in want)
        {
            var same = have.FirstOrDefault(h => h.Type == e.Type && h.Ints.Take(3).SequenceEqual(e.Ints.Take(3)));
            if (same != null) { have.Remove(same); continue; }
            sys.Apply(e, k.Permanent, c, 0);
        }
        foreach (var stale in have) sys.RemoveOnly(c, stale);
    }

    static void RemoveEffects(World w, Creature c, string label)
    {
        string tag = EffectTagPrefix + label.ToUpperInvariant();
        var sys = w.System<EffectSystem>();
        foreach (var e in c.Effects.Where(e => e.Tag == tag).ToList()) sys.RemoveOnly(c, e);
        string given = ClimbGivenPrefix + label.ToUpperInvariant();
        if (c.Locals.Ints.ContainsKey(given))
        {
            ForgetInt(c, given);
            if (!c.Locals.Ints.Keys.Any(n => n.StartsWith(ClimbGivenPrefix, StringComparison.Ordinal))) ForgetInt(c, CreatureRules.ClimbLocal);
        }
    }

    /// <summary>
    /// A number that may grow with Hit Dice: "5", or "value@from" pieces by commas, the last one reached counting
    /// ("5@4,10@12": nothing below 4 Hit Dice, 5 from 4, 10 from 12). A full-width ＠ is read as @.
    /// </summary>
    public static int Banded(string cell, int hitDice)
    {
        int value = 0, reached = int.MinValue;
        foreach (var piece in cell.Replace('＠', '@').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = piece.Split('@', StringSplitOptions.TrimEntries);
            if (!int.TryParse(parts[0], out int v)) continue;
            int from = parts.Length > 1 && int.TryParse(parts[1], out int f) ? f : 0;
            if (from <= hitDice && from >= reached) { value = v; reached = from; }
        }
        return value;
    }

    static readonly string[] HeadNames = ["DWARF", "ELF", "GNOME", "HALFLING", "HALFELF", "HALFORC", "HUMAN"];

    /// <summary>
    /// A Vfx cell entry: a visualeffects.2da row, or the middle of a VFX_ constant's name made for each head
    /// ("EYES_RED_FLAME": VFX_EYES_RED_FLAME_ELF_FEMALE for a female elf), tried for the creature's appearance (player
    /// races' rows 0–6; a half-elf falls back to the human's) and gender, then without the gender, then alone.
    /// </summary>
    public static int Visual(World w, EffectConstants k, Creature c, string entry)
    {
        if (int.TryParse(entry, out int row)) return row;
        string stem = "VFX_" + entry.Trim().ToUpperInvariant().Replace(' ', '_');
        string gender = c.Gender == 1 ? "FEMALE" : "MALE";
        var heads = new List<string>();
        if (c.AppearanceType is >= 0 and var a && a < HeadNames.Length) heads.Add(HeadNames[a]);
        if (heads.Count == 0 || heads[0] == "HALFELF") heads.Add("HUMAN");
        foreach (var head in heads)
        {
            if (Named(w, k, stem + "_" + head + "_" + gender) is { } v) return v;
            if (Named(w, k, stem + "_" + head) is { } v2) return v2;
        }
        return Named(w, k, stem) ?? 0;
    }

    /// <summary>A VFX_ constant of nwscript.nss, else a row of visualeffects.2da whose Label is that name (a pack's own rows).</summary>
    static int? Named(World w, EffectConstants k, string key)
    {
        try { return k[key]; } catch (KeyNotFoundException) { }
        var t = w.Resources.TwoDA("visualeffects");
        for (int r = 0; r < t.RowCount; r++)
            if (string.Equals(t.Get(r, "Label").Trim(), key, StringComparison.OrdinalIgnoreCase)) return r;
        return null;
    }

    internal static int? Constant(EffectConstants k, string prefix, string name)
    {
        string key = prefix + name.Trim().ToUpperInvariant().Replace(' ', '_');
        try { return k[key]; } catch (KeyNotFoundException) { return null; }
    }

    // ------------------------------------------------------------------ PRC's level adjustment

    /// <summary>
    /// Keeps PRC's persistent "template_LA" (a player's own: its campaign database, else the creature's local int)
    /// at what it had from PRC's own templates plus the level adjustment of the engine's.
    /// </summary>
    static void SyncPrc(World w, Creature c)
    {
        int ours = TemplateLA(w, c), sent = c.Locals.Ints.GetValueOrDefault(PrcLaLocal);
        if (ours == sent) return;
        int prc = ReadPrc(w, c, PrcLaName);
        WritePrc(w, c, PrcLaName, prc - sent + ours);
        if (ours != 0) SetInt(c, PrcLaLocal, ours); else ForgetInt(c, PrcLaLocal);
    }

    static bool InDb(Creature c) => c.IsPC && c.Master == GameObject.InvalidId;

    /// <summary>PRC's "template_LA" for the creature, read where PRC reads it (inc_persist_loca GetPersistantLocalInt).</summary>
    public static int ReadPrc(World w, Creature c, string name = PrcLaName)
    {
        if (!InDb(c)) return c.Locals.Ints.GetValueOrDefault(name);
        // Reading must not give a character a database it has none of: that would change what a save carries.
        if (c.Database is not { IsOpen: true } && c.Template.GetStruct("SQLite")?.GetBytes("Data") is not { Length: > 0 }) return 0;
        if (w.System<PersistenceSystem>().ObjectDb(c) is not { } db) return 0;
        using var q = db.Prepare("SELECT value FROM sqlocalsplayer_table WHERE type = 1 AND varname = @name;", out _);
        if (q == null) return 0;
        q.BindText(q.ParameterIndex("@name"), name);
        return q.Step() == 100 /* SQLITE_ROW */ && int.TryParse(q.Text(0), out int v) ? v : 0;
    }

    /// <summary>Writes PRC's persistent int where PRC reads it; 0 deletes it, as PRC's DeletePersistantLocalInt does.</summary>
    public static void WritePrc(World w, Creature c, string name, int value)
    {
        if (!InDb(c)) { if (value != 0) SetInt(c, name, value); else ForgetInt(c, name); return; }
        if (w.System<PersistenceSystem>().ObjectDb(c) is not { } db) return;
        db.Exec("CREATE TABLE IF NOT EXISTS sqlocalsplayer_table (type INTEGER, varname TEXT, value TEXT, timestamp INTEGER, PRIMARY KEY(type, varname));");
        using var q = db.Prepare(value != 0
            ? "INSERT OR REPLACE INTO sqlocalsplayer_table (type, varname, value, timestamp) VALUES (1, @name, @value, strftime('%s','now'));"
            : "DELETE FROM sqlocalsplayer_table WHERE type = 1 AND varname = @name;", out _);
        if (q == null) return;
        q.BindText(q.ParameterIndex("@name"), name);
        if (value != 0) q.BindText(q.ParameterIndex("@value"), value.ToString());
        q.Step();
    }

    // ------------------------------------------------------------------ locals

    static void SetList(Creature c, List<string> list)
    {
        if (list.Count > 0) SetString(c, ListLocal, string.Join(';', list));
        else Forget(c, ListLocal);
    }

    static void SetString(Creature c, string name, string value) { c.Locals.Strings[name] = value; c.Locals.Touch(name); }
    static void Forget(Creature c, string name) { if (c.Locals.Strings.Remove(name)) c.Locals.Touch(name); }
    static void SetInt(Creature c, string name, int value) { c.Locals.Ints[name] = value; c.Locals.Touch(name); }
    static void ForgetInt(Creature c, string name) { if (c.Locals.Ints.Remove(name)) c.Locals.Touch(name); }
}
