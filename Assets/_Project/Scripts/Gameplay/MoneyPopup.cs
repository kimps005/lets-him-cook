using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 손님 결제 순간 트레이 위에 떠오르는 "+$N" 월드 텍스트 연출.
    /// 위로 떠오르며 서서히 투명해지다 스스로 파괴된다. Show()로만 생성한다.
    /// </summary>
    public class MoneyPopup : MonoBehaviour
    {
        private const float LIFETIME_SECONDS = 1.4f;
        private const float RISE_SPEED = 0.45f;

        private TextMesh _text;
        private float _age;

        /// <summary>지정 위치에 "+$amount" 팝업을 생성한다.</summary>
        public static void Show(Vector3 position, int amount)
        {
            var popupGo = new GameObject("MoneyPopup");
            popupGo.transform.position = position;

            // 프로젝트의 다른 런타임 UI와 동일하게 내장 폰트로 TextMesh를 조립한다
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            TextMesh text = popupGo.AddComponent<TextMesh>();
            text.text = $"+${amount}";
            text.font = font;
            text.fontSize = 48;
            text.characterSize = 0.045f;
            text.fontStyle = FontStyle.Bold;
            text.anchor = TextAnchor.MiddleCenter;
            text.color = new Color(0.4f, 0.95f, 0.45f); // 수입 — 초록
            popupGo.GetComponent<MeshRenderer>().material = font.material;

            MoneyPopup popup = popupGo.AddComponent<MoneyPopup>();
            popup._text = text;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= LIFETIME_SECONDS)
            {
                Destroy(gameObject);
                return;
            }

            // 위로 떠오르며 수명 비율만큼 투명해진다
            transform.position += Vector3.up * (RISE_SPEED * Time.deltaTime);
            Color color = _text.color;
            color.a = 1f - _age / LIFETIME_SECONDS;
            _text.color = color;

            // 항상 카메라를 향하도록 빌보드 회전
            Camera mainCamera = Camera.main;
            if (mainCamera != null)
            {
                transform.rotation = Quaternion.LookRotation(transform.position - mainCamera.transform.position);
            }
        }
    }
}
