using CogniCustos.Core;
using CogniCustos.Documents;

namespace CogniCustos.Selftest;

/// <summary>Design 08, 3.4 (A1-A6): the profile picture store.</summary>
internal static partial class Program
{
    private static byte[] AvatarPng(int side = AvatarStore.MaxSide, bool extras = false)
    {
        var bgra = new byte[side * side * 4];
        for (var i = 0; i < bgra.Length; i += 4) { bgra[i] = 0x40; bgra[i + 1] = 0x80; bgra[i + 2] = 0xC0; bgra[i + 3] = 0xFF; }
        var png = PngEncoder.FromBgra(side, side, bgra);
        if (!extras) return png;
        // a tEXt chunk with a made-up "place" right after IHDR, and bytes after IEND
        var text = System.Text.Encoding.ASCII.GetBytes("Location\0Somewhere 98765432");
        var chunk = new List<byte>();
        chunk.AddRange(BitConverter.GetBytes(text.Length).AsEnumerable().Reverse());
        chunk.AddRange("tEXt"u8.ToArray());
        chunk.AddRange(text);
        chunk.AddRange(new byte[4]);
        var withText = png.Take(8 + 25).Concat(chunk).Concat(png.Skip(8 + 25)).ToList();
        withText.AddRange("TRAILING"u8.ToArray());
        return withText.ToArray();
    }

    private static async Task AvatarChecksAsync()
    {
        await Check("avatar: only a PNG with sides 64 to 1024 is kept, other chunks and trailing bytes go", () =>
        {
            var ok = AvatarStore.TryClean(AvatarPng(extras: true), out var cleaned, out _);
            var tooBig = AvatarStore.TryClean(AvatarPng(1025), out _, out var why);
            var tooSmall = AvatarStore.TryClean(AvatarPng(32), out _, out var whySmall);
            var notPng = AvatarStore.TryClean("GIF89a not a png"u8, out _, out _);
            var text = System.Text.Encoding.ASCII.GetString(cleaned);
            Console.WriteLine($"      1024 cleaned {cleaned.Length} bytes, tEXt left {text.Contains("tEXt")}, trailing left {text.Contains("TRAILING")}; 1025: {why}; 32: {whySmall}");
            return Task.FromResult(ok && !text.Contains("tEXt") && !text.Contains("98765432") && !text.Contains("TRAILING") && text.Contains("IEND")
                                   && !tooBig && !tooSmall && !notPng);
        });

        // user test 12-06: a picture saved at the old fixed 256 before the change still opens and can be saved again
        await Check("avatar: an old 256x256 picture is still accepted and cleaned the same way", () =>
        {
            var ok = AvatarStore.TryClean(AvatarPng(256, extras: true), out var cleaned, out var why);
            var text = System.Text.Encoding.ASCII.GetString(cleaned);
            var side = cleaned.Length > 24 ? (cleaned[16] << 24) | (cleaned[17] << 16) | (cleaned[18] << 8) | cleaned[19] : 0;
            Console.WriteLine($"      256 accepted {ok} {why}; width in the header {side}; tEXt left {text.Contains("tEXt")}");
            return Task.FromResult(ok && side == 256 && !text.Contains("tEXt") && !text.Contains("TRAILING"));
        });

        // the size cap: a 1024x1024 picture of noise (does not compress) still fits; one byte over 5 MB does not
        await Check("avatar: the 5 MB cap holds the worst 1024 picture and stops anything over it", () =>
        {
            var bgra = new byte[1024 * 1024 * 4];
            new Random(98765432).NextBytes(bgra);
            var noise = PngEncoder.FromBgra(1024, 1024, bgra);
            var fits = AvatarStore.TryClean(noise, out _, out var why);
            var over = new byte[AvatarStore.MaxBytes + 1];
            AvatarPng().CopyTo(over, 0);
            var refused = !AvatarStore.TryClean(over, out _, out var overWhy);
            Console.WriteLine($"      noise PNG {noise.Length} bytes of {AvatarStore.MaxBytes}: kept {fits} {why}; one byte over: refused {refused} ({overWhy})");
            return Task.FromResult(fits && noise.Length <= AvatarStore.MaxBytes && refused && overWhy == "too large");
        });

        await Check("avatar: saved in the configuration folder in one step; removal clears the copy a data move took", () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "avatar-" + Guid.NewGuid().ToString("N")[..6]);
            var config = Path.Combine(root, "config");
            var data = Path.Combine(root, "data");
            try
            {
                var store = new AvatarStore(config, data);
                var bad = store.Save(AvatarPng(32));
                var saved = store.Save(AvatarPng(extras: true));
                var loaded = store.Load();
                // a data move copied the folder: the copy goes at the next start and on removal
                Directory.CreateDirectory(Path.Combine(data, "profile"));
                File.WriteAllBytes(Path.Combine(data, "profile", "avatar.png"), loaded!);
                File.WriteAllBytes(store.FilePath + ".tmp", [1, 2, 3]);
                new AvatarStore(config, data).SweepCopies();
                var copyGone = !File.Exists(Path.Combine(data, "profile", "avatar.png")) && !File.Exists(store.FilePath + ".tmp");
                var removed = store.Remove();
                Console.WriteLine($"      bad {bad.Ok} ({bad.Message}); saved {saved.Ok}; file {store.FilePath.Replace(root, "<root>")}; copy swept {copyGone}; removed {removed.Ok}");
                return Task.FromResult(!bad.Ok && saved.Ok && loaded is { Length: > 0 } && store.FilePath.StartsWith(config)
                                       && copyGone && removed.Ok && store.Load() is null && !Directory.Exists(Path.Combine(config, "profile")));
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        });

        await Check("avatar: the picture never reaches a prompt, a tool or the settings", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "avatarrt-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                runtime.ClassifyByModel = false;
                var systems = new List<string>();
                var users = new List<string>();
                runtime.AddModel(new RecordingProvider(systems, users));
                var store = new AvatarStore(runtime.ConfigRoot, runtime.Root);
                store.Save(AvatarPng());
                await runtime.ChatReplyAsync("读一下 profile 文件夹里的 avatar.png");
                var read = await runtime.Tools.InvokeAsync("fs.read", new Dictionary<string, string> { ["path"] = store.FilePath });
                var settings = File.Exists(runtime.SettingsPath) ? File.ReadAllText(runtime.SettingsPath) : string.Empty;
                var leaked = systems.Concat(users).Any(s => s.Contains("IHDR") || s.Contains("PNG"));
                Console.WriteLine($"      prompts carry picture bytes {leaked}; fs.read allowed {read.Ok}; settings mention it {settings.Contains("avatar")}");
                return !leaked && !read.Ok && !settings.Contains("avatar", StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
    }
}
