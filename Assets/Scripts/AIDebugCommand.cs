using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// AI 명령을 키보드 없이 에디터에서 실행하는 디버그 도구.
    /// 인스펙터에 액션/대상 ID를 입력하고 컴포넌트 우클릭 → "실행 (Execute)"을 누르면
    /// AIExecutor.Do가 호출되고 결과(ActionResult)가 콘솔에 찍힌다.
    /// 서버 연동은 이 호출을 원격(JSON)으로 대신하는 것뿐이므로, 이것이 통합 완료의 기준 테스트다.
    /// </summary>
    [RequireComponent(typeof(AIExecutor))]
    public class AIDebugCommand : MonoBehaviour
    {
        [Tooltip("실행할 액션 (pick_up/put_down/move_to/cut/grill/fry/fill_drink/pack/assemble/load_tray/serve/take_tray/place_tray/return_tray)")]
        [SerializeField] private string _action = "grill";

        [Tooltip("대상 오브젝트 ID (예: patty, bin_cheese_sliced, grill) — serve 등 대상 없는 액션은 비워둔다")]
        [SerializeField] private string _objectId = "patty";

        private AIExecutor _executor;

        private void Awake()
        {
            _executor = GetComponent<AIExecutor>();
        }

        [ContextMenu("실행 (Execute)")]
        private void Execute()
        {
            if (_executor == null)
            {
                _executor = GetComponent<AIExecutor>();
            }

            ActionResult result = _executor.Do(_action, string.IsNullOrEmpty(_objectId) ? null : _objectId);
            Debug.Log("[AIDebugCommand] " + _action + "(" + _objectId + ") → " + result, this);
        }
    }
}
