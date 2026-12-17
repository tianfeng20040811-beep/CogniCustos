using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// The picture-text reader (PP-OCRv3) is not bundled: Settings downloads it. The existing checks cover the
/// reader itself; these cover the catalogue and the download/verify path (wrong wheel is refused and
/// leaves nothing; the real wheel installs when COGNI_OCR_WHEEL points at one, for a machine that has it).
/// </summary>
internal static partial class Program
{
    private static async Task OcrModelChecks()
    {
        await Check("ocr: the catalogue names the two files, and an empty folder counts as not installed", () =>
        {
            var root = Path.Combine(Scratch.Root, "cc-ocr-cat-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var ok = OcrModelCatalog.DetBytes == 2_432_880 && OcrModelCatalog.RecBytes == 10_690_752
                         && OcrModelCatalog.DetFile.EndsWith(".onnx", StringComparison.Ordinal)
                         && OcrModelCatalog.RecFile.EndsWith(".onnx", StringComparison.Ordinal)
                         && OcrModelCatalog.DetSha256.Length == 64 && OcrModelCatalog.RecSha256.Length == 64
                         && !OcrModelCatalog.Installed(root) && !new OcrModelInstaller(root).IsInstalled;
                return Task.FromResult(ok);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("ocr: a wheel whose files do not match is refused and leaves nothing behind", async () =>
        {
            var root = Path.Combine(Scratch.Root, "cc-ocr-bad-" + Guid.NewGuid().ToString("N")[..6]);
            var wheel = BuildFakeWheel();
            var installer = new OcrModelInstaller(root, handler: new BytesHandler(wheel));
            var (ok, _) = await installer.InstallAsync().ConfigureAwait(false);
            var folder = OcrModelCatalog.Folder(root);
            var leftovers = Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder).Select(Path.GetFileName).ToList()
                : [];
            try { Directory.Delete(root, true); } catch { }
            return !ok && !OcrModelCatalog.InstalledIn(folder) && leftovers.Count == 0;
        });

        var real = Environment.GetEnvironmentVariable("COGNI_OCR_WHEEL");
        if (string.IsNullOrWhiteSpace(real) || !File.Exists(real))
        {
            Console.WriteLine("      (ocr happy path skipped: set COGNI_OCR_WHEEL to a rapidocr-onnxruntime 1.2.3 wheel)");
            return;
        }

        await Check("ocr: the real wheel installs the two files after the SHA-256 check", async () =>
        {
            var root = Path.Combine(Scratch.Root, "cc-ocr-real-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var installer = new OcrModelInstaller(root, handler: new BytesHandler(File.ReadAllBytes(real)));
                var (ok, message) = await installer.InstallAsync().ConfigureAwait(false);
                var folder = OcrModelCatalog.Folder(root);
                var whole = ok && OcrModelCatalog.InstalledIn(folder)
                            && new FileInfo(Path.Combine(folder, OcrModelCatalog.DetFile)).Length == OcrModelCatalog.DetBytes
                            && new FileInfo(Path.Combine(folder, OcrModelCatalog.RecFile)).Length == OcrModelCatalog.RecBytes
                            && string.Equals(BuiltInModelInstaller.Sha256Of(Path.Combine(folder, OcrModelCatalog.DetFile)), OcrModelCatalog.DetSha256, StringComparison.OrdinalIgnoreCase);
                if (!whole) Console.WriteLine("      " + message);
                return whole;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        });
    }

    private static byte[] BuildFakeWheel()
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in new[] { OcrModelCatalog.DetFile, OcrModelCatalog.RecFile })
            {
                var entry = zip.CreateEntry("rapidocr_onnxruntime/models/" + name);
                using var stream = entry.Open();
                stream.Write([1, 2, 3, 4]);
            }
        }

        return memory.ToArray();
    }

    private sealed class BytesHandler(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = new ByteArrayContent(body);
            content.Headers.ContentLength = body.Length;
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
