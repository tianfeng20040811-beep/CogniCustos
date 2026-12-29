namespace CogniCustos.Ui.ViewModels;

public static partial class ShellScenarios
{
    /// <summary>Design 47, 3-7: the states of a recording.</summary>
    private static void LectureShot(ShellViewModel vm, string state)
    {
        vm.Navigate(NavPage.Study);
        vm.Study.ShowKnowledgeCommand.Execute(null);
        if (vm.Source is not DemoShellDataSource demo) return;
        demo.Put(new LectureInfo("r1", "CAT304 week 7.m4a", LectureState.Running, 12, 52, string.Empty));
        demo.Put(new LectureInfo("r2", "SAD 第 5 讲.mp3", LectureState.Stopped, 31, 95, string.Empty));
        demo.Put(new LectureInfo("r3", "Tutorial 3.wav", LectureState.Ready, 28, 28, string.Empty));
        vm.Lectures.Refresh();
        if (state.StartsWith("lecture-start", StringComparison.Ordinal)) _ = vm.Lectures.AskAsync([@"D:\rec\CAT304 week 8.m4a"]);
        if (state.StartsWith("lecture-rows", StringComparison.Ordinal) || state.StartsWith("lecture-start", StringComparison.Ordinal)) return;
        vm.Lectures.Rows[2].OpenCommand.Execute(null);
        if (state.StartsWith("lecture-kept", StringComparison.Ordinal)) vm.Lectures.KeepCommand.Execute(null);
    }
}
