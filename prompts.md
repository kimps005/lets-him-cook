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

---

## 📌 17단계: 차량 충돌 시 플레이어 넉백(날아가기) 연결

### 사용자의 지시 프롬프트 원문
> 플레이어가 차랑 부딪히면 날라가게 하고 싶어

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 차량 쪽(`VehiclePatrol`)은 14단계에서 이미 `SendMessage("ApplyKnockback", ...)`를 호출하도록 준비되어 있었으므로, 수신 측인 `Player_Movement`에 `ApplyKnockback(Vector3)` 공개 메서드를 구현해 파이프라인을 완성했습니다.
- **의사결정**:
  - 플레이어는 CharacterController 기반(Rigidbody 없음)이므로 물리 임펄스 대신 속도 주입 방식 채택 — 수평 성분은 별도 넉백 속도(`_knockbackVelocity`)로 보관 후 매 프레임 `Vector3.MoveTowards`로 0까지 감쇠(기본 12 m/s²), 수직 성분은 기존 중력 파이프라인(`_verticalVelocity.y`)에 그대로 주입해 점프/중력 로직을 재사용(DRY).
  - 넉백 중에도 이동 입력을 막지 않음(넉백 속도가 입력 이동에 합산) — 별도 상태 머신 없이 최소 구현.
  - 춤(감정표현) 중에는 이동 처리가 생략되어 넉백이 무시되는 엣지 케이스 발견 → `ApplyKnockback`에서 춤 상태를 즉시 해제하도록 방어 처리.
  - **디버깅 (원인: 태그 누락)**: 코드만으로는 발동하지 않음 — Maps 씬의 Player 오브젝트와 Player.prefab 에셋의 태그가 "Untagged"라 `CompareTag("Player")` 필터를 통과하지 못하는 것이 근본 원인. 씬 인스턴스와 프리팹 양쪽에 "Player" 태그를 설정해 해결.
  - 검증: 플레이 모드에서 플레이어를 오토바이 주행 경로에 배치 → 충돌 직후 위치가 (20.22, 0.00) → (20.50, 0.26)으로 진행방향+위쪽으로 상승 확인(넉백 발동). 컴파일 오류/콘솔 경고 0건.

### 🕒 [2026-07-10 10:03] - Player_Movement에 ApplyKnockback 구현 및 Player 태그 설정
- **변경 목적**: 차량(VehiclePatrol)에 치였을 때 플레이어가 날아가는 넉백 상호작용 완성 (14단계에서 예고된 후속 작업)
- **수정/추가된 파일**: [Player_Movement.cs](file:///C:/mainproject/Assets/Scripts/Player_Movement.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Player 태그), [Player.prefab](file:///C:/mainproject/Assets/Prefabs/Player.prefab) (수정 — 루트 태그)
- **세부 변경점**:
  - `Player_Movement`: `ApplyKnockback(Vector3)` 공개 메서드 신설(수평→넉백 속도, 수직→중력 파이프라인 주입, 춤 상태 자동 해제), `_knockbackVelocity` 필드와 감쇠 설정(`_knockbackDecayPerSecond`, 인스펙터 조정 가능) 추가, 최종 이동 벡터에 넉백 속도 합산
  - Maps 씬 Player 오브젝트와 Player.prefab 루트의 태그를 "Untagged" → "Player"로 변경 (VehiclePatrol의 CompareTag 필터 통과 조건)

### 🕒 [2026-07-10 10:12] - 넉백 세기 병맛 튜닝 (엄청 높고 멀리 날아가게)
- **변경 목적**: "차랑 충돌하면 병맛 느낌으로 엄청 높고 멀리 날아가게" 요청 반영 — 과장된 코미디 연출로 넉백 세기 상향
- **수정/추가된 파일**: [VehiclePatrol.cs](file:///C:/mainproject/Assets/Scripts/VehiclePatrol.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 차량 4대 직렬화 값)
- **세부 변경점**:
  - 넉백 세기 상향: 수평 14 → 35 m/s, 수직 7 → 20 m/s (최고 높이 약 10m — 맵 경계 투명벽 12m를 넘지 않는 선으로 제한해 맵 탈출 방지)
  - 스크립트 기본값과 씬에 배치된 차량 4대(차 2, 오토바이 2)의 직렬화 값을 모두 동일하게 변경 (직렬화 필드는 씬 값이 우선이므로 양쪽 갱신 필수)
  - 플레이 모드 검증: 충돌 직후 약 10m 높이(y=9.75 관측)까지 떠오르고 도로 방향으로 수십 미터 비행(82m 지점의 경계벽 도달) 확인, 콘솔 에러/경고 0건. 같은 차선 후행 차량에 연속으로 치이면 저글링되듯 재차 날아가는 현상은 병맛 연출로 수용

---

## 📌 18단계: 손님 길거리 동선 — 길가 스폰 → 정문 입장 → 식사 → 길가 소멸

### 사용자의 지시 프롬프트 원문
> 지금 손님을 식당 입구에서 생성되고 없어지게 되어있는데 이걸 길에서 생겨서 식당에 들어오고 음식을 다 먹고 식당을 나온뒤 길에서 사라지게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 손님 FSM은 그대로 두고 이동 경로에만 "정문 경유지" 개념을 추가 — 스포너가 정문 경유지 배열(길가→매장 안 순서)을 주입하면, 입장 시 순방향으로 통과해 좌석으로 가고 퇴장 시 역방향으로 통과해 길가 소멸 지점으로 나간다.
- **의사결정**:
  - **경유지 재사용(DRY)**: 입장/퇴장이 같은 경유지 배열을 공유(입장 순방향, 퇴장 역방향 인덱스 순회) — 좌석 뒤 경유지(14단계)와 동일한 웨이포인트 패턴을 확장한 것으로, NavMesh 없이 최소 구현.
  - **하위 호환**: `_doorWaypoints`가 비어 있으면 기존 동선(스폰→좌석 직행) 그대로 동작 — Player.unity 씬의 RestaurantSystems와 프리팹 에셋은 무수정으로 기존 동작 유지.
  - **경로 기하 검증**: 길가 스폰(24,0,-3)→문밖(15,0,-1.5) 직선은 매장 전면 벽(z=0)과 평행하게 인도 위를 지나고, 문밖→문안(15,0,1.2)은 정문(SI_Env_Wall_Large_Door_01, x=15) 정중앙을 수직 통과. 스폰/소멸 지점은 차선(z=-6.8, -11.1)을 침범하지 않는 인도(z=-3)에 배치.
  - 정문 경유지 위치는 Transform 참조가 아닌 스폰 시점 월드 좌표로 캐싱(손님별 배열 복사) — 이동 중 씬 오브젝트 파괴에 대한 방어.
  - 검증: 플레이 모드에서 손님 3명의 전체 사이클 추적 — 길가 스폰 → 정문 통과(16.8, 2.3 지점 확인) → 부스 착석(23.5, 4.0) → 퇴장 시 정문 역통과 → 길가 보행(8.7, -2.5) → 소멸 지점(6,0,-3) 도달 후 파괴 확인. 소멸은 지점 0.05m 이내 도달 시에만 발생하므로 경로 완주가 보장됨. 콘솔 에러/경고 0건.

### 🕒 [2026-07-10 10:25] - 손님 정문 경유지 시스템 및 길거리 스폰/소멸 지점 이전
- **변경 목적**: 손님이 매장 안에서 갑자기 나타나고 사라지던 것을, 길에서 걸어와 정문으로 입장하고 식사 후 정문으로 나가 길에서 사라지는 자연스러운 동선으로 개선
- **수정/추가된 파일**: [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정), [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `Customer`: `Initialize`에 정문 경유지 매개변수 추가(기본값 null — 하위 호환), 입장 시 경유지 순방향 통과 후 좌석 이동, 퇴장 시 좌석 뒤 경유지 → 경유지 역방향 → 길가 소멸 지점 순서로 이동
  - `CustomerSpawner`: `_doorWaypoints` 직렬화 필드 추가(비워두면 기존 직행 동선), Initialize에 전달
  - Maps 씬: CustomerSpawnPoint를 (15,0,1.2)→(24,0,-3) 길가로, CustomerExitPoint를 (13.8,0,1.2)→(6,0,-3) 반대쪽 길가로 이동, `Restaurant/DoorWaypoints` 그룹 신설(DoorOutside(15,0,-1.5), DoorInside(15,0,1.2)) 후 스포너에 연결

### 🕒 [2026-07-10 10:38] - 손님 벽/의자 관통 수정 (문 개구부 실측 정렬 + 복도 경유 동선)
- **변경 목적**: 손님이 정문 옆 벽과 매장 중앙 테이블/의자를 뚫고 다니는 문제 제보 수정
- **수정/추가된 파일**: [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정), [Seat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Seat.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - **원인 1 (벽 관통)**: 레이캐스트 스캔으로 정문 개구부가 x=10.05~14.95임을 실측 — 문벽 피벗(x=15)이 개구부 오른쪽 모서리라, x=15에 놓았던 경유지를 지나는 손님의 몸 절반이 벽에 걸침. 정문 경유지 2개를 개구부 중심 x=12.5로 이동해 해결
  - **원인 2 (의자 관통)**: 문안→좌석 접근점 대각선 직선이 중앙 테이블 세트(SI_Prop_ChairTables_01)를 관통. 0.5m 격자 점유 스캔으로 통행 가능 공간(서쪽 수직 복도 x<20, 중앙 수평 복도 z=6.0~7.5)을 실측하고 복도 경유 동선으로 변경
  - `Seat`: 선택적 `_entryWaypoint` 필드 추가 — 복도에서 좌석으로 꺾어 들어오는 진입 지점 (비워두면 기존 직행)
  - `Customer`: 입장 [정문 경유지 → 좌석 진입점 → 좌석 뒤 접근점 → 착석], 퇴장은 전체 역순으로 확장
  - Maps 씬: DoorWaypoints를 [문밖(12.5,-1.5) → 문안(12.5,1.2) → 홀 진입(17,6.5)] 3개로 확장, 좌석 5개 각각에 복도 위 진입 경유지(접근점 x, z=6.5) 생성·연결
  - 검증: 전 구간(스폰→문→홀→좌석 5종, 퇴장 역방향)을 0.2m 간격 박스 스윕(반경 0.25m)으로 사전 검사해 전부 통과 확인 후, 플레이 모드에서 손님 4명의 이동 좌표를 폴링하며 몸통 크기 OverlapBox 겹침 검사 — 이동 중 가구/벽 겹침 0건, 문 중앙(12.6, 1.2) 통과 및 길가 소멸 확인. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 10:45] - 손님 착석 등받이 관통 수정 (옆면 진입 방식으로 변경)
- **변경 목적**: 손님이 좌석 뒤 접근점에서 벤치 등받이를 정면으로 뚫고 앉는 문제 제보 수정 — 의자 옆으로 미끄러져 들어가 앉도록 변경
- **수정/추가된 파일**: [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - **원인**: "좌석 뒤 접근점"(등받이 뒤 1.2m)은 등받이 없는 의자(Player 씬) 기준 설계 — Maps 씬 부스 벤치는 등받이가 있어 접근점→좌석 마지막 구간이 등받이를 전신 관통
  - `Customer`: 좌석 진입 경유지(EntryWaypoint)가 있는 좌석은 등받이 뒤 접근점 단계를 입장/퇴장 모두 생략 — [복도 진입점 → 좌석] 직선 옆면 진입 (진입 경유지 없는 좌석은 기존 접근점 방식 유지로 하위 호환)
  - Maps 씬: 좌석 진입 경유지 5개를 (접근점 x) → (좌석 x, z=6.5)로 이동 — 이동이 좌석 x선을 벗어나지 않아 등받이(x축 평면)와 테이블을 구조적으로 가로지르지 않음
  - 표면 높이 프로파일링으로 잔여 한계 확인: 옆면 진입 마지막 약 1.5m는 벤치 방석(높이 0.87m) 위를 통과해 하반신이 방석에 겹침 — 벤치 중앙 착석 구조상 불가피하며 등받이 전신 관통 대비 시각적으로 경미하여 수용 (개선하려면 착석 지점을 벤치 끝으로 이동 필요)
  - 검증: 플레이 모드에서 입장 손님 2명이 좌석 x선상으로 착석(20.73/23.43 — 좌석 x와 0.03 오차), 퇴장 손님이 복도선(z=6.49) 경유 후 길가 소멸 확인. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 10:56] - 창고/주방 켄니 푸드킷 소품 흰색 렌더링 수정 (팔레트 텍스처 재연결)
- **변경 목적**: 창고 진열 재료(치즈/양파 등)와 주방 소품이 원래 색을 잃고 흰색으로 보이는 문제 제보 수정
- **수정/추가된 파일**: [M_KenneyColormap.mat](file:///C:/mainproject/Assets/Assets_Used/M_KenneyColormap.mat) (신규), Assets/Assets_Used 하위 fbx 20종 임포트 설정(.meta) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - **원인**: Kenney food-kit 모델들을 `Assets/Assets_Used/`로 복사할 때 팔레트 텍스처(`colormap.png`)가 함께 오지 않아, fbx 내장 재질의 외부 텍스처 링크가 끊겨 순백색 렌더링 (원본 텍스처는 `Assets_Zip/kenney_food-kit`에 존재)
  - 팔레트 텍스처를 연결한 공용 재질 `M_KenneyColormap.mat` 신규 생성(Standard, 무광), Assets_Used의 fbx 20종(cheese, burger 4종, onion 2종, fries, meat-patty, 조리도구 등)에 임포터 Material Remap 적용
  - **디버깅 (원인: 언팩된 씬 참조)**: 리매핑 후 흰색이 마젠타(참조 끊김)로 변화 — 씬 오브젝트들이 16단계에서 프리팹 언팩되어 fbx 내장 재질을 직접 참조하고 있었고, 리매핑으로 내장 재질이 생성되지 않자 null 참조가 됨. 씬 전체에서 null 재질 슬롯 렌더러 중 메시가 Assets_Used 출신인 169건에 공용 재질을 일괄 재할당해 해결 (시티팩 Building_N의 null 슬롯 5건은 무관한 기존 상태라 보존)
  - 검증: 창고 선반 스크린샷으로 치즈(노랑)/양파(갈색)/토마토(빨강)/양상추(초록)/번(베이지) 색 복원 확인, 씬 내 텍스처 없는 흰색 재질 렌더러 0건(켄니 계열), 콘솔 에러/경고 0건
  - 커밋 유의: fbx 20종의 .meta 변경 + 신규 .mat/.meta가 함께 커밋되어야 다른 팀원 환경에서도 색이 복원됨 (팀 룰 6-1)

---

## 📌 19단계: 창고 선반 정리 — 천판 재료 제거 + F키 꺼내기/되돌려놓기 상호작용

### 사용자의 지시 프롬프트 원문
> 사진에서 맨위는 물건을 놓는곳이 아니니까 배치한거 없애주고 이제 여기서 물건들을 f키를 누르면 물건을 빼고 다시 정리할 수 있게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 기존 아이템 픽업 시스템(Player_ItemPickup — F 줍기/1~5 슬롯/Q 버리기)을 재사용 — 선반 재료 71개에 PickupableItem 마커만 부착하고, "되돌려놓기(정리)"는 PickupableItem이 시작 시점 원위치(부모/위치/회전)를 기억했다가 복귀하는 방식으로 확장.
- **의사결정**:
  - **기존 시스템 재사용(DRY)**: 선반 전용 상호작용 클래스를 신설하지 않고 마커 컴포넌트 부착만으로 편입 — 인벤토리 UI/아이콘 생성(ItemIconGenerator)도 자동 연동.
  - **F키 우선순위**: 손에 아이템을 들고 원위치 수평 2m 이내면 "되돌려놓기", 아니면 "줍기" — 한 키로 두 동작을 문맥에 따라 분기(별도 키 추가 없이 최소 UX).
  - **수평 거리 판정 전환**: 기존 3D 거리 판정으로는 상단 칸(보드 높이 2.32m) 아이템이 플레이어 루트(y=0)에서 항상 2m 밖이라 집을 수 없음 → 줍기/되돌려놓기 모두 수평(XZ) 거리로 판정 변경.
  - 원위치 스냅샷은 Awake 1회 캡처 — 중간에 Q로 바닥에 버렸다가 다시 주워도 "정리" 시에는 항상 최초 선반 자리로 복귀(정리 의미 보존).
  - 검증: 플레이 모드 리플렉션 호출로 3케이스 확인 — ① 선반 앞 줍기 성공(onion, Hand_Right_jnt 부착), ② 원거리(10m) 되돌려놓기 거부, ③ 선반 앞 되돌려놓기 성공(원위치 오차 0.1 미만, 원부모 Shelf_B 복귀, 콜라이더 재활성, 인벤토리 슬롯 비움). 콘솔 에러/경고 0건.

### 🕒 [2026-07-10 11:05] - 선반 천판 재료 15개 삭제, 선반 재료 F키 꺼내기/정리 시스템
- **변경 목적**: 선반 천판(물건 놓는 칸 아님)에 잘못 배치된 재료 제거, 창고 선반 재료를 F키로 꺼내고 같은 키로 원래 자리에 되돌려놓는 정리 상호작용 추가
- **수정/추가된 파일**: [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정), [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `PickupableItem`: Awake에서 원위치(부모/위치/회전) 캡처, `OriginPosition` 프로퍼티와 `ReturnToOrigin()` 메서드 추가
  - `Player_ItemPickup`: F키에 `TryReturnHeldItem()` 우선 분기 추가(들고 있는 아이템의 원위치 근처면 되돌려놓기), 줍기/되돌려놓기 거리 판정을 수평(XZ) 기준으로 변경(상단 칸 도달성)
  - Maps 씬: Shelf_A/B/C 천판(y>3.0) 재료 15개 삭제(치즈 5, 토마토 5, 양상추 5), 남은 선반 재료 71개에 PickupableItem 부착

### 🕒 [2026-07-10 11:08] - 음료 선반(Shelf_Drinks)에 동일 적용
- **변경 목적**: 19단계 정리 시스템을 음료 선반에도 확장 적용 요청 반영
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - Shelf_Drinks 천판(y>3.0) 음료 6개 삭제, 남은 음료 48개에 PickupableItem 부착 (코드 변경 없음 — 기존 시스템 자동 편입)
  - 검증: 플레이 모드에서 음료 줍기(SI_Food_Drink, 손 부착) → 되돌려놓기(원위치·원부모 Shelf_Drinks 복귀) 성공, 콘솔 에러/경고 0건

### 🕒 [2026-07-10 11:17] - 줍기 대상 발광 하이라이트 + 인벤토리 선택 커서 분리
- **변경 목적**: "지금 F를 누르면 뭘 집는지 알 수 없다" 문제 해결(대상 발광 강조), 손이 비어 있어도 1~5키로 인벤토리 슬롯 선택(커서 이동)이 가능하도록 개선
- **수정/추가된 파일**: [Player_PickupHighlighter.cs](file:///C:/mainproject/Assets/Scripts/Player_PickupHighlighter.cs) (신규), [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정), [Inventory_UI.cs](file:///C:/mainproject/Assets/Scripts/UI/Inventory_UI.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정), [Player.prefab](file:///C:/mainproject/Assets/Prefabs/Player.prefab) (수정)
- **세부 변경점**:
  - `Player_ItemPickup`: 매 프레임 줍기 후보를 계산해 `CurrentPickupCandidate`로 공개(되돌려놓기 가능 상황이면 후보 없음 — F 동작과 표시 일치), `TryPickup`이 같은 프레임의 후보를 그대로 사용, `SelectedSlotIndex`(선택 커서) 추가 — 1~5키는 빈 슬롯이어도 커서를 이동시키고 빈 슬롯 선택 시 손을 비움, 장착 시 커서 동기화
  - `Player_PickupHighlighter`(신규): 줍기 후보의 렌더러에 재질 인스턴스를 만들어 에미션 발광 펄스(노랑, 사인 왕복) 적용, 후보 변경/비활성화 시 원본 공유 재질 복원 + 인스턴스 파기(누수 방지). 재질 인스턴스 방식이라 같은 공유 재질을 쓰는 다른 아이템에 영향 없음
  - `Inventory_UI`: 슬롯 강조(slot--held)의 기준을 손에 든 슬롯 → 선택된 슬롯으로 변경
  - Maps 씬 Player와 Player.prefab 양쪽에 Player_PickupHighlighter 부착
  - 검증: 플레이 모드에서 선반 앞 이동 시 최근접 양파 1개만 노란 발광(스크린샷 확인, 에미션 키워드/색 수치 확인), 멀어지면 후보 해제 + 재질 원본 복구(_EMISSION 꺼짐, 인스턴스 아님) 확인. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 11:25] - 화면 중앙 십자 에임 + 조준 기반 줍기 대상 선택
- **변경 목적**: 최근접 기준 선택이 "원하는 걸 못 가져가는" 문제 제보 — 화면 중앙 십자 에임으로 플레이어가 직접 조준한 아이템을 집도록 변경
- **수정/추가된 파일**: [Crosshair_UI.cs](file:///C:/mainproject/Assets/Scripts/UI/Crosshair_UI.cs) (신규), [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정), [Player.prefab](file:///C:/mainproject/Assets/Prefabs/Player.prefab) (수정)
- **세부 변경점**:
  - `Player_ItemPickup`: 줍기 후보 선정을 최근접 방식 → 화면 중앙 레이캐스트(`FindAimedItem`)로 교체 — 카메라 뷰포트 중앙(0.5,0.5)에서 레이(사거리 8m, 트리거 무시)를 쏘아 첫 명중 콜라이더의 부모에서 PickupableItem 탐색, 다른 물체에 가려지면 후보 없음(자연스러운 가림 판정), 인벤토리 소지품·수평 2m 초과 아이템 제외. 카메라 부재 시 기존 최근접 방식 폴백. `Camera.main`은 Start 1회 캐싱(팀 룰 3-1), 폴더 네임스페이스(Scripts.Camera)와의 충돌로 UnityEngine.Camera 명시
  - `Crosshair_UI`(신규): 화면 정중앙 십자(+) 에임을 코드로 조립(오버레이 캔버스 sortingOrder 500 — 페이드 999 아래, 12px 십자 바 2개 + 그림자로 밝은 배경 대비 확보, raycastTarget 비활성)
  - Maps 씬 Player와 Player.prefab 양쪽에 Crosshair_UI 부착
  - 검증: 플레이 모드에서 카메라 정조준 테스트 — 하단 칸 양파 조준 시 해당 양파가 후보+발광, 허공 조준 시 후보 없음, 윗칸 양파 몸통 조준 시 해당 양파로 전환(카메라가 보드보다 낮으면 보드가 가려 후보 제외되는 가림 판정 정상 확인). 게임 화면 스크린샷으로 십자 에임·조준 발광·인벤토리 선택 커서 동시 표시 확인. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 11:38] - 손에 든 아이템 세우기(가로로 눕는 문제 수정) + 십자 에임 확대
- **변경 목적**: 콜라 등 아이템이 손 뼈대 축을 따라 가로로 눕게 들리는 문제 수정(모든 아이템 공통), 십자 에임이 작다는 피드백 반영
- **수정/추가된 파일**: [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정), [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (주석 수정), [Crosshair_UI.cs](file:///C:/mainproject/Assets/Scripts/UI/Crosshair_UI.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정), [Player.prefab](file:///C:/mainproject/Assets/Prefabs/Player.prefab) (수정)
- **세부 변경점**:
  - **디버깅 (원인: 실행 순서)**: 장착 시 1회 세우기 보정은 이후 프레임에서 팔 애니메이션이 손 뼈대를 회전시키며 무효화(수직 0도→67.7도 관측). LateUpdate 매 프레임 보정으로 바꿔도 `Player_FirstPersonHand`(DefaultExecutionOrder 100)가 그 뒤에 팔을 카메라 앞으로 회전시켜 다시 기울어짐(37.8도) → `Player_ItemPickup`에 DefaultExecutionOrder(150)을 부여해 모든 팔 포즈 확정 후 최종 보정되도록 해결
  - `Player_ItemPickup`: `KeepHeldItemUpright()`(LateUpdate) 신설 — 든 아이템을 매 프레임 월드 기준 수직(플레이어 바라보는 방향 + 아이템별 오프셋)으로 유지. 손 축 기반 localRotation 방식 제거
  - `Crosshair_UI`: 십자 크기 12/2px → 18/3px (코드 기본값 + 씬/프리팹 직렬화 값 동시 갱신)
  - 검증: 플레이 모드에서 줍기 직후·여러 프레임 경과 후 모두 수직 각도 0.0도 유지, 1인칭 화면에서 콜라가 빨대 위로 향하게 세워져 들림(스크린샷). 컴파일 직후 플레이 진입 시 1회 관측된 missing script/OrderManager 경고는 클린 세션 재현 테스트에서 0건으로 일시적 현상 확인. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 11:43] - 마우스 휠 인벤토리 슬롯 이동
- **변경 목적**: 숫자 키(1~5) 외에 마우스 휠로도 인벤토리 슬롯을 이동할 수 있게 요청 반영
- **수정/추가된 파일**: [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정)
- **세부 변경점**:
  - 슬롯 선택 공통 로직을 `SelectSlot(int)`으로 추출(DRY) — 숫자 키와 휠이 동일 동작 공유(커서 이동 + 아이템 있으면 장착 / 빈 칸·동일 슬롯이면 손 비움)
  - `HandleScrollSelection()` 신설: `Mouse ScrollWheel` 축 입력으로 휠 위=이전 슬롯, 아래=다음 슬롯, 양 끝에서 반대편으로 순환(모듈러 연산)
  - 검증: 플레이 모드 리플렉션 테스트 — 줍기 후 슬롯0 장착 → 슬롯1(빈칸) 선택 시 커서 이동+손 비움 → 슬롯0 재선택 시 재장착, 0에서 휠 위 순환 인덱스 4 확인. 콘솔 에러/경고 0건

---

## 📌 20단계: 주방 도마 썰기 시스템 (F 홀드로 원물 → 썰린 재료)

### 사용자의 지시 프롬프트 원문
> 여기에 치즈랑 토마토랑 양파를 올려놓을수 있게 해주고 여기서 f키를 꾹 누르고 있으면 썰린 치즈, 썰린 토마토, 썰린 양파가 나오게 해줘 썰린 토마토, 썰린 치즈, 썰린 양파는 에셋 파일에 프리펩으로 있을거니까 그걸로 사용해

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 도마(cutting-board-japanese)에 `CuttingBoard` 컴포넌트를 부착 — 썰 수 있는 재료를 들고 F를 누르면 도마 위 앵커에 배치되고, F를 계속 홀드하면 1.5초 후 원물이 파괴되며 썰린 프리팹이 생성된다. 결과물엔 PickupableItem+MeshCollider를 부여해 에임 줍기 체계에 자동 편입.
- **의사결정**:
  - **썰린 프리팹 선정**: Assets_Used에 프리팹으로 존재하는 SI_Food_Ingredients_Cheese/Tomato/Onion 채택 (버거 토핑 슬라이스 — 진열대(IngredientDisplay)와 동일 에셋으로 일관성 유지)
  - **F키 충돌 회피 설계**: 도마 위 원물은 줍기 때 꺼진 콜라이더를 유지 → 에임 레이가 통과해 "썰기용 F 홀드"가 "다시 줍기"와 충돌하지 않음. 원물 이름 접두사 매핑(cheese/onion/SI_Food_Organic_Tomato)에 없는 아이템(콜라 등)은 도마에 올라가지 않음
  - **소유권 이전 API**: Player_ItemPickup에 `TakeHeldItem()` 공개 메서드 신설 — 도마가 인벤토리에서 아이템을 꺼내가는 표준 통로 (직접 배열 조작 대신 캡슐화 유지)
  - UX: F 다운으로 배치 → 그대로 홀드하면 곧바로 썰기 진행(놓고 다시 누를 필요 없음), 써는 동안 재료가 좌우로 흔들리는 연출, 도마에서 멀어지면 진행도 리셋
  - **디버깅 (원인: 앵커 높이)**: 썰린 치즈가 에임으로 안 집힘 → 앵커(도마 피벗+0.06)가 도마 윗면(콜라이더 실측 1.53)보다 낮아 결과물이 도마에 파묻혀 도마 콜라이더가 레이를 선점. 앵커를 도마 윗면+0.005로 올려 해결
  - 검증: 플레이 모드 전체 흐름 — 창고 치즈 에임 줍기 → 도마 배치(손 비워짐/도마 점유) → 썰기 완료(원물 파괴, Sliced_ 생성, PickupableItem/콜라이더 부여, 도마 비워짐) → 썰린 치즈 에임 재줍기 성공. 음료 등 비대상 매핑 거부, 양파/토마토 매핑 정상 확인. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 13:12] - CuttingBoard 컴포넌트 및 도마 썰기 배선
- **변경 목적**: 주방 써는 작업대에서 치즈/토마토/양파를 올려놓고 F 홀드로 썰린 재료를 얻는 조리 상호작용 추가
- **수정/추가된 파일**: [CuttingBoard.cs](file:///C:/mainproject/Assets/Scripts/CuttingBoard.cs) (신규), [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — TakeHeldItem API), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `CuttingBoard`: 근접(수평 2m) + F 다운 시 썰기 가능 재료 배치, F 홀드 1.5초에 썰린 프리팹으로 교체, 흔들림 연출, 이름 접두사→프리팹 매핑(인스펙터 편집 가능)
  - `Player_ItemPickup`: `TakeHeldItem()` — 손에 든 아이템의 소유권을 외부로 이전
  - Maps 씬: cutting-board-japanese에 CuttingBoard 부착, CuttingPoint 앵커(도마 윗면 1.535) 생성, 썰기 매핑 3종(치즈/토마토/양파 → SI_Food_Ingredients_*) 연결

### 🕒 [2026-07-10 13:18] - 굽는 곳 패티 굽기 + CuttingBoard→IngredientProcessor 일반화
- **변경 목적**: 굽는 곳(CookingSurface)에서 패티를 F 홀드로 굽는 기능 요청 — 도마 썰기와 동작이 동일하므로 컴포넌트를 범용 "재료 가공대"로 일반화해 공유(DRY)
- **수정/추가된 파일**: [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (CuttingBoard.cs에서 개명·일반화), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `CuttingBoard` → `IngredientProcessor` 개명: AssetDatabase.RenameAsset으로 GUID 보존(도마의 기존 컴포넌트/직렬화 유지), 필드 개명은 `FormerlySerializedAs`(_cuttables→_recipes, _cutHoldSeconds→_processHoldSeconds, slicedPrefab→resultPrefab)로 도마의 레시피 3종 무손실 이전 확인
  - `_resultNamePrefix` 필드 신설(도마 "Sliced_", 그릴 "Cooked_") — 결과물 이름이 원물 접두사 매핑과 재매칭되어 무한 재가공되는 것을 방지
  - Maps 씬: SI_Prop_CookingSurface_01(굽는 곳)에 IngredientProcessor 부착, GrillPoint 앵커(그릴 윗면 실측 1.447+0.005) 생성, 레시피 [SI_Food_Ingredients_Patty → meat-patty(켄니 구운 패티)] 연결
  - 검증: 플레이 모드 전체 흐름 — 창고 생패티 에임 줍기 → 그릴 배치 → 굽기 완료(Cooked_meat-patty 생성, PickupableItem/콜라이더 부여) → 그릴 위 구운 패티 스크린샷 확인. 도마 레시피 3종 보존 확인. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 13:24] - 창고 양파/토마토 크기 확대 및 간격 재배치
- **변경 목적**: Shelf_B의 양파/토마토가 너무 작다는 피드백 — 크기를 약 2배로 키우고 커진 크기에 맞게 진열 간격 재조정
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - 양파 스케일 0.6 → 1.2(지름 약 0.15→0.30m), 토마토 스케일 0.65 → 1.15(약 0.17→0.30m)
  - 커진 지름에 맞춰 진열 밀도 조정: 양파 줄당 8→6개(간격 0.32m), 토마토 8→5개(간격 0.40m — 각진 형태라 여유 확보), 초과분 9개 삭제
  - 스케일 적용 후 렌더러 바운드 기준으로 바닥면이 선반 보드에 밀착되도록 y 보정
  - 검증: 스크린샷으로 크기·간격 확인, 좌표 검사로 균등 간격(0.40m) 확인

### 🕒 [2026-07-10 13:34] - 가공 산출 개수(치즈 5/토마토·양파 3) + 같은 종류 쌓기 시스템
- **변경 목적**: 썰기 산출량을 재료별로 차등(치즈 5개, 토마토/양파 3개)하고, 산출물을 같은 종류끼리 위로 쌓을 수 있게 요청 반영
- **수정/추가된 파일**: [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정), [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정), [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `IngredientProcessor`: Recipe에 `resultCount` 추가(0 이하는 1로 방어) — 가공 완료 시 N개를 각 조각의 실측 렌더러 높이만큼 위로 쌓아 탑 형태로 생성, 산출물에 `IsStackable=true` 부여
  - `PickupableItem`: `IsStackable` 런타임 플래그 추가 — 가공 산출물만 쌓기 대상 (선반 원물을 연속으로 모으는 기존 동작과 충돌 방지)
  - `Player_ItemPickup`: F키 우선순위를 [① 같은 종류 위에 쌓기 → ② 원위치 정리 → ③ 줍기]로 확장 — 쌓기 대상(둘 다 IsStackable + 이름 동일)을 조준하면 대상 윗면 위에 밑면 밀착 배치 + 콜라이더 재활성. 줍기 후보 갱신도 쌓기 대상이면 하이라이트 유지하도록 조정(F 동작과 발광 표시 일치)
  - Maps 씬: 도마 레시피 산출 개수 치즈 5/토마토 3/양파 3, 그릴 패티 1 설정
  - 검증: 플레이 모드 — 치즈 썰기 시 5장이 정확한 두께 간격(0.024m)으로 쌓여 생성, 맨 위 조각 에임 줍기 → 남은 스택 조준 시 쌓기 후보 인식 → 쌓기 성공(원래 높이 1.633 복원, 손 비움, 콜라이더 재활성). 스택 스크린샷 확인. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 14:06] - 재료 진열대(ButcherCounter) 내부 재료 전체 제거
- **변경 목적**: 진열대 보관함 안에 장식으로 배치돼 있던 재료 오브젝트 제거 요청 반영
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - SI_Prop_ButcherCounter_02 하위 `IngredientDisplay` 그룹 삭제 — 햄버거 재료 8종 x 6개 = 48개 + 빈 컨테이너 그룹 (11단계에서 장식용으로 배치했던 것)
  - 검증: 스크린샷으로 진열대 내부가 비워진 것 확인

---

## 📌 21단계: 김밥천국식 재료통 시스템 (진열대 재료 보관/꺼내기)

### 사용자의 지시 프롬프트 원문
> 이 유튜브에 나온 게임은 김밥천국 알바 시뮬레이터라는 게임인데 여기서 하는 재료 보관 방식을 조금 응용하고 싶은데 지금 우리 게임에서 뭘 수정해야 할까
> 저 7개에 피클 프리펩 포함해서 8개 하고 통당 최대 수량을 10개로 해서 진행해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: Kimbap Heaven Simulator의 재료통(배트) 방식 응용 — 비워둔 진열대(ButcherCounter) 트레이에 재료 전용 통(`IngredientBin`) 8칸을 배치. 통은 아이템을 낱개 오브젝트로 두지 않고 "종류+수량"만 저장하며, 수량은 통 안에 실제 재료 모형이 쌓이는 것으로 시각화(잔량이 한눈에 보임).
- **의사결정**:
  - **상호작용**: 재료를 들고 통 조준+F → 넣기(실물 파괴, 수량+1), 빈손 조준+F → 꺼내기(프리팹 생성해 손에, 수량-1). 통마다 허용 재료 접두사 1종 — 다른 재료는 거부. 이웃 통과의 구분은 화면 중앙 레이의 첫 명중 콜라이더 == 자기 콜라이더 판정
  - **F키 이중 처리 방지(실행 순서 설계)**: IngredientBin에 DefaultExecutionOrder(200) 부여 — Player_ItemPickup(150)이 같은 프레임 F를 먼저 소화한 뒤 통이 동작해, 꺼낸 아이템이 같은 프레임에 다시 처리되는 경합 차단
  - **되돌려놓기 충돌 차단**: 통에서 꺼낸 아이템은 생성 지점(통 위)이 원위치로 캡처되므로 F "정리"가 통 넣기와 충돌 → PickupableItem에 `OriginReturnEnabled` 플래그 추가, 통 산출물은 false (썰린 재료 쌓기 규약 IsStackable=true는 유지)
  - **지급 API**: Player_ItemPickup에 `TryGiveItem()` 신설 — 통이 아이템을 인벤토리 빈 슬롯에 직접 지급하고 손에 장착 (인벤토리 만석이면 거부되어 재고 유지)
  - **피클 예외**: 피클은 원물 수급처(선반/가공)가 없어 통 초기 재고 10으로 시작 — 추후 피클 원물 추가 시 initialCount 0으로 전환 권장
  - 검증: 플레이 모드 전체 흐름 — 치즈 썰기→썰린 치즈를 통에 넣기(수량+1, 손 비움)→빈손 꺼내기(손에 장착, 수량-1, OriginReturnEnabled=false)→재삽입(이름 규약 일치) 성공. 이웃 통 조준 구분(치즈 통 조준 시 토마토 통 false), 잘못된 재료 거부(치즈→토마토 통 수량 0 유지), 피클 초기 재고 10 시각화(스크린샷 — 트레이의 기존 초록 칸막이 8칸과 통 배치 일치) 확인. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 14:27] - IngredientBin 컴포넌트 및 진열대 재료통 8칸 배치
- **변경 목적**: 손질/조리한 재료를 진열대 통에 종류별로 보관하고 꺼내 쓰는 김밥천국식 재료 관리 도입
- **수정/추가된 파일**: [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (신규), [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정 — OriginReturnEnabled), [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — TryGiveItem, 정리 차단 검사), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `IngredientBin`: 허용 접두사/프리팹/최대·초기 수량 설정, 조준 판정용 BoxCollider, 재고 모형 스택 시각화(콜라이더 제거, 실측 높이 적층), 넣기/꺼내기/거부 로직
  - Maps 씬: 진열대 트레이 실측(x 9.7~15.3, y 1.22, z 18.99) 위에 `IngredientBins` 그룹 신설, 통 8칸(썰린 치즈/토마토/양파, 구운 패티, 번 하/상, 양상추, 피클) 간격 0.8m 배치, 전부 최대 10개·피클만 초기 10개

### 🕒 [2026-07-10 14:50] - 재료통 칸 정렬·라벨 + 가공 산출물 묶음(한 번에 들기) 시스템
- **변경 목적**: ① 통 모형이 칸막이와 어긋나 보이는 문제 수정, ② 각 칸에 어떤 재료가 들어가는지 라벨 표시, ③ 썰고 나서 F 한 번으로 산출물 전부 들기(통에서 꺼낼 때만 하나씩)
- **수정/추가된 파일**: [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정 — 묶음 지원), [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정 — 묶음 산출), [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — 라벨/정렬/묶음 수납), [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — 방어 가드), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - **칸 정렬 원인 진단**: 수평 레이캐스트로 칸막이 실측(7개, 0.1m 두께, 0.8m 간격) — 통 위치(9.7~15.3)는 이미 칸 중심과 정확히 일치했고, 어긋나 보인 원인은 SI 프리팹의 피벗이 모서리에 있어 모형이 한쪽으로 쏠린 것 → 재고 모형/가공 조각을 렌더러 바운드 중심 기준으로 수평 정렬해 해결
  - **묶음(Bundle) 시스템**: `PickupableItem`에 `UnitCount`/`SetAsBundle`/`ConsumeUnits` 추가 — 가공대가 산출 조각 N개를 부모 하나에 쌓아 단일 묶음으로 생성(F 한 번에 통째로 들림), 재료통은 묶음을 낱개 수만큼 수납(공간 부족 시 부분 수납, 나머지는 손에 유지), 꺼낼 때는 항상 1개
  - `IngredientBin`: 칸 라벨(TextMesh, 맑은 고딕 OS 폰트로 한글 표시, 직원 방향 35도 기울임) 생성, Start에서 씬에 저장된 잔여 모형 자동 정리(수량-시각 일치 보장)
  - `Customer`: 대기 중 주문 참조 유실 시(에디터 도메인 리로드 등) 예외 스팸 대신 퇴장하는 방어 가드 추가 — 사용자 플레이 세션에서 관측된 NullReferenceException(203행) 대응
  - **디버깅 (원인: 플레이 중 편집)**: 트레이 위 (Clone) 잔여물 25개와 라벨 크기 설정 유실 — 사용자의 플레이 세션이 진행 중인 상태에서 편집 작업이 이뤄져 플레이 종료와 함께 롤백된 것. 에디트 모드 확인 후 재적용, 라벨 크기 0.045→0.014 축소(겹침 해소)
  - 검증: 플레이 모드 — 치즈 썰기 시 단일 묶음(UnitCount=5, 조각 5개 적층) 생성 → F 한 번에 5장 통째로 들림 → 통 수납 시 수량 +5·손 비움 → 꺼내기 시 1개만(통 4) 확인. 라벨 8칸 표시·크기 정상, 피클 초기 재고 10개 칸 중앙 적층 좌표 확인. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 15:02] - 진열대 칸막이 틀 덮개 판 설치 (재료는 판 위에 배치)
- **변경 목적**: 재료가 진열대의 높은 초록 칸막이 틀과 겹쳐 보이는 문제 — 틀 위를 판으로 덮어 가리고 재료를 판 위에 올리도록 요청 반영
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - 진열 개구부 전체를 실측(경사진 틀이 z 17.6~19.35, 최고 1.86까지 분포 — 처음엔 뒷줄만 덮어 노출 잔존, 전수 레이캐스트 재검사로 범위 확정)하고, 틀 전체를 감싸는 덮개 판(`BinTrayPlate`, 큐브 6.4×0.68×1.8, 윗면 y=1.87, M_Ceiling_Gray)을 진열대 자식으로 설치 — 초록 틀이 시야에서 완전히 사라짐
  - 재료통 8칸을 판 윗면(y 1.22→1.87)으로 이동 — 재고 모형이 판 위에 쌓이고 라벨도 함께 상승
  - **작업 노트**: 이번에도 사용자 플레이 세션이 켜진 상태로 확인되어(통에 재료를 채워 테스트 중이던 상태) 플레이 종료 후 에디트 모드에서 작업 — 플레이 중 편집 방지 원칙 재확인
  - 검증: 양방향(주방/홀) 스크린샷으로 틀 완전 은폐 확인, 판 밖 노출 지점은 진열대 자체 옆면 구조뿐임을 레이캐스트로 확인. 플레이 모드에서 피클 재고 10개가 판 위(y 1.87)에 적층·꺼내기 정상(수량 9), 콘솔 에러/경고 0건

### 🕒 [2026-07-10 15:07] - 덮개 판 두께 축소 (0.68m → 0.04m)
- **변경 목적**: 덮개 판이 너무 두껍다는 피드백 — 틀 꼭대기에 얹힌 얇은 선반 판 형태로 변경
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - BinTrayPlate 두께 0.68m(틀 전체 매립) → 0.04m(틀 상단 1.856 위에 얹힘, 윗면 y=1.87 유지 — 통/재고 위치 무변경)
  - 얇아지면서 판 아래로 초록 틀이 그림자 속에 살짝 보이지만, 틀이 판을 받치는 선반 구조로 자연스럽게 읽히고 재료와의 겹침은 없음
  - 검증: 주방/홀 양방향 스크린샷으로 두께·외관 확인, 플레이 모드에서 통 조준·꺼내기 정상(피클 10→9). 콘솔 에러/경고 0건

### 🕒 [2026-07-10 15:14] - 덮개 판 하강(1.87→1.51) 및 초록 랙 완전 은폐
- **변경 목적**: 얇아진 판 아래로 초록 나무 랙이 보이는 문제 — 판을 랙 바로 위로 내려 랙이 보이지 않게 요청 반영
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - **측정 오류 정정**: 기존 "틀 높이 1.86" 측정은 재료통의 조준용 BoxCollider 상단(통 y+0.6)을 틀로 오인한 것 — 통/판 콜라이더를 제외한 재스캔으로 실제 랙은 완만한 경사면(주방 쪽 1.20 → 홀 쪽 1.34, 홀 쪽 앞레일 최고 1.50)임을 확인
  - 판을 윗면 y=1.87 → **1.51**(앞레일 1.50 바로 위)로 하강, 범위 z 17.50~19.48로 확장 — 통 8칸도 판 윗면으로 함께 하강
  - 주방 쪽에서 판 밑면(1.46)과 랙(1.2~1.33) 사이 틈으로 랙이 내려다보이는 문제 → 주방 쪽 가장자리에 수직 마감판(BinTrayPlate_BackSkirt, 6.5×0.32×0.03) 추가로 차단
  - 잔여 노출부는 양쪽 모서리의 유리 지붕 지지대(회색 구조물)로 은폐 대상 아님을 확인
  - 검증: 주방/홀 양방향 스크린샷에서 초록 랙 완전 은폐 확인, 플레이 모드에서 통 조준·꺼내기(피클 10→9)·재고 모형 판 위(1.51) 적층 정상. 콘솔 에러/경고 0건

### 🕒 [2026-07-10 15:21] - 진열대 재료 칸 사이 칸막이 설치
- **변경 목적**: 덮개 판 위에 일렬로 놓인 재료 8칸이 서로 구분되지 않아, 칸 사이에 칸막이를 세워 재료를 구분하기 편하게 해달라는 요청 반영
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - 재료통 8칸(x 9.7~15.3, 0.8m 간격)의 중간 지점 7곳(x 10.1~14.9)에 얇은 칸막이 벽(큐브 0.02×0.18×1.9) 생성 — 판 윗면(y 1.51) 위에 세워 칸별 구획 표시
  - `BinDividers` 그룹을 진열대(SI_Prop_ButcherCounter_02) 자식으로 신설해 7개 칸막이를 묶어 관리, 재질은 덮개 판과 동일한 M_Ceiling_Gray로 통일
  - 칸막이의 BoxCollider는 제거 — 플레이어의 통 조준 레이캐스트(F 상호작용)를 가리지 않도록 순수 시각 요소로만 배치
  - 검증: 홀 방향 스크린샷으로 칸막이 7개가 유리 진열장 내부에 균등 배치됨을 확인, 씬 저장 완료

### 🕒 [2026-07-10 15:34] - 그릴 패티 밀착 배치 + 3초 자동 굽기 전환
- **변경 목적**: ① 그릴에 올린 패티가 공중에 떠 보이는 문제 수정, ② 패티는 F 홀드가 아니라 F로 올려놓기만 하면 굽는 모션과 함께 3초 뒤 자동으로 구워지도록 요청 반영 (도마 썰기는 기존 홀드 방식 유지)
- **수정/추가된 파일**: [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - **공중 부양 원인 진단**: 재료를 올릴 때 피벗 기준으로만 앵커에 배치 — SI 패티 프리팹은 피벗이 메시 바닥보다 아래에 있어 메시가 앵커 위로 떠 보임 → `AlignPlacedItemToSurface()` 신설: 렌더러 바운드 기준으로 수평 중심·바닥 높이를 앵커에 스냅(가공 결과 조각과 동일한 정렬 방식). 그릴 앵커(GrillPoint)도 y 1.447→1.443(표면 1.442 바로 위)으로 하강
  - **자동 가공 모드**: `_autoProcess` 직렬화 필드 추가 — 켜면 F로 올려놓기만 해도 흔들림 연출과 함께 타이머가 자동 진행되고, 플레이어가 자리를 떠도 계속 구워짐(그릴에 어울리는 동작). 꺼진 상태(기본값)는 기존 F 홀드 방식 그대로
  - 씬 설정: 그릴(SI_Prop_CookingSurface_01)만 자동 모드 + 가공 시간 3초, 도마(cutting-board-japanese)는 홀드 1.5초 유지
  - 검증: 플레이 모드에서 생 패티를 그릴에 올려 바닥 y=1.443(표면 1.442 밀착) 확인, 3초 자동 경과 후 Cooked_meat-patty가 그릴 표면 위(y=1.445)에 생성됨을 실측·스크린샷으로 확인. 콘솔 에러/경고 0건
  - **작업 노트**: 에디터가 백그라운드(포커스 없음) 상태면 플레이 모드 게임 루프가 멈춰 자동 타이머가 진행되지 않음 — 검증 시 Application.runInBackground를 런타임에서 켜서 확인(플레이 종료로 원복, 실제 플레이에는 영향 없음)

### 🕒 [2026-07-10 15:41] - 그릴 앵커 재하강 (1.443 → 1.185, 실제 조리면 밀착)
- **변경 목적**: 앞선 수정 후에도 패티가 공중에 떠 보인다는 피드백 — 그릴 프롭의 렌더러 바운드 상단(1.442)은 테두리 높이였고, 실제 조리면은 가운데가 움푹 들어간 구조임을 확인
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - 앵커 지점 수직 레이캐스트로 실제 조리면 높이 실측(y=1.1838, 주변 ±0.5m 평탄 확인) — 바운드 최대치가 아닌 접촉면 기준으로 측정 방식 교정
  - GrillPoint 앵커를 y 1.443 → 1.185(조리면 1.2mm 위)로 하강 — 배치 정렬 로직(AlignPlacedItemToSurface)은 그대로 활용
  - 검증: 플레이 모드에서 생 패티 배치 시 바닥 y=1.185, 3초 자동 조리 후 Cooked_meat-patty 바닥 y=1.187로 조리면 밀착을 실측·스크린샷(그림자 접지)으로 확인. 콘솔 에러/경고 0건

## 📌 22단계: 버거 조립대 시스템 (레시피 11종 조립 → 햄버거 한 덩어리)

### 사용자의 지시 프롬프트 원문
> 첫번째 사진은 버거 레시피 11가지야 이 버거 레시피 대로 두번째 사진의 회색 부분에서 조립할 수 있게 해줘 조립을 다하면 햄버거 하나로 돼서 들면 햄버거 하나로 들 수 있게 ㅙ둬

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 서비스 카운터(SI_Prop_Counter_03)의 회색 인셋 위에 조립대(`BurgerAssembler`) 설치 — 재료를 들고 조준+F로 스택(Stack) 자료구조처럼 위로 쌓고, 번(위)을 올리는 순간 쌓인 순서열을 레시피 11종 시퀀스와 대조해 버거 이름을 판정한다.
- **의사결정**:
  - **완성 판정 방식(사용자 선택)**: 자유 스택 — 어떤 순서로든 쌓을 수 있고, 번(위) 배치 시 "번아래 + 속재료 + 번위" 규격과 레시피 일치 여부를 검사. 일치하면 해당 버거(예: Burger_치즈버거), 불일치하면 Burger_이상한버거
  - **레시피의 "번" 해석**: 재료통이 번(아래)/번(위)로 분리돼 있으므로, 레시피 1개의 "번"을 "번아래로 시작해 번위로 마무리"로 해석 (총 층수 = 속재료 + 2)
  - **한 덩어리 들기**: 완성 시 층별 PickupableItem 컴포넌트를 제거하고 부모 묶음 오브젝트에 PickupableItem 1개만 부여 — 에임 줍기(GetComponentInParent)가 항상 버거 전체를 잡아 F 한 번에 통째로 들림 (가공대 묶음 생성 방식 재사용)
  - **F키 경합 방지**: DefaultExecutionOrder(200) — Player_ItemPickup(150)이 같은 프레임 F를 먼저 소화 (IngredientBin과 동일 규약). 조립 중 층의 콜라이더는 꺼진 채 유지해 에임 레이가 조립대 콜라이더에 계속 닿고, 완성 시 일괄 재활성화해 버거가 조준 대상이 됨
  - **연속 조립 차단**: 완성된 버거가 조립대 위에 있는 동안 새 재료 배치를 차단(_finishedBurger 참조) — 버거가 손 등으로 옮겨지면 자동 해제
  - **레시피 데이터 주의**: 스페셜버거와 올인원버거는 이미지 기준 재료 구성이 동일 — 현재는 먼저 정의된 스페셜버거로 판정됨 (차이가 생기면 배열만 수정)

### 🕒 [2026-07-10 16:06] - BurgerAssembler 조립대 신설 및 카운터 회색 인셋 배치
- **변경 목적**: 버거 레시피 11종대로 카운터 회색 부분에서 재료를 쌓아 조립하고, 완성 시 햄버거 하나로 들 수 있게 해달라는 요청 반영
- **수정/추가된 파일**: [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (신규), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `BurgerAssembler`: 재료 이름 접두사→재료 키 매핑 8종(번아래/번위/패티/치즈/토마토/양상추/양파/피클), 레시피 11종 시퀀스 테이블, 조준(화면 중앙 레이)+거리 판정, 렌더러 바운드 기준 스택 적층 정렬(재료통 재고 쌓기와 동일 방식), 완성 시 묶음 병합·이름 판정·콜라이더 재활성화
  - Maps 씬: 카운터 회색 인셋 위치를 톱다운 스크린샷으로 실측(중심 x 11.19, z 14.30, 크기 약 1.9×0.9)하고 `BurgerAssemblyStation`(BoxCollider 1.9×0.06×0.9 + BurgerAssembler)을 Counter 그룹 자식으로 생성 — 카운터 프롭 자체는 콜라이더가 없어 에임 레이는 조립대 박스만 명중
  - 검증: 플레이 모드 리플렉션 구동 — 번아래→패티→치즈→번위 순 배치 시 Burger_치즈버거(4층, 조립대 위 적층) 생성 및 통째로 들기 성공, 번아래 생략 조합은 Burger_이상한버거 판정, 비재료(콜라)는 배치 거부 확인. 콘솔 에러/경고 0건
  - **작업 노트**: 에디터 백그라운드 상태에서 Update 루프 정지로 완성 버거 참조 해제가 지연되는 현상 재확인 — 검증 시 runInBackground를 켜서 진행(실제 플레이 영향 없음)

### 🕒 [2026-07-10 16:10] - 서비스 카운터(SI_Prop_Counter_03) 충돌 처리
- **변경 목적**: 조립대가 놓인 서비스 카운터에 콜라이더가 없어 플레이어가 통과(뚫림)하는 문제 수정 요청 반영
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - SI_Prop_Counter_03(루트 프롭, 콜라이더 전무)에 MeshCollider 추가 — sharedMesh는 자체 MeshFilter에서 자동 연결
  - 검증: 레이캐스트 3방향 — 상단(윗면 y=1.48 명중), 수평(옆면 z=13.58 차단), 회색 조립 구역 조준(조립대 박스가 카운터보다 먼저 명중해 F 상호작용 유지) 확인

## 📌 23단계: Maps 씬 프랍 배치 (대걸레 양동이·튀김기)

### 사용자의 지시 프롬프트 원문
> Maps 씬에 대걸레 같은 에셋 하나 배치해주고, 튀김기도 배치해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: SimpleShopInteriors 팩의 `SI_Prop_MopBin_01`(대걸레+양동이)과 `SI_Prop_Fryer`를 Maps 씬 주방/창고에 배치.
- **의사결정**:
  - 사용 프리팹은 `Assets_Used`로 복제해 쓰는 팀 컨벤션 유지 (MopBin 프리팹 복제)
  - 배치 좌표는 `Physics.OverlapBox`(렌더러 AABB 기준)로 주변 벽·선반과의 겹침을 검사해 확정 — 초기 좌표가 서쪽 벽/선반과 수 cm 겹쳐 2회 보정
  - 씬 내 다른 주방 기물과 동일하게 MeshCollider 부착

### 🕒 [2026-07-10 16:28] - 튀김기·대걸레 양동이 배치
- **변경 목적**: 주방에 튀김기, 창고에 대걸레(청소 도구) 프랍 추가 요청 반영
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정), [SI_Prop_MopBin_01.prefab](file:///C:/mainproject/Assets/Assets_Used/SI_Prop_MopBin_01.prefab) (신규 복제)
- **세부 변경점**:
  - `ZomBBistro_Map/Kitchen`에 SI_Prop_Fryer 배치 (10.24, 0, 23.72) — 조리대와 도마 카운터 사이 뒷벽 라인
  - `ZomBBistro_Map/Storage`에 SI_Prop_MopBin_01 배치 (0.65, 0, 23.75) — 선반 옆 코너, 겹침 검사 통과 좌표
  - 참고: Dining 구역에 기존 MopBin 1개가 이미 존재함 (중복 여부는 팀 판단 필요)

## 📌 24단계: 오염 생성 시스템 + 손님 시스템 기획서(v5) 반영 + 신규 에셋 제작

### 사용자의 지시 프롬프트 원문
> 걸레만 있는 에셋은 없나 .. 그리고 감자 같은 에셋이랑 감자튀김 에셋도 만들어줘. 그리고 기획서 보고 오염 생성 규칙에 맞춰서 물 또는 소스가 생성되게 만들어줘. 근데 소스 에셋은 없거든? 바닥에 흘린 물 에셋 색깔 바꿔서 빨간색이랑 노란색 소스 에셋 만들어줘. 그리고 pdf 손님시스템 내용 보고 적용해줘. 팁은 달러 에셋이 있어. 쉬운 주문은 달러 하나만, 어려운 주문은 달러 뭉치로 해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 기획서 §4(오염 생성 규칙)를 `ContaminationSpawner`(40~50초 랜덤 주기, 영역 내 랜덤 스폰)로, §5(손님 시스템)를 기존 `Customer` FSM 확장(대기 90초+불만 10초, 식사 15초, 팁 생성·테이블 잠금, 만석 시 매장 밖 대기 줄)으로 구현.
- **의사결정**:
  - **소스 에셋**: WaterSpill이 공용 아틀라스 머티리얼을 쓰므로 색 틴트 대신 단색 신규 머티리얼(M_SauceSpill_Red/Yellow)로 교체한 복제 프리팹 2종 제작
  - **팁 주입 경로**: Customer는 런타임 AddComponent라 직렬화 필드를 못 쓰므로, `TipSettings`(직렬화 클래스)를 CustomerSpawner가 보관하고 Initialize로 주입하는 DI 방식 채택
  - **어려운 주문 판정**: `MenuItemData.ingredients.Count >= 5`(인스펙터 조정 가능) — 쉬움=MoneyStack_01(낱장), 어려움=MoneyStack_02(뭉치)
  - **팁 수거**: 기존 F키 픽업 시스템 재사용 — 팁 프리팹에 PickupableItem+BoxCollider 부착, `OnTransformParentChanged`(손 뼈대 부착)를 수거 신호로 사용해 좌석 잠금 해제 후 Tip 컴포넌트만 제거
  - **테이블 잠금**: Seat에 `HasTip`/`IsAvailable` 추가 — 점유 해제와 팁 잠금을 분리해 "팁 수거 전 테이블 사용 불가(60초 후 소멸)" 스펙 충족
  - **만석 대기**: 손님을 좌석 없이 스폰(WaitingOutside 상태)해 정문 밖 대기 줄(간격 1.2m, 최대 3명)에 세우고, 스포너가 매 프레임 빈 좌석 발생 시 선착순 입장(AssignSeat) 처리
  - **팁 배치 높이**: 좌석 전방 0.7m 지점에서 아래로 레이캐스트해 테이블 상판을 감지(실패 시 폴백 0.8m) — 테이블 모델별 높이 차이에 견고
  - **걸레 단독 에셋**: 팩에 없어 프리미티브(실린더 자루+큐브 헤드) 조립 + PickupableItem으로 신규 제작 (사용자 선택)

### 🕒 [2026-07-10 17:20] - 오염 생성/손님 시스템 구현 및 에셋 8종 제작·배치
- **변경 목적**: 기획서 v5의 오염 생성 규칙(§4)·손님 시스템(§5) 반영 및 부족한 에셋(소스, 감자, 감자튀김, 걸레, 팁) 제작 요청 반영
- **수정/추가된 파일**:
  - [ContaminationSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/ContaminationSpawner.cs) (신규), [Tip.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Tip.cs) (신규 — TipSettings 포함)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정), [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정), [Seat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Seat.cs) (수정), [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정)
  - 신규 프리팹: SI_Prop_SauceSpill_Red/Yellow, Potato, Fries, Mop, Tip_Dollar_Easy/Hard (모두 [Assets_Used](file:///C:/mainproject/Assets/Assets_Used/)) + 머티리얼 5종(M_SauceSpill_Red/Yellow, M_Potato, M_MopHandle/Head)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - `Restaurant/CleaningSystem` 오브젝트 신설 — ContaminationSpawner가 주방 바닥 영역(중심 13,0,21 / 15×2.6m)에 물/빨간소스/노란소스 중 하나를 40~50초 랜덤 주기로 생성
  - Customer FSM: WaitingOutside 상태 추가, 대기 60→90초, 식사 8→15초, 인내심 소진 시 불만 상태(말풍선 붉은 틴트)로 10초 추가 대기 후 퇴장, 식사 완료 시 팁 생성
  - 씬 샘플 배치: 감자(도마 카운터 위), 감자튀김(튀김 보온기 안), 대걸레(창고 양동이 옆)
  - 검증(플레이 모드 10배속): 오염 7개 생성(주기·영역·3종 혼합 일치), 만석 밖 대기 3명→선착순 입장, 불만 상태 진입, 쉬운 주문(감자튀김)→낱장·어려운 주문(더블치즈버거 재료 7)→뭉치 팁 생성, 60초 후 자동 소멸+좌석 잠금 해제, 팁 존재 좌석 배정 차단 모두 로그/스크린샷으로 확인. 콘솔 에러·경고 0건

## 📌 25단계: 대걸레 청소 기능 + 감자 재료화(줍기·썰기) + 감자 상자

### 사용자의 지시 프롬프트 원문
> 대걸레가 좀 더 커야해. 그리고 오염은 어떻게 지워? 감자는 오브젝트 화 해서 다른 재료들처럼 집을 수 있게하고 썰 수도 있게 해줘. 그리고 감자가 지금 너무 계란 같아. 반들반들하지 않게 텍스쳐 입혀서 감자처럼 해주고, 감자 담을 수 있는 상자? 같은거 만들거나 에셋에서 가져와서 감자들 배치해줘. 감자를 F 꾹 눌러서 썰면 썰린 감자(감자튀김 모양)가 되게 해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 오염 제거는 `Contamination` 마커 + `Player_MopCleaning`(대걸레 소지 중 F 홀드 1초, 사용자 선택)으로 구현. 감자는 `PickupableItem` 부착으로 기존 줍기 파이프라인에 편입하고, 도마 `IngredientProcessor`에 레시피(Potato→PotatoCut ×3)만 추가해 썰기를 재사용(DRY).
- **의사결정**:
  - **오염 탐색 비용**: 매 프레임 FindObjectsByType 대신 `Contamination`이 OnEnable/OnDisable로 정적 레지스트리에 자가 등록 — 청소 시스템은 O(n) 목록 순회만 수행
  - **청소 연출**: F 홀드 진행도에 비례해 오염 스케일을 축소(닦이는 느낌), 키를 떼거나 대상이 바뀌면 원상 복구
  - **감자 텍스처**: 에디터 스크립트로 펄린 노이즈 2계층(큰 얼룩+잔거칠기) + 고정 시드 감자눈 14개를 합성한 256px PNG를 생성해 적용, smoothness 0.03으로 반들거림 제거
  - **썰린 감자**: 감자튀김 스틱(연노랑 큐브 5개 클러스터) 프리팹 — 도마 산출 규약(조각 스택 묶음, resultCount 3)을 그대로 따름
  - **감자 상자**: 승인받은 카드보드 박스 에셋이 밀봉(닫힌) 모델로 확인되어, 같은 카드보드 톤의 오픈형 상자(PotatoCrate)를 프리미티브로 제작해 대체

### 🕒 [2026-07-10 17:45] - 대걸레 확대·청소 구현, 감자 재료화 및 상자 배치
- **변경 목적**: 청소 루프 완성(오염 제거 수단 부재 해소) 및 감자를 정식 재료(줍기/썰기)로 편입
- **수정/추가된 파일**:
  - [Contamination.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Contamination.cs) (신규), [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (신규)
  - 프리팹: Mop(자루 1.3→1.7m 확대), Potato(텍스처+PickupableItem+크기 상향), PotatoCut(신규), PotatoCrate(신규), 오염 3종(Contamination 부착) — 모두 [Assets_Used](file:///C:/mainproject/Assets/Assets_Used/)
  - 텍스처/머티리얼: T_Potato.png(신규 생성), M_Potato(수정), M_PotatoCut/M_PotatoCrate(신규)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - Player에 `Player_MopCleaning` 부착 — 대걸레 들고 오염 1.5m 내 F 홀드 1초로 제거
  - 도마 IngredientProcessor에 Potato 레시피 추가 (기존 치즈·토마토·양파와 동일한 F 홀드 1.5초 썰기)
  - 창고에 오픈형 감자 상자 + 감자 5개 배치 (대걸레 양동이 옆)
  - 검증(플레이 모드): 감자 썰기 → Sliced_PotatoCut 묶음(3조각, UnitCount 3) 생성, 오염 강제 생성 → 레지스트리 등록 → FinishCleaning 제거 경로 정상, 콘솔 에러·경고 0건

## 📌 26단계: AI 직원 전용 1인칭 카메라 (AICameraRig)

### 사용자의 지시 프롬프트 원문
> player 씬에 있는 player를 복사해서 ai로 대체 했어 이제 이거에 관해서 만들거니까 ai 전용 카메라를 다시 만들자 1인칭 시점만 있으면 되고 플레이어가 버튼을 눌러서 말로 명령을 내리면 ai 직원이 그걸 따르게 할거니까 이것도 생각하고 있어

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 기존 CameraRig(3인칭 토글·댄스 관찰·벽 충돌 포함 풀옵션)를 쓰지 않고, 1인칭 앵커 추적만 수행하는 경량 `AICameraRig`를 신규 작성. Player 씬에 별도 카메라 오브젝트(`AICamera`)로 배치.
- **의사결정**:
  - **의존성 최소화**: `Player_Movement`를 참조하지 않고 앵커 `Transform`만 참조 — 추후 음성 명령 기반 AI 이동 로직(예: NavMesh 에이전트)으로 교체돼도 카메라는 무수정 동작 (인터페이스 분리 원칙)
  - **마우스 피치 유지(사용자 선택)**: 현재 AI에 Player_Movement가 남아 있어 WASD/마우스로 직접 조종하며 테스트하는 단계 — 상하 시점 조절을 남기고, AI 자율 이동 전환 시 이 부분만 걷어내면 됨
  - **별도 카메라 배치(사용자 선택)**: Main Camera(기존 CameraRig)는 유지하고 depth 1 카메라를 추가 — 화면에는 depth가 높은 AI 1인칭이 표시됨. AudioListener는 Main Camera 것을 공유(중복 방지)
  - **알려진 제약**: Player_ItemPickup·IngredientBin·BurgerAssembler는 `Camera.main`(MainCamera 태그)을 캐싱하므로, 태그가 없는 AICamera 기준이 아닌 구석에 멈춘 Main Camera 기준으로 조준 레이를 쏨 — AI 조작으로 상호작용 테스트가 필요해지는 시점에 MainCamera 태그 이전 여부 결정 필요

### 🕒 [2026-07-13 13:17] - AICameraRig 신규 작성 및 Player 씬 AICamera 배치
- **변경 목적**: Player 씬의 플레이어가 AI로 대체됨에 따라, AI 직원 관찰/개발용 1인칭 전용 카메라 구축
- **수정/추가된 파일**: [AICameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/AICameraRig.cs) (신규), [Player.unity](file:///C:/mainproject/Assets/Scene/Player.unity) (수정)
- **세부 변경점**:
  - `AICameraRig`: LateUpdate에서 `_firstPersonAnchor` 위치·회전 추적 + 마우스 상하 피치(-60°~80°) 합성. 3인칭/댄스/토글/벽충돌 로직 전부 배제
  - Player 씬에 `AICamera` 오브젝트 신설 (Camera depth 1 + AICameraRig, `AI/FirstPersonCameraAnchor` 연결, AudioListener 미부착)
  - 검증(플레이 모드): AICamera 시점 스크린샷으로 AI 머리 높이 1인칭 시점(전방 바닥의 픽업 아이템들) 확인, 컴파일 에러·경고 0건
## 📌 27단계: 튀김기 조리 체인(기름·튀기기·포장) + 대걸레 1인칭 파지 개선

### 사용자의 지시 프롬프트 원문
> 튀김기에 기름 같은것도 만들 수 있어? 감자 썬 거 튀김기에 넣어서 10초동안 튀기면 좀 노릇하게 익어지고 사진과 같은 왼쪽 히터? 에다가 두면 자동으로 감자 튀김 에셋으로 포장 되게 해줘
> (이어서) 대걸레로 오염물질 F 꾹 누르면 닦게 해줘. 그리고 지금 걸레가 너무 작아서 더 크고 길게 만들어주고, 걸레를 든 상태로 아래를 보면 대걸레가 안 보여. 아래를 봐도 보이게 해줘. 위를 봤을 땐 대걸레 봉 부분만 보여야되는데 지금 걸레부분도 보이잖아.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 튀기기·포장은 신규 코드 없이 기존 `IngredientProcessor`(도마/그릴 공용 가공대)를 튀김기·히터에 재사용(DRY) — 조리 체인: 감자 →(도마 F꾹 1.5초) 썰린 감자 →(튀김기 F, 자동 10초) 노릇한 튀김 →(히터 F, 자동 1.5초) 포장 감자튀김.
- **의사결정**:
  - **레시피 연쇄**: 가공 산출물 이름 접두사(`Sliced_`/`Fried_`/`Packed_`)를 다음 가공대의 source 접두사로 연결 — 튀김기 `Sliced_PotatoCut`→PotatoFried×3, 히터 `Fried_`→Fries×1
  - **기름 비주얼**: 튀김기 조리조 개구부(레이캐스트 그리드로 실측한 x 9.3~11.2 / z 23.25~23.95 / 테두리 y1.22)에 호박색 고광택 박스(콜라이더 제거) 삽입 — 바스켓 사이로 기름이 보임
  - **대걸레 1인칭 파지**: 손 뼈대 부착 방식은 시선(pitch)에 따라 손 위치가 화면 밖으로 빠지는 문제 확인 → `Player_MopCleaning.LateUpdate`(실행 순서 160, ItemPickup 150 이후)에서 몸 기준 고정 자세로 덮어쓰기. 그립 오프셋(0.22, 1.05, 0.85)+전방 15° 기울임+롤 12°로 "헤드는 전방 바닥, 봉은 위" 자세 구현
  - **캐릭터 스케일 대응**: 플레이어 눈높이가 2.38m(대형 캐릭터)로 실측되어 대걸레 전장을 2.62m로 연장, 시선을 위로 올리면 대걸레를 최대 0.85m 들어올리는 시선 연동(lift)으로 "위를 보면 봉만 보임" 충족
- **작업 노트**: 세션 중 Unity MCP 연결이 끊겨 사용자 재연결 후 이어서 진행. 플레이 모드 중 프리팹 애셋 수정은 실행 중 인스턴스에 반영되지 않음(재진입 필요) 재확인

### 🕒 [2026-07-13 13:20] - 튀김기 체인 및 대걸레 파지 자세 구현
- **변경 목적**: 감자튀김 조리 파이프라인 완성(기름·튀기기·포장) 및 대걸레 시인성 문제(크기·시야) 해결
- **수정/추가된 파일**:
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — 몸 기준 파지 자세 LateUpdate, 시선 연동 들어올림)
  - 프리팹: PotatoFried(신규), Mop(자루 2.6m 연장) / 머티리얼: M_FryerOil, M_PotatoFried(신규) — [Assets_Used](file:///C:/mainproject/Assets/Assets_Used/)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 튀김기 OilSurface·FryAnchor·IngredientProcessor, 히터 PackAnchor·IngredientProcessor, 대걸레/파지 설정)
- **세부 변경점**:
  - 튀김기: 기름 표면 + 자동 가공(10초) 설정, 썰린 감자 투입 시 노릇한 튀김(PotatoFried×3 묶음) 산출
  - 히터(왼쪽 진열대): 자동 포장(1.5초) 설정, 튀긴 감자 투입 시 빨간 카톤 감자튀김(Packed_Fries) 산출
  - 검증(플레이 모드): 감자→썰기→튀기기(10초)→포장 전 체인 통과(Fried_PotatoFried, Packed_Fries 생성 확인), 1인칭 아래 보기(헤드+봉)/위 보기(봉만) 스크린샷 확인, 콘솔 에러·경고 0건

## 📌 28단계: 조준 표면 내려놓기(Q) + 히터 투입/산출 위치 분리

### 사용자의 지시 프롬프트 원문
> 지금 좋긴한데 내가 테이블에 딱 붙어서 내려놓는 키를 누르면 음식이 바닥으로 떨어져. 테이블 위에 올라가게 해주고, 사진에서 보이는 히터?에 감자튀김을 넣었는데 이게 안쪽도 아니고 바깥쪽도 아닌 가운데에 음식이 올라가서 히터랑 겹쳐서 안 보여. 포장 전 갓튀긴 감튀는 안쪽에 넣고 포장한 빨간 감튀는 앞쪽에 보이도록 해줘. 테이블이 오브젝트화가 안되어있는건가? 음식을 들고 테이블 앞으로 가서 시선을 위아래로 하면 음식이 테이블을 뚫네.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: `Player_ItemPickup.DropHeldItem`에 조준 표면 배치를 추가하고, `IngredientProcessor`에 선택형 결과물 앵커(`_resultAnchor`)를 추가해 히터의 투입/산출 지점을 분리.
- **의사결정**:
  - **Q 내려놓기**: 화면 중앙 레이가 상호작용 범위(2m) 안의 "위를 향한 면"(법선 y>0.5)에 맞으면 그 표면 위에 밑면을 정렬해 배치, 아니면 기존 발밑 폴백 유지 — 기존 동작을 깨지 않는 상위 호환
  - **히터 겹침 원인**: 기존 단일 앵커(z 23.55)가 히터 중간 턱(높이 1.92) 위였음 — 레이캐스트 실측으로 투입 앵커(안쪽 z 23.85, 표면 1.66)와 결과 앵커(앞쪽 선반 z 23.35, 표면 1.64)로 분리
  - **_resultAnchor는 선택형**(비우면 기존 앵커 사용)이라 도마/그릴/튀김기 등 기존 가공대 동작에 영향 없음
  - **테이블 "뚫림" 진단**: 다이닝 테이블은 콜라이더 보유 확인 — 손에 든 아이템이 물리 없이 몸을 따라다녀 시각적으로만 관통하는 것으로, 기능(내려놓기·조준)은 이번 수정으로 해결. 완전한 시각 차단은 별도 뷰모델 레이어 작업 필요

### 🕒 [2026-07-13 13:30] - Q 내려놓기 표면 배치 및 히터 앵커 분리
- **변경 목적**: 테이블 앞에서 Q로 내려놓으면 바닥으로 떨어지는 문제와 히터 안 음식이 몸체에 파묻혀 안 보이는 문제 해결
- **수정/추가된 파일**: [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정), [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 히터 PackAnchor 이동·ResultAnchor 신설)
- **세부 변경점**:
  - DropHeldItem: 조준 표면 우선 배치(테이블/카운터), 범위 밖·벽면·미조준 시 발밑 폴백
  - IngredientProcessor: FinishProcessing의 결과물 배치가 GetResultAnchorPosition() 경유하도록 변경
  - 검증(플레이 모드): 다이닝 테이블 조준 드롭 → 감자가 상판(y 1.59) 위 안착, 히터 가공 → Packed_Fries가 앞쪽 선반(16.65, 1.65, 23.35)에 노출 확인(스크린샷), 콘솔 에러·경고 0건

## 📌 29단계: 가공대 다중 슬롯화 + 메뉴 6종 개편 + 베이컨 파이프라인

### 사용자의 지시 프롬프트 원문
> 지금 한번에 1개 밖에 안되는데 튀김기에 최대 3개는 들어가게 해줘야지. 그리고 히터도 더 안쪽에 들어가야할거같고 그것도 여러개 가능하게. 포장 된 것도 여러개 가능하게 해줘. 그리고 히터에 넣으면 알아서 바뀌는게 아니라 히터에 들어간 걸 우리가 F를 한번 더 눌러야 포장되게 해줘. 그리고 우리가 메뉴를 좀 줄였어. (햄버거/어니언/클래식/베이컨/치즈/올인원 6종 레시피 명세) 베이컨을 추가해야해. bacon이랑 bacon-raw 에셋을 Assets_Used로 옮겨주고 map 씬에 배치해줘. 베이컨은 두 줄이 한 세트야! 베이컨도 패티처럼 생/구운으로 나눠주고 지금 굽는 판도 최대 5개가 구워지게 해줘. butchercounter도 베이컨 넣을 수 있게 한칸 더 늘려줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 공용 가공대 `IngredientProcessor`를 슬롯 리스트 기반으로 리팩터링(용량·슬롯앵커·결과앵커 배열·재입력 모드) — 도마/그릴/튀김기/히터가 설정만으로 각자의 동작(1/5/3/3칸)을 갖는다.
- **의사결정**:
  - **다중 슬롯 구조**: `ProcessingSlot(아이템·타이머·앵커번호)` 리스트(FIFO). 미설정 시 용량 1 + 기존 단일 앵커로 동작해 하위 호환 유지
  - **재입력(_processOnPress) 모드**: 자동 진행 없이 "올린 뒤 빈손 F"로 가장 오래된 것부터 즉시 가공(히터 포장). F가 완성품 줍기와 겹치지 않도록 줍기 후보(CurrentPickupCandidate) 조준 중엔 양보
  - **결과물 위치 규칙**: 결과앵커 배열(히터 앞 선반 3자리 순환) > 단일 결과앵커 > **가공된 슬롯 자리**(튀긴 감자가 자기 바스켓에 남음 — 첫 구현에서 결과물이 한 점에 겹치는 문제를 이 규칙으로 수정)
  - **재료통 9칸**: 카운터 폭(6.94m) 실측 결과 간격 0.8→0.75 재배열로 확장 없이 수용(트레이만 6.5→6.9). 새 칸은 패티 칸 복제 후 설정 교체(구운 베이컨), 디바이더 7→8개
  - **베이컨 세트**: kenney fbx(스트립 1줄)를 2줄 나란히 묶은 BaconRaw/Bacon 프리팹 — 그릴 레시피(BaconRaw→Bacon, Cooked_ 접두사)로 패티와 동일한 생/구이 흐름
  - **메뉴 개편**: 더블버거→어니언버거, 더블치즈버거→클래식버거로 개명(GUID 유지로 참조 보존), 베이컨버거·올인원버거 신규 생성, BurgerAssembler 레시피 테이블 6종 교체, IngredientType.Bacon 추가, 어려운 주문 팁 기준 5→6(재료 6개 이상 = 뭉치 팁)

### 🕒 [2026-07-13 14:05] - 가공대 다중화·메뉴 6종·베이컨 추가
- **변경 목적**: 동시 조리 용량 확보(튀김 3·구이 5), 히터 수동 포장 전환, 메뉴 축소 개편 및 베이컨 재료 파이프라인 신설
- **수정/추가된 파일**:
  - [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (리팩터링), [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (레시피 6종), [MenuItemData.cs](file:///C:/mainproject/Assets/_Project/Scripts/Data/MenuItemData.cs) (Bacon 추가)
  - 메뉴 SO: Menu_Burger/CheeseBurger 갱신, Menu_OnionBurger/ClassicBurger 개명, Menu_BaconBurger/AllInOneBurger 신규 — [Menu 폴더](file:///C:/mainproject/Assets/_Project/ScriptableObjects/Menu/)
  - 에셋: bacon.fbx/bacon-raw.fbx 이동, BaconRaw/Bacon.prefab 신규 — [Assets_Used](file:///C:/mainproject/Assets/Assets_Used/)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 그릴 5슬롯·튀김기 3슬롯·히터 3+3슬롯 앵커, 재료통 9칸 재배열, 생 베이컨 3세트 창고 선반 배치, 스포너 메뉴 8종 연결)
- **세부 변경점**:
  - 검증(플레이 모드): 튀김기 3개 동시 튀김+4번째 거부, 결과물 바스켓별 분산(9.6/10.24/10.88), 그릴 패티2+베이컨1 동시 조리(Cooked_Bacon 산출), 히터 수동 포장 2회 → 앞 선반 서로 다른 자리(16.2/16.65) 배치, 재료통 9칸 라벨(구운 베이컨 포함) 확인, 콘솔 에러·경고 0건

## 📌 30단계: 히터 5칸 정렬 배치 + 그릴 2/3 배치 + 베이컨 전용 선반

### 사용자의 지시 프롬프트 원문
> 이렇게 겹치지말고 5개 넣었을 때 꽉꽉 차게 해야지. 두번째 사진처럼. 베이컨도 선반에 배치해줘. 대걸레를 반대로 옮기고 원래 대걸레 있던 자리에 선반 하나 더 추가해서 거기에 베이컨 배치하자. 혹시 자리 좁으면 현재 있는 다른 선반들 좀 왼쪽으로 옮기고. 지금 굽는 곳이 사진처럼 가로로 5개를 두면 양 옆으로 삐져 나오니까 위 2, 아래 3으로 해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 코드 변경 없이 씬의 슬롯 앵커(Transform)와 IngredientProcessor 직렬화 설정만 재구성 — 앵커 기반 배치 구조라 데이터(씬) 수정으로 요구사항 전부 충족.
- **의사결정**:
  - **히터 겹침 원인**: 용량 3에 결과 앵커 3개를 순환(_resultCursor)해 4~5개째가 1~2번 자리에 겹침 → 용량 5, 투입(HeatSlot)/결과(ResultSlot) 각 5칸으로 확장. 5열 등간격(x 16.13~17.17, 간격 0.26)이 카톤 폭(0.164)을 수용해 앞 트레이가 겹침 없이 꽉 차는 배치
  - **그릴 2/3 배치**: 기존 가로 1줄(x 5.2~8.1)은 양끝이 판 밖으로 돌출 → 앞줄 3개(z 23.40, x 5.90/6.65/7.40) + 뒷줄 2개(z 24.05, x 6.30/7.00). 뒷줄은 주걱 프랍(x≤5.99) 회피, 슬롯 채움 순서(FIFO 인덱스)는 플레이어 앞줄부터
  - **창고 재배치**: 대걸레통+대걸레를 반대편 남쪽 끝(z 23.75→14.40, 주문 카운터 x≥1.3와 비간섭)으로 이동 — 기존 선반 이동 없이 공간 확보되어 "선반 왼쪽 이동" 옵션은 불필요 판단
  - **베이컨 전용 선반**: Shelf_A 복제(Shelf_Bacon, z 23.79 — 기존 선반 간격 2.4 패턴 유지, 북쪽 벽 z 25.01 내). 진열 = BaconRaw 프리팹 3단×3더미×4장(PickupableItem 보유로 즉시 픽업 가능 재고). 29단계에 Shelf_C에 임시 배치했던 생베이컨 3세트도 새 선반으로 이전해 품목별 선반 일관성 확보
  - **부수 발견**: 히터 오른쪽 SI_Prop_FriesHeater_02는 감자튀김이 가득 조형된 장식용 모델(내용물은 메시 일부)로 게임플레이와 무관 확인

### 🕒 [2026-07-13 14:28] - 히터 5칸·그릴 2/3·베이컨 선반 씬 재배치
- **변경 목적**: 감자튀김 5개 포장 시 겹침 제거(꽉 찬 정렬), 그릴 패티 좌우 돌출 해결, 베이컨 재고의 전용 선반 진열
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 씬 전용 작업, 스크립트 변경 없음)
- **세부 변경점**:
  - 히터(SI_Prop_FriesHeater_01): 용량 3→5, HeatSlot_4·5/ResultSlot_4·5 신설, 10개 앵커 5열(x 16.13/16.39/16.65/16.91/17.17) 재배열
  - 그릴(SI_Prop_CookingSurface_01): GrillSlot 1~3 앞줄(z 23.40), 4~5 뒷줄(z 24.05)로 이동
  - 창고: SI_Prop_MopBin_01·Mop을 z 14.40/14.65로 이동, Shelf_Bacon 신설(0.45, 0, 23.79) 후 BaconRaw 36장(3단×3더미) + 기존 3세트 이전 진열
  - 검증(에디트 모드): 실물 프리팹을 앵커에 임시 소환한 스크린샷으로 히터 5칸 무겹침·그릴 2/3 판 내 배치 확인, 창고 선반/대걸레 위치 스크린샷 확인, 콘솔 에러·경고 0건

## 📌 31단계: AI·AICamera Maps 씬 이관 + 플레이어 아바타 교체 + 메인 카메라 시점 복구

### 사용자의 지시 프롬프트 원문
> 지금 player 씬에 있는 ai 랑 ai 카메라를 maps 씬으로 옮겨줘 이제 ai 기능들 몇개 더 추가해서 확정시키고 행동들 정리할거야
> (이어서) player 캐릭터 아바타를 SimplePeople_BusinessMan_White로 바꿔줘 그리고 지금 시작하면 ai 시점으로 보이던데 그게 아니라 플레이어 시점을 메인 카메라로 해줘 ai 카메라는 ai의 눈 역할을 하게 할거야

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 코드 변경 없이 씬 편집만으로 처리 — 씬 간 오브젝트 이동(move_to_scene), 스킨 메쉬 본 리매핑, 카메라 depth 조정.
- **의사결정**:
  - **씬 이관**: Maps를 Additive 로드 후 AI·AICamera를 Maps로 이동. AICameraRig의 앵커 참조는 두 오브젝트가 함께 이동해 유지됨 (크로스-씬 참조 미발생)
  - **아바타 교체**: Player의 기존 rig(Hips_jnt)가 SimplePeople 스켈레톤과 조인트 이름이 동일함을 확인 → 프리팹의 CH_BusinessMan SkinnedMeshRenderer를 Player 자식으로 복제하고 본 22개를 이름 매칭으로 리매핑, 기존 SC_Character_Cook 비활성화. Player_BodyVisibility는 GetComponentsInChildren으로 렌더러를 자동 수집하므로 신규 스킨도 1인칭 숨김에 자동 포함
  - **시점 복구 원인 진단**: AICamera depth 1 > Main Camera depth -1이라 AI 1인칭이 화면을 덮고 있었음 → AICamera depth를 -2로 낮춰 Main Camera(플레이어 시점)가 표시되도록 변경. AICamera는 비활성화하지 않고 유지 — 추후 "AI의 눈"(시각 입력) 역할로 활용 예정
  - **알려진 제약(다음 단계 정리 대상)**: AI에 Player_Movement가 남아 있어 플레이어와 동일한 WASD/마우스 입력에 반응하며, AICameraRig도 마우스 피치를 공유 — AI 행동 확정 작업에서 AI 전용 제어 로직으로 교체 필요

### 🕒 [2026-07-13 14:48] - AI Maps 이관·비즈니스맨 아바타·카메라 depth 정리
- **변경 목적**: AI 기능 확장 작업을 Maps 씬에서 진행하기 위한 오브젝트 통합, 플레이어 외형 확정, 시작 시점을 플레이어 1인칭으로 복구
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — AI·AICamera 편입, Player 아바타, AICamera depth), [Player.unity](file:///C:/mainproject/Assets/Scene/Player.unity) (수정 — AI·AICamera 제거)
- **세부 변경점**:
  - AI(Player_Movement 등 10개 컴포넌트)·AICamera를 Player 씬 → Maps 씬으로 이동 (Maps 루트 12→14개)
  - Player 하위에 CH_BusinessMan 스킨 신설(본 22개 리매핑, SimplePeople_BusinessMan_White 머티리얼), SC_Character_Cook 비활성화
  - AICamera Camera.depth 1 → -2 (Main Camera -1이 최상위가 되어 플레이어 시점 표시)
  - 검증: 씬 뷰 스크린샷으로 비즈니스맨 아바타(정장·파란 넥타이) 정상 스키닝 확인, 두 씬 저장 완료
- **부수 정리**: prompts.md에 남아 있던 미해결 git 병합 충돌(<<<<<<< Updated upstream / >>>>>>> Stashed changes, 870~986행)을 해소 — 양쪽 기록을 모두 보존하고 시간순으로 26단계(AICameraRig)~30단계로 재번호

## 📌 32단계: AI_Movement — VLM 조종을 전제로 한 AI 기능 API (이동·줍기·배치)

### 사용자의 지시 프롬프트 원문
> 그럼 지금 부터 ai가 해야되는 일들을 말해줄게 f키를 상호작용 키로 해서 오브젝트 줍기 및 배치를 할 수 있게 하고 wasd로 기본으로 움직이게 할거야 점프 기능은 없어도 돼 일단 이것만 해서 ai_movement 스크립트로 따로 만들어서 적용시켜줘 카메라는 ai camera 그대로 쓰고
> (설계 문답) ai한테 vlm을 넣어서 작동 시킬건데 그럼 wasd랑 f로 설정을 하는게 아니라 그냥 기능만 넣어놓으면 되는거야? → 기능 API + 디버그 키보드(기본 ON) 구조로 확정

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 키 바인딩과 기능을 분리한 `AI_Movement` 신규 작성 — public 메서드(SetMoveInput/RotateBy/TryPickup/TryPlace)가 기능의 전부이고, 디버그 키보드 블록(WASD/마우스/F)은 이 API를 호출하는 얇은 어댑터로 격리.
- **의사결정**:
  - **API 우선 설계**: 추후 VLM 브리지가 public 메서드를 직접 호출하므로 VLM 연동 시 스크립트 무수정 — 인스펙터 체크(_debugControlEnabled)만 끄면 키보드 입력 경로가 완전히 차단됨 (AICameraRig와 같은 인터페이스 분리 원칙)
  - **범위 절제**: 점프·대쉬·댄스·스테미너·절차적 애니메이션·5칸 인벤토리 전부 제외(요청: "일단 이것만") — 한 손(Hand_Right_jnt)에 하나만 파지
  - **줍기 판정**: Player처럼 Start 캐싱 배열이 아닌 F 시점의 OverlapSphere(가슴 높이, 2m) — 조리 결과물 등 런타임 생성 아이템도 캐싱 갱신 없이 감지
  - **배치 판정**: AICamera(AI의 눈) 중앙 레이로 윗면(법선 y>0.5) 조준 시 표면 위 정렬, 실패 시 전방 발밑 폴백 — Player_ItemPickup.DropHeldItem과 동일 규칙이라 향후 VLM이 "보는 곳에 놓기"로 자연 확장
  - **AI 컴포넌트 정리**: AI에 남아 있던 Player_* 7종(Movement/ItemPickup/FirstPersonHand/BodyVisibility/PickupHighlighter/Crosshair_UI/MopCleaning) 제거 — 플레이어와의 입력 중복 반응·Camera.main 오참조 제거. 제거 전 SerializedObject 전수 검사로 외부 오브젝트가 AI 컴포넌트를 참조하지 않음을 확인

### 🕒 [2026-07-13 15:06] - AI_Movement 기능 API 구현 및 AI 컴포넌트 교체
- **변경 목적**: VLM 조종을 전제로 한 AI 전용 이동·상호작용 기능 확정(1차: 이동/줍기/배치, 점프 없음)
- **수정/추가된 파일**: [AI_Movement.cs](file:///C:/mainproject/Assets/Scripts/AI_Movement.cs) (신규), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — AI 컴포넌트 7종 제거·AI_Movement 부착·AICamera 참조 연결)
- **세부 변경점**:
  - AI_Movement: 기능 API(SetMoveInput/RotateBy/TryPickup/TryPlace) + CharacterController 중력 이동 + 파지 아이템 월드 세우기(LateUpdate) + 디버그 키보드 어댑터(기본 ON)
  - AI 오브젝트: Player_* 컴포넌트 7종 제거, AI_Movement 추가(_aiCamera=AICamera 연결, 손 뼈대는 Awake 자동 탐색)
  - 검증(플레이 모드, API 직접 호출): SetMoveInput(전진) → z 11.05→0.51 이동 확인, TryPickup → 토마토 파지(IsHoldingItem=true), TryPlace → 배치 후 빈손 복귀, 콘솔 에러·경고 0건

## 📌 33단계: AI 절차적 모션 (숨쉬기·걷기 스윙·댄스)

### 사용자의 지시 프롬프트 원문
> ai 직원도 player 처럼 모션 다 만들어줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: Player_Movement의 절차적(Procedural) 뼈대 제어 모션을 AI_Movement에 이식 — Idle 숨쉬기(가슴 y 오프셋), 걷기 다리/팔 스윙(바인드 포즈 기준 사인 회전), 댄스(기본 스텝 + 한 손 스핀 교대).
- **의사결정**:
  - **제외 항목**: 점프 팔 포즈(AI에 점프 없음), 대쉬 배속 스윙(대쉬 없음) — 32단계의 범위 절제 원칙 유지
  - **댄스도 API로**: StartDance()/StopDance()/IsDancing을 public으로 노출하고 디버그 G키는 어댑터로 격리 — 추후 VLM이 감정표현 행동으로 직접 호출 가능. 이동 입력 유입 시 자동 취소(Player와 동일 규칙)
  - **코드 중복 수용**: Player_Movement에서 공용 모션 컴포넌트로 추출(DRY)하는 방안 대신 AI_Movement 내 복제를 선택 — 동작 중인 플레이어 코드를 건드리지 않는 외과적 변경 우선, 두 캐릭터의 모션이 향후 서로 다르게 진화(AI 자율 행동 연출)할 가능성 고려
  - **검증 이슈**: 에디터 미포커스 시 플레이 모드 프레임이 진행되지 않아(frame=2 정체) Application.runInBackground를 런타임에 켜고 검증 진행 — 원격(MCP) 플레이 모드 검증 시 재사용할 수 있는 노하우

### 🕒 [2026-07-13 15:14] - AI_Movement 절차적 모션 이식
- **변경 목적**: AI 직원이 플레이어처럼 숨쉬고·걷고·춤추는 모션을 갖도록 시각적 생동감 부여
- **수정/추가된 파일**: [AI_Movement.cs](file:///C:/mainproject/Assets/Scripts/AI_Movement.cs) (수정 — 모션 로직 추가, 씬 변경 없음)
- **세부 변경점**:
  - Awake에서 모션 뼈대 5종(가슴·양쪽 다리·양쪽 팔·엉덩이) 캐싱 및 바인드 포즈 기억
  - Update 파이프라인: 댄스 중이면 HandleDance 전담, 평상시엔 이동→걷기주기→다리스윙→팔스윙→숨쉬기 순 처리
  - StartDance/StopDance API + 디버그 G키 토글 추가
  - 검증(플레이 모드, API 직접 호출): Idle 가슴 y 오프셋 시간차 변화(0.0884→0.0419) = 숨쉬기 동작, 걷기 중 팔 뼈대 회전 변화 + 이동 확인, 댄스 중 팔 대각 회전(328.8,0,81.5)·스핀 yaw 회전(180→18.8) 확인, 콘솔 에러·경고 0건

## 📌 34단계: 창고 선반(Shelf_Bacon) 품목 재정비 — 감자/피클/베이컨 3단 진열

### 사용자의 지시 프롬프트 원문
> 베이컨들 원래 있어야 하는 모델 넣어주고 맨 위에 칸은 감자로 채워주고 두번째 칸은 피클 칸으로 해줘 베이컨은 맨 밑에 칸에만 정렬되게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **원인 진단(Root Cause)**: 선반의 베이컨이 우유팩처럼 하얗게 보인 것은 모델이 아니라 재질 문제 — bacon-raw.fbx/bacon.fbx에 내장된 `colormap` 재질의 메인 텍스처가 NULL이어서 UV 색이 전부 흰색으로 샘플링됨. 메쉬 자체는 처음부터 올바른 베이컨 모델이었음.
- **해결 방안**: 프리팹의 재질 슬롯을 텍스처가 연결된 공용 `M_KenneyColormap.mat`으로 교체(BaconRaw + 가공 산출물인 Bacon도 동일 결함이라 함께 수리). 선반은 기존 BaconRaw 39개를 전부 걷어내고 칸별 품목을 재배치.
- **의사결정**:
  - **피클 = SI_Food_Ingredients_Gerkin**: BurgerAssembler 재료 테이블과 IngredientBin의 이름 접두사 매칭이 이 프리팹 이름을 "피클"로 인식하므로, 별도 프리팹 신설 없이 그대로 진열(이름 규약 유지). 슬라이스가 얇아 6겹 더미로 쌓아 시각화.
  - **픽업 일관성**: 거킨 프리팹에는 콜라이더/픽업 마커가 없어 선반 인스턴스에 BoxCollider + PickupableItem을 부착 — 베이컨·감자와 동일하게 F키로 집어 재료통 보충 가능.
  - **정렬 규칙**: 기존 배치의 3열 로컬 x(±0.68, 0)와 칸 바닥 y를 그대로 계승하되, 무작위 y회전(6°)을 제거해 격자 정렬.

### 🕒 [2026-07-13 15:27] - 창고 선반 3단 재정비 및 베이컨 재질 수리
- **변경 목적**: 베이컨 재질 깨짐(흰색 렌더링) 수리 + 선반 칸별 품목 지정(위: 감자, 중간: 피클, 아래: 베이컨 정렬)
- **수정/추가된 파일**: [BaconRaw.prefab](file:///C:/mainproject/Assets/Assets_Used/BaconRaw.prefab) (수정), [Bacon.prefab](file:///C:/mainproject/Assets/Assets_Used/Bacon.prefab) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - BaconRaw/Bacon 프리팹: Strip_1·Strip_2의 fbx 내장 colormap 재질(텍스처 NULL)을 M_KenneyColormap.mat으로 교체 (총 4슬롯)
  - Shelf_Bacon: 기존 BaconRaw 39개 제거 → 맨 아래 칸 베이컨 3열×4겹(회전 0, 격자 정렬) 12개, 중간 칸 피클(Gerkin) 3열×6겹 18개(BoxCollider+PickupableItem 부착), 맨 위 칸 감자 3열×2줄 6개 배치
  - 검증: 씬 뷰 스크린샷으로 3단 진열 상태(감자/피클/베이컨 줄무늬 텍스처) 확인 후 씬 저장

## 📌 35단계: 빵 선반 정렬 및 창고 선반 칸별 라벨 표기

### 사용자의 지시 프롬프트 원문
> 빵 배치를 지금 처럼이 아니라 윗 빵을 첫번째칸 밑 빵을 두번째칸으로 정렬해줘 그게 더 보기 편하겠다. 이거 하고 나서 각 칸마다 뭘 정리하는지 이름도 써줘 ai가 보고 판단할 수 있게

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: Shelf_C의 위 두 칸에 윗빵/밑빵이 4개씩 섞여 있던 것을 종류별로 분리(첫째 칸=BunTop 8개, 둘째 칸=BunBottom 8개, 4열×2줄 격자·회전 0). 이어서 창고 선반 5개(A/B/C/Bacon/Drinks)의 각 칸 앞모서리에 TextMesh 한글 라벨 15개를 부착.
- **의사결정**:
  - **라벨 스타일**: IngredientBin.CreateLabel의 TextMesh 방식을 계승하되, 씬에 영구 저장되는 오브젝트이므로 런타임 동적 OS 폰트(Malgun Gothic) 대신 내장 LegacyRuntime 폰트를 사용 — 에디터 생성 동적 폰트는 에셋이 아니라 씬 재로드 시 참조가 깨지기 때문(한글은 동적 폰트의 OS 폴백으로 렌더링됨).
  - **AI 가독성 목적**: 라벨은 VLM 기반 AI 직원이 AICamera 화면만 보고 "어느 칸에 무엇을 정리해야 하는지" 판단할 수 있게 하는 시각 단서 — 별도 데이터 구조 추가 없이 화면 정보만으로 판단 가능하게 하는 설계.
  - **멱등 처리**: 라벨 생성 전 기존 ShelfLabel_ 접두사 오브젝트를 제거해 재실행 시 중복 생성을 방지.

### 🕒 [2026-07-13 15:31] - 빵 선반 종류별 정렬 + 선반 칸 라벨 15개 부착
- **변경 목적**: 빵 종류가 칸마다 섞여 있어 보기 불편한 문제 해소 + AI 직원의 시각 판단용 칸 이름표 제공
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - Shelf_C: 첫째 칸(y≈2.32) 윗 빵 8개, 둘째 칸(y≈1.56) 밑 빵 8개로 재배치(4열×2줄, 회전 정렬), 패티 칸은 유지
  - 선반 5개 × 3칸에 ShelfLabel_ TextMesh 부착 — A(치즈/치즈/양상추), B(양파/양파/토마토), C(패티/밑 빵/윗 빵), Bacon(생베이컨/피클/감자), Drinks(음료×3)
  - 검증: 씬 뷰 스크린샷으로 빵 분리 배치와 라벨 한글 렌더링(정방향, 검정색) 확인 후 씬 저장

## 📌 36단계: 튀김기 자동 튀기기 시간 단축 (10초 → 3초)

### 사용자의 지시 프롬프트
> 감자를 지금 써는것 까지는 있는데 도마 옆에 있는 튀김기에 넣고 튀기는 과정도 있게 해줘 이것도 패티 굽는것처럼 감자를 넣으면 한 3초 뒤에 자동으로 튀겨지게 해줘 감자가 튀겨지면 색도 튀겨진 색으로 변하게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **현황 진단**: 요청하신 튀기기 파이프라인은 27단계에서 이미 구축되어 있었음 — 도마 옆 튀김기(SI_Prop_Fryer)에 공용 가공대 `IngredientProcessor`가 자동 모드(`_autoProcess`)로 붙어 있고, 레시피 `Sliced_PotatoCut → PotatoFried ×3`으로 썰린 감자를 넣으면 자동으로 튀겨짐. 색 변화도 재질 교체로 이미 구현됨(썰린 감자 M_PotatoCut 연노랑 RGBA 0.94/0.83/0.52 → 튀긴 감자 M_PotatoFried 노릇한 갈색 0.87/0.60/0.20).
- **실제 변경점**: 유일한 차이는 소요 시간 — 그릴(패티 3초)과 달리 튀김기는 10초였음. 요청대로 `_processHoldSeconds`를 10 → 3으로 조정해 패티 굽기와 동일한 체감으로 통일. 신규 코드·컴포넌트 없이 씬 직렬화 값 1개만 수정(설정 기반 공용 가공대 설계의 이점).

### 🕒 [2026-07-13 15:40] - 튀김기 자동 튀기기 시간 3초로 단축
- **변경 목적**: 썰린 감자 투입 후 패티 굽기(3초)처럼 약 3초 뒤 자동으로 튀겨지도록 요청 반영 (기존 10초)
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - SI_Prop_Fryer의 IngredientProcessor `_processHoldSeconds` 10 → 3 (자동 모드·용량 3·레시피는 기존 유지)
  - 검증: 저장된 씬 파일에서 튀김기 값 3 반영 확인, 튀긴 감자 프리팹(PotatoFried) 5개 스틱 전부 노릇한 M_PotatoFried 재질 사용 확인

## 📌 37단계: 콜라 디스펜서 조리 체인 (빈 컵 → 콜라 채우기)

### 사용자의 지시 프롬프트
> 음료는 콜라로 할건데 그러면 지금 이게 음료가 들어있는지 안들어있는지 모를거 같으니까 음료가 안들어 있을땐 컵을 흰색으로 해주고 옆에 있는 디스펜서에 흰색 컵을 가져다가 상호작용키를 누르면 음료가 채워지고 색이 빨간색 컵으로 바뀌게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 신규 코드 없이 공용 가공대 `IngredientProcessor`를 소다 디스펜서에 재사용(DRY) — 조리 체인: 흰색 빈 컵(CupEmpty) →(디스펜서 F, 자동 2초) 빨간 콜라 컵(Filled_Cola). 그릴/튀김기와 동일한 "올리면 자동 진행" 패턴.
- **의사결정**:
  - **빈 컵 표현**: 기존 선반 컵 48개는 아틀라스 텍스처(SimpleShopInteriors) 하나로 빨간색이 나오는 구조라 색만 바꿀 수 없어, 순백 단색 재질 `M_CupEmpty`를 신규 생성해 통째로 교체하고 이름을 `SI_Food_Drink → CupEmpty`로 변경(레시피 접두사 매칭 기준). 선반 라벨도 "음료" → "빈 컵"으로 갱신(AI 직원 시각 판단 단서 일관성).
  - **결과 프리팹 스케일**: 원본 SI_Food_Drink.prefab(스케일 1.0)을 결과물로 쓰면 컵 상단(2.38)이 노즐 하단(2.34, 레이캐스트 실측)을 뚫는 문제 확인 → 선반 컵과 동일한 0.7 스케일의 `Cola.prefab`을 복제 생성해 결과물로 지정(원본 프리팹은 메뉴 완성품 모델로 쓰이므로 직접 수정하지 않음, 4-2 원칙).
  - **채움 위치**: 디스펜서 받침(트레이) 표면을 레이캐스트 그리드로 실측(y=1.71)해 `FillAnchor`를 노즐 바로 아래(21.0, 1.71, 23.6)에 배치 — 컵이 노즐 아래에서 채워지는 자연스러운 연출.
  - **소요 시간**: 메뉴 데이터의 콜라 조리 시간(2초)과 일치시켜 자동 2초로 설정.

### 🕒 [2026-07-13 15:50] - 콜라 디스펜서 채우기 체인 구현
- **변경 목적**: 음료(콜라)의 채움 여부를 색으로 구분(빈 컵=흰색, 콜라=빨간색)하고 디스펜서에서 F키로 채우는 조리 과정 신설
- **수정/추가된 파일**:
  - [M_CupEmpty.mat](file:///C:/mainproject/Assets/Assets_Used/M_CupEmpty.mat) (신규 — 순백 단색 재질)
  - [Cola.prefab](file:///C:/mainproject/Assets/Assets_Used/Cola.prefab) (신규 — SI_Food_Drink 복제, 0.7 스케일 빨간 콜라 컵)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 선반 컵 48개 개명/재질 교체, 라벨 3개, 디스펜서 FillAnchor + IngredientProcessor)
- **세부 변경점**:
  - Shelf_Drinks의 컵 48개: 이름 `CupEmpty`로 변경 + M_CupEmpty(흰색) 적용, 칸 라벨 3개 "음료" → "빈 컵"
  - SI_Prop_SodaDispencer_01에 IngredientProcessor 부착: 자동 모드 2초, 용량 1, 레시피 `CupEmpty → Cola ×1`, 결과 접두사 `Filled_`
  - 검증: 스크린샷으로 흰색 컵 선반·라벨 확인, 임시 배치로 콜라 컵이 받침(y1.71) 위·노즐(하단 y2.34) 아래에 간섭 없이 안착(상단 y2.18) 확인 후 씬 저장, 콘솔 에러·경고 0건

## 📌 38단계: 서빙 트레이 시스템 (주문 음식 적재 → 손님 전달)

### 사용자의 지시 프롬프트
> 회색에서는 햄버거 조립을 하는거고 그 옆에 트레이랑 트레이 위에 주문 받은거에 따라서 햄버거, 감자튀김, 음료를 배치해서 손님에게 주는 방식으로 할거야 이거 적용해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 조립대(회색 패드) 옆 카운터에 서빙 트레이(빈 트레이 모델 SI_Prop_FastfoodTray_02)를 배치하고 신규 `ServingTray` 스크립트로 두 동작을 담당 — ① 적재: 완성 음식(조립 버거/Packed_Fries/Filled_Cola)을 들고 트레이 조준-F → 3슬롯에 배치, ② 서빙: 트레이를 들고(빈손 F 줍기) 음식 대기 손님 근처 F → 주문 일치 음식이 손님 앞 테이블로 옮겨지고 `Order.Complete()` → 손님 FSM이 식사(Eating)로 전이. 이로써 주문 발행(Customer)→조리(가공대/조립대)→전달(트레이)의 주문 파이프라인이 처음으로 닫힌다.
- **의사결정**:
  - **F키 충돌 해소(핵심)**: 트레이는 "줍기 대상(PickupableItem)"이면서 "배치 표면"이라 음식을 든 채 조준-F 하면 Player_ItemPickup(실행순서 150)이 트레이를 먼저 주워버리는 충돌 발생 → `PickupableItem`에 `AimPickupRequiresEmptyHand`(빈손 전용 줍기) 플래그를 추가하고 에임 탐색에서 손에 든 동안 제외. 트레이와 트레이 위 음식이 이 플래그를 사용해 "음식 든 F=적재, 빈손 F=줍기"로 의미가 갈린다.
  - **주문-완성품 매칭 규약**: 버거 6종은 조립대 산출 규약 `Burger_+메뉴 displayName`으로 자동 매칭(조립대 레시피명과 메뉴 displayName이 동일함을 이용), 기계 조리 메뉴는 직렬화 매핑(fries→Packed_Fries, cola→Filled_Cola). 이상한버거는 어떤 주문과도 매칭되지 않아 서빙 불가(의도된 동작).
  - **음식 정리 책임**: 서빙된 음식은 PickupableItem 제거+콜라이더 비활성으로 장식 모형화하고, `Customer.ReceiveFood()`로 등록해 손님 퇴장(BeginLeaving) 시 함께 파괴 — 테이블 잔여물 누적 방지(팁 정리 규약과 대칭).
  - **테이블 상판 감지**: 팁 생성(SpawnTip)과 동일한 방식 — 손님 전방 0.75m 지점에서 하향 레이캐스트로 상판 높이를 실측하고 실패 시 폴백 높이 사용.
  - **서빙 손님 선정**: F 입력 시에만 반경 2.5m 내 WaitingForFood 손님을 탐색(매 프레임 비용 없음), 트레이 음식과 주문이 일치하는 최근접 손님 1명에게 전달.

### 🕒 [2026-07-13 16:09] - 서빙 트레이 적재·전달 시스템 구현
- **변경 목적**: 조리된 음식(버거/감자튀김/콜라)을 손님에게 전달하는 수단 부재 해소 — 주문 파이프라인 완결
- **수정/추가된 파일**:
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (신규 — 적재/서빙 로직)
  - [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정 — AimPickupRequiresEmptyHand 플래그 추가)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 에임 탐색에서 빈손 전용 대상 제외 4줄)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — ReceiveFood 등록 + 퇴장 시 음식 모형 정리)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — ServingTray 배치: 조립대 오른쪽 카운터 (13.05, 1.48, 14.3), 0.8 스케일, BoxCollider+PickupableItem+ServingTray, 슬롯 앵커 3개)
- **세부 변경점**:
  - ServingTray: 실행순서 200(조립대와 동일 규약), 적재 시 IsStackable 해제·빈손 전용 플래그 부여로 F 의미 충돌 차단, 빈손 조준-F로 트레이에서 음식 회수 가능(슬롯 자동 반환)
  - 검증(플레이 모드): 감자튀김 주문 손님 서빙 → Order Completed·음식이 테이블 상판(y1.54) 위 안착, 치즈버거 주문 손님에게 Burger_치즈버거 서빙 → Completed·식사 후 퇴장 시 음식 모형 파괴 확인, 콘솔 에러·경고 0건

## 📌 39단계: 트레이 3개화 + 좌측 트레이 모음(스택)

### 사용자의 지시 프롬프트
> 트레이를 최대 3개까지 깔 수 있게 해줘 그리고 좌측에 트레이 모음을 만들어 놔서 트레이에서 하나씩 빼게 하자

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 신규 코드 없이 기존 줍기 규약만으로 구현 — 서빙 트레이를 프리팹화(`ServingTray.prefab`)하고 인스턴스 3개를 카운터 좌측(주방 시점 +x, x14.6)에 수직 스택으로 배치. "하나씩 빼기"=빈손 조준-F 줍기(맨 위부터), "깔기"=Q 내려놓기(조준한 상판 위 안착), "반납"=모음 근처에서 트레이 든 채 F(PickupableItem 원위치 되돌려놓기 — 각자 자기 층으로 복귀해 스택이 복원됨). 최대 3개 제한은 트레이 실물이 3개뿐이라는 물리적 제약으로 자연 성립.
- **의사결정**:
  - **프리팹화**: 콜라이더+PickupableItem+ServingTray+슬롯 앵커 3개 구성을 프리팹으로 승격해 개수 변경이 인스턴스 추가/삭제만으로 가능해짐.
  - **사고 수습**: 플레이 모드 중 프리팹을 저장하는 바람에 사용자가 테스트로 올려둔 Burger_이상한버거가 프리팹에 포함됨 → LoadPrefabContents로 TraySlot 앵커 외 자식을 제거해 정리. (플레이 모드 중 씬 편집은 롤백된다는 교훈 재확인)

### 🕒 [2026-07-13 16:20] - 트레이 프리팹화 및 3단 스택 배치
- **변경 목적**: 서빙 트레이를 3개로 늘리고 전용 보관 지점(모음)에서 꺼내 쓰는 운영 방식 요청 반영
- **수정/추가된 파일**:
  - [ServingTray.prefab](file:///C:/mainproject/Assets/Assets_Used/ServingTray.prefab) (신규 — 트레이 모델+콜라이더+PickupableItem+ServingTray+슬롯 앵커 3개)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 단일 ServingTray 제거, ServingTray_1~3을 (14.6, 1.48/1.54/1.59, 14.3) 스택 배치)
- **세부 변경점**:
  - 트레이 모음: 카운터 좌측 x14.6에 3단 스택(층간 0.055) — 빼기/깔기/반납 모두 기존 F/Q 규약 재사용
  - 검증: 스크린샷으로 3단 스택 확인, 플레이 모드에서 3개 인스턴스 모두 정상 초기화(enabled·빈손 전용 플래그 True) 확인, 콘솔 에러·경고 0건

## 📌 40단계: 트레이 모음 8개 확장 + 배치 공간 확보 이동

### 사용자의 지시 프롬프트
> 트레이 모음에 있는 트레이의 개수를 8개까지 늘려주고 트레이 모음 위치를 트레이 모음과 햄버거 조합하는 회색공간 사이에 트레이가 3개 정도까지 배치할 공간이 만들어지게 왼쪽으로 옮겨줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 39단계에서 프리팹화해 둔 덕분에 코드 변경 없이 씬 편집만으로 처리 — 스택을 x14.6 → x16.2로 이동(카운터 상판이 x19까지 평탄함을 레이캐스트로 확인)하고 인스턴스 5개를 추가해 8단 스택으로 확장.
- **공간 계산**: 조립대 오른쪽 끝(x12.14) ~ 스택 왼쪽 끝(x15.72) 사이 3.58m — 트레이 폭 0.96m 기준 3개(2.88m) + 간격 여유가 확보된다.

### 🕒 [2026-07-13 16:25] - 트레이 모음 8단 확장 및 x16.2 이동
- **변경 목적**: 서빙 트레이 재고 확대(3→8) 및 조립 공간 옆 트레이 3개 배치 공간 확보
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — ServingTray_1~3 이동, ServingTray_4~8 추가)
- **세부 변경점**:
  - 트레이 모음: (16.2, 1.48~1.87, 14.3) 8단 스택(층간 0.055)
  - 검증: 스크린샷으로 8단 스택과 조립대 사이 빈 카운터 공간 확인 후 씬 저장, 콘솔 에러·경고 0건

## 📌 41단계: 트레이 스테이션 — 위에서부터 빼기 + 지정 자리 3곳 F 배치

### 사용자의 지시 프롬프트
> 트레이를 뺄때는 위에서부터 차례대로 빼게 해주고 옆에 트레이를 하나씩 배치 할 수 있게 해줘 최대 3개로 지금 배치가 안된다

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **문제 진단**: 스택이 개별 PickupableItem 8개라 옆/중간 트레이를 조준하면 중간부터 빠져 위 트레이가 공중에 뜨고(스크린샷 확인), 배치는 전용 F 동작이 없어 다른 가공대들과 조작감이 어긋났다(Q 내려놓기만 가능).
- **해결 방안**: 신규 `TrayStation` 스크립트가 모음과 배치 구역을 통합 관리 — ① 빼기: 스택 안 트레이는 콜라이더를 꺼 개별 조준을 차단하고 스테이션 박스가 조준을 받아 항상 **맨 위부터** 꺼내 손에 들려줌(TryGiveItem), ② 배치: 트레이를 든 채 배치 구역(투명 얇은 콜라이더) 조준-F → 왼쪽 자리부터 순서대로, **자리 3개 초과 시 거부**, ③ 반납: 스택 조준-F → 맨 위에 재적재. 배치된 트레이는 일반 규약(빈손 F 줍기·음식 적재)이 그대로 적용되고, 집어가면 자리가 자동으로 빈다.
- **의사결정**:
  - **원위치 되돌려놓기 비활성**: PickupableItem의 origin 복귀는 스테이션의 스택 순서 관리와 충돌하므로 관리 대상 트레이는 `OriginReturnEnabled=false`로 전환 — 반납 경로를 스택 조준-F 하나로 일원화.
  - **거리 판정 기준**: 스택(x16.2)과 배치 구역(x12.8~14.7)이 좌우로 길어, 스테이션 중심 대신 **조준 지점(hit.point)** 기준으로 상호작용 거리를 판정.
  - **최대 3개 제한**: 배치 자리 배열 크기(3)로 상한이 데이터화 — 자리 Transform만 추가하면 확장 가능.

### 🕒 [2026-07-13 16:34] - 트레이 스테이션(스택 관리·지정 배치) 구현
- **변경 목적**: 스택 중간 빼기로 인한 부양 현상 제거, F 기반 트레이 배치(최대 3) 미동작 해소
- **수정/추가된 파일**:
  - [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs) (신규 — 스택 빼기/반납/자리 배치 관리)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — TrayStation 루트(스택 박스 콜라이더) + StackPoint + PlacementArea(투명 콜라이더 2.9×0.7) + TraySpot_1~3(x12.8/13.75/14.7), 트레이 8개를 스테이션 자식으로 이관)
- **세부 변경점**:
  - 스택 안 트레이 콜라이더 일괄 비활성(개별 조준 차단), 배치 시 재활성(적재/줍기 대상 복귀)
  - 검증(플레이 모드, 리플렉션 시나리오): 초기 8단 적층·콜라이더 off → 빼기 시 맨 위(ServingTray_8)부터 → 배치 3회가 자리 1→2→3(x12.8/13.75/14.7) 순서로 안착·콜라이더 on → 4번째 배치 거부(손에 유지) → 반납 시 스택 맨 위 복귀·콜라이더 off, 콘솔 에러·경고 0건


## 📌 42단계: 재료 진열대 개편 — 피클 칸 제거·라벨 양면화·재고 뒤쪽 배치

### 사용자의 지시 프롬프트
> 가운데에 있는 피클 없애주고 재료 배치 글자를 뒤에서도 보이게 해줘 그리고 재료를 넣으면 앞에서 부터 배치되는게 아니라 뒤에서부터 배치되게 해줘 햄버거 조립하는게 뒤편에 있으니까 꺼내기 쉽게 뒤에서 부터 배치되는걸로 가자

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **문제 진단**: ① 피클 통(Bin_Gerkin)이 진열대에 남아 있음, ② TextMesh 라벨이 손님 쪽(+z) 단면이라 조립대 쪽(-z)에서는 좌우 반전으로 읽을 수 없음, ③ 재고 모형이 통 피벗(트레이 앞쪽 z≈18.99)에 쌓여 뒤편 조립 동선에서 멀었음.
- **해결 방안**:
  - 피클 칸: 씬에서 Bin_Gerkin 삭제 — 창고 선반(Storage/Shelf_Bacon)의 통피클이 남아 있어 피클 레시피 4종의 재료 조달 경로는 유지된다.
  - 라벨 양면화: `CreateLabel`을 위치/회전을 받는 헬퍼로 분리(DRY)하고 앞(+z, y180°)·뒤(-z 칸 끝, y0°) 라벨 2장을 생성 — 단면 TextMesh의 반전 문제를 물리적 이중 라벨로 해소.
  - 재고 뒤쪽 배치: `STOCK_LOCAL_OFFSET(0,0,-1.1)` 상수로 쌓기 앵커를 칸 뒤쪽 끝(z≈17.9)으로 이동. 조준-상호작용이 계속 성립하도록 8개 통의 BoxCollider를 칸 전체 깊이로 확장(center z 0→-0.5, size z 0.6→1.6) — 재고를 직접 조준해도 꺼내기가 동작한다.

### 🕒 [2026-07-13 16:50] - 진열대 피클 제거·양면 라벨·재고 후방 배치
- **변경 목적**: 조립대가 진열대 뒤편에 있어 뒤에서 라벨을 읽고 재료를 꺼내기 쉽게 진열 방향 전환, 피클 칸 정리
- **수정/추가된 파일**:
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — 양면 라벨 생성, 재고 후방 앵커)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Bin_Gerkin 삭제, 재료통 8개 콜라이더 깊이 확장)
- **세부 변경점**:
  - 라벨: Label_Front(로컬 z+0.38, y180°)·Label_Back(로컬 z-1.38, y0°) 2장 생성, 35° 기울임 동일
  - 재고: AddStockVisual이 통 피벗 대신 로컬 (0,0,-1.1) 앵커 기준으로 수평 정렬·수직 적층
  - 검증(플레이 모드): 뒤편 시점에서 라벨 8종 정상 판독·피클 칸 소멸 확인, 리플렉션으로 치즈/패티 재고 3개씩 추가해 뒤쪽 끝 적층 확인, 앞면 라벨 유지 확인, 콘솔 에러·경고 0건


## 📌 43단계: 도마 자동 썰기 전환 (3초)

### 사용자의 지시 프롬프트
> 재료 써는것도 패티랑 베이컨 굽는 것처럼 도마에 올리기만 하면 자동으로 잘리게 해줘 자르는데 걸리는 시간은 3초로 하자

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: IngredientProcessor는 이미 홀드/자동/재입력 3가지 모드를 전략 플래그로 지원하므로 코드 변경 없이 씬 설정만 전환 — 도마(cutting-board-japanese)의 `_autoProcess`를 켜고 `_processHoldSeconds`를 1.5→3초로 변경해 그릴(자동·3초)과 동일한 동작 규약으로 통일.
- **효과**: 재료(치즈/토마토/양파/감자)를 F로 올려놓기만 하면 흔들림 연출과 함께 3초 후 자동으로 썰린 묶음이 생성되며, 자리를 떠나도 진행된다(그릴과 동일).

### 🕒 [2026-07-13 16:56] - 도마 가공 모드 자동(3초) 전환
- **변경 목적**: 썰기 조작을 굽기와 동일한 자동 방식으로 통일해 조작 부담 축소
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 도마 IngredientProcessor 설정 _autoProcess=true, _processHoldSeconds=3)
- **세부 변경점**:
  - 검증(플레이 모드): 치즈를 도마에 올린 뒤 F 홀드 없이 3초 경과 시 Sliced_SI_Food_Ingredients_Cheese 5장 묶음 자동 생성·슬롯 반환 확인, 콘솔 에러·경고 0건


## 📌 44단계: 피클칸 복원 (빈 통) — 42단계 삭제 정정

### 사용자의 지시 프롬프트
> 아 피클칸을 없애라는게 아니라 들어있는 피클만 없애라는거였어 피클칸 다시 만들어줘 가운데에 있는 재료보관함에

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **의도 정정**: 42단계의 "피클 없애기"는 칸 삭제가 아니라 **초기 재고 비우기**였음 — 진열대(재료보관함)의 원래 칸 자리(로컬 x3, 월드 15.5)에 Bin_Gerkin을 재생성.
- **해결 방안**: 기존과 동일한 IngredientBin 설정(접두사/프리팹/최대 10개)으로 복원하되 `_initialCount`만 10→**0**으로 변경해 빈 통으로 시작. 콜라이더는 42단계에서 통일한 확장 규격(칸 전체 깊이, center z -0.5 / size z 1.6)을 적용해 다른 8칸과 규약 일치.

### 🕒 [2026-07-13 16:58] - 피클칸 재생성 (초기 재고 0)
- **변경 목적**: 피클 칸은 유지하고 들어있던 피클만 제거하려던 원래 의도 반영
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Bin_Gerkin 재생성, _initialCount=0)
- **세부 변경점**:
  - 검증(플레이 모드): 칸 활성·재고 0·양면 피클 라벨(Label_Front/Label_Back) 생성 확인, 콘솔 에러·경고 0건


## 📌 45단계: 재료통 뒤편 상호작용 — 거리 판정 기준을 조준 지점으로 전환

### 사용자의 지시 프롬프트
> 지금 뒤에서는 재료가 안빠지네 뒤에서 재료가 빠지게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **문제 진단(Root Cause)**: IngredientBin의 상호작용 거리 판정이 **통 피벗**(트레이 앞쪽 z≈18.99) 기준이라, 뒤편 통로에 선 플레이어는 수평 거리 2.09m로 `_interactRange`(2m)를 초과해 F 입력이 무시됐다. 42단계에서 재고·콜라이더를 뒤쪽으로 확장했지만 거리 기준점은 그대로였던 것.
- **해결 방안**: 거리 판정 기준을 통 피벗에서 **에임 레이가 콜라이더에 닿은 지점(hit.point)**으로 전환 — `IsAimedAt`이 조준 지점을 out으로 반환하고, Update가 그 지점과 플레이어의 수평 거리를 검사한다. 칸이 깊어져도(1.6m) 앞/뒤 어느 쪽이든 조준한 면이 가까우면 상호작용이 성립하며, 41단계 TrayStation의 hit.point 거리 판정 규약과 일치한다.

### 🕒 [2026-07-13 17:05] - 재료통 거리 판정 hit.point 기준 전환
- **변경 목적**: 뒤편(조립 동선)에서 재료 꺼내기/넣기 불가 문제 해소
- **수정/추가된 파일**: [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — IsAimedAt out 파라미터화, 조준 지점 기준 거리 검사)
- **세부 변경점**:
  - 검증(플레이 모드): 뒤편 통로(z16.9)에서 패티 칸 조준 시 aimed=True·조준 지점 거리 0.79m로 판정 성립, 꺼내기(재고 2→1, 손에 패티)·되넣기(1→2, 빈손) 왕복 확인, 구 기준 거리 2.09m>2m로 원인 재현 확인, 콘솔 에러·경고 0건


## 📌 46단계: 배치 트레이 줍기 불가 수정 — 같은 프레임 F 이중 처리 차단

### 사용자의 지시 프롬프트
> 지금 햄버거가 올라가있는데 트레이가 안들어지네 이거 왜이래

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **문제 진단(Root Cause)**: 같은 프레임 F 이중 처리. 빈손 F로 배치된 트레이를 조준하면 ① Player_ItemPickup(실행순서 150)이 트레이를 손에 들리며 콜라이더를 끄고, ② 같은 프레임의 TrayStation(200)이 동일한 F를 보고 레이캐스트 — 콜라이더가 꺼진 트레이를 레이가 통과해 **배치 구역 콜라이더**에 닿고, "트레이 든 채 배치 구역 조준-F" 조건이 성립해 방금 든 트레이를 **즉시 도로 배치**한다. 줍기+되놓기가 한 프레임에 상쇄되어 사용자는 "트레이가 안 들린다"로 인지. (41단계 검증이 리플렉션 호출이라 실제 키 입력 경로의 이 충돌을 놓침)
- **해결 방안**: ServingTray 서빙 경로에 이미 있던 소비 가드(`CurrentPickupCandidate != null` = 이번 F는 줍기로 소비됨)를 ① TrayStation.Update 진입부와 ② ServingTray 적재 분기(트레이 위 음식 줍기 직후 재적재 방지)에 동일 규약으로 적용.
- **검증 설계**: 플레이 모드에서 F 프레임을 순서대로 시뮬레이션(150 줍기 → 200 판정) — 가드 부재 시 레이가 PlacementArea에 닿고 재배치 조건이 성립함(버그 재현)과, 가드가 이를 차단해 트레이가 손(Hand_Right_jnt)에 유지됨을 모두 확인.

### 🕒 [2026-07-13 17:18] - 트레이/음식 줍기 F 소비 가드 적용
- **변경 목적**: 배치된 트레이(와 트레이 위 음식)를 빈손 F로 집는 순간 도로 배치/재적재되는 이중 처리 해소
- **수정/추가된 파일**:
  - [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs) (수정 — Update 진입부 F 소비 가드)
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정 — 적재 분기 F 소비 가드)
- **세부 변경점**:
  - 검증(플레이 모드): 트레이+버거 적재 상태에서 줍기 시뮬레이션 → 가드 차단으로 트레이가 손에 유지, 버거 개별 줍기도 정상, 콘솔 에러·경고 0건


## 📌 47단계: 히터 감자 두 줄 배치 + 포장 선반 가득 참 차단

### 사용자의 지시 프롬프트
> 여기에 감자 5개 배치하는거 일자가 아니라 앞에 2개 뒤에 3개로 두줄 배치로 바꿔줘 그리고 앞에 캡을 씌어서 배치하는거 5개가 꽉 채워져 있으면 추가로 배치 안되게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **배치 변경**: 히터(SI_Prop_FriesHeater_01)의 투입 슬롯 HeatSlot_1~5가 일자 한 줄(로컬 z -0.2, x ±0.52 간격 0.26)이어서 앞줄 2개(로컬 z -0.05, x ±0.175) / 뒷줄 3개(로컬 z -0.35, x 0·±0.35)의 두 줄 격자로 재배치. 임시 마커 스크린샷으로 박스 내부 수납 확인.
- **문제 진단(Root Cause)**: 포장 결과물(Packed_Fries)이 놓이는 앞 선반(ResultSlot_1~5)은 `_resultCursor` 단순 순환(모듈러 인덱싱)이라 5자리가 모두 차 있어도 기존 결과물 위에 겹쳐 계속 생성됐다.
- **해결 방안**: 순환 커서를 **점유 추적 배열**(`_resultOccupants`)로 교체 — 결과물 생성 시 자리를 점유로 기록하고, 부모가 생기면(줍기 시 SetParent(_handBone) 규약) 자리를 해제한다. `TryGetResultAnchor`가 빈 자리 탐색에 실패하면 `FinishProcessing`이 완료를 보류해 원물이 히터 위에 남는다(파괴·유실 없음). 결과 앵커 배열을 쓰지 않는 그릴/튀김기 경로는 기존 동작 그대로.

### 🕒 [2026-07-13 17:45] - 히터 슬롯 두 줄 재배치 및 포장 선반 점유 가드
- **변경 목적**: 히터 감자 5개를 앞 2 / 뒤 3 두 줄로 배치하고, 포장 결과물 선반 5자리가 가득 차면 추가 포장(배치)이 안 되게 차단
- **수정/추가된 파일**:
  - [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정 — _resultCursor 순환 제거, _resultOccupants 점유 추적·TryGetResultAnchor/ReleaseTakenResults 도입, 가득 참 시 FinishProcessing 보류)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — HeatSlot_1~5 두 줄 좌표 이동)
- **세부 변경점**:
  - HeatSlot_1·2 앞줄(월드 z 23.95), HeatSlot_3·4·5 뒷줄(월드 z 24.25)로 이동 — 박스 내부 수납 스크린샷 확인
  - 검증(플레이 모드, 리플렉션): 빈 선반→슬롯 0 배치 성립, 5자리 점유→배치 차단(false), 하나 집어감(부모 생성)→해당 자리 재사용, 하나 파괴→유니티 null 판정으로 자리 해제, 콘솔 에러·경고 0건


## 📌 48단계: 가공대 슬롯 점유 가드 — 완성품을 치워야 새 재료 투입 가능

### 사용자의 지시 프롬프트
> 감자 튀김기 하나 당 하나씩만 들어가게 해줘 지금 튀김기가 3개가 있으니 각 튀김기당 하나씩 해서 총 3개만 되게 하고 콜라도 음료 따라진 컵이 있어도 그 위에 빈컵이 놔지는데 이것도 안놔지고 음료가 따라진 컵을 치워야 빈컵을 놀 수 있게 해줘. 다른 방식들도 각 구역에 다 된 것들을 먼저 치워야 넣어야 하는것들을 넣을 수 있게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **문제 진단(Root Cause)**: 결과 앵커 배열을 쓰지 않는 가공대(튀김기·콜라 디스펜서·그릴·도마)는 가공 완료 시 결과물이 **가공하던 슬롯 자리**(바스켓/컵 앵커)에 남는데, 완료 순간 처리 목록(`_slots`)에서 제거되어 그 슬롯이 빈 자리로 판정된다. 그래서 튀겨진 감자·채워진 콜라가 그대로 있어도 그 위에 새 재료가 겹쳐 올라갔다.
- **해결 방안**: 47단계에서 포장 선반에 도입한 점유 추적 규약을 슬롯 앵커에도 대칭 적용 — 슬롯 앵커별 완성품 점유 배열(`_anchorResultOccupants`)을 추가하고, 결과물이 슬롯 자리에 남는 경우 그 슬롯을 점유로 기록한다. 배치 시 빈 앵커 탐색(`TryFindFreeAnchorIndex`)이 가공 중 재료와 미수거 완성품을 모두 점유로 취급하며, 빈 앵커가 없으면 배치 자체가 거부된다. 점유 해제는 완성품에 부모가 생기거나(손/트레이로 이동) 파괴될 때(유니티 null 판정) 자동으로 이뤄진다.
- **의사결정**:
  - **씬 무수정**: 튀김기(용량 3·바스켓 앵커 3)·콜라(용량 1) 등 씬 설정은 이미 요구 개수와 일치 — 스크립트 한 파일 수정으로 5개 가공대 전부에 일괄 적용(설정 기반 공용 가공대 설계의 이점).
  - **앵커 공유 폴백 제거**: 기존 "앵커가 용량보다 적으면 첫 지점 공유" 폴백은 겹침 배치의 원인이므로 제거 — 현재 씬의 모든 가공대는 용량과 앵커 수가 일치해 영향 없음.
  - **히터 무영향**: 결과 앵커 배열을 쓰는 히터는 완성품이 앞 선반으로 옮겨지므로 투입 슬롯은 기존대로 즉시 재사용 가능(47단계 선반 가드가 이미 담당).

### 🕒 [2026-07-13 18:26] - 가공대 슬롯 앵커 완성품 점유 가드 적용
- **변경 목적**: 튀김기 바스켓당 감자 1개(총 3개) 제한, 콜라 완성 컵 위 빈 컵 겹침 방지 등 "완성품을 먼저 치워야 새 재료 투입" 규칙 전면 적용
- **수정/추가된 파일**: [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정 — _anchorResultOccupants 점유 배열, TryFindFreeAnchorIndex 도입, FinishProcessing 슬롯 점유 기록, ReleaseTakenAnchorResults 해제)
- **세부 변경점**:
  - FindFreeAnchorIndex(항상 성공, 공유 폴백) → TryFindFreeAnchorIndex(가공 중 + 미수거 완성품 점유 검사, 실패 시 배치 거부)로 교체
  - FinishProcessing: 결과 앵커 배열/단일 결과 앵커가 없는 가공대는 완성품 묶음을 해당 슬롯 앵커 점유물로 기록
  - 검증(플레이 모드, 리플렉션): 튀김기 3앵커 완성품 점유 → 배치 거부(False), 1개 수거(부모 생성) → 그 앵커만 해제(idx 1), 1개 파괴 → 유니티 null 판정 해제(idx 2), 콜라 완성 컵 점유 → 거부 / 수거 → 허용 전부 확인, 수정 코드발 콘솔 에러·경고 0건


## 📌 49단계: 슬롯 점유 해제 판정 보강 — "자리를 떠났는가" 기준으로 전환

### 사용자의 지시 프롬프트
> 지금 썬것들을 재료보관함에 옮겨야 새로운게 놔지는데 이게 아니라 도마 위에 있는것만 치워도 새로운걸 놀 수 있는걸로 바꿔주

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **문제 진단(Root Cause)**: 48단계의 점유 해제 조건이 "완성품에 부모가 생겼는지"(손/트레이 이동) 하나뿐이었다. 썬 묶음을 집은 뒤 숫자 키로 슬롯을 바꾸면 인벤토리 수납 상태(부모 없음 + 비활성, Player_ItemPickup.Unequip)가 되어 해제 조건을 영원히 통과하지 못하고, 재료보관함 투입(오브젝트 파괴) 시에만 유니티 null 판정으로 해제됐던 것.
- **해결 방안**: 해제 판정을 "완성품이 원래 자리에 아직 있는가"로 전환 — 공용 헬퍼 `HasOccupantLeft`가 ① 부모 생성(손/트레이) ② 비활성화(인벤토리 수납) ③ 앵커에서 0.5m 이상 이격(다른 곳에 내려놓음) 중 하나라도 성립하면 자리를 떠난 것으로 본다. 어떤 경로로 치웠든 도마(가공대)에서 사라지기만 하면 즉시 새 재료를 올릴 수 있다.
- **의사결정**: 같은 부모-생성 단일 조건을 쓰던 히터 포장 선반 해제(`ReleaseTakenResults`)도 동일 결함(수납 시 자리 고착)이 있어 같은 헬퍼로 통일(DRY) — 두 점유 체계의 해제 규약이 하나로 수렴.

### 🕒 [2026-07-13 18:34] - 점유 해제 판정 HasOccupantLeft 헬퍼 통일
- **변경 목적**: 썬 재료를 도마에서 집기만 해도(수납 포함) 새 재료를 올릴 수 있게 해제 조건 확대
- **수정/추가된 파일**: [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정 — HasOccupantLeft 헬퍼 신설, 슬롯 앵커/결과 선반 해제 로직 교체)
- **세부 변경점**:
  - 해제 조건: 부모 생성 단일 → 부모 생성 ∨ 비활성(수납) ∨ 앵커 0.5m 이상 이격 3중 판정
  - 검증(플레이 모드, 리플렉션): 도마 완성품이 자리에 있으면 거부(False), 수납(비활성)/1.2m 이동/부모 생성 각각 즉시 해제(True) 확인, 콘솔 에러·경고 0건


## 📌 50단계: AI 연동 리팩토링 — InteractionSystem 공용 API (대상 ID + Actor + ActionResult)

### 사용자의 지시 프롬프트 원문
> 인벤토리는 없는게 더 좋을거 같아 계산하는게 복잡해지니까 AI_Movement에 있는 코드 [AI 연동 관련 리팩토링 요청 — 이번 주 최우선] 지금 구현된 상호작용(잡기/굽기/썰기/조립)이 F키 핸들러 안에 로직으로 박혀 있는데, AI 직원이 같은 동작을 호출할 수 있어야 해서 아래처럼 구조 변경이 필요해. (중략) F키 핸들러 안의 로직을 전부 InteractionSystem의 public 함수로 옮기고, F키는 그 함수를 한 줄로 호출만 하게 만들기. 함수는 (대상 ID, 행위자 Actor)를 받고, void 금지 ActionResult(성공/실패+이유) 반환, 대상은 조준이 아니라 ID로 찾기. AI 경로에는 조준·시선 조건 절대 넣지 말 것. 이게 다 적용 되게 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: 상호작용을 3계층으로 재구성 — ① `Actor` 추상화(PlayerActor/AIActor 어댑터)로 "누가 하는지"를 인자화, ② 각 스테이션의 F 핸들러 로직 본문을 Actor를 받는 public 함수(`TryPlaceFrom`/`TakeFrom`/`InsertFrom`/`TryPlaceIngredientFrom`/`TryLoadFrom`/`TryServeFrom`/`TakeTrayFrom` 등, 전부 `ActionResult` 반환)로 이관, ③ `InteractionSystem` 싱글턴이 오브젝트 ID 조회(`InteractableId` 정적 레지스트리) + 거리 판정(IsNear, 반경 1.5m, 콜라이더 바운드 최근접점 기준)만으로 그 함수들을 호출하는 verb API(PickUp/PutDown/Cut/Grill/Fry/FillDrink/Pack/Assemble/LoadTray/Serve/TakeTray/PlaceTray/ReturnTray)를 제공.
- **의사결정**:
  - **입구 2개 분리**: 플레이어 F키는 기존 조준(레이캐스트)으로 대상을 정한 뒤 같은 공용 함수를 호출만 하고(각 스테이션 Update가 어댑터 역할), AI는 `AIExecutor.Do(action, objectId)` → InteractionSystem 경로로 조준·시선 조건 없이 호출한다. 실행순서(150/200) 기반 F 소비 가드가 얽혀 있어 플레이어 입력 중앙화는 의도적으로 보류 — 로직 본문 공유라는 목적은 달성하면서 기존 플레이 동작 회귀 위험을 차단.
  - **AI 인벤토리 배제**: 사용자 결정에 따라 AI는 한 손에 하나만 (AIActor → AI_Movement에 신설한 TakeHeldItem/TryReceiveItem 위임). 실패 시 hands_full 반환.
  - **실패 사유 상수화**: ActionResult에 REASON_ 상수 22종(too_far/hands_full/wrong_item/ingredient_not_cut/ingredient_not_cooked 등) — 학습 라벨 일관성을 위해 호출부 문자열 하드코딩 금지. Assemble은 생재료 투입 시 "무슨 가공이 부족한지"(생패티→그릴, 치즈→도마)를 사유+힌트로 반환.
  - **시선은 연출로만**: 액션 성공 확정 후 AIExecutor가 FaceTarget(0.2초 회전)을 재생 — 판정에 관여하지 않아 학습 데이터 노이즈 없음. ActionResult.Target 필드가 연출 대상을 전달.
  - **move_to**: NavMesh 없이 직선 조향(손님 이동과 동일 규약) + 콜라이더 바운드 기준 도착 판정(1.2m) + 1초 무진행 시 정지(막힘 감지). 설비를 우회하는 경로 탐색은 미지원 — VLM이 경유지를 주거나 추후 NavMesh 도입 필요(알려진 제약).
  - **디버깅 1**: AI_Movement의 디버그 키보드(_debugControlEnabled)가 매 프레임 SetMoveInput(0)으로 executor 주행을 덮어쓰는 충돌 발견 → 씬 값 비활성화(32단계 설계의 "VLM 연동 시 체크 해제" 시점 도래) + 주행 중 DebugControlSuppressed 가드 추가.
  - **디버깅 2**: 조리대 위 아이템(구운 패티)이 피벗 기준 거리로는 1.5m 밖이라 집기 실패 → 아이템 탐색/도착 판정을 IsNear와 동일한 "콜라이더 바운드 최근접점 수평 거리"로 통일.

### 🕒 [2026-07-13 19:14] - InteractionSystem 공용 API 구축·스테이션 5종 Actor 파라미터화·AI 실행기
- **변경 목적**: AI 직원이 플레이어와 같은 상호작용 로직을 (대상 ID, Actor) 함수 호출로 수행할 수 있게 하는 아키텍처 전환 — 서버(VLM) 연동의 선행 조건
- **수정/추가된 파일**:
  - [ActionResult.cs](file:///C:/mainproject/Assets/Scripts/ActionResult.cs) (신규 — 성공/실패+사유 구조체, REASON_ 상수 22종)
  - [Actor.cs](file:///C:/mainproject/Assets/Scripts/Actor.cs) (신규 — 행위자 추상화), [PlayerActor.cs](file:///C:/mainproject/Assets/Scripts/PlayerActor.cs) / [AIActor.cs](file:///C:/mainproject/Assets/Scripts/AIActor.cs) (신규 — 어댑터)
  - [InteractableId.cs](file:///C:/mainproject/Assets/Scripts/InteractableId.cs) (신규 — 오브젝트 ID 정적 레지스트리)
  - [InteractionSystem.cs](file:///C:/mainproject/Assets/Scripts/InteractionSystem.cs) (신규 — verb API 13종 + 아이템 카테고리 ID→이름 접두사 테이블)
  - [AIExecutor.cs](file:///C:/mainproject/Assets/Scripts/AIExecutor.cs) (신규 — Do(action, objectId) 명령 실행기, move_to 직선 조향, FaceTarget 연출)
  - [AIDebugCommand.cs](file:///C:/mainproject/Assets/Scripts/AIDebugCommand.cs) (신규 — 키보드 없이 ContextMenu로 AI 명령 실행)
  - [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) / [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) / [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) / [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) / [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs) (수정 — F 핸들러 로직 본문을 Actor 파라미터 public 함수로 이관, 플레이어 직접 참조 제거)
  - [AI_Movement.cs](file:///C:/mainproject/Assets/Scripts/AI_Movement.cs) (수정 — TakeHeldItem/TryReceiveItem 손 API, DebugControlSuppressed 가드)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — InteractableId 16개 부착, Player에 PlayerActor, AI에 AIActor/AIExecutor/AIDebugCommand, InteractionSystem 오브젝트 신설, AI 디버그 키보드 비활성화)
- **세부 변경점**:
  - 오브젝트 ID 명명 규칙 확정: 스테이션 7종(cutting_board/grill/fryer/soda_dispenser/heater/assembly_table/tray_station) + 재료통 9종(bin_*) + 아이템 카테고리 23종(무접미사=원물, _sliced/_cooked/_fried/_packed=가공 상태)
  - 검증(플레이 모드, 키보드 무사용 API 호출): 생패티 pick_up→grill 투입→3초 자동 굽기→move_to로 접근→구운 패티 pick_up→조립대 assemble(1층: 패티) 전체 사이클 성공. 실패 사유 검증 — too_far(11.57m), hands_full, ingredient_not_cooked(생패티 조립 시 "그릴에 먼저 구워야 함" 힌트), not_a_tray, bin_empty, take_tray/place_tray 정상. 콘솔 에러·경고 0건
  - 알려진 제약: move_to는 직선 조향이라 설비 우회 불가(막히면 1초 후 현 위치 정지), 재료 레시피 확인 결과 양상추·피클은 썰기 없이 원물 사용, 베이컨은 BaconRaw→그릴 3초→Cooked_Bacon으로 베이컨버거에 사용


## 📌 51단계: Maps 씬 식당 홀 테이블/의자 배치 및 흰색 단일 바닥 교체

### 사용자의 지시 프롬프트 원문
> maps씬에 SI_Prop_Chair_01, SI_Prop_Table_02를 이용해서 테이블 하나 당 의자 두개씩 배치하고 식당안에 적당한 간격을 두어서 총 테이블 6개를 배치해줘 그리고 식당 바닥재를 원래 있던걸 다 지우고 흰색의 큰 바닥 하나로 수정해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- 홀(다이닝) 영역(x 0~30, z 0~13)에 3×2 그리드(x=6/15/24, z=4/9.5)로 테이블 6개 배치. 출입문(x≈15~20)→카운터 동선 폭 약 7m 확보.
- 의자는 테이블 기준 동/서 ±1.4m 지점에 마주보게 배치(기존 Seat 마커의 rot 90/270 패턴과 동일한 규약).
- 기존 실내 바닥 타일 SI_Env_Floor_01 30개를 삭제하고, 기존 타일과 동일 셰이더(Standard)를 쓰는 흰색 머티리얼을 입힌 Plane(30×25, MeshCollider 포함) 1개로 교체 → 렌더 파이프라인 호환성과 캐릭터 지면 충돌 유지. 건물 밖 인도 타일(SI_Env_Floor_03)은 식당 바닥이 아니므로 유지.
- 프리팹 연결(Prefab Link)을 유지하기 위해 PrefabUtility.InstantiatePrefab으로 인스턴스화하고 Restaurant/Tables 부모 아래에 정리.

### 🕒 [2026-07-14 10:08] - Maps 씬 테이블 6개+의자 12개 배치 및 흰색 단일 바닥 교체
- **변경 목적**: 식당 홀에 테이블당 의자 2개 구성으로 테이블 6개를 적당한 간격으로 배치하고, 기존 바닥재를 전부 제거한 뒤 흰색 대형 바닥 하나로 교체
- **수정/추가된 파일**:
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 실내 바닥 타일 30개 삭제, RestaurantFloor_White Plane 추가, Restaurant/Tables 하위에 테이블 6개·의자 12개 추가)
  - [RestaurantFloor_White.mat](file:///C:/mainproject/Assets/Materials/RestaurantFloor_White.mat) (신규 — Standard 셰이더 기반 흰색 머티리얼)
- **세부 변경점**:
  - ZomBBistro_Map/Floor 하위 SI_Env_Floor_01 타일 30개 삭제, 같은 영역을 덮는 30×25 Plane(RestaurantFloor_White) 1개 생성
  - Restaurant/Tables 그룹 신설 후 SI_Prop_Table_02 6개(x=6/15/24 × z=4/9.5)와 SI_Prop_Chair_01 12개(테이블당 동/서 마주보기, rot 90/270) 배치
  - 씬 내부 스크린샷 2장으로 배치·바닥 시각 검증(출입문 동선 확보, 카운터·주방 구역 미간섭 확인)

### 🕒 [2026-07-14 10:13] - 식당 바닥 색상 톤 다운 (순백 → 그레이지)
- **변경 목적**: 순백 바닥이 조명 반사로 눈이 부시다는 피드백에 따라 눈이 편한 색으로 조정
- **수정/추가된 파일**: [RestaurantFloor_White.mat](file:///C:/mainproject/Assets/Materials/RestaurantFloor_White.mat) (수정)
- **세부 변경점**:
  - Albedo 색상을 순백(#FFFFFF)에서 웜 그레이지(#C9C0B0, RGB 0.788/0.753/0.690)로 변경
  - Glossiness를 0으로 낮춰 바닥 스페큘러 하이라이트(광원 반사 번들거림) 제거
  - 씬 스크린샷으로 이전/이후 대비 확인

### 🕒 [2026-07-14 10:28] - Seat 마커 12개 재배치 및 CustomerSpawner 재연결
- **변경 목적**: 51단계에서 배치한 새 테이블 6개에 손님이 앉을 수 있도록 좌석 마커를 새 의자 위치로 갱신
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - Restaurant/Seats 하위 기존 Seat 5개 + Entry 5개 삭제, 새 의자 12개 위치에 Seat_01~06_West/East 12개 생성 (위치 = 의자 좌표, forward = 테이블 방향 rot 90/270)
  - 좌석마다 Entry 경유지 12개를 두 줄 사이 통로(z=6.75)에 생성하고 Seat._entryWaypoint 직렬화 필드에 연결 (측면 진입 동선 유지)
  - CustomerSpawner._seats 배열을 5개→12개로 재연결
  - 플레이 모드 검증: 손님 3명 스폰 → Seat_01_West/East, Seat_02_West에 정상 착석(WaitingForFood 상태, 착석 좌표·방향 일치), 마주보기 착석 스크린샷 확인

### 🕒 [2026-07-14 10:38] - 좌석 랜덤 배정 + 손님 테이블/의자 관통 동선 수정
- **변경 목적**: 손님이 항상 1번 테이블부터 채워지는 편향 제거, 입장 동선이 Table_02를 대각선으로 관통하는 문제 해결
- **수정/추가된 파일**:
  - [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - FindFreeSeat(): 첫 번째 빈 좌석 반환 → 2-패스 O(n) 무작위 선택(빈 좌석 수 집계 후 Random.Range 순번 픽)으로 변경, 추가 힙 할당 없음
  - 관통 원인: DoorInside(12.5, 1.2)→HallEntry(17, 6.5) 대각선 구간이 Table_02(15, 4)와 의자를 통과
  - HallEntry 경유지를 (10.5, 0, 6.75)로 이동 — 테이블 열 사이 갭(x 8~13) 중앙을 지나 좌석 Entry들과 같은 통로선(z=6.75)에 정렬, 입장/퇴장 전 구간이 장애물 없는 직선으로 구성됨
  - 플레이 모드 검증: 손님 4명이 Seat_02_West/03_West/04_East/05_West에 분산 착석(랜덤 확인), 이동 중 손님이 통로선(z≈6.75) 위로 보행, 콘솔 에러·경고 0건


## 📌 52단계: 계산대 선주문 동선 + 주문서 HUD + 머리 위 주문번호 배지

### 사용자의 지시 프롬프트 원문
> (계산대 스크린샷 첨부) 손님이 들어오면 먼저 여기로 와서 주문을 하고 주문을 하면 순서대로 번호표와 주문한 메뉴가 플레이어 시점 맨 오른쪽위에서 부터 왼쪽으로 주문서 형태로 뜨게 해줘 주문서 디자인은 너 임의대로 만들어줘. 그리고 손님이 주문한뒤 자리에 앉으면 손님 머리 위에 주문번호가 몇인지 뜨게하자

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **손님 FSM 개편**: 기존 "입장→착석→주문" 순서를 "입장→계산대 주문→착석"으로 변경. CustomerState에 MovingToRegister/OrderingAtRegister 상태를 추가하고, 착석 시 이미 주문이 있으면 곧바로 WaitingForFood(인내심 시작)로 전이. 계산대 참조가 비어 있으면 기존 착석 후 주문 동선으로 동작하는 폴백 유지.
- **OrderCounter(신규)**: 계산대 앞 대기열 컴포넌트. transform 위치=줄 맨 앞(주문 지점), right 방향(동쪽 주방 통로)으로 줄이 늘어나며, 손님은 매 프레임 자기 슬롯 위치를 조회해 앞사람이 빠지면 자동으로 당겨진다.
- **동선 관통 방지**: 계산대 왕복도 기존 규약(테이블 열 사이 x=10.5 갭)을 재사용 — 입장: 정문→통로→CounterGap(10.5, 12.2)→주방 통로(z=12.2)를 따라 줄서기. 주문 후: 갭→통로 진입점(_doorPath 마지막)을 되짚은 뒤 기존 좌석 진입 동선에 합류.
- **주문 번호/이벤트**: Order에 Number(1부터 순차 발급)와 StateChanged 이벤트, OrderManager에 OrderCreated 이벤트 추가 — HUD가 폴링 없이 이벤트 구독으로 갱신되는 옵저버 패턴.
- **OrderTicketUI(신규)**: 스크린 스페이스 오버레이 주문서 HUD. 접수 순서대로 우상단에서 왼쪽으로 종이 티켓(상태색 머리띠 No.XX+상태문구 / 본문 메뉴명 / 그림자)이 쌓이고, 조리 시작 시 머리띠가 주황→파랑으로 바뀌며, 완료/취소 시 제거 후 오른쪽으로 재정렬.
- **머리 위 번호 배지**: CustomerStatusUI에 어두운 배지+흰색 "No.XX" 텍스트 추가 — 착석 대기(WaitingForFood) 중 말풍선·인내심 게이지와 함께 표시.
- **애니메이션**: CustomerAnimator의 걷기 판정을 상태 기반에서 프레임 이동량 기반으로 변경 — 계산대 줄에서 정지 중일 때 다리 스윙 방지.

### 🕒 [2026-07-14 10:53] - 계산대 선주문 시스템·주문서 HUD·주문번호 배지 구현
- **변경 목적**: 손님이 계산대에서 먼저 주문하는 흐름 도입, 주문 현황을 플레이어 HUD 주문서로 시각화, 착석 손님의 주문 식별 표시
- **수정/추가된 파일**:
  - [OrderCounter.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderCounter.cs) (신규 — 계산대 대기열)
  - [OrderTicketUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderTicketUI.cs) (신규 — 주문서 HUD)
  - [Order.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Order.cs) (수정 — Number, StateChanged 이벤트)
  - [OrderManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderManager.cs) (수정 — 번호 발급, OrderCreated 이벤트)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — MovingToRegister/OrderingAtRegister 상태, 계산대 왕복 동선)
  - [CustomerAnimator.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerAnimator.cs) (수정 — 이동량 기반 걷기 판정)
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정 — 주문번호 배지)
  - [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정 — OrderCounter/CounterGap 참조 주입)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Restaurant/OrderCounter(5.42, 0, 12.2), DoorWaypoints/CounterGap(10.5, 0, 12.2), OrderTicketUI 루트 생성 및 스포너 연결)
- **세부 변경점**:
  - 손님 동선: 정문 → 통로 → 갭(x=10.5) → 주방 통로(z=12.2) → 계산대 줄 → 주문(2초) → 갭 되짚기 → 통로 → 좌석 (전 구간 테이블 관통 없음)
  - 플레이 모드 검증: 손님 3명이 계산대에서 순서대로 No.01~03 발급받고 착석, HUD에 "No.01 어니언버거"가 맨 오른쪽·이후 왼쪽으로 정렬, 조리 대기 머리띠 주황색 표시, 착석 손님 머리 위 No.01 배지 표시, 콘솔 에러·경고 0건

### 🕒 [2026-07-14 11:05] - 취소 주문서 연출 + 머리 위 배지 간소화(사진 제거·번호 확대·No. 제거)
- **변경 목적**: 취소된 주문을 시각적으로 인지시키는 연출 추가, 손님 머리 위 표시를 번호 중심으로 간소화
- **수정/추가된 파일**:
  - [OrderTicketUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderTicketUI.cs) (수정)
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정)
  - [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정 — 주석 정합화)
- **세부 변경점**:
  - 주문서 취소 연출: 취소 시 머리띠를 빨강("취소")으로 바꾸고 1초 유지 후 0.6초간 CanvasGroup 알파 페이드아웃 → 제거·재정렬 (코루틴, 완료 주문은 기존대로 즉시 제거)
  - 머리 위 배지: 메뉴 아이콘 말풍선 제거, 주문번호를 34pt 대형 텍스트로 확대(56×48 배지), "No." 접두어 제거(숫자만 표시), 불만 상태 표시는 말풍선 틴트 → 배지 배경 붉은 틴트로 이관, ItemIconGenerator 의존 제거
  - 주문서 HUD 번호도 "No.02" → "02"로 통일
  - 플레이 모드 검증: 착석 손님 머리 위 큰 "2" 표시, 주문 강제 취소 시 빨간 "취소" 머리띠 확인 및 페이드 후 제거·우측 재정렬, 콘솔 에러·경고 0건

### 🕒 [2026-07-14 11:13] - 주문번호 배지 위치 상향 + 버거 조립 순서 무관 판정
- **변경 목적**: 머리에 가려 잘 안 보이던 주문번호를 위로 올리고, 버거 조립 시 빵 사이 속재료는 종류·개수만 맞으면 순서와 무관하게 해당 버거로 판정되도록 개선
- **수정/추가된 파일**:
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정 — 배지 anchoredPosition y 20→72, 약 +0.5m)
  - [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (수정 — MatchesFillings 순서 비교 → 종류별 개수 집계(Dictionary) 비교로 변경, 번아래/번위 규격 검사는 유지)
- **세부 변경점**:
  - 속재료 멀티셋 판정: 중간 층 재료를 종류별 카운트로 집계 후 레시피 재료를 차감 — O(n), 중복 재료(패티 2장 등)는 기존대로 이상한버거
  - 리플렉션 단위 검증 10케이스 전부 통과: 순서 뒤집힌 햄버거/어니언버거/치즈버거/올인원버거/베이컨버거 정상 판정, 패티 중복·재료 부족·번 규격 위반은 이상한버거 유지
  - 플레이 모드 검증: 착석 손님 머리 위로 번호가 띄워져 명확히 보임, 콘솔 에러·경고 0건


## 📌 53단계: 트레이째 서빙 + 세트메뉴(버거 1종 + 감자튀김 + 콜라)

### 사용자의 지시 프롬프트 원문
> 1. 햄버거 만들어서 트레이에 올려서 손님한테 주면 트레이 자체가 테이블 위에 올라가고 다먹으면 트레이만 남게 2. 세트메뉴(햄버거 6종 중 1종 + 감자튀김 + 콜라) 수정해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **트레이째 서빙**: ServingTray.TryServeFrom을 "음식 1개 이동"에서 "트레이 통째 전달"로 전환 — 트레이가 손에서 떠나(TakeHeldItem) 손님 앞 테이블에 배치되고, 음식은 슬롯 앵커 자식이라 함께 이동한다. 서빙된 음식은 PickupableItem 컴포넌트를 제거해 장식화하고, 트레이 전체 콜라이더를 꺼 식사 중 회수를 차단. 식사 종료 시 Customer.FinishMeal이 음식 모형만 파괴하고 콜라이더를 되살려 **트레이만 테이블에 남는다**(빈손 F로 회수 → 트레이 스테이션 반납 동선).
- **주문 다품목화**: Order의 단일 Menu를 `IReadOnlyList<MenuItemData> Items`로 확장하고, 기존 단일 메뉴 전제 코드(팁 난이도 판정 등)와의 호환을 위해 `Menu => Items[0]`(대표 메뉴 = 세트의 버거) 프로퍼티 유지 — 어댑터 프로퍼티로 기존 호출부 무수정.
- **세트 선택 로직**: Customer.ChooseOrderItems가 스포너 주입 확률(_setMenuChance, 기본 0.3)로 세트 여부를 결정 — 버거는 "재료 레시피 보유 메뉴" 필터로, 감자튀김/콜라는 menuId(fries/cola)로 식별하며 구성 불가 시 단품 폴백(방어적 프로그래밍).
- **전 품목 일치 판정**: 서빙 매칭을 TryMatchOrderSlots로 확장 — 주문의 모든 품목이 트레이 위에 있어야 성립하며, usedSlots 배열로 같은 슬롯의 중복 배정을 방지(멀티셋 매칭). AI 경로(InteractionSystem.Serve)는 공용 진입점을 그대로 쓰므로 무수정으로 새 규칙을 따른다.
- **트레이 상판 정렬**: 음식이 쌓인 채 배치되므로 단일 렌더러 대신 자식 렌더러 전체를 Encapsulate한 합산 바운드로 트레이 밑면을 테이블 상판에 밀착. 상판 감지 레이캐스트 전에 트레이 콜라이더를 먼저 꺼 자기 자신에 막히지 않게 순서 보장.

### 🕒 [2026-07-14 11:38] - 트레이째 서빙·세트메뉴 주문 구현
- **변경 목적**: 서빙 방식을 트레이 통째 전달(식사 후 트레이 회수 동선)로 바꾸고, 버거+감자튀김+콜라 세트메뉴 주문 도입
- **수정/추가된 파일**:
  - [Order.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Order.cs) (수정 — Items 다품목화, Menu 호환 프로퍼티, GetSummary)
  - [OrderManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderManager.cs) (수정 — 다품목 CreateOrder 오버로드)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — ChooseOrderItems 세트 선택, ReceiveFood→ReceiveMeal, FinishMeal 트레이 잔류 처리)
  - [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정 — _setMenuChance 필드 및 주입)
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정 — 트레이째 서빙, TryMatchOrderSlots 전 품목 매칭, PlaceTrayOnTable 합산 바운드 정렬)
  - [OrderTicketUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderTicketUI.cs) (수정 — 세트 주문서 품목 줄바꿈 나열·폰트 축소)
- **세부 변경점**:
  - 서빙 성립 조건: 주문 품목 전부(세트면 버거+감튀+콜라 3개)가 트레이 위에 있어야 하며, 트레이째 테이블로 이동 후 주문 완료 처리
  - 식사 종료: 음식 모형만 파괴, 트레이는 콜라이더 복구 후 테이블 잔류(빈손 F 회수 가능) — BeginLeaving에도 방어적 FinishMeal 호출
  - 상판 감지 보강: 테이블 프리팹(SI_Prop_Table_02)에 콜라이더가 없어 레이가 바닥에 맞는 문제 발견 → 발밑 높이 수준 히트는 무시하고 폴백 높이(0.75m)를 쓰는 가드 추가
  - 검증(플레이 모드, 리플렉션): 자연 확률로 세트 주문 2건 발생(어니언버거/클래식버거+감자튀김+콜라) 확인, 2품목만 적재 시 서빙 거부(no_customer), 3품목 적재 시 트레이째 서빙 성공(트레이 y=0.77 테이블 높이 안착·손 비움·주문 Completed), 식사 종료 후 음식 모형 전량 파괴·트레이 잔류·콜라이더 복구·팁 생성·손님 퇴장, 콘솔 에러 0건
  - 알려진 기존 이슈(별도): 테이블 콜라이더 부재로 팁(SpawnTip)도 바닥 높이에 생성되고 있음 — 테이블 콜라이더 추가 또는 동일 가드 적용 필요


## 📌 54단계: 인내심 확인 + 테이블/의자 충돌 오브젝트화 + 벽면 레시피 안내판

### 사용자의 지시 프롬프트 원문
> 3. 인내심 게이지(손님들이 100초 이상 햄버거가 안 나오면 화내면서 나감) 4. 책상/의자가 지금 지나가면 뚫리는데 오브젝트화 5. 플레이어가 햄버거 레시피(조합법)을 확인할 수 있게 사진 벽쪽에 조합법을 적어줘. (추가 지시: 레시피는 캔버스 말고 그냥 그 위치에)

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **인내심(3)**: 신규 구현 없이 기존 시스템 확인 — 기본 대기 90초 + 불만 10초 = 총 100초 후 주문 취소·화내며 퇴장(Customer FSM), 머리 위 게이지/불만 배지(CustomerStatusUI)가 이미 요구사항과 일치. 플레이 검증으로 동작만 재확인.
- **테이블/의자 오브젝트화(4)**: 테이블 6개·의자 12개(콜라이더 0개)에 **MeshCollider 18개** 추가. BoxCollider 대신 MeshCollider를 쓴 이유 — 이 테이블 에셋은 상판이 y≈1.76m인 스탠딩 테이블 형태(정점 밴드 0~0.1/1.6~1.8만 존재)라 박스 근사가 아닌 실제 형상 충돌이 필요.
- **상판 감지 레이 수정(4의 파생)**: 콜라이더 추가 후 트레이/팁의 상판 감지 레이 시작점(y+1.5)이 상판(1.76)보다 낮아 레이가 상판을 놓치고 바닥에 맞는 결함 발견 → 시작점을 y+3, 사거리를 4m로 상향하고 팁(SpawnTip)에도 바닥 높이 히트 무시 가드를 동일 적용. 53단계에서 이월된 "팁 바닥 생성" 기존 버그가 함께 해결됨.
- **레시피 안내판(5)**: 사용자 지시(캔버스 금지)에 따라 재료통 라벨과 동일한 **3D TextMesh + OS 폰트(맑은 고딕)** 방식의 RecipeBoard 신설. 내용을 메뉴 ScriptableObject에서 생성(재료 enum→한글 매핑, 아래→위 순서 나열)하므로 레시피 변경 시 자동 동기화. 초기 2열 격자에서 긴 재료 줄이 칸을 넘는 문제를 스크린샷으로 확인 → 메뉴당 한 줄(이름 강조는 리치 텍스트 색상) 레이아웃으로 교체. 주방 뒷벽(12.5, 2.6, 24.96)에 배치.

### 🕒 [2026-07-14 12:38] - 테이블/의자 MeshCollider·상판 감지 보정·벽면 레시피 안내판
- **변경 목적**: 플레이어가 테이블/의자를 통과하는 문제 해소, 주방 벽에서 버거 조합법 확인 가능하게
- **수정/추가된 파일**:
  - [RecipeBoard.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBoard.cs) (신규 — TextMesh 레시피 안내판, 메뉴 SO 기반 자동 생성)
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정 — 상판 감지 레이 시작점 y+3/사거리 4m 상향)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — SpawnTip 레이 동일 상향 + 바닥 히트 무시 가드)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 테이블/의자 MeshCollider 18개, RecipeBoard 오브젝트(버거 6종 연결) 추가)
- **세부 변경점**:
  - 검증(플레이 모드): 안내판 6줄 한글 렌더링 스크린샷 확인, 플레이어 CharacterController가 테이블 앞(z=2.76)에서 차단, 트레이째 서빙이 실제 상판(y=1.76)에 안착, 식사 후 팁이 상판 위 트레이에 생성(y=1.88), 인내심 소진→불만→주문 취소→화내며 퇴장 체인 및 자연 발생 "화내며 퇴장" 로그 다수 확인, 콘솔 에러 0건
  - 참고: 식사 완료 시점에 트레이가 테이블에 남아 있으면 팁이 트레이 위에 생성됨(자연스러운 연출로 유지) — 트레이 회수 후 팁이 0.12m 떠 보이는 경미한 현상 있음


## 📌 55단계: 레시피 안내판 칸 정렬 + 트레이 가로 배치 + 오답 서빙 화남 반응

### 사용자의 지시 프롬프트 원문
> 칸이 안 맞잖아;; 좀 더 위로하고, 칸 맞춰서 해주고 빵 제외하고 놓는건 순서 상관없이 올릴 수 있게 해줘. 그리고 트레이를 책상 위에 놓을 때 지금처럼 말고 가로로 올라가게 해주고, 주문이 틀린걸 드릴 시 손님이 화내게 해줘. (추가: 조합 순서가 원래 무관하므로 표기는 현재 형식 유지)

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **조립 순서(확인)**: BurgerAssembler는 52단계부터 이미 속재료 순서 무관(멀티셋 판정, 번 아래/위 규격만 필수)으로 동작 — 코드 변경 없음. 사용자와 협의해 안내판 표기는 기존 형식 유지.
- **안내판 칸 정렬**: 한 줄 중앙정렬(이름+재료 합침) 구조가 줄마다 시작점이 달라 보이는 원인 → 이름 열(오른쪽 정렬, 기준선 x)과 재료 열(왼쪽 정렬, 기준선 +0.15) 두 TextMesh로 분리해 세로 기준선을 통일. 위치 y 2.6→3.1(조리대 가림 해소), 배경판 폭 4.2→4.4.
- **트레이 가로 배치**: 서빙 시 트레이 회전이 월드 고정(identity)이라 좌석 방향에 따라 슬롯 나열이 손님 시선과 평행(세로)이 됨 → 트레이 yaw를 손님 yaw와 일치시켜 슬롯 나열(로컬 x)이 항상 손님 좌우(가로)가 되게 함. 프리팹 슬롯 축(로컬 x: -0.375/0/+0.375) 확인 후 적용.
- **오답 서빙 반응**: TryServeFrom이 주문 일치 손님만 찾고 불일치 시 무반응이던 것을 확장 — 반경 내 대기 손님 추적을 추가해, 음식을 실은 트레이로 주문 불일치 손님에게 서빙 시도 시 Customer.OnWrongOrderServed 호출(인내심 30초 차감 + 2초 화남 배지, 인스펙터 조정 가능). 음식·트레이는 손에 유지되고 실패 사유 wrong_item 반환(AI 학습 라벨 호환). IsGrumbling에 화남 플래시 조건을 합성해 기존 상태 UI를 재사용(DRY).
- **사고 수습(플레이 중 컴파일)**: 사용자가 플레이 테스트 중일 때 스크립트 컴파일을 요청해 도메인 리로드가 세션을 파손(손 슬롯 인덱스는 남고 인벤토리 배열은 초기화 → Player_ItemPickup에서 매 프레임 NRE 스팸, OrderManager 싱글턴 유실) — 원인 진단 후 Customer의 주문 유실 방어와 동일 규약의 자기 복구 가드를 Player_ItemPickup.Update에 추가(유실 시 경고 로그 + 손 상태 초기화). 교훈: 컴파일 전 플레이 모드 여부 확인 필수.

### 🕒 [2026-07-14 13:07] - 안내판 2열 정렬·트레이 가로 서빙·오답 서빙 인내심 차감
- **변경 목적**: 레시피 안내판 가독성(칸 정렬/위치), 트레이 배치 방향 자연화, 잘못된 서빙에 대한 게임플레이 피드백 추가
- **수정/추가된 파일**:
  - [RecipeBoard.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBoard.cs) (수정 — 이름/재료 2열 앵커 정렬)
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정 — 트레이 yaw 손님 방향 정렬, 오답 서빙 분기+HasAnyLoadedItem)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — OnWrongOrderServed, 화남 플래시 타이머, IsGrumbling 합성)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 손 슬롯 유실 자기 복구 가드)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — RecipeBoard 위치 y3.1, 배경판 4.4x2.6)
- **세부 변경점**:
  - 검증(플레이 모드): 안내판 2열 기준선 정렬 스크린샷 확인, 오답 서빙 시 wrong_item 실패+인내심 72.2→42.2초(-30)+IsGrumbling=True+트레이 손에 유지, 정답 서빙 시 트레이 yaw=손님 yaw(90)·슬롯 나열과 시선 내적 0.000(완전 수직=가로)·상판 y1.76 안착, 콘솔 에러 0건


## 📌 56단계: 안내판 확장·AI 춤 제거·인벤토리 이름 라벨·윗빵 규칙·쓰레기통 폐기

### 사용자의 지시 프롬프트 원문
> 안 맞잖아!!!!! 벽 한 칸 넘어가도 되니까 다시 써주고, AI 캐릭터 춤추기 기능 없애고, 두번째 사진 처럼 인벤토리 부분에 내가 들고 있는게 무엇인지 알 수 있게 적어줘. 윗빵은 제일 위에만 가게 해줘. 지금 안 올라가네 빵이... (추가: 거부 메세지 같은건 하지 말고 속재료 1개 이상이 쌓여야만 윗빵 허용으로 해줘. 그리고 음식을 들고 쓰레기통에다가 Q를 누르면 버려지게도 해줘.)

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **안내판 폭**: 재료 줄이 배경판(4.4m)을 넘치던 문제 → 배경판을 6m로 확장(벽 한 칸 5m 초과 허용 지시 반영). 씬 직렬화 값만 수정.
- **AI 춤 제거**: AI_Movement에서 댄스 구현 전체(StartDance/StopDance/HandleDance·Base·Spin/ResetDancePose, 댄스 설정 필드 13종, 디버그 G키, IsDancing)를 삭제 — 외부 호출부 없음을 grep으로 확인. 삭제로 고아가 된 _hipsBone/_hipsBindLocalRotation도 함께 제거. 플레이어 춤(Player_Movement)은 유지.
- **인벤토리 이름 라벨**: Inventory_UI(UI Toolkit)의 각 슬롯 하단에 Label을 코드로 추가하고, 내부 오브젝트명 접두사→한글 표시명 테이블(StartsWith, 구체적 접두사 우선)로 변환. 버거는 "Burger_" 접두사 뒤가 이미 한글이라 잘라서 그대로 사용. UI Toolkit 기본 폰트에 한글 글리프가 없어 렌더링되지 않는 문제를 발견 → OS 폰트(맑은 고딕)를 FontDefinition으로 지정(재료통 TextMesh 라벨과 동일 규약).
- **윗빵이 안 올라가던 원인(Root Cause)**: 조립대 조준 콜라이더가 높이 6cm뿐이라 재료가 몇 층 쌓이면 시선(에임 레이)이 콜라이더 위를 지나 F가 무시됨 — 윗빵은 항상 마지막(스택이 가장 높을 때)이라 유독 빵에서 재현. 기본 박스를 키우면 스택 앵커(콜라이더 윗면 기준)와 완성 버거 줍기 조준이 깨지므로, **조립 진행 중에만 켜지는 위쪽 조준 확장 BoxCollider(높이 1m)** 를 Start에서 코드로 추가하고 IsAimedAt이 두 콜라이더를 모두 인정. 완성 버거가 남아 있는 동안은 꺼서 버거 줍기와 충돌하지 않게 상태 전이 지점(적재/완성/수거)에서 갱신.
- **윗빵 순서 규칙**: 번(위)은 번(아래)+속재료 1개 이상이 쌓인 뒤에만 허용 — 조건 미달이면 조용히 거부(플레이어 표시 없음, AI 경로에는 wrong_item 사유 반환).
- **쓰레기통 Q 폐기**: SI_Prop_TrashBins_01 프리팹을 Assets_Used로 복제(팀 관행), 0.45 스케일로 조립대 왼쪽(9.2, 0, 15.3)에 배치 + BoxCollider + 신규 TrashBin 마커. Player_ItemPickup.DropHeldItem 진입부에서 쓰레기통 조준 시 내려놓기 대신 파괴 — **서빙 트레이는 개수가 정해진 비품이라 폐기 대상에서 제외**(일반 내려놓기로 처리).

### 🕒 [2026-07-14 13:41] - 안내판 6m·AI 춤 삭제·인벤토리 한글 라벨·조준 확장·쓰레기통
- **변경 목적**: 안내판 넘침 해소, AI 불필요 기능 제거, 손에 든 아이템 식별성 확보, 높은 스택에서의 조립 조작 불가 해소, 실패작 폐기 수단 제공
- **수정/추가된 파일**:
  - [AI_Movement.cs](file:///C:/mainproject/Assets/Scripts/AI_Movement.cs) (수정 — 댄스 기능 전체 삭제)
  - [Inventory_UI.cs](file:///C:/mainproject/Assets/Scripts/UI/Inventory_UI.cs) (수정 — 슬롯 이름 라벨 + 한글 표시명 테이블 + OS 폰트)
  - [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (수정 — 조준 확장 콜라이더, 윗빵 순서 가드)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 쓰레기통 조준 Q 폐기 분기)
  - [TrashBin.cs](file:///C:/mainproject/Assets/Scripts/TrashBin.cs) (신규 — 쓰레기통 마커)
  - [SI_Prop_TrashBins_01.prefab](file:///C:/mainproject/Assets/Assets_Used/SI_Prop_TrashBins_01.prefab) (신규 — 팩 원본 복제)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — RecipeBoard 6m, TrashBin_Kitchen 배치)
- **세부 변경점**:
  - 검증(플레이 모드): 빈 스택/아랫빵만 상태의 윗빵 거부·아랫빵→패티→윗빵 완성·확장 콜라이더 on/off 전이 확인, 쓰레기통 조준 Q로 아이템 파괴 확인·트레이는 파괴되지 않고 일반 내려놓기(8개 유지) 확인, 인벤토리 슬롯 하단 "썰린 치즈"/"치즈버거" 한글 라벨 렌더링 확대 스크린샷 확인, 6m 안내판에 전체 줄 수납 확인, 콘솔 에러 0건


## 📌 57단계: 서빙 깔개(핸드오프 존) 도입 + 트레이 스테이션 재정렬 + 쓰레기통 교체

### 사용자의 지시 프롬프트 원문
> 트레이 규칙 좀 수정하자. 두번째 사진 참고해줘. 기존 트레이 올리던 에셋은 삭제했고, 새로 하얀 테이블만 설치했어. 너가 원래 버거 만드는 곳처럼 깔개 같은걸 테이블 오른쪽 끝에 에셋으로 만들어주고, 그 깔개 위에 올라간 트레이만 AI 직원이 서빙할 수 있게 해줘. 그리고 원래 트레이 3개까지 둘 수 있잖아. 내가 에셋 삭제하고 다시 깔면서 그 트레이 설치 위치가 좀 꼬였을 것 같거든? 너가 다시 수정해줘. 글고 쓰레기 통은 첫번째 사진과 같은 이 쓰레기통으로 쓰자. 위치는 내가 옮겼어. (추가: 깔개 빨간색으로)

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **씬 파악**: 새 흰 테이블 = SI_Prop_Counter_02 카운터군(상판 y1.48, MeshCollider라 하부 알코브 개방). 기존 트레이 지점들은 높이는 정상, 카운터 중심선(z14.58)과 0.28m 어긋남 → 스테이션 전체 z 재정렬만 수행.
- **ServingMat(신규)**: 조립대 깔개와 같은 납작한 판(1.1×0.04×0.8) + 빨간 매트 머티리얼 프리팹. 배치 위치는 사진 기준 테이블 오른쪽 끝(월드 9.6, 1.50, 14.58 — 쓰레기통 알코브 위 상판). 트레이를 든 채 조준-F로 1개 적재(occupied 가드), 빈손 F로 회수(기존 줍기 규약).
- **AI 서빙 게이트**: ServingTray에 `TakenFromServingMat` 런타임 플래그 추가 — 깔개가 "집어가는 순간" true로 표시하고, 트레이 스테이션의 자리 배치/스택 반납 시 false로 해제(상태 전이 지점 명시적 관리). InteractionSystem.Serve(AI 경로)는 이 플래그가 없는 트레이를 wrong_item으로 거부 — **플레이어의 직접 F 서빙은 게이트를 타지 않아 제한 없음**(요구사항: AI 직원만 제한).
- **쓰레기통 교체**: 사용자가 배치한 SI_Prop_RubbishBin_02(카운터 알코브 내)에 TrashBin 마커만 부착 — 카운터가 MeshCollider라 주방 쪽에서 알코브 안 통 조준이 성립함을 레이 테스트로 확인. 기존 SI_Prop_TrashBins_01 씬 인스턴스는 사용자가 삭제(프리팹 에셋은 미사용 상태로 보존).

### 🕒 [2026-07-14 14:06] - 서빙 깔개·AI 서빙 게이트·스테이션 z 정렬·쓰레기통 마커 이전
- **변경 목적**: 플레이어가 준비한 트레이를 깔개에 올려두면 AI 직원이 그것만 서빙하는 핸드오프 규칙 도입, 카운터 교체로 어긋난 트레이 지점 정렬, 교체된 쓰레기통에 폐기 기능 연결
- **수정/추가된 파일**:
  - [ServingMat.cs](file:///C:/mainproject/Assets/Scripts/ServingMat.cs) (신규 — 깔개 적재/회수/플래그 관리)
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정 — TakenFromServingMat 플래그)
  - [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs) (수정 — 자리 배치/반납 시 플래그 해제)
  - [InteractionSystem.cs](file:///C:/mainproject/Assets/Scripts/InteractionSystem.cs) (수정 — Serve에 깔개 경유 게이트)
  - [ServingMat.prefab](file:///C:/mainproject/Assets/Assets_Used/ServingMat.prefab) / [ServingMat_Red.mat](file:///C:/mainproject/Assets/Materials/ServingMat_Red.mat) (신규)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 깔개 배치, TrayStation z14.58 정렬, RubbishBin에 TrashBin 부착)
- **세부 변경점**:
  - 검증(플레이 모드): 깔개 적재 성공(플래그 false·y1.52 안착)·중복 적재 occupied 거부, 깔개 미경유 트레이 AI 서빙 wrong_item 거부, 깔개에서 집은 트레이는 게이트 통과(no_customer 단계 진입), 스테이션 자리 재배치 시 플래그 해제, 알코브 쓰레기통 조준 Q 폐기 성공, 카운터 전경 스크린샷(스택/자리/빨간 깔개 정렬) 확인, 콘솔 에러 0건

### 🕒 [2026-07-14 14:18] - 깔개/트레이 배치 동쪽 끝 재배치 + 안내판 자동 폭 맞춤
- **변경 목적**: 깔개가 반대편(서쪽) 끝에 놓여 "한쪽에 쏠려" 보이던 배치 정정 — 홀(서빙) 시점 기준 오른쪽 끝으로 이동, 안내판 재료 줄이 판을 넘던 문제 근본 해결
- **수정/추가된 파일**:
  - [RecipeBoard.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBoard.cs) (수정 — FitTextWidth: 렌더링 실측 폭 기준 characterSize 자동 축소, 어떤 레시피 길이에도 판 안에 수납)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 깔개 (18.35, 1.50, 14.58) 카운터 동쪽 끝, TraySpot_1~3 x15.35/16.35/17.35(깔개 바로 왼쪽 밀착), 스택·스테이션 x13.6, PlacementArea 재정렬(size x3.0))
- **세부 변경점**:
  - 홀 시점 배치 순서: [스택 x13.6] → [트레이 자리 3곳 x15.35~17.35] → [빨간 깔개 x18.35(끝)] — 깊이는 카운터 중심선(z14.58) 정렬
  - 검증(플레이 모드): 자리 배치가 새 좌표(15.35)에 안착, 깔개 배치가 (18.35, 1.52)에 안착, 안내판 6줄 전부 판 내 수납 스크린샷 확인(올인원버거 줄 자동 축소), 콘솔 에러 0건
  - 참고: 사용자가 플레이 테스트 중 컴파일이 필요해져 플레이 모드를 먼저 종료 후 진행 (55단계 사고 재발 방지 절차)
  - 후속: 깔개/트레이 최종 위치는 사용자가 에디터에서 직접 조정 (깔개 x≈8.5로 이동 확인)


## 📌 58단계: 하루 시간 시스템 — 영업 시간·낮밤 연출·재료 신청 키오스크·택배 배달

### 사용자의 지시 프롬프트 원문
> 시간 기능도 추가하자. 장사는 10:00~18:00 까지. 08:00~10:00는 재고 정리하고 재료 썰어두는 시간(현실 5분), 10:00~18:00는 현실 10분. 18:00부터 다음날 재료를 신청하고, 집 가서 자고, 아침 08시에 다시 출근. 왼쪽 위에 타임 띄워주고, 시간에 맞춰서 해랑 달 띄우고, 어두워지면 매장 조명 켜줘. 거리 가로등도. (추가: 집 가서 자면 2초 페이드로 다음날 아침, 17:30까지 받은 주문만, 재료 신청 키오스크를 카운터 옆에 설치해 F로 신청 UI, 다음날 아침 가게 앞 택배 배달)

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **TimeManager(신규 싱글턴)**: 하루 3단계 FSM — 준비(08→10시, 현실 5분) / 영업(10→18시, 현실 10분, 17:30 주문 마감) / 마감(18시, 시계 정지). 단계별 배속을 (게임 시간 폭 ÷ 현실 소요 초)로 계산. LastOrderReached/BusinessClosed/DayStarted 이벤트를 발행하는 옵저버 패턴 — 스포너/키오스크/조명이 폴링 없이 구독.
- **취침 전이**: 기존 Home_Entrance의 페이드아웃→암전 2초→페이드인 연출을 재사용 — 암전 중 SleepToNextDay 호출 한 줄만 삽입. 마감 단계가 아니면 무시되므로 낮의 집 출입은 기존과 동일(하루 스킵 악용 차단).
- **DayNightVisuals(신규)**: 디렉셔널 라이트를 시간 기반 태양 고도(사인 곡선, 일몰 부근 노을색)로 구동 — 프로시저럴 스카이박스의 태양 디스크가 자동 연동돼 "해"는 별도 오브젝트 불필요. 마감(밤)은 블렌드 값(2.5초 보간)으로 달빛(반대편 50°, 어두운 청색)·달 구체(Unlit 발광, 태양 반대편 90m)·ambientIntensity 0.3으로 전환. 매장 천장 포인트 라이트 8개 + "street lamp" 프랍 자동 탐색(래퍼/자식 중복은 루트 기준 dedup) 가로등 16개 — 밤 블렌드 0.5 초과 시 일괄 점등, 그림자 없음으로 부하 억제.
- **17:30 주문 마감**: 스포너가 신규 스폰 중지 + 미주문 손님(밖 대기 포함) ForceLeave, 계산대에서 고민 중이던 손님도 주문 직전에 시간 검사로 돌아감. 접수된 주문은 18시까지 서빙 가능. 18:00에는 전원 ForceLeave. Customer.BeginLeaving에 좌석 미배정(null) 방어를 추가해 어느 상태의 손님이든 안전하게 퇴장.
- **재료 신청 키오스크**: SI_Prop_ElectronicRegister_02를 계산대 레지스터 옆(6.6, 1.48, 14.58)에 설치, 조준-F로 SupplyOrderUI(uGUI, EventSystem 자동 생성, 커서 해제 + 이동/시점 잠금) — 씬의 IngredientBin을 자동 나열(DisplayName/재고/최대치)하므로 재료 추가 시 UI 코드 무수정. 확정 내역은 SupplyKiosk가 보관했다가 DayStarted에 가게 앞(14.3, 0, -1.0) 택배 상자(SI_Prop_CarboardBox_01 + DeliveryBox)로 생성 — 조준-F 개봉 시 IngredientBin.AddStock(신규 공개 API, 최대치 클램프)으로 자동 입고.
- **TimeHudUI(신규)**: 왼쪽 위 "N일차 HH:MM"과 단계 문구(준비중/영업중/주문마감/마감)를 색상 구분해 표시.

### 🕒 [2026-07-14 14:52] - 하루 사이클(시간·낮밤·마감·신청·배달) 구현
- **변경 목적**: 영업 루프(준비→영업→마감→신청→취침→배달)를 도입해 게임에 하루 단위 진행 구조 부여
- **수정/추가된 파일**:
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (신규 — 하루 시계/단계 FSM/이벤트)
  - [DayNightVisuals.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/DayNightVisuals.cs) (신규 — 태양/달/매장조명/가로등)
  - [TimeHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeHudUI.cs) (신규 — 좌상단 시계 HUD)
  - [SupplyKiosk.cs](file:///C:/mainproject/Assets/Scripts/SupplyKiosk.cs) / [SupplyOrderUI.cs](file:///C:/mainproject/Assets/Scripts/SupplyOrderUI.cs) / [DeliveryBox.cs](file:///C:/mainproject/Assets/Scripts/DeliveryBox.cs) (신규 — 신청·배달 파이프라인)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — ForceLeave, 주문 마감 검사, 좌석 null 방어)
  - [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정 — 영업 시간 게이트, 마감 이벤트 구독)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 암전 중 취침 처리)
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — AddStock/MaxCount/DisplayName 공개 API)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — TimeSystem·SupplyKiosk·DeliveryPoint 설치)
- **세부 변경점**:
  - 검증(플레이 모드): 준비 배속(08:00→10:00 전이)·영업 전이 정상, 17:30에 미주문 손님만 퇴장·주문 손님 유지·ordersOpen=False, 18:00 마감 시 전원 퇴장·야간 조명 24개 점등·달빛 전환(ambient 0.3)·밤 거리 스크린샷 확인, HUD "1일차 18:00 마감" 표시, 키오스크 UI(재료 9종 자동 나열) 스크린샷 확인 → 양상추3/피클2 신청 확정 → 취침 → 2일차 08:00 전환·택배 상자 생성 → 개봉 시 재고 정확 입고(3/2) → 아침 조명 복귀, 콘솔 에러 0건

### 🕒 [2026-07-14 15:09] - 마감 규칙·조명 개선 (해질녘 점등, 기상 즉시 아침, 주문 완처리 후 퇴근)
- **변경 목적**: ① 해질녘부터 매장/가로등 점등 ② 기상 후 집에서 나오면 즉시 아침 하늘 ③ 매장 중앙 조명 + 밝기 강화로 야간 실내 어두운 구역 제거 ④ 18시 마감 시 손님을 쫓아내지 않고, 접수된 주문을 전부 처리해야 퇴근(취침) 가능
- **수정/추가된 파일**:
  - [OrderManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderManager.cs) (수정 — ActiveOrderCount: 주문 상태 이벤트 구독으로 진행 중 주문 수 추적)
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정 — CanSleep = 마감 && 진행 주문 0, SleepToNextDay 가드)
  - [DayNightVisuals.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/DayNightVisuals.cs) (수정 — 태양 고도 15° 미만(해질녘) 조기 점등, DayStarted 구독 시 밤 블렌드 즉시 해제(암전 중 스냅), 해질녘 주변광 소폭 감쇠)
  - [TimeHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeHudUI.cs) (수정 — 마감 시 "남은 주문 N건 처리" 안내)
  - [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정 — 18:00에도 미주문 손님만 정리(주문 손님 유지), DayStarted에 잔여 손님 즉시 제거)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 매장 중앙(15, 4.5, 9) 조명 추가, intensity 1.9/range 15/야간 주변광 0.45 상향)
- **세부 변경점**:
  - 검증(플레이 모드): 17:22(영업 중, 해질녘)에 조명 24개 선점등, 18:00 마감 후 주문 손님 3명 잔류(미주문만 퇴장)·CanSleep=False·취침 거부, 전 주문 처리 후 CanSleep=True·취침 성공 → 2일차 전환·잔여 손님 0·기상 즉시 아침(태양 32° 강도 1.0, 야간등 소등, 달 소멸), 야간 실내 밝기 스크린샷 확인, 콘솔 에러 0건
  - 후속 수정(15:14): 마감 HUD 문구 간소화 — "집에서 주무세요" 제거, 서빙 안 된 주문이 있을 때만 "마감 — 남은 주문 N건", 아니면 "마감"만 표시 (서빙된 손님은 알아서 먹고 나가므로 별도 안내 불필요)


## 📌 59단계: 같은 재료 겹쳐 쌓기(F) 제거

### 사용자의 지시 프롬프트 원문
> 재료 보관함 이외의 곳에서 같은 재료가 겹치지 않게 해줘. 지금 다 구운 베이컨 위에 F 누르면 베이컨이 놔져..

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **원인**: Player_ItemPickup의 "같은 종류 위에 쌓기" 기능 — 가공 산출물(IsStackable)을 든 채 같은 이름의 아이템을 조준-F 하면 그 위에 겹쳐 쌓였다.
- **해결**: F 우선순위에서 쌓기 단계를 제거(TryStackHeldItem/IsStackTarget 삭제, 후보 갱신의 쌓기 예외 삭제) — 이제 같은 재료를 든 채 다른 재료를 조준-F 하면 겹치지 않고 인벤토리로 줍는다. 재료 보관함(IngredientBin) 수납은 별도 로직이라 영향 없음.
- **잔여물 참고**: PickupableItem.IsStackable 플래그와 각 가공대의 설정 코드는 남아 있으나(트레이/조립대가 false 설정에 사용) 쌓기 동작 자체는 더 이상 없음.

### 🕒 [2026-07-14 15:25] - 같은 종류 쌓기 F 동작 제거
- **변경 목적**: 구운 베이컨 등 같은 재료가 보관함 밖에서 겹쳐 쌓이는 문제 제거
- **수정/추가된 파일**: [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 쌓기 분기/메서드 삭제)
- **세부 변경점**:
  - F 우선순위: ①쌓기→②되돌려놓기→③줍기 → ①되돌려놓기→②줍기
  - 참고: 검증 중 Unity 에디터 연결이 끊겨(에디터 종료 추정) 인게임 검증 보류 — 이후 에디터 재연결 시 컴파일 에러 0건 확인 완료


## 📌 60단계: 오염 생성 F10 토글

### 사용자의 지시 프롬프트 원문
> 지금 바닥에 오염물(물, 소스) 떨어지는거 F10 키로 껐다켰다 할 수 있게 하자.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- ContaminationSpawner에 토글 키(직렬화, 기본 F10)와 생성 활성 플래그를 추가 — 끄면 생성 타이머만 정지하고, 이미 생성된 오염은 그대로 남아 청소 대상을 유지한다. 다시 켜면 남은 타이머부터 재개.

### 🕒 [2026-07-14 15:46] - 오염 생성 F10 토글 추가
- **변경 목적**: 테스트/플레이 중 오염(물·소스) 생성을 즉시 켜고 끌 수 있는 수단 제공
- **수정/추가된 파일**: [ContaminationSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/ContaminationSpawner.cs) (수정 — _toggleKey/_spawningEnabled, Update 게이트)
- **세부 변경점**:
  - F10 토글 시 콘솔에 켜짐/꺼짐 로그 출력, 컴파일 에러 0건


## 📌 61단계: 트레이 배치 자리 선택 로직 수정

### 사용자의 지시 프롬프트 원문
> 트레이 3에 커서를 두고 F 눌렀는데 2번 트레이에 놔짐. 그냥 트레이쪽 로직이 이상한듯? 다시 보고 설정. 트레이 위치 자체는 현재 위치로 fix. 이거 수정해줘 지금 트레이쪽 로직이 이상해.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **원인**: TrayStation.PlaceTrayFrom이 조준 지점과 무관하게 Array.IndexOf(_placedTrays, null)로 항상 왼쪽 첫 빈 자리를 선택 — 3번 자리를 조준해도 2번이 비어 있으면 2번에 배치됐다.
- **해결**: PlaceTrayFrom에 선택적 조준 지점 파라미터(Vector3? aimPoint = null)를 추가. F키 경로는 조준 레이 히트 지점에서 수평 거리가 가장 가까운 빈 자리를 선택(FindNearestEmptySpot, O(N) 선형 탐색), AI 경로(InteractionSystem)는 인자 없이 호출해 기존 왼쪽-우선 동작 유지. 배치 자리 Transform 위치는 변경 없음(현 위치 고정).

### 🕒 [2026-07-14 16:05] - 트레이 배치: 조준 자리 우선 선택
- **변경 목적**: 조준한 배치 자리와 실제 트레이가 놓이는 자리가 어긋나는 버그 수정
- **수정/추가된 파일**: [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs) (수정 — PlaceTrayFrom 시그니처 확장, FindNearestEmptySpot 추가)
- **세부 변경점**:
  - F키 배치 시 FindAimedCollider의 히트 지점을 PlaceTrayFrom에 전달
  - 조준 지점 기준 최근접 빈 자리 선택 헬퍼 FindNearestEmptySpot 신설 (y축 무시 수평 거리)
  - AI 서빙 경로는 시그니처 기본값으로 무변경, 컴파일 에러 0건 확인


## 📌 62단계: 마감 전 귀가 차단

### 사용자의 지시 프롬프트 원문
> 마감 이전엔 집에 못 들어가게해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **결정**: 차단 기준으로 Phase != Closed 대신 TimeManager.CanSleep(마감 도달 + 미처리 주문 0건)을 채택 — "받은 주문은 다 처리해야 퇴근" 기존 규칙과 일관되게, 마감 전 차단과 잔여 주문 차단을 하나의 게이트로 통합.
- **구현**: Home_Entrance.Update의 거리 판정 통과 후 CanSleep이 아니면 조기 반환하여 출입 연출 자체를 시작하지 않는다. 이에 따라 EnterHomeRoutine 도달 = 항상 취침이 되어 낮 시간 "들어갔다 나오기" 연출은 제거됨.

### 🕒 [2026-07-14 16:20] - 마감 전 집 입장 차단
- **변경 목적**: 마감(18:00) 이전 또는 미처리 주문이 남은 상태에서 집에 들어가 하루를 건너뛰는 것 방지
- **수정/추가된 파일**: [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — CanSleep 게이트 추가, 연출 루틴 주석 갱신)
- **세부 변경점**:
  - 현관 F 상호작용 시 TimeManager.CanSleep이 아니면 콘솔 안내 로그 후 조기 반환
  - 컴파일 에러 0건 확인


## 📌 63단계: OPEN/CLOSED 안내 표시 + 시간 테스트 키(F8/F9)

### 사용자의 지시 프롬프트 원문
> 지금 너무 오래 걸릴 것 같으니까 그냥 OPEN/CLOSED 표시, F8 누르면 10시로 바로 오픈하게 해주고, F9 꾹 누르면 시간이 3배 흐르게만 먼저 해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **TimeManager**: 영업 시작 전이(Preparation→Open)에 BusinessOpened 이벤트를 신설해 기존 BusinessClosed와 대칭 구조로 정리. 테스트 키 2종 추가 — F8(준비 단계에서 CurrentHour를 10.0으로 점프, 기존 전이 판정이 그대로 오픈 처리·이벤트 발행), F9(꾹 누르는 동안 hoursPerSecond ×3, 직렬화 필드로 배율 조정 가능).
- **OpenCloseAnnounceUI 신설**: TimeHudUI와 동일한 코드 조립 오버레이 캔버스 관행을 따르는 신규 컴포넌트. BusinessOpened/BusinessClosed를 구독해 화면 중앙에 OPEN!(초록)/CLOSED!(빨강)를 1.5초 유지 후 0.8초 페이드아웃. CanvasGroup으로 알파 제어, blocksRaycasts=false로 클릭 통과. TimeSystem 오브젝트에 부착.
- **검증**: 플레이 모드에서 리플렉션으로 시각을 9.99/17.99로 옮겨 전이 이벤트→표시 경로 확인, OPEN! 표시 스크린샷 확보. F8/F9는 물리 키 입력이라 인게임 수동 확인 필요.

### 🕒 [2026-07-14 17:05] - OPEN/CLOSED 안내 + F8/F9 테스트 키
- **변경 목적**: 영업 시작/종료 시각의 시각적 안내, 테스트 시 준비 시간 건너뛰기·배속 수단 제공
- **수정/추가된 파일**:
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정 — BusinessOpened 이벤트, F8/F9 테스트 키)
  - [OpenCloseAnnounceUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OpenCloseAnnounceUI.cs) (신규 — 중앙 안내 문구 UI)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — TimeSystem에 OpenCloseAnnounceUI 부착)
- **세부 변경점**:
  - 10:00 전이 시 BusinessOpened 발행 → OPEN! 표시, 18:00 BusinessClosed → CLOSED! 표시
  - F8: 준비 단계 한정 10:00 점프 (영업 중 오발동 방지), F9: 홀드 중 3배속 (_debugFastMultiplier)
  - 플레이 모드 검증 완료, 컴파일 에러 0건


## 📌 64단계: 트레이 배치 사각지대·내려놓기 파묻힘 버그 수정

### 사용자의 지시 프롬프트 원문
> 지금 이 위치에서 트레이 또 안 놔져 번도 이상하게 놔지고. 글고 새로운 테이블도 물체가 뚫는다. 수정해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **트레이 안 놔짐(원인)**: 배치 구역 콜라이더(PlacementArea)가 카운터 상판과 겹치는 두께 2cm 박스라, 조준 레이가 상판이나 이미 놓인 트레이를 먼저 맞히면 `aimed == _placementCollider` 판정이 실패해 조용히 무시됐다. → TrayStation에 IsPlacementZoneAim 신설: 맞힌 콜라이더와 무관하게 조준 지점이 구역 수평 범위(±0.4m 높이 허용) 안이면 배치로 인정.
- **번 이상하게 놓임(원인)**: Q 내려놓기가 서빙 트레이 테두리를 표면으로 잡아 그 위에 걸쳐 떠 보였다. → Player_ItemPickup에 TryFindDropSurface 신설: 서빙 트레이·플레이어 자신은 투과(트레이 적재는 완성 음식 F 규약 전용), 트레이가 아닌 벽/측면이 먼저 막으면 실패 처리해 벽 통과 배치를 차단.
- **새 테이블 파묻힘(원인)**: 조준 표면 판정 실패 시 폴백이 "전방 0.6m를 발 높이"로 계산해, 키 큰 테이블(상판 1.76m) 옆에서는 아이템이 테이블 내부에 놓였다. → 폴백 지점 상공 2.5m에서 아래로 레이를 쏴 실제 표면 높이(테이블 상판 등)에 정렬.
- **검증(플레이 모드)**: ①테이블 옆 드롭 → y=1.76 상판 안착 ②배치 인정 4케이스(트레이 테두리/상판 true, 스택 구역/상공 false) ③조준 지점 기준 자리3 배치 ④트레이 조준 드롭 → 트레이 앞 카운터에 안착(겹침 없음) 모두 통과.

### 🕒 [2026-07-14 17:45] - 트레이 배치 판정 완화 + 내려놓기 표면 탐색 개선
- **변경 목적**: 위치에 따라 트레이가 안 놓이는 문제, 재료가 트레이 테두리/테이블 내부에 이상하게 놓이는 문제 해소
- **수정/추가된 파일**:
  - [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs) (수정 — IsPlacementZoneAim 추가)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — TryFindDropSurface 추가, 폴백 하향 레이)
- **세부 변경점**:
  - 배치 F: 카운터 상판/놓인 트레이를 맞혀도 구역 안이면 배치 진행 (기존 침묵 무시 제거)
  - 내려놓기 Q: 트레이 투과, 벽 차단 유지, 폴백 시 실제 표면 높이 정렬
  - 플레이 모드 4종 시나리오 검증 완료, 컴파일 에러 0건


## 📌 65단계: 트레이 깔개 위 트레이 늘어남(스케일 왜곡) 수정

### 사용자의 지시 프롬프트 원문
> 그리고 트레이 깔개 위에 트레이 뒀을 때 늘어나는 것도 아예 안 고쳐졌는데?

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **원인**: 서빙 깔개(ServingMat) 오브젝트의 스케일이 (1.4, 0.04, 1.0)로 비균등한데, 트레이 적재 시 `SetParent(깔개)`로 직접 자식이 되면서 부모의 찌그러진 스케일이 전파 — 직후 회전 변경과 결합해 트레이가 세로로 크게 늘어나 보였다 (위 재료가 납작해 보이는 것도 동일 뿌리).
- **해결**: Awake에서 깔개 lossyScale의 역수를 로컬 스케일로 갖는 빈 자식 앵커(TrayAnchor, 월드 스케일 1,1,1)를 생성하고, 트레이를 깔개 대신 앵커에 부착. 회수 감지(ReleaseTakenTray)의 부모 비교도 앵커 기준으로 변경. 조준 판정(IsChildOf)은 앵커가 깔개의 자식이므로 무변경.
- **검증(플레이 모드)**: 적재 전 0.8 균등 → 깔개 위 0.8 균등 유지(부모=TrayAnchor) → 회수 후 0.8 균등 원복 확인.
- **부수 사고 기록**: 검증 첫 세션이 컴파일 직후 도메인 리로드에 파손됨(OrderManager 싱글턴 유실, TrayStation 비직렬화 스택 리스트 초기화) — refresh_unity 후에는 에디터 리로드 완료를 확인한 뒤 플레이 진입해야 함.

### 🕒 [2026-07-14 18:10] - 깔개 스케일 상쇄 앵커 도입
- **변경 목적**: 트레이 깔개 위 트레이/재료의 시각적 왜곡(늘어남·납작함) 제거
- **수정/추가된 파일**: [ServingMat.cs](file:///C:/mainproject/Assets/Scripts/ServingMat.cs) (수정 — TrayAnchor 생성·부착 대상 변경)
- **세부 변경점**:
  - Awake에서 스케일 역수 앵커 생성 (0 나눗셈 방어 포함)
  - PlaceTrayFrom 부착 대상, ReleaseTakenTray 부모 비교를 앵커로 교체
  - 플레이 모드 스케일 검증 완료, 컴파일 에러 0건


## 📌 66단계: 트레이 위 버거 조립으로 개편 (고정 조립 구역 폐지)

### 사용자의 지시 프롬프트 원문
> 지금 보면 트레이 하나하나에 빵을 올려둘 수가 없고 가운데 트레이의 애매한 위치에만 빵이 올라가. 그리고 제일 왼쪽 트레이만 트레이째로 들어져. 아마 빵 조립하는 위치 좌표가 저장되어있나봐. ... 각 트레이 위에서 조립될 수 있도록 하고, 지금 사진 보면 아래 빵도 겹쳐졌잖아. 같은 류의 빵(윗/밑) 빵끼리는 겹치지 않게 해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **원인**: 보이지 않는 조립 구역(BurgerAssemblyStation)의 박스 콜라이더(x 10.24~12.14)가 트레이 자리 1·2를 덮고 있었다 — 재료는 항상 박스 윗면 중앙(11.19)에 쌓였고(트레이2의 애매한 왼쪽 위치), 자리 1·2 트레이는 조준이 박스에 가로채여 집을 수 없었다(자리3만 박스 밖이라 유일하게 집힘).
- **개편**: 조립을 "고정 구역"에서 "조준한 트레이 위"로 전환.
  - ServingTray: 조립 슬롯 예약 API 신설(TryReserveAssemblySlot/GetSlotAnchor/CompleteAssembly, 예약 슬롯은 완성 음식 적재에서 제외) — 트레이당 동시 조립 1건.
  - BurgerAssembler: 트레이별 조립 상태(Dictionary)로 전환, 자기 콜라이더는 Start에서 전부 비활성화(레시피 관리자 + AI 진입점으로만 유지). 재료는 트레이 슬롯 앵커의 자식으로 붙어 트레이를 옮겨도 함께 이동. 번(위) 완성 시 스택을 합쳐 그 트레이 슬롯에 자동 적재 → 기존 서빙 흐름 그대로 연결.
  - 번 겹침 방지: 번(아래)는 한 조립에 1개만(중복 거부), 번(위)은 마무리 전용(즉시 합쳐져 중복 불가).
  - AI 호환: TryPlaceIngredientFrom(actor) 시그니처 유지 — 진행 중 조립 트레이 우선, 없으면 카운터의 가용(콜라이더 활성·미소지·슬롯 여유) 최근접 트레이 자동 선택.
- **검증(플레이 모드)**: 조립대 콜라이더 꺼짐 / 자리1 트레이에 번아래→패티→양상추→번위 조립 → Burger_햄버거가 TraySlot_1에 적재(서빙 매칭 배열 등록 확인) / 번아래 중복 거부 / 스크린샷 시각 확인.
- **참고**: 플레이 진입 직후 지연 도메인 리로드로 세션이 파손되는 현상 2회 재발 — 재시작한 두 번째 세션은 항상 정상. 검증 전 세션 건전성(OrderManager.Instance) 확인 절차를 도입.

### 🕒 [2026-07-14 18:55] - 트레이 기반 조립 시스템
- **변경 목적**: 트레이별 조립 지원, 조립 위치 고정 문제·트레이 조준 가로채기·같은 번 겹침 제거
- **수정/추가된 파일**:
  - [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (개편 — 트레이별 조립, 구역 콜라이더 비활성화)
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정 — 조립 슬롯 예약/완성 적재 API)
- **세부 변경점**:
  - 재료 F: 조준한 트레이의 예약 슬롯 위에 스택 (거리 판정은 조준 지점 기준)
  - 완성 버거는 트레이 슬롯에 자동 적재되어 곧바로 서빙 가능
  - 번(아래) 중복 거부 메시지화, 컴파일 에러 0건, 플레이 검증 완료


## 📌 67단계: 버거 위치 조정 + 묶음 재료 한 장 올리기 + 튀김기 조준 바스켓

### 사용자의 지시 프롬프트 원문
> 햄버거 진짜 조금만 더 왼쪽으로 놔도 될 것 같아. 그리고 양파가 썬 상태로 뭉탱이로도 번에 올라가는게 하나만 올릴 수 있게 해주고, 튀김기도 3개 중 내가 커서를 둔 튀김기 쪽에 감자가 들어가도록 해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **버거 위치**: 트레이 프리팹(Assets/Assets_Used/ServingTray.prefab)의 바깥쪽 슬롯 앵커 TraySlot_1/TraySlot_3 로컬 x를 ±0.38 → ±0.28로 이동 — 8개 트레이 인스턴스 전체에 일괄 반영(오버라이드 잔존 없음 확인). 번(0.357m 폭)이 트레이 테두리에 걸치지 않게 안쪽으로 약 8cm 이동.
- **묶음 재료 한 장만**: PickupableItem에 DetachTopUnit 신설(맨 위 낱개를 파괴 없이 분리, 낱개 1개 이하이면 null). BurgerAssembler가 UnitCount>1 묶음이면 한 장만 분리해 층으로 올리고 나머지는 손에 유지 — 검증에서 양파 x3 → 1장 적재, 손에 x2 잔존.
- **튀김기 조준 바스켓**: IngredientProcessor.TryPlaceFrom에 선택적 조준 지점 파라미터(Vector3? aimPoint = null) 추가 — 빈 슬롯 중 조준 지점에서 수평 최근접을 선택(그릴 5칸에도 동일 적용), AI 경로(무인자)는 기존 첫-빈-슬롯 유지. 플레이어 F 경로는 카메라 중앙 레이 히트 지점을 전달.
- **검증(플레이 모드)**: 썰린 감자를 3번 바스켓(x=10.88) 조준 투입 → 정확히 그 자리 / 양파 한 장 분리 적재 / 완성 버거 x=10.16(트레이 중심 10.38에서 안쪽) + 스크린샷 확인.
- **부수 사고**: 도중 플레이 모드가 꺼진 상태에서 진단 코드가 에디트 모드 씬을 오염(dirty) — 저장 없이 씬 재로드로 원복. 에디트 모드에서 런타임용 API(TryReceiveItem/GetOrAttach)를 호출하지 않도록 주의 필요.

### 🕒 [2026-07-14 19:40] - 조립 편의성 3종 개선
- **변경 목적**: 버거가 트레이 밖으로 삐져나오는 문제, 묶음 재료 통째 적재, 튀김 바스켓 선택 불가 해소
- **수정/추가된 파일**:
  - [ServingTray.prefab](file:///C:/mainproject/Assets/Assets_Used/ServingTray.prefab) (수정 — 슬롯 앵커 ±0.28)
  - [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정 — DetachTopUnit)
  - [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (수정 — 묶음 한 장 분리, 트레이 널 가드)
  - [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정 — 조준 최근접 빈 슬롯 선택)
- **세부 변경점**:
  - 조준 슬롯 선택은 플레이어 전용, AI는 기존 동작 유지 (시그니처 하위호환)
  - 컴파일 에러 0건, 플레이 모드 3종 시나리오 검증 완료


## 📌 68단계: 인내심 원형 게이지·화남 연출·글자 가림·창고 배치·조립 층 줍기 버그

### 사용자의 지시 프롬프트 원문
> 손님 머리위 숫자 주변에 동그란 그래프를 둬서 게이지 차게 표현. (왼쪽 초록/오른쪽 빨강, 바늘 없이 게이지 바 자체가 참, 회색 바탕 안에 게이지·게이지 안에 숫자) / 손님이 화내고 나갈 때 화나보이지 않음 → 화난 게 느껴지게 / 글자가 다른 에셋 뒤에 있어도 보임 / 빵을 패티처럼 쌓기·양상추 양 증량 / 트레이에 깐 아랫번을 위치에 따라 못 줍고, 집었다가 다시 깔면 안 깔아지는 버그

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **원형 게이지(CustomerStatusUI 개편)**: 링(도넛) 스프라이트를 절차 생성(128px, HSV 초록→빨강을 각도에 베이크, 전 손님 공유 캐시)하고 Image Radial360(fillOrigin=Bottom, 시계방향)으로 6시→왼쪽→위→오른쪽 순서로 호가 차오르게 함. fillAmount = 1-PatienceNormalized. 어두운 배지 안에 트랙 링+채움 링+중앙 번호. 불만 상태 배지 붉은 틴트는 유지.
  - **잠복 버그 발견·수정**: AddComponent&lt;Canvas&gt;가 Transform을 RectTransform으로 교체(기존 Transform 파괴)하는데 그 전에 _canvasRoot를 캐싱해 빌보드(LateUpdate)가 조용히 죽어 있었음 — 캐싱을 캔버스 추가 이후로 이동.
- **화남 연출(Customer)**: IsAngryLeaving 공개 + BecomeAngry() — MaterialPropertyBlock으로 몸 전체 붉은 틴트(공유 아틀라스 머티리얼 비오염), 이동 속도 1.6배(씩씩대며 퇴장), 상태 UI가 머리 위 붉은 "!!" 표시.
- **글자 가림(신규 셰이더+컴포넌트)**: 내장 GUI/Text Shader가 ZTest Always라 라벨이 벽/선반을 뚫고 보였음 — 동일 구성에 ZTest LEqual만 바꾼 Custom/WorldTextOccluded 셰이더 작성, WorldTextOcclusion(실행 순서 300)이 씬 전체 TextMesh의 머티리얼을 폰트 텍스처 유지한 채 사본 교체. 동적 폰트 아틀라스 재생성 시 Font.textureRebuilt로 텍스처 재연결.
- **창고 배치(씬)**: Shelf_C 윗빵/밑빵 각 8개(평면 나열) → 15개(패티와 같은 3열×5단 스택, 단 간격 0.137m). Shelf_A 양상추 5개 → 20개(5열×4단 스택).
- **조립 층 줍기 버그(BurgerAssembler/ServingTray)**: 조립 층 콜라이더가 꺼져 있어 빈손 F 조준 줍기가 불안정했고, 집어간 층이 조립 상태(Keys)에 남아 "번(아래) 중복" 규칙에 걸려 재배치가 거부됐음 — ①맨 위 층만 콜라이더 활성(아래 층은 스택 무결성 보호) ②SyncAssemblies가 매 프레임/배치 직전에 집어간 층을 상태에서 제거 ③층이 전부 빠지면 CancelAssembly로 슬롯 예약 해제.
- **검증(플레이 모드)**: 게이지 66% 채움 스크린샷(초록→주황 호, 중앙 번호) / 라벨 셰이더 교체 확인(선반·재료통 라벨 모두) / 번 깔기→콜라이더 켜짐→도로 집기→다시 깔기 성공 / BecomeAngry→IsAngryLeaving / 창고 스택 스크린샷.

### 🕒 [2026-07-14 20:50] - 게이지·연출·가림·창고·조립 버그 일괄 반영
- **변경 목적**: 인내심 시인성 강화, 화남 피드백, 라벨 뚫림 제거, 창고 정돈/증량, 조립 되돌리기 흐름 복구
- **수정/추가된 파일**:
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (개편 — 원형 게이지, 빌보드 버그 수정, 화남 표시)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — IsAngryLeaving/BecomeAngry)
  - [WorldTextOccluded.shader](file:///C:/mainproject/Assets/_Project/Shaders/WorldTextOccluded.shader) (신규)
  - [WorldTextOcclusion.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/WorldTextOcclusion.cs) (신규 — 씬 TextMesh 일괄 교체)
  - [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (수정 — SyncAssemblies/층 콜라이더 관리)
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정 — CancelAssembly)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — WorldTextOcclusion 오브젝트, 빵/양상추 재배치)
- **세부 변경점**:
  - 게이지: 왼쪽 초록→오른쪽 빨강, 바늘 없이 호 채움, 회색 배지 안 게이지·게이지 안 번호
  - 컴파일 에러 0건, 플레이 모드 검증 완료


## 📌 69단계: 분노 마크 이미지·창고 각도 다양화·조립 시작 규칙·인내심 2분

### 사용자의 지시 프롬프트 원문
> 화내는거 '!!' 말고 사진 이미지 같은거로 / 빵·양상추도 패티처럼 각도가 조금씩 다르게 / 재료들은 번 위에만 올라갈 수 있게 / 화난 상태 10초 대기 제거 / 손님 화내는 시간(인내심) 2분으로

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **분노 마크(💢)**: 폰트 의존 없이 절차 생성 — 처음 시도(대각 원호 4개)는 획이 뭉쳐 십자로 보여 폐기, 정사각 링(체비쇼프 거리) + 대각 ±28도 각도 창 방식으로 코너 브래킷 4개 형태 확정(PNG 덤프로 반복 검증). CustomerStatusUI의 "!!" 텍스트를 Image로 교체.
- **조립 시작 규칙(BurgerAssembler)**: 첫 층은 번(아래)만 허용 — 양상추 등 속재료가 트레이에 바로 깔리는 것 차단. 기존 번 중복 규칙은 "조립 시작 후 번(아래) 금지"로 단순화.
- **인내심 개편(Customer)**: 불만 10초 추가 대기 단계(_isGrumbling/_grumbleSeconds) 제거 — 소진 즉시 화내며 퇴장. 인내심 90초→120초(2분). IsGrumbling은 오답 서빙 리액션 전용으로 축소. (Customer는 런타임 AddComponent라 스크립트 기본값 변경만으로 반영)
- **창고 각도**: 패티가 층마다 yaw 15도씩 도는 나선 계단 패턴임을 확인 — 빵(15+15개)·양상추(20개)에 동일 패턴(층×15도 ±5도 랜덤) 적용.
- **진행 제약**: 사용자가 에디터에서 플레이 테스트 중이어서 세션 파손 방지를 위해 씬 저장·재컴파일을 보류 — ①플레이 종료 시 자동으로 회전 적용+씬 저장하는 playModeStateChanged 콜백 등록 ②현재 세션에는 회전·새 분노 마크를 핫스왑(정적 캐시 주입)으로 즉시 반영 ③분노 마크 최종 수식의 .cs 반영은 플레이 종료 후 수행 예정.

### 🕒 [2026-07-14 21:40] - 분노 마크·조립 규칙·인내심 조정 (일부 씬 반영은 플레이 종료 대기)
- **변경 목적**: 화남 피드백 시각화 개선, 조립 규칙 명확화, 대기 시간 밸런스 조정, 창고 자연스러운 진열
- **수정/추가된 파일**:
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정 — 분노 마크 Image·절차 생성)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — 불만 단계 제거, 인내심 120초)
  - [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (수정 — 번(아래) 시작 강제)
  - Maps.unity (예정 — 빵/양상추 회전은 플레이 종료 콜백이 자동 저장)
- **세부 변경점**:
  - 분노 마크 수식은 PNG 덤프 3회 반복으로 형태 확정, 최종 수식 .cs 반영은 후속
  - 컴파일 에러 0건 (규칙/인내심 변경분은 반영 완료)


### 🕒 [2026-07-14 22:10] - 69단계 후속: 창고 변형 영구 반영 + 분노 마크 수식 확정
- **변경 목적**: 플레이 종료 콜백이 도메인 리로드로 유실되어 빵/양상추 변형이 씬에 저장되지 않았던 것을 에디트 모드에서 직접 적용, 보류했던 분노 마크 수식 반영
- **수정/추가된 파일**:
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정 — 분노 마크를 정사각 링 코너 브래킷 수식으로 교체)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 빵 30개: 층당 yaw 20도 나선+수평 지터 ±0.035, 양상추 20개: 랜덤 회전+지터 ±0.045)
- **세부 변경점**:
  - 스크린샷 검증: 빵 더미가 패티와 같은 나선 계단으로, 양상추는 자연스러운 잎 더미로 보임
  - 교훈: playModeStateChanged 콜백은 다음 플레이 진입의 도메인 리로드에 유실됨 — 씬 편집은 에디트 모드를 기다려 직접 수행할 것


### 🕒 [2026-07-14 22:35] - 69단계 후속 2: 빵 층간 밀착 (공중 부양 수정)
- **변경 목적**: 빵 층 간격을 바운드 높이(0.137) 그대로 잡아 윗면 돔 때문에 가장자리가 떠 보이던 문제 수정
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 빵 30개 층간 0.095로 재적층, 돔이 위 층에 파묻혀 패티처럼 밀착)
- **세부 변경점**: 열별 y 정렬 후 재적층, 회전/수평 지터는 유지, 스크린샷으로 패티 더미와 동질감 확인


### 🕒 [2026-07-14 22:50] - 69단계 후속 3: 빵 나선을 패티와 동일 규칙으로
- **변경 목적**: 랜덤 지터·양방향 회전 때문에 빵 더미가 패티와 달라 보이던 것을 패티와 동일한 "한 방향 층당 정확히 15도" 나선으로 통일
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 빵 30개: 열 정위치·지터 제거·층당 +15도, 층간 0.095 유지)
- **세부 변경점**: 스크린샷으로 패티 더미와 동일한 나선 계단 확인, 씬 저장 완료


## 📌 70단계: 재료 보관함 용량 — 썰어 나온 양 x5

### 사용자의 지시 프롬프트 원문
> 내가 전에 재료 보관함에 재료를 썰어서 나온 재료x5만큼 넣을 수 있게 하라하지 않았나? 지금 치즈 2개밖에 안 들어가는데

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- 도마 산출량(치즈 5장/토마토 3장/양파 3장) x5 규칙으로 해당 재료통의 _maxCount만 상향: 치즈 10→25, 토마토 10→15, 양파 10→15. 써는 재료가 아닌 통(피클/양상추/번/구운 패티/구운 베이컨)은 10 유지. 재료 신청 UI 상한은 MaxCount를 읽으므로 자동 반영.

### 🕒 [2026-07-14 23:05] - 썰린 재료 보관함 용량 상향
- **변경 목적**: 썰린 치즈 한 묶음(5장)조차 다 안 들어가던 보관함 용량 문제 해소
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Bin_SlicedCheese/Tomato/Onion의 _maxCount)
- **세부 변경점**: 씬 저장 완료, 코드 변경 없음(직렬화 값만 조정)


## 📌 71단계: 분노 마크 안쪽 꺾임·도마 3슬롯·스폰 완화·보관함 일괄 25

### 사용자의 지시 프롬프트 원문
> 화남 표시가 반대로 되어있어 / 도마에서 한번에 3개까지 썰 수 있게 / 손님 오는 속도 0.6배, 하루 15명 이하 / 걍 (보관함) 전부 25개로 / 화남 표시가 안쪽으로 오게 / 창고 감자 6개 2줄 12개로

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **분노 마크**: 꺾임(꼭짓점)이 바깥을 향하던 모서리 브래킷을 "대각 4방향, 꼭짓점이 중심(안쪽)을 향하는 셰브론"으로 교체. Unity 미접속 상태라 PowerShell(System.Drawing)로 동일 수식을 PNG 렌더링해 3회 반복(십자 뭉침 → 간격/팔 길이 조정)으로 형태 확정 후 CustomerStatusUI에 반영. u/v(대각 축/수직) 좌표계의 u = VDIST + slope·|v| 밴드 + 팔 끝 둥근 마감.
- **도마 3슬롯**: IngredientProcessor에 가상 슬롯 지원 — 슬롯 앵커 배열이 비어 있고 용량이 2 이상이면 기본 지점에서 transform.right로 _virtualSlotSpacing(기본 0.2m) 간격 대칭 배치, 점유 배열도 용량 크기로 확장. 씬의 도마 _capacity 1→3 (YAML 직접 편집 — Unity 종료 상태라 안전).
- **스폰 완화**: 씬 _spawnIntervalSeconds 15→25초(빈도 0.6배). CustomerSpawner에 _maxCustomersPerDay(기본 15) 신설 — TrySpawnCustomer 상한 게이트, DayStarted에 리셋. (씬에 필드가 없어 코드 기본값이 그대로 적용됨)
- **보관함 일괄 25**: 씬 YAML의 IngredientBin _maxCount 9곳 전부 25로 통일.
- **보류**: 창고 감자 6→12개 배치(씬 오브젝트 복제)는 YAML 수동 복제가 위험해 에디터 재연결 후 수행. 컴파일 확인·플레이 검증도 에디터 필요.

### 🕒 [2026-07-14 23:55] - 분노 마크·도마·스폰·보관함 일괄 반영 (에디터 오프라인 작업)
- **변경 목적**: 사용자 피드백 6건 반영
- **수정/추가된 파일**:
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정 — 셰브론 분노 마크)
  - [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정 — 가상 슬롯)
  - [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정 — 하루 상한, 간격 기본값 25)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (YAML 편집 — 도마 용량 3, 스폰 간격 25, 보관함 전부 25)
- **세부 변경점**:
  - 감자 12개 배치·컴파일·플레이 검증은 Unity 에디터 재연결 후 진행 예정


### 🕒 [2026-07-15 00:25] - 71단계 후속: 창고 감자 12개 (씬 YAML 직접 복제)
- **변경 목적**: 감자 6개 → 12개(6열x2줄) — Unity MCP 미연결 상태에서 씬 YAML 직접 편집으로 완료
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 기존 감자 6개 x 재배치(-0.85/-0.51/-0.17), 신규 PrefabInstance+stripped Transform 6쌍 삽입(x +0.17/+0.51/+0.85, z ±0.16), Shelf_Bacon m_Children 등록)
- **세부 변경점**:
  - 신규 fileID 90000000110~121 (중복 검사 통과), value:Potato 12개·x좌표 6열x2 검증 완료
  - 편집 전 백업: 스크래치패드 Maps.unity.bak
  - 에디터에서 씬 로드/컴파일 최종 확인 필요


### 🕒 [2026-07-15 00:45] - 71단계 후속 2: 도마 가상 슬롯 가로 배치 수정
- **변경 목적**: 도마의 가상 슬롯 3개가 겹쳐 보이던 문제 — 도마가 y축 90도 회전 + 스케일 (2,1,3)이라 transform.right가 짧은 깊이 방향(-z)을 가리켰음
- **수정/추가된 파일**: [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정 — 가상 슬롯 축을 렌더러 월드 바운드의 긴 수평 축(x/z)으로 자동 결정, 간격 0.2→0.3)
- **세부 변경점**: 회전/비균등 스케일과 무관하게 항상 가로(ㅇ ㅇ ㅇ)로 배치, 씬에 _virtualSlotSpacing 직렬화 값 없음 확인(코드 기본값 적용)


## 📌 72단계: 저장하기 / 이어하기 (진행도 세이브 시스템)

**사용자 지시 프롬프트 원문**
> 메인메뉴에 지금 시작하기, 설정, 게임 끝내기? 이렇게 있잖아 근데 이어하기가 거기에 추가되어서 게임했던 걸 저장할 수 있는 기능이 있으면 좋겠고, 인게임에선 esc 눌렀을 때 뜨는 세팅패널에 저장하기 기능이 추가되면 좋겠어 (+ 단일 슬롯, 저장 대상: 진행도/스테이지)

**에이전트 기술적 해결책 및 ADR 요약**
- **제약**: Maps 씬 파일은 절대 수정 금지(타 팀원 작업 영역). 따라서 복원 로직을 씬 오브젝트가 아닌 코드 레벨에서만 처리.
- **ADR-1 저장 매체 = PlayerPrefs**: 저장 대상이 진행도 3값(Day/CurrentHour/Phase)뿐이라 JSON 직렬화 인프라 도입은 과잉. 기존 SettingsManager 도 PlayerPrefs 를 쓰므로 규약 일관성 확보.
- **ADR-2 SaveManager = 순수 static 클래스**: 세이브는 씬 비종속 앱 전역 서비스. MonoBehaviour 로 만들어 씬에 배치하면 Maps.unity 를 건드리게 되므로 static 으로 격리. `PendingLoad` static 플래그가 씬 전환 너머로 "이어하기 진입" 신호를 전달.
- **ADR-3 복원 주체 = TimeManager 자신**: Maps 로드 후 새로 생성된 TimeManager 가 Awake 에서 PendingLoad 를 읽고 스스로 값을 주입 → Maps 씬에 복원용 오브젝트 불필요(씬 파일 미접촉).
- **범위 한계**: 진행도(며칠차/시각/단계)만 복원. 저장 시점의 손님·주문·인벤토리 등 씬 오브젝트 상태는 복원 대상 아님(OrderManager/CustomerSpawner 직렬화는 별도 대규모 작업).
- **미완**: MainMenu 이어하기 버튼 GameObject 배치·배선, 세팅 패널 저장 버튼 배치·배선은 Unity MCP 재연결 필요. 컴파일 검증도 에디터 필요.

### 🕒 [2026-07-16 04:17] - 세이브 시스템 코어 코드 작성 (에디터 오프라인)
- **변경 목적**: 저장하기/이어하기 기능의 코드 뼈대 구축 (UI 배치 제외)
- **수정/추가된 파일**:
  - [SaveManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/SaveManager.cs) (신규 — PlayerPrefs 기반 세이브 코어)
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정 — Awake 복원 훅 + RestoreFromSave)
  - [MainMenuUI.cs](file:///C:/mainproject/Assets/Scripts/UI/MainMenuUI.cs) (수정 — continueButton 필드·활성화 로직·ContinueGame)
- **세부 변경점**:
  - SaveManager: `PendingLoad` 플래그, `HasSave`, `SaveCurrentProgress`(TimeManager.Instance 값 저장), `TryGetSavedProgress`, `DeleteSave`
  - TimeManager: Awake 에서 PendingLoad 시 Day/CurrentHour/Phase 복원, enum 범위 clamp, `_lastOrderNotified` 정합성 보정, 복원 후 플래그 리셋
  - MainMenuUI: 세이브 존재 시에만 이어하기 버튼 interactable, 새 게임은 PendingLoad=false, 이어하기는 PendingLoad=true 후 Maps 로드
  - 남은 작업: MainMenu 이어하기 버튼 + 세팅 패널 저장 버튼 UI 배치·배선(MCP 필요), 컴파일·플레이 검증(에디터 필요)

### 🕒 [2026-07-16 13:45] - 72단계 완료: 이어하기 버튼·인게임 저장 버튼 UI 배치/배선 (Unity MCP 재연결)
- **변경 목적**: 전 세션에서 코드만 완성된 세이브 시스템의 남은 UI 작업 마무리 — MainMenu 이어하기 버튼 배치, 인게임 ESC 설정창 저장하기 버튼 추가
- **수정/추가된 파일**:
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정 — Button_Continue 생성·배선, 버튼 재정렬)
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — Button_Save 추가, 기본 비활성)
  - [InGameSettingsController.cs](file:///C:/mainproject/Assets/Scripts/UI/InGameSettingsController.cs) (수정 — 저장 버튼 활성화·배선·라벨 피드백)
- **세부 변경점**:
  - MainMenu 씬: Button_Start_New 복제로 Button_Continue(라벨 "이어하기") 생성, y=-188 배치(설정 -276, 종료 -364로 88px 간격 유지), MainMenuUI.continueButton 필드 배선
  - Popup_Setting 프리팹: Btn_Tab_Graphics 템플릿 복제로 Button_Save(200x60, 팝업 우하단 앵커) 추가 — 프리팹 기본값 비활성이라 메인메뉴 설정창에는 노출되지 않음 (Maps 씬 파일 미접촉 원칙 유지)
  - InGameSettingsController: Start에서 Popup/Button_Save를 활성화하고 SaveManager.SaveCurrentProgress 배선, 결과를 버튼 라벨로 1.5초 피드백("저장 완료!"/"저장 실패" 후 원복)
  - 검증(플레이 모드): 세이브 없음→이어하기 비활성 확인, 새 게임→설정창 저장 클릭→PlayerPrefs 기록·라벨 "저장 완료!" 확인, 메인메뉴 복귀→이어하기 활성·클릭→Maps 로드 후 "[TimeManager] 이어하기 — 1일차 08:36 (Preparation) 복원" 로그 확인, 콘솔 에러 0건, 테스트 세이브는 삭제해 원상 복구
  - ⚠️ 미해결(팀 공유 필요): Maps 씬의 Canvas_Settings 오브젝트가 비활성으로 저장되어 있어 실제 플레이에서 ESC 설정창이 아예 열리지 않음(코드에서 켜주는 곳 없음). Maps 씬 수정 금지 제약으로 미조치 — 씬 담당 팀원이 Canvas_Settings를 활성화해야 저장 버튼 포함 설정창이 동작함

### 🕒 [2026-07-16 13:55] - 72단계 후속: Maps 씬 Canvas_Settings 활성화 (사용자 승인 하 1줄 수정)
- **변경 목적**: Canvas_Settings가 비활성으로 저장되어 있어 인게임 ESC 설정창(저장 버튼 포함)이 아예 열리지 않던 문제 해결 — 사용자 승인 후 진행
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Canvas_Settings m_IsActive 0→1, YAML 직접 편집으로 diff 1줄 제한)
- **세부 변경점**:
  - git diff 확인: 1 insertion(+), 1 deletion(-) — 병합 충돌 위험 최소화
  - 검증(플레이 모드): Maps 진입 시 InGameSettingsController.didStart=True, 팝업 초기 비활성(Start 정상 동작), 열기 시 Button_Save 활성·커서 잠금 해제, 닫기 정상, 콘솔 에러 0건
  - 편집 전 백업: 스크래치패드 Maps.unity.bak

## 📌 73단계: 세이브 슬롯 4개 시스템

**사용자의 지시 프롬프트 원문**
> 내가 추가하고 싶은 기능은 이어하기 누르면 빈 슬롯이 4개 정도 뜨고 거기에서 슬롯을 선택해서 저장할 수 있게 변경하고 싶어 / (정정) 나는 메인메뉴 씬 처음 시작할 때 이어하기 누르면 거기에 빈 슬롯 나왔으면 좋겠다고 한 건데.... 인게임에선 그냥 저장하기, 게임 끝내기(?) 이렇게만 잇어야지

**에이전트의 기술적 해결책 및 ADR 요약**
- **ADR-1 슬롯 키 설계**: PlayerPrefs 키에 슬롯 번호를 끼워 넣는 방식("Save_Slot{n}_Day" 등, SLOT_COUNT=4). JSON 파일 직렬화 대비 인프라 비용 없이 기존 규약 유지.
- **ADR-2 CurrentSlot 개념**: "지금 플레이 중인 판이 묶인 슬롯"(static, -1=미배정). 이어하기 시 선택 슬롯이 배정되어 복원 대상 겸 이후 저장 대상이 됨. 새 게임은 -1로 시작해 첫 저장 때 첫 빈 슬롯 자동 배정(기존 세이브 보호, 4칸 만석이면 저장 거부+안내).
- **ADR-3 슬롯 UI 위치**: 슬롯 선택 창(Popup_SaveSlots)은 메인메뉴 이어하기 전용. 인게임 ESC 창은 [저장하기](원클릭, 라벨 피드백) + [메인메뉴로](저장 없이 씬 전환)만 노출. 사용자 정정 반영으로 인게임 중첩 슬롯 창은 제거.
- **ADR-4 SaveSlotPanel SRP**: 패널은 "슬롯 고르기"만 책임지고 Save/Load 모드와 선택 후 동작은 호출자가 콜백(Action<int>)으로 주입 — 화면 간 재사용 구조.

### 🕒 [2026-07-16 14:40] - 세이브 슬롯 4개 시스템 구현
- **변경 목적**: 단일 세이브 → 슬롯 4개. 이어하기 시 슬롯 선택 창, 인게임은 원클릭 저장 + 메인메뉴로 나가기
- **수정/추가된 파일**:
  - [SaveManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/SaveManager.cs) (수정 — 슬롯 키 구조, CurrentSlot, SaveCurrentGame/SaveToSlot/AnySave/HasSave(slot))
  - [SaveSlotPanel.cs](file:///C:/mainproject/Assets/Scripts/UI/SaveSlotPanel.cs) (신규 — Save/Load 모드 슬롯 선택 창, 콜백 주입식)
  - [Popup_SaveSlots.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_SaveSlots.prefab) (신규 — 기존 설정 팝업 스타일 재사용, 슬롯 4개+닫기)
  - [MainMenuUI.cs](file:///C:/mainproject/Assets/Scripts/UI/MainMenuUI.cs) (수정 — 이어하기→슬롯 창 Load 모드, 새 게임 시 CurrentSlot=-1)
  - [InGameSettingsController.cs](file:///C:/mainproject/Assets/Scripts/UI/InGameSettingsController.cs) (수정 — 저장하기=SaveCurrentGame 원클릭+라벨 피드백, Button_Exit 배선)
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정 — CurrentSlot 슬롯에서 복원)
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정 — Popup_SaveSlots 인스턴스 배치·배선)
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — Button_Exit "메인메뉴로" 추가·기본 비활성, 중간에 잘못 중첩한 슬롯 창은 제거)
- **세부 변경점**:
  - 슬롯 라벨: "슬롯 N — D일차 HH:MM" / "슬롯 N — 빈 슬롯", Load 모드는 빈 슬롯 비활성
  - 검증(플레이 모드): 새 게임 저장→슬롯1 자동 배정(기존 슬롯2 보존), 라벨 "슬롯 1 저장 완료!", 메인메뉴로 버튼 씬 전환, 이어하기→슬롯창(슬롯1·2만 활성)→슬롯2 선택→08:06 복원+CurrentSlot=1 유지, 콘솔 에러 0건, 테스트 세이브 삭제 원복
  - 참고: 구세이브 키(Save_HasProgress 등)는 마이그레이션하지 않음 — 릴리즈 전이라 무시 가능

### 🕒 [2026-07-16 14:55] - 메인메뉴 시작 시 설정창이 떠 있던 문제 수정
- **변경 목적**: 메인메뉴 씬 진입 시 설정 팝업이 열린 채로 보이던 문제 — 씬에 Popup_Setting 이 활성 상태로 저장되어 있는데 메인메뉴 쪽엔 꺼주는 코드가 없었음 (Maps 는 InGameSettingsController 가 꺼줌)
- **수정/추가된 파일**: [MainMenuUI.cs](file:///C:/mainproject/Assets/Scripts/UI/MainMenuUI.cs) (수정 — Start 마지막에 settingPopup.SetActive(false))
- **세부 변경점**:
  - 씬 파일은 그대로 두고(에디터에서 UI 작업 편의 유지) 런타임 시작 시 코드로 닫는 방식 — 인게임 컨트롤러와 동일 패턴
  - 검증(플레이 모드): 시작 시 닫힘, 설정 버튼으로 열기, X 버튼으로 닫기 모두 정상, 콘솔 에러 0건

## 📌 74단계: 인공 달 제거 · 팁 시스템 제거 · 결제(돈) 시스템 도입
- **지시 프롬프트 원문**: "지금 밤 되면 인공 달이랑 조명이랑 같이 보여 걍 인공달 없애서 조명을 달 처럼 하던 해야될거같아 그리고 장사 할 때 기존에 팁 에셋 두고 가는거 없애줘. pdf 내용 보고 왼쪽 위 시간 ui 아래에 돈 ui 둬서 손님이 먹고 가면 트레이만 남기고 가고, 그 트레이 위에 +@$ 뜨면서 돈 ui에 돈 들어오게 해줘."
- **ADR 요약**: ① 달 구체(Unlit 스피어)를 제거하고 프로시저럴 스카이박스가 밤 라이트 방향에 그리는 디스크 하나만 달로 사용. ② 팁 시스템(Tip.cs, TipSettings, Seat 팁 잠금, 스포너 주입)을 전면 제거 — 좌석은 점유 여부만으로 배정. ③ 수입 모델은 밸런스 문서(LetsHimCook_밸런스정리.pdf) §3 정가 기준: 식사 완료 시 주문 품목 정가 합계를 지급, 이탈 손님은 $0(기회손실만). MoneyManager는 씬 오브젝트가 필요 없는 정적 클래스로, HUD는 기존 TimeHudUI와 동일한 코드 조립+폴링 패턴으로 설계.

### 🕒 [2026-07-16 14:53] - 인공 달 제거 · 팁 제거 · 돈 UI/결제 연출 추가
- **변경 목적**: 밤에 인공 달 구체와 스카이박스 디스크가 이중으로 보이는 문제 해소, 팁 줍기 동선 제거, 매출이 눈에 보이는 경제 루프(결제 → +$ 팝업 → 잔액 HUD) 구축
- **수정/추가된 파일**:
  - [DayNightVisuals.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/DayNightVisuals.cs) (수정 — 달 구체 생성/배치 로직 제거)
  - [Tip.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Tip.cs) (삭제 — TipSettings 포함)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — SpawnTip 제거, 식사 완료 시 PayForMeal: 정가 합계 입금 + 트레이 위 +$ 팝업)
  - [Seat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Seat.cs) (수정 — 팁 잠금(HasTip/PlaceTip/ClearTip) 제거)
  - [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정 — TipSettings 필드/주입 제거)
  - [MoneyManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyManager.cs) (신규 — 정적 지갑, 플레이 시작 시 잔액 초기화)
  - [MoneyPopup.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyPopup.cs) (신규 — 트레이 위 "+$N" 월드 텍스트, 1.4초 상승·페이드)
  - [MoneyHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyHudUI.cs) (신규 — 시간 HUD 아래 잔액 패널, TimeSystem에 부착)
  - [Tip_Dollar_Easy.prefab](file:///C:/mainproject/Assets/Assets_Used/Tip_Dollar_Easy.prefab) · [Tip_Dollar_Hard.prefab](file:///C:/mainproject/Assets/Assets_Used/Tip_Dollar_Hard.prefab) (수정 — 삭제된 Tip 스크립트 참조 제거)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 스포너 팁 설정 제거, TimeSystem에 MoneyHudUI 부착)
- **세부 변경점**:
  - 결제 트리거는 식사 완료(UpdateEating 종료) 시점 — 트레이는 기존대로 테이블에 남고 그 위로 +$ 팝업이 떠오름
  - 세트메뉴는 Order.Items 전 품목 정가 합산 (예: 치즈버거 세트 $20+$5+$5 = $30)
  - 인내심 소진 이탈 손님은 결제 경로를 타지 않음 — 밸런스 문서의 "실제 현금 손실 $0" 모델 그대로


## 📌 75단계: 설정창 UI 리디자인 (탭 구조·가독성)

**사용자의 지시 프롬프트 원문**
> 기능은 다 추가 됐는데 뭔가 설정창 UI 디자인이 너무 글자도 안보이고 별론 것 같아 어떤 식으로 수정하면 좋을까? / 그래 그럼 너가 보여준 이미지대로 수정해줄래?

**에이전트의 기술적 해결책 및 ADR 요약**
- **진단**: 반투명 배경 위 게임 화면 비침(대비 붕괴), 3개 섹션 동시 나열로 1400px 팝업 빈 공간, 저장/나가기 버튼이 비활성처럼 보이고 조작키 목록과 겹침.
- **ADR-1 잠든 탭 인프라 활용**: 팀원이 만들어둔 Btn_Tab_* 3개(비활성)와 ShowTab() 하이라이트가 이미 존재 — ShowTab 의 "전 패널 SetActive(true)"를 "선택 패널만"으로 3줄 수정하는 것으로 탭 전환 완성 (팀원 코드 최소 침습).
- **ADR-2 불투명화**: 스프라이트 자체 반투명 한계를 동일 스프라이트 백킹 레이어(Bg_Backing) 1장 추가로 보정, Dimed 를 검정 0.65 로.
- **ADR-3 MainMenu 프리팹 인스턴스 통일**: MainMenu 의 설정창은 프리팹 연결이 끊긴 씬 복사본이라 프리팹 수정이 반영 안 됨 → 복사본을 삭제하고 프리팹 인스턴스로 교체 + MainMenuUI 재배선. 이후 프리팹만 고치면 양쪽 동기화.
- **Maps 미접촉**: 인게임 설정창은 Popup_Setting 프리팹 인스턴스이므로 프리팹 수정만으로 반영 (Maps.unity 무변경, 오버라이드 간섭 없음 플레이 모드 확인).

### 🕒 [2026-07-16 15:40] - 설정창 탭 구조 + 가독성 리디자인
- **변경 목적**: 설정창 글자 안 보임·빈 공간·버튼 겹침 개선 (목업 시안 승인 후 반영)
- **수정/추가된 파일**:
  - [SettingsManager.cs](file:///C:/mainproject/Assets/Scripts/UI/SettingsManager.cs) (수정 — ShowTab 선택 패널만 표시, 3줄)
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — 820x660 축소, Bg_Backing 불투명 보정, 헤더[제목+탭 3개+구분선+닫기], 패널 위치 통일, 저장하기 주황 강조/메인메뉴로 보조 스타일, 중복 섹션 제목 [그래픽]/[사운드] 숨김)
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정 — 끊긴 설정창 복사본을 프리팹 인스턴스로 교체, settingPopup/settingCloseButton 재배선)
- **세부 변경점**:
  - 검증(플레이 모드 스크린샷): 메인메뉴 그래픽/오디오/조작법 3개 탭 전환·중앙 정렬 확인, 인게임 저장하기(주황)·메인메뉴로 버튼 하단 우측 표시 확인, 콘솔 게임 에러 0건
  - 참고: 콘솔의 PlayerLoop 재귀 경고는 검증 도구(QueuePlayerLoopUpdate)가 남긴 것으로 게임 무관, 정리 완료. 검증용 Assets/Screenshots 삭제

### 🕒 [2026-07-16 16:30] - 설정창 다이너 테마 리스킨 (크림+주황+갈색)
- **변경 목적**: 다크 네이비 설정창이 밝은 로우폴리 게임 톤과 어긋남 — 게임에 어울리는 밝은 캐주얼 테마로 전면 리스킨 (목업 승인 후 진행)
- **수정/추가된 파일**:
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — GUI Pro-CasualGame 에셋 스프라이트 적용: 크림 팝업 배경(Popoup01~03_White_Bg), 만화풍 흰 버튼(Button01_195_White), 빨간 원형 닫기(Button_Circle128), 슬라이더 베이지 트랙+머스타드 fill, 전체 텍스트 진갈색, 섹션 배지 주황+흰 글자, 버튼 라벨 28개 자동 크기+영역 정리, 화면모드/해상도 버튼 겹침 보정)
  - [SettingsManager.cs](file:///C:/mainproject/Assets/Scripts/UI/SettingsManager.cs) (수정 — SetButtonActiveVisual 팔레트: 활성 주황+흰 글자 / 비활성 흰색+갈색 글자. 이전 커밋에서 ShowTab 배타 전환·ApplySavedSettingsOnBoot 부트스트랩 추가됨)
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정 — 설정 팝업 비활성 상태로 저장: 첫 프레임 겹침 노출 제거)
- **세부 변경점**:
  - 폰트는 한글 지원 SDF가 MalgunSDF 뿐이라 유지 (에셋 팩 폰트는 영문 전용). 추후 상업용 무료 한글 폰트 SDF 제작 검토 가능
  - 검증(플레이 모드 스크린샷): 메인메뉴 그래픽 탭 — 크림 패널·주황 활성 탭·흰 버튼·갈색 라벨 확인, 오디오 탭 머스타드 슬라이더 확인, 탭 배타 전환·색상 하이라이트 정상
  - 참고: 스크린샷 캡처를 위해 플레이 모드 한정으로 Canvas 를 임시 ScreenSpaceCamera 전환 (씬 미저장, 원복됨)

### 🕒 [2026-07-16 16:50] - 세이브 슬롯 창 다이너 테마 통일
- **변경 목적**: 이어하기 슬롯 선택 창이 구 네이비 스타일로 남아 있어 설정창과 테마 불일치 — 동일한 다이너 테마로 통일
- **수정/추가된 파일**: [Popup_SaveSlots.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_SaveSlots.prefab) (수정 — 크림 팝업 배경, 슬롯 버튼 4개 흰 만화풍 스프라이트+갈색 라벨+자동 크기, 빨간 원형 닫기, 딤 0.5)
- **세부 변경점**:
  - 검증(플레이 모드 스크린샷): 채워진 슬롯(흰 버튼+진행도 라벨)·빈 슬롯(자동 회색 비활성)·닫기 버튼 스타일 확인
  - 인게임 ESC 설정창은 Popup_Setting 프리팹 공유라 이미 동일 테마 적용 상태

### 🕒 [2026-07-16 17:10] - 메인메뉴 버튼 다이너 테마 통일
- **변경 목적**: 메인메뉴 버튼 4개가 구 다크 스타일로 남아 팝업(크림 테마)과 불일치 — 게임 로고(주황·갈색 만화체)와 같은 톤으로 통일
- **수정/추가된 파일**: [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정 — 게임 시작=주황+흰 글자(주요 동작 강조), 이어하기/설정/게임 종료=흰 버튼+갈색 글자, 라벨 자동 크기)
- **세부 변경점**:
  - 검증(플레이 모드 스크린샷): 로고와 버튼 톤 일치, 4개 버튼 렌더 확인
  - 이어하기 비활성 시(세이브 없음) Unity 기본 disabled 틴트로 자동 회색 처리

### 🕒 [2026-07-16 17:35] - 게임 종료 확인 팝업 추가
- **변경 목적**: 게임 종료 버튼 실수 클릭 시 즉시 종료되는 문제 — 확인 단계 추가 (다이너 테마)
- **수정/추가된 파일**:
  - [Popup_QuitConfirm.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_QuitConfirm.prefab) (신규 — 크림 팝업 460x230, "게임을 종료할까요?", 취소(흰)/종료(빨강) 버튼, 기본 비활성)
  - [MainMenuUI.cs](file:///C:/mainproject/Assets/Scripts/UI/MainMenuUI.cs) (수정 — quitConfirmPopup 필드, 종료 버튼→팝업 열기(미배선 시 기존처럼 즉시 종료 폴백), Panel/Button_Quit→QuitGame, Button_Cancel→닫기)
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정 — 팝업 인스턴스 배치·배선)
- **세부 변경점**:
  - 검증(플레이 모드): 게임 종료 클릭→팝업 표시(즉시 종료 안 됨), 취소→닫힘, 재오픈 후 종료→플레이 중지 확인, 콘솔 에러 0건

### 🕒 [2026-07-16 17:50] - 메인메뉴 로고 펄스(숨쉬기) 효과
- **변경 목적**: 타이틀 화면 로고에 커졌다 작아지는 생동감 효과 요청
- **수정/추가된 파일**:
  - [LogoPulse.cs](file:///C:/mainproject/Assets/Scripts/UI/LogoPulse.cs) (신규 — 사인파 기반 스케일 펄스, 진폭 ±4%/주기 2.5초 인스펙터 조절 가능, OnDisable 시 원복)
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정 — GameLogo 에 LogoPulse 부착)
- **세부 변경점**:
  - 애니메이션 클립/외부 트윈 없이 Update 사인파로 구현 (의존성 0)
  - 검증(플레이 모드): 스케일 0.983→1.030 진동 확인, 콘솔 에러 0건


## 📌 76단계: 결제 연출 강화 · 택배 운반 입고 · 진열대 2열 적재 · 편의 조정
- **지시 프롬프트 원문**: "트레이 위에 +@$ 뜨는거 좀 더 크게 해주고, 왼쪽 위에 돈 ui에도 +@$도 뜨게 해줘. 그리고 택배 F 누르면 들어지고, 주방 와서 F 누르면 창고에 재고 수 만큼 재고 채워지게 해줘. 그리고 지금 매장 조명 6개 있던거 사라져서 조명 다시 되돌려주고, 팔 길이 1만큼만 늘려줘. 창고에서 재료 꺼낼 떄 위에서부터 꺼내지게 해주고, 바닥 오염물 나오는건 꺼줘. 나중에 다시 키게. 그리고 진열대에 진열대 높이 넘어갈 것 같으면 재료 뒤로 보내주고, 재료 꺼낼 땐 앞 줄 위에서부터 꺼내고, 앞줄 다 꺼내면 뒷 줄 앞으로 밀어줘."
- **ADR 요약**: ① 택배는 원격 개봉 대신 "운반" 동선으로 변경 — 상자에 PickupableItem을 붙여 기존 조준-F 줍기 규약을 재사용하고, 들고 있는 상태의 F는 재료통 4m 이내에서만 입고로 동작. ② 진열대(IngredientBin)는 단일 스택을 앞줄/뒷줄 2열로 확장 — 렌더러 바운드 기반 높이 예측으로 진열대 높이(_maxStackHeight, 기본 0.5m) 초과분을 뒷줄로 보내고, 꺼내기는 앞줄 LIFO, 앞줄 소진 시 뒷줄 전체를 앞줄로 승격. ③ 조명 복구/컴파일 검증은 Unity MCP로 에디터에서 직접 수행하고 씬 저장까지 완료.

### 🕒 [2026-07-16 15:54] - 결제 연출 강화 · 택배 운반 입고 · 진열대 2열 적재 · 편의 조정
- **변경 목적**: 결제 피드백 가시성 향상, 택배 개봉을 운반 상호작용으로 변경, 진열대 재고가 유리 높이를 뚫고 쌓이는 문제 해결, 조작 편의(팔 길이) 개선
- **수정/추가된 파일**:
  - [MoneyPopup.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyPopup.cs) (수정 — 팝업 크기 2배 이상: characterSize 0.02→0.045)
  - [MoneyHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyHudUI.cs) (수정 — 잔액 증가 시 패널 우측 "+$N" 1.5초 표시·페이드, 연속 수입 누적)
  - [DeliveryBox.cs](file:///C:/mainproject/Assets/Scripts/DeliveryBox.cs) (수정 — F로 집어 들고 재료통 4m 이내에서 F로 일괄 입고하는 운반 동선으로 재설계)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 팔 길이 _pickupRange 2→3)
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — 앞줄/뒷줄 2열 적재, 높이 초과 시 뒷줄, 앞줄 위에서부터 꺼내기·소진 시 뒷줄 승격, 상호작용 범위 2→3)
  - [ContaminationSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/ContaminationSpawner.cs) (수정 — 오염 생성 기본 꺼짐, F10으로 재활성)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — ShopLight 중앙 2개 추가로 6개 복구, 플레이어/재료통 9곳 범위 값 3으로 갱신)
- **세부 변경점**:
  - 택배: 빈손 조준-F = 들기(Player_ItemPickup 규약 재사용), 든 상태 F = 주방 판정(입고 대상 재료통과 수평 4m) 후 신청 수량만큼 입고
  - 진열대 승격 로직은 뒷줄 순서를 유지한 채 앞줄 앵커에 재적재 — 시각적 순간이동 1회로 처리(별도 애니메이션 없음)
  - 검증: Unity MCP로 스크립트 컴파일 에러 0건 확인, 씬 저장 완료


## 📌 77단계: 트레이 증설 · 주문서 인내심 게이지 · 차량 탑승자 · 재료 결제 시스템
- **지시 프롬프트 원문**: "트레이 갯수 3개 더 늘려주고, 손님 인내심 게이지를 화면 오른쪽 위 ui 주문서에서도 볼 수 있게 해줘. 자동차랑, 오토바이에 사람 태워줘. 그리고 내가 준 pdf에 햄버거 레시피가 이상했는데 (…정정 레시피 6종…) 이게 맞고, 저 레시피를 대입해서 다시 생각해줘. 결제창 ui에 비용도 써주고, 재료들 결제하면 플레이어 돈에서 돈 나가게 해줘. 지금 콜라랑 감튀는 원가가 안 정해져있는데 이것들도 그냥 마진율 90% 나오게 원가 정해줘"
- **ADR 요약**: ① 정정 레시피 6종은 기존 메뉴 에셋 레시피와 완전 일치함을 검증 — 정가(10/15/15/15/20/25) 변경 불요. ② 콜라·감자튀김 원가는 마진 90% 기준 각 $0.5로 확정(문서 수치, 별도 코드 반영 없음 — 자판/튀김기 재고 시스템 도입 시 사용). ③ 재료 결제는 MoneyManager를 float로 확장(원가 $0.1~0.4 단위)하고 TrySpend 추가, 키오스크가 기결제액과의 차액만 청구/환불하는 방식으로 재확정 이중청구를 방지. ④ 주문서 인내심 게이지는 Order.Customer.PatienceNormalized를 매 프레임 폴링해 하단 바(초록→빨강)로 표시. ⑤ 차량 탑승자는 SimplePeople2 프리팹을 차량 자식으로 배치하고 팔 관절(Arm_jnt)을 회전시켜 T포즈 해소 — Unity MCP 스크린샷 루프로 위치 검증.

### 🕒 [2026-07-16 16:15] - 트레이 +3 · 주문서 인내심 게이지 · 차량 탑승자 4명 · 재료 결제
- **변경 목적**: 서빙 물량 확보, 손님 대기 상태의 원거리 가시성, 거리 활기 연출, 재료비 지출 경제 루프 완성
- **수정/추가된 파일**:
  - [MoneyManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyManager.cs) (수정 — Balance float 전환, TrySpend 추가)
  - [MoneyHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyHudUI.cs) (수정 — 소수점 금액 표기)
  - [OrderTicketUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderTicketUI.cs) (수정 — 주문서 하단 인내심 게이지 바)
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — 낱개 원가(_unitCost) 필드/프로퍼티)
  - [SupplyOrderUI.cs](file:///C:/mainproject/Assets/Scripts/SupplyOrderUI.cs) (수정 — 행별 개당 원가·합계·보유 현금 표시, 잔액 부족 안내, 확정 콜백 bool화)
  - [SupplyKiosk.cs](file:///C:/mainproject/Assets/Scripts/SupplyKiosk.cs) (수정 — 확정 시 차액 결제/환불, 배달 시 기결제액 리셋)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 서빙 트레이 8→11개, 재료통 9곳 원가 입력, 차량 4대에 운전자/라이더 배치)
- **세부 변경점**:
  - 재료 원가(밸런스 문서 §2 기준): 번 상/하 각 $0.1(합 $0.2), 패티·치즈·베이컨 $0.4, 양상추·토마토·양파·피클 $0.2
  - 레시피 검증: 정정 레시피 6종 = 기존 에셋과 일치, 가격 변경 없음 / 콜라·감튀 원가 $0.5(마진 90%) 문서 확정
  - 검증: Unity MCP 컴파일 에러 0건, 차량 4대 탑승자 스크린샷 확인, 씬 저장 완료


## 📌 78단계: 창고(선반 칸) 시스템 — 위에서부터 꺼내기 · 택배 창고 입고 · 콜라/감자 주문 · 진열대 높이 수정
- **지시 프롬프트 원문**: "지금 창고에 있는 것들 위에서부터 안 꺼내져 진열대 왜이래 처음엔 3줄만 쌓였다가 그 다음줄은 진열대천장을 초과하질 않나... 앞엔 너무 낮고 뒤엔 뚜껑이 뚫려. 지금 택배 가지고 F 눌렀는데 창고가 아니라 진열대에 쌓이네 창고에 쌓이게 해줘. 그리고 창고에 있는거 내가 위에서부터 꺼내지게 하라했잖아. 마감 하고 재료 시킬 때 콜라랑 감자도 시킬 수 있게 해줘."
- **ADR 요약**: 창고(Storage/Shelf_A~C·Drinks·Bacon)가 라벨(TextMesh)+낱개 PickupableItem 더미로만 존재하고 관리 주체가 없던 것이 근본 원인. 신규 ShelfSlot 컴포넌트를 각 ShelfLabel에 부착(이름 끝 재료명 자동 파싱)해 층별 재고를 수거·격자 정돈하고, ① 꺼내기는 Player_ItemPickup의 조준 결과를 RedirectToTop으로 맨 위 아이템에 재지정, ② 택배(DeliveryBox)·신청(SupplyKiosk/UI)은 IngredientBin 기준에서 재료명(string) 기준의 ShelfSlot 집계로 전환 — 감자·음료 슬롯이 자동 포함됨, ③ 입고 복제는 프리팹 참조 없이 시작 재고 1개를 비활성 템플릿으로 보관해 해결. 진열대(IngredientBin)는 유리 높이 실측(판 1.51→유리 2.49)으로 _maxStackHeight 0.5→0.85 상향, 뒷줄에도 높이 제한 적용(둘 다 차면 수납 거절).

### 🕒 [2026-07-16 17:03] - 창고 선반 칸 시스템 구축 및 진열대 적재 수정
- **변경 목적**: 창고 재고의 관리 주체 부재로 인한 무질서(떠 있는 더미, 아무거나 집힘), 택배가 진열대로 직행하던 동선 오류, 진열대 유리 초과 적재 문제 해결, 감자·음료 발주 지원
- **수정/추가된 파일**:
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (신규 — 창고 칸: 층별 재고 수거·격자 정돈, 맨 위 꺼내기 재지정, 템플릿 복제 입고, 재료명별 원가표)
  - [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정 — SetOrigin: 정돈된 자리를 새 원위치로 갱신)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 조준 아이템이 선반 칸 소속이면 맨 위 아이템으로 재지정)
  - [DeliveryBox.cs](file:///C:/mainproject/Assets/Scripts/DeliveryBox.cs) (수정 — 입고 대상을 재료통→창고 선반 칸으로 전환)
  - [SupplyKiosk.cs](file:///C:/mainproject/Assets/Scripts/SupplyKiosk.cs) · [SupplyOrderUI.cs](file:///C:/mainproject/Assets/Scripts/SupplyOrderUI.cs) (수정 — 재료명 기준 집계/결제, 감자·음료 행 자동 포함)
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — 높이 상한 0.85 실측 반영, 뒷줄도 높이 제한, 원가 필드 제거(창고로 이관))
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — ShelfLabel 15곳에 ShelfSlot 부착, 재료통 9곳 높이 값 갱신)
- **세부 변경점**:
  - 창고 칸 규격: 칸당 최대 25개, 격자 = 가로 열 × 앞뒤 2줄 × 위로 층, 같은 재료가 여러 칸이면 신청 시 합산 표시·순서대로 입고
  - 원가: 기존 §2 단가 + 감자·음료 $0.5 (마진 90% 역산)
  - 검증(플레이 모드): 선반 5개 전부 격자 정돈 스크린샷 확인, 콘솔 에러/경고 0건, 씬 저장 완료

### 🕒 [2026-07-16 17:15] - (정정) 창고 원래 배치 보존 — 재정렬 제거
- **변경 목적**: 77단계에서 임의로 넣은 "격자 재정돈"이 씬에 배치된 창고 재고의 원래 모양을 바꿔버림 — 사용자가 원한 것은 꺼내는 순서와 입고 자동화뿐이었음
- **수정/추가된 파일**: [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정 — 기존 아이템을 절대 이동시키지 않도록 재설계)
- **세부 변경점**:
  - 씬에 원래 놓여 있던 위치/회전을 "자리표(앵커)"로만 기억 (y 오름차순) — 시작 시 아이템 이동 없음
  - 꺼내기 = 가장 높은 자리부터, 택배 입고 = 빈 자리(낮은 곳부터)에 복제 배치 → 원래 모양 그대로 복원
  - 칸 수용량 = 원래 자리 수 (예: 양상추 20, 토마토 5) — 신청 상한도 이에 따름
  - 검증(플레이 모드): 선반 배치가 씬 원본과 동일함을 스크린샷으로 확인, 콘솔 에러 0건

## 📌 79단계: 새 게임 슬롯 선택 + 페이드 씬 전환

**사용자의 지시 프롬프트 원문**
> 시작하기 누르면 Maps 씬으로 바로 넘어가고 시작되는 게 아니라 슬롯이 뜨고 거기서 슬롯을 선택해서 저장을 고르고 그 다음에 페이드 아웃?? 됏다가 게임 시작되게 변경해야 해

**에이전트의 기술적 해결책 및 ADR 요약**
- **ADR-1 NewGame 모드**: SaveSlotPanel 에 세 번째 모드 추가. 모든 슬롯 선택 가능하되 채워진 슬롯은 덮어쓰기 확인 창(패널 내장 서브 다이얼로그) 통과 후에만 콜백 발화. 덮어쓰기 확정 시 호출자(MainMenuUI)가 DeleteSave 후 CurrentSlot 배정 — 패널은 여전히 "슬롯 고르기"만 책임(SRP).
- **ADR-2 ScreenFader 자가조립 오버레이**: FadeToScene() 정적 호출 한 줄로 동작. 런타임에 스스로 최상위 Canvas+검은 이미지를 만들어 DontDestroyOnLoad 로 씬 전환을 넘어 생존, 페이드 인 후 자멸. 어느 씬에도 사전 배치 불필요(Maps 씬 미접촉 원칙 유지). unscaledDeltaTime 사용, 중복 호출 가드, 연출 중 클릭 차단.
- 이어하기(Load)에도 동일 페이드 적용으로 전환 연출 일관화.

### 🕒 [2026-07-16 18:20] - 새 게임 슬롯 선택 + 덮어쓰기 확인 + 페이드 전환
- **변경 목적**: 게임 시작 시 슬롯을 먼저 고르고(기존 세이브 보호) 페이드와 함께 진입하는 흐름으로 변경
- **수정/추가된 파일**:
  - [SaveSlotPanel.cs](file:///C:/mainproject/Assets/Scripts/UI/SaveSlotPanel.cs) (수정 — PanelMode.NewGame, 덮어쓰기 확인 서브창 로직/배선 필드)
  - [ScreenFader.cs](file:///C:/mainproject/Assets/Scripts/UI/ScreenFader.cs) (신규 — 페이드 아웃→씬 로드→페이드 인, 각 0.6초)
  - [MainMenuUI.cs](file:///C:/mainproject/Assets/Scripts/UI/MainMenuUI.cs) (수정 — StartGame: NewGame 슬롯 창→DeleteSave→CurrentSlot 배정→페이드, ContinueGame 도 페이드 적용, 패널 미배선 폴백 유지)
  - [Popup_SaveSlots.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_SaveSlots.prefab) (수정 — Panel_Confirm 덮어쓰기 확인 창(로컬 딤+크림 박스+취소/덮어쓰기) 추가·배선)
- **세부 변경점**:
  - 검증(플레이 모드): 게임 시작→"새 게임을 시작할 슬롯 선택" 창(전 슬롯 선택 가능), 채워진 슬롯 클릭→확인 창(씬 전환 없음), 취소→닫힘, 덮어쓰기→해당 슬롯 세이브 삭제+CurrentSlot 배정+페이드 아웃→Maps 로드→페이드 인→페이더 자멸, 콘솔 에러 0건
  - 사용자 실세이브(슬롯1) 보존, 테스트 세이브(슬롯4)는 덮어쓰기 플로우로 자연 소거


## 📌 80단계: 하루 단위 자동 저장 (수시 저장 제거)

**사용자의 지시 프롬프트 원문**
> 인게임에서 저장 바로바로 할 수 있게 하는 건 없애야 할 것 같은데... 하루하루마다 저장을 할 수 있게 해야할 것 같은데 / 응 그렇게 하자 그리고 설정 ui가 좀 에셋이 깨지는 느낌인데..?

**에이전트의 기술적 해결책 및 ADR 요약**
- **ADR-1 스타듀 밸리 방식**: 하루 루프 + 영업 중 상태(손님/주문)가 휘발성인 게임 구조상 취침 = 자동 저장이 표준 패턴. 수시 저장의 "영업 중 저장 → 복원 시 손님 증발" 문제를 원천 해결 (복원은 항상 N일차 아침 08:00 깨끗한 상태).
- **ADR-2 나가기 경고**: 저장이 하루 단위가 되면서 [메인메뉴로]가 미저장 진행을 버리는 행동이 됨 → 확인 창("저장은 하루를 마칠 때 자동으로 됩니다") 필수화. 나가기에도 ScreenFader 페이드 적용.
- **UI 깨짐 진단**: ① Bg_Backing 이중 레이어로 팝업 외곽선 2배 진하게 겹침 → 제거. ② Button01 계열 스프라이트 9-슬라이스 보더 합(65~195px)이 작은 버튼 높이(34~46px) 초과 → pixelsPerUnitMultiplier(1.3~2.2) 높이 기반 적용. (Button03_White_Light 필 교체 실험은 오버레이 조각으로 판명되어 롤백)

### 🕒 [2026-07-16 19:10] - 하루 단위 자동 저장 + 나가기 경고 + UI 슬라이스 수리
- **변경 목적**: 수시 저장 제거, 취침 시 자동 저장, 설정 UI 에셋 깨짐 수리
- **수정/추가된 파일**:
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정 — SleepToNextDay 에서 다음날 전환 후 SaveManager.SaveCurrentGame() 자동 호출)
  - [InGameSettingsController.cs](file:///C:/mainproject/Assets/Scripts/UI/InGameSettingsController.cs) (수정 — 저장 버튼 로직/라벨 피드백 제거, 나가기→확인 창→페이드 흐름)
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — Button_Save 삭제, Button_Exit 우하단 이동, Panel_ExitConfirm 추가, Bg_Backing 제거, 슬라이스 배율 31개)
  - [Popup_SaveSlots.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_SaveSlots.prefab) / [Popup_QuitConfirm.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_QuitConfirm.prefab) (수정 — 슬라이스 배율)
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정 — 메뉴 버튼 4개 슬라이스 배율)
- **세부 변경점**:
  - 검증(플레이 모드): ESC 창에 저장 버튼 없음, 나가기→경고 확인 창→취소/확정(페이드 후 메인메뉴), 취침 강제 테스트(Phase=Closed 리플렉션)→Day 2 08:00 이 CurrentSlot 에 자동 저장 확인, 콘솔 에러 0건
  - SaveSlotPanel 의 Save 모드는 코드에 남아 있으나 미사용 (추후 필요 시 재활용 가능)

### 🕒 [2026-07-16 19:40] - 설정창 내부 플랫 UI 전환 (버튼 찌그러짐 근본 해결)
- **변경 목적**: 에셋 팩 버튼 스프라이트(원본 145~195px 입체 버튼)가 작은 크기에서 구조적으로 찌그러지는 문제 — 사용자 요청으로 설정창 내부를 깔끔한 플랫 스타일로 전환
- **수정/추가된 파일**:
  - [FlatRoundRect.png](file:///C:/mainproject/Assets/_Project/Art/UI/FlatRoundRect.png) (신규 — 코드 생성 64px 플랫 라운드 사각형, 반경 14, 9-슬라이스 보더 20, 어떤 크기에서도 안 깨짐)
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — 내부 버튼/배지 32개 + 슬라이더 4개(트랙 도톰하게+베이지, fill 머스타드)를 플랫 스프라이트로 교체)
- **세부 변경점**:
  - 활성 = 주황 채움+흰 글자 / 비활성 = 흰 채움+갈색 글자 (SetButtonActiveVisual 틴트 그대로 호환)
  - 검증(플레이 모드 스크린샷): 그래픽/오디오/조작법 3개 탭 — 모서리 뭉개짐 완전 해소, 슬라이더 트랙·fill 통일감 확인
  - 참고: Button03_White_Light 필 교체 실험은 오버레이 조각으로 판명되어 롤백했음. 슬롯/종료확인/메인메뉴 버튼은 큰 크기(54~90px)라 기존 입체 스프라이트 유지

### 🕒 [2026-07-16 20:00] - 마우스 감도 슬라이더 트랙/값 표시 수정
- **변경 목적**: 감도 값 텍스트가 슬라이더와 겹치고, 트랙이 검은 선으로 남아 있던 문제
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — 감도 슬라이더 트랙("Empty", 이름이 달라 일괄 교체에서 누락)을 플랫 베이지로 교체·도톰하게, 값 텍스트를 슬라이더 오른쪽 빈 공간(x320)으로 이동)
- **세부 변경점**: 검증(플레이 모드 스크린샷) — 겹침 해소, 트랙 통일감 확인

### 🕒 [2026-07-16 20:25] - 오디오 % 라벨 + 그래픽/오디오 탭 간격 정리
- **변경 목적**: 감도 값 겹침에 이어, 그래픽/오디오 탭이 비어 보이는 문제 — 볼륨 % 표시와 행 간격 확대로 해소 (품질 설정 활성화는 팀원 확인 필요로 보류)
- **수정/추가된 파일**:
  - [SliderValueLabel.cs](file:///C:/mainproject/Assets/Scripts/UI/SliderValueLabel.cs) (신규 — 슬라이더 onValueChanged 자체 구독으로 "70%" 표시, SettingsManager 무수정)
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — 오디오 3개 행에 Text_Value+SliderValueLabel 추가, VLG spacing 2.56→35, 그래픽 행 간격 90px 로 확대)
- **세부 변경점**: 검증(플레이 모드 스크린샷) — 오디오 탭 % 값 컬럼 표시·간격 확인, 그래픽 탭 간격 확인, 콘솔 에러 0건


## 📌 81단계: 설정 3종 추가 — 프레임 제한·화면 밝기·상하 반전

**사용자의 지시 프롬프트 원문**
> 그래픽 품질 그거 추가하는 거 말곤 우리 게임에 더 넣을 설정 없나? / 응 근데 프레임 제한이 진짜 기능하긴 해?? 기능 넣을 수 잇는겨? 글고 화면밝기도 넣자

**에이전트의 기술적 해결책 및 ADR 요약**
- **프레임 제한**: QualitySettings.vSyncCount=0 + Application.targetFrameRate(60/120/-1). 부팅 부트스트랩에도 포함. 플레이 모드에서 적용값 실측 검증(60/120/-1 정확).
- **화면 밝기(50~150%)**: 전역 오버레이 2장 — 어둡게는 검정 알파, 밝게는 가산 블렌딩(전용 셰이더 UI/BrightnessAdditive + Resources 머티리얼로 빌드 포함 보장). ScreenBrightness 가 부팅 시 자가 생성(DontDestroyOnLoad, 씬 배치 불필요), 클릭 통과(raycastTarget=false).
- **상하 반전**: PlayerPrefs "InvertY" — CameraRig/AICameraRig 의 pitch 계산에 부호 반영 (기존 "매 프레임 프리팹 읽기" 패턴 유지).

### 🕒 [2026-07-16 21:00] - 설정 3종 구현
- **수정/추가된 파일**:
  - [UIBrightnessAdditive.shader](file:///C:/mainproject/Assets/_Project/Art/Shaders/UIBrightnessAdditive.shader) (신규) / [BrightnessAdditive.mat](file:///C:/mainproject/Assets/_Project/Resources/UI/BrightnessAdditive.mat) (신규)
  - [ScreenBrightness.cs](file:///C:/mainproject/Assets/Scripts/UI/ScreenBrightness.cs) (신규 — 전역 밝기 오버레이)
  - [SettingsManager.cs](file:///C:/mainproject/Assets/Scripts/UI/SettingsManager.cs) (수정 — 필드/배선/SetFrameRate·SetBrightness·SetInvertY/LoadSettings/부트스트랩)
  - [CameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/CameraRig.cs) / [AICameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/AICameraRig.cs) (수정 — InvertY 반영)
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — 그래픽 탭 Row_FrameRate·Row_Brightness 추가(4행 재배치), 조작법 탭 Row_InvertY 추가+조작키 구역 40px 하향, SettingsManager 배선)
- **세부 변경점**:
  - 검증(플레이 모드): targetFrameRate 60/120/-1 실측, 밝기 0.6/1.4 오버레이 알파(0.36) 실측, InvertY 0/1 토글, 그래픽·조작법 탭 배치 스크린샷, "프레임 제한" 라벨 겹침 보정, 콘솔 에러 0건

### 🕒 [2026-07-16 21:20] - 밝기 셰이더 오류 수정 + 프레임 제한 무제한 옵션 제거
- **변경 목적**: Canvas 가 요구하는 _MainTex 속성이 셰이더에 없어 콘솔 오류 발생, 무제한 프레임 옵션은 사용자 결정으로 제거(60/120만, 기본 120)
- **수정/추가된 파일**:
  - [UIBrightnessAdditive.shader](file:///C:/mainproject/Assets/_Project/Art/Shaders/UIBrightnessAdditive.shader) (수정 — _MainTex 속성/샘플링 추가)
  - [SettingsManager.cs](file:///C:/mainproject/Assets/Scripts/UI/SettingsManager.cs) (수정 — btnFpsUnlimited 제거, SetFrameRate 0~1 클램프(과거 저장값 방어), 기본값 120)
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — 무제한 버튼 삭제, 60/120 을 표준 2버튼 배치로)
- **세부 변경점**: 검증(플레이 모드) — 밝기 가산 오버레이 활성 상태에서 콘솔 오류 0건, 기본 targetFrameRate=120, 무제한 버튼 부재 확인

### 🕒 [2026-07-16 21:35] - 이어하기 버튼 상시 활성화
- **변경 목적**: 세이브가 없어도 이어하기를 누를 수 있게 하고, 슬롯 창에서 빈 슬롯(전부 비활성)을 보여주는 UX 로 변경
- **수정/추가된 파일**: [MainMenuUI.cs](file:///C:/mainproject/Assets/Scripts/UI/MainMenuUI.cs) (수정 — AnySave 게이트 제거, 리스너 상시 배선)
- **세부 변경점**: 검증(플레이 모드) — 세이브 0개 상태에서 이어하기 클릭 → 슬롯 창 표시(4칸 전부 "빈 슬롯"·비활성), X로 닫기 정상

---

## 📌 82단계: 커스텀 폰트(SB 어그로 B) 적용

**사용자의 지시 프롬프트 원문**
> 이 폰트를 우리 게임에 적용시키고 싶은데 일단 MainMenu 씬이랑 인게임에서 esc 누르면 뜨는 창의 설정 ui에만 좀 적용해봐줄 수 있어?

**에이전트의 기술적 해결책 및 ADR 요약**
- 데스크톱의 `SB 어그로 B.ttf`를 `Assets/SBAggroB.ttf`로 복사(팀 규칙상 파일명 공백 금지).
- TMP_FontAsset.CreateFontAsset 으로 **Dynamic 아틀라스 모드** SDF 폰트 에셋(`SBAggroBSDF.asset`) 생성 — 정적 아틀라스와 달리 한글 글리프를 런타임에 필요할 때 생성하므로 글자 누락 위험 없음. 기존 MalgunSDF 는 보존.
- 인게임 ESC 설정창은 Maps 씬의 Popup_Setting **프리팹 인스턴스**(폰트 오버라이드 0건)이므로, 프리팹 원본만 교체하면 인게임에 자동 전파됨을 사전 확인 후 프리팹 단위로 교체.

### 🕒 [2026-07-20 12:55] - MainMenu·설정창 폰트 교체
- **변경 목적**: 게임 UI 서체를 SB 어그로 B로 교체(1차 적용 범위: MainMenu 씬 + ESC 설정창)
- **수정/추가된 파일**:
  - [SBAggroB.ttf](file:///C:/mainproject/Assets/SBAggroB.ttf) (신규 — 원본 폰트)
  - [SBAggroBSDF.asset](file:///C:/mainproject/Assets/SBAggroBSDF.asset) (신규 — TMP Dynamic SDF 폰트 에셋)
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — TMP 텍스트 64개 전부 폰트 교체)
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정 — 씬 직접 텍스트 및 프리팹 인스턴스 오버라이드 포함 83개 교체)
- **세부 변경점**:
  - 두 파일 모두 기존 MalgunSDF 참조 잔여 0건 확인(GUID 검증)
  - 게임 뷰 스크린샷으로 메인메뉴·설정창 한글 렌더링 확인, 콘솔 에러 0건
  - 그래픽 탭 글자가 흰 배경에 흰 글자로 안 보이는 현상은 폰트와 무관한 기존 탭 선택 색상 로직임을 확인

---

## 📌 83단계: 인게임 ESC 설정창 미동작 수정

**사용자의 지시 프롬프트 원문**
> 인게임에서 esc 누르면 설정창 뜨는 게 기능이 안되는데??

**에이전트의 기술적 해결책 및 ADR 요약**
- **원인(Root Cause)**: Maps 씬의 `Canvas_Settings`(ESC 감지 `InGameSettingsController` 보유)가 비활성 상태로 커밋되어 있어(`a949c516`, 260716 전세연 — 직전 머지에서는 활성) `Update()`가 실행되지 않아 ESC 입력이 무시됨. 폰트 교체(82단계)와는 무관함을 git 이력 대조로 확인.
- **해결**: Canvas_Settings 활성화 후 씬 저장. 설정 팝업 자체는 `InGameSettingsController.Start()`가 시작 시 숨기므로 캔버스 상시 활성이 올바른 상태.
- 부수 변경: 캔버스 활성화 시 Unity Slider가 에디터에서 비주얼을 갱신하며 슬라이더 핸들/Fill 앵커 오버라이드 값이 함께 저장됨(런타임에는 SettingsManager가 값을 재설정하므로 영향 없음, 플레이 모드로 실측 확인).

### 🕒 [2026-07-20 13:05] - Canvas_Settings 활성화
- **변경 목적**: 인게임 ESC → 설정창 열기 기능 복구
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Canvas_Settings m_IsActive 0→1)
- **세부 변경점**:
  - 검증(플레이 모드): 컨트롤러 활성 확인, ESC 경로(OpenSettings) 호출 → 팝업 정상 표출·새 폰트 렌더링·커서 잠금 해제, 콘솔 에러/경고 0건
