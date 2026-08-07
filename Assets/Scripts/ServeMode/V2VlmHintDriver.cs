using System;
using Scripts.VLA;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// V2 트랙 VLM 힌트 드라이버 (plan_v2_track §4.2) — 상태 기계 없음, 전이 없음.
    /// 주기적으로 VLM에 타깃 손님의 화면 방향을 물어 **마지막 답을 캐시**한다. 호출자
    /// (DemoServeDirector)가 캐시를 `serve customer N VISUAL_HINT={방향}` 지시문에 합성한다.
    ///
    /// 게이트 ②(plan §5.1): 요청을 발사한 순간의 oracle 방향을 스냅샷해 응답과 비교한다.
    /// 학습 라벨은 기하 판정(oracle과 동일 연산)으로 만들어졌으므로, 이 일치율이 낮으면
    /// 모델이 분포 밖 신호를 받고 있다는 뜻이다 — 창 길이·재시도가 아니라 프롬프트를 고쳐야 한다(§5.2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class V2VlmHintDriver : MonoBehaviour
    {
        [SerializeField] private QwenVlmFsmClient _vlm;

        private int _targetOrderNumber = -1;
        private Func<string> _oracleProbe;
        private int _rolloutGeneration;
        private float _nextRequestAt;

        /// <summary>마지막으로 도착한 VLM 방향(left/center/right/not_visible). 첫 판정 전에는 null.</summary>
        public string LastDirection { get; private set; }

        public bool HasDirection => LastDirection != null;

        /// <summary>이번 시도에서 성공적으로 도착한 판정 수.</summary>
        public int JudgedCount { get; private set; }

        /// <summary>판정 중 요청 시점 oracle 방향과 일치한 수 — 게이트 ②의 핵심 지표.</summary>
        public int AgreedCount { get; private set; }

        public int FailureCount { get; private set; }

        public bool HasFatalVlmError => _vlm != null && _vlm.HasFatalConfigurationError;

        /// <summary>지연·토큰 등 누적 계측을 로그에 남길 때 쓰는 클라이언트 참조.</summary>
        public QwenVlmFsmClient Vlm => _vlm;

        public void Configure(QwenVlmFsmClient vlm)
        {
            _vlm = vlm;
        }

        /// <summary>
        /// 시도 1회의 판정 세션을 연다. <paramref name="oracleProbe"/>는 호출 순간의 정답 방향을
        /// 돌려줘야 한다 — 일치율은 응답 도착 시점이 아니라 **요청(캡처) 시점** 기준이라야 공정하다.
        /// </summary>
        public bool TryBeginRollout(int targetOrderNumber, Func<string> oracleProbe, out string error)
        {
            if (_vlm == null)
            {
                error = "QwenVlmFsmClient 미연결";
                return false;
            }
            if (targetOrderNumber <= 0)
            {
                error = $"타깃 주문 번호가 유효하지 않습니다: {targetOrderNumber}";
                return false;
            }

            _vlm.ReloadConfiguration();
            if (!_vlm.IsConfigured)
            {
                error = _vlm.ConfigurationError;
                return false;
            }

            // 메트릭은 리셋하지 않는다(ResetSession(false)) — 토큰·요청 누계가 배치 전체의
            // 소진량 파악(plan §5.1 게이트 ③)에 쓰인다. 시도별 지표는 아래 카운터가 담당한다.
            _rolloutGeneration++;
            _vlm.ResetSession();
            _targetOrderNumber = targetOrderNumber;
            _oracleProbe = oracleProbe;
            LastDirection = null;
            JudgedCount = 0;
            AgreedCount = 0;
            FailureCount = 0;
            _nextRequestAt = Time.unscaledTime;
            error = string.Empty;
            return true;
        }

        /// <summary>매 프레임 호출 — 주기 도달 + 유휴 상태면 방향 질의를 1건 보낸다.</summary>
        public void Tick()
        {
            if (_vlm == null || _targetOrderNumber <= 0 || _vlm.IsRequestInFlight ||
                Time.unscaledTime < _nextRequestAt)
            {
                return;
            }

            int generation = _rolloutGeneration;
            string oracleAtRequest = _oracleProbe?.Invoke();
            if (_vlm.TryRequestDirectionDecision(_targetOrderNumber, result =>
                {
                    // 시도가 끝난 뒤 도착한 이전 세대의 응답은 캐시를 오염시키면 안 된다.
                    if (generation != _rolloutGeneration)
                    {
                        return;
                    }
                    if (!result.Success)
                    {
                        FailureCount++;
                        return;
                    }
                    LastDirection = result.Direction;
                    JudgedCount++;
                    if (oracleAtRequest == result.Direction)
                    {
                        AgreedCount++;
                    }
                }))
            {
                _nextRequestAt = Time.unscaledTime + _vlm.RequestIntervalSeconds;
            }
        }

        public void EndRollout()
        {
            _rolloutGeneration++;
            _vlm?.ResetSession();
            _targetOrderNumber = -1;
            _oracleProbe = null;
        }
    }
}
