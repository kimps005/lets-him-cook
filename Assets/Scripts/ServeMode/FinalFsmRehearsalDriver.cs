using Gameplay;
using Scripts.Camera;
using Scripts.VLA;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 최종 서빙 FSM(4단계 픽셀 계약) 리허설용 지시문 공급기 —
    /// 체크포인트 <c>TeamMechu/xvla-FSM-final-1110-30k</c> 전용.
    ///
    /// 계약(vla_server/FSM_task_contract.py의 compose_final_serve_task와 동일 문자열):
    ///   ① look at order monitor TASK_STAGE=LOOK_AT_ORDER_MONITOR
    ///   ② acquire serving tray TASK_STAGE=LOOK_AT_SERVING_TRAY
    ///   ③ acquire serving tray TASK_STAGE=PICKUP_SERVING_TRAY
    ///   ④ serve customer N TASK_STAGE=SEARCH_CUSTOMER   (N은 ①~③ 동안 절대 노출 금지)
    ///
    /// 왜 러너의 _fsmDriver에 꽂지 않는가: 그 필드는 sealed
    /// <see cref="TeleopEvalVlmFsmDriver"/> 구체 타입이라 새 계약 드라이버를 대입할 수 없고,
    /// 기존 코드 무수정 원칙상 러너를 고칠 수도 없다. 대신 러너가 지시문을 롤아웃 시작 시
    /// **한 번만** 설정한다는 성질(_fsmDriver=null·oracle 힌트 off 경로)을 이용해,
    /// 이 컴포넌트가 매 프레임 지시문을 덮어써 소유권을 가져온다.
    /// 실행 순서 -100: 클라이언트(VlaInferenceClient, 기본 0)의 관측 전송 Update보다
    /// 먼저 돌아 이 프레임의 지시문을 확정한다.
    ///
    /// 단계 전이는 수집기(CoreStageAutoCollector)의 판정을 초 단위로 옮긴 oracle이다:
    /// 화면 중앙 박스(±0.07, ±0.09) 안에 목표가 0.3초 연속 + 단계 최소 0.4초.
    /// 주문 번호는 외부 VLM/OCR 대행으로 배선대 매니저에서 읽어 메모리에만 저장하고
    /// SEARCH_CUSTOMER 지시문에서만 주입한다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class FinalFsmRehearsalDriver : MonoBehaviour
    {
        // ── 최종 계약 문자열 (FSM_task_contract.compose_final_serve_task와 문자 단위 동일) ──
        private const string INSTRUCTION_MONITOR =
            "look at order monitor TASK_STAGE=LOOK_AT_ORDER_MONITOR";
        private const string INSTRUCTION_LOOK_TRAY =
            "acquire serving tray TASK_STAGE=LOOK_AT_SERVING_TRAY";
        private const string INSTRUCTION_PICKUP_TRAY =
            "acquire serving tray TASK_STAGE=PICKUP_SERVING_TRAY";
        private const string INSTRUCTION_SEARCH_TEMPLATE =
            "serve customer {0} TASK_STAGE=SEARCH_CUSTOMER";

        // ── 수집기(CoreStageAutoCollector)와 동일한 판정 상수 — 10Hz 틱 수를 초로 환산 ──
        // 평가 완화 (2026-08-14): 수집 게이트(0.07/0.09)보다 넓힌다 — 목적은 픽업 단계 전이로
        // a4 시도를 유도하는 것이고, 실제 픽업 성부는 게임 판정(화면 중앙 광선)이 가린다.
        private const float CENTER_HALF_WIDTH = 0.10f;
        private const float CENTER_HALF_HEIGHT = 0.12f;
        private const float STABLE_CENTER_SECONDS = 0.3f;   // 3틱 @10Hz
        private const float MINIMUM_LOOK_SECONDS = 0.4f;    // 4틱 @10Hz

        /// <summary>수집 시작 자세 — 배선대 기준 오프셋(x,z). 수집기 기본값과 동일.</summary>
        private static readonly Vector2 START_OFFSET_FROM_MAT = new Vector2(0f, -1.1f);

        /// <summary>
        /// 시작 카메라 pitch(양수=위) — 데이터셋 모니터 단계 시작 프레임 실측(+11.8~+14.8°, 평균 13.6°).
        /// 0(수평)으로 시작하면 학습에 존재하지 않는 화면이라 모델이 탐색 행동으로 발산한다
        /// (2026-08-14 1회 진단 실측: yaw가 홀로 돌고 pitch가 80° 클램프까지 폭주).
        /// </summary>
        private const float START_PITCH_UP_DEGREES = 13.6f;

        // ── 단계별 pitch 대역 클램프 (하네스 액추에이터 한계) ──
        // 추론 왕복 ~0.7초 동안 직전 청크가 계속 실행되므로 학습 정지점(모니터 ~37°)을
        // 지나쳐 버리고, 학습에 과회전 복귀 데이터가 없어 스스로 못 돌아온다
        // (2026-08-14 실측: 13.6→54.6°(2초)→80° 고착). 학습 대역 경계에서 카메라를 세워
        // 관측을 분포 안으로 되돌린다 — 8/5 pitch 클램프 실험과 동일 원리.
        // 대역 근거: 모니터 단계 실측 +13~+37(상한 40), 트레이/픽업 단계 실측 약 -30(하한 -40).
        // 40 근거: 45에서는 숫자 상단이 화면 밖으로 잘려 VLM 오독·미판독이 속출했고(스모크 10회 실측:
        // 정독 2/오독 4/실패 4), 40에서는 정독이 실측됐다. 학습 상단(44.6)보다 낮지만 판독이 우선이다.
        private const float MONITOR_PITCH_MAX = 40f;
        private const float MONITOR_PITCH_MIN = 0f;
        // 트레이 단계는 +44.6(전환 직후 스윙 시작)~-33.8 전 구간이 학습에 있다 — 스냅 없이 자연 스윙을 허용.
        private const float TRAY_PITCH_MAX = 45f;
        // -40은 학습 응시각(-31)보다 깊어 트레이를 지나친 채 바닥에 붙었다(1회 진단 실측) — 대역 실측값으로 조임.
        private const float TRAY_PITCH_MIN = -34f;

        /// <summary>
        /// 모니터~픽업 단계의 yaw 대역(시작 yaw 기준 ±도) — 수집은 배선대 정면 고정에 조준
        /// 미세 보정뿐이라 yaw 이탈 화면이 학습에 없다. 리허설 실측(2026-08-14): yaw가 흘러
        /// 모니터 숫자가 잘려 VLM이 1→7 오독(conf 0.95), 하강 후엔 매트가 화면 밖이라 고착.
        /// </summary>
        private const float STAGE_YAW_BAND_DEGREES = 12f;

        private enum Stage
        {
            Inactive = 0,
            LookAtOrderMonitor = 1,
            LookAtServingTray = 2,
            PickupServingTray = 3,
            SearchCustomer = 4,
        }

        private VlaInferenceClient _policy;
        private Transform _policyRig;
        private UnityEngine.Camera _observationCamera;
        private AICameraRig _cameraRig;
        private AI_Movement _movement;
        private ServingMat _mat;
        private ServingCounterManager _counter;
        private Transform _monitorAimTarget;

        // ── 외부 VLM 번호 판독 (실전 구성) ──
        // null이면 oracle 모드(게임 상태에서 번호 읽기). 지정되면 모니터 단계 전이가
        // "VLM이 화면에서 번호 판독 성공"으로 바뀐다 — 실전 데모 트랙과 같은 역할 분담.
        private QwenVlmFsmClient _vlm;
        private float _nextVlmRequestAt;
        private int _rolloutGeneration;

        /// <summary>직전 판독 번호 — 2회 연속 동일 번호 합의제(단발 오독 차단, 스모크 실측 오독 4/10).</summary>
        private int _pendingVlmNumber;

        // ── 성공 로그용 추적 (사용자 요청: 단계 성공을 로그로 명시) ──
        private Order _trackedOrder;
        private bool _serveSuccessLogged;
        private float _episodeStartedAt;

        /// <summary>시작 자세의 yaw — 모니터~픽업 단계 yaw 대역 클램프의 기준.</summary>
        private float _startYawDegrees;

        // ── 시선 안정(settle) 감지 — 트레이 조준 완료를 VLA 행동으로 판정 ──
        // "트레이가 중앙 박스에 왔는가"를 게임 좌표(oracle)로 재던 것을 사용자 지시로 제거.
        // 모델이 조준을 끝내면 시선 명령이 멎는다는 성질만 사용한다: 창 시작 시점의
        // pitch/yaw 대비 이탈이 임계 미만으로 유지된 시간이 창 길이를 넘으면 전이.
        // 창 0.5초 근거: 수집기 픽업 정착 2틱(0.2초)에 배포 지연(RTT 0.7초 폐루프)의 여유.
        private const float SETTLE_WINDOW_SECONDS = 0.5f;
        private const float SETTLE_MAX_DRIFT_DEGREES = 1.5f;
        private float _settleWindowStartedAt;
        private float _settleAnchorPitch;
        private float _settleAnchorYaw;

        private Stage _stage = Stage.Inactive;
        private int _memorizedOrderNumber = -1;
        private float _stageSeconds;
        private float _centeredSeconds;

        // ── 관측 덤프 진단 (2026-08-14 스모크 0/10 원인 격리) ──
        // 학습 프레임 재생은 정상 pitch-up을 내는데 리허설은 배회한다 — 모델이 실제로 본
        // 화면을 저장해 학습 분포와 대조한다. 클라이언트의 캡처 경로(ObservationFrameCapture)를
        // 리플렉션으로 재사용해 몸 마스크·배지 확대까지 동일한 픽셀을 얻는다.
        [SerializeField] private bool _debugDumpFrames = true;
        [SerializeField] private int _debugDumpLimit = 12;
        private int _debugDumpCount;
        private float _nextDumpAt;
        private string _dumpDirectory;

        /// <summary>현재 방출 중인 지시문 — 로그·리포트 대조용.</summary>
        public string CurrentInstruction { get; private set; } = string.Empty;

        /// <summary>
        /// 런처가 조립 직후 호출한다. 씬 단독 참조는 여기서 직접 찾는다.
        /// <paramref name="vlm"/>이 null이면 번호 판독을 oracle(게임 상태)로, 지정되면
        /// 실제 Qwen VLM 화면 판독으로 수행한다.
        /// </summary>
        public bool Configure(
            VlaInferenceClient policy,
            Transform policyRig,
            UnityEngine.Camera observationCamera,
            QwenVlmFsmClient vlm,
            out string error)
        {
            _vlm = vlm;
            _policy = policy;
            _policyRig = policyRig;
            _observationCamera = observationCamera;
            _cameraRig = observationCamera != null
                ? observationCamera.GetComponent<AICameraRig>()
                : null;
            _movement = policyRig != null
                ? policyRig.GetComponentInChildren<AI_Movement>(true)
                : null;
            _mat = FindFirstObjectByType<ServingMat>(FindObjectsInactive.Include);
            _counter = FindFirstObjectByType<ServingCounterManager>(FindObjectsInactive.Include);

            if (_policy == null) { error = "VlaInferenceClient가 없습니다."; return false; }
            if (_policyRig == null) { error = "정책 리그(Transform)가 없습니다."; return false; }
            if (_observationCamera == null) { error = "관측 카메라가 없습니다."; return false; }
            if (_cameraRig == null) { error = "관측 카메라에 AICameraRig가 없습니다 — pitch 초기화를 할 수 없습니다."; return false; }
            if (_movement == null) { error = "리그에서 AI_Movement를 찾지 못했습니다."; return false; }
            if (_mat == null) { error = "ServingMat이 씬에 없습니다."; return false; }
            if (_counter == null) { error = "ServingCounterManager가 씬에 없습니다."; return false; }

            if (_vlm != null)
            {
                _vlm.Configure(observationCamera);
                if (!_vlm.IsConfigured)
                {
                    error = "VLM 미설정 — " + _vlm.ConfigurationError +
                        " (Qwen API 키는 Tools > VLM > FSM 연결 설정에서 넣습니다)";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }

        private void Update()
        {
            bool running = _policy != null && _policy.IsRunning;

            // 롤아웃 경계는 추론 구동 상태의 상승/하강 에지로 감지한다 —
            // 러너 코루틴을 손대지 않고도 배치의 매 롤아웃마다 정확히 1회 초기화된다.
            if (running && _stage == Stage.Inactive)
            {
                BeginEpisode();
            }
            else if (!running)
            {
                if (_stage != Stage.Inactive)
                {
                    // 롤아웃 요약 — 어느 단계까지 도달했고 서빙이 성사됐는지 한 줄로 남긴다.
                    bool served = _serveSuccessLogged ||
                        (_trackedOrder != null && _trackedOrder.State == OrderState.Completed);
                    Debug.Log(
                        $"[FinalFsmRehearsal] {(served ? "✅ 롤아웃 성공" : "❌ 롤아웃 미완")} — " +
                        $"최종 단계 {_stage}, 번호 {(_memorizedOrderNumber > 0 ? "#" + _memorizedOrderNumber : "미판독")}, " +
                        $"경과 {Time.time - _episodeStartedAt:F0}초",
                        this);
                    _stage = Stage.Inactive;
                }
                return;
            }

            ClampPitchToStageBand();
            TickStageTransitions();
            EnforceInstruction();
            TryDumpObservationFrame();
        }

        /// <summary>
        /// 현재 단계의 학습 pitch 대역을 벗어난 카메라를 경계로 되돌린다.
        /// 이 컴포넌트(-100)가 클라이언트(0)의 행동 적용보다 먼저 돌므로 한 프레임 지연으로 걸린다.
        /// SEARCH_CUSTOMER는 학습 분포가 넓어 클램프하지 않는다.
        /// </summary>
        private void ClampPitchToStageBand()
        {
            float min, max;
            switch (_stage)
            {
                case Stage.LookAtOrderMonitor:
                    min = MONITOR_PITCH_MIN;
                    max = MONITOR_PITCH_MAX;
                    break;
                case Stage.LookAtServingTray:
                case Stage.PickupServingTray:
                    min = TRAY_PITCH_MIN;
                    max = TRAY_PITCH_MAX;
                    break;
                default:
                    return;
            }

            float current = _cameraRig.PitchDegrees;   // 양수=위
            float clamped = Mathf.Clamp(current, min, max);
            if (!Mathf.Approximately(current, clamped))
            {
                // 내부 _pitch는 양수=아래라 부호를 뒤집어 넣는다 (시작 pitch 설정과 동일 관례).
                ServeModeReflection.SetField(_cameraRig, "_pitch", -clamped);
            }

            // yaw 대역 — 배선대 정면(시작 yaw)에서 ±12° 이상 벗어나면 경계로 되돌린다.
            // 모니터 숫자 잘림(VLM 오독)·매트 이탈(트레이 고착)의 공통 원인이 yaw 드리프트다.
            float currentYaw = _policyRig.eulerAngles.y;
            float yawDelta = Mathf.DeltaAngle(_startYawDegrees, currentYaw);
            if (Mathf.Abs(yawDelta) > STAGE_YAW_BAND_DEGREES)
            {
                float clampedYaw = _startYawDegrees +
                    Mathf.Sign(yawDelta) * STAGE_YAW_BAND_DEGREES;
                _policyRig.rotation = Quaternion.Euler(0f, clampedYaw, 0f);
            }
        }

        /// <summary>
        /// 롤아웃 시작 초기화 — 번호 암기(외부 OCR 대행), 수집 분포와 동일한 시작 자세, pitch 0.
        /// 러너의 ApplySeededStartPose(오프셋 (1.1,-1.1)·무작위 yaw)를 수집 자세로 덮어쓴다:
        /// 모니터/트레이 단계 학습 프레임이 전부 이 고정 자세에서 시작했기 때문이다.
        /// </summary>
        private void BeginEpisode()
        {
            _memorizedOrderNumber = -1;
            _rolloutGeneration++;
            if (_vlm != null)
            {
                // VLM 모드 — 번호는 오직 화면 판독으로 얻는다. 지연 응답이 다음 롤아웃을
                // 오염시키지 않도록 세션을 리셋한다(VlmFsmDriver와 동일 관례).
                _vlm.ResetSession();
                _nextVlmRequestAt = Time.unscaledTime;
            }
            else
            {
                TryMemorizeOrderNumber();
            }

            // AICameraRig 내부 _pitch는 private — 프로젝트 관례대로 리플렉션으로 초기화한다.
            // 내부 부호는 양수=아래이므로 위 13.6°는 -13.6으로 넣는다. 자세 적용(카메라 즉시
            // 동기화 포함)보다 먼저 설정해야 첫 관측부터 반영된다.
            ServeModeReflection.SetField(_cameraRig, "_pitch", -START_PITCH_UP_DEGREES);

            ApplyCollectionStartPose();

            _pendingVlmNumber = 0;
            _stage = Stage.LookAtOrderMonitor;
            _stageSeconds = 0f;
            _centeredSeconds = 0f;
            _monitorAimTarget = null;
            _trackedOrder = null;
            _serveSuccessLogged = false;
            _episodeStartedAt = Time.time;

            _debugDumpCount = 0;
            _nextDumpAt = 0f;
            if (_debugDumpFrames && _dumpDirectory == null)
            {
                _dumpDirectory = System.IO.Path.Combine(
                    Application.persistentDataPath, "finalfsm_debug");
                System.IO.Directory.CreateDirectory(_dumpDirectory);
            }

            Debug.Log("[FinalFsmRehearsal] 롤아웃 시작 — LOOK_AT_ORDER_MONITOR부터 4단계 진행", this);
        }

        /// <summary>
        /// 관측 프레임을 클라이언트와 동일한 경로로 캡처해 저장한다 (진단 전용, 롤아웃당 상한 있음).
        /// 캡처 유틸은 클라이언트의 private 필드를 프로젝트 관례대로 리플렉션으로 빌린다.
        /// </summary>
        private void TryDumpObservationFrame()
        {
            if (!_debugDumpFrames || _debugDumpCount >= _debugDumpLimit ||
                _stageSeconds < _nextDumpAt)
            {
                return;
            }

            try
            {
                var capture = ServeModeReflection.GetField<object>(_policy, "_frameCapture");
                if (capture == null)
                {
                    return;   // 추론 첫 프레임 전에는 캡처 유틸이 아직 없을 수 있다
                }
                byte[] jpg = (byte[])capture.GetType()
                    .GetMethod("CaptureJpg")
                    .Invoke(capture, new object[] { _observationCamera, 85 });
                string file = System.IO.Path.Combine(
                    _dumpDirectory,
                    $"obs_{System.DateTime.Now:HHmmss}_{_stage}_{_stageSeconds:F1}s" +
                    $"_pitch{_cameraRig.PitchDegrees:F1}.jpg");
                System.IO.File.WriteAllBytes(file, jpg);
                _debugDumpCount++;
                _nextDumpAt = _stageSeconds + 2f;
                if (_debugDumpCount == 1)
                {
                    Debug.Log($"[FinalFsmRehearsal] 관측 덤프 저장 시작: {_dumpDirectory}", this);
                }
            }
            catch (System.Exception exception)
            {
                _debugDumpFrames = false;   // 진단 실패가 리허설을 방해하면 안 된다
                Debug.LogWarning(
                    "[FinalFsmRehearsal] 관측 덤프 실패 — 진단을 끕니다: " + exception.Message,
                    this);
            }
        }

        private void TickStageTransitions()
        {
            _stageSeconds += Time.deltaTime;

            bool holdingServingTray = _movement.IsHoldingItem &&
                _movement.HeldItem != null &&
                _movement.HeldItem.GetComponent<ServingTray>() != null;

            // 실제 픽업 성공은 단계와 무관하게 SEARCH_CUSTOMER로 보낸다 —
            // 계약상 픽업 이후 지시문에만 번호가 실리며, 모델이 조기에 집어도 흐름은 같다.
            if (holdingServingTray && _stage != Stage.SearchCustomer)
            {
                TransitionToSearchCustomer();
                return;
            }

            switch (_stage)
            {
                case Stage.LookAtOrderMonitor:
                    if (_vlm != null)
                    {
                        // 실전 구성 — 전이 조건은 "VLM이 모니터 번호를 실제로 읽어냄"이다.
                        // 시선이 안정된 화면에서만 요청한다 — 스윙 중 캡처가 오독의 주요 원인.
                        if (IsGazeSettled())
                        {
                            TickVlmNumberReading();
                        }
                    }
                    else
                    {
                        UpdateCenteredSeconds(ResolveMonitorAimPoint());
                        if (_stageSeconds >= MINIMUM_LOOK_SECONDS &&
                            _centeredSeconds >= STABLE_CENTER_SECONDS)
                        {
                            // 번호는 모니터 확인 시점에 저장한다(외부 VLM/OCR의 판독 순간).
                            TryMemorizeOrderNumber();
                            SetStage(Stage.LookAtServingTray);
                        }
                    }
                    break;

                case Stage.LookAtServingTray:
                    // 조준 완료 판정은 VLA 행동(시선 안정)으로만 한다 — 게임 좌표를 보지 않는다.
                    if (_stageSeconds >= MINIMUM_LOOK_SECONDS && IsGazeSettled())
                    {
                        Debug.Log(
                            "[FinalFsmRehearsal] ✅ 트레이 조준 완료(시선 안정 감지) — a4 픽업 대기",
                            this);
                        SetStage(Stage.PickupServingTray);
                    }
                    break;

                case Stage.PickupServingTray:
                    // 종료 조건(실제 트레이 보유)은 위의 공통 검사에서 처리한다.
                    break;

                case Stage.SearchCustomer:
                    // 서빙 성사 여부를 게임 정답(주문 상태)으로 추적해 성공 순간을 로그로 남긴다.
                    if (!_serveSuccessLogged && _trackedOrder != null &&
                        _trackedOrder.State == OrderState.Completed)
                    {
                        _serveSuccessLogged = true;
                        Debug.Log(
                            $"[FinalFsmRehearsal] 🎉 서빙 성공 — 주문 #{_memorizedOrderNumber} 완료 " +
                            $"(경과 {Time.time - _episodeStartedAt:F0}초)",
                            this);
                    }
                    break;
            }
        }

        /// <summary>주기 제한(요청 1건 in-flight)을 지키며 VLM에 모니터 번호 판독을 요청한다.</summary>
        private void TickVlmNumberReading()
        {
            if (_vlm.IsRequestInFlight || Time.unscaledTime < _nextVlmRequestAt)
            {
                return;
            }

            int generation = _rolloutGeneration;
            if (_vlm.TryRequestTrayNumberDecision(
                    result => ApplyVlmNumberResult(generation, result)))
            {
                _nextVlmRequestAt = Time.unscaledTime + _vlm.RequestIntervalSeconds;
            }
        }

        /// <summary>VLM 번호 판독 응답 적용 — 지연 응답(다른 롤아웃/단계)은 폐기한다.</summary>
        private void ApplyVlmNumberResult(int generation, VlmTrayNumberResult result)
        {
            if (generation != _rolloutGeneration || _stage != Stage.LookAtOrderMonitor)
            {
                return;
            }

            // 데이터셋 태스크는 serve customer 1~15뿐 — 범위 밖 판독은 오독으로 보고 재시도한다.
            if (!result.Success || result.Number < 1 || result.Number > 15)
            {
                Debug.Log(
                    $"[FinalFsmRehearsal] VLM 번호 판독 재시도 — number={result.Number}, " +
                    $"reason={result.Reason}",
                    this);
                return;
            }

            // 2회 연속 동일 번호일 때만 확정한다 — conf 0.95짜리 단발 오독(1→2, 1→7)이 실측됐다.
            if (result.Number != _pendingVlmNumber)
            {
                _pendingVlmNumber = result.Number;
                Debug.Log(
                    $"[FinalFsmRehearsal] VLM 번호 후보 #{result.Number} — 확정 전 재확인 대기",
                    this);
                return;
            }

            _memorizedOrderNumber = result.Number;
            Debug.Log(
                $"[FinalFsmRehearsal] ✅ 모니터 확인 완료 — VLM 번호 판독 #{result.Number} (2회 합의, " +
                $"conf={result.Confidence:F2}, {result.LatencyMs:F0}ms)",
                this);
            SetStage(Stage.LookAtServingTray);
        }

        private void TransitionToSearchCustomer()
        {
            if (_memorizedOrderNumber <= 0)
            {
                // 시작 시점·모니터 시점 판독이 모두 실패한 경우의 마지막 수단 —
                // 든 트레이의 태그를 읽는다(게임 정답이므로 판독 대행으로 유효하다).
                TrayOrderTag tag = _movement.HeldItem != null
                    ? _movement.HeldItem.GetComponentInChildren<TrayOrderTag>()
                    : null;
                if (tag != null && tag.Number > 0)
                {
                    _memorizedOrderNumber = tag.Number;
                }
            }

            if (_memorizedOrderNumber <= 0)
            {
                // 번호 없이 SEARCH_CUSTOMER 지시문은 계약 위반이라 만들 수 없다.
                // 전이를 보류하면 롤아웃은 러너 타임아웃으로 실패 집계된다 — 조용한 오염보다 낫다.
                Debug.LogError(
                    "[FinalFsmRehearsal] 주문 번호를 어디서도 읽지 못해 SEARCH_CUSTOMER로 전이할 수 없습니다.",
                    this);
                return;
            }

            // 판독한 번호의 실제 주문을 찾아 성공 판정 추적에 쓴다. 없으면 VLM 오독 신호다 —
            // 그대로 진행은 하되(오배달 리스크 실측도 목적) 경고로 남긴다.
            _trackedOrder = null;
            if (OrderManager.Instance != null)
            {
                foreach (Order order in OrderManager.Instance.ActiveOrders)
                {
                    if (order != null && order.Number == _memorizedOrderNumber)
                    {
                        _trackedOrder = order;
                        break;
                    }
                }
            }
            if (_trackedOrder == null)
            {
                Debug.LogWarning(
                    $"[FinalFsmRehearsal] 판독 번호 #{_memorizedOrderNumber}와 일치하는 활성 주문이 없습니다 " +
                    "— VLM 오독 가능성, 이 판은 서빙이 성립할 수 없습니다.",
                    this);
            }

            Debug.Log(
                $"[FinalFsmRehearsal] ✅ 서빙 트레이 픽업 성공 — 'serve customer {_memorizedOrderNumber}' 탐색 시작",
                this);
            SetStage(Stage.SearchCustomer);
        }

        private void SetStage(Stage stage)
        {
            _stage = stage;
            _stageSeconds = 0f;
            _centeredSeconds = 0f;
            ResetSettleWindow();
            Debug.Log($"[FinalFsmRehearsal] FSM 전이: {stage}", this);
        }

        /// <summary>시선 안정 창을 현재 자세 기준으로 다시 연다.</summary>
        private void ResetSettleWindow()
        {
            _settleWindowStartedAt = Time.time;
            _settleAnchorPitch = _cameraRig != null ? _cameraRig.PitchDegrees : 0f;
            _settleAnchorYaw = _policyRig != null ? _policyRig.eulerAngles.y : 0f;
        }

        /// <summary>
        /// 시선이 안정됐는가 — 창 시작 자세 대비 pitch/yaw 이탈이 임계 미만으로
        /// 창 길이만큼 유지되면 참. 이탈하면 창을 현재 자세로 다시 연다.
        /// 게임 좌표를 일절 보지 않으므로 판정 주체는 VLA의 행동뿐이다.
        /// </summary>
        private bool IsGazeSettled()
        {
            float pitchDrift = Mathf.Abs(
                _cameraRig.PitchDegrees - _settleAnchorPitch);
            float yawDrift = Mathf.Abs(Mathf.DeltaAngle(
                _policyRig.eulerAngles.y, _settleAnchorYaw));
            if (pitchDrift > SETTLE_MAX_DRIFT_DEGREES ||
                yawDrift > SETTLE_MAX_DRIFT_DEGREES)
            {
                ResetSettleWindow();
                return false;
            }
            return Time.time - _settleWindowStartedAt >= SETTLE_WINDOW_SECONDS;
        }

        /// <summary>
        /// 현재 단계의 계약 문자열을 매 프레임 강제한다. 러너가 시작 시 넣은 V2 지시문도
        /// 첫 관측 전에 여기서 교체된다 (TrySetInstruction은 동일 문자열이면 무비용 조기 반환).
        /// </summary>
        private void EnforceInstruction()
        {
            string desired;
            switch (_stage)
            {
                case Stage.LookAtOrderMonitor:
                    desired = INSTRUCTION_MONITOR;
                    break;
                case Stage.LookAtServingTray:
                    desired = INSTRUCTION_LOOK_TRAY;
                    break;
                case Stage.PickupServingTray:
                    desired = INSTRUCTION_PICKUP_TRAY;
                    break;
                case Stage.SearchCustomer:
                    desired = string.Format(
                        INSTRUCTION_SEARCH_TEMPLATE, _memorizedOrderNumber);
                    break;
                default:
                    return;
            }

            if (_policy.TrySetInstruction(desired))
            {
                CurrentInstruction = desired;
            }
        }

        /// <summary>배선대 위 트레이의 주문 번호를 읽어 FSM 메모리에 저장한다 (모니터 표시값과 동일 출처).</summary>
        private void TryMemorizeOrderNumber()
        {
            if (_memorizedOrderNumber > 0)
            {
                return;
            }
            if (_counter.TryGetCurrentTrayOrderNumber(out int number, out _) && number > 0)
            {
                _memorizedOrderNumber = number;
                Debug.Log($"[FinalFsmRehearsal] 주문 번호 암기(외부 OCR 대행): #{number}", this);
            }
        }

        /// <summary>수집기와 동일한 고정 시작 자세 — 배선대 앞 (0,-1.1), 배선대 정면 응시.</summary>
        private void ApplyCollectionStartPose()
        {
            Vector3 matPosition = _mat.transform.position;
            Vector3 startPosition = new Vector3(
                matPosition.x + START_OFFSET_FROM_MAT.x,
                _policyRig.position.y,
                matPosition.z + START_OFFSET_FROM_MAT.y);
            Vector3 flatDirection = matPosition - startPosition;
            flatDirection.y = 0f;
            if (flatDirection.sqrMagnitude < 0.0001f)
            {
                Debug.LogWarning("[FinalFsmRehearsal] 시작 위치가 배선대와 겹쳐 자세 적용을 건너뜁니다.", this);
                return;
            }

            // CharacterController가 켜진 채 transform을 옮기면 위치가 반영되지 않는다 (러너와 동일 처리).
            CharacterController controller = _policyRig.GetComponent<CharacterController>();
            bool controllerWasEnabled = controller != null && controller.enabled;
            if (controller != null)
            {
                controller.enabled = false;
            }
            _policyRig.SetPositionAndRotation(
                startPosition,
                Quaternion.LookRotation(flatDirection.normalized, Vector3.up));
            _startYawDegrees = _policyRig.eulerAngles.y;
            if (controller != null)
            {
                controller.enabled = controllerWasEnabled;
            }
            Physics.SyncTransforms();

            // 카메라 즉시 동기화 — AICameraRig는 LateUpdate에서 앵커를 따라가므로, 같은 프레임
            // Update 단계에서 캡처되는 첫 관측이 텔레포트 **이전** 자세로 찍힌다(1회 진단 실측).
            // 리그의 LateUpdate 공식(앵커 회전 × pitch)을 그대로 미리 적용한다.
            Transform anchor = ServeModeReflection.GetField<Transform>(_cameraRig, "_firstPersonAnchor");
            if (anchor != null)
            {
                _observationCamera.transform.SetPositionAndRotation(
                    anchor.position,
                    anchor.rotation * Quaternion.AngleAxis(-START_PITCH_UP_DEGREES, Vector3.right));
            }
        }

        private void UpdateCenteredSeconds(Vector3 targetPoint)
        {
            _centeredSeconds = IsCentered(targetPoint)
                ? _centeredSeconds + Time.deltaTime
                : 0f;
        }

        /// <summary>수집기와 동일한 화면 중앙 박스 판정 — 관측 카메라 뷰포트 기준.</summary>
        private bool IsCentered(Vector3 targetPoint)
        {
            Vector3 viewport = _observationCamera.WorldToViewportPoint(targetPoint);
            return viewport.z > 0f &&
                Mathf.Abs(viewport.x - 0.5f) <= CENTER_HALF_WIDTH &&
                Mathf.Abs(viewport.y - 0.5f) <= CENTER_HALF_HEIGHT;
        }

        private Vector3 ResolveMonitorAimPoint()
        {
            if (_monitorAimTarget == null && MonitorOrderDisplay.Instance != null)
            {
                _monitorAimTarget =
                    MonitorOrderDisplay.Instance.transform.Find("OrderNumberText");
                if (_monitorAimTarget == null)
                {
                    _monitorAimTarget = MonitorOrderDisplay.Instance.transform;
                }
            }

            if (_monitorAimTarget == null)
            {
                // 모니터가 없는 씬 폴백 — 수집기와 동일하게 배선대 위 1.5m를 겨냥점으로 쓴다.
                return _mat.transform.position + Vector3.up * 1.5f;
            }

            Renderer renderer = _monitorAimTarget.GetComponent<Renderer>();
            return renderer != null
                ? renderer.bounds.center
                : _monitorAimTarget.position;
        }

        private Vector3 ResolveTrayAimPoint()
        {
            ServingTray tray = _mat.CurrentTray;
            if (tray == null)
            {
                return _mat.transform.position;
            }

            Collider[] colliders = tray.GetComponentsInChildren<Collider>();
            bool hasBounds = false;
            Bounds combined = default;
            foreach (Collider trayCollider in colliders)
            {
                if (trayCollider == null || !trayCollider.enabled)
                {
                    continue;
                }
                if (!hasBounds)
                {
                    combined = trayCollider.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(trayCollider.bounds);
                }
            }

            return hasBounds ? combined.center : tray.transform.position;
        }
    }
}
