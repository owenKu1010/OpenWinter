using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The handbook's overview of the legendary locations (Complete Scoundrel, request 439): the nine places, what each asks for,
/// how it is taken up, how often, and what it gives. The text is a short account of the book's, in the player's language
/// (cn.tsv); the rules themselves are in fork_legendloc.2da. Opened from a handbook page (DialogPanel.HandbookPages) or by a script.
/// Each place can be travelled to from here in any module, and left again (request 763: legend-travel / legend-return; the
/// engine answers with legend-travel-state {inside, id, canTravel, why}).
/// </summary>
public partial class LegendBookWindow : UiTheme.Window
{
    public static LegendBookWindow? Instance { get; private set; }

    /// <summary>(title, value, requirement, activation, charge, power) as cn.tsv keys; the order is the book's.</summary>
    static readonly (string Title, string Value, string Need, string How, string Charge, string Power)[] Places =
    [
        ("Bussengeist Haunt", "1000 gp", "You carry a curse or ill fortune.", "Describe your trouble aloud at the haunt for at least 10 minutes; you must be able to speak.", "Anyone may use it, and several at once; each use must settle the ghosts bound here.", "The curse is lifted as by break enchantment, but a dark taint then gives -1 on attacks, saves and checks for 7 days and bars rerolls."),
        ("Champion's Crown", "1000 gp", "You won a great victory in the arena before the whole crowd, and climbed to the top platform (Climb DC 12).", "Soak in the crowd's praise for 1 minute.", "About three in a city at a time; win again after a year to take it anew.", "+2 on Diplomacy, gather information and Intimidate in that city, and its people are friendly toward you. Lasts one year."),
        ("Court of Thieves", "6000 gp", "You crossed the whole court to the Thieves' Throne.", "Take a trinket from the throne.", "Anyone may while its place is secret; once the place is common knowledge its power withers.", "A luck feat (its normal requirements apply). While you carry the trinket, your Charisma bonus counts double for attracting followers as a rogue or bard, and you may double the contracts you can take."),
        ("The Frog God's Fane", "2000 gp", "You found the fane and reached its inner court.", "Meditate on its secrets for at least 10 minutes, then make an Intelligence check (DC 15).", "Any number may; one who fails must raise Intelligence permanently before trying again.", "Skill Focus in a Knowledge skill of your choice, and you may use that skill as if trained. Permanent."),
        ("Heward's Hall", "5000 gp", "At least 10 ranks in a Perform skill, and a Perform check of DC 30 (no taking 10) in a public show at the hall.", "The place grants its gift as the show ends.", "Only one person each night.", "Skill Focus in the Perform skill you used (or a bardic feat if you already have it), and +2 on Craft checks with matching artist's tools for one year."),
        ("The Highest Spire", "3000 gp", "On the city's holiday, climb from the foundation to the top without magic.", "The first to finish gains the power at once (Climb DC 15 for the spiral way, DC 25 to stay on top).", "Once a champion is named, nobody else may gain it for a year.", "Skill Focus (Climb) or Agile Athlete. The champion also gets +2 on Diplomacy in that city and a 10% discount on trade for a year."),
        ("Iron Wyrm Vault", "3000 gp", "You got through the vault's defences.", "Hold an item from the vault as proof.", "Anyone who goes in and brings back proof.", "One of: Stealthy, Tactile Trapsmith, or Skill Focus in Disable Device, Hide, Move Silently, Open Lock or Search. Also +2 Diplomacy and gather information with thieves, -2 with guards and nobles. Permanent."),
        ("Olidammara's Shell", "1000 gp", "You hold at least one luck feat.", "Touch the shell and hold it for a round.", "Anyone may, but each try rolls 1d6: on a 1 the shell vanishes before you touch it.", "Five one-use luck rerolls, which fade after a number of days equal to two d6 multiplied."),
        ("Otyugh Hole", "3000 gp", "Character level 3 or higher.", "Live through a whole week inside the hole.", "Only one person a week; if many learn of it, its gift is cheapened and lost.", "One feat: Extend Rage, Iron Will, Menacing Demeanor or Skill Focus (Intimidate). Permanent."),
    ];

    const string StateKind = "legend-travel-state";

    /// <summary>Row ids of fork_legendloc.2da, in the order of <see cref="Places"/>.</summary>
    static readonly string[] Ids =
        ["bussengeist", "champions_crown", "court_of_thieves", "frog_gods_fane", "heward_hall", "highest_spire", "iron_wyrm", "olidammara_shell", "otyugh_hole"];

    /// <summary>The connection the travel buttons ask through; set once by Main.</summary>
    public static ClientSession? Session { get; set; }

    readonly Button[] _go = new Button[Ids.Length];
    readonly Label[] _why = new Label[Ids.Length];
    readonly bool[] _inside = new bool[Ids.Length];
    bool _travelling;

    public static LegendBookWindow Create()
    {
        var w = Create<LegendBookWindow>(UiLanguage.T("Legendary locations"), new Vector2(620, 640), "map");
        w.MinSize = new Vector2(460, 320);
        w.MaxSize = new Vector2(1100, 1300);
        w.AddResizeHandle();
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var list = Ui.VBox(Palette.Space3);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(list);
        w.Body.AddChild(scroll);
        var intro = Ui.Text(UiLanguage.T("Places made famous by what happened there. Travel to one from here in any module, meet what it asks, and it gives a lasting gift. Table-top rules only."), Ui.TextStyle.Small);
        intro.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        list.AddChild(intro);
        for (int i = 0; i < Places.Length; i++)
        {
            var p = Places[i];
            int at = i;
            list.AddChild(Ui.Section(p.Title));
            Row(list, "Worth", p.Value);
            Row(list, "Asks", p.Need);
            Row(list, "How", p.How);
            Row(list, "Who may", p.Charge);
            Row(list, "Gives", p.Power);
            var travel = Ui.HBox(Palette.Space2);
            w._go[i] = Ui.Button("Travel there", () => w.Go(at));
            w._go[i].Disabled = true;
            travel.AddChild(w._go[i]);
            w._why[i] = Ui.Text("", Ui.TextStyle.Caption, Palette.TextMuted);
            w._why[i].AutowrapMode = TextServer.AutowrapMode.WordSmart;
            w._why[i].SizeFlagsHorizontal = SizeFlags.ExpandFill;
            travel.AddChild(w._why[i]);
            list.AddChild(travel);
        }
        if (Session is { } session)
        {
            session.NotifyReceived += w.OnNotify;
            w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        }
        w.Visible = false;
        w.TreeExiting += () => { if (Instance == w) Instance = null; };
        Instance = w;
        return w;
    }

    void Go(int at)
    {
        if (_inside[at]) { Session?.Request("legend-return", new { }); }
        else { Session?.Request("legend-travel", new { id = Ids[at] }); }
        _travelling = true;
    }

    /// <summary>Asks the server again which places can be travelled to from where the character now stands.</summary>
    void Ask()
    {
        _travelling = false;
        foreach (var id in Ids) Session?.Request(StateKind, new { id });
    }

    void OnNotify(OpenWinter.Net.NotifyMessage m)
    {
        if (m.Kind != StateKind) return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        bool inside = d.TryGetProperty("inside", out var v) && v.ValueKind == JsonValueKind.True;
        bool can = d.TryGetProperty("canTravel", out var c) && c.ValueKind == JsonValueKind.True;
        string id = d.TryGetProperty("id", out var n) ? n.GetString() ?? "" : "";
        string why = d.TryGetProperty("why", out var r) ? r.GetString() ?? "" : "";
        int at = System.Array.IndexOf(Ids, id);
        // arriving somewhere or coming back closes the book; a refusal leaves it open with its reason
        if (_travelling && why is "" or "inside") { _travelling = false; Visible = false; return; }
        _travelling = false;
        // inside, the answer names the place the character is in: that row returns, the others wait
        if (inside)
        {
            for (int i = 0; i < Ids.Length; i++) Set(i, i == at, i == at, i == at ? "You are here." : "Return first.");
            return;
        }
        if (at >= 0) Set(at, false, can, can ? "" : WhyText(why));
    }

    void Set(int i, bool here, bool enabled, string note)
    {
        _inside[i] = here;
        _go[i].Text = UiLanguage.T(here ? "Return" : "Travel there");
        _go[i].Disabled = !enabled;
        _why[i].Text = note.Length > 0 ? UiLanguage.T(note) : "";
    }

    static string WhyText(string why) => why switch
    {
        "classic" => "Table-top rules only.",
        "unknown" => "This place is not available.",
        "dead" => "Not while you are dead.",
        "combat" => "Not during combat.",
        "enemies" => "Not with enemies nearby.",
        "forbidden" => "Travel is not allowed here.",
        "inside" => "Return first.",
        "not-inside" => "You are not in a legendary location.",
        _ => why,
    };

    static void Row(VBoxContainer list, string label, string text)
    {
        var row = Ui.HBox(Palette.Space2);
        var l = Ui.Text(UiLanguage.T(label), Ui.TextStyle.Caption, Palette.TextMuted);
        l.CustomMinimumSize = new Vector2(70, 0);
        l.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(l);
        var t = Ui.Text(UiLanguage.T(text), Ui.TextStyle.Body);
        t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        t.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(t);
        list.AddChild(row);
    }

    /// <summary>Opens the book under <paramref name="host"/> (made once).</summary>
    public static void Show(Node host)
    {
        if (Instance == null || !GodotObject.IsInstanceValid(Instance)) host.AddChild(Create());
        var w = Instance!;
        if (w.Position == Vector2.Zero) w.Position = ((w.GetViewportRect().Size - w.Size) / 2).Floor();
        w.Visible = true;
        w.MoveToFront();
        w.Ask();
    }
}
