using System;
using System.Collections.Generic;
using System.Globalization;
using AI.Teleop.Core;
using Scripts;
using Scripts.ServeMode;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// 기존 게임플레이 API가 확정한 상호작용 결과를 관찰하여 Serve/Collect 작업 상태만 추적한다.
    /// 서빙·픽업·반납 규칙은 재구현하지 않으며, TeleopInteractionResult와 ServeMode 이벤트를
    /// 종료·oracle 메타데이터로 변환하는 유한 상태 관찰자 역할만 수행한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleopTaskTracker : MonoBehaviour
    {
        public const string INSTRUCTION_LANGUAGE = TeleopDatasetSchema.INSTRUCTION_LANGUAGE;

        private const string SERVE_STAGE_ACQUIRE_TRAY = "acquire_serving_tray";
        private const string SERVE_STAGE_APPROACH_CUSTOMER = "approach_target_customer";
        private const string SERVE_STAGE_AWAIT_CONFIRMATION = "await_gameplay_confirmation";
        private const string COLLECT_STAGE_FIND_TRAY = "find_empty_tray";
        private const string COLLECT_STAGE_RETURN_TRAY = "return_resolved_tray";
        private const string TERMINAL_STAGE = "terminal";

        [SerializeField] private ServeModeTeleopConfig _config;
        [SerializeField] private ServeModeSeatGuard _seatGuard;
        [SerializeField] private ServeModeWrongServeHandler _wrongServeHandler;
        [SerializeField] private UnityEngine.Camera _observationCamera;

        private readonly List<ServingTray> _candidateBuffer = new List<ServingTray>();

        // 후보 목록 갱신 **직전**의 내용. 트레이를 집는 순간 그 트레이는 "테이블 위 수거 가능 후보"에서
        // 즉시 빠지는데, 같은 틱에서 Tick()이 목록을 먼저 갱신한 뒤 상호작용을 관찰하므로
        // 집은 트레이가 이미 목록에 없어 lock 조건이 영구히 성립하지 않았다(2026-07-28 발견, 수거 118편 전량 실패).
        // 주석이 말하는 "직전 10Hz oracle의 후보"를 실제로 담는 것이 이 버퍼의 역할이다.
        private readonly List<ServingTray> _previousCandidateBuffer = new List<ServingTray>();
        private readonly List<TeleopTrayCandidateRecord> _candidateOracle =
            new List<TeleopTrayCandidateRecord>();

        private TeleopTaskType _taskType = TeleopTaskType.Unknown;
        private TeleopTerminationReason _terminationReason = TeleopTerminationReason.None;
        private TeleopInteractionResult _lastInteraction;
        private ServingTray _resolvedTargetTray;
        private string _resolvedTargetTrayId = string.Empty;
        private string _resolvedTargetSeatId = string.Empty;
        private string _normalizedInstruction = string.Empty;
        private string _currentStage = string.Empty;
        private string _terminalDetail = string.Empty;
        private int _targetOrderNumber = -1;
        private double _startedAtSeconds;
        private double _lastTickSeconds;
        private double _timeoutSeconds;
        private bool _active;
        private bool _targetLocked;
        private bool _targetSwitch;
        private bool _wrongServeSubscribed;

        /// <summary>레코더가 terminal observation 저장·flush·복원을 시작해야 할 때 한 번 발생한다.</summary>
        public event Action<TeleopTerminationReason, string> TerminalRequested;

        /// <summary>현재 에피소드가 작업 판정을 수신하는 중인지 나타낸다.</summary>
        public bool IsActive => _active;

        /// <summary>현재 작업 종류다.</summary>
        public TeleopTaskType TaskType => _taskType;

        /// <summary>서빙 작업의 목표 주문 번호이며 수거 작업에서는 -1이다.</summary>
        public int TargetOrderNumber => _targetOrderNumber;

        /// <summary>모델 입력과 manifest에 공통으로 저장할 영어 정규형 instruction이다.</summary>
        public string NormalizedInstruction => _normalizedInstruction;

        /// <summary>현재 관찰형 작업 단계다.</summary>
        public string CurrentStage => _currentStage;

        /// <summary>첫 성공 빈 트레이 픽업으로 수거 목표가 확정되었는지 나타낸다.</summary>
        public bool TargetLocked => _targetLocked;

        /// <summary>첫 픽업으로 확정된 실제 트레이다. JSON에는 직접 직렬화하지 않는다.</summary>
        public ServingTray ResolvedTargetTray => _resolvedTargetTray;

        /// <summary>manifest와 step에 저장할 안정적인 확정 트레이 ID다.</summary>
        public string ResolvedTargetTrayId => _resolvedTargetTrayId;

        /// <summary>확정 트레이가 처음 놓였던 좌석의 안정 이름이다.</summary>
        public string ResolvedTargetSeatId => _resolvedTargetSeatId;

        /// <summary>목표 확정 뒤 다른 트레이를 선택한 사실을 나타낸다.</summary>
        public bool TargetSwitch => _targetSwitch;

        /// <summary>마지막으로 기존 게임플레이 executor가 반환한 구조화 결과다.</summary>
        public TeleopInteractionResult LastInteraction => _lastInteraction;

        /// <summary>현재 또는 마지막 에피소드의 종료 원인이다.</summary>
        public TeleopTerminationReason TerminationReason => _terminationReason;

        /// <summary>종료 판정의 디버깅 근거다.</summary>
        public string TerminalDetail => _terminalDetail;

        /// <summary>현재 작업에 적용된 직렬화 타임아웃(초)이다.</summary>
        public double TimeoutSeconds => _timeoutSeconds;

        /// <summary>현재 online oracle 후보의 읽기 전용 뷰다. 모델 관측에는 포함하면 안 된다.</summary>
        public IReadOnlyList<TeleopTrayCandidateRecord> CandidateOracle => _candidateOracle;

        private void Awake()
        {
            SubscribeWrongServeHandler();
        }

        private void OnDestroy()
        {
            UnsubscribeWrongServeHandler();
        }

        /// <summary>Bootstrap 또는 테스트에서 관찰 대상과 설정을 명시적으로 연결한다.</summary>
        public void Configure(
            ServeModeTeleopConfig config,
            ServeModeSeatGuard seatGuard,
            ServeModeWrongServeHandler wrongServeHandler,
            UnityEngine.Camera observationCamera)
        {
            UnsubscribeWrongServeHandler();
            _config = config;
            _seatGuard = seatGuard;
            _wrongServeHandler = wrongServeHandler;
            _observationCamera = observationCamera;
            SubscribeWrongServeHandler();
        }

        /// <summary>지정 주문 번호의 서빙 작업을 monotonic 시각에서 시작한다.</summary>
        public bool BeginServe(int targetOrderNumber, double monotonicTimeSeconds)
        {
            if (!TryPrepareBegin(monotonicTimeSeconds, out string error))
            {
                RequestTerminal(TeleopTerminationReason.RecorderError, error);
                return false;
            }

            if (targetOrderNumber <= 0)
            {
                RequestTerminal(
                    TeleopTerminationReason.InvalidTarget,
                    "서빙 작업에는 1 이상의 목표 주문 번호가 필요합니다.");
                return false;
            }

            _taskType = TeleopTaskType.Serve;
            _targetOrderNumber = targetOrderNumber;
            _normalizedInstruction = "serve customer " +
                targetOrderNumber.ToString(CultureInfo.InvariantCulture);
            _currentStage = SERVE_STAGE_ACQUIRE_TRAY;
            _timeoutSeconds = _config.GetTimeoutSeconds(_taskType);
            Activate(monotonicTimeSeconds);
            return true;
        }

        /// <summary>숨은 특정 목표를 주입하지 않고 빈 트레이 수거·반납 작업을 시작한다.</summary>
        public bool BeginCollect(double monotonicTimeSeconds)
        {
            if (!TryPrepareBegin(monotonicTimeSeconds, out string error))
            {
                RequestTerminal(TeleopTerminationReason.RecorderError, error);
                return false;
            }

            if (_seatGuard == null)
            {
                RequestTerminal(
                    TeleopTerminationReason.InvalidTarget,
                    "빈 트레이 후보의 원래 좌석을 제공할 ServeModeSeatGuard가 없습니다.");
                return false;
            }

            _taskType = TeleopTaskType.CollectAndReturnTray;
            _targetOrderNumber = -1;
            _normalizedInstruction = TeleopDatasetSchema.INSTRUCTION_COLLECT_AND_RETURN_TRAY;
            _currentStage = COLLECT_STAGE_FIND_TRAY;
            _timeoutSeconds = _config.GetTimeoutSeconds(_taskType);
            Activate(monotonicTimeSeconds);
            RefreshCandidateOracle();
            return true;
        }

        /// <summary>
        /// 통합 상호작용 executor가 실제 발화한 결과와 손 상태 전후를 관찰한다.
        /// 성공/실패 규칙은 result가 이미 확정하며 Tracker는 상태·종료 전이만 수행한다.
        /// </summary>
        public void ObserveInteraction(
            TeleopInteractionResult result,
            PickupableItem heldBefore,
            PickupableItem heldAfter)
        {
            if (!_active)
            {
                return;
            }

            _lastInteraction = result;
            if (!result.fired)
            {
                return;
            }

            if (result.requestsTermination)
            {
                RequestTerminal(
                    TeleopTerminationReason.WrongServe,
                    string.IsNullOrWhiteSpace(result.serveResult)
                        ? "게임플레이 executor가 실제 오서빙 종료를 요청했습니다."
                        : result.serveResult);
                return;
            }

            if (_taskType == TeleopTaskType.Serve)
            {
                ObserveServeInteraction(result, heldBefore, heldAfter);
                return;
            }

            if (_taskType == TeleopTaskType.CollectAndReturnTray)
            {
                ObserveCollectInteraction(result, heldBefore, heldAfter);
            }
        }

        /// <summary>
        /// 10Hz 제어 시계가 전달한 monotonic 시각으로 oracle과 timeout을 갱신한다.
        /// Time.time을 직접 읽지 않아 pause 및 렌더 FPS와 독립적이다.
        /// </summary>
        public void Tick(double monotonicTimeSeconds)
        {
            if (!_active)
            {
                return;
            }

            if (!IsFinite(monotonicTimeSeconds) || monotonicTimeSeconds < _lastTickSeconds)
            {
                RequestTerminal(
                    TeleopTerminationReason.UnexpectedGameplayFailure,
                    "monotonic 시각이 유효하지 않거나 이전 틱보다 감소했습니다.");
                return;
            }

            _lastTickSeconds = monotonicTimeSeconds;
            if (_taskType == TeleopTaskType.CollectAndReturnTray)
            {
                RefreshCandidateOracle();
            }

            if (monotonicTimeSeconds - _startedAtSeconds >= _timeoutSeconds)
            {
                RequestTerminal(
                    TeleopTerminationReason.Timeout,
                    $"{TeleopDatasetSchema.ToWireValue(_taskType)} 작업이 {_timeoutSeconds:F1}초 제한을 초과했습니다.");
            }
        }

        /// <summary>
        /// recorder가 terminal observation 저장과 flush를 마친 뒤 호출한다.
        /// 여러 번 호출해도 안전하며 다음 Begin에서 상태가 새로 초기화된다.
        /// </summary>
        public void End()
        {
            _active = false;
        }

        /// <summary>현재 oracle을 recorder가 안전하게 보관할 수 있도록 깊은 복사 배열로 반환한다.</summary>
        public TeleopTrayCandidateRecord[] CreateCandidateOracleSnapshot()
        {
            var snapshot = new TeleopTrayCandidateRecord[_candidateOracle.Count];
            for (int index = 0; index < _candidateOracle.Count; index++)
            {
                TeleopTrayCandidateRecord source = _candidateOracle[index];
                snapshot[index] = new TeleopTrayCandidateRecord
                {
                    stableTrayId = source.stableTrayId,
                    visible = source.visible,
                    screenDirection = source.screenDirection,
                    isEmpty = source.isEmpty,
                    canCollect = source.canCollect,
                };
            }
            return snapshot;
        }

        private bool TryPrepareBegin(double monotonicTimeSeconds, out string error)
        {
            ResetEpisodeState();
            SubscribeWrongServeHandler();

            if (_config == null)
            {
                error = "ServeModeTeleopConfig 참조가 없습니다.";
                return false;
            }

            if (!_config.Validate(out error))
            {
                return false;
            }

            if (!IsFinite(monotonicTimeSeconds))
            {
                error = "에피소드 시작 monotonic 시각이 유효하지 않습니다.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private void Activate(double monotonicTimeSeconds)
        {
            _startedAtSeconds = monotonicTimeSeconds;
            _lastTickSeconds = monotonicTimeSeconds;
            _active = true;
        }

        private void ObserveServeInteraction(
            TeleopInteractionResult result,
            PickupableItem heldBefore,
            PickupableItem heldAfter)
        {
            if (result.kind == TeleopInteractionKind.Pickup && result.success)
            {
                ServingTray pickedTray = GetServingTray(heldAfter);
                TrayOrderTag tag = pickedTray != null ? pickedTray.GetComponent<TrayOrderTag>() : null;
                _currentStage = tag != null && tag.Number == _targetOrderNumber
                    ? SERVE_STAGE_APPROACH_CUSTOMER
                    : SERVE_STAGE_ACQUIRE_TRAY;
                return;
            }

            if (result.kind != TeleopInteractionKind.Serve || !result.success)
            {
                return; // 범위 밖·대상 없음 등 복구 가능한 실패는 이벤트만 남기고 계속한다.
            }

            ServingTray servedTray = GetServingTray(heldBefore);
            TrayOrderTag servedTag = servedTray != null ? servedTray.GetComponent<TrayOrderTag>() : null;
            if (servedTag != null && servedTag.Number == _targetOrderNumber)
            {
                RequestTerminal(
                    TeleopTerminationReason.Success,
                    $"주문 #{_targetOrderNumber}의 기존 Serve 판정이 성공했습니다.");
                return;
            }

            // 번호 불일치 성공은 WrongServeHandler의 실제 확정 이벤트를 기다린다.
            _currentStage = SERVE_STAGE_AWAIT_CONFIRMATION;
        }

        private void ObserveCollectInteraction(
            TeleopInteractionResult result,
            PickupableItem heldBefore,
            PickupableItem heldAfter)
        {
            if (!result.success)
            {
                return; // 빈 공간 F, 범위 밖, 쿨다운 등은 복구 가능한 실패다.
            }

            if (result.kind == TeleopInteractionKind.Pickup)
            {
                ServingTray pickedTray = GetServingTray(heldAfter);
                if (pickedTray == null)
                {
                    return;
                }

                if (!_targetLocked)
                {
                    // 과거에 한 번 배달됐던 스택 트레이를 목표로 오인하지 않도록,
                    // 실제 수거 가능 후보였던 트레이만 lock한다.
                    // 현재 목록과 **직전 목록** 둘 다 보는 이유: 집어 든 순간 그 트레이는 현재 목록에서
                    // 빠지므로 현재 목록만 보면 조건이 절대 성립하지 않는다(_previousCandidateBuffer 주석 참조).
                    // 배달 이력만 있는 스택 트레이는 두 목록 어디에도 없으므로 방어는 유지된다.
                    if ((_candidateBuffer.Contains(pickedTray) ||
                         _previousCandidateBuffer.Contains(pickedTray)) &&
                        _seatGuard.TryGetOriginalSeatStableName(pickedTray, out string seatId))
                    {
                        LockCollectTarget(pickedTray, seatId);
                    }
                    return;
                }

                if (pickedTray != _resolvedTargetTray)
                {
                    _targetSwitch = true;
                    RequestTerminal(
                        TeleopTerminationReason.TargetSwitch,
                        $"확정 트레이 '{_resolvedTargetTrayId}' 대신 '{pickedTray.name}'을 집었습니다.");
                }
                return;
            }

            if (result.kind != TeleopInteractionKind.ReturnTray)
            {
                return;
            }

            ServingTray returnedTray = GetServingTray(heldBefore);
            if (!_targetLocked || returnedTray == null)
            {
                RequestTerminal(
                    TeleopTerminationReason.InvalidTarget,
                    "목표가 확정되지 않은 상태에서 트레이 반납이 성공했습니다.");
                return;
            }

            if (returnedTray != _resolvedTargetTray)
            {
                _targetSwitch = true;
                RequestTerminal(
                    TeleopTerminationReason.TargetSwitch,
                    $"확정 트레이 '{_resolvedTargetTrayId}'와 다른 트레이를 반납했습니다.");
                return;
            }

            if (heldAfter == null)
            {
                RequestTerminal(
                    TeleopTerminationReason.Success,
                    $"확정 빈 트레이 '{_resolvedTargetTrayId}'가 기존 TrayStation 규칙으로 반납되었습니다.");
            }
        }

        private void LockCollectTarget(ServingTray tray, string seatId)
        {
            _resolvedTargetTray = tray;
            _resolvedTargetSeatId = seatId;
            _resolvedTargetTrayId = BuildStableTrayId(tray, seatId);
            _targetLocked = true;
            _currentStage = COLLECT_STAGE_RETURN_TRAY;
            RefreshCandidateOracle();
        }

        private void RefreshCandidateOracle()
        {
            _candidateOracle.Clear();
            if (_seatGuard == null)
            {
                return;
            }

            // 갱신 전 내용을 직전 목록으로 넘긴다 — 집는 순간 후보에서 빠지는 트레이를 lock 판정에서 놓치지 않기 위함.
            _previousCandidateBuffer.Clear();
            _previousCandidateBuffer.AddRange(_candidateBuffer);

            _candidateBuffer.Clear();
            _seatGuard.FillCollectibleEmptyTrays(_candidateBuffer);
            for (int index = 0; index < _candidateBuffer.Count; index++)
            {
                ServingTray tray = _candidateBuffer[index];
                if (tray == null || (_targetLocked && tray != _resolvedTargetTray))
                {
                    continue;
                }

                _seatGuard.TryGetOriginalSeatStableName(tray, out string seatId);
                EvaluateScreenDirection(tray.transform.position, out bool visible, out string direction);
                _candidateOracle.Add(new TeleopTrayCandidateRecord
                {
                    stableTrayId = BuildStableTrayId(tray, seatId),
                    visible = visible,
                    screenDirection = direction,
                    isEmpty = true,
                    canCollect = true,
                });
            }
        }

        private void EvaluateScreenDirection(
            Vector3 worldPosition,
            out bool visible,
            out string direction)
        {
            if (_observationCamera == null)
            {
                visible = false;
                direction = "not_visible";
                return;
            }

            Vector3 viewport = _observationCamera.WorldToViewportPoint(worldPosition);
            visible = viewport.z > 0f &&
                viewport.x >= 0f && viewport.x <= 1f &&
                viewport.y >= 0f && viewport.y <= 1f;
            if (!visible)
            {
                direction = "not_visible";
            }
            else if (viewport.x < 0.4f)
            {
                direction = "left";
            }
            else if (viewport.x > 0.6f)
            {
                direction = "right";
            }
            else
            {
                direction = "center";
            }
        }

        private void HandleWrongServeConfirmed(ServeModeWrongServeEvidence evidence)
        {
            if (!_active || _taskType != TeleopTaskType.Serve)
            {
                return;
            }

            RequestTerminal(
                TeleopTerminationReason.WrongServe,
                $"{evidence.Reason}: tray={evidence.TrayOrderNumber}, expected={evidence.ExpectedOrderNumber}, customer={evidence.CustomerName}");
        }

        private void RequestTerminal(TeleopTerminationReason reason, string detail)
        {
            if (_terminationReason != TeleopTerminationReason.None)
            {
                return;
            }

            _terminationReason = reason;
            _terminalDetail = detail ?? string.Empty;
            _currentStage = TERMINAL_STAGE;
            _active = false;
            TerminalRequested?.Invoke(reason, _terminalDetail);
        }

        private void ResetEpisodeState()
        {
            _active = false;
            _taskType = TeleopTaskType.Unknown;
            _terminationReason = TeleopTerminationReason.None;
            _lastInteraction = default;
            _resolvedTargetTray = null;
            _resolvedTargetTrayId = string.Empty;
            _resolvedTargetSeatId = string.Empty;
            _normalizedInstruction = string.Empty;
            _currentStage = string.Empty;
            _terminalDetail = string.Empty;
            _targetOrderNumber = -1;
            _startedAtSeconds = 0d;
            _lastTickSeconds = 0d;
            _timeoutSeconds = 0d;
            _targetLocked = false;
            _targetSwitch = false;
            _candidateBuffer.Clear();
            _previousCandidateBuffer.Clear();
            _candidateOracle.Clear();
        }

        private void SubscribeWrongServeHandler()
        {
            if (_wrongServeSubscribed || _wrongServeHandler == null)
            {
                return;
            }

            _wrongServeHandler.WrongServeConfirmed += HandleWrongServeConfirmed;
            _wrongServeSubscribed = true;
        }

        private void UnsubscribeWrongServeHandler()
        {
            if (!_wrongServeSubscribed || _wrongServeHandler == null)
            {
                _wrongServeSubscribed = false;
                return;
            }

            _wrongServeHandler.WrongServeConfirmed -= HandleWrongServeConfirmed;
            _wrongServeSubscribed = false;
        }

        private static ServingTray GetServingTray(PickupableItem item)
        {
            return item != null ? item.GetComponent<ServingTray>() : null;
        }

        private static string BuildStableTrayId(ServingTray tray, string seatId)
        {
            string stableSeat = string.IsNullOrWhiteSpace(seatId) ? "unknown_seat" : seatId;
            string trayName = tray != null ? tray.name : "missing_tray";
            return stableSeat + "/" + trayName;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
