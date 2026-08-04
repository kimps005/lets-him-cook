using System.Collections.Generic;
using UnityEngine;

namespace Data
{
    /// <summary>
    /// 햄버거 조리에 사용되는 재료 종류.
    /// AI 직원의 조리 로직과 메뉴 레시피가 공유하는 재료 식별자이다.
    /// </summary>
    public enum IngredientType
    {
        BunBottom, // 번(빵) 아래
        BunTop,    // 번(빵) 위
        Patty,     // 고기 패티
        Cheese,    // 치즈
        Lettuce,   // 양상추
        Tomato,    // 토마토
        Onion,     // 양파
        Pickle,    // 피클
        Bacon,     // 베이컨 (두 줄 한 세트)
        Shrimp     // 새우 (두 마리 한 세트)
    }

    /// <summary>
    /// 메뉴 한 개의 정적 데이터(가격, 조리 시간, 레시피)를 담는 ScriptableObject.
    /// 손님(주문) 시스템과 AI 직원(조리) 시스템이 공유하는 데이터 계약 역할을 한다.
    /// </summary>
    [CreateAssetMenu(fileName = "MenuItemData", menuName = "Data/MenuItemData")]
    public class MenuItemData : ScriptableObject
    {
        [Header("식별 정보")]
        [Tooltip("시스템 내부에서 사용하는 고유 ID (예: burger_cheese)")]
        public string menuId;

        [Tooltip("UI에 표시되는 한글 이름")]
        public string displayName;

        [Header("게임 밸런스")]
        [Tooltip("판매 가격")]
        public int price;

        [Tooltip("조리에 걸리는 시간(초)")]
        public float cookSeconds;

        [Header("비주얼 / 레시피")]
        [Tooltip("완성된 음식 모델 프리팹")]
        public GameObject resultPrefab;

        [Tooltip("조리에 필요한 재료를 아래에서부터 쌓는 순서대로 기록 (재료가 없는 메뉴는 비워둠)")]
        public List<IngredientType> ingredients = new List<IngredientType>();
    }
}
