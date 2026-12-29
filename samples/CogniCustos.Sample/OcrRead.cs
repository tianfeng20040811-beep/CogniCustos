using System.Diagnostics;
using CogniCustos.Adapters;

namespace CogniCustos.Sample;

/// <summary>
/// Design 22a, 8.4: CogniCustos.Sample.exe --ocr-read picture.png [more.png …] reads each picture with the reader that ships with the
/// program and prints the text and the time (first read and a second read). Model files: COGNICUSTOS_OCR_DIR, the data folder's
/// models\ocr, or models\ocr beside the program.
/// </summary>
public static class OcrRead
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var at = Array.IndexOf(args, "--ocr-read");
        var files = args.Skip(at + 1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
        using var reader = OnnxOcrReader.Find(Path.Combine(AppRuntime.Home(), "models", "ocr"), Path.Combine(AppContext.BaseDirectory, "models", "ocr"));
        if (reader is null)
        {
            Console.WriteLine("ocr      : no model files found");
            return 1;
        }

        Console.WriteLine($"ocr      : {reader.ActiveModel} from {reader.Folder}");
        var load = Stopwatch.StartNew();
        reader.Read(File.ReadAllBytes(files[0]));
        Console.WriteLine($"load     : {load.ElapsedMilliseconds} ms (with the first picture)");
        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            var first = Stopwatch.StartNew();
            var text = reader.Read(bytes);
            first.Stop();
            var second = Stopwatch.StartNew();
            reader.Read(bytes);
            Console.WriteLine($"=== {Path.GetFileName(file)}  {first.ElapsedMilliseconds} ms, again {second.ElapsedMilliseconds} ms");
            Console.WriteLine(text);
        }

        return 0;
    }
}
