using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 재료통 재고 채우기 — 실전 플레이에서는 요리사가 재료를 입고해 두므로,
    /// 수집 화면에서도 주방 재료통이 채워져 있어야 데이터가 실전과 같아진다.
    /// 시작 시(그리고 매일 아침) 각 재료통을 무작위 수준(60~100%)으로 채워
    /// "영업 중 자연스러운 재고 상태"의 다양성을 데이터에 담는다.
    /// 본편 공개 API(IngredientBin.AddStock — 택배 입고가 쓰는 통로)만 사용한다 (기존 코드 무수정).
    /// </summary>
    public class ServeModeBinStocker : MonoBehaviour
    {
        [Header("재고 수준 (최대치 대비 비율)")]
        [Range(0f, 1f)]
        [SerializeField] private float _minFillRatio = 0.6f;

        [Range(0f, 1f)]
        [SerializeField] private float _maxFillRatio = 1f;

        private System.Collections.IEnumerator Start()
        {
            // IngredientBin.Start()가 초기화하면서 자식(재고 모형)을 전부 정리하므로,
            // 모든 Start가 끝난 "다음 프레임"에 입고해야 채운 재고가 지워지지 않는다
            yield return null;
            StockAllBins();

            // 매일 아침(다음날 전환) 입고 — 본편의 아침 택배 배달에 해당하는 연출
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted += StockAllBins;
            }
        }

        private void OnDestroy()
        {
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted -= StockAllBins;
            }
        }

        /// <summary>모든 재료통을 무작위 목표 수준까지 채운다 (이미 그 이상이면 유지).</summary>
        private void StockAllBins()
        {
            int stockedBins = 0;
            foreach (IngredientBin bin in Object.FindObjectsByType<IngredientBin>(FindObjectsSortMode.None))
            {
                int target = Mathf.RoundToInt(bin.MaxCount * Random.Range(_minFillRatio, _maxFillRatio));
                int shortage = target - bin.Count;
                if (shortage > 0)
                {
                    bin.AddStock(shortage);
                    stockedBins++;
                }
            }
            Debug.Log($"[ServeModeBinStocker] 재료통 {stockedBins}곳 입고 완료");
        }
    }
}
