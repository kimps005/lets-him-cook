using System.Collections;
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
