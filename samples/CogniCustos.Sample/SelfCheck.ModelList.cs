using CogniCustos.Core;

namespace CogniCustos.Sample;

internal static partial class SelfCheck
{
    /// <summary>
    /// Design 39, Z13c R2: a model file already on this computer is switched to without a download (the address below
    /// cannot be reached, so a download would fail); an unfinished ".downloading" file is not a model.
    /// Z7 R6: only a model whose licence differs from the built-in model's carries the licence line.
    /// </summary>
    private static bool ModelListChecks(string root)
    {
        try
        {
            var folder = Path.Combine(root, "model-list");
            var models = Path.Combine(folder, "models");
            Directory.CreateDirectory(Path.Combine(models, "builtin"));
            var settings = Path.Combine(folder, "settings.json");
            var service = new LocalModelService(new ModelRouter(), settings, models, bundledModelsRoot: Path.Combine(folder, "none"));
            var made = new LocalModelChoice("made-up", "made-up-model.gguf", "http://127.0.0.1:9/x.gguf", 0.1, 1, "Made-up model");

            // only an unfinished download: not a model, so the unreachable address is tried and fails
            File.WriteAllText(Path.Combine(models, "builtin", "made-up-model.gguf.downloading"), "part");
            var (partOk, _) = service.InstallModelAsync(made).GetAwaiter().GetResult();

            File.WriteAllText(Path.Combine(models, "builtin", "made-up-model.gguf"), "not a real model");
            var (ok, message) = service.InstallModelAsync(made).GetAwaiter().GetResult();
            var saved = SettingsStore.Load(settings).LocalModelFile;
            var switched = !partOk && ok && saved == "made-up-model.gguf";

            var notes = LocalModelCatalog.All.Where(choice => RuntimeShellDataSource.LicenceNote(choice).Length > 0).Select(choice => choice.Id).ToList();
            var licenceOk = notes.SequenceEqual(["qwen2.5-3b"]) && LocalModelCatalog.All.All(choice => choice.License.Length > 0);

            Console.WriteLine($"models   : a file already here is switched to without a download {switched} ({message}), " +
                              $"licence line only where it differs {licenceOk} ({string.Join(", ", notes)})");
            return switched && licenceOk;
        }
        catch (Exception ex)
        {
            Console.WriteLine("models   : FAILED " + ex.Message);
            return false;
        }
    }
}
