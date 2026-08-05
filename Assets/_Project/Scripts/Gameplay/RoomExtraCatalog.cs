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
        /// <summary>
        /// 월드 스케일 배율 — 플레이어 모델(약 3.4m)에 맞춰 실측(1:1) 치수로 조립한 템플릿을
        /// 일괄 확대한다 (벽 높이를 1.8배로 키운 것과 같은 근거).
        /// </summary>
        private const float WORLD_SCALE = 1.8f;

        private static GameObject _templateRoot;
        private static readonly List<GameObject> _templates = new List<GameObject>();

        /// <summary>품목 정의: 이름(오브젝트명) · 표시 이름 · 가격 · 카드 색 · 상점 탭.</summary>
        private struct ItemInfo
        {
            public string name;
            public string displayName;
            public int price;
            public Color tint;
            public RoomShopUI.ShopCategory category;
        }

        /// <summary>상점 가구/펫 탭에 추가할 품목 목록을 만든다 (호출 시 템플릿 조립 보장).</summary>
        public static List<RoomShopUI.CatalogEntry> BuildEntries()
        {
            EnsureBuilt();
            const RoomShopUI.ShopCategory FURNITURE = RoomShopUI.ShopCategory.Furniture;
            const RoomShopUI.ShopCategory PET = RoomShopUI.ShopCategory.Pet;
            var infos = new[]
            {
                new ItemInfo { name = "Furniture_Sofa", displayName = "소파", price = 25, tint = new Color(0.45f, 0.55f, 0.75f), category = FURNITURE },
                new ItemInfo { name = "Furniture_Chair", displayName = "의자", price = 15, tint = new Color(0.65f, 0.5f, 0.35f), category = FURNITURE },
                new ItemInfo { name = "Furniture_Bookshelf", displayName = "책장", price = 20, tint = new Color(0.55f, 0.42f, 0.3f), category = FURNITURE },
                new ItemInfo { name = "Furniture_DiningTable", displayName = "식탁", price = 25, tint = new Color(0.7f, 0.56f, 0.4f), category = FURNITURE },
                new ItemInfo { name = "Furniture_Window", displayName = "창문", price = 30, tint = new Color(0.68f, 0.84f, 0.95f), category = FURNITURE },
                new ItemInfo { name = "Furniture_CurtainRed", displayName = "커튼 (빨강)", price = 25, tint = CURTAIN_RED, category = FURNITURE },
                new ItemInfo { name = "Furniture_CurtainBlue", displayName = "커튼 (파랑)", price = 25, tint = CURTAIN_BLUE, category = FURNITURE },
                new ItemInfo { name = "Furniture_CurtainYellow", displayName = "커튼 (노랑)", price = 25, tint = CURTAIN_YELLOW, category = FURNITURE },
                new ItemInfo { name = "Furniture_CurtainPurple", displayName = "커튼 (보라)", price = 25, tint = CURTAIN_PURPLE, category = FURNITURE },
                new ItemInfo { name = "Furniture_TrashBin", displayName = "쓰레기통", price = 10, tint = new Color(0.45f, 0.48f, 0.5f), category = FURNITURE },
                new ItemInfo { name = "Pet_Dog", displayName = "강아지", price = 100, tint = new Color(0.72f, 0.55f, 0.38f), category = PET },
                new ItemInfo { name = "Pet_Cat", displayName = "고양이", price = 100, tint = new Color(0.6f, 0.6f, 0.65f), category = PET },
                new ItemInfo { name = "Pet_FoodBowl", displayName = "사료 그릇", price = 5, tint = new Color(0.75f, 0.35f, 0.3f), category = PET },
                new ItemInfo { name = "Pet_Bed", displayName = "펫 침대", price = 30, tint = new Color(0.5f, 0.45f, 0.55f), category = PET },
                new ItemInfo { name = "Pet_Food", displayName = "펫 사료 (1끼)", price = 3, tint = new Color(0.62f, 0.45f, 0.28f), category = PET },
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
                    category = info.category,
                    prefab = template,
                    thumbnail = null,
                    tint = info.tint,
                });
            }
            return entries;
        }

        // 커튼 색상 팔레트 — 카드 색과 실물 천 색을 같은 값으로 묶는다
        private static readonly Color CURTAIN_RED = new Color(0.78f, 0.28f, 0.25f);
        private static readonly Color CURTAIN_BLUE = new Color(0.3f, 0.46f, 0.78f);
        private static readonly Color CURTAIN_YELLOW = new Color(0.9f, 0.78f, 0.32f);
        private static readonly Color CURTAIN_PURPLE = new Color(0.6f, 0.42f, 0.72f);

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
            BuildWindowKit();
            BuildCurtainKit("Furniture_CurtainRed", CURTAIN_RED);
            BuildCurtainKit("Furniture_CurtainBlue", CURTAIN_BLUE);
            BuildCurtainKit("Furniture_CurtainYellow", CURTAIN_YELLOW);
            BuildCurtainKit("Furniture_CurtainPurple", CURTAIN_PURPLE);
            BuildTrashBin();
            BuildDog();
            BuildCat();
            BuildFoodBowl();
            BuildPetBed();
            BuildPetFood();
            BuildPetNote();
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
            // 담긴 사료 — 기본은 빈 그릇. 펫 사료(Pet_Food)로 밥을 주면 켜지고, 펫이 먹으면 꺼진다 (급식 상태 표시)
            GameObject kibble = AddPart(bowl, PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0f), new Vector3(0.22f, 0.02f, 0.22f), new Color(0.5f, 0.35f, 0.2f));
            kibble.name = "Kibble";
            kibble.SetActive(false);
        }

        private static void BuildPetBed()
        {
            GameObject bed = NewTemplate("Pet_Bed");
            AddPart(bed, PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(0.62f, 0.06f, 0.62f), new Color(0.42f, 0.38f, 0.48f)); // 테두리
            AddPart(bed, PrimitiveType.Cylinder, new Vector3(0f, 0.1f, 0f), new Vector3(0.5f, 0.03f, 0.5f), new Color(0.68f, 0.64f, 0.74f));    // 쿠션
        }

        /// <summary>창문 키트 (손에 드는 자재) — 실제 시공은 RoomDecor가 벽을 뚫어 수행한다.</summary>
        private static void BuildWindowKit()
        {
            GameObject kit = NewTemplate("Furniture_Window");
            var frame = new Color(0.85f, 0.87f, 0.9f);
            AddPart(kit, PrimitiveType.Cube, new Vector3(0f, 0.3f, 0f), new Vector3(0.5f, 0.05f, 0.06f), frame);   // 위 프레임
            AddPart(kit, PrimitiveType.Cube, new Vector3(0f, -0.3f, 0f), new Vector3(0.5f, 0.05f, 0.06f), frame);  // 아래 프레임
            AddPart(kit, PrimitiveType.Cube, new Vector3(-0.225f, 0f, 0f), new Vector3(0.05f, 0.65f, 0.06f), frame); // 좌 프레임
            AddPart(kit, PrimitiveType.Cube, new Vector3(0.225f, 0f, 0f), new Vector3(0.05f, 0.65f, 0.06f), frame);  // 우 프레임
            GameObject glass = AddPart(kit, PrimitiveType.Cube, new Vector3(0f, 0f, 0f), new Vector3(0.42f, 0.56f, 0.02f), Color.white);
            MakeGlass(glass.GetComponent<Renderer>().sharedMaterial);
        }

        /// <summary>커튼 키트 (손에 드는 접힌 천) — 설치된 창문을 조준하고 F로 장착한다.</summary>
        private static void BuildCurtainKit(string templateName, Color fabric)
        {
            GameObject kit = NewTemplate(templateName);
            AddPart(kit, PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 0f), new Vector3(0.05f, 0.28f, 0.05f), new Color(0.55f, 0.45f, 0.3f), new Vector3(0f, 0f, 90f)); // 봉
            AddPart(kit, PrimitiveType.Cube, new Vector3(0f, 0f, 0f), new Vector3(0.34f, 0.3f, 0.16f), fabric);   // 접힌 천
            AddPart(kit, PrimitiveType.Cube, new Vector3(0f, -0.14f, 0f), new Vector3(0.38f, 0.06f, 0.2f), fabric * 0.85f);
        }

        /// <summary>방용 쓰레기통 — Q로 조준하면 손에 든 가구가 폐기된다 (기존 TrashBin 규약 재사용).</summary>
        private static void BuildTrashBin()
        {
            GameObject bin = NewTemplate("Furniture_TrashBin");
            var body = new Color(0.45f, 0.48f, 0.5f);
            AddPart(bin, PrimitiveType.Cylinder, new Vector3(0f, 0.3f, 0f), new Vector3(0.42f, 0.3f, 0.42f), body);                    // 몸통
            AddPart(bin, PrimitiveType.Cylinder, new Vector3(0f, 0.61f, 0f), new Vector3(0.46f, 0.02f, 0.46f), new Color(0.3f, 0.32f, 0.34f)); // 테두리
            AddPart(bin, PrimitiveType.Cylinder, new Vector3(0f, 0.6f, 0f), new Vector3(0.36f, 0.015f, 0.36f), new Color(0.12f, 0.12f, 0.13f)); // 입구(어둠)
            bin.AddComponent<Scripts.TrashBin>();
        }

        /// <summary>펫 사료 1끼 — 사료 그릇 또는 펫을 조준하고 F를 누르면 소모된다.</summary>
        private static void BuildPetFood()
        {
            GameObject food = NewTemplate("Pet_Food");
            var bag = new Color(0.62f, 0.45f, 0.28f);
            AddPart(food, PrimitiveType.Cube, new Vector3(0f, 0.16f, 0f), new Vector3(0.22f, 0.32f, 0.12f), bag);                    // 포대
            AddPart(food, PrimitiveType.Cube, new Vector3(0f, 0.2f, -0.061f), new Vector3(0.16f, 0.12f, 0.005f), new Color(0.92f, 0.88f, 0.8f)); // 라벨
            AddPart(food, PrimitiveType.Cube, new Vector3(0f, 0.33f, 0f), new Vector3(0.24f, 0.03f, 0.14f), bag * 0.8f);             // 접힌 입구
        }

        /// <summary>
        /// 보호소 쪽지 — 펫이 가출할 때 방 바닥에 남긴다 (상점 판매 품목이 아니라 카드에는 없다).
        /// Furniture_ 접두사라 방 세이브에 포함되어 다음 날에도 남아 있는다.
        /// </summary>
        private static void BuildPetNote()
        {
            GameObject note = NewTemplate("Furniture_PetNote");
            AddPart(note, PrimitiveType.Cube, new Vector3(0f, 0.01f, 0f), new Vector3(0.55f, 0.015f, 0.75f), new Color(0.97f, 0.95f, 0.88f)); // 종이

            // 종이 위에 얹는 문구 (TextMesh — 월드 공간 텍스트)
            var textGo = new GameObject("NoteText");
            textGo.transform.SetParent(note.transform, false);
            textGo.transform.localPosition = new Vector3(0f, 0.025f, 0f);
            textGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // 종이에 눕힌다
            var textMesh = textGo.AddComponent<TextMesh>();
            textMesh.text = "반려동물이 너무 오래 방치되어\n동물 구조대에서 데려갔습니다.";
            textMesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            textMesh.fontSize = 48;
            textMesh.characterSize = 0.011f;
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.color = new Color(0.25f, 0.2f, 0.18f);
            textGo.GetComponent<MeshRenderer>().sharedMaterial = textMesh.font.material;
        }

        /// <summary>Standard 셰이더 머티리얼을 반투명 유리로 전환한다 (고스트와 같은 Fade 절차).</summary>
        private static void MakeGlass(Material material)
        {
            material.color = new Color(0.75f, 0.88f, 1f, 0.25f);
            material.SetFloat("_Mode", 2f);
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.DisableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = 3000;
        }

        // ── 조립 헬퍼 ─────────────────────────────────────────────────────────

        private static GameObject NewTemplate(string templateName)
        {
            var template = new GameObject(templateName);
            template.transform.SetParent(_templateRoot.transform, false);
            // 실측(1:1) 치수로 조립한 뒤 루트에서 월드 스케일로 일괄 확대한다 —
            // 자식 파츠 좌표를 전부 다시 계산하지 않아도 비율이 유지된다
            template.transform.localScale = Vector3.one * WORLD_SCALE;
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
