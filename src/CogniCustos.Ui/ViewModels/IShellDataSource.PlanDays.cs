using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-4: how many days the study plan covers.</summary>
public partial interface IShellDataSource
{
    /// <summary>
    /// R1: plan for <paramref name="days"/> (7 or 14). A waiting draft is planned again and replaced only when that
    /// worked (else it comes back as it was, with a <see cref="StudyPlanSnapshot.Notice"/>); with none waiting a new one is
    /// drafted. What worked is remembered for later plans.
    /// </summary>
    (StudyPlanSnapshot? Plan, string? Failure) PlanStudyFor(int days) =>
        (null, Localizer.Get("Plan.Error.Unsupported"));
}
