using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Songs kept up over rounds (PHB 3.5 bardic music p.29; Complete Arcane p.56-60 seeker of the song; Book of Exalted
/// Deeds p.78-80 troubadour of stars), for any class that sings: daily uses and song levels added up across classes,
/// concentration, refrains, two songs at once and starting one as a swift action. Both rule sets.
/// <list type="bullet">
/// <item>fork_song.2da, one row a song: Label, Pool (the daily uses it spends; empty = BARDIC), Feat (needed; **** none),
/// Level (the pool's song level needed), optional Cost (uses a start spends, default 1), Perform (Perform ranks needed), Concentrate (1: each round costs a standard
/// action and a hit asks for a Concentration check), Rounds (most rounds; 0 no end, -1 one a song level), Linger (rounds
/// its effects stay after it stops), Range (feet; 0 = 30), Refrain (1: has a refrain), Script (run on the singer).</item>
/// <item>fork_songpool.2da: Pool, Class, Feat, Uses. A row with a class adds its levels to the pool's song level and
/// Uses (empty = 1) a level to the daily uses (optional Div: the class level is divided by it first, Levels 0: the row adds daily uses only, not song level); a row with only a feat adds Uses when the creature has it. Without rows the
/// BARDIC pool is the bard's levels. The BARDIC pool of a creature with the Bard Songs feat is that feat's uses (and under
/// PnP the other classes' rows add to them); any other pool is counted in OW_UNTIL_REST_SONG_&lt;pool&gt;.</item>
/// <item>fork_songfeat.2da: Feat, Kind, optional Songs (for kind 3: only these fork_song rows, split by , or |) (1 combine songs: two at once, kept up by one standard action; 2 subvocalize: a
/// a second song starts as a swift action while one plays; 3 lingering: Bonus more linger rounds).</item>
/// </list>
/// Starting costs a use and a standard action (swift with subvocalize, for a second song while one plays); a deaf singer fails one start in five; a silenced
/// one can't sing. A third song (a second without combine songs) ends the oldest. A song stops when the singer casts a
/// spell from a slot, is silenced, helpless or dead, fails the Concentration check (DC 10 + damage) of a concentration
/// song, reaches its rounds, or by a script's word. The refrain (a swift action and one more use) needs the song playing.
/// The script runs with OW_SONG_EVENT (1 start, 2 each round, 3 stop, 4 refrain, 5 the lingering ends), OW_SONG_ROW,
/// OW_SONG_LEVEL and OW_SONG_ROUND on the singer; effects it makes tagged OW_SONG_&lt;row&gt; go everywhere when the
/// lingering ends. Songs aren't saved: after a load nothing plays.
/// </summary>
public static class ForkSongs
{
    public const string SongTable = "fork_song", PoolTable = "fork_songpool", FeatTable = "fork_songfeat";
    public const string Bardic = "BARDIC", UsedLocal = "OW_UNTIL_REST_SONG_", TagPrefix = "OW_SONG_";
    public const string EventLocal = "OW_SONG_EVENT", RowLocal = "OW_SONG_ROW", LabelLocal = "OW_SONG_LABEL", LevelLocal = "OW_SONG_LEVEL", RoundLocal = "OW_SONG_ROUND";
    public const int EventStart = 1, EventRound = 2, EventStop = 3, EventRefrain = 4, EventLingerEnd = 5;
    public const int KindCombine = 1, KindSubvocalize = 2, KindLinger = 3;
    /// <summary>NWNX event on the singer as a song stops: ROW, REASON.</summary>
    public const string StopEvent = "OW_ON_SONG_STOP";
    public const int ReasonWord = 1, ReasonReplaced = 2, ReasonCast = 3, ReasonSilenced = 4, ReasonHelpless = 5, ReasonCheck = 6, ReasonRounds = 7, ReasonDead = 8;
    // StartSong results.
    public const int Started = 1, NoSong = 0, NoUses = -1, NotAble = -2, Silenced = -3, DeafFailed = -4, AlreadyPlaying = -5;
    const int SkillConcentration = 1, SkillPerform = 11;
    const float Round = 6f;

    /// <summary>The d100 for a deaf singer (1-100). Tests set it.</summary>
    public static Func<int>? Percent;
    /// <summary>A creature's songs changed (started, stopped): the status display listens.</summary>
    public static event Action<World, Creature>? Changed;

    public sealed class Song
    {
        public int Row, Level, Round;
        public double Next;
        public int MaxRounds, Linger;
        public bool Concentrate;
        public string Script = "";
    }

    sealed class State { public readonly Dictionary<uint, List<Song>> Playing = new(); }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, State> _state = new();
    static State Of(World w) => _state.GetValue(w, _ => new State());

    /// <summary>The songs the creature plays now, oldest first.</summary>
    public static IReadOnlyList<Song> Songs(World w, Creature c) =>
        Of(w).Playing.TryGetValue(c.Id, out var l) ? l : Array.Empty<Song>();

    public static bool Playing(World w, Creature c, int row = -1) => Songs(w, c).Any(s => row < 0 || s.Row == row);

    public static string PoolOf(World w, int row)
    {
        string p = w.Resources.TwoDA(SongTable).Get(row, "Pool") ?? "";
        return p.Length == 0 || p == "****" ? Bardic : p.ToUpperInvariant();
    }

    /// <summary>The pool's song level: the levels of its classes added up (the bard's for BARDIC without rows).</summary>
    public static int Level(World w, Creature c, string pool)
    {
        pool = pool.ToUpperInvariant();
        var t = w.Resources.TwoDA(PoolTable);
        int level = 0; bool rows = false;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!PoolIs(t.Get(r, "Pool"), pool) || t.GetInt(r, "Class", -1) is not (>= 0 and var cls)) continue;
            rows = true;
            if (t.GetInt(r, "Levels", 1) == 0) continue;   // request 456, 3: a row that counts only daily uses, not the song level
            level += CreatureRules.EffectiveClassLevel(c, cls) / Math.Max(1, t.GetInt(r, "Div", 1));
        }
        if (!rows && pool == Bardic) level = CreatureRules.EffectiveClassLevel(c, NwRules.ClassBard);
        return level;
    }

    static bool PoolIs(string? cell, string pool) =>
        string.Equals(cell is null or "" or "****" ? Bardic : cell, pool, StringComparison.OrdinalIgnoreCase);

    /// <summary>The pool's daily uses from the table (without the Bard Songs feat's own).</summary>
    static int TableUses(World w, Creature c, string pool, bool skipBard)
    {
        var t = w.Resources.TwoDA(PoolTable);
        int uses = 0; bool rows = false;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!PoolIs(t.Get(r, "Pool"), pool)) continue;
            int per = t.GetInt(r, "Uses", 1);
            if (t.GetInt(r, "Class", -1) is >= 0 and var cls)
            {
                rows = true;
                if (!(skipBard && cls == NwRules.ClassBard)) uses += CreatureRules.EffectiveClassLevel(c, cls) / Math.Max(1, t.GetInt(r, "Div", 1)) * per;
            }
            else if (t.GetInt(r, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) uses += per;
        }
        if (!rows && pool == Bardic && !skipBard) uses += CreatureRules.EffectiveClassLevel(c, NwRules.ClassBard);
        return uses;
    }

    /// <summary>
    /// Whether the BARDIC pool is counted by the Bard Songs feat's own uses: only while fork_songpool.2da has no class row for it. PRC8's
    /// BardSong() (prc_inc_function.nss, run at rest, level up and entering) sets that feat's uses to the count of its own classes and
    /// so wipes what the table adds (request 456, 2); once the table has class rows for the pool the table is the whole count, the
    /// feat's uses are left to PRC8's own scripts, and Extra Music and the like are Feat rows of the table.
    /// </summary>
    static bool BardFeat(World w, Creature c, string pool) => pool == Bardic && !HasClassRows(w, pool)
        && CreatureRules.HasFeat(w, c, NwRules.FeatBardSongs, ignoreUses: true);

    static bool HasClassRows(World w, string pool)
    {
        var t = w.Resources.TwoDA(PoolTable);
        for (int r = 0; r < t.RowCount; r++)
            if (PoolIs(t.Get(r, "Pool"), pool) && t.GetInt(r, "Class", -1) >= 0) return true;
        return false;
    }

    /// <summary>
    /// Under PnP, what the BARDIC pool's other classes and feats add to the Bard Songs feat's daily uses
    /// (CreatureRules.MaxFeatUses).
    /// </summary>
    public static int BardSongBonus(World w, Creature c) => ForkClassRules.Pnp(w) ? TableUses(w, c, Bardic, skipBard: true) : 0;

    /// <summary>The uses of the pool left today.</summary>
    public static int Uses(World w, Creature c, string pool)
    {
        pool = pool.ToUpperInvariant();
        if (BardFeat(w, c, pool)) return Math.Min(CreatureRules.RemainingFeatUses(w, c, NwRules.FeatBardSongs), 100);
        return Math.Max(0, TableUses(w, c, pool, false) - c.Locals.Ints.GetValueOrDefault(UsedLocal + pool));
    }

    static bool Spend(World w, Creature c, string pool)
    {
        if (Uses(w, c, pool) <= 0) return false;
        if (ForkCheat.NoCost(c)) return true;
        if (BardFeat(w, c, pool)) CreatureRules.AdjustFeatUses(w, c, NwRules.FeatBardSongs, -1);
        else c.Locals.Ints[UsedLocal + pool] = c.Locals.Ints.GetValueOrDefault(UsedLocal + pool) + 1;
        return true;
    }

    static bool HasKind(World w, Creature c, int kind) => FeatBonus(w, c, kind) is { Has: true };

    /// <summary>The fork_songfeat rows of the kind the creature has; <paramref name="song"/> (a fork_song row, -1 any) filters the rows whose optional Songs column (fork_song row numbers split by , or |) names songs.</summary>
    static (bool Has, int Bonus) FeatBonus(World w, Creature c, int kind, int song = -1)
    {
        var t = w.Resources.TwoDA(FeatTable);
        bool has = false; int bonus = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Kind", 0) != kind || t.GetInt(r, "Feat", -1) is not (>= 0 and var f) || !CreatureRules.HasFeat(w, c, f, ignoreUses: true)) continue;
            if (song >= 0 && (t.Get(r, "Songs") ?? "") is { Length: > 0 } list && list != "****"
                && !list.Split(',', '|', ' ').Any(x => int.TryParse(x, out int n) ? n == song : x.Equals(LabelOf(w, song), StringComparison.OrdinalIgnoreCase))) continue;
            has = true; bonus += t.GetInt(r, "Bonus", 0);
        }
        return (has, bonus);
    }

    public const string HarmonizeLocal = "OW_HARMONIZE";
    static int Harmony(Creature c) => c.Locals.Ints.GetValueOrDefault(HarmonizeLocal);

    static bool Silent(Creature c) => c.Effects.Any(e => e.Type == CombatK.EffectSilence);
    static bool Deaf(Creature c) => c.Effects.Any(e => e.Type == CombatK.EffectDeaf);

    /// <summary>Whether the singer may sing the song (feat, song level, Perform ranks); not uses.</summary>
    public static bool Knows(World w, Creature c, int row)
    {
        var t = w.Resources.TwoDA(SongTable);
        if (row < 0 || row >= t.RowCount || (t.Get(row, "Label") ?? "") is "" or "****") return false;
        if (t.GetInt(row, "Feat", -1) is >= 0 and var feat && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return false;
        if ((t.Get(row, "Skill") ?? "").Trim() is { Length: > 0 } skill && skill != "****"
            && (ForkTemplates.SkillRow(w, skill) is not (>= 0 and var s) || CreatureRules.SkillRank(w, c, s) < t.GetInt(row, "Rank", 0))) return false;
        if (Free(w, row)) return ForkRaceGaps.Tabletop(w);
        if (Level(w, c, PoolOf(w, row)) < Math.Max(1, t.GetInt(row, "Level", 1))) return false;
        return CreatureRules.SkillRank(w, c, SkillPerform, baseOnly: true) >= t.GetInt(row, "Perform", 0);
    }

    /// <summary>The row with that Label (-1: none): the way to name a song, row numbers move as lines add theirs.</summary>
    public static int RowOf(World w, string label)
    {
        var t = w.Resources.TwoDA(SongTable);
        label = label.Trim();
        for (int r = 0; r < t.RowCount; r++)
            if (label.Length > 0 && (t.Get(r, "Label") ?? "").Trim().Equals(label, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    static string LabelOf(World w, int row) => (w.Resources.TwoDA(SongTable).Get(row, "Label") ?? "").Trim();

    /// <summary>
    /// Request 740: a performance without daily uses (the former second reading of fork_song, request 610): Pool NONE, or no
    /// Pool named by a row that has Skill or Mode, or by a table without the column. Tabletop rules, concentration unless
    /// Concentrate is 0.
    /// </summary>
    public static bool Free(World w, int row)
    {
        var t = w.Resources.TwoDA(SongTable);
        if (t.ColumnIndex("Pool") < 0) return true;
        string pool = (t.Get(row, "Pool") ?? "").Trim();
        if (pool.Equals("NONE", StringComparison.OrdinalIgnoreCase)) return true;
        bool Set(string column) => (t.Get(row, column) ?? "").Trim() is { Length: > 0 } v && v != "****";
        return pool is "" or "****" && (Set("Skill") || Set("Mode"));
    }

    static bool Concentrates(World w, int row) => w.Resources.TwoDA(SongTable).GetInt(row, "Concentrate", Free(w, row) ? 1 : 0) != 0;

    /// <summary>The creature string OW_SONG: the labels it performs now, '|' between (fork_auraeffect's Song column reads it).</summary>
    public static void Note(World w, Creature c)
    {
        var labels = string.Join('|', Songs(w, c).Select(s => LabelOf(w, s.Row)));
        if (labels.Length == 0) { if (!c.Locals.Strings.Remove(ForkSong.Local)) return; }
        else c.Locals.Strings[ForkSong.Local] = labels;
        c.Locals.Touch(ForkSong.Local);
    }

    /// <summary>Starts the song (see the class summary). Returns Started or a reason it didn't.</summary>
    public static int Start(World w, Creature c, int row)
    {
        var t = w.Resources.TwoDA(SongTable);
        if (c.IsDead || row < 0 || row >= t.RowCount || (t.Get(row, "Label") ?? "") is "" or "****") return NoSong;
        if (Playing(w, c, row)) return AlreadyPlaying;
        if (!Knows(w, c, row)) return NotAble;
        if (Silent(c)) return Silenced;
        string pool = PoolOf(w, row);
        int cost = Math.Max(1, t.GetInt(row, "Cost", 1));   // request 456, 3: uses one start spends
        bool free = Free(w, row);
        if (!free && Uses(w, c, pool) < cost) return NoUses;
        bool second = Songs(w, c).Count == 1;   // request 456: the quick prelude starts a second song while one plays (CAr), not the first
        // request 664 (Greater Harmonize): OW_HARMONIZE 1 or 2 makes starting a move action
        TurnEconomy.Note(w, c, second && HasKind(w, c, KindSubvocalize) ? TurnEconomy.Swift : Harmony(c) >= 1 ? TurnEconomy.Move : TurnEconomy.Standard);
        if (!free) for (int i = 0; i < cost; i++) Spend(w, c, pool);
        // A deaf bard has a 20% chance to fail when he tries to use bardic music (PHB p.30); the use is spent.
        if (Deaf(c) && (Percent?.Invoke() ?? Random.Shared.Next(1, 101)) <= 20) return DeafFailed;

        int most = HasKind(w, c, KindCombine) ? 2 : 1;
        while (Songs(w, c).Count >= most) Stop(w, c, Songs(w, c)[0].Row, ReasonReplaced);
        var list = Of(w).Playing.TryGetValue(c.Id, out var l) ? l : Of(w).Playing[c.Id] = new List<Song>();
        int level = Level(w, c, pool), rounds = t.GetInt(row, "Rounds", 0);
        var song = new Song
        {
            Row = row, Level = level, Next = w.Time + Round,
            MaxRounds = rounds < 0 ? level : rounds,
            Linger = Math.Max(0, t.GetInt(row, "Linger", 0) + FeatBonus(w, c, KindLinger, row).Bonus),
            Concentrate = Concentrates(w, row),
            Script = (t.Get(row, "Script") ?? "") is var s && s != "****" ? s.ToLowerInvariant() : "",
        };
        list.Add(song);
        Note(w, c);
        Run(w, c, song, EventStart);
        Changed?.Invoke(w, c);
        return Started;
    }

    /// <summary>Stops the song (row -1: all). False when it doesn't play.</summary>
    public static bool Stop(World w, Creature c, int row = -1, int reason = ReasonWord)
    {
        if (!Of(w).Playing.TryGetValue(c.Id, out var list)) return false;
        var ending = list.Where(s => row < 0 || s.Row == row).ToList();
        if (ending.Count == 0) return false;
        foreach (var s in ending)
        {
            list.Remove(s);
            Run(w, c, s, EventStop);
            NwnxEvent.Begin(w, StopEvent, c)?.Add("ROW", s.Row).Add("REASON", reason).Fire();
            if (c.IsPC && reason is ReasonCast or ReasonSilenced or ReasonHelpless or ReasonCheck)
                w.Output?.SendMessage(c, "你的歌声停了。");
            uint id = c.Id; var song = s;
            void Fade()
            {
                if (w.Get(id) is Creature singer && !Playing(w, singer, song.Row)) Run(w, singer, song, EventLingerEnd);
                ForkTaggedEffects.RemoveEverywhere(w, id, TagPrefix + song.Row);
            }
            if (s.Linger > 0) w.After(s.Linger * Round, Fade); else Fade();
        }
        if (list.Count == 0) Of(w).Playing.Remove(c.Id);
        Note(w, c);
        Changed?.Invoke(w, c);
        return true;
    }

    /// <summary>The refrain of a playing song: a swift action and one more use. Returns Started or a reason it didn't.</summary>
    public static int Refrain(World w, Creature c, int row)
    {
        if (Songs(w, c).FirstOrDefault(s => s.Row == row) is not { } song) return NoSong;
        if (w.Resources.TwoDA(SongTable).GetInt(row, "Refrain", 0) == 0) return NotAble;
        if (TurnEconomy.Used(c, TurnEconomy.Swift)) return NotAble;
        if (!Spend(w, c, PoolOf(w, row))) return NoUses;
        TurnEconomy.Note(w, c, TurnEconomy.Swift);
        Run(w, c, song, EventRefrain);
        return Started;
    }

    /// <summary>Whether the listener hears the singer's song: in range, the same area, neither silenced, the listener not deaf.</summary>
    public static bool Hears(World w, Creature singer, GameObject listener, int row)
    {
        if (!Playing(w, singer, row) || Silent(singer)) return false;
        if (listener == singer) return true;
        if (listener.Area != singer.Area || singer.Area == null) return false;
        if (listener is Creature lc && (Deaf(lc) || Silent(lc) || lc.IsDead)) return false;
        int feet = w.Resources.TwoDA(SongTable).GetInt(row, "Range", 0);
        float meters = (feet > 0 ? feet : 30) * 0.3048f;
        return Vector2.Distance(new(singer.Position.X, singer.Position.Y), new(listener.Position.X, listener.Position.Y)) <= meters;
    }

    static void Run(World w, Creature c, Song s, int ev)
    {
        if (s.Script.Length == 0) return;
        c.Locals.Ints[EventLocal] = ev;
        c.Locals.Ints[RowLocal] = s.Row;
        c.Locals.Strings[LabelLocal] = LabelOf(w, s.Row);
        c.Locals.Ints[LevelLocal] = s.Level;
        c.Locals.Ints[RoundLocal] = s.Round;
        w.Scripts?.Run(s.Script, c.Id, new Scripting.EventContext());
    }

    /// <summary>
    /// Request 456 item 26: a song the engine itself casts as a feat (the original bard songs, a war chanter's) is a row of
    /// fork_song.2da with its spell in the optional Spell column. Casting it asks the performance checks around it (kind 2; a
    /// failure loses it) and then counts as playing that row for as long as the row says (its Rounds, Concentrate, a hit, silence,
    /// another song), and runs the row's Script with OW_SONG_EVENT 1 at the start, 2 each round and 3 at the stop (tabletop rules only), without spending a use or an action the cast does not already: the spell's own script does the work. False:
    /// the performance was disrupted, the cast is lost.
    /// </summary>
    public static bool Performs(World w, Creature c, int spell)
    {
        var t = w.Resources.TwoDA(SongTable);
        int row = -1;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell && (t.Get(r, "Label") ?? "") is not ("" or "****")) { row = r; break; }
        if (row < 0 || !ForkClassRules.Pnp(w)) return true;   // request 456 item 49: under classic rules a song is just its spell
        if (Silent(c)) return false;
        if (ForkInterference.Check(w, c, ForkInterference.KindPerform, spell)) return false;
        if (Playing(w, c, row)) return true;
        int most = HasKind(w, c, KindCombine) ? 2 : 1;
        while (Songs(w, c).Count >= most) Stop(w, c, Songs(w, c)[0].Row, ReasonReplaced);
        var list = Of(w).Playing.TryGetValue(c.Id, out var l) ? l : Of(w).Playing[c.Id] = new List<Song>();
        string pool = PoolOf(w, row);
        int level = Level(w, c, pool), rounds = t.GetInt(row, "Rounds", 0);
        list.Add(new Song
        {
            Row = row, Level = level, Next = w.Time + Round,
            MaxRounds = rounds < 0 ? level : rounds,
            Linger = Math.Max(0, t.GetInt(row, "Linger", 0) + FeatBonus(w, c, KindLinger, row).Bonus),
            Concentrate = t.GetInt(row, "Concentrate", 0) != 0,
            Script = (t.Get(row, "Script") ?? "") is var script && script != "****" ? script.ToLowerInvariant() : "",
        });
        Note(w, c);
        Run(w, c, list[^1], EventStart);
        Changed?.Invoke(w, c);
        return true;
    }

    /// <summary>The creature starts casting a spell from a slot (CastSpellAction): a singer can't cast and sing.</summary>
    public static void Casting(World w, Creature c)
    {
        if (Songs(w, c).Count > 0) Stop(w, c, -1, ReasonCast);
    }

    /// <summary>A hit landed on the creature: a Concentration check (DC 10 + damage) keeps each concentration song up.</summary>
    public static void TookDamage(World w, Creature c, int damage)
    {
        if (damage <= 0 || !Of(w).Playing.TryGetValue(c.Id, out var list)) return;
        foreach (var s in list.Where(s => s.Concentrate).ToList())
            if (!CreatureRules.SkillCheck(w, c, SkillConcentration, Math.Max(1, Ruleset.Int(w, "CONCENTRATION_BASE_DC", 10) + damage)))
                Stop(w, c, s.Row, ReasonCheck);
    }

    /// <summary>Once a second (SpellSystem): stops what can't go on and runs each round.</summary>
    public static void Poll(World w)
    {
        var st = Of(w);
        foreach (var (id, list) in st.Playing.ToList())
        {
            if (w.Get(id) is not Creature c) { st.Playing.Remove(id); continue; }
            if (c.IsDead) { Stop(w, c, -1, ReasonDead); continue; }
            if (Silent(c)) { Stop(w, c, -1, ReasonSilenced); continue; }
            if (c.Effects.Any(e => e.Type is NwRules.EffectParalyze or NwRules.EffectStunned or NwRules.EffectSleep or NwRules.EffectPetrify))
            { Stop(w, c, -1, ReasonHelpless); continue; }
            bool paid = false;
            foreach (var s in list.ToList())
            {
                if (w.Time < s.Next || !list.Contains(s)) continue;
                s.Next += Round;
                s.Round++;
                if (s.MaxRounds > 0 && s.Round > s.MaxRounds) { Stop(w, c, s.Row, ReasonRounds); continue; }
                // Combine songs: one standard action keeps both up.
                if (s.Concentrate && !paid) { TurnEconomy.Note(w, c, Harmony(c) >= 2 ? TurnEconomy.Move : TurnEconomy.Standard); paid = true; }
                Run(w, c, s, EventRound);
            }
        }
    }
}
