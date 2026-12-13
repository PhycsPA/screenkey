using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScreenKey.Windows.Core.Code;
using ScreenKey.Windows.Core.Policy;
using ScreenKey.Windows.Core.Protection;
using ScreenKey.Windows.Hardening;

namespace ScreenKey.Windows.Pages;

public sealed class HardeningPage : UserControl
{
    private readonly PolicyStore _store;
    private readonly GuardedPolicyStore _guarded;
    private readonly HardeningChecklist _checklist;
    private readonly CodeAuthority _codes;
    private readonly Action _refresh;
    private LockPolicy _policy;
    private readonly StackPanel _list = new();
    private readonly TextBlock _busy = new()
    {
        Text = "",
        Margin = new Thickness(0, 8, 0, 8),
        Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x6D, 0x3B)),
        TextWrapping = TextWrapping.Wrap
    };
    private bool _working;

    public HardeningPage(PolicyStore store, GuardedPolicyStore guarded, HardeningChecklist checklist, CodeAuthority codes, Action refresh)
    {
        _store = store;
        _guarded = guarded;
        _checklist = checklist;
        _codes = codes;
        _refresh = refresh;
        _policy = store.Load();

        var root = new StackPanel();
        root.Children.Add(new TextBlock { Text = "Hardening", FontSize = 24, Margin = new Thickness(0, 0, 0, 8) });
        root.Children.Add(new TextBlock
        {
            Text = "Optional extra protection. Green “Applied” means done. Yellow “Not yet” means you can skip or mark later. Actions that need Admin will not freeze the window — wait for the UAC prompt.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.85,
            Margin = new Thickness(0, 0, 0, 12)
        });
        root.Children.Add(_busy);
        root.Children.Add(_list);
        Content = root;
        RenderList();
    }

    private void RenderList()
    {
        _policy = _store.Load();
        _list.Children.Clear();

        foreach (var item in _checklist.Evaluate(_policy, refreshBitLocker: false))
        {
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xFC, 0xF8)),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10),
                BorderBrush = new SolidColorBrush(item.IsApplied
                    ? Color.FromRgb(0x2F, 0x6B, 0x4F)
                    : Color.FromRgb(0xE0, 0xD6, 0xC8)),
                BorderThickness = new Thickness(item.IsApplied ? 2 : 1)
            };

            var col = new StackPanel();
            var header = new DockPanel { LastChildFill = true };
            var badge = new TextBlock
            {
                Text = item.IsApplied ? "✓ Applied" : "○ Not yet",
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(item.IsApplied
                    ? Color.FromRgb(0x2F, 0x6B, 0x4F)
                    : Color.FromRgb(0x8A, 0x6D, 0x3B)),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(badge, Dock.Left);
            header.Children.Add(badge);
            header.Children.Add(new TextBlock
            {
                Text = item.Title,
                FontWeight = FontWeights.SemiBold,
                FontSize = 15,
                VerticalAlignment = VerticalAlignment.Center
            });
            col.Children.Add(header);
            col.Children.Add(new TextBlock
            {
                Text = item.Description,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0),
                Opacity = 0.9
            });
            if (!string.IsNullOrEmpty(item.Guidance))
            {
                col.Children.Add(new TextBlock
                {
                    Text = item.Guidance,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0),
                    Opacity = 0.7,
                    FontStyle = FontStyles.Italic
                });
            }

            // Per-item quick action (no full-page freeze)
            var action = CreateActionFor(item.Id, item.IsApplied);
            if (action is not null)
                col.Children.Add(action);

            border.Child = col;
            _list.Children.Add(border);
        }

        // Uninstall authorize block
        _list.Children.Add(new TextBlock
        {
            Text = "Authorize uninstall / service stop",
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 8, 0, 6)
        });
        _list.Children.Add(new TextBlock
        {
            Text = "Only needed if you want to remove ScreenKey Windows. Enter the authenticator code for a 10-minute window.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
            Margin = new Thickness(0, 0, 0, 8)
        });
        var codeBox = new PasswordBox { Height = 36, Margin = new Thickness(0, 0, 0, 8) };
        var authStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        var authBtn = new Button { Content = "Authorize uninstall with code", HorizontalAlignment = HorizontalAlignment.Left };
        authBtn.Click += (_, _) =>
        {
            if (_working) return;
            try
            {
                if (string.IsNullOrEmpty(_policy.UnlockCodeHash) || string.IsNullOrEmpty(_policy.UnlockCodeSalt))
                {
                    authStatus.Text = "No authenticator configured yet — finish setup first.";
                    return;
                }

                var code = codeBox.Password;
                codeBox.Password = string.Empty;
                if (!_codes.Verify(code, _policy.UnlockCodeHash, _policy.UnlockCodeSalt))
                {
                    authStatus.Text = "Invalid code.";
                    return;
                }

                UninstallProtection.Grant(_policy);
                _policy.Hardening.UninstallProtectionAck = true;
                TrySave();
                authStatus.Text = $"Authorized until {_policy.UninstallAuthorizedUntilUtc:u}.";
                RenderList();
            }
            catch (Exception ex)
            {
                authStatus.Text = ex.Message;
            }
        };
        _list.Children.Add(codeBox);
        _list.Children.Add(authBtn);
        _list.Children.Add(authStatus);
    }

    private FrameworkElement? CreateActionFor(string id, bool alreadyApplied)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };

        void AddMark(string label, Action mutate)
        {
            var b = new Button
            {
                Content = alreadyApplied ? "Applied ✓" : label,
                IsEnabled = !alreadyApplied && !_working,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0)
            };
            if (alreadyApplied)
            {
                b.Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x6B, 0x4F));
                b.Foreground = Brushes.White;
            }
            b.Click += (_, _) =>
            {
                if (_working || alreadyApplied) return;
                try
                {
                    mutate();
                    TrySave();
                    _busy.Text = "Saved — marked as applied.";
                    RenderList();
                    _refresh();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "ScreenKey Windows");
                }
            };
            panel.Children.Add(b);
        }

        switch (id)
        {
            case "service":
                AddMark("Mark service as set up", () =>
                {
                    _policy.Hardening.ServiceProtectedAck = true;
                    _policy.Hardening.UninstallProtectionAck = true;
                });
                break;
            case "uninstall":
                if (string.IsNullOrEmpty(_policy.UnlockCodeHash))
                {
                    panel.Children.Add(new TextBlock
                    {
                        Text = "Go to Setup → send authenticator once. Then this can show Applied.",
                        TextWrapping = TextWrapping.Wrap,
                        Opacity = 0.8,
                        VerticalAlignment = VerticalAlignment.Center,
                        MaxWidth = 420
                    });
                }
                else
                {
                    AddMark("Acknowledge uninstall protection", () => _policy.Hardening.UninstallProtectionAck = true);
                }
                break;
            case "bitlocker-escrow":
                AddMark("Mark recovery key sent to keyholder", () =>
                {
                    _policy.Hardening.BitLockerRecoveryEscrowed = true;
                    _policy.Hardening.BitLockerRecommendedAck = true;
                });
                break;
            case "uefi":
                AddMark("Mark UEFI password done", () => _policy.Hardening.UefiPasswordEscrowed = true);
                break;
            case "usb-boot":
                AddMark("Mark USB boot disabled", () => _policy.Hardening.UsbBootDisabledAck = true);
                break;
            case "bcd":
            {
                var apply = new Button
                {
                    Content = alreadyApplied ? "BCD applied ✓" : "Apply BCD (Admin / UAC)",
                    IsEnabled = !alreadyApplied && !_working,
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 0, 8, 0)
                };
                if (alreadyApplied)
                {
                    apply.Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x6B, 0x4F));
                    apply.Foreground = Brushes.White;
                }
                apply.Click += async (_, _) =>
                {
                    if (_working || alreadyApplied) return;
                    _working = true;
                    _busy.Text = "Waiting for Administrator (UAC)… the window stays responsive. Click Yes on the Windows prompt.";
                    apply.IsEnabled = false;
                    try
                    {
                        var (ok, msg) = await _checklist.ApplyBcdHardeningAsync().ConfigureAwait(true);
                        if (ok)
                        {
                            _policy.Hardening.BcdHardeningApplied = true;
                            TrySave();
                            _busy.Text = "BCD applied.";
                        }
                        else
                        {
                            _busy.Text = "";
                            MessageBox.Show(msg, "ScreenKey Windows", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                        RenderList();
                        _refresh();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(ex.Message, "ScreenKey Windows");
                    }
                    finally
                    {
                        _working = false;
                        _busy.Text = "";
                    }
                };
                panel.Children.Add(apply);

                if (!alreadyApplied)
                {
                    var mark = new Button
                    {
                        Content = "Mark BCD as done (manual)",
                        Padding = new Thickness(12, 6, 12, 6)
                    };
                    mark.Click += (_, _) =>
                    {
                        if (_working) return;
                        _policy.Hardening.BcdHardeningApplied = true;
                        TrySave();
                        _busy.Text = "Saved — BCD marked as applied.";
                        RenderList();
                        _refresh();
                    };
                    panel.Children.Add(mark);
                }
                break;
            }
            case "bitlocker":
                // Detection only — no mark needed beyond Windows settings
                panel.Children.Add(new TextBlock
                {
                    Text = "Status comes from Windows BitLocker (cached). No click needed here.",
                    Opacity = 0.7,
                    VerticalAlignment = VerticalAlignment.Center
                });
                break;
            default:
                return null;
        }

        return panel.Children.Count == 0 ? null : panel;
    }

    private void TrySave()
    {
        // Prefer guarded store; if locked, show clear error instead of hanging.
        try
        {
            _guarded.Save(_policy);
        }
        catch (InvalidOperationException ex)
        {
            // Fall back only shouldn't happen when unlocked; surface message.
            MessageBox.Show(ex.Message, "ScreenKey Windows");
            throw;
        }
    }
}
