using OpenWinter.Game.Conversations;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// PRC8's dynamic conversations of the invocation, utterance and mystery systems (picking a crafted tool's target, Say My Name,
/// Conjunctive Gate, Shadow Evocation, the Shadowsmith's craft, scrying, a path's bonus feat, Silver Tongue, Imbue Item...):
/// the client shows them as the system's own rite panel in place of a conversation with oneself. PRC8's script still asks and
/// does everything (dyncov_base, the script named in DynConv_Script); only the way it is shown changes. The book sends
/// "dialog-style" {kind, title} before such a step, and {kind: ""} once a conversation of another kind is shown.
/// </summary>
public static class PrcRites
{
    public const string ScriptLocal = "DynConv_Script", Base = "dyncov_base";

    /// <summary>The scripts shown as a rite and their titles (cn.tsv keys).</summary>
    public static readonly Dictionary<string, string> Titles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["true_ct_target"] = "Crafted Tool: the target",
        ["true_saynam_conv"] = "Say My Name and I Am There",
        ["true_gate_conv"] = "Conjunctive Gate",
        ["true_tru_silver"] = "Amulet of the Silver Tongue",
        ["true_utterconv"] = "Learn utterances",
        ["shd_myst_evoconv"] = "Shadow Evocation",
        ["shd_smith_craft"] = "Shadow Craft",
        ["shd_pathconv"] = "Path complete: a bonus feat",
        ["shd_mystconv"] = "Learn mysteries",
        ["inv_invokeconv"] = "Learn invocations",
        ["inv_imbueitemcon"] = "Imbue Item",
        ["inv_et_spellblst"] = "Spell blast: set the quick slots",
        ["inv_et_grblst"] = "Reaching blast: set the quick slots",
        ["prc_switchesc"] = "Adventurer's handbook",
        ["prc_scry_conv"] = "Scrying",
        ["prc_chngshp_conv"] = "Change shape",
        // The PRC conversations a class leans on every day (C, 12-04 inventory, priority 1): the binder's pacts, incarnum's
        // shaping, binding and essentia, the martial adepts' recovery, the PnP shifter, teleportation, ending one's own spells.
        ["bnd_bindingcnv"] = "Bind a vestige",
        ["bnd_expelcnv"] = "Expel a vestige",
        ["bnd_exploitcnv"] = "Exploit Vestige",
        ["bnd_anim_metacnv"] = "Vestige metamagic",
        ["moi_meldshapecnv"] = "Shape soulmelds",
        ["moi_bindingcnv"] = "Bind soulmelds to chakras",
        ["moi_essentiacnv"] = "Invest essentia",
        ["moi_iblade_bind"] = "Bind the incarnum blade",
        ["moi_inc_rpdcnv"] = "Rapid Meldshaping",
        ["moi_midnightcnv"] = "Invest essentia in a power",
        ["moi_ttmbindcnv"] = "Rebind the totem soulmeld",
        ["tob_ft_rcrcnv"] = "Adaptive Style",
        ["tob_swd_rcrcnv"] = "Recover a maneuver",
        ["tob_ft_renewcnv"] = "Psychic Renewal",
        ["tob_ft_sdnrcrcnv"] = "Sudden Recovery",
        ["prc_shift_convo"] = "Shifting",
        ["prc_teleprt_conv"] = "Teleport: choose the place",
        ["prc_telep_optdlg"] = "Teleport options",
        ["prc_remo_spl_cv"] = "End your own spells",
        // One-time choices of a class, race or template (C-PRC對話盤點 priority 2).
        ["prc_domain_war"] = "War domain: favoured weapon",
        ["prc_domain_metal"] = "Metal domain: favoured weapon",
        ["prc_favsoulweap"] = "Favoured Soul: weapon of the deity",
        ["prc_sanc_raziel"] = "Fist of Raziel: sanctified weapon",
        ["tob_aptitudeconv"] = "Weapon Aptitude",
        ["ft_hidntalent_ft"] = "Hidden Talent",
        ["ft_vowpoverty_ab"] = "Vow of Poverty: ability",
        ["ft_vowpoverty_ft"] = "Vow of Poverty: exalted feat",
        ["prc_forsake_abil"] = "Forsaker: ability",
        ["race_lifepthconv"] = "Life Path",
        ["race_shfttrt_con"] = "Shifter trait",
        ["race_spiritfkcon"] = "Spirit Folk heritage",
        ["prc_fact_splconv"] = "Arcane Dilettante",
        ["prc_fact_sklconv"] = "Cunning Knowledge",
        ["prc_fact_cunconv"] = "Cunning Brilliance",
        ["tmp_c_halfvamp"] = "Half-Vampire",
        // One spell's or ability's single choice (C-PRC對話盤點 priority 3, the user 12-07 「通用選一項卡」): an ability score,
        // a weapon type, a spell, a companion to raise, a sub-option to cast. Limited Wish branches to its two pickers.
        ["cv_limited_wish"] = "Limited Wish",
        ["sp_lw_spellpick"] = "Limited Wish: choose a spell",
        ["sp_lw_invpick"] = "Limited Wish: choose an invocation",
        ["power_leech"] = "Power Leech",
        ["psi_animalaffin"] = "Animal Affinity",
        ["psi_psychofeed"] = "Psychofeedback",
        ["psi_callweapon"] = "Call Weaponry",
        ["prc_nbl_favorcnv"] = "Noble's Favour: call a weapon",
        ["sp_cnv_trures"] = "True Resurrection",
        ["ep_cnv_risres"] = "Risen Reunited",
        ["sp_cnv_bldmartyr"] = "Blood of the Martyr",
        ["codi_s2_ancdaic"] = "Ancestral Daisho",
        ["prc_ur_siphoncnv"] = "Siphon Spell Power",
        ["prc_um_eskcon"] = "Expanded Spell Knowledge",
        ["tob_jpm_spellcon"] = "Jade Phoenix Mage: choose a spell",
        ["prc_ef_spell"] = "Enlightened Fist: choose a spell",
        ["prc_metabrth_cnv"] = "Metabreath",
        ["inf_armor_enh"] = "Armor Enhancement",
        ["inf_weapon_aug"] = "Weapon Augmentation",
        ["prc_domain_conv"] = "Choose the option to cast",
        // The rest of PRC8's dynamic conversations (the user 12-07 「繼續做下一批」): the spellbook and learning fallbacks the
        // native windows mostly replace, the familiar and school picks, augmentation, crafting, the cohort, runescars, the
        // template wand and two places (the crater's cleft, the maze). moi_rebindcnv and sarc_stone have no script in PRC8.
        ["prc_s_spellb"] = "Prepare spells",
        ["prc_s_spellgain"] = "Unlearn a spell",
        ["prc_pnp_fam_conv"] = "Choose a familiar",
        ["prc_pnp_school"] = "Specialist school",
        ["psi_powconv"] = "Learn powers",
        ["psi_augment_conv"] = "Augmentation",
        ["tob_moveconv"] = "Learn maneuvers",
        ["tob_etbl_conv"] = "Eternal Blade: choose a maneuver",
        ["prc_craft"] = "Crafting",
        ["forge_conv"] = "Forge",
        ["rune_convb"] = "Runescars",
        ["prc_cohort_convo"] = "Your cohort",
        ["wnd_tmpl_conv"] = "Wand of templates",
        ["bdd_cave_conv"] = "The crater's cleft",
        ["prc_maze_convo"] = "The maze",
    };

    /// <summary>The system of a one-time choice whose prefix does not tell it.</summary>
    static readonly Dictionary<string, string> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["prc_domain_war"] = "divine", ["prc_domain_metal"] = "divine", ["prc_favsoulweap"] = "divine", ["prc_sanc_raziel"] = "divine",
        ["tob_aptitudeconv"] = "maneuver", ["ft_hidntalent_ft"] = "psionic",
        ["ft_vowpoverty_ab"] = "exalted", ["ft_vowpoverty_ft"] = "exalted", ["prc_forsake_abil"] = "forsaker",
        ["race_lifepthconv"] = "heritage", ["race_shfttrt_con"] = "heritage", ["race_spiritfkcon"] = "heritage",
        ["prc_fact_splconv"] = "factotum", ["prc_fact_sklconv"] = "factotum", ["prc_fact_cunconv"] = "factotum",
        ["tmp_c_halfvamp"] = "vampire",
        ["prc_switchesc"] = "options",
        ["cv_limited_wish"] = "arcane", ["sp_lw_spellpick"] = "arcane", ["sp_lw_invpick"] = "arcane", ["prc_um_eskcon"] = "arcane",
        ["prc_ef_spell"] = "arcane", ["inf_armor_enh"] = "arcane", ["inf_weapon_aug"] = "arcane",
        ["power_leech"] = "psionic", ["psi_animalaffin"] = "psionic", ["psi_psychofeed"] = "psionic", ["psi_callweapon"] = "psionic",
        ["sp_cnv_trures"] = "divine", ["ep_cnv_risres"] = "divine", ["sp_cnv_bldmartyr"] = "divine", ["prc_ur_siphoncnv"] = "divine",
        ["prc_domain_conv"] = "divine",
        ["prc_nbl_favorcnv"] = "choice", ["codi_s2_ancdaic"] = "choice", ["prc_metabrth_cnv"] = "choice",
        ["prc_s_spellb"] = "spellbook", ["prc_s_spellgain"] = "spellbook", ["prc_pnp_fam_conv"] = "arcane", ["prc_pnp_school"] = "arcane",
        ["psi_powconv"] = "psionic", ["psi_augment_conv"] = "psionic", ["prc_craft"] = "craft", ["forge_conv"] = "craft",
        ["rune_convb"] = "choice", ["prc_cohort_convo"] = "choice", ["wnd_tmpl_conv"] = "choice", ["bdd_cave_conv"] = "choice",
        ["prc_maze_convo"] = "choice",
    };

    static readonly Dictionary<uint, string> Shown = new();

    /// <summary>The style of the step about to be shown to <paramref name="pc"/>: a rite's, or plain (null when unchanged).</summary>
    public static object? Style(World w, Creature pc, ConversationSession? session, bool ended)
    {
        string kind = "", title = "";
        if (!ended && session != null && string.Equals(session.ResRef, Base, StringComparison.OrdinalIgnoreCase)
            && pc.Locals.Strings.GetValueOrDefault(ScriptLocal) is { Length: > 0 } script && Titles.TryGetValue(script, out var t))
        {
            kind = KindOf(w, pc, script);
            title = t;
        }
        string key = kind + "|" + title;
        lock (Shown)
        {
            if (Shown.GetValueOrDefault(pc.Id, "|") == key) return null;
            if (key == "|") Shown.Remove(pc.Id); else Shown[pc.Id] = key;
        }
        return new { kind, title };
    }

    /// <summary>
    /// A rite's choices, all at once: PRC8 shows ten a page with Next and Previous (dyncov_base's reply slots run
    /// dynconv_rep0_a..rep9_a, which hand GetChoice ChoiceValues[slot + ChoiceOffset]). In a rite every choice in the
    /// PC's ChoiceTokens array is offered as reply <see cref="AllChoices"/> + its place, Next and Previous are dropped, and
    /// the slots' other replies (exit, wait) follow. Null when the step is not a rite's or offers no choice slot.
    /// </summary>
    public static IReadOnlyList<(int Index, string Text)>? Unpaged(ConversationService convo, Creature pc, DialogView view)
    {
        if (view.Ended || convo.SessionOf(pc) is not { } s || !IsRite(pc, s)) return null;
        int size = pc.Locals.Ints.GetValueOrDefault(Tokens) - 1;
        if (size <= 0) return null;
        var kept = new List<(int, string)>();
        bool slot = false;
        foreach (var (index, text) in view.Replies)
        {
            var script = index >= 0 && index < s.Offered.Count ? s.Dialog.Replies[s.Offered[index]].Script : "";
            if (SlotOf(script) >= 0) slot = true;
            else if (!script.Equals("dynconv_next_a", StringComparison.OrdinalIgnoreCase) && !script.Equals("dynconv_prev_a", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(text))   // a reply PRC8 leaves blank (an unset token) is not shown
                kept.Add((index, text));
        }
        if (!slot) return null;
        var all = new List<(int, string)>();
        for (int i = 0; i < size; i++)
            if (pc.Locals.Strings.GetValueOrDefault(Tokens + "_" + i) is { Length: > 0 } t && convo.Tokens(t, pc, s.Owner) is { } shown && !string.IsNullOrWhiteSpace(shown))
                all.Add((AllChoices + i, shown));
        all.AddRange(kept);
        return all;
    }

    /// <summary>
    /// What a rite's step offers beyond the text, for a panel of its own: the conversation's stage and each choice's value
    /// (ChoiceValues, by reply index <see cref="AllChoices"/> + place). The Shadowsmith's craft offers base items (its
    /// weapons by baseitems row, its armours 1001-1004). Null when the step is not a rite's.
    /// </summary>
    public static object? Choices(ConversationService convo, Creature pc, DialogView view)
    {
        if (view.Ended || convo.SessionOf(pc) is not { } s || !IsRite(pc, s)) return null;
        int size = pc.Locals.Ints.GetValueOrDefault(Tokens) - 1;
        var values = new Dictionary<string, int>();
        for (int i = 0; i < size; i++)
            if (int.TryParse(pc.Locals.Strings.GetValueOrDefault("ChoiceValues_" + i), out var v)) values[(AllChoices + i).ToString()] = v;
        return new { script = pc.Locals.Strings.GetValueOrDefault(ScriptLocal, ""), stage = pc.Locals.Ints.GetValueOrDefault("DynConv_Stage"), values };
    }

    /// <summary>Starts PRC8's dynamic conversation <paramref name="script"/> with the player as StartDynamicConversation does (dev command).</summary>
    public static bool Start(ConversationService convo, Creature pc, string script)
    {
        // A rite open now may not be left (PRC8 would queue it to start again): let it go first.
        if (convo.IsInConversation(pc)) { pc.Locals.Ints["DynConv_AllowAbort"] = 1; convo.Stop(pc); }
        foreach (var k in new[] { Tokens, "ChoiceValues", Offset, "DynConv_Stage", "DynConv_RestartMarker" }) pc.Locals.Ints.Remove(k);
        pc.Locals.Ints["DynConv_AllowExit"] = 1;
        pc.Locals.Ints["DynConv_AllowAbort"] = 0;
        pc.Locals.Strings[ScriptLocal] = script;
        return convo.Start(pc, pc, Base, true);
    }

    /// <summary>Request 679: closes PRC8's handbook conversation when that is what the player has open.</summary>
    internal static void CloseHandbook(Conversations.ConversationService convo, Creature pc)
    {
        if (convo.SessionOf(pc) is not { } s || !IsRite(pc, s) || pc.Locals.Strings.GetValueOrDefault(ScriptLocal) != "prc_switchesc") return;
        pc.Locals.Ints["DynConv_AllowAbort"] = 1;
        convo.Stop(pc);
    }

    /// <summary>The client's PRC options button (the handbook, DialogPanel.Options): PRC8's options conversation, as its feat opens it.</summary>
    [Requests.ClientRequest("prc-options")]
    static void OptionsRequest(Requests.Request r) => OpenHandbook(r);

    /// <summary>Request 484: the same request under its new name, the adventurer's handbook (the old name stays for clients that still send it).</summary>
    [Requests.ClientRequest("handbook")]
    static void HandbookRequest(Requests.Request r) => OpenHandbook(r);

    static void OpenHandbook(Requests.Request r)
    {
        // The handbook sides its cards by the rules this game plays (request 414): send them along.
        r.World.Systems.OfType<ForkRulesInfo>().FirstOrDefault()?.Send(r.Player, true);
        if (r.Player is { HasPlayer: true } pc && w(r) is { } convo) Start(convo, pc, "prc_switchesc");
        static Conversations.ConversationService? w(Requests.Request r) => r.World.Systems.OfType<Conversations.ConversationService>().FirstOrDefault();
    }

    /// <summary>Replies at or past this are a rite's choices by their place in ChoiceTokens (<see cref="Unpaged"/>).</summary>
    public const int AllChoices = 10000;
    const string Tokens = "ChoiceTokens", Offset = "ChoiceOffset";

    /// <summary>
    /// The player picked a rite's choice <paramref name="choice"/> (<see cref="Unpaged"/>): answered with an offered slot,
    /// its ChoiceOffset set so that PRC8's GetChoice reads this choice. False when it is not such a choice.
    /// </summary>
    public static bool Pick(ConversationService convo, Creature pc, int choice)
    {
        if (choice < AllChoices) return false;
        if (convo.SessionOf(pc) is not { } s || !IsRite(pc, s)) return true;   // stale: nothing to answer
        int place = choice - AllChoices;
        if (place >= pc.Locals.Ints.GetValueOrDefault(Tokens) - 1) return true;
        for (int i = 0; i < s.Offered.Count; i++)
            if (SlotOf(s.Dialog.Replies[s.Offered[i]].Script) is var k and >= 0)
            {
                pc.Locals.Ints[Offset] = place - k;
                convo.Choose(pc, i);
                return true;
            }
        return true;
    }

    static bool IsRite(Creature pc, ConversationSession s) =>
        string.Equals(s.ResRef, Base, StringComparison.OrdinalIgnoreCase)
        && pc.Locals.Strings.GetValueOrDefault(ScriptLocal) is { Length: > 0 } script && Titles.ContainsKey(script);

    /// <summary>The choice slot a dyncov_base reply's action names (dynconv_rep3_a: 3), or -1.</summary>
    static int SlotOf(string script) =>
        script.Length == 14 && script.StartsWith("dynconv_rep", StringComparison.OrdinalIgnoreCase)
        && script.EndsWith("_a", StringComparison.OrdinalIgnoreCase) && char.IsDigit(script[11]) ? script[11] - '0' : -1;

    /// <summary>The system a script belongs to (its prefix; a shared one, scrying or change shape, the character's).</summary>
    public static string KindOf(World w, Creature pc, string script)
    {
        if (Kinds.TryGetValue(script, out var known)) return known;
        if (script.StartsWith("true_", StringComparison.OrdinalIgnoreCase)) return "utterance";
        if (script.StartsWith("shd_", StringComparison.OrdinalIgnoreCase)) return "mystery";
        if (script.StartsWith("inv_", StringComparison.OrdinalIgnoreCase)) return "invocation";
        if (script.StartsWith("bnd_", StringComparison.OrdinalIgnoreCase)) return "binder";
        if (script.StartsWith("moi_", StringComparison.OrdinalIgnoreCase)) return "incarnum";
        if (script.StartsWith("tob_", StringComparison.OrdinalIgnoreCase)) return "maneuver";
        if (script.StartsWith("prc_tele", StringComparison.OrdinalIgnoreCase)) return "teleport";
        if (script.Equals("prc_shift_convo", StringComparison.OrdinalIgnoreCase)) return "shift";
        if (script.Equals("prc_remo_spl_cv", StringComparison.OrdinalIgnoreCase)) return "rite";
        foreach (var cc in pc.Classes)
            if (PrcKnownLearning.SystemOf(cc.Class) is { } s) return PrcKnownLearning.Kind(s);
        return "rite";
    }
}
