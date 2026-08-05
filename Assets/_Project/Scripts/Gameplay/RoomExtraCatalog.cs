using System.Collections.Generic;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 방 상점의 추가 품목(가구 4종 + 펫 2종 + 펫 용품 2종)을 전용 에셋 없이
    /// 프리미티브 조립으로 만들어 제공하는 카탈로그.
    /// 템플릿은 비활성 GameObject로 씬에 1벌만 만들어두고, 구매/복원 시 복제해 쓴다.
    /// (RoomShopUI.BuildGeneratedEntries와 RoomDecor.FindPrefab이 이 카탈로그를 참조한다)
    /// </summary>
    public static class RoomExtraCatalog
    {
        private static GameObject _templateRoot;
        private static readonly List<GameObject> _templates = new List<GameObject>();

        /// <summary>품목 정의: 이름(오브젝트명) · 표시 이름 · 가격 · 카드 색.</summary>
        private struct ItemInfo
        {
            public string name;
            public string displayName;
            public int price;
            public Color tint;
        }

        /// <summary>상점 가구 탭에 추가할 품목 목록을 만든다 (호출 시 템플릿 조립 보장).</summary>
        public static List<RoomShopUI.CatalogEntry> BuildEntries()
        {
            EnsureBuilt();
            var infos = new[]
            {
                new ItemInfo { name = "Furniture_Sofa", displayName = "소파", price = 25, tint = new Color(0.45f, 0.55f, 0.75f) },
                new ItemInfo { name = "Furniture_Chair", displayName = "의자", price = 15, tint = new Color(0.65f, 0.5f, 0.35f) },
                new ItemInfo { name = "Furniture_Bookshelf", displayName = "책장", price = 20, tint = new Color(0.55f, 0.42f, 0.3f) },
                new ItemInfo { name = "Furniture_DiningTable", displayName = "식탁", price = 25, tint = new Color(0.7f, 0.56f, 0.4f) },
                new ItemInfo { name = "Pet_Dog", displayName = "강아지", price = 100, tint = new Color(0.72f, 0.55f, 0.38f) },
                new ItemInfo { name = "Pet_Cat", displayName = "고양이", price = 100, tint = new Color(0.6f, 0.6f, 0.65f) },
                new ItemInfo { name = "Pet_FoodBowl", displayName = "사료 그릇", price = 5, tint = new Color(0.75f, 0.35f, 0.3f) },
                new ItemInfo { name = "Pet_Bed", displayName = "펫 침대", price = 30, tint = new Color(0.5f, 0.45f, 0.55f) },
            };

            var entries = new List<RoomShopUI.CatalogEntry>();
            foreach (ItemInfo info in infos)
            {
                GameObject template = FindTemplate(info.name);
                if (template == null)
                {
                    continue;
                }
                entries.Add(new RoomShopUI.CatalogEntry
                {
                    displayName = info.displayName,
                    price = info.price,
                    category = RoomShopUI.ShopCategory.Furniture,
                    prefab = template,
                    thumbnail = null,
                    tint = info.tint,
                });
            }
            return entries;
        }

        /// <summary>이름으로 템플릿을 찾는다 — 저장 복원(RoomDecor.FindPrefab)의 폴백 경로.</summary>
        public static GameObject FindTemplate(string templateName)
        {
            EnsureBuilt();
            foreach (GameObject template in _templates)
            {
                if (template != null && template.name == templateName)
                {
                    return template;
                }
            }
            return null;
        }

        /// <summary>템플릿 1벌을 조립한다 (이미 있으면 아무 일도 하지 않는다).</summary>
        private static void EnsureBuilt()
        {
            if (_templateRoot != null)
            {
                return;
            }

            _templateRoot = new GameObject("RoomExtraTemplates");
            _templateRoot.SetActive(false); // 템플릿은 씬에 보이지 않는다 — 복제 원본 전용
            _templates.Clear();

            BuildSofa();
            BuildChair();
            BuildBookshelf();
            BuildDiningTable();
            BuildDog();
            BuildCat();
            BuildFoodBowl();
            BuildPetBed();
        }

        // ── 가구 ──────────────────────────────────────────────────────────────

        private static void BuildSofa()
        {
            GameObject sofa = NewTemplate("Furniture_Sofa");
            var fabric = new Color(0.42f, 0.5f, 0.68f);
            var cushion = new Color(0.52f, 0.6f, 0.76f);
            AddPart(sofa, PrimitiveType.Cube, new Vector3(0f, 0.18f, 0f), new Vector3(1.5f, 0.36f, 0.7f), fabric);      // 본체
            AddPart(sofa, PrimitiveType.Cube, new Vector3(0f, 0.56f, -0.27f), new Vector3(1.5f, 0.5f, 0.16f), fabric);  // 등받이
            AddPart(sofa, PrimitiveType.Cube, new Vector3(-0.68f, 0.47f, 0f), new Vector3(0.14f, 0.3f, 0.7f), fabric);  // 왼팔걸이
            AddPart(sofa, PrimitiveType.Cube, new Vector3(0.68f, 0.47f, 0f), new Vector3(0.14f, 0.3f, 0.7f), fabric);   // 오른팔걸이
            AddPart(sofa, PrimitiveType.Cube, new Vector3(-0.34f, 0.4f, 0.05f), new Vector3(0.62f, 0.1f, 0.55f), cushion); // 방석 2개
            AddPart(sofa, PrimitiveType.Cube, new Vector3(0.34f, 0.4f, 0.05f), new Vector3(0.62f, 0.1f, 0.55f), cushion);
        }

        private static void BuildChair()
        {
            GameObject chair = NewTemplate("Furniture_Chair");
            var wood = new Color(0.6f, 0.45f, 0.3f);
            AddPart(chair, PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(0.42f, 0.06f, 0.42f), wood);      // 좌판
            AddPart(chair, PrimitiveType.Cube, new Vector3(0f, 0.72f, -0.185f), new Vector3(0.42f, 0.52f, 0.05f), wood); // 등받이
            AddPart(chair, PrimitiveType.Cube, new Vector3(-0.17f, 0.21f, -0.17f), new Vector3(0.05f, 0.42f, 0.05f), wood); // 다리 4개
            AddPart(chair, PrimitiveType.Cube, new Vector3(0.17f, 0.21f, -0.17f), new Vector3(0.05f, 0.42f, 0.05f), wood);
            AddPart(chair, PrimitiveType.Cube, new Vector3(-0.17f, 0.21f, 0.17f), new Vector3(0.05f, 0.42f, 0.05f), wood);
            AddPart(chair, PrimitiveType.Cube, new Vector3(0.17f, 0.21f, 0.17f), new Vector3(0.05f, 0.42f, 0.05f), wood);
        }

        private static void BuildBookshelf()
        {
            GameObject shelf = NewTemplate("Furniture_Bookshelf");
            var wood = new Color(0.5f, 0.38f, 0.27f);
            AddPart(shelf, PrimitiveType.Cube, new Vector3(-0.44f, 0.8f, 0f), new Vector3(0.06f, 1.6f, 0.3f), wood);  // 옆판
            AddPart(shelf, PrimitiveType.Cube, new Vector3(0.44f, 0.8f, 0f), new Vector3(0.06f, 1.6f, 0.3f), wood);
            AddPart(shelf, PrimitiveType.Cube, new Vector3(0f, 1.57f, 0f), new Vector3(0.94f, 0.06f, 0.3f), wood);    // 천판
            AddPart(shelf, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(0.94f, 0.06f, 0.3f), wood);    // 바닥판
            AddPart(shelf, PrimitiveType.Cube, new Vector3(0f, 0.55f, 0f), new Vector3(0.82f, 0.05f, 0.3f), wood);    // 선반 2단
            AddPart(shelf, PrimitiveType.Cube, new Vector3(0f, 1.07f, 0f), new Vector3(0.82f, 0.05f, 0.3f), wood);
            AddPart(shelf, PrimitiveType.Cube, new Vector3(0f, 0.8f, -0.13f), new Vector3(0.82f, 1.48f, 0.03f), new Color(0.42f, 0.32f, 0.23f)); // 뒤판
            // 책 몇 권 (색색 상자) — 층마다 다른 배열
            var bookColors = new[]
            {
                new Color(0.75f, 0.3f, 0.28f), new Color(0.32f, 0.55f, 0.4f), new Color(0.85f, 0.7f, 0.35f),
                new Color(0.35f, 0.45f, 0.7f), new Color(0.6f, 0.4f, 0.6f),
            };
            for (int i = 0; i < 5; i++)
            {
                AddPart(shelf, PrimitiveType.Cube, new Vector3(-0.3f + i * 0.15f, 0.34f, 0f), new Vector3(0.1f, 0.5f, 0.2f), bookColors[i]);          // 아랫단
                AddPart(shelf, PrimitiveType.Cube, new Vector3(-0.3f + i * 0.15f, 0.83f, 0f), new Vector3(0.1f, 0.44f, 0.2f), bookColors[(i + 2) % 5]); // 중간단
            }
        }

        private static void BuildDiningTable()
        {
            GameObject table = NewTemplate("Furniture_DiningTable");
            var wood = new Color(0.66f, 0.52f, 0.36f);
            AddPart(table, PrimitiveType.Cube, new Vector3(0f, 0.72f, 0f), new Vector3(1.2f, 0.07f, 0.8f), wood);     // 상판
            AddPart(table, PrimitiveType.Cube, new Vector3(-0.52f, 0.35f, -0.32f), new Vector3(0.08f, 0.7f, 0.08f), wood); // 다리 4개
            AddPart(table, PrimitiveType.Cube, new Vector3(0.52f, 0.35f, -0.32f), new Vector3(0.08f, 0.7f, 0.08f), wood);
            AddPart(table, PrimitiveType.Cube, new Vector3(-0.52f, 0.35f, 0.32f), new Vector3(0.08f, 0.7f, 0.08f), wood);
            AddPart(table, PrimitiveType.Cube, new Vector3(0.52f, 0.35f, 0.32f), new Vector3(0.08f, 0.7f, 0.08f), wood);
        }

        // ── 펫 ────────────────────────────────────────────────────────────────

        private static void BuildDog()
        {
            GameObject dog = NewTemplate("Pet_Dog");
            var fur = new Color(0.72f, 0.55f, 0.38f);
            var cream = new Color(0.9f, 0.83f, 0.7f);
            var dark = new Color(0.2f, 0.15f, 0.12f);
            AddPart(dog, PrimitiveType.Cube, new Vector3(0f, 0.28f, 0f), new Vector3(0.24f, 0.22f, 0.46f), fur);          // 몸통
            GameObject head = AddPart(dog, PrimitiveType.Cube, new Vector3(0f, 0.46f, 0.27f), new Vector3(0.2f, 0.18f, 0.2f), fur);
            head.name = "Head";
            AddPart(dog, PrimitiveType.Cube, new Vector3(0f, 0.42f, 0.4f), new Vector3(0.1f, 0.09f, 0.12f), cream);        // 주둥이
            AddPart(dog, PrimitiveType.Sphere, new Vector3(0f, 0.44f, 0.465f), new Vector3(0.045f, 0.04f, 0.04f), dark);   // 코
            AddPart(dog, PrimitiveType.Sphere, new Vector3(-0.05f, 0.5f, 0.365f), new Vector3(0.035f, 0.035f, 0.02f), dark); // 눈
            AddPart(dog, PrimitiveType.Sphere, new Vector3(0.05f, 0.5f, 0.365f), new Vector3(0.035f, 0.035f, 0.02f), dark);
            AddPart(dog, PrimitiveType.Cube, new Vector3(-0.09f, 0.56f, 0.24f), new Vector3(0.06f, 0.12f, 0.03f), fur, new Vector3(0f, 0f, 15f));  // 늘어진 귀
            AddPart(dog, PrimitiveType.Cube, new Vector3(0.09f, 0.56f, 0.24f), new Vector3(0.06f, 0.12f, 0.03f), fur, new Vector3(0f, 0f, -15f));
            AddPart(dog, PrimitiveType.Cube, new Vector3(-0.08f, 0.09f, 0.16f), new Vector3(0.07f, 0.18f, 0.07f), fur);    // 다리 4개
            AddPart(dog, PrimitiveType.Cube, new Vector3(0.08f, 0.09f, 0.16f), new Vector3(0.07f, 0.18f, 0.07f), fur);
            AddPart(dog, PrimitiveType.Cube, new Vector3(-0.08f, 0.09f, -0.16f), new Vector3(0.07f, 0.18f, 0.07f), fur);
            AddPart(dog, PrimitiveType.Cube, new Vector3(0.08f, 0.09f, -0.16f), new Vector3(0.07f, 0.18f, 0.07f), fur);
            GameObject tail = AddPart(dog, PrimitiveType.Cube, new Vector3(0f, 0.42f, -0.27f), new Vector3(0.05f, 0.2f, 0.05f), fur, new Vector3(-35f, 0f, 0f));
            tail.name = "Tail";
            dog.AddComponent<Pet>().Configure(Pet.PetKind.Dog);
        }

        private static void BuildCat()
        {
            GameObject cat = NewTemplate("Pet_Cat");
            var fur = new Color(0.58f, 0.58f, 0.63f);
            var pink = new Color(0.85f, 0.65f, 0.68f);
            var dark = new Color(0.15f, 0.13f, 0.13f);
            AddPart(cat, PrimitiveType.Cube, new Vector3(0f, 0.22f, 0f), new Vector3(0.19f, 0.18f, 0.4f), fur);           // 몸통
            GameObject head = AddPart(cat, PrimitiveType.Cube, new Vector3(0f, 0.38f, 0.24f), new Vector3(0.17f, 0.16f, 0.16f), fur);
            head.name = "Head";
            AddPart(cat, PrimitiveType.Sphere, new Vector3(0f, 0.35f, 0.33f), new Vector3(0.035f, 0.03f, 0.03f), pink);    // 코
            AddPart(cat, PrimitiveType.Sphere, new Vector3(-0.045f, 0.41f, 0.315f), new Vector3(0.032f, 0.032f, 0.02f), dark); // 눈
            AddPart(cat, PrimitiveType.Sphere, new Vector3(0.045f, 0.41f, 0.315f), new Vector3(0.032f, 0.032f, 0.02f), dark);
            AddPart(cat, PrimitiveType.Cube, new Vector3(-0.06f, 0.5f, 0.22f), new Vector3(0.05f, 0.08f, 0.03f), fur, new Vector3(0f, 0f, 20f));   // 뾰족 귀
            AddPart(cat, PrimitiveType.Cube, new Vector3(0.06f, 0.5f, 0.22f), new Vector3(0.05f, 0.08f, 0.03f), fur, new Vector3(0f, 0f, -20f));
            AddPart(cat, PrimitiveType.Cube, new Vector3(-0.065f, 0.065f, 0.14f), new Vector3(0.055f, 0.13f, 0.055f), fur); // 다리 4개
            AddPart(cat, PrimitiveType.Cube, new Vector3(0.065f, 0.065f, 0.14f), new Vector3(0.055f, 0.13f, 0.055f), fur);
            AddPart(cat, PrimitiveType.Cube, new Vector3(-0.065f, 0.065f, -0.14f), new Vector3(0.055f, 0.13f, 0.055f), fur);
            AddPart(cat, PrimitiveType.Cube, new Vector3(0.065f, 0.065f, -0.14f), new Vector3(0.055f, 0.13f, 0.055f), fur);
            GameObject tail = AddPart(cat, PrimitiveType.Cube, new Vector3(0f, 0.36f, -0.26f), new Vector3(0.04f, 0.26f, 0.04f), fur, new Vector3(-25f, 0f, 0f));
            tail.name = "Tail";
            cat.AddComponent<Pet>().Configure(Pet.PetKind.Cat);
        }

        private static void BuildFoodBowl()
        {
            GameObject bowl = NewTemplate("Pet_FoodBowl");
            AddPart(bowl, PrimitiveType.Cylinder, new Vector3(0f, 0.045f, 0f), new Vector3(0.3f, 0.045f, 0.3f), new Color(0.72f, 0.32f, 0.28f)); // 그릇
            AddPart(bowl, PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0f), new Vector3(0.22f, 0.02f, 0.22f), new Color(0.5f, 0.35f, 0.2f));   // 사료
        }

        private static void BuildPetBed()
        {
            GameObject bed = NewTemplate("Pet_Bed");
            AddPart(bed, PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(0.62f, 0.06f, 0.62f), new Color(0.42f, 0.38f, 0.48f)); // 테두리
            AddPart(bed, PrimitiveType.Cylinder, new Vector3(0f, 0.1f, 0f), new Vector3(0.5f, 0.03f, 0.5f), new Color(0.68f, 0.64f, 0.74f));    // 쿠션
        }

        // ── 조립 헬퍼 ─────────────────────────────────────────────────────────

        private static GameObject NewTemplate(string templateName)
        {
            var template = new GameObject(templateName);
            template.transform.SetParent(_templateRoot.transform, false);
            _templates.Add(template);
            return template;
        }

        private static GameObject AddPart(GameObject parent, PrimitiveType type, Vector3 localPosition, Vector3 localScale, Color color, Vector3 localEuler = default)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.transform.SetParent(parent.transform, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            part.transform.localEulerAngles = localEuler;

            // 무광 공유 머티리얼 — 템플릿과 복제본이 함께 쓴다 (쥐와 같은 반사광 번들거림 방지)
            var material = new Material(Shader.Find("Standard")) { color = color };
            material.SetFloat("_Glossiness", 0f);
            material.SetFloat("_Metallic", 0f);
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part;
        }
    }
}
