using UnityEngine;
using UnityEngine.UI;

namespace Scripts.UI
{
    /// <summary>
    /// 화면 정중앙에 작은 십자(+) 에임을 표시하는 스크립트.
    /// 프리팹/씬 수정 없이 부착만으로 동작하도록 캔버스와 십자 바 2개를 코드로 조립한다.
    /// 줍기 조준(Player_ItemPickup의 화면 중앙 레이캐스트)의 시각적 기준점 역할을 한다.
    /// </summary>
    public class Crosshair_UI : MonoBehaviour
    {
        [Header("십자 에임 설정")]
        [SerializeField] private float _armLength = 18f;   // 십자 전체 길이(px)
        [SerializeField] private float _thickness = 3f;    // 십자 두께(px)
        [SerializeField] private Color _color = new Color(1f, 1f, 1f, 0.9f);

        private GameObject _canvasObject;

        private void Awake()
        {
            // 페이드 오버레이(sortingOrder 999)보다는 아래, 일반 HUD보다는 위에 오도록 설정
            _canvasObject = new GameObject("CrosshairCanvas");
            _canvasObject.transform.SetParent(transform, false);
            var canvas = _canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;

            CreateBar(_canvasObject.transform, new Vector2(_armLength, _thickness)); // 가로 바
            CreateBar(_canvasObject.transform, new Vector2(_thickness, _armLength)); // 세로 바
        }

        /// <summary>십자 에임 표시/숨김. 설정창 등 커서가 풀리는 UI가 열릴 때 숨기는 용도.</summary>
        public void SetVisible(bool visible)
        {
            if (_canvasObject != null)
            {
                _canvasObject.SetActive(visible);
            }
        }

        /// <summary>화면 중앙에 고정된 단색 바(Image) 하나를 만든다. 어두운 그림자를 넣어 밝은 배경에서도 보이게 한다.</summary>
        private void CreateBar(Transform parent, Vector2 size)
        {
            var barObject = new GameObject("CrosshairBar");
            barObject.transform.SetParent(parent, false);

            var image = barObject.AddComponent<Image>();
            image.color = _color;
            image.raycastTarget = false; // 마우스 이벤트를 가로채지 않도록

            var shadow = barObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(1f, -1f);

            var rect = barObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }
    }
}
