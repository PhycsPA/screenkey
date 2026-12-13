using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using ScreenKey.Windows.Pages;
using ScreenKey.Windows.Core.Code;
using ScreenKey.Windows.Core.Locking;
using ScreenKey.Windows.Core.Policy;
using ScreenKey.Windows.Core.Protection;
using ScreenKey.Windows.Hardening;

namespace ScreenKey.Windows;

public partial class MainWindow : Window
{
    private readonly PolicyStore _store = new();
    private readonly LockStateMachine _machine;
    private readonly AccessGate _gate;
    private readonly GuardedPolicyStore _guarded;
    private readonly CodeAuthority _codes;
    private readonly HardeningChecklist _hardening = new();
    private readonly DispatcherTimer _timer;
    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
        _machine = new LockStateMachine(_store);
        _gate = new AccessGate(_machine, _store);
        _guarded = new GuardedPolicyStore(_store, _gate);
        var policy = _store.Load();
        _machine.LoadPersistedUnlock(policy);
        var relay = new RelayClient { BaseUrl = policy.RelayBaseUrl, ApiKey = policy.RelayApiKey };
        _codes = new CodeAuthority(relay);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += (_, _) => RefreshLockMode();
        _timer.Start();

        if (!policy.SetupComplete)
            ShowSetup();
        else
            ShowHome();

        RefreshLockMode();
    }

    private void RefreshLockMode()
    {
        var policy = _store.Load();
        _machine.LoadPersistedUnlock(policy);
        var locked = _gate.IsLocked();
        LockedUiRoot.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        FullUiRoot.Visibility = locked ? Visibility.Collapsed : Visibility.Visible;
        Topmost = locked;
        if (locked)
            WindowState = WindowState.Maximized;
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        if (_gate.IsLocked())
        {
            e.Cancel = true;
            UnlockStatus.Text = "While locked you can Unlock with the code or Shut down — closing the window is blocked.";
        }
    }

    private void NavHome_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureUnlockedUi()) return;
        ShowHome();
    }

    private void NavSchedule_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureUnlockedUi()) return;
        ShowSchedule();
    }

    private void NavKeyholder_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureUnlockedUi()) return;
        ShowKeyholder();
    }

    private void NavHardening_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureUnlockedUi()) return;
        ShowHardening();
    }

    private void NavSetup_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureUnlockedUi()) return;
        ShowSetup();
    }

    private bool EnsureUnlockedUi()
    {
        var d = _gate.EnsureCanViewFullUi();
        if (d.Allowed) return true;
        MessageBox.Show(d.Reason, "ScreenKey Windows", MessageBoxButton.OK, MessageBoxImage.Warning);
        RefreshLockMode();
        return false;
    }

    private void ShowHome() => PageHost.Content = new HomePage(_store, _machine, RefreshAll);
    private void ShowSchedule() => PageHost.Content = new SchedulePage(_store, _guarded, _machine, RefreshAll);
    private void ShowKeyholder() => PageHost.Content = new KeyholderPage(_store, _guarded, _codes, RefreshAll);
    private void ShowHardening() => PageHost.Content = new HardeningPage(_store, _guarded, _hardening, _codes, RefreshAll);
    private void ShowSetup() => PageHost.Content = new SetupWizardPage(_store, _guarded, _codes, _hardening, () => { ShowHome(); RefreshLockMode(); });

    private void RefreshAll() => RefreshLockMode();

    private void Unlock_Click(object sender, RoutedEventArgs e)
    {
        var policy = _store.Load();
        var code = UnlockBox.Password;
        UnlockBox.Password = string.Empty;

        if (string.IsNullOrEmpty(policy.UnlockCodeHash) || string.IsNullOrEmpty(policy.UnlockCodeSalt))
        {
            UnlockStatus.Text = "No authenticator configured.";
            return;
        }

        if (!_codes.Verify(code, policy.UnlockCodeHash, policy.UnlockCodeSalt))
        {
            UnlockStatus.Text = "Invalid code.";
            return;
        }

        _machine.MarkUnlockedWithCode(DateTime.Now);
        policy.UnlockedForLockDate = _machine.UnlockedForLockDate;
        // Persist unlock without GuardedPolicyStore mutation gate: unlock must work while locked.
        _store.Save(policy);
        UnlockStatus.Text = "Unlocked until tonight at 22:00.";
        RefreshLockMode();
        ShowHome();
    }

    private void Shutdown_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            "Shut down this PC now? ScreenKey Windows will not force a shutdown on its own — only you can choose this.",
            "ScreenKey Windows",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        _allowClose = true;
        if (!SystemShutdown.TryShutdown())
        {
            _allowClose = false;
            UnlockStatus.Text = "Could not start shutdown. Try Start → Power → Shut down.";
        }
    }
}
