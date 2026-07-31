# 프롬프트 & Changelog — tpdyfld

## 📌 1단계: 창고 픽업 버그·ESC 에임 버그 수정 + 테이블/의자 색 변경

**사용자 지시 프롬프트 원문:**
> 밑 빵 맨 위칸이 안집어지는 버그가 있고, 인게임에서 esc 누르면 esc 패널이 뜨는데 가운데 십자 에임이 안 사라져 이거 버그 고쳐주고, 테이블 색을 왼쪽 위에서 오른쪽, 위에서 아래 순서로 1,3,5 빨간색 테이블로 색 바꿔주고, 2,4,6은 회색 테이블로 바꿔줘. 의자는 좀 밝은 회색? 흰색같은거로 색 바꿔줘 전체다

**기술적 해결책 및 ADR 요약:**
1. **밑 빵 맨 윗줄 픽업 불가**: ShelfSlot의 층 판정이 고정 범위(라벨 y−0.1 기준 ±0.38)여서, Shelf_C 밑 빵 맨 윗줄(y=1.940)이 밑 빵 층 상한(1.939)을 0.001 초과해 윗 빵 층(하한 1.94)에 잘못 등록됨 → 조준 시 RedirectToTop이 윗 빵 칸으로 재지정되어 밑 빵이 집히지 않았음. 부가로 윗 빵 맨 윗줄(y=2.700)은 부동소수점 오차로 어느 층에도 미등록(재고 집계 누락). **판정 규칙을 "같은 선반 라벨 중 가장 가까운 라벨 소속(최대 거리 0.45)"으로 교체**(보로노이 분할 방식) — 층 경계 아이템도 결정적으로 정확히 배정된다.
2. **ESC 설정창에서 십자 에임 미숨김**: Crosshair_UI는 캔버스를 코드로 조립만 하고 숨김 API가 없었음 → `SetVisible(bool)` 공개 메서드 추가, InGameSettingsController가 설정창 열림/닫힘(SetPlayerControlLocked)에 맞춰 호출.
3. **테이블/의자 색**: 프리팹 원본(Assets_Zip)은 수정하지 않고(팀 룰 4-2), 씬의 프리팹 인스턴스별 `m_Materials.Array.data[0]` 오버라이드로 처리. `Assets/_Project/Materials`에 Standard 셰이더 단색 머티리얼 3종(Table_Red / Table_Gray / Chair_LightGray) 신규 생성. Table_01·03·05=빨강, Table_02·04·06=회색, 의자 12개 전부=밝은 회색.

### 🕒 [2026-07-20 15:09] - 창고 픽업·ESC 에임 버그 수정 + 테이블/의자 색 변경
- **변경 목적**: 밑 빵 맨 윗줄이 집히지 않는 버그와 ESC 설정창에서 십자 에임이 남는 버그 수정, 매장 테이블/의자 색상 변경 요청 반영
- **수정/추가된 파일**:
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정)
  - [Crosshair_UI.cs](file:///C:/mainproject/Assets/Scripts/UI/Crosshair_UI.cs) (수정)
  - [InGameSettingsController.cs](file:///C:/mainproject/Assets/Scripts/UI/InGameSettingsController.cs) (수정)
  - [Table_Red.mat](file:///C:/mainproject/Assets/_Project/Materials/Table_Red.mat) (신규, .meta 포함)
  - [Table_Gray.mat](file:///C:/mainproject/Assets/_Project/Materials/Table_Gray.mat) (신규, .meta 포함)
  - [Chair_LightGray.mat](file:///C:/mainproject/Assets/_Project/Materials/Chair_LightGray.mat) (신규, .meta 포함)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - ShelfSlot: `ZONE_HALF_HEIGHT(0.38)` 고정 범위 판정을 제거하고, Start에서 같은 선반의 다른 층 라벨 y를 캐싱한 뒤 `IsInZone`을 "가장 가까운 라벨 소속 + 최대 거리 0.45" 판정으로 교체
  - Crosshair_UI: 캔버스 오브젝트 참조를 필드로 보관하고 `SetVisible(bool)` 공개 메서드 추가
  - InGameSettingsController: Crosshair_UI를 Start에서 캐싱, 설정창 열림/닫힘 시 십자 에임 숨김/복원
  - Maps.unity: 테이블 6개·의자 12개 프리팹 인스턴스에 머티리얼 오버라이드 18건 삽입 (씬 배치·트랜스폼은 변경 없음)

## 📌 2단계: F1 치트머니 + 주문 상한(빈 자리) 제한 + 차량 탑승자 제거

**사용자 지시 프롬프트 원문:**
> 테스트 할 겸 f1에 누르면 100달러 추가되게 해줘. 그리고 재고는 지금 설치된 수 만큼만 살 수 있게 하자. ex) 현재 창고에 있는 재고가 15개고, 전날에 재고를 3개 남겼으면 12개까지만 주문할 수 있게. 그리고 지금 차에 사람 타 있는게 너무 어색해...

**기술적 해결책 및 ADR 요약:**
1. **F1 치트**: 항상 씬에 존재하는 MoneyHudUI.Update에서 F1 키다운 감지 → `MoneyManager.Add(100f)`. 별도 컴포넌트를 만들면 씬 부착 작업이 추가로 필요하므로, 잔액 HUD에 테스트 치트를 얹는 최소 변경을 택함 (출시 전 제거 주석 명시).
2. **주문 상한 = 창고 빈 자리**: SupplyOrderUI의 수량 클램프 상한을 `MaxCount(수용량)`에서 `MaxCount − Stock(빈 자리)`으로 변경. UI를 열 때 불러오는 기존 신청 수량도 같은 상한으로 잘라 재고 변동에 대응. 초과분 결제는 재확정 시 키오스크의 차액 환불 로직이 자동 처리.
3. **차량 탑승자**: 도로 차량 4대(SI_Prop_Car ×2, Motorbike Red/Blue)의 자식으로 SimplePeople2 캐릭터 프리팹이 Driver/Rider로 세워져 있었음. 프리팹 인스턴스 오버라이드(`m_IsActive: 0`)로 비활성화 — 삭제가 아니므로 추후 앉은 포즈를 잡아 되살리기 쉽다.

### 🕒 [2026-07-20 15:29] - F1 치트머니 + 주문 상한 제한 + 차량 탑승자 비활성화
- **변경 목적**: 테스트 편의용 치트머니, 창고 빈 자리 초과 주문 방지, 차량에 어색하게 서 있는 탑승자 정리
- **수정/추가된 파일**:
  - [MoneyHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyHudUI.cs) (수정)
  - [SupplyOrderUI.cs](file:///C:/mainproject/Assets/Scripts/SupplyOrderUI.cs) (수정)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - MoneyHudUI: Update 첫머리에 F1 키다운 시 $100 추가하는 테스트 치트 삽입
  - SupplyOrderUI: `GetOrderCap(row) = max(0, MaxCount − Stock)` 헬퍼 추가, ChangeQuantity 클램프 상한과 Open 시 불러온 수량에 적용
  - Maps.unity: 차량 4대의 Driver/Rider 프리팹 인스턴스에 `m_IsActive: 0` 오버라이드 4건 삽입

## 📌 3단계: 차량 탑승자 착석 포즈 (프로시저럴)

**사용자 지시 프롬프트 원문:**
> 그럼 의자엔 어케 앉은거야? 앉는 모션 없으면 만들어주고.

**기술적 해결책 및 ADR 요약:**
- 손님 착석은 애니메이션 클립이 아니라 CustomerAnimator가 뼈대를 직접 회전시키는 프로시저럴 방식임을 확인 (SimplePeople 에셋에 클립 없음). 차량 탑승자에게는 이런 처리가 없었고, 팀원이 씬 오버라이드로 팔 본만 수동 회전해 둔 상태(다리는 직립)라 어색했음.
- 동일 규약(바인드 포즈 기준 + transform 축 AngleAxis)의 `VehicleRiderPose` 신규 컴포넌트 작성: Start에서 1회 — Animator 비활성화(클립 없는 Animator의 힙 본 간섭 방지), 허벅지 −80°/정강이 +80°/팔 내림 60°+전방 −40°(운전대·핸들 방향) 적용.
- 부착은 VehiclePatrol.Awake가 자식 중 `Hips_jnt`를 가진 캐릭터에 런타임 AddComponent (CustomerSpawner의 런타임 DI 패턴, 프리팹 원본 무수정).
- 씬 정리: 2단계의 `m_IsActive: 0` 비활성화 4건 해제(재활성화), 수동 팔 본 회전 오버라이드 8건 제거(새 포즈의 바인드 기준을 오염시키므로). 탑승자 루트 배치(위치/회전/스케일) 오버라이드는 유지.

### 🕒 [2026-07-20 15:45] - 차량 탑승자 착석 포즈 적용
- **변경 목적**: 차량에 서 있던 탑승자를 손님과 같은 프로시저럴 방식으로 앉히기
- **수정/추가된 파일**:
  - [VehicleRiderPose.cs](file:///C:/mainproject/Assets/Scripts/VehicleRiderPose.cs) (신규, .meta 포함)
  - [VehiclePatrol.cs](file:///C:/mainproject/Assets/Scripts/VehiclePatrol.cs) (수정)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - VehicleRiderPose: 착석 각도 4종 SerializeField + Start 1회 포즈 적용, 다리 뼈대 미발견 시 경고 후 건너뜀
  - VehiclePatrol: Awake에서 Hips_jnt를 가진 자식 캐릭터에 VehicleRiderPose 런타임 부착
  - Maps.unity: 탑승자 4명 재활성화(m_IsActive 오버라이드 제거) + 팔 본 수동 회전 오버라이드 8건 제거

### 🕒 [2026-07-20 15:52] - 운전자 위치 보정 + 치트 키 F1→F7 변경
- **변경 목적**: 착석 포즈 적용 후 자동차 운전자가 앞으로 치우쳐 보여 뒤로 보정, 돈 치트 키를 기존 테스트 키(F8~F10) 옆 F7로 정리
- **수정/추가된 파일**:
  - [MoneyHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyHudUI.cs) (수정)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - MoneyHudUI: 돈 추가 치트 키 F1 → F7 (테스트 키 배치 주석 추가: F7 돈 / F8 오픈 / F9 배속 / F10 오염 토글)
  - Maps.unity: 자동차 운전자 2명(오토바이 제외)의 루트 로컬 z를 −0.2 → 0으로 이동 (차량 뒤쪽으로 0.2m)

### 🕒 [2026-07-20 15:58] - 탑승자 스케일 축소 + 돈 치트 F10 이관 (오염 스포너 비활성화)
- **변경 목적**: 차량 탑승자 4명이 커 보여 축소, 오염 시스템 미사용 결정에 따라 F10을 돈 추가 치트로 재배정
- **수정/추가된 파일**:
  - [MoneyHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyHudUI.cs) (수정)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - MoneyHudUI: 돈 추가 치트 키 F7 → F10
  - Maps.unity: 탑승자 4명 스케일 0.7로 통일 (자동차 0.85→0.7 수정, 오토바이는 오버라이드 신규 삽입 1.0→0.7)
  - Maps.unity: CleaningSystem의 ContaminationSpawner 컴포넌트 m_Enabled 0 (F10 키 충돌 방지 — 삭제 아님, 재사용 시 체크박스만 켜면 됨)

### 🕒 [2026-07-20 16:01] - 파란 오토바이 라이더 높이 보정
- **변경 목적**: 스케일 축소 후 파란 오토바이 라이더가 낮게 파묻혀 보여 위로 보정
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**: Motorbike_Blue의 Rider 루트 로컬 y −0.95 → −0.75 (0.2 상향, 빨간 오토바이 −0.8과 유사 수준)

### 🕒 [2026-07-20 16:04] - 빨간 오토바이 라이더 높이 보정
- **변경 목적**: 빨간 오토바이 라이더도 낮아 보여 동일 폭 상향
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**: Motorbike_Red의 Rider 루트 로컬 y −0.8 → −0.6 (0.2 상향)

### 🕒 [2026-07-20 16:07] - 재료 신청 UI: 십자 에임 숨김 + 초과 주문 안내
- **변경 목적**: 신청 UI 위에 십자 에임이 겹쳐 보이는 문제 해결, 창고 빈 자리 초과 주문 시도 시 사용자 안내
- **수정/추가된 파일**: [SupplyOrderUI.cs](file:///C:/mainproject/Assets/Scripts/SupplyOrderUI.cs) (수정)
- **세부 변경점**:
  - Crosshair_UI를 Start에서 캐싱, UI 열림/닫힘(SetPlayerControlLocked)에 맞춰 십자 에임 숨김/복원 (설정창과 동일 규약)
  - [+]로 빈 자리 상한 초과 시도 시 합계 줄에 "○○ 재고가 충분합니다. (창고 n/m)" 안내를 1.5초 표시 후 합계로 복원 (잔액 부족 안내와 동일 위치·방식)

## 📌 4단계: 선반 줄(스택) 단위 독립 꺼내기/되돌려놓기

**사용자 지시 프롬프트 원문:**
> 이거 다 위에서부터가 아니라 각각 한줄씩 독립적으로 적용해줘. 빵 말고 다른 재고들도! 위에서부터로 바꿔주고, 지금 위에 배치된 빵 빼고 아래에 배치된 빵 뺏다가 다시 위에 배치됐던 빵을 자리에 넣으면 원래 자리로 배치되면서, 빵이 공중에 뜨게돼. 빵 f로 다시 둘 때 아래에서부터 배치될 수있게해줘 지금 말한건 모든 재고에 해당하는 말이야

**기술적 해결책 및 ADR 요약:**
- 기존 RedirectToTop은 칸(층) 전체에서 가장 높은 아이템으로 재지정 → 조준한 줄과 다른 줄에서 꺼내지는 문제. **앵커의 수평(XZ) 거리 0.25 이내를 같은 세로줄로 판정(COLUMN_MATCH_RADIUS)**하고, 조준한 아이템이 속한 줄 안에서만 최상단을 찾도록 변경.
- F 되돌려놓기는 PickupableItem.ReturnToOrigin이 원래 자리로 복귀시켜, 아래 자리가 빈 채 위에 얹히는 공중 배치가 발생 → **RedirectReturnToBottom 신설**: 아이템 원위치가 선반 자리표와 일치하면 같은 줄의 가장 낮은 빈 자리로 SetOrigin을 갱신한 뒤 복귀. Player_ItemPickup.TryReturnHeldItem이 ReturnToOrigin 직전에 호출.
- 줄 단위 위에서 꺼내기 + 아래부터 되돌리기 조합으로 줄이 항상 아래부터 채워진 상태를 유지 — 모든 재료 공통 (ShelfSlot 공통 로직).

### 🕒 [2026-07-20 16:13] - 선반 줄 단위 독립 꺼내기/아래부터 되돌려놓기
- **변경 목적**: 조준한 줄이 아닌 곳에서 꺼내지는 문제와 F 반납 시 공중 배치되는 문제 수정 (모든 재고 공통)
- **수정/추가된 파일**:
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정)
- **세부 변경점**:
  - ShelfSlot: COLUMN_MATCH_RADIUS(0.25) 상수와 IsSameColumn 판정 추가, RedirectToTop을 조준 줄 한정으로 변경, RedirectReturnToBottom(같은 줄 최저 빈 자리로 원위치 갱신) 신설
  - Player_ItemPickup: TryReturnHeldItem에서 ReturnToOrigin 직전 ShelfSlot.RedirectReturnToBottom 호출

## 📌 5단계: 데모 일차별 메뉴 해금 + Tab 레시피 북

**사용자 지시 프롬프트 원문:**
> 우리가 지금 데모버전까지만 만들거야. 그래서 1일차엔 햄버거랑 치즈버거, 2일차엔 어니언 버거랑 베이컨버거, 3일차엔 클래식 버거랑 올인원 버거가 해금되게 해줘. 그리고 원래는 메뉴 조합법이 벽에 써있잖아 그거 지워주고, 탭 누르면 조합법이 뜨게해줘. 해금된 메뉴 조합법만 뜨게! 지금 UI들 참고해서 해줘.

**기술적 해결책 및 ADR 요약:**
- **해금 단일 기준**: `MenuUnlocks` 정적 클래스 신설 — menuId→해금 일차 테이블(햄버거·치즈 1 / 어니언·베이컨 2 / 클래식·올인원 3, 미등록 메뉴는 상시). TimeManager.Day 기준, 시간 시스템 없으면 전부 해금 폴백. 손님 주문과 레시피 북이 같은 기준을 공유(SSOT).
- **손님 주문 필터**: Customer.ChooseOrderItems 진입 시 해금 메뉴만 후보 목록으로 추려 세트/단품 선택 — 해금 전 메뉴는 주문되지 않는다.
- **벽 안내판 제거**: 씬의 RecipeBoard 컴포넌트 m_Enabled 0 (오브젝트/스크립트는 보존). 재료명 표기·재료 나열 헬퍼는 public static으로 승격해 레시피 북과 공유(DRY).
- **Tab 레시피 북**: RecipeBookUI 신설 — 기존 UI 규약(코드 조립 캔버스, ScaleWithScreenSize 1920×1080) 준수. 열 때마다 해금 목록을 다시 계산해 조립, 버튼 없는 열람 전용이라 이동/커서는 잠그지 않고 십자 에임만 숨김. RecipeBoard 오브젝트에 씬 컴포넌트로 추가(기존 메뉴 6종 참조 복사).

### 🕒 [2026-07-20 16:30] - 데모 일차별 메뉴 해금 + Tab 레시피 북
- **변경 목적**: 데모 스코프 확정에 따른 일차별 메뉴 해금과 벽 안내판의 Tab 팝업 대체
- **수정/추가된 파일**:
  - [MenuUnlocks.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MenuUnlocks.cs) (신규)
  - [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (신규)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정)
  - [RecipeBoard.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBoard.cs) (수정 — 헬퍼 2개 public static 승격)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - MenuUnlocks: menuId→해금 일차 정적 테이블과 IsUnlocked 판정 (TimeManager 부재 시 전부 해금)
  - Customer: ChooseOrderItems가 해금된 메뉴만 후보로 사용 (전부 잠김 예외 시 원본 폴백)
  - RecipeBookUI: Tab 토글 오버레이 — 해금 버거의 "이름 + 재료(아래→위)" 행 나열, 하단에 해금 안내 문구
  - Maps.unity: RecipeBoard 컴포넌트 비활성화, 같은 오브젝트에 RecipeBookUI 컴포넌트 추가(메뉴 6종 참조 동일)

### 🕒 [2026-07-20 16:46] - 씬 덮어쓰기 사고 복구
- **변경 목적**: Unity 에디터가 옛 메모리 상태로 씬을 저장(16:44)해 레시피 북 씬 수정과 팀원 커밋 콘텐츠(랜드마크 512줄)가 유실 → 복구
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (복구)
- **세부 변경점**: `git checkout`으로 커밋본(32398c6) 복원 후 레시피 북 수정(RecipeBoard 비활성화 + RecipeBookUI 추가, 23줄)만 재적용. 워킹트리 유실분은 포맷 재직렬화뿐임을 확인 후 폐기

### 🕒 [2026-07-20 16:50] - 레시피 북 펼친 책 디자인 + 확대
- **변경 목적**: 레시피 북이 작고 이름/재료가 겹치며 줄바꿈되는 문제 — 책 펼침 디자인·확대·한 줄 표기 요청
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - 갈색 표지(1400×640) + 크림색 좌우 페이지 + 가운데 책등 여백의 펼친 책 레이아웃으로 재구성
  - 메뉴를 좌/우 페이지에 절반씩 배치, 리치 텍스트 한 줄("<b>이름</b> 재료체인")로 통합 — HorizontalWrapMode.Overflow로 줄바꿈 금지
  - 글씨 확대: 제목 36 / 본문 24 / 안내 20~22, 잉크 색(진갈색) 텍스트로 종이 느낌 통일

### 🕒 [2026-07-20 16:55] - 레시피 북 좌/우 페이지 역할 분리 (해금/잠김)
- **변경 목적**: 해금 메뉴는 전부 왼쪽 페이지, 오른쪽은 잠긴 메뉴를 회색 잠금 표시로 보여달라는 요청
- **수정/추가된 파일**:
  - [MenuUnlocks.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MenuUnlocks.cs) (수정 — GetUnlockDay 조회 추가)
  - [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - 왼쪽 페이지: 해금 메뉴 전부(일차 순 정렬) — 2·3일차 메뉴도 해금되면 왼쪽에 합류
  - 오른쪽 페이지: "해금 예정" 제목 + 잠긴 메뉴를 회색으로 "이름 ??? · n일차 해금" 표기 (레시피 숨김), 전부 해금되면 안내 문구
  - 부제 "재료는 아래 → 위 순서"를 왼쪽 페이지로 이동

### 🕒 [2026-07-20 17:15] - 레시피 북 다듬기 + 탈진 시 대쉬 잠금
- **변경 목적**: 올인원버거 레시피가 페이지를 뚫는 문제, 잠긴 메뉴 이름 노출로 스포일러 되는 문제, 스테미너 0에서도 달릴 수 있는 문제 수정
- **수정/추가된 파일**:
  - [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
  - [Player_Movement.cs](file:///C:/mainproject/Assets/Scripts/Player_Movement.cs) (수정)
- **세부 변경점**:
  - RecipeBookUI: 한 줄 텍스트가 페이지 폭을 넘으면 preferredWidth 실측으로 글자 크기 비례 축소 (RecipeBoard.FitTextWidth 규약)
  - RecipeBookUI: 잠긴 메뉴를 "??? 버거 · n일차 해금"으로 이름까지 은닉, 전부 해금 시 문구 "COMING SOON.."으로 교체
  - Player_Movement: 탈진(Exhausted) 히스테리시스 도입 — 스테미너 0 도달 시 대쉬 잠금, 회복 기준치(_dashRecoveryThreshold 30) 이상 회복해야 해제 (기존엔 0에서도 프레임 단위 자동회복분을 소모하며 달릴 수 있었음)

### 🕒 [2026-07-20 17:20] - 레시피 북 확대 (자동 축소로 작아진 글씨 해결)
- **변경 목적**: 올인원버거 줄이 자동 축소로 너무 작아져 가독성 저하 — 책 자체를 키워 축소 없이 표시
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**: 책 1400×640 → 1700×760 (가장 긴 레시피가 폰트 26으로 축소 없이 들어가는 실측 폭), 본문 24→26, 제목 36→42, 부제/안내 20~22→22~24, 줄 간격 72→78 (자동 축소는 안전장치로 유지)

## 📌 6단계: 길거리 행인 생성기

**사용자 지시 프롬프트 원문:**
> 길거리 사람 생성기도 만들어줘. 손님 말고 그냥 길에 다니는 사람들

**기술적 해결책 및 ADR 요약:**
- `PedestrianSpawner`(씬 컴포넌트) + `Pedestrian`(런타임 부착) 구조 — CustomerSpawner의 런타임 DI 패턴 재사용. 손님 시스템과 완전히 분리된 배경 NPC(상호작용 없음).
- 보행: X축 왕복이 아닌 순환(도로 끝→반대편 끝 순간이동, VehiclePatrol과 동일 규약). 인도 라인은 z 배열로 지정(기본 −3/−4.3/−14 — 손님 스폰 길가 z=−3 실측 기준), 속도·방향·외형·시작 위상 무작위.
- 걷기 애니메이션: CustomerAnimator와 동일한 바인드 포즈 기준 뼈대 직접 제어(다리 ±25°, 팔 반대 위상 30°, 팔 내림 75°) — SimplePeople 에셋에 클립이 없기 때문.
- 씬 배치: 루트에 PedestrianSpawner 오브젝트 신설, 외형 프리팹은 CustomerSpawner의 손님 프리팹 5종을 그대로 참조(마을 주민 = 잠재 손님 느낌).

### 🕒 [2026-07-20 17:32] - 길거리 행인 생성기 추가
- **변경 목적**: 거리 생동감을 위한 배경 행인 NPC (손님과 무관)
- **수정/추가된 파일**:
  - [Pedestrian.cs](file:///C:/mainproject/Assets/Scripts/Pedestrian.cs) (신규, .meta 포함)
  - [PedestrianSpawner.cs](file:///C:/mainproject/Assets/Scripts/PedestrianSpawner.cs) (신규, .meta 포함)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 루트에 PedestrianSpawner 오브젝트 + SceneRoots 등록)
- **세부 변경점**:
  - Pedestrian: X축 순환 보행 + 절차적 걷기 스윙, Animator 비활성화, 뼈대 미발견 시 스윙만 생략
  - PedestrianSpawner: 시작 시 6명 생성 (프리팹/라인/속도/방향 무작위), 인스펙터에서 수·범위·라인 조정 가능

### 🕒 [2026-07-20 17:36] - 행인 수 축소
- **변경 목적**: 행인이 많아 보여 6명 → 3명으로 축소
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity), [PedestrianSpawner.cs](file:///C:/mainproject/Assets/Scripts/PedestrianSpawner.cs) (기본값 동기화)
- **세부 변경점**: 씬의 _pedestrianCount 6 → 3, 스크립트 기본값도 3으로 통일

## 📌 7단계: 플레이어=요리사 / AI=웨이트리스 외형 변경

**사용자 지시 프롬프트 원문:**
> 지금 플레이어 에셋 있잖아. 지금 플레이어 에셋 버리고 요리사 에셋을 플레이어로 지정해줘. 그리고 현재 내 캐릭터 에셋을 서빙하는 ai로 만들게 서빙하는 사람 같은 에셋으로 변경해줘

**기술적 해결책 및 ADR 요약:**
- 구조 파악: Player.prefab/AI.prefab은 SC(SimpleCharacter) 리그 하나에 외형 메시 12종(SC_Character_*)을 자식으로 두고 하나만 켜는 구조. 프리팹 기본값은 둘 다 Cook 활성이었고, 씬의 Player 인스턴스만 Cook을 끄는 오버라이드가 있었음.
- **플레이어=요리사**: 씬 오버라이드(m_IsActive: 0) 제거만으로 프리팹 기본(Cook)이 복원됨 — 최소 변경.
- **AI=웨이트리스**: SC 팩에는 서빙 외형이 없어 SimplePeople 팩의 Waitress 외형(CH_Woman 메시 + Waitress 머티리얼)을 이식. 두 팩의 리그가 본 이름·순서(22개)·기본 위치까지 동일함을 실측 검증 후, AI.prefab에 CH_Waitress 자식(SMR: 웨이트리스 메시/머티리얼 + 기존 본 배열 재사용)을 추가하고 Cook을 비활성화. 프리팹 원본(Assets_Zip)은 무수정 — 프로젝트 소유 AI.prefab만 수정.

### 🕒 [2026-07-20 18:47] - 플레이어 요리사 외형 + AI 웨이트리스 외형
- **변경 목적**: 플레이어를 요리사로, 서빙 AI를 서빙하는 사람 외형으로 구분
- **수정/추가된 파일**:
  - [AI.prefab](file:///C:/mainproject/Assets/Prefabs/AI.prefab) (수정 — CH_Waitress 추가, SC_Character_Cook 비활성)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Player 인스턴스의 Cook 비활성 오버라이드 제거)
- **세부 변경점**:
  - AI.prefab: Cook의 GameObject/Transform/SkinnedMeshRenderer 블록을 템플릿으로 CH_Waitress 신설 (메시 4300134/c72c97e9…, 머티리얼 3d7b59a2…, 본 배열·루트 본은 동일 리그라 그대로)
  - Maps.unity: Player 프리팹 인스턴스의 SC_Character_Cook m_IsActive:0 오버라이드 4줄 제거

### 🕒 [2026-07-20 19:01] - 씬의 회사원 캐릭터 삭제
- **변경 목적**: 매장 안에 서 있던 기존 회사원(SimplePeople_BusinessMan_Brown) 장식 캐릭터 제거 요청
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**: Characters 그룹 아래 회사원 서브트리 전체 삭제 (Transform 36개 + GameObject + 컴포넌트, 총 86블록 2,250여 줄) — 삭제 후 잔여 참조 0건 검증 완료. AI 겹침 현상은 별개로, 프리팹 변경(Cook→Waitress)이 에디터에 반영되기 전의 과도기 표시로 진단

### 🕒 [2026-07-20 19:04] - 플레이어 겹침 진짜 원인 수정 (씬에 추가된 회사원 메시 삭제)
- **변경 목적**: Cook 복원 후에도 플레이어에 회사원 몸이 겹쳐 보이는 문제 — 씬에서 Player 인스턴스에 CH_BusinessMan 메시가 자식으로 직접 추가(m_AddedGameObjects)되어 있었고, 과거엔 Cook을 꺼서 이것만 보이게 해둔 구조였음
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**: Player 인스턴스에 추가돼 있던 CH_BusinessMan(GameObject/Transform/SkinnedMeshRenderer 3블록) 삭제 + m_AddedGameObjects 목록 비움. 잔여 참조 0건 검증. 주부 캐릭터 내부의 비활성 CH_BusinessMan 변형은 무해하여 유지

### 🕒 [2026-07-21 16:55] - 피클 초기 재고 18 → 15 조정
- **변경 목적**: 창고 피클 재고가 15개여야 하는데 씬에 18개가 배치되어 있었음 — 실제 재고와 발주 UI 숫자를 15로 통일
- **수정/추가된 파일**:
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Shelf_Bacon의 피클 3줄에서 맨 위 1개씩 총 3개 삭제, 3줄×5개=15개)
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정 — "초기 18개" 전제 주석 문구를 현행화)
- **세부 변경점**:
  - 재고 수와 발주 UI의 `창고 재고/최대` 수치는 씬 배치 오브젝트 수에서 자동 집계되므로(ShelfSlot → SupplyKiosk 집계), 씬 삭제만으로 둘 다 15로 반영됨 — 코드 로직 변경 없음
  - 묶음(5개) 진열이 3묶음 정확히 떨어져 초기 나머지 묶음(3개짜리)이 사라짐

## 📌 8단계: 취침 정산서 (하루 마감 통계 + 자동 저장 표시)

**사용자 지시 프롬프트 원문:**
> 글고 장사 끝나고 집에 들어가서 F 누르면 오늘 온 손님 수, 성공한 주문 수 , 실패한 주문 수, 매출이 fadeout된 화면에 뜨게 해줘. 아래에 이어하려면 F를 누르라는 멘트도 써주고, 다시 페이드인 되면서 아침이 되게 해줘. 주문서 느낌으로 해주면 좋고. 글고 그 상태에서 오른쪽 위에 저장중.. 이라는 글자가 뜨면서 내가 고른 슬롯에 저장도 되게 해줘.

**기술적 해결책 및 ADR 요약:**
- 통계 집계는 `DailyStats` 정적 클래스 신설 (MoneyManager와 동일한 순수 상태 저장소 패턴). 발생 지점에 훅 1줄씩: 손님 스폰(CustomerSpawner), 주문 확정(OrderManager — Completed=성공/Cancelled=실패), 결제(Customer.PayForMeal). 리셋은 하루 경계의 소유자인 TimeManager.SleepToNextDay가 수행.
- 정산서 UI는 Home_Entrance가 코드로 조립(프로젝트 UI 공통 규약, 레거시 uGUI Text). 암전 오버레이(FadeCanvas, sortingOrder 999) 위에 뜨도록 sortingOrder 1000. 정산서는 통계 리셋 "전"에 조립 → SleepToNextDay 호출 순서로 정합성 보장.
- 저장은 기존 취침 자동 저장(SleepToNextDay → SaveManager.SaveCurrentGame, 메인메뉴에서 고른 CurrentSlot 대상)을 그대로 사용 — 우상단 "저장 중..." → 1.2초 후 "슬롯 N 저장 완료" 표기만 추가. 별도 저장 로직 신설 없음.

### 🕒 [2026-07-21 17:10] - 취침 정산서 + 저장 표시 구현
- **변경 목적**: 하루 마감 후 취침 시 오늘의 영업 결과(손님·주문 성공/실패·매출)를 주문서 느낌으로 보여주고, 저장 진행을 시각적으로 안내
- **수정/추가된 파일**:
  - [DailyStats.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/DailyStats.cs) (신규, .meta 포함 — 하루 통계 정적 집계소)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 암전 위 정산서 UI 조립·F/좌클릭 대기·저장 표시, 고정 2초 암전 대기 제거)
  - [OrderManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderManager.cs) (수정 — 주문 성공/실패 집계 훅)
  - [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정 — 손님 수 집계 훅)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — 매출 집계 훅)
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정 — 취침 시 DailyStats.ResetDay)
- **세부 변경점**:
  - 취침 시퀀스: 페이드아웃 → 텔레포트 → 정산서 표시(리셋 전 통계) → SleepToNextDay(다음날 전환+자동 저장) → "저장 중..."(1.2초)→"슬롯 N 저장 완료" → F/좌클릭 대기 → 정산서 제거 → 페이드인(아침)
  - 정산서 구성: 미색 영수증 패널, "N일차 영업 정산서" 제목, 점선 구분, 손님/성공/실패/매출 4항목(매출 강조), 하단 "이어서 하려면 [F] 를 누르세요"
  - 슬롯 미배정(-1, 메인메뉴 미경유 등)이며 빈 슬롯도 없으면 "저장 실패 — 빈 슬롯 없음" 폴백 표기
  - 플레이 모드 검증 완료: 시드 통계로 정산서 렌더링·날짜 전환(1→2일차)·통계 리셋·저장 폴백 문구 확인

### 🕒 [2026-07-21 17:21] - 정산서 확대 + 인쇄 연출(한 줄씩) + 매출 카운트업
- **변경 목적**: 정산서 크기 확대, 헤더 "ZomBBistro" → "LET's HIM COOK!" 교체, 위에서부터 한 줄씩 나타나는 연출과 매출 숫자가 0부터 올라가는 연출 요청
- **수정/추가된 파일**: [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
- **세부 변경점**:
  - 패널 420×470 → 560×620, 폰트 전반 확대 (제목 30→38, 항목 22→28, 매출 26→34, 안내 18→22)
  - 정산서 요소를 전부 숨긴 채 조립하고 RevealSummaryRoutine이 0.22초 간격으로 위에서부터 한 줄씩 활성화 (영수증 인쇄 느낌)
  - 매출 줄이 나타나면 CountUpRevenueRoutine이 1초에 걸쳐 $0 → 오늘 매출로 보간 표시 후 정확한 값으로 마무리
  - 정산 행을 라벨+값을 담는 행 컨테이너(RectTransform)로 재구성 — 행 단위 표시/카운트업 대상 조회("Value")의 기준
  - 우상단 "저장 중..." → 인쇄 연출이 끝난 뒤 "슬롯 N 저장 완료"로 전환 (기존 고정 1.2초 대기 대체)
  - 플레이 모드 검증: 10개 요소 순차 활성화 완주, 최종 레이아웃·매출 값($62.5) 정상 확인

### 📌 버그 수정 4종: 튀김기 재투입 / 보관함 수납 한도 / 컵 사라짐 / 인벤 영어 이름
- **사용자 지시 프롬프트 원문**: "튀김기에 이미 튀겨진 감자는 F를 눌러도 다시 안 들어가게 하기(굽는중인 감자랑 겹쳐지는 버그가있음) / 재료 보관함에서(재료 창고 말하는거 아님) 윗 번이 두줄까지만 수납됨 / 콜라 담는중에 빈 컵 들고 음료칸에 F누르면 컵이 사라짐 / 인벤에 감튀나 콜라가 영어로 이름이 뜸 (그밖에도 영어로 뜨는 거 있으면 수정. 감자는 튀겼을 때 감자튀김으로 바뀌게 수정.) 이거 수정해줘"
- **기술적 해결책 및 ADR 요약**:
  - 튀김기/컵 버그의 공통 원인은 F키 "원위치 되돌려놓기(ReturnToOrigin)"의 오발동으로 진단. ① 가공 산출 묶음은 생성 지점(바스켓/컵 앵커)이 원위치로 기록되므로 산출물의 OriginReturnEnabled를 차단(재료통 배출물과 동일 규약), ② 설비(InteractableId) 조준 중에는 되돌려놓기를 설비 상호작용에 양보하도록 우선순위 조정
  - 보관함(IngredientBin)은 진열대 높이 제약으로 키 큰 재료(번 위, 개당 0.137m)가 두 줄 합계 약 12개에서 수납 거부되던 것을, 최대 수량(_maxCount)까지 "시각화 없는 초과 수납(_overflowCount)"으로 허용하고 꺼낼 때 초과분부터 소진하는 방식 채택 (시각 스택은 물리적 한계 유지)
  - 인벤토리 표시명은 매핑 테이블의 누락/불일치 보완 (실제 런타임 이름 전수조사 후 반영)

### 🕒 [2026-07-22 09:47] - 버그 수정 4종 (튀김기 재투입 / 보관함 수납 / 컵 사라짐 / 인벤 한글화)
- **변경 목적**: 튀겨진 감자가 F로 튀김기 바스켓에 되돌아가 가공 중 감자와 겹치는 버그, 번(위) 보관함이 두 줄(약 12개)까지만 수납되는 문제, 콜라 채우는 중 디스펜서에 빈 컵 F 시 컵이 창고 선반으로 순간이동해 사라지는 버그, 인벤토리에 영어 이름이 노출되는 문제 수정
- **수정/추가된 파일**:
  - [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정 — 산출 묶음 OriginReturnEnabled=false)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 설비 조준 시 되돌려놓기 억제 IsAimingAtStation 추가)
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — _overflowCount 초과 수납)
  - [Inventory_UI.cs](file:///C:/mainproject/Assets/Scripts/UI/Inventory_UI.cs) (수정 — 표시명 매핑 보완)
- **세부 변경점**:
  - IngredientProcessor.FinishProcessing: 산출 묶음(튀긴 감자·콜라·구운 패티·포장 감튀)의 F 원위치 복귀를 차단해 가공 슬롯 위 겹침 방지
  - Player_ItemPickup: F키 우선순위에 "설비(InteractableId) 조준 중이면 되돌려놓기 생략" 조건 추가 — 디스펜서가 가득할 때 컵이 근처 창고 선반 원위치로 되돌아가던 오동작 제거
  - IngredientBin: 두 줄이 진열대 높이까지 차면 이후 수납분은 _overflowCount로 수량만 기록(최대 25까지), 꺼낼 때 초과분부터 소진 — 외부 공급(AddStock)·초기 재고도 동일 규칙, "진열대 높이까지 가득 참" 거절 사유 제거
  - Inventory_UI 표시명 테이블: Sliced_PotatoCut→"썰린 감자", CupEmpty→"빈 컵"(사어가 된 "Cola" 항목 교체), cheese→"치즈", onion→"양파" 추가, Fried_/PotatoFried→"감자튀김"으로 변경(기존 "튀긴 감자")
  - 컴파일 오류/경고 없음 확인 (Unity 콘솔 검사)

### 📌 버그 수정 4종(2차): 트레이 아이콘 배지 / 정산서 손님 수 / 주문전표 등장 연출 / 입구 바닥 z-fighting
- **사용자 지시 프롬프트 원문**: "트레이 인벤토리에 들어갔을 때 트레이 번호 치는 부분도 같이 뜸 / 첫째날 손님 5명 오는데 6명 왔다고 뜨고, 성공 주문 5개, 실패 주문 0개라고 뜸. 손님이 왜 6명이라뜨지.. / 주문전표 띵띵띵. 나올때 좀만 천천히 나오게. / 입구 바닥에 에셋들 겹쳐서 부들부들 떨려보임. 이거도 수정해줘"
- **기술적 해결책 및 ADR 요약**:
  - 트레이 아이콘: ItemIconGenerator가 복제본을 촬영할 때 월드 스페이스 캔버스(주문 번호 배지)까지 같이 찍히던 것 — 복제본에서 Canvas 하위 오브젝트를 즉시 파괴 후 촬영하는 일반 규칙으로 해결(향후 다른 월드 UI도 자동 제외)
  - 손님 수 과다 집계: DailyStats가 정적 클래스라 메인 메뉴로 나갔다 다시 시작해도 집계가 이월(ResetOnPlay는 프로세스 시작 시 1회만) — TimeManager.Awake에서 씬 시작 시 ResetDay 호출로 세션 경계를 명확화
  - 주문전표 등장: 즉시 배치 대신 화면 오른쪽 밖 → 제자리 SmoothStep 슬라이드(0.45초). 연출 중 재정렬과의 경합은 TargetPosition/SlideOffset 분리로 해결
  - 입구 바닥 떨림: 완전히 같은 위치·메시·머티리얼로 중복 배치된 바닥 타일 4쌍(z-fighting)을 진단 스크립트로 전수 탐지 후 각 쌍의 사본 제거

### 🕒 [2026-07-22 09:57] - 버그 수정 4종 2차 (트레이 아이콘 / 정산서 집계 / 주문전표 연출 / 바닥 z-fighting)
- **변경 목적**: 인벤토리 트레이 아이콘에 주문 번호 배지가 같이 찍히는 문제, 정산서 손님 수가 실제(5명)보다 많게(6명) 표시되는 문제, 주문전표가 갑자기 나타나는 인상, 입구 바닥 타일 떨림(z-fighting) 수정
- **수정/추가된 파일**:
  - [ItemIconGenerator.cs](file:///C:/mainproject/Assets/Scripts/UI/ItemIconGenerator.cs) (수정 — 아이콘 촬영 시 월드 캔버스 제외)
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정 — Awake에서 DailyStats.ResetDay)
  - [OrderTicketUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderTicketUI.cs) (수정 — 주문서 슬라이드 인 연출)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 중복 바닥 타일 4개 삭제)
- **세부 변경점**:
  - ItemIconGenerator.RenderIcon: 촬영용 복제본에서 Canvas 하위(트레이 번호 배지 등)를 DestroyImmediate로 제거 — 아이콘에는 3D 모습만 담김
  - TimeManager.Awake: 씬 시작 시 DailyStats.ResetDay() 호출 — 메인 메뉴 재진입 후에도 이전 세션 손님/주문/매출 집계가 이월되지 않음
  - OrderTicketUI: _appearSeconds(0.45초) 필드 추가, 새 주문서가 화면 오른쪽 밖에서 SmoothStep으로 제자리에 안착. TicketView에 TargetPosition/SlideOffset을 두어 연출 중 재정렬(다른 주문서 제거)과 충돌하지 않음
  - Maps 씬: Floor 하위에서 동일 위치·메시·머티리얼로 겹친 SI_Env_Floor_03 사본 4개((4)·(5)·(6)·(7)) 삭제 후 씬 저장 — 입구 앞 바닥 z-fighting 제거, 전수 재검사로 잔여 동일 위치 쌍 0 확인
  - 컴파일 오류/경고 없음 확인 (Unity 콘솔 검사)

### 🕒 [2026-07-22 10:20] - 후속 수정 4종 (입구 바닥 잔여 z-fighting / 보관함 4줄 진열 / 주문전표 속도 / 매출 카운트업 멈칫)
- **변경 목적**: 입구 바닥 떨림이 중복 타일 삭제 후에도 남아 있던 문제(동일 평면 겹침 3종 잔존), 보관함 초과 수납분이 3번째 줄로 밀리지 않고 안 보이던 문제, 주문전표 등장이 여전히 빠른 문제, 정산서 매출 카운트업이 중간값(~$24)으로 점프 후 이어지던 문제 수정
- **수정/추가된 파일**:
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — 진열 줄 2줄 → 최대 4줄 일반화)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 카운트업 첫 프레임 스킵 + 프레임당 진행량 상한)
  - [OrderTicketUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderTicketUI.cs) (수정 — 등장 시간 0.45→0.9초)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 바닥 높이 미세 조정 + OrderTicketUI 직렬화 값 갱신)
- **세부 변경점**:
  - IngredientBin: 앞줄/뒷줄 하드코딩을 ROW_LOCAL_OFFSETS 4줄(z=-1.1/-0.72/-0.34/+0.04, 칸 콜라이더 범위 내)로 일반화 — 진열대 높이에 닿으면 손님 쪽 다음 줄로 밀려 쌓이고, 꺼낼 땐 앞줄부터 소진하며 빈 앞줄로 뒤 줄들을 당겨온다(CompactRows/MoveRowForward). 번(위) 기준 시각 진열 12개 → 약 24개
  - Home_Entrance.CountUpRevenueRoutine: 매출 줄 활성화 직후 UI 재조립/폰트 아틀라스 생성으로 첫 프레임이 길어져 값이 중간까지 점프하던 것을, 한 프레임 대기 후 시작 + 프레임당 deltaTime 상한(1/30초)으로 항상 매끄럽게 상승하도록 수정
  - OrderTicketUI._appearSeconds 기본값과 씬 직렬화 값을 0.9초로 상향
  - Maps 씬 바닥: 매장 흰 바닥(RestaurantFloor_White) +3mm, 입구 회색 타일 줄 홀수 번째 3장 -3mm(옆면 2~4cm 겹침 해소), 입구 앞 도로(Street 3) 5장을 topY 0.103으로 조정(인도 0.106/아래 도로 0.100과 각각 3mm 간격) — 입구 반경 15m 내 동일 평면(2.5mm 이내) 겹침 쌍 0 확인
  - 컴파일 오류/경고 없음 확인 (Unity 콘솔 검사)

### 🕒 [2026-07-22 10:35] - 보관함 줄 채움 방식 개선 (탑 쌓기 → 고른 분산)
- **변경 목적**: 얇은 재료(썰린 치즈 등)가 첫 줄을 유리 천장(0.85m)까지 탑처럼 다 채운 뒤에야 다음 줄로 넘어가, 사실상 "한 줄 탑"으로만 보이고 가득 찬 것처럼 수납이 거부되던 문제 수정 (플레이 모드 재현으로 치즈 25개가 전부 1줄 탑임을 확인)
- **수정/추가된 파일**: [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정)
- **세부 변경점**:
  - TryAddStockVisual: "앞줄부터 천장까지 채우고 다음 줄" 방식을 "높이 여유가 있는 줄 중 현재 가장 낮은 줄에 쌓기"로 변경 — 재료가 4줄에 고르게 순환 분산되어 진열장처럼 보인다
  - 플레이 모드 검증: 썰린 치즈 25개 입고 → 줄별 [7,6,6,6], 번(위) 25개 입고 → [6,6,6,6]+초과 1
  - 참고: 재료통 하이라키 경로는 IngredientBins/Bin_* (줄 위치는 씬 오브젝트가 아닌 IngredientBin.cs의 ROW_LOCAL_OFFSETS 상수)

### 🕒 [2026-07-22 10:42] - 보관함 채움 방식 순차형으로 확정 (앞줄 다 차면 뒷줄)
- **변경 목적**: 고른 분산(모든 줄이 한 층씩 같이 올라감) 대신 "앞줄이 진열대 높이까지 다 차면 그때 뒷줄이 쌓이기 시작"하는 순차 채움을 원하는 사용자 피드백 반영
- **수정/추가된 파일**: [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정)
- **세부 변경점**:
  - TryAddStockVisual을 "높이 여유가 있는 첫 번째 줄(앞줄 우선)에 쌓기"로 변경 — 앞줄 → 둘째 줄 → … 순서로 채워지고, 꺼낼 때는 기존대로 앞줄부터 소진 후 뒤 줄을 당겨온다
  - 컴파일 오류/경고 없음 확인

### 🕒 [2026-07-22 10:50] - 보관함 줄당 개수 한도 추가 (얇은 재료 탑 문제 해결)
- **변경 목적**: 얇은 재료(썰린 치즈 등)는 진열대 높이 한도(0.85m)에 닿지 않아 25개가 전부 앞줄 탑 하나로 쌓이고 뒷줄로 안 넘어가던 문제 — 줄당 최대 개수(_maxStackPerRow, 기본 7)를 추가해 앞줄이 7개 차면 뒷줄로 넘어가게 수정
- **수정/추가된 파일**: [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정)
- **세부 변경점**:
  - _maxStackPerRow 직렬화 필드 추가(기본 7, 인스펙터 조절 가능) — RowHasHeightRoom이 개수 한도와 높이 한도를 함께 판정
  - 플레이 모드 검증: 치즈 25개 순차 입고 → [6,0,0,0]→[7,5,0,0]→[7,7,4,0]→[7,7,7,4] (전량 시각화, 초과 없음), 번(위) → [6,6,6,6]+초과 1 (높이 한도가 먼저 적용)

### 🕒 [2026-07-22 11:05] - 보관함 채움/꺼냄을 행위자 기준 "앞줄 우선"으로 변경
- **변경 목적**: 순차 채움이 코드상 "조립대 쪽 줄"부터 고정이라, 반대편/측면에 선 플레이어에게는 뒤에서부터 차거나 다같이 쌓이는 것처럼 보이던 문제 — 실측(치즈통 줄 z=17.89~19.03, 플레이어 z=18.5)으로 시점 불일치를 확인
- **수정/추가된 파일**: [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정)
- **세부 변경점**:
  - GetRowOrder(기준 위치) 추가: 줄 순번을 행위자에게 수평으로 가까운 순으로 정렬 — 넣기(InsertFrom)와 꺼내기(TakeFrom) 모두 이 순번을 사용해, 어느 쪽에 서 있어도 "내 앞줄이 차면 뒷줄이 쌓이는" 모습이 된다
  - 택배/초기 재고 등 행위자 없는 입고는 기존처럼 조립대 쪽 줄부터
  - 줄 당겨오기(CompactRows/MoveRowForward) 제거 — 행위자 기준 앞줄 우선 규칙과 상충하고, 가까운 줄부터 넣고 빼는 구조에서는 빈 줄이 자연스럽게 다시 채워진다
  - 플레이 모드 검증: 손님 쪽에서 넣기 [0,0,0,6]→[0,0,5,7]→[0,4,7,7] (가까운 줄부터), 조립대 쪽에서 꺼내기 시 그쪽 줄부터 소진

### 🕒 [2026-07-22 11:20] - 보관함 채움 순서 고정형으로 확정 (오른쪽 줄부터, 역순 꺼냄)
- **변경 목적**: 행위자 위치 기준 "가까운 줄 우선"이 통 옆에 서면 가운데 줄부터 채워지는 등 순서를 뒤섞던 문제 — 사용자가 원하는 것은 화면(조립대 쪽) 기준 고정 순서였음
- **수정/추가된 파일**: [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정)
- **세부 변경점**:
  - 위치 기반 GetRowOrder 제거 — 넣기는 항상 첫째 줄(조립대 쪽, ROW_LOCAL_OFFSETS[0])부터 줄당 7개(또는 유리 높이) 찰 때까지, 그다음 줄로 순서대로
  - 꺼내기는 채움의 역순(나중 줄부터) — 항상 "가득 찬 줄들 + 마지막 부분 줄" 모양 유지
  - 플레이 모드 검증: 치즈 +6씩 → [6,0,0,0]→[7,5,0,0]→[7,7,4,0]→[7,7,7,3], -8 → [7,7,2,0]

### 🕒 [2026-07-22 11:35] - 보관함 줄당 개수 상향(15) + 꺼내기 앞줄 우선/당겨오기 복원
- **변경 목적**: 줄당 7개 제한이 진열대 위 공간을 많이 남겨 어색하다는 피드백으로 기본값 15로 상향, 그리고 꺼내기를 "앞줄부터 소진 + 앞줄이 비면 뒷줄을 앞으로 당겨오기"로 복원 (직전의 역순 꺼내기 제거)
- **수정/추가된 파일**: [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정)
- **세부 변경점**:
  - _maxStackPerRow 기본값 7 → 15 (인스펙터에서 통별 조절 가능, 씬에 직렬화된 값 없음 — 스크립트 기본값 적용 위해 씬 리로드로 반영 확인)
  - RemoveTopStockVisual: 앞줄(첫째 줄) 위에서부터 꺼내고 CompactRows/MoveRowForward로 빈 앞줄에 뒷줄을 당겨오는 방식 복원
  - 플레이 모드 검증: 치즈 +25 → [15,10,0,0], -16 → [9,0,0,0] (앞줄 소진 → 뒷줄 전진 → 계속 앞줄에서 소진)

### 🕒 [2026-07-22 11:45] - 보관함 줄당 개수 25개로 변경
- **변경 목적**: "한 줄에 25개씩(최대 수량 전부) 쌓이게" 요청 반영 — 줄당 개수 제한을 사실상 해제 (높이 한도만 유지)
- **수정/추가된 파일**: [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (플레이 종료 시 자동 저장 예정 — _maxStackPerRow=25 직렬화)
- **세부 변경점**:
  - _maxStackPerRow 기본값 15 → 25 — 치즈 등 얇은 재료는 25개 전부 앞줄 한 줄에 쌓이고, 번처럼 두꺼운 재료만 유리 높이 한도(6개)에서 다음 줄로 넘어간다
  - 사용자가 플레이 중이어서 실행 중 세션의 통 9개에 값을 즉시 패치했고, 플레이 종료 시 에디터 씬에도 값을 직렬화해 저장하는 1회성 콜백을 등록 (에디터 메모리의 이전 기본값 잔존 문제 방지)

### 🕒 [2026-07-22 11:55] - 정산서 인쇄 간격 0.22초 → 0.5초
- **변경 목적**: 정산서 한 줄씩 나타나는 간격을 더 여유 있게 조정해달라는 요청
- **수정/추가된 파일**: [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
- **세부 변경점**: REVEAL_INTERVAL 상수 0.22 → 0.5

### 🕒 [2026-07-22 12:00] - 택배 상자 입고 판정 거리 4m → 6m
- **변경 목적**: 배송 상자를 들고 F로 입고할 때 선반 칸과의 허용 거리를 넓혀달라는 요청
- **수정/추가된 파일**: [DeliveryBox.cs](file:///C:/mainproject/Assets/Scripts/DeliveryBox.cs) (수정)
- **세부 변경점**: UNLOAD_RANGE 상수 4 → 6

### 🕒 [2026-07-22 11:46] - 보관함 4종 통 줄당 개수 개별 설정 (치즈 패턴 적용)
- **변경 목적**: 토마토 15개·피클 20개·양상추 15개·양파 15개까지 한 줄에 쌓이고 초과분은 뒷줄로 넘어가게 해달라는 요청 — 치즈 통(줄당 10개 / 최대 50개 = 10×5줄) 설정 패턴을 참고
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Unity 에디터에서 SerializedObject로 직렬화 값 변경 후 씬 저장)
- **세부 변경점**:
  - 썰린 토마토: _maxStackPerRow 25 → 15, _maxCount 25 → 75 (15×5줄)
  - 피클: _maxStackPerRow 25 → 20, _maxCount 25 → 100 (20×5줄)
  - 양상추: _maxStackPerRow 25 → 15, _maxCount 25 → 75 (15×5줄)
  - 썰린 양파: _maxStackPerRow 25 → 15, _maxCount 25 → 75 (15×5줄)
  - 코드 변경 없음 — IngredientBin.cs의 기존 줄당 개수/높이 한도 로직이 그대로 적용되며, 두꺼운 재료는 유리 높이 한도(0.85m)에 먼저 닿으면 그 시점에 뒷줄로 넘어간다
  - 에디터가 플레이 모드 중이어서 플레이를 정지한 뒤 적용 (플레이 중 수정은 종료 시 유실되기 때문), 씬 파일 디스크 반영 확인

### 🕒 [2026-07-22 11:57] - 세트 트레이 콜라·감튀 슬롯 왼쪽 이동 + 보관함 진열 줄 5줄 → 4줄
- **변경 목적**: 세트 서빙 시 감자튀김(가운데 슬롯)과 버거(오른쪽 슬롯)가 살짝 겹쳐 보이는 문제로 콜라·감튀 슬롯을 왼쪽으로 조금 이동, 그리고 재료보관함 진열 줄을 5줄에서 4줄로 축소 요청
- **수정/추가된 파일**:
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — ROW_LOCAL_OFFSETS/_rows 5줄 → 4줄)
  - [ServingTray.prefab](file:///C:/mainproject/Assets/Assets_Used/ServingTray.prefab) (수정 — TraySlot_1 x −0.28→−0.34, TraySlot_2 x 0→−0.06)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 씬 배치 트레이 11개 전부 동일 이동 후 저장)
- **세부 변경점**:
  - 트레이 슬롯 1(콜라)·2(감튀) 앵커를 로컬 x −0.06만큼 왼쪽으로 이동 — 감튀↔버거 슬롯 간격 0.28 → 0.34, 콜라↔감튀 간격은 0.28 유지 (버거 슬롯은 그대로)
  - IngredientBin ROW_LOCAL_OFFSETS에서 손님 쪽 마지막 줄(z=+0.1) 제거해 4줄로 — 시각 진열 용량은 줄당 개수 × 4줄이 되고, 이를 넘는 재고는 기존 초과 수납(_overflowCount) 로직으로 수량만 보존된다
  - 검증: 에디터에서 트레이 11개 앵커 전수 확인(−0.34/−0.06/0.28), 프리팹 디스크 반영 확인, 리컴파일 후 콘솔 오류 없음

### 🕒 [2026-07-22 12:05] - 트레이 콜라 슬롯 추가 이동 (2개 세트 콜라·버거 겹침 해소)
- **변경 목적**: 슬롯 1·2를 동일하게 옮긴 직전 수정으로는 슬롯 간 간격(월드 0.224)이 그대로라, 버거가 가운데 슬롯에 실리는 2개 세트(콜라+버거)에서 여전히 겹침 — 실측(콜라 폭 0.19, 버거 폭 0.36, 트레이 폭 0.96) 기반으로 콜라 슬롯만 추가 이동
- **수정/추가된 파일**: [ServingTray.prefab](file:///C:/mainproject/Assets/Assets_Used/ServingTray.prefab) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 씬 트레이 11개)
- **세부 변경점**:
  - TraySlot_1(콜라) 로컬 x −0.34 → −0.41 — 콜라↔가운데 슬롯 월드 간격 0.224 → 0.28로, 필요 간격(콜라 반폭 0.095 + 버거 반폭 0.18 = 0.275)을 확보
  - 슬롯 2(감튀)·3(버거)은 유지 — 3개 세트의 감튀↔버거 간격(0.272)은 필요치(0.27) 이상임을 실측으로 확인
  - 검증: 에디터에서 트레이 11개 앵커 전수 확인(−0.41/−0.06/0.28), 프리팹 디스크 반영 확인

### 🕒 [2026-07-22 12:20] - 트레이 슬롯을 음식 종류별 지정석으로 변경 (버거 트레이 이탈 문제 근본 해결)
- **변경 목적**: 슬롯이 "빈 자리 순서대로" 배정이라 적재/조립 순서에 따라 버거가 왼쪽 끝 콜라 자리(슬롯1, x=−0.41)에 실려 트레이 밖으로 삐져나오던 문제 — 위치 조정만으로는 모든 적재 순서를 만족시킬 수 없어(간격 필요합 0.545 > 가용폭 0.5) 슬롯을 종류별 지정석으로 전환
- **수정/추가된 파일**: [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정), [ServingTray.prefab](file:///C:/mainproject/Assets/Assets_Used/ServingTray.prefab) (수정 — TraySlot_1 x −0.41 → −0.34 복원), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 씬 트레이 11개 동일 복원)
- **세부 변경점**:
  - GetPreferredSlotIndex 추가: 콜라 → 슬롯 0(왼쪽), 감자튀김 → 슬롯 1(가운데), 버거 → 마지막 슬롯(오른쪽) — 이름 접두사(_machineMenus 매핑/BURGER_NAME_PREFIX)로 판별
  - FindSlotIndexFor 추가: 지정 슬롯이 비어 있으면 그 자리, 차 있으면 기존 FindFreeSlotIndex 폴백(같은 메뉴 2개 주문에도 용량만큼 적재 유지) — TryLoadFrom과 TryReserveAssemblySlot(조립 예약)이 공용 사용
  - 지정석 도입으로 버거가 콜라 자리에 실릴 일이 없어져 TraySlot_1을 −0.34(직전 요청값)로 복원
  - 검증: 트레이 11개 앵커 전수 확인(−0.34/−0.06/0.28), 리컴파일 후 콘솔 오류 없음

### 🕒 [2026-07-22 12:40] - 트레이 슬롯 배치를 적재자 시점 기준으로 좌우 반전 (버거가 왼쪽에 보이던 문제)
- **변경 목적**: 슬롯이 트레이 로컬 좌표 기준 고정이라, 트레이를 반대 방향으로 놓거나 반대편에서 보면 "버거 오른쪽" 배치가 왼쪽으로 뒤집혀 보이던 문제 — 플레이 모드 재현으로 적재 로직 자체는 정상(버거→+0.28 슬롯)임을 확인 후, 시점 문제로 진단
- **수정/추가된 파일**: [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정), [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (수정 — 조립 예약에 actor 전달)
- **세부 변경점**:
  - ApplyViewerMirror 추가: 적재자(actor)의 오른쪽 방향과 트레이 로컬 +x의 내적이 음수면(반대편에서 보면) 슬롯 앵커 x를 기준값(_anchorBaseX, Awake 캐싱)의 부호 반전으로 배치 — 어느 쪽에서 적재하든 "콜라 왼쪽/감튀 가운데/버거 오른쪽"
  - TryLoadFrom과 TryReserveAssemblySlot(시그니처에 Actor 추가, BurgerAssembler 호출부 갱신)이 적재/조립 시작 시점에 반전을 적용 — 이미 실린 음식·조립 중 재료는 앵커의 자식이라 함께 이동
  - 플레이 모드 검증: +z 시점 적재 → 버거 +0.28/감튀 −0.06/콜라 −0.34, −z 시점(반대편) 적재 → 버거 −0.28/감튀 +0.06/콜라 +0.34 (시점 기준 동일 배치), 가득 참 폴백 tray_full 정상

### 🕒 [2026-07-22 13:00] - 시점 반전 롤백 + 트레이 콜라·감튀 순서 배정 + 가공 완성품 원위치 되돌려놓기
- **변경 목적**: 사용자 피드백 반영 3건 — ① 직전의 시점 반전(ApplyViewerMirror)은 롤백, ② 콜라·감튀는 종류별 지정석이 아니라 "먼저 실은 것이 버거 옆(가운데), 다음이 왼쪽 끝" 순서 배정으로(버거는 오른쪽 끝 지정석 유지), ③ "감튀 안 놔짐"의 실제 의미는 튀김기의 포장 감튀 원래 자리에 F로 되돌려놓기가 안 된다는 것 → 가공대 완성품 되돌려놓기 기능 추가
- **수정/추가된 파일**: [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정), [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (수정 — 예약 시그니처 원복), [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정)
- **세부 변경점**:
  - ServingTray: ApplyViewerMirror/_anchorBaseX/_mirrored 제거(롤백), FindSlotIndexFor를 "버거 → 마지막 슬롯 지정석, 그 외 → 가운데(마지막−1)부터 왼쪽 방향 순서대로, 다 차면 빈 슬롯 폴백"으로 재작성 — GetPreferredSlotIndex(콜라/감튀 지정석) 삭제
  - IngredientProcessor: TryPlaceFrom 서두에 완성품 되돌려놓기 분기 추가 — 이 가공대의 산출물 이름(IsResultName)을 든 채 가공대를 직접 조준(IsPlayerAimingAtThis)한 F면 TryRestoreResult 호출. 산출 규약 그대로 결과 선반 배열(빈 자리+점유 표시)/단일 결과 지점/슬롯 앵커(빈 바스켓+점유 표시) 순으로 되돌리고, 바운드 정렬(PlaceResultBack)과 콜라이더 복구 수행. 조준 판정 덕에 근처 트레이 적재 F를 가로채지 않으며 AI 경로는 영향 없음
  - 컴파일 오류 없음 확인 (플레이 중이라 런타임 검증은 사용자 재플레이 시점에 확인 필요)

### 🕒 [2026-07-22 13:20] - 트레이 좌우 기준을 "주방에서 바라본 방향"으로 고정
- **변경 목적**: "오른쪽=버거/가운데=먼저 둔 것/왼쪽 끝=다음 것"의 좌우 기준을 주방(홀을 바라보는 방향, 월드 +x=오른쪽)으로 확정 — Q 내려놓기가 플레이어 방향대로 회전시키므로(Player_ItemPickup.DropHeldItem) 뒤집혀 놓인 트레이에서도 기준이 유지되어야 함
- **수정/추가된 파일**: [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정)
- **세부 변경점**:
  - EnsureKitchenOrientation 추가: 트레이 로컬 +x와 월드 +x의 내적이 음수(트레이가 뒤집혀 놓임)면 슬롯 앵커 x를 기준값(_anchorBaseX, Awake 캐싱) 부호 반전으로 재배치 — 슬롯 배정(FindSlotIndexFor) 직전에 호출되며, 실린 음식은 앵커의 자식이라 함께 이동
  - 직전의 "적재자 시점 기준" 반전과 달리 주방 고정 기준이라 누가 어느 쪽에서 실어도 결과가 같다
  - 플레이 모드 검증: yaw 0 트레이 → 버거 월드 +0.22/첫 아이템 −0.05/둘째 −0.27, yaw 180 트레이 → 동일 (주방 기준 배치 유지)

### 🕒 [2026-07-22 13:30] - 주방 기준 좌우 부호 수정 (버거가 왼쪽에 보이던 문제)
- **변경 목적**: 직전 수정에서 주방 기준 오른쪽을 월드 +x로 잘못 가정 — 실제 주방 시점(스크린샷)에서는 월드 −x가 오른쪽이라 버거가 왼쪽 끝에 보였음
- **수정/추가된 파일**: [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정)
- **세부 변경점**:
  - EnsureKitchenOrientation의 반전 조건 부호 반전(dot > 0이면 반전) — 버거 슬롯(로컬 +x)이 항상 월드 −x(주방 기준 오른쪽)를 향하게 됨
  - 플레이 모드 검증: 정방향/역방향 트레이 모두 버거 월드 −0.22(오른쪽)/첫 아이템 +0.05(가운데)/둘째 +0.27(왼쪽)

### 🕒 [2026-07-22 13:45] - F9 배속을 시계 전용에서 월드 전체 배속(Time.timeScale)으로 변경
- **변경 목적**: F9가 게임 시계만 빨리 돌리던 것을, 손님 이동·인내심·차량·조리(굽기/튀기기/썰기) 등 월드 전체가 함께 빨라지게 해달라는 요청
- **수정/추가된 파일**: [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — _debugFastMultiplier 50 → 5)
- **세부 변경점**:
  - F9 홀드 시 hoursPerSecond 곱하기 대신 Time.timeScale = _debugFastMultiplier 적용 — deltaTime/물리 기반의 모든 시스템(시계 포함)이 같은 배율로 빨라진다. 키를 떼면 1배 복원
  - 배속 처리를 Closed 조기 반환보다 앞으로 이동 (마감 단계에서 키를 떼도 복원되도록), OnDestroy에서 timeScale=1 복원 (배속 중 씬 전환 방어)
  - 배율 50 → 5로 하향 (timeScale 50은 물리/이동 불안정) — 인스펙터에서 조절 가능, 씬 직렬화 값도 5로 갱신
  - 참고: 월드 전체 배속이라 플레이어 이동도 함께 빨라진다 (분리하려면 시스템별 개별 시간 축이 필요해 디버그 용도상 전체 배속으로 결정)

### 🕒 [2026-07-22 13:55] - F7 "시계 전용 배속" 키 추가 (F9 월드 배속과 분리)
- **변경 목적**: F9는 월드 전체 배속으로 두고, 기존처럼 게임 시계만 빨리 돌리는 키를 F7로 분리해달라는 요청
- **수정/추가된 파일**: [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정), [MoneyHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyHudUI.cs) (수정 — 테스트 키 배치 주석 갱신)
- **세부 변경점**:
  - _debugClockFastKey(F7)/_debugClockFastMultiplier(50) 직렬화 필드 추가 — F7 홀드 시 hoursPerSecond에만 배율 적용(기존 F9 방식), 월드는 정상 속도
  - 테스트 키 배치: F7 시계만 배속(50×) / F8 즉시 오픈 / F9 월드 전체 배속(5×, timeScale) / F10 돈 추가

### 🕒 [2026-07-22 14:05] - 월드 경계 벽 높이 12m → 40m
- **변경 목적**: 차량 충돌로 플레이어가 위로 튕겨 경계 벽(높이 12m)을 넘어가 맵 밖으로 떨어지면 복귀 불가 — 벽을 넘지 못하게 높이 상향
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — Boundaries/Wall_North·South·East·West)
- **세부 변경점**: 경계 벽 4면의 BoxCollider를 바닥(y=0)은 유지한 채 높이 40m로 확장 (기존 y 0~12 → 0~40, 보이지 않는 콜라이더라 시각/성능 영향 없음)

## 📌 9단계: 아이콘 조명 고정 + 일자별 주문번호 + 마감 손님 동선 + 자정 노숙 쓰러짐

**사용자 지시 프롬프트 원문:**
> 저녁에 재료 보관함에서 재료 꺼낼 때 재료에 그림자 져서 보이는 색이 짙어지면, 인벤토리에도 재료 색이 어둡게 뜸. 보일땐 어둡게 보여도 인벤토리에 들어와서는 항상 재료 색이 같도록 수정. / 다음날 주문이 1부터 시작하는게 아니라 6부터 시작함. 주문 번호는 날끼리 독립적으로 되게 수정. / 주문 마감 시간 이후 들어온 손님은 자동으로 나가게 수정. / 18시 이후로도 시간 흐르게 하고, 24시까지 플레이어가 집에 들어가지 않으면 길가에서 쓰러지며 화면 페이드아웃, 그리고 주문전표 뜨게하기. (18→24시는 현실 5분)

**기술적 해결책 및 ADR 요약:**
1. **아이콘 조명 정규화**: ItemIconGenerator가 씬 조명 그대로 촬영해 저녁(태양광·ambientIntensity 감쇠) 픽업 아이콘이 어둡게 캐싱되던 문제. Render() 동기 호출 특성을 이용해 촬영 순간만 씬 라이트 전체 off + 전용 Directional Light(고정 각도, intensity 1) + ambientIntensity 1로 교체 후 즉시 원상복구(DestroyImmediate) — 시간대와 무관한 결정적 촬영 환경.
2. **주문번호 일자 독립**: OrderManager가 TimeManager.DayStarted 구독 → _nextOrderNumber=1 리셋 (관찰자 패턴, 기존 이벤트 재사용).
3. **마감 손님 동선**: 17:30 ForceLeave 자체는 정상이나 BeginLeaving이 퇴장 경로를 항상 정문 경유지 맨 안쪽부터 역주행시켜, 아직 길가에 있던 손님이 매장 안까지 들어갔다 나오는 것처럼 보였음 → `_doorIndex = Min(진입 진행도, Length) - 1`로 지나온 경유지까지만 되짚게 수정.
4. **자정 노숙 쓰러짐**: TimeManager Closed 단계에서 시계 정지를 해제하고 18→24시 진행(_closedRealMinutes, 기본 5분), 24:00에 MidnightReached 1회 발행. Home_Entrance가 구독해 쓰러짐 연출(CameraRig 일시 off + 카메라 롤 75° 가속 기울기 + 페이드아웃) 후 잔여 주문 취소(오늘 실패 집계에 포함되도록 정산서 조립 전 취소) → SleepToNextDay(force)로 CanSleep 검사 우회 → 기존 정산서 인쇄 연출 그대로 재사용.

### 🕒 [2026-07-23 14:15] - 아이콘 조명 고정 + 일자별 주문번호 + 마감 손님 동선 + 자정 노숙 쓰러짐
- **변경 목적**: 저녁 픽업 시 인벤토리 아이콘이 어둡게 찍히는 문제, 다음날 주문번호 이월, 마감 후 손님이 매장에 들어왔다 나가는 동선, 18시 이후 시간 정지(자정 귀가 실패 페널티 부재) 수정
- **수정/추가된 파일**:
  - [ItemIconGenerator.cs](file:///C:/mainproject/Assets/Scripts/UI/ItemIconGenerator.cs) (수정)
  - [OrderManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderManager.cs) (수정)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정)
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
- **세부 변경점**:
  - ItemIconGenerator.RenderIcon: 촬영 구간에서 씬 라이트 비활성화→스튜디오 조명/주변광 고정→촬영→원상복구
  - OrderManager: Start/OnDestroy에서 DayStarted 구독/해제, 새 아침마다 번호표 1번 리셋
  - Customer.BeginLeaving: 퇴장 시 정문 경유지 역주행 시작점을 "지나온 곳까지"로 제한
  - TimeManager: MIDNIGHT_HOUR(24)·_closedRealMinutes(5분)·MidnightReached 이벤트·UpdateClosedClock 추가, SleepToNextDay(bool force) 오버로드(자정 강제 취침), 취침 시 _midnightNotified 리셋
  - Home_Entrance: EnterHomeRoutine을 공통 루틴(SleepAndSummaryRoutine)으로 분리, CollapseRoutine/CollapseFadeRoutine(카메라 기울기+페이드) 추가, 강제 취침 시 잔여 주문 취소 후 정산서 표시

### 🕒 [2026-07-23 14:25] - 트레이 슬롯 앵커(TraySlot_1/2) x +0.05 이동
- **변경 목적**: 트레이 위 사이드(감튀/콜라)와 버거 간 겹침 완화를 위한 슬롯 간격 조정 (사용자 지시값)
- **수정/추가된 파일**:
  - [ServingTray.prefab](file:///C:/mainproject/Assets/Assets_Used/ServingTray.prefab) (수정 — TraySlot_1 x -0.34→-0.29, TraySlot_2 x -0.06→-0.01)
  - [ServeMode.unity](file:///C:/mainproject/Assets/Scene/ServeMode.unity) (수정 — 트레이 3개 동일 조정)
  - Maps.unity (에디터에 열린 채 미저장 변경이 있어 파일 직접 수정 대신 에디터 내 오브젝트 값 변경으로 적용 — 씬 저장 필요, 트레이 11개 전부 TraySlot_1/2 x +0.05)
- **세부 변경점**:
  - Maps 씬 트레이 중 일부(ServingTray_1/4/5/7/8)는 기준값(-0.34/-0.06)과 다른 값이었음(수동 조정 추정) — 요청대로 현재 값 기준 일괄 +0.05 적용
  - 3번(감튀 F 되돌려놓기) 버그의 실제 대상은 튀김기가 아닌 히터로 확인 — 포장 완료 감튀가 놓이는 앵커는 SI_Prop_FriesHeater_01 (1)의 자식 ResultSlot_1(x 0.52)/ResultSlot_2(x 0.26), 코드상 _resultAnchors 배열이 단일 ResultAnchor보다 우선 사용됨

### 🕒 [2026-07-23 14:35] - 트레이 슬롯 방향 정정: TraySlot_1/2 x -0.1 (버거 반대쪽으로)
- **변경 목적**: 직전 +0.05 조정이 버거 지정석(TraySlot_3, x=+0.28) 쪽으로 사이드를 이동시켜 겹침이 오히려 심해짐 — 방향을 정정해 버거↔콜라 간격을 벌림 (기준 트레이 최종값: TraySlot_1 = -0.39, TraySlot_2 = -0.11)
- **수정/추가된 파일**:
  - [ServingTray.prefab](file:///C:/mainproject/Assets/Assets_Used/ServingTray.prefab) (수정)
  - [ServeMode.unity](file:///C:/mainproject/Assets/Scene/ServeMode.unity) (수정 — 트레이 3개)
  - Maps.unity (에디터 내 변경 — 트레이 11개 전부 x -0.1, 씬 저장 필요)
- **세부 변경점**:
  - 버거↔가운데 칸 간격: 기존 0.34 → 0.39 (로컬), 월드 기준 약 0.31m
  - 수동 조정된 트레이(ServingTray_1/4/5/7/8)는 각자 현재 값 기준 -0.1 일괄 적용 — 개별 확인 권장

### 🕒 [2026-07-23 14:42] - TrayStation 스택 트레이 11개 슬롯 x 표준값 통일
- **변경 목적**: ServingTray_1/4/5/7/8의 슬롯 x가 제각각(과거 실험/버그 잔재, Tray_8은 (0.47,-0.11,-0.53)로 뒤틀림)이라 일괄 이동 시 감튀가 트레이 밖으로 나갈 위험 — 전 트레이를 표준값으로 통일
- **수정/추가된 파일**: Maps.unity (에디터 내 변경 — 씬 저장 필요)
- **세부 변경점**:
  - TrayStation 자식 ServingTray_1~11 전부 TraySlot_1=-0.39 / TraySlot_2=-0.11 / TraySlot_3=+0.28로 설정 (교정된 슬롯 8개)
  - 프리팹·ServeMode.unity는 직전 커밋 값과 동일 규격이므로 추가 변경 없음

### 🕒 [2026-07-23 14:55] - 다중 메시 재료(베이컨) 정렬 버그 수정 — 합산 바운드 정렬로 통일
- **변경 목적**: 베이컨 버거에서 베이컨이 왼쪽으로 삐져나오는 문제 — 배치/적층 정렬이 GetComponentInChildren<Renderer>(첫 렌더러 1개)의 바운드로 중심을 잡아, 스트립 2개로 구성된 베이컨은 한쪽 스트립만 중앙에 오고 나머지가 삐져나갔음
- **수정/추가된 파일**:
  - [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정 — 공용 정적 헬퍼 TryGetCombinedBounds 추가)
  - [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (수정 — AlignToStackTop)
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정 — AlignToAnchor)
  - [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정 — AlignPlacedItemToSurface / PlaceResultBack / FinishProcessing 조각 적층)
- **세부 변경점**:
  - 모든 배치·적층 정렬 지점을 "모든 렌더러 합산 바운드(Encapsulate)" 기준으로 통일 (DRY — PickupableItem.TryGetCombinedBounds 재사용)
  - 조립 스택 꼭대기 높이(baseY) 판정도 합산 바운드의 max.y로 교체 — 다중 메시 층 위에 쌓을 때 높이 오차 방지

### 🕒 [2026-07-23 15:00] - 식탁 트레이 배치 거리 _tableDistance 0.75 → 0.82
- **변경 목적**: 서빙 시 트레이가 식탁 가장자리에 걸쳐 삐져나오는 문제 — 손님 기준 배치 거리를 늘려 식탁 안쪽으로 이동
- **수정/추가된 파일**:
  - [ServingTray.prefab](file:///C:/mainproject/Assets/Assets_Used/ServingTray.prefab) (수정)
  - [ServeMode.unity](file:///C:/mainproject/Assets/Scene/ServeMode.unity) (수정 — 트레이 3개)
  - Maps.unity (에디터 내 SerializedObject로 트레이 11개 적용 — 씬 저장 필요)
- **세부 변경점**: ServingTray._tableDistance 0.75 → 0.82 (PlaceTrayOnTable이 손님 위치 + forward × 이 값 지점에 트레이 중심을 놓음)

### 🕒 [2026-07-23 15:10] - IngredientProcessor 합산 바운드 정렬 롤백
- **변경 목적**: 도마에서 감자 하나로 썰은감자가 두 개 나오는 듯한 현상 제보 — 직전 다중 메시 정렬 변경 중 가공대(IngredientProcessor) 3곳(배치/되돌려놓기/산출 적층)을 원래 첫 렌더러 기준 코드로 롤백 (베이컨 버거 조립 수정은 BurgerAssembler 소관이라 유지)
- **수정/추가된 파일**: [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정 — 원복)
- **세부 변경점**: AlignPlacedItemToSurface / PlaceResultBack / FinishProcessing 조각 적층을 GetComponentInChildren<Renderer> 기준 원래 코드로 복원. PickupableItem.TryGetCombinedBounds와 BurgerAssembler/ServingTray 적용처는 유지

### 🕒 [2026-07-23 15:20] - 완성품 되돌려놓기 조준 판정 개선 (빈 자리 조준 허용)
- **변경 목적**: 감튀를 F로 꺼낸 뒤 같은 자리(빈 슬롯)를 조준하고 F를 눌러도 되돌아가지 않고, 에임을 내려 기계 본체를 맞춰야만 되돌아가는 문제 — 빈 자리를 조준하면 레이가 기계 뒤 카운터에 맞아 "기계 조준" 판정이 실패했음
- **수정/추가된 파일**: [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정)
- **세부 변경점**:
  - IsPlayerAimingAtThis → IsAimedForRestore로 교체: 기계 본체 조준 외에 "조준 지점이 슬롯/산출 앵커 수평 0.5m 이내"도 되돌려놓기로 인정
  - 서빙 트레이를 조준 중이면 거짓 반환 — 트레이 적재 F를 가로채지 않음, AI 경로(조준 없음)도 거짓

### 🕒 [2026-07-23 15:35] - 되돌려놓기 보조 판정을 히터 전용으로 축소 + 진단 로그
- **변경 목적**: "빈 자리 조준 허용" 보조 판정이 모든 가공대에 적용되던 것을 사용자 요청으로 결과 선반(_resultAnchors) 보유 기계(감튀 히터)로만 한정 — 도마/그릴/튀김기는 기존 "본체 직접 조준" 동작 유지. 여전히 재현된다는 제보에 대비해 실패 시 조준 지점을 남기는 진단 로그 추가
- **수정/추가된 파일**: [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정)
- **세부 변경점**:
  - IsAimedForRestore: 슬롯 앵커(바스켓) 거리 판정 제거, 결과 선반 앵커 수평 0.35m 이내만 보조 인정
  - TryPlaceFrom: 완성품을 든 채 되돌려놓기 판정 실패 시 aimPoint/아이템명 Debug.Log (원인 추적용)
- **참고**: 씬 확인 결과 히터 ResultSlot이 5개로 확장되어 있음(사용자 직접 수정 반영) — 코드는 배열 크기를 따르므로 그대로 동작

### 🕒 [2026-07-23 15:55] - 가공대 F 이중 처리 수정 (실행 순서 200 + 줍기 양보)
- **변경 목적**: 히터 되돌려놓기가 "실행은 되지만 같은 F로 줍기 시스템이 방금 놓은 감튀를 즉시 도로 집어" 제자리(깜빡임)처럼 보이던 문제 + "포장 감튀 조준 F에 손의 튀긴 감튀 투입과 포장 감튀 줍기가 동시 실행"되던 이중 처리 버그 — 근본 원인은 IngredientProcessor가 실행 순서 0(기본)이라 Player_ItemPickup(150)보다 먼저 같은 프레임의 F를 처리하는 것
- **수정/추가된 파일**: [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs) (수정)
- **세부 변경점**:
  - [DefaultExecutionOrder(200)] 부여 — Player_ItemPickup(150)이 F를 먼저 처리한 뒤 동작 (ServingTray/BurgerAssembler와 동일 규약)
  - F 키다운 처리부에 CurrentPickupCandidate 양보 가드 추가 — 같은 F가 줍기로 소비됐으면 투입/되돌려놓기/포장을 수행하지 않음
  - 콘솔 진단으로 되돌려놓기 조준 판정(IsAimedForRestore)은 정상 통과 확인 — 범위 확장 불필요

## 📌 12단계: 재료통 진열 순서 정렬 + 레시피 북 재료 표기 순서 통일

**사용자 지시 프롬프트 원문**
> 그리고 지금 재료보관함 순서가 좀 들쭉날쭉이라서 번(아래), 번(위), 구운패티, 구운 베이컨, 양상추, 썰린 양파, 피클, 썰린토마토, 썰린 치즈 순으로 정렬로 바꿔줘. 다른 설정은 건드리지 말고 순서랑 위치만 바꿔줘. 그리고 레시피북에 적혀있는 재료들 순서도 내가 방금 말한 저 순서대로 써줘. 대신 번만 양쪽끝으로 두고. (ex. 번(아래) + 재료1 + 재료2 + 번(위))
>
> (표기 방식 확인에 대한 답) 어차피 플레이어가 쌓는건 맘대로고 플레이가 그냥 보기 쉽게 헷갈리지 않게 하는게 목표라서 그냥 텍스트 내용만 바꿔줘

**기술적 해결책 및 아키텍처 의사결정(ADR)**
- **문제**: 재료통 9칸의 x 배치가 가공 재료/번이 뒤섞인 임의 순서였고, 레시피 북 표기 순서(= MenuItemData.ingredients 저장 순서)와도 무관해 플레이어가 대조하기 어려웠다.
- **핵심 관찰**: `BurgerAssembler.MatchesFillings`는 "번 아래/위 규격만 필수, 속재료는 종류·개수만 비교(순서 무시)" 규약이다. 따라서 표기 순서는 **게임 판정과 완전히 분리된 표현 계층(presentation layer) 문제**로 취급할 수 있다.
- **ADR-1 (표기 정렬 위치)**: 데이터(ScriptableObject `ingredients`) 재정렬 대신 **표시 시점 정렬**을 채택. 사용자가 "텍스트 내용만" 요구했고, 데이터를 건드리면 `ServingCounterManager.BuildAssembledBurger`가 만드는 시연용 버거의 실제 적층 비주얼까지 바뀌는 부수효과가 있다. 표시 계층에 국한해 변경 영향 범위를 최소화(관심사 분리).
- **ADR-2 (정렬 기준의 단일화)**: 정렬 키를 `RecipeBoard.DISPLAY_ORDER` 상수 배열 하나로 두고 `BuildIngredientLine`에서만 적용. 이 함수는 벽 안내판(RecipeBoard)과 레시피 북(RecipeBookUI)이 공유하므로 두 표시처가 자동으로 동일 규약을 따른다(DRY).
- **ADR-3 (원본 불변성)**: `menu.ingredients`를 in-place 정렬하면 런타임에 ScriptableObject 에셋이 더럽혀진다(에디터에서 실제 디스크 반영 위험). `ToArray()` 복사본을 정렬해 원본 불변성 보장.
- **자료구조**: 재료 9종의 소규모 고정 집합이라 Dictionary 대신 배열 + `Array.IndexOf` 선형 탐색(O(9)) 채택 — 해시 오버헤드가 더 크고, 메뉴당 정렬은 책을 열 때 1회뿐이라 O(n log n × 9)로 무시 가능.
- **씬 변경**: 재료통은 프리팹이 아닌 씬 인스턴스라 `Undo.RecordObject` 기반 에디터 스크립트로 `localPosition.x`만 일괄 갱신(y·z·회전·스케일·인스펙터 설정 전부 불변).

### 🕒 [2026-07-29 16:54] - 재료통 진열 순서 정렬 + 레시피 북 재료 표기 순서 통일
- **변경 목적**: 재료통 배치가 들쭉날쭉해 플레이어가 재료를 찾기 어렵고, 레시피 북의 재료 나열 순서와도 일치하지 않아 대조 부담이 컸음. 진열 순서와 표기 순서를 하나의 규약으로 통일해 인지 부하를 낮춤
- **수정/추가된 파일**:
  - [RecipeBoard.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBoard.cs) (수정)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 에디터에서 재료통 9개 localPosition.x 갱신, **씬 저장 필요**)
- **세부 변경점**:
  - `RecipeBoard.DISPLAY_ORDER` 신설 — 번(아래) → 패티 → 베이컨 → 양상추 → 양파 → 피클 → 토마토 → 치즈 → 번(위). 번이 양 끝에 고정되고 속재료가 재료통 진열 순서(왼→오)를 그대로 따름
  - `RecipeBoard.GetDisplayRank(IngredientType)` 신설 — DISPLAY_ORDER 미등록 재료는 맨 뒤로 밀어 표기 누락 방지(방어적 처리)
  - `RecipeBoard.BuildIngredientLine` — `menu.ingredients` 복사본을 DISPLAY_ORDER 기준으로 정렬 후 문자열 조립. SO 원본 데이터는 불변
  - 실측 결과 6종 중 **올인원버거만** 표기 변화: `패티+치즈+토마토+양상추+양파+피클` → `패티+양상추+양파+피클+토마토+치즈`. 나머지 5종은 이미 규약과 일치해 표기 동일
  - Maps.unity 재료통 x좌표 재배치 (0.75 간격, 좌→우): 번(아래) -3.00 / 번(위) -2.25 / 구운 패티 -1.50 / 구운 베이컨 -0.75 / 양상추 0.00 / 썰린 양파 0.75 / 피클 1.50 / 썰린 토마토 2.25 / 썰린 치즈 3.00
- **미적용 (별도 진행 대기)**: 레시피 북을 픽셀아트 책 스프라이트(alonix.itch.io/book-ui) 기반 UI로 교체 — 스프라이트 임포트 후 진행 예정

### 🕒 [2026-07-29 17:45] - 레시피 북 외형을 스프링 제본 요리 노트로 재설계
- **변경 목적**: 기존 레시피 북이 갈색/크림색 사각형 2개뿐인 밋밋한 형태였음. 처음엔 픽셀아트 장정본(금속 프레임 + 가죽 + 양피지) 레퍼런스를 따라 만들었으나, 완성 화면이 "이집트 고문서"처럼 읽혀 요리책 정체성과 어긋난다는 피드백. 누런 양피지·금속 장정을 걷어내고 **스프링 제본 요리 노트** 컨셉으로 전면 재설계
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - 외부 스프라이트 에셋을 쓰지 않고 **UI Image 사각형 레이어 합성**으로 책을 조립 — 아트 리소스 의존성 및 라이선스 이슈 없음
  - 레이어 순서(바깥→안): 윤곽선(8px) → 표지 짙은 테두리(18px) → 표지 본색 → 페이지 그늘(40px) → 크림색 종이
  - 팔레트 전환: 양피지(0.91,0.78,0.56) → 크림 종이(0.97,0.94,0.89), 가죽 갈색 → 따뜻한 빨강 표지, 푸른 금속 → 제거
  - 제본 표현 교체: 보라 책등 장식 → **스프링 링**(짙은 홈 + 금속 링 + 하단 음영, 페이지 높이에 맞춰 개수 자동 산출)
  - 모서리 L자 금속판·리벳·걸쇠 전량 제거 (고문서 인상의 주원인)
  - 책갈피: 좌우 대칭 2개(책상 다리처럼 보임) → **오른쪽 1가닥 머스타드 리본**
  - `CreatePageRule` 헬퍼 신설 — 제목 아래 구분선 + 메뉴 줄마다 괘선을 그어 레시피 목록 가독성 확보
  - 책 크기 1700×760 → **1800×900**(2:1). 페이지 실효 크기 **822×804** — 기존 814보다 넓어 긴 레시피의 글자 축소 없음
- **검증 방법**: 에디터에서 리플렉션으로 `OpenBook()`을 호출하고 전용 카메라 + RenderTexture로 캡처해 실제 렌더링 결과를 확인(플레이 모드 진입 없이). 초안이 레퍼런스와 다르다는 것을 이 캡처로 확인 후 2회 재설계
- **알려진 제약**: 사각형 합성 방식이라 손그림 픽셀 질감(찢어진 종이 가장자리, 도트 음영)은 재현 불가

## 📌 13단계: 레시피 북 여닫기 연출(책 펼침/덮힘) + ESC 패널 중 Tab 차단

**사용자 지시 프롬프트 원문**
> 어제 레시피북 수정 하던거 혹시 탭 눌렀을 때 책 펼쳐지는 것처럼 할 수 있어? 다시 탭 눌러서 닫으면 책 덮이는 것처럼도. 그리고 ESC 패널 킨 상태에선 탭 못 누르게 해줘.
>
> (ESC 처리 방식 확인에 대한 답) 책을 자동으로 덮는다

**기술적 해결책 및 아키텍처 의사결정(ADR)**
- **문제**: 레시피 북이 Tab 입력에 캔버스를 즉시 생성/파기하는 이산적(discrete) 토글이라 화면에 팝 하고 나타났다 사라졌다. 또 ESC 설정창이 떠 있어도 Tab이 그대로 먹혀 두 UI가 겹칠 수 있었다.
- **ADR-1 (회전 대신 스케일)**: "책이 펼쳐진다"의 직관적 구현은 페이지의 Y축 회전(90°→0°)이지만, 이 캔버스는 `RenderMode.ScreenSpaceOverlay`다. **오버레이 캔버스는 원근 투영이 없어** Y축 회전을 걸면 종이가 넘어오는 깊이감 없이 가로로 눌린 모양만 나온다 — 즉 결과는 가로 스케일과 동일한데 코드만 복잡해진다. 원근을 살리려면 `ScreenSpaceCamera` + 카메라 참조로 전환해야 하는데, 이는 sortingOrder 15로 HUD 계층 사이에 끼워둔 기존 렌더 규약을 흔들어 요청 범위를 초과. 따라서 **제본 홈(가운데)을 축으로 하는 좌우 스케일**로 펼침을 표현.
- **ADR-2 (진행도 기반 단일 코루틴)**: 열기/닫기 코루틴을 따로 두지 않고 `_openProgress`(0=덮힘, 1=펼침) 상태 변수 하나 + 코루틴 하나로 통합. 애니메이션 도중 Tab이 재입력되면 코루틴을 멈추고 **현재 진행도에서 역방향 보간**한다(`Mathf.MoveTowards`). 열기/닫기를 별개 상태로 두면 연타 시 진행도가 0으로 리셋돼 화면이 튀는 문제가 생긴다.
- **ADR-3 (조립과 연출의 책임 분리, SRP)**: 기존 `OpenBook()`을 `BuildBook()`으로 개명해 **캔버스 조립만** 담당시키고, 표시 상태 전환은 `SetBookOpen()` / `AnimateBook()`가 담당. 덮는 연출이 진행 중일 때 다시 열면 캔버스를 재조립하지 않고 살아 있는 인스턴스를 되돌려 쓴다(불필요한 GameObject 생성·파기 방지).
- **ADR-4 (ESC 게이팅의 소유권)**: 차단 로직을 `InGameSettingsController`(설정창 측)가 아니라 `RecipeBookUI`(입력 소비자 측)에 둔다. 설정창은 자신을 여는 책임만 지고, "누가 나 때문에 막혀야 하는지"를 알 필요가 없다 — 의존성 방향을 단방향으로 유지. `settingsPopup`이 이미 public 필드라 설정창 파일은 무수정.
- **성능(규칙 3-1 준수)**: `InGameSettingsController` 참조는 `Start()`에서 `FindFirstObjectByType`로 1회 캐싱. `Update()`에서는 캐시된 참조의 `activeSelf` 불리언만 읽는다.
- **시간 기준**: `Time.deltaTime`이 아니라 `Time.unscaledDeltaTime` 사용 — 향후 설정창이 `timeScale=0`으로 일시정지를 걸어도 UI 연출은 정상 재생되어야 한다(방어적 설계).

### 🕒 [2026-07-30 13:40] - 레시피 북 펼침/덮힘 애니메이션 + ESC 설정창 중 Tab 입력 차단
- **변경 목적**: Tab 토글이 즉시 생성/파기라 팝 하고 나타나 이질감이 컸음. 실제 책을 펼치고 덮는 연출을 넣어 몰입감을 높이고, ESC 설정창과 레시피 북이 동시에 뜨는 UI 충돌을 제거
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - 여닫기 연출 파라미터 신설: `ANIM_DURATION` 0.22초, `FOLDED_SCALE_X` 0.02, `FOLDED_SCALE_Y` 0.88
  - `SetBookOpen(bool)` 신설 — 논리 상태(`_isOpen`) 전환 + 캔버스 조립 여부 판단 + 연출 코루틴 재시작을 담당
  - `AnimateBook(bool)` 코루틴 신설 — `Mathf.MoveTowards`로 현재 진행도에서 목표까지 보간, 덮기 완료 시점에 캔버스 파기 및 십자 에임 복구
  - `ApplyOpenProgress(float)` 신설 — easeOutCubic(`1-(1-t)³`) 적용해 표지 `localScale`(가로 0.02→1, 세로 0.88→1)과 `CanvasGroup.alpha`(전반 50% 구간에서 선행 페이드) 반영
  - `OpenBook()` → `BuildBook()` 개명 (조립 전용으로 책임 축소). 조립 직후 진행도 0을 적용해 덮인 상태에서 연출 시작
  - `CloseBook()` 제거 — 파기 책임이 `AnimateBook` 종료부로 이동
  - 캔버스 루트에 `CanvasGroup` 추가, 표지 RectTransform을 `_cover`로 캐싱(스케일 기준 축)
  - `IsSettingsOpen()` 신설 — `InGameSettingsController.settingsPopup.activeSelf` 확인. 설정창이 없는 씬에서는 항상 false 반환(null 방어)
  - `Update()` 진입부 게이팅: 설정창이 열려 있으면 Tab 입력을 읽지 않고 즉시 return. 이때 책이 펼쳐진 상태라면 덮기 연출을 자동 재생해 설정창 뒤에 남는 문제 차단
  - 십자 에임 타이밍: 펼침 시작 시 숨김, 덮기 **완료** 시 복구 (기존 동작 유지)
- **검증**: `validate_script`(standard) 결과 error 0, Unity 스크립트 컴파일 후 콘솔 error 0건. 플레이 모드 실제 연출 확인은 미수행

## 📌 14단계: 레시피 북 펼침 축 재설계 + 귀가 셔터 연출(효과음 동기) + 노숙 도난 페널티

**사용자 지시 프롬프트 원문**
> 내가 생각하던거랑 달라 가운데서 쫙 팔쳐지는거나 아니면 오른쪽에서 왼쪽으로 책이 딱 펼쳐지는 느낌을 생각했던거였어 그리고 지금 집 들어갈때 페이드아웃 되고 주문전표 나오는거 장사 끝난 후에 셔터 내리는 것처럼 해줘. 위에서 아래로 까만게 쿠쿵 하고 내려오게?
>
> (펼침 축 선택에 대한 답) 오른쪽에서 왼쪽으로 딱 / (아침 전환에 대한 답) 셔터를 다시 올린다
>
> soundreality-door-closing-2-455060.mp3 — 셔터 내릴 때 이 오디오 클립 에셋도 넣자. 저 쾅 소리에 타이밍 맞게 해줘. 그리고 쓰러지면 돈 10%잃게 해줘. 근데 반올림해서 자연수 만큼만.
>
> (수정) 15%로 수정하자. UI 추가 하고 / 노숙중 도난 말고 도난으로 해줘

**기술적 해결책 및 아키텍처 의사결정(ADR)**
- **13단계 연출 실패 원인 진단**: 13단계에서 넣은 펼침 연출은 실제로 중앙 기준 좌우 스케일이었으나 사용자가 "펼쳐짐"으로 인지하지 못했다. 원인 2가지 — (1) 세로 배율(0.88→1)과 알파 페이드(0→1)를 함께 걸어 **"팝업 등장" 트윈 문법**이 되었다. 실제 책은 펼칠 때 높이가 변하거나 투명해지지 않는다. (2) 시작 가로 배율 0.02는 폭 36px 띠에 책 전체를 압축해 "덮인 책"이 아니라 "찌그러진 축소판"으로 읽혔다. 닫힌 책의 폭은 펼친 폭의 절반(한 페이지 926px)이어야 한다. **교훈: 물리적 동작(unfold)에 UI 등장 효과(fade/pop)를 섞으면 물리성이 사라진다.**
- **ADR-1 (pivot 이동으로 축 전환)**: 계층 재구성 없이 `Cover`의 pivot을 (0.5,0.5)→(1.0,0.5)로 옮기고 `anchoredPosition`을 (BOOK_WIDTH×0.5, 0)으로 보정. **자식 레이어는 무수정** — RectTransform의 anchor는 부모 rect 내부의 비율 좌표이므로 부모 pivot과 독립적이다. pivot.x=1이면 부모 로컬 rect가 x∈[-1800,0]으로 잡히고 anchor 0.5인 자식이 자동으로 책 중앙(-900)에 놓인다. 좌우 페이지를 별도 그룹으로 묶는 계층 리팩터링(수십 줄) 대신 2줄로 축을 전환.
- **ADR-2 (알파의 역할 축소)**: 알파를 완전히 제거하면 덮기 완료 순간 반쪽 폭 책이 한 프레임 남았다 파기되며 팝이 생긴다. 앞 15% 구간(0.033초)에만 페이드를 남겨 팝만 제거하고, 실제 펼침 구간(15~100%)은 완전 불투명으로 유지 — 물리성과 깔끔한 소멸을 동시에 확보.
- **ADR-3 (셔터: 오버슈트 방향 반전)**: 낙하 후 아래로 더 내려가는 통상적 오버슈트는 **화면을 이미 다 덮은 상태라 검정 위 검정으로 보이지 않는다**. 방향을 반대로 돌려 착지 직후 위로 28px 반동하면 화면 하단에 게임 화면이 얇게 드러나 충격이 시각화된다. 셔터가 바닥을 치고 튀어오르는 실제 물리와도 일치.
- **ADR-4 (낙하 시간을 오디오에서 역산)**: 효과음의 충격 지점을 눈대중하지 않고 `AudioClip.GetData`로 PCM을 뽑아 10ms 윈도우 RMS 프로파일을 계산 → 어택 0.99s / 피크 1.03s 실측. 낙하 시간을 0.99초로 **오디오에 맞춰 고정**하고 코루틴 t=0에 재생해 착지와 "쾅"을 동기화. 임의 상수가 개입하지 않고, 클립 앞부분 구조(0.1~0.4s 스르륵 → 0.45~0.95s 무음 → 0.99s 쾅)가 "당김 → 자유낙하 → 충돌"에 그대로 대응한다.
- **ADR-5 (기존 페이드 패널 재사용)**: 셔터판을 새로 만들지 않고 씬의 `FadeCanvas/FadeImage`(전체화면 스트레치 검정)를 재사용. 스트레치 앵커라 `anchoredPosition.y`만 흔들면 셔터처럼 움직인다. `[SerializeField]`를 새로 추가하면 이 스크립트가 놓인 씬을 전부 재배선해야 하므로 `GetComponentInChildren<Image>()`로 Start에서 1회 자동 해석 + 실패 시 즉시 암전 폴백.
- **ADR-6 (오디오 로딩 경로)**: 인스펙터 배선을 피하기 위해 `Resources.Load<AudioClip>`을 채택. 프로젝트에 이미 동일 패턴(`ScreenBrightness` → `Resources/UI/BrightnessAdditive`)이 있어 규약을 따랐다. `spatialBlend=0`(2D)으로 고정 — 3D면 현관 오브젝트 위치 기준 거리 감쇠가 걸려, 플레이어를 텔레포트시키는 이 연출에서 볼륨이 불안정해진다.
- **ADR-7 (MoneyManager 무수정)**: 도난액은 항상 잔액의 15%를 반올림한 값이므로 `penalty ≤ Balance`가 수학적으로 보장된다(잔액 $0.34 미만이면 $0). 따라서 기존 `TrySpend`가 실패할 수 없어 전용 차감 API를 신설하지 않았다 — 정적 지갑 클래스의 표면적을 늘리지 않는 선택.
- **사사오입 처리**: `Mathf.Round`는 .5에서 가까운 짝수로 반올림(banker's rounding)한다. 잔액 $3.33의 15%인 0.5가 $1이 아닌 **$0**으로 깎이는 등 경계 케이스가 직관과 어긋나므로, `Mathf.Floor(x + 0.5f)`로 사사오입을 명시 계산했다.
- **검증 방법**: pivot 변경의 위험(자식 배치 붕괴, 중앙 정렬 이탈)을 주장으로 넘기지 않고, 에디터에서 동일 구성의 RectTransform 계층을 만들어 `GetWorldCorners`로 월드 좌표를 실측. 펼친 책 중심 960(=화면 중심), 제본 중심 960, 우측 끝 1860 고정(펼침/덮힘 동일), 높이 900 불변 전부 확인.

### 🕒 [2026-07-30 13:54] - 레시피 북 우측 축 펼침 + 셔터 강하 연출(효과음 동기) + 노숙 도난 15%
- **변경 목적**: (1) 13단계 펼침 연출이 "확대되며 등장"으로 읽혀 책 느낌이 안 났음 → 우측 끝을 축으로 왼쪽으로 펼쳐지게 재설계. (2) 귀가 시 단조로운 알파 페이드를 가게 셔터가 쿠쿵 내려오는 연출로 교체하고 실제 문 닫는 효과음과 동기화. (3) 자정까지 귀가하지 못해 노숙하면 보유 현금 15%를 도둑맞는 페널티 추가
- **수정/추가된 파일**:
  - [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
  - [ShutterClose.mp3](file:///C:/mainproject/Assets/_Project/Resources/Audio/ShutterClose.mp3) (신규 — 외부 클립 원본 무수정 복사)
- **세부 변경점**:
  - `RecipeBookUI`: `Cover.pivot` (0.5,0.5)→(1.0,0.5), `anchoredPosition` (0,0)→(900,0). 자식 레이어 조립 코드는 무수정
  - `RecipeBookUI`: `FOLDED_SCALE_X` 0.02→**0.5**, `FOLDED_SCALE_Y` **삭제**(세로 1 고정), `FADE_IN_RATIO` 0.15 신설
  - `RecipeBookUI.ApplyOpenProgress`: 가로 배율만 보간, 알파는 앞 15% 구간에서만 상승
  - `Home_Entrance`: `ShutterDownRoutine` 신설 — alpha=1 → 화면 위로 치움 → 효과음 재생 → 0.99초 가속 낙하(p²) → 0.16초 상향 반동(sin 곡선, 28px) → 안착
  - `Home_Entrance`: `ShutterUpRoutine` 신설 — 0.45초 easeOut 상승 후 위치·알파 원복(다른 암전 경로 보호)
  - `Home_Entrance`: `GetShutterTravel`(캔버스 rect 높이 직독 — CanvasScaler 설정 비의존), `SetShutterOffset` 헬퍼 신설
  - `Home_Entrance`: `SetUpShutterAudio` 신설 — Resources에서 클립 로드, AudioSource 런타임 부착, `playOnAwake=false`, `spatialBlend=0`
  - `Home_Entrance.Start`: `FadeCanvas` 하위 Image를 셔터판으로 자동 캐싱(+미발견 시 경고 및 즉시 암전 폴백)
  - `Home_Entrance`: `Fade(from, to)` **제거** — 호출처 2곳(귀가 암전 / 아침 복귀)이 모두 셔터로 대체됨. `_fadeDuration`은 `CollapseFadeRoutine`이 계속 사용하므로 유지
  - `Home_Entrance`: `MIDNIGHT_ROBBERY_RATIO` 0.15 신설. `SleepAndSummaryRoutine`의 `forcedByMidnight` 분기에서 정산서 조립 **전**·자동 저장 **전**에 `Mathf.Floor(Balance × 0.15 + 0.5)`를 `TrySpend`로 차감
  - `Home_Entrance.BuildSummaryCanvas`: 노숙한 날만 매출 아래에 **"도난  -$N"** 줄을 붉은 잉크(0.62,0.16,0.12)로 인쇄. 영수증 높이를 `ROBBERY_ROW_STEP`(56px) 늘리고 하단 구분선·안내문을 그만큼 밀어냄
  - 자정 노숙 쓰러짐(`CollapseFadeRoutine`)은 기존 카메라 기울기 + 페이드 유지 — 기절은 가게 셔터를 내리는 상황이 아님. 단 아침 복귀는 공통 경로라 셔터가 올라간다
- **검증**:
  - 효과음 파형 실측(`AudioClip.GetData` + 10ms RMS): 길이 2.040s, 어택 0.99s, 피크 1.03s → 낙하 시간과 일치 확인
  - pivot 변경 안전성 실측(`GetWorldCorners`): 펼친 책 중심 960(화면 중심 일치) / 제본 중심 960 / 우측 끝 1860 펼침·덮힘 동일 / 높이 900 불변
  - 도난액 사사오입 검산: 잔액 $0→$0, $3→$0, $3.4→$1, $5→$1, $32→$5, $47.4→$7, $100→$15 (전 구간 잔액 초과 없음)
  - 리플렉션으로 컴파일 결과 확인: 신규 메서드 5종 존재, `Fade` 제거 확인, `Resources.Load("Audio/ShutterClose")` 성공. 콘솔 error 0건
- **미검증**: 플레이 모드에서의 실제 체감(펼침 속도, 셔터 낙하 곡선, 효과음 볼륨). 상수 조정만으로 대응 가능

### 🕒 [2026-07-30 14:02] - 노숙한 날은 쓰러진 자리에서 아침을 맞도록 수정
- **변경 목적**: 자정 노숙으로 길에서 쓰러졌는데 아침에 집 현관 앞에서 페이드인되어, "길에서 기절했는데 집에서 태어나는" 모순이 발생했음
- **수정/추가된 파일**: [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
- **세부 변경점**:
  - **원인**: `SleepAndSummaryRoutine`이 정상 귀가와 노숙 쓰러짐 두 경로의 공통 함수인데, 함수 진입부의 출구 지점 텔레포트(`_player.SetPositionAndRotation(_exitPoint...)`)가 `forcedByMidnight` 여부와 무관하게 무조건 실행되고 있었다
  - 텔레포트 블록(CharacterController 껐다 켜기 포함)을 `if (!forcedByMidnight)` 가드로 감싸, 노숙한 날은 쓰러진 좌표와 바라보던 방향을 그대로 유지하도록 변경
  - 카메라 자세는 `CollapseFadeRoutine`이 암전 완료 시점에 이미 `uprightRotation`으로 복구하고 `CameraRig`를 재활성화하므로, 쓰러진 자리에서 정상 시점으로 아침을 맞는다 (추가 처리 불필요)
- **검증**: 컴파일 error 0건. 플레이 모드에서 자정 노숙 → 아침 위치 확인은 미수행

## 📌 15단계: 레시피 북 페이지 넘김 연출 (직교 투영 기반 회전 종이)

**사용자 지시 프롬프트 원문**
> 지금도 책이 넘겨지는 느낌은 안 드는데 혹시 만들기 어려워? 지금은 책이 뭔가 쪼그라져있다가 오른쪽으로 쭉 펴지는거고. 한장한장 종이가 넘어가는 듯이는 못해?
>
> (구현 방식 선택에 대한 답) 직교 페이지 넘김 (권장)

**기술적 해결책 및 아키텍처 의사결정(ADR)**
- **13·14단계 접근이 근본적으로 틀렸던 이유**: 페이지 넘김은 "한 면이 다른 면 위를 쓸고 지나가며 그 아래를 드러내는" 동작이다. 그런데 13·14단계는 책 전체(표지·제본·양쪽 페이지·글자)를 통째로 가로 스케일했다 — **지나가는 면이 구조적으로 존재하지 않았다.** 상수 튜닝으로 해결 불가능한 구조 문제였고, 두 번의 시도가 모두 "쪼그라졌다 펴진다"로 읽힌 원인이다.
- **ADR-1 (직교 투영의 정확해 활용)**: 직교 투영에서 축을 중심으로 회전하는 평면의 가로 폭은 `원래폭 × cos θ`다. 따라서 pivot을 제본선에 두고 `localScale.x = cos θ`(θ: 0°→180°)로 두면 종이가 "오른쪽에 누움 → 세워짐(폭 0) → 왼쪽으로 넘어가 누움" 순서로 움직인다. Unity가 음수 스케일을 좌우 반전으로 그려주므로 넘어간 뒷면까지 자동 처리된다. **이는 근사가 아니라 정확한 투영이며, 빠지는 것은 원근 효과(가까운 모서리 확대)와 종이 휘어짐뿐이다.**
- **ADR-2 (원근 3D 방식 기각)**: 캔버스를 `ScreenSpaceCamera`로 바꾸면 진짜 Y축 회전 + 원근이 가능하지만, **`ScreenSpaceOverlay` 캔버스는 항상 `ScreenSpaceCamera` 캔버스 위에 렌더**되므로 레시피 북이 HUD·십자에임·시계 밑으로 깔린다. 전용 UI 카메라 + 레이어 분리 + 프로젝트 sortingOrder 규약(HUD 5 / 책 15 / 키오스크 20) 전면 재정비가 필요해 위험도가 다르다. 사용자 선택으로 직교 방식 채택.
- **ADR-3 (렌더 순서로 제본 구조 표현)**: 넘어가는 종이를 좌우 페이지 **다음**·제본 링 **앞** 형제 순서에 끼웠다. 형제 순서가 렌더 순서이므로 종이가 레시피 글자 위를 덮으면서도 스프링 링 아래로 지나간다 — 실제 스프링 제본에서 종이가 링에 걸려 도는 구조와 일치. 텍스트는 좌우 페이지의 자식이라 해당 서브트리에 속하므로 코드상 생성 순서와 무관하게 종이 아래에 놓인다.
- **ADR-4 (회전축 = 제본 중앙)**: 종이 폭을 `SPINE_HALF + pageWidth`로 잡고 pivot을 (0, 0.5)로 두었다. `anchoredPosition`이 (0,0)이므로 축이 정확히 책 중앙에 놓이고, scaleX ±1에서 좌우 페이지를 대칭으로 완전히 덮는다.
- **ADR-5 (착지 페이드 구간 재조정 — 렌더 검증으로 발견)**: 최초 구현은 페이드를 진행도 60%부터 시작했는데, **실제 렌더 캡처 결과 넘어가는 종이가 반투명해져 아래 글자가 비쳐 "유리"처럼 읽혔다.** 페이드 시작을 85%로 늦춰 넘김 내내 불투명을 유지하고, 마지막 15%에서만 색을 아래 종이색(`COLOR_PAPER`)으로 수렴시키며 지워 전환을 숨겼다. 종이를 아예 안 지우면 왼쪽 페이지에 착지해 레시피 목록을 영구히 덮으므로 삭제는 필수다.
- **ADR-6 (진행도 스칼라 단일 소스 유지)**: 각 장의 θ를 `_openProgress` 하나에서 시차(`FLIP_STAGGER`)로 유도하는 순수 함수로 구성했다. 덕분에 13단계에서 만든 "연타 시 현재 진행도에서 역방향 재생" 로직을 한 줄도 고치지 않고 그대로 재사용한다.
- **14단계 변경 원복**: `Cover` pivot 우측 끝 이동과 `FOLDED_SCALE_X`를 되돌렸다. 프레임(표지·제본·링·펼침면)은 이제 스케일 애니메이션 없이 짧은 페이드(앞 12%)로만 등장하고, 연출의 주인공은 넘어가는 종이다.

### 🕒 [2026-07-30 14:22] - 레시피 북 페이지 넘김 연출 구현 (책 전체 스케일 → 회전 종이 3장)
- **변경 목적**: 두 차례 수정에도 "책이 쪼그라졌다 펴진다"로만 읽혀, 한 장씩 종이가 넘어가는 연출을 요구받음
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - `FLIP_PAGE_COUNT`(3), `FLIP_STAGGER`(0.18), `FLIP_FADE_START`(0.85), `FRAME_FADE_RATIO`(0.12), `COLOR_FLIP_SHADE` 신설. `ANIM_DURATION` 0.22→**0.42초**
  - `FOLDED_SCALE_X`·`FADE_IN_RATIO` 삭제, `_cover` 필드 삭제, `Cover` pivot/anchoredPosition 원복(14단계 되돌림)
  - `_flipPages`/`_flipImages` 배열 신설 — `BuildBook`에서 좌우 페이지 다음·제본 링 앞에 종이 3장 생성. 폭 `SPINE_HALF + pageWidth`, pivot (0, 0.5)
  - `ApplyOpenProgress` 전면 재작성 — 프레임은 알파만(앞 12%), 각 장은 시차 적용 후 smoothstep → `localScale.x = cos(θ)`
  - 앞면/뒷면 색 구분(`COLOR_PAPER` / `COLOR_PAPER_EDGE`) + `|cos θ|` 기반 음영(`COLOR_FLIP_SHADE`)으로 종이가 세워질 때 어두워지게
  - 착지 마지막 15%에서 색을 `COLOR_PAPER`로 수렴시키며 알파 0으로 — 아래 레시피를 덮지 않으면서 소멸 전환을 숨김
  - `AnimateBook` 정리부에서 두 배열을 `System.Array.Clear`로 초기화
- **검증 (실제 렌더 캡처)**: 에디터에서 리플렉션으로 `BuildBook` 호출 후 캔버스를 임시 `ScreenSpaceCamera`로 전환해 RenderTexture로 진행도별 PNG를 뽑아 육안 확인
  - 종이 스케일 실측: p=0.35 → [0]-0.22 / [1]0.85 / [2]1.00, p=0.65 → [0]소멸 / [1]-0.85 / [2]0.22 (시차 넘김 정상)
  - p=0.35 프레임에서 불투명 종이가 "치즈버거 빵(아래)+…+빵(위" 를 모서리에서 딱 잘라내는 것 확인 — 종이의 거동
  - p=0.65 프레임에서 스프링 링이 종이 **위**에 그려지는 것 확인 — 제본 구조 정상
  - p=1.00 프레임에서 종이 3장 모두 소멸, 레시피 목록 온전히 노출 확인
  - 컴파일 error 0건
- **알려진 제약**: (1) 원근 효과와 종이 휘어짐은 직교 투영 방식의 원리적 한계. (2) 첫 종이가 제본선을 넘기 전 약 84ms 동안 왼쪽 페이지의 레시피가 먼저 보인다 — 필요하면 왼쪽 페이지 텍스트에 CanvasGroup을 달아 마지막 장이 착지한 뒤 드러나게 게이팅 가능

### 🕒 [2026-07-30 14:33] - 넘어가는 대상을 종이 3장 → 앞표지 1장으로 교체
- **변경 목적**: 15단계의 페이지 넘김은 사용자가 원한 느낌의 "예시"였고, 실제로는 레시피 북 **앞표지**가 넘어가며 책이 열리는 연출을 원함. 넘김 메커니즘(직교 투영 cos θ 회전, smoothstep, 0.42초)은 그대로 유지하고 넘어가는 대상만 교체
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - `FLIP_PAGE_COUNT`·`FLIP_STAGGER` **삭제** — 표지는 한 장이므로 다장(多張) 시차 로직이 불필요한 일반화가 된다. 배열(`_flipPages`/`_flipImages`)도 단일 참조로 축소
  - `_flipCover`(RectTransform) / `_flipGroup`(CanvasGroup) / `_flipCoverBand` / `_flipCoverFace` 신설
  - 넘어가는 요소 크기: 페이지 크기(`SPINE_HALF + pageWidth` × `pageHeight`) → **책 오른쪽 절반 전체**(`BOOK_WIDTH × 0.5` × `BOOK_HEIGHT`). 표지는 페이지보다 바깥 레이어라 책 몸통 테두리까지 덮어야 표지로 읽힌다
  - 재질 표현: 단색 종이 1장 → **2겹 표지**(짙은 테두리 `COLOR_COVER_DARK` + 본색 `COLOR_COVER`). 책 몸통의 표지 레이어 구성과 같은 팔레트를 써서 동일 재질로 보이게 함
  - 뒷면(표지 안쪽) 색을 한 단계 짙게 전환 — 테두리는 `COLOR_EDGE`, 면은 `COLOR_COVER_DARK`. 넘어갔다는 신호를 색으로 준다
  - `COLOR_FLIP_SHADE`를 종이 음영(0.78,0.71,0.61) → **표지 음영(0.34,0.11,0.09)**으로 교체
  - 알파 제어를 Image 색상 → `CanvasGroup`으로 이동(2겹을 한 번에 지우기 위함). `FLIP_FADE_START` 0.85→**0.88**
  - 착지 시 색을 종이색으로 수렴시키던 처리 제거 — 표지는 빨강이라 크림색으로 수렴시키면 재질이 바뀌는 것처럼 보인다. 대신 착지 마지막 12%(약 50ms)에서 알파만 빠르게 내린다
  - `ApplyOpenProgress`에서 루프·시차 계산 제거, `progress` 하나로 직접 smoothstep → cos θ 산출 (연타 역방향 재생 로직은 그대로 유지)
- **검증 (실제 렌더 캡처)**: 진행도별 PNG 육안 확인
  - scaleX/alpha 실측: p=0.14 → 0.99/1.00, p=0.50 → 0.00/1.00, p=0.68 → -0.73/1.00, p=1.00 → -1.00/0.00
  - p=0.14 프레임: 오른쪽 절반이 표지 본색(밝은 빨강)으로 덮이고 스프링 링이 표지 **위**에 렌더 — 스프링 제본 구조 정상
  - p=0.68 프레임: 표지가 왼쪽으로 넘어가 **짙은 마룬(안쪽 면)**으로 전환, 오른쪽 페이지("해금 예정 / COMING SOON") 노출 확인
  - 컴파일 error 0건
- **알려진 제약**: (1) 원근 효과 없음(직교 투영의 원리적 한계). (2) 진행도 50%에서 표지가 완전히 세워져 폭 0이 되므로 1~2프레임 동안 펼침면 전체가 보인다 — 직교 투영에서 정확한 결과이며 실제 책의 표지 두께는 표현되지 않는다. (3) 착지 마지막 50ms에 짙은 표지가 사라지며 레시피가 드러나는 전환이 다소 급하다

### 🕒 [2026-07-30 14:39] - 시작 상태를 "닫힌 책"으로 — 왼쪽 절반 정지 표지판 추가
- **변경 목적**: 표지 넘김 연출이 왼쪽 페이지가 이미 펼쳐진 상태에서 시작해 "반쯤 열린 책에서 표지만 넘어가는" 모양이었음. 왼쪽 페이지가 보이지 않는 상태(닫힌 책)에서 시작해 표지가 착지하며 레시피가 드러나도록 변경
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - **접근**: 왼쪽 페이지나 텍스트 코드를 건드리지 않고, 왼쪽 절반에 정지 표지판(`LeftCover`)을 한 겹 얹어 가린다. 페이지 텍스트는 `PageLeft`의 자식 서브트리에 있으므로 `PageLeft`보다 뒤 형제인 정지 표지판이 텍스트까지 함께 덮는다 — 텍스트 생성 코드 무수정
  - `LeftCover` 신설 — 크기 `BOOK_WIDTH×0.5 × BOOK_HEIGHT`, 위치 `x = -BOOK_WIDTH×0.25`. 넘어가는 표지와 **동일한 2겹 구성**(`COLOR_COVER_DARK` 테두리 + `COLOR_COVER` 본색)이라 시작 시점에 좌우가 이어져 책 전체가 표지 재질로 보인다
  - 형제 순서: `PageRight` **다음** → `LeftCover` → `FlipCover` → `Binding_Groove`/`Ring`. 넘어가는 표지가 정지 표지판 위를 지나가고, 스프링 링은 둘 다 위에 그려진다
  - `_leftCoverGroup`(CanvasGroup) 신설 — `ApplyOpenProgress`에서 `coverAlpha` 하나를 계산해 넘어가는 표지와 정지 표지판에 **동일하게** 적용. 표지가 착지하는 순간 두 판이 함께 걷히며 레시피가 드러난다
  - `AnimateBook` 정리부에 `_leftCoverGroup = null` 추가
- **검증 (실제 렌더 캡처)**:
  - p=0.14: 책 전체가 표지 재질(균일한 빨강)이고 스프링 링·책갈피만 노출 — **닫힌 책** 상태 확인
  - p=0.55: 표지가 제본선을 넘어 안쪽 면(짙은 마룬)이 왼쪽에 눕기 시작하고, 오른쪽 페이지("해금 예정 / COMING SOON") 노출 확인. 정지 표지판(밝은 빨강) 위로 안쪽 면이 지나가 이동 모서리가 뚜렷함
  - alpha 실측: p≤0.88 구간 표지/정지판 모두 1.00 → p=0.94 둘 다 0.50 → p=1.00 둘 다 0.00 (동기 확인)
  - 컴파일 error 0건
- **부수 효과**: 닫는 연출도 대칭이 된다 — 표지가 오른쪽으로 되넘어가며 레시피를 덮고, 닫힌 빨간 책이 페이드아웃된다

### 🕒 [2026-07-30 14:47] - 펼치기 전 왼쪽 절반을 완전 비노출로 (정지 표지판 → 클리핑 마스크)
- **변경 목적**: 직전 변경은 왼쪽 절반을 표지 재질로 "덮어" 가렸기 때문에 펼치기 전 왼쪽이 빨갛게 보였음. 왼쪽이 아예 보이지 않는(배경이 그대로 드러나는) 상태에서 시작하도록 변경
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - **원인**: 프레임 레이어(윤곽·표지 테두리·표지 본색·페이지 그늘)가 각각 책 전체를 덮는 사각형 하나씩이라 왼쪽 절반만 숨길 수단이 없었다. 무엇을 덧칠해도 "덮인 것"이지 "없는 것"이 아니다
  - **해법**: 책 전체를 `RectMask2D` 클리핑 마스크(`RevealMask`)에 담고 마스크 폭을 애니메이션. 스케일이 아니라 클리핑이므로 내용이 늘어나거나 눌리지 않는다 — 13·14단계에서 기각된 전체 스케일 방식과 근본적으로 다르다
  - `RevealMask` 신설 — pivot (1, 0.5)로 오른쪽 끝을 고정하고 왼쪽으로만 열린다. 세로는 `BOOK_HEIGHT + MASK_VERTICAL_MARGIN`(400)으로 잡아 아래로 늘어뜨린 리본 책갈피(162px)가 잘리지 않게 함
  - `Cover`를 캔버스 직속 → **마스크의 오른쪽 끝에 고정된 자식**으로 이동(anchor·pivot 모두 (1, 0.5)). 마스크 폭이 변해도 책은 화면에서 움직이지 않는다
  - 마스크 폭 = `BOOK_WIDTH × 0.5 × (1 + max(0, -cos θ))` — 표지가 왼쪽으로 넘어간 만큼만 열린다
  - `LeftCover` 정지 표지판과 `_leftCoverGroup` **삭제** — 마스크가 그 역할을 대체하므로 불필요해졌다
- **핵심 수학 (빈틈 없음의 근거)**: 표지의 왼쪽 끝 = 제본선에서 `|cos θ| × 절반폭`, 마스크의 왼쪽 끝 = `절반폭 × (1 + |cos θ|)`를 오른쪽 끝에서 뺀 지점 = 제본선에서 `|cos θ| × 절반폭`. **두 값이 항등적으로 같으므로** 새로 드러난 영역은 항상 표지로 정확히 덮이고, 빈 페이지가 노출되는 프레임이 존재하지 않는다
- **검증 (실제 렌더 캡처)**: 배경을 초록으로 깔아 "덮임"과 "비노출"을 구분
  - 마스크 왼쪽 끝 vs 표지 왼쪽 끝 실측 차이: p=0.14/0.40/0.55/0.72/1.00 전 구간 **0.00** (빈틈 없음)
  - p=0.14 프레임: 왼쪽 절반에 배경(초록)이 그대로 노출, 닫힌 노트가 오른쪽 절반에만 존재. 제본 링은 절반만 보이고 책갈피는 정상 노출
  - p=0.72 프레임: 마스크가 왼쪽으로 열린 영역이 표지 안쪽 면(짙은 마룬)으로 정확히 채워지고, 오른쪽 페이지 노출 확인
  - 컴파일 error 0건
- **부수 효과**: 닫는 연출도 대칭 — 표지가 오른쪽으로 되넘어가며 마스크가 좁혀져 책이 오른쪽 절반으로 접히고, 닫힌 노트가 페이드아웃된다

### 🕒 [2026-07-30 14:59] - 스프링 제본 제거 → 양장본 얇은 접힘선
- **변경 목적**: 참고 사진(실제 스프링 노트)과 비교해 보니 페이지 사이가 어두운 골이어야 하는데, 현재는 밝은 빨간 띠가 52px로 두껍고 그 위에 링이 얹혀 "빨간 책등"처럼 보였음. 두 안(사진형 어두운 골 유지 / 스프링 제거 후 양장본) 중 **양장본** 채택
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - `SPINE_HALF` 26 → **6** (제본부 폭 52 → **12px**). 주석도 "제본 홈 반폭" → "접힘선 반폭"으로 갱신
  - 스프링 링 생성 루프 **전체 삭제**(`Ring` / `Ring_Shade`, 페이지 높이에 맞춰 링 개수를 산출하던 로직 포함)
  - 내 변경으로 미사용이 된 상수 5개 삭제: `RING_HEIGHT`, `RING_OVERHANG`, `RING_GAP`, `COLOR_RING`, `COLOR_RING_DARK`
  - `Binding_Groove` → **`Binding_Crease`** 로 개명. 색은 기존 `COLOR_GROOVE`(0.48,0.15,0.12 짙은 빨강) 유지 — 사용자가 요청한 "세로로 얇은 빨간색"
  - 넘어가는 표지 관련 주석에서 스프링/링 언급을 접힘선 기준으로 갱신
  - **페이지 폭이 822 → 842px로 자동 확대**됨(`pageWidth = (BOOK_WIDTH - PAGE_SIDE×2 - SPINE_HALF×2) / 2`). 긴 레시피의 글자 축소 여유가 늘어난다
  - 마스크 폭 계산은 `BOOK_WIDTH × 0.5` 기준이라 `SPINE_HALF`와 무관 — 여닫기 연출 로직은 무영향
- **검증 (계층 + 렌더 캡처)**:
  - 계층 실측: `Cover` 자식 중 남은 `Ring*` 오브젝트 **0개**, 접힘선 폭 **12** × 높이 884, `PageLeft/PageRight` 폭 **842** (x = ∓427)
  - 펼침 완료 프레임: 크림색 두 페이지가 얇은 짙은 빨강 접힘선으로 갈리는 양장본 펼침면 확인, 링 흔적 없음
  - 넘김 중간(p=0.72) 프레임: 표지 안쪽 면이 왼쪽을 채우고 접힘선이 가운데에 얇은 선으로 고정 렌더 — 제본부가 움직이지 않는 것이 맞다
  - 컴파일 error 0건
- **트레이드오프**: 요리 노트(스프링) 느낌은 사라지고 양장본 레시피북 인상으로 바뀐다 — 사용자 선택에 따른 의도된 변경

### 🕒 [2026-07-30 15:09] - 가장자리 4겹 → 2겹 평면화 + 접힘선 두께 증가
- **변경 목적**: 인게임 확인 결과 (1) 가운데 접힘선이 너무 얇았고 (2) 프레임 테두리가 4겹으로 겹쳐 그라데이션처럼 번져 보였음. 가장 바깥 2겹만 남기고 평면화 요청
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - **기존 4겹 구조** (바깥→안): `Cover`(COLOR_EDGE, 0~8px) → `Cover_Edge`(COLOR_COVER_DARK, 8~26px) → `Cover_Main`(COLOR_COVER, 26~40px) → `Paper_Shadow`(COLOR_PAPER_EDGE, 40px~페이지). 각 겹이 8/18/14/12px 띠로 보여 총 52px 4톤 그라데이션이 형성되고 있었다
  - 안쪽 2겹 **삭제**: `Cover_Main`, `Paper_Shadow`. 남은 `Cover_Edge`가 윤곽선 안쪽 전체(1784×884)를 채워 **2톤 평면**이 된다
  - `SPINE_HALF` 6 → **9** (접힘선 폭 12 → **18px**)
  - 내 변경으로 미사용이 된 상수 삭제: `PAGE_SHADOW`(40f), `COLOR_PAPER_EDGE`
  - `EDGE_COVER`·`COLOR_COVER`는 넘어가는 표지(`FlipCover_Face`)가 계속 쓰므로 **유지**. 주석을 "표지 바깥의 짙은 테두리" → "넘어가는 표지의 짙은 테두리 두께"로 갱신
  - 접힘선 폭 증가로 페이지 폭이 842 → **839px**로 소폭 감소 (`pageWidth = (BOOK_WIDTH - PAGE_SIDE×2 - SPINE_HALF×2) / 2`)
- **의도된 부수 효과**: 프레임 본체 색이 `COLOR_COVER`(밝은 빨강) → `COLOR_COVER_DARK`(짙은 빨강)로 바뀐다. 넘어가는 앞표지는 여전히 밝은 `COLOR_COVER`를 쓰므로, 닫힌 책(밝음)과 펼친 책의 내부 표지면(짙음)이 구분된다 — 겉면이 빛을 받고 안쪽이 그늘진 실제 표지와 부합
- **검증**: 계층 실측으로 `Cover` 자식이 `Cover_Edge`(1784×884, 0.55/0.18/0.16) / `PageLeft`·`PageRight`(839×804) / `FlipCover` / `Binding_Crease`(18×884) / `Bookmark` 6개만 남은 것 확인. 렌더 캡처에서 탠색 halo와 밝은 빨강 밴드가 사라지고 2톤 테두리만 남은 것 확인. 컴파일 error 0건

### 🕒 [2026-07-30 15:13] - 종이 영역 확대 (빨간 여백 절반으로)
- **변경 목적**: 인게임 확인 결과 빨간 표지 여백이 두꺼워 크림색 종이 영역이 좁게 느껴짐. 종이를 더 넓게 요청
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - `PAGE_SIDE` 52 → **26**, `PAGE_VERT` 48 → **24** (책 끝 ~ 종이 여백을 절반으로)
  - 최외곽 윤곽선(`EDGE_DARK` 8px)은 유지 — 사용자가 남기라고 한 2겹 중 바깥 겹이므로 건드리지 않았다. 결과적으로 빨간 띠는 윤곽선 8px + 표지 본체 18px 구성이 된다
  - 페이지 크기 839×804 → **865×852**. 텍스트·괘선 위치는 모두 `pageWidth`/`pageHeight` 기준 상대 좌표라 자동 적응(추가 수정 없음)
  - 책갈피 x좌표도 `pageOffsetX + pageWidth×0.5 - 150` 식이라 자동으로 바깥으로 이동
- **검증**: 종이가 책에서 차지하는 면적 **83.2% → 91.0%** 실측. 렌더 캡처로 빨간 테두리가 얇은 프레임으로 남고 크림색이 넓어진 것 확인. 컴파일 error 0건

### 🕒 [2026-07-30 15:40] - 레시피 목록 줄 간격 균일화 (칸 모델로 통일)
- **변경 목적**: 첫 줄(햄버거)이 제목 구분선에 너무 붙고 줄 간격이 불규칙했음
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - **원인 (좌표 실측으로 특정)**: 구분선 y(`-132`)와 첫 줄 글자 y(`-156`)를 **각각 따로 하드코딩**해 둔 탓에 두 값의 관계가 규약에서 벗어나 있었다.
    - 구분선(-132) → 첫 글자중심(-156) = **24px**
    - 이후 줄은 괘선 → 다음 글자중심 = **41px** (괘선을 `글자중심 - ROW_STEP×0.5 + 2`에 두던 오프셋 때문)
    - 게다가 글자 박스 높이가 `ROW_STEP`(78)이라 첫 줄 박스 윗변(-117)이 구분선(-132)보다 위로 올라가 겹쳤다
    - 오른쪽 페이지는 구분선이 `-100`인데 첫 글자가 같은 `-156`이라 여백이 **56px** — 좌우 페이지도 서로 안 맞았다
  - **해법 (칸 모델)**: 한 줄을 높이 `ROW_STEP`의 칸으로 정의하고, **글자는 칸 중앙 / 괘선은 칸 바닥**에 배치. 위여백·아래여백이 항상 `ROW_STEP/2`로 동일해진다
    - 글자중심 = `listTop - (i + 0.5) × ROW_STEP`
    - 괘선 = `listTop - (i + 1) × ROW_STEP`
  - 구분선 y를 지역 상수 `leftListTop`(-132) / `rightListTop`(-100)으로 뽑아 구분선 생성과 줄 배치가 **같은 값을 참조**하게 함 (DRY — 두 값이 어긋나 발생한 버그였다)
  - 오른쪽 페이지도 동일 규약 적용(`rightListTop` 기준) → 첫 줄 여백이 좌우 페이지에서 일치
  - 매직넘버 `-156f`, `+2f` 오프셋 제거
- **검증**: 계층에서 괘선/글자 y를 직접 뽑아 검산 — 괘선 -132/-210/-288/…/-756, 글자 -171/-249/…/-717. **8줄 전부 위여백 39 / 아래여백 39 일치** 확인. 마지막 괘선(-756)이 페이지 하단(-852)보다 위라 넘침 없음. 컴파일 error 0건

### 🕒 [2026-07-30 16:19] - 정산서 집계 줄에 "띵" 효과음 추가 (피치 -5반음)
- **변경 목적**: 정산서가 한 줄씩 인쇄될 때 집계 항목에 알림음을 넣되, 원본 클립의 음이 너무 높다는 피드백
- **수정/추가된 파일**:
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
  - [SummaryDing.mp3](file:///C:/mainproject/Assets/_Project/Resources/Audio/SummaryDing.mp3) (신규 — 외부 클립 원본 무수정 복사)
- **피치 결정 근거 (파형 실측)**: `AudioClip.GetData`로 PCM을 뽑아 **자기상관(autocorrelation)** 으로 기본 주파수를 추정 → **f0 = 2823.5Hz (약 F7 +18cent)**. 피아노 최고음역대라 "높다"는 감각이 측정과 일치. 감으로 조정하지 않고 반음 단위로 후보를 산출해 **-5반음(pitch = 2^(-5/12) ≈ 0.749, C7 2115Hz)** 채택
- **피치 하한의 근거**: `AudioSource.pitch`는 리샘플링이라 **음정과 길이가 함께** 변한다. 원본 꼬리(피크 10% 감쇠까지) 0.360s가 pitch 0.749에서 **0.481s**가 되는데, `REVEAL_INTERVAL`이 0.5s이므로 여유가 **19ms**뿐이다. -7반음이면 0.54s로 다음 줄 소리와 겹친다 — -5반음이 겹침 없는 실질적 한계선
- **세부 변경점**:
  - `DING_SFX_PATH`, `DING_PITCH`(0.749) 상수 신설
  - `SetUpShutterAudio()` → **`CreateSfxSource(resourcePath, pitch)`** 로 일반화(DRY). 셔터/딩 두 소스를 같은 경로로 생성하고 실패 시 null 반환
  - `_dingAudio` **별도 AudioSource** — 셔터와 피치가 달라 소스를 분리했다. 한 소스에 피치를 갈아끼우면 재생 시점에 따라 결과가 달라지는 상태 결합이 생긴다
  - `_dingItems` 리스트 신설 + `AddRevealItem(element, ding = false)` 에 플래그 추가. `BuildSummaryCanvas`에서 리스트 초기화 시 함께 `Clear()`
  - 소리가 붙는 줄: **오늘 온 손님 / 성공한 주문 / 실패한 주문** 3줄. 매출 줄은 숫자 카운트업이라는 자체 연출이 있어 제외, 도난 줄은 손해 항목이라 경쾌한 알림음이 톤에 어긋나 제외
  - `RevealSummaryRoutine`에서 항목 활성화 직후 `_dingItems.Contains(item)`이면 재생
- **검증**: 리플렉션으로 `_dingAudio`/`_dingItems`/`CreateSfxSource` 반영 및 구 `SetUpShutterAudio` 제거 확인. 두 클립 `Resources.Load` 성공. pitch 0.749가 정확히 **-5.00반음**, f0 2824→2115Hz, 꼬리 0.481s < 간격 0.5s(여유 19ms) 검산. 콘솔 error 0건
- **미검증**: 플레이 모드에서의 실제 청감(볼륨 밸런스, 셔터 소리와의 상대 크기)

### 🕒 [2026-07-30 16:49] - 정산서 리빌 간격 0.5초 → 0.8초
- **변경 목적**: 정산서가 한 줄씩 인쇄되는 간격이 빠르게 느껴져 0.3초 늘려달라는 요청
- **수정/추가된 파일**: [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
- **세부 변경점**:
  - `REVEAL_INTERVAL` 0.5f → **0.8f**
  - `DING_PITCH` 주석 갱신 — "이보다 더 내리면 REVEAL_INTERVAL을 넘겨 겹친다"는 서술이 0.8초에서는 사실이 아니게 되므로, 피치가 꼬리 길이에 미치는 관계만 남기고 하한 단정은 제거(내 변경으로 낡은 주석이 된 경우라 함께 수정)
- **영향 계산**:
  - 항목 10개(노숙한 날 11개) × 간격 + 매출 카운트업 1초 → **전체 인쇄 시간 6.0s → 9.0s** (노숙한 날 9.8s)
  - "띵" 3줄 등장 시각: 1.5/2.0/2.5s → **2.4/3.2/4.0s**
  - 띵 꼬리(0.481s) 여유가 19ms → **319ms**로 늘어, 피치를 더 내릴 여지가 생김(이 간격에서는 -13.8반음까지 겹치지 않음)
- **짚어둘 점**: `SleepAndSummaryRoutine`은 `RevealSummaryRoutine`이 끝난 **뒤에** F/좌클릭 대기를 시작한다. 즉 인쇄가 다 끝나기 전에는 넘길 수 없어, 매일 밤 최소 9초를 기다리게 된다. 필요하면 인쇄 중 입력 시 전체를 즉시 표시하는 스킵을 넣을 수 있음(현재 미구현)
- **검증**: 컴파일 error 0건. 항목별 등장 시각을 계산해 총 소요와 띵 간격 검산
