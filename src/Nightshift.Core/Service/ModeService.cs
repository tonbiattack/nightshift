using Nightshift.Core.Power;
using Nightshift.Core.State;

namespace Nightshift.Core.Service;

public enum NightshiftModeState
{
    Normal,
    Night,
    Switching,
    RecoveryRequired
}

public enum NightshiftErrorKind
{
    None,
    AccessDenied,
    PlanNotFound,
    Unsupported,
    ExternalPlanChange,
    OriginalPlanMissing,
    CorruptState,
    Busy,
    Unknown
}

public sealed record NightshiftStatus(
    NightshiftModeState State,
    Guid? ActivePlanId,
    string? ActivePlanName,
    Guid? OriginalPlanId,
    string? OriginalPlanName,
    Guid? NightPlanId,
    string? NightPlanName,
    SessionPhase? Phase,
    bool? IsOnAcPower,
    string Message);

public sealed record OperationResult(
    bool Success,
    NightshiftStatus Status,
    string Message,
    NightshiftErrorKind ErrorKind = NightshiftErrorKind.None);

/// <summary>
/// Coordinates power-plan transitions. Invariants:
/// - The original plan is never modified; only a freshly duplicated plan with a new GUID is changed.
/// - A recovery record is saved atomically before any power-plan change.
/// - Unknown or externally activated plans are never switched or deleted.
/// </summary>
public sealed class ModeService
{
    public const uint NightDisplayTimeoutSeconds = 10;
    public const uint NightSleepTimeoutSeconds = 0;

    // Prevents the tray app and CLI processes (or two CLI processes) from changing power plans at the same time.
    private const string ProcessLockName = @"Local\Nightshift.ModeService";

    private readonly IPowerController _power;
    private readonly ISessionStore _store;
    private readonly IPowerSourceMonitor _powerSource;
    private readonly object _gate = new();

    public ModeService(IPowerController power, ISessionStore store, IPowerSourceMonitor powerSource)
    {
        _power = power ?? throw new ArgumentNullException(nameof(power));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _powerSource = powerSource ?? throw new ArgumentNullException(nameof(powerSource));
    }

    public NightshiftStatus Inspect()
    {
        if (!Monitor.TryEnter(_gate))
        {
            return SwitchingStatus();
        }

        var processMutex = TryAcquireProcessMutex();
        if (processMutex is null)
        {
            Monitor.Exit(_gate);
            return SwitchingStatus();
        }

        try
        {
            return BuildStatus();
        }
        finally
        {
            ReleaseProcessMutex(processMutex);
            Monitor.Exit(_gate);
        }
    }

    public OperationResult EnableNight()
    {
        if (!Monitor.TryEnter(_gate))
        {
            return new OperationResult(false, SwitchingStatus(), "前の操作が完了するまでお待ちください。", NightshiftErrorKind.Busy);
        }

        var processMutex = TryAcquireProcessMutex();
        if (processMutex is null)
        {
            Monitor.Exit(_gate);
            return new OperationResult(false, SwitchingStatus(), "前の操作が完了するまでお待ちください。", NightshiftErrorKind.Busy);
        }

        try
        {
            var status = BuildStatus();
            if (status.State == NightshiftModeState.Night)
            {
                return new OperationResult(true, status, "すでに夜間モードです。");
            }

            if (status.State == NightshiftModeState.RecoveryRequired)
            {
                var kind = ErrorKindFor(status);
                return new OperationResult(false, status, status.Message, kind);
            }

            Guid originalId;
            string originalName;
            try
            {
                originalId = _power.GetActivePlanId();
                originalName = _power.ListPlans().FirstOrDefault(p => p.Id == originalId)?.Name ?? originalId.ToString("D");
            }
            catch (PowerOperationException ex)
            {
                var failStatus = SafeStatus(NightshiftModeState.Normal);
                return new OperationResult(false, failStatus, $"現在の電源プランを確認できないため切り替えませんでした。{ex.Message}", ErrorKindFor(ex));
            }

            var state = new SessionState
            {
                OriginalPlanId = originalId,
                OriginalPlanName = originalName,
                NightPlanId = Guid.NewGuid(),
                NightPlanName = SessionState.NightPlanFriendlyName,
                Phase = SessionPhase.Planned,
                StartedAtUtc = DateTimeOffset.UtcNow
            };

            try
            {
                _store.Save(state);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                var failStatus = SafeStatus(NightshiftModeState.Normal);
                return new OperationResult(false, failStatus, $"復旧情報を保存できないため電源プランを変更しませんでした。{ex.Message}", NightshiftErrorKind.Unknown);
            }

            try
            {
                _power.Duplicate(originalId, state.NightPlanId, state.NightPlanName);
                state.Phase = SessionPhase.PlanCreated;
                _store.Save(state);

                _power.SetAcValue(state.NightPlanId, PowerSettings.VideoIdle, NightDisplayTimeoutSeconds);
                _power.SetAcValue(state.NightPlanId, PowerSettings.StandbyIdle, NightSleepTimeoutSeconds);
                state.Phase = SessionPhase.PlanConfigured;
                _store.Save(state);

                VerifyConfiguredNightPlan(state);

                _power.SetActive(state.NightPlanId);
                if (_power.GetActivePlanId() != state.NightPlanId)
                {
                    throw new PowerOperationException(PowerFailureKind.Unknown, "夜間プランが有効になったことを確認できませんでした。");
                }

                state.Phase = SessionPhase.NightActive;
                _store.Save(state);

                var verified = BuildStatus();
                if (verified.State != NightshiftModeState.Night)
                {
                    throw new PowerOperationException(PowerFailureKind.Unknown, $"夜間モードの検証に失敗しました。{verified.Message}");
                }

                return new OperationResult(true, verified, "夜間モードに切り替えました。夜間は画面を消灯したままにします（Ctrl+Alt+N で一時的に表示）。");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return RollbackEnable(state, ex);
            }
        }
        finally
        {
            ReleaseProcessMutex(processMutex);
            Monitor.Exit(_gate);
        }
    }

    public OperationResult DisableNight()
    {
        if (!Monitor.TryEnter(_gate))
        {
            return new OperationResult(false, SwitchingStatus(), "前の操作が完了するまでお待ちください。", NightshiftErrorKind.Busy);
        }

        var processMutex = TryAcquireProcessMutex();
        if (processMutex is null)
        {
            Monitor.Exit(_gate);
            return new OperationResult(false, SwitchingStatus(), "前の操作が完了するまでお待ちください。", NightshiftErrorKind.Busy);
        }

        try
        {
            SessionState? state;
            try
            {
                state = _store.Load();
            }
            catch (SessionCorruptException ex)
            {
                var failStatus = SafeStatus(NightshiftModeState.RecoveryRequired);
                return new OperationResult(false, failStatus, $"状態ファイルを読み取れません。電源プランは自動で変更しません。{ex.Message}", NightshiftErrorKind.CorruptState);
            }

            if (state is null)
            {
                var normal = SafeStatus(NightshiftModeState.Normal);
                return new OperationResult(true, normal, "通常モードです。");
            }

            if (state.Phase != SessionPhase.NightActive)
            {
                var status = SafeStatus(NightshiftModeState.RecoveryRequired);
                return new OperationResult(false, status, "前回の処理が完了していません。「復旧」を実行してから操作してください。", NightshiftErrorKind.Unknown);
            }

            Guid activeId;
            IReadOnlyList<PowerPlanInfo> plans;
            try
            {
                activeId = _power.GetActivePlanId();
                plans = _power.ListPlans();
            }
            catch (PowerOperationException ex)
            {
                return new OperationResult(false, SafeStatus(NightshiftModeState.RecoveryRequired), $"電源プランを確認できませんでした。{ex.Message}", ErrorKindFor(ex));
            }

            if (activeId != state.NightPlanId && activeId != state.OriginalPlanId)
            {
                var status = SafeStatus(NightshiftModeState.RecoveryRequired);
                return new OperationResult(
                    false,
                    status,
                    "別の電源プランが有効になっているため、勝手に切り替えません。夜間プランの整理だけを行う場合は「復旧」を使用し、残った夜間プランを確認してください。",
                    NightshiftErrorKind.ExternalPlanChange);
            }

            try
            {
                if (activeId == state.NightPlanId)
                {
                    if (!plans.Any(p => p.Id == state.OriginalPlanId))
                    {
                        var status = SafeStatus(NightshiftModeState.RecoveryRequired);
                        return new OperationResult(false, status, "元の電源プランが見つかりません。夜間プランは削除せず記録を保持しました。", NightshiftErrorKind.OriginalPlanMissing);
                    }

                    _power.SetActive(state.OriginalPlanId);
                    if (_power.GetActivePlanId() != state.OriginalPlanId)
                    {
                        throw new PowerOperationException(PowerFailureKind.Unknown, "元の電源プランが有効になったことを確認できませんでした。");
                    }
                }

                if (plans.Any(p => p.Id == state.NightPlanId))
                {
                    _power.Delete(state.NightPlanId);
                    if (_power.ListPlans().Any(p => p.Id == state.NightPlanId))
                    {
                        throw new PowerOperationException(PowerFailureKind.Unknown, "夜間プランが削除されたことを確認できませんでした。");
                    }
                }

                _store.Delete();
                var normal = BuildStatus();
                return new OperationResult(true, normal, "通常モードに戻しました。元の電源プランと設定を再有効化しています。");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return new OperationResult(false, SafeStatusEvenIfBusy(), $"通常モードへの復帰に失敗しました。記録を残しているので再実行または「復旧」で回復できます。{ex.Message}", ErrorKindFor(ex));
            }
        }
        finally
        {
            ReleaseProcessMutex(processMutex);
            Monitor.Exit(_gate);
        }
    }

    /// <summary>
    /// Explicit recovery. Restores the original plan only when Nightshift's own night plan is active and the original exists.
    /// An externally activated plan is left active; only the owned night plan and state record are cleaned up.
    /// </summary>
    public OperationResult Recover()
    {
        if (!Monitor.TryEnter(_gate))
        {
            return new OperationResult(false, SwitchingStatus(), "前の操作が完了するまでお待ちください。", NightshiftErrorKind.Busy);
        }

        var processMutex = TryAcquireProcessMutex();
        if (processMutex is null)
        {
            Monitor.Exit(_gate);
            return new OperationResult(false, SwitchingStatus(), "前の操作が完了するまでお待ちください。", NightshiftErrorKind.Busy);
        }

        try
        {
            SessionState? state;
            try
            {
                state = _store.Load();
            }
            catch (SessionCorruptException ex)
            {
                var failStatus = SafeStatus(NightshiftModeState.RecoveryRequired);
                return new OperationResult(
                    false,
                    failStatus,
                    $"状態ファイルが破損しているため、復旧対象の電源プランを特定できません。自動では電源プランを操作しません。{ex.Message}",
                    NightshiftErrorKind.CorruptState);
            }

            if (state is null)
            {
                var current = BuildStatus();
                return new OperationResult(current.State != NightshiftModeState.RecoveryRequired, current, current.State == NightshiftModeState.RecoveryRequired ? current.Message : "復旧対象はありません。");
            }

            Guid activeId;
            IReadOnlyList<PowerPlanInfo> plans;
            try
            {
                activeId = _power.GetActivePlanId();
                plans = _power.ListPlans();
            }
            catch (PowerOperationException ex)
            {
                return new OperationResult(false, SafeStatus(NightshiftModeState.RecoveryRequired), $"電源プランを確認できませんでした。{ex.Message}", ErrorKindFor(ex));
            }

            var nightExists = plans.Any(p => p.Id == state.NightPlanId);
            var originalExists = plans.Any(p => p.Id == state.OriginalPlanId);

            try
            {
                state.Phase = SessionPhase.Restoring;
                _store.Save(state);

                if (nightExists && activeId == state.NightPlanId)
                {
                    if (!originalExists)
                    {
                        var failStatus = SafeStatus(NightshiftModeState.RecoveryRequired);
                        return new OperationResult(false, failStatus, "元の電源プランが見つからないため、有効中の夜間プランは削除しません。通常の電源設定から別の電源プランを有効にしてください。", NightshiftErrorKind.OriginalPlanMissing);
                    }

                    _power.SetActive(state.OriginalPlanId);
                    if (_power.GetActivePlanId() != state.OriginalPlanId)
                    {
                        throw new PowerOperationException(PowerFailureKind.Unknown, "元の電源プランが有効になったことを確認できませんでした。");
                    }

                    activeId = state.OriginalPlanId;
                }

                if (nightExists)
                {
                    _power.Delete(state.NightPlanId);
                    if (_power.ListPlans().Any(p => p.Id == state.NightPlanId))
                    {
                        throw new PowerOperationException(PowerFailureKind.Unknown, "夜間プランが削除されたことを確認できませんでした。");
                    }
                }

                _store.Delete();
                var restored = BuildStatus();
                var message = activeId == state.OriginalPlanId
                    ? "復旧しました。元の電源プランを有効にしています。"
                    : "復旧しました。外部で有効になっている電源プランは変更せず、Nightshiftが作成した夜間プランと記録だけを整理しました。";
                return new OperationResult(restored.State != NightshiftModeState.RecoveryRequired, restored, message);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                state.LastError = ex.Message;
                TrySave(state);
                return new OperationResult(false, SafeStatusEvenIfBusy(), $"復旧に失敗しました。記録を残しているので原因を解消して再実行できます。{ex.Message}", ErrorKindFor(ex));
            }
        }
        finally
        {
            ReleaseProcessMutex(processMutex);
            Monitor.Exit(_gate);
        }
    }

    private OperationResult RollbackEnable(SessionState state, Exception cause)
    {
        var message = cause.Message;
        Guid activeId;
        IReadOnlyList<PowerPlanInfo> plans;
        try
        {
            activeId = _power.GetActivePlanId();
            plans = _power.ListPlans();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            state.Phase = SessionPhase.Restoring;
            state.LastError = $"{message} / ロールバック確認失敗: {ex.Message}";
            TrySave(state);
            return new OperationResult(false, SafeStatusEvenIfBusy(), $"夜間モードへの切り替えに失敗し、ロールバックも確認できませんでした。記録を保持しています。「復旧」で再試行してください。{message}", ErrorKindFor(ex));
        }

        if (activeId != state.OriginalPlanId && activeId != state.NightPlanId)
        {
            state.Phase = SessionPhase.Restoring;
            state.LastError = message;
            TrySave(state);
            return new OperationResult(
                false,
                SafeStatusEvenIfBusy(),
                $"切り替え中に別の電源プランへ変更されたため、ロールバックで電源プランを切り替えませんでした。記録を保持しています。「復旧」で整理してください。{message}",
                NightshiftErrorKind.ExternalPlanChange);
        }

        try
        {
            if (activeId == state.NightPlanId)
            {
                _power.SetActive(state.OriginalPlanId);
                if (_power.GetActivePlanId() != state.OriginalPlanId)
                {
                    throw new PowerOperationException(PowerFailureKind.Unknown, "元の電源プランが有効になったことを確認できませんでした。");
                }
            }

            if (plans.Any(p => p.Id == state.NightPlanId))
            {
                _power.Delete(state.NightPlanId);
                if (_power.ListPlans().Any(p => p.Id == state.NightPlanId))
                {
                    throw new PowerOperationException(PowerFailureKind.Unknown, "夜間プランが削除されたことを確認できませんでした。");
                }
            }

            _store.Delete();
            return new OperationResult(false, SafeStatusEvenIfBusy(), $"夜間モードへの切り替えに失敗したため、変更を元に戻しました。{message}", ErrorKindFor(cause));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            state.Phase = SessionPhase.Restoring;
            state.LastError = $"{message} / ロールバック失敗: {ex.Message}";
            TrySave(state);
            return new OperationResult(false, SafeStatusEvenIfBusy(), $"夜間モードへの切り替えに失敗し、元に戻す処理も失敗しました。記録を保持しています。「復旧」で再試行してください。{message} / {ex.Message}", ErrorKindFor(ex));
        }
    }

    private void VerifyConfiguredNightPlan(SessionState state)
    {
        var videoAc = _power.ReadAcValue(state.NightPlanId, PowerSettings.VideoIdle);
        var sleepAc = _power.ReadAcValue(state.NightPlanId, PowerSettings.StandbyIdle);
        if (videoAc != NightDisplayTimeoutSeconds || sleepAc != NightSleepTimeoutSeconds)
        {
            throw new PowerOperationException(
                PowerFailureKind.Unknown,
                $"夜間プランのAC設定を検証できませんでした (画面消灯={videoAc}秒, スリープ={sleepAc}秒)。");
        }

        var videoDc = _power.ReadDcValue(state.NightPlanId, PowerSettings.VideoIdle);
        var sleepDc = _power.ReadDcValue(state.NightPlanId, PowerSettings.StandbyIdle);
        var originalVideoDc = _power.ReadDcValue(state.OriginalPlanId, PowerSettings.VideoIdle);
        var originalSleepDc = _power.ReadDcValue(state.OriginalPlanId, PowerSettings.StandbyIdle);
        if (videoDc != originalVideoDc || sleepDc != originalSleepDc)
        {
            throw new PowerOperationException(PowerFailureKind.Unknown, "夜間プランのDC設定が元のプランと一致しないため切り替えを中止しました。");
        }
    }

    private NightshiftStatus BuildStatus()
    {
        var onAc = SafeOnAcPower();
        Guid activeId;
        IReadOnlyList<PowerPlanInfo> plans;
        try
        {
            activeId = _power.GetActivePlanId();
            plans = _power.ListPlans();
        }
        catch (PowerOperationException ex)
        {
            return new NightshiftStatus(
                NightshiftModeState.RecoveryRequired,
                null, null,
                null, null,
                null, null,
                null,
                onAc,
                $"電源プランを確認できません: {ex.Message}");
        }

        var activeName = plans.FirstOrDefault(p => p.Id == activeId)?.Name;

        SessionState? state;
        try
        {
            state = _store.Load();
        }
        catch (SessionCorruptException ex)
        {
            return new NightshiftStatus(
                NightshiftModeState.RecoveryRequired,
                activeId, activeName,
                null, null,
                null, null,
                null,
                onAc,
                $"状態ファイルが破損しています。自動では電源プランを操作しません。{ex.Message}");
        }

        if (state is null)
        {
            return new NightshiftStatus(
                NightshiftModeState.Normal,
                activeId, activeName,
                null, null,
                null, null,
                null,
                onAc,
                "通常モードです。");
        }

        var nightExists = plans.Any(p => p.Id == state.NightPlanId);
        var originalExists = plans.Any(p => p.Id == state.OriginalPlanId);

        NightshiftStatus Recovery(string message)
        {
            return new NightshiftStatus(
                NightshiftModeState.RecoveryRequired,
                activeId, activeName,
                state.OriginalPlanId, originalExists ? plans.FirstOrDefault(p => p.Id == state.OriginalPlanId)?.Name ?? state.OriginalPlanName : state.OriginalPlanName,
                state.NightPlanId, state.NightPlanName,
                state.Phase,
                onAc,
                message);
        }

        if (state.Phase != SessionPhase.NightActive)
        {
            return Recovery("前回の切り替え・復旧処理が完了していません。「復旧」を実行して状態を確認してください。");
        }

        if (!nightExists)
        {
            return Recovery("記録している夜間プランが見つかりません。「復旧」で記録を整理してください。");
        }

        if (activeId != state.NightPlanId)
        {
            if (activeId == state.OriginalPlanId)
            {
                return Recovery("保存状態では夜間モードですが、現在は元の電源プランが有効です。残っている夜間プランを整理するため「復旧」を実行してください。");
            }

            return Recovery("保存状態では夜間モードですが、別の電源プランが有効になっています。勝手に切り替えません。夜間プランを整理する場合は「復旧」を確認してください。");
        }

        try
        {
            var videoAc = _power.ReadAcValue(state.NightPlanId, PowerSettings.VideoIdle);
            var sleepAc = _power.ReadAcValue(state.NightPlanId, PowerSettings.StandbyIdle);
            if (videoAc != NightDisplayTimeoutSeconds || sleepAc != NightSleepTimeoutSeconds)
            {
                return Recovery("夜間プランのAC設定が外部で変更されています。「復旧」で通常モードに戻すか、設定を確認してください。");
            }
        }
        catch (PowerOperationException ex)
        {
            return Recovery($"夜間プランの設定を確認できません: {ex.Message}");
        }

        return new NightshiftStatus(
            NightshiftModeState.Night,
            activeId, activeName,
            state.OriginalPlanId, plans.FirstOrDefault(p => p.Id == state.OriginalPlanId)?.Name ?? state.OriginalPlanName,
            state.NightPlanId, state.NightPlanName,
            state.Phase,
            onAc,
            "夜間モードです。夜間は画面を消灯したままにします（Ctrl+Alt+N で一時的に表示）。");
    }

    private NightshiftStatus SafeStatus(NightshiftModeState fallbackState)
    {
        try
        {
            return BuildStatus();
        }
        catch
        {
            return new NightshiftStatus(fallbackState, null, null, null, null, null, null, null, SafeOnAcPower(), "状態を確認できません。");
        }
    }

    private NightshiftStatus SafeStatusEvenIfBusy()
    {
        try
        {
            return BuildStatus();
        }
        catch (Exception ex)
        {
            return new NightshiftStatus(NightshiftModeState.RecoveryRequired, null, null, null, null, null, null, null, null, $"状態を確認できません: {ex.Message}");
        }
    }

    private NightshiftStatus SwitchingStatus()
    {
        return new NightshiftStatus(
            NightshiftModeState.Switching,
            null, null, null, null, null, null, null, SafeOnAcPower(),
            "電源設定を切り替えています…");
    }

    private bool? SafeOnAcPower()
    {
        try
        {
            return _powerSource.IsOnAcPower();
        }
        catch
        {
            return null;
        }
    }

    private static Mutex? TryAcquireProcessMutex()
    {
        var mutex = new Mutex(false, ProcessLockName);
        var acquired = false;
        try
        {
            acquired = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // The previous owner crashed while holding the lock; the mutex is now held by this thread.
            acquired = true;
        }

        if (acquired)
        {
            return mutex;
        }

        mutex.Dispose();
        return null;
    }

    private static void ReleaseProcessMutex(Mutex? mutex)
    {
        if (mutex is null)
        {
            return;
        }

        try
        {
            mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // The current thread no longer owns the mutex; disposal is still safe.
        }
        finally
        {
            mutex.Dispose();
        }
    }

    private void TrySave(SessionState state)
    {
        try
        {
            _store.Save(state);
        }
        catch
        {
            // The previous state file remains in place if saving the updated phase fails.
        }
    }

    private static NightshiftErrorKind ErrorKindFor(PowerOperationException ex) => ex.Kind switch
    {
        PowerFailureKind.AccessDenied => NightshiftErrorKind.AccessDenied,
        PowerFailureKind.PlanNotFound => NightshiftErrorKind.PlanNotFound,
        PowerFailureKind.Unsupported => NightshiftErrorKind.Unsupported,
        _ => NightshiftErrorKind.Unknown
    };

    private static NightshiftErrorKind ErrorKindFor(Exception ex) => ex switch
    {
        PowerOperationException power => ErrorKindFor(power),
        SessionCorruptException => NightshiftErrorKind.CorruptState,
        _ => NightshiftErrorKind.Unknown
    };

    private static NightshiftErrorKind ErrorKindFor(NightshiftStatus status)
    {
        if (status.Message.Contains("破損", StringComparison.Ordinal) || status.Message.Contains("読み取れません", StringComparison.Ordinal))
        {
            return NightshiftErrorKind.CorruptState;
        }

        if (status.Message.Contains("元の電源プランが見つかりません", StringComparison.Ordinal))
        {
            return NightshiftErrorKind.OriginalPlanMissing;
        }

        if (status.Message.Contains("別の電源プラン", StringComparison.Ordinal))
        {
            return NightshiftErrorKind.ExternalPlanChange;
        }

        return NightshiftErrorKind.Unknown;
    }
}

