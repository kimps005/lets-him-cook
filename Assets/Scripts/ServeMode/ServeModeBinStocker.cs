using System.Text;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 재료통 재고 셔플 — 실전 플레이에서는 요리사가 재료를 계속 꺼내 쓰므로
    /// 재료통의 수량과 쌓인 높이가 쉼 없이 변한다. 수집 화면의 재고가 늘 같으면 정책이
    /// 그 배경을 상수로 외우게 되어, 재고가 변하는 실제 플레이에서 분포 밖 입력을 만난다.
    /// 그래서 통마다 독립적으로 0~100%를 뽑아 재고를 다시 맞춘다 — 텅 빈 통과 가득 찬 통이
    /// 섞이면서 배경 다양성이 데이터에 담긴다.
    /// 재추첨 시점: 시작 시 / 에피소드 종료 직후 / 매일 아침 / 운영자 F6.
    /// 본편 코드는 수정하지 않는다 — 채우기는 공개 API(AddStock, 택배 입고가 쓰는 통로)를
    /// 쓰고, 덜어내기는 공개 API가 없어 ServeModeReflection으로 private을 호출한다.
    /// </summary>
    public class ServeModeBinStocker : ServeModeStockShuffler
    {
        /// <summary>
        /// 모든 재료통의 재고를 통마다 독립적으로 0~최대치 사이 무작위 개수로 다시 맞춘다.
        /// 비율이 아니라 개수를 직접 뽑으므로 소수점이 생기지 않는다 (항상 자연수).
        /// 탐색 순서를 InstanceID로 고정해 같은 시드에서 같은 배치가 재현되게 한다
        /// (vla_spec §5.4 — 에피소드 무작위는 전부 UnityEngine.Random 전역이어야 한다).
        /// </summary>
        public override void Shuffle()
        {
            var summary = new StringBuilder();
            int binCount = 0;
            foreach (IngredientBin bin in Object.FindObjectsByType<IngredientBin>(FindObjectsSortMode.InstanceID))
            {
                // 상한이 배타적이므로 +1 — 0개(텅 빔)와 최대치(가득)가 모두 뽑힌다
                int target = Random.Range(0, bin.MaxCount + 1);
                SetStock(bin, target);

                summary.Append(binCount++ > 0 ? ", " : string.Empty);
                summary.Append($"{bin.DisplayName} {target}/{bin.MaxCount}");
            }
            Debug.Log($"[ServeModeBinStocker] 재료통 {binCount}곳 재고 셔플 (0~100%) — {summary}");
        }

        /// <summary>
        /// 한 통의 재고를 목표 개수에 맞춘다. 모자라면 공개 입고 API로 채우고, 남으면
        /// 낱개씩 덜어낸다 — 덜어내기는 초과 수납분부터 소진하고 앞줄 위에서 빼며
        /// 빈 줄 당김(CompactRows)까지 본편 로직이 처리하므로 직접 계산하지 않는다.
        /// </summary>
        private static void SetStock(IngredientBin bin, int target)
        {
            int delta = target - bin.Count;
            if (delta > 0)
            {
                bin.AddStock(delta);
                return;
            }

            for (int i = 0; i < -delta; i++)
            {
                ServeModeReflection.Invoke(bin, "RemoveTopStockVisual");
            }
        }
    }
}
