using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Conversations;

/// <summary>One player's active conversation (or, with <see cref="NoPlayer"/>, a conversation no player takes part in).</summary>
public sealed class ConversationSession
{
    /// <summary>The player of the conversation; null when nobody takes part (a placeable's or door's own talk).</summary>
    public Creature? Pc;
    /// <summary>The key in the service's sessions: the player, else the talker creature, else the owner.</summary>
    public uint Key => Pc?.Id ?? Owner.Id;
    public required GameObject Owner;
    public required Dialog Dialog;
    public required string ResRef;
    public int Entry = -1;
    /// <summary>Reply indexes offered for the current entry, in display order.</summary>
    public readonly List<int> Offered = new();
    public bool Paused;
    public bool Private;
    /// <summary>A reply's action script is running (OpenStore there leaves the conversation open).</summary>
    public bool InReply;
    /// <summary>A line's action script is running; <see cref="CloseWhenShown"/> asks for the window to close once it is shown.</summary>
    public bool InEntryAction, CloseWhenShown;
    /// <summary>A one-liner's action script is running: GetPCSpeaker has no one (store_oneliner).</summary>
    public bool NoSpeaker;
    /// <summary>Participants playing a looping animation a line asked for (see <see cref="ConversationService"/>).</summary>
    public readonly HashSet<uint> Looping = new();
    /// <summary>Node texts a script replaced in this conversation (NWNX_Dialog_SetCurrentNodeText), by (node type, id).</summary>
    public readonly Dictionary<(int Type, int Id), string> TextOverrides = new();
    /// <summary>The node whose scripts are running, for NWNX_Dialog: its type (0 start, 1 entry, 2 reply), id and
    /// position in its parent's list of links.</summary>
    public (int Type, int Id, int Index) Node = (-1, -1, 0);
    /// <summary>
    /// A conversation no player takes part in (parity suite convoself, visual scenes convoself and convosign): what
    /// ActionStartConversation(OBJECT_SELF) opens once a creature's own OnConversation calls BeginConversation with
    /// no player partner, a conversation between two creatures, or a placeable's or door's own conversation asked
    /// for by its OnUsed. <see cref="Pc"/> is the talker (the one whose script began it; null from a placeable) and
    /// <see cref="Owner"/> the dialog's owner. Lines are spoken to the players around their speaker (speech bubble
    /// and chat line, no dialog window), and the conversation moves on by itself after each line's time.
    /// </summary>
    public bool NoPlayer;
    /// <summary>Seconds until a no-player conversation moves on (takes the shown line's first answer, or shows
    /// <see cref="AutoEntry"/> after an answer's own line); 0 = none pending.</summary>
    public float AutoAdvance;
    /// <summary>For a no-player conversation: the entry to show once the answer's line time is over; -1 = the
    /// pending timer belongs to the shown entry's answer.</summary>
    public int AutoEntry = -1;
}

/// <summary>What a player sees for one conversation step.</summary>
public sealed record DialogView(uint Owner, uint Speaker, string SpeakerName, string Text, IReadOnlyList<(int Index, string Text)> Replies, bool Ended, string Sound);

/// <summary>
/// Runs DLG conversations: conditions, actions, tokens, replies and end scripts.
/// As in the original (measured with parity/visual/scenes/talk and talkanim):
/// <list type="bullet">
/// <item>When a conversation begins, the player and a creature owning it turn to face each other at once, whoever
/// started it, even a creature sitting or not commandable; a placeable or door owner doesn't turn, the player still
/// faces it. Scripts go on reading the old facing (GetFacing) until the conversation ends, when the turn is
/// committed: <see cref="ShownFacing"/> is what players see meanwhile. The stationary owner keeps following the
/// player's position; a participant moving or being turned by a script drops their own override.</item>
/// <item>A line's Animation field plays on its speaker (an NPC line) or the player (a reply), mapped by
/// <see cref="Animations.ConversationLine"/>; the default (0) plays nothing. A looping one (the talk animations,
/// listen, meditate...) holds while later lines are shown, until a later line of that speaker with no looping
/// animation, or the end of the conversation; AnimLoop made no difference.</item>
/// </list>
/// How conversations stop (measured with parity/visual/scenes/convoend, convoend2-4 and loginconvo):
/// <list type="bullet">
/// <item>A line is the <em>last line</em> when it offers no answers, or exactly one answer that leads nowhere. A stop
/// at a last line counts as finishing it (the end script); anywhere else it is an abort.</item>
/// <item>The player and talker 10 m apart (either moving), the talker leaving the area, or a new conversation
/// started over this one stop it. A talker destroyed mid-conversation runs neither script. ClearAllActions and
/// damage don't stop it.</item>
/// <item>The player closing the window (Esc): at a line with one answer that leads nowhere, that answer is chosen
/// (posted to chat, its action runs); at a line with no answers it finishes; elsewhere it aborts.</item>
/// <item>OpenStore while a line is shown closes the window as Esc does. From a line's own action script it closes
/// once the line is reached (posted to chat, no window), by the last-line rule with no answer chosen; the original
/// varies between runs when that is the first line. From a reply's action script the conversation goes on beside
/// the store.</item>
/// <item>A conversation whose first line has no answers is a one-liner: spoken over the talker, no window, its
/// action script runs with no PC speaker, then the end script.</item>
/// <item>Every line shown and every answer chosen is posted to the player's chat window.</item>
/// <item>Either side starting an attack or casting a spell stops it (end at a last line, abort elsewhere). Being
/// attacked, walking, animations, waits and ClearAllActions don't (convobusy2, convobusy3).</item>
/// </list>
/// A request to talk (a click, ActionStartConversation) is refused while the creature asked is in combat or dead; see
/// <see cref="Refuses"/>. BeginConversation is never refused (convobusy, convobusy3).
/// </summary>
public sealed class ConversationService : IWorldSystem
{
    readonly World _world;
    readonly Dictionary<uint, ConversationSession> _byPc = new();
    /// <summary>Conversations whose end or abort script is running: IsInConversation still reports both sides (convobusy, convoend).</summary>
    readonly List<ConversationSession> _ending = new();
    /// <summary>Participants turned toward each other: object id → (the facing shown, the facing and position at the turn).</summary>
    readonly Dictionary<uint, (float Shown, float Facing, System.Numerics.Vector3 Position)> _turned = new();
    /// <summary>How long a looping conversation animation is asked to hold: until it is stopped.</summary>
    const float Hold = 1e6f;
    readonly Dictionary<string, Dialog?> _dialogs = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>SetCustomToken values (CUSTOMnnn).</summary>
    public readonly Dictionary<int, string> CustomTokens = new();
    /// <summary>Tokens set for one player (NWNX_Player_SetCustomToken), until SetCustomToken sets that token for everyone.</summary>
    public readonly Dictionary<(uint Pc, int Token), string> PlayerTokens = new();

    /// <summary>SetCustomToken: the value every player sees from now on, replacing any player's own.</summary>
    public void SetCustomToken(int token, string value)
    {
        CustomTokens[token] = value;
        if (PlayerTokens.Count > 0)
            foreach (var key in PlayerTokens.Keys.Where(k => k.Token == token).ToList()) PlayerTokens.Remove(key);
    }

    /// <summary>The text of a node as this conversation shows it.</summary>
    string NodeText(ConversationSession s, int type, int id, DialogNode n) =>
        s.TextOverrides.Count > 0 && s.TextOverrides.TryGetValue((type == 0 ? 1 : type, id), out var text) ? text : n.Text.Resolve(_world.Resources.Talk);

    /// <summary>NWNX_Dialog_SetCurrentNodeText from a script of <paramref name="s"/>: replaces the current node's text.</summary>
    public static void SetNodeText(ConversationSession s, string text)
    {
        if (s.Node.Id >= 0) s.TextOverrides[(s.Node.Type == 0 ? 1 : s.Node.Type, s.Node.Id)] = text;
    }

    /// <summary>The current node's text in the conversation of <paramref name="s"/> (for NWNX_Dialog_GetCurrentNodeText).</summary>
    public string CurrentNodeText(ConversationSession s, int language, int gender)
    {
        if (s.Node.Id < 0) return "";
        var list = s.Node.Type == 2 ? s.Dialog.Replies : s.Dialog.Entries;
        if (s.Node.Id >= list.Count) return "";
        if (s.TextOverrides.TryGetValue((s.Node.Type == 0 ? 1 : s.Node.Type, s.Node.Id), out var text)) return text;
        var loc = list[s.Node.Id].Text;
        return loc.Strings.TryGetValue(language * 2 + gender, out var own) && own.Length > 0 ? own : loc.Resolve(_world.Resources.Talk, language);
    }

    /// <summary>NWNX_Dialog_End: aborts the conversation <paramref name="o"/> takes part in (its abort script runs).</summary>
    public void Abort(GameObject o)
    {
        if (SessionWith(o) is { } s) EndSession(s, aborted: true);
    }

    /// <summary>Raised when a player's dialogue window should change (the server sends it).</summary>
    public event Action<Creature, DialogView>? Show;
    /// <summary>A line or chosen answer for the player's chat window: (player, who said it, the text).</summary>
    public event Action<Creature, GameObject, string>? Line;

    /// <summary>How far apart the player and talker may get before the conversation stops (walk_away: 10.00 m).</summary>
    public const float MaxDistance = 10f;

    /// <summary>"The object is busy and can not talk to you right now." and "You are too excited to talk right now."</summary>
    public const uint BusyMessage = 6625, TooExcitedMessage = 63229;

    public ConversationService(World world)
    {
        _world = world;
        // A player's own tokens go with her character.
        world.ObjectRemoved += o =>
        {
            if (PlayerTokens.Count > 0)
                foreach (var key in PlayerTokens.Keys.Where(k => k.Pc == o.Id).ToList()) PlayerTokens.Remove(key);
        };
    }

    public void Step(float dt)
    {
        // A conversation with no player in it moves on by itself once the line has had its time (parity suite
        // convoself, convoself_time; visual scenes convoself and convosign: the original advances at about a tenth
        // of a second per character, or after the line's voice file, taking the first answer even when it has text).
        foreach (var s in _byPc.Values.ToList())
        {
            if (!s.NoPlayer || s.Paused || s.AutoAdvance <= 0f) continue;
            s.AutoAdvance -= dt;
            if (s.AutoAdvance > 0f) continue;
            s.AutoAdvance = 0f;
            AdvanceSelf(s);
        }
        // Stop conversations when the player and talker get too far apart or the talker disappears.
        foreach (var s in _byPc.Values.ToList())
        {
            if (s.Owner.IsDestroyed) EndSession(s, aborted: true, runScript: false);
            else if (s.Pc is { } pc && (pc.IsDestroyed || s.Owner.Area != pc.Area ||
                (s.Owner != pc && System.Numerics.Vector3.Distance(s.Owner.Position, pc.Position) >= MaxDistance)))
                Stop(pc);
        }
        // A participant that moved or was turned by something else since it turned to its partner shows that instead.
        // Being shoved aside while idle (PersonalSpace) isn't moving: the original keeps it facing its partner.
        if (_turned.Count > 0)
            foreach (var (id, t) in _turned.ToList())
                if (_world.Get(id) is not { IsDestroyed: false } o) _turned.Remove(id);
                else if (o.Facing != t.Facing || System.Numerics.Vector3.DistanceSquared(o.Position, t.Position) > 0.01f
                    && !(o is Creature c && PersonalSpace.IsIdle(c)))
                {
                    _turned.Remove(id);
                    _world.MarkChanged(o);
                }
        // A stationary NPC keeps facing its moving partner. The player's movement facing is left alone.
        // With several partners (a merchant) the first keeps it, so the facing doesn't flip every tick.
        HashSet<uint>? followed = null;
        foreach (var s in _byPc.Values)
            if (s.Owner is Creature { IsDead: false } && s.Pc is { } partner && s.Owner != partner && _turned.ContainsKey(s.Owner.Id)
                && (followed ??= new()).Add(s.Owner.Id))
                Turn(s.Owner, partner);
    }

    /// <summary>The facing (radians) players should see for an object turned toward its conversation partner, if any.</summary>
    public float? ShownFacing(GameObject o) => _turned.Count > 0 && _turned.TryGetValue(o.Id, out var t) ? t.Shown : null;

    /// <summary>Turns <paramref name="o"/> toward <paramref name="toward"/> for players; committed when the conversation ends.</summary>
    void Turn(GameObject o, GameObject toward)
    {
        var d = toward.Position - o.Position;
        if (d.X * d.X + d.Y * d.Y < 1e-6f) return;
        float facing = MathF.Atan2(d.Y, d.X) - o.BearingOffset;
        if (_turned.TryGetValue(o.Id, out var previous) && Math.Abs(previous.Shown - facing) < 0.001f) return;
        _turned[o.Id] = (facing, o.Facing, o.Position);
        _world.MarkChanged(o);
    }

    void Commit(GameObject o)
    {
        if (!_turned.Remove(o.Id, out var t)) return;
        o.Facing = t.Shown;
        _world.MarkChanged(o);
    }

    /// <summary>A line's Animation field on whoever says it (see the class notes).</summary>
    void LineAnimation(ConversationSession s, GameObject who, int value)
    {
        var (animation, looping) = Animations.ConversationLine(value);
        if (animation < 0)
        {
            if (s.Looping.Remove(who.Id)) _world.Output?.PlayAnimation(who, 0, 1, 0);
            return;
        }
        _world.Output?.PlayAnimation(who, animation, 1, looping ? Hold : 0);
        if (looping) s.Looping.Add(who.Id);
    }

    /// <summary>
    /// Whether a request to talk from <paramref name="asker"/> to <paramref name="target"/> (a click, or
    /// ActionStartConversation once the asker has reached it) is refused, telling the player why. As in the original
    /// (parity suite convo_busy between creatures, visual scenes convobusy to convobusy4 with a player):
    /// <list type="bullet">
    /// <item>A creature in combat (GetIsInCombat: fighting, or attacked lately) can't be asked. A player asking hears
    /// "The object is busy and can not talk to you right now." (her own private conversation too); a player asked by a
    /// creature hears "You are too excited to talk right now."; between creatures nothing is said. The creature's
    /// OnConversation doesn't run and no dialog opens, whether one was named or not.</item>
    /// <item>A dead creature can't be asked either, and nothing is said.</item>
    /// <item>The asker's own combat doesn't matter, nor the creature casting, walking, already talking, being
    /// uncommandable (the stock OnConversation script decides that) or hostile. Placeables and doors are never busy.</item>
    /// </list>
    /// </summary>
    public bool Refuses(GameObject asker, GameObject target)
    {
        if (target is not Creature t) return false;
        if (Society.SocietyService.IsDead(t)) return true;
        if (!t.InCombat) return false;
        if (asker is Creature { HasPlayer: true } pc) _world.Output?.SendMessage(pc, _world.Resources.TlkString(BusyMessage));
        else if (t.HasPlayer) _world.Output?.SendMessage(t, _world.Resources.TlkString(TooExcitedMessage));
        return true;
    }

    /// <summary>
    /// <paramref name="c"/> starts an attack or casts a spell: the conversations it is part of stop, by the last-line
    /// rule (convobusy2 open_attack_inreach, open_cast and last_attack; convobusy3 open_pc_attacks and open_pc_casts).
    /// </summary>
    public void Fights(Creature c)
    {
        if (_byPc.Count == 0) return;
        foreach (var s in _byPc.Values.Where(s => s.Pc == c || s.Owner == c).ToList())
            EndSession(s, aborted: !AtLastLine(s));
    }

    public bool IsInConversation(GameObject o) =>
        _byPc.ContainsKey(o.Id) || _byPc.Values.Any(s => s.Owner == o) || _ending.Count > 0 && _ending.Any(s => s.Pc == o || s.Owner == o);

    public ConversationSession? SessionOf(Creature pc) => _byPc.GetValueOrDefault(pc.Id);

    /// <summary>The conversation an object is part of: the one it owns (an NPC talking), else the one it is the player of.</summary>
    public ConversationSession? SessionWith(GameObject o) =>
        _byPc.Values.FirstOrDefault(s => s.Owner == o) ?? _byPc.GetValueOrDefault(o.Id);

    Dialog? Load(string resref)
    {
        if (_dialogs.TryGetValue(resref, out var d)) return d;
        var g = _world.Resources.ReadGff(resref, ResType.Dlg);
        d = g == null ? null : Dialog.Load(g);
        _dialogs[resref] = d;
        return d;
    }

    /// <summary>EE object OnDialog can start or decline a requested conversation.</summary>
    public bool RunObjectDialog(GameObject owner, Creature pc, string resref = "")
    {
        if (owner is not (Door or Placeable) || owner.Script("OnDialog").Length == 0) return false;
        // The native callback has an initiating player for BeginConversation's default
        // target, but GetLastSpeaker/GetPCSpeaker do not expose it before a dialog starts.
        _world.RunEvent(owner, "OnDialog", new EventContext().Set("DialogInitiator", pc.Id).Set("DialogResRef", resref));
        return true;
    }

    /// <summary>
    /// Starts a conversation between an owner (NPC, placeable, the PC itself) and a player character. Without an
    /// explicit <paramref name="isPrivate"/> it is private when the owner was made to start private ones
    /// (NWNX_Object_SetConversationPrivate).
    /// </summary>
    public bool Start(GameObject owner, Creature pc, string resref, bool? isPrivate = null)
    {
        if (string.IsNullOrEmpty(resref)) resref = DefaultConversation(owner);
        if (string.IsNullOrEmpty(resref) || !pc.HasPlayer) return false;
        if (Rules.ForkPrcConvs.Take(_world, pc, resref)) return true;   // request 662: the engine's own instead of PRC8's
        var dialog = Load(resref);
        if (dialog == null) return false;
        if (_byPc.ContainsKey(pc.Id)) Stop(pc);
        var s = new ConversationSession
        {
            Pc = pc, Owner = owner, Dialog = dialog, ResRef = resref,
            Private = isPrivate ?? Nwnx.Plugins.ObjectPlugin.ConversationPrivate(_world, owner)
        };
        _byPc[pc.Id] = s;
        int start = FirstPassing(s, dialog.Starts, 0);
        if (start < 0) { _byPc.Remove(pc.Id); return false; }
        // Starting a conversation ends the player's barter (not measured).
        _world.System<Requests.BarterService>().Interrupt(pc);
        if (owner != pc) _world.Events.TalkStarted(pc, owner);   // 接口 489
        void Open()
        {
            if (owner != pc && owner.Area == pc.Area)
            {
                Turn(pc, owner);
                if (owner is Creature { IsDead: false }) Turn(owner, pc);
            }
            // Players see who is talking (Messages ObjectFlags.Talking).
            _world.MarkChanged(pc);
            _world.MarkChanged(owner);
        }
        bool Answer(DialogLink l) => l.Index >= 0 && l.Index < dialog.Replies.Count;
        var first = dialog.Entries[start];
        // The answers' conditions run once for the line shown: a condition may use up what made it pass (the dialog
        // framework of the CCOH patch hak does). Where the first line has nothing of its own to run, asking them for
        // the window also tells whether this is a one-liner. A line with an action or a journal entry has to know
        // beforehand (its action sees no PC speaker then), so there they are asked twice.
        if (first.Script.Length == 0 && first.Quest.Length == 0 && first.Links.Any(Answer))
        {
            ShowEntry(s, start, Open);
            return true;
        }
        if (first.Links.Select((l, i) => (l, i)).All(x => !Answer(x.l) || !Passes(s, x.l, 2, x.i)))
        {
            SpeakFirstLine(s, start);
            return true;
        }
        Open();
        ShowEntry(s, start);
        return true;
    }

    /// <summary>A conversation whose first line has no answers: spoken over the talker, then finished (store_oneliner).</summary>
    void SpeakFirstLine(ConversationSession s, int start)
    {
        var entry = s.Dialog.Entries[start];
        // The action script sees no PC speaker; a store it opens doesn't change how it ends.
        s.NoSpeaker = s.InEntryAction = true;
        s.Node = (0, start, LinkPosition(s.Dialog.Starts, start));
        if (entry.Script.Length > 0) _world.Scripts?.Run(entry.Script, s.Owner.Id, NodeContext(new EventContext(), s, 2));
        s.NoSpeaker = s.InEntryAction = false;
        // Measured (journalpc): a first line without answers, spoken over the talker, doesn't update the journal.
        if (_byPc.GetValueOrDefault(s.Key) != s) return;
        _byPc.Remove(s.Key);
        _world.Speak(s.Owner, Tokens(NodeText(s, 1, start, entry), s.Pc, s.Owner, markup: false), 0);
        if (s.Dialog.EndScript.Length > 0) _world.Scripts?.Run(s.Dialog.EndScript, s.Owner.Id, Context(s));
    }

    /// <summary>A one-liner (SpeakOneLinerConversation): the first valid entry is spoken as a floating line, no window.</summary>
    public void OneLiner(GameObject owner, string resref, Creature? tokenTarget)
    {
        if (string.IsNullOrEmpty(resref)) resref = DefaultConversation(owner);
        var dialog = Load(resref);
        if (dialog == null) return;
        var fake = new ConversationSession { Pc = tokenTarget ?? new Creature(), Owner = owner, Dialog = dialog, ResRef = resref };
        int start = FirstPassing(fake, dialog.Starts, 0);
        if (start < 0) return;
        var entry = dialog.Entries[start];
        fake.Node = (0, start, LinkPosition(dialog.Starts, start));
        RunAction(fake, entry);
        _world.Speak(owner, Tokens(NodeText(fake, 1, start, entry), fake.Pc, owner, markup: false), 0);
    }

    static string DefaultConversation(GameObject owner) => owner switch
    {
        Creature c => c.Conversation,
        Placeable p => p.Template.GetString("Conversation"),
        Door d => d.Template.GetString("Conversation"),
        _ => owner.Script("Conversation"),
    };

    /// <summary>
    /// Begins a conversation with no player in it (measured on the original: parity suite convoself, visual scenes
    /// convoself and convosign). Two shapes:
    /// <list type="bullet">
    /// <item><paramref name="talker"/> called BeginConversation with a non-player partner: the partner — itself
    /// when its own OnConversation was started by ActionStartConversation(OBJECT_SELF) (the stock
    /// <c>2q6k_morag_d</c> cutscene), or the creature that asked it — owns the dialog (its scripts run with that
    /// creature as OBJECT_SELF, the default dialog is its Conversation) and the talker is the other party.</item>
    /// <item>a placeable or door whose OnUsed ran ActionStartConversation(OBJECT_SELF) (<see cref="StartSelf(GameObject,string)"/>):
    /// the object owns its Conversation; the player who used it is not part of the conversation.</item>
    /// </list>
    /// Either way GetPCSpeaker is invalid, no dialog window opens, each line and each taken answer is spoken to the
    /// players around its speaker (bubble + chat), and the conversation moves on by itself after each line's time.
    /// </summary>
    public bool StartSelf(Creature talker, Creature partner, string resref = "")
    {
        if (string.IsNullOrEmpty(resref)) resref = DefaultConversation(partner);
        if (string.IsNullOrEmpty(resref)) return false;
        var dialog = Load(resref);
        if (dialog == null) return false;
        if (_byPc.ContainsKey(talker.Id)) Stop(talker);
        var s = new ConversationSession { Pc = talker, Owner = partner, Dialog = dialog, ResRef = resref, NoPlayer = true };
        _byPc[talker.Id] = s;
        int start = FirstPassing(s, dialog.Starts, 0);
        if (start < 0) { _byPc.Remove(talker.Id); return false; }
        ShowEntry(s, start);
        return true;
    }

    /// <summary>
    /// A placeable's or door's own conversation, asked for by its OnUsed script
    /// (<c>ActionStartConversation(OBJECT_SELF)</c>: stock <c>2q4_gen_sign</c> and <c>2Q6G_Sign_Used</c>): the
    /// object owns its Conversation — entry and condition scripts run with the object as OBJECT_SELF, GetPCSpeaker
    /// and GetLastSpeaker are invalid — and the player who used it does not take part (visual scene convosign).
    /// </summary>
    public bool StartSelf(GameObject owner, string resref = "")
    {
        if (string.IsNullOrEmpty(resref)) resref = DefaultConversation(owner);
        if (string.IsNullOrEmpty(resref)) return false;
        var dialog = Load(resref);
        if (dialog == null) return false;
        // A new conversation over one this object already takes part in (a player's, opened by the click that
        // queued this action): stopped the usual way — finished at a last line, aborted elsewhere.
        foreach (var old in _byPc.Values.Where(x => x.Owner == owner || x.Key == owner.Id).ToList())
            EndSession(old, aborted: !AtLastLine(old));
        var s = new ConversationSession { Owner = owner, Dialog = dialog, ResRef = resref, NoPlayer = true };
        _byPc[owner.Id] = s;
        int start = FirstPassing(s, dialog.Starts, 0);
        if (start < 0) { _byPc.Remove(owner.Id); return false; }
        ShowEntry(s, start);
        return true;
    }

    /// <summary>
    /// A no-player conversation's timer ran out: after an answer's line, show its <see cref="ConversationSession.AutoEntry"/>;
    /// otherwise take the shown line's first answer — even one that has text (visual scene convosign: the original
    /// speaks "Read more." as the speaker's line and goes on) — or finish when the line offers no answer.
    /// </summary>
    void AdvanceSelf(ConversationSession s)
    {
        if (_byPc.GetValueOrDefault(s.Key) != s) return;
        if (s.AutoEntry >= 0)
        {
            int next = s.AutoEntry;
            s.AutoEntry = -1;
            ShowEntry(s, next);
            return;
        }
        if (s.Entry < 0 || s.Entry >= s.Dialog.Entries.Count) return;
        if (s.Offered.Count == 0) { EndSession(s, aborted: false); return; }
        ChooseSelf(s, 0);
    }

    /// <summary>
    /// How long a line stays before a no-player conversation moves on: the entry's voice file when it has one,
    /// else the original's reading pace (parity suite convoself_time: 4, 10, 20, 30, 40, 60 and 90 characters
    /// held about 0.4, 1, 2.5, 3.3, 4.5, 6 and 9 seconds — a tenth of a second per character).
    /// </summary>
    float SelfLineSeconds(DialogNode entry, string text)
    {
        float voice = entry.Sound.Length > 0 ? WorldObjects.SoundService.WavDuration(_world.Resources, entry.Sound) : 0f;
        if (voice > 0f) return voice;
        return Math.Max(0.5f, text.Length * 0.1f);
    }

    /// <summary>The player picked reply <paramref name="choice"/> (an index into the offered list).</summary>
    public void Choose(Creature pc, int choice)
    {
        if (!_byPc.TryGetValue(pc.Id, out var s) || s.Paused) return;
        ChooseSelf(s, choice);
    }

    void ChooseSelf(ConversationSession s, int choice)
    {
        if (s.Offered.Count == 0 || choice < 0 || choice >= s.Offered.Count) { EndSession(s, aborted: false); return; }
        int replyId = s.Offered[choice];
        var reply = s.Dialog.Replies[replyId];
        LineAnimation(s, s.Pc ?? s.Owner, reply.Animation);
        var said = Tokens(NodeText(s, 2, replyId, reply), s.Pc, s.Owner, markup: false);
        if (s.NoPlayer)
        {
            // Nobody says the answer's text: with no player in the conversation the original speaks it around the
            // owner (visual scene convosign: "Chair: Read more." between the lines of a sign).
            if (said.Length > 0) _world.Speak(s.Owner, said, 0);
        }
        else if (said.Length > 0) Line?.Invoke(s.Pc!, s.Pc!, said);
        s.InReply = true;
        s.Node = (2, replyId, s.Entry >= 0 ? LinkPosition(s.Dialog.Entries[s.Entry].Links, replyId) : 0);
        RunAction(s, reply);
        s.InReply = false;
        UpdateJournal(s, reply);
        if (_byPc.GetValueOrDefault(s.Key) != s) return; // the action script ended the conversation
        if (s.Paused) return;
        int next = FirstPassing(s, reply.Links, 1);
        if (s.NoPlayer)
        {
            // The answer is held for its own time before the entry it leads to (convosign: "Read more." ~1 s).
            if (next < 0) { EndSession(s, aborted: false); return; }
            s.AutoEntry = next;
            s.AutoAdvance = SelfLineSeconds(reply, said);
            return;
        }
        if (next < 0) End(s.Pc!, aborted: false);
        else ShowEntry(s, next);
    }

    /// <summary>The line is a last line: no answers, or one answer that leads nowhere (see the class notes).</summary>
    static bool AtLastLine(ConversationSession s) =>
        s.Entry >= 0 && (s.Offered.Count == 0 || s.Offered.Count == 1 && s.Dialog.Replies[s.Offered[0]].Links.Count == 0);

    /// <summary>Stopped from outside (distance, area, a new conversation): finished at a last line, else aborted.</summary>
    public void Stop(Creature pc)
    {
        if (_byPc.TryGetValue(pc.Id, out var s)) EndSession(s, aborted: !AtLastLine(s));
    }

    /// <summary>
    /// The player closed the window (Esc, the end choice, a store opening over it): a single answer that leads
    /// nowhere is chosen, a line with no answers finishes, anything else aborts.
    /// </summary>
    public void Dismiss(Creature pc)
    {
        if (!_byPc.TryGetValue(pc.Id, out var s)) return;
        if (s.Entry >= 0 && s.Offered.Count == 1 && s.Dialog.Replies[s.Offered[0]].Links.Count == 0 && !s.Paused) Choose(pc, 0);
        else End(pc, aborted: !(s.Entry >= 0 && s.Offered.Count == 0));
    }

    /// <summary>OpenStore for a player who may be talking: closes the conversation unless a reply opened the store.</summary>
    public void StoreOpened(Creature pc)
    {
        if (!_byPc.TryGetValue(pc.Id, out var s) || s.InReply) return;
        if (s.InEntryAction) s.CloseWhenShown = true;
        else Dismiss(pc);
    }

    public void End(Creature pc, bool aborted, bool runScript = true)
    {
        if (_byPc.TryGetValue(pc.Id, out var s)) EndSession(s, aborted, runScript);
    }

    void EndSession(ConversationSession s, bool aborted, bool runScript = true)
    {
        if (_byPc.GetValueOrDefault(s.Key) != s) return;
        _byPc.Remove(s.Key);
        foreach (var id in s.Looping)
            if (_world.Get(id) is { IsDestroyed: false } o) _world.Output?.PlayAnimation(o, 0, 1, 0);
        s.Looping.Clear();
        if (s.Pc is { } pc)
        {
            Commit(pc);
            _world.MarkChanged(pc);
        }
        if (!IsInConversation(s.Owner)) Commit(s.Owner);
        _world.MarkChanged(s.Owner);
        var script = aborted ? s.Dialog.AbortScript : s.Dialog.EndScript;
        if (runScript && script.Length > 0)
        {
            // The original still counts both sides as talking while the script runs (IsInConversation 1 in every end
            // and abort script of convoend and convobusy).
            _ending.Add(s);
            try { _world.Scripts?.Run(script, s.Owner.Id, Context(s)); }
            finally { _ending.Remove(s); }
        }
        // A conversation with no player in it has no window to close for anyone.
        if (!s.NoPlayer && s.Pc is { } viewer)
            Show?.Invoke(viewer, new DialogView(s.Owner.Id, s.Owner.Id, "", "", Array.Empty<(int, string)>(), true, ""));
    }

    public void Pause(Creature pc, bool paused)
    {
        if (_byPc.TryGetValue(pc.Id, out var s)) s.Paused = paused;
    }

    EventContext Context(ConversationSession s, Dictionary<string, string>? parameters = null)
    {
        // A conversation with no player in it has no PC speaker (GetPCSpeaker is invalid on the original, convoself
        // and convosign); its scripts read the dialog's owner as the last speaker when the owner is a creature — a
        // placeable's or door's own conversation has no last speaker at all (convosign: last empty).
        var ctx = !s.NoPlayer ? new EventContext().Set("PCSpeaker", s.Pc!.Id).Set("Speaker", s.Pc!.Id)
            : s.Owner is Creature ? new EventContext().Set("Speaker", s.Owner.Id)
            : new EventContext();
        if (parameters != null) foreach (var kv in parameters) ctx.Set("param:" + kv.Key, kv.Value);
        return ctx;
    }

    /// <summary>Event context keys NWNX_Dialog reads in a conversation's condition and action scripts.</summary>
    public const string NodeSessionKey = "nwnx:dialog:session", NodeTypeKey = "nwnx:dialog:nodeType", ScriptTypeKey = "nwnx:dialog:scriptType",
        NodeIdKey = "nwnx:dialog:nodeId", NodeIndexKey = "nwnx:dialog:nodeIndex";

    /// <param name="scriptType">NWNX_DIALOG_SCRIPT_TYPE_*: 1 a StartingConditional, 2 an action.</param>
    static EventContext NodeContext(EventContext ctx, ConversationSession s, int scriptType) =>
        ctx.Set(NodeSessionKey, s).Set(NodeTypeKey, s.Node.Type).Set(ScriptTypeKey, scriptType).Set(NodeIdKey, s.Node.Id).Set(NodeIndexKey, s.Node.Index);

    static int LinkPosition(List<DialogLink> links, int index) => Math.Max(0, links.FindIndex(l => l.Index == index));

    /// <param name="type">The kind of node the links lead to: 0 a starting entry, 1 an entry, 2 a reply.</param>
    int FirstPassing(ConversationSession s, List<DialogLink> links, int type)
    {
        for (int i = 0; i < links.Count; i++)
            if (Passes(s, links[i], type, i)) return links[i].Index;
        return -1;
    }

    bool Passes(ConversationSession s, DialogLink l, int type, int position)
    {
        if (l.Active.Length == 0 || _world.Scripts == null) return true;
        var previous = s.Node;
        s.Node = (type, l.Index, position);
        try { return _world.Scripts.Run(l.Active, s.Owner.Id, NodeContext(Context(s, l.ConditionParams), s, 1)) != 0; }
        finally { s.Node = previous; }
    }

    void RunAction(ConversationSession s, DialogNode n)
    {
        if (n.Script.Length > 0) _world.Scripts?.Run(n.Script, s.Owner.Id, NodeContext(Context(s, n.ActionParams), s, 2));
    }

    /// <summary>
    /// A line's Quest / QuestEntry (scene journalpc): shown in the conversation window it updates the player's journal
    /// before the line is printed, as AddJournalQuestEntry does (no experience). The flags (party, override) are the
    /// script function's defaults; not measured.
    /// </summary>
    void UpdateJournal(ConversationSession s, DialogNode n)
    {
        // A companion a player drives talks for her: the journal is her own character's.
        if (n.Quest.Length > 0 && n.QuestEntry >= 0 && s.Pc is { } jpc && Players.FamiliarPossession.Own(jpc) is { IsPC: true } own)
            _world.System<Players.JournalService>().Add(n.Quest, n.QuestEntry, own, true, false, false);
    }

    /// <summary>
    /// The speaker of a line: the owner, or the creature in the owner's area whose tag the entry's Speaker names.
    /// Only a creature can take a line: a waypoint or trigger can share its tag (the Host Tower's waypoint
    /// 2Q6K_MORAG sits beside Morag, loaded before her), and taking that waypoint showed the cutscene lines as
    /// "Waypoint" in the chat. Measured on the original (visual scene convospeaker): with a waypoint and a
    /// creature sharing a tag, the entry's Speaker tag names the creature. The owner itself wins its own tag.
    /// </summary>
    GameObject LineSpeaker(ConversationSession s, DialogNode entry)
    {
        if (entry.Speaker.Length == 0) return s.Owner;
        if (s.Owner is Creature && string.Equals(s.Owner.Tag, entry.Speaker, StringComparison.OrdinalIgnoreCase)) return s.Owner;
        foreach (var o in _world.ByTag(entry.Speaker))
            if (o is Creature && o.Area == s.Owner.Area) return o;
        return s.Owner;
    }

    /// <param name="open">Set for a first line not yet known to have an answer: run when one passes; with none the
    /// line is a one-liner.</param>
    void ShowEntry(ConversationSession s, int index, Action? open = null)
    {
        if (index < 0 || index >= s.Dialog.Entries.Count) { EndSession(s, aborted: false); return; }
        // The links that led here: the starting list, or the chosen reply's.
        int parentType = s.Entry < 0 ? 0 : 1;
        var parentLinks = s.Entry >= 0 && s.Node is { Type: 2, Id: >= 0 } chosen && chosen.Id < s.Dialog.Replies.Count ? s.Dialog.Replies[chosen.Id].Links : s.Dialog.Starts;
        s.Entry = index;
        var entry = s.Dialog.Entries[index];
        var speaker = LineSpeaker(s, entry);
        s.InEntryAction = true;
        s.Node = (parentType, index, LinkPosition(parentLinks, index));
        RunAction(s, entry);
        s.InEntryAction = false;
        UpdateJournal(s, entry);
        if (_byPc.GetValueOrDefault(s.Key) != s) return;
        LineAnimation(s, speaker, entry.Animation);

        s.Offered.Clear();
        var replies = new List<(int, string)>();
        for (int i = 0; i < entry.Links.Count; i++)
        {
            var l = entry.Links[i];
            if (!Passes(s, l, 2, i) || l.Index < 0 || l.Index >= s.Dialog.Replies.Count) continue;
            s.Offered.Add(l.Index);
            var text = NodeText(s, 2, l.Index, s.Dialog.Replies[l.Index]);
            replies.Add((s.Offered.Count - 1, text.Length == 0 ? "[Continue]" : Tokens(text, s.Pc, s.Owner)));
        }
        if (s.NoPlayer)
        {
            // No window: the line is spoken to the players around its speaker (bubble and chat line), then the
            // conversation moves on by itself after the line's time: its first answer is taken, or, when the line
            // has no answer, it ends at once (visual scene convosign: the last line "Sign line three." ends the
            // dialog, while "Sign line one." is followed by its answer's text "Read more.").
            var spoken = Tokens(NodeText(s, 1, index, entry), s.Pc, s.Owner, markup: false);
            if (spoken.Length > 0) _world.Speak(speaker, spoken, 0);
            if (s.Offered.Count == 0) { EndSession(s, aborted: false); return; }
            s.AutoAdvance = SelfLineSeconds(entry, spoken);
            return;
        }
        if (open != null)
        {
            if (replies.Count == 0)
            {
                foreach (var id in s.Looping)
                    if (_world.Get(id) is { IsDestroyed: false } o) _world.Output?.PlayAnimation(o, 0, 1, 0);
                s.Looping.Clear();
                s.Entry = -1;
                SpeakFirstLine(s, index);
                return;
            }
            open();
        }
        if (replies.Count == 0) replies.Add((-1, "[End Dialog]"));
        // A line in a language nobody of the party understands comes out foreign (fork languages).
        var line = Progression.ForkSpeech.DialogLine(_world, speaker, s.Pc!, Tokens(NodeText(s, 1, index, entry), s.Pc, s.Owner));
        var said = Progression.ForkSpeech.DialogLine(_world, speaker, s.Pc!, Tokens(NodeText(s, 1, index, entry), s.Pc, s.Owner, markup: false));
        if (said.Length > 0) Line?.Invoke(s.Pc!, speaker, said);
        // A store opened by the line's own action: closed by the last-line rule, no answer chosen (rep_tail_end).
        if (s.CloseWhenShown)
        {
            s.CloseWhenShown = false;
            EndSession(s, aborted: !AtLastLine(s));
            return;
        }
        Show?.Invoke(s.Pc!, new DialogView(s.Owner.Id, speaker.Id, speaker.Name.Resolve(_world.Resources.Talk), line, replies, false, Voice(entry)));
    }

    /// <summary>
    /// Shows a player's current line again, as it was offered, without running its action script or journal update
    /// again (a loaded game: the conversation was restored with the world, the player's window was not).
    /// </summary>
    public bool Reshow(Creature pc)
    {
        if (_byPc.GetValueOrDefault(pc.Id) is not { } s || s.Entry < 0 || s.Entry >= s.Dialog.Entries.Count) return false;
        var entry = s.Dialog.Entries[s.Entry];
        var speaker = LineSpeaker(s, entry);
        var replies = new List<(int, string)>();
        for (int i = 0; i < s.Offered.Count; i++)
        {
            int index = s.Offered[i];
            if (index < 0 || index >= s.Dialog.Replies.Count) continue;
            var text = NodeText(s, 2, index, s.Dialog.Replies[index]);
            replies.Add((i, text.Length == 0 ? "[Continue]" : Tokens(text, pc, s.Owner)));
        }
        if (replies.Count == 0) replies.Add((-1, "[End Dialog]"));
        var line = Progression.ForkSpeech.DialogLine(_world, speaker, pc, Tokens(NodeText(s, 1, s.Entry, entry), pc, s.Owner));
        Show?.Invoke(pc, new DialogView(s.Owner.Id, speaker.Id, speaker.Name.Resolve(_world.Resources.Talk), line, replies, false, Voice(entry)));
        return true;
    }

    string Voice(DialogNode line) => line.Sound.Length > 0 ? line.Sound
        : line.Text.StrRef >= 0 ? _world.Resources.Talk.Sound((uint)line.Text.StrRef) : "";

    /// <summary>
    /// Replaces the original's text tokens (<see cref="OpenWinter.Content.TextTokens"/>) for <paramref name="pc"/>, with
    /// CUSTOMnnn from SetCustomToken. <paramref name="markup"/> false drops the action/check/highlight markup, for text
    /// with no conversation styling such as the journal. With no player in the conversation (<paramref name="pc"/> null)
    /// the text is left as it is: the original reads no player's tokens there (not measured beyond that).
    /// </summary>
    public string Tokens(string text, Creature? pc, GameObject owner, bool markup = true) =>
        text.IndexOf('<') < 0 || pc == null ? text : OpenWinter.Content.TextTokens.Replace(text, new PcTokens(this, pc), markup);

    /// <summary>What the tokens read about a player.</summary>
    sealed class PcTokens(ConversationService service, Creature pc) : OpenWinter.Content.ITokenSubject
    {
        ResMan Rm => service._world.Resources;
        public string FirstName => pc.Template.GetLocString("FirstName").Resolve(Rm.Talk);
        public string LastName => pc.Template.GetLocString("LastName").Resolve(Rm.Talk);
        public string FullName => pc.Name.Resolve(Rm.Talk);
        public string PlayerName => pc.Player?.PlayerName ?? "";
        // The first class taken, as the original does.
        public string ClassName(string column) => pc.Classes.Count > 0 ? Rm.TlkString((uint)Rm.TwoDA("classes").GetInt(pc.Classes[0].Class, column)) : "";
        public string RaceName(string column) => Rm.TlkString((uint)Rm.TwoDA("racialtypes").GetInt(pc.Race, column));
        public string Subrace => pc.Subrace;
        public string Deity => pc.Deity;
        public int Level => pc.TotalLevel;
        public bool Female => pc.Gender == 1;
        public int GoodEvil => pc.GoodEvil;
        public int LawChaos => pc.LawfulChaotic;
        public bool IsDay => service._world.Clock.IsDay;
        public int Hour => service._world.Clock.Hour;
        public int Minute => service._world.Clock.Minute;
        public int Year => service._world.Clock.Year;
        public int Month => service._world.Clock.Month;
        public string Custom(int number) =>
            service.PlayerTokens.Count > 0 && service.PlayerTokens.TryGetValue((pc.Id, number), out var own) ? own : service.CustomTokens.GetValueOrDefault(number, "");
    }
}
