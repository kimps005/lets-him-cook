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

## 📌 16단계: 서빙 모드 재료통 재고 셔플 (VLA 학습용 배경 도메인 랜덤화)

**사용자 지시 프롬프트 원문**
> 지금 우리가 AI를 학습시켜서 AI가 서빙과 트레이 수거를 자동으로 할 수 있게 serve mode를 만들어서 학습 시키려고 녹화도 하고 그랬잖아. 근데 문제가 재료보관함 안의 재료들 배치 순서를 좀 바꿨고, 생각해보니 지금 serve mode씬에서는 재료보관함에 있는 재료들 수가 변하지 않고 그대로더라고. 근데 실제에선 사람이 만들면서 재료들 수나 높이 같은것도 다 바뀔테니까 AI가 실제 상황에 갔을 때 헤맬 것 같아. 어떻게 생각해? 그래서 계속 재료보관함 재료 수나, 높이가 변하는 셔플모드를 만들까 하는데 어떻게 생각해? 그리고 창고쪽도 바뀌어야할 것 같기도하고...
>
> 근데 트레이 하나 서빙할때마다 찍어서 그 한번 찍을때마다 바뀌어야할 것 같긴해... 그리고 60%말고 아예 0~60% 사이로 해야될듯? (…) 그리고 음 지금 F1~12 사이에 남는 단축키 뭐 있어? 버튼 누르면 랜덤으로 바뀌게할까해서 재료마다 다 다르게 랜덤으로 0~100% 사이로 배치되게 해줘.
>
> 내가 f6 누르면 바뀌게 해줘. 그리고 만약에 50%가 나왔는데 그게 애매하게 재료 3.5 개 뭐 이런식이면 반올림해서 자연수로만 해라.
>
> (범위 선택에 대한 답) 일단은 주방 재료보관함만 하는데, 창고 창고 선반은 %로 하지말고 갯수로 하던가.

**기술적 해결책 및 아키텍처 의사결정(ADR)**
- **문제 재정의 (셔플 부재가 아니라 분포 결손)**: `ServeModeBinStocker`는 이미 존재했고 60~100% 무작위 입고를 하고 있었다. 그럼에도 "안 변한다"고 관측된 실제 원인은 셋이다. ① 서빙 모드에는 **소비자가 없다** — `ServeModeCookNpc`는 스테이션 사이를 걸어다니는 연출만 하고 `IngredientBin.TakeFrom`을 한 번도 호출하지 않는다 ② 재추첨 트리거가 `TimeManager.DayStarted` 하나뿐이라 **F3을 누르기 전까지 한 세션 수십 편이 동일 재고** ③ 하한 60%라 분포의 아래쪽 절반이 통째로 결손. 즉 필요한 것은 새 "셔플 모드"가 아니라 기존 컴포넌트의 **범위 확대 + 트리거 교체**였다.
- **ADR-1 (별도 모드 신설 기각)**: 셔플 전용 모드를 만들면 씬/부트스트랩 분기와 "셔플 세션 vs 일반 세션" 데이터 라벨 문제가 생긴다. 기존 `ServeModeBinStocker` 한 파일 수정(약 40줄)으로 동일 목적을 달성했다.
- **ADR-2 (비율 추첨 → 개수 직접 추첨)**: 기존 `Mathf.RoundToInt(MaxCount * Random.Range(min, max))`은 float 비율을 반올림하는 2단 변환이었다. `Random.Range(0, MaxCount + 1)`(상한 배타적)로 **정수 개수를 직접 균등 추첨**하도록 바꿔 소수점 자체가 발생하지 않게 했다 — 반올림 요구가 구조적으로 충족된다. 부수 효과로 `_minFillRatio`/`_maxFillRatio` SerializeField가 불필요해져 제거했고, **씬에 직렬화된 옛 값(0.6)이 코드 기본값을 덮어써 수정이 무력화되는 함정**도 함께 사라졌다.
- **ADR-3 (감소 경로 — 리플렉션 채택)**: `IngredientBin`은 `AddStock`만 public이라 재고가 **단조 증가**만 가능했다(목표가 현재보다 낮아도 줄일 수 없음). `TakeFrom(Actor)`는 실물 아이템을 생성해 손에 쥐여주는 함수라 부적합. 본편 파일에 `RemoveStock(int)`을 추가하는 대신 **`ServeModeReflection.Invoke(bin, "RemoveTopStockVisual")`** 를 선택했다 — ① 이 파일이 XML 주석으로 "기존 코드 무수정"을 규약 선언 ② 정확히 이 용도의 헬퍼가 이미 존재 ③ `IngredientBin`은 5인 팀 공용 본편 코드 ④ private 메서드가 `_overflowCount` 우선 소진과 `CompactRows()` 줄 당김까지 처리하므로 직접 구현보다 정확. 비용은 셔플 1회당 최대 약 110회 `GetMethod` 조회(1ms 미만)이며 `Update`가 아닌 **에피소드 경계에서만** 실행된다.
- **ADR-4 (재추첨 시점 = 에피소드 "종료")**: `RecordingStateChanged`는 시작(true)·종료(false) 양쪽에서 발행된다. **종료(false)에만 반응**하도록 했다 — 시작 시점에 바꾸면 캡처 첫 프레임에 재고가 튀는 장면이 섞인다. 종료 시 갱신하면 다음 F4까지 상태가 완전히 안정되므로, 결과적으로 **에피소드마다 서로 다른 재고**가 되면서도 프레임 오염이 없다.
- **ADR-5 (시드 재현성 보존)**: `FindObjectsSortMode.None`은 순서를 보장하지 않는다. 통마다 독립 추첨을 하면 **추첨값과 통의 대응이 순회 순서에 종속**되어 `Random.InitState(seed)` 재현이 깨진다. `InstanceID` 정렬로 고정했다 (vla_spec §5.4 — 에피소드 무작위는 전부 `UnityEngine.Random` 전역이어야 한다는 규약 유지).
- **ADR-6 (F6 선정 + 진행 중 차단)**: F1~F5는 ServeMode 운영 패널, F7~F9는 `TimeManager` 디버그, F10은 `MoneyHudUI`·`ContaminationSpawner`가 이미 점유 중이며 F11·F12는 OS/에디터 관례 키다. **F6만 안전하게 비어 있어** 채택했고, 운영 단축키 그룹(F1~F5) 바로 뒤라 발견성도 유지된다. 녹화·저장·리플레이 중에는 무시한다 — 진행 중 에피소드에서 재고가 튀면 실제 플레이에 없는 프레임이 되어 데이터가 오염되기 때문이며, F1·F5가 이미 쓰는 동일 규약이다.
- **적용 시점 판단 (구현하되 2차 트랜치에는 미적용 권고)**: vla_spec §5.4.5 실측상 현재 병목은 **타깃 식별**(정답률 21% ≈ 손님 5명 중 무작위 20%)이고 재고는 태스크와 무관한 배경 변수(nuisance variable)다. 또한 2차 트랜치의 목적은 "데이터 2배 → 도달률 곡선 기울기" 측정이므로, 배경 랜덤화를 동시에 투입하면 성능 변화의 원인이 증량인지 랜덤화인지 분리되지 않는다(§7.4가 이어 학습을 기각한 것과 동일한 변수 분리 논리). **§7.2의 3차 트랜치 "축 추가" 후보로 예약**하는 것이 적절하다.
- **데이터 안전성 확인**: 재료 배치 순서 변경은 다른 씬에서 이뤄져 녹화분과 무관함을 사용자가 확인. 또한 배경 배치는 §7.3 불변 조건 4항목(`schemaVersion` / yaw·pitch 눈금 / 캡처 해상도 / 배지 렌더) 어디에도 해당하지 않는다 — 배지 렌더처럼 "같은 라벨이 다른 픽셀을 뜻하게 되는" 종류가 아니라 배경 다양성으로 흡수되므로 **기존 트랜치 폐기 사유가 아니다.**
- **도메인 지식 기록**: 창고 선반(`ShelfSlot`)은 **안 썰린 원물**, 주방 재료통(`IngredientBin`)은 **썰린 재료**를 보관한다. 따라서 두 저장소는 시각적 성격이 다르며 랜덤화 단위도 다르게(선반은 개수 단위) 가져가기로 했다.

### 🕒 [2026-07-31 05:23] - 서빙 모드 재료통 재고 셔플 (0~100% 통별 독립 + 에피소드마다 재추첨 + F6)
- **변경 목적**: 서빙 모드 캡처 화면의 재료통 재고가 사실상 고정되어 있어, 재고가 계속 변하는 실제 플레이에서 정책이 분포 밖 입력을 만나는 문제. 배경 변수를 랜덤화해 공변량 이동(covariate shift)을 줄인다
- **수정/추가된 파일**:
  - [ServeModeBinStocker.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBinStocker.cs) (수정)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
- **세부 변경점**:
  - `ServeModeBinStocker`: `StockAllBins`(private) → **`ShuffleAllBins`(public)** 로 개명·승격. 부트스트랩이 F6에서 호출할 수 있어야 하고, 동작이 "채우기"에서 "목표치로 맞추기"로 바뀌었기 때문
  - `_minFillRatio`/`_maxFillRatio` SerializeField **제거**. 범위가 0~100% 고정이 되어 무의미해졌고, 씬 직렬화 값이 코드 기본값을 이기는 함정도 함께 제거
  - **`SetStock(bin, target)` 헬퍼 신설** — 목표와 현재의 차이 부호로 분기. 양수면 `bin.AddStock(delta)`, 음수면 `-delta`회 `RemoveTopStockVisual` 호출. `target ≤ MaxCount`가 보장되므로 `AddStock`의 클램프에 걸리지 않아 항상 정확히 목표에 도달한다
  - `HandleRecordingStateChanged` 신설 — `TeleopEpisodeRecorder.RecordingStateChanged`를 구독하고 `isRecording == false`일 때만 재추첨. 레코더 참조는 `GetComponent`로 얻는다(부트스트랩이 같은 오브젝트에 붙이는 구조). `OnDestroy`에서 `TimeManager.DayStarted`와 함께 구독 해제
  - `Debug.Log`에 **통별 실제 개수를 전부 출력**(`재료명 3/10, …`) — 범위가 의도대로 0~100%인지, 값이 정수인지를 첫 실행 로그에서 즉시 검증할 수 있게 한 방어적 조치. `StringBuilder` 사용
  - `ServeModeBootstrap`: `KEY_SHUFFLE_BINS = KeyCode.F6` 상수, `_binStocker` 필드, `Update` 분기, `ShuffleBins()` 가드 메서드 추가. `GetOrAdd<ServeModeBinStocker>()` 반환값을 필드에 보관하도록 변경
- **검증**: Unity 스크립트 컴파일 **CS 오류 0건** (최초 시도에서 `ShuffleBins` 미정의 CS0103 1건 발생 → 메서드 본체 추가 후 해소). 콘솔 error 0건
- **미검증**: 플레이 모드 실기동 — 통이 0개로 뽑혔을 때의 시각 상태, 감소 방향 셔플 시 `CompactRows` 줄 당김 결과, 에피소드 종료 후 실제 재추첨 발생 여부. **vla_spec §7.2의 "새 기능은 본 수집 전 1편으로 실기동 검증" 규약에 따라 수집 투입 전 반드시 1회 확인 필요**

### 🕒 [2026-07-31 05:40] - 창고 선반 재고 셔플 추가 + F6 통합 + 셔플러 공통 기반 클래스 추출
- **변경 목적**: 실제 화면 스크린샷 확인 결과 창고 선반이 서빙 시점 시야에서 재료통과 **비슷한 면적**을 차지함. 실제 플레이에서는 요리사가 원물을 꺼내 가 칸이 비기도 하므로 재료통과 동일한 배경 랜덤화가 필요. 단축키는 새로 늘리지 않고 F6 하나로 묶는다
- **수정/추가된 파일**:
  - [ServeModeStockShuffler.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeStockShuffler.cs) (신규)
  - [ServeModeShelfStocker.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeShelfStocker.cs) (신규)
  - [ServeModeBinStocker.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBinStocker.cs) (수정)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
- **이전 판단 정정**: 직전 단계에서 창고 랜덤화를 "재료통 대비 3~4배 비용"으로 평가했으나 **과대평가였다.** `ShelfSlot`이 죽는 문제는 "빈 상태로 **시작**"할 때만 발생하며, 씬을 가득 찬 채로 두고 `Start()` 이후에 덜어내면 앵커·`_template`이 이미 확보된 뒤라 안전하다. 오히려 `ShelfSlot.AddStock(int)`은 이미 public이라 재료통보다 조건이 낫다
- **세부 변경점**:
  - **`ServeModeStockShuffler`(abstract) 신설 — DRY**: 재료통·선반 두 셔플러가 동일한 생명주기 배선(한 프레임 대기 후 최초 셔플 / `TimeManager.DayStarted` / `TeleopEpisodeRecorder.RecordingStateChanged` 구독·해제)을 쓰게 되어 공통 골격을 추출. 파생 클래스는 `Shuffle()` 하나만 구현한다(Template Method). 히터·그릴 등 다른 스테이션을 나중에 추가할 때도 이 골격을 재사용
  - `ServeModeBinStocker`가 기반 클래스를 상속하도록 변경, 자체 배선 제거. `ShuffleAllBins()` → **`Shuffle()` 오버라이드**
  - **`ServeModeShelfStocker` 신설**: 칸마다 `Random.Range(0, MaxCount + 1)`로 정수 낱개 수를 뽑아 목표에 맞춘다
  - **제거는 위(높은 y) 자리부터** — 본편의 "각 줄은 위에서부터 꺼낸다" 규칙과 같은 방향이라 아래가 빈 채 위에만 남는 공중 부양 배치가 생기지 않는다. `_occupants`가 y 오름차순이므로 리스트 뒤에서부터 순회
  - **제거 수단은 `Destroy`** — `ShelfSlot.IsOnShelf()`가 `item != null`을 보는데 Unity 래퍼는 파괴 즉시 null로 취급되므로 `Count`가 그 자리에서 줄고, 0.5초 주기 `Update()` 재스캔이 `_occupants[i] = null`로 정리한다. **기존 로직에 그대로 얹힌다.** `SetActive(false)`는 죽은 오브젝트가 누적되어 기각
  - **묶음 재료(양상추·피클) 수렴 논리**: 묶음은 최대 5개 단위라 하나 지우면 목표 아래로 내려갈 수 있으나, 뒤이은 `AddStock`이 부분 묶음부터 채우고 남으면 새 묶음을 만드는 구조라 목표에 **정확히 수렴**한다 (25개 → 목표 13 → 3묶음 제거로 10 → `AddStock(3)` → 3조각 묶음 생성 → 13)
  - 슬롯 열거는 `FindObjectsByType`이 아니라 **공개 API `ShelfSlot.All`** 사용. 계층 순서 등록이라 같은 씬에서 순서가 일정해 시드 재현성이 유지된다(vla_spec §5.4). `Start()`에서 비활성화된 칸은 `OnDisable`로 목록에서 빠지므로 자동 제외
  - `ServeModeBootstrap`: `KEY_SHUFFLE_BINS` → **`KEY_SHUFFLE_STOCK`**, `ShuffleBins()` → **`ShuffleStock()`** 으로 개명하고 두 셔플러를 함께 호출. `_shelfStocker` 필드와 `GetOrAdd<ServeModeShelfStocker>()` 추가. 녹화·저장·리플레이 중 차단 가드는 그대로 적용
- **저해상도 관련 설계 근거**: 모델 입력 256×256에서 개수 1~2개 차이는 소실되지만 "칸이 비었나/찼나"는 색·실루엣 블록으로 남는다. 따라서 좁은 범위(예: 60~90%)는 저해상도에서 전부 같은 그림이 되어 랜덤화 효과가 사라진다 — **0~100% 전 범위가 필수**인 이유
- **검증**: Unity 컴파일 **error 0건 / warning 0건**, 신규 2파일 `validate_script`(standard) **진단 0건**
- **미검증**: 플레이 모드 실기동 — 칸이 0개로 뽑혔을 때의 시각 상태, 묶음 칸 목표 수렴 실측, F6 1회 입력으로 재료통·선반이 동시에 바뀌는지, 에피소드 종료 후 자동 재추첨 발생 여부. **vla_spec §7.2 "새 기능은 본 수집 전 1편으로 실기동 검증" 규약 적용 대상**

## 📌 13단계: 고정 지출(일세·직원 일급) 도입 + 정산서 연출 강화 + 내 방(원룸)

**사용자 지시 프롬프트 원문**
> 이거 10초~15초 부분만 쓰고, 숫자가 다 오르면, 아까 넣었던 띵 소리가 나오게 해줘. 잔액 부족 시 그냥 -로 처리해줘. 그리고 아까 그 재료통 좋아. 흰 빈 방도 진행해주고, 음 그리고 지금 버그가 있는데 집에서 오랫동안 안 나오면(주문 전표나오고 f를 오랫동안 안 누르면) 혼자서 시간이 흘러가. 그래서 난 분명 집에서 나오지도 않았는데 나오니까 한 10시가 되거나 혼자 가게가 시작되는 버그가 있어 집 나왔을때부터 시간 흐르게 해줘

**기술적 해결책 및 아키텍처 의사결정(ADR)**
- **ADR-1 (시계 정지 방식)**: 정산서 표시 중 시간이 흐르던 버그의 근본 원인은 `SleepToNextDay()`가 정산서 조립 **전에** 호출되어 이미 다음날 08:00로 넘어간 뒤, `TimeManager.Update()`가 플레이어의 F 입력을 기다리는 동안 계속 시각을 누적한 것. `Time.timeScale = 0` 대신 **TimeManager에 전용 일시정지 플래그**(`SetClockPaused`)를 도입 — timeScale을 죽이면 정산서의 인쇄 연출·카운트업 코루틴까지 멈추고, 다른 시스템(파티클/오디오)에도 광범위한 부작용이 생긴다. 관심사를 "시계"로만 한정.
- **ADR-2 (지출 API 분리)**: 기존 `MoneyManager.TrySpend`는 잔액 부족 시 **차감을 거부**하는 계약이라 고정 지출에 쓸 수 없다(일세를 안 낼 수는 없음). `ForceSpend`를 신설해 마이너스 잔액을 허용하고, 선택적 지출(재료 신청)은 기존 `TrySpend`를 유지 — 두 지출의 의미론을 타입 수준이 아닌 **메서드 수준으로 분리**해 호출부의 실수를 방지.
- **ADR-3 (영수증 레이아웃)**: 기존 정산서는 각 줄의 y좌표가 하드코딩(`-206f`, `-262f`…)이고 도난 줄만 `ROBBERY_ROW_STEP`으로 보정하는 구조라, 줄이 3개(도난·일급·일세) 늘면 오프셋이 붕괴한다. **커서 누적 방식**(`TakeRow(ref cursor, gap, height)`)으로 전환하고 패널 높이를 최종 커서 값으로 역산 — 조건부 줄이 몇 개 늘어도 아래 줄이 자동으로 밀린다.
- **ADR-4 (효과음 구간 재생)**: 원본 클립(15.05초)에서 10~15초 구간만 필요 → 파일을 물리적으로 자르지 않고 `AudioSource.time`으로 시작점을 지정하고 구간 길이만큼 재생 후 `Stop()`. 카운트업 시간을 `COUNTUP_SFX_END - COUNTUP_SFX_START`로 **파생 상수화**해 소리와 숫자가 구조적으로 어긋날 수 없게 묶었다.
- **ADR-5 (내 방 배치)**: 별도 씬(Scene) 분리 대신 **동일 씬의 원격 좌표**(200, -50, 200)에 방을 짓고 텔레포트 — 씬 로드는 정적 상태(MoneyManager/DailyStats) 및 싱글턴 수명 관리가 얽혀 비용이 크고, 전환이 항상 암전 중에 일어나므로 플레이어는 차이를 인지할 수 없다. 방 출입은 셔터("쾅" = 하루 마감의 신호) 대신 단순 페이드로 구분.

### 🕒 [2026-07-31 15:40] - 고정 지출 도입 · 정산서 연출 · 시계 정지 버그 수정 · 내 방 추가
- **변경 목적**: (1) 정산서를 닫지 않으면 혼자 시간이 흘러 영업이 시작되는 버그 (2) 경제 밸런스 강화 — 일세/일급 고정 지출과 재료비 인상 (3) 매출 카운트업 사운드 (4) 번 돈으로 집을 꾸미는 재미 요소의 1단계
- **수정/추가된 파일**:
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정)
  - [MoneyManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyManager.cs) (수정)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정)
  - [RevenueCountUp.mp3](file:///C:/mainproject/Assets/_Project/Resources/Audio/RevenueCountUp.mp3) (신규)
  - RoomWhite / RoomFloor / RoomDoor .mat (신규 — Assets/_Project/Art/Materials)
- **세부 변경점**:
  - `TimeManager.SetClockPaused(bool)` 신설 + `Update()` 조기 반환. 배속 키(F9) 처리 뒤에 두어 정지 중에도 timeScale이 정상 복원된다
  - `Home_Entrance`: 정산 시퀀스 진입 시 시계 정지 → 방을 나가는 순간 재개 (노숙 경로는 기존대로 기상 직후 재개)
  - `MoneyManager.ForceSpend(float)` 신설 — 마이너스 잔액 허용
  - 고정 지출 `WAGE_PER_CUSTOMER = $2`(AI 미연결이라 `DailyStats.CustomerCount` 기준), `DAILY_RENT = $10`
  - 정산서에 "직원 일급 / 일세" 차감 줄 + 최종 "잔액" 줄 추가 (마이너스면 붉은 잉크)
  - `TakeRow(ref cursor, ...)` 커서 레이아웃으로 전환, `PANEL_HEIGHT`/`ROBBERY_ROW_STEP` 상수 제거
  - 매출 카운트업 효과음(10~15초 구간) 재생, 완료 시 `Stop()` + "띵". 제목 줄에도 "띵" 추가
  - 재료 낱개 원가 전 항목 3배 (밑/윗 빵 $0.3, 패티·치즈·생베이컨 $1.2, 채소류 $0.6, 감자·음료 $1.5, 미등록 폴백 $0.6)
  - `Home_Entrance`에 `_roomSpawnPoint` / `_roomDoor` 필드 추가 + `LeaveRoomRoutine` / `FadeRoutine` / `TeleportPlayer` 신설. 두 필드가 비어 있으면 기존(현관 앞 기상) 동작으로 폴백
- **후속 완료 (같은 세션)**:
  - `MoneyManager.STARTING_BALANCE = $50` — 시작 종잣돈 신설(기존 $0). SaveManager가 잔액을 저장하지 않아 항상 이 값에서 시작한다
  - Maps.unity에 `PlayerRoom` 생성 — 내부 6×6m·천장 3m 밀폐 원룸(바닥/천장/벽 4면), 남쪽 벽 문(콜라이더 제거), 실내 Point Light(range 14, intensity 1.3), `RoomSpawnPoint`(문 바라봄)·`RoomDoorPoint` 지점. 원격 좌표 (200, -50, 200)
  - `Home_Entrance`의 `_roomSpawnPoint` / `_roomDoor` 배선 완료 → 정산서에서 F를 누르면 방 안에서 아침을 맞고, 문 앞 F로 가게 앞 복귀
  - Maps.unity 저장 완료 (재료통 재배치 포함)
- **밸런스 실측(플레이 모드에서 산출)**: 선반 전체를 0에서 가득 채우는 비용 **$173.40** (음료 51칸 $76.50이 44%를 차지). 버거 재료만 $77.40. 재료비 3배 적용 후에도 버거 마진은 72~78%로 유지된다
- **알려진 미해결**: `SaveManager`가 보유 현금을 저장/복원하지 않는다 — 일세·일급 도입으로 경제가 누적되는 구조가 된 만큼 이어하기 시 잔액 초기화가 곧 문제가 된다

### 🕒 [2026-07-31 17:10] - 상점 UI를 태블릿 쇼핑 페이지로 재설계 + 가구 색/크기 수정 + 방 확장
- **변경 목적**: (1) 가구가 전부 흰색·과대 크기로 나오는 문제 (2) 플레이어 대비 방/문이 작음 (3) 문을 안 보고도 F로 나가지는 문제 (4) 상점 UI가 실제 쇼핑 페이지와 동떨어짐 (5) 벽지 색 선택
- **수정/추가된 파일**:
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (전면 재작성)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 문 조준 판정 + 확인 팝업)
  - Furniture_*.prefab 4종 (수정 — 머티리얼/스케일), 썸네일 PNG 12종 (신규)
- **세부 변경점**:
  - **색 버그 원인**: FBX를 Instantiate하면서 `Default-Material`(흰색·텍스처 없음)이 붙었음. 팩 공용 아틀라스 `SimpleShopInteriors.mat`으로 전량 교체
  - **크기 보정**: 최장변 기준 실물 크기로 스케일 역산 — 화분 2.87→0.55m, 러그 5.14→2.0m, 책상 3.51→1.4m, TV 1.80→1.15m
  - 방 6×6m/천장 3m → **8.2×8.2m/천장 4.5m**, 문 1.1×2.1 → **1.8×3.2m**(콜라이더 추가)
  - 기상 시점을 문 반대(방 안쪽 +z)로 수정 — 자고 일어나 문을 마주 보는 것이 부자연스러움
  - 방 나가기: 거리 판정 → **화면 중앙 레이가 문 콜라이더에 닿아야** 함 + "집 밖으로 나가시겠습니까?" [Y]/[N] 확인 팝업
  - 상점 UI: 어두운 목록형 → **태블릿이 아래에서 기울며 올라오는 연출**(easeOut, 기울기 7°→0°) + 그 화면 안에 흰 배경 쇼핑 페이지(브랜드 상단바 · 좌측 CATEGORY · 4열 상품 카드 그리드)
  - 상품 썸네일: 가구 프리팹을 아이소메트릭 시점으로 오프스크린 렌더해 256px PNG로 추출, 스프라이트 임포트
  - 카탈로그 12종: 가구 5종 + **벽지 7색**(화이트/베이지/민트/핑크/그레이/블루/블랙, 각 $20). 벽지는 같은 롤 프리팹을 인스턴스 머티리얼로 색만 바꿔 쓴다(공유 머티리얼 오염 방지)
  - `CreateText`에 앵커 파라미터 추가 + `verticalOverflow = Overflow` — 한글 줄 높이가 박스를 넘으면 Unity가 통째로 잘라내 가격이 안 보이던 문제 수정
- **미구현**: 벽지 실제 적용(벽 조준 + F로 한 면 칠하기), 저장(가구·잔액·벽지)

### 🕒 [2026-07-31 17:40] - 벽지 시공 + 세이브에 잔액·방 상태 추가
- **변경 목적**: (1) 벽지를 사도 실제로 벽에 발리지 않던 문제 (2) `SaveManager`가 날짜·시각·단계만 저장해 이어하기 시 잔액과 방 꾸미기가 전부 초기화되던 문제
- **수정/추가된 파일**:
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (신규)
  - [SaveManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/SaveManager.cs) (수정)
  - [MoneyManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyManager.cs) (수정 — `RestoreBalance`)
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정 — 복원 시 잔액 동반 복원)
- **ADR-1 (머티리얼 오염 방지)**: 벽 색을 바꾸려면 `Renderer.sharedMaterial`이 아닌 **인스턴스 머티리얼**이어야 한다. 공유 머티리얼(.mat 에셋)을 런타임에 칠하면 플레이를 꺼도 에셋 파일이 바뀐 채 남는다. `RoomDecor.Start`에서 벽 4면의 머티리얼을 복제해 교체한다.
- **ADR-2 (가구 저장 방식)**: 배치 이벤트를 추적하지 않고, **저장 시점에 방 안을 훑어** 수집한다. 구매 직후 놓기·들었다 옮기기 등 경로가 여러 갈래라 이벤트 추적은 누락이 생기기 쉽지만, 위치 스캔은 항상 현재 상태와 일치한다(단일 진실 원천 = 씬).
- **ADR-3 (저장 매체 유지)**: 방 상태는 목록형이라 PlayerPrefs 스칼라로 표현할 수 없어 `JsonUtility`로 직렬화한 문자열 한 칸에 담았다. 기존 PlayerPrefs 구조를 유지해 세이브 슬롯 체계를 건드리지 않는다.
- **세부 변경점**:
  - 벽지 롤을 들고 벽을 조준한 채 F → 그 **한 면**만 롤의 색으로 칠하고 롤을 소모 (실행 순서 200, 조준 규약 준수)
  - `RoomDecor.CaptureStateJson()` — 벽 4면 색 + 방 안 `Furniture_*` 아이템의 위치·회전 수집. 손에 든 것은 제외(방 밖 복원 방지)
  - `SaveManager`: `_Money` / `_Room` 키 추가, `GetSavedMoney` / `GetSavedRoomJson` 신설, 삭제 시 함께 제거
  - 방이 없는 씬에서 저장해도 기존 방 데이터를 지우지 않음 (조건부 기록)
  - Maps.unity: `PlayerRoom`에 `RoomDecor` 부착 + 가구 프리팹 6종 배선
- **미구현**: 재료 신청 UI(`SupplyOrderUI`)를 태블릿 쇼핑 페이지 스타일로 통일 — 다음 작업

### 🕒 [2026-07-31 18:05] - 가구 배치를 고스트 미리보기 방식으로 전환 (팰월드식)
- **변경 목적**: 가구를 손에 든 채 놓는 방식은 놓일 위치를 예측할 수 없었음. 조준 지점에 반투명 미리보기를 세워 "놓일 자리"를 직접 보여주는 배치 방식으로 전환. 배치된 가구는 F로 다시 집어 재배치
- **수정/추가된 파일**: [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정)
- **ADR (고스트 구현 방식)**: 손에 든 실물을 옮겨 미리보기로 쓰지 않고 **프리팹으로 별도 인스턴스를 만들어** 고스트로 쓴다. 실물을 옮기면 인벤토리 소유권·부모 관계가 꼬이고, 배치 취소 시 원상복구가 어렵다. 고스트는 콜라이더와 `PickupableItem`을 제거해 조준 레이를 가로막지도, 주워지지도 않게 한다.
- **세부 변경점**:
  - 방 안에서 가구를 든 동안: 손에 든 실물의 렌더러를 끄고 조준 지점에 반투명 고스트를 세운다
  - 고스트는 카메라 yaw를 따라 회전하고, 바운드 밑면을 조준한 면에 맞춘다(파묻힘/뜸 방지)
  - F → 고스트가 서 있던 위치·회전 그대로 실물 확정 배치. 렌더러/콜라이더 복원으로 재조준·재줍기 가능
  - 조준 지점이 방 밖이거나 유효하지 않으면 고스트를 숨기고 F도 무시한다
  - 반투명 머티리얼은 Standard 셰이더를 코드로 Fade 모드 전환해 1회만 생성·재사용
  - 들고 있는 가구가 바뀌거나 방을 나가면 고스트를 정리하고 손의 렌더러를 되살린다

### 🕒 [2026-07-31 18:35] - 가구 확대 · 휠 회전 · 벽 끼임 관통 버그 수정 · 카운트업 길이 조정
- **변경 목적**: (1) 가구가 방에 비해 작음 (2) 배치 방향을 몸 돌리기 말고 휠로 조절 (3) **가구와 벽 사이 좁은 틈에 끼면 플레이어가 벽을 관통해 월드 밖으로 나가는 버그** (4) 매출 카운트업이 너무 김
- **수정/추가된 파일**:
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 배치 중 휠 양보)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 사운드 구간)
  - Furniture_*.prefab 5종 (수정 — 스케일)
- **ADR (관통 버그 근본 해결)**: CharacterController가 가구와 벽 사이 좁은 틈으로 밀려 들어가면 얇은 벽(0.2m)을 관통한다. 물리 설정(연속 충돌 등)으로 막는 대신 **"낄 수 있는 틈이 애초에 생기지 않게"** 배치 단계에서 차단하는 방식을 택했다 — 벽과의 틈이 사람이 지나갈 수 없는 폭(1.0m 미만)이면 벽에 딱 붙여 틈을 0으로 만든다. 방을 벗어나는 배치는 안쪽으로 되돌린다. 보조 안전장치로 벽 두께를 0.2 → 0.6m로 보강했다(안쪽 면 위치는 유지).
- **세부 변경점**:
  - 가구 크기 약 1.35배: 화분 0.75m / 러그 2.7m / TV 1.55m / 책상 1.9m / 침대 scale 1.35
  - 마우스 휠로 고스트를 15°씩 회전 (`_ghostYaw`). 고스트 생성 시 시선 방향으로 초기화되고 이후 휠로만 조절
  - `RoomDecor.IsPlacingFurniture` 정적 플래그 신설 → 배치 중에는 `Player_ItemPickup`이 휠 슬롯 전환을 양보 (같은 입력의 이중 사용 방지)
  - `SnapAgainstWalls` / `ResolveAxis` 신설 — 축별로 벽까지 남은 틈을 계산해 스냅/되돌림
  - 벽·바닥·천장을 두껍게 재구성, 문은 남쪽 벽 안쪽 면에 재부착
  - 매출 카운트업 5초 → **3초** (효과음 10~13초 구간). 숫자 속도는 `COUNTUP_SFX_END - START` 파생 상수라 자동으로 함께 줄어든다
- **미완료**: 재료 신청 UI(`SupplyOrderUI`) 태블릿 쇼핑 페이지화 — 다음 작업

### 🕒 [2026-07-31 19:15] - 재료 신청 UI 태블릿 쇼핑 페이지화 + 시계 배속 상향
- **변경 목적**: 재료 신청 창만 구형 목록 UI로 남아 있어 방 가구 상점과 시각 언어가 어긋남. 테스트용 시계 배속도 상향
- **수정/추가된 파일**:
  - [SupplyOrderUI.cs](file:///C:/mainproject/Assets/Scripts/SupplyOrderUI.cs) (UI 조립부 재작성)
  - 재료 썸네일 PNG 11종 (신규 — Assets/_Project/Resources/UI/Ingredients)
  - Maps.unity (수정 — TimeManager 시계 배속)
- **ADR-1 (로직 보존 범위)**: 수량 조절·누적 결제·차액 청구·재고 상한(`ChangeQuantity` / `Confirm` / `GetOrderCap` / `GetSelectionTotal`)은 **한 줄도 건드리지 않고**, `BuildCanvas`·`BuildRow` 등 조립부만 교체했다. 신청 흐름은 이미 검증된 로직이라 UI 개편으로 회귀를 만들 이유가 없다.
- **ADR-2 (썸네일 로딩 경로)**: 재료 썸네일은 런타임에 이름으로 찾아야 해서 `Resources.Load`가 필요하다. 한글 파일명을 Resources 경로로 쓰는 것은 플랫폼별 인코딩 위험이 있어, **재료명 → 로마자 파일명 매핑 테이블**(`THUMB_NAMES`)을 두고 파일은 로마자로 저장했다.
- **세부 변경점**:
  - 목록형 다크 패널 → 태블릿(베젤 + 손 + 아래에서 기울며 올라오는 연출) 안의 흰 쇼핑 페이지
  - 주황 브랜드 상단바("COOK 마트") + 좌측 CATEGORY + 5열 상품 카드 그리드 + 하단 합계/확정 바
  - 카드: 썸네일 · 재료명 · 창고 재고/수용량 · 개당 단가 · [-] 수량 [+]
  - 썸네일은 선반의 실제 재고 오브젝트를 아이소메트릭으로 오프스크린 렌더해 추출
  - `CreateText`/`CreateButton`에 앵커 파라미터 추가 — 카드 내부는 카드 위쪽 끝 기준으로 쌓는다(중앙 앵커로 두면 요소가 카드 밖으로 튀어나간다)
  - `verticalOverflow = Overflow` — 한글 줄 높이가 박스를 넘어 글자가 통째로 사라지던 문제 방지
  - 카드 높이 190/간격 10 — 3행이 하단 합계 바에 물리지 않는 최대치로 실측 조정
  - TimeManager 시계 전용 배속 50 → **80** (씬 설정상 키는 F7이 아니라 **M**)

---

## 📌 12단계: 브랜딩 교체 · 아이콘 색 통일 · 청소 시스템 철거

### 사용자 지시 프롬프트 원문
> 메인메뉴씬의 로고이미지 이 두번째 사진 배경 지워서 로고 바꿔줘

> ㅋㅋㅋ 이거 COOK마트 COOK팡으로 바꿔줘 쿠팡같이 ㅋㅋㅋ 근데 저작권에 안 걸리겠지..

> 그리고 재료들이 너무 밝아보여 아 그리고 우리 전에 재료가 보관함에 들어갔다가 어두워지면 다시 재료를 집었을 때 어두운 색으로 인벤토리에 들어온다고 했던 말 기억나? 지금 트레이도 그래서 트레이도 인벤토리 색은 하나로 통일해줘. 글고 대걸레는 이제 집을 수 없게 해주고, 오염물 생기는것도 아예 지워줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (에셋 교체 시 GUID 보존)**: 새 로고를 별도 파일로 추가하지 않고 기존 `game_logo.png`에 덮어썼다. Unity의 참조는 경로가 아닌 `.meta`의 GUID로 걸리므로, 같은 파일에 쓰면 `MainMenu.unity`의 `m_Sprite` 참조가 자동 유지된다. 새 파일을 만들면 병합 불가능한 씬 YAML을 직접 수정해야 해서 팀 규칙(6-5)상 위험이 더 크다.
- **ADR-2 (아이콘 색 통일 — 캐시 키 재정의)**: `ItemIconGenerator`의 캐시 키를 **GameObject 인스턴스 → 종류(정규화 이름)** 로 바꿨다. 개체별로 촬영하면 같은 물건도 촬영 시점의 씬 상태에 따라 다른 색으로 영구 고착된다. 종류당 1장만 찍어 공유하면 색 불일치가 구조적으로 불가능해진다. 부수적으로 촬영 횟수가 O(개체 수) → O(종류 수)로 줄어든다.
- **ADR-3 (촬영 환경 결정화)**: 캐시 키만 바꾸면 "최초 1장이 어둡게 찍히면 전체가 어두워지는" 위험이 남는다. 그래서 촬영 시 씬 조명 잔재를 모두 차단했다 — 복제본 렌더러의 `lightmapIndex`/라이트프로브/리플렉션프로브 해제(정적 오브젝트가 베이크된 실내 조명을 물고 오는 경로), `_EMISSION` 해제(줍기 하이라이터 발광이 펄스 위상대로 섞이는 경로), 촬영 중 안개 off. 기존의 씬 라이트 off + 스튜디오 조명 교체와 합쳐 촬영 환경이 완전히 결정론적이 되었다.
- **ADR-4 (씬 편집 방식 — 수작업 YAML)**: 오염물 스포너 제거 대상이 4개 씬이었는데, 에디터로 열어 저장하면 재직렬화로 diff가 폭증해 팀 규칙 6-5(씬 병합 불가)에 정면으로 걸린다. GameObject/Transform/MonoBehaviour 블록 3개와 부모 자식 목록 1줄만 스크립트로 제거해 **씬당 정확히 55줄 삭제**의 순수 삭제 diff를 만들었다. 파일별 개행(Maps/AI_Maps/ServeMode=LF, MainMenuBackground=CRLF)을 감지해 유지했다.
- **ADR-5 (대걸레 비활성 방식)**: `Player_ItemPickup`에 이름 기반 예외 분기를 넣지 않고 `Mop.prefab`에서 `PickupableItem` 컴포넌트만 제거했다. 줍기 시스템은 컴포넌트 유무로 대상을 판정하는 구조라, 데이터(프리팹) 쪽을 고치는 것이 로직에 특수 케이스를 심는 것보다 결합도가 낮다. 모델은 소품으로 그대로 남는다.

### 🕒 [2026-08-03 13:20] - 로고 교체 · COOK팡 · 아이콘 색 통일 · 대걸레/오염물 제거
- **변경 목적**: 메인메뉴 로고 갱신, 재료 신청 UI 브랜딩 변경, 인벤토리 아이콘 색 불일치 해소, 사용하지 않는 청소(오염물) 시스템 철거
- **수정/추가된 파일**:
  - [game_logo.png](file:///C:/mainproject/Assets/game_logo.png) (수정 — 1380×742 투명 배경으로 교체, GUID 유지)
  - [SupplyOrderUI.cs](file:///C:/mainproject/Assets/Scripts/SupplyOrderUI.cs) (수정 — 상단바 문구)
  - 재료 썸네일 PNG 11종 (수정 — 감광)
  - [ItemIconGenerator.cs](file:///C:/mainproject/Assets/Scripts/UI/ItemIconGenerator.cs) (수정 — 캐시 키 + 촬영 결정화)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정 — TrayIconSync 등록 제거)
  - ServeModeTrayIconSync.cs (삭제)
  - [Mop.prefab](file:///C:/mainproject/Assets/Assets_Used/Mop.prefab) (수정 — PickupableItem 제거)
  - Contamination.cs / ContaminationSpawner.cs / Player_MopCleaning.cs (삭제)
  - [Player.prefab](file:///C:/mainproject/Assets/Prefabs/Player.prefab), [AI.prefab](file:///C:/mainproject/Assets/Prefabs/AI.prefab) (수정 — Player_MopCleaning 컴포넌트 제거)
  - Maps / AI_Maps / MainMenuBackground / ServeMode .unity (수정 — CleaningSystem 오브젝트 제거)
  - SI_Prop_SauceSpill_Red / _Yellow / SI_Prop_WaterSpill_01 .prefab (수정 — Contamination 컴포넌트 제거)
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs), [TeleopReplayPlayer.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopReplayPlayer.cs) (수정 — 입력 차단 목록에서 Player_MopCleaning 제외)
- **세부 변경점**:
  - 로고: 불투명 bbox `(84,92)~(1464,834)` 크롭으로 여백 제거. 비율 1.885 → 1.860
  - 상단바 `"  COOK  마트 — 재료 신청"` → `"  COOK팡 — 재료 신청"`
  - 썸네일: 배경 `RGB(242,242,245)` 는 보존하고 오브젝트 픽셀만 0.82배. 경계 픽셀은 배경 색거리에 비례한 가중치로 부분 적용해 회색 테두리 방지 (예: 패티 윗면 `(255,211,172)` → `(209,173,141)`, R채널 클리핑 해소)
  - `GetTypeKey()` 신설 — `"Potato (Clone)"`, `"ServingTray (1)"` 등 괄호 접미사를 벗겨 종류 키로 정규화
  - `.materials`로 만든 사본은 렌더러 파괴 시 자동 회수되지 않으므로 촬영 후 명시적 파기(누수 차단)
  - 트레이 적재 상태별 아이콘 재촬영 기능은 종류별 캐시와 상충하므로 제거 — 트레이는 항상 동일 아이콘
- **잔여 사항**: `Assets/_Recovery/0.unity`(복구용 백업 씬)에 ContaminationSpawner 참조가 남아 있으나 빌드/작업 대상이 아니라 손대지 않음

---

## 📌 13단계: 썸네일 재촬영 · 레시피북 입력 게이트

### 사용자 지시 프롬프트 원문
> 음료가 왜이래!!!! 베이컨도 좀 색이 이상한디...? 너무 허얘

> 그리고 저 창 떴을땐 탭(레시피북) 못 누르게 해줘.

> 글고 레시피북 킨 상태에서도 F 못 누르게 해주고

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (후보정 포기 → 재촬영)**: 12단계에서 넣은 감광 후보정은 음료·베이컨에 통하지 않았다. 원인은 노출 부족이 아니라 **채널 클리핑**이었다 — 음료 컵 본체가 `(255,255,255)` 11,970px, 베이컨이 `(255,255,255)` 7,713px로 R·G 채널이 255에 붙어 정보가 이미 소실된 상태였다. 어떤 곱셈·감마 커브로도 분홍색을 복원할 수 없으므로, 3D 원본에서 노출을 낮춰 다시 찍는 것 외에는 답이 없다고 판단했다.
- **ADR-2 (촬영 원본 = 씬의 실제 선반 재고)**: 프리팹을 직접 지목하는 대신 열린 Maps 씬에서 이름 접두사로 실제 선반 재고 오브젝트를 찾아 촬영했다. 프리팹 후보가 갈리는 항목(토마토는 Ingredients/Organic 두 종, 음료는 Drink/Cola/CupEmpty)에서 "플레이어가 실제로 보는 물건"과 썸네일이 어긋나지 않게 하기 위함이다. 확인 결과 음료의 정체는 **CupEmpty(흰 컵, 알베도 0.95)** 였고, 이것이 클리핑의 근본 원인이었다.
- **ADR-3 (에디터 상태 오염 방지)**: 촬영 스크립트가 사용자가 열어 둔 Maps 씬을 더럽히지 않도록, 임시 카메라·조명·복제본을 전부 `HideFlags.HideAndDontSave`로 생성했다(직렬화 대상에서 제외). 씬 조명과 `RenderSettings`는 껐다가 같은 동기 블록 안에서 원복했다. 촬영 전후 `scene.isDirty`가 모두 False임을 확인했다.
- **ADR-4 (노출값 0.65 채택)**: 디렉셔널 0.65/0.85 두 세트를 렌더해 클리핑률로 비교했다. 0.85는 빵·치즈가 따뜻해지지만 베이컨이 23.2% 재클리핑되어 사용자가 지적한 문제로 되돌아간다. 0.65에서 베이컨·패티·양파·빵 모두 클리핑 0%를 달성했고, 음료만 25%가 남지만 이는 흰 컵의 물리적 특성이라 형태 판독에는 지장이 없다. **지적된 항목을 지키는 쪽**으로 0.65를 택했다.
- **ADR-5 (F 차단 = 정적 플래그 + 가드절)**: 프로젝트에 중앙 입력 매니저가 없고 F를 읽는 지점이 10개로 흩어져 있다(ESC 설정창조차 이동/카메라 컴포넌트만 끄고 F는 통과시킨다). 새 입력 시스템을 도입하는 대신 기존 `RoomDecor.IsPlacingFurniture` 관례를 따라 `RecipeBookUI.IsBookOpen` 정적 프로퍼티를 노출하고, 각 소비 지점에 조건 한 개씩만 추가했다. 정적 플래그는 씬을 넘어 살아남아 F가 영구 차단될 수 있으므로 `OnDisable`에서 반드시 내린다.

### 🕒 [2026-08-03 14:05] - 재료 썸네일 재촬영 · 레시피북 열림 중 Tab/F 차단
- **변경 목적**: 음료·베이컨 썸네일의 색 왜곡 해소, 재료 신청 창/레시피북이 떠 있는 동안의 입력 충돌 제거
- **수정/추가된 파일**:
  - 재료 썸네일 PNG 11종 (수정 — 씬 원본에서 재촬영, GUID/meta 유지)
  - [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정 — IsBookOpen 정적 프로퍼티, SupplyOrderUI 열림 중 Tab 차단, OnDisable 초기화)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs), [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs), [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs), [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs), [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs), [ServingMat.cs](file:///C:/mainproject/Assets/Scripts/ServingMat.cs), [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs), [SupplyKiosk.cs](file:///C:/mainproject/Assets/Scripts/SupplyKiosk.cs), [DeliveryBox.cs](file:///C:/mainproject/Assets/Scripts/DeliveryBox.cs), [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — F 가드절 각 1개소)
- **세부 변경점**:
  - 촬영 파라미터: 256×256, 배경 `RGB(242,242,245)`, 쿼터뷰 직교, 디렉셔널 0.65 / 주변광 1.0 / 안개 off / 라이트맵·프로브 해제
  - 결과: 베이컨 `(212,165,144)` 분홍 줄무늬 복원, 패티 `(131,92,82)` 생고기색 복원, 음료는 빨대까지 형태 판독 가능
  - 재료 원본 매핑 확정 — 치즈=`cheese`, 양파=`onion`, 토마토=`SI_Food_Organic_Tomato`, 음료=`CupEmpty`
  - 재료 신청 창이 열려 있으면 Tab을 소비하지 않는다. 태블릿 뒤에 책이 남아 Tab이 막히는 교착을 막기 위해 이때 펼쳐진 책은 함께 덮는다
  - `IngredientProcessor`는 그릴 자동 가공이 입력과 무관하게 계속 돌아야 하므로 상단 일괄 차단이 아니라 F 입력 지점 2곳에만 가드를 넣었다
  - `SupplyKiosk`는 여는 분기만 막고 닫는 분기(F/ESC)는 열어 두었다 — 창이 뜬 상태를 되돌릴 길을 항상 보장
  - 슬롯 선택(1~5)과 마우스 휠은 차단 대상에서 제외 (사용자 지시는 F 한정)

---

## 📌 14단계: 방 꾸미기 개선 — 회전/배치 버그 수정, 방 확장, 바닥재

### 사용자 지시 프롬프트 원문
> 이거 도는 각도를 좀 더 세세하게 해줘 일자로 되지가 않네 글고 버그 있다 가구 들은 상태로 다른 가구위에다가 f로 배치하려고 F 누르면 갑자기 다른 가구가 들어져. 글고 방 넓이 넓힐 수 있는것도 추가해주고, 벽지 구매하면 인벤토리에 지금 흰색으로 뜨는데 고른 색에 맞게 해줘. 그리고 바닥 색도 바꿀 수 있게 해주고, 인벤토리에 또 영어로 써져있는데 한국어로 바꿔줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (회전 — 스텝이 아니라 기준점이 문제)**: "일자로 안 된다"의 원인은 스텝 크기(15°)가 아니라 **초기값**이었다. `_ghostYaw`를 카메라의 임의 yaw로 잡은 뒤 15°씩 더하면 격자가 임의 오프셋 위에 놓여 0/90/180°에 영원히 도달하지 못한다. 초기값을 가장 가까운 90°로 스냅해 격자를 정각에 정렬하고, 그 위에서 스텝을 5°로 낮춰 미세 조정을 얹었다.
- **ADR-2 (F 충돌 — 플래그로는 부족, 프레임 래치 필요)**: `RoomDecor`(실행순서 0)가 `PlaceFurnitureAtGhost` 안에서 `ClearGhost()`로 `IsPlacingFurniture`를 즉시 내리는데, `Player_ItemPickup`은 실행순서 150이라 **같은 프레임 뒤쪽**에서 이미 내려간 플래그를 보고 방금 놓은 가구를 도로 집는다. 상태 플래그만으로는 이 창을 막을 수 없어 `InteractConsumedThisFrame`(프레임 번호 래치)를 함께 뒀다. 또한 배치 중에는 `CurrentPickupCandidate` 양보 가드를 끄지 않으면 "놓으려던 F"가 조준한 가구를 집는 쪽으로 새어 나간다.
- **ADR-3 (벽지 아이콘 — 13단계 회귀 수정)**: 13단계에서 아이콘 캐시 키를 종류(이름)로 바꿨는데, 벽지는 색이 달라도 전부 `Furniture_Wallpaper`라 **먼저 산 색의 아이콘이 모든 색에 고정**됐다. 키에 첫 렌더러의 재질 색을 붙여(`이름#R,G,B`) 해결했다. `sharedMaterial`은 인스턴스 재질이 꽂혀 있으면 그것을 돌려주므로 런타임 틴트가 그대로 반영되고, 틴트가 없는 물건(트레이·재료)은 색이 같아 종류 통합이 유지된다.
- **ADR-4 (방 확장 — 상수를 런타임 값으로)**: `ROOM_HALF` 상수를 `RoomHalf` 프로퍼티로 바꾸고 확장 단계에서 유도했다. `ResolveAxis`가 static이라 프로퍼티에 접근할 수 없어 방 반폭을 인자로 넘기는 형태로 바꿨다. `IsInsideRoom`의 고정 마진(6m)도 함께 확장 연동했다 — 그대로 두면 넓힌 방의 바깥쪽에 놓은 가구가 "방 밖"으로 판정돼 저장에서 통째로 누락된다.
- **ADR-5 (바닥재 — 씬 데이터 무수정)**: 상점 카탈로그는 씬에 직렬화된 배열이라 항목 추가가 곧 씬 diff다. 바닥재는 벽지 항목을 **런타임에 복제**해 카테고리와 이름만 바꾸는 방식으로 만들어 씬을 전혀 건드리지 않았다. 롤 프리팹·색 스와치·가격을 벽지와 공유하므로 나중에 색을 추가하면 벽지·바닥에 동시에 반영된다. 용도 구분은 생성 시 오브젝트 이름(`Furniture_Floor`)으로만 한다.
- **ADR-6 (구 세이브 호환)**: `RoomSaveData`에 필드를 추가하면 JsonUtility가 구 세이브에서 필드 초기값을 그대로 남긴다. `floorColor`를 흰색으로 초기화하면 **기존 세이브의 바닥이 흰색으로 덮인다**. 알파 0을 "저장된 적 없음" 센티넬로 써서 구 세이브는 바닥을 건드리지 않게 했다.

### 🕒 [2026-08-03 14:50] - 가구 회전/배치 수정 · 방 확장 5단계 · 바닥재 시공 · 인벤토리 한글화
- **변경 목적**: 방 꾸미기 조작 버그 2건 수정, 벽지 아이콘 회귀 수정, 방 확장·바닥재 신규 기능, 인벤토리 표기 한글화
- **수정/추가된 파일**:
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — 회전 스냅, F 래치, 방 확장, 바닥재 시공, 세이브 필드)
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정 — 바닥/방 확장 카테고리, 생성 항목, Buy 분기)
  - [ItemIconGenerator.cs](file:///C:/mainproject/Assets/Scripts/UI/ItemIconGenerator.cs) (수정 — 캐시 키에 틴트 접미사)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 배치 중/소비된 F 양보)
  - [Inventory_UI.cs](file:///C:/mainproject/Assets/Scripts/UI/Inventory_UI.cs) (수정 — 가구 7종 한글명)
- **세부 변경점**:
  - 회전: 초기 yaw를 시선 방향의 최근접 90°로 스냅, `ROTATE_STEP` 15° → 5°
  - 방 확장: 최대 5단계, 단계당 $300, 한 변 8.2m → 최대 18.2m (단계당 +2m). Lv0 계산값이 씬 원본(`wallCenter 4.40 / slab 9.40 / doorZ -4.03`)과 정확히 일치함을 검증
  - 확장 시 바닥·천장 슬래브, 벽 4면의 위치·길이, 남쪽 벽의 문이 함께 이동한다
  - 바닥재: 상점 "바닥" 탭 → 구매 → 바닥 조준 F 시공 (벽지와 동일 조작)
  - 인벤토리 한글명: 벽지 / 바닥재 / 침대 / 책상 / 화분 / 러그 / TV
- **미검증**: 플레이 모드 실행은 하지 않았다. 방 확장 시 벽/문의 실제 배치와 확장 후 문 통과 동작은 인게임 확인이 필요하다

---

## 📌 15단계: 플레이 분량 확정 — F7 배속 100배, 10일차 종료

### 사용자 지시 프롬프트 원문
> 아 f7? 눌렀을 때 시간 80배 빠르게 흐르는거 100배로 바꿔저ㅜ

> 글고 지금 하루에 08시부터 18시까지 하면 현실 시간으로 몇분이지? 아니 일단은 Maps만 해줘.

> 3일 하면 45분이니까... 10일까지로 만들까? 플레이 타임 총 2시간은 나오게

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (하루 길이 유지)**: 하루는 준비 5분(24배) + 영업 10분(48배) = 현실 15분, 마감은 취침 전까지 최대 5분이다. 10일이면 필수 150분으로 목표(2시간)를 30분 초과하지만, 사용자가 하루 길이를 줄이지 않고 15분을 유지하는 쪽을 택했다. 시간 수치는 손대지 않았다.
- **ADR-2 (마지막 날은 다음날로 넘기지 않는다)**: `SleepToNextDay`는 `Day++` 직후 `SaveManager.SaveCurrentGame()`을 호출한다. 10일차 밤에 그대로 호출하면 **존재하지 않는 11일차가 세이브에 남아** 이어하기가 즉시 종료 상태로 시작한다. 그래서 마지막 날 밤에는 `SleepToNextDay` 자체를 건너뛰어 날짜·저장을 모두 동결하고 메인메뉴로 나간다.
- **ADR-3 (정산서를 결과 화면으로 대용)**: 결과 화면은 나중에 만들기로 했으므로, 마지막 날은 셔터를 올리지 않고 정산서를 마지막 화면으로 남긴 뒤 페이드로 전환한다. 우상단 문구도 "슬롯 N 저장 완료" 대신 "10일차 영업 종료"로 바꿔, 저장하지 않았다는 사실이 화면과 어긋나지 않게 했다.
- **ADR-4 (씬 수정 회피)**: `_mainMenuSceneName`을 새 SerializeField로 추가했는데, 씬 YAML에 없는 필드는 Unity가 C# 초기값("MainMenu")으로 역직렬화하므로 씬 파일을 건드리지 않고도 값이 들어간다. 빌드 세팅에 MainMenu 씬이 등록·활성 상태임을 확인했다.

### 🕒 [2026-08-03 15:35] - F7 시계 배속 100배 · 10일차 종료 판정
- **변경 목적**: 테스트용 시계 배속 상향, 플레이 분량을 10일로 확정
- **수정/추가된 파일**:
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — `_debugClockFastMultiplier` 80 → 100, 1줄)
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정 — `FINAL_DAY` 상수, `IsFinalDay` 프로퍼티)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 마지막 날 밤 분기, 메인메뉴 복귀, `_mainMenuSceneName` 필드)
- **세부 변경점**:
  - F7 시계 전용 배속 100배 (Maps만. AI_Maps·ServeMode는 코드 기본값 50 유지)
  - `FINAL_DAY = 10` — 10일차 취침 시 날짜를 넘기지 않고 정산서를 보여준 뒤 페이드로 메인메뉴 복귀
  - 마지막 날 우상단 문구를 "10일차 영업 종료"로 교체 (저장이 일어나지 않으므로)
  - `ScreenFader`는 `Scripts.UI`가 아니라 전역 `UI` 네임스페이스라 `global::UI.ScreenFader`로 호출
- **미구현/미검증**: 최종 결과 화면(총 매출·서빙 수 등)은 미작성. 플레이 모드로 10일차까지 진행한 실검증은 하지 않았다

---

## 📌 16단계: 신규 메뉴 2종 — 치킨(5일차) · 새우버거(6일차)

### 사용자 지시 프롬프트 원문
> 새우도 베이컨처럼 두개가 한 세트인거로 하고, 그릴에 구울 수 있게 해줘. 구우면 좀 더 빨간색으로 되게 해주고, 치킨도 두개가 한쌍으로 하자. 튀김기에 굽는거로 해줘. 그럼 치킨이랑 새우 배치를 좀 바꿔야될듯?

> 아니 새우 버거 만들어줘. maps 나만 건드리고 있어. 새우버거 레시피는 번 + 새우 + 패티 + 양상추 + 양파 + 피클 + 번 이렇게 해줘.

> 치킨은 그냥 치킨으로 하자

> 5일차에 치킨, 6일차에 새우버거, 7일차에 쿠키, 8일차에 브라우니 하기로 했잖아

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (세트 = 프리팹 구조, 코드 아님)**: "두 개가 한 세트"를 수량 필드로 표현하지 않고 `BaconRaw.prefab`의 기존 규약(루트에 `PickupableItem` 1개 + 자식 메시 2개)을 그대로 복제했다. 줍기·가공·수납은 전부 "루트 1개 = 아이템 1개"를 전제로 동작하므로, 데이터(프리팹) 쪽에서 세트를 표현하면 `Player_ItemPickup`/`IngredientProcessor`/`IngredientBin` 어디에도 특수 분기가 필요 없다. 세트 1개가 곧 재고 1, 가공 1회, 수납 1개다.
- **ADR-2 (색 변경 = 아틀라스 텍스처 부분 복제)**: SimpleShopInteriors 프랍은 전부 공용 아틀라스 머티리얼을 쓴다. ① `_Color` 틴트 곱셈은 어둡게만 가능해 "생치킨을 허옇게"를 만들 수 없고, ② 단색 머티리얼 교체는 치킨 다리의 **뼈(밝은 베이지)까지 살 색으로 덮는다**. 그래서 아틀라스 PNG를 복제한 뒤 해당 UV 영역 안에서 **살 색 판정(R>G>B, R−B>40, R<200)에 걸린 픽셀만** 치환했다. 뼈는 R≈G≈B라 판정에서 제외되어 원본 색을 유지한다. 명암 계조는 원본 밝기를 생닭색 대역으로 재매핑해 보존했다.
- **ADR-3 (`Fried_` 접두사 충돌 — 사전 차단)**: 히터 포장대의 조건이 `sourceNamePrefix: Fried_`로 넓어, 튀긴 치킨(`Fried_Chicken`)을 히터에 넣으면 감자튀김 포장(`Packed_Fries`)으로 둔갑한다. 씬의 히터 조건과 `InteractionSystem.ITEM_TABLE`의 `("fries", "Fried_")`를 **둘 다 `Fried_PotatoFried`로 좁혔다**. 세 씬(Maps/AI_Maps/ServeMode)의 튀김기가 모두 같은 `PotatoFried.prefab`(guid 9a76a5d0…)을 쓰는 것을 확인해, 이 축소가 AI 학습용 씬의 감자튀김 흐름을 깨지 않음을 검증했다.
- **ADR-4 (치킨 = 조립 메뉴가 아니라 기계 조리 메뉴)**: 치킨을 버거 재료로 넣지 않고 감자튀김·콜라와 같은 경로(`ServingTray._machineMenus`)에 얹었다. 덕분에 `IngredientType`에 Chicken을 추가할 필요도, 재료통 칸을 만들 필요도 없다. 부수 효과로 `Customer.ChooseOrderItems`의 세트 판정(`ingredients.Count > 0`이면 버거)에서 치킨이 자동 제외되어 **단품으로만 주문**된다 — AI가 모르는 조합이 나오지 않아야 한다는 제약과도 맞는다.
- **ADR-5 (재료통 10칸 — 카운터 폭이 진짜 제약)**: 진열대 9칸이 간격 0.75로 x −3~+3에 꽉 차 있고 부모 카운터 폭은 6.938m(±3.469)다. 10번째 칸을 x=3.75에 붙이면 상판 밖(월드 16.25 vs 상판 끝 15.969)으로 나간다. 간격을 0.69로 좁히고 칸 콜라이더 폭을 0.70→0.65로 줄여 10칸이 9.070~15.930에 들어가게 했다(상판 안, 칸 사이 0.04 여유로 조준 구분 유지). 새우 칸은 육류 그룹(패티·베이컨) 옆에 두어 `RecipeBoard.DISPLAY_ORDER`(재료통 진열 순서와 일치시키는 규약)와 함께 갱신했다.
- **ADR-6 (선반 배치 — 마리 수 보존)**: 세트로 묶으면 한 자리 폭이 2배가 된다. 재고량(마리 수)을 유지하는 쪽을 택해 새우 8열×2단(16마리) → **4열×2단 8세트**, 치킨 6열×2단(12마리) → **3열×2단 6세트**로 열 수를 절반으로 줄이고 간격을 2배로 벌렸다. 실측 결과 세트 폭(새우 0.461 / 치킨 0.505)이 열 간격(0.52 / 0.65)과 선반 깊이(0.54) 안에 들어오고, `ShelfSlot`의 세로줄 판정 반경(0.25)보다 열 간격이 커서 줄 구분도 유지된다.

### 🕒 [2026-08-03 17:07] - 새우/치킨 세트화 · 그릴/튀김기 가공 · 치킨·새우버거 메뉴 등록
- **변경 목적**: 새우·치킨을 베이컨과 같은 2개 1세트 재료로 만들고 각각 그릴/튀김기 가공을 붙인 뒤, 치킨(단품)과 새우버거(조립 메뉴)를 판매 메뉴로 등록
- **수정/추가된 파일**:
  - [SimpleShopInterior_ChickenRaw.png](file:///C:/mainproject/Assets/Assets_Used/SimpleShopInterior_ChickenRaw.png), [SimpleShopInterior_ShrimpCooked.png](file:///C:/mainproject/Assets/Assets_Used/SimpleShopInterior_ShrimpCooked.png) (신규 — 아틀라스 부분 복제)
  - [M_ChickenRaw.mat](file:///C:/mainproject/Assets/Assets_Used/M_ChickenRaw.mat), [M_ShrimpCooked.mat](file:///C:/mainproject/Assets/Assets_Used/M_ShrimpCooked.mat) (신규)
  - [ShrimpRaw.prefab](file:///C:/mainproject/Assets/Assets_Used/ShrimpRaw.prefab), [Shrimp.prefab](file:///C:/mainproject/Assets/Assets_Used/Shrimp.prefab), [ChickenRaw.prefab](file:///C:/mainproject/Assets/Assets_Used/ChickenRaw.prefab), [Chicken.prefab](file:///C:/mainproject/Assets/Assets_Used/Chicken.prefab) (신규 — 2개 1세트)
  - [Menu_ShrimpBurger.asset](file:///C:/mainproject/Assets/_Project/ScriptableObjects/Menu/Menu_ShrimpBurger.asset), [Menu_Chicken.asset](file:///C:/mainproject/Assets/_Project/ScriptableObjects/Menu/Menu_Chicken.asset) (신규)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 선반 재배치, 가공대 레시피 3건, 재료통 10칸, 트레이 11개, 주문 후보, 레시피판/북)
  - [MenuItemData.cs](file:///C:/mainproject/Assets/_Project/Scripts/Data/MenuItemData.cs) (수정 — `IngredientType.Shrimp`)
  - [MenuUnlocks.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MenuUnlocks.cs) (수정 — chicken 5일차, burger_shrimp 6일차)
  - [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs) (수정 — 재료 테이블, 새우버거 레시피, 원물 안내)
  - [InteractionSystem.cs](file:///C:/mainproject/Assets/Scripts/InteractionSystem.cs) (수정 — 아이템 ID 4종, fries 매핑 축소)
  - [RecipeBoard.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBoard.cs) (수정 — 표기 순서·한글명)
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정 — 새우 $1.2 / 치킨 $1.5 원가)
- **세부 변경점**:
  - 조리 흐름: 생새우(선반) → 그릴 3초 → `Cooked_Shrimp` → 재료통 "구운 새우" → 조립 / 생치킨(선반) → 튀김기 3초 → `Fried_Chicken` → 트레이 직접 적재
  - 새우버거 = 번아래+새우+패티+양상추+양파+피클+번위, $22, 조리 14초 (레시피 6종 → 7종)
  - 치킨 = 재료 없는 기계 조리 메뉴, $10, 조리 6초
  - 선반: 새우 4열×2단(x ±0.26/±0.78), 치킨 3열×2단(x −0.65/0/+0.65). 단 높이(y)는 기존 값 유지
  - 재료통 진열: 번아래·번위·패티·베이컨·**새우**·양상추·양파·피클·토마토·치즈 (간격 0.69, 콜라이더 폭 0.65)
  - 정적 검증 통과: 그릴/튀김기 산출 이름 → 재료통 수납 → 조립대 재료 인식(`Cooked_Shrimp`→새우) → 새우버거 판정 → 트레이 기대 이름(`Burger_새우버거`/`Fried_Chicken`) → 해금일(5/6일차). 클래식버거 판정 회귀 없음
- **미검증/잔여**: 플레이 모드 실행 검증은 하지 않았다(에디트 모드 정적 검증만). AI_Maps·ServeMode 씬은 의도적으로 손대지 않았다(치킨·새우가 없어 히터 조건 축소가 불필요). 4일차 이전 맵에도 새우·치킨 **모델은 선반에 상시 노출**된 상태다 — 해금일 전 비활성화가 필요하면 별도 작업. 쿠키(7일차)·브라우니(8일차)는 미착수

### 🕒 [2026-08-03 17:35] - 세트 조각 배치 교정 · 레시피북 마우스 커서 제거
- **변경 목적**: 새우 세트의 두 마리가 벌어져 보이고 치킨 두 다리가 겹쳐 한 덩어리로 뭉개지는 문제, 레시피북을 펴면 마우스 커서가 뜨는 문제
- **수정/추가된 파일**:
  - [ShrimpRaw.prefab](file:///C:/mainproject/Assets/Assets_Used/ShrimpRaw.prefab), [Shrimp.prefab](file:///C:/mainproject/Assets/Assets_Used/Shrimp.prefab) (수정 — 조각 간격 ±0.115→±0.075, 회전 15/−15→10/16으로 같은 방향 정렬)
  - [ChickenRaw.prefab](file:///C:/mainproject/Assets/Assets_Used/ChickenRaw.prefab), [Chicken.prefab](file:///C:/mainproject/Assets/Assets_Used/Chicken.prefab) (수정 — 두 다리를 x축 겹침에서 z축 앞뒤 나란히로: 위치 z ±0.075, 회전 68/74)
  - [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정 — `SetPlayerControlLocked`가 펼침 상태에서도 커서를 잠근 채 유지)
- **세부 변경점**:
  - 치킨은 다리 길이축(로컬 z 0.374)이 회전 40°/50°에서 서로 파고들어 실루엣이 하나로 합쳐졌다. 회전을 70° 부근(길이축이 선반 가로와 나란해지는 각도)으로 바꾸고 오프셋을 깊이 방향으로 돌려 두 다리가 평행하게 놓이도록 했다
  - 교정 후 실측: 새우 세트 가로 0.374(열간격 0.52) / 치킨 세트 가로 0.396·깊이 0.395(선반 깊이 0.54) — 모두 여유 안
  - 레시피북은 좌우 방향키로 장을 넘길 수 있어(기존 구현) 커서 없이도 조작에 지장이 없다. 화살표 버튼은 페이지 잔량 표시로 남지만 클릭 대상은 아니게 된다

### 🕒 [2026-08-03 17:48] - 생치킨 색 재조정 (순백 → 생닭 분홍빛)
- **변경 목적**: 생치킨이 순백에 가까워 조명 아래에서 플라스틱처럼 보이는 문제
- **수정/추가된 파일**: [SimpleShopInterior_ChickenRaw.png](file:///C:/mainproject/Assets/Assets_Used/SimpleShopInterior_ChickenRaw.png) (수정 — 원본 아틀라스에서 재생성, GUID 유지)
- **세부 변경점**:
  - 살 색 매핑을 `(226,203,190)~(248,227,215)` → `(203,165,155)~(230,193,183)`으로 낮췄다. 이전 값은 텍스처 단계에서 이미 밝아 조명·앰비언트를 받으면 흰색으로 클리핑됐다
  - R−G 차 약 38을 남겨 분홍빛 생고기 톤을 유지했다. 뼈(R≈G≈B) 판정 제외는 그대로라 뼈 색은 원본 유지
  - 변환은 반드시 **원본 아틀라스**에서 다시 수행한다 — 이미 변환된 파일에 재적용하면 살 판정(R<200)에 걸리지 않아 색이 누적되지 않는다

### 🕒 [2026-08-03 17:56] - 생치킨 색 재조정 (노란기 추가·명도 하향)
- **변경 목적**: 분홍빛 생닭색이 옅어 노란기를 더하고 더 진하게 해달라는 요청
- **수정/추가된 파일**: [SimpleShopInterior_ChickenRaw.png](file:///C:/mainproject/Assets/Assets_Used/SimpleShopInterior_ChickenRaw.png) (수정 — 원본 아틀라스에서 재생성, GUID 유지)
- **세부 변경점**:
  - 살 색 `(203,165,155)~(230,193,183)` → `(188,158,118)~(215,185,143)`. B 채널을 약 37 낮춰 노란기를 넣고 R을 15 낮춰 전체 명도를 내렸다
  - 채널 차이 R−G 30 / G−B 40 — 분홍 계열에서 황토·베이지 계열로 이동

### 🕒 [2026-08-03 18:04] - 생치킨 색 재조정 (채도 상향 — 명도 하향 오적용 수정)
- **변경 목적**: "더 진하게" 요청을 명도 하향으로 잘못 반영했던 것을 채도 상향으로 정정
- **수정/추가된 파일**: [SimpleShopInterior_ChickenRaw.png](file:///C:/mainproject/Assets/Assets_Used/SimpleShopInterior_ChickenRaw.png) (수정 — 원본 아틀라스에서 재생성, GUID 유지)
- **세부 변경점**:
  - 살 색 `(188,158,118)~(215,185,143)` → `(215,170,105)~(240,197,130)`
  - HSV 기준 S 0.37 → 0.51, V 0.74 → 0.84로 명도를 되돌리면서 채도만 올렸다 (색상 H는 35° 유지)
  - 상한을 240에 두어 조명·앰비언트 합산 시 R 채널이 255로 클리핑되지 않게 했다 (초기 순백 사고와 같은 원인 회피)

---

## 📌 17단계: 새우 소지 각도 · 방 가구 재배치 회귀 수정 · 천장 높이 1.8배

### 사용자 지시 프롬프트 원문
> 새우도 너무 빨개.. 오히려 흰끼있다가 익은게 기존 익히기 전 색으로 하는게 나을 것 같은데

> 새우가 손으로 집으면 각도가 바뀌는데 새우 각도 좀 그대로 해주고, 집에서 가구에 f 누르면 위치 수정할 수 있게 해줘. 있던 기능이 왜 없어졌나모르겠네 그리고 지금 천장이 너무 낮아서 집이 답답해 천장 좀 더 높여줘 지금 높이의 1.8배?

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (새우 색 구조 반전)**: 치킨과 같은 규약으로 통일했다 — **생 = 색을 바꾼 복제 텍스처, 익힘 = 원본 아틀라스**. 기존의 `M_ShrimpCooked`(빨강 강조)를 버리고 `M_ShrimpRaw`(흰기 도는 연분홍)를 새로 만들어 `ShrimpRaw.prefab`에 물리고, `Shrimp.prefab`은 원본 머티리얼로 되돌렸다. 쓰이지 않게 된 `M_ShrimpCooked.mat`·`SimpleShopInterior_ShrimpCooked.png`는 참조를 끊은 뒤 삭제했다.
- **ADR-2 (`SaveAsPrefabAsset`이 씬 링크를 끊는다 — 사고 기록)**: `LoadPrefabContents` → 수정 → `SaveAsPrefabAsset`으로 프리팹을 덮어쓰면 **기존 씬 인스턴스의 프리팹 연결이 끊어진다**. 그 결과 프리팹 머티리얼을 바꿔도 씬 재고에 반영되지 않았고(생새우가 계속 주황), 검증에서 `IsPartOfPrefabInstance`가 14개 전부 false로 나왔다. 조각 배치처럼 **먼저 반영된 것처럼 보이는 변경도 있어 발견이 늦었다**. 대응: 프리팹을 수정하면 씬 재고를 지우고 `PrefabUtility.InstantiatePrefab`으로 다시 까는 것을 고정 절차로 삼는다. 이 과정에서 치킨 세트가 7개로 하나 늘어나 있던 중복도 함께 정리됐다.
- **ADR-3 (가구 재배치 회귀 — 반대 방향 프레임 래치 누락)**: 빈손 F로 가구를 집으면 `Player_ItemPickup`(순서 150)이 집고, **같은 프레임에** `RoomDecor`(200)가 "손에 가구가 있다"고 보고 고스트를 세운 뒤 아직 살아 있는 그 F로 곧바로 도로 배치했다. 사용자에게는 "F를 눌러도 아무 일도 안 일어나는" 것으로 보인다. 14단계에서 방→줍기 방향 래치(`RoomDecor.InteractConsumedThisFrame`)만 만들고 **줍기→방 방향이 없었던 것이 원인**이다. `Player_ItemPickup.PickupConsumedThisFrame`(프레임 번호 래치)을 대칭으로 추가하고 `RoomDecor`가 F 처리 앞에서 확인하게 했다.
- **ADR-4 (천장 높이 — 상수와 씬 값을 함께 올린다)**: 벽 높이는 코드 상수(`WALL_HEIGHT`)가 방 확장 때 다시 씌우고, 천장·조명의 y는 씬 값이 유지된다. 둘 중 하나만 고치면 확장하는 순간 원래 높이로 되돌아간다. 상수 4.5→8.1과 씬의 벽/천장/조명 y를 같이 올렸다. `IsInsideRoom`의 상한(y<8f)도 고정값이라 새 천장(8.1)보다 낮아져 `WALL_HEIGHT + 2f`로 연동했다 — 그대로 뒀다면 높은 곳에 놓은 가구가 "방 밖"으로 판정돼 저장에서 누락된다.

### 🕒 [2026-08-03 18:30] - 새우 색 반전·각도 고정, 가구 F 재배치 복구, 천장 8.1m
- **변경 목적**: 새우 색 규약을 치킨과 통일, 손에 든 새우 각도 고정, 방 가구 재배치 기능 복구, 실내 답답함 해소
- **수정/추가된 파일**:
  - [SimpleShopInterior_ShrimpRaw.png](file:///C:/mainproject/Assets/Assets_Used/SimpleShopInterior_ShrimpRaw.png), [M_ShrimpRaw.mat](file:///C:/mainproject/Assets/Assets_Used/M_ShrimpRaw.mat) (신규)
  - M_ShrimpCooked.mat / SimpleShopInterior_ShrimpCooked.png (삭제 — 참조 없음)
  - [ShrimpRaw.prefab](file:///C:/mainproject/Assets/Assets_Used/ShrimpRaw.prefab), [Shrimp.prefab](file:///C:/mainproject/Assets/Assets_Used/Shrimp.prefab) (수정 — 머티리얼 교체, 조각 회전 10°/16° → 0°)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — `PickupConsumedThisFrame` 정적 래치)
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — 줍기 소비 프레임 확인, `WALL_HEIGHT` 4.5→8.1, `IsInsideRoom` 상한 연동)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 선반 재고 14세트 재배치, PlayerRoom 벽/천장/조명 높이)
- **세부 변경점**:
  - 새우 두 마리의 조각 회전을 0으로 통일 — 손에 들었을 때 `uprightFacing`만 적용되므로 선반에서와 같은 각도로 보인다
  - 방: 실내 높이 4.5m → 8.1m. 벽 scaleY 8.1·posY 4.05, 천장 y 8.25(아랫면 8.10), 조명 y 7.50(천장에서 0.6m 아래 관계 유지), 문(3.2m)은 그대로
- **미검증**: 플레이 모드 실행 검증은 하지 않았다. 가구 F 재배치와 천장 높이는 인게임 확인이 필요하다

### 🕒 [2026-08-04 14:53] - ServeMode 영역 변경 전면 원복 (작업 영역 침범 회수)
- **변경 목적**: 12단계(오염물 시스템 철거) 작업이 손대면 안 되는 ServeMode 영역까지 일괄 적용된 것을 회수. 사용자가 말한 "충돌"은 Maps 씬 한정이었음
- **수정/추가된 파일** (전부 HEAD 상태로 복원):
  - [ServeMode.unity](file:///C:/mainproject/Assets/Scene/ServeMode.unity) (원복 — CleaningSystem 오브젝트 55줄 복구)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (원복 — TrayIconSync 등록 복구)
  - [ServeModeTrayIconSync.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeTrayIconSync.cs) (복구 — 삭제 취소)
  - [ItemIconGenerator.cs](file:///C:/mainproject/Assets/Scripts/UI/ItemIconGenerator.cs) (원복 — 종류별 캐시·촬영 결정화 철회, 오브젝트별 캐시로 복귀)
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs), [TeleopReplayPlayer.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopReplayPlayer.cs) (원복 — 입력 차단 목록에 Player_MopCleaning 복구)
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs), [Contamination.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Contamination.cs), [ContaminationSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/ContaminationSpawner.cs) (복구 — 삭제 취소)
- **세부 변경점**:
  - **원복 범위 판정**: ServeMode 씬/스크립트뿐 아니라 `ItemIconGenerator`(ServeMode의 `ServingCounterManager`가 호출)와 AI Teleop 2종도 침범 대상이었다. 공유 스크립트는 파일 경로가 ServeMode 밖이어도 ServeMode가 의존하면 침범으로 본다
  - **스크립트 3종 복구가 필수인 이유**: `ServeMode.unity`의 CleaningSystem이 `ContaminationSpawner`를 참조하고(없으면 Missing Script), Teleop 2종이 `Player_MopCleaning`을 **컴파일 타임에** 참조한다. 씬만 되돌리면 깨진다
  - **아이콘 통일 철회의 구조적 이유**: 종류별 캐시(`Dictionary<string, _>`)와 `ServeModeTrayIconSync`의 개체별 무효화(`Dictionary<GameObject, _>` 리플렉션)는 **동시에 성립할 수 없다**. TrayIconSync만 되살리면 캐스팅 실패로 자기 비활성화되므로 캐시 구조 자체를 되돌렸다
  - **Maps 쪽은 유지**: `Mop.prefab`(PickupableItem 제거), 오염물 프리팹 3종, `Player.prefab`, `Maps.unity`, `MainMenuBackground.unity`의 변경은 그대로 둔다. 스크립트 파일이 되살아나도 컴포넌트는 붙어 있지 않으므로 Maps에서 오염물/대걸레 기능은 여전히 비활성
  - **검증**: 대상 파일 전체 `git status` 무변경 확인, `ItemIconGenerator` 호출부 2곳이 모두 `GetIcon`(양쪽 버전에 존재)만 사용함 확인, `Player_MopCleaning`이 쓰는 `Player_ItemPickup.GetItemInSlot`/`HeldSlotIndex` 잔존 확인
- **미결**: `AI_Maps.unity`·`AI.prefab`의 CleaningSystem/MopCleaning 제거는 ServeMode 영역 여부가 모호해 사용자 판단 대기 중

### 🕒 [2026-08-04 15:10] - 청소 시스템 철거 범위를 Maps 씬으로 축소
- **변경 목적**: "Maps 씬만 바뀌게 하라"는 지시에 따라, 12단계 작업이 건드린 다른 씬·공유 프리팹을 전부 원복
- **수정/추가된 파일** (전부 HEAD 상태로 복원):
  - [AI_Maps.unity](file:///C:/mainproject/Assets/Scene/AI_Maps.unity), [MainMenuBackground.unity](file:///C:/mainproject/Assets/Scene/MainMenuBackground.unity) (원복 — CleaningSystem 오브젝트 복구)
  - [AI.prefab](file:///C:/mainproject/Assets/Prefabs/AI.prefab), [Player.prefab](file:///C:/mainproject/Assets/Prefabs/Player.prefab) (원복 — Player_MopCleaning 컴포넌트 복구)
  - [SI_Prop_SauceSpill_Red.prefab](file:///C:/mainproject/Assets/Assets_Used/SI_Prop_SauceSpill_Red.prefab), [SI_Prop_SauceSpill_Yellow.prefab](file:///C:/mainproject/Assets/Assets_Used/SI_Prop_SauceSpill_Yellow.prefab), [SI_Prop_WaterSpill_01.prefab](file:///C:/mainproject/Assets/Assets_Used/SI_Prop_WaterSpill_01.prefab) (원복 — Contamination 컴포넌트 복구)
- **세부 변경점**:
  - **프리팹 원복이 기능 손실 없이 가능한 이유**: 오염물은 `ContaminationSpawner`만 생성하고, 그 스포너는 씬 오브젝트(CleaningSystem)로만 존재한다. Maps.unity에서 오브젝트를 지운 순간 Maps에는 오염물이 나올 경로가 없다. 따라서 스필 프리팹의 `Contamination` 컴포넌트는 되살려도 Maps 동작에 영향이 없다
  - `Player_MopCleaning`도 `Update()` 첫 줄에서 `IsHoldingMop()` 아니면 즉시 return하고, 그 뒤 `FindNearestContamination()`이 null이면 또 return한다. Maps에 오염물이 없으므로 프리팹에 컴포넌트가 붙어 있어도 무동작이다
  - **공유 프리팹의 구조적 한계 발견**: `Player.prefab`·`AI.prefab`·`Mop.prefab`은 GUID 참조 검색 결과 **Maps / AI_Maps / ServeMode 세 씬 모두**가 물고 있다. 프리팹을 고치는 방식은 원리적으로 "Maps만 변경"이 불가능하다
  - 결과적으로 청소 철거의 잔여 변경은 `Maps.unity`(오브젝트 제거)와 `Mop.prefab`(PickupableItem 제거) 두 개다
- **미결**: `Mop.prefab`은 ServeMode도 참조하므로 "Maps만" 원칙과 "대걸레 못 집게" 요구가 충돌한다. 사용자 판단 대기

### 🕒 [2026-08-04 15:25] - Mop.prefab 유지 확정 (범위 정리 완료)
- **변경 목적**: 대걸레 비활성이 ServeMode에 함께 적용되는 것을 사용자가 승인 — 파일 변경 없이 결정만 확정
- **수정/추가된 파일**: 없음 (`Assets/Assets_Used/Mop.prefab` 현행 유지)
- **세부 변경점**:
  - 청소 철거 작업의 최종 잔여 변경은 [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity)(CleaningSystem 오브젝트 제거)와 [Mop.prefab](file:///C:/mainproject/Assets/Assets_Used/Mop.prefab)(PickupableItem 제거) 2개다
  - **기록해 둘 함정**: `ServeMode.unity`는 diff가 0이지만 그 안의 Mop 프리팹 인스턴스 13개는 동작이 바뀐다. 프리팹 인스턴스는 원본을 실시간 참조하므로 **공유 프리팹 수정은 git diff에 드러나지 않는 씬 동작 변경을 만든다**. 작업 영역을 씬 단위로 나눌 때 프리팹은 그 경계를 넘는다는 점을 전제해야 한다
  - 남은 위험은 `Mop.prefab`에 대한 동시 편집 병합 충돌 하나뿐이다 (프리팹도 씬과 같이 텍스트 병합 불가)

---

## 📌 18단계: 새우 재료통 제거 · 재료보관함 정렬 복구

### 사용자 지시 프롬프트 원문
> 이거 틀 안 맞아. 그냥 새우 지워줘 쩔 수 없다...

> 아니 메뉴에서 빼는게 아니고, 저 재료보관함 자리를 없애달라고

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (근본 원인 — 통과 틀의 이원화)**: 재료보관함은 **논리(IngredientBin 9~10개)와 외형(BinDividers 칸막이 8개 + BinTrayPlate 폭 6.9)이 서로 다른 오브젝트**로 분리돼 있고 둘을 잇는 코드가 없다. 새우 통을 추가할 때 통 간격만 0.750 → 0.690으로 좁혔고 칸막이·받침대는 그대로 둬서, 통이 칸 경계와 어긋나고 양 끝 통이 마지막 칸막이 바깥(±3.105)으로 밀려났다. 사용자가 본 "틀 안 맞음"이 이것이다.
- **ADR-2 (틀을 늘리지 않고 통을 되돌린 이유)**: 칸막이 8개가 만드는 9칸 구조는 이미 완성돼 있었다. 10칸으로 늘리려면 칸막이 추가 + 받침대/뒷판 폭 확대 + 카운터 메시까지 연쇄 수정이 필요한데, 새우 통을 빼면 **기존 틀에 정확히 들어맞는다**. 결과 배치는 새우 추가 이전 커밋(76c7381f)과 좌표까지 완전히 동일함을 대조 검증했다.
- **ADR-3 (씬 수작업 YAML 편집)**: Unity 에디터로 열어 저장하면 전체 재직렬화로 diff가 폭증해 팀 규칙 6-5에 걸린다. 앵커 단위로 블록 5개(GameObject/Transform/BoxCollider/IngredientBin/InteractableId)와 부모 자식목록 1줄만 제거하고 좌표 9줄을 치환해, **순수 삭제 102줄 + 변경 9줄**의 최소 diff를 만들었다. 개행(LF) 보존을 검증에 포함했다.
- **ADR-4 (부수 효과 — 중복 InteractableId 해소)**: 새우 통은 베이컨 통을 복제해 만들면서 `InteractableId._id`를 갱신하지 않아 `bin_bacon_cooked`가 씬에 2개 존재했다. ID로 대상을 찾는 음성/AI 경로에서 오작동 소지가 있던 잠재 결함인데, 새우 통 제거로 함께 해소됐다.
- **ADR-5 (메뉴는 건드리지 않음)**: 사용자가 "메뉴에서 빼는 게 아니라 보관함 자리만"이라고 명확히 했으므로, `BurgerAssembler`의 새우버거 레시피·`MenuUnlocks`의 6일차 해금·`Menu_ShrimpBurger.asset`·프리팹/머티리얼/텍스처는 전부 유지했다. 새우버거는 계속 주문되며, 새우는 생새우를 그릴에 구워 조달한다.

### 🕒 [2026-08-04 16:05] - 새우 재료통 제거 및 9칸 정렬 복구
- **변경 목적**: 재료보관함 통이 칸막이 틀과 어긋나고 양 끝이 넘치는 문제 해소
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 이 파일 하나만)
- **세부 변경점**:
  - `Bin_CookedShrimp` 제거 — GameObject 1개 + Transform/BoxCollider/IngredientBin/InteractableId 4개 블록, 자식 없음. `IngredientBins`(&925124053) 자식 목록에서 1줄 제거
  - 남은 9개 통 x좌표를 0.750 간격으로 복구: -3.000 / -2.250 / -1.500 / -0.750 / 0 / 0.750 / 1.500 / 2.250 / 3.000
  - 순서는 기존 규약 유지 — 번(아래) → 번(위) → 구운 패티 → 구운 베이컨 → 양상추 → 썰린 양파 → 피클 → 썰린 토마토 → 썰린 치즈
  - **검증**: 블록 5개/자식 1줄/좌표 9개 삭제·치환 카운트 일치, 잔여 `IngredientBin` 9개, `Cooked_Shrimp` 참조 0건, `bin_` ID 중복 0건, 76c7381f 배치와 좌표 완전 일치, CRLF 유입 없음
  - 안쪽 7개 통은 칸 중심과 오차 0. 양 끝 2개는 끝칸이 0.825로 안칸(0.750)보다 넓어 중심에서 0.038 벗어나는데, 이는 새우 추가 이전부터의 원래 설계값이다
- **미검증**: 플레이 모드 실행 검증은 하지 않았다(정적 검증만). 인게임에서 라벨과 칸 정렬 육안 확인 필요

### 🕒 [2026-08-04 15:45] - 새우 재료통 제거 인게임 검증 (에디터 반영 누락 해소)
- **변경 목적**: 파일은 고쳤는데 인게임에 반영되지 않는다는 보고 → 원인 규명 및 실행 검증
- **수정/추가된 파일**: 없음 (Unity 에디터 씬 리로드만 수행)
- **세부 변경점**:
  - **원인**: Unity 에디터가 **디스크가 아닌 메모리의 옛 씬**을 들고 있었다. `manage_scene(get_active)`는 `isDirty:false`인데 `find_gameobjects`로는 `Bin_CookedShrimp`(instanceID 47304)가 잡혔다. Unity는 열려 있는 씬을 외부 파일 변경에 따라 자동 리로드하지 않는다
  - **잠재 위험**: 그 상태에서 에디터가 씬을 저장했다면 메모리의 옛 내용이 디스크를 덮어써 수정이 소실됐을 것이다. **외부에서 씬 YAML을 편집한 뒤에는 에디터 씬 리로드를 반드시 확인 절차에 넣는다**
  - **처리**: 플레이 모드·컴파일·dirty 여부를 `mcpforunity://editor/state`로 먼저 확인(전부 안전)한 뒤 씬 리로드
  - **검증 결과**: `Bin_CookedShrimp` 0개 / `IngredientBin` 컴포넌트 9개 / 콘솔 경고 `[InteractableId] 중복 ID 'bin_bacon_cooked'` **소멸**(리로드 전 로그에는 존재했음) / 플레이 모드 스크린샷으로 9칸 라벨이 칸막이 안에 정렬된 것 육안 확인 (구운 베이컨 → 양상추 직결)
  - 스크린샷은 `Assets/Screenshots/`에 저장되며 해당 경로는 `.gitignore:109`로 제외돼 있어 저장소에 영향 없음

---

## 📌 19단계: 먹튀 손님 · 재료 도둑 쥐 · 대걸레 스윙

### 사용자 지시 프롬프트 원문
> 그럼 그 돈 안 내고 가는 손님이랑 재료 훔쳐가는 쥐들 추가해도 되나? 쥐랑 손님은 대걸레로 패야함 ㅋㅋ

> 엉 원본으로 해주고, 쥐는 이틀차부터, 사람은 4일차부터 해줘. 때리는건 대걸레 들고 마우스 좌클릭하면 대걸레로 스윙하는것처럼 되나? 쥐는 이 구역 내에서만 랜덤 생성으로 해줘. (알림 방식 논의 → 1+3: 경보음 + 방향 가장자리 플래시)

> 1번 사운드는 손님이 다 먹고 돈 들어올때 사운드로 넣고, 두번째 사운드는 앞에 1.5초만 잘라서 돈 안 낸 손님이 발생 했을 때 들리게 해줘. … 쥐 나왔을 땐 3번째 사운드 앞에 4초만 들리게 해줘. 쥐가 훔쳐서 나가는 시간은... 10초로 하자. 쥐는 훔친다음에 무조건 뒷문 뚫고 나가는거로 해줘. 그리고 재료 챙겨서 나가다가 사람이 패서 잡으면 쥐는 점점 투명해지면서 사라지고, 쥐가 들고있던 재료는 바닥에 떨어져있게해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (대걸레 원복 = 무기화)**: `Mop.prefab`의 `PickupableItem`을 HEAD로 원복. 어제 "못 집게" 한 근거(청소 기능 소멸로 무용)가 무기라는 새 용도로 사라졌고, 원복으로 공유 프리팹 diff 자체가 소멸해 ServeMode도 학습 데이터가 수집된 원래 상태로 돌아간다.
- **ADR-2 (스윙 구현 위치)**: 신규 컴포넌트 대신 `Player_MopCleaning`(이미 Player.prefab에 부착)에 추가 — 프리팹 무수정. 스윙 포즈는 기존 파지 자세 코드와 같은 방식(LateUpdate에서 그립 오프셋을 몸 둘레로 회전)이라 애니메이션 에셋이 필요 없다. 타격 판정은 `Rat.Active`/`Customer.Active` 정적 등록 목록의 수평 거리+부채꼴 검사 — 프레임당 Find 금지 규칙(3-1) 준수.
- **ADR-3 (씬 스위치 = 컴포넌트 존재 여부)**: 먹튀 발동 조건에 `DineDashAlert.Exists`를 넣어, 경보기가 배치되지 않은 씬(ServeMode)에서는 **전역 Random을 소비하기 전에** false로 단락시킨다. ServeMode 평가 하네스의 무작위 결정론(동일 시드 재현, vla_spec §5.4)이 손님 식사 종료마다 Random 소비가 하나 늘면 깨지기 때문 — 일차 게이팅만으로는 부족한 부분을 구조로 막았다.
- **ADR-4 (사운드 트리밍 = 재생 컷)**: mp3를 자르지 않고 전용 AudioSource에서 Play 후 코루틴으로 지정 시각(1.5초/4초)에 Stop. 원본 무손실이고 인스펙터 값으로 조절 가능하다.
- **ADR-5 (도주 시간 고정 역산)**: 쥐 도주 속도 = 뒷문까지 거리 ÷ 10초. 어디서 훔치든 잡을 기회가 정확히 10초로 일정하다 (하한 0.6m/s).
- **ADR-6 (트리거 콜라이더 함정)**: 스폰 지점 겹침 검사 `Physics.CheckSphere`가 KitchenZone **자신의 트리거 콜라이더**에 걸려 전 지점 불합격이 나던 버그 — `QueryTriggerInteraction.Ignore`로 해결. 플레이 모드 검증에서 발견.

### 🕒 [2026-08-04 17:05] - 먹튀·쥐·스윙 구현 및 플레이 모드 검증 완료
- **변경 목적**: 게임적 재미 요소 추가 (멘토링 회의록 4.3 쥐 이벤트 포함)
- **수정/추가된 파일**:
  - [Mop.prefab](file:///C:/mainproject/Assets/Assets_Used/Mop.prefab) (원복 — PickupableItem 복구, diff 소멸)
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — 좌클릭 스윙 0.35초 + 전방 1.8m/120° 부채꼴 타격)
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — `StealOne()`/`CreateLootItem()` 추가, 아이템 생성부 `CreateItemInstance()`로 공용화)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — 4일차+ 확률 20% 먹튀, 어두운 틴트+1.5배속 도주, 타격 시 그 자리 결제, `Active` 정적 목록)
  - [Rat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Rat.cs), [RatSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RatSpawner.cs) (신규 — 2일차+ 영업 중 KitchenZone 내 랜덤 스폰(동시 2), 재료 1개 도둑질→뒷문(5,0,24.6) 10초 도주, 타격 시 1.2초 페이드아웃+장물 실물 드랍, 프리미티브 조립 모델)
  - [DineDashAlert.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/DineDashAlert.cs) (신규 — 경보음 앞 1.5초 + 도주 방향 화면 가장자리 빨간 플래시(뒤쪽이면 양쪽), 오버레이는 런타임 생성)
  - [GameSfx.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/GameSfx.cs) (신규 — 결제음 전체 재생 / 쥐 등장음 앞 4초)
  - SFX_Payment / SFX_DineDashAlarm / SFX_RatSqueak .mp3 (신규 — 사용자 제공 파일을 Assets_Used로 복제)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — PestControl 오브젝트 1개: RatSpawner+DineDashAlert+GameSfx, 클립 3종 연결. 에디터 저장 diff 검증: 신규 블록 외 재직렬화 오염 0)
- **플레이 모드 검증 결과** (에디터에서 직접 실행):
  - 쥐: 스폰(트리거 버그 수정 후) → 빈 통이면 그냥 통과 → 치즈 5개 입고 후 재스폰 → 도둑질(재고 5→4, 등에 장물 표시) → 10초 도주 → 뒷문 소멸까지 전 사이클 로그 확인. 스포너 타이머로 자연 스폰도 확인
  - 타격: `DoWhack` 부채꼴 판정으로 정면 1.2m 쥐 명중(1→0마리), 장물 `Sliced_SI_Food_Ingredients_Cheese` 실물이 바닥(y 0.15)에 생성됨을 좌표로 확인, 페이드 소멸 확인
  - 먹튀 경보: 발동 직후 좌측 알파 상승·우측 0(손님 방향 일치), 경보음 재생 중 확인. 오버레이 캔버스 ScreenSpaceOverlay 정상
  - 콘솔: 게임 코드발 에러/경고 0 (PlayerLoop 재귀 경고는 MCP 도구 아티팩트)
- **미검증/알려진 한계**:
  - 실제 마우스 클릭→스윙 애니메이션 육안, 사운드 실제 청취(트리밍 포함), 먹튀 자연 발동(4일차 도달 필요)은 실플레이 확인 필요
  - 쥐는 콜라이더가 없어 가구를 통과한다("틈새로 다니는" 컨셉으로 수용). 타격에 시야(LOS) 검사가 없어 카운터 너머의 쥐도 맞으며, 그 경우 장물이 손 안 닿는 곳에 떨어질 수 있다
  - 페이드는 `Legacy Shaders/Transparent/Diffuse`를 Shader.Find로 찾는다 — 빌드에서 셰이더가 스트리핑되면 페이드 없이 즉시 소멸로 강등(널 가드 없음 주의)

### 🕒 [2026-08-04 17:20] - 먹튀 2대 검거 · 확률 10% · 쥐 하루 4마리 상한
- **변경 목적**: 밸런스 조정 요청 (확률 20→10%, 먹튀범 두 대 때려야 검거, 쥐 일일 상한 4)
- **수정/추가된 파일**:
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — `_dineDashChance` 0.1, `_dineDashHitsRequired` 2 신설. 1대째는 0.25초 붉은 번쩍(타격 피드백) 후 도주 틴트 복귀, 2대째에 검거·결제(결제음은 기존 PayForMeal 경로에 포함))
  - [RatSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RatSpawner.cs) (수정 — `_maxPerDay` 4, `_spawnedToday` 카운터, `TimeManager.DayStarted` 구독으로 매일 리셋)
- **검증**: 플레이 모드에서 Customer 컴포넌트 단위 검증 — 1대 후 도주 유지(누적 1), 2대 후 검거(도주 해제), 확률 필드 0.1 확인. 컴파일 에러 0
- **비고**: 검거 결제음은 별도 코드 없이 성립 — 검거가 일반 결제와 같은 `PayForMeal`을 타고, 거기에 `GameSfx.PlayPayment()`가 이미 있다

### 🕒 [2026-08-04 17:35] - 대걸레 픽업 복구 (HEAD 이동으로 인한 원복 무효 수정)
- **변경 목적**: "대걸레가 안 집어져" — 19단계의 Mop.prefab 원복이 실제로는 무효였던 문제
- **수정/추가된 파일**: [Mop.prefab](file:///C:/mainproject/Assets/Assets_Used/Mop.prefab) (수정 — 9f4ebf93 버전으로 복구, PickupableItem 복원)
- **세부 변경점**:
  - **원인**: 사용자가 세션 중(15:15, 0b0c770e) 커밋하면서 "PickupableItem 제거 상태"가 HEAD로 굳었다. 이후의 `git checkout HEAD -- Mop.prefab`(16:45)은 제거된 버전을 다시 쓰는 무의미한 동작이었고, 검증이 `git status` 무변경(=HEAD와 일치)만 확인해 통과로 오판했다
  - **대응**: 제거 이전 커밋(9f4ebf93)에서 파일 복구. 두 버전 diff가 PickupableItem 블록 하나뿐임을 먼저 확인
  - **검증**: 디스크 grep 1건 + 에디터 리프레시 후 씬 Mop 인스턴스 componentTypes에 PickupableItem 확인
  - **교훈**: 세션 중 사용자가 커밋하면 HEAD가 움직인다. "원복"의 완료 판정은 상태 비교(git status)가 아니라 **내용 확인(컴포넌트/블록 존재)**으로 한다

### 🕒 [2026-08-04 17:40] - 스윙 궤적 개선(헤드 스윙) · 쥐 사망음 추가
- **변경 목적**: "손잡이가 아니라 대걸레 아래부분(헤드)을 휘두르게" + 쥐 사망 효과음 추가
- **수정/추가된 파일**:
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — 스윙 재설계)
  - [GameSfx.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/GameSfx.cs) (수정 — `_ratDeathClip`/`PlayRatDeath()`, 등장음 재생 중이면 끊고 우선 재생)
  - [Rat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Rat.cs) (수정 — 타격 시 사망음 호출)
  - [SFX_RatDeath.mp3](file:///C:/mainproject/Assets/Assets_Used/SFX_RatDeath.mp3) (신규 — 사용자 제공)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — PestControl에 사망음 클립 연결)
- **세부 변경점**:
  - **스윙 재설계 근거**: Mop 모델은 피벗이 봉 중간, 헤드가 로컬 -Y(-0.95), 손잡이 위끝 +0.95다. 기존 스윙은 피벗을 몸 둘레로 돌려 위쪽(손잡이)이 크게 돌고 헤드는 끌려다녔다
  - **새 방식**: 손(그립) 위치를 몸 앞 고정점으로 삼고, 대걸레 피벗을 `손위치 - R×(0, 그립높이 0.65, 0)`으로 역산. 봉을 스윙 정점에서 -80°로 눕혀(헤드가 전방) yaw +70°→-80° 호를 그리게 함 — 헤드가 몸 앞 ~2m, 높이 ~0.6m를 야구 스윙처럼 휩쓴다
  - **검증**: 플레이 모드에서 대걸레를 손에 쥐여주고 스윙 타이머를 고정, 두 진행률 시점의 실제 회전값이 수식 기대치와 일치함을 확인 (진행률 0.76: lean -48.6°/yaw 136.1° = 기대 -48.5°/136°)
- **미검증**: 스윙 체감(속도·궤적 높이)과 사망음 청감은 실플레이 확인 필요. 낮게 다니는 쥐 기준으로 헤드 높이(~0.6m)가 높다고 느껴지면 `_swingGripLocalHeight`나 정점 lean(-80)을 조절

### 🕒 [2026-08-04 17:50] - 스윙 바닥 박힘 수정 (그립 보정을 눕힘 비례로)
- **변경 목적**: "휘두르질 않고 바닥에 박히는데" — 스윙 시작/끝 구간에서 대걸레가 지면 아래로 침하
- **수정/추가된 파일**: [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — 1줄)
- **세부 변경점**:
  - 원인: 그립 역보정(-R×0.65m)을 스윙 전 구간에 상수로 적용 → 봉이 아직 서 있는 시작 구간(dip≈0)에 피벗이 손 아래 0.65m로 내려앉아 헤드(피벗-0.95)가 y≈-0.5 지하로 박힘
  - 수정: 보정량을 `_swingGripLocalHeight × dip`으로 — dip=0(수직)이면 평소 파지와 동일, 눕을수록 보정 증가
  - 검증: 플레이 모드에서 진행률 5/50/95% 시점 헤드 월드 y = 0.06/0.81/0.06m — 전 구간 지상 유지

### 🕒 [2026-08-04 17:55] - 스윙 효과음(휙) 추가 — 앞 0.5초
- **변경 목적**: 대걸레 휘두를 때 줄넘기 휙 소리 (요청 중 1초→0.5초로 조정됨)
- **수정/추가된 파일**:
  - [SFX_MopSwing.mp3](file:///C:/mainproject/Assets/Assets_Used/SFX_MopSwing.mp3) (신규 — 사용자 제공)
  - [GameSfx.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/GameSfx.cs) (수정 — 스윙 전용 AudioSource 분리: 연타해도 쥐 등장음(트림 소스)을 끊지 않음, 연타 시 이전 스윙음만 교체)
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — 스윙 시작 시 재생 호출 1줄, GameSfx 부재 씬에서는 무음)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — PestControl 클립 연결)
- **미검증**: 청감(0.5초 트림 길이 체감)은 실플레이 확인 필요

### 🕒 [2026-08-04 18:10] - 쥐 파란 페이드 수정 · 눈 추가 · 몸통 각지게 · 쥐 2대 · 먹튀 밸런스
- **변경 목적**: 타격 시 쥐가 파랗게 변하는 문제, 눈 시인성, 몸통 실루엣, 쥐 2대 퇴치, 먹튀범 속도/퇴장 체류 조정
- **수정/추가된 파일**:
  - [Rat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Rat.cs) (수정)
  - [GameSfx.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/GameSfx.cs) (수정 — 쥐 타격음 전용 소스: 새로 맞으면 이전 찍찍을 끊고 처음부터)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정)
- **세부 변경점**:
  - **파란 페이드 원인/수정**: 페이드 때 Legacy Transparent/Diffuse로 셰이더를 갈아끼우면 조명 반응이 달라져 회색 몸이 푸르게 보였다. 몸이 쓰던 **Standard 머티리얼을 그 자리에서 Fade 모드로 전환**(SetOverrideTag/블렌드/키워드 — 인스펙터 Rendering Mode 드롭다운의 코드 재현)해 색·조명 반응을 유지한 채 알파만 내린다. Shader.Find 의존이 사라져 이전의 빌드 스트리핑 우려도 함께 소멸
  - 눈 추가: 흰자(0.055)+검은 눈동자(0.028) 2겹 4파트 — 회색 몸에서 또렷 (플레이 모드 스크린샷 확인)
  - 몸통: Sphere → **Cube**(0.24×0.15×0.38) 각진 실루엣
  - 쥐 2대 퇴치: `HITS_TO_KILL=2`, 1대째는 0.2초 붉은 번쩍 + 찍찍 재시작, 2대째에 기존 사망 경로. 붉은 번쩍 중 죽어도 페이드 시작 시 원색 복원
  - 먹튀: 속도 배율 1.5→**1.0**, 타격마다 붉은 번쩍(검거 타에도), 미검거 먹튀범은 길가 소멸 지점 도착 후 **1초 더 걸어가고 소멸**(체감 퇴장 ~2초)
- **검증** (플레이 모드): 몸통 메시=Cube, 쥐 1대 생존→2대 퇴치, 페이드 머티리얼 셰이더 Standard·렌더큐 3000(Fade) 확인, 손님 신규 필드 기본값(1배속/1초 체류) 적용 확인, 컴파일 에러 0
- **미검증**: 페이드 색감·찍찍 재시작 청감·번쩍임 체감은 실플레이 확인 필요

### 🕒 [2026-08-04 18:30] - UI 열림 중 스윙 차단 · 낮 방문 (집 입장 상시화)
- **변경 목적**: ESC/주문표 등 UI에서 메뉴 클릭이 대걸레 스윙으로 새는 버그, 낮에도 집 입장 허용
- **수정/추가된 파일**:
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — 스윙 입력 게이트: 커서 잠금 해제 상태(설정·주문표·가구상점) 또는 `RecipeBookUI.IsBookOpen`이면 새 스윙·소리 차단. 레시피 북은 커서를 잠근 채 열리므로 lockState만으로는 못 잡는다)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — `CanSleep`이 아니면 입장 거부 대신 **낮 방문**(`VisitRoomRoutine`): 취침·정산 없이 페이드→방 이동. 방 안 시계 정지는 아침 방과 동일 규약, 기존 문 나가기(LeaveRoomRoutine)가 재개까지 담당. `_roomSpawnPoint` 미지정 씬은 기존대로 입장 거부)
- **검증** (플레이 모드): Preparation(CanSleep=False) 상태에서 방 이동(x≈200)·IsInRoom=True·`_isClockPaused`=True 확인 → 나가기 후 가게 앞(27,-18.5) 복귀·시계 재개 확인. 컴파일 에러 0
- **알려진 한계**: 방 안 시계는 멈추지만 홀의 손님 진행(인내심 등)은 실시간이라 계속 흐른다 — 영업 중 방에 숨으면 손님이 화나서 나가는 건 플레이어 책임으로 남겨둠

---

## 📌 20단계: 낮 방문 매장 동결 · 파산(경고 도장) · 스태미너 UI 교체 · 카운트업 비례

### 사용자 지시 프롬프트 원문
> 집 들어가면 손님도 같이 얼려줘. B로 하고 첫날에 집 들어갈 때 정산서에서 다 나온다음에 사진같은느낌으로 도장 쾅 찍히게 할 수 있나?
> slider_basictrapezoid02_white prefab 사용해서 스태미너 ui도 변경해줘
> 그리고 돈이 얼마나 오르냐에 따라서 돈 올라가는 사운드 길이도 조절할 수 있어?

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (매장 동결 = 컴포넌트 비활성)**: `Time.timeScale`은 페이드 연출까지 얼려 쓸 수 없다. 손님·쥐의 `Active` 정적 목록과 스포너 2종의 `enabled`를 끄는 `SetStoreActorsFrozen`으로 FSM(Update)만 정지 — 방문 시작/문 퇴장이 짝으로 호출한다.
- **ADR-2 (파산 B안 상태 관리)**: 경고 여부를 슬롯별 PlayerPrefs 키(`Bankruptcy_Warned_{slot}`)로 기억. 정산(일급·일세 차감) 후 잔액 음수 → 첫날 WARNING 도장, 이틀 연속 → 폐업 도장 + (F 입력 후) 메인메뉴. 흑자 회복·파산 확정 시 키 삭제. 판정·연출 모두 기존 정산서 파이프라인(Reveal 완료 직후) 안에 삽입.
- **ADR-3 (도장 연출)**: 정산서 캔버스에 코드 생성 UI(붉은 테두리+종이색 속판+62pt 붉은 글자, 12° 기울임). 큰 스케일(2.4)에서 가속 축소 착지 → 착지 순간 셔터 클립의 충격 지점(0.97초~)만 빌려 "쾅" → 반동 8% 부풀기. 별도 에셋 없이 기존 리소스 재활용.
- **ADR-4 (카운트업 비례)**: 고정 3초 → `clamp(0.4 + 매출×0.026, 0.5, 3)`초. 상승음은 카운트업 종료 시점에 끊는 기존 구조라 시간만 바꾸면 소리 길이가 자동으로 따라온다 ($3≈0.5초, $50≈1.7초, $100+=3초).
- **ADR-5 (스태미너 UI 교체)**: `Slider_BasicTrapezoid02_White` 프리팹을 Assets_Used로 복제(meta 없이 — GUID 충돌 방지, 스프라이트는 원본 팩 참조 유지) 후 씬의 StaminaSlider를 프리팹 인스턴스로 교체. 기존 RectTransform 앵커/위치/폭을 승계하고 `Stamina_UI` 컴포넌트를 부착 — 스크립트는 무수정(Slider 바인딩 규약 동일).

### 🕒 [2026-08-05 10:35] - 20단계 구현 및 검증
- **수정/추가된 파일**:
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 동결/파산/도장/카운트업)
  - [Slider_BasicTrapezoid02_White.prefab](file:///C:/mainproject/Assets/Assets_Used/Slider_BasicTrapezoid02_White.prefab) (신규 복제)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — StaminaSlider 교체)
- **검증** (플레이 모드): WARNING 도장 스크린샷 확인(기울어진 붉은 도장 + 사유 문구), 새 스태미너 바 렌더·값 바인딩 확인(크롭 스크린샷), 컴파일 에러 0. 사유 문구가 도장에 살짝 가려 -140→-158로 하향 조정
- **미검증**: 파산 실제 시나리오(이틀 연속 적자 → 메인메뉴), 동결 중 손님 정지 육안, 카운트업 길이 체감, 도장 쾅 소리 청감 — 실플레이 확인 필요

### 🕒 [2026-08-05 10:50] - 파산 엔딩 강화: CLOSING DOWN 도장 + GAME OVER 시퀀스
- **변경 목적**: 이틀 연속 적자 시 "폐 업" 텍스트 도장 대신 CLOSING DOWN 도장(참고 이미지 규격) + 페이드아웃 + GAME OVER 연출
- **수정/추가된 파일**: [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
- **세부 변경점**:
  - `StampRoutine`에 도장 크기·글자 크기 파라미터 추가 (기본값 = 기존 WARNING 규격, 호출부 무변경) — 폐업 도장은 430×250, 68pt 두 줄("CLOSING\nDOWN")
  - 사유 문구 y가 도장 높이에 연동되도록 변경 (키 큰 도장에서 겹치지 않게)
  - `GameOverRoutine` 신설: 정산서 캔버스(정렬 1000)가 암전 오버레이(999)보다 위라 **영수증 알파를 내리면서 화면을 검게** 물들인다(1.2초) → 검은 화면 위 GAME OVER(96pt 적색)가 1초에 걸쳐 떠오름 → 1.6초 유지 → 메인메뉴 전환
- **검증** (플레이 모드): GameOverRoutine 실제 실행으로 **MainMenu 씬 전환까지 확인**, 게임 코드발 콘솔 에러 0. 도장 시각 규격은 앞서 WARNING 도장 스크린샷으로 검증된 동일 경로(크기·줄 수만 다름). 이번 세션 스크린샷 도구가 오버레이 UI를 못 담는 캡처 경로로 떨어져(HUD도 같이 소실) CLOSING DOWN 도장 자체의 화면 캡처는 실패 — 렌더 상태는 프로그램 검증(캔버스 활성·정렬·도장 스케일 1.0)으로 갈음
- **미검증**: 도장·GAME OVER 육안 및 자연 발동(이틀 적자) 시나리오 — 실플레이 확인 필요

### 🕒 [2026-08-05 11:00] - 도장 사운드 교체 (전통 도장 소리)
- **변경 목적**: 도장 착지음을 셔터 충격음 차용 대신 사용자 제공 도장 소리로
- **수정/추가된 파일**:
  - [StampPress.mp3](file:///C:/mainproject/Assets/_Project/Resources/Audio/StampPress.mp3) (신규 — Home_Entrance 효과음 관례에 따라 Resources/Audio 배치)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — `STAMP_SFX_PATH`/`_stampAudio` 신설, 기존 `CreateSfxSource` 파이프라인 재사용. 셔터 차용 재생·꼬리 끊기 코드 제거)
- **검증**: 컴파일 에러 0. 청감은 실플레이 확인 필요

### 🕒 [2026-08-05 11:10] - ⚠ 테스트용 밸런스 임시 변경 (원복 필요)
- **변경 목적**: 먹튀·쥐 기능 실플레이 테스트를 위한 임시 값
- **수정/추가된 파일**:
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — `_dineDashChance` 0.1→**1.0**, `_dineDashMinDay` 4→**1**, "⚠ 테스트값" 주석 표기)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — PestControl RatSpawner: 간격 35~60→**10초 고정**, `_minDay` 2→**1**, `_maxPerDay` 4→**999**)
- **⚠ 원복 목록** (테스트 끝나면 되돌릴 것): 확률 0.1 / 먹튀 4일차 / 쥐 간격 35~60초 / 쥐 2일차 / 하루 4마리

### 🕒 [2026-08-05 11:40] - 쥐 전면 개선: 충돌·무광·실물 운반·선반 등반 도둑질
- **변경 목적**: 몸통 원복(둥글게), 가구 관통 금지, 파란 번들거림 제거, 실물 재료를 등에 지고 가다 맞으면 드랍, 창고 선반을 벽 타고 올라가 훔치기
- **수정/추가된 파일**:
  - [Rat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Rat.cs) (전면 재작성)
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정 — `TakeTopForTheft()` 추가: 최상단 자리 실물을 떼어 반환, 자리표 유지·재스캔 규약과 무충돌. ServeMode 공유 스크립트지만 동작 중립적 추가)
  - [RatSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RatSpawner.cs) (수정 — 목표 후보를 재고 있는 재료통+선반 칸 통합 추첨으로)
- **세부 변경점**:
  - **충돌**: CharacterController(반경 0.13) 도입 — 가구에 막히고 벽을 따라 미끄러진다. 등반 중엔 끄고, 2.5초 이상 갇히면 목표 포기(도둑질 전) 또는 틈새 통과 폴백(도주 중)
  - **파란 번들거림 원인/수정**: 프리미티브 기본 광택 0.5가 하늘색을 반사(페이드 중 더 도드라짐) — 전 파트 `_Glossiness/_Metallic` 0 무광 처리
  - **실물 운반**: 가짜 노란 큐브 제거. 통 도둑질은 `CreateLootItem` 실물을, 선반 도둑질은 선반 위 실물 그 자체를 등에 인다(운반 중 콜라이더·줍기 비활성). 맞으면 그 자리 바닥에 원상 복원 드랍, 도주 성공 시 쥐와 함께 소멸
  - **선반 등반**: 칸 라벨의 정면 방향으로 접근점·등반점을 계산, 몸을 세워(-75° 피치) 기어올라 0.6초 집기 후 하강. 몸통은 Sphere 원복
- **검증** (플레이 모드): 강제 지정 선반(양파 칸) 등반→실물 탈취(재고 6→4)→도주 확인. 이후 **자연 스폰 쥐가 음료 선반에서 CupEmpty를 훔치다 2대 타격에 실물 드랍(콜라이더 복원 확인)** — 스폰·추첨·등반·운반·드랍 전 경로가 자연 플레이로 검증됨. 컴파일 에러 0
- **미검증**: 등반 자세·충돌 슬라이드 육안, 무광 처리 후 색감 — 실플레이 확인 필요

### 🕒 [2026-08-05 11:50] - 쥐 하강 자세 수정 (머리부터 내려오기)
- **변경 목적**: 선반에서 내려올 때 등반 자세 그대로 미끄러져 뒷걸음질처럼 보이던 문제
- **수정/추가된 파일**: [Rat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Rat.cs) (수정 — `SetClimbPose(noseDown)` 헬퍼로 오르기(코 위 -80°)/내려오기(코 아래 +80°) 자세 분리)
- **비고**: 재료통은 1개씩 차감(기존 StealOne 규약), 선반은 실물 1개(묶음이면 묶음째) — 사용자 확인 회신

### 🕒 [2026-08-05 12:05] - 쥐 도주 경로 개선 (경유지 + 옆걸음 우회)
- **변경 목적**: 도주가 직선 경로라 그릴·조리대 뒤편을 대각선으로 관통(끼면 즉시 유령화)하던 문제
- **수정/추가된 파일**:
  - [RatSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RatSpawner.cs) (수정 — `_exitApproachPoint`(4.9, 0, 22.5) 직렬화 필드 추가)
  - [Rat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Rat.cs) (수정 — 도주를 2단계 경로(주방 통로 경유지 → 문)로, 속도는 경로 총 길이/10초 역산. 끼임 시 즉시 유령화하지 않고 좌/우 옆걸음 0.6초 우회를 먼저 시도, 3회 누적 실패 시에만 충돌 해제 폴백)
- **검증** (플레이 모드): 동쪽(20,22) 스폰 쥐가 카운터 앞 통로(z≈22.5)를 따라 서진 → 경유지 통과 → 문으로 북진 확인. 2회차(12,21) 스폰은 전 구간 충돌 유지 상태로 완주·소멸. 1회차의 폴백 발동은 테스트 모드 다중 쥐의 상호 충돌로 판단(폴백 설계 목적에 부합)

### 🕒 [2026-08-05 12:25] - 쥐 통로 기반 길찾기 · 운반 재료 자세 고정 · 대걸레 헤드 위로
- **변경 목적**: 하강 시 재료가 발바닥 쪽으로 돌아가던 문제, 대걸레를 헤드가 위로 오게 들기, 도주 길찾기 실패(카운터 정면 충돌 → 유령화) 해소
- **수정/추가된 파일**:
  - [Rat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Rat.cs) (수정 — ① 운반 재료를 LateUpdate에서 월드 상방 고정(자세 무관 머리 위) ② 도주를 경유지 사슬로: 뒷벽 뒤편이면 통로(z 22.3)로 하강, 재료통 남쪽이면 카운터(x 9~16) 양옆 틈으로 우회 후 북진 → 통로 서진 → 문. Maps 지형 상수 기반)
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — 평소 파지 +180° 반전: 헤드가 위, 봉 아래쪽을 쥔 자세)
- **검증** (플레이 모드): 최악 지점(카운터 정남 12.5, 17.5) 스폰 쥐의 경로 사슬 (17, 17.5)→(17, 22.3)→(4.9, 22.5)→문 생성 확인, 충돌 유지·끼임 0회로 완주 소멸. 컴파일 에러 0
- **비고**: 통로/카운터 좌표는 Maps 전용 상수 — 맵 구조가 바뀌면 `BeginFleeing`의 LANE_Z/COUNTER_MIN_X/MAX_X를 함께 갱신해야 한다

### 🕒 [2026-08-05 12:35] - 뒷문 좌표 실측 보정(x=3.0) · 하강 자세(등 바깥) 수정
- **변경 목적**: 도주 쥐가 문 오른쪽 벽에 부딪히던 문제(문 중심 오인), 하강 때 배가 바깥을 보던 자세
- **수정/추가된 파일**:
  - [RatSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RatSpawner.cs), [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — `_exitPoint`/`_exitApproachPoint` x 5→**3.0**. 벽 조각(SI_Env_Wall_Door_Small_01)은 (5,0,25)에 있지만 문짝은 조각 안에서 왼쪽으로 치우쳐 있어 실측 필요했음. 카메라를 문 정면에 세워 3단계(5→4.2→3.5→3.0) 이분 탐색으로 보정)
  - [Rat.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Rat.cs) (수정 — `SetClimbPose`를 up벡터 지정 방식으로 재작성: 등(로컬 +Y)이 항상 바깥, 오르기=코 위/내려오기=코 아래. 운반 재료는 월드 고정이라 영향 없음)
- **검증** (플레이 모드): x=3.0 목표의 쥐가 문짝 정면에서 소멸(스크린샷), 선반 하강 쥐의 등이 실내 쪽으로 보이는 것 확인

### 🕒 [2026-08-05 12:55] - 빈손 쥐·겹침 스폰 수정
- **변경 목적**: 안 훔치고 나가는 쥐(도달 불가 목표), 가구와 겹쳐 생성되는 쥐
- **수정/추가된 파일**: [RatSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RatSpawner.cs) (수정)
- **세부 변경점**:
  - **빈손 쥐 원인**: 목표 추첨에 동쪽 음료·디저트 선반(x 23~30)이 포함돼 있었는데 주방에서 도달 경로가 없어 끼임→포기(빈손 도주)만 반복 — `_shelfTargetMaxX`(8.5) 필터로 **창고(서쪽) 선반 + 재료통만** 대상이 되게 제한. 추첨 20회 샘플에서 동쪽 선반 0회 확인
  - **겹침 스폰 원인**: 한 점 구(0.35 높이, r0.22) 검사가 상판 아래 틈을 통과 — 쥐 몸 부피 캡슐(0.3~0.5 높이, r0.2)로 강화. 1차 시도에서 캡슐 하단이 바닥 콜라이더를 파고들어 전 지점 불합격이 나는 버그를 겪고 바닥 이격 반영
  - 검증: 30회 강제 스폰 전수에서 가구 겹침 0
- **비고**: 전부 빈 상태(재고 0)면 여전히 "그냥 지나가는 쥐"가 정상 동작으로 나온다 — 게임 초반 창고가 비기 전에는 드묾

### 🕒 [2026-08-05 13:15] - 스윙을 내려찍기(패는 모션)로 재설계
- **변경 목적**: 수평 야구 스윙 → 어깨 뒤로 들었다 정면 바닥으로 내려찍는 타격감
- **수정/추가된 파일**: [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정)
- **세부 변경점**:
  - 3단계 피치 곡선: 들어올림 200°→250°(감속) 0~30% / 내려찍기 250°→55°(가속) 30~60% / 복귀 55°→200°(스무스) 60~100%. 평소 파지(헤드 위 200°)에서 끊김 없이 이어진다
  - 피치 하한 55° = 헤드가 바닥 y≈0.16을 때리되 파고들지 않는 실측값. 그립 보정은 상수 적용(내려찍기 전 구간에서 봉이 손 안에 머묾)
  - 타격 판정을 임팩트 순간(진행 60%)으로 이동, 스윙 시간 0.35→0.45초(들어올림 예비 동작 몫)
- **검증** (플레이 모드): 임팩트 프레임 고정 스크린샷 — 헤드가 정면 바닥에 닿고 봉이 손으로 이어지는 내려찍기 자세 확인. 컴파일 에러 0

---

## 📌 21단계: 방 가구 4종 · 펫 시스템 (강아지/고양이/사료/침대) · 스윙 지렛대 수정

### 사용자 지시 프롬프트 원문
> 근데 지금 뭔가 때려질 때 위에 대걸레 헤드쪽보다 아래쪽이 더 나가는게 먼저 보이네... 그리고 가구 같은것도 더 추가했으면 좋겠어... 소파라던가, 의자, 책장, 식탁 이런거 강아지나 고양이 같은것도 키울 수 있고, 막 강아지, 고양이 사료나 강아지 침대 이런것도 할 수 있었으면 좋겠네. 에셋은 없지만 너가 만들어줘..

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (스윙 지렛대 아티팩트)**: 손이 봉 중간(0.65)을 쥐어 손 아래 토막(0.3m)이 내려찍기 때 반대로 튀어나왔다. 그립을 봉 끝(0.9)으로 옮기고 임팩트 피치를 55→60°로 보정(헤드 바닥 높이 유지).
- **ADR-2 (코드 카탈로그)**: 신규 품목 8종을 씬/프리팹 에셋 없이 `RoomExtraCatalog` 정적 클래스가 프리미티브로 조립한 **비활성 템플릿**으로 제공. 상점의 기존 "코드 생성 품목" 경로(BuildGeneratedEntries — 바닥재 선례)에 가구 탭 분기를 추가해 등록한다. 씬 diff 0으로 품목이 늘어나는 구조.
- **ADR-3 (저장/복원 연결)**: `RoomDecor.FindPrefab`이 씬 배열에서 못 찾으면 코드 카탈로그로 폴백. 비활성 템플릿의 복제본은 구매/복원 두 경로 모두 `SetActive(true)`로 깨운다. 펫도 가구와 같은 규약(PickupableItem+이름)으로 저장되므로 위치까지 복원된다.
- **ADR-4 (펫 = 방 전용 자율 FSM)**: `Pet` 컴포넌트 — 배회↔쉬기 기본, 방에 사료 그릇이 있으면 18% 확률로 가서 식사(머리 까딱 3~5초), 침대가 있으면 14%로 가서 옆으로 누워 잠(6~11초). 꼬리 살랑임(개 9Hz/고양이 5Hz). **방 밖에서는 완전 정지** — 가게로 데려가도 AI 관측·매장 로직에 영향 없는 조각상이 된다. 외부 이동(플레이어가 들고 다님) 감지 시 1.2초 대기 후 재개. 배회 경계는 `RoomDecor.RoomHalf`(public 승격)와 연동해 방 확장을 따라간다.

### 🕒 [2026-08-05 13:35] - 21단계 구현 및 검증
- **수정/추가된 파일**:
  - [RoomExtraCatalog.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomExtraCatalog.cs) (신규 — 소파/의자/책장(책 10권 포함)/식탁/강아지/고양이/사료 그릇/펫 침대 프리미티브 조립 + 카탈로그 항목)
  - [Pet.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Pet.cs) (신규 — 자율 행동 FSM)
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정 — 가구 탭 코드 품목 + 구매 복제본 SetActive)
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — FindPrefab 폴백, 복원 SetActive, RoomHalf public)
  - [Inventory_UI.cs](file:///C:/mainproject/Assets/Scripts/UI/Inventory_UI.cs) (수정 — 핫바 한글 라벨 8종)
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — 그립 0.9/임팩트 60°)
- **검증** (플레이 모드): 카탈로그 8종($25/$10/$20/$18/$50/$45/$5/$12) 생성 확인, 방에 직접 배치한 강아지·고양이가 방 경계(RoomHalf 4.1) 안에서 배회하는 것 좌표로 확인, 방 스크린샷으로 소파·식탁·사료 그릇·침대·강아지 육안 확인. 컴파일 에러 0
- **미검증**: 상점 UI 실제 구매 흐름(Tab→카드 클릭), 저장 후 리로드 복원, 식사/잠 연출 육안, 스윙 수정 체감 — 실플레이 확인 필요

### 🕒 [2026-08-05 13:45] - 신규 품목 가격 조정
- **변경 목적**: 밸런스 지시 — 강아지/고양이 $100, 펫 침대 $30, 식탁 $25, 의자 $15
- **수정/추가된 파일**: [RoomExtraCatalog.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomExtraCatalog.cs) (수정 — 가격표만. 소파 $25·책장 $20·사료 그릇 $5는 유지)

## 📌 신규 단계: 방 QoL 대개편 — 창문/커튼 시공, 펫 배고픔·가출, 상점 펫 탭·스크롤, 각종 버그 수정

**사용자 지시 프롬프트 원문 (요약 병합, 3연속 지시):**
> 집 넓혔을 때 반대편 벽에 안개가 낀 거처럼 되네.. 글고 원래 강아지나 가구들 F로 내려놓는건데 안돼 지금 가구 사이즈도 너무 작아. 그리고 동물들은 다리가 바닥을 뚫고 있어. 가구에 창문도 살 수 있게 해서 배치하면 거기가 뚫려서 밖이 보이게, 빛도 들어오게. 커튼도 여러색으로 (창문 30, 커튼 25). 강아지/고양이 하루 밥 안 주면 배고파하는 이펙트, 3일 안 주면 가출.
> 주문 태블릿에 스크롤바, 펫 항목 분리. 먹튀범 맞을 때 (첨부한) 소리 랜덤 재생. 밥 안 주면 dog/kitten 사운드(고양이 앞 2초, 강아지 5초) 1회. "펫이 배고파합니다" UI. 3일 굶으면 쪽지 남기고 사라짐. 쓰레기통 가구 추가(Q로 폐기, 펫은 불가).
> 쪽지 멘트: "반려동물이 너무 오래 방치되어 동물 구조대에서 데려갔습니다."

**기술적 해결책 및 ADR 요약:**
1. **안개 낀 벽 (원인 진단)**: 씬 포그(시작 45m)는 무관. 벽 머티리얼(Standard, Smoothness 0.5) + 스카이박스 반사가 원인 — 넓힌 방에서 먼 벽을 비스듬히 보면 프레넬 반사로 하늘색이 뿌옇게 낌. RoomDecor가 만드는 인스턴스 머티리얼(벽·바닥·천장)을 전부 무광(Glossiness/Metallic 0)으로 통일해 해결.
2. **F 배치 불가 (원인 2중)**: ① 펫 계열(Pet_*)이 Furniture_ 접두사 규약 밖이라 고스트 배치·세이브에서 제외돼 있었음 → 배치/저장 판정을 `IsGhostPlaceable`(Furniture_+Pet_, 시공 자재 제외) 헬퍼로 통합. ② 조준 사거리가 인스펙터 6m 고정이라 넓힌 방 바닥에 못 닿음 → `AimDistance` 프로퍼티로 `RoomHalf*2+2` 하한 보장.
3. **가구 크기**: 플레이어 모델(~3.4m, 월드 1.8배 스케일) 대비 실측 1:1 조립이라 작아 보임 → RoomExtraCatalog `NewTemplate`에서 템플릿 루트를 일괄 1.8배(WORLD_SCALE).
4. **다리 파묻힘**: Q 내려놓기의 밑면 정렬이 첫 렌더러(몸통) 바운드만 사용 → 전체 렌더러 합산 바운드(Encapsulate)로 교체.
5. **창문 시공 (벽당 1개, $30)**: 창문 키트를 들고 벽 조준+F → 해당 벽의 렌더러/콜라이더를 끄고 구멍을 남긴 4분할 큐브 조각 + 프레임 + 반투명 유리 + 채광 포인트 라이트를 컨테이너로 재조립(실제 지오메트리 구멍이라 스카이박스가 보이고 햇빛 유입). 조각은 벽의 인스턴스 머티리얼을 공유해 벽지 시공 색이 자동 연동. 남쪽 벽은 문 회피 오프셋(±2.4m) 강제. 방 확장 시 컨테이너 재조립. 세이브 스키마에 `windows` 리스트(WindowData) 추가.
6. **커튼 ($25×4색)**: 색상별 품목(Furniture_CurtainRed/Blue/Yellow/Purple). 설치된 창문(Hole 노드) 조준+F → 봉+양옆 천 패널 장착, 색은 키트 천 렌더러 색을 그대로 사용(색상 추가 시 코드 수정 불필요). 커튼 상태는 WindowData에 저장.
7. **펫 배고픔/가출**: Pet이 TimeManager.DayStarted 구독. 하루 굶으면 HungryDays 증가 → 머리 위 주황 느낌표 이펙트(프리미티브 조립+에미션) + ScreenToast("강아지가 배고파합니다") + 3D 울음소리 1회(강아지 앞 5초/고양이 앞 2초 트리밍). 3일 연속이면 보호소 쪽지(Furniture_PetNote, TextMesh 문구) 남기고 파괴. 급식은 펫 사료($3) 소모품으로 그릇 채우기(Kibble 토글) 또는 펫 직접 급여, 펫은 밥이 담긴 그릇을 우선 탐색해 먹음. 배고픔 상태는 방 세이브(PlacedFurniture 확장 필드)에 영속.
8. **상점 개편**: ShopCategory.Pet 신설(enum 뒤에 추가해 직렬화 호환), 탭-값 매핑 테이블로 하이라이트 버그 예방. 상품 그리드를 ScrollRect+RectMask2D+세로 스크롤바로 전환, 콘텐츠 높이를 줄 수 기반 계산.
9. **사운드**: 다운로드 mp3 4종을 Resources/Audio에 PascalCase로 복사(DineDashHurtA/B, PetHungryDog/Cat). GameSfx가 Resources에서 로드(씬 재배선 불필요), Customer.OnMopWhacked 타격마다 2종 랜덤 재생(전용 AudioSource, 연타 시 재시작).
10. **쓰레기통 ($10)**: 기존 TrashBin 마커 컴포넌트 재사용. Player_ItemPickup Q 폐기 분기에 Pet 컴포넌트 가드 추가("펫은 버릴 수 없습니다" 토스트). 사료 든 F가 그릇 줍기로 새지 않도록 급식 대상 조준 시 줍기 양보.
11. **신규 파일 ScreenToast**: 화면 상단 토스트 공용 헬퍼(코드 조립 캔버스, 자동 페이드, 스택).

### 🕒 [2026-08-05 15:39] - 방 QoL 대개편 (창문/커튼/펫 배고픔/상점 개편/버그 4종)
- **변경 목적**: 넓힌 방의 뿌연 벽, F 배치 불가, 가구 크기, 펫 다리 파묻힘 수정 + 창문/커튼/쓰레기통/펫 사료 신규 콘텐츠 + 펫 배고픔·가출 시스템 + 상점 스크롤/펫 탭 + 먹튀·펫 효과음
- **수정/추가된 파일**:
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — 무광화, Pet_ 배치/저장, AimDistance, 창문/커튼 시공, 급식, 세이브 스키마)
  - [RoomExtraCatalog.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomExtraCatalog.cs) (수정 — 1.8배 스케일, 창문/커튼4색/쓰레기통/펫사료/쪽지 템플릿, 카테고리)
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정 — Pet 탭, 그리드 스크롤)
  - [Pet.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Pet.cs) (수정 — 배고픔/가출/급식/울음/이펙트, 들림 중 행동 정지)
  - [ScreenToast.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/ScreenToast.cs) (신규 — 화면 토스트 헬퍼)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 드롭 합산 바운드, 펫 폐기 금지, 급식 F 양보)
  - [GameSfx.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/GameSfx.cs) (수정 — 먹튀 타격음 2종 랜덤)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — 타격 시 효과음 호출 1줄)
  - [DineDashHurtA.mp3](file:///C:/mainproject/Assets/_Project/Resources/Audio/DineDashHurtA.mp3) 외 오디오 4종 (신규 — DineDashHurtB/PetHungryDog/PetHungryCat)
- **세부 변경점**:
  - 플레이 모드 검증 완료: 카탈로그 15품목 조립, 창문 시공(하늘 관통+채광), 커튼 장착, 배고픔 1일차 이펙트+울음+토스트, 3일차 가출+쪽지 문구, 급식 E2E(그릇에 밥→펫이 걸어가 먹음), 방 확장 후 창문 유지, 세이브 JSON에 창문/쪽지 포함, 타격음 로드/재생
  - 미검증(수동 확인 권장): 실제 키 입력 기반 F 배치/급식 조작감, 스크롤바 마우스 드래그, 사운드 볼륨 밸런스

## 📌 신규 단계: 방 QoL 피드백 반영 — 커튼 색 버그, 침대 개선, 먹튀범 넘어짐, 창밖 동네 디오라마

**사용자 지시 프롬프트 원문 (요약):**
> 커튼 색 적용이 안되고 갈색 고정, 봉 좀 더 두껍게. 펫 침대 가운데서 자게 + 벽에 안 뚫리게 + 한 마리만. 펫한테 직접 F 말고 사료 그릇에 F로 밥 담기게. 먹튀범은 패면 한번 넘어지고 1초 뒤 일어나서 후다닥 나가게. 창문 밖을 보면 월드가 다 보여 — 진짜 집처럼 주변에 건물들 보이게, 바닥도 배치해줘.

**기술적 해결책 및 ADR 요약:**
1. **커튼 갈색 고정 버그**: 커튼 키트 조립 시 봉(갈색)이 첫 파츠라, 커튼 시공이 "첫 렌더러 색"을 읽으며 봉 색이 적용됨. 천 파츠에 "Fabric" 이름을 부여하고 시공 코드가 이름으로 조회하도록 수정. 봉 반지름 0.05→0.12.
2. **펫 침대**: 취침 도착 시 침대 정중앙으로 스냅 + 방 중앙을 바라보고 눕게(벽 관통 방지) + 쿠션 높이(+0.15) 반영, 기상 시 y 복원(WakeUp). ClaimedBed 프로퍼티 기반 점유제로 한 침대에 한 마리만(자러 가는 중 포함).
3. **급식 단순화**: 펫 직접 급여(FeedDirectly) 제거 — 사료 그릇 채우기 단일 경로. Player_ItemPickup의 F 양보 판정도 그릇만 대상.
4. **먹튀범 넘어짐**: 검거 타격 시 KnockdownRoutine — 뒤로 쓰러짐(0.22초, 가속) → 1초 기절 → 기상(0.3초, easeOut) → 이동속도 1.6배로 도주. 누운 동안 _isKnockedDown 가드로 FSM(Update) 정지.
5. **창밖 동네 디오라마**: 방(200,-50,200)이 마을과 격리돼 창밖이 허공이던 문제. 씬에 RoomSurroundings 루트를 신설해 기존 원경 잔디(Ground_Grass_Far) 복제 320×320 바닥 + 마을 건물 인스턴스 8채(Shop_A/B, Building_E/M/Q/N/S/X)를 사방에 방을 바라보게 복제 배치. 실제 마을 에셋 재사용이라 아트 톤 일치. (플레이 모드에서 배치했다가 휘발되는 실수를 에디트 모드 재배치로 정정 후 씬 저장)

### 🕒 [2026-08-05 16:55] - 방 QoL 피드백 반영 (커튼/침대/급식/넘어짐/창밖 풍경)
- **변경 목적**: 커튼 색 미적용 버그 수정, 펫 침대 취침 품질 개선, 급식 동선 단순화, 먹튀범 검거 타격감, 창밖 풍경 조성
- **수정/추가된 파일**:
  - [RoomExtraCatalog.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomExtraCatalog.cs) (수정 — 커튼 키트 Fabric 명명·순서, 봉 두께)
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — Fabric 색 조회, 설치 봉 0.12, 직접 급여 제거)
  - [Pet.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Pet.cs) (수정 — 침대 중앙 취침/점유제/기상 복원, FeedDirectly 제거)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 급식 양보 판정 그릇 한정)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — 검거 넘어짐 연출 + FSM 가드)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — RoomSurroundings: 잔디 바닥 + 이웃 건물 8채)
- **세부 변경점**:
  - 플레이 검증: 파란 커튼 색 정상 적용, 북쪽 창밖으로 이웃 상점 건물·잔디 확인, 서쪽 건물 시야 보정 후 씬 저장
  - 유의: 기존 세이브에 이미 설치된 커튼은 저장된 갈색을 유지함(신규 설치부터 정상 색). 먹튀범 넘어짐 회전 축(발 기준)은 실플레이 확인 권장

### 🕒 [2026-08-05 17:05] - 대걸레 타격 밸런스 조정
- **변경 목적**: 먹튀범 검거 필요 타수 2→3대(쥐는 기존 2대 유지), 스윙 사거리 1.4배(2.4m→3.4m)
- **수정/추가된 파일**:
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — _dineDashHitsRequired 2→3)
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — _whackRange 2.4→3.4)
- **세부 변경점**:
  - 두 값 모두 프리팹/씬에 직렬화돼 있지 않음을 확인(grep) — 코드 기본값 수정만으로 적용됨
  - 쥐 타수는 Rat.cs의 HITS_TO_KILL = 2 그대로 (요청과 일치)

### 🕒 [2026-08-05 17:07] - 창밖 디오라마 스케일 축소
- **변경 목적**: 가짜 집 주변 건물이 방 대비 너무 크고 바닥(320×320)이 과하게 넓다는 피드백 — 참고 사진처럼 소형 주택을 방 가까이 촘촘하게, 바닥은 무리를 딱 덮을 크기로
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — RoomSurroundings 재구성)
- **세부 변경점**:
  - 기존 대형 건물 8채 → 소형 주택 7채(Building_M/F/W/E/N/N(1)/building_X, 7~11m급)로 교체, 방 중심 반경 15~17m 배치
  - 잔디 바닥 320×320 → 58×58 (건물 무리만 덮는 크기)
  - 방 최대 확장(벽 ±10m) 시에도 건물과 겹치지 않는 간격 유지, 탑뷰 스크린샷으로 확인 후 씬 저장

## 📌 신규 단계: 창문 자동 시공 재설계 + 조명/그림자/디오라마 품질 수정

**사용자 지시 프롬프트 원문 (요약):**
> 창문 빛에 도트무늬가 생겨. 집 넓히면 이웃집이 우리집을 침범해. 사료 그릇 F 배치가 안 돼. 창문은 직접 배치 말고 사면 알아서 뚫리게 — 벽1 중앙→벽2 중앙→벽3 중앙→그 다음엔 벽1에 양옆 2개(벽당 최대 2개). 창문 세로로 키워줘. 벽이 멀리서 아직 안개처럼 밝아. (+정산 도장 WARNING 글자가 네모칸이랑 안 맞아)

**기술적 해결책 및 ADR 요약:**
1. **사료 그릇 F 배치 불가 (버그)**: "Pet_FoodBowl"이 사료 제외 접두사 "Pet_Food"에 걸려 고스트 배치에서 빠짐 → 그릇이 아닐 때만 사료 제외로 조건 수정.
2. **창문 자동 시공**: 수동 조준 시공(HandleWindowInstall) 제거. RoomShopUI.Buy가 창문 품목이면 결제 후 RoomDecor.TryBuyWindow 호출 — 빈 벽(북→동→서, 문 있는 남쪽 제외) 중앙에 하나씩, 다 차면 벽마다 중앙 창을 좌(-2.3)로 밀고 우(+2.3)에 추가(커튼 상태 유지). 벽당 최대 2개, 초과 구매는 환불+안내. RebuildWindowWall을 다중 구멍 세그먼트(왼→오 커서 방식)로 일반화, 구멍 노드 Hole_n 인덱스로 커튼 조준 매핑. 창 크기 세로 2.4→3.4m(sill 1.8).
3. **도트무늬 빛(그림자 디더링)**: 그림자 거리 150→80 + 그림자 해상도 VeryHigh(전역 QualitySettings + 태양광 Light override) — 셰도맵 텍셀 밀도를 올려 소프트 섀도 디더 해소.
4. **이웃집 침범**: 회전 반영 실측 바운드 기준으로 각 건물을 확장 안전선(중심 13.5m) 밖으로 밀어냄(최대 5.5m 이동), 잔디도 무리+3m로 재계산(56m). 최대 확장(5단계)에서 침범 0 검증.
5. **안개처럼 밝은 벽 (근본 원인 규명)**: 라이트 전부 꺼도 재현 → 스카이박스 주변광이 원인. 흰색(0.95) 벽이 하늘 밝기를 그대로 반사해 클리핑되던 것. 벽/천장 기본색을 0.8배 톤다운(WALL_TONE) + RoomLight 1.5/22→0.7/18 + 창문 채광 라이트 1.1/7→0.45/5.5(다창 가산 누적 대비).
6. **정산 도장 정렬**: 도장 제목 텍스트가 부모 상단 앵커 기준이라 박스 위로 삐져나감 → 속판 높이 절반만큼 내려 정중앙 배치.

### 🕒 [2026-08-05 17:30] - 창문 자동 시공 + 조명/그림자/디오라마/도장 수정
- **변경 목적**: 위 6개 항목
- **수정/추가된 파일**:
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — TryBuyWindow, 다중 창문 재조립, 그릇 배치 버그, WALL_TONE, 채광 라이트 완화)
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정 — 창문 구매 자동 시공 분기)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 도장 제목 중앙 정렬)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 디오라마 밀어내기/잔디 재조정, RoomLight 0.7/18, 태양광 그림자 해상도)
  - ProjectSettings (수정 — shadowDistance 80, shadowResolution VeryHigh)
- **세부 변경점**:
  - 플레이 검증: 자동 배정 순서(N→E→W 중앙→쌍 전환→7번째 거부), 벽당 2창 지오메트리(Segments 7개/Hole_0·1), 최대 확장 침범 0, 도트무늬 해소, 벽 톤 정상(0.76), 창밖 이웃집 뷰
  - 유의: 구 세이브의 벽지 색은 저장값 그대로 복원되므로 예전 밝은 기본색이면 다시 밝게 보일 수 있음(벽지 재시공 시 해결)

### 🕒 [2026-08-05 17:42] - 구세이브 벽색 톤 유지 + 상점/재료 썸네일 실사화
- **변경 목적**: 벽이 다시 밝아 보이는 문제(구 세이브의 밝은 기본색 복원이 톤다운을 덮어씀), 상점 코드 조립 품목·재료 주문 신규 재료의 색상 사각형 썸네일을 실물 이미지로
- **수정/추가된 파일**:
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — 복원 시 기본색(원본/톤다운 모두) 스킵, 벽지 색만 복원)
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정 — 썸네일 없는 품목을 ItemIconGenerator로 즉석 촬영, 프리팹당 캐시)
  - [SupplyOrderUI.cs](file:///C:/mainproject/Assets/Scripts/SupplyOrderUI.cs) (수정 — PNG 없는 재료를 선반 실물 촬영으로 폴백)
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정 — GetDisplaySample 공개 접근자 추가)
- **세부 변경점**:
  - 플레이 검증: 소파/강아지/창문/쓰레기통 썸네일 생성, 재료 새우/치킨/디저트(브라우니 실물) 썸네일 OK, 구 세이브 로드 후 벽 색 톤다운(0.76) 유지
  - 참고: 디저트 선반은 브라우니·쿠키가 "디저트" 한 칸이라 주문 UI에도 디저트 1행으로 표시됨 (썸네일은 브라우니 실물)

## 📌 신규 단계: 서빙 오답 판정 버그 수정 + 쥐 스폰 정상화

**사용자 지시 프롬프트 원문:**
> 지금 버그가 있는 것 같은데 주문이 맞는데 자꾸 주문이 틀렸다고 하거든? 너가 한 번 테스트 해봐줄래? 그리고 이제 쥐는 잘 됐으니까 다시 하루에 5번 정도만 나오게 수정해줘

**기술적 해결책 및 ADR 요약:**
1. **서빙 오답 판정 (원인 조사)**: 플레이 모드에서 실제 손님 주문(햄버거 No.1)에 정확히 일치하는 트레이를 구성해 판정 함수(TryMatchOrderSlots + 번호 대조)를 직접 실행 → 정답 처리 확인. 메뉴 10종의 기대 접두사(Burger_표시명 / Packed_Fries / Filled_Cola / Fried_Chicken)와 조립대·기계 산출 이름 규약도 전수 대조 → 일치. 남은 경로를 추적한 결과 **에임 판정의 기하학적 결함** 발견: 손님별 테이블 판정점이 `손님 위치 + 정면 × _tableDistance(0.82)` = 테이블 중앙이라, 마주 앉은 두 손님의 판정점이 사실상 동일 지점(반경 0.8 구체도 겹침). 테이블 부근을 조준하고 서빙하면 동률 타이브레이크가 반대편 손님을 고를 수 있어, 정답 트레이가 그 손님 기준 번호/구성 불일치 → 오답 처리 + 엉뚱한 손님 화남.
2. **수정**: 테이블 판정점을 "손님 쪽 절반 지점"(정면 × _tableDistance × 0.5)으로 이동 — 손님별 판정 구역이 분리되고, 겹치는 중앙부는 중심각 타이브레이크가 가까운 쪽(의도한 손님)을 고른다. 플레이어/AI 서빙이 같은 함수를 쓰므로 양쪽 모두 수정된다.
3. **쥐 스폰**: 씬(Maps.unity)의 RatSpawner에 테스트값(_minDay 1, 간격 10/10초, _maxPerDay 999)이 직렬화되어 있었음 → 정상값(_minDay 2, 간격 35~60초, _maxPerDay 5)으로 씬 직접 수정.

### 🕒 [2026-08-06 KST] - 서빙 에임 판정 수정 + 쥐 스폰 정상화
- **변경 목적**: 정답 서빙이 마주 앉은 손님에게 꽂혀 오답 처리되는 버그 수정, 쥐 하루 5마리 제한
- **수정/추가된 파일**:
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정 — 테이블 에임 판정점을 손님 쪽 절반 지점으로)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — RatSpawner 정상값)
- **세부 변경점**:
  - 유의: Maps.unity를 에디터 밖에서 수정함 — Unity가 씬을 연 채였다면 씬 재로드 필요(그냥 저장하면 쥐 설정이 테스트값으로 되돌아감)
  - 미검증: UnityMCP 연결 끊김으로 수정 후 인게임 재현 테스트는 보류 — 마주 앉은 손님 2명 테이블에서 서빙 테스트 권장

## 📌 신규 단계: 인벤토리 아이콘 색 통일 · 재료 신청 버튼 위치 · 레시피 북 방향키 이동 차단

**사용자 지시 프롬프트 원문:**
> 내가 저번에 인벤토리에 들어갈 때 물건 색 통일해달라고 했던 것 같은데 지금 패티 색 다른거 보여? 수정해줘. 글고 MCP 연결 안된거 뭔 말인지모르겠는데 안되면 너가 한 번 해봐. 글고 지금 주문 창 오른쪽 아래 버튼이 태블릿에서 삐져나간거 보여? 버튼 위치들 좀 더 왼쪽으로 땡겨줘. 글고 탭 키 누른 상태에서 방향키로 페이지 넘기다보면 플레이어가 좌우로 움직이고 있는데 탭 누른 상태에선 막아줘.

**기술적 해결책 및 ADR 요약:**
1. **아이콘 색 불일치 (원인 규명)**: ItemIconGenerator가 촬영 시 씬 라이트를 끄고 ambientIntensity=1로 고정했지만, 주변광의 "색"은 씬 시간대(낮/저녁 스카이박스)를 그대로 따라간다. 아이콘 캐시가 아이템 인스턴스별이라 집은 시각마다 다른 색조로 구워져 같은 생패티도 슬롯마다 색이 달랐다. 촬영 동안 AmbientMode.Flat + 고정 회색(0.55)으로 교체하고 촬영 직후 원상복구 — 언제 찍어도 동일 색 보장.
2. **MCP**: 실제로는 정상 연결 상태(read_console 등 호출 성공). 플러그인 창의 "Not Configured"는 Claude CLI 경로 자동 탐지 실패 표시일 뿐, 세션은 HTTP(127.0.0.1:8080)로 연결됨 — 코드 수정 불필요.
3. **재료 신청 버튼**: 닫기 버튼 중심이 pageWidth/2−50(폭 120)이라 오른쪽 끝이 화면 밖 +10px까지 초과. 신청 확정 −220→−244, 닫기 −50→−86으로 이동해 화면 안쪽 26px 여백 확보.
4. **방향키 이동 차단**: Player_Movement가 Input.GetAxis("Horizontal/Vertical")를 쓰는데 Unity 기본 축에는 방향키가 포함돼, 레시피 북(Tab) 페이지 넘김용 방향키가 이동 입력으로도 새어 들어감. RecipeBookUI.IsBookOpen 동안은 WASD 키만 이동으로 받도록 분기 — 책 보며 WASD로 걷는 기존 설계는 유지.

### 🕒 [2026-08-06 13:05] - 아이콘 주변광 고정 · 신청 버튼 좌측 이동 · 책 열림 중 방향키 이동 차단
- **변경 목적**: 인벤토리 생패티 아이콘 색 제각각, 재료 신청 창 닫기 버튼 태블릿 이탈, 레시피 북 페이지 넘김 시 플레이어 좌우 이동 버그
- **수정/추가된 파일**:
  - [ItemIconGenerator.cs](file:///C:/mainproject/Assets/Scripts/UI/ItemIconGenerator.cs) (수정 — 촬영 중 주변광 Flat 고정색 교체/복원)
  - [SupplyOrderUI.cs](file:///C:/mainproject/Assets/Scripts/SupplyOrderUI.cs) (수정 — 신청 확정/닫기 버튼 좌측 이동)
  - [Player_Movement.cs](file:///C:/mainproject/Assets/Scripts/Player_Movement.cs) (수정 — 레시피 북 열림 중 WASD만 이동 입력)
- **세부 변경점**:
  - Unity 리프레시+컴파일 완료, 콘솔 컴파일 에러 0 확인 (UnityMCP)
  - 유의: 이미 실행 중인 플레이 세션의 아이콘 캐시는 세션 재시작(플레이 재진입) 시부터 통일된 색으로 재생성됨
  - 미검증: 버튼 위치·아이콘 색·방향키 차단의 육안/조작감 확인은 실플레이 권장

## 📌 신규 단계: 키 리바인딩 실제 반영 + 중복 방지 · 펫 급식 버그 · 집 계단 끼임 수정

**사용자 지시 프롬프트 원문 (요약 병합, 3연속 지시):**
> 설정창에서 wasd키랑 상호작용키 바꿀수잇는거 알지? 지금까지한거 플레이어가 설정한 키에 맞게 한거 맞아? … 상호작용 같은거 F로 해달라고 한 건 다 저 상호작용 키가 F일때 얘기였어
> 그냥 지금 설정창에 키를 바꿔도 실제로 키가 바뀌게 안 되어있네... 그것도 같이 수정해줘. 그리고 키는 중복으로 등록 안 되게 막아줘. 글고 펫 사료 줄 때 사료그릇을 바닥에 F로 배치하고, 펫 사료를 따로 사서 사료그릇에 F를 눌러야 사료가 들어가게 해달라고 했는데 지금 안 되어있어
> 플레이어가 집 들어갈 때 집 문에 가끔씩 끼어서 이도저도 못할때가 있던데 그거도 안 끼게 수정해줘

**기술적 해결책 및 ADR 요약:**
1. **리바인딩 미반영 (원인)**: 설정창(SettingsManager)은 PlayerPrefs("Key_액션")에 저장+버튼 표시만 하고, 게임플레이 코드는 어디서도 이 값을 읽지 않았다 — 이동은 Input Manager 고정 축, 상호작용은 각 스크립트의 직렬화 KeyCode.F 하드코딩.
2. **ADR-1 (KeyBindings 정적 헬퍼)**: PlayerPrefs를 1회 파싱·캐싱하는 `Scripts.KeyBindings` 신설(Forward/Left/Backward/Right/Grab/Drop). 설정 변경/초기화 시 SettingsManager가 Reload() 호출. `ResolveInteract(직렬화키)`는 직렬화값이 기본 F일 때만 Grab 바인딩으로 치환해 인스펙터 특수 키를 존중한다. **ServeMode 씬에서는 리바인딩을 무시하고 기본 키 반환**(씬 로드당 1회 ServeModeBootstrap 존재 검사) — 텔레옵 기록/재생의 F 규약 보호, Teleop 스크립트는 무수정.
3. **ADR-2 (이동 입력 재편)**: Player_Movement가 GetAxis 대신 바인딩 키 직접 폴링(ReadMoveInput). 방향키는 보조 입력으로 유지하되 레시피 북이 펼쳐진 동안은 제외(직전 단계 수정 통합). GetAxis의 가감속 스무딩은 사라짐(즉각 반응) — 체감 확인 필요.
4. **중복 방지**: ApplyRebind에서 ① 고정 조작 키(Shift/Space/Tab/G) ② 다른 액션에 배정된 키면 거부하고 이전 키 표시 복원. ESC는 리바인딩 취소 키라 도달 불가.
5. **펫 급식 버그 (원인)**: RoomDecor의 급식 분기 `held.name.StartsWith("Pet_Food")`에 그릇 제외가 빠져 있었다 — 그릇 이름 "Pet_FoodBowl"도 같은 접두사로 시작해, 그릇을 든 F가 배치 대신 급식 분기로 새서 바닥 배치가 불가능했다. `!StartsWith(FOOD_BOWL_PREFIX)` 추가로 그릇 배치와 사료 채우기 흐름 분리.
6. **집 계단 끼임 (원인)**: 집 현관은 1.35m 포치 위, 계단 첫 단 높이 0.32m가 CharacterController stepOffset(0.3)을 초과하는 경계값 — 단 모서리 걸림/점프 착지 시 계단 양옆 벽 틈 끼임 발생. 계단 실측(모서리 공선 기울기 0.675/m) 후 **보이지 않는 BoxCollider 경사면(33.8° < slopeLimit 45°)**을 모서리보다 2cm 위로 덮어 매끈하게 오르내리게 함. 렌더러 없음(시각 무변화), Exterior 하위 배치, 에디트 모드에서 씬 저장.

### 🕒 [2026-08-06 13:27] - 키 리바인딩 연결·중복 방지·펫 급식·계단 램프
- **변경 목적**: 설정창 키 변경 실반영, 중복 키 방지, 사료그릇 배치/채우기 흐름 복구, 집 계단 끼임 해소
- **수정/추가된 파일**:
  - [KeyBindings.cs](file:///C:/mainproject/Assets/Scripts/KeyBindings.cs) (신규 — 리바인딩 캐시 + ServeMode 가드)
  - [SettingsManager.cs](file:///C:/mainproject/Assets/Scripts/UI/SettingsManager.cs) (수정 — 중복/고정 키 거부, Reload 호출)
  - [Player_Movement.cs](file:///C:/mainproject/Assets/Scripts/Player_Movement.cs) (수정 — 바인딩 키 이동 입력 + 방향키 보조)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 잡기/버리기 키)
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs), [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs), [ServingMat.cs](file:///C:/mainproject/Assets/Scripts/ServingMat.cs), [SupplyKiosk.cs](file:///C:/mainproject/Assets/Scripts/SupplyKiosk.cs), [BurgerAssembler.cs](file:///C:/mainproject/Assets/Scripts/BurgerAssembler.cs), [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs), [IngredientProcessor.cs](file:///C:/mainproject/Assets/Scripts/IngredientProcessor.cs), [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs), [DeliveryBox.cs](file:///C:/mainproject/Assets/Scripts/DeliveryBox.cs), [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — F 폴링을 ResolveInteract 경유로)
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — 급식 분기 그릇 제외 + F 키 리바인딩)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — HomeStairRamp_InvisibleCollider 신규, 에디터 저장)
- **세부 변경점**:
  - 검증(에디터): 컴파일 에러 0. Key_Grab=E 재현 → Grab/ResolveInteract(F)=E, 비F 직렬화 키 불변, 원복 정상. 램프 표면 레이캐스트 전 구간(z −14.4~−16.4) 매끈한 경사 확인, 씬 저장 성공
  - 유의: Voice 키는 게임 내 소비처가 아직 없어(음성 기능 미구현) 이번 연결에서 제외
  - 미검증: 실키 입력 조작감(이동 스무딩 제거 체감), 리바인드 후 실플레이 상호작용, 계단 오르내리기 체감 — 실플레이 확인 권장

## 📌 신규 단계: 방 꾸미기 대개편 — 고스트 쏠림 수정 · B키 가구 흐름 · 펫/그릇 외형 · 침대 취침 재수정 · 펫 정면 썸네일

**사용자 지시 프롬프트 원문 (요약):**
> 가구 배치가 원하는곳에 안되고 중간에 한쪽으로 확 쏠릴때가 있는데 왜그러지? 그릇 좀 더 빈 것처럼. 펫 가운데서 자게 해달라고 했는데 또 가장자리에서 눕고 벽 뚫네. 강아지랑 고양이 태블릿에서 앞모습으로. 고양이 귀 세모+줄무늬, 강아지는 귀 내려간 말티즈로. 가구 설치/이동은 B로 — 배치된 가구 B로 인벤토리, B 한 번 더 = 설치 위치 표시, 또 B = 설치. 가구 쓰레기통에 Q로 폐기.

**기술적 해결책 및 ADR 요약:**
1. **고스트 쏠림 (원인)**: 배치 레이(TryGetAimedSurface)가 벽·가구 옆면(수직면)을 맞히면 그 지점을 그대로 배치점으로 써서, 에임이 바닥→벽으로 넘어가는 순간 고스트가 벽 쪽으로 확 딸려갔다. 수직면(normal.y<0.5) 히트는 맞은 지점 앞을 바닥으로 내려 투영(다운캐스트)해 배치점으로 삼는다. 가구 윗면 쌓기(normal.y≈1)는 기존대로.
2. **B키 가구 상태기계 (RoomDecor.HandleFurnitureKey)**: 빈손 B = 조준한 배치 가구/펫 인벤토리 회수(TryGiveItem) → 가구 든 B 1타 = 배치 모드(고스트 표시) → 2타 = 설치 확정. 고스트는 배치 모드에서만 표시(기존 자동 표시 제거). F의 가구 확정 배치 분기 삭제, F 줍기 후보에서 가구·펫 제외(IsGhostPlaceable public 승격). **B가 카메라 시점 전환(CameraRig)과 겹치므로** 가구 상호작용이 소비한 프레임은 정적 플래그로 표시하고, CameraRig를 실행 순서 300(RoomDecor 200보다 뒤)으로 옮겨 양보 — 가구 조준/소지가 아니면 기존 시점 전환 그대로.
3. **Q 쓰레기통 폐기**: 기존 DropHeldItem 폐기 분기가 이미 가구를 허용(펫·트레이만 금지) — 코드 변경 없이 B 흐름과 공존 확인.
4. **침대 가장자리 눕기 (근본 원인)**: 펫 피벗이 발밑이라 옆으로 눕는 롤(z 75°) 회전이 몸을 피벗 옆으로 밀어냈다. 침대 중앙도 피벗이 아닌 렌더러 바운드 중심으로 바꾸고, 회전 후 몸 바운드 중심을 침대 중심에 수평 재정렬(CenterBodyOnBed) + 방 반폭 기준 벽 클램프.
5. **외형(RoomExtraCatalog)**: 그릇에 윗면보다 살짝 솟은 어두운 원판(쓰레기통 입구 눈속임)으로 빈 안 표현, 사료 더미는 그 위로. 강아지 = 말티즈(흰 털 0.93, 머리 옆 처진 납작 귀), 상점 tint 동기화. 고양이 = 45° 마름모 절반 묻은 세모 귀 + 등 줄무늬 3줄.
6. **펫 정면 썸네일**: ItemIconGenerator에 촬영 방향 오버로드 추가(기본 쿼터뷰 유지). 스튜디오 조명을 고정 방향 대신 카메라 쪽 헤드라이트로 바꿔(입체감용 소폭 틀기) 어떤 방향에서도 보이는 면이 그늘지지 않게 함. 정중앙 정면은 꼬리가 머리 위 막대처럼 겹쳐 3/4 앞모습(0.35, 0.5, 1)으로 촬영.

### 🕒 [2026-08-06 13:49] - 방 꾸미기 대개편 구현 및 검증
- **수정/추가된 파일**:
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — 수직면 바닥 투영, B키 상태기계, IsGhostPlaceable public)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — F 줍기 후보에서 가구·펫 제외)
  - [CameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/CameraRig.cs) (수정 — 실행 순서 300, 가구 B 양보)
  - [Pet.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Pet.cs) (수정 — 침대 바운드 중심 취침 + 몸 재정렬 + 벽 클램프)
  - [RoomExtraCatalog.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomExtraCatalog.cs) (수정 — 그릇/말티즈/고양이 외형)
  - [ItemIconGenerator.cs](file:///C:/mainproject/Assets/Scripts/UI/ItemIconGenerator.cs) (수정 — 촬영 방향 오버로드 + 헤드라이트 조명)
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정 — 펫 3/4 앞모습 촬영)
- **세부 변경점**:
  - 검증: 컴파일 에러 0. 에디터에서 템플릿 임시 조립→아이콘 촬영으로 말티즈/세모 귀 고양이/빈 그릇 외형 이미지 확인. 플레이 모드 진입~종료 콘솔 에러 0, IsGhostPlaceable 분류(소파 O/사료 X/그릇 O) 확인
  - 유의: 기존 세이브의 배치된 펫/가구는 저장된 이름으로 템플릿을 복제하므로 로드 시 새 외형이 적용된다. 흰 말티즈는 흰 카드 배경에서 다소 연하게 보일 수 있음
  - 미검증: B 흐름 실조작(회수→고스트→설치), 침대 취침 육안, 카메라 전환과의 간섭 — 실플레이 확인 권장

## 📌 신규 단계: 가구 키 E 전환(가설치 단순화) · 아기 강아지 재디자인 · 뚫린 사료 그릇 · +$ 표시 위치

**사용자 지시 프롬프트 원문 (요약):**
> 돈 들어오는거 좀만 더 왼쪽으로. 강아지 너무 어른 같아 — 고양이보다 쪼끔 작은 아기 강아지로 디자인 변경. 그릇 "빈 것처럼"은 색 추가가 아니라 안쪽을 실제로 비워달라는 뜻. B는 3인칭 키니까 E로. 구매하면 바로 가설치(고스트)로 — 손에 드는 건 없애자(시야 가림). E로 설치, 설치된 거 E로 위치 변경. F는 소파/의자 앉기용으로 남기고 싶음.

**기술적 해결책 및 ADR 요약:**
1. **가구 키 E 확정**: 직전 단계의 B 3단 상태기계를 폐기하고 원래의 자동 가설치로 회귀 — 방 안에서 가구를 들면(구매 직후 포함) 즉시 고스트 표시(손 실물 감춤), E로 설치 확정, 빈손 E로 배치 가구/펫 회수(위치 변경). F 줍기 제외는 유지(향후 앉기 상호작용 몫). CameraRig의 B 양보 가드/실행 순서 300은 용도가 사라져 원복. 트레이 번호 수정 E와는 "빈손 한정 회수"로 충돌 회피.
2. **아기 강아지**: 몸통 축소(0.3 길이)·머리 확대(0.2, 몸 높이보다 큰 비율)·짧은 주둥이/다리·큰 눈·짤막한 꼬리로 재조립. 합산 바운드 (0.49, 0.77, 1.08) — 고양이 (0.38, 0.94, 1.22)보다 조금 작음을 수치 검증.
3. **뚫린 그릇**: 어두운 원판 눈속임 제거 → 바닥판 + 둘레 벽 10세그먼트 링으로 실제 개구부 조립. 사료(Kibble)는 그릇 안 바닥에 놓여 위에서 보인다.
4. **+$ 표시**: MoneyHudUI Delta 오른쪽 정렬 기준을 카드 우단 −14 → −34px로 안쪽 이동.

### 🕒 [2026-08-06 14:15] - E키 가설치·아기 강아지·뚫린 그릇·+$ 위치 구현
- **수정/추가된 파일**:
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — E키, 자동 가설치 회귀, B 상태기계/소비 플래그 제거)
  - [CameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/CameraRig.cs) (수정 — B 양보 가드·실행 순서 원복)
  - [RoomExtraCatalog.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomExtraCatalog.cs) (수정 — 아기 강아지, 링 구조 그릇)
  - [MoneyHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyHudUI.cs) (수정 — Delta x −34)
- **세부 변경점**:
  - 검증: 컴파일 에러 0. 에디터 촬영으로 아기 강아지 비율·그릇 개구부 확인, 강아지<고양이 크기 수치 확인
  - 유의: 에디트 모드 검증 촬영이 남긴 "Destroy may not be called from edit mode" 콘솔 에러 4건은 검증 아티팩트(게임 실행과 무관) — 콘솔 클리어 완료
  - 미검증: E 회수→가설치→설치 실조작감, +$ 위치 육안 — 실플레이 확인 권장

## 📌 신규 단계: 소파/의자 앉기 · 침대 눕기 + 침대 취침(페이드→아침 8시)

**사용자 지시 프롬프트 원문:**
> 소파나 의자, 침대에 눕거나 앉을 수 있게도 해줘.
> 플레이어가 침대에 누우면 페이드아웃 되고, 아침 8시가되면서 페이드인 되게 해줘.

**기술적 해결책 및 ADR 요약:**
1. **Player_Sitting 신규 (런타임 부착)**: 빈손 F로 소파/의자(Furniture_Sofa/Chair) 조준 → 앉기, 침대(Furniture_Bed) → 눕기, 다시 F → 원래 자리로 일어남. RoomDecor.Start가 플레이어에 부착(프리팹 무수정 규약). 실행 순서 −50에서 F를 먼저 소비 표시(ConsumedThisFrame)하고 줍기(Player_ItemPickup)/시공·급식(RoomDecor)/현관(Home_Entrance)이 이를 확인해 이중 동작을 막는다. E 가구 회수는 IsSeated 동안 차단(깔고 앉은 가구 뽑힘 방지).
2. **앉기 자세 (절차적)**: 엉덩이 뼈 높이를 좌면(가구 중심 다운캐스트로 실측)에 맞춰 루트를 내리고, 허벅지 −90°(앞)·정강이 +90°(무릎 굽힘)를 바인드 포즈 기준으로 회전. 정강이는 이동 스크립트가 재계산하지 않으므로 일어날 때 직접 바인드로 복원. 이동/CC는 앉는 동안 비활성.
3. **눕기 자세**: 침대 수평 두 축 중 긴 쪽을 몸 축으로, LookRotation(up, axis)로 얼굴은 천장·몸은 침대 위에 수평. 매트리스 높이는 다운캐스트 실측.
4. **침대 취침 연결**: Home_Entrance.TrySleepFromBed 신설 — CanSleep(마감 후)이면 기존 귀가 취침 시퀀스(셔터 암전 → 정산서 → 아침 8시 페이드인) 그대로 실행. 기상 텔레포트가 회전·CC·이동을 복구하므로 눕기 상태는 해제만 한다. 마감 전엔 토스트와 함께 눕기만 유지.
5. **밤 입장 흐름 변경**: 마감 후 집 입장 시 방에 침대가 있으면 자동 취침 대신 방 방문으로 들여보낸다(침대에 직접 누워야 하루 종료). **침대가 없으면 기존 현관 자동 취침 유지** — 침대 미구매 세이브의 진행 막힘 방지.
6. **자정 쓰러짐 등 외부 루틴 안전장치**: 앉은 중 외부에서 이동이 되살아나면 위치 복원 없이 상태만 정리.

### 🕒 [2026-08-06 14:38] - 앉기/눕기/침대 취침 구현 및 플레이 검증
- **수정/추가된 파일**:
  - [Player_Sitting.cs](file:///C:/mainproject/Assets/Scripts/Player_Sitting.cs) (신규)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — TrySleepFromBed, HasBedInRoom, 밤 입장 분기, F 소비 양보)
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — Player_Sitting 부착, F/E 양보 가드)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — F 소비 양보 1줄)
- **세부 변경점**:
  - 플레이 모드 검증: 의자 SitOn — 착석 실루엣 촬영 확인(1인칭에선 몸이 그림자 전용이라 촬영 시 일시 가시화), 무릎이 몸 앞(z +0.36)으로 나오는 것 좌표 확인. 침대 LieOn — 얼굴 천장(forward 0,1,0)·몸 수평(up 0,0,1)·매트리스 높이 안착 확인. 아침(준비중) TrySleepFromBed=false 게이트 확인. 일어나기 후 이동 복구 확인. 콘솔 에러 0
  - 유의: 앉기/눕기는 빈손 전용. 1인칭에서는 자기 몸이 안 보이므로(그림자 전용 규약) 앉은 모습은 B(3인칭)에서 보인다
  - 미검증: 실키 F 조작감, 밤 침대 취침 전체 시퀀스(마감 도달 필요), 소파 좌면 높이 체감 — 실플레이 확인 권장

### 🕒 [2026-08-06 14:46] - E키 미작동 수정 (씬 직렬화 잔재) · 강아지 눈 순화
- **변경 목적**: "E 눌러서 하는게 안 되어있어" — 가구 회수/설치 E키 미작동, 강아지 눈이 무섭다는 피드백
- **수정/추가된 파일**:
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — RoomDecor `_furnitureKey` B→E 교정 후 저장)
  - [RoomExtraCatalog.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomExtraCatalog.cs) (수정 — 강아지 눈 축소·하향 + 흰 하이라이트 2점)
- **세부 변경점**:
  - **E 미작동 원인**: `_furnitureKey`가 [SerializeField]라, B 기본값으로 처음 컴파일된 도메인 리로드 시점에 로드된 씬 인스턴스에 B가 직렬화됐다. 이후 스크립트 기본값을 E로 바꿔도 직렬화 값이 우선이라 무시됨 — 그동안 B가 카메라 전환과 가구 동작을 겹쳐 수행. 씬 값을 E로 교정하고 저장, 도메인 리로드 후 E 유지 확인
  - **교훈**: 직렬화 필드의 "기본값 변경"은 이미 로드/저장된 씬에는 소급되지 않는다 — 키 변경 시 씬 직렬화 값 점검 필수
  - 강아지 눈: 0.048→0.034 축소, y 0.365→0.35 하향, 간격 축소, 흰 하이라이트 점 추가 — 클로즈업 렌더로 확인. 컴파일·콘솔 에러 0

## 📌 신규 단계: 앉기 QoL(시선/기상 버그/3인칭 눕기) · 펫 밤 취침 · 침대/그릇 색상 옵션

**사용자 지시 프롬프트 원문 (요약):**
> 소파/의자에 앉으면 옆을 못 봐 — 옆 보게 해줘. 침대에 누워 F 눌러도 안 일어나. "포근하다" 팝업 빼고, 누우면 3인칭으로 자신이 보이게. 10시 되면 펫들이 펫 침대에서 자게(1마리 1침대, 없으면 바닥, 눈 감는 표현). 펫 침대/사료 그릇 색을 구매 옆 색 버튼으로 플레이어가 고르게 하자.

**기술적 해결책 및 ADR 요약:**
1. **침대 기상 불가 (원인 규명)**: UI(설정/상점 등)는 닫힐 때 이동 스크립트를 무조건 되살리는데, 눕는 중 그 신호를 받은 자동 해제가 StandUp(false)로 위치·CharacterController를 복구하지 않은 채 상태만 지워 "누운 채 CC 꺼짐" 고아 상태가 됐다. StandUp이 어느 경로든 CC/이동을 반드시 복구하도록 수정하고, 외부 해제 시 제자리(±0.2m)면 원위치 복귀·텔레포트됐으면 정리만 하도록 판별(_seatedPosition 비교). 이동/점프 키로도 일어나는 보험 추가.
2. **앉은 시선**: 앉는 동안 마우스 좌우 입력으로 몸 yaw를 좌석 정면 ±80° 클램프 회전(HandleSeatedLook). 상하는 기존 CameraRig 피치 그대로.
3. **눕기 연출**: "포근하다" 토스트 제거. 눕는 순간 CameraRig 수동 3인칭을 켜 침대에 누운 자신이 보이게 하고(SetManualThirdPerson 공개 API 신설, Player_BodyVisibility가 자동으로 몸 표시), 일어나면 원래 시점으로 복귀.
4. **펫 밤 취침**: 22시(TimeManager.CurrentHour) 이후 펫은 빈 침대(기존 ClaimedBed 점유제 = 1마리 1개)를 찾아 자러 가고, 없으면 그 자리 바닥에서 옆으로 눕는다. 아침(22시 미만)이 되면 기상. 밤잠은 낮잠 타이머를 무시하고 아침까지 유지. 들려 옮겨지면 다시 잘 곳을 찾는다.
5. **눈 감기**: 눈 파트에 이름 규약("Eye"/"EyeShine") 부여, 잘 때 눈 y스케일 0.15배(슬릿)+강아지 반짝임 점 비활성, 깨면 복원 — 낮잠에도 동일 적용.
6. **색상 옵션**: 상점 카드(펫 침대/사료 그릇)에 색 스와치 4종(빨/파/노/초) 버튼 — 선택 시 흰 테두리, 재클릭 시 기본색. 구매 시 RoomDecor.ApplyItemTint가 파트 밝기에 따라 밝은/진한 톤으로 칠하고(Kibble 제외) ItemTint 마커에 기록. 방 세이브(PlacedFurniture.tint, 알파 0=미선택)로 저장/복원 — 구 세이브 호환.

### 🕒 [2026-08-06 15:07] - 앉기 QoL·펫 밤 취침·색상 옵션 구현 및 플레이 검증
- **수정/추가된 파일**:
  - [Player_Sitting.cs](file:///C:/mainproject/Assets/Scripts/Player_Sitting.cs) (수정 — 기상 안정화, 앉은 시선, 3인칭 눕기, 토스트 제거)
  - [CameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/CameraRig.cs) (수정 — SetManualThirdPerson 공개)
  - [Pet.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Pet.cs) (수정 — 밤 취침 FSM, 눈 감기)
  - [RoomExtraCatalog.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomExtraCatalog.cs) (수정 — 눈 파트 이름 규약)
  - [ItemTint.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/ItemTint.cs) (신규 — 색 마커)
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — ApplyItemTint, 세이브 tint 필드)
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정 — 색 스와치 UI, 구매 시 적용)
- **세부 변경점**:
  - 플레이 검증: 강아지 2마리+침대 1개, Phase=Closed·23시 설정 → 한 마리 침대 점유·한 마리 바닥, 둘 다 눈 감김(y 0.005)·옆으로 누움(roll 75°) 확인 → 아침 8시 복귀 시 기상·눈 뜸·자세 복구 확인. ApplyItemTint 파란색 → 전 파트 착색+마커 저장 확인. 컴파일·콘솔 에러 0
  - 유의: 시간 강제 설정 테스트 시 TimeManager 페이즈 전환이 시각을 되돌리는 것 확인 — Phase까지 함께 설정해야 재현됨 (테스트 노하우)
  - 미검증: 상점 스와치 UI 육안/클릭감, 앉은 시선 체감(±80°), 3인칭 눕기 화면 — 실플레이 확인 권장

---

## 📌 21단계: 밤 외출 차단(취침 강제) · 먹튀 테스트값 원복

### 사용자 지시 프롬프트 원문
> 먹튀범 확률 다시 10%로 바꿔줘

> 엉 이제 테스트 끝내게. 그리고 플레이어가 자고 일어나서 밖에 나가면 아침 8시 되게 해주고, 안 자고 나가려고 하면, 밤엔 밖에 나갈 수 없다고 뜨게 해줘. 플레이어가 집에 잇는동안 밖 세계는 시간 안 흐르는거 기억하지?

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (차단 조건 = `CanSleep`, `Phase == Closed`가 아님)**: 밤 외출 차단의 게이트로 "마감 여부"를 쓰면 **소프트락**이 생긴다. 마감(18:00) 후에도 미처리 주문이 남아 있으면 `CanSleep == false`라 잘 수 없는데, `Phase == Closed`로 문까지 잠그면 자지도 나가지도 못한 채 자정 노숙까지 갇힌다. 따라서 게이트를 `CanSleep`(마감 ∧ 잔여 주문 0)으로 잡아, **잘 수 있을 때만** 문을 잠근다. 주문이 남은 마감 시간대는 그대로 통과시켜 나가서 처리하게 둔다.
- **ADR-2 (기존 취침 파이프라인 무변경 — "아침 8시"는 이미 성립)**: `SleepToNextDay()`가 `CurrentHour=08:00`으로 넘기고, `SleepAndSummaryRoutine`이 `_isInRoom`이면 시계를 **멈춘 채** 유지하며, 방문 퇴장(`LeaveRoomRoutine`)에서 `SetClockPaused(false)`로 재개한다. 즉 "자고 일어나 밖에 나가면 08:00"은 기존 구조가 이미 보장하므로 코드 추가 없이 **런타임 검증만** 수행했다. 요구사항을 새 코드로 중복 구현하지 않는다.
- **ADR-3 (안내 = 기존 `ScreenToast` 재사용)**: 확인 팝업(`ShowExitConfirm`)은 Y/N 응답을 받는 모달이라 "불가" 통보에는 과하다. 3초 뒤 자동 소멸하는 공용 토스트를 그대로 호출해 신규 UI 코드 0줄.
- **ADR-4 (매장 동결 추가 안 함)**: 아침 방 체류 중 `SetStoreActorsFrozen`을 걸지 않아도 되는 근거 — `RatSpawner`는 `Phase == Open`에서만 스폰하고, 준비 단계(08:00~10:00)엔 `IsOpenForOrders`가 false라 손님도 없다. 시계까지 멈춰 있어 단계 전이도 없다. 불필요한 변경을 배제했다.

### 🕒 [2026-08-06 16:06] - 21단계 구현 및 검증
- **변경 목적**: 밤에 안 자고 집을 나서는 우회 경로 차단(취침 강제), 먹튀 테스트값 원복
- **수정/추가된 파일**:
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 방문 나가기에 밤 게이트 삽입)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — 테스트값 원복)
- **세부 변경점**:
  - `Update()`의 `_isInRoom` 분기를 조기 반환 구조로 펴고, 문 조준 성공 후 `TimeManager.CanSleep` 판정을 삽입. 참이면 `ScreenToast.Show("밤에는 밖에 나갈 수 없습니다 — 침대에서 자세요")` 후 반환하고, 거짓이면 기존 확인 팝업으로 진행
  - 먹튀 `_dineDashChance` 1f → **0.1f**(10%), `_dineDashMinDay` 1 → **4**(원복). 두 필드 모두 씬·프리팹에 직렬화 오버라이드가 없어 스크립트 기본값이 그대로 적용됨을 grep으로 확인
- **검증** (플레이 모드, Maps): 리플렉션으로 18:00·`Phase=Closed` 강제 → `CanSleep=True` 확인. 플레이어를 방문 앞에 배치해 `IsAimingAtRoomDoor()=True`(중앙 레이가 `Door` 콜라이더 1.33m 히트) 성립 → 차단 분기 진입 조건 전부 충족. 토스트 실제 렌더 **스크린샷 확인**, `_exitConfirmCanvas=null`(확인 팝업 미생성) 확인. `TrySleepFromBed()`로 취침 시퀀스 실행 → `day=2 hour=08:00 phase=Preparation clockPaused=True isInRoom=True canSleep=False` 확인 = 아침엔 게이트가 열리고 시계는 방 퇴장까지 08:00 고정. 컴파일 에러 0
- **부수 확인**: 검증 중 `SleepToNextDay`가 자동 저장을 태웠으나 `SaveManager.CurrentSlot == -1`(빈 슬롯 없음)이라 실제 세이브 파일 미기록 — 사용자 세이브 무오염
- **알려진 트레이드오프**: 마감 후 집에 들어간 뒤에는 그날 밤 재료 신청(`SupplyKiosk`)을 하러 나갈 수 없다. 키오스크 자체에 시간대 제한이 없어 다음날 아침 신청은 가능하므로 진행 불가는 아니지만, 배달이 하루 밀린다 — 마감 후 동선은 "재료 신청 → 귀가" 순서를 지켜야 한다
- **미검증**: 실제 F 키 입력을 통한 육안 확인(Legacy Input은 코드 주입 불가라 조건 성립 + 토스트 렌더로 갈음), 먹튀 10% 확률의 실플레이 체감

---

## 📌 22단계: 미처리 주문 중 집 입장 차단

### 사용자 지시 프롬프트 원문
> 주문이 남아있으면 집에 못 들어가게 하자. 손님이 기다리고 있다고

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (게이트 위치 = 현관 사거리 판정 직후)**: 차단을 `VisitRoomRoutine`/`EnterHomeRoutine` 분기보다 **앞**에 두어, 낮 방문(방 구경)과 취침 귀가 두 경로를 한 지점에서 함께 막는다. 분기 안쪽에 각각 넣으면 조건이 이원화되어 한쪽이 빠질 여지가 생긴다.
- **ADR-2 (영구 차단 아님 — 인내심이 해소 보장)**: `ActiveOrderCount > 0`로 문을 잠가도 갇히지 않는 근거는 주문이 스스로 소멸하기 때문이다. `Customer`의 인내심(기본 120초)이 소진되면 `CurrentOrder.Cancel()`로 주문이 취소되고, 자정에는 `CollapseRoutine`이 잔여 주문을 강제 취소한다. 마감(18:00)~자정 구간이 현실 5분이라 인내심 2분이 그 안에 반드시 만료된다.
- **ADR-3 (21단계 방 퇴장 게이트와의 관계)**: 입장 시점에 주문 0건이 보장되고, 방 안에서는 `SetStoreActorsFrozen`으로 스포너가 꺼져 새 주문이 생기지 않는다. 따라서 "방 안 + 잔여 주문" 상태는 사실상 도달 불가가 되지만, 21단계의 `CanSleep` 기반 퇴장 허용(소프트락 회피)은 방어적으로 유지한다.

### 🕒 [2026-08-06 16:28] - 22단계 구현 및 검증
- **변경 목적**: 손님을 세워둔 채 퇴근하거나 방을 구경하러 들어가는 우회로 차단
- **수정/추가된 파일**: [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
- **세부 변경점**:
  - `Update()`의 현관 사거리 판정 직후에 `OrderManager.Instance.ActiveOrderCount` 검사를 삽입. 1건 이상이면 `ScreenToast.Show($"손님이 기다리고 있어요 — 남은 주문 {waitingOrders}건")` 후 반환 — 낮 방문·취침 두 코루틴 모두 시작되지 않는다
  - 남은 건수를 문구에 노출해 플레이어가 몇 건을 더 처리해야 하는지 즉시 알 수 있게 함
- **검증** (플레이 모드, Maps): `Menu_AllInOneBurger`로 주문 1건 생성 → 플레이어를 현관 앞(거리 1.97 ≤ 사거리 3.5)에 배치 → 게이트 진입 조건 3종(사거리 통과·`IsInRoom=False`·`ActiveOrderCount=1`) 성립 확인. 토스트 실제 렌더 **스크린샷 확인**(우측 상단 주문표 01 대기 동시 표시), `_isTransitioning=False`로 집 입장 연출 미시작 확인. 이어서 주문 취소 → `ActiveOrderCount=0` → 차단 조건 해제(입장 허용) 확인. 컴파일 에러 0, 런타임 에러 0
- **함정 기록 (재발 방지)**: 스크립트 컴파일 요청 직후 곧바로 Play에 진입하면 도메인 리로드와 겹쳐 **싱글턴 Awake가 누락된 깨진 세션**이 만들어진다(`TimeManager.Instance`/`OrderManager.Instance`가 모두 null, 콘솔에 "[Customer] OrderManager가 씬에 없습니다"). 측정 오류로 오해하기 쉬우므로, Play 전에 `EditorApplication.isCompiling == false`를 반드시 확인할 것
- **미검증**: 실제 F 키 입력을 통한 육안 확인(Legacy Input은 코드 주입 불가라 조건 성립 + 토스트 렌더로 갈음)

---

## 📌 23단계: 방 꾸미기 12종 개선 (펫 추가 · 태블릿 보관함 · 커튼 E 규약 · 고스트 튐 수정)

### 사용자 지시 프롬프트 원문
> - 침대에 누웠을 때 3인칭 되는거 위에서 바라보는 식으로 설정.
> - 까만 고양이 추가하기.
> - 웰시 코기 추가하기.
> - 태블릿 피시 안에 있는 플레이어 인벤토리 같은거 추가하기(미리 가구 사두고, 꺼내 쓸 수 있도록)
> - 고양이도 강아지처럼 좀 더 귀엽게 하기.
> - 소파, 의자 앞에 보게하기.
> - 커튼도 E 눌러서 제거할 수 있게 하기.
> - 인벤토리 이름 한국어로 뜨게 하기(모두 다 - 지금 커튼 영어로 되어있음)
> - 책장 책 3줄 다 꽂혀있게 하기.
> - 가구 사면 E와 마우스 휠로 설치하세요! 라는 팝업 뜨게 하기.
> - 집 가장자리에선 마우스로 가구 설치할 때 가구 고스트가 갑자기 옆으로 휙 이동하는 경우가 있음. 왜 그런지 원인 파악하고 수정.ㅋ
> - 커튼을 바닥에 뒀으면 F로 다시 집어야하는 버그가 있음. E가 아니라.
>
> (보관함 방식 확인에 대한 답) 구매 → 보관함, 꺼내야 손에 / 보관함 유지(세이브)

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **ADR-1 (고스트 튐의 진짜 원인 = 판정 함수 오용)**: `IsInsideRoom`은 **저장용** 판정이라 여유를 `RoomHalf + 2m`나 둔다(넓힌 방 가장자리의 가구가 세이브에서 누락되지 않게). 그런데 배치 조준(`TryGetAimedSurface`)과 벽면 투영이 이 함수를 그대로 재사용해, 문틈·창 너머의 **벽 바깥 지점까지 앵커로 통과**시켰다. 이어서 `SnapAgainstWalls`가 그 지점을 방 안으로 끌어당기니, 조준한 곳이 아니라 옆으로 훌쩍 이동한 것처럼 보였다. 배치 전용 엄격 판정 `IsPlaceableSpot`(벽 안쪽 면 ±0.05m)을 분리해 **방 밖 조준은 애초에 고스트가 뜨지 않게** 했다. 저장 경로의 여유 판정은 그대로 둔다 — 두 판정의 목적이 다르다는 것이 핵심.
- **ADR-2 (보관함 = 데이터만 저장, 실물은 꺼낼 때 복제)**: 사 둔 가구를 비활성 GameObject로 들고 있으면 씬이 무거워지고 세이브 대상 판정(`FindObjectsByType<PickupableItem>` + 위치 필터)과도 충돌한다. `StoredItem{prefabName, tint}`만 `RoomSaveData`에 남기고 꺼낼 때 카탈로그 템플릿에서 복제한다. 구버전 세이브는 `storage`가 null이라 null 검사로 넘어간다 — 마이그레이션 불필요.
- **ADR-3 (보관함 소유자 = RoomDecor)**: UI(RoomShopUI)가 아니라 방(RoomDecor)이 재고를 갖는다. 세이브 주체가 RoomDecor이고 `FindPrefab`·`ApplyItemTint`도 이미 거기 있어, 상점은 목록을 그리고 버튼만 위임하면 된다. 그 결과 상점이 더 이상 플레이어의 손을 직접 다루지 않게 되어 `_itemPickup`/`_playerActor` 필드가 불필요해져 제거했다.
- **ADR-4 (커튼 색 역조회로 세이브 포맷 유지)**: 커튼을 걷을 때 같은 색 키트를 돌려주려면 품목 이름이 필요한데, `WindowData`에 필드를 추가하면 저장 포맷이 바뀐다. 대신 이미 저장 중인 `curtainColor`로 팔레트를 역조회하는 `RoomExtraCatalog.FindCurtainTemplateName`을 두어 **포맷 무변경**으로 해결했다.
- **ADR-5 (침대 = 부감 전용 포즈)**: 누우면 플레이어의 정면이 천장을 향하므로 등 뒤를 따라가는 3인칭 앵커로는 시점이 뒤집힌다. `CameraRig.SetOverheadView`를 신설해 몸 위 5m에서 수직으로 내려다보고, 화면 위쪽을 머리 방향(`axis`)에 맞춰 몸이 세로로 서 보이게 했다. 감정표현 관찰 시점과 같은 "전용 포즈" 패턴.
- **ADR-6 (펫 2종 = 템플릿만 추가, 행동 코드 무수정)**: `PetKind`는 이동속도·울음소리·꼬리 흔들기만 가르므로 코기는 `Dog`, 까만 고양이는 `Cat`을 그대로 쓴다. enum을 늘리면 `Pet.cs`의 분기 7곳을 모두 손봐야 하는데 얻는 것이 없다. 고양이 2종은 색만 달라 `BuildCat(name, fur, stripe)`로 파라미터화하고, 구조가 다른 코기는 별도 메서드로 두었다(색 차이는 DRY, 구조 차이는 분리).

### 🕒 [2026-08-06 17:12] - 23단계 구현 및 검증
- **변경 목적**: 방 꾸미기 시스템의 사용성 개선 12종 (신규 콘텐츠 3 · 버그 3 · UX 6)
- **수정/추가된 파일**:
  - [RoomExtraCatalog.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomExtraCatalog.cs) (수정 — 펫 2종·고양이 비율 개선·책장 3줄·커튼 색 역조회)
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — 보관함 데이터·커튼 E 제거/줍기·고스트 판정 분리)
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정 — 보관함 탭·구매→보관·꺼내기)
  - [CameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/CameraRig.cs) (수정 — 부감 시점)
  - [Player_Sitting.cs](file:///C:/mainproject/Assets/Scripts/Player_Sitting.cs) (수정 — 눕기 시 부감 적용)
  - [Inventory_UI.cs](file:///C:/mainproject/Assets/Scripts/UI/Inventory_UI.cs) (수정 — 한글 표시명 11종 보강)
- **세부 변경점**:
  - 고양이: 몸통 0.4→0.3으로 줄이고 머리 0.17→0.22로 키운 아기 비율 + 눈 하이라이트(`EyeShine`) 추가 — 강아지에 이미 적용돼 있던 처리를 이식
  - 웰시코기: 긴 몸통·아주 짧은 다리·크게 곧추선 삼각 귀·흰 가슴/주둥이/발
  - 인벤토리 한글명: 커튼 4색 + 일반 커튼 + 창문·쓰레기통·쪽지·펫 사료·신규 펫 2종. **품종 항목을 기본 항목보다 앞에 배치**(StartsWith라 뒤에 두면 웰시코기가 "강아지"로 표시됨)
  - 커튼: 설치된 커튼 조준 + 빈손 E → 걷어서 같은 색 키트를 손에. 손이 가득 차면 걷지 않고 그대로 둔다(키트 증발 방지). 바닥의 커튼 키트도 E로 집히게 `GetAimedPlaceableItem`에 예외 추가
  - 구매 흐름: 구매 → 보관함 적재("보관함에 담겼습니다"), 보관함 탭에서 [꺼내기] → 손 + "E와 마우스 휠로 설치하세요!" 토스트
- **검증** (플레이 모드, Maps): 카탈로그 17품목 빌드 성공, 신규 펫 2종 템플릿 정상(`웰시코기(Pet_DogCorgi)`/`까만 고양이(Pet_CatBlack)`). 책장 **아랫단 5·중간단 5·윗단 5**(전 3칸 충전) 확인. 까만고양이 `Eye=2 EyeShine=2` 확인. 커튼 색 역조회 정확(파랑→`Furniture_CurtainBlue`). 보관함 **담기 2건 → CaptureStateJson에 포함 → 꺼내기 성공, 잔여 1건** 왕복 확인. 꺼낸 의자가 인벤토리에 **한글 "의자"로 표시**되는 것까지 스크린샷 확인. 펫 4종 나란히 배치 스크린샷으로 실루엣 육안 확인. 컴파일 에러·경고 0, 런타임 에러 0
- **미완료**: "소파·의자 앞에 보게" 1건 — 해석이 갈려 보류(아래 참고)
- **알려진 한계/후속**: 소파·의자 앞 보기는 코드상 이미 앉은 사람이 가구 정면(등받이 반대쪽)을 향한다. 사용자가 말한 것이 ① 배치할 때 가구가 플레이어 쪽을 보게 하는 것인지 ② 앉았을 때 시선 방향인지 확정 후 처리 필요

### 🕒 [2026-08-06 17:34] - 23단계 보완: 상점 카드 썸네일 정면 촬영 (보류분 해소)
- **변경 목적**: 보류했던 "소파·의자 앞에 보게" 항목 — 사용자 확인 결과 **태블릿 상점 카드 썸네일에서 정면이 보이게**라는 뜻이었다
- **수정/추가된 파일**: [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정)
- **원인**: `ItemIconGenerator.GetIcon`의 기본 쿼터뷰가 `(1, 1, -1)` — 촬영 카메라가 피사체의 **-z 쪽**에 선다. 그런데 소파(등받이 z=-0.27)·의자(z=-0.185)·책장(뒤판 z=-0.13)은 앞면이 **+z**라서, 카드에 등받이와 뒤판만 찍히고 있었다
- **세부 변경점**:
  - `GetGeneratedThumbnail`에 앞뒤가 뚜렷한 가구 분기 추가 — 소파·의자·책장은 `(1, 1, 1)` 앞쪽 쿼터뷰로 촬영. 기본 쿼터뷰와 z 부호만 반대라 기존 카드들과 시각 톤(각도감)이 유지된다
  - 대칭 품목(식탁·쓰레기통·창문·커튼)은 앞뒤 구분이 없어 기본 각도 유지 — 불필요한 변경 배제
  - **책장을 함께 포함한 이유**: 같은 결함이며, 뒤판만 보이면 직전에 채워 넣은 책 3줄이 카드에서 아예 안 보인다 (23단계 책장 요청과 직접 연결)
- **검증** (플레이 모드): 세 품목 썸네일을 PNG로 내려받아 육안 확인 — 소파는 방석과 열린 앞면, 의자는 좌판과 등받이 앞쪽, 책장은 3줄 책이 모두 보이는 정면. 컴파일 에러·경고 0

---

## 📌 24단계: 펫 중력 처리 (공중에 뜨는 펫 수정)

### 사용자 지시 프롬프트 원문
> 동물들한테 중력 적용 안됐어? 애들 탑처럼 쌓으니까 공중에서 생기네 (공중에 뜬 펫 스크린샷 첨부)

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **원인**: `Pet`은 Rigidbody 없이 코드로만 위치를 옮기고, 이동 함수 `MoveTowards`가 `delta.y = 0f`로 **수평 성분만** 쓴다. 즉 y는 배치된 순간의 값에서 영영 변하지 않는다. 가구 배치 고스트는 기존 가구/펫의 윗면도 배치면으로 인정하므로(의도된 적재 기능), 펫을 펫 위에 얹으면 그 높이에 고정되고 아래 펫이 걸어가 버리면 공중에 남는다.
- **ADR-1 (Rigidbody 도입 기각)**: 물리 바디를 붙이면 펫의 코드 이동(`transform.position +=`)과 물리 시뮬레이션이 매 프레임 서로를 덮어써 떨림·미끄러짐이 생기고, 손에 들기/내려놓기·침대 취침 자세(75° 회전) 같은 기존 규약도 전부 물리와 충돌한다. 이동 방식은 그대로 두고 **y축만 코드로 낙하**시키는 것이 침습이 가장 적다.
- **ADR-2 (호출 위치 = 외부 이동 감지 "뒤")**: `Pet.Update`는 `(현재 위치 - _expectedPosition)` 차이로 "플레이어가 들고 옮겼다"를 판정해 잠시 얌전 모드로 들어간다. 낙하를 이 판정 앞에 두면 떨어진 거리가 외부 이동으로 오인돼 낙하 내내 얌전 모드에 갇힌다. 감지 직후에 넣어, 이후 모든 조기 반환 경로가 `_expectedPosition`을 갱신하며 자연히 정합이 맞는다.
- **ADR-3 (디딜 것이 없으면 낙하 안 함)**: 발밑 레이가 아무것도 못 맞히면 그대로 둔다 — 방 밖 허공에 놓인 펫이 월드 아래로 무한 낙하하는 것을 막는다. 자기 콜라이더는 `IsChildOf`로 건너뛰고(제 몸을 짚고 서는 것 방지), 발 높이보다 위의 면(머리 위 선반 등)도 디딤 대상에서 제외한다.
- **ADR-4 (적재는 유지)**: 펫 배치를 바닥 전용으로 막지 않았다. 중력이 생긴 이상 "받침이 있으면 그 위, 사라지면 떨어짐"이 물리적으로 자연스럽고, 펫 침대·가구 위에 올려두는 기존 사용법도 그대로 산다.

### 🕒 [2026-08-06 17:58] - 24단계 구현 및 검증
- **변경 목적**: 펫을 쌓아 올리면 공중에 뜬 채로 남는 문제
- **수정/추가된 파일**: [Pet.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Pet.cs) (수정)
- **세부 변경점**:
  - `ApplyGravity()` 신설 — 발밑 0.2m 위에서 아래로 레이를 쏴 가장 높은 디딤면을 찾고, 가속(9.8) 낙하로 그 높이까지 내려온다. 최대 낙하 속도 12, 접지 허용 오차 0.02
  - `Physics.RaycastNonAlloc` + 정적 버퍼(8칸) 사용 — 매 프레임 경로라 배열 할당을 피한다 (팀 규칙 3-1 취지)
  - `Update`의 외부 이동 감지 직후에 호출
- **검증** (플레이 모드, Maps): 코기를 바닥 3m 위에 생성 → **y 3.003 → 0.003**(바닥 정확 안착). 이어서 그 코기 위 2m에 까만 고양이 생성 → **y 0.381에 안착**(코기 등 높이, 적재 정상) → 아래 코기 제거 → **y 0.003으로 낙하**. 즉 신고 시나리오(탑 쌓기 → 아래가 사라지면 공중 잔류)가 해소됨. 컴파일 에러·경고 0, 런타임 에러 0

### 🕒 [2026-08-06 19:05] - 테스트값 재적용 (쥐 10초 간격 · 먹튀 100%)
- **변경 목적**: 쥐/먹튀 동작을 다시 테스트하기 위한 임시 설정
- **수정/추가된 파일**:
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — 코드 기본값)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — RatSpawner 직렬화 값 5줄)
- **중요 — 값이 사는 위치가 둘로 갈린다**:
  - `Customer`는 스포너가 **런타임 AddComponent**로 붙이므로 씬 오버라이드가 없다 → **코드 기본값 수정으로 충분**
  - `RatSpawner`는 씬에 **직렬화되어 있어 코드 기본값을 덮어쓴다** → `RatSpawner.cs`를 고쳐도 무효. Maps.unity의 값을 고쳐야 한다. (에디터 저장은 전체 재직렬화로 diff가 폭증하므로 YAML 5줄만 직접 편집 후 `OpenScene`으로 리로드 — 팀 규칙 6-5)
- **적용값 (⚠ 전부 테스트값, 괄호가 원복 값)**:
  - 먹튀 확률 `_dineDashChance` = **1.0** (0.1)
  - 먹튀 시작 일차 `_dineDashMinDay` = **1** (4) — 4일차 게이트를 두면 1~3일차에 확률 100%가 무의미해 함께 내림
  - 쥐 간격 `_minIntervalSeconds`/`_maxIntervalSeconds` = **10/10** (35/60)
  - 쥐 시작 일차 `_minDay` = **1** (2)
  - 쥐 동시 최대 `_maxConcurrent` = **10** (2)
  - 쥐 일일 상한 `_maxPerDay` = **99** (5)
  - 간격만 10초로 줄이면 상한 5마리에서 멈추고 2일차 전에는 아예 안 나오므로, "10초마다"가 성립하도록 게이트 3개를 함께 풀었다
- **건드리지 않은 조건**: 쥐는 `Phase == DayPhase.Open`(10~18시)에만 스폰된다 — 코드 조건이라 유지. 준비 단계에서는 F8로 10:00 점프 후 테스트
- **검증**: 리플렉션으로 실제 적용값 확인 — `먹튀 확률=1 시작일차=1 | 쥐 간격=10~10s 시작일차=1 동시=10 일일상한=99`. 컴파일 에러 0. 검증용 프로브 오브젝트로 씬이 dirty해져 **저장 없이 씬 리로드로 원복**(잔재 0, RatSpawner 편집분은 디스크에 있어 유지됨)
- **발견 (미조치)**: 작업본 Maps.unity에 런타임 산물 `ItemIconCamera`가 **7개** 들어가 있다(HEAD에는 0개, 총 줄수 100,899 → 119,601). `ItemIconGenerator`는 카메라를 `Object.Destroy`(지연 파괴)로 치우는데 에디트 모드에서는 즉시 파괴되지 않아 남을 수 있다. 커밋 전 정리 권장 — 씬 병합 규칙(6-5)에 직접 걸리는 크기

### 🕒 [2026-08-06 19:14] - 쥐 스포너 끄기
- **변경 목적**: 테스트 중 쥐 스폰 중단 요청
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — RatSpawner MonoBehaviour `m_Enabled: 1 → 0`, 앵커 &2098405374)
- **세부 변경점**:
  - 스포너 컴포넌트만 비활성화하고 `_minIntervalSeconds`(10) 등 테스트 수치는 **그대로 뒀다** — 다시 켜면 10초 간격 테스트가 바로 재개된다
  - 요청 시점에 사용자가 **플레이 모드 중**이어서, 디스크 수정과 별개로 실행 중인 세션에서도 `spawner.enabled = false` 적용 + 살아 있던 쥐 1마리 제거
- **⚠ 미완 단계 (플레이 종료 후 필요)**: 에디터의 에디트 모드 씬은 내 YAML 편집 **이전** 상태(= `m_Enabled: 1`)를 메모리에 들고 있다. 플레이를 멈추면 그 상태로 돌아오므로 **씬 리로드가 필요**하다. 이 시점에 씬을 저장(Ctrl+S)하면 디스크의 편집분이 덮어써진다. (플레이 중에는 `EditorSceneManager.OpenScene`이 InvalidOperationException으로 막힌다)

---

## 📌 25단계: 방 꾸미기 종합 개선 (펫 수면·침대·가구 배치·벽 조명·창밖 배경)

**사용자 지시 프롬프트 원문**:
> 펫들이 침대 위가 아니라 겹쳐서 자... 그리고 집 가장자리에선 고스트가 한쪽으로 확 쏠린다고 한 게 이거야. 이거 좀 수정해줘. 침대도 더 키워야할듯? 글고 베개를 배는게 아니라 반대로 누워있고, 플레이어에 비해 침대가 너무 작아. 가구끼리 배치할때 겹치지 않게 막아줘. 펫들이 가구 뚫고 다니는것도 막아주고. 벽 반대편 하얗게 보이는거 제발 수정좀해줘. 뭔가 재질 문제일것 같기도하고. 그리고 창문 밖을 보면 실제 집 주변과 주변이 달라. 너가 집 들어가는 위치 근처의 건물들을 보고 똑같이 배치해줘.

**기술적 해결책 및 ADR 요약**:
- **ADR-1 (펫 침대 크기)**: 코기 몸 전장(월드 ~1.17m)이 기존 침대 지름(~1.12m)보다 커서 몸이 침대 밖으로 삐져나왔다. 침대 실린더를 0.62→0.85(테두리)/0.5→0.72(쿠션)로 확대해 몸이 쿠션 안에 들어오게 했다. 세이브는 이름만 저장하므로 기존 세이브도 새 크기로 복원된다.
- **ADR-2 (펫 가구 관통)**: `Pet.MoveTowards`는 수평 직선 조향뿐이라 콜라이더를 무시했다. 몸통 높이 SphereCast(반경 0.18, 전방 step+0.25m)로 막힘을 감지하고, 목적지(침대/그릇) 자체에 막히면 도착 처리, 다른 장애물이면 좌/우 50° 우회, 둘 다 막히면 이동 포기(밤잠 이동 중이면 그 자리 바닥 취침 폴백). Rigidbody 도입은 기존 코드 이동·75° 롤 수면 자세와 충돌해 기각(24단계 ADR-1과 동일 논거).
- **ADR-3 (고스트 가장자리 쏠림)**: `ResolveAxis`가 벽과 1m 미만 틈이면 무조건 벽에 흡착해 최대 1m 점프가 보였다. "가까운 경계 선택"(틈<0.5m→벽 밀착, ≥0.5m→1m 지점 유지)으로 바꿔 이동 상한을 절반으로 줄였다. 끼임 방지(1m 미만 틈 금지) 불변식은 유지된다.
- **ADR-4 (가구 겹침 방지)**: 고스트 확정 전 렌더러 합산 바운드(5cm 축소)로 `Physics.OverlapBoxNonAlloc` 검사, `PickupableItem`이며 `Furniture_`/`Pet_` 접두사인 콜라이더와 겹치면 고스트를 빨간색으로 바꾸고 E 확정을 차단(토스트 안내). 벽/바닥은 겹침 대상이 아니라 벽 밀착 배치는 그대로 허용.
- **ADR-5 (플레이어 침대)**: `Furniture_Bed.prefab` 루트 스케일 1.35→1.9 (매트리스 ~2.6m→3.6m, 플레이어 모델 3.38m 수용). `Player_Sitting.LieOn`은 긴 축의 부호가 임의라 항상 베개 반대로 누웠다 — `Pillow` 자식 위치로 축 부호를 정하고, 몸 길이도 컨트롤러 높이(1.9m) 대신 렌더러 실측(3.38m)으로 재서 머리가 베개 위에 오게 했다.
- **ADR-6 (벽 하얗게 날아감)**: 재질이 아니라 **주변광**이 원인. 방은 밀폐 실내인데 씬 전역 앰비언트가 스카이박스(밝은 하늘색)라 흰 벽이 하늘빛을 그대로 받아 클리핑됐다(에디터 태양 on/off 렌더 비교로 직사광 무관 확인, 차폐 레이캐스트로 그림자 정상 확인). `RoomDecor`가 `Home_Entrance.IsInRoom` 전환을 감지해 방 안에서는 `AmbientMode.Flat`(무채색 0.42)로 바꾸고 나가면 원복. `DayNightVisuals`는 ambientIntensity만 만져 Flat 모드와 무충돌.
- **ADR-7 (창밖 배경)**: 우리 집은 `Building_T_prefab`(중심 24.4, -22.8)로 판별. 방 문(남쪽)=집 현관(북향) 대응이므로 주변 건물 12동을 180° 회전 매핑(오프셋 부호 반전 + rotY+180)으로 `RoomSurroundings`에 씬 오브젝트 복제 배치. 방(확장 시 반폭 9m)이 실제 집보다 커서 오프셋을 1.6배 확대해 겹침 방지. 기존 임의 건물 7동과 Missing Prefab(y_board) 제거, 잔디 바닥 56→130으로 확장.

### 🕒 [2026-08-07 10:40] - 방 꾸미기 종합 개선 구현 및 인게임 검증
- **변경 목적**: 위 25단계 사용자 요구 7건 일괄 수정
- **수정/추가된 파일**:
  - [Pet.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Pet.cs) (수정 — 이동 장애물 감지/우회, 이동 포기 시 바닥 취침 폴백)
  - [RoomExtraCatalog.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomExtraCatalog.cs) (수정 — 펫 침대 확대)
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정 — ResolveAxis 쏠림 완화, 고스트 겹침 검사+빨간 표시+설치 차단, 실내 앰비언트 전환)
  - [Player_Sitting.cs](file:///C:/mainproject/Assets/Scripts/Player_Sitting.cs) (수정 — 베개 방향 눕기, 몸 길이 실측)
  - [Furniture_Bed.prefab](file:///C:/mainproject/Assets/Assets_Used/Furniture_Bed.prefab) (수정 — 스케일 1.35→1.9)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — RoomSurroundings 재구성: 실제 이웃 건물 12동 복제, 잔디 확장)
- **세부 변경점**:
  - Pet: `IsPathBlocked`(SphereCastNonAlloc 정적 버퍼 8칸, 팀 규칙 3-1 준수), `AbandonMove` 신설, `MoveTowards`에 우회 로직 통합
  - RoomDecor: `GHOST_BLOCKED_COLOR`/`_ghostBlocked`/`GhostOverlapsPlacedItems`/`ApplyGhostTint`/`GetGhostBlockedMaterial` 신설, `UpdateInteriorAmbient`+`OnDisable` 원복 가드
  - 플레이 모드 검증 완료: ① 펫 2마리가 밤 22시에 각자 침대에 올라가 취침(1침대 1마리, 몸이 쿠션 안) ② 플레이어 눕기 — 머리가 베개 위, 몸이 매트리스 안 ③ 방 벽 균일한 무채색(흰 클리핑 소멸) ④ 창밖 3방향(N/E/W) 실제 이웃 건물 렌더 확인 ⑤ 마감 후 침대 눕기 → 취침 시퀀스 정상 발동 ⑥ 컴파일 에러·런타임 에러 0
  - 검증 부산물 정리: 테스트 취침이 만든 세이브 슬롯 1 삭제(빈 슬롯에 저장된 것 확인 후, 사용자 슬롯 0/2/3 무손상), Assets/Screenshots 테스트 캡처 삭제, 플레이 모드가 더럽힌 SBAggroBSDF.asset 원복
  - 미검증(수동 QA 권장): 고스트 가장자리 쏠림 체감, 겹침 시 빨간 고스트 표시 — 실제 마우스 조준 입력이 필요해 자동 검증 불가

### 🕒 [2026-08-07 10:55] - 벽 흡착 완전 제거 (사용자 후속 지시)
- **변경 목적**: "그냥 벽에 흡착시키는걸 없애면 안돼?" — 고스트 위치 보정(흡착) 자체를 제거
- **수정/추가된 파일**: [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정)
- **세부 변경점**:
  - `SnapAgainstWalls`/`ResolveAxis`(흡착+클램프) → `KeepGhostInsideRoom`/`ClampAxis`(벽 넘어감 클램프만) + `HasSqueezeGap`(끼임 틈 판정)으로 교체 — 고스트는 이제 조준 지점에서 절대 움직이지 않는다
  - 흡착이 막던 원래 버그(가구-벽 사이 좁은 틈에 플레이어가 끼면 벽 관통 이탈)는 위치 보정 대신 **설치 차단**으로 방어: 틈이 0.05m(밀착 허용)~0.7m(플레이어 지름+여유) 구간이면 빨간 고스트 + E 차단 + 안내 토스트("벽에 붙이거나 더 띄워주세요")
  - `WALL_SNAP_GAP(1.0)` → `WALL_SQUEEZE_GAP(0.7)`/`WALL_FLUSH_EPSILON(0.05)`로 상수 재정의, 설치 불가 사유 구분 필드 `_ghostWallSqueeze` 추가 (겹침/끼임 토스트 문구 분리)
  - 컴파일 에러·경고 0 확인. 벽 조준 시 바닥 재투영 경로(anchor가 벽면에 딱 붙음)는 밀착(≤0.05m) 판정이라 기존처럼 벽에 붙여 놓기 가능

### 🕒 [2026-08-07 11:20] - 배치 제한 철회 + 플레이어 방 이탈 클램프 + 방 끝 벽 밝음 진짜 원인 수정
- **변경 목적**: "그냥 강제로 옮길 수 있게 해줘 / 방 끝 벽이 밝아 보이는 거 안 고쳐졌어 / 콜라이더를 세게 해서 막아줘" (사용자 영상 확인)
- **수정/추가된 파일**: [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정)
- **세부 변경점**:
  - **벽 끼임 설치 차단 철회**: `WALL_SQUEEZE_GAP`/`HasSqueezeGap`/`_ghostWallSqueeze` 제거 — 가구는 벽 관통 클램프 외에는 어디든 자유 배치. 가구 겹침 차단(빨간 고스트)만 유지
  - **플레이어 방 이탈 클램프 신설**(`ClampPlayerInsideRoom`): 방에 있는 동안 매 프레임 플레이어 좌표를 방 내부(RoomHalf - 0.35)로 강제. 가구-벽 틈에 끼어 CharacterController가 벽 밖으로 밀려나도 다음 프레임에 되민다. 방문은 조준+F 텔레포트라 걷어서 나가는 경로가 없어 상시 클램프해도 정상 흐름 무영향. "콜라이더 강화"보다 확실한 방어(물리 밀어내기는 프레임 순서에 따라 뚫릴 수 있음)
  - **방 끝 벽 밝음의 진짜 원인 수정**: 영상 재현 결과 그래픽 품질 프리셋(레벨 2)의 **그림자 거리 20m**가 원인 — 확장 방(대각선 ~26m)의 먼 벽이 그림자 범위 밖으로 나가면 차폐가 걷혀 태양 직사광을 그대로 받아 하얗게 탔다(1차 수정한 앰비언트와 별개 요인). 실내 모드에서 `QualitySettings.shadowDistance`를 최소 45m로 올리고 나갈 때 원복
  - 검증: 품질 레벨 2 + 방 확장 5 + 창문 상태에서 18m 밖 벽이 균일한 회색으로 렌더됨(직사광 소멸, 창문 햇살 줄무늬는 정상 유지). 컴파일 에러 0

## 📌 26단계: 레시피북 버거/사이드 책갈피 탭

**사용자 지시 프롬프트 원문**:
> 아 아니야 치킨, 쿠키, 브라우니도 넣어줘. 오른쪽에 책갈피처럼해서 버거 따로 사이드 따로 해도 좋을듯 책갈피 누르면 사이드 메뉴 장이 펴지게

**기술적 해결책 및 ADR 요약**:
- **ADR-1 (섹션 데이터)**: 레시피북 메뉴 소스를 섹션별 배열 2개(`_burgerMenus`/`_sideMenus`)로 나누고, 해금/잠김 분류·정렬·장수 계산을 `RebuildMenuLists()`로 추출해 탭 전환 시 재사용. 사이드 = 감자튀김·콜라(상시)/치킨(5일)/쿠키(7일)/브라우니(8일).
- **ADR-2 (쿠키/브라우니 데이터 신설)**: 창고 재료로만 존재하던 쿠키·브라우니에 `MenuItemData` 에셋을 생성(menuId cookie/brownie, 조리시간 0 = 완제품)하고 `MenuUnlocks.UNLOCK_DAYS`에 7/8일차 등록. 다른 시스템(주문/서빙)에는 배선하지 않아 부작용 없음 — 손님 주문 연동은 별도 작업.
- **ADR-3 (책갈피 탭 UI)**: 책 오른쪽 끝에 인덱스 책갈피 2개를 코드 조립(프로젝트 UI 규약). 책(1800px)이 기준 해상도(1920px)를 거의 다 써서 돌출 폭 44px + 책 위 겹침 48px로 라벨 공간 확보. RectMask2D 클리핑 마스크를 돌출 폭만큼 넓히고 책 몸통을 되밀어 중앙 유지(펼침 연출 마스크 폭 계산에도 동일 보정).
- **ADR-4 (클릭 입력)**: 책이 커서를 잠근 채 열려 탭 클릭이 불가능했으므로, 펼친 동안 커서를 해제(닫으면 재잠금). 좌클릭/F 오동작은 기존 `IsBookOpen` 가드(17곳)와 걸레질의 lockState 이중 가드가 이미 막고 있어 안전함을 확인하고 변경.
- **ADR-5 (사이드 조리 문구)**: 조립 재료가 없는 메뉴는 `BuildIngredientLine`이 "-"만 돌려주므로, menuId별 준비 방법 문구(`BuildRecipeLine`)로 대체 — 실제 상호작용 흐름(InteractionSystem: 감자 썰기→튀김기, 빈 컵→디스펜서, 생닭→튀김기)과 일치시킴.

### 🕒 [2026-08-07 12:05] - 레시피북 사이드 섹션 + 책갈피 탭 구현 및 검증
- **변경 목적**: 위 26단계 — 치킨/쿠키/브라우니를 레시피북에 추가, 책갈피 탭으로 버거/사이드 전환
- **수정/추가된 파일**:
  - [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정 — 사이드 배열, 책갈피 탭, 섹션 전환, 커서 해제, 조리 문구)
  - [MenuUnlocks.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MenuUnlocks.cs) (수정 — cookie 7일/brownie 8일 해금 등록)
  - [Menu_Cookie.asset](file:///C:/mainproject/Assets/_Project/ScriptableObjects/Menu/Menu_Cookie.asset) (신규), [Menu_Brownie.asset](file:///C:/mainproject/Assets/_Project/ScriptableObjects/Menu/Menu_Brownie.asset) (신규)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — RecipeBookUI._sideMenus 5종 배선)
- **세부 변경점**:
  - `RebuildMenuLists`/`SetSection`/`CreateSectionTab`/`UpdateSectionTabs`/`BuildRecipeLine` 신설, `CreateText`가 Text를 반환하도록 변경(부제·탭 라벨 갱신용), 잠금 표기 섹션별 분리("??? 버거"/"??? 사이드"), 하단 안내문에 책갈피 조작 추가
  - 플레이 검증: 4일차(사이드: 감자튀김·콜라 해금, 5/7/8일차 잠금), 5일차(치킨 해금), 8일차(사이드 5종 전부 해금 + 조리 문구) 캡처 확인. 탭 활성/비활성 색 구분, 화면 클리핑 없음, 컴파일·런타임 에러 0
  - 1차 시안(돌출 84px)이 화면 오른쪽에서 잘리는 문제를 스크린샷 검증에서 발견 → 돌출 44px/겹침 48px로 조정해 해결

### 🕒 [2026-08-07 12:15] - 사이드 탭 라벨 해금 전 "???" 가림
- **변경 목적**: "사이드는 사이드 해금 되기 전까진 ???으로 바꿔줘" — 신규 사이드가 풀리기 전에는 탭 이름을 가려 궁금증 유발
- **수정/추가된 파일**: [RecipeBookUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RecipeBookUI.cs) (수정)
- **세부 변경점**:
  - `AnyGatedSideUnlocked()` 신설 — 일차 해금형 사이드(UNLOCK_DAYS 등록, 즉 치킨 5일/쿠키 7일/브라우니 8일) 중 하나라도 해금됐는지 판정. 상시 판매(감자튀김·콜라, 해금표 미등록=1일차 취급)는 제외
  - `UpdateSectionTabs()`에서 사이드 탭 라벨을 해금 전 "???" / 해금 후(5일차부터) "사이드"로 전환. 책이 열릴 때마다 재조립되므로 일차 경과 시 자동 갱신

## 📌 27단계: 설정창 입력 차단·전 탭 적용 버튼 + 먹튀 원복 + 대걸레 3인칭 + 정산음 고정 + 재료보관함 11칸
**사용자 지시 프롬프트 원문**:
> 수정사항 있어.
> * esc 눌러서 설정창 키면 외부에서 키입력 안되게(esc에서 키 입력 바꾸려고 F 눌럿는데 상호작용이 됨.)
> * 설정 바꾸고 적용 안눌러도 적용이 혼자 됨.
> * 먹튀범 확률 10퍼로 수정
> * 대걸레 3인칭일때 허공에 있는데 플레이어가 손에 들고 있게 보이도록 수정.
> * 걍 당일 번 돈이 적든, 말든 돈 올라가는 사운드는 2.5초로 고정.
> * 재료보관함 에셋 x값 늘려서 11칸으로 되게 수정. (구운 새우, 튀긴 치킨 넣을 수 있도록) - 아직 해금 안 됐을때는 재료보관함에 구운 새우 이렇게 써있는게 아니라 ??? 으로 뜨게. - 새로생긴 재료보관함도 기존 재료보관함처럼 쌓이고 밀리는거 똑같이 적용하기.

**기술적 해결책 및 ADR 요약**:
- **ADR-1 (전역 입력 잠금 단일 지점)**: 상호작용 입력 12곳이 전부 `KeyBindings.ResolveInteract/ResolveDrop`를 거치는 점을 이용, `KeyBindings.GameplayInputLocked` 정적 플래그를 신설하고 잠금 중 `KeyCode.None`을 반환해 한 지점에서 일괄 차단. `InGameSettingsController`가 설정창 열림/닫힘·파괴(OnDestroy) 시 플래그를 관리. KeyBindings를 안 거치는 슬롯(1~5)·휠 전환은 `Player_ItemPickup.Update` 초입에서 별도 차단(레시피북 Tab은 기존 가드 존재).
- **ADR-2 (전 탭 pending 통일)**: 그래픽 탭에만 있던 pending 모델을 오디오(볼륨 4종/음소거)·밝기·조작(감도/반전/키 리바인딩/기본값 복원)까지 확장. 모든 조작은 pending 필드·`_pendingKeys` 딕셔너리에만 보관하고 `ApplyAllSettings()`(기존 [적용] 버튼, 프리팹상 이미 탭 밖 공용 위치)에서 일괄 저장+반영. 리바인딩 중복 검사는 pending 우선의 `GetEffectiveKeyName()` 기준. 적용 없이 닫으면 `RefreshFromSaved()`가 pending 폐기.
- **ADR-3 (먹튀 테스트값 원복)**: `Customer`는 스포너가 런타임 `AddComponent`로 붙여 씬/프리팹 직렬화 오버라이드가 없음을 확인 → 코드 기본값만 `_dineDashChance 1f→0.1f`, `_dineDashMinDay 1→4`(사용자 컨펌)로 원복.
- **ADR-4 (대걸레 3인칭 파지)**: 몸 기준 고정 오프셋 파지는 1인칭 화면 연출용이라 3인칭에서 허공에 뜸 → `CameraRig.IsFirstPersonActive`가 false이고 손 뼈대가 있으면 파지 기준점을 오른손 뼈대(`Player_ItemPickup.HandBone` 신설)로 전환, 그립 지점(로컬 +Y 0.9)이 손에 오도록 역산 배치. 스윙 모션도 동일 앵커 사용, 1인칭은 기존 그대로.
- **ADR-5 (정산 카운트업 2.5초 고정)**: 금액 비례식 `Clamp(0.4+매출×0.026, 0.5, 3)`을 제거하고 `REVENUE_COUNT_SECONDS`(=COUNTUP_SFX_END−START) 고정 사용, 효과음 구간을 10~12.5초로 조정해 "숫자 끝 = 소리 끝" 규약 유지.
- **ADR-6 (재료보관함 11칸 확장)**: 부모 `SI_Prop_ButcherCounter_02`의 x스케일을 11/9배(1.39→1.699)로 키우고, 자식 통/칸막이의 로컬 x좌표·콜라이더 폭·칸막이 두께를 9/11로 압축해 월드 칸 폭을 유지한 채 양 끝에 2칸 확보. 새 통은 기존 통 복제라 쌓기/앞줄 당김(CompactRows) 동작 자동 동일. `Bin_FriedChicken`(Fried_Chicken, bin_chicken_fried, 5일차)·`Bin_CookedShrimp`(Cooked_Shrimp, bin_shrimp_cooked, 6일차) 신설. `IngredientBin`에 `_unlockDay` 필드를 추가해 해금 전 라벨을 "???"로 표시하고 `TimeManager.DayStarted` 이벤트로 갱신(레시피북 ??? 연출과 동일 규약).

### 🕒 [2026-08-07 14:10] - 설정창 입력 차단·전 탭 적용, 먹튀 10%/4일차, 대걸레 3인칭, 정산음 2.5초, 재료보관함 11칸
- **변경 목적**: 27단계 수정사항 6건 일괄 반영 (버그 수정 + 밸런스 원복 + 보관함 확장)
- **수정/추가된 파일**:
  - [KeyBindings.cs](file:///C:/mainproject/Assets/Scripts/KeyBindings.cs) (수정 — GameplayInputLocked 플래그, Resolve* 차단)
  - [InGameSettingsController.cs](file:///C:/mainproject/Assets/Scripts/UI/InGameSettingsController.cs) (수정 — 열림/닫힘·OnDestroy 시 잠금 관리)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — 잠금 중 슬롯/휠 차단, HandBone 공개)
  - [SettingsManager.cs](file:///C:/mainproject/Assets/Scripts/UI/SettingsManager.cs) (수정 — 전 탭 pending + ApplyAllSettings 일괄 적용)
  - [Customer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/Customer.cs) (수정 — 먹튀 확률 0.1/시작 4일차 원복)
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정 — 3인칭 손 뼈대 앵커 파지)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 카운트업 2.5초 고정)
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — _unlockDay·??? 라벨·DayStarted 갱신)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 보관함 x스케일 확장, 통 2개·칸막이 2개 추가)
- **세부 변경점**:
  - 설정창 열림 중 F/Q(전 상호작용 스크립트)·슬롯·휠 입력 전역 차단, 닫으면 해제 (플레이 모드 검증: ResolveInteract(F)=None → 닫힘 후 F 복원)
  - 오디오/조작/밝기 설정도 [적용] 눌러야 저장·반영, 미적용 시 창 재오픈에서 저장값 복원 (플레이 모드 검증: 슬라이더 조작 후 AudioListener 불변 → 적용 후 반영)
  - 먹튀: 4일차부터 10% 확률 (런타임 AddComponent 확인 — 코드 기본값이 실제 값)
  - 대걸레: 3인칭에서 오른손에 쥔 모습 확인(스크린샷 검증), 1인칭·스윙 규약 유지
  - 정산서 매출 카운트업·상승음 2.5초 고정 (COUNTUP_SFX_END 13→12.5)
  - 보관함 11칸: 양 끝 ??? 라벨(1일차 기준) 확인, 새우 12개 적재·4개 차감 시 쌓기/앞줄 당김 정상, 주변 가구 간섭 없음(±1.3m 렌더러 스캔), 콘솔 에러 0

### 🕒 [2026-08-07 14:25] - 리바인딩 중복 키 "빼앗기" 방식으로 변경
- **변경 목적**: 중복 키를 거부하는 대신, 새 액션에 즉시 배정하고 원래 그 키를 쓰던 액션은 키를 빼앗겨 곧바로 "Press Key..." 대기 상태로 전환 (예: W에 A 입력 → W=A, 왼쪽 이동은 새 키 입력 대기)
- **수정/추가된 파일**: [SettingsManager.cs](file:///C:/mainproject/Assets/Scripts/UI/SettingsManager.cs) (수정)
- **세부 변경점**:
  - `ApplyRebind`: 중복 거부 분기를 제거하고, 충돌 액션을 찾으면 그 액션의 pending 키를 None으로 비운 뒤 `currentRebindAction`을 그 액션으로 넘겨 리바인딩 체인을 잇는다
  - `KeyNameToDisplay` 신설: 빈 키(None)는 버튼에 "-"로 표시 (ESC 취소·저장값 표시 경로 공통 적용)
  - 빼앗긴 액션의 대기 중 ESC 취소 시 빈 키("-")로 남으며, [적용] 전이면 창을 닫았다 열면 저장값으로 복원
  - 플레이 모드 검증: 배정→빼앗김→체인→취소 "-" 표시→미적용 재오픈 시 W/A/S 원복까지 5개 시나리오 통과, 콘솔 에러 0

### 🕒 [2026-08-07 14:45] - 재료보관함 신규 2칸 배치 변경 + 칸 내용물 스케일 왜곡 제거
- **변경 목적**: 신규 ??? 칸이 양 끝에 하나씩 나뉘어 배치된 문제(→ 치즈 오른쪽에 2칸 연속으로), 칸 확장 과정에서 라벨 글씨와 재고 모형이 좌우로 늘어난 문제 해결
- **수정/추가된 파일**: [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
- **세부 변경점**:
  - **확장 방향 변경(양쪽 → 오른쪽 전용)**: 카운터를 중심 기준으로 확대하면 좌우로 균등하게 늘어나 기존 9칸이 밀리므로, x스케일(1.6906)과 함께 중심을 오른쪽으로 이동(12.5 → 13.5425)해 왼쪽 끝(월드 x 7.68)을 고정하고 오른쪽으로만 2칸(2.085m) 증설. 기존 9칸의 월드 좌표는 8.33~16.67로 확장 전과 완전히 동일하게 유지
  - **칸 순서**: … 썰린 토마토 → 썰린 치즈 → 튀긴 치킨(???) → 구운 새우(???). 해금이 빠른 치킨(5일차)을 치즈 옆에, 새우(6일차)를 끝에 배치
  - **스케일 왜곡 제거(근본 원인)**: 칸(Bin_*)이 카운터의 x스케일을 그대로 물려받아 자식인 TextMesh 라벨과 재고 모형까지 가로로 늘어나던 문제 → 각 칸의 localScale.x를 1/부모스케일로 상쇄해 월드 스케일을 (1,1,1)로 정규화. BoxCollider size.x는 0.9035로 재설정해 에임 판정 폭은 확장 전과 동일하게 보존
  - **칸 규격 불변 검증**: 칸 간격 1.0425m, 콜라이더 월드 폭 0.9035m, 칸막이 월드 두께 0.0278m — 세 값 모두 확장 전과 일치. 칸막이는 10개(칸 경계 수)로 정리하고 기존 8개의 월드 위치 유지
  - **플레이 검증**: 신규 2칸 14개 적재 → 5개 차감 시 쌓기/앞줄 당김 정상, 기존 칸(양상추·썰린 치즈) 30개 적재 후에도 재고 중심이 칸 중심과 일치, 재고 모형 lossyScale (1,1,1)로 왜곡 없음, 확장된 카운터와 겹치는 오브젝트 없음(바닥 제외), 콘솔 에러 0

## 📌 28단계: 신규 재료(새우·치킨·쿠키·브라우니) 해금 연동 — 신청 목록·창고 선반·재고
**사용자 지시 프롬프트 원문**:
> 그리고 재료 주문할때 새우, 쿠키, 브라우니, 치킨도 시킬 수 있게 했지? 해금 된 후에만 떠야하고, 창고도 애들 해금 되는 날에 생기게 하자. 재료도.

**기술적 해결책 및 ADR 요약**:
- **사전 진단**: 신청 UI(SupplyKiosk)는 창고 선반 칸(ShelfSlot)을 재료명으로 자동 집계하는 구조라 새우·치킨은 이미 신청 가능했으나, 쿠키·브라우니는 `ShelfLabel_2_디저트` 한 칸에 섞여 "디저트" 단일 항목으로만 노출. 게다가 `ShelfSlot._template`이 그 층 최하단 아이템 1종만 잡으므로 **디저트 입고 시 한 종류만 복제되는 잠재 버그**가 있었다. 넷 다 1일차부터 노출.
- **ADR-1 (한 층 좌우 분할)**: 디저트 층의 쿠키(로컬 x 0.14~0.87)와 브라우니(x -0.87~-0.22)가 이미 좌우로 분리 배치된 점을 이용, 라벨 1개를 2개로 나눠 각 반쪽 중앙(x +0.505 / -0.545)에 배치. `IsInZone`의 층 판정이 y 거리만 보던 것을 확장해 **"y 거리가 같은 층(오차 0.05)이면 가로(x) 거리로 가른다"** 규칙 추가. 기존 선반들은 층 간격 0.78로 이 분기에 걸리지 않아 회귀 없음(전 칸 재고/종류 동일 검증). 칸이 분리되면서 입고 복제 버그도 함께 해소.
- **ADR-2 (칸 단위 해금 게이트)**: `ShelfSlot._unlockDay` 신설. 재고 실물 SetActive, 라벨 Renderer, 신청 집계 목록(`_allSlots`) 등록 — 세 가지 노출을 한 메서드(`ApplyUnlockState`)에서 일괄 처리. 자리표(앵커)는 Start에서 먼저 기억한 뒤 감추므로 해금 순간 원래 배치 그대로 복원된다. 잠금 중에는 재스캔을 건너뛰어 "숨긴 재고 = 들려나간 재고"로 오인돼 자리가 지워지는 것을 막는다.
- **ADR-3 (세이브 복원 순서 방어)**: 이어하기 시 TimeManager의 일차 복원이 ShelfSlot.Start보다 늦을 수 있어, 해금 판정을 1회성이 아니라 기존 0.5초 재스캔 주기에 얹어 매번 재평가한다(이벤트 구독 대신 폴링 — 실행 순서 결합 제거).
- **ADR-4 (선반 뼈대 게이트)**: 선반은 물리적으로 1개인데 담긴 4종의 해금일이 5/6/7/8로 달라, 뼈대는 첫 해금일(치킨 5일차)에 등장시키고 층별 재고는 각자 해금일에 채우는 방식으로 합의. GameObject를 끄면 자식 ShelfSlot의 Start가 돌지 않아 자리표를 못 잡으므로, **오브젝트는 켠 채 뼈대 자신의 Renderer/Collider만 토글**하는 `ShelfUnlockGate`를 신설(SRP 분리). 덤으로 3일차까지만 학습된 AI에게 신규 선반이 보이던 문제도 해소.
- **ADR-5 (원가)**: `UNIT_COSTS`에 쿠키 $1.2 / 브라우니 $1.5 등록(기존 폴백 $0.6 → 판매가 $6/$8 대비 약 1/5로, 치킨 $1.5→$10과 같은 결). 새우 $1.2 / 치킨 $1.5는 기존 등록값 유지.

### 🕒 [2026-08-07 15:05] - 신규 재료 4종 해금 연동 및 디저트 칸 분리
- **변경 목적**: 새우·치킨·쿠키·브라우니를 해금 이후에만 신청 가능하게 하고, 창고 선반과 재고도 해금일에 맞춰 등장시킴
- **수정/추가된 파일**:
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정 — _unlockDay, ApplyUnlockState, 같은 층 좌우 분할 판정, 쿠키/브라우니 원가)
  - [ShelfUnlockGate.cs](file:///C:/mainproject/Assets/Scripts/ShelfUnlockGate.cs) (신규 — 선반 뼈대 등장 게이트)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 디저트 라벨을 쿠키/브라우니로 분리, 해금일 배선, 게이트 부착)
- **세부 변경점**:
  - 해금일 배선: 치킨 5일차 / 새우 6일차 / 쿠키 7일차 / 브라우니 8일차 (MenuUnlocks 메뉴 해금표와 동일), 선반 뼈대 5일차
  - 플레이 검증(1→5→6→7→8일차 순차 확인):
    - 1일차 — 선반 뼈대·라벨·재고 42개 전부 비표시, 신청 목록에 4종 모두 없음(기존 11종만)
    - 5일차 — 뼈대 등장 + 치킨만 공개(재고 6), 신청 목록에 "치킨" 추가
    - 6/7/8일차 — 새우(8) → 쿠키(16) → 브라우니(12) 순으로 각각 공개되며 신청 목록에도 차례로 추가
  - 칸 분리 검증: 각 칸이 자기 종류만 보유(치킨 6 / 새우 8 / 쿠키 16 / 브라우니 12). 쿠키 5개·브라우니 4개 출고 후 택배 입고 경로(AddToSlots)로 재입고 시 **각자 자기 종류로 정확히 복원**(기존 버그 해소), 가득 찬 상태 추가 입고는 0개로 거부
  - 회귀 검증: 기존 선반 5개(치즈·양상추·양파·토마토·생베이컨·피클·감자·패티·밑빵·윗빵·음료) 전 칸 재고/수용량/종류 변동 없음, 콘솔 에러 0

## 📌 29단계: 새 게임 시작 시 이전 판 상태 이월 차단
**사용자 지시 프롬프트 원문**:
> 이거 게임 시작할 땐 기존 내용 다 지워줘. 그리고 지금 이어하기랑 새 게임에서 뜨는 것들이 달라 통일해줘.

**기술적 해결책 및 ADR 요약**:
- **진단(재현 완료)**: 새 게임은 `DeleteSave(slot)`으로 세이브 파일만 지울 뿐, **씬을 넘어 살아남는 정적 상태를 초기화하지 않았다**. `MoneyManager.Balance`는 `RuntimeInitializeOnLoadMethod(SubsystemRegistration)`으로 앱 실행 시 1회만 초기화되고, 잔액을 되돌리는 코드는 이어하기 경로(`TimeManager.RestoreFromSave` → `RestoreBalance`)에만 있었다. 따라서 게임 중 설정→나가기로 메인메뉴에 나갔다가 새 게임을 시작하면 이전 판 잔액이 그대로 이월된다(재현: $1000 → 새 게임 후에도 $1000).
- **ADR-1 (새 게임 진입점 단일화)**: `SaveManager.BeginNewGame(slot)` 신설 — 세이브 삭제 + 잔액 시작값 복귀 + 오늘 통계 리셋 + PendingLoad/CurrentSlot 배정을 한 곳에서 처리. MainMenuUI는 이 한 줄만 호출하므로 "새 게임이 무엇을 초기화하는가"가 코드 한 지점에 모인다(향후 초기화 대상 추가 시 누락 방지). 슬롯 -1(패널 미배선 폴백)도 같은 경로를 타도록 `DeleteSave`의 유효성 검사를 활용.
- **ADR-2 (패널 통일 요청은 변경 없음으로 결론)**: 이어하기/새 게임은 `SaveSlotPanel` **단일 인스턴스**를 모드만 바꿔 재사용하며, 슬롯 라벨은 매 `Open()`마다 `Refresh()`가 PlayerPrefs에서 새로 읽는다. 네 슬롯 라벨을 두 모드에서 직접 대조한 결과 **4/4 문자열 완전 일치**. 유일한 실제 차이는 빈 슬롯의 클릭 가능 여부(이어하기=불가, 새 게임=가능)이며 이는 "빈 슬롯은 불러올 수 없다"는 의도된 UX라 유지. 사용자가 본 "8일차 vs 2일차"는 슬롯 1(2일차)과 슬롯 2(8일차)를 각각 본 것으로 판단.

### 🕒 [2026-08-07 15:40] - 새 게임 시작 시 잔액·통계 초기화
- **변경 목적**: 새 게임을 시작해도 이전 판의 잔액이 남는 문제 해결 (기존 내용 완전 초기화)
- **수정/추가된 파일**:
  - [SaveManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/SaveManager.cs) (수정 — BeginNewGame 신설)
  - [MainMenuUI.cs](file:///C:/mainproject/Assets/Scripts/UI/MainMenuUI.cs) (수정 — StartGame이 BeginNewGame 호출, 폴백 경로 포함)
- **세부 변경점**:
  - 플레이 검증: 이전 판 상태(잔액 $1000, 손님 2명, 완료주문 1건)에서 새 게임 → 잔액 $50, 손님 0, 완료주문 0, hasSave=False, PendingLoad=False, CurrentSlot 배정 확인
  - 패널 대조 검증: 이어하기/새 게임 4개 슬롯 라벨 문자열 전부 일치, 빈 슬롯도 문구 동일("슬롯 3 — 빈 슬롯")하고 클릭 가능 여부만 다름
  - 콘솔 에러 0
- **⚠ 작업 중 사고**: 첫 재현 테스트에서 실제 새 게임 경로를 실행해 **슬롯 1 세이브가 삭제됨**. 진행도(2일차 08:00, $40)는 사전에 읽어둔 값으로 복구했으나 방 꾸미기 JSON은 소실. 이후 테스트는 4개 슬롯 전체(방 JSON 포함)를 PlayerPrefs에 백업 후 진행하고 복구 완료하는 절차로 전환

## 📌 30단계: 세이브를 파일 기반으로 전환 (Steam Cloud 대응)
**사용자 지시 프롬프트 원문**:
> 아 그리고 아예 게임 전체 저장을 steam 클라우드에 저장되게 하려면 어떻게하지..? 혹시 스팀 클라우드 쓸라면 돈 들어? 돈 들면 그 로컬 컴에 저장되게 하고싶어
> 그럼 스팀에 올리면 플레이어당 스팀 클라우드에 저장되게 수정하려면 어케해야해
> 그럼 그 방식으로 바꿔줘

**기술적 해결책 및 ADR 요약**:
- **비용 결론**: Steam Cloud 자체는 무료(Steamworks 기본 제공). 비용은 앱당 1회 Steam Direct 수수료뿐이며 매출 도달 시 환급. 따라서 "돈 들면 로컬" 분기는 불필요.
- **핵심 제약 진단**: 기존 세이브는 PlayerPrefs 기반인데 Windows에서 이는 **레지스트리**(HKCU)에 기록된다. Steam Auto-Cloud는 **파일만** 동기화하므로 현재 구조로는 클라우드 저장이 원천적으로 불가능. → 저장 매체를 파일로 바꾸는 것이 클라우드/로컬 양쪽의 선행 조건.
- **ADR-1 (Auto-Cloud 채택, SDK 미도입)**: Steamworks.NET/Facepunch 등 SDK를 붙여 `ISteamRemoteStorage`를 직접 호출하는 방식 대신, 파트너 사이트 설정만으로 동작하는 **Auto-Cloud**를 택했다. 게임 코드에 Steam 의존성이 0이라 에디터·비Steam 빌드에서도 동일하게 동작하고, 팀원 로컬 테스트에 Steam 클라이언트가 필요 없다.
- **ADR-2 (슬롯당 파일 1개)**: `Application.persistentDataPath/save_slot{n}.json`. 클라우드 충돌 해결이 파일 단위로 일어나므로 한 슬롯의 충돌이 다른 슬롯을 오염시키지 않는다. Windows에서 이 경로는 `%AppDataLocalLow%/<company>/<product>`라 Auto-Cloud의 `WinAppDataLocalLow` 루트와 그대로 대응된다.
- **ADR-3 (공개 API 불변)**: `HasSave`/`SaveToSlot`/`TryGetSavedProgress`/`GetSavedMoney`/`GetSavedRoomJson`/`DeleteSave` 시그니처를 그대로 유지해 TimeManager·RoomDecor·MainMenuUI·SaveSlotPanel은 **한 줄도 수정하지 않았다**. 저장 매체 교체가 SaveManager 내부에 격리된다.
- **ADR-4 (원자적 쓰기)**: `.tmp`에 먼저 쓰고 `File.Replace`로 교체. 저장 도중 강제 종료돼도 기존 세이브가 반쯤 쓰인 파일로 깨지지 않는다. 클라우드는 디스크에 있는 걸 그대로 올리므로 손상 파일이 동기화되면 피해가 기기 전체로 퍼진다.
- **ADR-5 (읽기 캐시)**: 슬롯 선택 UI가 열릴 때마다 4슬롯 × 2회(HasSave/TryGet) 파일을 읽게 되므로 슬롯당 1회만 읽고 캐시. 플레이 시작 시 `SubsystemRegistration`으로 캐시를 비워 도메인 리로드 미사용 환경의 stale 방지.
- **ADR-6 (구버전 이관)**: 파일이 없고 PlayerPrefs에 세이브가 있으면 최초 접근 시 1회 파일로 옮기고 구버전 키를 삭제. 팀원들의 기존 진행도가 유실되지 않는다.
- **ADR-7 (파산 경고 플래그 편입)**: `Bankruptcy_Warned_{slot}`이 SaveManager 밖 PlayerPrefs에 따로 있어 ①클라우드에 안 올라가고 ②`DeleteSave`가 안 지워서 같은 슬롯 새 게임이 경고 상태를 물려받는 문제가 있었다. 슬롯 데이터에 편입해 두 문제를 동시에 해소.

### 🕒 [2026-08-07 16:20] - 세이브 파일 기반 전환 및 PlayerPrefs 이관
- **변경 목적**: Steam Cloud(Auto-Cloud) 동기화 가능 구조로 전환 + 로컬 저장 견고화
- **수정/추가된 파일**:
  - [SaveManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/SaveManager.cs) (전면 수정 — JSON 파일 저장, 캐시, 원자적 쓰기, 구버전 이관, 파산 플래그 API)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 파산 경고를 PlayerPrefs 대신 세이브 파일에 기록)
- **세부 변경점**:
  - 저장 경로: `C:/Users/<user>/AppData/LocalLow/DefaultCompany/mainproject/save_slot{0~3}.json`
  - 플레이 검증(이관): 4슬롯 전부 정상 이관 — 2일차/$40, 8일차/$50/방JSON 480자, 3일차/$50, 3일차/$50. 구버전 PlayerPrefs 키 전량 삭제 확인
  - 플레이 검증(왕복): 슬롯4에 3일차/$173 저장 → 재조회 일치, 파산경고 true/false 왕복 정상, `BeginNewGame` 후 파일 삭제·잔액 $50·경고 해제 확인, `.tmp` 잔존 0개
  - 테스트 전 4슬롯 파일을 백업하고 종료 시 전량 복구(원래 값 그대로 확인). PlayerPrefs 원본도 스크래치패드에 텍스트 백업
  - 콘솔 에러 0 (경고 2건은 테스트 중 슬롯 미배정 상태로 자동저장을 호출한 시나리오 산물)
- **후속 필요 작업(미수행, 사용자 결정 사항)**:
  - `companyName`이 `DefaultCompany`라 저장 경로에 그대로 들어간다. 정식 스튜디오명으로 바꾸려면 **출시 전에** 바꿔야 하며(경로가 바뀌어 기존 세이브가 고아가 됨), Auto-Cloud 하위 경로도 함께 맞춰야 한다
  - `persistentDataPath`에 `ServeModeTeleopDataset.zip`(792MB)이 있으므로 Auto-Cloud 패턴은 반드시 `save_slot*.json`으로 좁혀야 한다 (`*` 금지)
  - 설정값(볼륨·키·해상도)은 여전히 PlayerPrefs → 기기별 유지가 자연스러워 의도적으로 남겨 둠

### 🕒 [2026-08-07 16:50] - 회사명 TeamMechu 적용 + 파산 시 슬롯 삭제
- **변경 목적**: Steam 출시용 회사명 확정(저장 경로 확정) 및 "파산하면 그 슬롯이 사라진다"는 기획 의도를 코드에 반영
- **수정/추가된 파일**:
  - [ProjectSettings.asset](file:///C:/mainproject/ProjectSettings/ProjectSettings.asset) (수정 — companyName: DefaultCompany → TeamMechu)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 파산 확정 시 DeleteSave 호출)
- **세부 변경점**:
  - 저장 경로가 `.../LocalLow/DefaultCompany/mainproject` → `.../LocalLow/TeamMechu/mainproject`로 변경. 기존 세이브 4개를 새 경로로 복사하고 플레이 모드에서 4슬롯 전부 정상 인식 확인(2일차/$40, 8일차/$50/방JSON 480자, 3일차, 3일차). 구 경로 원본은 안전망으로 보존
  - **파산 판정 실측 결과 기존 코드는 슬롯을 지우지 않았음** — GAME OVER 후 메인메뉴로만 이동해, 마이너스 잔액 세이브가 남아 이어하기 시 다음날 즉시 재폐업하는 상태였다. 사용자 확인 후 `SaveManager.DeleteSave(bankruptcySlot)` 추가
  - 파산 경고 플래그가 이미 슬롯 세이브에 편입돼 있으므로(30단계) 슬롯 삭제 시 경고 상태도 함께 사라진다
- **주의(도구 관련)**: Bash 도구는 샌드박스라 프로젝트 밖(AppData) 파일 복사가 실제 반영되지 않았다. 외부 경로 파일 조작은 Unity execute_code(C#)로 수행해야 함

### 🕒 [2026-08-07 17:10] - 제품명 Lets_Him_Cook 적용 (최종 저장 경로 확정)
- **변경 목적**: 저장 경로에 플레이스홀더(mainproject)가 그대로 들어가 있어 게임 이름으로 확정
- **수정/추가된 파일**: [ProjectSettings.asset](file:///C:/mainproject/ProjectSettings/ProjectSettings.asset) (수정 — productName: mainproject → Lets_Him_Cook)
- **세부 변경점**:
  - 최종 저장 경로: `C:/Users/<user>/AppData/LocalLow/TeamMechu/Lets_Him_Cook/save_slot{0~3}.json`
  - 세이브 4개를 새 경로로 이동하고 플레이 모드에서 전부 정상 인식 확인(2일차/$40, 8일차/$50/방JSON 480자, 3일차 ×2, 파산경고 전부 false)
  - productName은 빌드 결과물(.exe) 이름과 창 제목에도 쓰인다. 팀 규칙 2-5(파일/폴더명 공백 금지)에 맞춰 언더바 표기 유지
  - PlayerPrefs(설정값: 볼륨·키바인딩·해상도) 저장 위치도 productName 기준이라 팀원들 설정은 1회 초기화된다 — 게임 진행도와 무관한 환경설정이라 이관하지 않음
  - Steam Auto-Cloud 등록 시 Subdirectory는 `TeamMechu/Lets_Him_Cook`, Pattern은 `save_slot*.json`

### 🕒 [2026-08-07 17:30] - 구 세이브 잔재 정리 및 이관 코드 제거
- **변경 목적**: 팀원 기존 세이브를 살리지 않기로 결정 → 이관 경로를 유지할 이유가 사라져 관련 잔재와 코드를 모두 정리
- **수정/추가된 파일**: [SaveManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/SaveManager.cs) (수정 — PlayerPrefs 이관 로직 전량 제거, 약 55줄 감소)
- **세부 변경점**:
  - **삭제된 파일 잔재**: `DefaultCompany/mainproject`의 세이브 사본 4개, `TeamMechu/mainproject` 폴더 전체, 검증용 스크래치패드 백업본
  - **보존한 것**: `DefaultCompany/mainproject`의 `ServeModeTeleopDataset`(폴더) 및 `ServeModeTeleopDataset.zip`(792MB) — AI 학습 데이터라 세이브 정리 대상이 아니다. 폴더째 삭제하지 않고 `save_slot*.json`만 선별 삭제
  - **레지스트리**: 구 경로(`HKCU\Software\Unity\UnityEditor\DefaultCompany\mainproject`)에 세이브 관련 값은 이미 없었다(파일 이관 시 정리 완료). 남은 23개는 Unity 내부 값·환경설정이라 미조작
  - **이관 코드 제거 근거**: PlayerPrefs는 회사명/제품명으로 저장 위치가 갈리므로, `DefaultCompany/mainproject` → `TeamMechu/Lets_Him_Cook` 변경 이후 `MigrateLegacySave`는 어떤 데이터도 찾을 수 없는 도달 불가 코드가 되었다. `LegacyKey`/`DeleteLegacyKeys`/LEGACY_KEY 상수 7개와 함께 제거
  - 플레이 검증: 4슬롯 정상 인식(2/8/3/3일차, 방JSON 480자 유지), 저장→재조회→삭제→복구 왕복 정상, 콘솔 에러 0

### 🕒 [2026-08-07 18:05] - 머지로 유실된 27~30단계 작업 복구
- **변경 목적**: 사용자가 "재료보관함이 또 양쪽으로 갈리고 글씨가 늘어나 있다"고 보고 → 조사 결과 머지 과정에서 작업분이 통째로 되돌려진 것으로 확인되어 복원
- **원인 분석**:
  - `ce273131`(내 작업 반영) → `eaf08bfd`(원격 머지) → **`c303a709`가 -1,457줄로 전량 되돌림**
  - Maps.unity 블롭 해시를 대조한 결과 현재 씬 = 내 작업 이전(`b7335776`)과 **바이트 단위 동일** → 팀원 씬 작업이 섞인 게 아니라 순수 되돌림임을 확인. 머지 충돌 해결 시 원격(팀원) 쪽 버전이 선택된 것으로 추정
  - 유실 범위: 28단계 전체(ShelfUnlockGate.cs는 파일 삭제), 29단계(BeginNewGame), 30단계(파일 세이브), 파산 슬롯 삭제, companyName/productName, changelog 121줄. 27단계 일부(입력차단·적용버튼·대걸레·??? 라벨)는 생존
- **수정/추가된 파일**: `git checkout ce273131 --` 로 9개 경로 복원 — [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity), [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs), [ShelfUnlockGate.cs](file:///C:/mainproject/Assets/Scripts/ShelfUnlockGate.cs)(+meta), [MainMenuUI.cs](file:///C:/mainproject/Assets/Scripts/UI/MainMenuUI.cs), [SaveManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/SaveManager.cs), [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs), [ProjectSettings.asset](file:///C:/mainproject/ProjectSettings/ProjectSettings.asset), prompts_tpdyfld.md
- **복구 검증**: 씬을 디스크에서 강제 리로드 후 확인
  - 카운터 scale.x=1.6906 / centerX=13.5425 (오른쪽만 확장)
  - 칸 11개·칸막이 10개, 튀긴 치킨(17.713)·구운 새우(18.755)가 썰린 치즈(16.670) 오른쪽에 연속 배치
  - 전 칸 lossyScale.x=1.0 (글씨·재고 왜곡 없음), 콜라이더 월드 폭 0.9035 유지
  - Shelf_Dessert 라벨 4개(새우·치킨·쿠키·브라우니), ShelfUnlockGate 부착됨
  - companyName/productName = TeamMechu/Lets_Him_Cook, 콘솔 에러 0
- **재발 방지 메모**: 씬(.unity)은 텍스트 병합이 사실상 불가능하므로(팀 규칙 6-5) 머지 충돌 시 한쪽을 통째로 선택하게 된다. Maps.unity를 여러 명이 동시 작업하지 않도록 사전 공지하고, 머지 후에는 작업분 생존 여부를 확인할 것

### 🕒 [2026-08-07 18:20] - 세이브 슬롯 전량 삭제 (완전 초기화)
- **변경 목적**: "다 치워버려" 지시의 범위에 본인 세이브도 포함됨을 확인 → 4슬롯 전부 삭제해 이어하기가 비어 있는 상태로 초기화
- **수정/추가된 파일**: 없음 (코드 변경 없음 — 저장 데이터만 삭제)
- **세부 변경점**:
  - 삭제된 세이브(기록용): 슬롯1 2일차/$40, 슬롯2 8일차/$50/방JSON 480자, 슬롯3 3일차/$50, 슬롯4 3일차/$50
  - `TeamMechu/Lets_Him_Cook`의 `save_slot*` 파일 4개 삭제, SaveManager 읽기 캐시도 함께 무효화
  - 플레이 검증: `AnySave()=false`, 이어하기 패널 4칸 모두 "빈 슬롯" + 회색 비활성, 새 게임 패널 4칸 모두 "빈 슬롯" + 선택 가능(의도된 차이). 콘솔 에러 0

---

## 📌 31단계: 플레이 피드백 9건 일괄 수정 (번호표·인내심·정산·안내 UI·튜토리얼)

**사용자 지시 프롬프트 원문**

> 주문이 들어온 후에 트레이를 놔야 번호 입력 됨. 그 전에 둬서 만들면 틀린 주문이라 뜨는데 임시로 트레이 번호 지정 되고 플레이어가 바꾸지 않는 이상은 그 번호로 고정.
> 인내심 게이지가 채워지는 방식이 아니라 줄어드는 방식으로 바꾸기
> 매출에서 직원 일급이랑 일세 뺐는데 잔액이 계산이 잘못 되어있음.
> 1. 메인메뉴 시작화면에서 글자가 다 보임(재료 글자 같은 거) 안 보이게 수정.
> 3. 장사 끝나고 안내가 없음 화면 중앙에 뭘 하라고 안내가 필요 내일 장사를 위해 재고를 신청하세요 이런식으로 화면 팝업 뜨게 하고, 컴퓨터 깜빡깜빡 뜨게 하기. 그리고 상호 작용 할 수 있는 것마다 플레이어가 쉽게 알아볼 수 있도록 누를 키가 뜨게 하기.
> 5. 집 밖으로 나가시겠습니까 Y,n 나 마우스로도 클릭할 수 있게 하기.
> 오픈 준비 시간에 f8을 눌러 빨리 오픈하기 팝업 위에 작게 떠있게 하기.
> 퇴근하고 집 들어왔는데 시간이 오전 8시라고 뜸. -> 집 들어왔을때도 계속 시간 흘러야할듯? 계속 흐르다가 오전 8시 되면 멈추기 or 침대에서 자고 일어나면 오전 8시로 되어있기
> 1일차에 튜토리얼 형식으로 창고의 재료들을 재료 보관함으로 옮겨보세요 같은 식의 팝업 뜨게하기(고기나 구워야할 것들, 튀겨야할것들, 썰어야할것들은 굽고, 썰고, 튀기라고 따로 안내.) 감자튀김 같은것도 튀기면 히터로 옮기라, 히터에서 F를 눌러서 포장해라 라는 식으로도 뜨게 하고, 트레이에 담아라 같은것도 하나하나 다 튜토리얼 식으로 설명 팝업 뜨게 하고 재료가 깜빡깜빡 불빛이 들어오게하기.

**아키텍처 의사결정(ADR)**

- **ADR-1 (트레이 번호 — 이벤트 대기)**: 주문 0건 상태에서 배정에 실패하면 `NUMBER_NONE`으로 방치하던 것을 `OrderManager.OrderCreated` **구독 대기 상태**로 바꿨다. 폴링 대신 이벤트를 쓴 이유는 주문 접수가 저빈도 이산 사건이기 때문. 플레이어 입력 확정 여부(`_numberSetByPlayer`)를 별도 플래그로 두어 "자동 배정 < 수동 입력" 우선순위를 코드로 못박았다.
- **ADR-2 (정산서 — 회계 항등식 역산)**: 낮 지출(재료 신청·가구 구매)을 집계하려면 `SupplyKiosk`/`RoomShopUI`/`RoomDecor` 세 곳의 결제 지점에 집계 호출을 심어야 했다. 대신 `시작잔액 + 매출 − 구매 − 도난 − 일급 − 일세 = 현재잔액` 항등식에서 구매액을 **역산**했다. 지출 경로가 늘어도 정산 코드가 따라갈 필요가 없어 결합도가 낮다(`DailyStats.StartBalance` 하나만 추가).
- **ADR-3 (튜토리얼 — 관찰형 FSM)**: 각 단계 완료를 스테이션 콜백이 아니라 **산출물 이름 규약**(`Cooked_`/`Sliced_`/`Fried_`/`Packed_`) 폴링(0.3초)으로 판정했다. 조리 파이프라인 코드를 한 줄도 건드리지 않고 단계 진행이 가능해진다. 대상 수가 수십 개라 O(n) 선형 탐색 비용은 무시할 수준.
- **ADR-4 (안내 UI 설치 — 씬 게이팅 부트스트랩)**: `.unity` 병합 불가 문제(팀 규칙 6-5)와 **관측 프레임 오염 방지**(vla_spec §1.1)를 동시에 해결하기 위해, 씬 파일을 고치지 않고 `[RuntimeInitializeOnLoadMethod]` + `sceneLoaded`로 본편 씬(`Maps`)에만 안내 컴포넌트를 설치한다. ServeMode/AI_Maps에는 절대 들어가지 않는다.
- **ADR-5 (깜빡임 공용화 — DRY)**: 키오스크 안내와 튜토리얼 대상 강조가 같은 요구라 `BlinkHighlight` 하나로 묶었다. `Player_PickupHighlighter`의 재질 인스턴스 규약(공유 머티리얼 불변 + 명시적 Destroy)을 그대로 승계한다.
- **ADR-6 (집 안 시계)**: 사용자가 제시한 두 안이 서로 다른 설계라 확인 후 "마감 후엔 방에서도 시계가 흐름"을 채택. 마감 **전** 낮 방문은 기존대로 정지시킨다 — 방 구경하다 영업시간을 통째로 날리는 것을 막기 위함이다.

### 🕒 [2026-08-07 18:50] - 플레이 피드백 9건 일괄 수정
- **변경 목적**: 위 9개 항목의 버그 수정 및 신규 안내/튜토리얼 시스템 구축
- **수정/추가된 파일**:
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정 — 선배치 트레이의 번호 대기)
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정 — 인내심 게이지 감소형)
  - [DailyStats.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/DailyStats.cs) (수정 — StartBalance 추가)
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정 — 정산서 회계 열, 나가기 버튼, 마감 후 시계)
  - [MainMenuBackgroundLoader.cs](file:///C:/mainproject/Assets/Scripts/Camera/MainMenuBackgroundLoader.cs) (수정 — 배경 월드 글자 숨김)
  - [OpenCloseAnnounceUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OpenCloseAnnounceUI.cs) (수정 — 마감 부제)
  - [SupplyKiosk.cs](file:///C:/mainproject/Assets/Scripts/SupplyKiosk.cs) (수정 — 깜빡임, Instance/HasPendingOrder)
  - [BlinkHighlight.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/BlinkHighlight.cs) (신규 — 공용 에미션 깜빡임)
  - [InteractionPromptUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/InteractionPromptUI.cs) (신규 — 조준 대상 키 안내)
  - [GuidePopupUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/GuidePopupUI.cs) (신규 — 상시 안내 팝업 + 작은 힌트 줄)
  - [TutorialManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TutorialManager.cs) (신규 — 1일차 7단계 튜토리얼)
  - [GameplayGuideBootstrap.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/GameplayGuideBootstrap.cs) (신규 — Maps 씬 전용 설치)
- **세부 변경점**:
  - **번호표**: `StartAwaitingOrder`/`StopAwaitingOrder`/`HandleOrderCreated` 추가. 반납·배선대 진입·파괴 시 반드시 구독 해제(파괴 인스턴스 호출 방지)
  - **인내심**: `fillAmount = 1f - patience` → `= patience`, 그라데이션 링 스프라이트 폐기 후 단색 링 + HSV 보간(0=빨강 ↔ 1/3=초록). 고아가 된 `GetGradientRingSprite`/gradient 분기 제거
  - **정산서**: `시작 잔액` / `재료·물품 구매(-)` 두 줄 추가로 뺄셈 열이 실제로 맞아떨어짐. 구매액 ≤ 0.005면 줄 생략
  - **메인메뉴**: 배경 씬엔 `WorldTextOcclusion`이 없어 TextMesh가 ZTest Always로 벽을 뚫고 렌더되던 것이 원인. Additive 로드 후 2프레임에 걸쳐 렌더러 off (스테이션 Start의 지연 라벨 생성 대응)
  - **마감 안내**: `CLOSED!` 부제(3.5초) + `GuidePopupUI` 상시 안내 + 키오스크 깜빡임 — 셋 다 "신청 완료" 시 동시에 해제
  - **키 안내**: 조준 대상별 문구(줍기/굽기/썰기/튀기기/포장/조립/트레이/재료통/신청/택배/번호입력/버리기). 판별 우선순위를 실제 F 처리 순서(Player_ItemPickup 선점)와 일치시켜 안내와 동작이 어긋나지 않게 함
  - **나가기 확인창**: Button + GraphicRaycaster + EventSystem, 커서 해제/이동 잠금(재료 신청 UI와 동일 규약). Y/N 키 병행 유지
  - **시계**: 마감 후 방 입장 시 `SetClockPaused` 미호출 + 매장 프리즈 생략. 방 안에서 자정을 맞으면 노숙 도난 15%는 미적용(제 집이므로)
  - **튜토리얼**: 창고→보관함 / 굽기 / 썰기 / 튀기기 / 히터 포장 / 트레이 배치+번호 / 트레이 적재 7단계, 각 단계 대상 설비 깜빡임. 1일차에만 진행하며 마감 안내가 우선순위를 가짐
  - **F8 힌트**: 준비 단계(08~10시) 동안 팝업 바로 위에 상시 표시
  - 컴파일 검증: `refresh_unity(force, compile)` 후 콘솔 에러/경고 0

## 📌 10단계: 튜토리얼 및 트레이 수동 번호 확정 버그 수정

### 사용자의 지시 프롬프트 원문

> 버그들 찾았어 수정해줘.
>
> - E로 주문번호 입력하라고 할 때 입력 안되고 트레이 색이 보라색으로 변함.
> - 감자도 썰어야하는데 안내 안되어있음.
> - 치킨 아직 해금 전인데 튀기라고 안내됨.(스포 금지)
> - 배선대는 빨간 부분을 말하는것임.(트레이를 깔고 다 된 음식은 배선대에 올리면 AI 직원이 서빙해준다고 뜨게하기)
> - 콜라는 튜토리얼에 안 써져 있음.
> - 내일 장사를 위해 '깜빡이는 컴퓨터'에서 재료를 신청하세요 -> 깜빡이는 빼고 '컴퓨터'로 수정.
> - 그리고 컴퓨터 깜빡 거리는 색 파란색인데 노란색으로 수정하고 탭 눌러서 레시피 확인할 수 있는 것 알려주기
> - 창고 재료 옮기는 튜토리얼에서 창고 자체가 깜빡거리게 수정.
> - 컴퓨터 킨 상태에서 ui가 안 사라져서 태블릿을 가림.
>
> 아 배선대 입력하는거 수동 번호 확정도 완료 조건으로 해줘. 그대로 수정해줘.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 트레이 배치와 번호 편집 상태를 분리했다. 배치 시 임시 번호만 할당하고, 플레이어가 트레이를 조준해 E를 누른 뒤 직접 확정해야 `WasNumberSetByPlayer` 상태가 참이 되도록 했다.
- 튜토리얼을 감자 썰기, 감자 튀기기, 감자튀김 포장, 콜라 준비, 트레이 수동 번호 확정, 음식 적재, 빨간 배선대 전달 단계로 세분화했다. 해금 전 치킨은 조건과 문구에서 제외했다.
- 배선대 단계는 `ServingMat` 위의 트레이를 감지하며, 선행 단계 완료 조건은 임시 번호 존재 여부가 아닌 플레이어 수동 확정 상태로 판정한다.
- 깜빡임은 머티리얼 인스턴스 및 셰이더 키워드를 변경하지 않고 `MaterialPropertyBlock`으로 원색과 노란색을 보간한다. 창고에서는 재료와 TextMesh를 제외한 구조 렌더러만 강조한다.
- 재료 신청 UI가 열려 있는 동안 안내 팝업과 상호작용 프롬프트 Canvas를 억제하고, 닫히면 기존 튜토리얼 상태를 복원한다.

### 🕒 [2026-08-10 14:44] - 튜토리얼·트레이 번호 입력·강조 UI 수정

- **변경 목적**: 트레이 번호 입력 실패와 보라색 강조, 누락·스포일러 튜토리얼, 배선대 의미 오류, 신청 태블릿 UI 겹침을 수정하고 수동 번호 확정을 튜토리얼 완료 조건으로 반영한다.
- **수정/추가된 파일**:
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정)
  - [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs) (수정)
  - [SupplyKiosk.cs](file:///C:/mainproject/Assets/Scripts/SupplyKiosk.cs) (수정)
  - [TutorialManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TutorialManager.cs) (수정)
  - [BlinkHighlight.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/BlinkHighlight.cs) (수정)
  - [GuidePopupUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/GuidePopupUI.cs) (수정)
  - [InteractionPromptUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/InteractionPromptUI.cs) (수정)
  - [prompts_tpdyfld.md](file:///C:/mainproject/prompts_tpdyfld.md) (수정)
- **세부 변경점**:
  - 트레이 설치 시 입력창 자동 진입을 제거하고, 조준 후 E 입력으로만 편집을 시작하도록 변경했다.
  - 수동 번호 확정 전후의 튜토리얼 완료 판정이 `False → True`로 바뀌는 것을 플레이 모드에서 검증했다.
  - 창고 강조는 구조 렌더러 6개만 대상으로 제한하고, 노란색 PropertyBlock 보간으로 마젠타 셰이더 오류 경로를 제거했다.
  - 감자·콜라·트레이·빨간 배선대 안내를 추가하고 치킨 안내를 제거했으며 Tab 레시피 확인 힌트를 추가했다.
  - Unity 스크립트 컴파일 오류 0건, EditMode 테스트 52/52 통과를 확인했다.

## 📌 11단계: 귀가·야간 시간·가구 및 배달 안내 개선

### 사용자의 지시 프롬프트 원문

> 장사 이후 집 가서 쉬라고 안내 추가. (집 빤짝거리기)
> 집 들어갈 때도 재료들처럼 F 를 눌러서 집 들어가는거 뜨게하기.
> 집 오면 아침 8시로 되어있음(집 나가면 아침 8시 되게 하기.) 퇴근햇는데 밖이 밝음;;;;
> 그리고 F8 준비를 마치고 바로 오픈하기 계속 뜸;; (집에서도)
> 집에서 가구 사면 보관함에 들어간다고도 알려주기
> 펫 신청하면 매일 밥을 줘야한다고 플레이어에게 알려주기 - 펫 밥 주려면 사료그릇 사고 사료 사서 F 눌러서 밥 줘야한다고도 알려주기.
> 사료는 F로 넣는건데 E와 휠로 설치하라고 팝업 뜸; F라고 알려주기.
> 집에서 나가는 팝업 뜰 땐 다른 키 입력 막기 Y, N 마우스 클릭만 허용
> 집 나와선 배달된 상자가 깜빡 깜빡 하면서 F로 들고 주방으로 가서 F 눌러서 배치하게 안내하기
> 방에 조명 하나 달기. 너무 어두움.
>
> 집에 가서 쉬세요 말고 다른 멘트없나 그리고 방 보관함이라고 하지말고 그냥 보관함이라고 해. 근데 침대를 사지 않은 날엔 어떻게 하지... 그냥 집 들어갔다가 나오면 아침 되게 해줘. 집 내에서도 계속 시간은 돌아가게 하고, 다음날 아침 8시까지 시간 쭉 흐르다가 8시에 딱 시계 멈추게 해줘. 대신 시간 흐르는 중간에 집 나오면 암전 중에 다음날 8시로 처리해주고.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 마감 후 집 안 시간을 연속 시간축 18:00~32:00으로 관리하고, HUD에는 24를 뺀 00:00~08:00으로 표시한다. 32:00 도달 시 정산·저장 후 다음 날 08:00에 정지한다.
- 침대 보유 여부와 관계없이 마감 후 현관 F로 방에 들어가며, 08:00 이전 퇴장 시 암전 중 정산과 `SleepToNextDay`를 수행해 현관 밖에서 다음 날 아침을 맞는다.
- 마감 안내는 재료 신청 후 `오늘 영업을 마쳤습니다. 집으로 돌아가 하루를 마무리하세요`로 전환하고 집을 노란색으로 강조한다. 다음 날에는 배달 상자를 강조해 F 운반·입고 흐름을 안내한다.
- 출구 확인 UI는 `KeyBindings.GameplayInputLocked`를 사용해 Y/N 및 마우스 버튼 외 게임플레이 입력을 차단한다.
- 펫 구매와 사료 급식 안내를 실제 보관함/F 조작과 일치시키고, 기존 `RoomLight`만 증강해 중복 조명을 만들지 않는다.

### 🕒 [2026-08-10 15:01] - 귀가 및 다음 날 전환 UX 수정

- **변경 목적**: 퇴근 후 귀가 동선, 집 안 야간 시간, 다음 날 배달, 가구·펫·사료 조작 안내와 방 조도를 실제 게임 흐름에 맞춘다.
- **수정/추가된 파일**:
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정)
  - [TutorialManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TutorialManager.cs) (수정)
  - [InteractionPromptUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/InteractionPromptUI.cs) (수정)
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정)
  - [prompts_tpdyfld.md](file:///C:/mainproject/prompts_tpdyfld.md) (수정)
- **세부 변경점**:
  - 집 안 야간 시계에서 26.5 시간이 `02:30`으로 표시되고 귀가 야간 상태가 활성화되는 것을 플레이 모드에서 확인했다.
  - 출구 팝업 입력 잠금이 활성화·해제 시 전역 플래그와 함께 정상 복구되는 것을 확인했다.
  - 방 조명을 광량 1.5, 범위 24로 조정했다.
  - Unity 컴파일 오류·플레이 모드 오류/경고 0건, EditMode 테스트 52/52 통과를 확인했다.

### 🕒 [2026-08-10 15:21] - 독립 리뷰 지적 수정 및 파산 분기 검토

- **변경 목적**: 리뷰 에이전트가 확인한 집 문 안내, 출구 팝업 입력 차단, 집 안 Tab 안내 오류를 수정하고 연속 적자 파산 상태 전이를 독립 검토한다.
- **수정/추가된 파일**:
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
  - [RoomDecor.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomDecor.cs) (수정)
  - [RoomShopUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/RoomShopUI.cs) (수정)
  - [TutorialManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TutorialManager.cs) (수정)
  - [prompts_tpdyfld.md](file:///C:/mainproject/prompts_tpdyfld.md) (수정)
- **세부 변경점**:
  - 집 안쪽 문의 실제 씬 구조(`RoomDoorPoint`의 형제 `Door`)와 상호작용 프롬프트 판정을 일치시켰다.
  - 출구 확인 팝업의 전역 입력 잠금 상태에서 가구 E와 가구 상점 Tab 입력을 차단했다.
  - 집 안 튜토리얼 힌트를 `[Tab] 가구 상점`으로 교체했다.
  - 플레이 모드에서 문 판정과 집 안 힌트를 검증하고 EditMode 테스트 52/52 통과를 확인했다.
  - 파산 리뷰 결과 일반 1~9일차의 `WARNING! → 다음 연속 적자 CLOSING DOWN` 흐름은 정상이나, 마지막 10일차 재플레이는 같은 날짜를 연속 적자로 오판할 수 있는 P2가 확인됐다. 해당 추가 문제는 보고만 하고 수정하지 않았다.

## 📌 12단계: 10일차 CLEAR 완료 세이브

### 사용자의 지시 프롬프트 원문

> 10일차까지밖에 안 만들어놔서.. 걍 10일차 적자여도 10일차까지 잘 끝내면 CLAER! 뜨게 해줘. 아니면 다른 아이디어 있어?
>
> CLEAR하면 뭐.. CLEAR! 상태로 세이브 되게 하자.

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 1~9일차는 기존 연속 적자 파산 규칙을 유지하고, 최종 10일차는 잔액·기존 경고 상태보다 완주를 우선해 `CLEAR!` 엔딩으로 분기한다.
- 세이브 JSON에 기본값 0인 `cleared` 필드를 추가해 기존 세이브 하위 호환성을 유지한다. 완료 시 최종 잔액·방 상태를 먼저 저장하고 경고 상태를 해제한 뒤 `cleared = 1`을 기록한다.
- 완료 슬롯은 삭제하지 않고 메인 메뉴에 `CLEAR!`로 표시한다. 이어하기에서는 비활성화하지만 새 게임 덮어쓰기는 허용한다.
- 기존 도장 코루틴에 선택적 색상 인자를 추가해 WARNING/CLOSING DOWN은 붉은색, CLEAR는 초록색으로 같은 연출 파이프라인을 재사용한다.

### 🕒 [2026-08-10 15:30] - 최종일 CLEAR 상태 저장

- **변경 목적**: 10일차 완주가 적자 여부와 무관하게 정상 엔딩으로 기록되고, 완료 슬롯이 메인 메뉴에 남도록 한다.
- **수정/추가된 파일**:
  - [Home_Entrance.cs](file:///C:/mainproject/Assets/Scripts/Home_Entrance.cs) (수정)
  - [SaveManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/SaveManager.cs) (수정)
  - [SaveSlotPanel.cs](file:///C:/mainproject/Assets/Scripts/UI/SaveSlotPanel.cs) (수정)
  - [prompts_tpdyfld.md](file:///C:/mainproject/prompts_tpdyfld.md) (수정)
- **세부 변경점**:
  - 10일차 정산은 파산 경고 분기보다 먼저 초록색 `CLEAR!` 도장과 완료 문구를 표시한다.
  - `MarkCleared`가 최종 게임 상태 저장, 적자 경고 해제, 완료 플래그 기록을 한 진입점에서 처리한다.
  - 슬롯 UI는 완료 슬롯을 `CLEAR!`로 표시하고 이어하기 선택을 차단한다.
  - 기존 필드가 없는 JSON을 읽으면 `cleared = 0`이고 기존 `bankruptcyWarned` 값은 유지되는 것을 검증했다.
  - Unity 컴파일 오류 0건, EditMode 테스트 52/52 통과를 확인했다.
