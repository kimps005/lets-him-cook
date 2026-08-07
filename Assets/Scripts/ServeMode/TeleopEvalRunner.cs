using System;
using System.Collections;
using System.Collections.Generic;
using Data;
using Gameplay;
using Scripts.VLA;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>롤아웃 1회의 채점 결과 (vla_spec §5.1 / §5.2 기준).</summary>
    public struct TeleopEvalResult
    {
        public int seed;
        public int targetOrderNumber;
        public string targetSeatId;

        /// <summary>도달 성공 — 타깃까지 수평 거리가 반경 이내로 들어온 적이 있는가 (§5.1, 게임 서빙 반경과 별개 지표).</summary>
        public bool reached;
        public float minDistanceMeters;

        /// <summary>서빙 성공 — 타깃 주문이 Completed로 전이했는가 (§5.2).</summary>
        public bool served;

        /// <summary>오배달 — 다른 손님 대상 서빙이 확정됐는가 (§5.2).</summary>
        public bool wrongServe;

        public float elapsedSeconds;

        // ── 단계 진단 계측 (§5.4.2) — "도달은 하는데 서빙이 0"일 때 어디서 막히는지 가른다
        /// <summary>
        /// **아무 아이템이든** 한 번이라도 손에 넣었는가. false면 획득 단계에서 막힌 것이다.
        /// 종류를 가리지 않으므로 이것만 보고 "트레이를 들었다"고 읽으면 안 된다 —
        /// 타깃 트레이 여부는 <see cref="everHeldTargetTray"/>가 따로 답한다.
        /// </summary>
        public bool everHeldItem;

        /// <summary>아이템을 처음 든 시각(초). 못 들었으면 -1.</summary>
        public float firstHoldSeconds;

        /// <summary>
        /// 처음 손에 넣은 아이템의 이름. 정책이 배선대 앞에서 무엇을 집는지 보려고 남긴다.
        ///
        /// 필요한 이유: `AI_Movement.TryPickup`은 **조준을 보지 않고 가슴높이 구체 2m 최근접**을 집는데,
        /// 녹화(`Player_ItemPickup`)는 **화면 중앙 조준 레이 + 수평 3m**로 대상을 정했다. 두 규약이 달라
        /// 정책이 타깃 트레이 대신 옆의 다른 아이템을 집을 수 있고, 그러면 손은 찼는데 서빙은
        /// 영원히 실패한다(`ServingTray.TryServeFrom`이 번호·구성을 대조하므로).
        /// </summary>
        public string firstHeldItemName;

        /// <summary>
        /// 타깃 주문 번호가 붙은 <see cref="ServingTray"/>를 한 번이라도 들었는가.
        /// 서빙이 성립할 수 있는 유일한 손 상태이므로, 이것이 false면 서빙 0은 당연한 결과다.
        /// </summary>
        public bool everHeldTargetTray;

        /// <summary>타깃 트레이를 처음 든 시각(초). 못 들었으면 -1.</summary>
        public float targetTrayHoldSeconds;

        /// <summary>배선대까지 최소 수평 거리 — 트레이를 가지러 가긴 했는지 본다.</summary>
        public float minDistanceToServingMat;

        /// <summary>a4가 상승 에지로 발화한 횟수 — 상호작용 시도 자체가 없는지 본다.</summary>
        public int interactFires;
        public int interactionRecoveryAttempts;
        public int interactionRecoverySuccesses;

        // ── 발화 시점 스냅샷 (2026-07-30 추가)
        // 기존 계측은 `minDistanceMeters`(롤아웃 전체 최소값)와 `interactFires`(총 횟수)가
        // **서로 다른 시점**의 값이라, "트레이를 들고 손님 앞에서 눌렀는데 실패"인지
        // "손님 근처엔 갔지만 누른 건 다른 곳에서"인지 구분할 수 없었다. 그 공백을 메운다.

        /// <summary>타깃 트레이를 손에 든 상태로 발화한 횟수. 서빙이 성립할 수 있었던 시도 수다.</summary>
        public int firesHoldingTargetTray;

        /// <summary>발화 시점의 타깃 손님까지 수평 거리 중 최소값. 발화 이력이 없으면 -1.</summary>
        public float minFireDistanceMeters;

        /// <summary>발화 순간의 상태를 사람이 읽을 수 있게 앞쪽 몇 건만 압축 기록한다.</summary>
        public string fireLog;

        /// <summary>oracle 힌트 프레임 분포 요약 (예: "left 23% center 41% ..."). 미사용 시 빈 문자열.</summary>
        public string hintStats;

        /// <summary>조리 완료를 기다린 시간(초). 정책 성능이 아니라 게임 진행 대기이므로 채점에서 제외한다.</summary>
        public float cookWaitSeconds;

        /// <summary>success / timeout / wrong_serve / target_lost / setup_failed</summary>
        public string terminationReason;
        public string detail;
    }

    /// <summary>
    /// 평가 러너 — 시드를 고정해 동일 조건 롤아웃을 돌리고 게이트 지표를 채점한다(vla_spec §5.4.2).
    ///
    /// 판정을 <see cref="AI.Teleop.TeleopTaskTracker"/>에 의존하지 않는 이유(§5.4.3 A안):
    /// 레코더/TaskTracker는 <c>Player</c> 리그를 관찰하는데 정책은 <c>TeleopWorkerRig</c>(AI_Movement)를
    /// 구동하므로 판정이 성립하지 않는다. 또한 <c>AI_Movement.TryInteract</c>는 teleop executor를 거치지
    /// 않아 TaskTracker가 상호작용을 볼 수도 없다. 따라서 **게임 쪽 신호로 직접 채점**한다.
    ///   도달   = 리그↔타깃 손님 수평 거리 최소값
    ///   서빙   = 타깃 <see cref="Order"/>의 State == Completed
    ///   오배달 = <see cref="ServeModeWrongServeHandler.WrongServeConfirmed"/>
    ///
    /// 본편 코드는 수정하지 않는다 — 리셋·스폰은 <see cref="ServeModeReflection"/>/
    /// <see cref="ManualCustomerSpawner"/>를 경유하는 기존 ServeMode 규약을 따른다.
    /// </summary>
    [DisallowMultipleComponent]
    public class TeleopEvalRunner : MonoBehaviour
    {
        [Header("판정 규격 (vla_spec §5.1)")]
        [Tooltip("도달 판정 반경(m). 게임 서빙 반경 2.5m와 별개 지표다.")]
        /// <summary>개점 시각 — §5.4.4 조명 고정값. `TimeManager.OPEN_HOUR`가 private이라 여기서 복제한다.</summary>
        private const float OPEN_HOUR = 10f;

        /// <summary>배선대 이름과 그 앞 시작 오프셋(x, z). 홀 쪽으로 한 걸음 물러난 지점이다.</summary>
        private const string SERVING_MAT_NAME = "ServingMat";
        private static readonly Vector2 START_OFFSET_FROM_MAT = new Vector2(1.1f, -1.1f);

        /// <summary>발화 로그의 문자 수 상한 — 발화가 수십 회라 전부 적으면 리포트 한 줄이 못 읽게 길어진다.</summary>
        private const int MAX_FIRE_LOG_LENGTH = 400;

        // 방향 힌트는 새 FSM 모델 입력에 넣지 않고 oracle 진단 통계에만 사용한다.
        private const string HINT_UNAVAILABLE = "unavailable";
        private const string HINT_NOT_VISIBLE = "not_visible";

        /// <summary>
        /// 손님 힌트 조준 높이(루트 기준) — `TeleopEpisodeRecorder.CUSTOMER_HINT_AIM_HEIGHT` 복제.
        /// 레코더 값이 private const라 여기서 복제한다(§5.4.4의 OPEN_HOUR와 같은 관례).
        /// 실측 근거(12편 1,144스텝 전수 평가로 2.0m 선정)는 레코더 주석 참조.
        /// </summary>
        private const float CUSTOMER_HINT_AIM_HEIGHT = 2.0f;

        [SerializeField] private float _reachRadiusMeters = 1.2f;

        [Tooltip("에피소드 타임아웃(초).")]
        [SerializeField] private float _timeoutSeconds = 60f;

        [Header("롤아웃 구성")]
        [Tooltip("평가 준비에서 손님 입장·주문·조리 지연을 생략하고 즉시 착석/배식 상태를 만듭니다.")]
        [SerializeField] private bool _instantServingScenarioSetup;

        [Tooltip("롤아웃마다 소환할 손님 수 — 방해꾼을 포함한 홀 구성을 만든다.")]
        [SerializeField] private int _customersPerRollout = 5;

        [Tooltip("손님이 착석·주문할 때까지 기다리는 상한(초).")]
        [SerializeField] private float _orderWaitTimeoutSeconds = 20f;

        [Tooltip("요리사 NPC가 음식을 배선대에 올릴 때까지 기다리는 상한(초). 이 대기는 채점에서 제외된다.")]
        // 45초 근거: n=100 실측(2026-07-30)에서 정상 도착이 평균 18.4초·최대 22.1초였다 — 최대의 2배 여유.
        // 90초는 4배 과잉이라 고장 롤아웃마다 45초를 헛기다렸다(18회 × 45초 ≈ 13분 손실).
        [SerializeField] private float _cookWaitTimeoutSeconds = 45f;

        [Header("연결")]
        [SerializeField] private ManualCustomerSpawner _spawner;
        [SerializeField] private VlaInferenceClient _policy;

        [Tooltip("정책이 구동하는 리그(TeleopWorkerRig). 도달 거리 계산의 기준점이다.")]
        [SerializeField] private Transform _policyRig;

        [SerializeField] private ServeModeWrongServeHandler _wrongServeHandler;

        [Tooltip("선택 — 지정하면 롤아웃 시작 시 리그를 이 지점으로 옮긴다(yaw는 시드로 정한다).")]
        [SerializeField] private Transform _startAnchor;

        [Header("oracle 진단 (ai_prd §4.8 — 진단 전용, 게이트 집계 제외)")]
        [Tooltip("켜면 매 프레임 정답 시각 힌트를 계산해 지시문에 합성한다. 실패 원인(인지 vs 제어) 격리용.")]
        [SerializeField] private bool _oracleHintEnabled;

        [Tooltip("힌트 가시성 판정에 쓸 관측 카메라 — 레코더의 판정 기하와 동일해야 한다.")]
        [SerializeField] private UnityEngine.Camera _hintCamera;

        private bool _wrongServeObserved;
        private string _wrongServeDetail;

        /// <summary>롤아웃 1회를 수행한다. 코루틴이므로 <c>StartCoroutine</c>으로 호출한다.</summary>
        public IEnumerator RunRollout(int seed, Action<TeleopEvalResult> onDone)
        {
            var result = new TeleopEvalResult
            {
                seed = seed,
                minDistanceMeters = float.PositiveInfinity,
                minDistanceToServingMat = float.PositiveInfinity,
                firstHoldSeconds = -1f,
                targetTrayHoldSeconds = -1f,
                firstHeldItemName = string.Empty,
                minFireDistanceMeters = -1f,
                fireLog = string.Empty,
                hintStats = string.Empty
            };

            if (!TryValidateSetup(out string setupError))
            {
                result.terminationReason = "setup_failed";
                result.detail = setupError;
                onDone?.Invoke(result);
                yield break;
            }

            ResetHall();

            // 시드 주입 — 좌석 배정·손님 외형이 전역 UnityEngine.Random이므로 이 한 줄로 결정론화된다(§5.4.1).
            // 이후 소비 순서가 흔들리지 않도록 스폰을 **연속 동기 호출**한다.
            UnityEngine.Random.InitState(seed);

            ApplySeededStartPose();

            Order target = null;
            if (_instantServingScenarioSetup)
            {
                if (!TryPopulateInstantServingScenario(
                        _customersPerRollout,
                        out string instantSetupError))
                {
                    result.terminationReason = "setup_failed";
                    result.detail = instantSetupError;
                    onDone?.Invoke(result);
                    yield break;
                }
                target = PickTargetOrder();
            }
            else
            {
                for (int i = 0; i < _customersPerRollout; i++)
                {
                    _spawner.SpawnCustomer();
                }

                // 주문 번호는 착석 후 발급되므로 대기한다. 타깃은 Random에 의존하지 않는
                // 결정론적 규칙(가장 작은 주문 번호)으로 고른다.
                float waitStarted = Time.time;
                while (target == null &&
                    Time.time - waitStarted < _orderWaitTimeoutSeconds)
                {
                    target = PickTargetOrder();
                    if (target == null)
                    {
                        yield return null;
                    }
                }
            }

            if (target == null)
            {
                result.terminationReason = "setup_failed";
                result.detail = $"{_orderWaitTimeoutSeconds}초 안에 주문이 발급되지 않았습니다.";
                onDone?.Invoke(result);
                yield break;
            }

            result.targetOrderNumber = target.Number;
            result.targetSeatId = ResolveSeatName(target);

            // ── 조리 완료 대기 ──────────────────────────────────────────
            // 서빙은 "음식이 배선대에 올라온 뒤"에 시작하는 태스크다. 주문 접수 직후에는 가져갈
            // 트레이가 없어서, 그 시점에 정책을 돌리면 학습에 없던 "빈 배선대" 상황이 된다
            // (2026-07-29 스모크: 배선대 1.3m까지 접근했으나 트레이 획득 0회·상호작용 0회).
            // 레코더도 같은 조건에서 시작했다 — `TeleopTaskTracker.BeginServe`가 타깃 번호를 받고
            // `TrayOrderTag.Number`가 일치하는 트레이를 집었을 때 접근 단계로 넘어간다.
            float cookWaitStarted = Time.time;
            ServingTray readyTray;

            // ── 태그 소멸 즉시 감지 (2026-07-31, setup_failed 18% 조사 — §5.4.5) ──
            // n=100에서 실패 18회 전부 "자리 배치까지 성공한 태그가 조리 대기 중 번호째 소멸"로
            // 좁혀졌다. 소멸을 타임아웃까지 기다리지 않고 발생 프레임에 잡아 스냅샷을 남기면,
            // 같은 시각의 TrayOrderTag.ResetTag 호출 스택 로그와 대조해 소멸 주체를 특정할 수 있다.
            bool tagEverSighted = false;   // sightedTag는 파괴 시 유사 null이 되므로 별도 플래그로 구분
            TrayOrderTag sightedTag = null;
            string sightedTrayName = null;
            float sightedAt = 0f;

            while ((readyTray = FindReadyTray(target.Number)) == null)
            {
                if (!tagEverSighted)
                {
                    // 타깃 번호가 배정된 태그를 최초 포착한다 (트레이 약 11개 × 조리 대기 구간만 탐색)
                    foreach (TrayOrderTag tag in FindObjectsByType<TrayOrderTag>(FindObjectsSortMode.None))
                    {
                        if (tag.Number == target.Number)
                        {
                            tagEverSighted = true;
                            sightedTag = tag;
                            sightedTrayName = tag.gameObject.name;
                            sightedAt = Time.time;
                            Debug.Log($"[EvalRunner] 타깃 태그 포착: No.{target.Number} → {sightedTrayName} "
                                + $"(조리 대기 {Time.time - cookWaitStarted:F1}s, t={Time.time:F2})");
                            break;
                        }
                    }
                }
                else
                {
                    // 포착했던 태그가 매트에 오르기 전에 사라졌는지 판정한다.
                    // 정상 경로에서는 번호가 유지된 채 매트로 이동(잠금)하므로, 번호 상실은 전부 이상 소멸이다.
                    string vanishKind = null;
                    if (sightedTag == null)
                    {
                        vanishKind = "오브젝트/컴포넌트 파괴";
                    }
                    else if (sightedTag.Number != target.Number)
                    {
                        vanishKind = "번호 리셋 (현재 "
                            + (sightedTag.Number == TrayOrderTag.NUMBER_NONE ? "없음" : $"No.{sightedTag.Number}") + ")";
                    }

                    if (vanishKind != null)
                    {
                        result.terminationReason = "setup_failed";
                        result.detail = $"조리 대기 중 타깃 태그 소멸 — {sightedTrayName}의 No.{target.Number}가 "
                            + $"포착 {Time.time - sightedAt:F1}s 뒤 소멸({vanishKind}, t={Time.time:F2}). "
                            + "직전 [TrayOrderTag] 태그 리셋 로그의 호출 스택과 대조할 것. "
                            + DescribeServingPipeline(target.Number);
                        Debug.LogWarning($"[EvalRunner] {result.detail}");
                        onDone?.Invoke(result);
                        yield break;
                    }
                }

                if (Time.time - cookWaitStarted >= _cookWaitTimeoutSeconds)
                {
                    result.terminationReason = "setup_failed";
                    // 정지 순간의 배선 파이프라인 상태를 함께 남긴다 — n=100(2026-07-30)에서 18회가
                    // "자리 배치까지는 성공, 매트 이동만 미발화"로 좁혀졌는데, 이동 조건 중 무엇이
                    // 거짓이었는지(매트 점유? 선두 자리 비움?)는 이 스냅샷 없이는 확정할 수 없다.
                    result.detail = $"{_cookWaitTimeoutSeconds}초 안에 주문 #{target.Number}의 음식이 배선대에 오르지 않았습니다. "
                        + DescribeServingPipeline(target.Number);
                    onDone?.Invoke(result);
                    yield break;
                }
                if (target.State == OrderState.Cancelled || target.Customer == null)
                {
                    result.terminationReason = "target_lost";
                    result.detail = "조리 대기 중 타깃 주문이 취소되었습니다.";
                    onDone?.Invoke(result);
                    yield break;
                }
                yield return null;
            }
            result.cookWaitSeconds = Time.time - cookWaitStarted;

            VlaInferenceFSMInstructionBridge fsmBridge =
                _policy.GetComponent<VlaInferenceFSMInstructionBridge>();
            if (fsmBridge == null ||
                !fsmBridge.BeginServe($"serve customer {target.Number}"))
            {
                result.terminationReason = "setup_failed";
                result.detail = "X-VLA-FSM 브리지 또는 서빙 지시문 설정에 실패했습니다.";
                onDone?.Invoke(result);
                yield break;
            }

            _wrongServeObserved = false;
            _wrongServeDetail = string.Empty;
            _wrongServeHandler.WrongServeConfirmed += HandleWrongServe;

            // 단계 진단용 참조 — 매 프레임 찾지 않도록 루프 밖에서 한 번만 확보한다.
            AI_Movement movement = _policyRig.GetComponentInChildren<AI_Movement>();
            GameObject servingMat = GameObject.Find(SERVING_MAT_NAME);

            // finally에서 읽어야 하므로 try 밖에 둔다 (예외로 중단돼도 발화 이력은 보존한다).
            var fireLog = new System.Text.StringBuilder();

            // oracle 힌트 계측 — 종료 후 요약해야 하므로 try 밖에 둔다.
            int hintLeft = 0, hintCenter = 0, hintRight = 0, hintNotVisible = 0;

            try
            {
                _policy.StartInference();

                float started = Time.time;
                int seenFires = 0;                       // 직전 프레임까지 관측한 발화 누적 수

                while (true)
                {
                    float elapsed = Time.time - started;
                    result.elapsedSeconds = elapsed;

                    // ── oracle 힌트 (§4.8) — 모델 입력이 아닌 진단 통계만 계산한다.
                    if (_oracleHintEnabled)
                    {
                        string hint = ComputeOracleHint(
                            target, readyTray, movement, result.everHeldTargetTray);

                        if (hint == "left") hintLeft++;
                        else if (hint == "center") hintCenter++;
                        else if (hint == "right") hintRight++;
                        else hintNotVisible++;

                        // 새 FSM 모델에는 방향 정답 힌트를 전달하지 않는다.
                        // 이 값은 oracle 진단 통계에만 남긴다.
                    }

                    // ── 발화 시점 스냅샷 — a4 발화가 새로 잡힌 프레임에 손·거리를 함께 기록한다.
                    // `InteractFireCount`는 클라이언트가 상승 에지에서만 올리는 누적값이므로,
                    // 증가분을 보면 "이 프레임에 눌렀다"를 알 수 있다.
                    int fires = _policy.InteractFireCount;
                    if (fires > seenFires)
                    {
                        PickupableItem fireHeld = movement != null ? movement.HeldItem : null;
                        bool fireHasTargetTray = IsTargetTray(fireHeld, target.Number);
                        Customer fireCustomer = target.Customer;
                        float fireDistance = fireCustomer != null
                            ? HorizontalDistance(_policyRig.position, fireCustomer.transform.position)
                            : float.PositiveInfinity;

                        if (fireHasTargetTray)
                        {
                            result.firesHoldingTargetTray += fires - seenFires;
                        }

                        if (!float.IsInfinity(fireDistance) &&
                            (result.minFireDistanceMeters < 0f || fireDistance < result.minFireDistanceMeters))
                        {
                            result.minFireDistanceMeters = fireDistance;
                        }

                        // 로그는 앞 MAX_FIRE_LOG_ENTRIES건만 남긴다 — 발화가 수십 회라 전부 적으면
                        // 리포트 한 줄이 지나치게 길어지고, 실패 양상은 앞부분만 봐도 드러난다.
                        if (fireLog.Length > 0 && fireLog.Length < MAX_FIRE_LOG_LENGTH)
                        {
                            fireLog.Append(" | ");
                        }
                        if (fireLog.Length < MAX_FIRE_LOG_LENGTH)
                        {
                            fireLog.Append($"t={elapsed:F1} 손={(fireHeld != null ? fireHeld.name : "빈손")}");
                            fireLog.Append(fireHasTargetTray ? "(타깃)" : string.Empty);
                            fireLog.Append(float.IsInfinity(fireDistance)
                                ? " 거리=-"
                                : $" 거리={fireDistance:F2}m");
                        }

                        seenFires = fires;
                    }

                    // 획득 단계 진단 — "못 집은 것"인지, "집었지만 엉뚱한 것"인지, "맞게 집고도 못 준 것"인지
                    // 세 가지를 가른다. 아이템 종류를 안 보면 두 번째와 세 번째가 구분되지 않는다.
                    if (movement != null && movement.IsHoldingItem)
                    {
                        PickupableItem held = movement.HeldItem;

                        if (!result.everHeldItem)
                        {
                            result.everHeldItem = true;
                            result.firstHoldSeconds = elapsed;
                            result.firstHeldItemName = held != null ? held.name : "unknown";
                        }

                        // 손이 바뀔 수 있으므로(집고 놓고 다시 집는다) 매 틱 확인해 한 번이라도 맞으면 기록한다.
                        if (!result.everHeldTargetTray && IsTargetTray(held, target.Number))
                        {
                            result.everHeldTargetTray = true;
                            result.targetTrayHoldSeconds = elapsed;
                            fsmBridge.NotifyServingTrayAcquired();
                        }
                    }

                    if (servingMat != null)
                    {
                        float matDistance = HorizontalDistance(_policyRig.position, servingMat.transform.position);
                        if (matDistance < result.minDistanceToServingMat)
                        {
                            result.minDistanceToServingMat = matDistance;
                        }
                    }

                    // 도달 거리: 카메라 높이(2.35m) 영향을 배제하기 위해 **수평 거리**로 재고,
                    // 최소값을 누적한다 — 지나쳐 갔더라도 한 번 들어왔으면 도달로 본다(§5.1 접근 게이트).
                    Customer customer = target.Customer;
                    if (customer != null)
                    {
                        float d = HorizontalDistance(_policyRig.position, customer.transform.position);
                        if (d < result.minDistanceMeters)
                        {
                            result.minDistanceMeters = d;
                        }
                    }

                    if (_wrongServeObserved)
                    {
                        result.wrongServe = true;
                        result.terminationReason = "wrong_serve";
                        result.detail = _wrongServeDetail;
                        break;
                    }

                    if (target.State == OrderState.Completed)
                    {
                        result.served = true;
                        result.terminationReason = "success";
                        fsmBridge.NotifyDone();
                        break;
                    }

                    // 타깃 손님이 인내심을 소진해 퇴장한 경우(§5.5) — 정책이 학습한 적 없는 상태다.
                    if (customer == null || target.State == OrderState.Cancelled)
                    {
                        result.terminationReason = "target_lost";
                        result.detail = "타깃 주문이 취소되었거나 손님이 사라졌습니다.";
                        break;
                    }

                    if (elapsed >= _timeoutSeconds)
                    {
                        result.terminationReason = "timeout";
                        break;
                    }

                    yield return null;
                }
            }
            finally
            {
                result.interactFires = _policy.InteractFireCount;   // 정지 전에 읽어야 0으로 초기화되지 않는다
                result.interactionRecoveryAttempts =
                    _policy.InteractionRecoveryAttemptCount;
                result.interactionRecoverySuccesses =
                    _policy.InteractionRecoverySuccessCount;
                result.fireLog = fireLog.ToString();
                _wrongServeHandler.WrongServeConfirmed -= HandleWrongServe;
                _policy.StopInference();
            }

            if (_oracleHintEnabled)
            {
                int totalHintFrames = hintLeft + hintCenter + hintRight + hintNotVisible;
                result.hintStats = totalHintFrames > 0
                    ? $"left {100 * hintLeft / totalHintFrames}% center {100 * hintCenter / totalHintFrames}% " +
                      $"right {100 * hintRight / totalHintFrames}% not_visible {100 * hintNotVisible / totalHintFrames}%"
                    : "no_frames";
            }

            result.reached = result.minDistanceMeters <= _reachRadiusMeters;
            onDone?.Invoke(result);
        }

        /// <summary>
        /// 롤아웃이 외부에서 강제 종료될 때(배치의 벽시계 워치독) 남은 소유권을 정리한다.
        ///
        /// 코루틴을 `StopCoroutine`으로 끊으면 <c>finally</c> 블록이 실행되지 않으므로,
        /// 추론이 구동 중인 채로 남아 다음 롤아웃의 <see cref="TryValidateSetup"/>이
        /// "이미 추론이 구동 중입니다"로 즉시 실패한다 — 한 번의 정지가 남은 시드 전부를
        /// setup_failed로 오염시킨다. 그 연쇄를 여기서 끊는다.
        /// </summary>
        public void AbortRollout()
        {
            if (_wrongServeHandler != null)
            {
                _wrongServeHandler.WrongServeConfirmed -= HandleWrongServe;
            }

            if (_policy != null && _policy.IsRunning)
            {
                _policy.StopInference();
            }
        }

        private bool TryValidateSetup(out string error)
        {
            if (_spawner == null) { error = "ManualCustomerSpawner 미연결"; return false; }
            if (_policy == null) { error = "VlaInferenceClient 미연결"; return false; }
            if (_policyRig == null) { error = "정책 리그(_policyRig) 미연결"; return false; }
            if (_wrongServeHandler == null) { error = "ServeModeWrongServeHandler 미연결"; return false; }
            if (OrderManager.Instance == null) { error = "OrderManager가 씬에 없습니다"; return false; }
            if (_policy.IsRunning) { error = "이미 추론이 구동 중입니다"; return false; }
            error = string.Empty;
            return true;
        }

        private bool TryPopulateInstantServingScenario(
            int requestedCount,
            out string error)
        {
            error = string.Empty;
            ServingCounterManager servingCounter =
                FindFirstObjectByType<ServingCounterManager>(FindObjectsInactive.Include);
            if (servingCounter == null)
            {
                error = "ServingCounterManager가 없어 즉시 서빙 장면을 만들 수 없습니다.";
                return false;
            }

            try
            {
                // 주문 생성 이벤트 자체는 본편 경로를 사용하되 평가와 무관한 조리/매트 지연만 0으로 둔다.
                ServeModeReflection.SetField(servingCounter, "_serveDelayAfterSeated", 0f);
                ServeModeReflection.SetField(servingCounter, "_matAdvanceDelay", 0f);

                var knownCustomers = new HashSet<Customer>(
                    FindObjectsByType<Customer>(FindObjectsSortMode.None));
                for (int index = 0; index < requestedCount; index++)
                {
                    _spawner.SpawnCustomer();
                    Customer customer = null;
                    foreach (Customer candidate in
                             FindObjectsByType<Customer>(FindObjectsSortMode.None))
                    {
                        if (candidate != null &&
                            !knownCustomers.Contains(candidate) &&
                            !candidate.name.StartsWith(
                                "TrayCollectionPlacementProxy_",
                                StringComparison.Ordinal))
                        {
                            customer = candidate;
                            break;
                        }
                    }

                    if (customer == null)
                    {
                        error =
                            $"즉시 배치 손님 {index + 1}/{requestedCount} 생성 결과를 찾지 못했습니다.";
                        return false;
                    }
                    knownCustomers.Add(customer);

                    Seat seat = ServeModeReflection.GetField<Seat>(customer, "_seat");
                    if (seat == null)
                    {
                        error = $"손님 '{customer.name}'에게 좌석이 배정되지 않았습니다.";
                        return false;
                    }

                    OrderCounter orderCounter =
                        ServeModeReflection.GetField<OrderCounter>(customer, "_orderCounter");
                    orderCounter?.LeaveQueue(customer);
                    var items = (IReadOnlyList<MenuItemData>)ServeModeReflection.Invoke(
                        customer,
                        "ChooseOrderItems");
                    Order order = OrderManager.Instance.CreateOrder(items, customer);
                    ServeModeReflection.SetAutoProperty(customer, "CurrentOrder", order);
                    customer.transform.SetPositionAndRotation(
                        seat.transform.position,
                        seat.transform.rotation);
                    ServeModeReflection.SetField(customer, "_stateTimer", 300f);
                    ServeModeReflection.SetAutoProperty(
                        customer,
                        "State",
                        CustomerState.WaitingForFood);
                }

                return true;
            }
            catch (Exception exception)
            {
                error = "즉시 서빙 장면 구성 실패: " +
                    exception.GetBaseException().Message;
                return false;
            }
        }

        /// <summary>
        /// 홀을 롤아웃 시작 상태로 되돌린다 — 잔여 손님·트레이 정리와 손님 상한 리셋.
        /// <c>DayStarted</c>를 직접 발행하는 이유: <see cref="ServeModeTimeBridge.JumpToOpen"/>은
        /// 마감 상태에서만 이 이벤트를 올리므로, 영업 중 롤아웃 경계로는 쓸 수 없다.
        /// </summary>
        private void ResetHall()
        {
            TimeManager tm = TimeManager.Instance;
            if (tm == null)
            {
                return;
            }

            // 스포너가 이 이벤트를 구독해 잔여 손님을 despawn하고 _spawnedToday를 0으로 되돌린다.
            ServeModeReflection.RaiseEvent(tm, "DayStarted");

            // 시각을 **무조건** 개점 시각으로 되돌린다 (§5.4.4 — 조명 조건 고정).
            // `ServeModeTimeBridge.JumpToOpen()`을 쓰지 않는 이유: 그 함수는 `Phase != Open`일 때만
            // 시계를 건드린다. 배치가 길어져 영업 중 시계가 17:30(주문 마감)을 넘기면 아무 일도 하지
            // 않아, 이후 모든 롤아웃이 주문을 못 받고 setup_failed가 된다(2026-07-29 스모크에서 관측).
            ServeModeReflection.SetAutoProperty(tm, "CurrentHour", OPEN_HOUR);
            ServeModeReflection.SetAutoProperty(tm, "Phase", DayPhase.Open);
            ServeModeReflection.SetField(tm, "_lastOrderNotified", false);

            // 손에 든 트레이를 **게임의 반납 경로로** 되돌린다 — 직전 롤아웃이 트레이를 든 채 끝나면
            // 다음 롤아웃이 "이미 트레이를 든 상태"로 시작해 학습 분포(빈손 시작)와 어긋난다.
            //
            // ⚠️ 반드시 `CollectAllTraysToStack`보다 **먼저** 실행해야 한다 (2026-07-31 확정):
            // 회수가 먼저 돌면 AI가 든 트레이를 손 참조를 비우지 않은 채 스택에 넣고, 뒤이은
            // 반납이 `IsHoldingItem=true`로 성공해 **같은 트레이가 스택에 이중 등록**된다("스택 12" 실측).
            // 중복 항목은 다음 롤아웃 배식에서 한 트레이를 두 주문에 배정해 타깃 번호를 덮어쓰고,
            // 조리 대기 기아(`setup_failed` 18/100) 또는 에피소드 중 타깃 강탈을 일으킨다.
            // 반납을 먼저 하면 손이 비워진 채 1회만 등록되고, 회수의 `Contains` 검사가 재등록을 막는다.
            //
            // ⚠️ 파괴(Destroy)로 처리하면 안 된다: 트레이는 게임의 유한한 풀에서 나오고,
            // `ServingCounterManager`의 배식 디스패처가 그 인스턴스를 참조한 채 돌고 있어
            // "destroyed but you are still trying to access it" 예외로 배식이 중단된다
            // (2026-07-30 재측정에서 관측). `TrayStation.ReturnTrayFrom`이 게임 자신의 반납 절차다.
            AI_Movement movement = _policyRig != null ? _policyRig.GetComponentInChildren<AI_Movement>() : null;
            if (movement != null && movement.IsHoldingItem)
            {
                var actor = movement.GetComponent<AIActor>();
                TrayStation station = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);
                bool returned = false;

                if (actor != null && station != null)
                {
                    returned = station.ReturnTrayFrom(actor).Success;
                }

                if (!returned)
                {
                    // 트레이가 아닌 아이템(재료 등)이거나 스택이 가득한 경우 — 손만 비운다.
                    // 파괴 대신 씬 밖으로 치우면 게임 쪽 참조가 살아 있어도 예외가 나지 않는다.
                    PickupableItem held = movement.TakeHeldItem();
                    if (held != null)
                    {
                        held.transform.SetParent(null, true);
                        held.transform.position = new Vector3(0f, -50f, 0f);
                    }
                }
            }

            // 배선대·배식 대기열을 비운다 (§5.4.5).
            //
            // `DayStarted`만으로는 부족하다 — `OrderManager.HandleDayStarted`는 번호만 리셋하고
            // 주문 큐를 비우지 않으며, `ServingCounterManager`는 그 이벤트를 구독하지 않는다.
            // 그대로 두면 이전 롤아웃의 트레이가 선입선출 큐 앞자리를 막아 타깃 주문의 트레이가
            // 매트에 오르지 못하고, 조리 대기가 타임아웃된다(2026-07-30 재측정에서 관측: 대기 10건).
            // `CollectAllTraysToStack`은 트레이 회수 + 배식 대기열·디스패처 정리를 함께 수행한다.
            ServingCounterManager counter = FindFirstObjectByType<ServingCounterManager>(FindObjectsInactive.Include);
            if (counter != null)
            {
                counter.CollectAllTraysToStack();
            }
            else
            {
                Debug.LogWarning("[EvalRunner] ServingCounterManager를 찾지 못해 배선대를 정리하지 못했습니다.");
            }
        }

        /// <summary>
        /// 시드로 시작 yaw를 정하고 위치를 시작 지점으로 되돌린다.
        ///
        /// **위치 복귀는 필수다.** 이전에는 앵커 미지정 시 현재 위치를 그대로 썼는데, 그러면 롤아웃이
        /// 직전 롤아웃이 끝난 자리에서 시작한다. 정책이 홀 밖으로 벗어나면 그 이탈이 누적돼
        /// 초기 조건이 통제되지 않는다(2026-07-29 스모크: 최소거리 2.47m → 37.51m로 단조 증가).
        /// 기본 시작 지점은 **배선대 앞** — 학습 에피소드가 트레이 획득에서 시작하는 것과 같은 분포다.
        /// </summary>
        private void ApplySeededStartPose()
        {
            float yaw = UnityEngine.Random.Range(0f, 360f);
            Vector3 position = _startAnchor != null ? _startAnchor.position : ResolveDefaultStart();

            // CharacterController가 붙어 있으면 직접 transform을 옮기기 전에 비활성화해야 위치가 반영된다.
            CharacterController controller = _policyRig.GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.enabled = false;
            }

            _policyRig.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            if (controller != null)
            {
                controller.enabled = true;
            }
        }

        /// <summary>
        /// 기본 시작 지점 — 배선대(`ServingMat`) 앞 홀 쪽으로 한 걸음. 씬 좌표를 하드코딩하지 않고
        /// 배선대에서 유도해, 씬이 재배치돼도 따라간다. 못 찾으면 현재 위치를 쓰되 경고를 남긴다.
        /// </summary>
        private Vector3 ResolveDefaultStart()
        {
            GameObject mat = GameObject.Find(SERVING_MAT_NAME);
            if (mat == null)
            {
                Debug.LogWarning(
                    $"[EvalRunner] {SERVING_MAT_NAME}을 찾지 못해 현재 위치에서 시작합니다 — " +
                    "롤아웃 간 초기 조건이 통제되지 않습니다.");
                return _policyRig.position;
            }

            Vector3 p = mat.transform.position;
            return new Vector3(p.x + START_OFFSET_FROM_MAT.x, _policyRig.position.y, p.z + START_OFFSET_FROM_MAT.y);
        }

        /// <summary>
        /// 조리 대기 타임아웃 순간의 배선 파이프라인 상태를 한 줄로 요약한다 (고장 진단 스냅샷).
        ///
        /// 매트 이동(`ServingCounterManager.AdvanceQueue`)의 발화 조건은
        /// "매트 비어 있음(`CurrentTray == null`) + 선두 자리 점유(`_placedTrays[0] != null`)" 둘뿐이다.
        /// 90초(현 45초)간 미발화했다면 둘 중 하나가 내내 거짓이었다는 뜻이므로,
        /// 그 순간의 매트 점유·자리 배열·스택·디스패처 상태를 찍으면 원인이 그대로 드러난다.
        /// 프로젝트 관례대로 본편 private 상태는 <see cref="ServeModeReflection"/>으로 읽는다.
        /// </summary>
        private string DescribeServingPipeline(int targetOrderNumber)
        {
            try
            {
                var sb = new System.Text.StringBuilder("[스냅샷] ");

                // ① 매트 점유 — 유령 CurrentTray가 남아 있으면 여기서 바로 보인다
                ServingMat mat = FindFirstObjectByType<ServingMat>(FindObjectsInactive.Include);
                if (mat != null)
                {
                    ServingTray current = mat.CurrentTray;
                    if (current == null)
                    {
                        sb.Append("매트=비어있음");
                    }
                    else
                    {
                        TrayOrderTag currentTag = current.GetComponent<TrayOrderTag>();
                        sb.Append($"매트={current.name}(No.{(currentTag != null ? currentTag.Number : -1)})");
                    }
                }
                else
                {
                    sb.Append("매트=미발견");
                }

                // ② 배치 자리 3칸 — 선두([0])가 비었는지, 타깃 트레이가 어디 있는지
                ServingCounterManager counter =
                    FindFirstObjectByType<ServingCounterManager>(FindObjectsInactive.Include);
                if (counter != null)
                {
                    var placed = ServeModeReflection.GetField<PickupableItem[]>(counter, "_placedTrays");
                    sb.Append(" | 자리=[");
                    for (int i = 0; i < placed.Length; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        if (placed[i] == null)
                        {
                            sb.Append("빈칸");
                            continue;
                        }
                        TrayOrderTag tag = placed[i].GetComponent<TrayOrderTag>();
                        sb.Append($"{placed[i].name}(No.{(tag != null ? tag.Number : -1)})");
                    }
                    sb.Append("]");

                    var stacked =
                        ServeModeReflection.GetField<System.Collections.Generic.List<PickupableItem>>(
                            counter, "_stackedTrays");
                    var pending =
                        ServeModeReflection.GetField<System.Collections.Generic.Queue<Order>>(
                            counter, "_pendingServeOrders");
                    var dispatcher = ServeModeReflection.GetField<Coroutine>(counter, "_dispatcher");
                    float matReadySince = ServeModeReflection.GetField<float>(counter, "_matReadySince");
                    sb.Append($" | 스택={stacked.Count} 대기열={pending.Count} " +
                              $"디스패처={(dispatcher != null ? "동작" : "정지")} " +
                              $"이동타이머={(matReadySince < 0f ? "미가동" : $"{Time.time - matReadySince:F1}s")}");
                }

                // ③ 타깃 트레이의 실제 위치 — 씬 어딘가에 존재는 하는지, 어디에 붙어 있는지
                TrayOrderTag[] tags = FindObjectsByType<TrayOrderTag>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
                bool found = false;
                foreach (TrayOrderTag tag in tags)
                {
                    if (tag.Number != targetOrderNumber)
                    {
                        continue;
                    }
                    found = true;
                    Transform parent = tag.transform.parent;
                    sb.Append($" | 타깃트레이={tag.name} 부모={(parent != null ? parent.name : "없음")} " +
                              $"위치={tag.transform.position:F1}");
                    break;
                }
                if (!found)
                {
                    sb.Append($" | 타깃트레이=번호 {targetOrderNumber} 태그 없음");
                }

                return sb.ToString();
            }
            catch (Exception ex)
            {
                // 진단 실패가 롤아웃 기록 자체를 막으면 안 된다 — 실패 사유만 남기고 계속 간다.
                return $"[스냅샷 실패: {ex.Message}]";
            }
        }

        /// <summary>
        /// 타깃 주문 번호가 붙은 트레이가 **배선대(빨간 매트) 위에** 올라와 있으면 반환한다 — 서빙 시작 신호다.
        ///
        /// 씬 전체에서 번호만 맞는 트레이를 찾으면 안 된다. 조리 전 트레이는 트레이 스테이션의
        /// 슬롯(`Counter/TrayStation/ServingTray_*`)에 놓여 있고, 그것까지 세면 음식이 나오기 전에
        /// 롤아웃이 시작된다 — 정확히 이전에 겪은 "빈 배선대" 문제의 재발이다.
        /// `ServingMat.CurrentTray`가 매트에 실제로 올라온 트레이를 알려주므로 그것만 본다.
        /// </summary>
        private static ServingTray FindReadyTray(int orderNumber)
        {
            ServingMat[] mats = FindObjectsByType<ServingMat>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (ServingMat mat in mats)
            {
                ServingTray tray = mat != null ? mat.CurrentTray : null;
                if (tray == null)
                {
                    continue;
                }

                TrayOrderTag tag = tray.GetComponent<TrayOrderTag>();
                if (tag != null && tag.Number == orderNumber)
                {
                    return tray;
                }
            }
            return null;
        }

        /// <summary>
        /// 정답 시각 힌트를 계산한다 — `TeleopEpisodeRecorder`의 판정 기하를 그대로 재현한다
        /// (조준점·뷰포트 경계·가림 레이캐스트·좌/중/우 임계값 0.4/0.6). 재현이 어긋나면
        /// oracle 진단이 학습 때의 힌트 의미와 다른 것을 넣게 되어 진단 자체가 무효가 된다.
        ///
        /// 단계 판정: 레코더는 `TeleopTaskTracker.CurrentStage`로 갈랐지만 평가에는 트래커가 없으므로
        /// (§5.4.3 A안) **"타깃 트레이를 아직 못 들었다 = 획득 단계"** 로 근사한다. 트레이를 들었다가
        /// 놓친 경우도 레코더처럼 손님 힌트를 유지한다(트래커의 lock이 그렇게 동작한다).
        /// </summary>
        private string ComputeOracleHint(
            Order target,
            ServingTray readyTray,
            AI_Movement movement,
            bool everHeldTargetTray)
        {
            if (_hintCamera == null)
            {
                return HINT_UNAVAILABLE;
            }

            // 획득 단계: 조준 대상 = 타깃 트레이(오프셋 0). 트레이가 사라졌으면 배선대로 물러선다.
            // 이후 단계: 조준 대상 = 타깃 손님(+2.0m).
            Transform hintTarget;
            float aimHeightOffset = 0f;
            bool holdingTargetNow = movement != null && IsTargetTray(movement.HeldItem, target.Number);

            if (!everHeldTargetTray && !holdingTargetNow)
            {
                hintTarget = readyTray != null
                    ? readyTray.transform
                    : GameObject.Find(SERVING_MAT_NAME)?.transform;
            }
            else
            {
                Customer customer = target.Customer;
                hintTarget = customer != null ? customer.transform : null;
                aimHeightOffset = CUSTOMER_HINT_AIM_HEIGHT;
            }

            if (hintTarget == null)
            {
                return HINT_NOT_VISIBLE;
            }

            // 이하 레코더 `TryEvaluateVisibleDirection`과 동일 연산.
            Vector3 targetPosition = hintTarget.position + Vector3.up * aimHeightOffset;
            Vector3 viewport = _hintCamera.WorldToViewportPoint(targetPosition);
            if (viewport.z <= 0f ||
                viewport.x < 0f || viewport.x > 1f ||
                viewport.y < 0f || viewport.y > 1f)
            {
                return HINT_NOT_VISIBLE;
            }

            Vector3 origin = _hintCamera.transform.position;
            Vector3 ray = targetPosition - origin;
            if (Physics.Raycast(
                    origin,
                    ray.normalized,
                    out RaycastHit hit,
                    ray.magnitude,
                    ~0,
                    QueryTriggerInteraction.Ignore) &&
                hit.transform != hintTarget &&
                !hit.transform.IsChildOf(hintTarget) &&
                !hintTarget.IsChildOf(hit.transform))
            {
                return HINT_NOT_VISIBLE;
            }

            return viewport.x < 0.4f
                ? "left"
                : viewport.x > 0.6f ? "right" : "center";
        }

        /// <summary>
        /// 손에 든 아이템이 타깃 주문 번호의 서빙 트레이인지 판정한다 —
        /// <see cref="ServingTray.TryServeFrom"/>이 서빙을 허용하는 유일한 손 상태다.
        /// </summary>
        private static bool IsTargetTray(PickupableItem held, int targetOrderNumber)
        {
            if (held == null)
            {
                return false;
            }

            // 트레이가 아니면(재료·완성 음식 등) 서빙 분기 자체에 들어가지 못한다.
            if (held.GetComponent<ServingTray>() == null)
            {
                return false;
            }

            TrayOrderTag tag = held.GetComponent<TrayOrderTag>();
            return tag != null && tag.Number == targetOrderNumber;
        }

        /// <summary>진행 중 주문 가운데 번호가 가장 작은 것을 타깃으로 삼는다(Random 비의존 결정론적 규칙).</summary>
        private Order PickTargetOrder()
        {
            Order best = null;
            foreach (Order order in OrderManager.Instance.ActiveOrders)
            {
                if (order == null || order.Customer == null)
                {
                    continue;
                }
                if (order.State != OrderState.Pending && order.State != OrderState.Cooking)
                {
                    continue;
                }
                if (best == null || order.Number < best.Number)
                {
                    best = order;
                }
            }
            return best;
        }

        private static string ResolveSeatName(Order order)
        {
            // 손님이 **배정받은** 좌석 이름을 기록한다. 실패해도 채점에는 영향이 없다.
            //
            // 이전 구현은 "손님과 가장 가까운 좌석"을 찾았는데, 타깃을 고르는 시점에 손님은 아직
            // 주문대 앞에 서 있어 매번 주문대에서 가장 가까운 좌석(Seat_04_West)이 나왔다.
            // 그 탓에 "시드가 좌석을 못 바꾼다"는 잘못된 결론을 냈다(2026-07-29).
            // 배정 좌석은 Customer의 private 필드라 프로젝트 관례대로 리플렉션으로 읽는다.
            Customer customer = order.Customer;
            if (customer == null)
            {
                return "unknown";
            }

            Seat assigned = ServeModeReflection.GetField<Seat>(customer, "_seat");
            if (assigned != null)
            {
                return assigned.name;
            }

            // 좌석 미배정(대기 줄) 손님은 위치 기준으로 물러선다 — 기록용이므로 근사치로 충분하다.

            Seat[] seats = FindObjectsByType<Seat>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Seat nearest = null;
            float bestSqr = float.PositiveInfinity;
            foreach (Seat seat in seats)
            {
                float sqr = (seat.transform.position - customer.transform.position).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    nearest = seat;
                }
            }
            return nearest != null ? nearest.name : "unknown";
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void HandleWrongServe(ServeModeWrongServeEvidence evidence)
        {
            _wrongServeObserved = true;
            _wrongServeDetail = evidence.ToString();
        }
    }
}
