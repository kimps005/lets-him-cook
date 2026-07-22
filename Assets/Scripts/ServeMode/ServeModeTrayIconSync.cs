using System.Collections.Generic;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 트레이 인벤토리 아이콘 동기화 — 트레이의 음식 적재 상태가 바뀌는 순간
    /// 아이콘 캐시에서 해당 트레이 항목을 지워, 다음 조회 때 현재 모습으로 재촬영되게 한다.
    /// (본편 ItemIconGenerator는 오브젝트별 최초 1회 촬영 후 영구 캐싱하는 구조인데,
    /// 인벤토리 UI가 매 프레임 GetIcon을 호출하므로 캐시 항목만 지우면 즉시 갱신된다 — 기존 코드 무수정)
    /// 결과: 빈 트레이는 빈 트레이로, 음식 실린 트레이는 그 메뉴가 담긴 모습으로 보인다.
    /// </summary>
    public class ServeModeTrayIconSync : MonoBehaviour
    {
        /// <summary>트레이 1개의 적재 상태 감시 기록.</summary>
        private class TrayRecord
        {
            public GameObject trayObject;
            public PickupableItem[] loadedItems; // 트레이의 적재 배열 참조 (재할당되지 않으므로 1회 캐싱)
            public bool lastHasFood;
        }

        private readonly List<TrayRecord> _records = new List<TrayRecord>();
        private Dictionary<GameObject, Texture2D> _iconCache;
        private bool _initialized;

        private void Update()
        {
            // 트레이 복제(TopUpTrays, Start 단계)가 끝난 뒤 수집해야 하므로 첫 Update에서 1회 초기화
            if (!_initialized)
            {
                Initialize();
                if (!_initialized)
                {
                    return;
                }
            }

            foreach (TrayRecord record in _records)
            {
                if (record.trayObject == null)
                {
                    continue;
                }

                // 적재 배열에 살아있는 음식이 하나라도 있는지 — 서빙/식사로 비워지면 상태가 바뀐다
                bool hasFood = false;
                foreach (PickupableItem item in record.loadedItems)
                {
                    if (item != null)
                    {
                        hasFood = true;
                        break;
                    }
                }

                if (hasFood != record.lastHasFood)
                {
                    record.lastHasFood = hasFood;
                    _iconCache.Remove(record.trayObject); // 다음 GetIcon 호출 때 현재 모습으로 재촬영된다
                }
            }
        }

        /// <summary>씬의 모든 트레이와 아이콘 캐시 참조를 수집한다. 실패 시 비활성화.</summary>
        private void Initialize()
        {
            try
            {
                _iconCache = ServeModeReflection.GetStaticField<Dictionary<GameObject, Texture2D>>(
                    typeof(Scripts.UI.ItemIconGenerator), "_iconCache");

                foreach (ServingTray tray in Object.FindObjectsByType<ServingTray>(FindObjectsSortMode.None))
                {
                    _records.Add(new TrayRecord
                    {
                        trayObject = tray.gameObject,
                        loadedItems = ServeModeReflection.GetField<PickupableItem[]>(tray, "_loadedItems"),
                        lastHasFood = false,
                    });
                }
                _initialized = true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[ServeModeTrayIconSync] 아이콘 캐시 접근 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
                enabled = false;
            }
        }
    }
}
