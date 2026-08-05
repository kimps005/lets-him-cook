using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 화면 상단 중앙에 잠깐 떠 있다 사라지는 안내 토스트 (코드 조립 — 프로젝트 UI 공통 규약).
    /// 펫 배고픔 알림, 창문 시공 안내 등 "지금 일어난 일"을 짧게 알리는 용도로,
    /// 어디서든 ScreenToast.Show("문구")로 호출한다. 여러 개가 겹치면 아래로 쌓인다.
    /// </summary>
    public class ScreenToast : MonoBehaviour
    {
        private const float SHOW_SECONDS = 3f;
        private const float FADE_SECONDS = 0.5f;
        private const float ROW_HEIGHT = 46f;

        private static ScreenToast _instance;

        private Canvas _canvas;
        private Font _font;
        private readonly List<RectTransform> _rows = new List<RectTransform>();

        /// <summary>토스트 한 줄을 띄운다. 씬 어디서든 호출 가능하다.</summary>
        public static void Show(string message)
        {
            if (_instance == null)
            {
                var go = new GameObject("ScreenToast");
                _instance = go.AddComponent<ScreenToast>();
            }
            _instance.ShowInternal(message);
        }

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 800; // 일반 HUD 위, 암전(999)·정산서(1000) 아래

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void ShowInternal(string message)
        {
            // 죽은(사라진) 줄을 정리한 뒤 새 줄의 세로 자리를 정한다
            _rows.RemoveAll(row => row == null);

            var rowGo = new GameObject("Toast");
            var row = rowGo.AddComponent<RectTransform>();
            row.SetParent(_canvas.transform, false);
            row.anchorMin = new Vector2(0.5f, 1f);
            row.anchorMax = new Vector2(0.5f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.anchoredPosition = new Vector2(0f, -110f - _rows.Count * (ROW_HEIGHT + 8f));
            row.sizeDelta = new Vector2(640f, ROW_HEIGHT);

            Image background = rowGo.AddComponent<Image>();
            background.color = new Color(0.1f, 0.11f, 0.14f, 0.85f);
            background.raycastTarget = false;

            var textGo = new GameObject("Text");
            var textRect = textGo.AddComponent<RectTransform>();
            textRect.SetParent(row, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.sizeDelta = Vector2.zero;
            Text text = textGo.AddComponent<Text>();
            text.font = _font;
            text.text = message;
            text.fontSize = 26;
            text.fontStyle = FontStyle.Bold;
            text.color = new Color(0.96f, 0.94f, 0.9f);
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            // 한글 줄 높이가 박스를 넘으면 통째로 잘리므로 넘침을 허용한다 (프로젝트 공통 처리)
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;

            _rows.Add(row);
            StartCoroutine(FadeOutAndRemove(row, background, text));
        }

        private IEnumerator FadeOutAndRemove(RectTransform row, Image background, Text text)
        {
            yield return new WaitForSeconds(SHOW_SECONDS);

            float elapsed = 0f;
            Color backgroundColor = background.color;
            Color textColor = text.color;
            while (elapsed < FADE_SECONDS && row != null)
            {
                elapsed += Time.deltaTime;
                float alpha = 1f - Mathf.Clamp01(elapsed / FADE_SECONDS);
                background.color = new Color(backgroundColor.r, backgroundColor.g, backgroundColor.b, backgroundColor.a * alpha);
                text.color = new Color(textColor.r, textColor.g, textColor.b, alpha);
                yield return null;
            }

            if (row != null)
            {
                _rows.Remove(row);
                Destroy(row.gameObject);
            }
        }
    }
}
