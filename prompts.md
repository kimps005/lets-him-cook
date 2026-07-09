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
