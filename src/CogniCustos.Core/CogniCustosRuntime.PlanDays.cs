namespace CogniCustos.Core;

public sealed partial class CogniCustosRuntime
{
    /// <summary>
    /// Design 47, 3-4 R1: how many days a new study plan covers, 7 or 14: what the student chose last on the plan page.
    /// 7 when nothing was chosen or the settings cannot be read.
    /// </summary>
    public int StudyPlanDays
    {
        get
        {
            if (string.IsNullOrEmpty(SettingsPath)) return StudyPlanner.PlanDays;
            try
            {
                return StudyPlanner.DaysOr7(SettingsStore.Load(SettingsPath).StudyPlanDays);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                return StudyPlanner.PlanDays;
            }
        }
    }
}
