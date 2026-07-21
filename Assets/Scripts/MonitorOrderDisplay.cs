using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 배선대 모니터(SI_Prop_Monitor_02) 스크린에 배선대 위 트레이의 주문 번호를 띄운다.
    /// - ServingMat이 트레이가 올라오는 순간 Show(번호), 집어가는 순간 Clear()를 호출한다.
    /// - 텍스트(TextMesh)는 Awake에서 스크린 자식으로 생성한다 — 위치/크기는 인스펙터 값으로 조정.
    /// 씬에 1개만 존재한다고 가정한다 (OrderManager와 동일한 싱글턴 규약).
    /// </summary>
    public class MonitorOrderDisplay : MonoBehaviour
    {
        /// <summary>씬 어디서나 접근하는 싱글턴 인스턴스.</summary>
        public static MonitorOrderDisplay Instance { get; private set; }

        [Header("표시 설정")]
        [Tooltip("모니터 기준 텍스트 로컬 위치 — 스크린 면에서 3cm 앞, 면과 평행하게 올려 가로·세로 정중앙에 맞춘 값")]
        [SerializeField] private Vector3 _textLocalPosition = new Vector3(0f, 0.63f, 0.0148f);

        [Tooltip("텍스트 로컬 회전 — 스크린 면의 기울기(아래로 약 22.4°)와 일치시킨 값")]
        [SerializeField] private Vector3 _textLocalEuler = new Vector3(337.56f, 180f, 0f);

        [Tooltip("글자 크기 (모니터 스케일이 곱해진 최종 크기로 보인다)")]
        [SerializeField] private float _characterSize = 0.09f;

        [SerializeField] private Color _textColor = new Color(0.35f, 1f, 0.45f);

        private TextMesh _text;

        private void Awake()
        {
            // 싱글턴 중복 생성 방어
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[MonitorOrderDisplay] 중복 인스턴스를 무시합니다.", this);
                return;
            }
            Instance = this;

            CreateText();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>스크린 표면에 번호 표시용 TextMesh를 생성한다. (IngredientBin 라벨과 동일 규약)</summary>
        private void CreateText()
        {
            var textObject = new GameObject("OrderNumberText");
            textObject.transform.SetParent(transform, false);
            textObject.transform.localPosition = _textLocalPosition;
            textObject.transform.localRotation = Quaternion.Euler(_textLocalEuler);

            _text = textObject.AddComponent<TextMesh>();
            _text.text = "";
            _text.characterSize = _characterSize;
            _text.fontSize = 64;
            _text.anchor = TextAnchor.MiddleCenter;
            _text.alignment = TextAlignment.Center;
            _text.color = _textColor;

            // 한글/숫자 표시용 OS 폰트(맑은 고딕) — 실패 시 기본 폰트로 폴백 (IngredientBin과 동일)
            Font koreanFont = Font.CreateDynamicFontFromOSFont("Malgun Gothic", 64);
            if (koreanFont != null)
            {
                _text.font = koreanFont;
                textObject.GetComponent<MeshRenderer>().material = koreanFont.material;
            }
        }

        /// <summary>스크린에 주문 번호를 표시한다. 번호가 없으면(NUMBER_NONE) 지운다.</summary>
        public void Show(int orderNumber)
        {
            if (_text == null)
            {
                return;
            }

            _text.text = orderNumber >= 0 ? orderNumber.ToString() : "";
        }

        /// <summary>스크린 표시를 지운다 (트레이가 배선대를 떠났을 때).</summary>
        public void Clear()
        {
            Show(-1);
        }
    }
}
