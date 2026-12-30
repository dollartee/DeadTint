using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ValveKeyValue;
using ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.ResourceTypes;

namespace DeadTint.Core;

public sealed record Hero(string Id, string Name, string[] Models);

/// <summary>Reads the installed game and produces the override files for a pack.</summary>
public sealed partial class PackBuilder : IDisposable
{
    public const string Marker = "deadtint/pack.json";
    const string FlatTemplate = "materials/default/default_color_tga_34a572e5.vtex_c";
    const string CubeTemplate = "materials/skybox/sky_alpha_matte_vmat_g_tskytexture_298cc46b.vtex_c";
    const string NullSound = "sounds/common/null.vsnd";
    /// <summary>The main map, the hero testing area and the tutorial.</summary>
    static readonly string[] MapNames = ["dl_midtown", "hero_testing", "new_player_basics"];

    readonly string game;
    readonly Package pak = new();
    readonly List<Package> maps = [], layers = [], skins = [];
    readonly Dictionary<string, byte[]?> layerCache = [];
    readonly SortedDictionary<string, byte[]> output = new(StringComparer.Ordinal);
    public List<string> Warnings { get; } = [];
    public IReadOnlyDictionary<string, byte[]> Files => output;

    /// <param name="otherPacks">Installed packs from other tools. Their versions of a file are used as the starting point, so their changes survive.</param>
    public PackBuilder(string citadelFolder, IEnumerable<string>? otherPacks = null, IEnumerable<string>? skinPacks = null)
    {
        game = citadelFolder;
        pak.Read(Path.Combine(game, "pak01_dir.vpk"));
        foreach (var f in skinPacks ?? []) // first, because a chosen skin beats whatever else is installed
        {
            var p = new Package();
            try { p.Read(f); layers.Add(p); skins.Add(p); }
            catch (Exception e) when (e is IOException or InvalidDataException) { p.Dispose(); Warnings.Add($"The skin {Path.GetFileNameWithoutExtension(f)} is missing or damaged. Add it again."); }
        }
        foreach (var f in otherPacks ?? [])
        {
            var p = new Package();
            try { p.Read(f); layers.Add(p); }
            catch (Exception e) when (e is IOException or InvalidDataException) { p.Dispose(); Warnings.Add($"Skipped {Path.GetFileName(f)}, it could not be read."); }
        }
    }
    public void Dispose() { pak.Dispose(); foreach (var p in maps.Concat(layers)) p.Dispose(); }

    // ---------- reading ----------
    static byte[]? From(IEnumerable<Package> packs, string f)
    {
        foreach (var p in packs)
            if (p.FindEntry(f) is { } e) { p.ReadEntry(e, out byte[] b, false); return b; }
        return null;
    }
    byte[]? Stock(string f) => From([.. maps, pak], f);
    byte[]? Layered(string f)
    {
        if (layers.Count == 0) return null;
        if (layerCache.TryGetValue(f, out var hit)) return hit;
        var b = From(layers, f);
        if (b != null) try { using var r = Open(b); _ = r.DataBlock; } catch (Exception) { b = null; } // a broken file in another pack must not break ours
        return layerCache[f] = b;
    }
    /// <summary>Another pack's version if there is one, otherwise the game's.</summary>
    byte[]? TryBytes(string f) => Layered(f) ?? Stock(f);
    IEnumerable<byte[]> Versions(string f) { if (Layered(f) is { } l) yield return l; if (Stock(f) is { } b) yield return b; }
    byte[] Bytes(string f) => TryBytes(f) ?? throw Gone(f);
    byte[] StockBytes(string f) => Stock(f) ?? throw Gone(f);
    static FileNotFoundException Gone(string f) => new($"The game no longer has {f}. A Deadlock update probably moved it.");
    static Resource Open(byte[] b) { var r = new Resource(); r.Read(new MemoryStream(b)); return r; }
    static KVObject Root(Resource r) => ((BinaryKV3)r.DataBlock!).Data.Root;
    static string[] Refs(Resource r) => [.. (r.ExternalReferences?.ResourceRefInfoList ?? []).Select(x => x.Name)];

    static string? Str(KVObject o, string k) => o.TryGetValue(k, out var v) && !v.IsNull && !v.IsCollection && !v.IsArray ? v.ToString() : null;
    static IEnumerable<string> Strings(KVObject o)
    {
        if (o.IsNull) yield break;
        if (o.IsCollection) { foreach (var c in o.Children) foreach (var s in Strings(c.Value)) yield return s; }
        else if (o.IsArray) { if (!o.IsPackedArray) foreach (var e in o.Elements) foreach (var s in Strings(e)) yield return s; }
        else if (o.ValueType == KVValueType.String) yield return o.ToString()!;
    }

    public List<Hero> Heroes()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var loc = Path.Combine(game, "resource", "localization", "citadel_gc_hero_names", "citadel_gc_hero_names_english.txt");
        if (File.Exists(loc))
            foreach (Match m in Regex.Matches(File.ReadAllText(loc), "\"(hero_[a-z0-9_]+)(?::n)?\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase))
                names[m.Groups[1].Value] = m.Groups[2].Value;
        using var r = Open(Bytes("scripts/heroes.vdata_c"));
        var list = new List<Hero>();
        foreach (var (id, v) in Root(r).Children)
        {
            if (!id.StartsWith("hero_") || id is "hero_base" or "hero_targetdummy" or "hero_genericperson" || !v.IsCollection) continue;
            if (IsTrue(v, "m_bDisabled") || IsTrue(v, "m_bInDevelopment")) continue;
            var models = Strings(v).Where(s => s.StartsWith("models/heroes") && s.EndsWith(".vmdl") && !s.Contains("/gen_man/")).Distinct().ToArray();
            if (models.Length > 0) list.Add(new(id, names.GetValueOrDefault(id, id[5..]), models));
        }
        return [.. list.OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase)];
        static bool IsTrue(KVObject o, string k) => Str(o, k)?.ToLowerInvariant() is "true" or "1";
    }

    // ---------- building ----------
    public void Build(Settings s, IProgress<string>? progress = null)
    {
        output.Clear(); if (skins.Count > 0) { progress?.Report("Adding skins…"); BuildSkins(); }
        if (s.RecolourHeroes) { progress?.Report("Recolouring heroes…"); BuildHeroes(s); }
        var theme = MapTheme.Resolve(s);
        if (theme != null || s.ReplaceSky)
        {
            OpenMaps();
            if (theme != null) { progress?.Report("Smoothing the map…"); BuildMap(theme); }
            if (s.ReplaceSky) { progress?.Report("Replacing the sky…"); BuildSky(s); }
        }
        BuildTweaks(s.Tweaks, progress); BuildCrosshair(s.Crosshair);
        if (s.RecolourTracers) { progress?.Report("Recolouring bullet tracers…"); BuildTracers(s); }
        progress?.Report("Building sounds…");
        BuildSounds(s);
        if (output.Count == 0 && s.Tweaks.Engine().Count == 0 && !s.Crosshair.On && s.CompLock.Count == 0) throw new InvalidOperationException("Nothing is switched on yet. Pick a hero look, skin, map, sky, tracer colour, crosshair, sound or performance option first.");
        output[Marker] = Encoding.UTF8.GetBytes(s.ToShareableJson());
    }

    void OpenMaps()
    {
        if (maps.Count > 0) return;
        foreach (var n in MapNames)
        {
            var f = Path.Combine(game, "maps", n + ".vpk");
            if (!File.Exists(f)) { Warnings.Add($"The game no longer has the map {n}."); continue; }
            var p = new Package(); p.Read(f); maps.Add(p);
        }
    }

    string Flat(string name, byte r, byte g, byte b, byte a = 255)
    {
        var path = $"materials/deadtint/{name}.vtex";
        if (!output.ContainsKey(path + "_c")) output[path + "_c"] = FlatTexture.Colour(StockBytes(FlatTemplate), r, g, b, a);
        return path;
    }
    string Flat(Rgb c) => Flat("flat_" + c.Hex[1..].ToLowerInvariant(), c.R, c.G, c.B);
    // xy = straight-up normal, zw = fully rough, so surfaces read as matte
    string FlatNormal() => Flat("flat_normal", 128, 128, 255);

    string Picture(string name, Func<SkiaSharp.SKColor[]> pixels)
    {
        var path = $"materials/deadtint/{name}.vtex";
        if (!output.ContainsKey(path + "_c")) output[path + "_c"] = PictureTexture.Build(StockBytes(FlatTemplate), pixels(), Patterns.Size);
        return path;
    }
    string Surface(Look l) => l.Texture == Look.Image ? Picture(l.PatternKey, () => Patterns.FromFile(l.ImageFile))
        : l.IsPattern ? Picture(l.PatternKey, () => Patterns.Pixels(l.Texture, l.Main, Rgb.Parse(l.Second))) : Flat(l.Main);
    string GlowMask(Look l) => l.Area == Look.GlowPattern ? Picture("mask_" + l.Texture.ToLowerInvariant(), () => Patterns.Mask(l.Texture))
        : l.Flow ? Picture("mask_energy", () => Patterns.Mask("Energy")) : Flat("mask_full", 255, 255, 255);

    IEnumerable<string> HeroMaterials(Hero h) => h.Models
        // Other packs may swap the model, so look at theirs and the game's.
        .SelectMany(m => Versions(m + "_c")).SelectMany(b => { using var r = Open(b); return Refs(r); }).Where(n => n.EndsWith(".vmat") && n.StartsWith("models/")).Distinct();

    void BuildHeroes(Settings s)
    {
        // Heroes with their own look go last so they win materials that several heroes share.
        foreach (var h in Heroes().OrderBy(h => s.HeroLooks.ContainsKey(h.Id) || s.PerHero.ContainsKey(h.Id)))
        {
            if (s.KeepSkinColours && s.Skins.Any(k => k.On && k.Heroes.Contains(h.Id)) && skins.Count > 0) continue;
            var look = s.For(h.Id);
            foreach (var mat in HeroMaterials(h)) if (!s.KeepSkinColours || !InSkin(mat + "_c")) Edit(mat, e => PaintHero(e, look, s.EnemiesOnly));
        }
        if (output.Count == 0) Warnings.Add("No hero materials were found.");
    }

    // Cut-out and see-through parts need their texture's alpha, so they are greyed out and tinted instead.
    static bool NeedsAlpha(MaterialEdit m) => m.On("F_TRANSLUCENT") || m.On("F_ALPHA_TEST") || m.On("F_ADDITIVE_BLEND");

    bool PaintHero(MaterialEdit m, Look l, bool enemies)
    {
        if (m.Shader != "pbr.vfx" || !m.HasTexture("g_tColor")) return false;
        var c = l.Main;
        if (enemies) return PaintEnemy(m, l);
        if (l.Texture == Look.Original || NeedsAlpha(m))
        {
            m.Vector("g_vAlbedoContrastSaturationBrightness1", 1, 0, 1.6, 0);
            m.Vector("g_vColorTint1", c.R / 255.0, c.G / 255.0, c.B / 255.0, 0);
            m.Int("g_bMaskColorTint1", 0);
        }
        else
        {
            var t = Surface(l);
            foreach (var n in new[] { "g_tColor", "g_tAltColor_Reveal", "g_tNprTransmissiveColor" }) m.Texture(n, t);
            m.Vector("g_vAlbedoContrastSaturationBrightness1", 1, 1, 1, 0);
            m.Vector("g_vColorTint1", 1, 1, 1, 0);
        }
        m.Float("g_fVertexColorStrength1", 0);
        // Glow never touches depth settings: a hero behind a wall stays hidden.
        if (l.Glow > 0 && m.HasTexture("g_tSelfIllumMask") && !m.On("F_ADDITIVE_BLEND") && !m.On("F_UNLIT") && !m.On("F_GLASS")) AddGlow(m, l);
        return true;
    }

    /// <summary>
    /// The game tells every material whether its owner is on your team ($ent_local_team, 1 or 0). The shader also has a second
    /// colour texture that covers the first one completely at strength 1. Together that paints enemies and leaves your team alone.
    /// </summary>
    bool PaintEnemy(MaterialEdit m, Look l)
    {
        var c = l.Main; const string amount = "g_flAltTextureAmount1", contrast = "g_vAlbedoContrastSaturationBrightness1", tint = "g_vColorTint1";
        if (l.Texture != Look.Original && !NeedsAlpha(m) && m.Texture("g_tAltColor_Reveal", Surface(l))) { m.Float(amount, 0); m.ByTeam(amount, [0], [1]); }
        else
        {
            var white = m.Get(tint, [1, 1, 1]); m.ByTeam(contrast, m.Get(contrast, [1, 1, 1]), [1, 0, 1.6]); m.ByTeam(tint, white, [c.R / 255.0, c.G / 255.0, c.B / 255.0]);
            if (white.All(x => x > .98)) m.Int("g_bMaskColorTint1", 0); // the mask only matters to a team-mate whose own tint is not white
        }
        if (l.Glow > 0 && m.HasTexture("g_tSelfIllumMask") && !m.On("F_ADDITIVE_BLEND") && !m.On("F_UNLIT") && !m.On("F_GLASS")) { AddGlow(m, l); m.ByTeam("g_flSelfIllumScale1", [0], [l.Scale]); }
        return true;
    }

    /// <summary>
    /// From the game's shader: f = mix(FresnelTint, 1, saturate((pow(facing, Exponent) - Range.x) / (Range.y - Range.x))),
    /// colour = mix(albedo * mix(1, f, mask), Tint * f, mask * saturate(Scale)), light added = colour * mask * Scale.
    /// Range (1, 0) turns the mask around so the edges glow and the parts facing the camera do not.
    /// </summary>
    void AddGlow(MaterialEdit m, Look l)
    {
        var g = l.Glowing; var edges = l.Area == Look.GlowEdges;
        m.DropDynamic("SelfIllum");
        m.Int("F_SELF_ILLUM", 1);
        m.Texture("g_tSelfIllumMask", GlowMask(l));
        m.Float("g_flSelfIllumScale1", l.Scale);
        m.Float("g_flSelfIllumAlbedoFactor1", 0);
        m.Vector("g_vSelfIllumTint1", g.R / 255.0, g.G / 255.0, g.B / 255.0, 0);
        m.Vector("g_vSelfIllumScrollSpeed1", l.Flow ? .06 : 0, l.Flow ? .14 : 0, 0, 0);
        m.Float("g_flSelfIllumScrollQuantize1", 0);
        m.Float("g_flSelfIllumFresnelMaskExponent1", edges ? Look.EdgeExponent : 1);
        var body = edges ? Look.EdgeBody : 1; m.Vector("g_vSelfIllumFresnelMaskTint1", body, body, body, 0);
        m.Vector("g_vSelfIllumFresnelMaskRange1", edges ? 1 : 0, edges ? 0 : 1, 0, 0);
    }

    // ---------- bullets ----------
    static readonly Regex TracerKey = new("tracer", RegexOptions.IgnoreCase), FlashKey = new("MuzzleFlash|WeaponImpact", RegexOptions.IgnoreCase);
    static readonly Regex Bullet = new(@"^(?!.*(trooper|npc|boss)).*(^particles/weapon_fx/|tracer)", RegexOptions.IgnoreCase), Flash = new("muzzle|impact|flash", RegexOptions.IgnoreCase);

    public List<string> TracerFiles(bool flashes)
    {
        var queue = new Queue<string>();
        foreach (var f in new[] { "scripts/heroes.vdata_c", "scripts/abilities.vdata_c" }) { using var r = Open(Bytes(f)); Walk(Root(r), ""); }
        var done = new SortedSet<string>(StringComparer.Ordinal); var seen = new HashSet<string>();
        while (queue.TryDequeue(out var f))
        {
            if (!seen.Add(f) || TryBytes(f + "_c") is not { } b) continue;
            if (Bullet.IsMatch(f) && (flashes || !Flash.IsMatch(f))) done.Add(f);
            using var r = Open(b); foreach (var n in Refs(r)) if (n.EndsWith(".vpcf")) queue.Enqueue(n);
        }
        return [.. done];

        void Walk(KVObject o, string key)
        {
            if (o.IsNull) return;
            if (o.IsCollection) foreach (var (k, v) in o.Children) Walk(v, k);
            else if (o.IsArray) { if (!o.IsPackedArray) foreach (var e in o.Elements) Walk(e, key); }
            else if (o.ValueType == KVValueType.String && o.ToString() is { } s && s.EndsWith(".vpcf") && (TracerKey.IsMatch(key) || flashes && FlashKey.IsMatch(key)) && Bullet.IsMatch(s)) queue.Enqueue(s);
        }
    }

    void BuildTracers(Settings s)
    {
        var c = Rgb.Parse(s.TracerColour); var n = 0; var streaks = TracerFiles(false).ToHashSet(); // flashes and impacts keep their size, or they would cover the target
        foreach (var f in TracerFiles(s.RecolourMuzzle))
            foreach (var b in output.TryGetValue(f + "_c", out var thinned) ? [thinned] : Versions(f + "_c"))
                try
                {
                    using var r = Open(b); if (r.DataBlock is not KeyValuesOrNTRO d) break;
                    TintParticles(d.Data, c); if (streaks.Contains(f)) Reshape(d.Data, Math.Clamp(s.TracerSize, 50, 600) / 100.0, s.TracerSolid); output[f + "_c"] = SaveKv(b, r); n++; break;
                }
                catch (Exception) when (layers.Count > 0) { }
        if (n == 0) Warnings.Add("No bullet tracers were found.");
    }

    /// <summary>Most tracers only add light to what is behind them, so on a white map they disappear. Solid ones cover it.</summary>
    void Reshape(KVObject root, double size, bool solid)
    {
        if (!root.TryGetValue("m_Renderers", out var list) || !list.IsArray) return;
        foreach (var r in list.Elements)
        {
            var cls = Str(r, "_class"); if (cls is not ("C_OP_RenderRopes" or "C_OP_RenderSprites" or "C_OP_RenderTrails")) continue; // not models: those are the real projectile
            var k = cls == "C_OP_RenderSprites" && size > 1 ? 1 + (size - 1) / 2 : size; // round glows would get in the way at full size
            if (k != 1) { Scale(r, "m_flRadiusScale", k, true); if (k > 1) Scale(r, "m_flMaxSize", k, false); }
            if (!solid || !CanCover(r)) continue;
            r["m_nOutputBlendMode"] = new KVObject("PARTICLE_OUTPUT_BLEND_MODE_ALPHA"); if (r.ContainsKey("m_flAddSelfAmount")) r["m_flAddSelfAmount"] = Literal(0);
            if (r.TryGetValue("m_flOverbrightFactor", out var o) && Number(o) is > 1.5) r["m_flOverbrightFactor"] = Literal(1.5); // brighter than this turns every colour white
        }
        static KVObject Literal(double v) { var o = KVObject.Collection(); o["m_nType"] = new KVObject("PF_TYPE_LITERAL"); o["m_flLiteralValue"] = new KVObject(v); return o; }
        static double? Number(KVObject o) => !o.IsCollection ? o.ToDouble() : Str(o, "m_nType") == "PF_TYPE_LITERAL" && o.TryGetValue("m_flLiteralValue", out var v) ? v.ToDouble() : null;
        static void Scale(KVObject r, string key, double k, bool add)
        {
            if (!r.TryGetValue(key, out var o)) { if (add) r[key] = Literal(k); }
            else if (Number(o) is { } v) { if (o.IsCollection) o["m_flLiteralValue"] = new KVObject(v * k); else r[key] = new KVObject(v * k); }
        }
    }
    readonly Dictionary<string, bool> covers = [];
    /// <summary>Needs a see-through texture with a light picture. Others would show up as dark boxes.</summary>
    bool CanCover(KVObject renderer)
    {
        if (!renderer.TryGetValue("m_vecTexturesInput", out var ts) || !ts.IsArray || ts.Count == 0 || Str(ts.Elements.First(), "m_hTexture") is not { Length: > 0 } f) return false;
        if (covers.TryGetValue(f, out var known)) return known;
        var ok = false;
        if (TryBytes(f + "_c") is { } b)
            using (var r = Open(b))
                if (r.DataBlock is Texture t && t.Width * t.Height > 0)
                {
                    var small = 0; while (small < t.NumMipLevels - 1 && Math.Max(t.Width, t.Height) >> small > 128) small++;
                    using var bmp = t.GenerateBitmap(0, Texture.CubemapFace.PositiveX, (uint)small); double alpha = 0, light = 0; var px = bmp.Pixels; foreach (var p in px) { alpha += p.Alpha; light += p.Alpha * (double)Math.Max(p.Red, Math.Max(p.Green, p.Blue)); }
                    ok = alpha / px.Length < 200 && alpha > 0 && light / alpha > 90;
                }
        return covers[f] = ok;
    }

    /// <summary>Keeps how bright every part is and replaces its hue.</summary>
    static KVObject Tinted(KVObject? old, Rgb c, int size)
    {
        var v = old is { IsArray: true } ? old.Elements.Select(e => e.ToDouble()).ToArray() : [255, 255, 255, 255];
        var k = v.Take(3).Max() / 255; double[] n = [Math.Round(c.R * k), Math.Round(c.G * k), Math.Round(c.B * k), .. v.Skip(3)];
        return KVObject.Array(n.Take(size).Select(x => new KVObject((int)x)));
    }
    static void TintParticles(KVObject root, Rgb c)
    {
        root["m_ConstantColor"] = Tinted(root.TryGetValue("m_ConstantColor", out var k) ? k : null, c, 4);
        foreach (var list in new[] { "m_Initializers", "m_Operators", "m_Renderers" })
            if (root.TryGetValue(list, out var ops) && ops.IsArray)
                foreach (var op in ops.Elements)
                    switch (Str(op, "_class"))
                    {
                        case "C_INIT_RandomColor": foreach (var n in new[] { "m_ColorMin", "m_ColorMax" }) op[n] = Tinted(op.TryGetValue(n, out var x) ? x : null, c, 4); break;
                        case "C_OP_ColorInterpolate" or "C_OP_ColorInterpolateRandom": foreach (var n in new[] { "m_ColorFade", "m_ColorFadeMin", "m_ColorFadeMax" }) if (op.TryGetValue(n, out var x)) op[n] = Tinted(x, c, 4); break;
                        case "C_OP_SetVec" or "C_INIT_InitVec" when !op.ContainsKey("m_nOutputField"): if (op.TryGetValue("m_InputValue", out var iv)) Colours(iv); break;
                        case { } cls when cls.StartsWith("C_OP_Render"):
                            if (op.TryGetValue("m_vecColorScale", out var cs)) Colours(cs);
                            if (op.TryGetValue("m_vecTexturesInput", out var ts) && ts.IsArray) foreach (var t in ts.Elements) Colours(t);
                            break;
                    }
        void Colours(KVObject o)
        {
            if (!o.IsCollection) return;
            if (o.TryGetValue("m_LiteralColor", out var l) && l.IsArray) o["m_LiteralColor"] = Tinted(l, c, l.Count);
            if (o.TryGetValue("m_Gradient", out var g) && g.IsCollection && g.TryGetValue("m_Stops", out var st) && st.IsArray)
                foreach (var x in st.Elements) if (x.TryGetValue("m_Color", out var sc) && sc.IsArray) x["m_Color"] = Tinted(sc, c, sc.Count);
        }
    }

    /// <summary>Edits a material into the pack, starting from another pack's version when that works and the game's when it does not.</summary>
    bool Edit(string mat, Func<MaterialEdit, bool> edit)
    {
        foreach (var b in Versions(mat + "_c"))
        {
            try { if (EditMaterial(b, edit) is { } done) { output[mat + "_c"] = done; return true; } }
            catch (Exception) when (layers.Count > 0) { }
        }
        return false;
    }

    static readonly Regex Ground = new("asphalt|road|sidewalk|ground|cobble|pavement|paving|floor|dirt|grass|street|snow|curb", RegexOptions.IgnoreCase);
    static readonly Regex KeepOnMap = new("models/(heroes|npc|props_gameplay|abilities|items|particle|backdrop/signs)|zipline|materials/(tools|skybox|particle)", RegexOptions.IgnoreCase);

    public IEnumerable<string> MapMaterials()
    {
        OpenMaps();
        var done = new HashSet<string>(); var mats = new SortedSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>(maps.SelectMany(m => m.Entries!).Where(e => e.Key is "vmdl_c" or "vwnod_c" or "vwrld_c").SelectMany(e => e.Value).Select(e => e.GetFullPath()));
        foreach (var e in Entities()) if (e.GetStringProperty("model", "") is { } m && m.EndsWith(".vmdl")) queue.Enqueue(m + "_c");
        while (queue.TryDequeue(out var f))
        {
            if (!done.Add(f)) continue;
            foreach (var n in Versions(f).SelectMany(b => { using var r = Open(b); return Refs(r); }).Distinct())
                if (n.EndsWith(".vmat")) mats.Add(n);
                else if (n.EndsWith(".vmdl") || n.EndsWith(".vmesh") || n.EndsWith(".vwnod")) queue.Enqueue(n + "_c");
        }
        return mats;
    }

    IEnumerable<EntityLump.Entity> Entities()
    {
        foreach (var e in maps.SelectMany(m => m.Entries!.TryGetValue("vents_c", out var l) ? l : []))
        {
            using var r = Open(Bytes(e.GetFullPath()));
            foreach (var x in ((EntityLump)r.DataBlock!).GetEntities()) yield return x;
        }
    }

    void BuildMap(MapTheme theme)
    {
        var n = 0;
        foreach (var mat in MapMaterials())
        {
            if (KeepOnMap.IsMatch(mat)) continue;
            var c = Ground.IsMatch(mat) ? theme.Ground : theme.Wall;
            if (Edit(mat, m => FlattenMap(m, c))) n++;
        }
        if (n == 0) Warnings.Add("No map materials were found.");
    }

    bool FlattenMap(MaterialEdit m, Rgb c)
    {
        if (m.Shader == "citadel_overlay.vfx")
        {
            // Posters, grime and road paint: fade out fully.
            m.Vector("g_vColorTint", 1, 1, 1, 0);
            foreach (var p in new[] { "Color", "Normal", "RoughnessSelfIllumAo" }) m.Vector($"g_v{p}TranslucencyOutputRange", 0, 0, 0, 0);
            m.Float("g_flSelfIllumScale", 0);
            return true;
        }
        if (m.Shader is not ("pbr.vfx" or "environment_blend.vfx" or "environment_layer.vfx" or "environment_simple.vfx" or "environment_texture_set.vfx")) return false;
        // Glass, signs, foliage cut-outs and characters keep their look.
        foreach (var f in new[] { "F_TRANSLUCENT", "F_ALPHA_TEST", "F_ADDITIVE_BLEND", "F_SELF_ILLUM", "F_USE_NPR_LIGHTING", "F_UNLIT" }) if (m.On(f)) return false;
        var flat = Flat(c); var normal = FlatNormal();
        foreach (var t in m.TextureNames())
            if (Regex.IsMatch(t, "^g_tColor[123]?$")) m.Texture(t, flat);
            else if (Regex.IsMatch(t, "^g_tNormalRoughness([123]|Overlay)?$")) m.Texture(t, normal);
        for (var i = 1; i <= 3; i++)
        {
            if (i > 1 && !m.HasTexture("g_tColor" + i)) break;
            m.Vector("g_vColorTint" + i, 1, 1, 1, 0);
            m.Vector("g_vAlbedoContrastSaturationBrightness" + i, 1, 1, 1, 0);
            m.Float("g_fVertexColorStrength" + i, 0);
            if (m.HasTexture("g_tColorOverlay")) { m.Float("g_flOverlayStrength" + i, 0); m.Float("g_flOverlayNormalStrength" + i, 0); }
            if (m.HasTexture("g_tColorWorldOverlay")) m.Float("g_flWorldOverlayStrength" + i, 0);
            if (i > 1) m.Vector("g_vBorderTint" + i, 1, 1, 1, 0);
        }
        return true;
    }

    void BuildSky(Settings s)
    {
        var colour = Rgb.Parse(s.SkyColour, "#000000");
        const string tex = "materials/deadtint/sky.vtex";
        output[tex + "_c"] = FlatTexture.SkyCube(StockBytes(CubeTemplate), colour);
        var skies = Entities().Where(e => e.GetStringProperty("classname", "") == "env_sky").Select(e => e.GetStringProperty("skyname", "")).Where(x => x.EndsWith(".vmat")).ToHashSet();
        foreach (var e in pak.Entries!["vmat_c"].Where(e => e.DirectoryName == "materials/skybox")) skies.Add(e.GetFullPath()[..^2]);
        var n = 0;
        foreach (var f in skies)
            if (Edit(f, m => m.Shader == "sky.vfx" && m.Texture("g_tSkyTexture", tex))) n++;
        if (n == 0) Warnings.Add("No sky materials were found.");
        if (!s.HideClouds) return;

        byte[] noModel = StockBytes("models/null.vmdl_c"), noFx = StockBytes("particles/empty.vpcf_c");
        foreach (var e in Entities())
        {
            if (e.GetStringProperty("model", "") is { } m && m.StartsWith("models/clouds/")) output[m + "_c"] = noModel;
            if (e.GetStringProperty("effect_name", "") is { } fx && Regex.IsMatch(fx, "storm_glow|pollution_glow|crows_circling|smoke_stack")) output[fx + "_c"] = noFx;
        }
        if (TryBytes("models/factory/factory_pollution_cloud_01.vmdl_c") != null) output["models/factory/factory_pollution_cloud_01.vmdl_c"] = noModel;
    }

    // ---------- sounds ----------
    static double Db(int percent) => 20 * Math.Log10(Math.Max(percent, 1) / 100.0);

    void BuildSounds(Settings s)
    {
        if (s.GunVolume < 100) BuildGuns(s.GunVolume);
        (HitSound Sound, string Event)[] hits = [.. new[] { (s.Body, "Damage.Send"), (s.Headshot, "Damage.Send.Crit"), (s.Kill, "Damage.Send.Lethal") }.Where(h => h.Item1.Files.Count > 0)];
        if (hits.Length == 0) return;
        const string file = "soundevents/damage.vsndevts_c";
        var bytes = Bytes(file); using var r = Open(bytes); var root = Root(r); var template = StockBytes(NullSound + "_c"); var moved = new Dictionary<string, string>();
        using (var stock = Open(StockBytes(file)))
            foreach (var (snd, ev) in hits)
            {
                if (!root.TryGetValue(ev, out var e) || !Root(stock).TryGetValue(ev, out var se)) { Warnings.Add($"The game no longer has the {ev} sound event."); continue; }
                // Your sounds take the place of the game's own files, so they play even where the event list is not used.
                var slots = Files(se); var pcm = snd.Files.Take(HitSound.Most).Select(f => Audio.Finish(snd, f)).ToList(); if (slots.Count < pcm.Count) throw new InvalidDataException($"The game now has only {slots.Count} files for {ev}.");
                var mold = StockBytes(slots[0] + "_c"); var files = pcm.Select(x => SoundFile(mold, x)).ToList();
                for (var i = 0; i < slots.Count; i++)
                {
                    var copy = "sounds/deadtint/stock/" + Path.GetFileName(slots[i]); output[copy + "_c"] = StockBytes(slots[i] + "_c"); moved[slots[i]] = copy;
                    output[slots[i] + "_c"] = snd.Volume <= 0 ? template : files[i % pcm.Count];
                }
                e["vsnd_files"] = snd.Volume <= 0 ? FileList(NullSound) : FileList([.. slots.Take(pcm.Count)]); // the game plays one of the list at random
                e["vsnd_duration"] = new KVObject(pcm.Max(p => p.Seconds));
                e["volume"] = new KVObject(Math.Max(HitBase, double.TryParse(Str(e, "volume"), System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0) + Db(Math.Min(100, snd.Volume)) + Math.Max(0, snd.Volume - 100) * .02); // most of the rest is in the file itself. The game plays its own full-level crits at 6.5 dB, so 5 dB is safe
            }
        // Other sounds that borrow those files, such as being hit yourself, keep the game's version.
        foreach (var (k, e) in root.Children)
            if (!hits.Any(h => h.Event == k) && e.IsCollection && Files(e) is { Count: > 0 } l && l.Any(moved.ContainsKey)) e["vsnd_files"] = FileList([.. l.Select(f => moved.GetValueOrDefault(f, f))]);
        // The server starts these when a shot lands (checked in game: it does not start Damage.Send for that), so this is where your sound has to be.
        foreach (var (snd, ev, names) in new[] { (s.Headshot, "Damage.Send.Crit", new[] { "Damage.Receive.Crit" }), (s.Body, "Damage.Send", ["Damage.Receive.Default", "Damage.Receive.Bullet.Minor", "Damage.Receive.NPC"]) })
        {
            if (snd.Files.Count == 0 || !root.TryGetValue(ev, out var sent)) continue;
            foreach (var n in names)
            {
                if (!root.TryGetValue(n, out var e)) { Warnings.Add($"The game no longer has the {n} sound event."); continue; }
                e["vsnd_files"] = FileList([.. Files(sent)]); e["vsnd_duration"] = new KVObject(sent["vsnd_duration"].ToDouble());
                e["pitch"] = new KVObject(1.0); // the game plays its own file faster on some targets
                e["volume"] = new KVObject(n.EndsWith("NPC") ? sent["volume"].ToDouble() - 3 : n.EndsWith("Crit") ? Math.Min(6.5, sent["volume"].ToDouble() + 3.5) : sent["volume"].ToDouble());
            }
        }
        // A kill starts LastHit.*, named in the data of every hero and most creatures. It borrows the files replaced above, but has its own length and volume.
        if (s.Kill.Files.Count > 0 && root.TryGetValue("Damage.Send.Lethal", out var kill))
        {
            const string other = "soundevents/gameplay.vsndevts_c"; var gb = output.GetValueOrDefault(other) ?? Bytes(other); using var g = Open(gb); var gr = Root(g);
            foreach (var (n, less) in new[] { ("LastHit.Default", 0), ("LastHit.HighFrequency", 4) }) // the second is for swarms, which the game plays quieter
            {
                if (!gr.TryGetValue(n, out var e)) { Warnings.Add($"The game no longer has the {n} sound event."); continue; }
                e["vsnd_files"] = FileList([.. Files(kill)]); e["vsnd_duration"] = new KVObject(kill["vsnd_duration"].ToDouble()); e["volume"] = new KVObject(kill["volume"].ToDouble() - less);
            }
            output[other] = SaveKv(gb, g);
        }
        output[file] = SaveKv(bytes, r);

        static List<string> Files(KVObject e) => !e.TryGetValue("vsnd_files", out var f) ? [] : f.IsArray ? [.. f.Elements.Select(x => x.ToString()!)] : [f.ToString()!];
    }
    /// <summary>Hit sounds play at least this loud (dB) at 100%.</summary>
    const double HitBase = 3;

    static KVObject FileList(params string[] paths) => KVObject.Array(paths.Select(p => new KVObject(p)));

    static readonly Regex GunEvent = new(@"\.Wpn\.(\w+\.)*(Alt\.)?Fire(\.|$)", RegexOptions.IgnoreCase);

    void BuildGuns(int percent)
    {
        var files = pak.Entries!["vsndevts_c"].Where(e => e.DirectoryName is "soundevents/hero" or "soundevents/base").Select(e => e.GetFullPath()).ToList();
        var loaded = files.Select(f => { var b = Bytes(f); var r = Open(b); return (File: f, Bytes: b, Res: r, Root: Root(r)); }).ToList();
        try
        {
            var events = new Dictionary<string, KVObject>();
            foreach (var l in loaded) foreach (var (k, v) in l.Root.Children) events[k] = v;
            // Work out every original volume first: an event without one inherits it from its base.
            double Volume(string? name, int depth = 0) => name == null || depth > 12 || !events.TryGetValue(name, out var e) ? 0
                : double.TryParse(Str(e, "volume"), System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : Volume(Str(e, "base"), depth + 1);
            var target = events.Where(e => GunEvent.IsMatch(e.Key) && e.Value.IsCollection).ToDictionary(e => e.Key, e => Volume(e.Key));
            foreach (var l in loaded)
            {
                var hit = false;
                foreach (var (k, vol) in target)
                {
                    if (!l.Root.TryGetValue(k, out var e)) continue;
                    hit = true;
                    e["volume"] = new KVObject(percent <= 0 ? -100.0 : vol + Db(percent));
                    if (percent <= 0)
                        foreach (var f in new[] { "vsnd_files", "vsnd_files_tail", "vsnd_files_last_shot", "vsnd_files_low_ammo" })
                            if (e.ContainsKey(f)) e[f] = FileList(NullSound);
                }
                if (hit) output[l.File] = SaveKv(l.Bytes, l.Res);
            }
            if (target.Count == 0) Warnings.Add("No gun sounds were found.");
        }
        finally { foreach (var l in loaded) l.Res.Dispose(); }
    }

    static byte[] SaveKv(byte[] original, Resource r)
    {
        var ms = new MemoryStream(); r.DataBlock!.Serialize(ms);
        return ResourceFile.Rebuild(original, new Dictionary<string, byte[]> { ["DATA"] = ms.ToArray() });
    }

    static byte[] SoundFile(byte[] template, Pcm pcm)
    {
        using var r = Open(template);
        var ctrl = r.Blocks.OfType<BinaryKV3>().First(b => b.Type.ToString() == "CTRL");
        var root = ctrl.Data.Root; var snd = root["m_vSound"]; var (data, samples) = Audio.Mp3(pcm);
        snd["m_nRate"] = new KVObject(pcm.Rate);
        snd["m_nFormat"] = new KVObject("MP3");
        snd["m_nChannels"] = new KVObject(pcm.Channels);
        snd["m_nSampleCount"] = new KVObject(samples);
        snd["m_flDuration"] = new KVObject((double)samples / pcm.Rate);
        snd["m_nStreamingSize"] = new KVObject(data.Length);
        Envelope(root["m_pEnvelopeAnalyzer"], pcm);
        var ms = new MemoryStream(); ctrl.Serialize(ms);
        return ResourceFile.Rebuild(template, new Dictionary<string, byte[]> { ["CTRL"] = ms.ToArray() }, data);
    }

    /// <summary>Loudness every 20 ms. The game's own sounds all carry this curve.</summary>
    static void Envelope(KVObject analyzer, Pcm pcm)
    {
        var step = pcm.Rate / 50 * pcm.Channels; var y = new List<double>();
        for (var i = 0; i < pcm.Samples.Length; i += step) { var part = pcm.Samples.AsSpan(i, Math.Min(step, pcm.Samples.Length - i)); var sum = 0.0; foreach (var x in part) sum += x / 32768.0 * (x / 32768.0); y.Add(Math.Sqrt(sum / part.Length)); }
        if (y.Count < 2) y.Add(0); double Slope(int i) => i < 0 || i + 1 >= y.Count ? 0 : (y[i + 1] - y[i]) / .02;
        static KVObject Map(params (string, KVObject)[] kv) { var o = KVObject.Collection(); foreach (var (k, v) in kv) o[k] = v; return o; }
        var curve = analyzer["m_curve"];
        curve["m_spline"] = KVObject.Array(y.Select((v, i) => Map(("x", new(i * .02)), ("y", new(v)), ("m_flSlopeIncoming", new(Slope(i - 1))), ("m_flSlopeOutgoing", new(Slope(i))))));
        curve["m_tangents"] = KVObject.Array(y.Select(_ => Map(("m_nIncomingTangent", new("CURVE_TANGENT_LINEAR")), ("m_nOutgoingTangent", new("CURVE_TANGENT_LINEAR")))));
        curve["m_vDomainMaxs"] = KVObject.Array([new KVObject(pcm.Seconds), new KVObject(1.0)]);
    }

    // ---------- preview ----------
    /// <summary>Loads a hero's model for the 3D preview, in the pose the game stores it in.</summary>
    public HeroMesh LoadMesh(Hero h)
    {
        var bytes = h.Models.OrderByDescending(m => m.Contains(h.Id[5..])).SelectMany(m => Versions(m + "_c")).FirstOrDefault() ?? throw Gone(h.Models[0]);
        using var r = Open(bytes); return HeroMesh.Load((Model)r.DataBlock!, mat =>
        {
            if (TryBytes(mat + "_c") is not { } mb) return null;
            using var mr = Open(mb); if (mr.DataBlock is not Material m) return null;
            var e = new MaterialEdit(m); var info = new HeroMesh.Paint { Hidden = m.ShaderName != "pbr.vfx" || e.On("F_ADDITIVE_BLEND") || e.On("F_GLASS") || !e.HasTexture("g_tColor"), KeepsTexture = NeedsAlpha(e), CanGlow = e.HasTexture("g_tSelfIllumMask") && !e.On("F_UNLIT") };
            if (!info.Hidden && TryBytes(m.TextureParams["g_tColor"] + "_c") is { } tb)
            {
                using var tr = Open(tb); var t = (Texture)tr.DataBlock!; var mip = 0u; while (Math.Max(t.Width, t.Height) >> (int)mip > 512 && mip + 1 < t.NumMipLevels) mip++;
                using var bmp = t.GenerateBitmap(0, Texture.CubemapFace.PositiveX, mip); (info.Pixels, info.Width, info.Height) = (bmp.Pixels, bmp.Width, bmp.Height);
            }
            return info;
        });
    }

    // ---------- materials ----------
    static byte[]? EditMaterial(byte[] file, Func<MaterialEdit, bool> edit)
    {
        using var r = Open(file);
        if (r.DataBlock is not Material mat) return null;
        var m = new MaterialEdit(mat);
        if (!edit(m)) return null;
        var data = new MemoryStream(); mat.Serialize(data);
        var replace = new Dictionary<string, byte[]> { ["DATA"] = data.ToArray() };
        if (m.NewReferences.Count > 0)
        {
            var refs = r.ExternalReferences ?? throw new InvalidDataException("Material has no reference table");
            foreach (var n in m.NewReferences)
            {
                var i = refs.ResourceRefInfoList.FindIndex(x => string.CompareOrdinal(x.Name, n) > 0);
                refs.ResourceRefInfoList.Insert(i < 0 ? refs.ResourceRefInfoList.Count : i, new ResourceExtRefList.ResourceReferenceInfo { Id = ResourceFile.ResourceId(n), Name = n });
            }
            var ms = new MemoryStream(); refs.Serialize(ms); replace["RERL"] = ms.ToArray();
        }
        return ResourceFile.Rebuild(file, replace);
    }

    /// <summary>MurmurHash2 of the lower-case name, which is how compiled materials refer to game values.</summary>
    internal static uint NameHash(string s)
    {
        const uint k = 0x5bd1e995; var d = Encoding.ASCII.GetBytes(s.ToLowerInvariant()); var h = 0x31415926 ^ (uint)d.Length; var i = 0;
        for (; d.Length - i >= 4; i += 4) { var x = BitConverter.ToUInt32(d, i) * k; h = h * k ^ (x ^ x >> 24) * k; }
        var left = d.Length - i; if (left > 2) h ^= (uint)d[i + 2] << 16; if (left > 1) h ^= (uint)d[i + 1] << 8; if (left > 0) h = (h ^ d[i]) * k;
        h = (h ^ h >> 13) * k; return h ^ h >> 15;
    }

    sealed class MaterialEdit(Material mat)
    {
        readonly KVObject root = mat.Data;
        public string Shader => mat.ShaderName;
        public SortedSet<string> NewReferences { get; } = new(StringComparer.Ordinal);
        public bool On(string flag) => mat.IntParams.TryGetValue(flag, out var v) && v != 0;
        public string[] TextureNames() => [.. mat.TextureParams.Keys];
        public bool HasTexture(string n) => mat.TextureParams.ContainsKey(n);

        public bool Texture(string name, string path)
        {
            foreach (var e in root["m_textureParams"].Elements)
                if (Str(e, "m_name") == name) { e["m_pValue"] = new KVObject(path) { Flag = KVFlag.Resource }; NewReferences.Add(path); return true; }
            return false;
        }
        public void Vector(string n, double x, double y, double z, double w) => Set("m_vectorParams", n, "m_value", KVObject.Array([new(x), new(y), new(z), new(w)]));
        public void Float(string n, double v) => Set("m_floatParams", n, "m_flValue", new KVObject(v));
        public void Int(string n, int v) => Set("m_intParams", n, "m_nValue", new KVObject(v));

        public double[] Get(string n, double[] otherwise) => root["m_vectorParams"].Elements.FirstOrDefault(e => Str(e, "m_name") == n) is { } e ? [.. e["m_value"].Elements.Take(3).Select(x => x.ToDouble())] : otherwise;
        const string Team = "$ent_local_team";
        /// <summary>Writes "return $ent_local_team ? mine : theirs", in the same form as the game's own "$ent_invuln ? a : b" materials.</summary>
        public void ByTeam(string name, double[] mine, double[] theirs)
        {
            DropDynamic(name); var code = new List<byte> { 0x19 }; code.AddRange(BitConverter.GetBytes(NameHash(Team)));
            byte[] Value(double[] v) => [.. v.SelectMany(x => (byte[])[7, .. BitConverter.GetBytes((float)x)]), .. v.Length == 3 ? (byte[])[6, 0x19, 0] : []];
            byte[] a = Value(mine), b = Value(theirs); ushort yes = 10, no = (ushort)(yes + a.Length + 3), end = (ushort)(no + b.Length);
            code.AddRange([4, .. BitConverter.GetBytes(yes), .. BitConverter.GetBytes(no), .. a, 2, .. BitConverter.GetBytes(end), .. b, 0]);
            var item = KVObject.Collection([new("m_name", new KVObject(name)), new("m_value", KVObject.Blob([.. code]))]);
            root["m_dynamicParams"] = KVObject.Array([.. List("m_dynamicParams"), item]);
            if (!List("m_renderAttributesUsed").Any(x => x.ToString() == Team)) root["m_renderAttributesUsed"] = KVObject.Array([.. List("m_renderAttributesUsed"), new KVObject(Team)]);
            IEnumerable<KVObject> List(string n) => root.TryGetValue(n, out var l) && l.IsArray ? l.Elements : [];
        }

        /// <summary>Removes game-driven values that would override ours.</summary>
        public void DropDynamic(string part)
        {
            foreach (var l in new[] { "m_dynamicParams", "m_dynamicTextureParams" })
                if (root.TryGetValue(l, out var d) && d.IsArray && d.Count > 0) root[l] = KVObject.Array(d.Elements.Where(e => Str(e, "m_name")?.Contains(part) != true).ToList());
        }

        void Set(string list, string name, string key, KVObject value)
        {
            var old = root[list].Elements.ToList();
            if (old.FirstOrDefault(e => Str(e, "m_name") == name) is { } hit) { hit[key] = value; return; }
            var item = KVObject.Collection([new("m_name", new KVObject(name)), new(key, value)]);
            var i = old.FindIndex(e => string.Compare(Str(e, "m_name"), name, StringComparison.OrdinalIgnoreCase) > 0);
            old.Insert(i < 0 ? old.Count : i, item);
            root[list] = KVObject.Array(old);
        }
    }

    // ---------- writing ----------
    public void Write(string path)
    {
        var tmp = path + ".tmp";
        using (var p = new Package())
        {
            foreach (var (name, data) in output) p.AddFile(name, data);
            p.Write(tmp);
        }
        File.Move(tmp, path, true);
    }
}
