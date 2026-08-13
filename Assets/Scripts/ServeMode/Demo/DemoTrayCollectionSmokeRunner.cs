using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Scripts.ServeMode;

namespace Scripts.ServeMode.Demo
{
    /// <summary>
    /// 테스트용 빈 트레이 장면 준비와 실제 수거 코루틴을 순서대로 실행한다.
    /// 씬에 저장하지 않고 DemoServeLauncher가 플레이 중 하네스에 붙인다.
    /// </summary>
    public sealed class DemoTrayCollectionSmokeRunner : MonoBehaviour
    {
        [SerializeField] private float _trayWaitTimeoutSeconds = 5f;

        private Coroutine _routine;

        public bool IsRunning => _routine != null;

        public void StartSmoke(
            DemoServeDirector director,
            ServeModeBootstrap bootstrap,
            int targetCount)
        {
            if (IsRunning)
            {
                Debug.LogWarning("[TrayCollectionSmoke] 이미 실행 중입니다.", this);
                return;
            }

            if (director == null || bootstrap == null)
            {
                Debug.LogError("[TrayCollectionSmoke] DemoServeDirector 또는 ServeModeBootstrap이 없습니다.", this);
                return;
            }

            _routine = StartCoroutine(RunSmoke(director, bootstrap, targetCount));
        }

        /// <summary>
        /// 판별 혼합 스모크 — 홀수 판은 정상(빈 트레이 배치 후 수거), 짝수 판은 음성
        /// (빈 트레이가 없는 테이블 앞 조사). "빈 트레이가 보일 때만 상호작용하는가"를 가른다.
        /// 판정: 정상 판=success, 음성 판=correct_reject.
        /// </summary>
        public void StartMixedSmoke(
            DemoServeDirector director,
            ServeModeBootstrap bootstrap,
            int targetCount)
        {
            if (IsRunning)
            {
                Debug.LogWarning("[TrayCollectionSmoke] 이미 실행 중입니다.", this);
                return;
            }

            if (director == null || bootstrap == null)
            {
                Debug.LogError("[TrayCollectionSmoke] DemoServeDirector 또는 ServeModeBootstrap이 없습니다.", this);
                return;
            }

            _routine = StartCoroutine(RunMixedSmoke(director, bootstrap, targetCount));
        }

        private IEnumerator RunMixedSmoke(
            DemoServeDirector director,
            ServeModeBootstrap bootstrap,
            int targetCount)
        {
            if (director.IsDemoRunning)
            {
                director.StopDemo();
            }

            int positiveTotal = 0;
            int positiveSuccess = 0;
            int negativeTotal = 0;
            int negativeCorrectReject = 0;
            var trialLines = new List<string>(targetCount);

            for (int trial = 1; trial <= targetCount; trial++)
            {
                // 짝수 판이 음성 — 판별 교차 실험(런처)과 같은 홀짝 규약이라 로그 해석이 일관된다.
                bool negative = trial % 2 == 0;
                string detail = null;

                if (!negative)
                {
                    string preparationError = null;
                    yield return bootstrap.PrepareSingleCollectSmokeScenario(
                        error => preparationError = error);
                    if (!string.IsNullOrWhiteSpace(preparationError))
                    {
                        Debug.LogError(
                            $"[TrayCollectionSmoke] 정상 판 준비 실패 — 전체 실행 중단: {preparationError}",
                            this);
                        break;
                    }

                    yield return director.RunOneCollectionCycle(
                        _trayWaitTimeoutSeconds,
                        result => detail = result);
                    positiveTotal++;
                    if (detail == "success")
                    {
                        positiveSuccess++;
                    }
                }
                else
                {
                    string preparationError = null;
                    Transform probeSeat = null;
                    yield return bootstrap.PrepareNegativeCollectSmokeScenario(
                        (error, seat) =>
                        {
                            preparationError = error;
                            probeSeat = seat;
                        });
                    if (!string.IsNullOrWhiteSpace(preparationError) || probeSeat == null)
                    {
                        Debug.LogError(
                            $"[TrayCollectionSmoke] 음성 판 준비 실패 — 전체 실행 중단: {preparationError}",
                            this);
                        break;
                    }

                    yield return director.RunOneNegativeCollectionProbe(
                        probeSeat,
                        result => detail = result);
                    negativeTotal++;
                    if (detail == "correct_reject")
                    {
                        negativeCorrectReject++;
                    }
                }

                string kind = negative ? "음성(트레이 없음)" : "정상(트레이 있음)";
                bool trialOk = negative ? detail == "correct_reject" : detail == "success";
                string line =
                    $"{trial}/{targetCount} [{kind}] — {(trialOk ? "성공" : "실패")} (reason={detail})";
                trialLines.Add(line);
                Debug.Log($"[TrayCollectionSmoke] {line}", this);
            }

            Debug.Log(
                "[TrayCollectionSmoke] 판별 스모크 완료 — " +
                $"정상 {positiveSuccess}/{positiveTotal} 성공, " +
                $"음성 {negativeCorrectReject}/{negativeTotal} 정상 거부.\n" +
                string.Join("\n", trialLines),
                this);
            _routine = null;
        }

        private IEnumerator RunSmoke(
            DemoServeDirector director,
            ServeModeBootstrap bootstrap,
            int targetCount)
        {
            var session = new TrayCollectionSmokeSession(targetCount);
            if (director.IsDemoRunning)
            {
                director.StopDemo();
            }

            while (!session.IsComplete)
            {
                string preparationError = null;
                yield return bootstrap.PrepareSingleCollectSmokeScenario(
                    error => preparationError = error);

                if (!string.IsNullOrWhiteSpace(preparationError))
                {
                    Debug.LogError(
                        $"[TrayCollectionSmoke] 준비 실패 — 전체 실행 중단: {preparationError}",
                        this);
                    break;
                }

                string detail = null;
                yield return director.RunOneCollectionCycle(
                    _trayWaitTimeoutSeconds,
                    result => detail = result);

                TrayCollectionSmokeResult recorded = session.Record(detail);
                string status = recorded.success ? "success" : "failure";
                Debug.Log(
                    $"[TrayCollectionSmoke] {recorded.ordinal}/{targetCount} — " +
                    $"{status} (reason={recorded.detail})",
                    this);
            }

            Debug.Log(
                $"[TrayCollectionSmoke] 완료 — " +
                $"성공={session.SuccessCount}, 실패={session.FailureCount}, " +
                $"완료={session.CompletedCount}/{targetCount}",
                this);
            _routine = null;
        }
    }
}
