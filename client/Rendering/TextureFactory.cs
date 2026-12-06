using System.Collections.Concurrent;
using OpenWinter.Aurora.Textures;
using OpenWinter.Content;
using Godot;

namespace OpenWinter.Client.Rendering;

/// <summary>Turns decoded textures into GPU textures, cached by resref (and by palette colours for PLTs).</summary>
public sealed class TextureFactory
{
    public readonly TextureCache Source;
    readonly ConcurrentDictionary<string, Entry?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public sealed class Entry
    {
        public required Texture2D Texture;
        public required TextureData? Data;
        public bool HasAlpha => Data?.HasAlpha ?? false;
        public bool FlipV => Data?.FlipV ?? false;
        public TextureInfo Info => Data?.Info ?? new TextureInfo();
        /// <summary>Palette icons (iconplt): the part of the texture the item shows (<see cref="PltIcon.Canvas"/>: a
        /// 64x128 armour part shows as 64x96); null for other textures.</summary>
        public Vector2? Canvas;

        Texture2D? _cycle;
        bool _cycleTried;
        /// <summary>For a texture whose TXI says "proceduretype cycle": its numx by numy frames played one after
        /// another at the TXI's fps, each frame filling the whole 0..1 of the mesh's UVs. Null for any other texture.
        /// Meshes use this; emitters cut the sheet up themselves and keep <see cref="Texture"/>.</summary>
        public Texture2D? Cycle
        {
            get
            {
                if (_cycleTried) return _cycle;
                _cycleTried = true;
                var info = Info;
                int nx = Math.Max(1, info.NumX), ny = Math.Max(1, info.NumY), count = nx * ny;
                if (info.ProcedureType != 1 || count < 2 || count > 256 || info.Fps <= 0 || Texture.GetImage() is not { } sheet) return null;
                if (sheet.IsCompressed()) sheet.Decompress();
                sheet.ClearMipmaps();
                int w = sheet.GetWidth() / nx, h = sheet.GetHeight() / ny;
                if (w < 1 || h < 1) return null;
                var cycle = new AnimatedTexture { Frames = count, ResourceName = Texture.ResourceName };
                for (int i = 0; i < count; i++)
                {
                    // Frames run left to right, top row first; a texture stored bottom row first has its top row last.
                    int row = FlipV ? ny - 1 - i / nx : i / nx;
                    var frame = sheet.GetRegion(new Rect2I(i % nx * w, row * h, w, h));
                    frame.GenerateMipmaps();
                    cycle.SetFrameTexture(i, ImageTexture.CreateFromImage(frame));
                    cycle.SetFrameDuration(i, 1f / info.Fps);
                }
                return _cycle = cycle;
            }
        }
    }

    public TextureFactory(TextureCache source) { Source = source; }

    PltTinter? _iconTinter;

    public Entry? Get(string resref)
    {
        if (string.IsNullOrEmpty(resref)) return null;
        if (resref.StartsWith("iconplt:", StringComparison.Ordinal))
        {
            if (_cache.TryGetValue(resref, out var hit)) return hit;
            var parts = resref.Split(':');
            if (parts.Length != 3 || parts[2].Length != 20 || parts[2].Any(c => !Uri.IsHexDigit(c))) return null;
            // A layer whose PLT this client hasn't installed (a server-only override) stays missing: callers skip it.
            return (_iconTinter ??= new PltTinter(this)).Icon(resref, parts[1], System.Convert.FromHexString(parts[2])) ?? (_cache[resref] = null);
        }
        var found = _cache.GetOrAdd(resref, r =>
        {
            var data = Source.Get(r);
            if (data == null) return null;
            var image = ToImage(data);
            // The resref is kept as the resource name so materials can be matched by texture (ReplaceObjectTexture).
            return image == null ? null : new Entry { Texture = Named(ImageTexture.CreateFromImage(image), r), Data = data };
        });
        // 接口 336: a name no game resource answers may be one of the icons the client ships (tm_claws: Assets/ui/template).
        // Not cached here: the set shown follows the interface setting, which can change while playing.
        if (found == null && UI.Kit.PackIcons.Handles(resref) && UI.Kit.PackIcons.Get(resref) is { } shipped)
            return new Entry { Texture = shipped, Data = new TextureData { HasAlpha = true } };
        return found;
    }

    /// <summary>
    /// A normal map with its rows the way round the colour texture it goes with has them (<paramref name="flipV"/>: one
    /// texture matrix serves both); null when there is none.
    /// </summary>
    public Texture2D? Normal(string resref, bool flipV)
    {
        if (Get(resref) is not { Data: { } data } entry) return null;
        if (data.FlipV == flipV) return entry.Texture;
        return _cache.GetOrAdd($"nrm:{resref}", _ =>
        {
            Image? image;
            TextureData? flipped = TextureDecoder.FlipBc5(data);
            if (flipped != null) image = ToImage(flipped);
            else if ((image = ToImage(data)) != null)
            {
                if (image.IsCompressed()) image.Decompress();
                image.ClearMipmaps();
                image.FlipY();
                image.GenerateMipmaps();
            }
            return image == null ? null : new Entry { Texture = Named(ImageTexture.CreateFromImage(image), resref), Data = flipped ?? new TextureData { FlipV = flipV } };
        })?.Texture;
    }

    public static Image? ToImage(TextureData d)
    {
        var format = d.Format switch
        {
            TextureFormat.Rgba8 => Image.Format.Rgba8,
            TextureFormat.Rgb8 => Image.Format.Rgb8,
            TextureFormat.L8 => Image.Format.L8,
            TextureFormat.Dxt1 => Image.Format.Dxt1,
            TextureFormat.Dxt3 => Image.Format.Dxt3,
            TextureFormat.Bc5 => Image.Format.RgtcRg,
            _ => Image.Format.Dxt5,
        };
        try
        {
            var image = Image.CreateFromData(d.Width, d.Height, d.MipCount > 1, format, d.Data);
            if (!image.IsCompressed() && !image.HasMipmaps()) image.GenerateMipmaps();
            else if (image.IsCompressed() && !image.HasMipmaps())
            {
                image.Decompress();
                image.GenerateMipmaps();
            }
            return image;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Registers an already-built texture under a key (palette-tinted PLTs).</summary>
    public Entry Put(string key, Image image, bool hasAlpha, Vector2? canvas = null)
    {
        var entry = new Entry { Texture = Named(ImageTexture.CreateFromImage(image), key), Data = new TextureData { HasAlpha = hasAlpha }, Canvas = canvas };
        _cache[key] = entry;
        return entry;
    }

    static Texture2D Named(Texture2D texture, string name)
    {
        texture.ResourceName = name;
        return texture;
    }

    public Entry? Cached(string key) => _cache.TryGetValue(key, out var e) ? e : null;
}
