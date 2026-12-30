using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeadTint.Core;

/// <summary>
/// CompLock (deadlockconfig.com) by jcStani and HoppCX. DeadTint ships none of its files. A preset only names the
/// packs, and they are downloaded from CompLock itself and checked against the checksums it publishes.
/// </summary>
public static class CompLock
{
    public const string Site = "https://deadlockconfig.com";
    static readonly Regex Name = new(@"^[a-z0-9_]{2,60}\.vpk$");
    public static string Cache => Path.Combine(Path.GetDirectoryName(Settings.DefaultPath)!, "CompLock");

    /// <summary>The packs CompLock's own installer put in the addons folder, in loading order.</summary>
    public static List<string> Installed(string addons)
    {
        try
        {
            using var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(addons, "complock.json")));
            return [.. d.RootElement.GetProperty("files").EnumerateObject().Where(f => File.Exists(Path.Combine(addons, Path.GetFileName(f.Name)))).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .Select(f => f.Value.GetProperty("src").GetString() ?? "").Where(s => Name.IsMatch(s))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException) { return []; }
    }

    /// <summary>Paths of the wanted packs, downloading what is missing. Packs CompLock already installed are left out.</summary>
    public static List<string> Get(IEnumerable<string> wanted, string addons, IProgress<string>? progress = null, string? cache = null)
    {
        cache ??= Cache; var have = Installed(addons); var need = wanted.Where(w => Name.IsMatch(w) && !have.Contains(w)).Distinct().ToList(); if (need.Count == 0) return [];
        Directory.CreateDirectory(cache); using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) }; http.DefaultRequestHeaders.UserAgent.ParseAdd("DeadTint");
        JsonDocument? list = null;
        try
        {
            try { progress?.Report("Checking CompLock's mods…"); list = JsonDocument.Parse(http.GetStringAsync(Site + "/docs/pack/pack-data.json").GetAwaiter().GetResult()); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
            {
                var old = need.Select(n => Newest(cache, n)).ToList(); if (old.All(o => o != null)) return old!; // offline, but everything is here from last time
                throw new IOException("CompLock's mods could not be downloaded. Check your internet connection and try again. " + e.Message);
            }
            var got = new List<string>();
            foreach (var n in need)
            {
                if (!list.RootElement.TryGetProperty("files", out var files) || !files.TryGetProperty(n, out var f) || !f.TryGetProperty("parts", out var parts) || parts.GetArrayLength() != 1) throw new IOException($"CompLock no longer offers {n}.");
                var p = parts[0]; var sha = p.GetProperty("sha256").GetString()!.ToLowerInvariant(); var size = p.GetProperty("size").GetInt64(); var title = f.GetProperty("title").GetString();
                if (!Regex.IsMatch(sha, "^[0-9a-f]{64}$") || size is < 1 or > 1L << 30) throw new InvalidDataException($"CompLock's entry for {n} is not valid.");
                var to = Path.Combine(cache, $"{n[..^4]}.{sha[..10]}.vpk"); if (File.Exists(to) && Hash(to) == sha) { File.SetLastWriteTimeUtc(to, DateTime.UtcNow); got.Add(to); continue; }
                progress?.Report($"Downloading {title} from CompLock…");
                var u = p.GetProperty("url"); string[] urls = u.ValueKind == JsonValueKind.Array ? [.. u.EnumerateArray().Select(x => x.GetString()!)] : [u.GetString()!];
                if (urls.Any(x => !Regex.IsMatch(x, @"^/dl/pack/[\w.]+$"))) throw new InvalidDataException($"CompLock's address for {n} is not valid.");
                var tmp = to + ".part"; var zip = to + ".z";
                try
                {
                    using (var o = File.Create(zip)) foreach (var x in urls) { using var i = http.GetStreamAsync(Site + x).GetAwaiter().GetResult(); i.CopyTo(o); }
                    using (var i = new DeflateStream(File.OpenRead(zip), CompressionMode.Decompress)) using (var o = File.Create(tmp)) Copy(i, o, size);
                    if (Hash(tmp) != sha) throw new InvalidDataException($"The download of {title} is damaged, so it was not used. Try again.");
                    File.Move(tmp, to, true);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { throw new IOException($"{title} could not be downloaded from CompLock: {e.Message}"); }
                finally { File.Delete(tmp); File.Delete(zip); }
                foreach (var o in Directory.GetFiles(cache, n[..^4] + ".*.vpk")) if (o != to) File.Delete(o);
                got.Add(to);
            }
            return got;
        }
        finally { list?.Dispose(); }
    }
    static string? Newest(string cache, string n) => Directory.GetFiles(cache, n[..^4] + ".*.vpk").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    internal static string Hash(string file) { using var s = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant(); }
    internal static void Copy(Stream from, Stream to, long most)
    {
        var b = new byte[1 << 16]; long all = 0; int n; while ((n = from.Read(b)) > 0) { if ((all += n) > most) throw new InvalidDataException("That file is larger than it should be."); to.Write(b, 0, n); }
    }
}
