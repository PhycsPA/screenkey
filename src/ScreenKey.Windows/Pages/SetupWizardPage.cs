using System.Windows;
using System.Windows.Controls;
using ScreenKey.Windows.Core.Code;
using ScreenKey.Windows.Core.Policy;
using ScreenKey.Windows.Hardening;

namespace ScreenKey.Windows.Pages;

/// <summary>One-time setup: keyholder + send authenticator once. No nightly resend.</summary>
public sealed class SetupWizardPage : UserControl
{
    private int _step;
    private readonly LockPolicy _policy;
    private readonly GuardedPolicyStore _guarded;
    private readonly CodeAuthority _codes;
    private readonly HardeningChecklist _hardening;
    private readonly Action _onFinished;
    private readonly StackPanel _body = new();
    private readonly TextBlock _stepTitle = new() { FontSize = 22, Margin = new Thickness(0, 0, 0, 8) };

    private TextBox? _discordId, _discordName, _relay;
    private TextBlock? _status;

    public SetupWizardPage(PolicyStore store, GuardedPolicyStore guarded, CodeAuthority codes, HardeningChecklist hardening, Action onFinished)
    {
        _policy = store.Load();
        _guarded = guarded;
        _codes = codes;
        _hardening = hardening;
        _onFinished = onFinished;

        var root = new StackPanel();
        root.Children.Add(new TextBlock { Text = "ScreenKey Windows setup", FontSize = 28, Margin = new Thickness(0, 0, 0, 4) });
        root.Children.Add(_stepTitle);
        root.Children.Add(_body);
        var nav = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
        var back = new Button { Content = "Back" };
        var next = new Button { Content = "Next" };
        back.Click += (_, _) => { if (_step > 0) { _step--; Render(); } };
        next.Click += async (_, _) => await NextAsync();
        nav.Children.Add(back);
        nav.Children.Add(next);
        root.Children.Add(nav);
        Content = root;
        Render();
    }

    private void Render()
    {
        _body.Children.Clear();
        switch (_step)
        {
            case 0:
                _stepTitle.Text = "Welcome";
                _body.Children.Add(Wrap(
                    "One-time setup: pick a Discord keyholder and send them an authenticator code once. " +
                    "After that, ScreenKey Windows restricts usage every day at 22:00. It does not shut the PC down. " +
                    "While locked you can only enter the code or shut down. The code is never resent automatically."));
                break;
            case 1:
                _stepTitle.Text = "Keyholder";
                _body.Children.Add(Wrap("Paste the Discord user ID of the person who will hold the authenticator. The code is never shown to you."));
                _discordId = Row(_body, "Discord user ID", _policy.KeyholderDiscordId ?? "");
                _discordName = Row(_body, "Display name", _policy.KeyholderDisplayName ?? "");
                _relay = Row(_body, "Relay URL", _policy.RelayBaseUrl);
                break;
            case 2:
                _stepTitle.Text = "Send authenticator once";
                _body.Children.Add(Wrap("ScreenKey Windows generates the code, stores only a hash, and the relay DMs your keyholder. This happens once — not every night."));
                _status = new TextBlock { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
                var send = new Button { Content = "Create and send authenticator code" };
                send.Click += async (_, _) => await SendCodeAsync();
                _body.Children.Add(send);
                _body.Children.Add(_status);
                if (!string.IsNullOrEmpty(_policy.UnlockCodeHash))
                    _status.Text = "Authenticator already configured (hash stored). You can continue.";
                break;
            case 3:
                _stepTitle.Text = "Hardening (optional)";
                _body.Children.Add(Wrap("Optional. Uninstall protection requires the authenticator code at the service level."));
                foreach (var item in _hardening.Evaluate(_policy))
                    _body.Children.Add(new TextBlock { Text = $"{item.Status}: {item.Title}", Margin = new Thickness(0, 6, 0, 0) });
                break;
            default:
                _stepTitle.Text = "Done";
                _body.Children.Add(Wrap("Setup complete. ScreenKey Windows will restrict usage at 22:00 every day. No daily code send. Unlock with the keyholder’s authenticator, or shut down."));
                break;
        }
    }

    private async Task NextAsync()
    {
        try
        {
            if (_step == 1)
            {
                _policy.KeyholderDiscordId = _discordId?.Text.Trim();
                _policy.KeyholderDisplayName = string.IsNullOrWhiteSpace(_discordName?.Text) ? null : _discordName!.Text.Trim();
                _policy.RelayBaseUrl = _relay?.Text.Trim() ?? _policy.RelayBaseUrl;
                _guarded.Save(_policy);
            }
            else if (_step == 2)
            {
                if (string.IsNullOrEmpty(_policy.UnlockCodeHash))
                {
                    MessageBox.Show("Send the authenticator code once before continuing.", "ScreenKey Windows");
                    return;
                }
            }
            else if (_step >= 4)
            {
                _policy.SetupComplete = true;
                _policy.SetupCompletedOn = DateOnly.FromDateTime(DateTime.Today);
                _policy.Hardening.UninstallProtectionAck = true;
                _guarded.Save(_policy);
                _onFinished();
                return;
            }

            _step++;
            if (_step > 4) _step = 4;
            Render();
            if (_step == 4)
            {
                _policy.SetupComplete = true;
                _policy.SetupCompletedOn = DateOnly.FromDateTime(DateTime.Today);
                _policy.Hardening.UninstallProtectionAck = true;
                _guarded.Save(_policy);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "ScreenKey Windows");
        }

        await Task.CompletedTask;
    }

    private async Task SendCodeAsync()
    {
        if (string.IsNullOrWhiteSpace(_policy.KeyholderDiscordId))
        {
            _status!.Text = "Set keyholder Discord ID on the previous step.";
            return;
        }

        if (!string.IsNullOrEmpty(_policy.UnlockCodeHash))
        {
            var again = MessageBox.Show(
                "An authenticator was already sent. Sending again creates a NEW code and invalidates the old one. Continue?",
                "ScreenKey Windows", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (again != MessageBoxResult.Yes) return;
        }

        try
        {
            _status!.Text = "Generating → Delivering via Discord (one-time)…";
            var relay = new RelayClient { BaseUrl = _policy.RelayBaseUrl, ApiKey = _policy.RelayApiKey };
            var authority = new CodeAuthority(relay);
            var result = await authority.CreateAndDeliverBlindAsync(_policy.KeyholderDiscordId);
            if (!result.Ok)
            {
                _status.Text = result.Error ?? "Delivery failed.";
                return;
            }

            _policy.UnlockCodeHash = result.HashBase64;
            _policy.UnlockCodeSalt = result.SaltBase64;
            _guarded.Save(_policy);
            _status.Text = "Sent once to your keyholder. ScreenKey Windows will never show it to you and will not send it again at 22:00.";
        }
        catch (Exception ex)
        {
            if (_status is not null)
                _status.Text = "Could not send code: " + ex.Message;
            else
                MessageBox.Show(ex.Message, "ScreenKey Windows");
        }
    }

    private static TextBox Row(Panel parent, string label, string value)
    {
        parent.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
        var box = new TextBox { Text = value };
        parent.Children.Add(box);
        return box;
    }

    private static TextBlock Wrap(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
}
