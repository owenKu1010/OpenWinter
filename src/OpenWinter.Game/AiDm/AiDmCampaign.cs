namespace OpenWinter.Game.AiDm;

/// <summary>
/// What the Dungeon Master knows about its own campaign, beyond the few lines a call can carry: facts it has said
/// aloud, the people it plays, threads it has opened, clocks running in the background and the summaries of what
/// happened. Plain data in a field of <see cref="AiDmSystem"/>, so it is kept with the saved game.
/// </summary>
public sealed class AiDmCampaign
{
    public const int MaxFacts = 80, MaxPeople = 60, MaxThreads = 30, MaxClocks = 12, MaxSummaries = 30, MaxText = 300;

    public sealed class Person { public string Name = "", Notes = ""; public int Touched; }
    public sealed class Thread { public string Id = "", Text = ""; public bool Open = true; public int Touched; }
    public sealed class Clock { public string Id = "", Text = ""; public double Due; public bool Fired; }

    /// <summary>What the table agreed before play (session zero): the kind of game the player wants and what to keep out of it.</summary>
    public sealed class Agreement
    {
        /// <summary>The questions were put to the player; answered or skipped.</summary>
        public bool Asked, Done;
        public string Style = "", Tone = "", Difficulty = "normal", Background = "";
        public List<string> Avoid = [];

        public IEnumerable<string> Lines()
        {
            if (Style.Length > 0) yield return "The player wants: " + Style;
            if (Tone.Length > 0) yield return "Tone: " + Tone;
            if (Difficulty != "normal") yield return "Difficulty: " + Difficulty;
            if (Background.Length > 0) yield return "The player's character: " + Background;
            if (Avoid.Count > 0) yield return "NEVER bring into the game, not even in passing (the player's own limits): " + string.Join("; ", Avoid);
        }
    }

    public const int MaxAvoid = 12, MaxCompanions = 8;

    public Agreement Pact = new();
    /// <summary>The party's AI companions by name: who they are, how they talk, what they want, what they will not do.</summary>
    public Dictionary<string, string> Companions = new();

    public void SetCompanion(string name, string persona)
    {
        name = name.Trim();
        if (name.Length == 0 || !Companions.ContainsKey(name) && Companions.Count >= MaxCompanions) return;
        Companions[name] = Cut(persona);
    }

    /// <summary>Things established in play that must stay true, oldest first.</summary>
    public List<string> Facts = [];
    public List<Person> People = [];
    public List<Thread> Threads = [];
    public List<Clock> Clocks = [];
    /// <summary>What happened, in the players' language, oldest first; the last one is the recap a returning player reads.</summary>
    public List<string> Summaries = [];
    /// <summary>Counts every note, so the newest can be told from the oldest.</summary>
    public int Stamp;
    /// <summary>Calls answered since the last summary was written.</summary>
    public int SinceSummary;

    static string Cut(string s) => (s = s.Trim()).Length > MaxText ? s[..MaxText] : s;

    public void Fact(string text)
    {
        text = Cut(text);
        if (text.Length == 0 || Facts.Contains(text)) return;
        Facts.Add(text);
        if (Facts.Count > MaxFacts) Facts.RemoveAt(0);
    }

    /// <summary>Writes or replaces what is known of a person. The one not touched for longest goes when the list is full.</summary>
    public void SetPerson(string name, string notes)
    {
        name = name.Trim();
        if (name.Length == 0) return;
        var p = People.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (p == null)
        {
            if (People.Count >= MaxPeople) People.Remove(People.MinBy(x => x.Touched)!);
            People.Add(p = new Person { Name = name });
        }
        p.Notes = Cut(notes);
        p.Touched = ++Stamp;
    }

    public void SetThread(string id, string text, bool open)
    {
        id = id.Trim();
        if (id.Length == 0) return;
        var t = Threads.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (t == null)
        {
            if (Threads.Count >= MaxThreads) Threads.Remove(Threads.Where(x => !x.Open).DefaultIfEmpty(Threads[0]).MinBy(x => x.Touched)!);
            Threads.Add(t = new Thread { Id = id });
        }
        if (text.Trim().Length > 0) t.Text = Cut(text);
        t.Open = open;
        t.Touched = ++Stamp;
    }

    /// <summary>Sets or moves a clock. False when there is no room for another.</summary>
    public bool SetClock(string id, string text, double due)
    {
        id = id.Trim();
        var c = Clocks.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (c == null)
        {
            Clocks.RemoveAll(x => x.Fired);
            if (id.Length == 0 || Clocks.Count >= MaxClocks) return false;
            Clocks.Add(c = new Clock { Id = id });
        }
        c.Text = Cut(text);
        c.Due = due;
        c.Fired = false;
        return true;
    }

    public void Summary(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        Summaries.Add(text.Length > 1200 ? text[..1200] : text);
        if (Summaries.Count > MaxSummaries) Summaries.RemoveAt(0);
        SinceSummary = 0;
    }

    /// <summary>
    /// The notes worth a place in this call's scene: the last summary, open threads, running clocks, the people who are
    /// here (by name) and then the ones last written about, and the newest facts. Held to <paramref name="max"/> lines.
    /// </summary>
    public List<string> Relevant(IEnumerable<string> namesHere, double gameHours, int max = 24)
    {
        var lines = new List<string>(Pact.Lines());
        if (Summaries.Count > 0) lines.Add("So far: " + Summaries[^1]);
        foreach (var t in Threads.Where(t => t.Open).OrderByDescending(t => t.Touched).Take(8)) lines.Add($"Open thread '{t.Id}': {t.Text}");
        foreach (var c in Clocks.Where(c => !c.Fired).OrderBy(c => c.Due))
            lines.Add($"Clock '{c.Id}' ({Math.Max(0, c.Due - gameHours):0.#} game hours left): {c.Text}");
        var here = namesHere.ToList();
        var people = People.Where(p => here.Any(n => n.Contains(p.Name, StringComparison.OrdinalIgnoreCase) || p.Name.Contains(n, StringComparison.OrdinalIgnoreCase)))
            .Concat(People.OrderByDescending(p => p.Touched)).Distinct().Take(6);
        foreach (var p in people) lines.Add($"About {p.Name}: {p.Notes}");
        foreach (string f in Facts.TakeLast(Math.Max(0, max - lines.Count))) lines.Add("Fact: " + f);
        return lines.Count > max ? lines.GetRange(0, max) : lines;
    }
}
