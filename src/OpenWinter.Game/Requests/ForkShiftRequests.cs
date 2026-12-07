using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 659: the client's change-shape window. Requests shift-list {profile?}, shift-do {profile, form, gear?},
/// shift-back {}, shift-learn {profile, target}, shift-forget {profile, form} and shift-quick {profile, slot, form}; each is
/// answered by the notice <see cref="Notice"/> with the whole state. A character may use a profile when it has one of the
/// profile's Needs (else UseFeats) feats, or while a spell or a conversation it took the place of has granted it. PRC8's
/// shifting conversations open this window instead (<see cref="ForkPrcConvs"/>).
/// </summary>
public static class ForkShiftRequests
{
    public const string Notice = "shift-state", GrantLocal = "OW_SHIFT_GRANT", GrantLevelLocal = "OW_SHIFT_GRANT_CL", QuickLocal = "OW_SHIFT_QUICK_";
    public const int Slots = 10;

    static readonly string[] SizeNames = { "", "超小型", "小型", "中型", "大型", "超大型", "巨型", "超巨型" };
    static readonly (string Local, string Name)[] AttackNames =
    {
        ("OW_GRAB", "擒抱"), ("OW_CONSTRICT", "绞缠"), ("OW_POUNCE", "猛扑"), ("OW_RAKE", "扒抓"), ("OW_REND", "撕裂"), ("OW_TRIP_BITE", "绊摔"),
        ("OW_TRAMPLE", "践踏"), ("OW_SWALLOW", "吞咽"), ("OW_ATTACH", "附着"), ("OW_BLOOD_DRAIN", "吸血"),
    };

    static ForkShiftRequests()
    {
        Register("prc_shift_convo", (_, _) => "shifter");
        Register("prc_chngshp_conv", (w, pc) =>
        {
            int spell = pc.Locals.Ints.GetValueOrDefault("ChangeShapeConfig");
            return ForkShiftForms.BySpell(w, spell) ?? "changeshape";
        });
    }

    static void Register(string script, Func<World, Creature, string> profile) =>
        ForkPrcConvs.Register(ForkShift.System, script, (w, pc) => Open(w, pc, profile(w, pc), pc.TotalLevel));

    /// <summary>Makes sure the conversations are taken over (ConversationService, before it asks).</summary>
    public static void Ready() { }

    /// <summary>Grants the profile for one change and shows the window.</summary>
    public static void Open(World w, Creature pc, string profile, int casterLevel)
    {
        pc.Locals.Strings[GrantLocal] = profile;
        pc.Locals.Ints[GrantLevelLocal] = Math.Max(1, casterLevel);
        Send(w, pc, profile);
    }

    /// <summary>
    /// Request 661: a spell or a feat's spell that a profile names, under the new version, done by the engine in place of
    /// its script: change back, change into the quick slot's form, or show the window. <paramref name="casterLevel"/> above 0:
    /// a spell was cast, which grants the profile and has paid its action; 0: the creature uses an ability of its own.
    /// False when the spell is nobody's.
    /// </summary>
    public static bool Spell(World w, Creature c, int spell, int casterLevel)
    {
        if (!ForkShift.On(w) || ForkShiftForms.SpellRole(w, spell) is not { } role) return false;
        if (role.Back)
        {
            if (casterLevel > 0) ForkShift.Back(w, c); else Tell(w, c, Back(w, c));
            return true;
        }
        if (casterLevel > 0) { c.Locals.Strings[GrantLocal] = role.Profile; c.Locals.Ints[GrantLevelLocal] = casterLevel; }
        if (role.Slot >= 0 && Quick(c, role.Profile)[Math.Min(role.Slot, Slots - 1)] is { Length: > 0 } form)
            Tell(w, c, Do(w, c, role.Profile, form, keepGear: false));
        else Send(w, c, role.Profile);
        return true;
    }

    static bool Owns(World w, Creature c, ShiftProfile p)
    {
        var t = w.Resources.TwoDA(ForkShift.Table);
        string cell = t.Get(p.Row, "Needs") is var needs && needs.Length > 0 && needs != "****" ? needs : t.Get(p.Row, "UseFeats");
        return cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => int.TryParse(x, out int feat) && CreatureRules.HasFeat(w, c, feat, ignoreUses: true));
    }

    static bool Granted(Creature c, string profile) => profile.Equals(c.Locals.Strings.GetValueOrDefault(GrantLocal), StringComparison.OrdinalIgnoreCase);

    static List<ShiftProfile> Mine(World w, Creature c)
    {
        var list = new List<ShiftProfile>();
        var t = w.Resources.TwoDA(ForkShift.Table);
        for (int r = 0; r < t.RowCount; r++)
            if (ForkShift.Profile(w, t.Get(r, "Label")) is { } p && (Owns(w, c, p) || Granted(c, p.Label))) list.Add(p);
        return list;
    }

    public static string[] Quick(Creature c, string profile)
    {
        var slots = Enumerable.Repeat("", Slots).ToArray();
        var saved = (c.Locals.Strings.GetValueOrDefault(QuickLocal + profile) ?? "").Split(';');
        for (int i = 0; i < Slots && i < saved.Length; i++) slots[i] = saved[i];
        return slots;
    }

    public static void SetQuick(Creature c, string profile, int slot, string form)
    {
        if (slot is < 0 or >= Slots || form.Contains(';')) return;
        var slots = Quick(c, profile);
        slots[slot] = form.ToLowerInvariant();
        c.Locals.Strings[QuickLocal + profile] = string.Join(';', slots);
        c.Locals.Touch(QuickLocal + profile);
    }

    static int Cost(string action) => action switch
    {
        "move" => TurnEconomy.Move,
        "swift" => TurnEconomy.Swift,
        "free" => TurnEconomy.Free,
        _ => TurnEconomy.Standard,
    };

    /// <summary>The player's change into a form of a profile: its action, then the change. Null when done, else why not.</summary>
    public static string? Do(World w, Creature c, string profile, string form, bool keepGear)
    {
        if (ForkShift.Profile(w, profile) is not { } p) return "没有这种变身。";
        bool granted = Granted(c, p.Label);
        if (!granted && !Owns(w, c, p)) return "你没有这种变身能力。";
        if (!ForkShiftForms.Forms(w, c, p.Label).Any(f => f.ResRef.Equals(form, StringComparison.OrdinalIgnoreCase))) return "你不认识这个形态。";
        if (ForkShiftForms.Why(w, c, form, p.Label) is { } why) return why;
        if (!granted && ForkShiftForms.Uses(w, c, p).Left == 0) return "今天的变身次数用完了。";
        // A spell has paid its own action already.
        if (!granted && !TurnEconomy.Spend(w, c, Cost(ForkShiftForms.Action(w, c, p)))) return "这一轮没有可用的动作了。";
        string? refused = ForkShiftForms.Take(w, c, form, p.Label, keepGear);
        if (refused == null && granted) { c.Locals.Strings.Remove(GrantLocal); c.Locals.Ints.Remove(GrantLevelLocal); }
        return refused;
    }

    public static string? Back(World w, Creature c)
    {
        if (ForkShift.State(c) is not { } state) return "你现在是原形。";
        var p = ForkShift.Profile(w, state.Profile);
        if (p != null && !TurnEconomy.Spend(w, c, Cost(ForkShiftForms.Action(w, c, p)))) return "这一轮没有可用的动作了。";
        return ForkShift.Back(w, c) ? null : "现在无法变回。";
    }

    static void Tell(World w, Creature c, string? why)
    {
        if (why != null) w.Output?.SendMessage(c, why);
    }

    [ClientRequest("shift-list")]
    static void List(Request r)
    {
        if (ForkShift.On(r.World)) Send(r.World, r.Player, r.Str("profile"));
    }

    [ClientRequest("shift-do")]
    static void DoRequest(Request r)
    {
        if (!ForkShift.On(r.World) || r.Player.IsDead) return;
        Tell(r.World, r.Player, Do(r.World, r.Player, r.Str("profile"), r.Str("form"), r.Str("gear") == "keep"));
        Send(r.World, r.Player, r.Str("profile"));
    }

    [ClientRequest("shift-back")]
    static void BackRequest(Request r)
    {
        if (!ForkShift.On(r.World) || r.Player.IsDead) return;
        Tell(r.World, r.Player, Back(r.World, r.Player));
        Send(r.World, r.Player, "");
    }

    [ClientRequest("shift-learn")]
    static void Learn(Request r)
    {
        if (!ForkShift.On(r.World) || r.Obj<Creature>("target") is not { } target || target.Area != r.Player.Area) return;
        Tell(r.World, r.Player, ForkShiftForms.Learn(r.World, r.Player, target, r.Str("profile")) ?? "记下了这个形态。");
        Send(r.World, r.Player, r.Str("profile"));
    }

    [ClientRequest("shift-forget")]
    static void Forget(Request r)
    {
        if (!ForkShift.On(r.World)) return;
        ForkShiftForms.Forget(r.World, r.Player, r.Str("profile"), r.Str("form"));
        Send(r.World, r.Player, r.Str("profile"));
    }

    [ClientRequest("shift-quick")]
    static void QuickRequest(Request r)
    {
        if (!ForkShift.On(r.World) || ForkShift.Profile(r.World, r.Str("profile")) is not { } p) return;
        SetQuick(r.Player, p.Label, r.Int("slot", -1), r.Str("form"));
        Send(r.World, r.Player, p.Label);
    }

    public static void Send(World w, Creature c, string profile) => w.Output?.Notify(Notice, c, State(w, c, profile), c);

    public static object State(World w, Creature c, string asked)
    {
        var mine = Mine(w, c);
        var shown = mine.FirstOrDefault(p => p.Label.Equals(asked, StringComparison.OrdinalIgnoreCase)) ?? mine.FirstOrDefault();
        var table = w.Resources.TwoDA(ForkShift.Table);
        string Name(ShiftProfile p) => Text(w, table.Get(p.Row, "Name"), p.Label);
        object? current = null;
        if (ForkShift.State(c) is { } state)
        {
            var effect = c.Effects.FirstOrDefault(e => e.UniqueId == c.PolymorphForm!.EffectId);
            bool timed = effect != null && effect.ExpiresAt > w.RuleTime && effect.ExpiresAt < double.MaxValue;
            current = new
            {
                form = state.Form,
                name = ForkShift.Blueprint(w, state.Form) is { } utc ? CreatureName(w, utc, state.Form) : state.Form,
                profile = state.Profile,
                seconds = timed ? (int)(effect!.ExpiresAt - w.RuleTime) : 0,
            };
        }
        return new
        {
            profiles = mine.Select(p =>
            {
                var (left, most) = ForkShiftForms.Uses(w, c, p);
                return new
                {
                    id = p.Label, name = Name(p), usesLeft = left, usesMax = most, action = ForkShiftForms.Action(w, c, p),
                    canLearn = table.GetInt(p.Row, "Learn", p.Label is "changeshape" or "alterself" or "disguise" ? 1 : 0) != 0,
                    gearChoice = p.Gear == "choose",
                };
            }).ToArray(),
            profile = shown?.Label ?? "",
            current,
            forms = shown == null ? Array.Empty<object>() : ForkShiftForms.Forms(w, c, shown.Label).Select(f => Form(w, c, shown, f)).Where(x => x != null).ToArray()!,
            quick = shown == null ? Array.Empty<string>() : Quick(c, shown.Label),
        };
    }

    static string Text(World w, string cell, string otherwise) =>
        cell.Length == 0 || cell == "****" ? otherwise
        : int.TryParse(cell, out int strref) ? Progression.ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref))) : cell.Replace('_', ' ');

    static string CreatureName(World w, GffStruct utc, string fallback)
    {
        string name = (utc.GetLocString("FirstName").Resolve(w.Resources.Talk) + " " + utc.GetLocString("LastName").Resolve(w.Resources.Talk)).Trim();
        return name.Length > 0 ? name : fallback;
    }

    static object? Form(World w, Creature c, ShiftProfile p, ShiftForm f)
    {
        if (ForkShift.Blueprint(w, f.ResRef) is not { } utc) return null;
        int appearance = (int)utc.GetInt("Appearance_Type"), race = (int)utc.GetInt("Race"), size = CreatureRules.AppearanceSize(w, appearance);
        var races = w.Resources.TwoDA("racialtypes");
        string portrait = w.Resources.TwoDA("portraits").Get((int)utc.GetInt("PortraitId"), "BaseResRef");
        var attacks = new List<string>();
        if (p.Natural)
            foreach (var entry in utc.GetList("Equip_ItemList"))
                if ((int)entry.StructType is EquipSlot.CreatureLeft or EquipSlot.CreatureRight or EquipSlot.CreatureBite
                    && w.Resources.ReadGff(entry.GetString("EquippedRes").ToLowerInvariant(), ResType.Uti) is { } uti)
                    attacks.Add(uti.GetLocString("LocalizedName").Resolve(w.Resources.Talk));
        var specials = new List<string>();
        if (p.ExAttacks)
            foreach (var v in utc.GetList("VarTable"))
                if (AttackNames.FirstOrDefault(x => x.Local == v.GetString("Name")).Name is { } attack) specials.Add(attack);
        if (p.SuSp || p.ExAttacks)
        {
            var spells = w.Resources.TwoDA("spells");
            foreach (var spell in utc.GetList("SpecAbilityList").Select(e => (int)e.GetInt("Spell", -1)).Where(s => s >= 0).Distinct())
                if (p.SuSp) specials.Add(Text(w, spells.Get(spell, "Name"), spells.Get(spell, "Label")));
        }
        string? why = ForkShiftForms.Why(w, c, f.ResRef, p.Label);
        return new
        {
            form = f.ResRef, name = f.Name.Length > 0 ? f.Name : CreatureName(w, utc, f.ResRef),
            portrait = portrait.Length > 0 ? "po_" + portrait : utc.GetString("Portrait"),
            type = Text(w, races.Get(race, "Name"), races.Get(race, "Label")),
            size = size >= 0 && size < SizeNames.Length ? SizeNames[size] : "",
            hd = utc.GetList("ClassList").Sum(k => (int)k.GetInt("ClassLevel")),
            str = (int)utc.GetInt("Str"), dex = (int)utc.GetInt("Dex"), con = (int)utc.GetInt("Con"), natAC = (int)utc.GetInt("NaturalAC"),
            attacks = string.Join("、", attacks.Where(x => x.Length > 0)), specials = specials.Distinct().ToArray(),
            ok = why == null, why = why ?? "", learned = f.Learned,
        };
    }
}
