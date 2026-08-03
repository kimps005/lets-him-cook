using AI.Teleop;
using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 재고 셔플러 공통 골격 — 재료통·창고 선반처럼 "화면에 보이는 재고"를
    /// 주기적으로 다시 뽑는 컴포넌트들의 생명주기 배선을 한곳에 모은다 (DRY).
    /// 파생 클래스는 Shuffle() 하나만 구현하고, "언제 다시 뽑을지"는 전부 여기서 정한다.
    /// 재추첨 시점: 시작 직후 / 에피소드 종료 직후 / 매일 아침
    /// (운영자 F6은 예외 — 부트스트랩이 녹화 상태를 확인한 뒤 직접 Shuffle을 호출한다).
    /// </summary>
    public abstract class ServeModeStockShuffler : MonoBehaviour
    {
        private TeleopEpisodeRecorder _recorder;

        /// <summary>이 셔플러가 담당하는 재고를 무작위로 다시 배치한다.</summary>
        public abstract void Shuffle();

        protected virtual System.Collections.IEnumerator Start()
        {
            // 본편 재고 컴포넌트의 Start()가 자리표·복제 원본을 잡고 자식을 정리하므로,
            // 모든 Start가 끝난 "다음 프레임"에 손대야 맞춰둔 재고가 지워지지 않는다.
            // 특히 창고 선반은 시작 재고가 하나도 없으면 스스로 비활성화되므로
            // (ShelfSlot.Start) 씬을 가득 찬 채로 두고 이 시점에 덜어내는 순서가 필수다.
            yield return null;
            Shuffle();

            // 매일 아침(다음날 전환) 재추첨 — 본편의 아침 택배 배달에 해당하는 연출
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted += Shuffle;
            }

            // 에피소드 경계마다 재추첨 — 레코더는 부트스트랩이 같은 오브젝트에 붙여 둔다
            _recorder = GetComponent<TeleopEpisodeRecorder>();
            if (_recorder != null)
            {
                _recorder.RecordingStateChanged += HandleRecordingStateChanged;
            }
        }

        protected virtual void OnDestroy()
        {
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted -= Shuffle;
            }
            if (_recorder != null)
            {
                _recorder.RecordingStateChanged -= HandleRecordingStateChanged;
            }
        }

        /// <summary>
        /// 에피소드가 "끝난" 직후에만 재추첨한다. 시작 시점에 바꾸면 캡처 첫 프레임에
        /// 재고가 튀는 장면이 섞이므로, 다음 수집 시작까지 상태가 안정될 시간을 준다.
        /// </summary>
        private void HandleRecordingStateChanged(bool isRecording, string detail)
        {
            if (!isRecording)
            {
                Shuffle();
            }
        }
    }
}
