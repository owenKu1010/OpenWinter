using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;

namespace OpenWinter.Game.DungeonMaster;

/// <summary>
/// The DM tool actions (the DM client's right-click and toolbar commands). Each takes the DM's
/// session and acts with the DM's authority; each raises the matching NWNX_ON_DM_* BEFORE/AFTER
/// events (a skipped BEFORE cancels it). They return false when the action doesn't apply.
/// </summary>
public static partial class DMActions
{
    static DungeonMasterSystem DM(World w) => w.System<DungeonMasterSystem>();
    static string I(int v) => v.ToString(CultureInfo.InvariantCulture);
    static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>The DM's avatar if this session is a DM (DM tools work while possessing too).</summary>
    static Creature? Dm(World w, DmActor s) => s.Session is { } sess ? (sess.IsDM ? DM(w).Avatar(sess) : null) : s.Body;

    /// <summary>Whether the actor may do DM actions at all: a connection that is a DM's and has its avatar, or a server-side system (request 486).</summary>
    public static bool Allowed(World w, DmActor s) => s.Session is { } sess ? sess.IsDM && DM(w).Avatar(sess) != null : true;

    /// <summary>The creature that is OBJECT_SELF of the actor's NWNX events (null: the module).</summary>
    public static Creature? Source(World w, DmActor s) => Dm(w, s);

    /// <summary>Runs BEFORE, the action, then AFTER for a group action on one target.</summary>
    static bool Group(World w, DmActor s, string evt, GameObject target, Func<bool> act)
    {
        if (!Allowed(w, s)) return false;
        var dm = Dm(w, s);
        var data = DungeonMasterSystem.Targets(target);
        if (DM(w).Before(dm, evt, data)) return false;
        bool done = act();
        DM(w).After(dm, evt, data);
        return done;
    }

    static bool Single(World w, DmActor s, string evt, Dictionary<string, string> data, Func<bool> act)
    {
        if (!Allowed(w, s)) return false;
        var dm = Dm(w, s);
        if (DM(w).Before(dm, evt, data)) return false;
        bool done = act();
        DM(w).After(dm, evt, data);
        return done;
    }

    /// <summary>Heal: back to full hit points; the dead are raised first.</summary>
    public static bool Heal(World w, DmActor s, GameObject target) => Group(w, s, "HEAL", target, () =>
    {
        if (target is Creature { IsDead: true }) HitPoints.Resurrect(w, target);
        if (target is Creature c) CreatureRules.EnsureInit(w, c);
        HitPoints.Heal(w, target, Math.Max(0, HitPoints.Maximum(target) - HitPoints.Current(target)));
        return true;
    });

    /// <summary>The longest line <see cref="Say"/> sends (characters).</summary>
    public const int SayMaxLength = 1000;

    /// <summary>
    /// Request 487: an NPC speaks without being possessed — a creature that is not a player, a DM avatar or dead, or a placeable or door.
    /// <paramref name="volume"/> is the talk volume: 0 talk, 1 whisper, 2 shout. The words take the road of <c>World.Speak</c> (SpeakString):
    /// the chat script may skip them, languages and eavesdropping and the listening creatures' OnConversation work as for any speech.
    /// Raises NWNX_ON_DM_SAY_BEFORE/_AFTER (NUM_TARGETS, TARGET_1, TEXT, VOLUME); a skipped BEFORE says nothing.
    /// </summary>
    public static bool Say(World w, DmActor s, GameObject target, string text, int volume = 0)
    {
        if (!CanSay(target, text, volume)) return false;
        text = text.Length > SayMaxLength ? text[..SayMaxLength] : text;
        var data = DungeonMasterSystem.Targets(target); data["TEXT"] = text; data["VOLUME"] = I(volume);
        return Single(w, s, "SAY", data, () => { w.Speak(target, text, volume); return true; });
    }

    /// <summary>Whether <see cref="Say"/> may make this object speak these words.</summary>
    public static bool CanSay(GameObject target, string text, int volume) =>
        text.Trim().Length > 0 && volume is >= 0 and <= 2 && !target.IsDestroyed
        && target is Placeable or Door or Creature { IsPC: false, IsDead: false, DMOwner: null };

    /// <summary>Jet: the creature shoots backwards through the water with its jet (request 385); false when it has none, is not in water or used it within a minute.</summary>
    public static bool Jet(World w, DmActor s, GameObject target) => Group(w, s, "JET", target, () =>
        target is Creature c && Rules.ForkAquatic.Jet(w, c, null) == Rules.ForkAquatic.Done);

    /// <summary>Kill (plot and immortal creatures survive, as with EffectDeath).</summary>
    public static bool Kill(World w, DmActor s, GameObject target) => Group(w, s, "KILL", target, () =>
    {
        if (target is Creature { DMOwner: not null }) return false;
        HitPoints.Kill(w, target, Dm(w, s)?.Id ?? GameObject.InvalidId);
        return HitPoints.IsDead(target);
    });

    /// <summary>Toggle invulnerable: the plot flag.</summary>
    public static bool ToggleInvulnerable(World w, DmActor s, GameObject target) => Group(w, s, "TOGGLE_INVULNERABLE", target, () =>
    {
        target.Plot = !target.Plot;
        w.MarkChanged(target);
        return true;
    });

    /// <summary>Toggle immortal: takes damage but can't drop below 1 hit point (SetImmortal).</summary>
    public static bool ToggleImmortal(World w, DmActor s, GameObject target) => Group(w, s, "TOGGLE_IMMORTAL", target, () =>
    {
        if (target is not Creature c) return false;
        c.IsImmortal = !c.IsImmortal;
        return true;
    });

    /// <summary>Toggle AI: an AI-less creature stands still (GetAILevel reads AI_LEVEL_VERY_LOW).</summary>
    public static bool ToggleAI(World w, DmActor s, GameObject target) => Group(w, s, "TOGGLE_AI", target, () =>
    {
        if (target is not Creature { IsPC: false } c) return false;
        c.DMAIOff = !c.DMAIOff;
        c.AILevel = c.DMAIOff ? 0 : -1;
        if (c.DMAIOff) { ActionQueues.Clear(w, c); c.MoveDirection = Vector3.Zero; }
        return true;
    });

    public static bool ForceRest(World w, DmActor s, GameObject target) => Group(w, s, "FORCE_REST", target, () =>
    {
        if (target is not Creature { IsDead: false } c) return false;
        CreatureRules.Rest(w, c);
        return true;
    });

    public static bool Limbo(World w, DmActor s, GameObject target) =>
        Group(w, s, "LIMBO", target, () => DM(w).SendToLimbo(target));

    /// <summary>Lock or unlock a door or placeable.</summary>
    public static bool ToggleLock(World w, DmActor s, GameObject target) => Group(w, s, "TOGGLE_LOCK", target, () =>
    {
        switch (target)
        {
            case Door d: d.Locked = !d.Locked; break;
            case Placeable p: p.Locked = !p.Locked; break;
            default: return false;
        }
        w.MarkChanged(target);
        return true;
    });

    /// <summary>Destroys an object (never a player or DM).</summary>
    public static bool Destroy(World w, DmActor s, GameObject target)
    {
        if (target is Creature { IsPC: true } or Creature { DMOwner: not null } or Areas.Area or Module) return false;
        return Group(w, s, "DESTROY", target, () => { w.Destroy(target); return true; });
    }

    /// <summary>"Goto": the DM jumps to the target.</summary>
    public static bool JumpTo(World w, DmActor s, GameObject target) => Group(w, s, "GOTO", target, () =>
    {
        if (s.Creature is not { } me || target.Area == null) return false;
        ActionQueues.Clear(w, me);
        w.Jump(me, new Location(target.Area.Id, target.Position + Offset(target), target.FacingDegrees), teleport: false);
        return true;
    });

    /// <summary>Jump target to the DM ("summon").</summary>
    public static bool JumpHere(World w, DmActor s, GameObject target)
    {
        if (s.Creature is not { Area: { } area } me || target.Area == null || target == me) return false;
        var data = DungeonMasterSystem.Targets(target);
        data["TARGET_AREA"] = DungeonMasterSystem.Hex(area.Id);
        data["POS_X"] = F(me.Position.X); data["POS_Y"] = F(me.Position.Y); data["POS_Z"] = F(me.Position.Z);
        return Single(w, s, "JUMP_TARGET_TO_POINT", data, () =>
        {
            ActionQueues.Clear(w, target);
            w.Jump(target, new Location(area.Id, me.Position + new Vector3(1.2f, 0, 0), me.FacingDegrees), teleport: false);
            return true;
        });
    }

    /// <summary>The DM jumps to a point in an area.</summary>
    public static bool JumpToPoint(World w, DmActor s, Areas.Area area, Vector3 pos)
    {
        if (s.Creature is not { } me) return false;
        var data = new Dictionary<string, string>
        {
            ["TARGET_AREA"] = DungeonMasterSystem.Hex(area.Id), ["POS_X"] = F(pos.X), ["POS_Y"] = F(pos.Y), ["POS_Z"] = F(pos.Z),
        };
        return Single(w, s, "JUMP_TO_POINT", data, () =>
        {
            ActionQueues.Clear(w, me);
            w.Jump(me, new Location(area.Id, pos, me.FacingDegrees), teleport: false);
            return true;
        });
    }

    /// <summary>Every player (not DMs) jumps to a point.</summary>
    public static bool JumpAllPlayers(World w, DmActor s, Areas.Area area, Vector3 pos)
    {
        var data = new Dictionary<string, string>
        {
            ["TARGET_AREA"] = DungeonMasterSystem.Hex(area.Id), ["POS_X"] = F(pos.X), ["POS_Y"] = F(pos.Y), ["POS_Z"] = F(pos.Z),
        };
        return Single(w, s, "JUMP_ALL_PLAYERS_TO_POINT", data, () =>
        {
            foreach (var pc in w.ConnectedPCs.Where(p => !p.IsDMAvatar && p.Player?.IsDM != true).ToList())
            {
                ActionQueues.Clear(w, pc);
                w.Jump(pc, new Location(area.Id, pos, pc.FacingDegrees), teleport: false);
            }
            return true;
        });
    }

    static Vector3 Offset(GameObject target) => target is Creature ? new Vector3(1.2f, 0, 0) : new Vector3(1.6f, 0, 0);

    /// <summary>Gives (or with a negative amount takes) experience.</summary>
    public static bool GiveXP(World w, DmActor s, GameObject target, int amount)
    {
        if (target is not Creature c || amount == 0) return false;
        var data = new Dictionary<string, string> { ["AMOUNT"] = I(amount), ["TARGET"] = DungeonMasterSystem.Hex(c.Id) };
        return Single(w, s, "GIVE_XP", data, () =>
        {
            if (amount > 0) CreatureRules.GiveXP(w, c, amount);
            else CreatureRules.SetXP(w, c, c.Experience + amount);
            return true;
        });
    }

    /// <summary>Gives (or takes) levels: sets XP to what the new level needs.</summary>
    public static bool GiveLevel(World w, DmActor s, GameObject target, int amount)
    {
        if (target is not Creature c || amount == 0) return false;
        var data = new Dictionary<string, string> { ["AMOUNT"] = I(amount), ["TARGET"] = DungeonMasterSystem.Hex(c.Id) };
        return Single(w, s, "GIVE_LEVEL", data, () =>
        {
            int level = Math.Clamp(Math.Max(c.TotalLevel, CreatureRules.LevelForXP(w, c.Experience)) + amount, 1, CreatureRules.MaxLevel);
            CreatureRules.SetXP(w, c, CreatureRules.XPForLevel(w, level));
            return true;
        });
    }

    /// <summary>Gives (or with a negative amount takes) gold.</summary>
    public static bool GiveGold(World w, DmActor s, GameObject target, int amount)
    {
        if (target is not Creature c || amount == 0) return false;
        var data = new Dictionary<string, string> { ["AMOUNT"] = I(amount), ["TARGET"] = DungeonMasterSystem.Hex(c.Id) };
        return Single(w, s, "GIVE_GOLD", data, () => { w.Inventory.AddGold(c, amount); return true; });
    }

    /// <summary>Creates an item from a blueprint in the target's inventory (request 389: <paramref name="count"/> of them, 1 to 99; stackables stack).</summary>
    public static Item? GiveItem(World w, DmActor s, GameObject target, string resref, int count = 1)
    {
        if (!Allowed(w, s) || !w.Inventory.HasInventory(target) || resref.Length == 0) return null;
        var dm = Dm(w, s);
        var data = new Dictionary<string, string> { ["TARGET"] = DungeonMasterSystem.Hex(target.Id), ["RESREF"] = resref };
        if (count > 1) data["COUNT"] = I(Math.Min(count, 99));
        if (DM(w).Before(dm, "GIVE_ITEM", data)) return null;
        var item = w.Inventory.CreateOn(resref, target, 1, "");
        for (int i = 1; item != null && i < Math.Clamp(count, 1, 99); i++) item = w.Inventory.CreateOn(resref, target, 1, "") ?? item;
        if (item != null) data["ITEM"] = DungeonMasterSystem.Hex(item.Id);
        DM(w).After(dm, "GIVE_ITEM", data);
        return item;
    }

    /// <summary>Takes an item from whoever holds it into the DM avatar's inventory.</summary>
    public static bool TakeItem(World w, DmActor s, Item item)
    {
        if (Dm(w, s) is not { } dm || w.Inventory.Owner(item) is not { } owner || owner == dm) return false;
        var data = new Dictionary<string, string> { ["TARGET"] = DungeonMasterSystem.Hex(owner.Id), ["ITEM"] = DungeonMasterSystem.Hex(item.Id) };
        return Single(w, s, "TAKE_ITEM", data, () => w.Inventory.MoveTo(item, dm, dm) != null);
    }

    /// <summary>Plays a visual effect (visualeffects.2da row) on an object or at a point.</summary>
    public static bool Vfx(World w, DmActor s, GameObject? target, Areas.Area? area, Vector3 pos, int vfx)
    {
        if (!Allowed(w, s) || vfx < 0) return false;
        var dm = Dm(w, s);
        // NWNX_ON_DEBUG_PLAY_VISUAL_EFFECT (dm_visualeffect); a skip shows nothing.
        var ev = Nwnx.NwnxEvent.Begin(w, "NWNX_ON_DEBUG_PLAY_VISUAL_EFFECT", dm)?.Add("TARGET_OBJECT_ID", target).Add("VISUAL_EFFECT", vfx)
            .Add("DURATION", 0f).Position("TARGET_POSITION_", target != null ? Vector3.Zero : pos);
        if (ev?.Before() == true) { ev.After(); return false; }
        using var after = new Nwnx.NwnxEvent.AfterScope(ev);
        float[] zero = { 0, 0, 0 };
        if (target != null) w.Output?.Notify("vfx", target, new { vfx, miss = false, scale = 1f, translate = zero, rotate = zero, duration = 0f, id = 0L });
        else if (area != null)
            w.Output?.Notify("vfx", area, new { vfx, miss = false, scale = 1f, pos = new[] { pos.X, pos.Y, pos.Z }, facing = 0f, translate = zero, rotate = zero, duration = 0f, id = 0L });
        return true;
    }

    /// <summary>Mutes or unmutes a player's chat.</summary>
    public static bool SetMuted(World w, DmActor s, Creature pc, bool muted)
    {
        if (!Allowed(w, s) || pc.Player is not { } other || other.IsDM) return false;
        DM(w).SetMuted(other, muted);
        w.Output?.SendMessage(pc, muted ? "A Dungeon Master has muted you." : "A Dungeon Master has unmuted you.");
        return true;
    }

    /// <summary>Boots a player (BootPC).</summary>
    public static bool Boot(World w, DmActor s, Creature pc, string reason)
    {
        if (!Allowed(w, s) || pc.Player is not { } other || other == s.Session) return false;
        w.Output?.Notify("boot", pc, new { reason }, pc);
        other.Connection.Disconnect();
        return true;
    }

    /// <summary>Sets the time of day (hour), moving to the next day for an earlier hour, like SetTime.</summary>
    public static bool SetTime(World w, DmActor s, int hour, int minute)
    {
        hour = Math.Clamp(hour, 0, 23); minute = Math.Clamp(minute, 0, 59);
        var data = new Dictionary<string, string> { ["HOUR"] = I(hour), ["MINUTE"] = I(minute), ["SECOND"] = "0", ["MILLISECOND"] = "0" };
        return Single(w, s, "SET_TIME", data, () =>
        {
            var k = w.Clock;
            long before = k.TotalMs;
            k.SetTime(hour, minute, 0, 0);
            w.SkipTime((k.TotalMs - before) / 1000.0);
            if (w.Output is GameServer server)
            {
                var msg = new TimeMessage
                {
                    Hour = k.Hour, Minute = k.Minute, Second = k.Second, MinutesPerHour = k.MinutesPerHour, DawnHour = k.DawnHour, DuskHour = k.DuskHour,
                }.Write();
                foreach (var session in server.Sessions) if (session.Area != null) session.Send(msg);
            }
            return true;
        });
    }

    /// <summary>Sets an area's weather (WEATHER_* 0 clear, 1 rain, 2 snow; -1 back to the area's own).</summary>
    public static bool SetWeather(World w, DmActor s, Areas.Area area, int weather)
    {
        if (!Allowed(w, s) || area.IsInterior) return false;
        var env = AreaSettings.Of(w, area);
        env.WeatherOverride = weather is >= 0 and <= 2 ? weather : -1;
        w.Output?.Notify("weather", area, new { weather = WeatherSystem.Current(area, env) });
        return true;
    }

    // ---- 接口 511: joining areas ----

    /// <summary>Whether something can be the far end of a transition: a door or a waypoint that stands in an area.</summary>
    public static bool CanLink(GameObject? to) => to is Door or Waypoint && to.Area != null && !to.IsDestroyed;

    internal static void Link(GameObject from, GameObject to)
    {
        byte flags = (byte)(to is Door ? 1 : 2);
        if (from is Door d) { d.LinkedTo = to.Tag; d.LinkedToFlags = flags; }
        else if (from is Trigger t) { t.LinkedTo = to.Tag; t.LinkedToFlags = flags; t.TriggerType = Trigger.TypeTransition; }
        from.TransitionTargetId = to.Id;
        from.TransitionResolved = true;
    }

    /// <summary>
    /// Makes a door or a trigger lead to another door or a waypoint (any area, also the one it is in): whoever uses it goes there, as with
    /// SetTransitionTarget, and a trigger becomes a transition one. Raises NWNX_ON_DM_LINK_TRANSITION_BEFORE/_AFTER (FROM, TO). False when
    /// <paramref name="from"/> is neither, the far end is not a door or a waypoint in an area, or they are one object.
    /// </summary>
    public static bool LinkTransition(World w, DmActor s, GameObject from, GameObject to)
    {
        if (from is not (Door or Trigger) || from.IsDestroyed || from == to || !CanLink(to)) return false;
        var data = new Dictionary<string, string> { ["FROM"] = DungeonMasterSystem.Hex(from.Id), ["TO"] = DungeonMasterSystem.Hex(to.Id) };
        return Single(w, s, "LINK_TRANSITION", data, () =>
        {
            Link(from, to);
            w.MarkChanged(from);
            return true;
        });
    }

    // ---- request 387: object edits ----

    /// <summary>Puts a creature in a standard faction (STANDARD_FACTION_*: 0 hostile, 1 commoner, 2 merchant, 3 defender); never a player.</summary>
    public static bool SetFaction(World w, DmActor s, GameObject target, int standard)
    {
        int f = w.Factions.StandardFaction(standard);
        if (target is not Creature { IsPC: false } c || f < 0 || !w.Factions.IsValidFaction(f)) return false;
        var data = DungeonMasterSystem.Targets(target); data["FACTION"] = I(standard);
        return Single(w, s, "SET_FACTION", data, () => { w.Factions.SetObjectFaction(c, f); PartyService.Of(w).Refresh(c); w.MarkChanged(c); return true; });
    }

    /// <summary>How a standard faction feels about one player: 0 to 100.</summary>
    public static bool SetReputation(World w, DmActor s, GameObject target, int standard, int amount)
    {
        int f = w.Factions.StandardFaction(standard);
        if (target is not Creature { IsPC: true } pc || f < 0 || !w.Factions.IsValidFaction(f) || amount is < 0 or > 100) return false;
        var data = DungeonMasterSystem.Targets(target); data["FACTION"] = I(standard); data["AMOUNT"] = I(amount);
        return Single(w, s, "SET_REPUTATION", data, () => { w.Factions.SetStanding(f, pc, amount, w); return true; });
    }

    /// <summary>A creature's or placeable's appearance row (appearance.2da / placeables.2da), and when <paramref name="scale"/> is above 0 its overall scale.</summary>
    public static bool SetAppearance(World w, DmActor s, GameObject target, int appearance, float scale)
    {
        if (target is not (Creature or Placeable) || (appearance < 0 && scale <= 0)) return false;
        var data = DungeonMasterSystem.Targets(target); data["APPEARANCE"] = I(appearance); data["SCALE"] = F(scale);
        return Single(w, s, "SET_APPEARANCE", data, () =>
        {
            if (appearance >= 0)
                if (target is Creature c)
                {
                    CreatureRules.EnsureInit(w, c);
                    c.AppearanceType = appearance;
                    c.Size = CreatureRules.AppearanceSize(w, appearance) + c.SizeShift;
                }
                else if (target is Placeable p) p.Appearance = appearance;
            if (scale > 0)
            {
                target.VisualTransforms ??= new();
                const int ScaleTransform = 10;
                float old = target.VisualTransforms.TryGetValue((0, ScaleTransform), out var prev) ? prev.ValueAt(w.Time) : VisualTransform.Default(ScaleTransform);
                var vt = new VisualTransform { From = old, To = scale, LerpType = 0, LerpDuration = 0f, PauseWithGame = true, StartTime = w.Time };
                target.VisualTransforms[(0, ScaleTransform)] = vt;
                w.Output?.Notify("visual-transform", target, new { transform = ScaleTransform, scope = 0, from = old, value = vt.To, lerp = vt.LerpType, duration = vt.LerpDuration, pauseWithGame = vt.PauseWithGame, behavior = vt.Behavior, repeats = vt.Repeats });
            }
            w.MarkChanged(target);
            return true;
        });
    }

    /// <summary>Sets an object's tag (cleaned like SetTag: letters, digits, underscores; 63 at most). Not areas or the module.</summary>
    public static bool SetTag(World w, DmActor s, GameObject target, string tag)
    {
        tag = Scripting.Functions.ObjectFunctions.CleanTag(tag);
        if (target is Areas.Area or Module || tag.Length == 0) return false;
        if (tag.Length > 63) tag = tag[..63];
        var data = DungeonMasterSystem.Targets(target); data["TAG"] = tag;
        return Single(w, s, "SET_TAG", data, () => { w.SetTag(target, tag); w.MarkChanged(target); return true; });
    }

    /// <summary>Writes (type int, float, string) or deletes (type delete, every kind) a local variable; the value comes as text.</summary>
    public static bool SetLocal(World w, DmActor s, GameObject target, string name, string type, string text)
    {
        if (name.Length == 0) return false;
        type = type.ToLowerInvariant();
        int iv = 0; float fv = 0;
        if (type == "int" && !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) return false;
        if (type == "float" && !float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) return false;
        if (type is not ("int" or "float" or "string" or "delete")) return false;
        var data = DungeonMasterSystem.Targets(target); data["NAME"] = name; data["TYPE"] = type; data["VALUE"] = text;
        return Single(w, s, "SET_LOCAL", data, () =>
        {
            var v = target.Locals;
            switch (type)
            {
                case "int": v.Ints[name] = iv; break;
                case "float": v.Floats[name] = fv == 0 ? 0f : fv; break;
                case "string": v.Strings[name] = text; break;
                default: v.Ints.Remove(name); v.Floats.Remove(name); v.Strings.Remove(name); return true;
            }
            v.Touch(name);
            return true;
        });
    }

    // ---- request 388: the area's environment ----

    static void SendTime(World w)
    {
        if (w.Output is not GameServer server) return;
        var k = w.Clock;
        var msg = new TimeMessage { Hour = k.Hour, Minute = k.Minute, Second = k.Second, MinutesPerHour = k.MinutesPerHour, DawnHour = k.DawnHour, DuskHour = k.DuskHour }.Write();
        foreach (var session in server.Sessions)
            if (session.Area != null)
            {
                session.Send(msg);
                // The time message has no pause field: a client that stops its own clock listens for this (request 388).
                if (session.Creature != null) w.Output?.Notify("clock-paused", session.Creature, new { paused = w.Clock.Paused }, session.Creature);
            }
    }

    /// <summary>How fast the calendar runs: <paramref name="minutesPerHour"/> real minutes to a game hour (1 or more), 0 stops it, -1 asks nothing.</summary>
    public static bool SetTimeScale(World w, DmActor s, int minutesPerHour)
    {
        if (minutesPerHour < 0) return false;
        var data = new Dictionary<string, string> { ["MINUTES_PER_HOUR"] = I(minutesPerHour) };
        return Single(w, s, "SET_TIME_SCALE", data, () =>
        {
            if (minutesPerHour == 0) w.Clock.Paused = true;
            else { w.Clock.Paused = false; w.Clock.MinutesPerHour = Math.Min(minutesPerHour, 600); }
            SendTime(w);
            return true;
        });
    }

    static readonly string[] LightFields = { "MoonAmbientColor", "MoonDiffuseColor", "SunAmbientColor", "SunDiffuseColor" };
    static uint SwapRedBlue(uint c) => ((c & 0xFF) << 16) | (c & 0xFF00) | ((c >> 16) & 0xFF);

    /// <summary>An area's light colour: type 0 moon ambient, 1 moon diffuse, 2 sun ambient, 3 sun diffuse; colour 0xRRGGBB (as SetAreaLightColor).</summary>
    public static bool SetAmbient(World w, DmActor s, Areas.Area area, int type, int color)
    {
        if (type is < 0 or > 3 || color < 0) return false;
        var data = new Dictionary<string, string> { ["AREA"] = DungeonMasterSystem.Hex(area.Id), ["TYPE"] = I(type), ["COLOR"] = I(color) };
        return Single(w, s, "SET_AMBIENT", data, () =>
        {
            uint rgb = (uint)color & 0xFFFFFF;
            area.Are.SetDWord(LightFields[type], SwapRedBlue(rgb));
            w.Output?.Notify("area-light-color", area, new { colorType = type, color = rgb, fadeTime = 0f });
            return true;
        });
    }

    /// <summary>An area's fog: type 0 both, 1 day, 2 night; amount 0 to 100 (-1 leaves it); colour 0xRRGGBB (-1 leaves it).</summary>
    public static bool SetFog(World w, DmActor s, Areas.Area area, int type, int amount, int color)
    {
        if (type is < 0 or > 2 || (amount < 0 && color < 0)) return false;
        var data = new Dictionary<string, string> { ["AREA"] = DungeonMasterSystem.Hex(area.Id), ["TYPE"] = I(type), ["AMOUNT"] = I(amount), ["COLOR"] = I(color) };
        return Single(w, s, "SET_FOG", data, () =>
        {
            var env = AreaSettings.Of(w, area);
            if (amount >= 0)
            {
                int a = Math.Clamp(amount, 0, 100);
                if (type is 0 or 1) env.SunFog = a;
                if (type is 0 or 2) env.MoonFog = a;
                w.Output?.Notify("area-fog", area, new { sun = env.SunFog, moon = env.MoonFog });
            }
            if (color >= 0)
            {
                uint rgb = (uint)color & 0xFFFFFF;
                if (type is 0 or 1) { area.Are.SetDWord("SunFogColor", SwapRedBlue(rgb)); w.Output?.Notify("fog-color", area, new { fogType = 1, color = rgb, fadeTime = 0f }); }
                if (type is 0 or 2) { area.Are.SetDWord("MoonFogColor", SwapRedBlue(rgb)); w.Output?.Notify("fog-color", area, new { fogType = 2, color = rgb, fadeTime = 0f }); }
            }
            return true;
        });
    }

    /// <summary>An area's ambient sound: the day and night rows of ambientsound.2da (-1 leaves it), the volume 0 to 100 for both (-1 leaves it), play 1 on / 0 off (-1 leaves it).</summary>
    public static bool SetSound(World w, DmActor s, Areas.Area area, int day, int night, int volume, int play)
    {
        if (day < 0 && night < 0 && volume < 0 && play < 0) return false;
        var data = new Dictionary<string, string> { ["AREA"] = DungeonMasterSystem.Hex(area.Id), ["DAY"] = I(day), ["NIGHT"] = I(night), ["VOLUME"] = I(volume), ["PLAY"] = I(play) };
        return Single(w, s, "SET_SOUND", data, () =>
        {
            var env = AreaSettings.Of(w, area);
            if (day >= 0) env.AmbientDay = day;
            if (night >= 0) env.AmbientNight = night;
            if (volume >= 0) env.AmbientDayVolume = env.AmbientNightVolume = Math.Clamp(volume, 0, 100);
            if (play >= 0) env.AmbientPlaying = play != 0;
            SoundService.NotifyAudio(w, area);
            return true;
        });
    }

    /// <summary>Sends the area's script-made state (sound, weather, fog, sky, wind, light, grass) to every player in it again, and tells their clients to rebuild.</summary>
    public static bool ReloadArea(World w, DmActor s, Areas.Area area)
    {
        var data = new Dictionary<string, string> { ["AREA"] = DungeonMasterSystem.Hex(area.Id) };
        return Single(w, s, "RELOAD_AREA", data, () =>
        {
            w.Output?.Notify("area-reload", area, new { what = "all" });
            w.System<AreaStateSync>().Resend(area);
            return true;
        });
    }

    // ---- request 389 ----

    /// <summary>One player (or any creature) jumps to a point in the DM's area.</summary>
    public static bool JumpTargetTo(World w, DmActor s, GameObject target, Areas.Area area, Vector3 pos)
    {
        if (target is not Creature c || c.DMOwner != null) return false;
        var data = DungeonMasterSystem.Targets(target);
        data["TARGET_AREA"] = DungeonMasterSystem.Hex(area.Id); data["POS_X"] = F(pos.X); data["POS_Y"] = F(pos.Y); data["POS_Z"] = F(pos.Z);
        return Single(w, s, "JUMP_TARGET_TO_POINT", data, () =>
        {
            ActionQueues.Clear(w, c);
            w.Jump(c, new Location(area.Id, pos, c.FacingDegrees), teleport: false);
            return true;
        });
    }

    /// <summary>Copies an object (its locals too) to a point in the DM's area (never a player, DM, area or module).</summary>
    public static bool Copy(World w, DmActor s, GameObject target, Areas.Area area, Vector3 pos)
    {
        if (target is Creature { IsPC: true } or Creature { DMOwner: not null } or Areas.Area or Module) return false;
        var data = DungeonMasterSystem.Targets(target);
        data["TARGET_AREA"] = DungeonMasterSystem.Hex(area.Id); data["POS_X"] = F(pos.X); data["POS_Y"] = F(pos.Y); data["POS_Z"] = F(pos.Z);
        return Single(w, s, "COPY", data, () =>
        {
            if (area.Walkmesh.HighestGround(pos.X, pos.Y) is { } z && MathF.Abs(z - pos.Z) > 1.5f) pos.Z = z;
            var copy = w.Inventory.CopyObject(target, new Location(area.Id, pos, target.FacingDegrees), null, "", true);
            if (copy == null) return false;
            data["COPY"] = DungeonMasterSystem.Hex(copy.Id);
            return true;
        });
    }

    /// <summary>"Possess" through the NWNX-visible action path.</summary>
    public static bool Possess(World w, DmActor s, Creature target) => s.Session is { } sess && DM(w).Possess(sess, target);   // a system without a connection has nothing to possess with
}
