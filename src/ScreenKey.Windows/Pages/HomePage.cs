using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScreenKey.Windows.Controls;
using ScreenKey.Windows.Core.Account;
using ScreenKey.Windows.Core.Locking;
using ScreenKey.Windows.Core.Policy;

namespace ScreenKey.Windows.Pages;

public sealed class HomePage : UserControl
{
    public HomePage(PolicyStore store, LockStateMachine machine, Action refresh)
    {
        var policy = store.Load();
        if (string.IsNullOrWhiteSpace(policy.KeyholderDiscordId))
        {
            policy.KeyholderDiscordId = "481833544885207042";
            policy.KeyholderDisplayName ??= "Philos";
        }

        machine.LoadPersistedUnlock(policy);
        var state = machine.Evaluate(DateTime.Now, policy);
        var status = state == LockState.Locked ? "Locked" : "Unlocked";
        var detail = !policy.SetupComplete
            ? "Finish one-time setup. Keyholder defaults to Philos. Send the authenticator once."
            : state == LockState.Locked
                ? "Usage is restricted. Enter the keyholder code or shut down. ScreenKey Windows does not power off the PC by itself."
                : $"Locks at 22:00.\nAuthenticator held by {policy.KeyholderDisplayName} ({policy.KeyholderDiscordId}).";

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = status,
            FontSize = 28,
            FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont"),
            Margin = new Thickness(0, 0, 0, 8)
        });
        stack.Children.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

        var accountLine = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
            Margin = new Thickness(0, 0, 0, 8),
            Text = $"Account API: {policy.AccountApiUrl}\n" +
                   (string.IsNullOrEmpty(policy.AccountLinkCode)
                       ? "Not linked yet."
                       : $"Phone join code: {policy.AccountLinkCode}")
        };
        stack.Children.Add(accountLine);

        var link = new Button { Content = "Link account", HorizontalAlignment = HorizontalAlignment.Left };
        link.Click += async (_, _) =>
        {
            link.IsEnabled = false;
            var (ok, message) = await new AccountClient().EnsureAccountAsync(policy);
            if (ok || !string.IsNullOrEmpty(policy.AccountToken))
                store.Save(policy);
            accountLine.Text = message;
            link.IsEnabled = true;
        };
        stack.Children.Add(link);

        stack.Children.Add(new TextBlock
        {
            Text = "Transition graph",
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 16, 0, 8)
        });
        try
        {
            var plan = machine.TryGetPlanningPlan(policy);
            if (plan is null)
                stack.Children.Add(new TextBlock { Text = "Set a valid schedule to draw the graph." });
            else
            {
                stack.Children.Add(new TextBlock { Text = plan.SummaryText, Opacity = 0.75, Margin = new Thickness(0, 0, 0, 8) });
                stack.Children.Add(new ScheduleGraph { Height = 280, Plan = plan, NowDate = DateOnly.FromDateTime(DateTime.Today) });
            }
        }
        catch (Exception ex)
        {
            stack.Children.Add(new TextBlock { Text = "Graph unavailable: " + ex.Message, TextWrapping = TextWrapping.Wrap });
        }

        Content = stack;
    }
}
