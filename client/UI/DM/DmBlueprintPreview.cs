using System.Linq;
using Godot;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Rendering;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.Views;
using OpenWinter.Content;
using OpenWinter.Net;

namespace OpenWinter.Client.UI.DM;

/// <summary>
/// One blueprint's own model, drawn in a small 3D viewport so the DM can see what a thing looks
/// like before spawning it. Items go through <see cref="PartBasedBuilder.GroundItem"/> — the very
/// model the original shows when the item lies on the floor — and placeables through their
/// placeables.2da model, so what the preview shows is what the world will draw.
///
/// The viewport is only rendered while it is on screen (WhenParentVisible), and the camera frames
/// the model from its own bounding box — each axis on its own, so a long dragon and a thin door both
/// fill the box instead of being pushed back by their diagonal.
///
/// A blueprint that gives light (an item's Light property, a brazier's placeables.2da LightColor, a
/// creature's own glow) also gets a lamp here: the colour is the original's, the reach is the model's.
/// </summary>
public partial class DmBlueprintPreview : VBoxContainer
{
    public static readonly Vector2 Preferred = new(300, 250);

    /// <summary>The item colours, in ItemVisual.Colors order (the UTI field names).</summary>
    static readonly string[] ColorFields = { "Cloth1Color", "Cloth2Color", "Leather1Color", "Leather2Color", "Metal1Color", "Metal2Color" };

    /// <summary>Armour part fields in ItemVisual.ArmorParts order (body part order, then robe).</summary>
    static readonly string[] ArmorPartFields =
    {
        "", "ArmorPart_Neck", "ArmorPart_Torso", "ArmorPart_Pelvis", "ArmorPart_Belt",
        "ArmorPart_RShoul", "ArmorPart_LShoul", "ArmorPart_RBicep", "ArmorPart_LBicep", "ArmorPart_RFArm",
        "ArmorPart_LFArm", "ArmorPart_RHand", "ArmorPart_LHand", "ArmorPart_RThigh", "ArmorPart_LThigh",
        "ArmorPart_RShin", "ArmorPart_LShin", "ArmorPart_RFoot", "ArmorPart_LFoot", "ArmorPart_Robe",
    };

    /// <summary>The backdrop colour; no caption lines; a slow turn (the workshop's display stand uses these).</summary>
    public Color Backdrop = new(0.05f, 0.055f, 0.065f);
    public bool Bare, Spin;
    public bool HasModel => _pivot.GetChildCount() > 0;

    ClientContent _content = null!;
    SubViewportContainer _frame = null!;
    SubViewport _viewport = null!;
    Node3D _space = null!;
    Node3D _pivot = null!;
    Camera3D _camera = null!;
    Label _caption = null!;
    Label _measure = null!;
    Label _stats = null!;
    /// <summary>生物另用角色建立那個預覽（真正的 CreatureView：待機動畫、手持物、依骨架取景、可拖曳轉動）。</summary>
    PanelContainer _creatureBox = null!;
    CharGen.CreaturePreview _creature = null!;
    OmniLight3D? _lamp;
    string _shown = "";

    public static DmBlueprintPreview Make(ClientContent content)
    {
        var p = new DmBlueprintPreview { SizeFlagsVertical = SizeFlags.ExpandFill };
        p._content = content;
        return p;
    }

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 4);

        _frame = new SubViewportContainer
        {
            Stretch = true,
            CustomMinimumSize = Preferred,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_frame);

        _viewport = new SubViewport
        {
            OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenParentVisible,
            HandleInputLocally = false,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        _frame.AddChild(_viewport);

        _viewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = Backdrop,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.62f, 0.64f, 0.7f),
                AmbientLightEnergy = 0.9f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
            },
        });

        Lamp(1.5f, -34, 40, 0, new Color(1f, 0.96f, 0.9f));
        Lamp(0.55f, -12, -145, 0, new Color(0.72f, 0.8f, 1f));
        Lamp(0.7f, -22, 160, 0, new Color(0.92f, 0.84f, 1f));

        // Aurora models are Z-up; the space node turns them upright for Godot.
        _space = new Node3D { RotationDegrees = new Vector3(-90, 0, 0) };
        _viewport.AddChild(_space);
        _pivot = new Node3D();
        _space.AddChild(_pivot);
        _camera = new Camera3D { Fov = 30, Current = true };
        _space.AddChild(_camera);

        _creatureBox = new PanelContainer { CustomMinimumSize = Preferred, SizeFlagsVertical = SizeFlags.ExpandFill, Visible = false };
        _creatureBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.05f, 0.055f, 0.065f) });
        _creature = new CharGen.CreaturePreview { Content = _content, Interactive = true, SizeFlagsVertical = SizeFlags.ExpandFill };
        _creatureBox.AddChild(_creature);
        AddChild(_creatureBox);

        _caption = UiTheme.Label("", 13, UiTheme.Text);
        _caption.ClipText = true;
        AddChild(_caption);
        _measure = UiTheme.Label("", 12, UiTheme.Muted);
        AddChild(_measure);
        _stats = UiTheme.Label("", 13, UiTheme.Text);
        _stats.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _stats.CustomMinimumSize = new Vector2(Preferred.X, 0);
        AddChild(_stats);
        _caption.Visible = _measure.Visible = _stats.Visible = !Bare;
        if (Bare) _frame.CustomMinimumSize = Vector2.Zero;
    }

    public override void _Process(double delta)
    {
        if (Spin && IsVisibleInTree()) _pivot.RotateZ((float)delta * 0.5f);
    }

    void Lamp(float energy, float x, float y, float z, Color color) =>
        _viewport.AddChild(new DirectionalLight3D
        {
            LightEnergy = energy,
            LightColor = color,
            RotationDegrees = new Vector3(x, y, z),
            ShadowEnabled = energy > 1f,
        });

    /// <summary>Shows one blueprint. Re-showing what is already shown does nothing.</summary>
    public void Show(string kind, string resref, string name = "")
    {
        string key = kind + "|" + resref;
        if (key == _shown) return;
        _shown = key;
        Clear();
        string shown = name.Length > 0 ? name : resref;
        _caption.Text = $"{shown}  ({resref})";
        _stats.Text = DmBlueprintStats.Describe(_content, kind, resref);

        bool creature = kind == "creature";
        _frame.Visible = !creature;
        _creatureBox.Visible = creature;
        if (creature)
        {
            if (DmCreatureLook.FromUtc(_content, resref) is { } look)
            {
                _creature.Show(look);
                _measure.Text = UiLanguage.T("拖曳轉動，滾輪拉近臉部");
            }
            else
            {
                _creatureBox.Visible = false;
                _measure.Text = UiLanguage.T("這個生物藍圖沒有外觀");
            }
            return;
        }

        var (data, glow) = CachedModelOf(kind, resref);
        if (data is null)
        {
            _measure.Text = kind switch
            {
                "item" => "這個物品藍圖沒有模型",
                "placeable" => "這個可放置物藍圖沒有模型",
                _ => "",
            };
            return;
        }

        Node3D root = ModelBuilder.BuildStatic(data, _content.Materials, shareMeshes: false).Root;
        // 可放置物立在地上：轉 30° 再從斜上方看（3/4 視角），寶箱、門、雕像才看得出前面與立體感。
        // 物品是掉在地上的平放模型，維持從正上方看。
        bool standing = kind == "placeable";
        if (standing)
        {
            var turn = new Node3D { Rotation = new Vector3(0, 0, Mathf.DegToRad(-30)) };
            turn.AddChild(root);
            root = turn;
        }
        _pivot.AddChild(root);
        if (glow is { } lit) _pivot.AddChild(Lamp(lit));
        Frame(root, standing);
    }

    /// <summary>A placeable by its placeables.2da row alone (a rune circle has no blueprint).</summary>
    public void ShowPlaceable(int appearance)
    {
        Clear();
        _frame.Visible = true;
        _creatureBox.Visible = false;
        string model = _content.Resources.TwoDA("placeables").Get(appearance, "ModelName");
        if (string.IsNullOrEmpty(model) || _content.Models.Get(model) is not { } data) return;
        var turn = new Node3D { Rotation = new Vector3(0, 0, Mathf.DegToRad(-30)) };
        turn.AddChild(ModelBuilder.BuildStatic(data, _content.Materials, shareMeshes: false).Root);
        _pivot.AddChild(turn);
        Frame(turn, standing: true);
    }

    /// <summary>A creature by its look alone (no blueprint), e.g. an appearance.2da row.</summary>
    public void ShowLook(Appearance look, string key, bool standing = false)
    {
        if (key == _shown) return;
        Clear();
        _shown = key;
        if (PartBasedBuilder.Build(look, _content) is not { } data) return;
        var built = ModelBuilder.BuildStatic(data, _content.Materials, shareMeshes: false);
        _pivot.AddChild(built.Root);
        Frame(built.Root, standing);
    }

    public void Clear()
    {
        foreach (var child in _pivot.GetChildren())
        {
            _pivot.RemoveChild(child);
            child.QueueFree();
        }
        _lamp = null;
        _shown = "";
        if (_stats != null) _stats.Text = "";
    }

    // ------------------------------------------------------------------ 藍圖 → 模型

    /// <summary>Blueprints already read this session (GFF, 2DA lookups, model parse): clicking back and forth in the
    /// palette, or showing the same blueprint in the board and the creator, does not read it twice.</summary>
    static readonly Dictionary<string, (ModelData? Model, Color? Glow)> Cache = new();

    (ModelData? Model, Color? Glow) CachedModelOf(string kind, string resref)
    {
        string key = kind + "|" + resref;
        if (Cache.TryGetValue(key, out var hit)) return hit;
        var made = ModelOf(kind, resref);
        if (Cache.Count >= 48) Cache.Clear();
        Cache[key] = made;
        return made;
    }

    /// <summary>The blueprint's model, and the colour of the light it gives off when it gives any.</summary>
    (ModelData? Model, Color? Glow) ModelOf(string kind, string resref)
    {
        switch (kind)
        {
            case "item":
                if (_content.Resources.ReadGff(resref, ResType.Uti) is not { } uti) return (null, null);
                var visual = VisualOf(uti);
                return (PartBasedBuilder.GroundItem(visual, _content), LightOf(visual));

            case "placeable":
                if (_content.Resources.ReadGff(resref, ResType.Utp) is not { } utp) return (null, null);
                int appearance = (int)utp.GetInt("Appearance");
                string model = _content.Resources.TwoDA("placeables").Get(appearance, "ModelName");
                return string.IsNullOrEmpty(model)
                    ? (null, null)
                    : (_content.Models.Get(model), PlaceableLight(appearance));

            default:
                return (null, null);
        }
    }

    /// <summary>The colour of an item's Light property — the same one the original draws under a dropped torch.</summary>
    Color? LightOf(ItemVisual visual) =>
        visual.LightColor == ItemVisual.NoLight
            ? null
            : CreatureLight.FromProperty(visual.LightColor, visual.LightRow, _content)?.Color;

    /// <summary>A brazier's own light: placeables.2da LightColor is a lightcolor.2da row (same as the world's).</summary>
    Color? PlaceableLight(int appearance)
    {
        var table = _content.Resources.TwoDA("placeables");
        if (table.IsEmpty(appearance, "LightColor")) return null;
        var colors = _content.Resources.TwoDA("lightcolor");
        int row = table.GetInt(appearance, "LightColor");
        var c = new Color(colors.GetFloat(row, "RED"), colors.GetFloat(row, "GREEN"), colors.GetFloat(row, "BLUE"));
        return c.R + c.G + c.B < 0.01f ? null : c;
    }

    /// <summary>A lamp at the model's centre. Its reach is set in <see cref="Frame"/> to the model's own size,
    /// because a torch's real 13 m radius would wash out a preview scaled down to 300 px.</summary>
    OmniLight3D Lamp(Color color) => _lamp = new OmniLight3D
    {
        LightColor = color,
        LightEnergy = 1.6f,
        OmniAttenuation = 1.4f,
        ShadowEnabled = false,
    };

    /// <summary>The ItemVisual the ground model is built from (the same fields the server reads).</summary>
    public static ItemVisual VisualOf(GffStruct uti)
    {
        var light = LightProperty(uti);
        return new()
        {
            Slot = 0,
            BaseItem = (int)uti.GetInt("BaseItem"),
            ModelParts = new[]
            {
                (ushort)uti.GetInt("ModelPart1"), (ushort)uti.GetInt("ModelPart2"), (ushort)uti.GetInt("ModelPart3"),
            },
            Colors = ColorFields.Select(f => (byte)uti.GetInt(f)).ToArray(),
            ArmorParts = ArmorPartFields.Select(f => f.Length == 0 ? (ushort)0 : (ushort)uti.GetInt(f)).ToArray(),
            LightColor = light is { } lit ? (byte)lit.Color : ItemVisual.NoLight,
            LightLevel = light is { } level ? (byte)Math.Clamp(level.Level, 0, 126) : (byte)0,
        };
    }

    /// <summary>itempropdef.2da's Light row (ITEM_PROPERTY_LIGHT), carried by a UTI's PropertiesList.</summary>
    const int PropertyLight = 44;

    /// <summary>A item blueprint's Light property: Param1Value is the iprp_color row, CostValue the iprp_lightcost row.</summary>
    static (int Color, int Level)? LightProperty(GffStruct uti)
    {
        foreach (var p in uti.GetList("PropertiesList"))
        {
            if ((int)p.GetInt("PropertyName") != PropertyLight) continue;
            int color = (int)p.GetInt("Param1Value");
            if (color is < 0 or >= ItemVisual.NoLight) continue;
            return (color, (int)p.GetInt("CostValue"));
        }
        return null;
    }

    /// <summary>The ItemVisual of an item blueprint by resref, or null when the file is not there.</summary>
    public static ItemVisual? VisualOf(ClientContent content, string resref)
    {
        if (resref.Length == 0) return null;
        return content.Resources.ReadGff(resref, ResType.Uti) is { } uti ? VisualOf(uti) : null;
    }

    // ------------------------------------------------------------------ 取景

    void Frame(Node3D root, bool standing = false)
    {
        Aabb? box = null;
        Collect(root, Transform3D.Identity, ref box);
        if (box is not { } b || b.Size.LengthSquared() < 1e-8f)
        {
            if (_lamp != null) _lamp.OmniRange = 2f;
            _camera.Position = new Vector3(0, 0.35f, 1.8f);
            _camera.LookAt(Vector3.Zero);
            _measure.Text = "";
            return;
        }

        // A turning stand turns about the model's middle, not its own origin (a sword's grip), or it swings out of the frame.
        if (Spin) { _pivot.Position = Vector3.Zero; root.Position -= b.GetCenter(); }
        else _pivot.Position = -b.GetCenter();
        var size = b.Size;

        // Fit each axis on its own. Taking the diagonal — what this used to do — pushes a long model back by
        // its length even though the length is the part the camera shows head-on, so a dragon came out smaller
        // than a dagger. The viewport is Preferred-sized, so the aspect is known before it is laid out.
        float aspect = Preferred.X / Preferred.Y;
        float tanV = Mathf.Tan(Mathf.DegToRad(_camera.Fov * 0.5f));
        float tanH = tanV * aspect;
        float fitX = size.X * 0.5f / tanH;
        float fitY = size.Y * 0.5f / tanV;
        float fitZ = size.Z * 0.5f / tanV * 0.6f;   // along the view axis: a nudge, not the framing
        float dist = Mathf.Max(Mathf.Max(fitX, fitY), fitZ) * 1.18f;
        dist = Mathf.Max(dist, 0.01f);

        if (standing)
        {
            // 這個空間 Z 朝上、-Y 朝鏡頭：仰角 32°、距離用對角線，轉過的模型不論哪個角都放得下。
            float reach = size.Length() * 0.5f / Mathf.Min(tanV, tanH) * 1.05f;
            float elevation = Mathf.DegToRad(32);
            _camera.Position = new Vector3(0, -reach * Mathf.Cos(elevation), reach * Mathf.Sin(elevation));
        }
        else
            _camera.Position = new Vector3(0, size.Y * 0.22f, dist);
        _camera.LookAt(Vector3.Zero);
        if (_lamp != null) _lamp.OmniRange = Mathf.Max(Mathf.Max(size.X, size.Y), 0.01f) * 2.4f;
        _measure.Text = UiLanguage.F("{0:0.00} × {1:0.00} × {2:0.00}（模型座標，公尺）", size.X, size.Y, size.Z);
    }

    static void Collect(Node3D node, Transform3D parent, ref Aabb? all)
    {
        var here = parent * node.Transform;
        if (node is MeshInstance3D { Mesh: not null } mesh)
        {
            var box = here * mesh.GetAabb();
            all = all is { } have ? have.Merge(box) : box;
        }
        foreach (var child in node.GetChildren())
            if (child is Node3D child3) Collect(child3, here, ref all);
    }
}
