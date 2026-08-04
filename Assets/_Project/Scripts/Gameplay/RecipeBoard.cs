using Data;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 주방 벽면에 버거 레시피(재료 쌓는 순서)를 표시하는 안내판.
    /// Canvas 없이 3D TextMesh로만 구성하며(재료통 라벨과 동일 방식),
    /// 내용을 메뉴 ScriptableObject에서 생성하므로 레시피가 바뀌면 자동으로 동기화된다.
    /// </summary>
    public class RecipeBoard : MonoBehaviour
    {
        [Header("표시할 메뉴 (버거 6종)")]
        [SerializeField] private MenuItemData[] _burgerMenus;

        [Header("레이아웃")]
        [Tooltip("배경판 크기 (가로 x 세로, m)")]
        [SerializeField] private Vector2 _boardSize = new Vector2(4.2f, 2.6f);

        [Header("색상")]
        [SerializeField] private Color _boardColor = new Color(0.13f, 0.16f, 0.14f);      // 칠판풍 짙은 색
        [SerializeField] private Color _titleColor = new Color(1f, 0.85f, 0.4f);          // 노란 제목
        [SerializeField] private Color _nameColor = new Color(1f, 0.85f, 0.4f);           // 메뉴 이름 강조
        [SerializeField] private Color _ingredientsColor = Color.white;                   // 재료 나열

        private Font _koreanFont;

        private void Start()
        {
            // 방어적 검증: 표시할 메뉴가 없으면 안내판을 만들 수 없으므로 경고 후 비활성화한다
            if (_burgerMenus == null || _burgerMenus.Length == 0)
            {
                Debug.LogWarning("[RecipeBoard] 표시할 메뉴가 비어 있어 비활성화합니다.", this);
                enabled = false;
                return;
            }

            // 한글 표시를 위해 OS 폰트(맑은 고딕)를 1회만 생성해 모든 텍스트가 공유한다 (재료통 라벨과 동일 규약)
            _koreanFont = Font.CreateDynamicFontFromOSFont("Malgun Gothic", 64);

            CreateBackground();
            CreateText("Title", new Vector3(0f, _boardSize.y * 0.5f - 0.28f, 0f), "🍔 햄버거 레시피 (아래→위)", 0.055f, _titleColor);
            CreateRecipeEntries();
        }

        /// <summary>레시피 글자가 벽 색에 묻히지 않도록 뒤에 깔리는 짙은 배경판을 만든다.</summary>
        private void CreateBackground()
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Background";
            Destroy(quad.GetComponent<Collider>()); // 안내판이 조준/충돌에 걸리지 않게 한다
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = new Vector3(0f, 0f, 0.02f); // 텍스트보다 살짝 뒤(벽 쪽)
            quad.transform.localScale = new Vector3(_boardSize.x, _boardSize.y, 1f);

            Renderer quadRenderer = quad.GetComponent<Renderer>();
            quadRenderer.material = new Material(Shader.Find("Standard"));
            quadRenderer.material.color = _boardColor;
        }

        /// <summary>
        /// 메뉴당 한 줄씩 위에서 아래로 배치한다.
        /// 이름은 이름 열의 오른쪽 끝에, 재료는 재료 열의 왼쪽 시작점에 정렬해
        /// 모든 줄의 세로 칸이 딱 맞게 만든다.
        /// </summary>
        private void CreateRecipeEntries()
        {
            // 제목 줄을 제외한 영역을 메뉴 수만큼 등분한다
            float contentTop = _boardSize.y * 0.5f - 0.55f;
            float lineHeight = (contentTop + _boardSize.y * 0.5f - 0.15f) / _burgerMenus.Length;

            // 이름 열(오른쪽 정렬)과 재료 열(왼쪽 정렬)의 경계 x — 세로줄 기준선
            float nameColumnRight = -_boardSize.x * 0.5f + 1.15f;
            float recipeColumnLeft = nameColumnRight + 0.15f;

            for (int i = 0; i < _burgerMenus.Length; i++)
            {
                MenuItemData menu = _burgerMenus[i];
                if (menu == null)
                {
                    continue;
                }

                float y = contentTop - lineHeight * (i + 0.5f);
                CreateText("Name_" + menu.menuId, new Vector3(nameColumnRight, y, 0f),
                    menu.displayName, 0.036f, _nameColor, TextAnchor.MiddleRight);
                TextMesh recipeText = CreateText("Recipe_" + menu.menuId, new Vector3(recipeColumnLeft, y, 0f),
                    BuildIngredientLine(menu), 0.032f, _ingredientsColor, TextAnchor.MiddleLeft);

                // 자동 폭 맞춤: 렌더링 실측 폭이 판 오른쪽 여백을 넘으면 글자 크기를 비율로 줄인다
                // (폰트 메트릭 추정 대신 실측이라 어떤 레시피 길이에도 판을 넘지 않는다)
                FitTextWidth(recipeText, _boardSize.x * 0.5f - 0.15f - recipeColumnLeft);
            }
        }

        /// <summary>텍스트의 실측 폭이 허용 폭을 넘으면 characterSize를 비례 축소해 맞춘다.</summary>
        private static void FitTextWidth(TextMesh textMesh, float maxWidth)
        {
            Renderer textRenderer = textMesh.GetComponent<Renderer>();
            if (textRenderer == null || maxWidth <= 0f)
            {
                return;
            }

            float width = textRenderer.bounds.size.x;
            if (width > maxWidth)
            {
                textMesh.characterSize *= maxWidth / width;
            }
        }

        /// <summary>
        /// 메뉴의 재료 목록을 "재료+재료+..." 한 줄로 만든다. (레시피 북 UI와 공유)
        /// 표기 순서는 레시피 데이터 순서가 아니라 DISPLAY_ORDER를 따른다 — 아래 설명 참고.
        /// </summary>
        public static string BuildIngredientLine(MenuItemData menu)
        {
            if (menu.ingredients == null || menu.ingredients.Count == 0)
            {
                return "-";
            }

            // 원본 레시피 데이터(ScriptableObject)를 건드리면 에셋이 더럽혀지므로 복사본을 정렬한다
            IngredientType[] sorted = menu.ingredients.ToArray();
            System.Array.Sort(sorted, (a, b) => GetDisplayRank(a).CompareTo(GetDisplayRank(b)));

            string[] names = new string[sorted.Length];
            for (int i = 0; i < sorted.Length; i++)
            {
                names[i] = GetIngredientName(sorted[i]);
            }
            return string.Join("+", names);
        }

        /// <summary>
        /// 표기 전용 재료 순서 — 재료통 진열 순서(왼쪽→오른쪽)와 동일하게 맞춰 플레이어가 헷갈리지 않게 한다.
        /// 번은 양 끝 고정(아래=맨 앞, 위=맨 뒤)이고 속재료가 그 사이에 진열 순서대로 들어간다.
        /// 조립 판정은 쌓은 순서를 보지 않으므로(BurgerAssembler.MatchesFillings) 표기만 정렬해도 안전하다.
        /// </summary>
        private static readonly IngredientType[] DISPLAY_ORDER =
        {
            IngredientType.BunBottom,
            IngredientType.Patty,
            IngredientType.Bacon,
            IngredientType.Shrimp,
            IngredientType.Lettuce,
            IngredientType.Onion,
            IngredientType.Pickle,
            IngredientType.Tomato,
            IngredientType.Cheese,
            IngredientType.BunTop,
        };

        /// <summary>표기 순서상의 정렬 키. DISPLAY_ORDER에 없는 재료가 생기면 맨 뒤로 밀어 표기 누락을 막는다.</summary>
        private static int GetDisplayRank(IngredientType type)
        {
            int rank = System.Array.IndexOf(DISPLAY_ORDER, type);
            return rank >= 0 ? rank : DISPLAY_ORDER.Length;
        }

        /// <summary>재료 식별자의 한글 표시 이름. (레시피 북 UI와 공유)</summary>
        public static string GetIngredientName(IngredientType type)
        {
            switch (type)
            {
                case IngredientType.BunBottom: return "빵(아래)";
                case IngredientType.BunTop: return "빵(위)";
                case IngredientType.Patty: return "패티";
                case IngredientType.Cheese: return "치즈";
                case IngredientType.Lettuce: return "양상추";
                case IngredientType.Tomato: return "토마토";
                case IngredientType.Onion: return "양파";
                case IngredientType.Pickle: return "피클";
                case IngredientType.Bacon: return "베이컨";
                case IngredientType.Shrimp: return "새우";
                default: return type.ToString();
            }
        }

        /// <summary>지정 위치에 한글 TextMesh 한 줄을 생성한다. 앵커로 열 정렬 기준을 정한다.</summary>
        private TextMesh CreateText(string objectName, Vector3 localPosition, string content, float characterSize, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var textObject = new GameObject(objectName);
            textObject.transform.SetParent(transform, false);
            textObject.transform.localPosition = localPosition;

            var textMesh = textObject.AddComponent<TextMesh>();
            textMesh.text = content;
            textMesh.characterSize = characterSize;
            textMesh.fontSize = 64;
            textMesh.anchor = anchor;
            textMesh.alignment = anchor == TextAnchor.MiddleRight ? TextAlignment.Right
                : anchor == TextAnchor.MiddleLeft ? TextAlignment.Left : TextAlignment.Center;
            textMesh.color = color;

            if (_koreanFont != null)
            {
                textMesh.font = _koreanFont;
                textObject.GetComponent<MeshRenderer>().material = _koreanFont.material;
            }
            return textMesh;
        }
    }
}
