using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 31, part B on the plan page: the chip right of the guidance ("资料建议 2"), its panel with each task's
/// suggestions, and the link that opens a material in Close reading at the page asked about most (R24).
/// </summary>
public sealed partial class StudyPlanViewModel
{
    private bool _materialsOpen;
    private RelayCommand? _openMaterials;
    private RelayCommand? _closeMaterials;

    /// <summary>A suggestion was clicked: the shell opens that material (design 06, R29) at this page (null: page 1).</summary>
    public event Action<string, int?>? MaterialRequested;

    /// <summary>The tasks that have suggestions, in the legend's order, for the panel.</summary>
    public ObservableCollection<PlanMaterialGroup> MaterialGroups { get; } = [];

    /// <summary>The suggestions on the page, summed over the tasks; 0 hides the chip.</summary>
    public int MaterialCount => _plan?.Tasks.Sum(t => t.Materials.Count) ?? 0;

    public bool HasMaterials => MaterialCount > 0;

    public string MaterialsChipText => string.Format(Localizer.Get("Plan.Material.Chip"), MaterialCount);

    public bool MaterialsOpen
    {
        get => _materialsOpen;
        private set => Set(ref _materialsOpen, value);
    }

    /// <summary>The chip: opens the panel, or closes it on a second click. The colour and look panels close.</summary>
    public RelayCommand OpenMaterialsCommand => _openMaterials ??= new RelayCommand(() =>
    {
        if (MaterialsOpen || !HasMaterials)
        {
            MaterialsOpen = false;
            return;
        }

        Colors.Close();
        Looks.Close();
        MaterialsOpen = true;
    });

    public RelayCommand CloseMaterialsCommand => _closeMaterials ??= new RelayCommand(() => MaterialsOpen = false);

    /// <summary>The panel follows each rebuild (a new picture of the plan, the language); with nothing left it closes.</summary>
    private void BuildMaterials(StudyPlanSnapshot? plan)
    {
        MaterialGroups.Clear();
        foreach (var task in plan?.Tasks ?? [])
        {
            if (task.Materials.Count == 0) continue;
            MaterialGroups.Add(new PlanMaterialGroup(task.Title, task.Materials.Select(m => new PlanMaterialLink(m, OpenMaterial)).ToList()));
        }

        if (MaterialGroups.Count == 0) MaterialsOpen = false;
        OnPropertyChanged(nameof(MaterialCount));
        OnPropertyChanged(nameof(HasMaterials));
        OnPropertyChanged(nameof(MaterialsChipText));
    }

    private void OpenMaterial(PlanMaterial material)
    {
        MaterialsOpen = false;
        MaterialRequested?.Invoke(material.DocumentId, material.Page);
    }

    /// <summary>A block's tip: its task's suggestions, one line each, with the whole name.</summary>
    private static IReadOnlyList<string> TipMaterials(PlanTask? task) => task?.Materials.Select(m => m.FullText).ToList() ?? [];
}

/// <summary>Design 31: one task's suggestions in the plan page's panel.</summary>
public sealed class PlanMaterialGroup(string title, IReadOnlyList<PlanMaterialLink> links)
{
    public string Title { get; } = title;

    public IReadOnlyList<PlanMaterialLink> Links { get; } = links;
}

/// <summary>
/// Design 31: one suggestion as a link (the plan page's panel, a study block's row in the calendar): the name cut at
/// <see cref="PlanMaterial.NameChars"/> characters, the whole line on hover.
/// </summary>
public sealed class PlanMaterialLink
{
    public PlanMaterialLink(PlanMaterial material, Action<PlanMaterial> open)
    {
        Material = material;
        OpenCommand = new RelayCommand(() => open(material));
    }

    public PlanMaterial Material { get; }

    public string Text => Material.Text;

    public string FullText => Material.FullText;

    public RelayCommand OpenCommand { get; }
}
