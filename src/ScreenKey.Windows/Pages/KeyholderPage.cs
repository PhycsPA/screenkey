using System.Windows;
using System.Windows.Controls;
using ScreenKey.Windows.Core.Code;
using ScreenKey.Windows.Core.Policy;

namespace ScreenKey.Windows.Pages;

public sealed class KeyholderPage : UserControl
{
    public KeyholderPage(PolicyStore store, GuardedPolicyStore guarded, CodeAuthority codes, Action refresh)
    {
        var policy = store.Load();
        var root = new StackPanel();
        root.Children.Add(new TextBlock { Text = "Keyholder", FontSize = 24, Margin = new Thickness(0, 0, 0, 8) });
        root.Children.Add(new TextBlock
        {
            Text = "One trusted Discord user holds the authenticator. It is sent once at setup (or when you deliberately replace the keyholder). It is not resent at 22:00. You never see the code.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
            Margin = new Thickness(0, 0, 0, 12)
        });

        root.Children.Add(new TextBlock { Text = "Discord user ID", FontWeight = FontWeights.SemiBold });
        var idBox = new TextBox { Text = policy.KeyholderDiscordId ?? "" };
        root.Children.Add(idBox);

        root.Children.Add(new TextBlock { Text = "Display name (optional)", FontWeight = FontWeights.SemiBold });
        var nameBox = new TextBox { Text = policy.KeyholderDisplayName ?? "" };
        root.Children.Add(nameBox);

        root.Children.Add(new TextBlock { Text = "Relay base URL", FontWeight = FontWeights.SemiBold });
        var relayBox = new TextBox { Text = policy.RelayBaseUrl };
        root.Children.Add(relayBox);

        var status = new TextBlock { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        var send = new Button { Content = "Create and send unlock code", Margin = new Thickness(0, 12, 0, 0) };
        send.Click += async (_, _) =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(idBox.Text))
                {
                    MessageBox.Show("Enter the keyholder Discord user ID.", "ScreenKey Windows");
                    return;
                }

                status.Text = "Generating → Delivering via Discord…";
                codes.GetType(); // keep reference
                var relay = new RelayClient { BaseUrl = relayBox.Text.Trim(), ApiKey = policy.RelayApiKey };
                var authority = new CodeAuthority(relay);
                var result = await authority.CreateAndDeliverBlindAsync(idBox.Text.Trim());
                if (!result.Ok)
                {
                    status.Text = result.Error ?? "Delivery failed";
                    return;
                }

                policy.KeyholderDiscordId = idBox.Text.Trim();
                policy.KeyholderDisplayName = string.IsNullOrWhiteSpace(nameBox.Text) ? null : nameBox.Text.Trim();
                policy.RelayBaseUrl = relayBox.Text.Trim();
                policy.UnlockCodeHash = result.HashBase64;
                policy.UnlockCodeSalt = result.SaltBase64;
                guarded.Save(policy);
                status.Text = $"Sent to your keyholder on Discord ({policy.KeyholderDisplayName ?? policy.KeyholderDiscordId}). ScreenKey Windows will never show the code to you.";
                refresh();
            }
            catch (Exception ex)
            {
                status.Text = ex.Message;
            }
        };

        root.Children.Add(send);
        root.Children.Add(status);
        Content = root;
    }
}
