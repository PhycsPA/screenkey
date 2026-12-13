using System.Windows;
using System.Windows.Controls;
using ScreenKey.Windows.Controls;
using ScreenKey.Windows.Core.Locking;
using ScreenKey.Windows.Core.Policy;
using ScreenKey.Windows.Schedule;

namespace ScreenKey.Windows.Pages;

public sealed class SchedulePage : UserControl
{
    public SchedulePage(PolicyStore store, GuardedPolicyStore guarded, LockStateMachine machine, Action refresh)
    {
        var policy = store.Load();
        var root = new StackPanel();
        root.Children.Add(new TextBlock { Text = "Schedule", FontSize = 24, Margin = new Thickness(0, 0, 0, 8) });
        root.Children.Add(new TextBlock
        {
            Text = "Goal vs current times. Choose automatic duration (from the gap) or set weeks manually. The graph shows the full ease-out curve with goal/current bedtime lines and a Now marker.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
            Margin = new Thickness(0, 0, 0, 12)
        });

        var goalBed = AddTimeRow(root, "Goal bedtime (19:00–24:00)", policy.GoalBedtimeMinutes);
        var goalWake = AddTimeRow(root, "Goal wake (02:00–10:00)", policy.GoalWakeMinutes);
        var curBed = AddTimeRow(root, "Current bedtime (19:00–01:00)", policy.CurrentBedtimeMinutes);
        var curWake = AddTimeRow(root, "Current wake (10:00–14:00)", policy.CurrentWakeMinutes);

        var auto = new RadioButton { Content = "Automatic duration (from gap)", IsChecked = policy.DurationMode == DurationMode.Automatic, GroupName = "dur" };
        var manual = new RadioButton { Content = "Manual duration", IsChecked = policy.DurationMode == DurationMode.Manual, GroupName = "dur", Margin = new Thickness(0, 8, 0, 0) };
        var suggested = SleepScheduleEngine.SuggestAutomaticWeeks(
            new ScheduleTime(policy.CurrentBedtimeMinutes), new ScheduleTime(policy.GoalBedtimeMinutes),
            new ScheduleTime(policy.CurrentWakeMinutes), new ScheduleTime(policy.GoalWakeMinutes));
        var weeksBox = new TextBox { Text = (policy.ManualWeeks ?? suggested).ToString(), Width = 60 };
        var weeksPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        weeksPanel.Children.Add(new TextBlock { Text = "Weeks (1–12): ", VerticalAlignment = VerticalAlignment.Center });
        weeksPanel.Children.Add(weeksBox);

        var summary = new TextBlock { Margin = new Thickness(0, 12, 0, 8), TextWrapping = TextWrapping.Wrap };
        var graph = new ScheduleGraph { Height = 280, NowDate = DateOnly.FromDateTime(DateTime.Today) };

        void RecomputePreview()
        {
            try
            {
                var input = BuildInput(goalBed, goalWake, curBed, curWake, auto, weeksBox);
                var plan = SleepScheduleEngine.Compute(input);
                summary.Text = plan.SummaryText + (plan.DurationMode == DurationMode.Manual
                    ? $" · auto would suggest {plan.SuggestedAutoWeeks} weeks"
                    : "");
                graph.Plan = plan;
            }
            catch (Exception ex)
            {
                summary.Text = ex.Message;
            }
        }

        auto.Checked += (_, _) => RecomputePreview();
        manual.Checked += (_, _) => RecomputePreview();
        weeksBox.TextChanged += (_, _) => RecomputePreview();
        foreach (var tb in new[] { goalBed, goalWake, curBed, curWake })
            tb.TextChanged += (_, _) => RecomputePreview();

        var save = new Button { Content = "Save schedule", Margin = new Thickness(0, 12, 0, 0) };
        save.Click += (_, _) =>
        {
            try
            {
                var input = BuildInput(goalBed, goalWake, curBed, curWake, auto, weeksBox);
                _ = SleepScheduleEngine.Compute(input);
                if (policy.SetupComplete &&
                    MessageBox.Show("Saving restarts the transition from today. Continue?", "ScreenKey Windows",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                policy.GoalBedtimeMinutes = input.GoalBedtime.ScheduleMinutes;
                policy.GoalWakeMinutes = input.GoalWake.ScheduleMinutes;
                policy.CurrentBedtimeMinutes = input.CurrentBedtime.ScheduleMinutes;
                policy.CurrentWakeMinutes = input.CurrentWake.ScheduleMinutes;
                policy.DurationMode = input.DurationMode;
                policy.ManualWeeks = input.ManualWeeks;
                policy.ManualDays = null;
                policy.TransitionStart = DateOnly.FromDateTime(DateTime.Today);
                guarded.Save(policy);
                MessageBox.Show("Schedule saved.", "ScreenKey Windows");
                refresh();
                RecomputePreview();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "ScreenKey Windows");
            }
        };

        root.Children.Add(auto);
        root.Children.Add(manual);
        root.Children.Add(weeksPanel);
        root.Children.Add(save);
        root.Children.Add(summary);
        root.Children.Add(new TextBlock { Text = "Transition graph", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 8) });
        root.Children.Add(graph);
        Content = root;
        RecomputePreview();
    }

    private static TextBox AddTimeRow(Panel root, string label, int scheduleMinutes)
    {
        root.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
        var box = new TextBox { Text = new ScheduleTime(scheduleMinutes).ToDisplayString() };
        root.Children.Add(box);
        return box;
    }

    private static SleepScheduleInput BuildInput(
        TextBox goalBed, TextBox goalWake, TextBox curBed, TextBox curWake,
        RadioButton auto, TextBox weeksBox)
    {
        var mode = auto.IsChecked == true ? DurationMode.Automatic : DurationMode.Manual;
        int? manualWeeks = null;
        if (mode == DurationMode.Manual)
        {
            if (!int.TryParse(weeksBox.Text, out var w))
                throw new ArgumentException("Enter manual weeks 1–12.");
            manualWeeks = w;
        }

        return new SleepScheduleInput
        {
            GoalBedtime = ParseBed(goalBed.Text),
            GoalWake = ParseWake(goalWake.Text),
            CurrentBedtime = ParseBed(curBed.Text),
            CurrentWake = ParseWake(curWake.Text),
            TransitionStart = DateOnly.FromDateTime(DateTime.Today),
            DurationMode = mode,
            ManualWeeks = manualWeeks
        };
    }

    private static ScheduleTime ParseBed(string text)
    {
        var (h, m) = ParseHm(text);
        var nextDay = h is >= 0 and <= 1;
        if (h == 0 && m == 0) nextDay = true;
        return ScheduleTime.FromClock(h, m, nextDay);
    }

    private static ScheduleTime ParseWake(string text)
    {
        var (h, m) = ParseHm(text);
        return ScheduleTime.FromClock(h, m);
    }

    private static (int h, int m) ParseHm(string text)
    {
        var parts = text.Trim().Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var m))
            throw new ArgumentException($"Invalid time '{text}'. Use HH:mm.");
        return (h, m);
    }
}
