using Scripts;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 화면 중앙 십자 에임 바로 아래에 "지금 무슨 키를 누르면 무엇이 되는지"를 띄우는 안내 UI.
    /// 매 프레임 카메라 중앙 레이로 조준 대상을 찾아, 대상의 종류에 맞는 문구 하나만 보여준다.
    /// (근처 대상 전부에 월드 라벨을 띄우는 방식은 화면이 복잡해지고 매 프레임 전체 탐색이 필요해 제외)
    ///
    /// 대상 판별 우선순위는 실제 F키 처리 순서(Player_ItemPickup → 설비 스크립트)와 같게 맞춘다 —
    /// 안내와 실제 동작이 어긋나면 없느니만 못하기 때문이다.
    /// 캔버스는 프로젝트 공통 규약대로 코드로 조립한다.
    /// </summary>
    public class InteractionPromptUI : MonoBehaviour
    {
        [Tooltip("조준 레이 사거리 — 스테이션들의 _aimRayDistance와 같은 값")]
        [SerializeField] private float _aimRayDistance = 8f;

        [Tooltip("이 수평 거리 안이어야 안내를 띄운다 — 스테이션 상호작용 반경과 대략 같은 값")]
        [SerializeField] private float _promptRange = 3f;

        // 설비 ID(InteractableId) → 안내 문구. 재료통(bin_*)은 접두사로 따로 처리한다
        private static readonly (string id, string prompt)[] STATION_PROMPTS =
        {
            (InteractionSystem.ID_CUTTING_BOARD, "[F] 도마에 올려 썰기"),
            (InteractionSystem.ID_GRILL, "[F] 그릴에 올려 굽기"),
            (InteractionSystem.ID_FRYER, "[F] 튀김기에 넣어 튀기기"),
            (InteractionSystem.ID_SODA_DISPENSER, "[F] 컵에 음료 채우기"),
            (InteractionSystem.ID_HEATER, "[F] 히터에 올리기 / 포장하기"),
            (InteractionSystem.ID_ASSEMBLY_TABLE, "[F] 조립대에 재료 쌓기"),
            (InteractionSystem.ID_TRAY_STATION, "[F] 트레이 꺼내기 / 놓기"),
        };

        private Player_ItemPickup _itemPickup;
        private UnityEngine.Camera _camera;
        private Home_Entrance _home;
        private Text _promptText;
        private Image _background;

        private void Awake()
        {
            BuildCanvas();
        }

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
            _home = FindFirstObjectByType<Home_Entrance>();
        }

        private void Update()
        {
            string prompt = ResolvePrompt();
            bool visible = !string.IsNullOrEmpty(prompt);

            // SetActive는 비용이 있으므로 상태가 바뀔 때만 호출한다 (CustomerStatusUI와 동일 규약)
            if (_promptText.gameObject.activeSelf != visible)
            {
                _promptText.gameObject.SetActive(visible);
                _background.gameObject.SetActive(visible);
            }

            if (visible && _promptText.text != prompt)
            {
                _promptText.text = prompt;
                // 글자 수에 맞춰 배경 폭을 조절한다 (짧은 문구에 넓은 띠가 남지 않게)
                _background.rectTransform.sizeDelta = new Vector2(_promptText.preferredWidth + 44f, 44f);
            }
        }

        /// <summary>
        /// 지금 조준 중인 대상의 안내 문구를 고른다. 띄울 것이 없으면 null.
        /// 조작이 잠긴 상황(설정창·레시피 북·재료 신청 창)에서는 아무것도 띄우지 않는다.
        /// </summary>
        private string ResolvePrompt()
        {
            if (_camera == null || _itemPickup == null ||
                KeyBindings.GameplayInputLocked || RecipeBookUI.IsBookOpen ||
                (SupplyKiosk.Instance != null && SupplyKiosk.Instance.IsOrderUiOpen))
            {
                return null;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            // 사료는 가구 설치 대상이 아닌 F 소모품이다. 그릇이 줍기 후보여도 급식 안내를 우선한다.
            PickupableItem held = _itemPickup.IsHoldingItem
                ? _itemPickup.GetItemInSlot(_itemPickup.HeldSlotIndex)
                : null;
            PickupableItem aimedItem = hit.collider.GetComponentInParent<PickupableItem>();
            if (held != null && held.name.StartsWith(RoomDecor.PET_FOOD_NAME)
                && !held.name.StartsWith(RoomDecor.FOOD_BOWL_PREFIX)
                && aimedItem != null && aimedItem.name.StartsWith(RoomDecor.FOOD_BOWL_PREFIX))
            {
                return "[F] 사료 그릇에 밥 주기";
            }

            if (_home != null && _home.IsInRoom && _home.IsRoomDoor(hit.collider))
            {
                return "[F] 집 밖으로 나가기";
            }

            // ① 줍기 후보가 있으면 F는 줍기 몫이다 — 실제 처리 순서(Player_ItemPickup이 선점)와 일치시킨다
            if (_itemPickup.CurrentPickupCandidate != null)
            {
                return "[F] 줍기";
            }

            // 조준 지점이 상호작용 가능한 거리 안인지 — 스테이션들과 같은 수평 거리 규약
            Vector3 toPlayer = _itemPickup.transform.position - hit.point;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > _promptRange * _promptRange)
            {
                return null;
            }

            return ResolveByComponent(hit.collider);
        }

        /// <summary>조준한 콜라이더에 붙은 컴포넌트로 안내 문구를 정한다.</summary>
        private string ResolveByComponent(Collider aimed)
        {
            if (aimed.GetComponentInParent<SupplyKiosk>() != null)
            {
                return "[F] 재료 신청하기";
            }

            Home_Entrance home = aimed.GetComponentInParent<Home_Entrance>();
            if (home != null && !home.IsInRoom)
            {
                return "[F] 집 들어가기";
            }

            if (aimed.GetComponentInParent<DeliveryBox>() != null)
            {
                return "[F] 택배 상자 들기";
            }

            if (aimed.GetComponentInParent<TrashBin>() != null)
            {
                return _itemPickup.IsHoldingItem ? "[Q] 쓰레기통에 버리기" : null;
            }

            if (aimed.GetComponentInParent<ServingMat>() != null)
            {
                return _itemPickup.IsHoldingItem ? "[F] 빨간 배선대에 올려 AI 직원에게 전달" : null;
            }

            // 번호표: 배선대에 오르기 전(잠기지 않은) 트레이만 번호를 고칠 수 있다
            TrayOrderTag trayTag = aimed.GetComponentInParent<TrayOrderTag>();
            if (trayTag != null && !trayTag.IsLocked)
            {
                return _itemPickup.IsHoldingItem ? "[F] 트레이에 올리기" : "[E] 주문 번호 입력";
            }

            InteractableId station = aimed.GetComponentInParent<InteractableId>();
            if (station == null)
            {
                return null;
            }

            // 재료통은 개수가 많고 ID가 재료마다 달라(bin_*) 접두사로 한 번에 처리한다
            if (station.GetComponent<IngredientBin>() != null)
            {
                return _itemPickup.IsHoldingItem ? "[F] 재료 보관함에 넣기" : "[F] 재료 꺼내기";
            }

            foreach ((string id, string prompt) in STATION_PROMPTS)
            {
                if (station.Id == id)
                {
                    return prompt;
                }
            }

            return null;
        }

        /// <summary>십자 에임 아래 안내 띠(어두운 배경 + 흰 글자)를 코드로 조립한다.</summary>
        private void BuildCanvas()
        {
            var canvasGo = new GameObject("InteractionPromptCanvas");
            canvasGo.transform.SetParent(transform, false);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 501; // 십자 에임(500) 바로 위, 안내 토스트(800) 아래

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var canvasRect = canvasGo.GetComponent<RectTransform>();

            var backgroundGo = new GameObject("PromptBackground");
            _background = backgroundGo.AddComponent<Image>();
            _background.color = new Color(0.08f, 0.09f, 0.12f, 0.72f);
            _background.raycastTarget = false;
            SetCenterAnchored(_background.rectTransform, canvasRect, new Vector2(320f, 44f));

            var textGo = new GameObject("PromptText");
            _promptText = textGo.AddComponent<Text>();
            _promptText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _promptText.fontSize = 26;
            _promptText.fontStyle = FontStyle.Bold;
            _promptText.color = new Color(1f, 0.95f, 0.82f);
            _promptText.alignment = TextAnchor.MiddleCenter;
            _promptText.raycastTarget = false;
            // 한글 줄 높이가 박스를 넘으면 통째로 잘리므로 넘침을 허용한다 (프로젝트 공통 처리)
            _promptText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _promptText.verticalOverflow = VerticalWrapMode.Overflow;
            SetCenterAnchored(_promptText.rectTransform, canvasRect, new Vector2(900f, 44f));

            backgroundGo.SetActive(false);
            textGo.SetActive(false);
        }

        /// <summary>화면 중앙에서 살짝 아래(십자 에임에 겹치지 않는 높이)에 고정한다.</summary>
        private static void SetCenterAnchored(RectTransform rect, RectTransform parent, Vector2 size)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, -70f);
            rect.sizeDelta = size;
        }
    }
}
