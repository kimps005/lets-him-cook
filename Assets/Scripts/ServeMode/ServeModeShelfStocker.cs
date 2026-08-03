using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 창고 선반 재고 셔플 — 창고는 안 썰린 원물을 보관하며, 서빙 화면에서도
    /// 재료통과 비슷한 면적을 차지한다. 실제 플레이에서는 요리사가 원물을 계속 꺼내 가
    /// 칸이 비기도 하는데, 수집 화면이 늘 가득 차 있으면 정책이 그 배경을 상수로 외운다.
    /// 그래서 칸마다 독립적으로 0~최대 낱개 수를 뽑아 재고를 다시 맞춘다.
    ///
    /// 순서 주의: ShelfSlot.Start()는 씬에 놓인 시작 재고에서 자리표와 복제 원본을 잡고,
    /// 재고가 하나도 없으면 스스로 비활성화된다. 따라서 씬은 가득 찬 채로 두고 "Start가
    /// 끝난 다음 프레임"에 덜어내야 한다 — 그 순서는 기반 클래스가 보장한다.
    ///
    /// 본편 ShelfSlot은 수정하지 않는다 — 채우기는 공개 API(AddStock, 택배 입고가 쓰는
    /// 통로)를 쓰고, 덜어내기는 공개 API가 없어 자리 목록만 리플렉션으로 읽고 실물을 지운다.
    /// </summary>
    public class ServeModeShelfStocker : ServeModeStockShuffler
    {
        /// <summary>
        /// 모든 선반 칸의 재고를 칸마다 독립적으로 0~최대 낱개 수 사이 무작위로 다시 맞춘다.
        /// 개수를 직접 뽑으므로 소수점이 생기지 않는다 (항상 자연수).
        /// ShelfSlot.All의 순서는 계층 순서(OnEnable 등록 순)라 같은 씬에서 항상 같으므로,
        /// 같은 시드에서 같은 배치가 재현된다 (vla_spec §5.4).
        /// </summary>
        public override void Shuffle()
        {
            var summary = new StringBuilder();
            int slotCount = 0;
            foreach (ShelfSlot slot in ShelfSlot.All)
            {
                // 상한이 배타적이므로 +1 — 0개(텅 빈 칸)와 최대치(가득)가 모두 뽑힌다
                SetStock(slot, Random.Range(0, slot.MaxCount + 1));

                summary.Append(slotCount++ > 0 ? ", " : string.Empty);
                summary.Append($"{slot.IngredientName} {slot.Count}/{slot.MaxCount}");
            }
            Debug.Log($"[ServeModeShelfStocker] 창고 선반 {slotCount}칸 재고 셔플 (0~100%) — {summary}");
        }

        /// <summary>
        /// 한 칸의 재고를 목표 낱개 수에 맞춘다. 남으면 덜어내고, 모자라면 공개 입고 API로 채운다.
        /// </summary>
        private static void SetStock(ShelfSlot slot, int target)
        {
            // 위쪽(높은 y) 자리부터 덜어낸다 — 본편의 "각 줄은 위에서부터 꺼낸다" 규칙과 같은
            // 방향이라, 아래가 빈 채 위에만 남아 공중에 뜨는 배치가 생기지 않는다.
            // 자리표는 y 오름차순이므로 리스트 뒤에서부터 지우면 된다.
            var occupants = ServeModeReflection.GetField<List<PickupableItem>>(slot, "_occupants");
            for (int i = occupants.Count - 1; i >= 0 && slot.Count > target; i--)
            {
                if (occupants[i] == null)
                {
                    continue;
                }

                // Destroy 직후 Unity 래퍼가 즉시 null로 취급되어 slot.Count가 바로 줄어든다.
                // 자리 자체(자리표)는 남으므로 아래 AddStock이 같은 모양으로 복원할 수 있다.
                Destroy(occupants[i].gameObject);
                occupants[i] = null;
            }

            // 묶음 재료(양상추·피클)는 한 묶음이 최대 5개라 덜어내다 목표 아래로 내려갈 수 있다.
            // AddStock이 부분 묶음부터 채우고 남으면 새 묶음을 만들므로 목표에 정확히 수렴한다.
            int shortage = target - slot.Count;
            if (shortage > 0)
            {
                slot.AddStock(shortage);
            }
        }
    }
}
