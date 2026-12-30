using System.Diagnostics;
using System.Text.RegularExpressions;
using DeadTint.Core;
using ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;

// Usage: DeadTint.Tests <temp folder>. Reads the installed game, writes only to the temp folder.
var tmp = Path.GetFullPath(args.Length > 0 ? args[0] : "tmp"); Directory.CreateDirectory(tmp);
int ok = 0, bad = 0; var gate = new Lock(); var sw = Stopwatch.StartNew();
void Check(string name, bool pass, string info = "") { lock (gate) { if (pass) ok++; else bad++; Console.WriteLine($"{(pass ? "ok  " : "FAIL")} {name} {info}"); } }
void Section(string n, Action a) { try { a(); } catch (Exception e) { Check(n + " threw", false, e.ToString()[..Math.Min(900, e.ToString().Length)]); } }
static Resource Open(byte[] b) { var r = new Resource(); r.Read(new MemoryStream(b)); return r; }
static ValveKeyValue.KVObject Root(Resource r) => ((BinaryKV3)r.DataBlock!).Data.Root;
static (int R, int G, int B, int A) Pixel(byte[] b) { using var r = Open(b); using var bmp = ((Texture)r.DataBlock!).GenerateBitmap(); var p = bmp.GetPixel(0, 0); return (p.Red, p.Green, p.Blue, p.Alpha); }

var game = GameInstall.Detect() ?? throw new Exception("Deadlock not found");
Console.WriteLine(game);

var jobs = new List<Action>
{
    () => Section("unit", () =>
    {
        Check("resource id", ResourceFile.ResourceId("materials/default/default_ao_tga_559f1ac6.vtex") == 0x37E974BC8ED61ED7);
        Check("resource id 2", ResourceFile.ResourceId("models/heroes_staging/haze/materials/haze_v2_color_psd_c0532a7e.vtex") == 0x175323EECED45754);
        var gi = Stock(); var once = GameInstall.PatchGameInfo(gi);
        Check("gameinfo patched once", GameInstall.PatchGameInfo(once) == once);
        Check("own folder first", once.IndexOf("Game\t\t\t\tcitadel/deadtint") is > 0 and var o && o < once.IndexOf("Game\t\t\t\tcitadel/addons"));
        var moved = once.Replace("citadel/deadtint", "@@").Replace("citadel/addons", "citadel/deadtint").Replace("@@", "citadel/addons"); // another tool put itself first
        Check("moves itself back to first", GameInstall.PatchGameInfo(moved) is var fixedUp && fixedUp.IndexOf("citadel/deadtint") < fixedUp.IndexOf("citadel/addons") && fixedUp.Split("citadel/deadtint").Length == 2);
        int a = once.IndexOf("citadel/addons"), g = once.IndexOf("Game\t\t\t\tcitadel\r\n") is var x && x > 0 ? x : once.IndexOf("Game\t\t\t\tcitadel\n");
        Check("addons before citadel", a > 0 && g > a);
        var i = once.IndexOf("SearchPaths\n"); if (i < 0) i = once.IndexOf("SearchPaths\r\n"); Console.WriteLine(once.Substring(once.IndexOf("Game_LowViolence"), 260));
        Check("rejects unknown gameinfo", Throws(() => GameInstall.PatchGameInfo("nothing here")));
        Check("rgb parse", Rgb.TryParse("0f0", out var c) && c.Hex == "#00FF00" && !Rgb.TryParse("zz", out _));
    }),
    () => Section("preset", () =>
    {
        var none = new Dictionary<string, string>(); var dir = Path.Combine(tmp, "preset"); if (Directory.Exists(dir)) Directory.Delete(dir, true); var g = Path.Combine(dir, "Deadlock", "game", "citadel"); Directory.CreateDirectory(Path.Combine(g, "addons"));
        // A friend's PC: unmodded gameinfo.gi, no CompLock, graphics on other values.
        var cl = Path.Combine(game, "gameinfo.gi.complock-bak"); var plain = File.Exists(cl) ? File.ReadAllText(cl) : Stock(); File.WriteAllText(Path.Combine(g, "gameinfo.gi"), plain); File.WriteAllText(Path.Combine(g, "pak01_dir.vpk"), "x");
        var fog = GameInstall.PatchEngine(plain, new Tweaks { FogOff = true }.Engine()); Check("fog off, and back to every byte", (fog != plain || !File.Exists(cl)) && GameInstall.PatchEngine(fog, new Tweaks { FogOff = true }.Engine()) == fog && GameInstall.PatchEngine(fog, none) == plain);
        Check("refuses unsafe engine lines", !Tweaks.Allowed("sv_cheats", "1") && !Tweaks.Allowed("a_b", "1\" \"x") && !Tweaks.Allowed("a b", "1") && !Tweaks.Allowed("r_drawothermodels", "2") && Tweaks.Allowed("r_farz", "7000") && new Tweaks { Own = { ["sv_cheats"] = "1" } }.Engine().Count == 0);
        Check("own options win over taken over lines", new Tweaks { ViewRatio = 194, Own = { ["r_aspectratio"] = "2.15" } }.Engine()["r_aspectratio"] == "1.94");
        var me = new GameInstall(game); var wav = Path.Combine(dir, "hit.wav"); File.WriteAllBytes(wav, [1, 2, 3]); var sub = Directory.CreateDirectory(Path.Combine(dir, "b")).FullName; File.WriteAllBytes(Path.Combine(sub, "hit.wav"), [4, 5]); var png = Path.Combine(dir, "p.png"); File.WriteAllBytes(png, [9]);
        var mine = new Settings { GameFolder = game, Tweaks = new() { ViewRatio = 194 }, Headshot = new() { Files = [wav, Path.Combine(sub, "hit.wav")] }, Kill = new() { Files = [wav] }, Look = new() { Texture = Look.Image, ImageFile = png }, Skins = [new() { Name = "s", On = true }] };
        var cap = Preset.Capture(mine, me, PlayerSettings.Detect()?.Video); var file = Path.Combine(dir, "Test.deadtint"); Preset.Save(cap, file);
        using (var z = System.IO.Compression.ZipFile.OpenRead(file)) { using var r = new StreamReader(z.GetEntry("settings.json")!.Open()); var t = r.ReadToEnd(); Check("preset has no folders or user name", !t.Contains(@":\\") && !t.Contains(Environment.UserName + "\\") && z.Entries.Count == 4, $"{z.Entries.Count} entries"); }
        var got = Preset.Open(file, Path.Combine(dir, "friend")); Check("sounds with the same name stay apart", got.Headshot.Files.Count == 2 && File.ReadAllBytes(got.Headshot.Files[1]).Length == 2 && got.Kill.Files[0] == got.Headshot.Files[0] && File.ReadAllBytes(got.Look.ImageFile!)[0] == 9);
        var use = Preset.Use(got, new() { GameFolder = g, Skins = [new() { Name = "f", On = true }], SavedLooks = { ["x"] = new() } }); Check("friend keeps folder, skins and looks", use.GameFolder == g && use.Skins is [{ Name: "f", On: false }] && use.SavedLooks.ContainsKey("x") && use.Tweaks.ViewRatio == 194);
        var bad = Path.Combine(dir, "bad.deadtint"); using (var z = new System.IO.Compression.ZipArchive(File.Create(bad), System.IO.Compression.ZipArchiveMode.Create)) { using var w = new StreamWriter(z.CreateEntry("settings.json").Open()); w.Write("{\"Kill\":{\"Files\":[\"x.exe\"]}}"); } File.WriteAllText(bad + "2", "no zip");
        Check("damaged or odd presets are refused", Throws(() => Preset.Open(bad, dir)) && Throws(() => Preset.Open(bad + "2", dir)));
        Check("shared packs leave CompLock out", cap.ToShareableJson() is var sj && Settings.Load(Write("sj.json", sj)) is { CompLock.Count: 0, Graphics.Count: 0, Tweaks.Own.Count: 0 });
        const string v1 = "\"video.cfg\"\r\n{\r\n\t\"setting.defaultres\"\t\t\"2560\"\r\n\t\"setting.mat_viewportscale\"\t\t\"0.67\"\r\n}\r\n"; var vf = Write("video.txt", v1); Graphics.Apply(vf, new Dictionary<string, string> { ["mat_viewportscale"] = "1", ["r_arealights"] = "false", ["defaultres"] = "1" });
        var v2 = File.ReadAllText(vf); Graphics.Restore(vf); Check("graphics options set, resolution kept, put back", v2.Contains("\"2560\"") && v2.Contains("scale\"\t\t\"1\"") && v2.Contains("arealights") && File.ReadAllText(vf).Contains("0.67") && !File.Exists(vf + ".deadtint-backup"));
        // The real thing: take this PC's CompLock setup to the friend's folder.
        if (cap.CompLock.Count == 0) return;
        var other = new GameInstall(g); var now = new Dictionary<string, string>(me.OtherEngine()); Check("engine lines captured", cap.Tweaks.Own.Count > 50 && cap.Tweaks.Own.All(x => now[x.Key] == x.Value) && !cap.Tweaks.Own.ContainsKey("r_aspectratio"), $"{cap.Tweaks.Own.Count} lines, fog off {cap.Tweaks.FogOff}, {cap.Graphics.Count} graphics");
        var log = new Progress<string>(); var packs = CompLock.Get(use.CompLock, other.Addons, log, Path.Combine(tmp, "complock")); Check("CompLock's packs come from its site", packs.Count == cap.CompLock.Count, string.Join(", ", packs.Select(Path.GetFileName)));
        Check("already installed packs are not fetched again", CompLock.Get(use.CompLock, me.Addons, null, Path.Combine(tmp, "never")).Count == 0 && !Directory.Exists(Path.Combine(tmp, "never")));
        using var b = new PackBuilder(game, packs); b.Build(new() { RecolourHeroes = false, RecolourTracers = true }); var eng = use.Tweaks.Engine(); Check("installs once", other.Install(b, eng, packs) && !other.Install(b, eng, packs) && other.IsActive());
        var a = me.OtherEngine(); var f2 = other.OtherEngine().Count; var text = File.ReadAllText(other.GameInfo); Check("friend has the same engine lines", eng.Where(x => x.Key != GameInstall.Fog).All(x => text.Contains($"\"{x.Key}\" \"{x.Value}\"")) && cap.Tweaks.FogOff == text.Contains("\"VolumetricFog\" \"0\""), $"{eng.Count}");
        var mineP = Directory.GetFiles(me.Addons, "pak*_dir.vpk").Select(CompLock.Hash).ToHashSet(); var theirs = Directory.GetFiles(other.Folder, "pak*_dir.vpk").Where(x => x != other.PackPath).Select(CompLock.Hash).ToList(); Check("friend has the same packs, byte for byte", theirs.Count == cap.CompLock.Count && theirs.All(mineP.Contains), $"{theirs.Count(mineP.Contains)}/{theirs.Count}");
        other.Remove(); Check("removing leaves nothing behind", !Directory.Exists(other.Folder) && File.ReadAllText(other.GameInfo) is var end && !end.Contains("DeadTint") && !end.Contains("deadtint"));
        string Write(string n, string t) { var p = Path.Combine(dir, n); File.WriteAllText(p, t); return p; }
    }),
    () => Section("heroes", () =>
    {
        using var b = new PackBuilder(game); var heroes = b.Heroes();
        Check("hero list", heroes.Count > 30, $"{heroes.Count}: {string.Join(", ", heroes.Select(h => h.Name))}");
        var s = new Settings { HeroColour = "#00FF00", PerHero = { ["hero_haze"] = "#FF8040" } };
        b.Build(s); Validate("solid", b);
        var t = b.Files["materials/deadtint/flat_00ff00.vtex_c"]; Check("green texture", Pixel(t) == (0, 255, 0, 255), Pixel(t).ToString());
        Check("orange texture", Pixel(b.Files["materials/deadtint/flat_ff8040.vtex_c"]) == (255, 128, 64, 255), Pixel(b.Files["materials/deadtint/flat_ff8040.vtex_c"]).ToString());
        using var hz = Open(b.Files["models/heroes_staging/haze/materials/hazev2.vmat_c"]); var m = (Material)hz.DataBlock!;
        Check("haze own colour", m.TextureParams["g_tColor"] == "materials/deadtint/flat_ff8040.vtex", m.TextureParams["g_tColor"]);
        Check("haze normal kept", m.TextureParams["g_tNormalRoughness"].Contains("haze"));
        var none = heroes.Where(h => !b.Files.Keys.Any(k => h.Models.Any(q => k.StartsWith(string.Join('/', q.Split('/')[..3]))))).Select(h => h.Name).ToList();
        Console.WriteLine("heroes whose materials live only in another folder: " + string.Join(", ", none));
        using var b2 = new PackBuilder(game); b2.Build(new() { HeroColour = "#3366CC", KeepDetail = true }); Validate("detail", b2);
        Check("detail mode adds no textures", !b2.Files.Keys.Any(k => k.EndsWith("vtex_c")));
    }),
    () => Section("map", () =>
    {
        foreach (var (hex, want) in new[] { ("#000000", (0, 0, 0)), ("#3366CC", (0x33, 0x66, 0xCC)), ("#FFFFFF", (255, 255, 255)) })
        {
            using var p = new Package(); p.Read(Path.Combine(game, "pak01_dir.vpk"));
            p.ReadEntry(p.FindEntry("materials/skybox/sky_alpha_matte_vmat_g_tskytexture_298cc46b.vtex_c")!, out byte[] cube);
            var f = FlatTexture.SkyCube(cube, Rgb.Parse(hex)); using var r = Open(f); using var bmp = ((Texture)r.DataBlock!).GenerateBitmap();
            var px = bmp.GetPixelSpan(); // half-float or 8-bit depending on decoder
            var c = bmp.GetPixel(0, 0); Check($"sky {hex}", cube.Length == f.Length && Near(c.Red, want.Item1) && Near(c.Green, want.Item2) && Near(c.Blue, want.Item3), $"decoded {c} colourtype {bmp.ColorType}");
        }
        using var b = new PackBuilder(game); var t = Stopwatch.StartNew();
        b.Build(new() { RecolourHeroes = false, MapTheme = "Smooth White", ReplaceSky = true }); Console.WriteLine($"map build {t.ElapsedMilliseconds} ms");
        Validate("map", b);
        var live = new GameInstall(game); using (var lb = new PackBuilder(game, live.OtherPacks()))
        {
            lb.Build(new() { HeroColour = "#B026FF", MapTheme = "Smooth White", ReplaceSky = true }); Validate("on top of your installed packs", lb);
            Console.WriteLine("overlap: " + string.Join(", ", live.Conflicts(lb.Files.Keys)));
            Console.WriteLine($"restart needed right now: {live.NeedsRestart()}");
        }
        Check("hero testing walls covered", b.Files.ContainsKey("materials/brick/brick_wall01.vmat_c"));
        Check("map sky covered", b.Files.ContainsKey("materials/skybox/dl_midtown_winter_01.vmat_c"));
        Check("clouds hidden", b.Files.ContainsKey("models/clouds/blender/sky_funnelcloud_02.vmdl_c"));
        Check("no hero/npc files", !b.Files.Keys.Any(k => k.Contains("heroes") || k.StartsWith("models/npc")));
        var total = b.MapMaterials().Count(); Console.WriteLine($"map materials {total}, changed {b.Files.Keys.Count(k => k.EndsWith("vmat_c") && !k.Contains("skybox"))}");
    }),
    () => Section("sound", () =>
    {
        string W(string n) => Path.Combine(tmp, n);
        using var b = new PackBuilder(game);
        b.Build(new() { RecolourHeroes = false, GunVolume = 50, Headshot = new() { File = W("t.ogg"), Volume = 200 }, Body = new() { File = W("t.wav"), Semitones = 12 }, Kill = new() { File = W("t.mp3"), Semitones = -12 } });
        Validate("sound", b);
        using var d = Open(b.Files["soundevents/damage.vsndevts_c"]); var crit = Root(d)["Damage.Send.Crit"];
        Check("crit file", crit["vsnd_files"].Elements.Single().ToString() == "sounds/hit_indicators/damage_send_crit_01.vsnd");
        Check("crit at 200% stays below the game's own 6.5 dB", Math.Abs(crit["volume"].ToDouble() - 5) < .01, crit["volume"].ToString());
        double Len(string n) { using var r = Open(b.Files[$"sounds/hit_indicators/damage_send_{n switch { "headshot" => "crit", "body" => "default", _ => "lethal" }}_01.vsnd_c"]); return ((Sound)r.DataBlock!).Duration; }
        Check("leading silence trimmed (0.5s silence + 1s tone)", Len("headshot") - 1 is > .02 and < .13, Len("headshot").ToString("0.000"));
        Check("+12 semitones halves length", Len("body") - .5 is > .02 and < .13, Len("body").ToString("0.000"));
        Check("-12 semitones doubles length", Len("kill") - 2 is > -.02 and < .19, Len("kill").ToString("0.000"));
        using var hz = Open(b.Files["soundevents/hero/haze.vsndevts_c"]);
        Check("haze gun 2.0 dB - 6.02", Math.Abs(Root(hz)["Haze.Wpn.Fire.Main"]["volume"].ToDouble() + 4.02) < .01);
        Check("reload untouched", Same("soundevents/hero/haze.vsndevts_c", hz, "Haze.Wpn.Reload.Start"));
        using var b0 = new PackBuilder(game); b0.Build(new() { RecolourHeroes = false, GunVolume = 0 }); using var h0 = Open(b0.Files["soundevents/hero/haze.vsndevts_c"]);
        Check("gun silent", Root(h0)["Haze.Wpn.Fire.Main"]["vsnd_files"].Elements.Single().ToString() == "sounds/common/null.vsnd");
        Check("nothing selected is refused", Throws(() => b0.Build(new() { RecolourHeroes = false })));
        var info = System.Text.Encoding.UTF8.GetString(b.Files[PackBuilder.Marker]); Check("pack holds no folders of this PC", info.Contains("t.ogg") && !info.Contains(@":\\") && !info.Contains(Environment.UserName + @"\\") && b.Files.Values.All(d => d.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(@"\Users\" + Environment.UserName)) < 0));
        var look = new Settings { GameFolder = @"C:\Users\someone\g", Look = new() { ImageFile = @"C:\Users\someone\p.png" }, SavedLooks = { ["x"] = new() { ImageFile = @"C:\Users\someone\q.png" } } }; Check("picture and game folder paths are left out too", look.ToShareableJson() is var sj && !sj.Contains("someone") && sj.Contains("p.png") && look.Look.ImageFile!.Contains("someone"));
        Check("missing sound is refused", Throws(() => Audio.Prepare(new() { File = W("missing.wav") })));
    }),
    () => Section("looks", () =>
    {
        const string haze = "models/heroes_staging/haze/materials/hazev2.vmat_c", vyper = "models/heroes_staging/viper/materials/viper_body.vmat_c";
        var pic = Path.Combine(tmp, "pic.png"); using (var b0 = new SkiaSharp.SKBitmap(300, 200)) { b0.Erase(new SkiaSharp.SKColor(20, 200, 90)); using var fs = File.Create(pic); b0.Encode(fs, SkiaSharp.SKEncodedImageFormat.Png, 100); }
        var s = new Settings { Look = new() { Colour = "#B026FF", Texture = "Hex", Second = "#101018", Glow = 60, GlowArea = Look.GlowEdges, GlowColour = "#00FFC8", Flow = true },
            HeroLooks = { ["hero_haze"] = new() { Colour = "#FF8040", Texture = Look.Image, ImageFile = pic, Glow = 100, GlowArea = Look.GlowPattern } } };
        using var b = new PackBuilder(game); b.Build(s); Validate("looks", b);
        using (var r = Open(b.Files[vyper]))
        {
            var m = (Material)r.DataBlock!; Check("glow on", m.IntParams["F_SELF_ILLUM"] == 1 && Math.Abs(m.FloatParams["g_flSelfIllumScale1"] - s.Look.Scale) < .001 && m.TextureParams["g_tSelfIllumMask"] == "materials/deadtint/mask_energy.vtex");
            Check("edge glow range reversed", m.VectorParams["g_vSelfIllumFresnelMaskRange1"] is { X: 1, Y: 0 }); Check("pattern on the body", m.TextureParams["g_tColor"] == "materials/deadtint/hex_b026ff_101018.vtex", m.TextureParams["g_tColor"]);
        }
        using (var r = Open(b.Files[haze])) { var m = (Material)r.DataBlock!; Check("hero's own picture, whole body glow", m.TextureParams["g_tColor"].Contains("/img_") && m.TextureParams["g_tSelfIllumMask"].EndsWith("mask_full.vtex")); }
        // No material may gain or lose a switch other than the glow one: depth, transparency and outline stay as Valve set them.
        using (var p = new Package())
        {
            p.Read(Path.Combine(game, "pak01_dir.vpk")); var odd = new List<string>(); var glowing = 0;
            foreach (var (f, d) in b.Files.Where(x => x.Key.EndsWith("vmat_c")))
            {
                p.ReadEntry(p.FindEntry(f)!, out byte[] sb); using var a = Open(sb); using var n = Open(d); var x = ((Material)a.DataBlock!).IntParams; var y = ((Material)n.DataBlock!).IntParams; if (y.GetValueOrDefault("F_SELF_ILLUM") == 1) glowing++;
                foreach (var k in x.Keys.Union(y.Keys).Where(k => k.StartsWith("F_") && k != "F_SELF_ILLUM")) if (x.GetValueOrDefault(k) != y.GetValueOrDefault(k)) odd.Add(f + " " + k);
            }
            Check("glow changes no depth or transparency switch", odd.Count == 0 && glowing > 100, $"{glowing} glowing {string.Join(" | ", odd.Take(3))}");
        }
        foreach (var (f, d) in b.Files.Where(x => x.Key.Contains("deadtint/hex") || x.Key.Contains("deadtint/img") || x.Key.Contains("mask_energy")))
        {
            using var r = Open(d); var t = (Texture)r.DataBlock!; using var bmp = t.GenerateBitmap(); using var mip = t.GenerateBitmap(0, Texture.CubemapFace.PositiveX, 4); var px = bmp.Pixels;
            var want = f.Contains("hex") ? Patterns.Pixels("Hex", Rgb.Parse("#B026FF"), Rgb.Parse("#101018")) : f.Contains("img") ? Patterns.FromFile(pic) : Patterns.Mask("Energy");
            var err = px.Zip(want, (a, c) => Math.Abs(a.Red - c.Red) + Math.Abs(a.Green - c.Green) + Math.Abs(a.Blue - c.Blue)).Average() / 3; Check("texture decodes " + Path.GetFileName(f), bmp.Width == 512 && t.NumMipLevels == 8 && mip.Width == 32 && px.Length == want.Length && err < 3, $"mean error {err:0.00}");
        }
        foreach (var n in Look.Textures.Where(n => n is not (Look.Solid or Look.Original or Look.Image)))
        {
            if (n == "Carbon") { Check("Carbon weave repeats 8 times", Enumerable.Range(0, 200).All(i => Math.Abs(Patterns.Value(n, i / 200f, .3f) - Patterns.Value(n, i / 200f + .125f, .3f)) < .01f)); continue; } // threads have hard edges everywhere
            var e = 0f; for (var i = 0; i < 64; i++) { var q = i / 64f + .003f; e = Math.Max(e, Math.Max(Math.Abs(Patterns.Value(n, .0001f, q) - Patterns.Value(n, .9999f, q)), Math.Abs(Patterns.Value(n, q, .0001f) - Patterns.Value(n, q, .9999f)))); }
            Check($"{n} tiles without a seam", e < .12f, e.ToString("0.000"));
        }
        Check("missing picture is refused", Throws(() => b.Build(new() { Look = new() { Texture = Look.Image } })));
        var file = Path.Combine(tmp, "old.json"); File.WriteAllText(file, """{"RecolourHeroes":true,"HeroColour":"#B026FF","KeepDetail":true,"PerHero":{"hero_haze":"#FF8040"},"Headshot":{"File":"a.ogg","Volume":120}}""");
        var old = Settings.Load(file); Check("settings from 1.2 carry over", old.Look.Colour == "#B026FF" && old.Look.Texture == Look.Original && old.HeroLooks["hero_haze"] is { Colour: "#FF8040", Texture: Look.Original } && old.Headshot.Files is ["a.ogg"] && old.Headshot.Volume == 120);
        s.Save(file); var again = Settings.Load(file); Check("settings round trip", again.ToJson() == s.ToJson() && again.Look.Texture == "Hex" && !File.ReadAllText(file).Contains("PatternKey"));
    }),
    () => Section("tracers", () =>
    {
        using var b = new PackBuilder(game); var few = b.TracerFiles(false); var all = b.TracerFiles(true); Check("tracer files", few.Count > 150 && all.Count > few.Count && !all.Any(f => f.Contains("trooper") || f.Contains("npc")), $"{few.Count} tracers, {all.Count} with flashes");
        b.Build(new() { RecolourHeroes = false, RecolourTracers = true, TracerColour = "#FF0080", TracerSize = 100, TracerSolid = false }); Validate("tracers", b);
        using var p = new Package(); p.Read(Path.Combine(game, "pak01_dir.vpk")); var bad = new List<string>(); int colours = 0;
        foreach (var (f, d) in b.Files.Where(x => x.Key.EndsWith("vpcf_c")))
        {
            p.ReadEntry(p.FindEntry(f)!, out byte[] sb); using var a = Open(sb); using var n = Open(d); Compare(((KeyValuesOrNTRO)a.DataBlock!).Data, ((KeyValuesOrNTRO)n.DataBlock!).Data, "", f);
        }
        Check("only colours differ in tracers", bad.Count == 0 && colours > 500, $"{colours} colours changed {string.Join(" | ", bad.Take(4))}");
        void Compare(ValveKeyValue.KVObject x, ValveKeyValue.KVObject y, string at, string f)
        {
            if (Regex.IsMatch(at, @"\.(m_ConstantColor|m_Color\w*|m_LiteralColor)$"))
            {
                var c = y.Elements.Select(e => e.ToInt32()).ToArray(); if (Regex.IsMatch(at, "m_(LiteralColor|Color)$") && x.Elements.Select(e => e.ToInt32()).SequenceEqual(c)) return; // sizes, offsets and shell casings use the same fields without being bullet colours
                if (c[1] != 0 || Math.Abs(c[2] - c[0] * 128 / 255.0) > 1.1) bad.Add($"{f}{at} = {string.Join(",", c)}"); colours++;
                if (x.IsArray && x.Count == 4 && x.Elements.Last().ToInt32() != c[^1]) bad.Add($"{f}{at} alpha"); return;
            }
            if (x.IsCollection && y.IsCollection) { foreach (var k in x.Children.Select(c => c.Key).Union(y.Children.Select(c => c.Key))) { var hx = x.TryGetValue(k, out var vx); if (y.TryGetValue(k, out var vy) && (hx || Regex.IsMatch(k, "Color"))) Compare(hx ? vx! : vy, vy, at + "." + k, f); else bad.Add($"{f}{at}.{k} missing"); } }
            else if (x.IsArray && y.IsArray) { if (x.Count != y.Count) bad.Add($"{f}{at} length"); else foreach (var (i, j) in x.Elements.Zip(y.Elements)) Compare(i, j, at, f); }
            else if (x.ToString() != y.ToString()) bad.Add($"{f}{at}: {x} -> {y}");
        }
    }),
    () => Section("big tracers", () =>
    {
        using var a = new PackBuilder(game); using var b = new PackBuilder(game); Settings T(int size, bool solid) => new() { RecolourHeroes = false, RecolourTracers = true, TracerSize = size, TracerSolid = solid }; a.Build(T(100, false)); b.Build(T(300, true)); Validate("big tracers", b);
        double N(ValveKeyValue.KVObject r, string k, double d) => !r.TryGetValue(k, out var o) ? d : o.IsCollection ? o["m_nType"].ToString() == "PF_TYPE_LITERAL" ? o["m_flLiteralValue"].ToDouble() : double.NaN : o.ToDouble();
        int scaled = 0, solid = 0, added = 0, files = 0, seen = 0; var bad = new List<string>(); var few = b.TracerFiles(false).ToHashSet();
        foreach (var (f, d) in b.Files.Where(x => x.Key.EndsWith("vpcf_c")))
        {
            if (!few.Contains(f[..^2])) { if (!d.SequenceEqual(a.Files[f])) bad.Add(f + " flash changed"); continue; }
            using var x = Open(a.Files[f]); using var y = Open(d); var p = ((KeyValuesOrNTRO)x.DataBlock!).Data; var q = ((KeyValuesOrNTRO)y.DataBlock!).Data; if (!p.TryGetValue("m_Renderers", out var pr) || !pr.IsArray) continue; var any = false; var drawn = false;
            foreach (var (o, n) in pr.Elements.Zip(q["m_Renderers"].Elements))
            {
                var c = o["_class"].ToString(); if (c is not ("C_OP_RenderRopes" or "C_OP_RenderSprites" or "C_OP_RenderTrails")) { if (o.ToString() != n.ToString()) bad.Add(f + " " + c); continue; }
                drawn = true; var want = N(o, "m_flRadiusScale", 1) * (c.EndsWith("Sprites") ? 2 : 3); if (Math.Abs(N(n, "m_flRadiusScale", 1) - want) > .001 * want) bad.Add($"{f} size {N(n, "m_flRadiusScale", 1)} not {want}"); else scaled++;
                if (n.TryGetValue("m_nOutputBlendMode", out var bm) && bm.ToString()!.EndsWith("_ADD")) added++; else { solid++; any = true; }
            }
            if (drawn) { files++; if (any) seen++; }
        }
        Check("tracers three times the size, flashes unchanged", bad.Count == 0 && scaled > 250, $"{scaled} parts {string.Join(" | ", bad.Take(3))}"); Check("most tracers solid", solid > added * 2, $"{solid} solid, {added} still added light; {seen} of {files} files have a solid part");
    }),
    () => Section("enemies only", () =>
    {
        using var b = new PackBuilder(game); b.Build(new() { EnemiesOnly = true, Look = new() { Colour = "#00FF00", Glow = 40 } }); Validate("enemies", b); using var p = new Package(); p.Read(Path.Combine(game, "pak01_dir.vpk"));
        Check("name ids match the game's", PackBuilder.NameHash("$ent_invuln") == 0x438E282F && PackBuilder.NameHash("$SELFILLUM") == 0xBAD34216);
        int n = 0, alt = 0; var bad = new List<string>();
        foreach (var (f, d) in b.Files.Where(x => x.Key.EndsWith("vmat_c")))
        {
            p.ReadEntry(p.FindEntry(f)!, out byte[] sb); using var o = Open(sb); using var r = Open(d); var m = (Material)r.DataBlock!; var was = (Material)o.DataBlock!; n++;
            foreach (var t in new[] { "g_tColor", "g_tNormalRoughness", "g_tNprTransmissiveColor" }) if (was.TextureParams.GetValueOrDefault(t) != m.TextureParams.GetValueOrDefault(t)) bad.Add(f + " " + t);
            var x = m.DynamicExpressions.ToDictionary(e => e.Key, e => e.Value.ToString()!); if (x.TryGetValue("g_flAltTextureAmount1", out var am) && am.Contains("$ent_local_team")) { alt++; if (am.Replace(" ", "") != "return$ent_local_team?0:1;") bad.Add(f + " " + am); if (!m.TextureParams["g_tAltColor_Reveal"].Contains("deadtint")) bad.Add(f + " no look"); }
            else if (!x.GetValueOrDefault("g_vColorTint1", "").Contains("$ent_local_team")) bad.Add(f + " no switch");
        }
        Check("team decides the look, own team's textures untouched", bad.Count == 0 && n > 300 && alt > n / 2, $"{n} materials, {alt} with the full look, rest tinted {string.Join(" | ", bad.Take(3))}");
    }),
    () => Section("loud sounds", () =>
    {
        var rng = new Random(1); var bad = new List<string>(); double worst = 0, gain = 0; int n = 0;
        void Test(string name, Pcm p)
        {
            var q = Audio.WithVolume(p, 200); int top = q.Samples.Max(s => Math.Abs((int)s)), flat = 0, run = 0; for (var i = 1; i < q.Samples.Length; i++) { run = q.Samples[i] == q.Samples[i - 1] && Math.Abs((int)q.Samples[i]) > 30000 && Math.Abs(p.Samples[i] - p.Samples[i - 1]) > 150 ? run + 1 : 0; flat = Math.Max(flat, run); } // some files are already cut off at the source
            double Rms(short[] s) => Math.Sqrt(s.Average(v => (double)v * v)); n++; gain += 20 * Math.Log10(Rms(q.Samples) / Math.Max(1, Rms(p.Samples))); worst = Math.Max(worst, top); if (top > 32000 || flat > 3 && p.Samples.Length > 100) bad.Add($"{name} top {top} flat {flat}");
        }
        for (var k = 0; k < 6; k++) { var f = 40 * Math.Pow(3, k); Test($"tone {f:0}", new([.. Enumerable.Range(0, 22050).Select(i => (short)(31000 * Math.Sin(i * f * Math.Tau / 44100) * Math.Exp(-i / 6000.0)))], 44100, 1)); }
        Check("200% never cuts off", bad.Count == 0, $"highest {worst / 32767:0.000}, {gain / n:0.0} dB louder {string.Join(" | ", bad.Take(3))}");
        var dir = Path.Combine(AppContext.BaseDirectory, "../../../../dist/Sounds"); if (!Directory.Exists(dir)) return; var broken = new System.Collections.Concurrent.ConcurrentBag<string>(); bad.Clear(); n = 0; gain = 0;
        foreach (var f in Directory.GetFiles(dir)) try { var p = Audio.Prepare(new(), f); if (p.Samples.All(v => Math.Abs((int)v) < 50)) broken.Add(Path.GetFileName(f) + " (silent)"); else Test(Path.GetFileName(f), p); } catch (Exception e) { broken.Add(Path.GetFileName(f) + ": " + e.Message); }
        Check("library sounds at 200%", bad.Count == 0, $"{n} fine, {gain / n:0.0} dB louder; {bad.Count} not: {string.Join(" | ", bad.Take(5))}; unusable: {string.Join(" | ", broken)}");
        // A sound that starts slowly is cut off by the next hit before anyone hears it.
        var slow = new System.Collections.Concurrent.ConcurrentBag<string>(); var level = new System.Collections.Concurrent.ConcurrentBag<double>();
        Parallel.ForEach(Directory.GetFiles(dir), new ParallelOptions { MaxDegreeOfParallelism = 4 }, f =>
        {
            Pcm p; try { p = Audio.Finish(new(), f); } catch { return; } double At(int i) => Math.Sqrt(p.Samples.Skip(i).Take(441).Sum(v => (double)v * v) / 441) / 32768;
            var w = Enumerable.Range(0, p.Samples.Length / 441 + 1).Select(i => At(i * 441)).ToArray(); var max = w.Max(); if (max < .001) return;
            level.Add(20 * Math.Log10(max)); if (Array.FindIndex(w, x => x >= max * .2) > 4 || p.Samples.Max(v => Math.Abs((int)v)) > 32000) slow.Add(Path.GetFileName(f));
        });
        Check("library sounds are loud within 50 ms", slow.IsEmpty && level.Count > 400, $"{level.Count} sounds, loudest part {level.Min():0.0} to {level.Max():0.0} dB, middle {level.Order().ElementAt(level.Count / 2):0.0} dB {string.Join(" | ", slow.Take(5))}");
    }),
    () => Section("several sounds", () =>
    {
        string W(string n) => Path.Combine(tmp, n); using var b = new PackBuilder(game);
        b.Build(new() { RecolourHeroes = false, Headshot = new() { Files = [W("t.ogg"), W("t.wav"), W("t.mp3")] }, Body = new() { Files = [W("t.wav")] } }); Validate("several sounds", b);
        using var d = Open(b.Files["soundevents/damage.vsndevts_c"]); var l = Root(d)["Damage.Send.Crit"]["vsnd_files"].Elements.Select(e => e.ToString()).ToArray();
        Check("three headshot files listed", l is ["sounds/hit_indicators/damage_send_crit_01.vsnd", "sounds/hit_indicators/damage_send_crit_02.vsnd", "sounds/hit_indicators/damage_send_crit_03.vsnd"] && l.All(f => b.Files.ContainsKey(f + "_c")));
        Check("one body file", Root(d)["Damage.Send"]["vsnd_files"].Count == 1); Check("kill sound untouched", Same("soundevents/damage.vsndevts_c", d, "Damage.Send.Lethal"));
        // The bug up to 2.2.2: only Damage.Send had the new sound, but a hit starts Damage.Receive.
        string[] On(string e) => [.. Root(d)[e]["vsnd_files"].Elements.Select(x => x.ToString()!)]; var hitEvents = new[] { "Damage.Receive.Crit", "Damage.Receive.Default", "Damage.Receive.Bullet.Minor", "Damage.Receive.NPC" };
        Check("events started by a hit play the new sounds", On("Damage.Receive.Crit").SequenceEqual(On("Damage.Send.Crit")) && hitEvents.Skip(1).All(e => On(e).SequenceEqual(On("Damage.Send"))));
        Check("they are audible: not blocked, normal pitch and level", hitEvents.All(e => !Root(d)[e].ContainsKey("block_attacker") && Root(d)[e]["pitch"].ToDouble() == 1 && Root(d)[e]["volume"].ToDouble() is >= 0 and <= 6.5));
        Check("bullets hitting you keep the game's sound", !b.Files.ContainsKey("soundevents/player.vsndevts_c"));
        using var p = new Package(); p.Read(Path.Combine(game, "pak01_dir.vpk")); byte[] G(string f) { p.ReadEntry(p.FindEntry(f)!, out byte[] x); return x; }
        {
            var f = b.Files["sounds/hit_indicators/damage_send_crit_01.vsnd_c"]; using var r = Open(f); using var o = Open(G("sounds/hit_indicators/damage_send_crit_01.vsnd_c")); var s = (Sound)r.DataBlock!; var q = (Sound)o.DataBlock!;
            Check("sound has the game's own format", s.SoundType == q.SoundType && s.SampleRate == q.SampleRate && r.Blocks.Select(x => x.Type).SequenceEqual(o.Blocks.Select(x => x.Type)) && f.Length - r.FileSize == s.StreamingDataSize, $"{s.SoundType} {s.SampleRate} Hz {s.Channels} ch, {s.Duration:0.000} s, first bytes {Convert.ToHexString(f, (int)r.FileSize, 4)}");
            var want = Audio.Prepare(new() { File = W("t.ogg") }); File.WriteAllBytes(W("back.mp3"), f[(int)r.FileSize..]); using var back = new NAudio.Wave.AudioFileReader(W("back.mp3"));
            var x2 = new float[44100 * 3]; var n = NAudio.Wave.WaveExtensionMethods.ToSampleProvider(back).Read(x2.AsSpan()); var on = Array.FindIndex(x2, v => Math.Abs(v) > .2f); double Rms(IEnumerable<double> v) => Math.Sqrt(v.Average(a => a * a));
            var db = 20 * Math.Log10(Rms(x2.Skip(on + 4000).Take(30000).Select(v => (double)v)) / Rms(want.Samples.Skip(4000).Take(30000).Select(v => v / 32768.0))); Check("MP3 plays back as the same sound", Math.Abs(db) < .7 && n > want.Samples.Length, $"starts after {on / 44.1:0} ms, level {db:+0.0;-0.0} dB");
        }
        var other = On("Damage.Receive.Melee.T1"); Check("heavy melee keeps the game's sound", other.Length == 6 && other.All(f => b.Files[f + "_c"].SequenceEqual(G("sounds/hit_indicators/" + Path.GetFileName(f) + "_c"))));
        var dup = Root(d).Children.Where(c => !c.Key.StartsWith("Damage.Send") && !hitEvents.Contains(c.Key) && c.Value.IsCollection && c.Value.TryGetValue("vsnd_files", out var vf) && vf.IsArray && vf.Elements.Any(x => b.Files.ContainsKey(x + "_c") && !x.ToString()!.Contains("/stock/"))).Select(c => c.Key).ToArray(); Check("no other event picks up the new files", dup.Length == 0, string.Join(",", dup));
        Check("all six game slots replaced", Enumerable.Range(1, 6).All(i => { using var r = Open(b.Files[$"sounds/hit_indicators/damage_send_crit_0{i}.vsnd_c"]); return ((Sound)r.DataBlock!).SoundType.ToString() == "MP3"; }));
        using (var r = Open(b.Files["sounds/hit_indicators/damage_send_default_01.vsnd_c"])) { var c = r.Blocks.OfType<BinaryKV3>().First().Data.Root["m_pEnvelopeAnalyzer"]["m_curve"]; Check("loudness curve written", c["m_spline"].Count > 10 && c["m_spline"].Count == c["m_tangents"].Count && c["m_spline"].Elements.Max(x => x["y"].ToDouble()) > .1); }
    }),
    () => Section("preview", () =>
    {
        using var b = new PackBuilder(game); var heroes = b.Heroes(); var r = new Renderer(); var failed = new List<string>(); const int w = 200, h = 230; var cols = 9; var rows = (heroes.Count + cols - 1) / cols;
        var sheet = new int[w * cols * h * rows]; var buf = new int[w * h]; long load = 0, most = 0; var skin = new Renderer.Skin(new() { Colour = "#B026FF", Glow = 35, GlowArea = Look.GlowEdges, GlowColour = "#00FFC8" });
        for (var i = 0; i < heroes.Count; i++)
            try
            {
                var t = Stopwatch.StartNew(); var m = b.LoadMesh(heroes[i]); load = Math.Max(load, t.ElapsedMilliseconds); t.Restart(); r.Render(m, skin, null, 1, .5f, .08f, 1, 0, w, h, buf); most = Math.Max(most, t.ElapsedMilliseconds);
                var seen = buf.Count(p => (p >> 24 & 255) > 200); if (seen < w * h / 25) failed.Add($"{heroes[i].Name} covers {seen}"); for (var y = 0; y < h; y++) Array.Copy(buf, y * w, sheet, ((i / cols * h) + y) * w * cols + i % cols * w, w);
            }
            catch (Exception e) { failed.Add($"{heroes[i].Name}: {e.Message}"); }
        Save("heroes.png", sheet, w * cols, h * rows); Check("every hero previews", failed.Count == 0, $"{heroes.Count} heroes, slowest load {load} ms, slowest frame {most} ms; {string.Join(" | ", failed)}");
        var v = b.LoadMesh(heroes.First(x => x.Id == "hero_viper")); Look[] looks = [new() { Colour = "#B026FF" }, new() { Colour = "#B026FF", Texture = Look.Original }, .. Look.Textures.Where(n => n is not (Look.Solid or Look.Original or Look.Image)).Select(n => new Look { Colour = "#B026FF", Texture = n, Second = "#101018", Glow = n is "Lava" or "Galaxy" ? 60 : 0, GlowArea = Look.GlowPattern }), new() { Colour = "#B026FF", Glow = 50 }, new() { Colour = "#B026FF", Glow = 70, GlowArea = Look.GlowEdges, GlowColour = "#00FFC8" }];
        const int W2 = 360, H2 = 400; var s2 = new int[W2 * 5 * H2 * 2]; var b2 = new int[W2 * H2];
        for (var i = 0; i < 10; i++) { r.Render(v, new(looks[i]), null, 1, .5f, .08f, 1, 0, W2, H2, b2); for (var y = 0; y < H2; y++) Array.Copy(b2, y * W2, s2, ((i / 5 * H2) + y) * W2 * 5 + i % 5 * W2, W2); }
        Save("looks.png", s2, W2 * 5, H2 * 2);
        void Save(string n, int[] px, int pw, int ph) { using var bmp = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(pw, ph, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul)); System.Runtime.InteropServices.Marshal.Copy(px, 0, bmp.GetPixels(), px.Length); using var o = new SkiaSharp.SKBitmap(pw, ph); using (var c = new SkiaSharp.SKCanvas(o)) { c.Clear(new(18, 18, 26)); using var im = SkiaSharp.SKImage.FromBitmap(bmp); c.DrawImage(im, 0, 0); } using var fs = File.Create(Path.Combine(tmp, n)); o.Encode(fs, SkiaSharp.SKEncodedImageFormat.Png, 90); }
    }),
    () => Section("engine settings", () =>
    {
        var none = new Dictionary<string, string>(); var stock = Stock(); var t = new Tweaks { ViewRatio = 260, CumulativeDamage = true, ClothOff = true, RagdollsOff = true, HealthTicksOff = true, LighterEngine = true }; var set = t.Engine();
        var cl = Path.Combine(game, "gameinfo.gi.complock-bak"); var plain = File.Exists(cl) ? File.ReadAllText(cl) : null; // the unmodded file, if CompLock kept one
        foreach (var (name, text0) in new[] { ("current", stock), ("unmodded", plain) })
        {
            if (text0 == null) continue; var text = GameInstall.PatchEngine(text0, none); var on = GameInstall.PatchEngine(text, set);
            Check($"{name}: each setting active once with our value", set.All(x => Regex.Matches(on, $@"(?m)^[ \t]*""?{x.Key}""?[ \t]+""?([^\s""]+)") is [var one] && one.Groups[1].Value == x.Value), string.Join(",", set.Where(x => Regex.Matches(on, $@"(?m)^[ \t]*""?{x.Key}""?[ \t]").Count != 1).Select(x => x.Key)));
            Check($"{name}: applying twice changes nothing, turning off restores every byte", GameInstall.PatchEngine(on, set) == on && GameInstall.PatchEngine(on, none) == text);
            var cv = ValveKeyValue.KVSerializer.Create(ValveKeyValue.KVSerializationFormat.KeyValues1Text).Deserialize(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(on))).Root["ConVars"];
            Check($"{name}: file still parses with every setting", set.All(x => cv.ContainsKey(x.Key)) && cv.ContainsKey("sv_maxunlag"), $"r_aspectratio = {cv["r_aspectratio"]}");
        }
        Check("view angle", Math.Abs(Tweaks.Degrees(178) - 106) < .01 && Math.Round(Tweaks.Degrees(260)) is 125 or 126, Tweaks.Degrees(260).ToString("0.0")); Check("nothing set by default", new Tweaks().Engine().Count == 0 && !new Tweaks().ChangesFiles);
    }),
    () => Section("crosshair", () =>
    {
        // Work on copies in the temp folder, never on the player's real settings.
        var root = Path.Combine(tmp, "player"); if (Directory.Exists(root)) Directory.Delete(root, true); var memory = Path.Combine(root, "before.json"); var u = new PlayerSettings(Path.Combine(root, "1", "1422450"), memory);
        Directory.CreateDirectory(Path.GetDirectoryName(u.Shapes)!); Directory.CreateDirectory(Path.GetDirectoryName(u.Machine)!);
        var stock = File.ReadAllText(Path.Combine(game, "cfg", "citadel_hero_settings.lst")); var mine = Regex.Replace(stock, "(heroes = ?\r?\n\t\\{)(\r?\n)", "$1$2\t\thero_haze = $2\t\t{$2\t\t\tcrosshair_pip_width = \"9\"$2\t\t}$2")is var h ? Regex.Replace(h, "mouse_sensitivity = \"[^\"]*\"", "mouse_sensitivity = \"0.77\"") : ""; Check("test file has a hero's own crosshair", mine.Contains("\"9\"") && mine.Contains("0.77"));
        const string conv = "\"config\"\r\n{\r\n\t\"convars\"\r\n\t{\r\n\t\t\"citadel_crosshair_hit_marker_duration\"\t\t\"0.1\"\r\n\t\t\"volume\"\t\t\"0.29\"\r\n\t}\r\n}\r\n"; File.WriteAllText(u.Shapes, mine); File.WriteAllText(u.Machine, conv);
        var c = new Crosshair { On = true, MarkerOn = true, MarkerTime = 250, Colour = "#112233", Thickness = 3, Gap = 0 }; u.Apply(c, game); var now = File.ReadAllText(u.Shapes);
        Check("every value written", c.Values().All(v => PlayerSettings.ReadShape(now, v.Key) == v.Value), string.Join(" ", c.Values().Take(4)));
        Check("the game knows every value", c.Values().Keys.All(k => PlayerSettings.ReadShape(stock, k) != null));
        Check("sensitivity and heroes' own crosshairs untouched", now.Contains("mouse_sensitivity = \"0.77\"") && now.Contains("crosshair_pip_width = \"9\"") && now.Split('\n').Length == mine.Split('\n').Length);
        Check("still a valid settings file", ValveKeyValue.KVSerializer.Create(ValveKeyValue.KVSerializationFormat.KeyValues3Text).Deserialize(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(now))).Root["base"]["crosshair_pip_width"].ToString() == "3");
        Check("hit marker time", File.ReadAllText(u.Machine) == conv.Replace("\"0.1\"", "\"0.25\""));
        c.Colour = "#FFFFFF"; u.Apply(c, game); u.Apply(c, game); c.MarkerOn = false; u.Apply(c, game); Check("marker off brings its time back", File.ReadAllText(u.Machine) == conv);
        u.Restore(); Check("switching off restores every byte", File.ReadAllText(u.Shapes) == mine && File.ReadAllText(u.Machine) == conv && !File.Exists(memory)); u.Restore(); Check("restoring twice is harmless", File.ReadAllText(u.Shapes) == mine);
        File.Delete(u.Shapes); u.Apply(new() { On = true }, game); Check("works before the player saved any", File.Exists(u.Shapes)); File.WriteAllText(u.Shapes, "something else"); Check("unknown format is refused", Throws(() => u.Apply(new() { On = true, Colour = "#010203" }, game)) && File.ReadAllText(u.Shapes) == "something else");
        // The limits are the ones on the game's own settings page.
        var limits = new Dictionary<string, (double, double)> { ["width"] = (1, 50), ["height"] = (1, 50), ["pip_gap"] = (-40, 50), ["border"] = (0, 10), ["outline_gap"] = (0, 100), ["opacity"] = (0, 1), ["size"] = (1, 100), ["_r"] = (0, 255), ["_g"] = (0, 255), ["_b"] = (0, 255) }; var over = new List<string>();
        var tries = Crosshair.Shapes.Select(s => { var x = new Crosshair { On = true }; s.Use(x); return x; }).Append(new() { Length = 999, Thickness = 999, Gap = 999, Dot = true, DotSize = 999, Circle = true, CircleSize = 999, CircleThickness = 99 }).Append(new() { Length = -5, Thickness = 0, Gap = -99, Dot = true, DotSize = 0, Outline = 99 });
        foreach (var t in tries) foreach (var (k, v) in t.Values()) if (double.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out var n) && limits.First(l => k.EndsWith(l.Key)).Value is var (lo, hi) && (n < lo || n > hi)) over.Add($"{k}={v}");
        Check("all shapes stay inside the game's limits", over.Count == 0, string.Join(" ", over)); Check("console commands", new Crosshair { On = true }.Commands().Split("; ").Length == 20 && new Crosshair().Commands() == "");
        foreach (var (name, packs) in new[] { ("game's", null), ("installed mods'", new GameInstall(game).OtherPacks()) })
        {
            const string f = "panorama/styles/ability_hud_elements/element_gun.vcss_c"; using var b = new PackBuilder(game, packs); b.Build(new() { RecolourHeroes = false, Crosshair = new() { On = true, TopLine = false, MarkerOn = true, MarkerColour = "#ABCDEF" } });
            using var r = Open(b.Files[f]); var text = r.DataBlock!.ToString()!; Check($"hit marker rules added to the {name} stylesheet", b.Warnings.Count == 0 && text.Contains("ABCDEF") && text.Contains("#TopPip,#TopPipOutline") && text.Contains("#hit_markers"), $"{b.Files[f].Length} bytes");
            var p = (Panorama)r.DataBlock!; Check($"{name} stylesheet checksum", BitConverter.ToUInt32(b.Files[f], (int)p.Offset) == PackBuilder.Crc(p.Data));
        }
        using (var b = new PackBuilder(game)) { b.Build(new() { RecolourHeroes = false, Crosshair = new() { On = true } }); Check("a plain crosshair needs no game files", b.Files.Count == 1); }
    }),
    () => Section("kill sound", () =>
    {
        const string gp = "soundevents/gameplay.vsndevts_c"; var wav = Path.Combine(tmp, "kill.wav"); var fmt = new NAudio.Wave.WaveFormat(44100, 16, 1); using (var w = new NAudio.Wave.WaveFileWriter(wav, fmt)) for (var i = 0; i < 44100 * 3; i++) w.WriteSample((float)Math.Sin(i * .06) * .6f);
        using var p = new Package(); p.Read(Path.Combine(game, "pak01_dir.vpk")); p.ReadEntry(p.FindEntry("scripts/heroes.vdata_c")!, out byte[] hb); using var hr = Open(hb);
        Check("every hero's kill starts LastHit.Default", Root(hr).Children.Where(c => c.Value.IsCollection && c.Value.ContainsKey("m_strLastHitSound")).ToList() is { Count: > 40 } l && l.All(c => c.Value["m_strLastHitSound"].ToString()!.EndsWith("LastHit.Default")));
        using var b = new PackBuilder(game); b.Build(new() { RecolourHeroes = false, Kill = new() { Files = [wav] } }); using var d = Open(b.Files["soundevents/damage.vsndevts_c"]); using var g = Open(b.Files[gp]); p.ReadEntry(p.FindEntry(gp)!, out byte[] ob); using var o = Open(ob);
        KeyCheck("LastHit.Default"); KeyCheck("LastHit.HighFrequency"); void KeyCheck(string n) { var e = Root(g)[n]; Check($"{n} plays the whole kill sound", e["vsnd_files"].ToString() == Root(d)["Damage.Send.Lethal"]["vsnd_files"].ToString() && b.Files.ContainsKey(e["vsnd_files"].Elements.First() + "_c") && Math.Abs(e["vsnd_duration"].ToDouble() - 3) < .1, $"{e["vsnd_duration"]} s, {e["volume"]} dB"); }
        Check("other gameplay sounds kept", Root(g).Children.Select(c => c.Key).SequenceEqual(Root(o).Children.Select(c => c.Key)) && Root(g)["MidBoss.Death"]["vsnd_duration"].ToString() == Root(o)["MidBoss.Death"]["vsnd_duration"].ToString());
        using var none = new PackBuilder(game); none.Build(new() { Headshot = new() { Files = [wav] } }); Check("without a kill sound that file stays out", !none.Files.ContainsKey(gp));
    }),
    () => Section("pro crosshairs", () =>
    {
        var all = Crosshair.Pros.Select(p => { var c = new Crosshair { On = true, Outline = 7, Circle = true, Spread = true }; p.Use(c); return (p.Name, C: c, V: c.Values()); }).ToList();
        Check("twelve pros, no doubles", all.Count == 12 && all.Select(x => x.Name).Distinct().Count() == 12); var tenz = all.First(x => x.Name == "TenZ").V;
        Check("TenZ as in the code (2 long, 2 thick, 1 apart, cyan)", (tenz["crosshair_pip_height"], tenz["crosshair_pip_width"], tenz["crosshair_pip_gap"], tenz["crosshair_color_r"], tenz["crosshair_color_g"]) == ("2", "2", "-6", "0", "255"));
        Check("nothing left from the shape before", all.All(x => x.V["crosshair_pip_gap_static"] == "true" && x.V["crosshair_dot_outline_gap"] == "0" && x.V["crosshair_pip_outline_border"] is "0" or "1")); var a = all.First(x => x.Name == "aspas").V; Check("aspas is only a dot", a["crosshair_pip_opacity"] == "0" && a["crosshair_dot_opacity"] == "1" && a["crosshair_dot_size"] == "2");
    }),
    () => Section("skins", () =>
    {
        var root = Path.Combine(tmp, "skins"); if (Directory.Exists(root)) Directory.Delete(root, true); var dir = Path.Combine(root, "own"); Directory.CreateDirectory(root);
        using var stock = new PackBuilder(game); var heroes = stock.Heroes(); Hero viper = heroes.First(h => h.Id == "hero_viper"), haze = heroes.First(h => h.Id == "hero_haze"); byte[] G(string f) { using var p = new Package(); p.Read(Path.Combine(game, "pak01_dir.vpk")); p.ReadEntry(p.FindEntry(f)!, out byte[] x); return x; }
        // Our own stand-in for a download: Haze's body on Vyper, one repainted material, and things a skin should not bring along.
        string Main(Hero h) => h.Models.OrderByDescending(m => m.Contains(h.Id[5..])).First() + "_c"; const string mat = "models/heroes_staging/viper/materials/viper_body.vmat_c"; const string flat = "materials/deadtint/flat_112233.vtex_c"; byte[] painted, tex; using (var one = new PackBuilder(game)) { one.Build(new() { HeroColour = "#112233" }); painted = one.Files[mat]; tex = one.Files[flat]; }
        string Pack(string name, params (string, byte[])[] files) { var f = Path.Combine(root, name); using var p = new Package(); foreach (var (n, b) in files) p.AddFile(n, b); p.Write(f); return f; }
        var good = Pack("pak07_dir.vpk", (Main(viper), G(Main(haze))), (mat, painted), (flat, tex), ("scripts/heroes.vdata_c", G("scripts/heroes.vdata_c")), ("panorama/scripts/evil.vjs_c", [1, 2]), ("maps/x.vmat_c", painted), ("readme.txt", [65]));
        var zip = Path.Combine(root, "Cool Vyper.zip"); using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create)) { foreach (var n in new[] { "Red/pak07_dir.vpk", "Blue/pak07_dir.vpk", "../../../escape.vpk" }) { using var o = z.CreateEntry(n).Open(); o.Write(File.ReadAllBytes(good)); } z.CreateEntry("info.txt"); }
        var made = Skin.Import(zip, dir, heroes); Check("zip with several versions", made.Count == 3 && made[0].Name == "Cool Vyper - Red" && made[1].Name == "Cool Vyper - Blue", string.Join(" | ", made.Select(m => m.Name)));
        Check("nothing written outside its folder", Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).All(f => f == good || f == zip || Path.GetDirectoryName(f) == dir) && !File.Exists(Path.Combine(Path.GetTempPath(), "escape.vpk")));
        var skin = Skin.Import(good, dir, heroes)[0]; skin.On = true; Check("hero recognised", skin.Heroes is ["hero_viper"], string.Join(",", skin.Heroes)); Check("scripts, stats and maps left out", skin.Files == 3 && skin.LeftOut == 3, $"{skin.Files} kept, {skin.LeftOut} left out");
        using (var p = new Package()) { p.Read(skin.File); p.VerifyHashes(); Check("clean copy holds only the look", p.Entries!.Values.SelectMany(x => x).Select(e => e.GetFullPath()).Order().SequenceEqual(new[] { Main(viper), mat, flat }.Order())); }
        var seven = Path.Combine(root, "seven.7z"); using (var t = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"), ["-a", "-cf", seven, "-C", root, "pak07_dir.vpk"]) { UseShellExecute = false })!) t.WaitForExit(20000);
        Check(".7z opens too", File.Exists(seven) && Skin.Import(seven, dir, heroes) is [{ Files: 3, Name: "seven" }]);
        string Why(string f) { try { Skin.Import(f, dir, heroes); return "accepted"; } catch (InvalidDataException e) { return e.Message; } }
        Check("no hero in it: refused", Why(Pack("sky_dir.vpk", ("materials/a.vmat_c", painted))).Contains("not a hero skin")); File.WriteAllText(Path.Combine(root, "bad.zip"), "nonsense"); File.WriteAllText(Path.Combine(root, "bad.vpk"), "nonsense"); File.WriteAllText(Path.Combine(root, "bad.rar"), "nonsense");
        Check("damaged files: clear message", new[] { "bad.zip", "bad.vpk", "bad.rar" }.All(n => Why(Path.Combine(root, n)) is var w && w != "accepted" && w.StartsWith("Th")), Why(Path.Combine(root, "bad.vpk")));
        Check("broken model: refused", Why(Pack("broken_dir.vpk", (Main(viper), [1, 2, 3, 4]))).Contains("cannot be read")); Check("same files found", made[0].Shares(skin) == 3);

        var s = new Settings { HeroColour = "#00FF00", Skins = [skin] }; using (var b = new PackBuilder(game, null, Skin.Active(s))) { b.Build(s); Check("skin wins and keeps its colours", b.Files[mat].SequenceEqual(painted) && b.Files[Main(viper)].SequenceEqual(G(Main(haze)))); Check("other heroes still get the look", b.Files.Keys.Any(k => k.Contains("/haze/") && k.EndsWith("vmat_c"))); Check("marker does not name the skin", !System.Text.Encoding.UTF8.GetString(b.Files[PackBuilder.Marker]).Contains("pak07")); }
        s.KeepSkinColours = false; using (var b = new PackBuilder(game, null, Skin.Active(s))) { b.Build(s); Check("look goes over the skin when wanted", !b.Files[mat].SequenceEqual(painted) && b.Files[Main(viper)].SequenceEqual(G(Main(haze)))); Validate("with skin", b); }
        skin.On = false; using (var b = new PackBuilder(game, null, Skin.Active(s))) { b.Build(s); Check("switched off: no trace", !b.Files.ContainsKey(Main(viper))); }
        using (var b = new PackBuilder(game, null, [skin.File])) { var m = b.LoadMesh(viper); using var o = new PackBuilder(game); Check("preview shows the skin", m.Positions.Length == o.LoadMesh(haze).Positions.Length && m.Positions.Length != o.LoadMesh(viper).Positions.Length, $"{m.Positions.Length} points"); }
        File.Delete(skin.File); using (var b = new PackBuilder(game, null, [skin.File])) { Check("missing skin only warns", b.Warnings.Count == 1); b.Build(new()); }
    }),
    () => Section("performance files", () =>
    {
        using var b = new PackBuilder(game); b.Build(new() { RecolourHeroes = false, RecolourTracers = true, Tweaks = new() { SoundCap = true, FewerParticles = true, LowDetailMap = true, BrighterLight = true, HealthBars = true, HealthNumbers = true } }); Validate("performance", b);
        using var p = new Package(); p.Read(Path.Combine(game, "pak01_dir.vpk")); byte[] G(string f) { p.ReadEntry(p.FindEntry(f)!, out byte[] x); return x; }
        using (var r = Open(b.Files["soundstacks/soundstacks_citadel_base_3d.vsndstck_c"])) using (var o = Open(G("soundstacks/soundstacks_citadel_base_3d.vsndstck_c"))) Check("one sound step added", Root(r)["citadel_base_3d"]["operators"].Count == Root(o)["citadel_base_3d"]["operators"].Count + 1);
        using (var r = Open(b.Files["postprocessing/basepostprocess_deadlock.vpost_c"])) { var d = ((KeyValuesOrNTRO)r.DataBlock!).Data; Check("brighter, no vignette, colours kept", Math.Abs(d["m_toneMapParams"]["m_flExposureBias"].ToDouble() - 1.3992) < .01 && !d["m_bHasVignetteParams"].ToBoolean() && d["m_colorCorrectionVolumeData"].AsBlob().Length == 131072); }
        using (var r = Open(b.Files["panorama/styles/unit_status_v2.vcss_c"])) using (var o = Open(G("panorama/styles/unit_status_v2.vcss_c"))) { string x = r.DataBlock!.ToString()!, y = o.DataBlock!.ToString()!; Check("stylesheet only gains rules", x.StartsWith(y.TrimEnd()) && x.Contains(".player.enemy #unit_healthbar_lagging") && x.Contains("#FFD400")); }
        var off = 0; var smoke = 0; foreach (var (f, data) in b.Files.Where(x => x.Key.EndsWith("vpcf_c"))) { using var r = Open(data); if (((KeyValuesOrNTRO)r.DataBlock!).Data.TryGetValue("m_Children", out var ch) && ch.IsArray) foreach (var c in ch.Elements) if (c.TryGetValue("m_bDisableChild", out var dis) && dis.ToBoolean()) { off++; if (c["m_ChildRef"].ToString()!.EndsWith("smoke.vpcf")) smoke++; } }
        Check("decoration off, smoke stays", off > 300 && smoke == 0, $"{off} effects off");
        var tex = b.Files.Where(x => x.Key.EndsWith("vtex_c") && !x.Key.Contains("deadtint")).ToList(); var wrong = new List<string>(); long was = 0;
        foreach (var (f, data) in tex.Where((_, i) => i % Math.Max(1, tex.Count / 60) == 0)) { using var r = Open(data); using var o = Open(TryG(f)); var t = (Texture)r.DataBlock!; var u = (Texture)o.DataBlock!; if (Math.Max(t.Width, t.Height) > 256) wrong.Add(f + " size"); var level = (uint)(u.NumMipLevels - t.NumMipLevels); using var x = t.GenerateBitmap(); using var y = u.GenerateBitmap(0, Texture.CubemapFace.PositiveX, level); if (!x.Pixels.SequenceEqual(y.Pixels)) wrong.Add(f + " pixels"); }
        foreach (var (f, _) in tex) was += TryG(f).Length; Check("smaller textures match the game's own small versions", tex.Count > 100 && wrong.Count == 0, $"{tex.Count} textures, {was >> 20} MB -> {tex.Sum(x => (long)x.Value.Length) >> 20} MB {string.Join(" | ", wrong.Take(3))}");
        byte[] TryG(string f) { if (p.FindEntry(f) != null) return G(f); foreach (var m in new[] { "dl_midtown", "hero_testing", "new_player_basics" }) { using var q = new Package(); q.Read(Path.Combine(game, "maps", m + ".vpk")); if (q.FindEntry(f) is { } e) { q.ReadEntry(e, out byte[] x); return x; } } throw new FileNotFoundException(f); }
    }),
    () => Section("install", () =>
    {
        var fake = Path.Combine(tmp, "fake", "game", "citadel"); if (Directory.Exists(Path.Combine(tmp, "fake"))) Directory.Delete(Path.Combine(tmp, "fake"), true);
        Directory.CreateDirectory(fake); File.WriteAllText(Path.Combine(fake, "gameinfo.gi"), Stock()); File.WriteAllText(Path.Combine(fake, "pak01_dir.vpk"), "x");
        Check("normalise parent folders", GameInstall.Normalise(Path.Combine(tmp, "fake")) == Path.GetFullPath(fake) && GameInstall.Normalise(tmp) == null);
        var g = new GameInstall(fake); Directory.CreateDirectory(g.Addons);
        // Another pack: stock Vyper material with one float changed by us stands in for a third-party edit.
        const string vyper = "models/heroes_staging/viper/materials/viper_body.vmat_c"; string P(int n) => Path.Combine(g.Addons, $"pak{n:00}_dir.vpk");
        using (var one = new PackBuilder(game)) { one.Build(new() { HeroColour = "#112233", KeepDetail = true }); using var other = new Package(); other.AddFile(vyper, one.Files[vyper]); other.AddFile("models/heroes_staging/haze/materials/hazev2.vmat_c", [1, 2, 3]); other.Write(P(1)); }
        using (var old = new Package()) { old.AddFile(PackBuilder.Marker, [1]); old.Write(P(8)); } // a version 1.0 install
        var before = File.ReadAllBytes(P(1));
        Check("old pack recognised, not enabled", g.Installed() == P(8) && !g.PackEnabled && g.OtherPacks().Count == 1);
        using var b = new PackBuilder(game, g.OtherPacks()); b.Build(new());
        using (File.Open(g.GameInfo, FileMode.Open, FileAccess.Read, FileShare.Read)) // what a running game does
            Check("locked gameinfo: refused, nothing half done", Throws(() => g.Install(b)) && !Directory.Exists(g.Folder) && File.Exists(P(8)) && !File.Exists(g.GameInfo + ".deadtint-backup"));
        using (File.Open(P(8), FileMode.Open, FileAccess.Read, FileShare.Read))
            Check("locked old pack: refused, nothing half done", Throws(() => g.Install(b)) && !Directory.Exists(g.Folder) && !g.PackEnabled);
        // The state version 1.1 could leave behind: new pack written, gameinfo untouched, old pack still there.
        Directory.CreateDirectory(g.Folder); b.Write(g.PackPath); Check("half-done install is reported as off", !g.IsActive());
        Check("install changes gameinfo once", g.Install(b) && !g.Install(b) && g.PackEnabled);
        Check("backup is the original", File.ReadAllBytes(g.GameInfo + ".deadtint-backup").SequenceEqual(System.Text.Encoding.UTF8.GetBytes(Stock())));
        Check("old pack replaced by own folder", !File.Exists(P(8)) && g.Installed() == g.PackPath);
        Validate("layered", b);
        using (var r = Open(b.Files[vyper])) { var m = (Material)r.DataBlock!; Check("other pack's change kept, ours on top", m.IntParams["g_bMaskColorTint1"] == 0 && m.TextureParams["g_tColor"].Contains("00ff00")); }
        Check("broken file in other pack ignored", b.Files.ContainsKey("models/heroes_staging/haze/materials/hazev2.vmat_c"));
        Check("finds conflict", g.Conflicts(b.Files.Keys) is [("pak01_dir.vpk", 2)]);
        using (var p = new Package()) { p.Read(g.PackPath); p.VerifyHashes(); Check("vpk readable", p.Entries!.Sum(e => e.Value.Count) == b.Files.Count); }
        var eng = new Tweaks { ViewRatio = 215, RagdollsOff = true }.Engine(); var clean = File.ReadAllText(g.GameInfo); Check("engine settings installed, backup still the original", g.Install(b, eng) && !g.Install(b, eng) && File.ReadAllText(g.GameInfo).Contains("\"r_aspectratio\" \"2.15\"") && File.ReadAllBytes(g.GameInfo + ".deadtint-backup").SequenceEqual(System.Text.Encoding.UTF8.GetBytes(Stock())));
        g.Install(b); Check("engine settings removed again", File.ReadAllText(g.GameInfo) == clean); g.Install(b, eng);
        Check("remove leaves everything else", g.Remove() && !g.Remove() && !Directory.Exists(g.Folder) && File.ReadAllBytes(P(1)).SequenceEqual(before) && !File.ReadAllText(g.GameInfo).Contains("deadtint") && g.AddonsEnabled);
    }),
};
Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 8) }, j => j());
Console.WriteLine($"\n{ok} passed, {bad} failed in {sw.Elapsed.TotalSeconds:0.0}s");
return bad == 0 ? 0 : 1;

// The installed gameinfo.gi may already be modded, so test against its stock form.
string Stock() => System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Path.Combine(game, "gameinfo.gi")), @"(?m)^[ \t]*(Mod[ \t]+citadel|Write[ \t]+citadel|Game[ \t]+citadel/(addons|deadtint))[ \t]*\r?\n", "");

static bool Near(int linear, int srgb) => Math.Abs(linear - FlatTexture.Linear((byte)srgb) * 255) <= 3;
static bool Throws(Action a) { try { a(); return false; } catch { return true; } }

bool Same(string file, Resource now, string ev)
{
    using var p = new Package(); p.Read(Path.Combine(game, "pak01_dir.vpk")); p.ReadEntry(p.FindEntry(file)!, out byte[] b); using var r = Open(b);
    static string T(ValveKeyValue.KVObject o) => o.IsCollection ? "{" + string.Join(",", o.Children.Select(c => c.Key + "=" + T(c.Value))) + "}" : o.IsArray ? "[" + string.Join(",", o.Elements.Select(T)) + "]" : o.ToString()!;
    return T(Root(r)[ev]) == T(Root(now)[ev]);
}

// Every generated file must parse, and every reference must resolve to the pack or the game with the right id.
void Validate(string name, PackBuilder b)
{
    using var p = new Package(); p.Read(Path.Combine(game, "pak01_dir.vpk")); var errors = new List<string>(); var mats = 0;
    foreach (var (f, data) in b.Files)
    {
        if (f == PackBuilder.Marker) continue;
        try
        {
            using var r = Open(data); _ = r.DataBlock!.ToString();
            var refs = r.ExternalReferences?.ResourceRefInfoList ?? [];
            foreach (var x in refs)
            {
                // other tools sometimes patch names without updating ids; only ids we or Valve wrote must match
                if (x.Id != ResourceFile.ResourceId(x.Name) && (x.Name.StartsWith("materials/deadtint/") || !name.StartsWith("on top"))) errors.Add($"{f}: bad id {x.Name}");
                if (x.Name.StartsWith("materials/deadtint/") && !b.Files.ContainsKey(x.Name + "_c")) errors.Add($"{f}: missing {x.Name}");
            }
            if (r.DataBlock is Material m)
            {
                mats++;
                foreach (var t in m.TextureParams.Values) if (t != "" && !refs.Any(x => x.Name == t)) errors.Add($"{f}: {t} not in reference table");
                foreach (var v in m.VectorParams) if (float.IsNaN(v.Value.X)) errors.Add($"{f}: {v.Key} NaN");
            }
        }
        catch (Exception e) { errors.Add($"{f}: {e.Message}"); }
    }
    Check($"validate {name}", errors.Count == 0, $"{b.Files.Count} files, {mats} materials, {b.Files.Values.Sum(x => (long)x.Length) / 1024} KB; warnings [{string.Join("; ", b.Warnings)}] {string.Join(" | ", errors.Take(4))}");
}
