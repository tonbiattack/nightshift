using System.Drawing;
using System.Windows.Forms;
using Nightshift.Core.Display;
using Nightshift.Core.Power;
using Nightshift.Core.Service;
using Nightshift.Core.State;
using Nightshift.Core.Tray;

namespace Nightshift.App;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private const int NightDisplayGraceSeconds = 10;
    private const int WakePauseSeconds = 15;

    private readonly ModeService _service;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _nightItem;
    private readonly ToolStripMenuItem _normalItem;
    private readonly ToolStripMenuItem _wakeItem;
    private readonly ToolStripMenuItem _exitItem;
    private readonly ToolStripMenuItem _recoverItem;
    private readonly System.Windows.Forms.Timer _refreshTimer;
    private readonly SynchronizationContext _uiContext;
    private readonly string _statePath;
    private readonly NightDisplayGuard _displayGuard;
    private readonly NativeDisplayNotificationSource _displayNotifications;
    private readonly System.Windows.Forms.Timer _displayTimer;
    private readonly NativeInputIdle _inputIdle;
    private readonly HotkeyWindow _hotkeyWindow;

    private NightshiftStatus _status;
    private bool _busy;
    private bool _exiting;
    private bool _exitAfterOperation;
    private bool _acWarningShown;
    private int _refreshInFlight;
    private DateTime? _wakePauseUntil;

    public TrayApplicationContext(ModeService service)
    {
        _service = service;
        _statePath = SessionStore.DefaultStateFilePath;
        _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

        _displayGuard = new NightDisplayGuard(new NativeDisplayController());
        _inputIdle = new NativeInputIdle();
        _displayNotifications = new NativeDisplayNotificationSource();
        _displayNotifications.DisplayStateChanged += OnDisplayStateChanged;
        _displayNotifications.Start();

        _menu = new ContextMenuStrip();
        _nightItem = new ToolStripMenuItem(Strings.MenuNight);
        _normalItem = new ToolStripMenuItem(Strings.MenuNormal);
        _wakeItem = new ToolStripMenuItem(Strings.MenuWake);
        _exitItem = new ToolStripMenuItem(Strings.MenuExit);
        _recoverItem = new ToolStripMenuItem(Strings.MenuRecover);

        _nightItem.Click += (_, _) => BeginEnable();
        _normalItem.Click += (_, _) => BeginDisable();
        _wakeItem.Click += (_, _) => BeginWake();
        _recoverItem.Click += (_, _) => BeginRecover();
        _exitItem.Click += (_, _) => BeginExit();

        _menu.Items.Add(_nightItem);
        _menu.Items.Add(_normalItem);
        _menu.Items.Add(_wakeItem);
        _menu.Items.Add(_recoverItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = TrayIconCache.Get(IconState.Normal),
            Text = Strings.AppName,
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.MouseClick += OnTrayMouseClick;
        EnsureTrayIconVisible();

        _status = new NightshiftStatus(
            NightshiftModeState.Switching, null, null, null, null, null, null, null, null, Strings.Starting);

        _refreshTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        _refreshTimer.Tick += (_, _) =>
        {
            EnsureTrayIconVisible();
            RequestRefresh();
        };
        _refreshTimer.Start();

        _displayTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _displayTimer.Tick += (_, _) => EnforceNightDisplayPolicy();
        _displayTimer.Start();

        _hotkeyWindow = new HotkeyWindow();
        _hotkeyWindow.Pressed += BeginWake;
        _hotkeyWindow.Register();

        RequestRefresh(showRecoveryPrompt: true);
    }

    private bool _trayVisibilityDone;

    private void EnsureTrayIconVisible()
    {
        if (_trayVisibilityDone)
        {
            return;
        }

        try
        {
            var executablePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(executablePath))
            {
                return;
            }

            if (TrayVisibility.EnsurePromoted(executablePath))
            {
                _trayVisibilityDone = true;
                // Promotions are read when Explorer registers the icon; re-register it once so the
                // new IsPromoted value takes effect without restarting Explorer.
                _notifyIcon.Visible = false;
                _notifyIcon.Visible = true;
            }
        }
        catch (Exception)
        {
            // Tray visibility is best-effort; never let it prevent the tray app from starting.
        }
    }

    private void OnDisplayStateChanged(bool on)
    {
        _displayGuard.OnDisplayState(on);
        if (!on)
        {
            return;
        }

        Post(EnforceNightDisplayPolicy);
    }

    private void EnforceNightDisplayPolicy()
    {
        if (_exiting)
        {
            return;
        }

        if (_status.State != NightshiftModeState.Night)
        {
            _displayGuard.SetNightActive(false);
            _wakePauseUntil = null;
            return;
        }

        var now = DateTime.UtcNow;
        if (_wakePauseUntil is { } until)
        {
            if (now < until)
            {
                return;
            }

            _wakePauseUntil = null;
            _displayGuard.ResumeNightAfterWake();
        }

        // Keep the display on while the user is actually operating the PC, and turn it off
        // again after input has been idle for the grace period.
        _displayGuard.EnforceOff(_inputIdle.GetIdleTime(), NightDisplayGraceSeconds);
    }

    private void BeginWake()
    {
        if (_exiting || _status.State != NightshiftModeState.Night)
        {
            return;
        }

        _wakePauseUntil = DateTime.UtcNow.AddSeconds(WakePauseSeconds);
        _displayGuard.Wake();
        ShowBalloon(Strings.DisplayWoken(WakePauseSeconds), ToolTipIcon.Info);
    }

    private void OnTrayMouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        var state = _status.State;
        switch (state)
        {
            case NightshiftModeState.Normal:
                BeginEnable();
                break;
            case NightshiftModeState.Night:
                BeginDisable();
                break;
            case NightshiftModeState.RecoveryRequired:
                AskRecover();
                break;
            case NightshiftModeState.Switching:
                ShowBalloon(Strings.SwitchingBusy, ToolTipIcon.Info);
                break;
        }
    }

    private void AskRecover()
    {
        if (_busy)
        {
            ShowBalloon(Strings.SwitchingBusy, ToolTipIcon.Info);
            return;
        }

        var answer = MessageBox.Show(
            Strings.RecoveryRequiredHint(_status.Message),
            Strings.AppName,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button1,
            MessageBoxOptions.DefaultDesktopOnly);
        if (answer == DialogResult.Yes)
        {
            BeginRecover();
        }
    }

    private void BeginEnable()
    {
        RunOperation(() => _service.EnableNight());
    }

    private void BeginDisable()
    {
        RunOperation(() => _service.DisableNight());
    }

    private void BeginRecover()
    {
        RunOperation(() => _service.Recover());
    }

    private void BeginExit()
    {
        if (_exiting)
        {
            return;
        }

        if (_busy)
        {
            _exitAfterOperation = true;
            return;
        }

        _exiting = true;
        _refreshTimer.Stop();
        _notifyIcon.Text = Strings.NightRestoreNote;
        _notifyIcon.ShowBalloonTip(1000, Strings.BalloonTitle, Strings.NightRestoreNote, ToolTipIcon.Info);

        Task.Run(() =>
        {
            var state = _service.Inspect();
            OperationResult? result = null;

            if (state.State == NightshiftModeState.Night)
            {
                result = _service.DisableNight();
            }
            else if (state.State == NightshiftModeState.RecoveryRequired)
            {
                result = _service.Recover();
            }
            else if (state.State == NightshiftModeState.Switching)
            {
                result = new OperationResult(false, state, Strings.SwitchingBusy);
            }

            Post(() => FinishExit(state, result));
        });
    }

    private void FinishExit(NightshiftStatus beforeExit, OperationResult? result)
    {
        var failed = result is { Success: false };
        if (!failed && result is not null && result.Status.State == NightshiftModeState.RecoveryRequired)
        {
            failed = true;
        }

        if (failed)
        {
            var detail = result?.Message ?? Strings.SwitchingBusy;
            var answer = MessageBox.Show(
                Strings.ExitRestoreFailedBody(detail + "\n" + (result?.Status.Message ?? ""), _statePath),
                Strings.ExitRestoreFailedTitle,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2,
                MessageBoxOptions.DefaultDesktopOnly);

            if (answer != DialogResult.Yes)
            {
                _exiting = false;
                _refreshTimer.Start();
                if (result is not null)
                {
                    ApplyStatus(result.Status);
                }
                else
                {
                    RequestRefresh();
                }

                return;
            }
        }

        ExitApplication();
    }

    private void ExitApplication()
    {
        try
        {
            _displayTimer.Stop();
            _hotkeyWindow.Dispose();
            _displayNotifications.Dispose();
            _displayGuard.Wake();
            _refreshTimer.Stop();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
        }
        finally
        {
            ExitThread();
        }
    }

    private void RunOperation(Func<OperationResult> operation)
    {
        if (_busy || _exiting)
        {
            ShowBalloon(Strings.SwitchingBusy, ToolTipIcon.Info);
            return;
        }

        _busy = true;
        ApplyStatus(new NightshiftStatus(
            NightshiftModeState.Switching,
            _status.ActivePlanId, _status.ActivePlanName,
            _status.OriginalPlanId, _status.OriginalPlanName,
            _status.NightPlanId, _status.NightPlanName,
            _status.Phase, _status.IsOnAcPower,
            Strings.StateSwitching));

        Task.Run(() =>
        {
            OperationResult result;
            try
            {
                result = operation();
            }
            catch (Exception ex)
            {
                var failStatus = _service.Inspect();
                result = new OperationResult(false, failStatus, ex.Message, NightshiftErrorKind.Unknown);
            }

            Post(() =>
            {
                _busy = false;
                ApplyStatus(result.Status);
                if (!result.Success)
                {
                    if (!_exiting)
                    {
                        MessageBox.Show(
                            Strings.RecoveryRequiredHint(result.Message),
                            Strings.AppName,
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning,
                            MessageBoxDefaultButton.Button1,
                            MessageBoxOptions.DefaultDesktopOnly);
                    }
                }
                else if (result.Status.State == NightshiftModeState.Night)
                {
                    if (result.Status.IsOnAcPower == false && !_acWarningShown)
                    {
                        _acWarningShown = true;
                        ShowBalloon(Strings.AcWarning, ToolTipIcon.Warning);
                    }
                    else if (result.Status.IsOnAcPower != false)
                    {
                        _acWarningShown = false;
                    }
                }

                if (_exitAfterOperation)
                {
                    _exitAfterOperation = false;
                    BeginExit();
                }
            });
        });
    }

    private void RequestRefresh(bool showRecoveryPrompt = false)
    {
        if (_exiting || _busy)
        {
            return;
        }

        if (Interlocked.Exchange(ref _refreshInFlight, 1) == 1)
        {
            return;
        }

        Task.Run(() =>
        {
            NightshiftStatus status;
            try
            {
                status = _service.Inspect();
            }
            catch (Exception ex)
            {
                status = new NightshiftStatus(
                    NightshiftModeState.RecoveryRequired,
                    null, null, null, null, null, null, null, null,
                    $"状態を確認できません: {ex.Message}");
            }

            Post(() =>
            {
                Interlocked.Exchange(ref _refreshInFlight, 0);
                if (_exiting)
                {
                    return;
                }

                if (!_busy)
                {
                    ApplyStatus(status);
                }

                if (status.State == NightshiftModeState.Night)
                {
                    if (status.IsOnAcPower == false && !_acWarningShown)
                    {
                        _acWarningShown = true;
                        ShowBalloon(Strings.AcWarning, ToolTipIcon.Warning);
                    }
                    else if (status.IsOnAcPower != false)
                    {
                        _acWarningShown = false;
                    }
                }
                else
                {
                    _acWarningShown = false;
                }

                if (showRecoveryPrompt && status.State == NightshiftModeState.RecoveryRequired)
                {
                    var answer = MessageBox.Show(
                        Strings.RecoveryPrompt,
                        Strings.AppName,
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button1,
                        MessageBoxOptions.DefaultDesktopOnly);
                    if (answer == DialogResult.Yes)
                    {
                        BeginRecover();
                    }
                }
            });
        });
    }

    private void ApplyStatus(NightshiftStatus status)
    {
        var previousState = _status.State;
        var wasGuarding = _displayGuard.NightActive;
        _status = status;
        if (status.State == NightshiftModeState.Night)
        {
            if (previousState != NightshiftModeState.Night)
            {
                _displayGuard.SetNightActive(true);
            }
        }
        else
        {
            _displayGuard.SetNightActive(false);
            _wakePauseUntil = null;
            if (wasGuarding && status.State != NightshiftModeState.Night)
            {
                _displayGuard.Wake();
            }
        }

        var iconState = status.State switch
        {
            NightshiftModeState.Normal => IconState.Normal,
            NightshiftModeState.Night => IconState.Night,
            NightshiftModeState.Switching => IconState.Switching,
            _ => IconState.RecoveryRequired
        };

        _notifyIcon.Icon = TrayIconCache.Get(iconState);
        _notifyIcon.Text = BuildTooltip(status, iconState);
        _nightItem.Enabled = !_busy && status.State == NightshiftModeState.Normal;
        _normalItem.Enabled = !_busy && status.State == NightshiftModeState.Night;
        _wakeItem.Enabled = !_busy && status.State == NightshiftModeState.Night;
        _recoverItem.Enabled = !_busy && status.State == NightshiftModeState.RecoveryRequired;
        _exitItem.Enabled = !_exiting;
        _recoverItem.Visible = status.State == NightshiftModeState.RecoveryRequired;
    }

    private static string BuildTooltip(NightshiftStatus status, IconState iconState)
    {
        var state = iconState switch
        {
            IconState.Normal => Strings.StateNormal,
            IconState.Night => Strings.StateNight,
            IconState.Switching => Strings.StateSwitching,
            _ => Strings.StateRecoveryRequired
        };

        var power = status.IsOnAcPower switch
        {
            true => $" ({Strings.PowerAc})",
            false => $" ({Strings.PowerBattery})",
            null => ""
        };

        var text = $"{Strings.AppName} — {state}{power}";
        // NotifyIcon.Text is limited to 63 characters on older Windows versions.
        return text.Length <= 63 ? text : text[..63];
    }

    private void ShowBalloon(string message, ToolTipIcon icon)
    {
        _notifyIcon.ShowBalloonTip(3000, Strings.BalloonTitle, message, icon);
    }

    private void Post(Action action)
    {
        _uiContext.Post(_ => action(), null);
    }
}
