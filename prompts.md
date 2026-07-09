# Prompts Log & Changelog

## 📌 1단계: 에셋 자동 배치 유틸리티 실행

### 사용자의 지시 프롬프트 원문
> Asset_Placement 씬에 @[c:\mainproject\Assets\SimpleZombies] @[c:\mainproject\Assets\SimpleShopInteriors] @[c:\mainproject\Assets\SimplePeople3] @[c:\mainproject\Assets\SimplePeople2] @[c:\mainproject\Assets\SimplePeople] @[c:\mainproject\Assets\kenney_food-kit.meta] 여기 있는 프리펩들을 각자 일정한 간격을 띄어서 전부 배치해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: Unity Editor 상에서 인메모리 컴파일을 수행하는 `execute_code` 도구를 이용하여 C# 스크립트를 동적 실행합니다.
- **의사결정**:
  - 프리팹 원본 연결(Prefab Connection) 유지를 위해 `PrefabUtility.InstantiatePrefab` API를 채택했습니다.
  - 대량의 프리팹 배치를 구조화하기 위해 루트 오브젝트(`Asset_Placement_Root`) 하위에 폴더별 서브 그룹(`[FolderName]_Group`)을 생성합니다.
  - 가시성 확보 및 겹침 방지를 위해 **10열 Grid** 방식(X축 3.0f, Z축 3.0f 간격)으로 정렬하고, 그룹 간에는 이전 그룹의 배치 종료 Z축 기준에 여유 공간(10.0f)을 더해 누적 오프셋을 적용합니다.
  - 배치 완료 후 `EditorSceneManager`를 통해 씬을 변경 상태(Dirty)로 마크하고 즉시 저장하도록 설계하였습니다.

### 🕒 2026-07-08 10:35 - 에셋 자동 배치 유틸리티 실행 및 씬 갱신
- **변경 목적**: `Asset_Placement` 씬에 지정된 폴더들의 모든 프리팹 및 모델 에셋들을 일정 간격으로 정렬 배치
- **수정/추가된 파일**: [Asset_Placement.unity](file:///c:/mainproject/Assets/Scene/Asset_Placement.unity) (수정), [prd.md](file:///c:/mainproject/prd.md) (신규), [prompts.md](file:///c:/mainproject/prompts.md) (신규)
- **세부 변경점**:
  - `execute_code` 도구를 사용해 Unity Editor C# 인메모리 컴파일 스크립트 실행
  - `Asset_Placement_Root` 게임 오브젝트 생성 및 폴더별 6개 서브 그룹(`SimpleZombies_Group`, `SimpleShopInteriors_Group`, `SimplePeople3_Group`, `SimplePeople2_Group`, `SimplePeople_Group`, `kenney_food-kit_Group`) 생성
  - 각 그룹 내의 프리팹/모델 에셋들을 **20열 Grid**(X축 간격 3m, Z축 간격 3m)로 정렬 배치
  - `kenney_food-kit`은 프리팹이 없고 3D 모델 파일(`.fbx`)만 존재하므로, `t:Model` 필터를 사용하고 중복 로드를 방지하기 위해 `FBX format` 경로의 모델만 필터링하여 배치하도록 처리
  - 프리팹 원본 링크를 유지하기 위해 `PrefabUtility.InstantiatePrefab` 활용
  - 배치 작업 완료 후 `EditorSceneManager`를 통해 씬을 MarkDirty 시키고 저장 완료

## 📌 2단계: 아이템 줍기(F 키 상호작용) 시스템

### 사용자의 지시 프롬프트 원문
> Assets/Assets_Used/SI_Prop_Spatula.prefab 이 프리펩 바닥에 하나 놓고 플레이어가 이 오브젝트에 다가가서 f 키를 누르면 손에 들게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 마커 컴포넌트 패턴을 적용해 "줍기 가능 아이템"(`PickupableItem`)과 "줍기 행위 주체"(`Player_ItemPickup`)의 책임을 분리(SRP)했습니다.
- **의사결정**:
  - 아이템 식별은 태그/레이어 대신 `PickupableItem` 마커 컴포넌트로 처리하여, 아이템별 그립 오프셋(로컬 위치/회전)을 직렬화 필드로 함께 보관할 수 있도록 설계했습니다.
  - 매 프레임 탐색 비용을 피하기 위해 씬의 아이템 목록을 `Start()`에서 1회 캐싱하고, F 키 입력 시에만 선형 탐색 O(n)으로 최근접 아이템을 판정합니다(거리 비교는 제곱 거리 사용).
  - 장착은 물리 연산 없이 `Transform.SetParent(Hand_Right_jnt)` 방식(뼈대 부착)을 채택했습니다. 손 뼈대의 forward 축이 캐릭터 정면과 일치함을 확인하여 회전 오프셋 없이 위치 오프셋(z=0.2)만으로 자연스러운 파지 자세를 구현했습니다.
  - 플레이 모드에서 리플렉션으로 줍기 로직을 호출하여 부착 결과를 스크린샷으로 검증했습니다.

### 🕒 2026-07-08 17:05 - 뒤집개 배치 및 F 키 줍기 기능 구현
- **변경 목적**: 바닥에 놓인 뒤집개(SI_Prop_Spatula)에 다가가 F 키를 누르면 플레이어의 오른손에 들리도록 하는 상호작용 추가
- **수정/추가된 파일**: [PickupableItem.cs](file:///c:/mainproject/Assets/Scripts/PickupableItem.cs) (신규), [Player_ItemPickup.cs](file:///c:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (신규), [Player.unity](file:///c:/mainproject/Assets/Scene/Player.unity) (수정)
- **세부 변경점**:
  - `PickupableItem`: 줍기 가능 아이템 마커 + 손 뼈대 기준 그립 오프셋(`_heldLocalPosition`, `_heldLocalEulerAngles`) 보관
  - `Player_ItemPickup`: F 키 입력 시 2m 범위 내 최근접 아이템을 `Hand_Right_jnt`에 SetParent로 장착, 장착 시 아이템 콜라이더 비활성화
  - `Player.unity` 씬에 뒤집개 프리팹 인스턴스를 플레이어 전방 1.5m 바닥에 배치하고 `PickupableItem` 부착(그립 오프셋 z=0.2), Player 오브젝트에 `Player_ItemPickup` 추가

## 📌 3단계: 아이템 내려놓기(F 키 토글) 기능

### 사용자의 지시 프롬프트 원문
> f 키 다시 누르면 내려놓는 것도 추가해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: `Player_ItemPickup`의 F 키 입력 처리를 상태 기반 토글로 확장 — 들고 있으면 `Drop()`, 아니면 기존 줍기 로직을 수행합니다.
- **의사결정**:
  - 내려놓기는 물리(Rigidbody) 없이 결정적으로 처리: 손에서 `SetParent(null)`로 분리 후 플레이어 전방 0.6m 지점에 수평(yaw만 유지) 배치합니다.
  - 바닥 높이는 레이캐스트 대신 플레이어 루트 y(발 높이)를 기준으로 삼고, 렌더러 바운즈의 밑면(`bounds.min.y`)으로 y를 보정하여 바닥 밀착을 보장합니다(평지 전제, 단순성 우선).
  - 줍기 시 비활성화했던 콜라이더를 내려놓을 때 다시 활성화하여 상태 대칭을 유지합니다.

### 🕒 2026-07-08 17:15 - F 키 토글로 아이템 내려놓기 추가
- **변경 목적**: 아이템을 든 상태에서 F 키를 다시 누르면 손에서 내려놓도록 상호작용 확장
- **수정/추가된 파일**: [Player_ItemPickup.cs](file:///c:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정)
- **세부 변경점**:
  - `Update()`: F 키 입력 시 `_heldItem` 보유 여부로 줍기/내려놓기 분기
  - `Drop()` 신설: 손 뼈대에서 분리 → 플레이어 전방 0.6m 발밑에 수평 배치(렌더러 바운즈로 바닥 밀착 보정) → 콜라이더 재활성화
  - 플레이 모드 검증: 줍기 → 내려놓기 → 재줍기 사이클 정상 동작 확인

## 📌 4단계: 1인칭 손 들기 연출 (프로시저럴 뷰모델)

### 사용자의 지시 프롬프트 원문
> 1인칭 일때 손에 뭔가를 들고 있을때 화면 오른쪽에 들고 있는 손이 보이게 하고 싶은데 해봐

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 별도의 뷰모델(팔 메시 복제) 대신, 프로젝트의 기존 스타일(뼈대 직접 제어)에 맞춰 실제 오른팔 뼈를 카메라 앞으로 들어 올리는 프로시저럴 방식을 채택했습니다.
- **의사결정**:
  - `[DefaultExecutionOrder(100)]`로 신규 스크립트의 LateUpdate가 CameraRig(순서 0)의 카메라 포즈 확정 **이후**에 실행되도록 보장 — 카메라 피치를 그대로 따라가는 뷰모델 고정 효과를 프레임 지연 없이 구현했습니다.
  - 팔 정렬 전 바인드 포즈 기준 중립 자세로 리셋하여, 걷기 스윙이 만드는 팔 롤(비틀림) 흔들림을 제거했습니다.
  - Player_Movement가 매 프레임 Update에서 팔 포즈를 다시 쓰므로, 상태 해제 시(내려놓기/3인칭 전환) 별도 복원 로직 없이 자동 복귀합니다 — 기존 코드 무수정.
  - 상태 조회용 공개 프로퍼티 2개만 추가: `CameraRig.IsFirstPersonActive`, `Player_ItemPickup.IsHoldingItem`.
  - 오프셋(전방 0.6/오른쪽 0.32/아래 0.38)은 플레이 모드에서 스크린샷으로 시각 검증하며 튜닝했습니다.

### 🕒 2026-07-08 17:25 - 1인칭 들고 있는 손 표시 기능 구현
- **변경 목적**: 1인칭 시점에서 아이템을 들고 있을 때 화면 오른쪽 아래에 들고 있는 손(팔+아이템)이 보이도록 연출 추가
- **수정/추가된 파일**: [Player_FirstPersonHand.cs](file:///c:/mainproject/Assets/Scripts/Player_FirstPersonHand.cs) (신규), [CameraRig.cs](file:///c:/mainproject/Assets/Scripts/Camera/CameraRig.cs) (수정), [Player_ItemPickup.cs](file:///c:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정), [Player.unity](file:///c:/mainproject/Assets/Scene/Player.unity) (수정)
- **세부 변경점**:
  - `Player_FirstPersonHand`: 1인칭+보유 상태에서 오른팔을 중립 리셋 후 `FromToRotation`으로 카메라 기준 목표 지점을 향해 정렬
  - `CameraRig`: `IsFirstPersonActive` 프로퍼티 추가 (수동 3인칭/감정표현 상태 제외)
  - `Player_ItemPickup`: `IsHoldingItem` 프로퍼티 추가
  - `Player.unity`: Player 오브젝트에 `Player_FirstPersonHand` 컴포넌트 추가 및 오프셋 값 반영
  - 플레이 모드 검증: 정면/내려다봄(피치 35°)/올려다봄(피치 -30°) 모두 손이 화면 오른쪽 아래에 고정 표시, 내려놓으면 팔이 원래 자세로 복귀

### 🕒 2026-07-08 17:32 - 그립 위치 보정 (손목 → 손바닥)
- **변경 목적**: 아이템이 손목 관절(Hand_Right_jnt 피벗)에 붙어 손목으로 드는 것처럼 보이는 문제를 손바닥 중심으로 보정
- **수정/추가된 파일**: [Player.unity](file:///c:/mainproject/Assets/Scene/Player.unity) (수정 — 씬 인스턴스의 PickupableItem 그립 오프셋만 변경, 코드 무수정)
- **세부 변경점**:
  - 손 뼈대의 피벗은 손목 관절에 있고 손 메시는 로컬 +x 방향(펴진 자세 기준 월드 아래쪽)으로 뻗어 있음을 확인
  - `PickupableItem._heldLocalPosition`을 (0, 0, 0.2) → **(0.1, 0, 0.2)** 로 조정하여 손잡이가 주먹 중심을 통과하도록 보정
  - 플레이 모드에서 3인칭(팔 내림)/1인칭(팔 올림) 양쪽 시점 스크린샷으로 파지 위치 검증


## 📌 5단계: 인벤토리(5칸) 시스템 및 감정표현 키 변경

### 사용자의 지시 프롬프트 원문
> player 신에서 플레이어가 주울 수 있는 오브젝트들 더 설치해주고 플레이어한테 인벤토리를 만들어서 여러개를 주우면 1번, 2번, 3번, 4번, 5번키를 누르면 주운 아이템들 들 수 있게 해주고 원래 있던 춤추느 감정표현 키였던 1번키를 g키로 바꿔줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: `Player_ItemPickup`을 단일 보유 구조에서 고정 크기 배열(`PickupableItem[5]`) 기반 인벤토리 구조로 확장하고, 슬롯 키(Alpha1~Alpha5)와 슬롯 인덱스를 1:1 매핑하는 상태 기계(장착 슬롯 인덱스 `_heldSlotIndex`)로 설계했습니다.
- **의사결정**:
  - F 키는 "줍기 전용"으로 단순화: 범위 내 최근접 아이템을 첫 빈 슬롯에 수납하고 즉시 손에 들어줍니다(자동 장착). 기존 "F 키로 바닥에 내려놓기" 기능은 인벤토리 수납(같은 숫자 키 재입력)으로 대체되어 제거했습니다.
  - 수납 상태는 `SetActive(false)`로 표현하여 렌더링/탐색 대상에서 자연스럽게 제외했습니다(최근접 탐색이 비활성 오브젝트를 이미 건너뛰므로 중복 줍기 방지 로직과 일관성 유지).
  - 숫자 키 토글 규칙: 빈 슬롯 → 무시, 들고 있는 슬롯 → 집어넣기(Unequip), 다른 슬롯 → 교체 장착(기존 아이템 자동 수납).
  - `_danceKey`는 [SerializeField]라 씬에 직렬화된 값(49=Alpha1)이 코드 기본값보다 우선하므로, 코드 기본값 변경과 함께 씬 컴포넌트 값도 103(G)으로 갱신했습니다.
  - 플레이 모드에서 리플렉션으로 TryPickup/Equip/Unequip을 호출해 슬롯 수납, 손 뼈대(Hand_Right_jnt) 부착, 토글 동작을 검증했습니다.

### 🕒 2026-07-09 12:47 - 인벤토리 시스템 구현, 줍기 아이템 5종 배치, 댄스 키 G로 변경
- **변경 목적**: 여러 아이템을 주워 보관하고 숫자 키(1~5)로 골라 들 수 있는 인벤토리 도입, 기존 1번 키(댄스)와의 입력 충돌 해소를 위해 감정표현 키를 G로 이전
- **수정/추가된 파일**: [Player_ItemPickup.cs](file:///c:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정), [Player_Movement.cs](file:///c:/mainproject/Assets/Scripts/Player_Movement.cs) (수정), [Player.unity](file:///c:/mainproject/Assets/Scene/Player.unity) (수정)
- **세부 변경점**:
  - `Player_ItemPickup`: 5칸 인벤토리 배열 및 슬롯 키 매핑 추가, F 키 줍기 → 첫 빈 슬롯 수납 + 자동 장착, 숫자 키로 장착/수납 토글, 인벤토리 가득 참 처리, 기존 바닥 내려놓기(Drop) 로직 제거
  - `Player_Movement`: 댄스 키 기본값 `KeyCode.Alpha1` → `KeyCode.G`
  - `Player.unity`: 씬의 `_danceKey` 직렬화 값 49→103 갱신, SimpleShopInteriors 소품 5종(바나나, 사과, 도넛, 곰인형, 토스트) 프리팹 인스턴스를 플레이어 주변에 배치하고 각각 `PickupableItem`(그립 오프셋 x=0.1, z=0.15) 부착

## 📌 6단계: 바닥에 버리기(Q 키) 기능

### 사용자의 지시 프롬프트 원문
> 바닥에 버리기 키를 q키로 해서 만들어줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 5단계에서 제거했던 Drop 로직(전방 0.6m 수평 배치 + 렌더러 바운즈 기반 바닥 밀착 보정)을 `DropHeldItem()`으로 복원하되, 인벤토리 슬롯에서 아이템을 완전히 제거하는 처리를 결합했습니다.
- **의사결정**:
  - Q 키는 "손에 들고 있는 아이템"만 버립니다(수납만 된 아이템은 대상 아님). 손이 비어 있으면 무시합니다.
  - 버릴 때 줍기 시 껐던 콜라이더를 다시 활성화하여 상태 대칭(줍기↔버리기)을 유지합니다.
  - 버려진 아이템은 활성 상태로 씬에 남고 시작 시 캐싱된 아이템 목록에 그대로 존재하므로, 별도 재등록 없이 F 키로 다시 주울 수 있습니다.
  - 새 직렬화 필드 `_dropKey`는 씬 YAML에 값이 없으므로 필드 초기값(KeyCode.Q)이 자동 적용되어 씬 수정이 불필요합니다.
  - 플레이 모드 리플렉션 테스트로 줍기→버리기→재줍기 사이클(슬롯 비움, 전방 0.6m 바닥 배치, 재획득)을 검증했습니다.

### 🕒 2026-07-09 12:50 - Q 키로 손에 든 아이템 바닥에 버리기 추가
- **변경 목적**: 인벤토리 도입으로 사라졌던 "바닥에 내려놓기" 기능을 Q 키 전용 버리기로 복원
- **수정/추가된 파일**: [Player_ItemPickup.cs](file:///c:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정)
- **세부 변경점**:
  - `_dropKey`(기본 Q) 직렬화 필드 추가 및 Update 입력 분기 확장
  - `DropHeldItem()`: 들고 있는 슬롯을 비우고 아이템을 손에서 분리, 플레이어 전방 0.6m 바닥에 밀착 배치, 콜라이더 재활성화

## 📌 7단계: 인벤토리 HUD (화면 하단 슬롯 1~5)

### 사용자의 지시 프롬프트 원문
> 인벤토리 ui 만들어줘 화면 아래에 1번부터 5번칸으로 만들어줘 거기에 주운 아이템 뭔지 뜨게 해주고

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: UI Toolkit(UXML+USS+UIDocument) 기반 HUD를 채택하고, 표시 로직(`Inventory_UI`)과 인벤토리 데이터(`Player_ItemPickup`)를 분리(SRP)했습니다.
- **의사결정**:
  - `Player_ItemPickup`에 읽기 전용 조회 API(`HeldSlotIndex`, `GetItemInSlot(int)`, 공개 상수 `INVENTORY_SIZE`)만 추가하여 UI가 내부 배열에 직접 접근하지 못하도록 캡슐화를 유지했습니다.
  - 갱신 방식은 이벤트 대신 매 프레임 폴링을 채택 — 슬롯 5개의 라벨/클래스 갱신은 O(5)로 비용이 무시 가능하고, 픽업 스크립트에 이벤트를 추가하는 것보다 결합도가 낮습니다.
  - 슬롯 요소는 이름 규칙(slot-N, slot-N-item)으로 `OnEnable`에서 1회 캐싱하여 매 프레임 UQuery 탐색을 피했습니다.
  - 손에 든 슬롯 강조는 USS 클래스(slot--held) 토글로 처리했습니다(스타일과 로직 분리).
  - 아이템 표시 이름은 에셋 접두사(SI_Prop_/SI_Food_)를 제거하고 언더바를 공백으로 치환해 가독성을 확보했습니다.
  - PanelSettings는 ScaleWithScreenSize(1920x1080 기준)로 설정해 해상도 대응을 자동화했습니다.
  - 플레이 모드에서 아이템 2개를 줍고 게임 뷰 스크린샷으로 슬롯 표기와 강조 표시를 시각 검증했습니다.

### 🕒 2026-07-09 12:57 - 화면 하단 인벤토리 HUD(슬롯 1~5) 추가
- **변경 목적**: 인벤토리에 주운 아이템이 어떤 슬롯에 있는지, 현재 무엇을 들고 있는지 화면에서 확인 가능하도록 HUD 도입
- **수정/추가된 파일**: [Inventory_UI.cs](file:///c:/mainproject/Assets/Scripts/UI/Inventory_UI.cs) (신규), [InventoryHUD.uxml](file:///c:/mainproject/Assets/UI/InventoryHUD.uxml) (신규), [InventoryHUD.uss](file:///c:/mainproject/Assets/UI/InventoryHUD.uss) (신규), [InventoryPanelSettings.asset](file:///c:/mainproject/Assets/UI/InventoryPanelSettings.asset) (신규), [Player_ItemPickup.cs](file:///c:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정), [Player.unity](file:///c:/mainproject/Assets/Scene/Player.unity) (수정)
- **세부 변경점**:
  - `InventoryHUD.uxml/uss`: 하단 중앙 정렬 슬롯 5개(번호 라벨 + 아이템 이름 라벨), 반투명 박스 + 손에 든 슬롯 노란 테두리 강조 스타일
  - `Inventory_UI`: 슬롯 요소 캐싱 후 매 프레임 인벤토리 상태를 라벨/강조 클래스에 반영
  - `Player_ItemPickup`: `HeldSlotIndex`, `GetItemInSlot()` 공개 조회 API 추가, `INVENTORY_SIZE` public 전환
  - `Player.unity`: `InventoryUI` 게임 오브젝트 생성, UIDocument(UXML+PanelSettings) 및 `Inventory_UI` 부착

### 🕒 2026-07-09 13:03 - 인벤토리 HUD 슬롯 크기 확대
- **변경 목적**: 슬롯이 작아 아이템 이름 확인이 어렵다는 피드백에 따라 가독성 개선
- **수정/추가된 파일**: [InventoryHUD.uss](file:///c:/mainproject/Assets/UI/InventoryHUD.uss) (수정)
- **세부 변경점**:
  - 슬롯 박스 96×72 → 150×112, 테두리 2px→3px, 모서리 반경 8px→12px, 슬롯 간격 및 하단 여백 소폭 확대
  - 슬롯 번호 폰트 14px→20px, 아이템 이름 폰트 11px→16px, 이름 줄바꿈 대비 좌우 패딩 6px 추가

## 📌 8단계: 인벤토리 아이템 썸네일 이미지 표시

### 사용자의 지시 프롬프트 원문
> 인벤토리에 있는 템이 뭔지 알려주는걸 글이 아니라 아이템 이미지로 뜨게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 아이템별 아이콘 스프라이트를 수작업으로 만드는 대신, 줍는 순간 임시 카메라로 아이템의 3D 모습을 촬영(RenderTexture→Texture2D)하는 런타임 썸네일 생성기(`ItemIconGenerator`)를 도입했습니다.
- **의사결정**:
  - 촬영 대상은 원본이 아닌 복제본(Instantiate)을 화면 밖(y=-1000) 스튜디오 위치에 생성해 사용 — 원본이 손에 들려 있거나 비활성(수납) 상태여도 안전하게 촬영 가능합니다.
  - 프로젝트가 Built-in 렌더 파이프라인임을 확인하고 `Camera.Render()` 수동 호출 방식을 채택했습니다(URP였다면 다른 방식 필요).
  - 아이콘은 Dictionary 캐시로 아이템당 1회만 생성 — UI의 매 프레임 폴링은 캐시 조회 O(1)로 유지됩니다.
  - **디버깅 1**: 같은 프레임에 여러 아이템을 연속 촬영하면 `Object.Destroy`가 프레임 끝까지 지연되어 이전 복제본이 함께 찍히는 문제 발견 → 파괴 전 `SetActive(false)`로 즉시 숨겨 해결했습니다.
  - **디버깅 2**: 외접 구(bounding sphere) 기준 프레이밍은 납작한 아이템이 작게 찍힘 → 바운즈 8개 코너를 카메라 공간에 투영해 실제 보이는 크기에 맞추는 정밀 직교 프레이밍으로 개선했습니다.
  - `Scripts.UI` 네임스페이스 안에서 `Camera`가 프로젝트의 `Scripts.Camera` 네임스페이스로 해석되는 충돌은 `UnityEngine.Camera` 완전 수식으로 해결했습니다(기존 Player_FirstPersonHand와 동일한 관례).
  - 플레이 모드에서 토스트/뒤집개/곰인형 3종을 줍고 스크린샷으로 각 슬롯에 서로 다른 썸네일이 뜨는 것을 시각 검증했습니다.

### 🕒 2026-07-09 13:10 - 인벤토리 슬롯에 아이템 썸네일 이미지 표시
- **변경 목적**: 슬롯의 텍스트(아이템 이름)를 실제 아이템의 3D 촬영 이미지로 교체해 직관성 향상
- **수정/추가된 파일**: [ItemIconGenerator.cs](file:///c:/mainproject/Assets/Scripts/UI/ItemIconGenerator.cs) (신규), [Inventory_UI.cs](file:///c:/mainproject/Assets/Scripts/UI/Inventory_UI.cs) (수정), [InventoryHUD.uxml](file:///c:/mainproject/Assets/UI/InventoryHUD.uxml) (수정), [InventoryHUD.uss](file:///c:/mainproject/Assets/UI/InventoryHUD.uss) (수정)
- **세부 변경점**:
  - `ItemIconGenerator`: 복제본 스튜디오 촬영(투명 배경 직교 쿼터뷰, 128x128), 코너 투영 기반 정밀 프레이밍, 아이템별 캐싱, 임시 자원(카메라/RT/복제본) 즉시 정리
  - `InventoryHUD.uxml/uss`: 아이템 이름 Label을 76x76 아이콘 VisualElement(scale-to-fit 배경 이미지)로 교체
  - `Inventory_UI`: 라벨 텍스트 갱신 로직을 backgroundImage 갱신으로 교체

## 📌 9단계: 대쉬(좌Shift)와 스테미너 시스템 + 스테미너 UI

### 사용자의 지시 프롬프트 원문
> 왼쪽 shift 키를 누르면 대쉬를 하게 해줘 그리고 스테미너를 만들어서 대쉬랑 점프를 했을때 스테미너를 사용하게 하자 스테미너 ui도 만들고 화면 오른쪽 아래에 뜨게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 스테미너를 별도 매니저 클래스로 분리하지 않고 이동/점프의 소유자인 `Player_Movement`에 내장하되, UI에는 읽기 전용 프로퍼티(`StaminaNormalized`, `HasStaminaForJump`)만 노출해 캡슐화를 유지했습니다.
- **의사결정**:
  - 대쉬는 "이동 입력 + 좌Shift 유지 + 스테미너 잔량 > 0"의 AND 조건으로 발동하는 이동속도 배수(1.8배) 방식 — 별도 상태 머신 없이 매 프레임 재평가되어 스테미너 소진 시 자연스럽게 걷기로 복귀합니다.
  - 소모/회복 모델: 대쉬 중 초당 20 소모, 점프 시 즉시 15 소모(잔량 미달 시 점프 불가), 그 외 초당 12 회복. 회복은 춤추는 동안에도 진행됩니다.
  - 대쉬 중 다리/팔 스윙 주기에도 같은 배수를 적용해 발걸음과 이동 속도의 시각적 싱크를 유지했습니다.
  - 스테미너 바는 기존 InventoryHUD.uxml에 요소를 추가(UIDocument 1개 공유)하고, 갱신 스크립트는 SRP에 따라 `Stamina_UI`로 분리해 같은 InventoryUI 오브젝트에 부착했습니다.
  - 바 채움은 `style.width = Length.Percent()`로 처리하고, 점프 비용(15) 미달 시 USS 클래스 토글로 빨간색 경고를 표시합니다.
  - 플레이 모드에서 스테미너를 10으로 강제 설정해 점프 차단(`HasStaminaForJump=false`)과 빨간 바 표시를, 100 복원으로 초록 바를 각각 스크린샷 검증했습니다.

### 🕒 2026-07-09 13:22 - 좌Shift 대쉬, 스테미너 소모/회복, 우측 하단 스테미너 바 추가
- **변경 목적**: 이동에 강약(대쉬)을 부여하고 남용을 제한하는 스테미너 자원 시스템과 상태 시각화 UI 도입
- **수정/추가된 파일**: [Player_Movement.cs](file:///c:/mainproject/Assets/Scripts/Player_Movement.cs) (수정), [Stamina_UI.cs](file:///c:/mainproject/Assets/Scripts/UI/Stamina_UI.cs) (신규), [InventoryHUD.uxml](file:///c:/mainproject/Assets/UI/InventoryHUD.uxml) (수정), [InventoryHUD.uss](file:///c:/mainproject/Assets/UI/InventoryHUD.uss) (수정), [Player.unity](file:///c:/mainproject/Assets/Scene/Player.unity) (수정)
- **세부 변경점**:
  - `Player_Movement`: 대쉬/스테미너 직렬화 설정 필드 추가, 대쉬 조건 판정 및 이동속도 배수 적용, 점프 스테미너 게이트, `HandleStamina()` 소모/회복 처리, 걷기 사이클 배속, UI용 공개 프로퍼티 2종
  - `InventoryHUD.uxml/uss`: 우측 하단 stamina-root(라벨 + 배경 바 + 채움 바) 및 경고 스타일(stamina-bar-fill--low) 추가
  - `Stamina_UI`: 채움 바 너비를 스테미너 비율로 갱신, 점프 불가 시 빨간색 경고 클래스 토글
  - `Player.unity`: InventoryUI 오브젝트에 `Stamina_UI` 컴포넌트 부착

## 📌 10단계: 스테미너 UI를 GUI Pro 슬라이더 프리팹으로 교체

### 사용자의 지시 프롬프트 원문
> 스테미나 ui를 Assets/Assets_Zip/Layer Lab/GUI Pro-CasualGame/Prefabs/Prefabs_Component_Sliders/Slider_Icon05_Yellow.prefab 이걸로 변경해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 대상 프리팹이 uGUI(Slider) 기반이므로, UI Toolkit 자작 바를 제거하고 uGUI Canvas + 프리팹 인스턴스 방식으로 전환했습니다. `Stamina_UI`는 UIDocument 대신 `Slider`를 참조하도록 재작성했습니다.
- **의사결정**:
  - 프리팹은 `PrefabUtility.InstantiatePrefab`으로 인스턴스화해 프리팹 링크(원본 수정 시 자동 반영)를 유지했습니다 — 외부 에셋 원본은 수정하지 않는 팀 규칙 준수.
  - 씬에 Canvas가 없어 전용 `StaminaCanvas`(Screen Space Overlay, ScaleWithScreenSize 1920x1080)를 신설 — 기존 InventoryHUD의 PanelSettings와 동일한 해상도 대응 정책입니다.
  - 표시 전용 UI이므로 `slider.interactable = false`로 입력을 차단하고, EventSystem은 추가하지 않았습니다.
  - 점프 불가 경고는 USS 클래스 토글을 대체해 Fill 이미지 색상 틴트(원본 색 캐싱 후 빨간색 전환)로 구현했습니다.
  - 프리팹 원본 폭(924px)이 과도해 기존 바와 동일한 280px로 축소했습니다.
  - 검증 중 슬라이더가 갱신되지 않는 현상은 코드 결함이 아니라 에디터 포커스 상실로 플레이어 루프가 정지(frameCount 고정)한 것이 원인 — `Application.runInBackground` 임시 활성화 후 값 반영(0.1)과 빨간색 틴트를 스크린샷으로 검증했습니다.

### 🕒 2026-07-09 14:00 - 스테미너 바를 Slider_Icon05_Yellow 프리팹으로 교체
- **변경 목적**: 자작 UI Toolkit 스테미너 바를 GUI Pro-CasualGame 에셋의 노란색 슬라이더 프리팹으로 교체해 아트 품질 통일
- **수정/추가된 파일**: [Stamina_UI.cs](file:///c:/mainproject/Assets/Scripts/UI/Stamina_UI.cs) (수정), [InventoryHUD.uxml](file:///c:/mainproject/Assets/UI/InventoryHUD.uxml) (수정), [InventoryHUD.uss](file:///c:/mainproject/Assets/UI/InventoryHUD.uss) (수정), [Player.unity](file:///c:/mainproject/Assets/Scene/Player.unity) (수정)
- **세부 변경점**:
  - `Stamina_UI`: UIDocument/VisualElement 참조 제거, `RequireComponent(Slider)` 기반으로 재작성 — `slider.value` 갱신 + Fill 이미지 색상 틴트 경고
  - `InventoryHUD.uxml/uss`: stamina-root 요소와 stamina 관련 스타일 5종 제거 (인벤토리 슬롯은 유지)
  - `Player.unity`: `StaminaCanvas`(Canvas/CanvasScaler/GraphicRaycaster) 신설, 프리팹 인스턴스 `StaminaSlider`를 우측 하단 앵커(-28, 28)에 280px 폭으로 배치, `Stamina_UI` 부착, InventoryUI의 구버전 `Stamina_UI` 컴포넌트 제거

### 🕒 2026-07-09 14:09 - 스테미너 슬라이더 프리팹을 Slider_Basic01_DemoBlue로 재교체
- **변경 목적**: 사용자 재지정에 따라 노란색 슬라이더를 파란색 기본형 슬라이더로 교체
- **수정/추가된 파일**: [Player.unity](file:///c:/mainproject/Assets/Scene/Player.unity) (수정)
- **세부 변경점**:
  - 두 프리팹의 Slider 구성(FillRect, 핸들 없음, 0~1 범위)이 동일해 스크립트 수정 없이 씬의 인스턴스만 교체
  - 기존 `StaminaSlider` 인스턴스 제거 후 `Slider_Basic01_DemoBlue`를 동일 위치/폭(우측 하단, 280px)으로 인스턴스화하고 `Stamina_UI` 재부착
  - 플레이 모드에서 값 반영(0.1)과 경고 틴트를 재검증 — 단, 파란색 Fill 스프라이트에 빨간 틴트가 곱연산되어 경고색이 어두운 톤으로 표시됨(추후 색상 조정 여지)

## 📌 11단계: 손님 시스템 기반 — 햄버거 메뉴 데이터(ScriptableObject) 구축

### 사용자의 지시 프롬프트 원문
> 내가 만들려는게 플레이어가 ai 직원한테 말로 명령을 내리면 ai 직원이 그 명령을 듣고 요리를 만드는 게임인데 이 게임에 들어가야 하는 손님들이 필요해 (중략) 테이블 고정 방식이고 메뉴는 일단 식당이 햄버거 패스트 푸드 점으로 할거긴해 지금 있는 에셋들로 너가 메뉴도 만들어줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 손님(주문)과 AI 직원(조리) 시스템이 공유할 데이터 계약으로 `MenuItemData` ScriptableObject를 정의하고, `Assets_Used`에 이미 선별된 패스트푸드 에셋만으로 메뉴 6종을 데이터 에셋으로 구축했습니다.
- **의사결정**:
  - 메뉴를 코드 상수가 아닌 ScriptableObject로 분리 — 신메뉴 추가/밸런싱이 코드 수정 없이 에셋 생성/편집만으로 가능(데이터 주도 설계).
  - 레시피(재료 쌓는 순서)를 `IngredientType` enum 리스트로 메뉴 데이터에 포함 — "치즈버거 = 어떤 재료를 어떤 순서로 쌓는가"가 AI 직원 조리 로직의 작업 지시서가 되도록 설계했습니다. 재료 8종은 `Assets_Used`의 재료 프리팹(번 위/아래, 패티, 치즈, 양상추, 토마토, 양파, 피클)과 1:1 대응합니다.
  - 감자튀김/콜라는 재료 리스트를 비워두어 "조립형(버거)"과 "기계형(튀김기/음료기계)" 조리를 데이터 형태로 구분했습니다.
  - 완성품 모델은 Kenney 푸드킷 버거 4종(fbx)과 SimpleShopInteriors 프리팹(감자튀김/음료)을 GUID 참조로 연결했습니다.
  - 팀 룰(1-1, 1-3)에 따라 스크립트는 `Assets/_Project/Scripts/Data`(네임스페이스 `Data`), 데이터 에셋은 `Assets/_Project/ScriptableObjects/Menu`에 배치했습니다.

### 🕒 2026-07-09 14:52 - MenuItemData 스크립트 및 메뉴 에셋 6종 생성
- **변경 목적**: 햄버거 패스트푸드점 손님 주문/AI 직원 조리 시스템의 공통 기반이 될 메뉴 데이터 구축
- **수정/추가된 파일**: [MenuItemData.cs](file:///c:/mainproject/Assets/_Project/Scripts/Data/MenuItemData.cs) (신규), [Menu_Burger.asset](file:///c:/mainproject/Assets/_Project/ScriptableObjects/Menu/Menu_Burger.asset) (신규), [Menu_CheeseBurger.asset](file:///c:/mainproject/Assets/_Project/ScriptableObjects/Menu/Menu_CheeseBurger.asset) (신규), [Menu_DoubleBurger.asset](file:///c:/mainproject/Assets/_Project/ScriptableObjects/Menu/Menu_DoubleBurger.asset) (신규), [Menu_DoubleCheeseBurger.asset](file:///c:/mainproject/Assets/_Project/ScriptableObjects/Menu/Menu_DoubleCheeseBurger.asset) (신규), [Menu_Fries.asset](file:///c:/mainproject/Assets/_Project/ScriptableObjects/Menu/Menu_Fries.asset) (신규), [Menu_Cola.asset](file:///c:/mainproject/Assets/_Project/ScriptableObjects/Menu/Menu_Cola.asset) (신규)
- **세부 변경점**:
  - `MenuItemData`: 메뉴 ID/한글 표시명/가격/조리 시간/완성품 프리팹/재료 리스트 필드를 가진 ScriptableObject 및 `IngredientType` enum(8종) 정의, `CreateAssetMenu`로 에디터 생성 메뉴 등록
  - 메뉴 에셋 6종 생성: 햄버거(5/8초), 치즈버거(6/10초), 더블버거(8/13초), 더블치즈버거(9/15초), 감자튀김(3/6초), 콜라(2/2초) — 각각 완성품 모델(Kenney 버거 fbx 4종, SI_Food_Fries, SI_Food_Drink) 연결
  - 버거 4종에 아래→위 순서의 재료 레시피 기록, 감자튀김/콜라는 레시피 없음(기계 조리)
  - Unity 컴파일 및 콘솔 에러 0건 확인

## 📌 12단계: 손님 FSM 시스템 (주문 큐 · 좌석 · 스포너)

### 사용자의 지시 프롬프트 원문
> 가자 (— 11단계에서 제안한 손님 시스템 다음 단계 진행 승인: 주문서 클래스, 손님 FSM, 테이블/좌석 배치와 손님 스포너)

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 손님을 AI 모델 없이 FSM(유한 상태 기계)으로 구현 — 입장 → 착석 → 주문 → 대기 → 식사 → 퇴장의 상태 전이를 `Customer` 컴포넌트의 상태별 Update 분기로 처리하고, 주문은 `OrderManager` 싱글턴의 FIFO 큐로 손님(생산자)과 향후 AI 직원(소비자)을 분리(생산자-소비자 패턴)했습니다.
- **의사결정**:
  - `Order`는 MonoBehaviour가 아닌 순수 C# 클래스로 설계 — 씬 오브젝트가 아닌 시스템 간에 전달되는 데이터이기 때문. 상태(Pending→Cooking→Completed/Cancelled) 전이 메서드에 완료↔취소 경합 방어 로직 포함(취소된 주문은 완료 불가, 완료된 주문은 취소 불가).
  - 손님 외형은 SimplePeople 아트 프리팹을 그대로 쓰되 `Customer` 컴포넌트를 스폰 시 런타임 부착 — 외부 에셋 원본 무수정 원칙(팀 룰 4-2) 준수, 전용 프리팹 변형 생성 생략.
  - 이동은 NavMesh 대신 직선 웨이포인트 방식(`MoveTowards` + `RotateTowards`) — 장애물 없는 평지 매장 전제, 단순성 우선. 도착 판정은 제곱 거리 비교로 sqrt 회피.
  - 음식 수령은 이벤트 대신 주문 상태 폴링(`CurrentOrder.State == Completed`) — 손님 수가 적어 O(1)×n 폴링 비용이 무시 가능하고 AI 직원 시스템과의 결합도를 낮춤.
  - 좌석 반납은 퇴장 시작 시점(BeginLeaving)에 수행해 손님이 출구로 걸어가는 동안 다음 손님이 배정될 수 있도록 회전율 확보.
  - 오브젝트 풀링은 의도적으로 보류 — 손님 스폰 주기(15초)가 낮아 Instantiate/Destroy 비용이 미미(팀 룰 3-3의 대상인 고빈도 생성/파괴에 해당하지 않음). 추후 필요 시 도입.
  - 플레이 모드 검증으로 3가지 경로 모두 확인: ① 스폰→착석→주문 접수, ② 주문 완료→식사→퇴장→오브젝트 파괴+좌석 반납, ③ 인내심 소진→주문 취소→화내며 퇴장.

### 🕒 2026-07-09 15:03 - 손님 FSM·주문 큐·좌석·스포너 구현 및 씬 배치
- **변경 목적**: 햄버거 가게에 주기적으로 입장해 주문하고 식사 후 퇴장하는 손님 시스템의 MVP 구축
- **수정/추가된 파일**: [Order.cs](file:///c:/mainproject/Assets/_Project/Scripts/Gameplay/Order.cs) (신규), [OrderManager.cs](file:///c:/mainproject/Assets/_Project/Scripts/Gameplay/OrderManager.cs) (신규), [Seat.cs](file:///c:/mainproject/Assets/_Project/Scripts/Gameplay/Seat.cs) (신규), [Customer.cs](file:///c:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (신규), [CustomerSpawner.cs](file:///c:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (신규), [Player.unity](file:///c:/mainproject/Assets/Scene/Player.unity) (수정)
- **세부 변경점**:
  - `Order`/`OrderState`: 주문 1건의 런타임 데이터와 상태 전이(접수→조리→완료/취소) 캡슐화
  - `OrderManager`: 싱글턴 주문 큐 — 손님이 `CreateOrder`로 접수, AI 직원이 `TakeNextOrder`로 수령(취소 주문 자동 건너뜀)
  - `Seat`: 좌석 점유(Reserve/Release) 상태 관리, transform이 착석 위치/방향 정의
  - `Customer`: 5상태 FSM(MovingToSeat/Ordering/WaitingForFood/Eating/Leaving), 인내심 60초 기본값, 랜덤 메뉴 선택
  - `CustomerSpawner`: 15초 간격 스폰, 빈 좌석 탐색·배정, 만석 시 스킵, 퇴장 손님 정리
  - `Player.unity`: `Restaurant` 루트에 테이블 2개(SI_Prop_Table_02)·좌석 4개·스폰/출구 지점·`RestaurantSystems`(OrderManager+CustomerSpawner, 프리팹 5종/메뉴 6종/좌석 연결) 배치

## 📌 13단계: 손님 디테일 — 의자 배치, 걷기 애니메이션, 착석 자세

### 사용자의 지시 프롬프트 원문
> ai 직원은 다른 팀원이 만들고 있어 3번부터 가자 (— 12단계에서 제안한 "걷기 애니메이션, 착석 자세, 의자 배치" 승인)

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: SimplePeople의 애니메이터 컨트롤러(SimpleCharacter_5.0)는 상태만 있고 모션 클립이 거의 전부 비어 있음을 확인 — 클립 재생 대신 기존 Player_Movement와 동일한 프로시저럴 방식(바인드 포즈 중립 + transform.right 축 AngleAxis)으로 `CustomerAnimator`를 신설했습니다. 표시(애니메이션)와 행동(FSM)을 분리(SRP)해 Customer는 무수정, 스포너에 부착 1줄만 추가했습니다.
- **의사결정**:
  - 에셋 실측 기반 수치 결정: 의자 앉는면 1.055m(레이캐스트 측정), 테이블 상판 1.757m, 캐릭터 서있는 힙 높이 1.045m — 착석 시 루트 하강량을 "앉는면 높이 − 서있는 힙 높이"로 일반화.
  - 회전 부호를 눈대중이 아닌 수치 검증으로 확정: 허벅지 −90°(transform.right 축)가 무릎을 전방으로, 왼팔 +75°/오른팔 −75°(transform.forward 축)가 T포즈 팔을 몸 옆으로 내림.
  - **디버깅 1 (원인: Animator 간섭)**: 착석 손님의 힙이 y=−0.18로 땅속에 가라앉는 문제 → 프리팹의 Animator(빈 컨트롤러)가 힙 본을 바닥 앉기 자세로 끌어내리는 것이 원인. 손님 포즈는 전부 CustomerAnimator가 소유하므로 Awake에서 Animator를 비활성화해 해결.
  - **디버깅 2 (원인: T포즈 바인드)**: 플레이어는 씬 인스턴스라 팔이 내려간 포즈로 바인드가 캡처되지만 손님은 프리팹 원본(T포즈)에서 생성됨 → 팔 전용 회전 헬퍼(RotateArmFromBind)에 팔 내림 각도(_armDownAngle)를 명시적으로 합성해 해결.
  - 착석↔퇴장 전이 시 루트 y를 저장/복원(HandleRootHeight)해 이동 로직(수평 이동만 담당)과 높이 제어의 소유권 충돌을 방지.
  - 의자(SI_Prop_Chair_01, 깊이 1.1m)가 테이블(폭 1.83m)과 겹치지 않도록 좌석을 테이블 중심 ±1.1m → ±1.6m로 이동.
  - 검증: 플레이 모드 일시정지 상태에서 착석 4명(힙 1.06/목 1.97 직립, 팔 내림, 다리 전방 굽힘)과 보행 자세(직립, 다리 교차)를 스크린샷 + 뼈 좌표 수치로 이중 확인. 플레이 중 임시 캡처 카메라에서만 보이는 순간적 형상 왜곡은 프레임 중간 렌더링 아티팩트로 판정(실제 게임 카메라는 무관).

### 🕒 2026-07-09 15:30 - 의자 4개 배치, 손님 걷기 스윙·착석 자세 프로시저럴 애니메이션 구현
- **변경 목적**: 손님이 미끄러지듯 이동하고 허공에 서서 대기하던 MVP 상태를 시각적으로 완성 — 걷기 동작, 의자에 앉는 자세, 의자 소품 추가
- **수정/추가된 파일**: [CustomerAnimator.cs](file:///c:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerAnimator.cs) (신규), [CustomerSpawner.cs](file:///c:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정), [Player.unity](file:///c:/mainproject/Assets/Scene/Player.unity) (수정)
- **세부 변경점**:
  - `CustomerAnimator`: Customer 상태 기반 LateUpdate 포즈 적용 — 이동 중 다리/팔 반대 위상 스윙, 착석 중 허벅지 −90°/정강이 +90°/팔 전방 −15°, T포즈 팔 내림 ±75°, 착석 진입/이탈 시 루트 높이 저장·복원, 프리팹 Animator 비활성화
  - `CustomerSpawner`: 스폰 시 CustomerAnimator 부착 1줄 추가
  - `Player.unity`: 좌석 4개를 테이블 중심 ±1.6m로 이동, 좌석 위치에 SI_Prop_Chair_01 의자 4개를 테이블 방향으로 배치(Restaurant/Chairs 그룹)

## 📌 14단계: 손님 상태 UI(주문 말풍선·인내심 게이지) 및 입장 동선 개선

### 사용자의 지시 프롬프트 원문
> 1번부터 차례대로 다 하자 (— 13단계에서 제안한 ① 주문 말풍선, ② 인내심 게이지, ③ 입장 동선 개선 전체 승인)

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 손님 머리 위 월드 스페이스 캔버스(말풍선+게이지)를 코드로 조립하는 `CustomerStatusUI`를 신설하고, 동선은 좌석 뒤 경유지(approach point) 1개를 추가하는 최소 웨이포인트 방식으로 해결했습니다.
- **의사결정**:
  - **아이콘 재사용(DRY)**: 메뉴 아이콘을 새로 만들지 않고 팀 공용 유틸 `ItemIconGenerator`(8단계 작성, 런타임 3D 촬영+캐싱)에 `GetIcon(GameObject)` 오버로드를 추가해 재사용 — 기존 `GetIcon(PickupableItem)` API는 그대로 두고 내부 위임으로 하위 호환 유지. 촬영 로직 약 80줄의 중복을 방지했습니다.
  - 말풍선/게이지는 프리팹 없이 코드로 조립(스프라이트 없는 Image = 단색 사각형) — 외부 에셋 의존과 씬 수정 없이 스포너의 AddComponent 1줄로 완결.
  - 게이지는 `Customer.PatienceNormalized` 읽기 전용 프로퍼티만 노출(캡슐화 유지, 기존 Stamina UI와 동일한 폴링 관례). 폭 비례 축소 + 초록→빨강 색 보간.
  - 빌보드는 LateUpdate에서 메인 카메라 회전을 복사(Camera.main은 Start에서 1회 캐싱 — 매 프레임 탐색 금지 규칙 준수).
  - 동선은 NavMesh 대신 "좌석 뒤 1.2m 경유지" 단일 웨이포인트 채택 — 현재 레이아웃(개방형 홀)에서는 스폰↔경유지 직선이 테이블·이웃 의자와 교차하지 않음을 기하학적으로 확인. 입장/퇴장 모두 동일 경유지를 재사용.
  - 검증: 플레이 모드에서 감자튀김/햄버거 아이콘 말풍선 표시 스크린샷 확인, 인내심 4단계 샘플(0.91/0.68/0.37/0.15)에서 바 폭 비례·색 전환 수치 확인, 이동 손님이 좌석이 아닌 경유지를 목표로 이동함을 리플렉션으로 확인. 콘솔 에러/경고 0건.
  - 알려진 한계: 최종 착석 시 의자 등받이를 잠깐(약 0.3초) 통과하는 클리핑이 있음(테이블 관통 대비 시각적으로 경미하여 수용). 착석 애니메이션 도입 시 측면 진입으로 개선 여지.

### 🕒 2026-07-09 15:59 - 주문 말풍선·인내심 게이지 표시, 좌석 뒤 경유지 동선 적용
- **변경 목적**: 손님이 무엇을 주문했고 얼마나 기다렸는지 화면에서 즉시 파악 가능하게 하고, 손님이 테이블을 관통해 걷던 동선 문제 해소
- **수정/추가된 파일**: [CustomerStatusUI.cs](file:///c:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (신규), [Customer.cs](file:///c:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정), [ItemIconGenerator.cs](file:///c:/mainproject/Assets/Scripts/UI/ItemIconGenerator.cs) (수정), [CustomerSpawner.cs](file:///c:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정)
- **세부 변경점**:
  - `CustomerStatusUI`: 월드 스페이스 캔버스 코드 조립(말풍선 90px 반투명 배경 + 78px 메뉴 아이콘 RawImage, 게이지 90×12px 배경 + 86px 채움 바), WaitingForFood 상태에서만 표시, 카메라 빌보드, 아이콘 1회 할당 후 캐시 활용
  - `Customer`: `PatienceNormalized` 프로퍼티 추가, `_seatApproachDistance`(1.2m) 기반 좌석 뒤 경유지 계산, 입장(MovingToSeat)·퇴장(Leaving) 모두 경유지 우선 이동 후 목적지 이동
  - `ItemIconGenerator`: 캐시 키를 PickupableItem → GameObject로 일반화, `GetIcon(GameObject)` 오버로드 신설, 기존 API는 위임 유지
  - `CustomerSpawner`: 스폰 시 CustomerStatusUI 부착 1줄 추가

### 🕒 [2026-07-09 13:20] - 햄버거 매장 천장/외벽 정비 및 패스트푸드 인테리어 구성
- **변경 목적**: 벽 뒤 사물 투과 문제 해결, 천장 부재 보완, 매장 외부에서 햄버거 가게임을 알 수 있는 간판 추가, 매장 내부를 패스트푸드점 컨셉으로 재구성 (고기 진열대를 햄버거 재료 진열대로 교체)
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정), [M_Ceiling_Gray.mat](file:///C:/mainproject/Assets/Materials/M_Ceiling_Gray.mat) (신규)
- **세부 변경점**:
  - `ZomBBistro_Map/Ceiling/CeilingPlate` 신규 생성: 매장 전체(30x25)를 덮는 천장. 단색 회색 머티리얼(M_Ceiling_Gray) 적용, Cast Shadows Off로 설정해 실내 밝기 유지
  - 전면 벽 정렬: `SI_Env_Wall_Large_Window_06` 2장을 180도 뒤집힘 상태에서 정방향(rotY=0)으로 수정하고 5단위 격자에 스냅, `Window_05 (1)/(2)`의 미세 오차(x=4.95, 19.97)를 스냅해 벽 사이 틈 제거
  - `ZomBBistro_Map/Facades` 신규 생성: 좌/우/뒤 3면에 얇은 회색 외벽 패널을 덧대 실내 그림자가 벽 바깥면에 비치는 투과 현상 차단 (콜라이더 없음, 기존 벽이 충돌 담당)
  - `Signage/BurgerSho_Sign prefab` 추가: POLYGON city pack의 햄버거 폴사인을 지붕 위(15, 8.6, 1.5)에 2.5배 스케일로 배치해 외부 가시성 확보
  - `Kitchen/SI_Prop_ButcherCounter_01`(고기 포함 프리팹) 삭제 → `SI_Prop_ButcherCounter_02`(빈 진열대)로 교체 후, 하위 `IngredientDisplay` 그룹에 햄버거 재료 8종(번 상/하, 치즈, 피클, 양상추, 어니언, 패티, 토마토) x 2열 = 16개 진열
  - `ZomBBistro_Map/FastfoodProps` 신규 그룹: Assets_Used의 프리팹으로 카운터 위 트레이 3종 + 햄버거/감자튀김/음료/포장 버거/테이크아웃백 + 머니스택 2종, 주방에 FriesHeater_02/뒤집개/소화기/선반(Shelf_05) 배치 (CarRide는 요청에 따라 제외)


### 🕒 [2026-07-09 13:52] - 매장 내부 리모델링 (회색/빨강 테마, 창고, 주문 코너)
- **변경 목적**: 내부 벽 색상을 회색/빨강으로 통일, 햄버거 폴사인 그림자 실내 유입 차단, 손님 테이블 우측 집결 및 좌측 주문 코너 신설, 진열대 재료 증량, 불필요 주방 에셋 정리 후 좌측 후방을 재료 창고로 전환
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `Signage/BurgerSho_Sign prefab`의 모든 Renderer를 Cast Shadows Off로 설정해 실내 그림자 제거
  - 불필요 에셋 9종 삭제: Freezer_01/02/03, KitchenCounter_01, Cabinet_01, Counter_06, Shelf_02, Shelf_05, FireExtinguisher_01 (유지: Fryer, FriesHeater_01/02, CookingSurface+RangeHood(굽는곳), KitchenCounter_03(써는곳), SodaDispencer, ButcherCounter_02)
  - 내부 민벽 15장 메시 교체: 갈색(_05)/검정(_04) 변형을 회색(_01) 기본 + 빨강(_02) 포인트(옆벽 z=10, 뒷벽 x=15/25)로 통일
  - Dining 재배치: 좌측 부스 2개를 우측(x=23.5)으로 이동해 4부스 집결, 중앙 테이블+스툴도 우측(x=20, z=4.5)으로 이동
  - `ZomBBistro_Map/OrderZone` 신설: 좌측(x=5, z=8.5)에 카운터 + 레지스터 2대 + 메뉴판(손님 방향) + 머니스택
  - 진열대(`IngredientDisplay`) 재료 16개 → 48개 (8종 x 3열 x 2개)
  - `ZomBBistro_Map/Storage` 신설(좌측 후방): 통치즈 휠 13, 통양파 24, 통토마토 24(모두 자르기 전 원물), 패티 더미 20, 번 12, 양상추 5 = 총 98개 + 선반(Shelf_01 이전) + 걸레통/물자국 이동
  - 메인 카운터 메뉴판(Sign_Menu) 180도 회전해 손님 시선 방향으로 변경


### 🕒 [2026-07-09 14:03] - 창고 재료 선반 적재 및 주방기기 키높이 배치
- **변경 목적**: 바닥에 나열돼 있던 창고 재료들을 선반 위로 적재(창고다운 연출), 음료 디스펜서/감자튀김 진열대를 받침 카운터 위로 올려 실사용 키 높이에 맞춤
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `Storage` 하위에 SI_Prop_Shelf_01 선반 3개(Shelf_A 뒷벽, Shelf_B/C 왼벽) 신규 배치
  - 선반 메시의 상향 노멀 정점을 클러스터링해 보드 윗면 높이(0.77/1.55/2.32/3.29) 추출 후, 바닥 재료 98개를 삭제하고 94개를 보드 위에 재배치 (치즈 휠 8, 양상추 3, 통양파 30, 통토마토 30, 패티 더미 15, 번 8)
  - 주방 뒷줄에 SI_Prop_KitchenCounter_01 받침 3개(x=7.5/22.5/27.5) 추가, 그 위(y=1.5)로 FriesHeater_01/02와 SodaDispencer_01 이동


### 🕒 [2026-07-09 15:10] - 도로 차량 순환 주행 + 충돌 넉백 + 맵 경계 투명 벽
- **변경 목적**: 길가에 차/오토바이가 계속 다니는 연출 추가, 차량에 치이면 플레이어가 날아가는 상호작용 준비, 플레이어가 맵 밖으로 나가지 못하도록 투명 경계벽 설치
- **수정/추가된 파일**: [VehiclePatrol.cs](file:///C:/mainproject/Assets/Scripts/VehiclePatrol.cs) (신규), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `VehiclePatrol.cs`: 차량을 전방 방향으로 등속 주행시키고 도로 X 범위(-60~82)를 벗어나면 반대편으로 순간이동해 무한 루프. OnTriggerEnter에서 "Player" 태그 감지 시 진행방향+위쪽 임펄스 넉백 (Rigidbody 기반이면 AddForce, CharacterController 기반이면 ApplyKnockback(Vector3) SendMessage로 위임 — 플레이어 씬 합병 후 Player_Movement에 ApplyKnockback 구현 필요)
  - Road 그룹의 차량 3대(차 1, 오토바이 2)에 VehiclePatrol + 키네마틱 Rigidbody + 트리거 BoxCollider(렌더러 바운드 기반) 부착, 반대 차선에 차량 1대 추가 복제 (총 4대, 차선별 양방향 2대씩)
  - `Boundaries` 루트 오브젝트 신설: 맵 가시 범위(x -30~75, z -45~32) 4면에 높이 12m 투명 BoxCollider 벽 설치 (렌더러 없음)
  - 플레이 모드 테스트로 4대 전원 각자 방향(+x 차선 2대, -x 차선 2대) 주행 확인

---

## 📌 15단계: 핵심 오브젝트 프리팹화 및 Maps 씬 통합 배치

### 사용자의 지시 프롬프트 원문
> player 신에 있는 player랑 손님 생성기랑 인벤토리 ui 스테미너 ui 다른 곳에서도 사용할 수 있게 프리펩 같은것들로 변화해서 Assets/Prefabs 폴더에 넣어줘
> 지금 만든 프리펩들을 Maps 씬에 적절하게 다 배치해줘 어색하거나 뭐 이상하지 않게 잘 배치해

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: Player 씬의 4개 핵심 오브젝트(Player, RestaurantSystems(손님 생성기), InventoryUI, StaminaCanvas)를 프리팹 에셋으로 추출한 뒤, Maps 씬(ZomBBistro 매장)에 인스턴스를 배치하고 씬 종속 참조를 재연결했습니다.
- **의사결정**:
  - **씬 참조 분리 원칙**: 프리팹 에셋은 씬 오브젝트를 참조할 수 없으므로, `CustomerSpawner`의 `_spawnPoint`/`_exitPoint`/`_seats`는 프리팹에 포함하지 않고 배치 대상 씬에서 재연결하는 구조를 유지. 에셋 참조(`_customerPrefabs` 5종, `_menuChoices` 6종)는 프리팹에 그대로 보존됨을 확인.
  - **자동 탐색 폴백 활용**: Inventory_UI/Stamina_UI/Player_FirstPersonHand/Player_ItemPickup은 참조가 비면 `FindFirstObjectByType` 등으로 자동 연결되는 기존 설계 덕분에 추가 배선 없이 동작.
  - **Maps 씬 배치**: Player는 카운터 뒤(7.5, 0, 16) 남향 배치(매장 직원 동선), 손님 스폰/퇴장 지점은 정문(15,0,0) 바로 안쪽, 좌석은 다이닝 부스 4개의 벤치 위치에 Seat 5개 배치(장식용 착석 NPC 자리와 경유지가 벽을 통과하는 동쪽 벽면 자리는 제외 — 손님이 벽을 뚫는 연출 방지).
  - **카메라 연동**: Maps의 Main Camera에는 CameraRig가 없어 1인칭 시점이 불가능하므로 CameraRig를 추가하고 프리팹 내부 앵커(FirstPersonCameraAnchor/ThirdPersonCameraAnchor)와 연결.
  - 검증: 플레이 모드에서 1인칭 시점, 인벤토리 슬롯 1~5, 스태미너 바, 정문 손님 입장을 스크린샷으로 확인. 콘솔 에러/경고 0건.

### 🕒 [2026-07-09 16:24] - 4종 프리팹 생성 및 Maps 씬 배치
- **변경 목적**: Player 씬 전용이던 플레이어/손님 생성기/인벤토리 UI/스태미너 UI를 재사용 가능한 프리팹으로 전환하고, 실제 게임 무대인 Maps 씬에 통합
- **수정/추가된 파일**: [Player.prefab](file:///C:/mainproject/Assets/Prefabs/Player.prefab) (신규), [RestaurantSystems.prefab](file:///C:/mainproject/Assets/Prefabs/RestaurantSystems.prefab) (신규), [InventoryUI.prefab](file:///C:/mainproject/Assets/Prefabs/InventoryUI.prefab) (신규), [StaminaCanvas.prefab](file:///C:/mainproject/Assets/Prefabs/StaminaCanvas.prefab) (신규), [Player.unity](file:///C:/mainproject/Assets/Scene/Player.unity) (수정 — 원본 오브젝트를 프리팹 인스턴스로 연결), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - Player 씬의 Player/RestaurantSystems/InventoryUI/StaminaCanvas를 `Assets/Prefabs/`에 프리팹으로 추출 (씬 원본은 프리팹 인스턴스로 자동 연결)
  - Maps 씬에 `Restaurant` 그룹 신설: CustomerSpawnPoint(15,0,1.2)/CustomerExitPoint(13.8,0,1.2) 정문 안쪽 배치, `Seats` 하위에 부스 벤치 위치 Seat 5개(테이블 방향 forward) 배치, RestaurantSystems 프리팹 인스턴스 추가 후 스폰/퇴장/좌석 참조 재연결
  - Player 프리팹을 카운터 뒤(7.5,0,16) 남향으로, InventoryUI/StaminaCanvas 프리팹을 루트에 배치 (StaminaCanvas 인스턴스화 시 스케일 0 이슈를 (1,1,1)로 복구)
  - Main Camera에 CameraRig 컴포넌트 추가 및 _camera/_playerMovement/1·3인칭 앵커 연결

---

## 📌 16단계: 프리팹 전체 언팩, 맵 충돌 처리, 1인칭 시점 개선 및 내 집 출입 연출

### 사용자의 지시 프롬프트 원문
> Unity Maps 씬에 배치한 프리팹들 다 오브젝트로 바꿔줘 지금 SI_Env_Wall_Large_Window_05 (1) 이런 윈도우들이 지금 창문인데 다 뚫리거든 창문 부분은 막아줘
> 지금 다 뚫리는데? ;;; 너 한거 맞아?
> 지금 플레이 상태로 벽에 비비면 안쪽이나 벽 뒤쪽이 보이거든 안 보이게 해주고, 아래를 보면 플레이어 자신 몸이 보이는데 그것도 안 보이게 해줘. 가게 앞에있는 노란집을 내 집으로 지정할거라서 상호작용키(F키) 누르면 집에 들어가는 듯이 화면이 까매지는 연출도 해줘. 그리고 2초 뒤에 다시 화면이 보이면서 집에서 나온듯이 플레이어 위치랑 시선 처리가 되게 해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 씬의 최상위 프리팹 인스턴스 533개를 `PrefabUtility.UnpackPrefabInstance`(Completely)로 일반 오브젝트화하고, 충돌 부재의 근본 원인이 창문 5장이 아니라 ZomBBistro_Map 전체(메시 445개 중 435개 콜라이더 없음)임을 진단해 MeshCollider를 일괄 부착했습니다. 1인칭 개선 2건은 카메라 near clip 축소 + 그림자 전용 렌더링 전환으로, 집 출입 연출은 페이드 오버레이 + 암전 중 텔레포트 코루틴으로 구현했습니다.
- **의사결정**:
  - 창문 벽은 메시에 유리 구멍이 뚫려 있어 MeshCollider로는 창문 부분이 막히지 않음 → 벽면 전체를 덮는 BoxCollider(두께 0.05→0.3 확장, 고속 이동 터널링 방지) 채택.
  - **디버깅 (원인: 표본 오류)**: 창문만 처리 후에도 통과 재현 → 플레이어 이동은 `_controller.Move()` 기반으로 물리를 존중함을 확인, 실제 원인은 맵 전체의 콜라이더 부재. 정적 맵이므로 MeshCollider(non-convex) 435개 일괄 부착으로 해결(부모 콜라이더는 부모 메시만 담당하므로 자식 메시에도 각자 부착).
  - 벽 밀착 시 뒷면 투시는 카메라 near plane(0.3)이 벽을 관통하는 것이 원인 → 0.05로 축소.
  - 1인칭 몸 숨김은 렌더러 비활성화 대신 `ShadowCastingMode.ShadowsOnly` 채택 — 그림자는 유지되고, B키 3인칭/감정표현 관찰 시점에서는 복원(기존 `CameraRig.IsFirstPersonActive` 구독 패턴 재사용).
  - 내 집은 가게 정면의 노란 집(Building_T_prefab)으로 확정. 단일 메시라 문 오브젝트가 없어 포치 계단 앞에 빈 오브젝트(HomeDoor)를 상호작용 지점으로 배치, 거리 판정(3m) + F키로 트리거. 텔레포트 시 CharacterController 내부 위치 캐시와의 충돌을 막기 위해 껐다 켬, 암전 중 이동 방지를 위해 Player_Movement를 일시 비활성화.
  - 검증: 플레이 모드에서 코루틴 직접 호출로 페이드아웃→텔레포트(26.8, 0, -14, yaw 0)→페이드인→이동 재활성화 전 시퀀스와 몸 숨김(ShadowsOnly)을 수치·스크린샷으로 확인. 콘솔 에러 0건.

### 🕒 [2026-07-09 17:15] - 프리팹 533개 언팩, 맵 콜라이더 일괄 부착, near clip·몸 숨김·집 출입 연출
- **변경 목적**: 프리팹 인스턴스의 독립 오브젝트화, 맵 전체 통과 버그 해결, 1인칭 시점 품질 개선, 내 집(노란 집) 출입 연출 추가
- **수정/추가된 파일**: [Player_BodyVisibility.cs](file:///C:/mainproject/Assets/Scripts/Player_BodyVisibility.cs) (신규), [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (신규), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - Maps 씬 최상위 프리팹 인스턴스 533개 완전 언팩 (잔여 프리팹 연결 0개)
  - 창문 벽 5장에 벽면 전체 BoxCollider(5×9.1×0.3), ZomBBistro_Map 하위 메시 435개에 MeshCollider 일괄 부착 (콜라이더 없는 메시 0개 달성)
  - Main Camera nearClipPlane 0.3 → 0.05
  - `Player_BodyVisibility`: 1인칭일 때 캐릭터 스킨 12종을 ShadowsOnly로 전환, 3인칭/감정표현 시 복원 (Player에 부착)
  - `Home_Entrance`: F키 상호작용 → 0.4초 페이드아웃 → 암전 2초(중간에 플레이어를 ExitPoint 위치/시선으로 텔레포트) → 0.4초 페이드인 (HomeDoor에 부착)
  - 씬에 FadeCanvas(sortingOrder 999, CanvasGroup + 검은 Image 오버레이)와 HomeDoor/ExitPoint(노란 집 포치 계단 앞, 거리 방향 시선) 신설 및 참조 연결
  - **디버깅 (원인: 상호작용 지점 오배치)**: "문 앞에서 F를 눌러도 반응 없음" 제보 → 실제 현관문은 집 동쪽이 아니라 서쪽 벽(x=19.3, z=-16.3, 포치 바닥 y=1.0)에 있음을 궤도 스크린샷+레이캐스트 벽면 스캔으로 확인. HomeDoor를 문 앞(18.8, 1.0, -16.3)으로, ExitPoint를 문을 등진 서향(18.2, 1.05, -16.3, yaw 270)으로 이동하고 판정 거리를 3→3.5m로 확대. 계단 아래 잔디/계단 중간/포치 위 3개 지점 모두 판정 통과 확인(계단 단차 0.2 < stepOffset 0.3으로 등반 가능)
  - **3인칭 카메라 시선 보정**: "3인칭에서 시선 기준이 머리가 아니라 발 같다" 제보 → ThirdPersonCameraAnchor(높이 2.8m, 후방 6.5m)의 하향 피치 18°는 시선 수렴점이 캐릭터 발목 높이(≈0.7m)가 됨을 삼각비로 확인(6.5×tan18°≈2.11m 하강). 머리 높이(≈1.65m)에 수렴하도록 피치를 10°로 보정 — Maps 씬 인스턴스(언팩 상태)와 Player.prefab 에셋 양쪽에 적용해 일관성 유지
  - **3인칭 오버숄더(배그풍) 구도 전환**: 보정 후에도 "배그 3인칭과 다르게 어색하다" 제보 → 원인은 각도가 아니라 구도 자체(후방 6.5m 상공의 원거리 추격캠 = MMO풍). 앵커를 오버숄더 값으로 교체: localPos (0.55, 2.0, -4.6) — 오른쪽 어깨 치우침 + 머리 위 높이 + 근접 거리, 피치 6°. 스크린샷 3회 반복 비교(2.8m는 과근접)로 캐릭터가 화면 좌측 1/3·상반신 중심에 오는 프레이밍 확정. 씬·프리팹 동시 적용
  - **3인칭 오비탈 피치 도입 ([CameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/CameraRig.cs) 수정)**: "위를 보는 처리가 없어 어색하다" 제보 → 기존 마우스 피치는 고정 앵커 위치에서 카메라가 고개만 드는 방식이라 위를 보면 캐릭터가 화면 밖으로 사라짐. 3인칭 한정으로 어깨 높이 피벗(_thirdPersonPivotHeight=1.6m) 중심의 공전(orbit) 방식으로 변경 — 위를 보면 카메라가 내려가고 아래를 보면 올라가 캐릭터가 화면에 유지됨(1인칭 로직은 무변경). 플레이 모드 리플렉션 검증에서 pitch -40°시 카메라가 지면 아래(y=-1.05)로 뚫리는 문제 발견 → 지면 위 0.2m 하한 클램프 추가
  - **3인칭 중앙 구도 전환 + 카메라 벽 충돌 처리**: 어깨 오프셋이 어색하다는 피드백으로 앵커 X 0.55→0 (정중앙, 씬·프리팹 동시 적용). CameraRig에 스피어캐스트(반지름 0.25) 기반 충돌 처리 추가 — 피벗→카메라 경로가 막히면 충돌 지점까지 당김(배그식). 시작 시 겹친 콜라이더(플레이어 자신)는 SphereCast 특성상 자동 무시, 트리거(순찰 차량)는 QueryTriggerInteraction.Ignore로 제외. 플레이 모드 검증 3케이스: 개활지(당김 없음), 소품 뒤(SI_Food_Fries 앞까지 당김), 벽 등짐(x=-3.1 희망 → x=0.25로 당김) 모두 통과
