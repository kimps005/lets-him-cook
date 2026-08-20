# 프롬프트 & Changelog 기록 (작업자: 2-70)

## 📌 1단계: 일차별 손님 스폰 규칙 (데모 3일차 페이싱)

### 사용자 지시 프롬프트 원문
> 일단 우리가 3일차까지를 데모로 만들어서 배포할 생각이야 근데 첫째날은 5명 둘째날은 10명 셋째날은 15명 이렇게 손님수를 정하고 싶은데 손님 생성 간격을 각각 몇으로 하는게 괜찮을까?

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- 영업시간(10:00~18:00)은 현실 10분(600초), 주문 마감(17:30)까지의 스폰 가능 구간은 약 562초.
- 만석+대기줄 포화 시 해당 턴의 스폰이 건너뛰어지고 재시도가 없으므로, 정확한 나눗셈 값보다 여유를 둔 간격을 채택: 1일차 90초(기회 약 6회/5명), 2일차 45초(약 12회/10명), 3일차 30초(약 18회/15명).
- `CustomerSpawner`의 단일 값 필드(`_spawnIntervalSeconds`, `_maxCustomersPerDay`)를 일차별 배열(`_dailySpawnIntervals`, `_dailyMaxCustomers`)로 교체하고 `TimeManager.Day` 기반 조회 헬퍼(`GetTodayValue<T>`)를 도입. 배열 길이를 넘는 일차는 마지막 원소를 재사용(클램프), 시간 시스템 부재 시 1일차 값 폴백.
- 씬(Maps.unity)은 직접 수정하지 않음 — 신규 직렬화 필드는 스크립트 기본값({90,45,30}, {5,10,15})으로 로드되며, 기존 단일 값 필드는 무시되는 잔존 데이터로 남는다.

---

## Changelog

### 🕒 [2026-07-20 13:56] - 일차별 손님 스폰 규칙 도입
- **변경 목적**: 데모(3일차) 배포를 위해 1/2/3일차 손님 수를 5/10/15명으로 고정하고, 하루 안에 고르게 방문하도록 일차별 생성 간격(90/45/30초) 적용
- **수정/추가된 파일**: [CustomerSpawner.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerSpawner.cs) (수정)
- **세부 변경점**:
  - `_spawnIntervalSeconds`(단일 float) → `_dailySpawnIntervals`(float[], 기본 {90, 45, 30})로 교체
  - `_maxCustomersPerDay`(단일 int) → `_dailyMaxCustomers`(int[], 기본 {5, 10, 15})로 교체
  - `GetTodayValue<T>()` 헬퍼 추가 — `TimeManager.Instance.Day` 기준 배열 조회, 범위 초과 일차는 마지막 원소 재사용, TimeManager 부재 시 1일차 값 사용
  - `Start()` 방어적 검증에 일차별 배열 누락(null/빈 배열) 검사 추가

---

## 📌 2단계: 테이블 개별 색상 구분 (AI 식별용)

### 사용자 지시 프롬프트 원문
> ai가 구분하기 쉽게 매장 테이블들의 색깔을 각각 다르게 해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- 매장 테이블은 Maps.unity의 `Restaurant/Tables` 아래 외부 에셋 프리팹 인스턴스(테이블 6개 + 의자 12개 혼재)이며, 전부 아틀라스 머티리얼 1장을 공유.
- 씬 파일(팀 룰 6-5 충돌 방지)과 외부 에셋 원본(팀 룰 4-2)을 수정하지 않기 위해 **런타임 전용 정적 유틸리티** 방식 채택: `[RuntimeInitializeOnLoadMethod]` + `SceneManager.sceneLoaded` 구독으로 씬 로드 시마다 자동 적용.
- 메시 이름("Table" 포함)으로 테이블만 선별해 의자를 제외하고, `MaterialPropertyBlock`으로 머티리얼 복제 없이 렌더러 단위 틴트 적용. 아틀라스 텍스처와 틴트가 곱해져 색이 탁해지는 문제는 `_MainTex`를 `Texture2D.whiteTexture`로 덮어 완전 단색화로 해결.
- 색상은 황금비 켤레 Hue 간격 + 짝/홀 채도·명도 교대로 6색 생성, 테이블은 `Table_01`~`Table_06`으로 리네임해 AI가 시각(색)과 씬 쿼리(이름) 양쪽으로 식별 가능.

### 🕒 [2026-07-20 14:15] - 테이블 개별 색상 구분 도입
- **변경 목적**: AI(AICamera/AIExecutor)가 매장 테이블 6개를 개별 식별할 수 있도록 시각적 구분 부여
- **수정/추가된 파일**: [TableColorizer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TableColorizer.cs) (신규)
- **세부 변경점**:
  - `TableColorizer` 정적 클래스 신규 — 씬 로드 시 `Tables` 자식 중 테이블 메시만 선별해 고유 단색 틴트 + `Table_XX` 리네임
  - 플레이 모드 검증 완료: 테이블 6개 고유색 6종(#E62222/#739CFF/#94E622/#FF73EE/#22E6C5/#FFBF73) 적용, 의자 틴트 0개, 콘솔 에러 0건

---

## 📌 3단계: 테이블 색상 롤백 → 식별 마커 구조물로 교체

### 사용자 지시 프롬프트 원문
> 테이블 색 원 상태로 해주고 구조물 같은 걸 추가해서 ai가 학습할 때 구분하기 쉽게 해보자 일단 너가 한번 놔봐

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- 테이블 본체 틴트(2단계 방식)를 폐기하고, 각 테이블 머리 위(로컬 y=2.2)에 **모양과 색이 모두 다른 마커 프리미티브**를 런타임 생성하는 방식으로 교체. 색 단일 신호보다 실루엣+색 이중 부호화(Dual Coding)가 학습 구분에 유리하다고 판단.
- 마커 6종: 빨강 큐브 / 파랑 구 / 연두 캡슐 / 핑크 원기둥 / 청록 다이아몬드(큐브 45도 회전) / 주황 원반(구 납작 스케일). 색상은 황금비 켤레 Hue 간격 재사용.
- 마커는 물리 콜라이더를 제거한 시각 전용 오브젝트이며, 프리미티브 기본 머티리얼에 MaterialPropertyBlock 틴트만 적용해 머티리얼 에셋/인스턴스를 만들지 않음. 씬 파일·외부 에셋 무수정 원칙(2단계와 동일) 유지.
- 씬 재로드 시 중복 생성 방지를 위해 기존 마커를 탐색 후 제거하는 멱등(Idempotent) 처리 포함.

### 🕒 [2026-07-20 14:26] - 테이블 틴트 제거 및 식별 마커 도입
- **변경 목적**: 테이블 외형은 원래대로 유지하면서 AI 학습용 식별 신호를 별도 구조물로 분리
- **수정/추가된 파일**:
  - [TableColorizer.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TableColorizer.cs) (삭제, meta 포함)
  - [TableLandmarks.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TableLandmarks.cs) (신규)
- **세부 변경점**:
  - `TableLandmarks` 정적 클래스 신규 — 씬 로드 시 테이블만 선별해 `Table_XX` 리네임 + 머리 위 마커 생성 (기존 리네임 로직 승계)
  - 플레이 모드 검증 완료: 마커 6개 고유 모양·색 생성, 콜라이더 제거 확인, 테이블/의자 틴트 0개(원상복구), 콘솔 에러 0건

---

## 📌 4단계: 런타임 마커 폐기 → 에셋 소품 랜드마크 씬 배치

### 사용자 지시 프롬프트 원문
> 아니 지금은 너무 안어울리잖아 테이블 위가 아니라 테이블 주변에 말한거였어 에셋중에서 뭔가 배치 할만한거 너가 찾아서 좀 제대로 해봐 그리고 실행하면 보이게가 아니라 신에서도 그냥 보이게 배치해

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- 3단계의 런타임 마커 스크립트를 폐기하고, SimpleShopInteriors 에셋의 실제 소품 프리팹 6종을 **씬에 영구 배치**(에디터에서도 보임)하는 방식으로 전환.
- 배치 전 손님 동선을 정적 분석: 정문 경유지(12.5, -1.5→1.2)→통로(10.5, 6.8)→계산대 갭(10.5, 12.2)→계산대(5.4, 12.2), 좌석 진입점은 전원 z=6.8 중앙 통로. 이에 따라 1행(z=4) 소품은 북쪽 창가(z≈2.6), 2행(z=9.5) 소품은 남쪽(z≈11)에 배치해 모든 이동 레인과 분리.
- 소품 6종(테이블당 1개, 시각적으로 상이): 화분 / 껌볼 머신 / 자판기 / 쓰레기통 세트 / 주의 입간판 / 인형뽑기 기계. 대형 기계류는 매장 스케일에 맞게 0.55~0.8배 축소.
- `PrefabUtility.InstantiatePrefab`으로 프리팹 링크를 유지한 채 `TableLandmarks` 부모 아래 배치, `Physics.OverlapBox`로 기존 가구·벽과의 충돌 겹침 0건 확인 후 씬 저장.

### 🕒 [2026-07-20 14:41] - 테이블별 에셋 소품 랜드마크 씬 배치
- **변경 목적**: AI 학습용 테이블 식별 신호를 게임 미관과 어울리는 실제 소품으로 제공하고, 에디터 씬 뷰에서도 상시 보이도록 영구 배치
- **수정/추가된 파일**:
  - [TableLandmarks.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TableLandmarks.cs) (삭제, meta 포함 — 런타임 마커 방식 폐기)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — TableLandmarks 부모 + 소품 프리팹 인스턴스 6개 추가)
- **세부 변경점**:
  - Table_01~06 옆에 각각 화분(6, 2.55) / 껌볼 머신(15, 2.6) / 자판기(24, 2.55) / 쓰레기통(6, 10.95) / 주의 입간판(15, 10.75) / 인형뽑기(24, 11.15) 배치
  - 검증: 소품-가구 콜라이더 겹침 0건, 전 소품 실내 바닥(RestaurantFloor_White) 위 확인, 플레이 테스트에서 손님 4명 정상 입장·주문·착석(동선 막힘 없음), 콘솔 에러 0건

## 📌 5단계: 트레이 주문 번호표 시스템 (자동 배정·E키 수정·배선대 모니터 연동)

### 사용자 지시 프롬프트 원문
> 배선대 왼쪽에 트레이를 깔면 번호 자동으로 입력할 수 있게 하고, 번호를 잘못 입력해서 수정하고 싶으면 트레이에 에임을 놓고 e키를 누르면 번호를 수정할 수 있게 하자
> 배선대 왼쪽의 트레이 세개에서는 번호를 수정할 수 있게 해주고 트레이 위의 번호는 주방에서만 번호가 보이게 해주고, 이 트레이를 배선대에 올리면 트레이 위의 번호는 사라지고 maps 신에 있는 SI_Prop_Monitor_02 스크린에 번호가 떠서 ai 직원이 볼 수 있게 하자 배선대에 올리는 순간 더 이상 번호는 수정하지 못해

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- 번호 상태를 트레이별 컴포넌트 `TrayOrderTag`로 캡슐화(SRP) — TrayStation.Awake가 런타임에 일괄 부착해 씬의 트레이 11개를 개별 수정하지 않음.
- 상태 전이는 스테이션이 명시적 API로 구동: 배치 자리 놓기(TrayStation.PlaceTrayFrom)→자동 배정, 자리 이탈→편집 종료, 배선대 적재(ServingMat.PlaceTrayFrom)→잠금+모니터 표시, 스택 반납(ReturnTrayFrom)→초기화. 폴링이 아닌 이벤트 훅 방식이라 프레임 비용 없음.
- 자동 배정 규칙: OrderManager에 진행 중 주문 목록(ActiveOrders)을 신설하고, 다른 트레이에 배정되지 않은 가장 오래된 주문 번호를 선택(중복 배정 방지).
- 번호 수정 UX(사용자 선택): E로 편집 모드 진입 → 숫자키 타이핑(Input.inputString, 키패드 겸용) → Enter/E 확정, Backspace 지우기, ESC 취소. 전역 단일 편집자(static) 가드로 두 트레이 동시 입력 방지.
- "주방에서만 보이기"는 KitchenZone(BoxCollider 존, 정적 Contains) 기준 카메라 위치 판정 — 존 부재 시 항상 표시로 폴백(방어적 프로그래밍).
- 모니터 표시는 MonitorOrderDisplay 싱글턴이 SI_Prop_Monitor_02 스크린 표면에 TextMesh를 생성(기존 IngredientBin 라벨·WorldTextOcclusion 규약 준수), 트레이가 배선대를 떠나면 Clear.

### 🕒 [2026-07-21 11:45] - 트레이 주문 번호표 시스템 구현
- **변경 목적**: 주방에서 준비 중인 트레이가 몇 번 주문의 것인지 표시·수정하고, 배선대 핸드오프 시 모니터로 번호를 넘겨 AI 직원이 확인할 수 있게 함
- **수정/추가된 파일**:
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (신규 — 번호 상태·라벨·E키 편집)
  - [KitchenZone.cs](file:///C:/mainproject/Assets/Scripts/KitchenZone.cs) (신규 — 주방 영역 판정 존)
  - [MonitorOrderDisplay.cs](file:///C:/mainproject/Assets/Scripts/MonitorOrderDisplay.cs) (신규 — 모니터 스크린 번호 표시)
  - [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs) (수정 — 태그 부착·배치 시 자동 배정·반납 시 초기화)
  - [ServingMat.cs](file:///C:/mainproject/Assets/Scripts/ServingMat.cs) (수정 — 배선대 적재 시 잠금·모니터 표시/해제)
  - [OrderManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderManager.cs) (수정 — ActiveOrders 목록 노출)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — KitchenZone 오브젝트 추가, SI_Prop_Monitor_02에 MonitorOrderDisplay 부착)
- **세부 변경점**:
  - 배치 자리(TraySpot 3곳)에 트레이를 놓으면 미배정 최오래 주문 번호 자동 입력, 조준+E로 숫자 직접 수정(배선대에 오르면 잠금)
  - 트레이 라벨은 카메라가 KitchenZone 안일 때만 표시(빌보드), 배선대 적재 시 라벨 숨김+모니터 "No.XX" 표시, 회수 시 모니터 클리어, 스택 반납 시 번호 초기화
  - 플레이 모드 검증: 태그 11개 부착, 모니터 스크린 중앙 표시 확인(스크린샷), 홀 이동 시 라벨 숨김/주방 복귀 시 재표시 확인, 콘솔 에러·경고 0건

### 🕒 [2026-07-21 11:59] - 번호표 UX 개선(즉시 입력칸·검은 패널) 및 입력 유실 버그 수정
- **변경 목적**: 트레이를 자리에 놓자마자 숫자 입력칸이 열리도록 하고, 라벨 가시성을 검은 패널로 확보하며, 편집 미확정 상태에서 트레이를 옮기면 입력값이 사라지던 문제 해결
- **수정/추가된 파일**:
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정)
  - [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs) (수정)
- **세부 변경점**:
  - 원인 진단: Enter 확정 전에 트레이를 집어들면 OnRemovedFromSpot이 편집을 취소(CancelEditing)해 타이핑한 번호가 폐기됨 — 라벨에는 입력값이 보이므로 "번호 초기화"로 관측됨
  - 수정: 자리 이탈/배선대 적재/플레이어 이탈(3m) 시 편집 버퍼를 자동 확정(ConfirmEditing)으로 전환 — ESC만 명시적 취소로 유지
  - 배치 즉시 편집 모드 자동 오픈(OnPlacedOnSpot에 openEditor 인자 추가, AI 배치는 자동 배정만 수행하고 입력칸은 열지 않음)
  - 라벨 뒤 검은 배경 패널(Quad, Unlit/Color) 추가 — 글자 렌더 크기 + 여백으로 매 프레임 크기 동기화, 콜라이더 제거로 조준 방해 없음
  - 플레이 모드 검증: 배치 즉시 입력칸 오픈 확인, 미확정 버퍼 "12" → 집어들기 → 자동 확정(Number=12) → 배선대 적재 → 모니터 'No.12' 표시·잠금 확인(스크린샷), 콘솔 에러·경고 0건

### 🕒 [2026-07-21 12:05] - 번호 표기 간소화("No." 제거) 및 모니터 텍스트 스크린 밀착 정렬
- **변경 목적**: 트레이 라벨·모니터 표시에서 "No." 접두사를 제거하고, 공중에 떠 보이던 모니터 번호를 스크린 면에 딱 맞게 정렬
- **수정/추가된 파일**:
  - [MonitorOrderDisplay.cs](file:///C:/mainproject/Assets/Scripts/MonitorOrderDisplay.cs) (수정)
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 씬 컴포넌트 직렬화 값 갱신)
- **세부 변경점**:
  - 표기: 트레이 라벨 "No.05" → "05", 모니터 "No.12" → "12" (편집 커서 "_" 유지)
  - 원인 진단: 모니터 메시의 남향 면이 3개 평면(수직 상단부·모서리·기울어진 스크린)으로 구성 — 기존 텍스트는 면적 가중 평균 법선 기준이라 실제 스크린 면(법선 (0,-0.38,-0.92), 아래로 약 22.4° 기울어짐) 뒤에 파묻혀 가려짐
  - 스크린 면 중심에서 법선 방향 3cm 앞으로 텍스트 재배치(로컬 위치 (0, 0.553, -0.017), 로컬 회전 (337.56, 180, 0)), 글자 크기 0.09로 스크린 내부에 맞춤
  - 플레이 모드 검증: 스크린 면에 밀착된 "12" 표시 확인(스크린샷), 콘솔 에러·경고 0건

### 🕒 [2026-07-21 12:15] - 모니터 번호 정중앙 배치 및 한 자리 숫자 표기
- **변경 목적**: 모니터 번호가 스크린 중앙보다 아래에 표시되던 것을 가로·세로 정중앙으로 조정하고, 한 자리 번호는 "01"이 아닌 "1"로 표시
- **수정/추가된 파일**:
  - [MonitorOrderDisplay.cs](file:///C:/mainproject/Assets/Scripts/MonitorOrderDisplay.cs) (수정)
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 씬 컴포넌트 직렬화 값 갱신)
- **세부 변경점**:
  - 표기: D2 포맷 제거 — 모니터·트레이 라벨 모두 한 자리 번호는 "1"처럼 그대로 표시
  - 텍스트를 스크린 면과 평행하게 0.25(월드) 위로 이동해 정중앙 정렬 (로컬 위치 (0, 0.63, 0.0148))
  - 플레이 모드 검증: "1" 정중앙 표시 확인(스크린샷), 콘솔 에러·경고 0건

### 🕒 [2026-07-21 12:30] - 트레이 번호 배지 디자인 개선 (손님 번호표 규약 통일)
- **변경 목적**: TextMesh + 검은 Quad 패널로 만든 트레이 번호 라벨이 조잡해 보여, 손님 머리 위 번호표(CustomerStatusUI)와 같은 디자인 언어로 통일
- **수정/추가된 파일**:
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정)
- **세부 변경점**:
  - 라벨 렌더링을 월드 스페이스 캔버스로 교체: 절차 생성 라운드 사각 스프라이트(SDF + 9-슬라이스) 반투명 배지 + 흰색 볼드 숫자(LegacyRuntime.ttf) — CustomerStatusUI와 동일 톤/규약
  - 편집 중에는 배지가 푸른 톤으로 바뀌고 입력 커서(_) 표시, 배지 폭은 글자 수에 맞춰 캡슐형으로 확장
  - 빌보드는 카메라 회전 동기 방식(손님 번호표와 동일)으로 변경
  - 디버깅: AddComponent&lt;Canvas&gt;가 기존 Transform을 파괴하는 함정으로 MissingReferenceException 발생 — 루트 캐싱을 캔버스 추가 이후로 이동해 해결 (CustomerStatusUI 주석과 동일 규약)
  - 플레이 모드 검증: 편집 중 "3_" 푸른 배지, 확정 후 "3" 어두운 배지 표시 확인(스크린샷), 콘솔 에러·경고 0건

### 🕒 [2026-07-21 12:40] - 트레이 번호 배지 높이 상향 (음식 가림 해결)
- **변경 목적**: 트레이에 음식(콜라 등)을 올리면 번호 배지가 가려지는 문제 해결
- **수정/추가된 파일**:
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정)
- **세부 변경점**:
  - 배지 높이(_labelHeight) 0.35 → 0.7 — 가장 높은 음식(컵+빨대, 높이 약 0.47) 위로 여유를 두고 표시
  - 플레이 모드 검증: 트레이 위 컵을 올린 상태에서 배지가 가려지지 않음 확인(스크린샷), 콘솔 에러·경고 0건

### 🕒 [2026-07-21 12:50] - 번호 입력 커서(_) 표시 제거
- **변경 목적**: 숫자 입력 중 뒤에 붙는 언더스코어 커서가 거슬린다는 피드백 반영
- **수정/추가된 파일**:
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정)
- **세부 변경점**:
  - 편집 중 표시를 "버퍼+_" → 입력값만 표시로 변경, 미입력 상태면 기존 번호 유지 표시 (편집 중 구분은 배지 푸른 톤이 담당)
  - 플레이 모드 검증: 편집 중 "13"이 커서 없이 표시됨 확인(스크린샷), 콘솔 에러·경고 0건

### 🕒 [2026-07-21 12:55] - 번호 입력 자릿수 2자리 제한
- **변경 목적**: 트레이 번호 입력을 최대 2자리까지만 허용
- **수정/추가된 파일**:
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정)
- **세부 변경점**:
  - 편집 버퍼 자릿수 제한 3 → 2 (HandleEditInput의 숫자키 입력 조건)

---

## 📌 8단계: 양상추·피클 선반 묶음(5개) 운반

**사용자 지시 프롬프트 원문:**
> 양상추랑 피클들을 썰린 치즈처럼 옮길때는 5개씩 옮겨지고 가운데에 있는 재료보관함에서 꺼낼때만 1개씩 꺼내지게 해줘

**기술적 해결책 및 ADR 요약:**
- 썰린 치즈의 5개 운반 원리 분석: 가공대(IngredientProcessor)가 조각 5개를 부모 오브젝트 하나에 묶어 PickupableItem(UnitCount=5)으로 만들고, 재료통(IngredientBin)은 넣을 때 UnitCount만큼 채우되 꺼낼 때는 항상 1개씩 지급 — 이미 존재하는 "묶음 규약"을 재사용하기로 결정.
- 양상추·피클은 가공 없이 창고 선반 → 재료통으로 직행하므로, 선반에서 집는 순간 그 칸에서 최대 5개를 같은 규약의 묶음으로 합쳐주는 ShelfSlot.BundleOnTake를 신설 (묶음 대상 재료는 HashSet {양상추, 피클}으로 화이트리스트 관리).
- 꺼내는 순서는 "조준한 세로줄 먼저, 이어서 나머지 줄, 항상 높은 자리부터" — 아래 재고가 먼저 빠져 위 재고가 공중에 뜨는 배치를 구조적으로 방지. 묶음의 낱개 PickupableItem 컴포넌트는 제거해 묶음 루트만 유일한 조준/줍기 대상으로 유지.
- 플레이어 F 줍기(Player_ItemPickup)와 AI 직원 줍기(InteractionSystem.PickUp) 두 진입점 모두 같은 함수를 경유시켜 행위자 간 동작 일관성 확보. 재료통에서 꺼내기(TakeFrom)는 원래 1개씩이므로 변경 없음.

### 🕒 [2026-07-21 13:45] - 양상추·피클 선반 묶음(5개) 운반 구현
- **변경 목적**: 양상추·피클을 창고 선반에서 재료보관함으로 옮길 때 썰린 치즈처럼 5개씩 운반되게 하고, 재료보관함에서 꺼낼 때는 기존대로 1개씩 유지
- **수정/추가된 파일**:
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정 — BundleOnTake/TakeAsBundle 신설)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — F 줍기 시 묶음 경유)
  - [InteractionSystem.cs](file:///C:/mainproject/Assets/Scripts/InteractionSystem.cs) (수정 — AI 줍기 경로 동일 적용)
- **세부 변경점**:
  - ShelfSlot: 묶음 대상 재료(양상추·피클)를 선반에서 집으면 조준한 줄부터 높은 자리 순으로 최대 5개를 하나의 묶음 아이템(UnitCount≤5, IsStackable, OriginReturn 차단)으로 합침 — 가공 묶음과 동일한 세로 쌓기/바운드 정렬 방식
  - 재고가 1개뿐이면 묶지 않고 낱개 유지, 다른 재료(치즈 원물·생베이컨 등)는 기존 낱개 줍기 그대로 (회귀 확인)
  - 플레이 모드 검증: 양상추 선반 20→15·통 0→5·꺼내기 1개(재고 4), 피클 선반 18→13·통 0→5·꺼내기 1개(재고 4), 선반 잔여 재고 공중 부양 없음(스크린샷), 콘솔 에러·경고 0건

### 🕒 [2026-07-21 13:56] - 양상추·피클 선반 진열을 5개 묶음 단위로 재구성 (집는 순간 묶기 → 시작부터 묶음 배치)
- **변경 목적**: "집는 순간 묶기" 방식은 조준 시 맨 위 낱개 하나만 하이라이트되는 문제가 있어, 선반 배치 자체를 5개 묶음 스택으로 바꾸고 조준 시 묶음 전체가 발광하도록 개선 (사용자 피드백 반영)
- **수정/추가된 파일**:
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정 — BundleOnTake 제거, 시작 시 묶음 재편성 BuildInitialBundles/CreateBundle/AddBundleStock 신설)
  - [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정 — 묶음 조각 추가 AddUnit 신설)
  - [Player_ItemPickup.cs](file:///C:/mainproject/Assets/Scripts/Player_ItemPickup.cs) (수정 — BundleOnTake 호출 제거)
  - [InteractionSystem.cs](file:///C:/mainproject/Assets/Scripts/InteractionSystem.cs) (수정 — BundleOnTake 호출 제거)
- **세부 변경점**:
  - 게임 시작 시 양상추·피클 칸의 씬 낱개 배치를 세로줄 자리 기준 5개 묶음 스택(하나의 PickupableItem, UnitCount=5)으로 재편성 — 나머지는 마지막 묶음(예: 피클 18개 → 5·5·5·3)으로, 줄이 부족하면 위로 쌓음
  - 낱개 조각의 PickupableItem 컴포넌트를 제거해 조준 레이가 항상 묶음 루트로 해석 → 기존 하이라이터(자식 렌더러 전체 발광)가 자동으로 묶음 전체를 강조
  - 재고 집계(Count)·수용량(MaxCount)·택배 입고(AddStock)를 낱개 단위로 유지: 입고는 부분 묶음(5개 미만)부터 채우고 남으면 빈 자리에 새 묶음 생성
  - 묶음도 F 되돌려놓기 지원 (앵커 = 묶음 자리, 같은 줄 가장 낮은 빈 자리로 복귀) — 이전 방식의 "묶음은 반납 불가" 제약 해소
  - 플레이 모드 검증: 진열 8묶음(양상추 5×4, 피클 5·5·5·3), 조준→줄 맨 위 묶음 집기, 통 넣기 3개·꺼내기 1개, 되돌려놓기 10→15, 입고 7개 요청 시 수용량 한도 내 5개 입고 후 [5][5][5][5] 확인, 콘솔 에러·경고 0건
  - 디버깅 노트: 컴파일 직후 곧바로 플레이 진입하면 플레이 중 핫 리로드로 readonly 리스트 필드(자리표/점유물)가 초기화되는 에디터 전용 현상 확인 — 재현 시 플레이 재시작으로 해결

### 🕒 [2026-07-21 14:10] - 양상추·피클 묶음을 양파식 진열(낱개 하나 = 5개어치)로 재변경
- **변경 목적**: 5조각을 쌓아 올리는 진열 대신, 양파처럼 한 자리에 낱개 오브젝트 하나만 보이고 그 하나가 5개어치로 동작하도록 변경 (사용자 피드백: "사진의 양파처럼")
- **수정/추가된 파일**:
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정 — 5개마다 대표 낱개 하나만 남기는 재편성, 수량 기반 입고)
  - [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정 — AddUnit 제거, SetUnitCount 신설, DetachTopUnit에 수량형 묶음 폴백)
- **세부 변경점**:
  - 시작 시 양상추·피클 칸: 5개 단위로 대표 낱개 하나만 남기고(UnitCount=5) 나머지는 정리, 대표를 세로줄 바닥 자리에 순환 배치 — 한 자리 한 덩어리라 조준 시 그 덩어리 전체가 발광
  - PickupableItem.SetUnitCount: 시각 조각 리스트 없이 수량만 가진 묶음 지원 — 재료통 수납(조각 수만큼 채움)·꺼내기(1개씩)는 기존 규약 그대로
  - DetachTopUnit: 수량형 묶음이면 자기 복제로 1개어치를 분리 (조립대에 직접 올릴 때 5개가 통째로 소모되는 회귀 방지)
  - 버그 수정: AlignOnStack이 바운드 중심을 목표 자리(anchor) XZ로 이동시키지 않아 피클 두 묶음이 같은 좌표에 겹치던 문제 — 가공대 원본 코드는 "앵커에 이미 생성된 조각" 전용이었음을 진단하고 수평 이동 보정 추가
  - 플레이 모드 검증: 양상추 4자리×5(20/20)·피클 3자리 5개들이+위층 3개들이(18/20) 겹침 없음(스크린샷), 같은 줄 맨 위 묶음 우선 집기(5개들이 조준 시 위의 3개들이 잡힘), 통 넣기 +3·꺼내기 1개, 되돌려놓기 10→15, 입고 10 요청 시 한도 내 5개 입고, 콘솔 에러·경고 0건

### 🕒 [2026-07-21 14:15] - 선반 묶음을 "실물 5조각 스택"으로 최종 확정 (보이는 수 = 실제 수)
- **변경 목적**: 양파식(낱개 하나 = 5개어치)은 하나만 보이는데 재료통에 넣으면 5개가 되는 표리 불일치가 있어, 처음부터 5조각이 실물로 쌓여 보이고 그 스택이 통째로 한 묶음이 되도록 재변경 (사용자 피드백)
- **수정/추가된 파일**:
  - [ShelfSlot.cs](file:///C:/mainproject/Assets/Scripts/ShelfSlot.cs) (수정 — 실물 조각 묶음 재편성 CreateBundle/AddPieceToBundle 복원, 조각 수 기반 입고)
  - [PickupableItem.cs](file:///C:/mainproject/Assets/Scripts/PickupableItem.cs) (수정 — SetUnitCount·DetachTopUnit 복제 폴백 제거, AddUnit 복원)
- **세부 변경점**:
  - 시작 시 5개씩 잘라 실물 조각을 세로줄 자리에 쌓은 묶음(UnitCount=조각 수)으로 재편성 — 조준 시 스택 전체 발광, 부분 수납 후 남은 조각 수가 그대로 보임(WYSIWYG)
  - 앞서 수정한 AlignOnStack 수평 이동 보정 유지 (조각들이 배정된 줄 자리로 정확히 모임)
  - 검증 중 확인: ConsumeUnits의 조각 파괴는 Destroy 지연으로 같은 프레임엔 렌더러 수에 반영되지 않음 — 다음 프레임 정합 확인
  - 플레이 모드 검증: 양상추 4스택×5·피클 3스택 5+위층 3(스크린샷 — 조각이 눈에 보이게 쌓임), 통 부분 수납(공간 2 → 2개만 들어가고 3개 손에 남음), 반납 후 선반 13→15, 입고 2개가 부분 묶음 위에 조각으로 채워짐(3개들이 → 5개들이/조각5), 콘솔 에러·경고 0건

---

## 📌 9단계: 재료통(치즈) 줄당 10개 × 5줄 진열 + 앞줄 자동 보충

### 사용자 지시 프롬프트
> 지금 사진을 보면 치즈가 재료보관함에 25개씩 맨 앞에만 배치가 되는데 이걸 최대 10개씩 5줄로 배치가 되게 해줘 맨 앞줄에 있는 치즈 10개를 다쓰면 뒤에 있는 치즈들이 앞으로 자동으로 채워지게 해주고 다른것들은 일단 건들지 말고 이것만 해줘

### 기술적 해결책 및 ADR 요약
- 원인: 치즈 통의 직렬화 값 `_maxStackPerRow`가 25라서 25개 전량이 첫째 줄 한 스택에 쌓임. 또 줄 앵커(`ROW_LOCAL_OFFSETS`)가 4줄까지만 정의되어 있어 5줄 진열이 불가능했음.
- 해결: (1) IngredientBin의 줄 앵커를 칸 콜라이더 로컬 z 범위(-1.3~+0.3) 안에서 0.3 간격 5줄로 재배치, 내부 `_rows` 배열도 5칸으로 확장. (2) Maps 씬의 치즈 통(Bin_SlicedCheese)만 `_maxStackPerRow` 25→10, `_maxCount` 25→50(10개×5줄)으로 조정. 다른 재료통의 직렬화 값은 변경하지 않음.
- "앞줄 소진 시 뒤 줄 자동 당김"은 기존 `CompactRows()` 로직이 이미 담당하므로 신규 코드 없이 그대로 재사용 (DRY).

### 🕒 [2026-07-22 11:31] - 치즈 재료통 5줄 진열 및 앞줄 자동 보충
- **변경 목적**: 치즈가 재료보관함 맨 앞줄에만 25개 통째로 쌓이는 문제를 해소하고, 줄당 최대 10개 × 5줄로 분산 진열 + 앞줄 소진 시 뒤 줄 자동 전진 배치
- **수정/추가된 파일**:
  - [IngredientBin.cs](file:///C:/mainproject/Assets/Scripts/IngredientBin.cs) (수정 — 줄 앵커 4줄→5줄 확장, 간격 0.38→0.3 재배치)
  - [Maps.unity](file:///C:/mainproject/Assets/Scene/Maps.unity) (수정 — 치즈 통 _maxStackPerRow 25→10, _maxCount 25→50)
- **세부 변경점**:
  - `ROW_LOCAL_OFFSETS`를 5개 앵커(-1.1 / -0.8 / -0.5 / -0.2 / +0.1)로 확장하고 `_rows` 리스트 배열도 5칸으로 증설
  - 치즈 통만 줄당 개수 한도를 10으로 낮춰 11번째부터 다음 줄로 넘어가게 함 (다른 통은 기존 값 25 유지)
  - 앞줄 소진 시 자동 보충은 기존 `RemoveTopStockVisual()` → `CompactRows()` 경로가 그대로 처리 (신규 로직 없음)
  - 참고: 현재 Unity 에디터는 구버전 클론(C:\mainproject_test, 커밋 b4c93701)을 열고 있어 본 변경이 즉시 보이지 않음 — mainproject 커밋 후 test 클론에서 pull 필요

---

## 📌 10단계: VLA 전환 PRD의 본 저장소 개정판(ai_prd.md) 작성

### 사용자 지시 프롬프트
> @"C:\mainproject_test\prd.md" 지금 이 prd 내용을 우리 프로젝트의 구성을 보고 내용을 수정해서 ai_prd.md 파일로 만들어줘

### 기술적 해결책 및 ADR 요약
- mainproject_test의 VLA 전환 PRD(v1.1)를 본 저장소(mainproject)의 실제 코드 구성 조사 결과에 맞춰 개정한 ai_prd.md(v1.2)를 프로젝트 루트에 신규 작성.
- 조사로 확정한 핵심 차이: ① 원문의 "별도 프로젝트" = 본 저장소(AIActor/AI_Movement/AIExecutor/AICameraRig 기이식 확인), ② AiCommandBridge(VLM 브리지)는 test 클론에만 존재 → 이식을 선행 작업(M0)으로 신설, ③ 상호작용 키는 F로 통일되어 있어 a3 채널을 F 단일 매핑으로 확정(미결 사항 2번 해소), ④ Maps.unity에 Table_01~06은 있으나 랜드마크 소품 6종은 미배치 → M0 선행 작업으로 명시.
- 텔레옵 레코더(FR-1)와 추론 클라이언트(FR-5)는 AI_Movement의 기존 공개 API(SetMoveInput/RotateBy)와 디버그 키보드 경로를 재사용하도록 명세하여 학습·추론 제어 경로를 일치시킴 (DRY).

### 🕒 [2026-07-22 13:00] - VLA 전환 PRD 개정판(ai_prd.md) 신규 작성
- **변경 목적**: mainproject_test에 있던 VLA 전환 PRD를 본 저장소의 실제 구성(스크립트·씬·키 매핑)에 맞게 수정한 문서 필요
- **수정/추가된 파일**:
  - [ai_prd.md](file:///C:/mainproject/ai_prd.md) (신규 — VLA 기반 AI 서빙 직원 PRD v1.2)
- **세부 변경점**:
  - §1 배경에 본 저장소의 AI 스택 이식 현황표 추가 (AiCommandBridge 부재 명시)
  - §3 게임 규칙을 실제 구현 컴포넌트(TrayOrderTag/MonitorOrderDisplay/CustomerStatusUI/Seat 등)와 매핑
  - §4.2~4.3 관측·행동 명세에 본 저장소 소스(AICameraRig, AI_Movement API, F키) 명시
  - §6 마일스톤에 M0(선행 작업) 신설, §9 미결 사항 1·2번 해소 처리 및 6번(스크립트 폴더 위치) 신규 추가
  - §10 선행 작업 신설: AiCommandBridge 이식, 랜드마크 소품 배치, 클론 동기화 정리
  - 원문 하단의 "[보존] 에셋 자동 배치 유틸리티" 구 PRD는 본 저장소 prd.md에 이미 동일 내용이 있어 ai_prd.md에서는 제외

---

## 📌 12단계: AI 스택 전면 확정 및 ai_prd.md v1.4 전면 개정

### 사용자 지시 프롬프트
> (다수 턴에 걸친 모델 선정·아키텍처 협의 후) 지금까지 말한걸 그럼 반영해줘

### 기술적 해결책 및 ADR 요약
- 모델 스택 확정: VLA=X-VLA 0.9B(lerobot/xvla-base, Apache 2.0) / VLM=Qwen3-VL-8B-Instruct BF16(Apache 2.0) / STT=Whisper large-v3-turbo int8_float16(MIT), 검증 GPU=RunPod A40 48GB. NVIDIA 무료 API는 프로덕션 금지 약관으로 계획에서 제거하고 처음부터 자가 호스팅 단일 라인 채택. 탈락 사유 기록: SmolVLA(가중치 라이선스 미명시), Pi0(gemma 상속), GR00T(NVIDIA 약관). 예비 VLA=WALL-OSS-0.5.
- 관측·행동 스키마 확정: 상태 4차원(전후·좌우 속도, yaw rate, 손 점유) — prev_action 채널은 비동기 청킹에서의 학습-추론 정의 불일치·언더플로 재개 OOD·copycat 편향 문제로 제거. 행동 4채널 + Unity 전용 X-VLA 커스텀 action mode(MSE 3채널 + interact BCE, max_action_dim=20 패딩). 청크는 공식 기본 32 유지, Unity 소비량은 p99 실측 후 확정.
- 관측 순수성 원칙: 절대 위치·yaw·Transform·월드 좌표·정답 ID·NavMesh 완전 차단(금지 기준=출처). Qwen 시각 힌트는 카메라 유래 언어(left/center/right/not_visible)로만 전달, 생성 프레임 귀속·재사용 금지, 힌트 어휘를 처음부터 학습 데이터에 포함(레코더에 자동 어노테이션 추가). 좌표 oracle은 개발 진단 전용(인지 vs 제어 실패 격리). 기존 방안 A/B 구조는 "단일 경로 + 성능 미달 대응 사다리 6칸"으로 대체.
- 4관점 교차 검수 워크플로(수치·모순·ML파이프라인·게이트, 지적 28건 중 반박 검증 통과 11건)를 반영해 게이트 10종에 측정 규격 신설: 도달 판정(반경 1.2m·타임아웃·n≥100), 홀드아웃 정의(미학습 번호×외형×좌석 조합), 서브태스크 화이트리스트, STT 숫자 정규화 평가셋, 청크 staleness 임계값·타임스탬프 계측, 장애 주입 프로토콜 5종, vLLM gpu_memory_utilization 0.58~0.60 시작·모델 로드 순서 규정.
- 문서 작성 후 2차 검증 워크플로에서 발견된 내부 모순 3건 즉시 수정: §8 사다리 4번(확장 파인튜닝 방향), 9M/1% 튜닝 수치와 전체 학습 레시피 불일치, WALL-OSS-0.5 버전 표기 명확화.

### 🕒 [2026-07-22 16:38] - ai_prd.md v1.4 전면 개정 (스택 확정·스키마·게이트 규격)
- **변경 목적**: 모델 선정(라이선스 검증 포함)·관측/행동 스키마·비동기 구조·게이트 측정 규격까지 다수 턴에 걸쳐 확정된 사항을 단일 문서로 동결
- **수정/추가된 파일**:
  - [ai_prd.md](file:///C:/mainproject/ai_prd.md) (수정 — v1.3 → v1.4 전면 개정)
- **세부 변경점**:
  - §4 아키텍처 전면 교체: 3계층(STT/VLM/VLA)+Unity, 모델 스택 표(라이선스 확인 방법 병기), 관측 4차원·행동 4채널·커스텀 action mode, 금지 정보, 비동기 구조, 시각 힌트 규약, oracle, vLLM 운영 규정
  - §6 구현·검증 순서 8+1단계로 개편(ACT 진단 기준선 포함), §7 게이트 10종+측정 규격 표 신설
  - §8 성능 미달 대응 사다리 신설(방안 B 폐지 대체), §9 최적화 7단계+Qwen QLoRA 카드
  - §12 라이선스·출시 의무 표 갱신(NVIDIA API 제거 확인 항목 포함), §13 선행 작업(배지 빌보드 AI 카메라 수정 유지)
  - 검증 워크플로 2회(스펙 검수 32에이전트, 문서 정합 점검 2에이전트) 결과 반영

---

## 📌 13단계: 코드 대조 검토 반영 — ai_prd.md v1.5 (구현 차단 요소 해소)

### 사용자 지시 프롬프트
> (외부 코드 대조 검토 제시 후) 이렇다는데? → 1. 번호일치 넣음 2. 시각 힌트 정답은 모든 텔레옵 프레임에 메타데이터로 저장한다. X-VLA 학습 시 hint dropout을 적용하여 정답 힌트 조건과 VISUAL_HINT=unavailable 조건을 모두 학습한다. 기본 출시 경로는 unavailable을 사용하며, 서빙 게이트 미달 시 §8 성능 대응 카드로 런타임 Qwen 힌트 생성을 활성화한다.

### 기술적 해결책 및 ADR 요약
- 외부 검토의 코드 지적을 실제 소스와 전건 대조 검증: AI_Movement F키가 줍기/배치만 호출하고 서빙(ServingTray.TryServeFrom)은 플레이어 경로에만 연결된 것, TryServeFrom이 번호 확인 없이 음식 구성+최근접으로 판정하는 것, _serveRange=2.5m와 문서 1.2m 불일치, ServeMode/DatasetCapture(팀원 신규 추가)가 5Hz 화면 캡처기라 VLA 레코더로 부적합한 것 모두 사실로 확인.
- 팀 결정 2건 반영: ① 게임 서빙 성공 조건에 TrayOrderTag 번호 == 주문 번호 대조 추가(0단계 게임 로직 변경으로 편입) ② 시각 힌트를 hint dropout 설계로 재편 — 전 프레임 메타데이터 라벨 + 힌트/unavailable 양쪽 조건 학습 + 기본 경로 unavailable + 게이트 미달 시 재학습 없이 런타임 힌트 활성화(§8 카드). not_visible(안 보임)과 unavailable(힌트 없음)을 별도 토큰으로 구분.
- 추가 반영: a3 interact 통합 진입점(빈손=줍기/트레이=서빙/아이템=배치 + 상승 에지·쿨다운) 신설 명세, 레거시 AIExecutor 격리 규칙(데모 전용·VLA 씬 비활성·fallback 금지·게이트에서 활성 경로 검사), 행동 단위·10Hz 제어 시계·ZOH·BCE pos_weight 명세, 평가 규격 보강(에피소드 단위 분리·홀드아웃 녹화 전 확정·95% CI·성공=게임 판정 기준), 음성/모니터 번호 우선순위 정책, 출시 NFR(§14: TLS·포트 비노출·요청 제한·데이터 보존·버전 고정·스모크 테스트), Apache 2.0 의무 문구 정정. 문서 상태를 "조건부 승인안 — 1단계(규격 고정) 완료 후 구현 착수"로 조정.

### 🕒 [2026-07-22 17:00] - ai_prd.md v1.5 개정 (코드 대조 검토·팀 결정 2건 반영)
- **변경 목적**: v1.4가 실제 코드와 어긋나던 제어 흐름(서빙 진입점·번호 판정·레거시 경로)을 해소하고 hint dropout 설계·평가 규격·출시 NFR을 확정
- **수정/추가된 파일**:
  - [ai_prd.md](file:///C:/mainproject/ai_prd.md) (수정 — v1.4 → v1.5)
- **세부 변경점**:
  - §4.4: interact 통합 진입점·래치/쿨다운·행동 단위·10Hz 틱·ZOH·pos_weight 명세 추가
  - §4.5: 레거시 AIExecutor 격리 규칙 신설
  - §4.7: hint dropout 설계로 전면 개정 (unavailable 토큰·동기화 계약을 활성화 카드로 이동)
  - §4.9: 음성/모니터 번호 우선순위 정책(제안 기본값) 추가
  - FR-1: VLA 전용 레코더 신규 구현 명시(DatasetCapture 재사용 불가), FR-6: 번호 일치 성공 판정·2.5m 기준
  - §7: 도달 1.2m=접근 게이트(게임 2.5m와 별개) 명시, 홀드아웃 에피소드 단위 분리·녹화 전 확정·95% CI, 금지 정보 게이트에 활성 경로 검사
  - §8: 사다리 2번을 런타임 힌트 활성화 카드로 교체, §12: Apache 2.0 문구 정정
  - §13: 선행 작업에 번호 일치 게임 로직 변경·통합 진입점·AIExecutor 격리 추가, §14 출시 NFR 신설, §15 미결에 우선순위 정책·dropout 비율 추가

---

## 📌 11단계: 서빙 탐색 방식을 배지 단일 근거로 확정 (랜드마크 미채택)

### 사용자 지시 프롬프트
> 근데 우리는 테이블에 번호를 지정해서 그걸 찾아가게 하려는게 아니라 손님이 테이블에 앉으면 손님 머리위에 주문 번호가 떠서 그걸 보고 찾아가게 하고 싶은건데 이 방식으로 수정해줘

### 기술적 해결책 및 ADR 요약
- 서빙 대상 식별의 시각 근거를 손님 머리 위 배지(CustomerStatusUI)의 주문 번호 하나로 통일. 테이블 번호 부여·랜드마크 소품 배치는 미채택으로 확정하고 PRD(ai_prd.md)를 v1.3으로 개정.
- 방안 B(폴백)를 "테이블 지시" 방식에서 "목표 좌표 주입" 방식으로 재정의: 상태 벡터에 목표 상대 좌표(dx, dz) 2채널을 처음부터 포함하되 방안 A 서빙 과제에서는 0으로 채워 배지 시각 탐색을 강제하고, 폴백 전환 시에만 정답 손님 좌표를 주입 — 전환 시 아키텍처 변경 없이 녹화분 재라벨링으로 재사용 가능(매몰 비용 = 재파인튜닝 1회).
- 과제 1(M3)은 테이블 내비게이션 대신 고정 지점 이동("go to the serving counter" 등)으로 변경 — 도메인 갭 검증이라는 파일럿 목적은 유지.
- 코드 조사 중 발견한 제약을 선행 작업(M0)에 반영: CustomerStatusUI의 배지 빌보드가 Camera.main 기준 1회 캐싱이라 AI 관측 카메라에서는 배지가 정면으로 보이지 않을 수 있음 → AI 카메라 기준 빌보드 수정 + 원거리 가독성 점검을 M0 게이트로 승격.

### 🕒 [2026-07-22 13:10] - ai_prd.md v1.3 개정 (배지 기반 탐색 확정)
- **변경 목적**: 테이블 번호/랜드마크로 찾아가는 방식이 아니라, 착석한 손님 머리 위 주문 번호 배지를 보고 찾아가는 방식으로 PRD 정합화
- **수정/추가된 파일**:
  - [ai_prd.md](file:///C:/mainproject/ai_prd.md) (수정 — v1.2 → v1.3)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 10단계 Changelog 기록 시각 오기 21:35 → 13:00 정정)
- **세부 변경점**:
  - §3: 랜드마크 소품 전제를 미채택 처리하고 배지 단일 근거 원칙 명시
  - §4.2: 상태 벡터에 목표 상대 좌표(dx, dz) 2채널 추가 (방안 A는 0 고정, 방안 B는 주입)
  - FR-1: 레코더가 목표 후보 좌표를 항상 기록해 방안 A/B 데이터셋을 동일 녹화분에서 생성하도록 명세
  - FR-6: "배지 탐색 서빙"을 채택된 기본 방식으로 명시, 배지 관측 정비를 전제 조건으로 연결
  - FR-7: 방안 B를 상위층 대조(VLM 시각 대조 또는 엔진 상태 조회) + 목표 좌표 주입 이동으로 재정의
  - §6: M0 게이트에 배지 판독 확인 추가, M3 과제를 고정 지점 이동으로 변경, M7·전환 비용 문구 갱신
  - §7·§9·§10: 배지 판독 리스크 격상, 미결 사항 7번(대조 수단 선택) 추가, 선행 작업 2번을 랜드마크 배치→배지 관측 정비(빌보드 수정·가독성 점검)로 교체

---

## 📌 12단계: 0단계 선행 작업 착수 — 배지 빌보드 멀티 카메라 수정 및 판독성 실측

### 사용자 지시 프롬프트
> 그럼 이제 뭐부터 해야할까 → a부터 하자 씬 AI_Maps에서 진행해줘 → 일단 해줘

### 기술적 해결책 및 ADR 요약
- 진단: AI_Maps 씬에는 Main Camera(tag=MainCamera)와 AICamera(Untagged, AI 관측용) 두 대가 공존하는데, CustomerStatusUI가 Camera.main을 Start에서 1회 캐싱해 그 방향으로만 배지를 회전 → AI 관측 프레임에서 배지가 비스듬히 찍힘 (ai_prd.md §13-1 문제 재현 확인).
- 해결: 빌트인 파이프라인의 Camera.onPreCull 정적 이벤트 구독으로 교체 — 각 카메라의 렌더링(컬링) 직전에 해당 카메라 기준으로 캔버스를 회전시키는 멀티 카메라 표준 빌보드 패턴. Main Camera·AICamera·씬뷰가 각자 정면으로 보게 되어 특정 카메라 참조·씬별 분기 없이 플레이어 씬(Maps)과 코드 공유. OnEnable/OnDisable에서 구독/해제로 파괴된 인스턴스 호출 방지, Game/SceneView 타입 외 카메라(프리뷰 등)는 제외.
- 판독성 실측(AICamera, 512px 다운샘플): 정면·45도 측면 모두 배지 정면 표시 확인(빌보드 수정 검증 통과). 숫자 판독은 8m 가능 / 12m 경계 / 19.4m(홀 반대편) 불가 — 학습 해상도 후보(§15-4) 결정과 배지 크기·대비 상향(§10 리스크 대응) 논의의 입력 데이터로 보고.

### 🕒 [2026-07-23 15:59] - CustomerStatusUI 배지 빌보드 멀티 카메라 수정 (0단계 선행 작업 1번)
- **변경 목적**: AI 관측 카메라(AICamera)에서 손님 배지가 비스듬히 찍히는 문제 해결 — 배지는 서빙 탐색의 유일한 시각 근거이므로 VLA 학습 데이터 품질에 직결 (ai_prd.md §13-1)
- **수정/추가된 파일**:
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정)
- **세부 변경점**:
  - Start의 Camera.main 1회 캐싱 및 _mainCamera 필드 제거
  - LateUpdate 단일 카메라 빌보드 → Camera.onPreCull 구독 기반 카메라별 빌보드(OrientToCamera)로 교체
  - OnEnable/OnDisable 구독·해제 추가, Game/SceneView 카메라 타입만 처리
  - 플레이 모드 검증: 정면 5m·대각 45도·원거리 19.4m에서 AICamera 프레임 캡처로 배지 정면 표시 확인, 컴파일 에러·콘솔 에러 0건
  - 판독성 실측 결과(512px): 8m 판독 가능 / 12m 경계 / 19.4m 불가 → 카메라 해상도(§15-4)·배지 크기 상향 논의 필요

### 🕒 [2026-07-23 16:10] - 0단계 선행 작업 2~4번: 서빙 번호 일치·interact 통합 진입점·AIExecutor 격리 표기
- **변경 목적**: ai_prd.md §13 선행 작업 잔여 3건 이행 — 서빙 성공 판정에 번호 대조 추가(팀 결정 §13-2), VLA a3 채널·디버그 F키·텔레옵 레코더가 공유할 상호작용 단일 진입점 신설(§4.4), 레거시 경로 격리 표기(§4.5)
- **수정/추가된 파일**:
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정)
  - [AI_Movement.cs](file:///C:/mainproject/Assets/Scripts/AI_Movement.cs) (수정)
  - [ActionResult.cs](file:///C:/mainproject/Assets/Scripts/ActionResult.cs) (수정)
  - [AIExecutor.cs](file:///C:/mainproject/Assets/Scripts/AIExecutor.cs) (수정 — 주석만)
- **세부 변경점**:
  - ServingTray.TryServeFrom: 손님 매칭 조건에 TrayOrderTag.Number == Customer.CurrentOrder.Number 대조 추가. 태그 없는 트레이는 검사 생략(ServeMode 회귀 방지 — TryServeFrom 호출자는 플레이어 F키와 InteractionSystem.Serve뿐임을 확인), 번호 미배정(NUMBER_NONE)은 불일치 처리. 오답 서빙 메시지에 트레이/손님 번호 병기
  - AI_Movement.TryInteract 신설: 빈손→TryPickup / 서빙 트레이→TryServeFrom(AIActor) / 일반 아이템→TryPlace 분기 + 발화 후 쿨다운(직렬화 0.3초) 내장. HandleDebugInput의 F키를 TryInteract 경유로 교체(학습-추론 경로 일치). ActionResult에 REASON_COOLDOWN 상수 추가
  - AIExecutor: 클래스 주석에 레거시 데모 전용·VLA 평가 씬/출시 빌드 비활성 대상·fallback 금지 명시 (씬 컴포넌트 비활성화는 VLA 평가 씬 분리 시점에 적용 예정)
  - 검증: 컴파일·콘솔 에러 0건. 플레이 모드 스모크 — 빈손 발화 not_found, 즉시 재발화 cooldown, 트레이 보유 발화 시 TryServeFrom 위임·신규 실패 메시지(no_customer, 품목+번호 기준) 확인. 번호 불일치 오답 서빙의 엔드투엔드 검증(조리 음식 필요)은 FR-6 파이프라인 테스트에서 수행 예정
- **팀 공지 필요**: 번호 일치 규칙은 플레이어 서빙에도 적용됨 — 트레이 번호 미지정 시 서빙 불가로 게임 난이도 상승

---

## 📌 13단계: 1단계 규격 고정 문서 초안 작성

### 사용자 지시 프롬프트
> (0단계 완료 보고 후) 하자 — 1단계 규격 고정 문서 작성 진행

### 기술적 해결책 및 ADR 요약
- 지연 실측(트랙 B 스모크)과 배지 크기 결정이 미완이라 완전 동결이 불가능하므로, 규격 문서를 ✅확정/🟡제안/🔴TBD 3단계 표기로 구조화한 v0.1 초안(vla_spec.md)으로 작성 — 팀 리뷰의 단일 기준 문서 역할.
- 수치 제안: 상태 속도 정규화 기준 3.5m/s(_moveSpeed 동일값), yaw 최대 각속도 180°/s(행동·상태 공용 기준), 리플레이 허용 오차 위치 0.15m·yaw 5°, hint dropout 50/50, 서브태스크 화이트리스트 동사 집합 {serve, go to, pick up, wait} 초안.
- 0단계 구현 결과를 규격에 반영: interact 상승 에지+쿨다운 0.3초(TryInteract 내장), 서빙 성공 판정 = 구성 일치+번호 일치+2.5m (구현 완료 상태 기준).
- 동결 차단 항목 6건과 각각의 해소 경로를 §6에 명시 — 1·2번(해상도·k/staleness)은 측정 대기, 3~6번은 팀 리뷰 대상.

### 🕒 [2026-07-24 11:21] - vla_spec.md v0.1 초안 신규 작성
- **변경 목적**: ai_prd.md §6 1단계 "규격 고정"의 산출물 초안 — 관측·행동·제어 시계·화이트리스트·힌트·판정 규격을 단일 문서로 취합
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (신규)
- **세부 변경점**:
  - §1 관측: 4차원 상태 벡터의 계산식·좌표계·정규화 정의, 카메라 해상도 동결 절차(배지 결정→재실측→최소 해상도 채택) 명시
  - §2 행동: 4채널 스케일·10Hz 틱·ZOH·청크 32 정리, interact 발화 규약을 구현 완료 상태로 기록
  - §3~4: 서브태스크 화이트리스트 초안, 힌트 규약 요약
  - §5: 도달/서빙 성공/리플레이 판정 규격 (서빙 성공에 번호 일치 반영)
  - §6: 동결 차단 항목 6건과 해소 경로 — v1.0 동결 조건 정의

### 🕒 [2026-07-24 11:38] - 배지 크기 × 거리 판독성 실험 (코드 무변경 — 런타임 실측)
- **변경 목적**: 카메라 해상도(§15-4) 동결의 선행 결정인 배지 크기 상향 여부에 대한 팀 결정용 실측 데이터 확보
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §1.1에 판독성 매트릭스·배지 확대 선택지 A/B/C 추가)
- **세부 변경점**:
  - 방법: AI_Maps 플레이 모드에서 CustomerStatusUI 캔버스 localScale을 ×1.0/×1.5/×2.0으로 런타임 변경, AI를 12m/19.4m 지점에 배치해 AICamera 512px 프레임 캡처 (소스 코드 무변경)
  - 결과: ×1.0은 8m, ×2.0은 12m부터 숫자 판독 가능. ×2.0에서도 19.4m은 경계~불가. 배지 존재·위치는 전 구성에서 19.4m 식별 가능 → 원거리 접근+근거리 대조의 2단계 행동 성립
  - 실험 중 발견: 에디터에 ServeMode 씬이 열려 있어 AI_Maps 재로드 후 진행. AI 캐릭터가 디버그 입력 잔류로 표류하는 현상 → DebugControlSuppressed=true로 차단하고 측정 (레코더 구현 시 참고)
  - 제안: 판독 요구 거리 12m 기준 배지 ×2.0 + 해상도 512px 조합. 확대 방식은 선택지 A(전역)/B(AI 카메라 한정)/C(폰트 비율) 중 팀 결정

### 🕒 [2026-07-24 11:47] - 배지 관측 확대 B안 구현 (AI 관측 카메라 한정 ×2.0)
- **변경 목적**: 판독성 실험 결과에 따른 팀 결정(B안) 이행 — 플레이어 화면은 그대로 두고 AI 관측 프레임에서만 배지를 확대해 512px 관측 기준 12m 판독 확보
- **수정/추가된 파일**:
  - [AICameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/AICameraRig.cs) (수정 — ObservationCamera 정적 등록 Awake/OnDestroy 추가)
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정 — _aiObservationScale 필드, onPreCull 빌보드 콜백에서 관측 카메라 렌더 시에만 캔버스 스케일 ×2 적용)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §1.1 B안 채택·구현 완료 반영, 해상도 512px 제안으로 상태 격상, §6 차단 항목 1번 해소)
- **세부 변경점**:
  - 매 렌더 GetComponent 탐색을 피하기 위해 AICameraRig가 자신의 Camera를 정적 프로퍼티로 등록 (씬당 1대 전제, OnDestroy 시 자기 것일 때만 해제)
  - CustomerStatusUI.OrientToCamera: 렌더링 카메라가 ObservationCamera면 기본 스케일×배율, 아니면 기본 스케일 — onPreCull이 카메라별 렌더 직전에 호출되므로 카메라 간 간섭 없음
  - 검증: 동일 시점 비교 캡처 — AICamera 렌더 512px에서 12m 배지 숫자 판독, Main Camera 렌더는 기본 크기 유지(플레이어 화면 불변). 컴파일·콘솔 에러 0건
  - 참고: Main Camera에 CameraRig가 붙어 있어 포즈 고정 검증 시 임시 비활성 사용 (플레이 모드 한정, 씬 무변경)

---

## 📌 14단계: 텔레옵 레코더 골격 구현 (FR-1 착수)

### 사용자 지시 프롬프트
> 레코더 골격부터 하자 근데 팀원이 지금 servemode 신에서 작업중이라 나랑 같이 작업했을때 혹시 같은 부분이 생기면 깃허브 올릴때 오류가 생길수도 있으니까 그거 생각해서 잘해줘 지금 팀원은 그 servemode 씬에서 데이터 학습하는거 만들고 있어

### 기술적 해결책 및 ADR 요약
- 충돌 회피 설계: 신규 폴더 Assets/Scripts/VLA/에 새 파일만 생성, ServeMode 씬·Assets/Scripts/ServeMode/*는 무접촉. 기존 파일 수정은 AI_Movement에 읽기 전용 getter 2개 추가뿐. 씬 배치는 AI_Maps.unity 한정(팀 규칙 6-5의 1씬 1작업자 준수 — ServeMode와 별개 파일이라 병합 충돌 없음).
- 라벨 정렬 규약: 레코드 t = (obs_t, action_t), action_t는 [t, t+1) 구간의 조작 — 틱마다 "직전 레코드 행동 확정 → 새 관측 캡처" 순서. 마지막 관측(행동 미확정)은 폐기.
- 행동 라벨 소스: a0/a1은 SetMoveInput 명령 스냅샷([-1,1] 규약 그대로), a2는 실측 yaw rate 정규화(추론의 RotateBy(a2×180°/s×0.1s)와 정확히 호환), a3는 구간 내 TryInteract 발화 여부 — 통합 진입점(§4.4) 경유로 학습-추론 경로 일치.
- 산출물은 Assets 밖 TeleopData/(gitignore 등록)로 저장 — 대량 JPG의 유니티 임포트·저장소 오염 방지. 프레임 캡처는 관측 카메라 수동 Render() — onPreCull이 발화되므로 B안 배지 확대가 관측에 그대로 반영됨.

### 🕒 [2026-07-24 13:50] - TeleopRecorder 골격 구현·씬 배치·엔드투엔드 검증
- **변경 목적**: FR-1 텔레옵 레코더의 10Hz 기록 파이프라인 골격 확보 (규격 동결 전 착수 가능한 범위)
- **수정/추가된 파일**:
  - [TeleopRecorder.cs](file:///C:/mainproject/Assets/Scripts/VLA/TeleopRecorder.cs) (신규 — Assets/Scripts/VLA/ 폴더 신설)
  - [AI_Movement.cs](file:///C:/mainproject/Assets/Scripts/AI_Movement.cs) (수정 — CurrentMoveInput·LastInteractTime 읽기 전용 getter 추가)
  - [AI_Maps.unity](file:///C:/mainproject/Assets/Scene/AI_Maps.unity) (수정 — TeleopRecorder 오브젝트 배치·배선)
  - [.gitignore](file:///C:/mainproject/.gitignore) (수정 — /TeleopData/ 제외 추가)
- **세부 변경점**:
  - 10Hz 고정 틱 루프(렌더 FPS 분리, 밀린 틱은 결손 집계 후 재동기화), R키 에피소드 시작/종료 토글
  - 관측: 512×288 JPG(재사용 RT/텍스처 버퍼), 4차원 상태(로컬 속도 투영·yaw rate·손 점유, vla_spec §1.2 정규화)
  - 저장: episode_시각/frames/*.jpg + data.jsonl(JsonUtility 라인 직렬화) + meta.json(규격 스냅샷·결손 수·힌트 어노테이션 TODO)
  - 검증: 플레이 모드에서 API 조작(전진 26초+interact 1회) 녹화 → 262틱·결손 3, 상태 속도 램프(0→0.22→1.0) 물리 정합, interact 틱 action=[0,0,0,1] 확인, 프레임 JPG 내용 정상
  - 남은 TODO: 시각 힌트 자동 어노테이션(§4.7), 장시간 녹화용 스트리밍 쓰기, a0/a1 틱 내 입력 변화 반영

---

## 📌 15단계: 2단계 배관 검증 준비 — X-VLA 추론 서버·Unity 추론 클라이언트 골격

### 사용자 지시 프롬프트
> 지금 이상태에서 학습하기 전 ai 모델 넣어서 테스트 가능한건가? → 그래 그 순서로 하자 (① 서버 스크립트+#2619 확인 → ② Unity 클라이언트 골격)

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **#2619 조사 확정**: LeRobot 공식 비동기 서버의 SUPPORTED_POLICIES(act/smolvla/diffusion/tdmpc/vqbet/pi0/pi05/groot)에 xvla 미포함을 현행 소스에서 직접 확인(이슈는 해결 없이 폐쇄) → PRD §4.6의 폴백인 **자체 WebSocket/FastAPI 어댑터 경로로 확정**.
- 서버(vla_server/serve_xvla.py): XVLAPolicy 로드(버전별 임포트 경로 폴백) → 관측 JSON(JPG b64+4차원 상태+지시문) 수신 → config.input_features 기반 관측 딕셔너리 조립(상태는 max_state_dim 제로 패딩) → 스레드 실행자 추론 → 앞 4차원만 잘라 청크 응답. capture_time을 클라이언트 시계 그대로 반사해 staleness 판정 근거로 제공(§4.6 계측 규약).
- 클라이언트(VlaInferenceClient.cs): Active/Next 이중 버퍼 + 10Hz 소비 + 잔여 임계값 기반 보충 요청(in-flight 1건) + 스왑 시 경과 틱 스킵(staleness) + 언더플로 정지·집계 + a3 상승 에지→TryInteract + RTT/버퍼/언더플로 주기 로그. 수신은 백그라운드 Task→ConcurrentQueue→메인 스레드 소비로 메인 스레드 서버 대기 0 보장(§7 게이트).
- 관측 캡처를 ObservationFrameCapture 공용 헬퍼로 추출(DRY) — 레코더와 추론이 픽셀 단위 동일 관측 경로 공유.
- 프로토콜의 actions를 평탄화 배열(actions_flat+chunk_len+action_dim)로 정의 — Unity JsonUtility의 중첩 배열 미지원 제약 대응.
- 환경 확인: 로컬 RTX 5060 Laptop 8GB — X-VLA 0.9B 단독 배관 검증은 RunPod 없이 로컬 가능 판정.

### 🕒 [2026-07-24 14:09] - vla_server + VlaInferenceClient 골격 구현·씬 배치
- **변경 목적**: 파인튜닝 전 X-VLA 기본 체크포인트로 2단계 비동기 왕복 검증(배관)을 수행할 수 있는 최소 구성 확보
- **수정/추가된 파일**:
  - [serve_xvla.py](file:///C:/mainproject/vla_server/serve_xvla.py) (신규 — vla_server/ 폴더 신설)
  - [requirements.txt](file:///C:/mainproject/vla_server/requirements.txt) (신규)
  - [README.md](file:///C:/mainproject/vla_server/README.md) (신규 — 셋업·프로토콜·기대치 문서)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (신규)
  - [ObservationFrameCapture.cs](file:///C:/mainproject/Assets/Scripts/VLA/ObservationFrameCapture.cs) (신규 — 캡처 공용 헬퍼)
  - [TeleopRecorder.cs](file:///C:/mainproject/Assets/Scripts/VLA/TeleopRecorder.cs) (수정 — 캡처 로직을 공용 헬퍼로 교체)
  - [AI_Maps.unity](file:///C:/mainproject/Assets/Scene/AI_Maps.unity) (수정 — VlaInferenceClient 오브젝트 배치·배선)
- **세부 변경점**: 위 ADR 참조. 컴파일·콘솔 에러 0건. 충돌 회피 원칙 유지(ServeMode 무접촉, 신규 폴더 중심)
- **미실행**: 서버 실제 기동은 lerobot/torch 설치(수 GB) 승인 대기 — 팀 룰 2.2

### 🕒 [2026-07-24 15:30] - 2단계 비동기 왕복 검증(배관) 로컬 성공 — X-VLA 기본 체크포인트 실구동
- **변경 목적**: 파인튜닝 전 배관 검증 — 관측 전송→추론→청크 수신→이중 버퍼 소비의 전 구간이 끊김 없이 도는지 확인 (ai_prd.md §6 2단계)
- **수정/추가된 파일**:
  - [serve_xvla.py](file:///C:/mainproject/vla_server/serve_xvla.py) (수정 — 수동 텐서 조립을 lerobot 공식 전·후처리 파이프라인(make_pre_post_processors)으로 교체: 토큰화(observation.language.tokens)·ImageNet 정규화·도메인 ID·비정규화가 공식 경로로 처리됨. bf16 강제 캐스팅 제거(전처리기 출력 dtype과 일치), config.input_features 형상 기반 리사이즈·패딩)
- **세부 변경점 (환경·실측)**:
  - 로컬 환경: conda env `vla`(Python 3.11) + torch 2.10.0+cu128(RTX 5060 인식) + lerobot 0.4.4 + transformers. 주의: lerobot 설치가 torch를 CPU판으로 덮어써 cu128판 재설치로 복구함(재현 시 참고)
  - xvla-base 실측 규격: 카메라 3개(256²×2, 224²×1) + 상태 8차원 + Florence-2 백본, 체크포인트 3.5GB(fp32)
  - 왕복 실측(로컬 RTX 5060, fp32): RTT ~900ms, 관측 요청 ~1.3초 간격, 워밍업 후 신규 언더플로 0틱(이중 버퍼 정상), staleness 스킵 정상 동작(청크당 ~9틱 — RTT 0.9초에 상응), 기본 체크포인트의 무의미 행동으로 캐릭터 실구동 확인(기대치 부합)
  - 판정: 2단계 배관 검증 통과(로컬). p99 지연·k·staleness 임계값 동결은 실제 타깃(RunPod A40, 3종 동거)에서 재측정 필요 — 로컬 900ms는 참고치일 뿐 목표 지연이 아님

---

## 📌 16단계: 데이터 증강·표본 설계 검토 → vla_spec v0.2 규격 정정

### 사용자 지시 프롬프트
> 학습데이터들을 뽑을때 데이터증강을 어떻게 하는게 좋을까
>
> 우리가 x-lva를 학습 시킬거니까 위의 데이터증강들을 바탕으로 했을때 데이터들을 몇개를 모으는게 좋을까?
>
> 근데 우리가 서빙모드에서 손님을 여러명을 소환시켜서 학습시킬거라 굳이 홀드아웃 할 필요 없는거 아니야? 실제에는 번호표가 없는 손님이 없을텐데 이걸 만들면 더 헷갈릴거 같은데
>
> 근데 지금 우리가 숫자 읽는걸 vla가 아니라 vlm이 보고 판단한걸 vla이 움직이게 하기로 한거 아니었나?
>
> vla_spec.md 수정 3건 반영해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**증강 전략 — 우선순위 재배치 (sim2sim 특성 반영)**
- 본 프로젝트는 녹화·배포가 **동일 Unity 렌더러**이므로 sim2real 갭이 없다 → 실로봇 VLA의 픽셀 증강 중심 레시피는 ROI가 낮다고 판정.
- 우선순위: **시뮬레이터 랜덤화 ≫ 복구 데이터 ≫ 언어·번호 재라벨링 ≫ 픽셀 증강**.
- 증강 제1원칙 = **라벨 불변성**. 좌우 반전은 배지 숫자가 거울상이 되어 핵심 신호를 오염시키므로 **금지**(부호 뒤집기로 해결되지 않음). 회전·Cutout·Mixup·시간 리샘플링도 금지.
- 축별 대체 가능성 분류: 좌석·시작위치·방해꾼 배치는 **경로가 바뀌므로 raw 필수**, 번호·외형·조명은 **증강으로 대체 가능**(손님은 착석 상태라 궤적 불변 → 리플레이 재렌더링이 안전).
- 리플레이 재렌더링은 궤적 중복이라 유효 증가가 sublinear → 배수 3~5배에서 상한.
- 실제 분포 갭 1건 발견: 녹화는 무손실 RGB24(`TeleopDatasetDtos.IMAGE_FORMAT_RGB24`), 추론은 JPEG b64(`serve_xvla.py`) → 학습 로더에 **JPEG 라운드트립**을 넣어 정합성 확보 필요(증강이 아니라 파이프라인 수정 성격).

**표본 규모 — raw 240 에피소드 (P0 20 → P1 240 → P2 +160)**
- 좌석 12개(`AI_Maps.unity` / `ServeMode.unity`의 `Seat_01~06 × East/West`) 실측 기반 산정.
- 세 가지 독립 계산이 수렴: ① 경로 커버리지(좌석 × 시작구역 × 3회) ② 스텝 예산(에피소드 245~299 step → 약 50k~100k transition) ③ 녹화 시간(240 × 45s ≈ 3시간, 5인 분담 시 1인 36분).
- 배분: serve 150 / pick up tray 30 / go to counter 22 / go to tray station 22 / wait 16. `wait`은 스텝 기준 비중이 낮으므로 개수로 보정(정지 행동 미학습 시 정책이 멈추지 않는 BC 실패 모드 방어).

**조합 홀드아웃 폐기 판정 (사용자 문제 제기 수용)**
- `CustomerSpawner.FindFreeSeat()`가 빈 좌석 중 **무작위** 배정 → (번호 → 좌석) 매핑이 매 플레이 변동 → "번호 = 특정 좌표" 암기 지름길이 **구조적으로 성립 불가**. 조합 홀드아웃의 원래 목적이 이미 달성되어 있음.
- 배포 환경 = 학습 환경(동일 씬·좌석 12·외형 5) → 배포 시 unseen 조합 부재. 발생하지 않는 일반화를 재려고 데이터를 버리는 구조였음.
- 대체: **평가 전용 시드 100개 예약 + closed-loop 롤아웃**. 시뮬레이터 보유 시 오프라인 홀드아웃보다 상위 계측기이며, §5.1이 이미 롤아웃 규격이었음. 학습은 녹화분 전량 사용.
- `TeleopHoldoutPolicy` 구현체는 **삭제하지 않음** — 씬·좌석 확장 시 재유효.

**역할 분담 재확인 (사용자 문의 대응)**
- Qwen(기성품)이 읽는 것은 **배선대 스크린(`MonitorOrderDisplay`)** 이며 홀의 손님이 아님(PRD §FR-3). 손님 배지 판독·탐색은 **X-VLA 책임**.
- 근거 3건: ① 기본 출시 경로는 힌트 100% `unavailable`(PRD §4.7) ② PRD §4.8이 "인지(배지 탐색)" 실패를 X-VLA 실패로 분류 ③ §1.1 배지 ×2.0 확대 실험이 X-VLA 입력 해상도 문제였음.
- 결론: 배지 판독 관련 데이터 요구(번호 커버리지·방해꾼 70%·판독 경계 거리)는 **전량 유효**.

**코드 실측으로 발견한 스펙 오류 — 주문 번호 1~99 → 1~15**
- `OrderManager._nextOrderNumber`는 1부터 순차 발급이며 `HandleDayStarted()`에서 매일 1로 리셋. 증가 지점은 `CreateOrder(IReadOnlyList<MenuItemData>, Customer)` 단일 지점이고 세트메뉴(3품목)도 한 주문으로 묶임 → **손님 1명 = 번호 1개**.
- `CustomerSpawner._dailyMaxCustomers = {5, 10, 15}`(초과 일차는 마지막 값 재사용) → **하루 최대 번호 15**. 16 이상은 게임에서 발생 불가.
- 학습·증강 분포도 1~15로 제한(학습 분포 = 배포 분포 원칙). 두 자릿수(10~15)는 배지 렌더 폭이 달라 판독 난이도가 다르므로 자연 발생분 40% 아래로 떨어지지 않게 관리.

**hint dropout 비율 50/50 → 30/70 상향 제안**
- 기본 출시 경로가 힌트 100% `unavailable`이므로 50/50은 학습 예산 절반을 배포에서 발생하지 않는 조건에 소모. 0%로 두면 §8 활성화 카드의 "재학습 없이 즉시 활성화" 전제가 깨지므로 30%를 하한으로 제안.
- 적용은 학습 데이터로더 on-the-fly(디스크에 두 벌 금지 — 에폭마다 다른 샘플이 드롭되어야 정규화 효과 발생). 게이트 성공률은 `unavailable` 조건으로만 집계.

### 🕒 [2026-07-27 (KST)] - vla_spec.md v0.2 규격 정정 3건 반영
- **변경 목적**: 데이터 수집 착수 전, 코드 실측과 불일치하는 규격(주문 번호 범위)을 정정하고 평가 축·증강 비율을 배포 분포에 정합시킨다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정)
- **세부 변경점**:
  - 문서 버전 v0.1 → **v0.2**, 변경 요약 3건 명기
  - **§3**: `serve customer <N>` 범위 `1~99` → **`1~15`**로 정정. 근거 표(4건: 번호 리셋·단일 증가 지점·세트메뉴 단일 주문·일별 상한) 추가. 두 자릿수 비율 관리 지침과 `_dailyMaxCustomers` 설정-스펙 결합 지점 경고 추가
  - **§4**: hint dropout 제안값 `50/50` → **`30/70`**. 근거(기본 경로 100% unavailable), 0% 불가 사유(§8 활성화 카드), 로더 on-the-fly 적용 규약, 평가 조건 `unavailable` 고정 명시
  - **§5.1**: 판정 표에 `시드 출처`(평가 전용 예약 시드 100개, 녹화 사용 금지)·`힌트 조건`(unavailable 고정) 행 추가
  - **§5.2**: 홀드아웃 축 항목을 ✅ → **🟡로 강등**, §5.4 참조로 전환. PRD 승계 사항이므로 PRD §7 동시 개정·팀 승인 필요를 명시(단독 변경 금지)
  - **§5.4 신설**: 조합 홀드아웃 폐기 근거 3건(좌석 무작위 배정 / 배포=학습 환경 / 롤아웃 상위 계측기)과 대체 규격(시드 100개 예약·전량 학습·95% CI). `_holdoutRules`는 비우되 `TeleopHoldoutPolicy` 구현체 보존 방침 기재. 🔴 미해결로 **평가 시드 결정론 재현성 미검증**(`FindFreeSeat()`의 Random 주입 필요) 등록
  - **§6**: 동결 차단 항목에 **#7 평가 홀드아웃 축 전환**(팀 승인 + PRD 개정 + 시드 재현성 검증) 신규 등록, #5 제안값 갱신 표기. 주문 번호 범위는 팀 결정이 아닌 사실 정정이므로 차단 항목에서 제외함을 명시
- **미실행 / 후속 필요**:
  - **ai_prd.md §7 홀드아웃 규정 개정** — vla_spec 단독 변경 시 두 문서가 충돌하므로 팀 승인 후 동시 반영해야 함 (본 작업 범위 외)
  - 평가 시드 러너 구현 및 결정론 재현성 검증
  - `meta.json`의 `hintAnnotation: "TODO"` — 프레임별 힌트 자동 어노테이션 미구현 (§4 규약상 에피소드 단위 부여 금지)

---

## 📌 17단계: X-VLA 추론 파이프라인 schema v3(5D 상태·5D 행동) 통일

### 사용자 지시 프롬프트
> 서브모드에서 Player/Main Camera로 사람이 AI 직원 역할을 대신 시연하며 데이터셋을 수집하는 구조는 의도된 설계다. 따라서 TeleopEpisodeRecorder의 녹화 주체(Player/Main Camera)를 TeleopWorker/AICamera로 바꾸지 말고 유지해라.
>
> 대신 X-VLA 추론 파이프라인을 현행 schema v3의 5D 상태·5D 행동 규격으로 통일해라.
>
> 고정 계약 — state: [local_forward_velocity, local_strafe_velocity, yaw_angular_velocity, hand_occupied, camera_pitch] / action: [forward, strafe, yaw, pitch, interact] / forward·strafe·yaw·pitch는 [-1,1] 연속값 / interact는 [0,1]이며 0.5 상향 돌파 시에만 한 번 상호작용 / action chunk의 각 step은 반드시 5개 값.
>
> 수정 범위 — ① serve_xvla.py: 관측 state 5D, action chunk 5D 전체 전송, action_dim 항상 5 ② VlaInferenceClient.cs 및 추론 행동 적용 경로: a3=interact 구형 4D 매핑 제거, a4만 interact, 상승 에지·cooldown 규약 유지 ③ DTO·README·테스트: 4D 설명·검증 갱신, 5의 배수 아닌 응답 거부, 5D 매핑·상승 에지 테스트 추가.
>
> 제약 — 데이터 수집용 Player/Main Camera 경로 불변, 패키지 추가 금지, 무관한 리팩터링 금지, 주석 한국어, 소스 수정 전 승인 대기.

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**사전 조사에서 드러난 계약 공백 3건 (승인 후 반영)**
- **정규화 불일치**: 레코더(schema v3)는 원시 물리 단위(m/s, deg/s, deg)로 저장하는데 추론 클라이언트는 `÷_maxMoveSpeed`, `÷_maxYawSpeedDegPerSec`로 [-1,1] 정규화해 전송하고 있었다. X-VLA 전처리 파이프라인 말미에 데이터셋 통계 기반 `Normalizer`가 이미 존재하므로 클라이언트가 미리 정규화하면 **이중 정규화**가 되어 학습 분포와 어긋난다 → **미정규화 원시 단위로 통일**(사용자 승인).
- **속도 산출 방식 불일치**: 레코더는 `CharacterController.velocity`의 로컬 변환, 클라이언트는 위치 차분 ÷ dt → 충돌·감속 반영이 미묘하게 다르므로 **레코더 방식으로 통일**.
- **pitch 경로 부재**: `AI_Maps.unity`에는 `TeleopFirstPersonCameraRig`가 없어 `camera_pitch` 판독·적용 경로 자체가 없었다.

**A안의 구현 형태 변경 (회귀 회피)**
- 당초 계획은 "AI_Maps에 `TeleopFirstPersonCameraRig` 추가"였으나, 해당 카메라에는 이미 `AICameraRig`가 붙어 있고 이것이 `CustomerStatusUI`의 배지 ×2.0 확대 판별용 `ObservationCamera` 정적 등록을 담당한다(vla_spec §1.1 B안). 리그를 추가하면 두 컴포넌트가 `LateUpdate`에서 같은 transform을 다투고, `AICameraRig`를 비활성화하면 **배지 확대가 꺼지는 회귀**가 발생한다.
- → 수단을 **기존 `AICameraRig`에 외부 제어 API 추가**로 변경. 기본 동작은 완전 불변(`ExternalPitchControl` 기본 false)이며 부수적으로 **씬 수정이 불필요**해져 팀 룰 6-5(씬 동시 작업 금지) 충돌을 회피했다.
- **pitch 부호·한계 규약 정합**: `AICameraRig`의 내부 `_pitch`는 `Quaternion.AngleAxis(+X)` 기준이라 **양수가 아래쪽**인 반면, 데이터셋 schema v3와 `TeleopFirstPersonCameraRig`는 **양수가 위쪽**이다. 외부 제어 API는 의미론적 값(양수=위)으로 노출·클램프해 학습 데이터와 부호·허용각을 일치시켰다.

**5채널 해석 로직의 배치 — 어셈블리 경계 대응**
- 어셈블리 구성은 `AI.Teleop.Core`(asmdef, autoReferenced) / `AI.Teleop.Tests`(Editor, Core 참조) / 그 외 전부 Assembly-CSharp이다. asmdef는 Assembly-CSharp을 참조할 수 없어 `VlaInferenceClient`를 직접 테스트할 수 없다.
- → 청크 검증·해석을 순수 static 클래스 `TeleopActionChunk`로 **Core에 배치**해 클라이언트와 테스트가 같은 코드를 공유하도록 했다(단일 진실 공급원, DRY).
- **부분 수용 금지 원칙**: `action_dim != 5`이거나 길이가 `chunk_len × 5`가 아니거나 NaN/Infinity가 하나라도 있으면 **청크 전체를 폐기**한다. 부분 수용을 허용하면 a3(pitch)과 a4(interact)가 밀려 해석되어 의도치 않은 줍기/서빙이 발화한다.
- 서버에도 대칭 방어를 추가: 모델 출력 차원이 5 미만이면 조용히 잘라내는 대신 `ValueError`를 던지고, 핸들러가 접속을 유지한 채 `{"type":"error"}`로 해당 관측만 건너뛴다.

**제거된 필드 (변경이 만든 orphan 정리, 팀 룰 3항)**
- `_maxMoveSpeed` — 정규화 제거로 미사용.
- `_interactThreshold` — 고정 계약이 0.5로 못박혔고 `TeleopAction` 생성자가 0.5 기준 이진화하므로, 남겨두면 효과 없는 설정 필드가 된다.

### 🕒 [2026-07-27 (KST)] - 추론 파이프라인 schema v3 5D 통일
- **변경 목적**: 학습 데이터(schema v3, 5D)와 추론 파이프라인(4D)의 규격 불일치 해소 — a3을 interact로 해석하던 구형 매핑이 pitch 명령을 상호작용으로 오발화시키는 구조를 제거
- **수정/추가된 파일**:
  - [TeleopActionChunk.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/TeleopActionChunk.cs) (신규 — 5채널 청크 검증·해석 단일 진입점)
  - [TeleopActionChunkTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/TeleopActionChunkTests.cs) (신규 — 23개 테스트)
  - [AICameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/AICameraRig.cs) (수정 — `ExternalPitchControl`·`PitchDegrees`·`ApplyPitchDelta` 추가)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정 — 5D 상태·5D 행동)
  - [serve_xvla.py](file:///C:/mainproject/vla_server/serve_xvla.py) (수정 — `ACTION_DIM=5` 상수화, 차원 방어)
  - [README.md](file:///C:/mainproject/vla_server/README.md) (수정 — 5D 프로토콜·채널 표)
- **세부 변경점**:
  - state 5채널을 레코더와 동일한 원시 물리 단위로 구성, `CharacterController.velocity` 기반으로 전환, `camera_pitch`를 `AICameraRig.PitchDegrees`에서 취득
  - `ApplyAction`을 5인자로 확장 — a2는 `RotateBy`(18°/틱), **a3은 `ApplyPitchDelta`(12°/틱)**, a4만 interact 상승 에지 판정. yaw/pitch 스케일은 `TeleopActionApplier`와 동일값 유지
  - 추론 시작/정지 시 `ExternalPitchControl`을 토글해 마우스 pitch와 모델 명령의 동시 개입 차단
  - 카메라 리그·CharacterController를 `Start`에서 캐싱(팀 룰 3-1), 누락 시 명시적 에러 후 비활성화
- **검증 결과**:
  - Unity 컴파일 에러·경고 **0건**
  - EditMode 테스트 **48/48 통과** (기존 25 + 신규 23), 소요 1.76초
  - `python -m py_compile vla_server/serve_xvla.py` 통과
- **후속 필요**:
  - `AI_Maps.unity`에 `VlaInferenceClient`의 제거된 필드(`_maxMoveSpeed`, `_interactThreshold`)가 아직 직렬화되어 있음 — 씬을 다음에 저장할 때 Unity가 자동 정리 (동작 영향 없음)
  - **vla_spec.md §1.2가 여전히 4차원·정규화(÷3.5, ÷180) 기준**이라 schema v3와 불일치 — 본 작업 수정 범위 외이므로 미반영, 별도 갱신 필요

### 🕒 [2026-07-27 (KST)] - 5D 계약 실기동 왕복 검증 (로컬 RTX 5060)
- **변경 목적**: 컴파일·단위 테스트로는 덮이지 않는 프로세스 간 5D 실송수신, 모델 출력 차원, pitch 부호 방향을 실측으로 확정
- **수정된 파일**: 없음 (검증 전용 — 씬 파일 무변경을 `git status`로 확인)
- **검증 방법**: `serve_xvla.py` 기동(CUDA) → ① Unity 없이 Python probe로 서버 계약 단독 검증 → ② AI_Maps 플레이 모드에서 `StartInference()` 원격 호출 후 15초 관측 → ③ 정지 후 격리 상태에서 클램프·방어 검사
- **실측 결과**:
  - **`action_dim = 5` 확인** — 최대 미지수였던 `xvla-base` 출력 차원이 5 이상임이 확정됨. `actions_flat` 길이 150 = `chunk_len` 30 × 5, 전원 유한수
  - **`chunk_len = 30`** — vla_spec §2.2의 "청크 크기 32(공식 기본값)" 표기와 **불일치**. `_refillThreshold=16`은 30 기준으로도 유효하나 스펙 수치 정정 필요
  - **pitch 부호 정합 확인** — `PitchDegrees=+80.00`일 때 카메라 forward=(0.17, 0.98, -0.05), 실제 앙각 **+80.00°(위쪽)**. schema v3의 "양수=위" 규약과 일치. 부호 반전 없음
  - **pitch 클램프 = [-60, +80]** — 추론 정지 후 격리 측정. `TeleopFirstPersonCameraRig`(학습 경로)와 동일 범위
  - **interact 미발화** — 기본 체크포인트의 a4가 약 **-0.228(음수)**로 0.5 미만이라 `IsHoldingItem=False` 유지. a3(pitch ≈ +0.127)이 interact로 새지 않음이 실증됨
  - **이중 버퍼 정상** — 초기 12틱 이후 언더플로 증가 0. 버퍼 잔여 0~16틱 진동, RTT 약 1040ms 안정(Unity 경로; Python probe 단독은 워밍업 후 561ms)
  - **제어권 반납 정상** — `StopInference()` 후 `ExternalPitchControl=false`, `DebugControlSuppressed=false`, `MoveInput=(0,0)`
  - NaN/Infinity를 `ApplyPitchDelta`에 주입해도 pitch 불변 (방어 동작 확인)
- **판정**: 5D 배관 왕복 **통과**. 단 기본 체크포인트이므로 행동값 자체는 무의미하며, 본 검증의 목적은 배관 정합성 확인에 한정된다
- **관찰된 개선 후보 (본 작업 범위 외)**:
  - staleness 스킵이 청크당 약 10틱 — RTT 1040ms 대비 청크 30틱(3초분)이라 1/3을 폐기 중. §2.2의 소비량 k·staleness 임계값 동결 시 이 실측을 근거로 사용 가능
  - 기본 체크포인트의 interact가 [0,1] 범위를 벗어남(음수). 파인튜닝에서 BCE+sigmoid로 학습되면 해소되나, 클라이언트가 0.5 기준 이진화로 이미 안전하게 처리 중

### 🕒 [2026-07-27 (KST)] - vla_spec.md v0.3 — 청크 크기·staleness 실측 반영
- **변경 목적**: 실기동 왕복 검증에서 나온 수치를 스펙에 확정 기록 — 특히 "청크 32"는 미확인 추정이었고 실측은 30이었다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정)
- **세부 변경점**:
  - 문서 버전 v0.2 → **v0.3**, 변경 요약 추가
  - **§2.2**: 청크 크기 `32` → **`30`**(실측 정정). 정정 근거와 "체크포인트·config 종속이므로 파인튜닝 후 재확인" 단서 명기
  - **§2.2 신설 표**: 로컬 참고 실측 — RTT(Python 단독 561~586ms / Unity 경로 약 1040ms), 언더플로(초기 12틱 후 증가 0), 버퍼 잔여(0~16틱), **staleness 스킵 청크당 약 10틱(폐기율 약 1/3)**
  - 동결 판단 기준을 함께 기술: `스킵 틱 ≈ RTT × 제어 Hz`가 청크 크기 대비 감당 가능한 비율인지, 소비량 k가 그보다 커서 언더플로가 나지 않는지
  - **동결 사용 금지 단서 명기**: 로컬 단독 구동값이므로 동결은 실제 타깃(RunPod A40, VLA+VLM+STT 3종 동거)의 p99 지연으로 해야 한다 — 동거 시 지연 증가분만큼 폐기율도 오른다
  - **§6**: 차단 항목 #2에 "로컬 참고 실측 확보, 타깃 재측정 미실시" 상태 반영. 청크 크기(30)를 번호 범위(1~15)와 함께 "사실 정정이므로 차단 항목 아님"으로 분류하되 체크포인트 교체 시 재확인 조건 명기

### 🕒 [2026-07-27 (KST)] - vla_spec.md v0.4 — §1.2·§2.1을 schema v3에 정합
- **변경 목적**: 17단계에서 추론 파이프라인을 5D로 통일했으나 스펙 §1.2(상태)·§2.1(행동)이 여전히 4차원 기준이라 코드와 정면 충돌하던 상태를 해소
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정)
- **세부 변경점**:
  - 문서 버전 v0.3 → **v0.4**
  - **§1.2**: 제목 "4차원" → **"5차원 ... schema v3"**. 채널표를 5행으로 교체하고 각 채널의 실제 계산 출처(`CaptureObservation`)와 단위(m/s, m/s, deg/s, 0|1, deg)를 명기. `s4 = camera_pitch`(양수=위, 클램프 [-60, +80]) 신설
  - **§1.2 정규화 규약 폐기**: v0.1의 `÷3.5`, `÷180` 표기를 폐기하고 **미정규화 원시 물리 단위**로 확정. 근거로 X-VLA 전처리 말미의 `Normalizer` 이중 정규화 문제를 기술
  - **§1.2 속도 산출 정정**: "틱 간 위치 차분" → **`CharacterController.velocity`(실현 속도)** — 구현과 일치시킴
  - **§1.2 패딩 차원 정정**: `max_state_dim=32`(미확인 값) → 실측 `input_features['observation.state']` **8차원**, 체크포인트 종속이므로 파인튜닝 후 재확인 단서 추가
  - **§2.1**: 4채널(`a3=interact`) → **5채널(`a3=pitch` ×12°/틱, `a4=interact`)**. "구형 표기를 따르면 pitch 명령이 상호작용으로 오발화한다"는 경고를 절 머리에 명시
  - **§2.1 추가**: 틱당 각도 상수의 단일 출처(`TeleopActionApplier`)를 명기, 청크 해석 계약(`action_dim==5`·길이 `chunk_len×5`·위반 시 전체 폐기) 신설, 기본 체크포인트의 a4가 `[0,1]`을 벗어난다는 실측 주의 추가
- **검증**: 잔존 4D 표기 전수 검색(`4차원|4채널|a3 interact|÷3.5|÷180|max_state_dim=32`) 결과 남은 항목은 "무엇이 바뀌었는지 설명하는 정정 주석"뿐임을 확인
- **후속 필요 (미반영, 보고만)**:
  - **§5.3 텔레옵 리플레이 검증 허용 오차가 schema v3 미반영 + PRD와 수치 불일치** — 스펙은 위치 ≤0.15m·yaw ≤5°이고 **pitch 행이 아예 없는데**, ai_prd.md의 실제 구현 실행 기록은 허용 0.250m·yaw 2°·**pitch 1°**다. 어느 쪽을 정본으로 삼을지 팀 결정이 필요해 임의 수정하지 않음

### 🕒 [2026-07-27 (KST)] - vla_spec.md v0.5 — pitch 채널 태스크 필요성을 미결 항목으로 등록
- **변경 목적**: "스크린이 위, 트레이가 아래라 pitch가 필요하겠다"는 가설을 씬 지오메트리로 검증하다가, **pitch가 게임 판정·시각 인지 어디에도 실질적으로 필요하지 않다**는 사실이 드러나 이를 결정 항목으로 고정
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정)
- **실측 (ServeMode 플레이 모드, 인스턴스는 종료 시 폐기 — 씬·프리팹 무변경 확인)**:
  - AI 눈높이 `FirstPersonCameraAnchor` = **2.35m**
  - 착석 손님 배지 = **2.710m** (`CustomerStatusUI._headHeight` 2.7 + 착석 루트 0.010). 착석 루트는 `CustomerAnimator`의 `_seatSurfaceHeight`(1.055) − `Hips_jnt` 오프셋(1.045) = +0.010. **5종 프리팹 리그 동일**
  - **배지가 눈보다 0.36m 위** — 당초 추정(1.1m, 눈 아래)은 높이 1.6m·방향 모두 오류였음
  - 배선대 스크린 y=2.50(눈 대비 +0.15m), 트레이 스테이션 (13.77, 1.48~1.98, 14.09) — 스크린과 트레이는 수직으로 겹치지 않고 **x 기준 5m 떨어진 좌우 배치**
  - 관측 카메라 수직 FOV 60°(반각 30°) → pitch=0에서 배지 앙각 1.2m 16.7° / 2.5m 8.2° / 12m 1.7°로 **전 거리 화면 내**
- **판정 방식 조사 결과**:
  - 줍기 `AI_Movement.FindNearestItemInRange` → `Physics.OverlapSphere` 반경 2m — **시선 미참조, pitch 무관**
  - 서빙 `ServingTray.FindAimedWaitingCustomer` → 에임 각도 ≤30°이나 관용 반경 `bounds.extents.magnitude + 0.25` ≈ **2.478m**가 서빙 반경 2.5m와 맞먹어 **사실상 항상 통과**
  - 내려놓기 `TryPlace`만 카메라 레이 기반이나 §3 화이트리스트에 없어 현재 경로 미사용
- **세부 변경점**:
  - 문서 버전 v0.4 → **v0.5**
  - **§2.1.1 신설**: 위 실측·판정 방식 표, 선택지 A(녹화 지침)/B(pitch 입력 잠금)/C(현행 유지)와 각 대가, 결정 시점(수집 착수 전), 해소 방법(P0 파일럿의 a3 분포 실측)
  - **§2.1 정정**: Action Registry "실행 차원 4" → **5**. `max_action_dim=20`이 미확인 값임을 명기(§1.2 상태 패딩과 동일 성격)
  - **§6**: 동결 차단 항목 **#8 pitch 채널 태스크 필요성** 신규 등록, 동결 조건을 "7·8 결정 완료"로 갱신
- **리스크 요지**: pitch가 태스크에 불필요한데 채널로 존재하면, 사람 시연의 습관적 시선 이동이 정답 라벨이 되어 모델이 **스스로 관측을 흔드는 정책**을 학습할 수 있다. 관측 프레임이 불안정해지면 배지 판독이 오히려 나빠진다
- **선행 오류 정정 기록**: 본 조사 이전에 "트레이 줍기에 최대 41° 하향 pitch 필요", "서빙에 pitch가 결정적"이라고 기술했으나 **둘 다 코드·실측으로 반증**되었다. 트레이 스택 높이를 분산 녹화하라는 권고도 근거 없음(줍기가 위치 기반이므로)

---

## 📌 18단계: 배지 판독성 재측정 — B안 미적용 발견과 P0 선행 녹화 결정

### 사용자 지시 프롬프트
> 응 판독성 재측정부터 해줘
>
> 응 §1.1에 기록하고 CustomerStatusUI 수정 설계도 보여줘
>
> 번호 자체를 키운다고해서 게임 플레이할때 번호가 크게 보이는건 아니지? 렌더링 할때만 크게 된다는거지? 만약 이거라면 학습할때는 번호를 크게 했는데 플레이할때 번호가 작아도 상관이 없으려나?
>
> 12m이 뭐야? 우린 그냥 번호만 있는거 아니었나?
>
> 3번으로 가자 (P0를 현행 규격으로 먼저 녹화해 판독 거리가 실제 병목인지 측정)

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**핵심 발견 — 배지 확대(B안)가 학습 경로에 적용되지 않는다**
- `CustomerStatusUI`의 확대 조건은 `renderCamera == Scripts.Camera.AICameraRig.ObservationCamera`인데, **ServeMode에는 `AICameraRig`가 없다**(씬 검색 0건, 플레이 모드에서 `ObservationCamera = null` 실측).
- 더 근본적으로, 레코더가 캡처하는 카메라는 `playerCameraRigs[0]` = **`Main Camera`의 `Scripts.Camera.CameraRig`**다(`TryInitializeRuntime`). 즉 **B안이 "확대하지 않겠다"고 명시한 플레이어 화면이 곧 학습 데이터**였다.
- 2026-07-24의 B안 검증은 **AI_Maps 씬 + `AICameraRig`** 대상으로 수행됐다 — 검증 조건과 운영 조건이 달라 조용히 어긋났다. 교훈: 관측 규격 검증은 **레코더가 실제로 캡처하는 카메라**에서 해야 한다.

**판독 불가의 정량적 원인**
- 배지 구성 실측: 캔버스 100×130(scale 0.01 → 100px≈1m), `OrderBadge` 70×70(=0.70m), 게이지 링 62×62가 배지의 89%를 점유, `Number` 영역 44×40에 `fontSize=26`.
- 12m·512×288·수직 FOV 60° 기준 배지 각크기 3.3° ≈ **14.6px**, **숫자 글리프는 약 3.8px**. 판독 하한(통상 8px)에 크게 못 미친다 — 캡처 이미지에서 흰 덩어리로 보인 이유.
- 개선 여지: 링 안쪽이 비어 있어 **폰트 비율 상향(구 C안)이 런타임 비용 0의 개선 수단**이다(26→40이면 약 5.8px).

**설계 방향 정정 — B안은 폐기가 아니라 배선 수정 대상**
- `TeleopRgbCapture`가 화면 렌더와 **별개의 수동 렌더**(`_sourceCamera.Render()`)로 캡처하므로, `onPreCull` 기반 카메라별 분기는 원리상 정상 동작한다. 문제는 설계가 아니라 **등록이 한 번도 일어나지 않은 것**.
- 다만 **녹화 중에는 사람 화면도 확대해야 한다**는 판단: 시연자가 12m에서 번호를 못 읽으면 "일단 접근 후 확인" 궤적만 데이터에 남아, 모델이 원거리 식별 능력을 쓰는 시연을 학습하지 못한다. BC에서 **시연자의 지각 한계가 정책의 상한**이 된다.

**홀 지오메트리 실측 — 12m 요구의 타당성**
- 배선대→좌석 12개: 최소 4.6m / 평균 10.4m / 최대 15.4m, 좌석 간 최대 21.5m.
- 출발 지점에서 바로 식별 가능한 좌석: 8m 판독 시 **3/12**, 12m 판독 시 **8/12**, 15.4m 시 12/12.
- 기본 출시 경로는 힌트가 `unavailable`이라 **식별 단서가 배지 숫자 하나뿐**이므로 판독성이 곧 태스크 성패다.

**팀 결정 — P0 선행 녹화 (선택지 3)**
- "판독 요구 거리 12m"는 §1.1의 🟡 제안값이며 동결된 적이 없다. **이 값이 실제로 병목인지 자체가 미검증**이므로, 확대를 고쳐 12m을 맞추기 전에 "12m이 필요한가"를 먼저 데이터로 확인한다.
- P0는 **현행 규격(×1.0, 512×288) 그대로** 녹화하고, 결과에 따라 요구 거리를 완화(8m)·유지(12m)·강화 중 하나로 동결한다.
- 감수 리스크: 규격 변경 결론 시 P0 20 에피소드 폐기. 20개는 감수 가능한 규모로 판단.

### 🕒 [2026-07-27 (KST)] - vla_spec.md v0.6→v0.7 — §1.1.1 신설 및 P0 조건부 허용
- **변경 목적**: 배지 확대가 학습 경로에 미적용임을 기록하고, 차단을 P0 한정으로 완화해 "12m 요구가 병목인가"를 데이터로 먼저 확인하는 경로를 명문화
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정)
- **세부 변경점**:
  - 문서 버전 v0.5 → **v0.7** (v0.6 §1.1.1 신설, v0.7 차단 완화)
  - **§1.1 표**: 소스를 "학습 = Main Camera / 추론 = AICamera"로 정정, 배지 확대 방식과 확정 해상도를 🔴로 되돌림
  - **§1.1.1 신설**: 경로별 렌더 카메라 대조표, 판독성 재실측 결과(정오·야간 모두 12m 판독 불가), 미해결 항목(확대 강제 시 렌더 결과 불변 — 정상 경로 재확인 필요), 재결정 사항 3건
  - **§1.1.1 차단 범위**: P0 한정 완화 + 감수 리스크 명시 + **P0가 답해야 할 질문과 측정 지표 3종**(`debugTargetDistance` 시계열 / 에피소드 소요 시간 / `targetVisible` 최초 true 거리) — 모두 기존 레코더가 이미 저장하는 필드라 추가 구현 불요
  - **배지 확대 선택지 절**: B안 채택 기록을 무효 처리하고, 검증 조건(AI_Maps + AICameraRig)과 운영 조건(ServeMode + Main Camera)이 달랐다는 교훈 기재
  - **§6**: 차단 항목 #1의 해소 경로를 "P0 측정 → 요구 거리 결정 → 필요 시 배선 수정 → 재측정 → 동결"로 재정의, 차단 범위를 "P1"으로 축소
- **후속**: P0 파일럿 20 에피소드 녹화(사람 작업) → 위 3개 지표 분석 → §1.1 동결 판단

### 🕒 [2026-07-27 (KST)] - vla_spec.md v0.8 — §3.1 신설 (화이트리스트 ↔ 레코더 태스크 불일치)
- **변경 목적**: P0 배분을 정리하다 레코더가 `Serve`/`CollectAndReturnTray` 2종만 기록함을 확인 — §3 화이트리스트 5문형 중 3개는 학습 데이터가 아예 생성되지 않는 상태를 미결로 고정
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정)
- **세부 변경점**:
  - 문서 버전 v0.7 → **v0.8**
  - **§3.1 신설**: 문형↔태스크 대응표, `Serve` 에피소드가 `acquire_serving_tray`→`approach_target_customer`→`await_gameplay_confirmation` 3단계를 하나로 포괄한다는 구조 설명, 선택지 3안(화이트리스트 축소 / 레코더 확장 / `taskStage` 승격)
  - 함께 지적: **`wait` 문형이 어떤 태스크로도 기록되지 않음**(정지 행동 미학습은 BC 고전적 실패 모드), **`CollectAndReturnTray`에 대응하는 문형이 §3에 없음**(역방향 누락)
  - **§6**: 차단 항목 **#9** 신규 등록(P1 전 결정, P0 무관). 동결 조건을 "7·8·9 결정 완료"로 갱신하고 **"P0를 막는 항목은 없다"**를 명시
- **P0 배분 정정**: 앞서 제시한 5종 배분(serve 12 / pick up 3 / go to counter 2 / go to tray station 2 / wait 1)은 **레코더가 지원하지 않는 구분**이었다. 정정된 P0 구성은 **`Serve` 20개 단일**이며, 좌석 거리 구간(4~8m / 10~12m / 13~15m)을 균등 배분한다

---

## 📌 19단계: 관측 카메라 등록소 도입 — 배지 판독 문제 해결과 §1.1 동결

### 사용자 지시 프롬프트
> 하나 녹화했어 / 먼 좌석으로 영상 3개 녹화했어
>
> 손님을 6명 소환했고 차례대로 1번, 2번, 3번 손님한테 서빙한거였어 내가 홀을 한번 훑어보고 바로 찾아서 간거였는데 그럼 좀더 찾는 느낌이 나게 녹화를 해야하는건가?
>
> 혹시 관측프레임을 좀 늘리면 안되는거야?
>
> 그럼 폰트 상향을 하면 서브모드 뿐만 아니라 일반 게임을 할때도 그렇게 배지 크기를 늘려야 하는건가?
>
> 응 그렇게 진행해줘 근데 나중에 메뉴를 잘못 배달했을경우도 추가 할 수도 있을거 같은데 그때 잘못 배달됐다는걸 인내심게이지가 크게 감소하는걸로 알 수 있게 하려고 했는데 이 방식을 바꾸는게 나은건가?
>
> 응 반영하고 구현해줘 / 트레이 든 상태랑 두 자리 번호도 확인해줘 / 2번으로 해줘 (최악 조명 검증)
>
> 응 기록 마무리하고 간판 가림도 미결로 넣어줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**진짜 원인 규명 — 시연자와 모델의 해상도 격차**
- 파일럿 7편 분석에서 시연자가 16~19m에서 목표를 확정하고 단조 직진하는 패턴이 절차를 바꿔도 반복됐다(손님 6명 선착석·착석 미관찰에도 동일). `Seat_03_East` 에피소드는 `hint=not_visible`이 110틱 중 108틱이었다.
- 원인은 기억이 아니라 **해상도**였다: 사람은 1920×1080, 모델은 512×288 → 나아가 서버가 **256×256**으로 리사이즈한다. 12m 숫자 글리프가 사람 14.2px 대 모델 3.4px.
- **캡처 해상도 상향은 무의미**하다 — `input_features`가 체크포인트에 고정(`observation.images.image (3,256,256)`)이라 512든 1024든 256²로 눌린다. 모델 입력 자체를 올리는 것은 Florence-2 백본의 패치 그리드·위치 임베딩과 얽힌 아키텍처 변경이다.
- 부수 손실: 512×288 → 256×256은 가로 0.5×·세로 0.889×로 **숫자가 폭 56%로 찌그러진다**.
- **결론: 배지를 키우는 것 외에 경로가 없다.**

**관측 카메라 등록소(`ObservationCameraRegistry`) 도입**
- 기존 `AICameraRig.ObservationCamera` 정적 등록은 **실제 녹화 카메라(ServeMode의 `Main Camera`)와 무관한 클래스**라 ServeMode에서 등록이 한 번도 일어나지 않았다. 소유권을 역할에 맞는 별도 클래스로 이관했다.
- `Release`는 **등록 주인이 자신일 때만** 해제해 녹화·추론이 서로의 등록을 지우지 않게 했다.
- 배치는 `AI.Teleop`(Assembly-CSharp) — `AI.Teleop.Core`는 `noEngineReferences: true`인 순수 어셈블리라 `UnityEngine.Camera`를 담을 수 없다(최초 Core에 두었다가 컴파일 실패로 이동).

**관측 렌더 규격 (§1.1.4)**
- 배지 ×2.0 + **숫자 추가 ×1.6**(누적 3.2배) + **게이지 링 감춤**. 링이 배지의 89%를 점유해 숫자가 26%뿐이라 캔버스 확대만으로는 부족했다.
- `fontSize` 대신 **Transform 스케일**을 쓴다 — 폰트 크기 변경은 텍스트 메시를 재생성해 매 렌더 비용이 크다. 링 감춤도 `SetActive`/`enabled` 대신 스케일 0(캔버스 메시 재생성 회피).
- **녹화 세션 전체를 등록 구간으로 잡았다** — 캡처 렌더에만 걸면 시연자는 작은 배지를 보게 되어 "일단 접근 후 확인" 궤적만 남는다(§1.1.2와 같은 문제의 역방향). 평상시 게임 플레이는 불변.
- **구현 중 발견해 수정**: 처음에는 캔버스를 확대했는데, 배지의 로컬 오프셋(머리 위 0.72m)까지 배율이 걸려 배지가 3.43m → **4.15m로 부양**했다. 확대 대상을 배지 자체로 옮겨 해결(RectTransform 피벗이 중심이라 위치 유지).

**오배달 신호 규약 — 게이지 감소 → 이산 상태**
- X-VLA는 단일 시점 프레임만 받으므로 **"게이지가 크게 감소했다"는 관측 불가**(이전 프레임과의 차이). 12m에서 배지 전체가 14px인데 링 채움 비율 변화 판독은 물리적으로도 불가능하다.
- 대신 이미 구현된 **배지 배경색 전환(`_badgeGrumbleColor`)과 분노 마크**가 이산 신호라 한 프레임으로 판정 가능하다. 원거리에서도 색은 몇 픽셀로 식별된다.
- 링을 관측에서 감춰도 이 두 신호는 유지된다. 오히려 링이 빠져 배경색 변화가 더 잘 보인다.

**조명 무관성 확인**
- 배지 UI는 `UI/Default` **unlit 셰이더**라 조명 항이 없다. 다만 배경 알파 0.85로 15%가 비쳐, 주변이 어두워지면 배지가 더 검어져 **흰 숫자와의 대비가 오른다**(배지 픽셀 0.247 → 0.149 실측). **정오가 최악 케이스**다.
- 손님 수명주기(인내심 소진 퇴장)와 싸우는 대신 **배지와 동일 구성의 프로브 캔버스**를 카메라 앞 12m에 세워 조명만 바꿔 픽셀 비교하는 방식으로 측정했다.

### 🕒 [2026-07-27 (KST)] - 관측 카메라 등록소 구현 및 §1.1 동결
- **변경 목적**: 배지 확대가 학습·추론 어느 경로에도 적용되지 않던 문제를 해소하고, 모델 입력 기준 12m 판독을 확보해 §1.1을 동결한다
- **수정/추가된 파일**:
  - [ObservationCameraRegistry.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/ObservationCameraRegistry.cs) (신규)
  - [CustomerStatusUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/CustomerStatusUI.cs) (수정 — 등록소 조회, 배지·숫자 확대, 링 감춤, 미사용 `_baseCanvasScale` 제거)
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정 — 등록/해제)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정 — 등록/해제)
  - [AICameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/AICameraRig.cs) (수정 — 정적 등록 제거)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.9 → **v0.10**)
- **검증 결과** (ServeMode 플레이 모드, 녹화 경로와 동일한 Main Camera, 모델 입력 256×256 변환 후):
  - 12m 한 자리 번호 **판독 가능** (적용 전 동일 조건 불가)
  - 12m + **트레이 보유**(화면 우측 1/3 점유) 판독 무관
  - 12m + **두 자리 번호 `13`** 배지 폭 내 수용, 판독 가능
  - **최악 조명**(태양 0.220 청색·ambient 0.450)에서 **대비가 오히려 개선**
  - 배지 높이 3.43m 유지(부양 수정 확인)
  - Unity 컴파일 에러·경고 **0건**, EditMode 테스트 **48/48 통과**, **씬 파일 변경 없음**
- **스펙 반영**:
  - §1.1 표: 소스·확대 방식·**확정 해상도(캡처 512×288 / 모델 입력 256×256)를 ✅ 동결**
  - §1.1.1·§1.1.2를 **해소**로 표기, §1.1.4에 구현·검증 결과 기재
  - **§1.1.5 신설** — `SI_Prop_Sign_Menu`가 특정 좌석 배지를 12m 직선 시야에서 완전히 가리는 기하 문제. 조명·해상도·크기와 무관하며 확대로 해소되지 않는다. 좌석 × 접근 각도 레이캐스트 스윕으로 상시 사각지대를 파악해야 한다
  - §6: **차단 항목 #1 해소 처리**, **#10(간판 가림) 신규 등록**, 동결 조건을 "2 해소 + 3~6 리뷰 + 7·8·9·10 결정"으로 갱신
- **후속**: P0 파일럿 재녹화 — 이제 시연자와 모델이 같은 것을 보므로 배지 판독 행동이 데이터에 남는다. 기존 7편은 파이프라인 검증분으로만 보존

---

## 📌 20단계: P0 파일럿 종료 — 차단 항목 #3·#6·#8 해소

### 사용자 지시 프롬프트
> 다시 녹화해볼게 / 영상 3개 녹화했어 / 먼 좌석으로 3개 녹화했어
>
> 14개를 더 녹화하는 이유가 뭐야?
>
> 5개 더 녹화했어 / #6이 정확히 뭘 말하는지 모르겠어 / 180으로 유지하자

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**배지 수정이 실제 데이터에 반영됨을 확인 — 같은 좌석 전후 비교**
- `Seat_03_East`(배선대 15.4m) 수정 전 두 편은 타깃 가시 스텝이 **2%와 0%**였다(한 편은 89틱 내내 한 번도 안 보임). 수정 후 동일 좌석은 **46%**, 타깃이 보인 최대 거리 **17.8m**.
- `Seat_06_East`: 가시 25~47% → **50%**, 보인 최대 거리 12.1~14.4m → **16.8m**.
- 실제 녹화 프레임에 서버 전처리(256×256)를 적용해 육안 확인 — 10m 거리에서 `5`·`2`·`1` 배지가 **동시에 판독**됐다. 시연자가 "보고 가는" 궤적을 만들고 있다.

**P0 규모 재산정 — 20편은 근거를 잃은 숫자였다**
- 원래 20편은 차단 항목 **#1(판독 요구 거리 12m이 병목인가)** 을 측정하려 좌석 거리 구간을 채워야 해서 나온 값이다. **#1이 §1.1.4로 해소되면서 그 전제가 사라졌는데** 숫자만 반복하고 있었다.
- 남은 #3·#6·#8은 각각 (a) 평균 에피소드 길이의 함수 (b) 포화 사건 수 (c) 분포 통계라, **10~12편이면 충분**하다고 재산정했다.
- 추가 판단: **#8 결정 전 데이터는 전량 리스크**(B안 채택 시 pitch가 든 데이터 재녹화)이므로 적게 찍고 빨리 결정하는 편이 낫다.

**#6의 정체 규명 — 속도 제한이 아니라 눈금**
- `a2 ∈ [-1,1]`이 실제 몇 도인지 정하는 **스케일**이다(`a2=1.0` → 18°/틱 → 180°/s).
- 레코더의 `rawInput.yawDegreesBeforeClamp / AfterClamp / yawWasClamped`로 손실을 직접 측정: 클램프 **26/1457틱(1.78%)**, 클램프된 틱의 요청 각도 평균 **25.0°/틱**·최대 **41.5°/틱(=415°/s)**, **요청의 72%만 기록**.
- 눈금을 바꾸면 학습·추론 동일 스케일 원칙에 따라 **기존 녹화분이 전량 무효**가 되므로 지금 결정해야 하는 항목이었다.

### 🕒 [2026-07-28 (KST)] - P0 파일럿 종료 및 차단 항목 3건 동결
- **변경 목적**: 배지 수정 이후 재녹화한 파일럿으로 남은 P0 항목(#3·#6·#8)을 실측·동결하고 P1 착수 조건을 정리
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.10 → **v0.11**)
- **데이터**: 수정 후 **11편 / 1,457스텝**, 전편 `success=true` `valid_for_bc=true`, 길이 10.9~15.7초(평균 13.2, σ 1.4)
- **동결 결과**:
  - **#3 BCE `pos_weight` = 60** — interact 양성 24/1457 = 1.65%. 에피소드당 발화 2.2회(기본 2회 + 재시도 2건). 상호작용 성공률 22/24 = 92%, 실패 2건은 모두 `player_interaction_no_state_change`이며 재시도로 즉시 성공 — **실패→재시도 패턴은 회복 행동 학습에 유익하므로 제거하지 않는다**
  - **#6 yaw 최대 각속도 = 180°/s 유지** — 근거: ① 클램프가 1.78%뿐이고 전부 홀 스윕 구간(정렬 구간 아님) ② 잘려도 여러 틱에 나눠 회전 가능, 0.2초 지연은 타임아웃 여유 대비 무시 가능 ③ 상향 시 `a2` 눈금당 각도가 커져 정밀 제어 해상도 손실 ④ 기존 녹화분 전량 무효. 재검토 조건(클램프율 5% 초과 또는 회전 부족에 의한 정렬 실패)을 함께 기재
  - **#8 pitch 채널 = C안(현행 유지)** — `|a3| >= 0.01` 틱이 **54%**(수정 전 47%에서 **상승**). 배지가 보이게 되면서 탐색 시선이 늘어난 것으로, a3는 잡음이 아니라 **탐색 행동의 일부**다. 재검토 조건(추론 시 카메라 과진동으로 관측 불안정)을 명시
- **세부 변경점**:
  - §2.1: `pos_weight`·yaw 항목을 🟡 → **✅ 동결**로 전환하고 실측 근거·판단 근거·재검토 조건 기재
  - §2.1.1: **C안 결정**과 근거를 본문에 추가, 기존 "결정 시점" 문구는 취소선 처리
  - §6: #3·#6·#8을 **해소 표기**로 전환. 남은 항목을 #2(타깃 지연) / #4·#5(팀 리뷰) / #7·#9·#10(팀 결정)으로 정리하고, **P0 종료 및 11편의 P1 승계**를 명시
- **후속**: P1 본 수집 착수 — 다만 **#9(화이트리스트 ↔ 레코더 태스크 불일치)** 는 P1 착수 전 결정이 필요하다

---

## 📌 21단계: 서브태스크 화이트리스트 축소 — 차단 항목 #4·#9 해소

### 사용자 지시 프롬프트
> #9부터 하자
>
> a안으로 하고 wait은 클라이언트 처리로 가자

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**화이트리스트의 목적을 재확인 — 학습 커버리지가 아니라 출력 제한**
- PRD §6 단계 5는 "Qwen 연결(서브태스크 화이트리스트 **강제**)"이고 게이트는 "허용 서브태스크 사용률 100%"다. 즉 **스키마 밸리데이터가 임의 문장을 막는 장치**이지, 5문형 전부에 학습 데이터가 있어야 한다는 요구가 아니었다.
- 다만 **정책에 전달되는 문형은 반드시 학습 데이터가 있어야** 하므로, "전달 대상"과 "화이트리스트"를 일치시키는 것이 해법이다.

**PRD FR-6이 "서빙 단일 경로"임을 확인**
- FR-6 제목 자체가 "서빙 과제 (**단일 경로**)"이고 지시문은 `serve customer <N>` 계열 하나다. `go to` / `pick up` 계열은 출시 경로에서 Qwen이 생성할 이유가 없다.
- `Serve` 에피소드가 `acquire_serving_tray` → `approach_target_customer` → `await_gameplay_confirmation`을 **하나의 지시문 아래 통째로 포함**하므로, 이들을 독립 문형으로 두면 정책이 처음 보는 지시문이 된다.

**결정: A안(축소) — 5문형 → 3문형**

| 문형 | 처리 |
|---|---|
| `serve customer <N>` | 유지 (레코더 `Serve`) |
| `collect and return the tray` | **신설** (레코더 `CollectAndReturnTray` — 대응 문형이 없던 역방향 누락 해소) |
| `wait` | 유지하되 **정책에 미전달** |
| ~~`go to the serving counter`~~ / ~~`go to the tray station`~~ / ~~`pick up the serving tray`~~ | **삭제** |

**`wait` 클라이언트 처리 결정**
- `wait`은 **결정론적 동작**이라 배울 것이 없다. 클라이언트가 관측 전송을 멈추고 이동 입력 0을 유지하면(언더플로 정지와 동일 경로) **학습된 정책보다 확실하게** 멈춘다.
- 정책에 보내려면 "아무것도 하지 않는" 에피소드를 녹화해야 하는데, 데이터 가치보다 오발 위험이 크다.
- **선행 발언 정정**: 앞서 "정지 데이터가 없으면 정책이 안 멈추는 것은 BC의 고전적 실패 모드"라고 했는데, 그것은 **정책이 스스로 멈춰야 하는 상황**(목표 도달 후 정지 등)에 해당하며 그건 여전히 `serve` 데이터 안에서 학습된다. Qwen이 명시적으로 지시하는 `wait`과는 다른 문제다.

**구현 시점을 Qwen 연결로 미룬 판단**
- `VlaInferenceClient._instruction`이 인스펙터 고정값(`"serve customer 1"`)이라 **지시문이 동적으로 바뀌는 경로가 아직 없다**(Qwen 미연결). 지금 `wait` 분기를 넣으면 **도달 불가능한 코드**가 된다.
- 따라서 규약만 스펙에 계약으로 기록하고, 구현은 PRD §6 단계 5(Qwen 연결)의 FR-5 요구사항으로 넘겼다.

**확장 원칙 명문화**: 세분화 지시가 필요해지면 **레코더 태스크와 문형을 같이 늘린다.** 문형만 먼저 만들어두면 이번과 같은 불일치가 재발한다.

### 🕒 [2026-07-28 (KST)] - vla_spec.md v0.12 — 화이트리스트 축소 동결
- **변경 목적**: 화이트리스트 5문형 중 3개가 학습 데이터를 생성하지 못하던 불일치를 해소하고 P1 착수 조건을 완성
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.11 → **v0.12**)
- **세부 변경점**:
  - **§3**: 제목을 🟡 초안 → **✅ 동결**로 전환. 화이트리스트를 **3문형**으로 축소하고 각 문형에 대응 레코더 태스크를 병기. **동사 집합 {serve, collect, return, wait} 동결**
  - **§3.1**: 제목을 🔴 미결 → **✅ 해소**로 전환. 결정 표·근거(화이트리스트의 목적, FR-6 단일 경로)·`wait` 처리 규약·구현 시점·확장 원칙 기재
  - **§6**: **#4(동사 집합)·#9(불일치) 해소 표기**. 남은 항목을 #2·#5·#7·#10으로 정리하고 **"P1 착수를 막는 항목은 없다"** 명시
- **코드 변경 없음** — `wait` 분기는 Qwen 연결 시점 구현
- **후속**: P1 본 수집(229편 추가) 착수 가능. 잔여 차단 항목은 #2(RunPod 재측정) · #5(hint dropout 팀 리뷰) · #7(홀드아웃 축 + PRD 개정) · #10(배지 가림)

---

## 📌 22단계: 배지 가림 실측 — 차단 항목 #10 기각

### 사용자 지시 프롬프트
> #10부터 해줘
>
> 응 해소 처리해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**손님 소환 없이 측정 — 배지 위치가 결정론적임을 이용**
- 배지 월드 위치 = 좌석 + **3.43m** (착석 루트 0.010 + 캔버스 `_headHeight` 2.7 + 배지 `anchoredPosition.y` 0.72). 따라서 손님 수명주기(인내심 퇴장)와 싸울 필요 없이 **정적 지오메트리만** 레이캐스트로 검사할 수 있다.

**1차 측정(360° 스윕)이 과대 계상이었음을 발견**
- 좌석 주위 36방향 × 5개 거리로 훑었더니 12m에서 좌석별 21~66%가 가려진다고 나왔다.
- 그러나 차단물 집계가 **`ZomBBistro_Map` 485건 = 건물 외벽**이었다. **홀 밖 길거리에서 벽 너머로 보는 방향**까지 세고 있었던 것이다. `Physics.CheckSphere`로 "구조물 안" 위치는 걸렀지만, "건물 밖 열린 공간"은 걸러지지 않았다.
- 교훈: 가림 측정은 **AI가 실제로 설 수 있는 지점**으로 한정해야 한다.

**2차 측정(접근 경로 기준)이 올바른 방법**
- 배선대(`ServingMat`, 트레이 획득 지점)에서 각 좌석까지 직선 경로를 0.5m 간격으로 샘플링하고, 눈높이 2.35m에서 배지로 레이캐스트했다(서빙 반경 1m 이내는 판독 논외로 제외).
- **결과: 12개 좌석 전부 가시 구간 100%, 차단물 없음.** 최장 경로인 `Seat_03_East`(19.3m)도 출발 지점부터 전 구간 트여 있다.

**`SI_Prop_Sign_Menu` 관측의 정체**
- §1.1.4 판독 검증 중 카메라를 좌석 정면 −z 방향 12m에 **강제 배치**했을 때 발생한 것으로, 그 지점은 배선대 반대편이라 **AI가 실제로 지나지 않는 위치**다. 측정 방법이 만든 인공물이었다.

**측정 범위 밖 항목을 별도 차단으로 두지 않은 판단**
- **다른 손님에 의한 가림**: 동적이고 AI가 조금만 움직여도 해소된다. 파일럿 11편의 타깃 가시 비율 46~54%가 이미 이 영향을 포함한 실측값이므로 별도 측정 가치가 낮다.
- **손에 든 트레이**: 화면 우측 1/3을 점유하나(§1.1.3), §1.1.4의 12m 판독 검증을 **트레이 보유 상태로** 수행해 통과했다.

### 🕒 [2026-07-28 (KST)] - vla_spec.md v0.13 — §1.1.5 기각, 차단 항목 #10 해소
- **변경 목적**: 배지 가림이 실제 운영 문제인지 실측으로 판정하고, 아니면 항목을 닫아 P1 착수를 정리
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.12 → **v0.13**)
- **세부 변경점**:
  - **§1.1.5**: 제목을 🟡 미결 → **✅ 해소(실측으로 기각)** 로 전환. 접근 경로 기준 측정 결과표, 1차 360° 스윕이 과대 계상이었던 이유(외벽 485건), `SI_Prop_Sign_Menu` 관측이 인공물이었던 경위, 측정 범위 밖 항목을 별도 차단으로 두지 않은 근거를 기재
  - **§1.1**: 제목의 "잔여 미결은 §1.1.5 가림 건뿐" 문구를 해소 표기로 갱신
  - **§6**: **#10 해소 표기**. 남은 항목을 **#2 · #5 · #7 셋**으로 정리하고 "P1 착수를 막는 항목은 없다"로 단순화
- **코드·씬 변경 없음** (측정 전용)
- **차단 항목 현황**: 10개 중 **7개 해소**(#1·#3·#4·#6·#8·#9·#10). 잔여 #2(RunPod A40 p99 재측정) · #5(hint dropout 30/70 팀 리뷰) · #7(평가 홀드아웃 축 + PRD §7 개정)

---

## 📌 23단계: 데이터 수집 계획 수립 — 스텝 예산 정정과 1차 트랜치 200편 확정

### 사용자 지시 프롬프트

> 이제 녹화하면서 학습데이터들 모아야하는건가? 아니면 뭐 다른거부터 해야해?
>
> 인당 240편씩이면 4명이면 960명인데 이정도로 충분해?
>
> 일단 200편으로 하고 나중에 더 늘려서 추가 학습 시키는것도 가능해?
>
> 그러면 200편을 학습 시킨 모델을 허깅페이스에 올려서 그 모델을 가져와서 추가로 200편 학습하는것도 위험한건가?
>
> 일단 초반엔 200편으로 해보자 / 그 배분으로 진행하자

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**착수 가능 여부 판정 — 잔여 차단 항목 3건은 녹화를 막지 않는다**

| # | 항목 | 녹화와 무관한 이유 |
|---|---|---|
| 2 | 청크 소비량 k · staleness | 순수 **추론 경로** 파라미터로 데이터셋에 기록되지 않는다 |
| 5 | hint dropout 30/70 | 디스크에는 정답 힌트를 **항상** 저장하고 학습 로더가 확률적으로 치환한다(§4) |
| 7 | 평가 홀드아웃 축 | 학습은 **녹화분 전량 사용**이라 제외 규칙이 없다. 평가 러너 인프라 문제 |

- 단 #7의 "평가 시드 결정론 재현성 검증"은 학습 종료 후 발견하면 게이트 자체를 측정할 수 없으므로 **녹화와 병렬**로 진행해야 한다고 판단했다.

**240편 산정의 근거 하나가 실측으로 무너진 것을 발견 (핵심 수정)**

- 기존 240편은 세 계산의 수렴값이었는데, 그중 ② 스텝 예산이 **편당 245~299 step**을 가정하고 있었다.
- 디스크의 파일럿 18편 `steps.jsonl`을 직접 세어보니 **127~157 step(평균 132)** 으로, 가정의 44%에 불과했다. §2.1의 "11편 1,457스텝"과도 일치한다.
- 원인: 편당 45초는 **리셋·세팅을 포함한 녹화 소요 시간**인데 이를 **에피소드 길이**로 재사용하면서 스텝 수를 2배 이상 과대 계상했다. 실제 에피소드는 13.2초다.
- 결과적으로 240편은 약 **31,700 transition**에 그쳐, 목표였던 50k~100k에 미달한다.

**"960편이면 충분한가"에 대한 판정 — 편수 증량은 sublinear**

- 좌석이 12개뿐이라 960편이면 좌석당 80편이고 대부분 기존 궤적의 복사본이 된다. 증강 전략에서 "리플레이 재렌더링은 궤적 중복이라 유효 증가가 sublinear"로 판정한 논리가 **raw 수집에도 동일하게 적용**된다.
- 비용도 선형으로 늘어난다(960편 = 53GB, 4인 각 3시간).
- 결론: 늘려야 하는 것은 편수가 아니라 **축**(시작 구역·방해꾼 비율·두 자릿수 번호·복구 케이스)이다. 다만 50k~100k라는 목표 자체도 휴리스틱이므로 사전 확정하지 않는다.

**트랜치 수집 채택 — 사전 계산 대신 learning curve로 판정**

- BC 데이터 충분성은 사전에 확정되지 않으므로 1차 200편 → 학습 → 도달률 측정 → 곡선 기울기로 2차 규모 결정.
- 1차에서 40%대면 편수 문제가 맞고, 70%대 정체면 편수를 늘려도 오르지 않는다(축을 바꿔야 한다). **이 구분을 960편 다 찍고 나서 하면 되돌릴 수 없다.**
- PRD §11 손절 기준이 "녹화 시간 + 소액 학습비"이므로 중간 학습을 반복할 여력이 있다는 점이 이 방식의 전제다.

**태스크 배분 — `CollectAndReturnTray` 0편 문제 해소**

- 실측 결과 `CollectAndReturnTray`가 **0편**인데 21단계에서 `collect and return the tray` 문형을 화이트리스트에 **신설**해둔 상태였다. 이대로면 §3.1이 해소하려던 "정책이 처음 보는 지시문" 불일치가 **방향만 바꿔 남는다.**
- 배분 확정: **`Serve` 170편(승계 11 포함 → 159편 추가) / `CollectAndReturnTray` 30편.** collect는 "빈 트레이 → 반납대" 단일 왕복이라 궤적 분산이 작아 좌석 12개를 훑을 필요가 없다.

**추가 학습 방식 — 이어 학습 기각, 매 트랜치 전체 재학습**

사용자의 "HF에 올린 200편 모델을 받아 200편 더 학습해도 위험한가" 질문에 대한 판정:

- **HF 경유 여부는 위험과 무관하다.** 체크포인트가 로컬에 있든 HF에 있든 학습 절차는 동일하다.
- 위험도는 **무슨 데이터로 이어 붙이느냐**로 갈린다: 추가분만 학습(❌ 과적합·망각) / 전체 재학습(⚠️ 성립하나 미채택) / base에서 전체(✅ 채택).
- **채택의 주된 이유는 안전이 아니라 실험 설계**다. 이어 학습하면 400편 모델의 향상이 데이터 증가 때문인지 학습 횟수 때문인지 **분리되지 않아** 곡선 판정이 무의미해진다. 부차적으로 정규화 통계(`Normalizer`가 데이터셋 통계 사용, §1.2)가 트랜치마다 바뀌는 문제도 있다.
- **선행 발언 정정**: "이어 학습은 위험하다"고 뭉뚱그렸으나, 전체 데이터로 이어 학습하는 것은 기술적으로 성립하며 실무에서 흔히 한다. 우리가 피하는 이유는 이득이 없으면서 변수(초기값 편향)를 하나 더 들고 가기 때문이다.

**HF 업로드 시 전처리기 동반 push 필수 — 조용히 깨지는 경로**

- [serve_xvla.py](file:///C:/mainproject/vla_server/serve_xvla.py)의 `load_policy`가 `make_pre_post_processors(policy.config, pretrained_path=checkpoint, ...)`로 **모델과 같은 경로에서** 전처리 파이프라인(= 정규화 통계)을 로드한다.
- 가중치만 push하면 통계가 딸려오지 않는다. 이때 **에러로 죽는지 base 통계로 조용히 대체되는지 미확인**이며, 후자라면 서버는 정상 기동하는데 모델만 다른 눈금으로 세상을 보게 된다. 1차 학습 시 확인 항목으로 등록했다.
- 추론 전환 자체는 `--checkpoint <repo-id>` 한 줄로 끝난다(인자가 이미 열려 있어 코드 변경 불요).

**데이터셋 저장 위치가 저장소 밖임을 확인**

- `TeleopEpisodeRecorder.ResolveDatasetRoot`가 `Application.persistentDataPath` 기반이라 실제 경로는 `AppData/LocalLow/DefaultCompany/mainproject/ServeModeTeleopDataset`이다. git 추적 밖이고 백업 규약이 없다.
- 편당 55MB 실측(18편 999MB) → 1차 트랜치만으로 약 11GB. 4인이 각자 로컬에 쌓으면 병합 부담이 크므로 **녹화 전 `DatasetRootOverride`를 공유 위치로 통일**하도록 규약화했다.

### 🕒 [2026-07-28 10:54] - vla_spec.md v0.14 — §7 데이터 수집 계획 신설

- **변경 목적**: 녹화 착수 직전, 규모·배분·불변 조건이 작업 이력 문서에만 흩어져 있어 녹화 담당자가 볼 단일 출처가 없던 문제를 해소하고, 스텝 예산 산정 오류를 정정한 뒤 1차 트랜치를 확정한다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.13 → **v0.14**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 23단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **§7.1 신설**: 스텝 예산 산정 정정. 편당 245~299 가정 → **실측 127~157(평균 132)**, 근거는 파일럿 18편 `steps.jsonl` 실측. 원인(녹화 소요 45초를 에피소드 길이로 재사용)과 결과(240편 ≈ 31,700 transition으로 목표 미달) 기재
  - **§7.2 신설**: 트랜치 수집 규약. **1차 200편 확정**(승계 11 포함 → 189편 추가), 배분 **`Serve` 170 / `CollectAndReturnTray` 30**, 제원표(transition 26,400 / 4인 각 35분 / 11GB), 편수보다 우선하는 커버리지 관리 항목 4종
  - **§7.3 신설**: 트랜치 병합 불변 조건 4종(`schemaVersion=3` / yaw·pitch 눈금 / 512×288 / 배지 관측 렌더)과 위반 시 앞 트랜치 무효 경고. 수정 전 7편 제외 전례를 근거로 기재. `pos_weight` 재계산 조건 명시
  - **§7.4 신설**: 재학습 규약. 매 트랜치 `xvla-base`에서 전체 재학습, **이어 학습 금지**. 세 방식 비교표와 채택 근거(실험 설계 > 정규화 통계 > 비용) 기재
  - **§7.5 신설**: 체크포인트 보존 규약. HF private·트랜치별 분리·**전처리기 동반 push 필수**·라이선스(Apache 2.0). 전처리기 누락 시 동작을 🔴 1차 학습 확인 항목으로 등록
  - **§7.6 신설**: 데이터셋 저장 위치가 저장소 밖임을 명시하고 `DatasetRootOverride` 공유 위치 통일을 녹화 선행 조건으로 규약화
  - **문서 헤더**: 버전 v0.13 → **v0.14**, 변경 요약 1행 추가
- **코드·씬 변경 없음** (문서 전용)
- **후속**: ① `DatasetRootOverride` 공유 위치 통일 → ② 1차 트랜치 189편 녹화 착수 → 병렬로 ③ LeRobot 데이터셋 변환기 구현(현재 `vla_server/`에는 추론 서버만 존재) ④ #7 평가 시드 결정론 검증

---

## 📌 24단계: 관측 뷰 구성 결정 — 3뷰 복제 폐기와 단일 주 시점 동결

### 사용자 지시 프롬프트

> 변환기를 만드는 이유가 뭐야
>
> image2/image3 문제부터 결정하자
>
> 그럼 사진 한장으로 이미지 3개를 처리한다는거야?
>
> 응 진행해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**문제 정의 — 추론 서버가 "배관 검증 용도"로 남겨둔 복제가 그대로 남아 있었다**

- `xvla-base`는 `image`/`image2`/`image3` 세 개의 시각 입력을 받는데 우리 관측 카메라는 1대다. [serve_xvla.py](file:///C:/mainproject/vla_server/serve_xvla.py)는 같은 프레임을 3개 키에 복제 투입하고 있었고, 주석이 스스로 "배관 검증 용도"라고 인정하고 있었다.
- 변환기(LeRobot 데이터셋 생성)를 만들려면 학습 데이터의 이미지 키 구성을 정해야 하는데, §1.1의 "학습·추론 동일" 원칙상 이 결정이 추론 경로까지 함께 묶인다. **변환기 착수 전에 결정해야 하는 항목**이었다.

**코드 실측 — X-VLA는 결측 뷰를 네이티브 지원한다**

`lerobot/policies/xvla/modeling_xvla.py`를 직접 읽어 확인:

- `_prepare_images`: `present_img_keys = [key for key in self.config.image_features if key in batch]` — **배치에 있는 키만** 사용하고, 전부 없을 때만 에러를 낸다. 빈 슬롯은 0으로 패딩하되 **마스크를 0으로** 세운다.
- `forward_vlm`: `valid_images = flat_images[flat_mask]` → `self.vlm._encode_image(valid_images)`. **마스킹된 슬롯은 이미지 인코더에 진입조차 하지 않는다.**
- `_merge_input_ids_with_image_features(image_features[:, 0], ...)` — **0번 뷰가 텍스트 토큰과 병합되는 주 시점**이고 1번 이후는 `aux_visual_inputs`(보조)다. 단일 카메라는 `observation.images.image`에 넣어야 맞다.
- `configuration_xvla.py`에 `empty_cameras` 필드가 별도로 존재 — 카메라 수가 모자란 embodiment 연결은 **설계된 사용법**이다.

**A/B 실측 (스크래치패드 독립 프로브, 프로젝트 소스 미변경 상태에서 선행)**

| 구성 | 투입 키 | 지연(10회 중앙값) | 출력 형상 |
|---|---|---|---|
| 3뷰 복제 | image, image2, image3, state | 586.9ms | (30, 20) |
| **1뷰** | **image, state** | **512.9ms** | (30, 20) 동일 |

- **전처리 파이프라인이 누락 키를 허용함을 확인** — 이것이 B안의 유일한 미검증 리스크였고 해소됐다.
- 측정에 합성 이미지가 아니라 **실녹화 프레임**(`.rgb` RGB24 512×288, bottom_left → 상하 반전 복원)을 투입했다.

**선행 발언 정정 — 절감 규모를 과장했었다**

- "인코더를 3번 돌리는 건 큰 낭비"라고 했으나 실제 절감은 **74ms(12.6%)** 였다. 역산하면 **이미지 인코딩 1회 ≈ 37ms**, 나머지(플로우 매칭 디코더 + 전처리) ≈ **476ms(81%)** 다.
- **지연의 지배적 요인은 비전 인코더가 아니라 액션 디코더**다. 청크 30스텝을 반복 생성하는 구간이 시간을 다 쓴다.
- 함의: §1.1.6은 공짜로 얻는 이득이지 **차단 항목 #2의 대책이 아니다.** #2를 완화하려면 디코더 쪽(플로우 매칭 스텝 수·정밀도·청크 크기)을 봐야 한다. 이 분해를 §2.2에 기록해 다음 사람이 엉뚱한 곳을 파지 않게 했다.

**`num_image_views`는 3 유지 판단**

1로 줄이면 보조 시점 경로 자체가 사라져 사전학습 구조에서 더 멀어진다. 슬롯을 비워두는 편이 모델이 이미 아는 상태이며, 마스킹된 슬롯은 어차피 연산 비용이 없다.

**부수 발견 2건 — config 실측 중 스펙과의 불일치**

1. **`max_action_dim=20` 확인 완료** — `output_features.action.shape = [20]`, 출력 형상 `(30, 20)`. §2.1에 "미확인 값"으로 남아 있던 항목이 사실로 확정됐다.
2. **⚠️ `STATE` 정규화가 `IDENTITY`** — `normalization_mapping: {STATE: IDENTITY, ACTION: MEAN_STD, VISUAL: IDENTITY}`. §1.2의 "Normalizer가 데이터셋 통계로 정규화한다"는 서술은 **행동에만 해당**하고 상태는 원시 단위 그대로 들어간다. 그런데 우리 5차원은 `s2`(yaw rate, ±180 deg/s)가 `s3`(0/1)보다 **두 자릿수 크다.** 미정규화 투입 시 yaw가 이산 신호를 압도할 수 있어 **차단 항목 #11로 신규 등록**했다(잠정 권고 A: 파인튜닝 config에서 `MEAN_STD` 전환). 녹화는 막지 않는다 — 어느 안이든 디스크 기록값은 동일하다.

**구현 순서 — 측정 먼저, 소스 수정은 그 다음**

프로젝트 소스를 먼저 고치지 않고 스크래치패드 독립 프로브로 A/B를 확보한 뒤, 결과가 나온 다음에 `serve_xvla.py`를 수정했다. 수정 후에는 모델 로드 없이 `build_observation`만 스텁 config로 호출해 주 시점 1개·상태 8차원 패딩을 검증했다(PASS).

### 🕒 [2026-07-28 11:20] - vla_spec.md v0.15 — §1.1.6 관측 뷰 규약 동결 및 추론 경로 반영

- **변경 목적**: LeRobot 변환기 착수 전, 학습·추론 양쪽의 이미지 키 구성을 확정하고 추론 서버에 남아 있던 "배관 검증 용도" 복제를 제거한다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.14 → **v0.15**)
  - [serve_xvla.py](file:///C:/mainproject/vla_server/serve_xvla.py) (수정 — 3뷰 복제 → 단일 주 시점)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 24단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **§1.1.6 신설·동결**: 세 안 비교표(A 복제 폐기 / **B 단일 주 시점 채택** / C 카메라 증설 기각), 모델의 결측 뷰 지원 코드 근거, `num_image_views=3` 유지 판단, A/B 실측표, 학습·추론 동일 적용 표
  - **§1.2.1 신설**: `STATE=IDENTITY` 실측과 채널 간 스케일 격차표, 선택지 A/B/C와 잠정 권고, 해소 시점(파인튜닝 config 작성 전)
  - **§2.1**: `max_action_dim=20`을 "미확인 값" → **실측 확인**으로 전환
  - **§2.2**: 지연 분해표 신설(인코딩 37ms/회 vs 디코더 476ms). **"§1.1.6은 #2의 대책이 아니다"** 를 명시해 오해 차단
  - **§6**: 차단 항목 **#11 신규 등록**. 잔여를 #2·#5·#7·#11 넷으로 정리하고 **"넷 중 어느 것도 녹화를 막지 않는다"** 와 그 근거를 추가
  - **`serve_xvla.py`**: `PRIMARY_IMAGE_KEY` 상수 신설(규약 근거를 주석으로 명시), `build_observation`이 주 시점 키만 투입하도록 축소. 체크포인트가 키 이름을 바꿀 경우를 대비해 **선언 순서 첫 이미지 키로 폴백**하는 방어 분기 포함
- **검증**: 스텁 config로 `build_observation` 호출 → 투입 키 `['observation.images.image', 'observation.state']`, 상태 8차원 제로 패딩 확인 (PASS)
- **후속**: ① #11 팀 결정(파인튜닝 config 전) ② LeRobot 변환기 구현 — `observation.images.image` 단일 키 생성 준수 ③ `DatasetRootOverride` 공유 위치 통일 후 1차 트랜치 189편 녹화 착수

---

## 📌 25단계: LeRobot 변환기 구현 — 승계 11편으로 파이프라인 정합성 검증

### 사용자 지시 프롬프트

> 응 변환기 만들어줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**변환기의 역할 — 포맷 어댑터이자 계약 구현체**

레코더 출력(`manifest.json` + `steps.jsonl` + `frames/*.rgb`)과 `LeRobotDataset`(parquet + 이미지 + `meta/`)은 구조가 달라 그대로 먹일 수 없다. 그런데 변환기는 단순 포맷 변환기가 아니라, **지금까지 문서로만 있던 계약들이 처음 코드가 되는 지점**이다 — §1.1.6 단일 뷰, §1.1 학습·추론 동일 리사이즈, §1.2 원시 단위 저장, §2.1 채널 순서, §4 힌트 보존, §7.3 스키마 검사.

**설계 판단 4건**

| 판단 | 근거 |
|---|---|
| 상태·행동을 **네이티브 5차원**으로 저장 | 체크포인트 패딩 차원(8/20)은 정책 관심사다. 미리 패딩하면 데이터셋 통계가 **상수 0 채널로 오염**된다 |
| **터미널 관측 제외** | 마지막 스텝은 `hasAction=false`로 (관측, 행동) 쌍이 없다. manifest의 `actionCount = stepCount − 1`과 일치 |
| 이미지 **무손실 PNG** (`use_videos=False`) | 배지 숫자가 수 픽셀이라 코덱 손실을 기본값으로 두지 않았다. 실측 결과 200편 환산 1.3GB로 mp4 없이도 감당 가능 |
| 힌트를 **정수 열로 저장** | §4가 "정답 힌트는 디스크에 항상 저장, dropout은 로더가 수행"을 요구한다. 문자열은 피처로 검증되지 않으므로 어휘 5종을 정수 인코딩 |

**`--since` 필터 — 배지 수정 전후를 가르는 유일한 수단**

배지 관측 렌더 수정(§1.1.4) 적용 여부가 manifest에 남지 않는다. 녹화 시각으로 대신 가를 수밖에 없어 `--since`를 두었고, 경계 `2026-07-28`(UTC)에서 **수정 전 7편 / 수정 후 11편**이 정확히 갈리는 것을 확인했다(07-27 7편, 07-28 11편, 합계 1,457스텝 — §2.1 기록과 일치).

**검증 — 변환분이 원본 통계를 재현했다**

| 지표 | 스펙 기록(원본) | 변환 후 | |
|---|---|---|---|
| interact 양성률 | 24/1457 = 1.65% | 24/1446 = **1.66%** | ✅ 분모 차 = 터미널 11 |
| `pos_weight` | 60 | **59** | ✅ |
| `\|a3\|` ≥ 0.01 | 54% | **54%** | ✅ |
| `\|a2\|` p99 | 1.000 | **1.000** | ✅ |

필드 매핑이 옳다는 강한 증거다. 추가로 `LeRobotDataset` 되읽기(11 에피소드 / 1,446 프레임 / fps 10)와 **정책 전처리기 통과**(`observation.language.tokens` 생성까지)를 확인했다.

**우려했던 이중 정규화는 없었다**

학습은 float32 `[0,1]`, 추론은 uint8 `0~255`로 이미지가 들어와 스케일 불일치를 의심했으나, `XVLAImageToFloatProcessorStep`이 양쪽을 동일 결과로 처리함을 실측했다(전처리 후 값 범위·평균 완전 일치).

**부수 발견 — 모델이 내부에서 224×224로 한 번 더 줄인다**

`configuration_xvla.resize_imgs_with_padding = [224, 224]`이며 `_prepare_images:319`가 모든 뷰에 `resize_with_pad`를 건다. **`input_features`가 (3,256,256)이어도 모델이 실제로 보는 것은 224×224다.**

- **§1.1.4의 판독 검증이 256×256에서 수행돼 12.5% 낙관적이었다.** 12m 판독이 224에서도 성립하는지는 미확인.
- 데이터 유효성 문제는 아니다 — 변환기와 `serve_xvla`가 같은 전처리를 하고 224 축소는 양쪽 모두 모델 내부에서 일어난다.
- 검토 결과 **종횡비 보정은 이득이 아니다**: 512×288을 직접 넣으면 레터박스 224×126이 되어 세로 해상도가 오히려 낮아진다(×0.778 → ×0.4375). 현행 경로가 숫자 판독에 유리하다.

**#11(STATE 정규화)의 실증 근거 확보**

데이터셋 통계에서 `yaw_angular_velocity` std **60.174** vs `hand_occupied` std **0.437** — **137배** 격차가 실제 데이터로 확인됐다. §1.2.1의 우려가 이론이 아님이 입증됐다.

### 🕒 [2026-07-28 11:47] - LeRobot 변환기 신규 구현 및 vla_spec v0.16

- **변경 목적**: 1차 트랜치 녹화와 병렬로 학습 파이프라인 입구를 만들어, 200편을 다 찍은 뒤 포맷 불일치를 발견하는 최악을 방지한다
- **수정/추가된 파일**:
  - [convert_to_lerobot.py](file:///C:/mainproject/vla_server/convert_to_lerobot.py) (**신규**)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.15 → **v0.16**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 25단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **`convert_to_lerobot.py` 신규**: 에피소드 선별(`screen_episode` — 6종 제외 사유), 프레임 복원(`decode_frame` — bottom_left 반전), 모델 입력 변환(`to_model_input` — 추론 경로와 동일 연산), 피처 스키마(`build_features`), 에피소드 적재(`convert_episode`). 한 편이 깨져도 나머지를 살리고 사유를 끝에 모아 보고하는 구조. `--dry-run` / `--since` / `--image-size` 옵션
  - **§7.7 신설**: 변환기 규격표(7개 계약의 준수 방식), 선별 규칙, 변환 실측(11편 → 1,446프레임 / 70MB / 200편 환산 1.3GB), 검증 결과표, **JPEG 라운드트립 미결**을 로더 단계 🟡로 명시
  - **§1.1.6**: 학습 경로 항목을 "변환기 구현 시 준수" → **구현 완료(§7.7)** 로 갱신
  - **§1.1.7 신설**: 모델 내부 224×224 재리사이즈 발견, 단계별 해상도표, §1.1.4 검증이 낙관적이었다는 기록, 종횡비 보정이 이득이 아닌 이유
  - **§1.2.1**: 데이터셋 통계 실측표 추가(yaw std 60.174 vs hand 0.437 = **137배**) — #11의 실증 근거
- **후속**: ① #11 팀 결정 ② JPEG 라운드트립 품질 계수 결정(로더 구현 시) ③ 224×224 기준 판독 재검증 ④ `DatasetRootOverride` 통일 후 1차 트랜치 189편 녹화 착수

---

## 📌 26단계: 모델 실입력 224×224 판독 재측정과 프레임 방향 미검증 항목 등록

### 사용자 지시 프롬프트

> 왜 모델 내부에서 224x224로 줄이는거야? 그래도 번호 읽는데에는 문제 없는거지?
>
> 근데 우리 녹화파일 저장하는게 rgb파일로 저장하는거 아니야? rgb는 몇인거야 그럼
>
> 그럼 맨처음에 녹화할땐 rgb로 되고 그다음에 png로 변환이 되는거야?
>
> 상하는 왜 바꿔서 변환하는거야?
>
> 응 미검증 항목으로 올려줘 / 둘 다 반영해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**224의 이유 — 백본 위치 임베딩에 묶여 있다**

`florence_config.vision_config` 실측: `model_type=davit`, `patch_stride=[4,2,2,2]`(총 32배 다운샘플), `image_pos_embed={'type': 'learned_abs_2d'}`.

- 224 ÷ 32 = **7×7 특징 격자**이고 학습된 절대 2D 위치 임베딩이 그 격자에 맞춰져 있다. 256을 넣으면 8×8이 되어 격자마다 붙는 위치 임베딩이 어긋난다.
- 그래서 모델이 입력 크기와 무관하게 백본 native 해상도로 되돌린다. §1.1.2의 "해상도 상향은 Florence-2 백본의 패치 그리드·위치 임베딩과 결부된 아키텍처 변경"이라는 서술의 실체가 이것이다.

**224 판독 재측정 — 추측 대신 실제 프레임으로 판정**

`debugTargetDistance` + `targetVisible`로 12m·8m 근처 프레임을 골라, 모델 내부 경로(`resize_with_pad`)를 그대로 적용해 256×256과 나란히 렌더했다.

- **12m: `6` `8` `3` / 8m: `6` `1` `8` `3` — 256에서 읽히는 숫자가 224에서도 전부 읽힌다.** 윤곽이 약간 무를 뿐이다.
- §1.1.4의 배지 확대(누적 3.2배)가 12.5% 축소를 흡수할 여유를 만들어놨다는 뜻이다.
- **한계 2건을 함께 기록**: ① 사람 눈 기준이지 모델 기준이 아니다(최종 판정은 학습 후 도달률) ② 두 자릿수는 표본이 없어 미확인.

**부수 발견 — 승계 11편의 타깃이 전부 한 자릿수다**

두 자릿수 판독을 재보려다 발견했다. 11편의 지시문이 `serve customer {1,2,3,4,7,9}`로 **두 자릿수 0%**다.

- §7.2가 "두 자릿수 40% 이상"을 커버리지 요건으로 두었는데, 승계분이 0%이므로 **189편 추가분에서 약 42%를 두 자릿수로 채워야** 트랜치 200편 기준 40%에 닿는다.
- 두 자릿수 표본이 없으면 224 판독 재측정 자체가 불가능하다는 의존 관계도 함께 명시했다.

**녹화 파일 포맷 체인 정리 (사용자 문의 대응)**

| 단계 | 포맷 | 해상도 | 손실 |
|---|---|---|---|
| 녹화 | `.rgb` (RGB24 생픽셀, 442,368B = 512×288×3) | 512×288 | 없음 |
| 변환 | PNG | 256×256 | **리사이즈에서만** 발생, PNG 압축 자체는 무손실 |
| 모델 내부 | — | 224×224 | 〃 |

- 원본 `.rgb`는 변환 후에도 **삭제되지 않는다.** 체크포인트가 바뀌면 재녹화가 아니라 재변환으로 끝내기 위한 보존분이다(200편 기준 원본 11GB + 변환본 1.3GB).
- 추론은 이 체인을 타지 않는다 — `EncodeToJPG`로 바로 전송하므로 **학습에 없는 JPEG 아티팩트가 추론에만 있다**(§7.7 JPEG 라운드트립 미결의 근거).

**상하 반전의 이유와 그 과정에서 발견한 미검증 항목**

- GPU 텍스처 메모리는 행 0이 화면 맨 아래, 이미지 포맷은 행 0이 맨 위다. 레코더는 `AsyncGPUReadback`으로 GPU 순서를 가공 없이 쓰므로 `.rgb`는 `bottom_left`다.
- **녹화 시점에 뒤집지 않는 것은 의도된 설계**다 — 10Hz × 442KB를 메인 스레드에서 뒤집으면 `AsyncGPUReadback`을 쓴 목적(메인 스레드 정지 회피)을 깎아먹는다. 규약을 manifest에 기록하고 뒤집기는 오프라인 변환으로 미룬다.
- 안 뒤집으면 모델이 천장을 바닥으로 배우고, **숫자가 상하 반전되어 다른 글리프가 된다**(`6`↔`9`). 이 태스크의 핵심 신호가 무너진다.
- **미검증 발견**: 녹화는 `AsyncGPUReadback`, 추론은 `ReadPixels`→`EncodeToJPG`로 **서로 다른 캡처 API**를 쓰는데 방향 일치를 확인한 적이 없다. 어긋나면 학습은 똑바로 배우고 추론은 거꾸로 보게 되며, **에러 하나 없이 성능만 조용히 무너진다.** 차단 항목 **#12**로 등록했다.

### 🕒 [2026-07-28 12:55] - vla_spec v0.17~v0.18 — 차단 항목 #12 등록 및 224 판독 재측정 반영

- **변경 목적**: 모델 실입력이 224임을 발견한 뒤 판독 가능 여부를 실측으로 닫고, 그 과정에서 드러난 프레임 방향 미검증 항목과 두 자릿수 표본 부재를 기록한다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.16 → **v0.18**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 26단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **§1.1.8 신설 (v0.17)**: 관측 프레임 방향 정합. 경로 3종의 행 원점 표(녹화 확인 / 변환 확인 / **추론 미확인**), 방향이 어긋나는 구조적 이유, 레코더가 녹화 시점에 뒤집지 않는 성능 근거, 증상(무증상 성능 저하), 확인 방법(수신 JPEG 덤프 육안 확인), 데이터 유효성 무영향 명시
  - **§6 (v0.17)**: 차단 항목 **#12 등록**. 잔여를 #2·#5·#7·#11·#12 **다섯**으로 갱신하고 "다섯 중 어느 것도 녹화를 막지 않는다"의 근거를 항목별로 재작성
  - **§1.1.7 (v0.18)**: "224 판독 미확인" → **재측정 결과로 대체**. 12m·8m 비교표, 배지 확대가 여유를 만들었다는 해석, 한계 2건(두 자릿수 미확인 / 사람 눈 기준이지 모델 기준 아님)
  - **§7.2 (v0.18)**: 커버리지 항목에 **"승계 11편 두 자릿수 0%"** 경고와 필요 비율(추가분 189편 중 약 42%) 추가. 두 자릿수 표본이 §1.1.7 재측정의 전제라는 의존 관계 명시
- **코드 변경 없음** (측정·문서 전용). 추론 서버 JPEG 덤프 플래그는 Unity 왕복 테스트 시 함께 붙인다
- **후속**: ① `DatasetRootOverride` 공유 위치 통일 → 1차 트랜치 189편 녹화 착수(**두 자릿수 42% 이상 유의**) ② #11 팀 결정 ③ #12는 Unity 추론 왕복 테스트 시 확인

---

## 📌 27단계: 포장 스크립트 구현 — 저장·전송 규약 확정과 DatasetRootOverride 철회

### 사용자 지시 프롬프트

> 저거 녹화 파일을 구글드라이브에 연동 못시키나? 그게 더 좋을거 같은데
>
> 나 구글드라이브 용량 1테라짜리야
>
> 그럼 모드랑 세션별로 분류해서 올라가는거지?
>
> 근데 그럼 내가 구글드라이브 주소 주면 다른 사람들도 거기로 자동으로 올라가는거야?
>
> 근데 이 방식이면 그냥 로컬파일에 저장시키고 나중에 합치는게 더 나은거 아니야?
>
> 응 포장 스크립트 만들어줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**클라우드 직접 동기화 기각 — 녹화 쓰기 경로에 끼면 안 된다**

- 레코더는 10Hz × 442KB = **초당 약 4.3MB를 연속으로** 쓴다. Drive 데스크톱 앱의 스트리밍 모드는 가상 파일시스템이라 쓰기 지연이 튄다.
- 현재 전 편 `droppedFrameCount`·`droppedTickCount`가 0인데 이를 깨뜨릴 이유가 없다. `AsyncGPUReadback`으로 메인 스레드 정지까지 피해놓은 설계라, 디스크 I/O에서 막히면 그 이득이 사라진다.
- **결과적으로 §7.6의 `DatasetRootOverride` 공유 위치 통일 지침을 철회**했다. 같은 이유(네트워크/가상 경로가 쓰기 경로에 낀다)가 그대로 적용되기 때문이다. 이 항목은 그동안 "녹화 착수의 유일한 선행 조건"이었는데, 조건 자체가 사라졌다.

**포장의 목적은 용량이 아니라 파일 개수였다 (사용자 1TB 언급으로 논거 정정)**

- 처음엔 압축률 6:1(10.1GB → 1.5GB)을 절약 근거로 들었으나, 사용자가 1TB 보유임을 밝히면서 그 논거는 무의미해졌다.
- **남는 이유는 개수다**: 200편 = 소파일 **26,000여 개**. 어떤 전송 수단이든 그대로 옮길 수 없고, 특히 Drive 동기화는 개별 파일마다 API 왕복이 있어 수만 개에서 극도로 느려진다. zip으로 **200개**가 된다.
- 압축은 편당 1초에 딸려오는 덤으로 재정의했다.

**사용자 지적 수용 — 실시간 동기화는 규모에 안 맞는 과설계였다**

> "이 방식이면 그냥 로컬파일에 저장시키고 나중에 합치는게 더 나은거 아니야?"

- 189편 × 45초 ≈ 2.4시간, **4인 분담 시 1인 약 35분**. 하루면 끝나는 작업이다. 증분 업로드·진행 모니터링은 몇 주짜리 수집에나 맞는 장치였다.
- 필요한 것은 **포장과 전송** 둘뿐이며, 전송 수단은 무관(Drive·NAS·USB)하다고 규약을 단순화했다.
- **커버리지도 모니터링에서 사전 분배로 전환**했다. 녹화 중 두 자릿수 비율을 세다가 부족분을 나중에 채우면 재녹화를 부른다. 착수 전에 "2인은 10~15번, 2인은 1~9번"으로 나누면 요건이 설계로 충족된다. 좌석도 동일 — 승계 11편이 12개 중 **10종만 덮었고 `Seat_01_West`·`Seat_04_East`가 비어 있음**을 집계로 확인해 우선 배정 대상으로 지정했다.

**구글 드라이브 공유의 실제 동작 정리 (사용자 문의 대응)**

- 링크만 공유해서는 자동 업로드가 안 된다. 각자 데스크톱 앱 설치 + 편집자 권한 + "내 드라이브에 바로가기 추가"가 모두 필요하다.
- **개인 드라이브는 업로더의 할당량에 잡힌다** — 폴더 주인의 1TB가 아니라 올린 사람의 15GB를 쓴다. 1인 47편 × 8MB ≈ 370MB라 문제는 없으나, 압축을 안 하면 1인 2.4GB가 된다.
- 결론적으로 **웹 브라우저 드래그 업로드**를 권했다. 앱 설치·동기화 데몬이 없으니 위의 I/O 간섭 우려도 원천적으로 사라진다.

**포장 스크립트 설계**

| 결정 | 근거 |
|---|---|
| **에피소드 1편 = zip 1개** | 세션 단위로 묶으면 파일이 60~70개로 줄지만 업로드 1건 실패 시 잃는 양이 커진다. 200개는 어차피 부담이 아니다 |
| zip 내부에 **전체 상대 경로** 포함 | 여러 사람 결과를 한곳에 풀면 트리가 그대로 복원된다. Drive에서 폴더를 잘못 옮겨도 zip이 자기 위치를 안다 |
| **실패 에피소드도 포장** | 복구 행동 분석 여지가 있고, 학습 제외 판정은 변환기(`screen_episode`) 몫이다. 포장이 거르는 것은 **녹화 중 끊긴 반쪽 파일**뿐 |
| **작업자 폴더 층** | manifest에 녹화자 필드가 없다. 레코더를 건드리지 않고 폴더로 대신한다(`git config user.name`) |
| `.zip.part` 임시 이름 후 rename | 중간에 끊긴 zip이 정상 파일로 남아 다음 실행에서 "이미 있음"으로 건너뛰어지는 것을 막는다 |
| 커버리지 집계 출력 | §7.2 요건을 각자 즉시 확인할 수 있게 번호·좌석 분포와 두 자릿수 비율(40% 미달 시 경고)을 출력 |

**구현 중 발견**: `orderNumber`가 **문자열**로 기록된다(`"1"`). 첫 구현이 `isinstance(int, float)`로 검사해 전량 탈락시켰고, 집계가 조용히 비어 나오는 것을 dry-run에서 발견해 수정했다.

**왕복 검증**

18편 포장(997MB → 166MB, **6.0:1**) → 재실행 시 18편 전부 "이미 있음"으로 건너뜀(증분 동작) → 한 폴더에 전부 해제 → `Serve/session_*/episode_*` 트리 18편 복원 → 변환기 실행 결과가 **원본에서 돌린 것과 동일**(11편 채택 / 7편 `before_cutoff` 제외). 녹화 → 포장 → 전송 → 해제 → 변환 파이프라인이 닫혔다.

### 🕒 [2026-07-28 13:21] - 포장 스크립트 신규 구현 및 vla_spec v0.19

- **변경 목적**: 4인 분담 녹화분을 한곳에 모으는 경로를 확정하고, 녹화 쓰기 경로에 동기화를 끼우지 않도록 저장 규약을 재정의한다
- **수정/추가된 파일**:
  - [package_episodes.py](file:///C:/mainproject/vla_server/package_episodes.py) (**신규**)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.18 → **v0.19**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 27단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **`package_episodes.py` 신규**: 작업자 결정(`resolve_operator` — git user.name), 무결성 검사(`check_integrity` — isComplete·프레임 수·steps 행 수 삼중 대조), 포장(`pack_episode` — 전체 상대 경로 + `.zip.part` 원자적 교체), 커버리지 집계(`summarize_coverage`). `--dry-run` / `--root` / `--operator` 옵션. 레코더 기본 경로를 기본값으로 두어 팀원이 경로를 찾지 않아도 되게 함
  - **§7.6 전면 재작성**: 제목을 "데이터셋 저장 위치 🔴 팀 통일 필요" → **"저장·포장·전송 규약 ✅"**. `DatasetRootOverride` 공유 위치 통일 **철회**와 근거(4.3MB/s 쓰기 경로), 포장→전송→병합 흐름도, 규약표 6항목, 실패 에피소드 포장 방침, 작업자 폴더 근거, 왕복 검증 결과
  - **§7.2**: **커버리지 사전 분배표** 추가(2인 10~15번 / 2인 1~9번), 미덮인 좌석 2종 지정, 포장 스크립트가 집계를 출력한다는 안내
- **후속**: ① **녹화 착수 가능 — 선행 조건 없음** ② #11 팀 결정 ③ #12는 Unity 추론 왕복 테스트 시 확인

---

## 📌 28단계: 힌트 조준점 수정 — 발밑에서 배지 높이로

### 사용자 지시 프롬프트

> 녹화할때 규칙 같은게 있으려나 (…) 손님을 찾을때 좌우를 좀 여러번 두리번 거려야 한다던가 대각선으로 이동하지 말라던가
>
> 힌트가 뭘 말하는거야 / 너가 말하는 조준점이 뭘 말하는거야
>
> 응 수정안 잡아줘 / 응 유니티 켜져있어 / 응 수정해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**시연 규율 검토 중 발견 — 힌트 라벨이 체계적으로 틀리고 있었다**

녹화 규칙을 근거 위에 세우려고 승계 11편의 시연 스타일을 실측하다가 발견했다. 접근 단계에서 **11/11편 전부 마지막 약 5.7m가 `hint=not_visible`** 로 기록돼 있었는데, 손님도 배지도 화면에 멀쩡히 보이는 구간이었다.

원인은 `TryEvaluateVisibleDirection`이 **손님 루트 트랜스폼(발밑, y+0.01)** 을 조준점으로 쓰는 것이었다. 카메라 눈높이는 2.35m다.

```
이탈 거리 = 2.34m / tan(30° − 시선각),  시선 평균 +8° → 5.79m
실측 재소실 거리 중앙값 5.7m — 일치
```

**설계 과정에서 내 판단을 두 번 뒤집었다**

1. 처음에 "배지(3.43m)를 조준하면 광선이 통과해 뒤 벽에 맞아 항상 차단 판정이 난다"며 상체(1.8m) 타협안을 제시했다. **틀렸다** — `Physics.Raycast(..., ray.magnitude, ...)`가 광선 길이를 조준점에서 끊으므로 뒤 지오메트리는 잡히지 않는다.
2. Unity 실측 결과 **손님 프리팹 5종에 콜라이더가 아예 없었다.** 자기 몸에 막힐 일도 없어 상체로 타협할 이유가 완전히 사라졌다.

→ 조준점을 **배지 높이(루트 +3.42m)** 로 확정했다.

**Unity 실측으로 확보한 수치**

| 항목 | 값 |
|---|---|
| 손님 프리팹 콜라이더 | **5종 전부 없음** |
| 본 높이(기립) | `Head_jnt` 2.04m / `Neck_jnt` 1.96m / `Hips_jnt` 1.04m |
| StatusCanvas | 루트 + 2.7m (`_headHeight`) |
| OrderBadge | 캔버스 + 72px × 0.01 = **+0.72m** → 루트 + **3.42m** |

**배지를 택한 근거 3가지**: ① 모델이 실제로 판독하는 지점 ② 캔버스가 루트에 고정 오프셋이라 포즈와 무관하게 결정론적(관측 확대 ×2도 RectTransform 스케일이라 높이 불변) ③ **§1.1.5가 정확히 이 높이로** 12좌석 접근 경로 스윕을 이미 마쳐 검증 자산을 재사용할 수 있다.

**검증 — 씬 지오메트리에 판정 로직 재현**

레코더와 동일한 프러스텀 + 레이캐스트 판정을 실제 씬에 재현해, 배선대→좌석 접근선 위 4개 거리(8·5·3·2m) × 좌석 24지점을 평가했다.

| 조준점 | 가시 판정 |
|---|---|
| 발밑 (수정 전) | **17/96 = 18%** — 5m 이하 전부 실패, 8m에서도 6곳이 테이블에 차단 |
| **배지 (수정 후)** | **96/96 = 100%** |

컴파일 에러·경고 0건, EditMode **48/48 통과**.

**시연 규율 — 실측으로 뒷받침되는 것만 규칙화**

| 항목 | 실측 | 판정 |
|---|---|---|
| yaw 클램프율 | 1.80% (임계 5%) | 건전 — 급격한 스윕만 자제 |
| 대각선 이동 | 이동 틱의 27% | **금지하면 안 된다** — `a0`·`a1` 독립 채널이라 자연스럽고, 막으면 행동 분포만 좁아진다 |
| pitch 사용 | 54% | §2.1.1이 "탐색 행동"으로 동결 — 억지로 늘릴 필요 없다 |
| 시작 yaw 분산 | 130° | 좋음, 유지 |
| 마우스 감도 | 2.0 단일값 | 팀 공통 고정 |

**핵심 규칙 — 시연자·모델 판독 거리 격차**: 배지 확대(§1.1.4) 후에도 시연자 화면(1080p)은 홀 전체를, 모델(224px)은 약 14m까지만 읽는다. 실측 최초 인지 거리가 17.7·17.0·16.9·16.2m인 **4편은 모델이 못 읽는 거리에서 목표를 확정**했다. §1.1.2와 같은 문제가 먼 좌석에 남아 있다 → "먼 좌석은 배선대에서 바로 확정하지 말고 홀 안으로 들어가 14m 안에서 번호를 확인한 뒤 이동한다".

**측정 과정의 실수 정정**: 최초 집계에서 `debugTargetDistance`가 `acquire_serving_tray` 단계에서는 **트레이까지의 거리**임을 놓쳐 최초 인지 거리가 3.6m로 나왔다. 단계 필터를 넣어 재측정한 값이 위의 11.4m(중앙값)다.

### 🕒 [2026-07-28 13:51] - 힌트 조준점 수정 및 vla_spec v0.20

- **변경 목적**: 녹화 규율 검토 중 발견한 힌트 라벨 오기록을 189편 녹화 전에 바로잡는다. 힌트는 녹화 시점에 계산돼 파일에 박히고 손님 월드 좌표가 기록되지 않아 **사후 재계산이 불가능**하다
- **수정/추가된 파일**:
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.19 → **v0.20**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 28단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **`CUSTOMER_BADGE_AIM_HEIGHT = 3.42f` 상수 신설** — 값의 출처(`CustomerStatusUI.BuildCanvas`)와 설정-스펙 결합 지점임을 주석에 명시
  - **`ResolveCurrentHintTarget()` → `ResolveCurrentHintTarget(out float aimHeightOffset)`** — 손님(approach 단계)만 3.42f, 트레이·배선대·트레이 스테이션은 0f. XML 주석으로 대상별 보정 여부 근거 기재
  - **`TryEvaluateVisibleDirection(target, aimHeightOffset, out direction)`** — 조준점을 `target.position + Vector3.up * aimHeightOffset`으로 계산해 **프러스텀·레이캐스트 양쪽에 동일 적용**. 광선 길이가 조준점에서 끊긴다는 점을 주석에 기재
  - **`debugTargetDistance`는 루트 기준 유지** — 기존 실측과의 비교 가능성 보존
  - 기존 identity 검사(`hit.transform != target` 등)는 **존치** — 현재 콜라이더가 없어 발화하지 않으나 향후 추가 시 필요한 방어 코드
  - **§4.1 신설**: 수정 전후 비교, 증상과 기하학적 원인, 배지 선택 근거 3가지, 손님 외 대상을 보정하지 않는 이유, 검증 결과표, 승계 11편 처리 방침(그대로 둠 — 영향 1% 미만)
- **후속**: ① 실제 녹화 1편으로 마지막 5m `hint != not_visible` 확인(사람 시연 필요) ② 1차 트랜치 189편 녹화 착수

---

## 📌 29단계: 조준점 실측 확정(2.0m)과 pitch 부호 표기 정정

### 사용자 지시 프롬프트

> 테스트 1편 찍었어 / 그냥 평소 하던대로 찍으면 되는거지? / 다시 찍었어

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**테스트 1편이 FAIL을 잡아냈다 — 189편을 날릴 뻔했다**

28단계에서 넣은 조준점 3.42m(배지 높이)가 실제 녹화 검증에서 실패했다. 접근 단계 마지막 5m 19스텝 중 **11개가 여전히 `not_visible`** 이었다.

**근본 원인 — pitch 부호를 반대로 읽고 있었다**

녹화된 `cameraPose` 쿼터니언을 Unity에 그대로 넣어 실제 앙각을 계산한 결과:

| 기록 `camera_pitch` | 실제 카메라 앙각 |
|---|---|
| +18.2 | **−18.2° (아래를 봄)** |
| −0.8 | +0.8° (위) |

**기록값은 양수가 아래쪽**이며 §1.2·§2.1의 "양수 = 위쪽" 표기가 반대였다. 시연자는 착석 손님에게 다가가며 자연스럽게 고개를 숙이고 있었고, 그래서 높은 곳에 있는 배지(3.42m)가 화면 **위로** 벗어났다. 내가 "위를 보는데 왜 위로 벗어나지"에서 막혀 있었던 이유다.

- §1.1.4의 "의미론적 pitch +80 ↔ 실제 앙각 +80.00°" 검증은 Unity `eulerAngles.x`(양수 = 아래) 기준이라 **자기 일관성만 확인**한 것이었고 방향은 검증되지 않았다.
- **데이터 유효성 문제는 아니다** — 학습·추론이 같은 리그 API를 쓰므로 부호가 일관되고 모델은 있는 그대로 학습한다. **표기만 정정하고 부호는 바꾸지 않는다.** 뒤집으면 §7.3 불변 조건 위반으로 승계 12편이 전량 무효가 되는데 얻는 것은 문서 가독성뿐이다.

**조준 높이를 추론이 아니라 전수 평가로 확정**

한 편·한 좌석으로 상수를 또 바꾸면 같은 실수를 반복하므로, **12편 1,144스텝(좌석 10종)** 의 실제 카메라 자세를 그대로 넣어 후보 높이를 전수 평가했다.

| 조준높이 | 전체 | 근거리(≤5m) | 원거리(>8m) |
|---|---|---|---|
| 0.01m (원래) | 45% | 30% | 46% |
| 1.50m | 19% | 63% | **9%** |
| 1.80m | 51% | 89% | 42% |
| **2.00m** | **67%** | **95%** | **59%** |
| 3.42m (28단계) | 58% | **40%** | 58% |

- 1.5m 이하는 **테이블 상판에 레이캐스트가 막혀** 원거리가 붕괴한다.
- 3.42m는 고개 숙일 때 화면 위로 벗어나 **수정 전보다도 나빴다**.
- 2.0m는 테이블 위이면서 착석 손님 머리 근처라 양쪽을 피한다.

상수명도 `CUSTOMER_BADGE_AIM_HEIGHT` → **`CUSTOMER_HINT_AIM_HEIGHT`** 로 변경했다. 배지 위치가 아니라 **손님을 대표하는 관측 프록시 점**이기 때문이다.

**판단 이력 (같은 항목에서 두 번 뒤집었음을 기록)**: 상체 1.8m(직감) → 배지 3.42m(잘못된 레이캐스트 논거) → **2.0m(전수 실측)**. 두 번째 전환의 논거였던 "배지를 조준하면 광선이 뒤 벽에 맞는다"는 `ray.magnitude`가 광선을 끊는다는 사실을 놓친 오판이었다.

**재검증 PASS**

최장 좌석 `Seat_03_East`(19.0m 출발, 접근 102스텝)로 재녹화:

| 구간 | 가시 |
|---|---|
| **≤5m** | **11/11 = 100%** ← 판정 기준 |
| 5~8m | 13/13 = 100% |
| >8m | 49/78 = 63% (동적 가림, §1.1.5 범위) |
| 전체 | **73/102 = 72%** (수정 전 11편 46~54%) |

2.8m 지점 pitch +30.9°(30° 숙임)에서도 `hint=center` 유지. 컴파일 0건, EditMode 48/48.

### 🕒 [2026-07-28 14:13] - 조준점 2.0m 확정 및 vla_spec v0.21

- **변경 목적**: 28단계 수정이 실제 녹화 검증에서 실패한 원인을 규명하고, 조준 높이를 실측으로 확정한 뒤 그 과정에서 드러난 pitch 부호 표기 오류를 정정한다
- **수정/추가된 파일**:
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정 — 상수값·상수명 변경)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.20 → **v0.21**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 29단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **`CUSTOMER_HINT_AIM_HEIGHT = 2.0f`** — 전수 평가 결과표와 1.5m 이하/3.42m가 각각 실패하는 이유, 좌석·테이블·눈높이 변경 시 재평가 필요를 주석에 명시
  - **§4.1 개정**: 조준점 2.0m로 교체, "후보 높이 전수 평가" 표, 실제 녹화 2편 검증 이력(1차 FAIL / 2차 PASS)과 최장 좌석 구간별 가시율
  - **§1.2.2 신설**: pitch 부호 실측 대조표, 데이터 유효성에는 문제없음, 해석이 바뀌는 항목(클램프 범위·관측 범위), §2.1.1 재해석 필요, **부호를 바꾸지 않는 이유**
  - **§1.2 s4 / §2.1 a3 / 클램프 범위 서술**: "양수 = 위쪽" → **"양수 = 아래쪽"** 으로 정정하고 §1.2.2 참조 추가
- **후속**: ① 1차 트랜치 189편 녹화 착수 — **선행 조건 없음** ② §2.1.1 pitch 해석 재검토(1차 트랜치 데이터로) ③ #11 팀 결정 ④ #12는 Unity 추론 왕복 테스트 시

---

## 📌 30단계: 번호 역순 발급 모드(F1) — 두 자릿수 타깃 수집 수단

### 사용자 지시 프롬프트

> 녹화전에 그 우리가 뒷번호가 타깃으로도 찍어야 하니까 손님들이 나오는게 15번부터 역순으로 나오는 모드도 하나 만들자 f1키를 누르면 역순이 나오게 해줘 이거에 대한 내용을 왼쪽에 모드 설정하는 ui에도 추가해줘
>
> 상수로 하고 진행해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**해결하는 문제**: §7.2가 두 자릿수 타깃 비율 40% 이상을 요구하는데, 정순 발급에서는 **1일차(손님 5명)가 1~5번이라 두 자릿수가 하나도 안 나온다.** 두 자릿수를 모으려면 매번 3일차까지 진행해야 해서 녹화 효율이 크게 떨어진다.

| 모드 | 1일차(5명) | 2일차(10명) | 3일차 이후(15명) |
|---|---|---|---|
| 정순 | 1~5 | 1~10 | 1~15 |
| **역순** | **15~11 (전부 두 자릿수)** | 15~6 | 15~1 |

**구현 구조**

| 파일 | 변경 |
|---|---|
| `OrderManager` | `REVERSE_START_NUMBER = 15` 상수, `_reverseNumbering` 상태, `ReverseNumbering` 프로퍼티, `TrySetReverseNumbering(bool)`, `ResetOrderNumbering()`. `CreateOrder`의 `_nextOrderNumber++`를 방향에 따라 ±1로 분기 |
| `ServeModeBootstrap` | `KEY_TOGGLE_ORDER_DIRECTION = F1`, `ToggleOrderDirection()`, UI **"번호 순서"** 행, `RefreshRecordingUi`에 표시 갱신 |

**안전장치 — 번호 충돌 방지 (설계에서 가장 중요한 부분)**

정순으로 1,2,3을 발급한 뒤 역순으로 전환해 발급기를 15로 되돌리면, 손님이 많을 때 **이미 발급된 번호와 겹친다.** §5.2의 서빙 성공 판정이 `TrayOrderTag 번호 == 손님 주문 번호`라서 **같은 번호 손님이 둘이면 판정 자체가 깨진다.**

→ `TrySetReverseNumbering`이 `_activeOrderCount > 0`이면 **false를 반환하고 전환하지 않는다.** 부트스트랩은 거부 시 상태 메시지로 안내한다(`진행 중 주문 N건이 남아 전환할 수 없습니다 (F3으로 다음 날)`). 녹화·리플레이 중에도 F5와 동일하게 막는다.

**데이터 유효성 검토 — 영향 없음**

- 관측은 "배지에 N이 적힌 손님"이고 **발급 순서는 화면 어디에도 나타나지 않는다.** 13번 배지는 어떻게 발급됐든 동일하게 보인다.
- 좌석은 `FindFreeSeat()`가 무작위 배정이라 번호↔좌석 상관이 생기지 않는다(§5.4).
- **manifest에 모드를 기록하지 않기로 했다** — 번호 분포는 기존 `orderNumber` 필드로 이미 알 수 있고, 필드를 추가하면 schema v3 파일 간 필드셋이 달라져 §7.3 불변 조건 정신에 어긋난다.

**상수 vs 스포너 조회 (사용자 결정)**

역순 시작값 15의 출처는 `CustomerSpawner._dailyMaxCustomers`의 최댓값이다. 스포너에 public 접근자를 뚫어 읽는 안도 제시했으나 `OrderManager → CustomerSpawner` 의존이 새로 생기므로, **상수 + 결합 지점 주석**으로 결정했다. §3이 이미 같은 결합을 문서로 관리하고 있어 일관된다.

**UI 배치**: 행 간격이 36px이라 "작업 종류" 아래에 "번호 순서"를 끼우고 그 아래 6개 행을 전부 36px 내렸다. 패널 높이도 390 → 426으로 키웠다. `CreateTaskTypeDisplay`는 두 번째 사용처가 생겨 `CreateReadOnlyValueDisplay(objectName, initialText)`로 일반화했다(중복 조립 코드 방지).

**실기동 검증 (플레이 모드)**

| 항목 | 결과 |
|---|---|
| UI 초기 표시 | `정순 (1→15) [F1]`, 패널 size (360, 426) |
| 역순 전환 후 손님 5명 | **No.15 · 14 · 13 · 12 · 11** — 전부 두 자릿수 |
| 진행 중 주문 5건에서 전환 시도 | **거부(false)**, 모드 유지 |
| 컴파일 / EditMode | 에러·경고 0건 / **48/48 통과** |

### 🕒 [2026-07-28 14:25] - 번호 역순 발급 모드 구현 및 vla_spec v0.22

- **변경 목적**: §7.2의 두 자릿수 42% 요건을 녹화 중 효율적으로 채울 수단을 만든다. 정순으로는 1일차에 두 자릿수가 전혀 나오지 않는다
- **수정/추가된 파일**:
  - [OrderManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderManager.cs) (수정)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.21 → **v0.22**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 30단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **`OrderManager`**: 역순 발급 상태·상수·전환 API 추가. `HandleDayStarted`가 모드에 맞는 시작값으로 리셋하도록 `ResetOrderNumbering()`으로 일원화. `CreateOrder`는 발급값을 먼저 확정한 뒤 방향에 따라 ±1
  - **`ServeModeBootstrap`**: F1 단축키·`ToggleOrderDirection()`(3중 가드 — 녹화/리플레이/진행 중 주문), UI "번호 순서" 행 추가와 하위 6개 행 36px 하향, 패널 390 → 426, `CreateTaskTypeDisplay` → `CreateReadOnlyValueDisplay` 일반화
  - **§7.2**: "번호 역순 발급 모드" 항목 신설 — 모드별 일차 번호표, 안전장치와 그 근거(§5.2 판정 붕괴), 데이터 유효성 무영향 논거, 결합 지점(§3), 실기동 검증 결과
- **씬 파일 변경 없음** (UI는 런타임 코드 조립 — 프로젝트 규약)
- **후속**: 1차 트랜치 189편 녹화 착수. 두 자릿수 담당자는 **F1로 역순 전환 후** 녹화

---

## 📌 31단계: 수거 지시문 문자열 정정과 수거 녹화 선행 조건 확인

### 사용자 지시 프롬프트

> 트레이 수거도 같이 찍어?
>
> 응 고쳐줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**질문에 답하려고 수거 태스크를 확인하다 불일치를 발견했다**

| | 문자열 |
|---|---|
| §3 동결 화이트리스트 | `collect and return **the** tray` |
| 레코더가 실제로 기록 (2곳) | `collect and return **empty** tray` |

변환기가 `normalizedInstruction`을 LeRobot `task`로 그대로 쓴다. 이대로 30편을 찍으면 **학습 데이터는 "empty tray", Qwen 출력은 "the tray"** 가 되어 정책에게 처음 보는 지시문이 된다. **21단계에서 해소했다고 판단한 §3.1의 불일치가 문자열 수준에서 그대로 남아 있었다** — 태스크 종류(enum)는 맞췄지만 지시문 리터럴은 대조하지 않았기 때문이다.

- 발견 시점에 `CollectAndReturnTray` 녹화분이 **0편**이라 데이터 손실은 없었다. 30편을 찍은 뒤 발견했다면 그 30편이 무효였다.
- **레코더를 화이트리스트에 맞추는 방향**을 택했다. §3은 ✅ 동결 문서이고 Qwen 밸리데이터가 그 문형으로 만들어질 예정이므로, 반대 방향은 동결 항목 개정 절차가 필요하다.
- 리터럴이 `TeleopEpisodeRecorder`·`TeleopTaskTracker` **두 곳에 중복**돼 있던 것이 드리프트를 허용한 구조적 원인이라, `TeleopDatasetSchema.INSTRUCTION_COLLECT_AND_RETURN_TRAY` 상수로 묶어 재발을 막았다. 주석에 "vla_spec §3과 글자 단위로 같아야 한다"는 계약을 명시했다.
- **범위 밖으로 둔 것**: `"serve customer "` 접두사도 같은 두 파일에 중복돼 있으나 현재 화이트리스트와 일치하므로 건드리지 않았다. 다만 같은 드리프트 위험은 남아 있다.

**수거 녹화 선행 조건 — 서빙과 섞어 찍어야 한다**

`BeginCollect`가 `ServeModeSeatGuard.FillCollectibleEmptyTrays`로 **테이블 위 빈 트레이**를 찾는다. 빈 트레이는 손님을 서빙하고 그 손님이 식사를 마쳐야 생기므로, **새 날 시작 직후 수거를 켜면 대상이 없다.**

```
서빙 몇 편 → 손님 식사 완료 → 빈 트레이 발생 → F5로 수거 전환 → 수거 몇 편 → F3 반복
```

따라서 "서빙 40편 몰아 찍고 나중에 수거 8편"이 아니라 한 세션 안에서 섞어 찍도록 배분 지침을 수정했다.

**검증**: 잔여 `empty tray` 참조 0건, 컴파일 에러·경고 0건, EditMode **48/48 통과**.

### 🕒 [2026-07-28 14:40] - 수거 지시문 문자열 정정 및 vla_spec v0.23

- **변경 목적**: 수거 30편을 찍기 전에 학습 데이터의 지시문 문자열을 동결 화이트리스트에 정합시킨다. 녹화 후에는 해당 분량이 전량 무효가 된다
- **수정/추가된 파일**:
  - [TeleopDatasetDtos.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/TeleopDatasetDtos.cs) (수정 — 상수 신설)
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정)
  - [TeleopTaskTracker.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopTaskTracker.cs) (수정)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.22 → **v0.23**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 31단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **`INSTRUCTION_COLLECT_AND_RETURN_TRAY = "collect and return the tray"`** 상수 신설. 화이트리스트와 글자 단위로 일치해야 하는 이유(변환기가 LeRobot task로 사용 → §3.1 재발)를 주석에 기재
  - 레코더·TaskTracker의 하드코딩 리터럴 2곳을 상수 참조로 교체
  - **§3**: "문자열 일치" 항목 추가 — 실제 기록값이 달랐던 사실, 재발 메커니즘, 상수 통합, 데이터 손실 없음
  - **§7.2**: **수거 녹화 선행 조건** 신설 — 빈 트레이 발생 조건, 서빙과 섞어 찍는 흐름도, 새 날 직후에는 대상이 없다는 주의
- **후속**: 서빙부터 녹화 착수 가능. 수거는 이 수정을 pull한 뒤 서빙과 섞어 녹화

---

## 📌 32단계: 타깃 소실 시 정책 행동 공백을 위험 항목으로 기록

### 사용자 지시 프롬프트

> 혹시 그럼 내가 서빙하다가 손님 인내심이 다 줄어서 화내면서 나갈때는 어떻게 해야할까 이건 그냥 찍지 않는게 더 좋나?
>
> 근데 지금 이렇게 학습 시키면 서빙 직원이 서빙하러 가는 중에 손님이 인내심이 다 달아서 화내면서 나갈 때 어떻게 할지 학습 시킨게 없어서 가만히 있게 되는거 아니야?
>
> 응 기록해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**녹화 중 대응 (첫 질문)**

`TeleopTaskTracker.Tick`은 **타임아웃만 감시하고 타깃 소실은 감지하지 않는다.** 손님이 퇴장해도 에피소드는 60초 타임아웃까지 계속 돌며 무의미한 프레임(약 600장 × 432KB ≈ 260MB)을 쌓는다.

→ 녹화 지침에 추가: **손님이 나가는 것을 보면 즉시 F4로 종료**(`ManualAbort`). 그 편은 `success=false`로 기록되고 변환기가 자동 제외하므로 **폴더를 지우지 않는다**(포장 스크립트가 분석용으로 일부러 보존). 단 **편수에는 세지 않는다** — 목표 편수는 성공 편 기준이다.

예방: **손님이 막 주문한 직후 녹화를 시작한다.** 인내심 게이지가 꽉 찬 손님을 타깃으로 잡으면 여유가 충분하다.

**사용자가 제기한 학습 공백 (두 번째 질문) — 실재하는 문제로 확인**

실패 에피소드는 학습에서 제외되므로(§7.7 선별) **"타깃이 사라진 프레임"이 학습 데이터에 존재하지 않는다.** 배포 시 그 관측은 OOD다.

**단계 3 게이트에는 영향 없음 (실측으로 확인)**

| 항목 | 값 |
|---|---|
| `Customer._patienceSeconds` | **120초** |
| 에피소드 타임아웃 | 60초 |
| 파일럿 13편 평균 | 13.2초 |

손님이 주문한 직후 시작하면 60초 안에 끝나므로 **인내심 소진이 구조적으로 불가능**하다(120 > 60). §5.1 게이트는 시드 고정 단일 타깃 60초 롤아웃이라 이 상황이 발생하지 않는다.

**문제가 되는 시점과 실질 위험**

PRD §6 단계 7(전체 식당 업무 검증)은 손님이 여러 명 동시 대기하므로 실제로 퇴장이 발생한다. 사용자는 "가만히 있을 것"을 우려했으나, **더 나쁜 양상이 가능하다**:

| 예상 양상 | 결과 |
|---|---|
| 빈 좌석으로 계속 접근 | 롤아웃 낭비 |
| **근처 다른 번호 손님에게 서빙** | **§5.2 기준 오배달** — 게이트(≤10%)를 직접 깎는다 |

**해결 경로는 정책 재학습이 아니라 상위 계층**

- Qwen이 화면을 보고 지시문을 갱신한다(`serve customer <다른 번호>` 또는 `wait`). §3에서 `wait`을 **정책 미전달·클라이언트 처리**로 정한 것이 이 용도의 안전 기본값이다.
- **현행 녹화로는 해결 불가**: 레코더 에피소드 단위가 `Serve`/`CollectAndReturnTray` 둘뿐이라 "타깃 소실"을 담을 방법이 없다. 필요하면 §3.1 확장 원칙대로 레코더 태스크와 문형을 같이 늘려야 한다 — 187편에 끼워 넣을 수 있는 일이 아니다.
- **실패 에피소드를 학습에 포함하는 것은 답이 아니다**: BC는 궤적을 모방하므로 실패하는 법을 배운다.

**차단 항목으로 등록하지 않은 판단**: 해소가 단계 5(Qwen 연결)~7에 속하며 규격 동결 시점의 결정 사항이 아니다. 대신 **단계 7에서 오배달률이 기준을 넘을 때 원인 후보 1순위**로 확인하도록 §5.5와 §6 주석에 명시했다. 지금 기록하지 않으면 그 시점에 원인을 처음부터 다시 파게 된다.

### 🕒 [2026-07-28 15:11] - vla_spec v0.24 — §5.5 타깃 소실 위험 항목 신설

- **변경 목적**: 녹화 계획에는 영향이 없으나 단계 7에서 오배달률로 드러날 학습 공백을, 원인 추적이 가능한 형태로 미리 남긴다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.23 → **v0.24**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 32단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **§5.5 신설**: 공백의 정체(실패 편 제외로 해당 프레임 부재), 단계 3 게이트 무영향 근거표(인내심 120초 vs 타임아웃 60초), 단계 7 위험 양상표(롤아웃 낭비 / **오배달**), 해결 경로(Qwen 재계획 + `wait` 폴백), 현행 녹화로 불가한 이유, 실패 편 학습 포함이 답이 아닌 이유, 차단 항목 미등록 근거
  - **§6**: "타깃 소실(§5.5)도 차단 항목이 아니다 — 단계 7에서 오배달률 초과 시 **원인 후보 1순위**" 주석 추가
- **코드 변경 없음** (분석·문서 전용)
- **후속**: 녹화 계획은 불변. 단계 5에서 `wait` 분기 구현 시 이 항목을 함께 검토

---

## 📌 33단계: 조명 조건을 번호대와 독립적으로 분산시키는 녹화 규칙 추가

### 사용자 지시 프롬프트

> 나는 지금 9번부터 15번까지 녹화하는 담당인데 이게 실제 게임 플레이할때는 조금 시간이 지나서 해가 조금 졌을 시점일거 같은데 그럼 내가 녹화할때도 시간이 조금 지나서 해가 지는 시점일때 녹화를 하는게 더 나으려나? 아니면 밝을때랑 조금 해가 졌을때랑 둘다 녹화를 할까?
>
> 응 추가해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**사용자의 두 전제를 정정했다**

1. **"해가 지면 판독이 어렵다"는 반대다.** §1.1.4 실측 — 배지 UI가 `UI/Default` **unlit 셰이더**라 숫자·배지 색이 조명과 무관하게 고정인데, 배경 알파 0.85 때문에 주변이 어두워지면 배지가 더 검어져 **흰 숫자와의 대비가 오른다**(배지 픽셀 0.247 → 0.149). **정오가 판독 최악 케이스**이므로 밝은 조건은 빼면 안 되는 필수 표본이다.
2. **역순 모드가 번호↔시간 상관을 깨는 것은 부작용이 아니라 이득이다.** 정순에서는 큰 번호가 자연히 하루 후반(어두움)에 나오므로 **"큰 번호 = 어두운 화면"이라는 허위 상관**이 데이터에 생긴다. 배포 시 밝은 시각에 두 자릿수 손님이 앉으면 학습 분포 밖이 된다. 역순은 15번을 개점 직후에 내주어 이 상관을 끊는다.

**다만 역순만으로는 반대 상관이 생긴다**

역순 세션은 "앞 5~6명 찍고 F3" 패턴이라 **개점 직후에만 몰린다.** 그러면 큰 번호가 밝은 조건에만 존재하게 되어 방향만 뒤집힌 같은 문제가 된다.

→ **규칙: 각 번호대를 밝은 시각과 해 질 시각에 절반씩 배분한다.**

| 세션 | 비중 | 방법 |
|---|---|---|
| 개점 직후 (10:00, 밝음) | 약 50% | 앞 5~6명 찍고 바로 F3 |
| 중반~마감 (15:00~18:00, 어두움) | 약 50% | 시간을 흘려보낸 뒤 F2로 손님 생성해 녹화 |

**시간 압축 실측**: 영업 10:00~18:00이 실제 약 10분(`TimeManager._openRealMinutes = 10`, `OPEN_HOUR=10`/`CLOSE_HOUR=18`)이므로 **실시간 1분 ≈ 게임 48분**이다. 세션 중 시각을 옮기는 부담이 거의 없어 이 규칙의 실행 비용이 낮다.

**증강 전략과의 관계**: §1.1.2는 조명을 "증강으로 대체 가능" 축으로 분류했으나, raw 수집 단계에서 분산시키는 비용이 사실상 0(F2·F3만 누르면 됨)이므로 증강을 기다리지 않고 여기서 확보한다.

### 🕒 [2026-07-28 15:15] - vla_spec v0.25 — 조명 분산 녹화 규칙

- **변경 목적**: 번호대 담당 분배(2인 10~15번 / 2인 1~9번)가 조명 조건과 얽혀 허위 상관을 만들 수 있음을 확인하고, 녹화 지침으로 차단한다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.24 → **v0.25**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 33단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **§7.2**: "조명 조건은 번호대와 독립적으로 분산시킨다" 항목 신설 — 허위 상관의 양방향(정순 / 역순 몰림), 세션 배분표(밝음 50% / 어두움 50%), **밝은 시각을 빼면 안 되는 근거**(unlit 셰이더로 정오가 최악 케이스), 시간 압축 실측(실시간 1분 ≈ 게임 48분), 증강 전략과의 관계
- **코드 변경 없음** (녹화 지침)
- **후속**: 녹화 시 각 번호대 담당이 밝음·어두움 세션을 절반씩 수행. 다음 트랜치에도 동일 규칙 적용

---

## 📌 34단계: 1차 트랜치 수집 결과 — Serve 완료, 수거 레코더 버그 발견·수정

### 사용자 지시 프롬프트

> C:\mainproject\TeleopData\tranche1_merged 여기에 내것포함해서 다풀었어
>
> 응 고쳐줘 근데 트레이는 120개까지 필요 없지 않아? 우리 원래 맨 처음에는 더 적었던걸로 기억하는데
>
> 유니티 켰어 / 수거 1편 찍었어 / 응 세개 다 기록해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**병합분 집계 — 총 337편 (Serve 219 / Collect 118)**

| | 실적 | 요건 | |
|---|---|---|---|
| 학습 가능 `Serve` | **209편** (21,708스텝) | 170 | ✅ 23% 초과 |
| 두 자릿수 | **41%** (85/209) | ≥40% | ✅ |
| 좌석 | **12/12종** (최소 12편) | 12종 | ✅ |
| 번호 분포 | 1~15 각 12~17편 | 균등 | ✅ |
| `randomSeed` 중복 | 0건 | 0 | ✅ |
| `CollectAndReturnTray` | **0편 성공 / 118편 실패** | 30 | ❌ |

번호·좌석이 균등하게 나온 것은 사전 분배(§7.2)와 역순 모드(30단계)가 의도대로 작동한 결과다. **`Serve`는 추가 녹화 불필요.**

**수거 118편 전량 실패 — 원인 특정**

시연자 과실이 아님을 먼저 확인했다. `events.jsonl`에 집기·반납 모두 `succeeded=true`로 남아 있고, 종료 사유만 `invalid_target`("목표가 확정되지 않은 상태에서 트레이 반납이 성공했습니다")이었다.

프레임 추적으로 메커니즘을 확정했다.

```
frame 64  held=(없음)      후보=[Tray_11, Tray_10]
frame 65  held=Tray_10     후보=[Tray_11]     ← 집는 순간 후보에서 빠진다
                           locked=False       ← 영구히 lock 불가
```

`ObserveCollectInteraction`의 lock 조건이 `_candidateBuffer.Contains(pickedTray)`인데, 같은 틱에서 `Tick()`이 후보 목록을 **먼저 갱신한 뒤** 상호작용을 관찰한다. 트레이를 집으면 즉시 "테이블 위 수거 가능 후보"에서 빠지므로 검사 시점에 이미 없다. 주석이 말하는 "직전 10Hz oracle의 후보"를 실제로는 담고 있지 않았다.

**수정**: `_previousCandidateBuffer`(갱신 직전 스냅샷)를 도입하고, 현재·직전 두 목록 중 어디에라도 있으면 lock한다. 배달 이력만 있는 스택 트레이는 두 목록 어디에도 없으므로 오인 방어는 유지된다. `Reset`에서도 함께 비운다.

**검증 (실녹화 1편)**

| 항목 | 결과 |
|---|---|
| `success` / `validForBc` | **true / true** |
| stage 전이 | `find_empty_tray`(0~45) → **`return_resolved_tray`(46~85)** → `terminal`(86) |
| `targetLocked` 최초 true | **프레임 45** = 집은 프레임과 일치 |
| 지시문 | `collect and return the tray` (31단계 문자열 수정 반영 확인) |

**118편 폐기 판단**: 궤적 자체는 올바른 시연이지만 `taskStage`·`targetLocked`·`resolvedTargetTray`·`hint`가 **전부 잘못 기록**돼 사후 수리가 위험하다. 변환기가 `failed(...)`로 자동 제외하므로 삭제하지 않고 보존한다. 재녹화는 **30편**(1인 7~8편, 약 6분) — 118편은 실패 재시도로 부풀어난 값이지 요구량이 아니라는 사용자 지적이 맞았다.

**교훈 (§7.2에 명문화)**: `CollectAndReturnTray` 경로는 오늘까지 녹화 0편으로 **한 번도 실행된 적이 없었다.** EditMode 48개는 틱 순서를 재현하지 못한다. → **새 태스크는 본 수집 전에 1편으로 반드시 실기동 검증한다.** 힌트 조준점(28~29단계)과 동일한 실패 유형이 반복됐다.

**부수 관찰 — 수거 탐색 구간 힌트 어휘**

`find_empty_tray` 구간(에피소드의 약 절반)이 전 구간 `not_visible`로 기록된다. 목표 확정 전에는 조준 대상이 null이기 때문이다. §4가 `not_visible`(봤는데 없음)과 `unavailable`(힌트 미제공)을 엄격히 구분하므로 **의미상 `unavailable`이 맞다.** 다만 "아무 빈 트레이나" 태스크라 가리킬 단일 목표가 없다는 해석도 성립하고, 레코더가 `unavailable`을 방출하지 않는 현행 규약(dropout은 로더 책임)을 바꿔야 하므로 **§8 활성화 카드 준비 시점의 미결로 등록**했다.

### 🕒 [2026-07-28 16:56] - 수거 lock 버그 수정 및 vla_spec v0.26

- **변경 목적**: 1차 트랜치 수집 결과를 확정하고, 수거 118편을 전량 실패시킨 레코더 버그를 재녹화 전에 제거한다
- **수정/추가된 파일**:
  - [TeleopTaskTracker.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopTaskTracker.cs) (수정)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.25 → **v0.26**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 34단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **`_previousCandidateBuffer` 신설** — 발견 경위(수거 118편 전량 실패)와 버퍼의 역할을 주석에 명시
  - **`RefreshCandidateOracle`**: 갱신 전 내용을 직전 목록으로 스냅샷
  - **`ObserveCollectInteraction`**: lock 조건을 `현재 || 직전` 목록으로 확장, 스택 트레이 방어가 유지되는 근거를 주석에 기재
  - **`Reset`**: `_previousCandidateBuffer`도 함께 비움
  - **§7.2**: 1차 트랜치 실적표(Serve 209편 완료), 수거 118편 실패 경위·원인·수정·검증·폐기 판단, **"새 태스크는 본 수집 전 1편 실기동 검증" 교훈**
  - **§4.1**: 수거 탐색 구간 힌트 어휘 미결 항목 등록(결정 시점 = §8 준비 시)
- **검증**: 컴파일 에러·경고 0건, EditMode **48/48 통과**, 실녹화 1편 PASS
- **후속**: ① 팀에 수거 30편 재녹화 요청(서빙은 완료) ② 재녹화분 병합 후 변환 ③ `pos_weight` 재계산

---

## 📌 35단계: 1차 트랜치 변환 완료 및 실측값 3건 갱신

### 사용자 지시 프롬프트

> 트레이 수거 녹화한거 파일 추가했어
>
> 세개 다 기록해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**수거 재녹화 검증 — 수정이 확실히 먹었다**

신규 세션 2개가 **15/15, 100% 성공률**로 30편을 채웠다. 34단계 수정 이전 11개 세션은 성공률 0/118이었으므로 대비가 명확하다.

| | 실적 | 목표 | |
|---|---|---|---|
| 학습 가능 `Collect` | **30편** (2,358스텝) | 30 | ✅ |
| 지시문 | 전부 `collect and return the tray` | — | ✅ (31단계 수정 반영) |
| 좌석(트레이 원위치) | **12/12종** | — | ✅ |

**1차 트랜치 변환 완료**

```
선별: 채택 239편 / 제외 128편 (not_valid_for_bc 121 + before_cutoff 7)
출력: 239 에피소드 / 23,827 프레임 / 1.2GB / 지시문 16종
검증: LeRobotDataset 되읽기 통과, 정책 전처리기 통과(언어 토큰 생성까지)
```

편당 평균이 101스텝으로 §7.1 예상(132)보다 짧았으나, 편수 초과(239 vs 200)가 상쇄해 프레임 수는 예상 26,400에 근접한 23,827이 됐다.

**갱신된 실측값 3건**

**1. `pos_weight` 60 → 46** — 양성 506/23,827 = **2.12%**(파일럿 1.65%). 원인은 수거 혼입이다. 수거는 상호작용이 에피소드당 2회인데 평균 79스텝으로 서빙(104스텝)보다 짧아 **양성 밀도가 높다.** §2.1이 걸어둔 "에피소드 길이에 종속" 조건이 예측한 그대로 작동했다 — 재계산 조건을 명시해둔 것이 값을 했다. 재계산 방법(`action[:,4] > 0.5` 비율)도 함께 기재해 다음 트랜치에서 바로 쓸 수 있게 했다.

**2. a3 사용률 54% → 62%** — §1.2.2의 부호 정정(양수 = 아래쪽)을 감안하면, 수거에서 **테이블 위 트레이를 내려다보는 동작**이 더해진 결과로 읽힌다. C안(현행 유지) 결정을 뒤집을 근거는 없다. 다만 §2.1.1의 "탐색 행동" 서술은 pitch를 위쪽으로 읽던 시기 작성분이므로 **재해석 주의**를 명시했다 — 62% 중 상당 부분이 홀 탐색이 아니라 접근·상호작용 자세일 수 있다. 방향별 분리 집계는 필요해질 때 수행한다.

**3. 상태 std 전량 실측 — #11 근거 강화** — `yaw_angular_velocity` std **71.775** vs `hand_occupied` **0.494** = **145배**(파일럿 137배). 트랜치가 커지며 좌석·시작 방향 다양성이 늘어 회전량 분포가 넓어졌다. **데이터를 더 모을수록 격차가 커지는 방향**이라는 점을 함께 기록했다 — #11(`STATE` 정규화)을 미루면 문제가 완화되지 않고 악화된다.

### 🕒 [2026-07-28 17:37] - vla_spec v0.27 — 1차 트랜치 실측값 3건 갱신

- **변경 목적**: 1차 트랜치 변환·검증 결과로 파일럿 기준 수치를 실제 학습 데이터 기준으로 교체한다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.26 → **v0.27**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 35단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **§2.1**: `pos_weight` 동결값 **60 → 46**. 변경 사유(수거 혼입에 따른 양성 밀도 상승), 태스크 프레임 비중(serve 90 / collect 10), 재계산 방법, 파일럿 값은 취소선 보존
  - **§6 차단 항목 #3**: 해소 표기를 46으로 갱신하고 재계산 조건 명시
  - **§2.1.1**: 1차 트랜치 실측표 신설(a3 사용률 54% → **62%**, camera_pitch std), 부호 정정에 따른 **해석 주의** 병기, C안 유지 근거 재확인
  - **§1.2.1**: 상태 std 표를 파일럿 → **트랜치 전량**으로 교체(양쪽 병기). **145배** 격차와 "데이터가 늘수록 확대" 관측 추가
- **코드 변경 없음** (실측·문서 전용)
- **후속**: ① **#11 팀 결정** — 파인튜닝 config 작성 전 필수, 근거는 충분히 확보됨 ② 학습 스크립트 + RunPod 환경 ③ 평가 러너(시드 주입 미구현 — §5.4)

---

## 📌 36단계: 평가 러너 설계 및 시드 결정론 검증 (Phase 0)

### 사용자 지시 프롬프트

> 평가 러너부터 설계 잡아줘 / 평가 러너가 뭐야? / 응 돌려봐 / 응 기록해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**평가 러너의 정의 (사용자 문의 대응)**

학습된 정책을 게임 안에서 **동일 조건으로 100회 자동 실행하고 채점하는 하네스**다. 기존 부품과의 관계로 정리하면:

| 부품 | 하는 일 | 상태 |
|---|---|---|
| `TeleopEpisodeRecorder` | **사람**이 시연 → 파일 저장 | ✅ 있음 |
| `VlaInferenceClient` | **모델**이 게임 조작 (수동 1회) | ✅ 있음 |
| `TeleopReplayPlayer` | 기록된 행동 재생 → 재현 확인 | ✅ 있음 |
| **평가 러너** | **모델을 100회 자동 실행 + 채점** | ❌ 없음 |

시드를 고정하는 이유는 **같은 시험지로 채점**하기 위함이다. 200편 모델과 400편 모델을 다른 상황에서 재면 비교가 성립하지 않는다. 이것이 없으면 트랜치 전략(§7.2) 자체가 무의미해진다 — 도달률 곡선을 그릴 도구가 곧 이것이다.

**Phase 0 — 가장 큰 미지수부터 20줄로 확인**

조준점(28~29단계)·수거 lock(34단계)에서 "코드가 있고 테스트도 통과하는데 실제 경로가 한 번도 안 돌아본" 실패를 두 번 겪었으므로, 이번엔 전체를 만들기 전에 **결정론 전제만** 먼저 쳤다.

**조사 결과가 설계를 크게 단순화했다**: 에피소드 상태를 결정하는 무작위가 전부 `UnityEngine.Random` **전역**이다(좌석 `CustomerSpawner:171`, 외형 `:184`, 주문 `Customer:411/435/440`). 따라서 **`Random.InitState(seed)` 하나로 결정론화**되며, §5.4가 요구한 "평가 러너가 시드를 주입·고정" 배관이 불필요하다.

**검증 (동일 시드 2회, 좌석·외형 5명분)**

```
RUN A:  04_East/StreetMan_Black  06_West/StreetMan_Black  03_West/StreetMan_Black  02_West/HouseWife_Brown  05_East/Doctor_Brown
RUN B:  (완전히 동일)  =>  일치
```

**핵심 설계 결정 — 러너는 자연 스폰을 기다리지 않고 직접·동기 스폰한다**

전역 Random은 **소비 순서 의존**이라 타이머 기반 스폰에 맡기면 프레임률에 따라 순서가 흔들린다. `InitState` 직후 스폰을 연속 호출하면 타이밍 의존이 원천적으로 사라진다 — 위 검증이 그 방식이었다.

**부수 확인 2건 (둘 다 함정이 될 수 있었다)**

- **`ContaminationSpawner`가 `enabled=False`** — 전역 Random을 소비하는 다른 시스템인데 ServeMode에서 꺼져 있다. 활성화되면 결정론이 깨지므로 평가 시 비활성 확인을 규약에 넣었다.
- **`SeatGuard_DummySeat`이 `Seat` 컴포넌트로 존재** — `FindObjectsOfType<Seat>()`은 **13**을 돌려준다(스포너 등록은 12). 내 첫 프로브도 13으로 셌다. 좌석 집계는 `CustomerSpawner._seats` 기준이어야 한다.

**남은 미검증 (🟡)**: 주문 메뉴 구성은 착석 후 비동기로 뽑혀 순서가 흔들릴 수 있다. 단 §5.2 서빙 판정이 **번호 대조 + 반경**이라 메뉴와 무관해 게이트 영향은 제한적이다. Phase 1에서 동일 시드 2회 롤아웃 판정 일치로 확정한다.

**평가 러너 설계 요지**

| 게이트 | 계산 주체 |
|---|---|
| 도달률(반경 1.2m) | **러너 직접** — TaskTracker는 게임 반경 2.5m를 쓴다(§5.1이 별개 지표로 명시) |
| 서빙 성공률 / 오배달률 | `TeleopTaskTracker` 재사용 |
| 95% CI | 러너 집계(Wilson) |

필요한 기존 코드 변경 2건: `VlaInferenceClient` **지시문 런타임 설정 API**(시드마다 타깃 번호가 다르다), `TeleopEpisodeRecorder` **프레임 캡처 비활성 플래그**(판정만 필요한데 캡처하면 100회 × 60초 ≈ **26GB**).

### 🕒 [2026-07-28 17:48] - vla_spec v0.28 — 시드 결정론 검증 및 평가 러너 설계

- **변경 목적**: 학습 스크립트보다 평가 러너를 먼저 착수하기로 하고(없으면 트랜치 판정 불가), 그 최대 미지수인 시드 결정론을 선행 검증한다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.27 → **v0.28**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 36단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **§5.4.1 신설**: 무작위 출처 표(동기/비동기 구분), 동일 시드 2회 검증 결과, **직접·동기 스폰 설계 결론**, 남은 미검증(주문 구성)과 게이트 영향 제한 근거, 부수 확인 2건(`ContaminationSpawner` 비활성 / `SeatGuard_DummySeat` 좌석 집계 함정)
  - **§5.4.2 신설**: 게이트별 계산 주체표(도달률은 러너 직접 — 반경 1.2m vs 게임 2.5m), 필요한 코드 변경 2건과 이유, Phase 0~2 단계
  - **§5.4**: 기존 "미해결 🔴 시드 결정론 미검증" 항목을 §5.4.1로 대체
  - **§6 차단 항목 #7**: 결정론 검증 조건을 **부분 해소**로 전환, 잔여를 팀 승인·PRD §7 개정 둘로 축소
- **코드 변경 없음** (조사·검증·문서)
- **후속**: Phase 1 단일 롤아웃 하네스 — 코드 변경 2건(지시문 API·캡처 플래그) 포함

---

## 📌 37단계: 학습·추론 리그 불일치 발견 — Phase 1 배관 재정의

### 사용자 지시 프롬프트

> Phase 1로 가자
>
> 문서 기록부터 하고 씬 변경은 팀 공지 후에 하자

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**Phase 1 착수 전 조사에서 배관 문제가 드러났다**

평가 러너가 레코더의 `TeleopTaskTracker` 판정을 재사용할 수 있는지 확인하려다 발견했다.

| | 리그 | 구동 | 위치 |
|---|---|---|---|
| **학습 239편** | **`Player`** (`Player_Movement`) | 사람 WASD 직접 | ServeMode |
| 추론 배관 | `TeleopWorkerRig` (`AI_Movement`) | `TeleopActionApplier` API | — |
| `VlaInferenceClient` | 〃 | 〃 | **`AI_Maps.unity` 전용** |

녹화 데이터가 이미 정직하게 기록하고 있었다 — `rigsAreSeparated=True`, `recorderTargetsTeleopWorker=False`, `cameraIsBoundToTeleopWorker=False`. **읽지 않고 있었을 뿐이다.**

씬 실측: `Player_Movement` 1개(`Player`) / `AI_Movement` 2개(`TeleopWorkerRig`, `CookRig`) / `AICameraRig` 0개 / `VlaInferenceClient` 0개. §1.1.4의 교훈("대리 씬·대리 카메라 검증은 조용히 어긋난다")이 추론 배관 전체에 적용되는 사례다.

**작업 중 내 오판 정정**: 조사 도중 "`AI_Movement : Player_Movement` 상속"이라고 판단했는데, **잘못된 도구 호출이 만든 가짜 출력**을 읽은 것이었다. 실제로는 둘 다 독립적으로 `MonoBehaviour`를 상속하며 `AI_Movement`만 프로그램 제어 API(`SetMoveInput`/`RotateBy`/`TryInteract`)를 갖는다. 파일 경로 확인(`head`)이 실패한 것을 단서로 잡아 재조사했다.

**239편은 유효하다 — 동역학 일치를 실측으로 확인**

| 항목 | `Player` | `TeleopWorkerRig` |
|---|---|---|
| `_moveSpeed` / `_gravity` | 3.5 / −20 | 동일 |
| `CharacterController` | height 1.90 / center.y 0.95 | 동일 |
| `FirstPersonCameraAnchor` | y = **2.350** | y = **2.350** |
| FOV | 60° | 60° |

**결정적 근거**: 데이터셋 `local_forward_velocity` 최대가 **정확히 ±3.500**. `Player`에는 대시(×1.8 = 6.3m/s)가 있는데 **239편에서 한 번도 쓰이지 않았다.** 기록된 모든 속도를 AI 리그가 재현할 수 있다 → **재녹화 불요.**

**Phase 1 범위가 커졌다 — 판정 주체가 새 결정 사항**

레코더의 TaskTracker는 `Player`를 관찰하므로 **AI 롤아웃 판정에 재사용 불가**다.

- **A안(권고)**: 러너가 직접 판정 — `TeleopWorkerRig` 위치로 도달(1.2m), 서빙 성공·오배달은 `ServingTray.TryServeFrom` 이벤트 감시. **녹화 경로 무변경**
- B안: 레코더가 AI 리그를 기록하도록 옵션 추가 — 녹화 경로 변경은 **239편 재현성에 위험**

배관 5건 중 1번(`VlaInferenceClient`를 ServeMode에 배치)은 **씬 파일 변경**이라 팀 규칙 6-5(씬 동시 작업 금지)에 걸린다. 사용자 결정에 따라 **문서 기록을 먼저 하고 씬 변경은 팀 공지 후**로 분리했다.

**부수 발견 — 관측 yaw rate가 명령 상한을 크게 넘는다**

상태 `yaw_angular_velocity` 실측 범위 **−640 ~ +725 deg/s**. 사람은 마우스로 돌려 클램프가 없고, 파일럿 기준(요청 최대 415°/s)보다 전체 트랜치가 훨씬 크다. 정책의 명령 상한은 180°/s(a2 × 18°/틱)이므로 **관측에 재현 불가능한 구간이 존재**한다. §2.1의 유지 결정 근거 ②(빠른 스윕은 정렬 구간이 아니다)로 데이터 유효성 문제는 아니나, **학습 후 정렬 실패 시 1순위 확인 대상**으로 기록했다.

### 🕒 [2026-07-29 09:49] - vla_spec v0.29 — 리그 불일치 및 yaw rate 실측 기록

- **변경 목적**: Phase 1 배관 착수 전, 학습·추론 리그가 다르다는 사실과 그것이 데이터 유효성에 미치는 영향(없음)을 확정해 기록한다. 씬 변경은 팀 공지 후로 분리
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.28 → **v0.29**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 37단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **§5.4.3 신설**: 리그 구성표, 녹화 데이터의 바인딩 플래그 근거, 두 클래스가 상속 관계가 아니라는 정정, **동역학 일치 실측표**와 대시 미사용 근거(±3.500), Phase 1 배관 5건(씬 변경 공지 필요 표기), **판정 주체 A/B 비교와 A안 권고**
  - **§2.1**: 1차 트랜치 관측 yaw rate 실측(−640~+725 deg/s), 정책이 명령 불가함, 데이터 유효성 문제로 보지 않는 근거, 학습 후 1순위 확인 대상 지정
- **코드·씬 변경 없음** (조사·문서 전용)
- **후속**: ① 팀 공지 후 씬 변경(`VlaInferenceClient` ServeMode 배치) ② 판정 A안으로 러너 구현 ③ 지시문 런타임 API + 캡처 비활성 플래그

---

## 📌 38단계: 평가 러너 Phase 1 구현 (씬 무변경분) 및 조명 고정 규약

### 사용자 지시 프롬프트

> 먼저 만들어둬
>
> 응 기록해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**앞서 필요하다고 한 항목 하나를 스스로 취소했다**

37단계에서 판정 주체를 A안(러너 직접 판정)으로 정한 결과, **레코더를 전혀 쓰지 않게 됐다.** 따라서 §5.4.2에 적어둔 "프레임 캡처 비활성 플래그"가 불필요해졌다 — 26GB 우려는 레코더 재사용을 전제한 것이었다. 만들 것을 3개에서 2개로 줄였다.

**만든 것 2개**

1. **`VlaInferenceClient.TrySetInstruction`** — 시드마다 타깃 번호가 달라 인스펙터 고정값으로는 롤아웃이 불가능하다. 화이트리스트 검증은 **넣지 않았다** — 문형 강제는 Qwen 출력 밸리데이터의 책임이다(§3).
2. **`TeleopEvalRunner`** (신규, `Assets/Scripts/ServeMode/`) — `RunRollout(seed, onDone)` 코루틴.

**판정을 게임 신호로 직접 하는 근거 (§5.4.3 A안)**

| 지표 | 신호 |
|---|---|
| 도달 | 리그↔타깃 **수평 거리** 최소값 ≤ 1.2m |
| 서빙 성공 | 타깃 `Order.State == Completed` |
| 오배달 | `ServeModeWrongServeHandler.WrongServeConfirmed` 구독 |

TaskTracker를 쓸 수 없는 이유가 둘이다 — ① 레코더/TaskTracker는 `Player` 리그를 관찰하는데 정책은 `TeleopWorkerRig`를 구동한다 ② `AI_Movement.TryInteract`는 teleop executor를 거치지 않아 TaskTracker가 상호작용 자체를 볼 수 없다.

**설계 판단 4건**

- **수평 거리로 도달 측정** — 카메라 눈높이 2.35m가 거리에 섞이지 않게. 최소값을 누적해 "한 번 들어왔으면 도달"로 본다(§5.1 접근 게이트의 취지).
- **타깃은 Random 비의존 규칙**(진행 중 주문 중 최소 번호) — 주문 발급 순서가 §5.4.1의 미검증 항목이라 그 순서에 의존하지 않게 했다.
- **`DayStarted` 직접 발행으로 홀 리셋** — `ServeModeTimeBridge.JumpToOpen`은 **마감 상태에서만** 이 이벤트를 올려 영업 중 롤아웃 경계로 쓸 수 없다. `ServeModeReflection` 경유는 `ManualCustomerSpawner`가 이미 쓰는 규약이라 본편 코드를 건드리지 않는다.
- **`target_lost` 종료 사유 신설** — §5.5의 타깃 소실이 실제로 발생하면 타임아웃과 구분해 집계된다. 원인 추적이 가능해진다.

**발견한 스펙 공백 — 시드 고정 항목에 조명·시각이 없었다**

§5.4의 "시드가 고정하는 것" 목록(시작 위치·yaw, 스폰 순서·외형·좌석, 타깃 번호, 방해꾼)에 **게임 시각이 빠져 있었다.** 영업 8시간이 실제 10분에 압축되므로(실시간 1분 ≈ 게임 48분) 롤아웃 100회를 연속 돌리면 **뒤쪽이 훨씬 어두워진다** — 같은 시험지라는 전제가 무너진다.

**규약: 매 롤아웃 시작 시 10:00으로 고정.** 10:00을 고른 이유는 §1.1.4 실측에서 **주간이 배지 판독 최악 케이스**이기 때문이다(unlit 셰이더라 어두울수록 대비가 오른다). 평가는 가장 불리한 조건으로 재는 것이 게이트 해석에 안전하다.

- 이것이 §7.2의 **학습** 데이터 조명 분산 요구와 **정반대 방향**임을 함께 명시했다 — 학습은 다양성, 평가는 통제다. 혼동하면 한쪽을 잘못 적용한다.

**검증**: 컴파일 에러·경고 0건, EditMode **48/48 통과**. 실기동은 씬 배치(팀 공지 후) 뒤에 가능하다.

### 🕒 [2026-07-29 09:58] - 평가 러너 Phase 1 코드 및 vla_spec v0.30

- **변경 목적**: 씬 변경이 필요 없는 Phase 1 부품을 팀 공지 전에 미리 완성해, 공지 후 씬 작업만으로 롤아웃이 돌아가게 한다
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (**신규**)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정 — `Instruction` / `TrySetInstruction`)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.29 → **v0.30**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 38단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **`TeleopEvalResult` 구조체**: 시드·타깃 번호·좌석, 도달 여부와 최소 거리, 서빙 성공, 오배달, 경과 시간, 종료 사유(success / timeout / wrong_serve / **target_lost** / setup_failed)
  - **`TeleopEvalRunner`**: `TryValidateSetup`(연결 누락·중복 구동 방어) → `ResetHall`(DayStarted 발행 + 시각 고정) → `Random.InitState` → `ApplySeededStartPose`(CharacterController 비활성 후 이동) → 동기 연속 스폰 → 주문 대기(상한) → 타깃 선정 → 지시문 설정 → 롤아웃 루프 → `finally`에서 이벤트 해제·추론 정지
  - **`VlaInferenceClient`**: `Instruction` 프로퍼티와 `TrySetInstruction`(빈 값 거부, 구동 중 호출 시 다음 관측부터 반영을 remarks에 명시)
  - **§5.4 시드 고정 항목**에 **게임 시각(조명)** 추가
  - **§5.4.4 신설**: 조명 고정 규약, 10:00 선택 근거(판독 최악 케이스), 학습(§7.2 분산)과 평가(고정)의 방향 차이, 조명별 성능은 별도 측정
- **후속**: 팀 공지 후 씬 작업 3건 — ① `VlaInferenceClient` 배치 + `TeleopWorkerRig` 연결 ② `AICamera`를 §1.1.4 등록소로 관측 카메라 등록 ③ `TeleopEvalRunner` 배치·참조 연결

---

## 📌 39단계: #11 근거 확보 — 모델 구조 확인으로 A안 채택 권고

### 사용자 지시 프롬프트

> #11 해보자
>
> 응 기록해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**#11은 팀 결정 항목이지만, 결정 품질을 올릴 수 있는 확인이 남아 있었다**

지금까지 #11의 근거는 "상태 채널 std 격차 145배"라는 **데이터 통계**뿐이었다. 격차가 실제로 해로운지는 **모델이 proprio를 어떻게 소비하는가**에 달려 있다 — 선형 투영 앞에 정규화가 있으면 상당히 흡수되고, 없으면 그대로 문제가 된다. 코드로 확인했다.

**결과: 정규화가 없다. 구조적으로 확정된 문제다.**

```python
# soft_transformer.py:380  SoftPromptedTransformer.forward
proprio_tokens = proprio.unsqueeze(1).expand(...)
action_tokens  = torch.cat([action_with_noise, proprio_tokens, time_tokens], dim=-1)
x = self.action_encoder(action_tokens, domain_id)   # DomainAwareLinear — 앞에 정규화 없음
```

`self.norm`(LayerNorm)은 **출력단에만** 있다(`:415`). 한 벡터에 다음이 섞인다.

| 성분 | 크기 |
|---|---|
| `action_with_noise` (ACTION=`MEAN_STD`) | 약 ±1 |
| `time_emb` | 약 ±1 |
| **proprio s2 `yaw_angular_velocity`** (`IDENTITY`) | **±725** |
| proprio s3 `hand_occupied` | 0 ~ 1 |

`DomainAwareLinear`는 `xavier_uniform_` 초기화라 모든 입력 채널이 같은 스케일에서 출발한다. 따라서 **순전파에서 s2가 나머지를 2~3자리 압도**하고, 가중치 기울기가 입력 크기에 비례하므로 **s2 가중치에 약 700배 큰 기울기**가 걸린다. `hand_occupied` 같은 이산 신호는 수치적으로 묻힌다.

**A안의 유일한 우려도 해소됐다**

"사전학습이 `IDENTITY`인데 바꿔도 되는가"가 A안을 망설이게 한 지점이었으나, `DomainAwareLinear`가 **도메인별 가중치**(`nn.Embedding(num_domains, output*input)`)를 갖는다는 사실로 해소된다. 우리는 신규 도메인(`unity_serve_teleop_v2`)이므로 그 가중치는 **어차피 새로 학습된다.** 사전학습 도메인의 proprio 분포(실물 로봇 관절값)와 우리 분포(게임 속도·각속도)는 애초에 무관하다.

→ **A안은 사전학습 자산을 훼손하지 않고, 데이터 재수집도 필요 없다**(디스크 기록값은 원시 단위 유지). 대가 없는 선택으로 확인됐다.

**이 조사의 의미**: 통계만으로는 "격차가 크다"까지였고, 그것만으로는 무조치(C안)를 배제할 수 없었다. **모델이 그 값을 어떻게 쓰는지 확인하니 C안이 예측 가능한 실패가 됐다.** 팀 결정에 필요한 것은 숫자가 아니라 인과였다.

### 🕒 [2026-07-29 10:05] - vla_spec v0.31 — #11 구조적 근거 및 A안 권고

- **변경 목적**: #11을 팀 결정에 올리기 전, 상태 std 격차가 실제로 해로운지를 모델 구조로 확정한다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.30 → **v0.31**)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 39단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **§1.2.1**: "모델 구조 확인" 항목 신설 — proprio 소비 코드 인용, 입력 LayerNorm 부재(출력단만 존재), 한 벡터에 섞이는 성분별 크기표, `xavier_uniform_` 초기화에서의 순전파·역전파 영향, **A안의 대가 없음**(도메인별 가중치라 신규 도메인은 새로 학습) 근거. **A안 채택 권고**로 격상
  - **§6 차단 항목 #11**: "잠정 권고" → **"A안 채택 권고, 근거 확보 완료"** 로 갱신하고 코드 위치·수치·대가 없음 근거를 요약 기재
- **코드 변경 없음** (조사·문서 전용)
- **후속**: ① **#11 팀 승인** → 파인튜닝 config에 `STATE: MEAN_STD` 반영 ② 씬 작업 3건(팀 공지 후) ③ 학습 스크립트 + RunPod 환경

---

## 📌 40단계: 학습 스크립트 골격 — 스톡 lerobot이 안 해주는 네 가지 삽입

### 사용자 지시 프롬프트

> 이제 학습스크립트 골격 잡아줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**"학습기를 만드는" 작업이 아니라 "학습 스택에 우리 스펙을 꽂는" 작업이었다**

conda `vla` 환경의 lerobot 0.4.4가 `policies/xvla`를 정식 포함하고 `lerobot_train.py`도 있다. 즉 데이터셋·정책·전후처리기·옵티마이저는 전부 있는 부품이고, 우리가 채워야 하는 것은 **스톡이 제공하지 않는 네 지점**뿐이다.

| # | 스펙 | 스톡 | 삽입 |
|---|---|---|---|
| ① | §2.1 a4 BCE(`pos_weight`) 분리 | `AutoActionSpace` 전 채널 MSE | `action_hub`에 `unity_serve5` 등록 |
| ② | §1.2.1 #11 A안 `STATE: MEAN_STD` | 체크포인트 `IDENTITY` | config 덮어쓰기 |
| ③ | §4 hint dropout 30/70 | `visual_hint`가 언어에 미반영 | 토큰화 전 `task` 재조립 |
| ④ | §7.4·§7.5 | resume 지원·수동 저장 | 진입 가드 + 전처리기 동반 저장 |

**의사결정 3건 (팀 선택)**: 자체 루프 + lerobot 부품 재사용 / **ACTION 정규화 `IDENTITY`** / 힌트는 §4 어휘 그대로.

**ACTION을 `IDENTITY`로 돌린 이유**는 ①과의 결합이다. `normalization_mapping`은 피처 **타입 단위**라 채널별 분리가 불가능한데, `MEAN_STD`면 a4 타깃 0/1이 −0.147/6.8이 되어 BCE가 성립하지 않는다. a0~a3은 레코더가 이미 `[-1,1]`로 클램프하므로 정규화 이득도 없다.

**작성 중 베이스 체크포인트에서 드러난 사실 3건**

1. **토큰 길이가 두 군데서 다르다** — `config.json`은 1024, 저장된 전처리기는 50. config로 파이프라인을 새로 조립했더니 시퀀스 1204로 `max_len_seq=512`를 넘겨 죽었다. `serve_xvla`가 지금 도는 이유는 **저장된 전처리기를 로드**하기 때문이었고, 학습도 같은 경로로 바꿨다(정규화기만 우리 통계로 덮어쓴다).
2. **`max_state_dim`은 20이다** — §1.2가 기록한 8은 `input_features` 선언값(전송 차원)이었다. 둘 다 0 패딩이라 수치 영향은 없다.
3. **`nn.BCEWithLogitsLoss(pos_weight=...)`가 `state_dict` 키를 만든다** — 베이스에 없는 키라 `strict=True` 로드가 "Missing key"로 실패했다. 함수형 호출로 우회했다.

**②가 만든 숨은 결합 하나**: `make_policy`는 사전학습 config의 `input_features`를 덮어쓰지 않아 상태가 8차원으로 남는다. `IDENTITY`일 때는 무해했지만 `MEAN_STD`로 바꾸는 순간 **정규화 통계(5) ↔ 추론 전송 차원(8)** 이 어긋난다. 선언을 5로 정정해 학습·추론이 같은 차원을 쓰게 했다.

**검증 범위 — 모델 입력 경계까지는 실측, 실학습은 미수행**

계약 검사 통과(239편 23,827프레임), `pos_weight` 재계산 **46.1**(기록값 46 재현), 힌트 합성, 전처리 → forward → backward, `STATE` 정규화 실동작까지 확인했다. **로컬 학습은 불가능함이 확정됐다** — 파라미터 879.5M, batch 1 forward+backward 피크 7.24GB로 통과하지만 **AdamW 상태 할당에서 OOM**(fp32 기준 옵티마이저 상태만 7.2GB). 학습은 RunPod A40에서 수행한다.

### 🕒 [2026-07-29 15:40] - 학습 스크립트 골격 작성 및 vla_spec v0.32

- **변경 목적**: 1차 트랜치 변환분으로 파인튜닝을 착수하기 위한 학습 경로 확보. 스톡 lerobot이 다루지 않는 프로젝트 스펙 네 가지를 코드로 고정한다
- **수정/추가된 파일**:
  - [train_xvla.py](file:///C:/mainproject/vla_server/train_xvla.py) (신규 — 학습 스크립트 골격)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.31 → **v0.32**, §7.8 신설)
  - [README.md](file:///C:/mainproject/vla_server/README.md) (수정 — 학습 실행 절차 추가)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 40단계 마일스톤 및 본 이력 추가)
- **세부 변경점**:
  - **`unity_serve5` 액션 스페이스**: a0~a3 MSE + a4 BCE(`pos_weight`), `preprocess`에서 a4를 디노이징 대상에서 제외, `postprocess`에서 sigmoid + 실행 차원 5로 트림. upstream `EE6DActionSpace`의 gripper 패턴과 동일하되 proprio는 건드리지 않는다(상태·행동 채널 배치가 다르다)
  - **파인튜닝 config**: `STATE: MEAN_STD` / `ACTION: IDENTITY`, 상태 피처 선언 5차원 정정, `tokenizer_max_length`를 실제값 50으로 정합. `chunk_size`·`max_action_dim`은 체크포인트 값 유지
  - **힌트 dropout**: 토큰화 전 `task` 문자열에 `VISUAL_HINT=` 합성, 기본 30/70
  - **가드**: 베이스가 `xvla-base`가 아니면 거부(§7.4), 데이터셋 계약 검사(fps·차원·주 시점 키), `pos_weight` 자동 재계산
  - **체크포인트**: 정책 + 전·후처리기 + `train_meta.json`(pos_weight·힌트 비율·정규화 매핑·데이터셋 규모)을 함께 저장
- **후속**: ① **#11 팀 승인** ② RunPod A40 환경에서 실학습 ③ 학습 후 `serve_xvla`에 `unity_serve5` 등록 추가(미등록 시 체크포인트 로드가 `KeyError`) ④ §7.7 JPEG 라운드트립 품질 계수 결정

### 🕒 [2026-07-29 16:35] - 액션 스페이스 공유 모듈 분리 및 추론 경로 등록

- **변경 목적**: 파인튜닝 체크포인트(`action_mode=unity_serve5`)를 추론 서버가 열 수 있게 한다. 학습 실행 환경이 **Modal**로 정해진 것도 함께 기록한다
- **수정/추가된 파일**:
  - [unity_action_space.py](file:///C:/mainproject/vla_server/unity_action_space.py) (신규 — 학습·추론 공유 액션 스페이스)
  - [train_xvla.py](file:///C:/mainproject/vla_server/train_xvla.py) (수정 — 액션 스페이스 정의를 공유 모듈로 이관, 채널 계약 assert 추가)
  - [serve_xvla.py](file:///C:/mainproject/vla_server/serve_xvla.py) (수정 — `load_policy`가 정책 로드 전 등록)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §7.8에 왕복 검증 결과·Modal 실행 환경 추가)
  - [README.md](file:///C:/mainproject/vla_server/README.md) (수정)
- **세부 변경점**:
  - **의존 방향 교정**: 추론 서버가 학습 스크립트를 import하는 형태를 피했다. 액션 스페이스는 학습의 산출물이 아니라 **양쪽이 지켜야 하는 계약**이므로 별도 모듈로 두고 둘 다 import한다
  - **왕복 검증**: 베이스 가중치 + 파인튜닝 config로 체크포인트를 만들어 ① 저장(정책+전후처리기+`train_meta.json`) ② **미등록 프로세스 로드 → 의도대로 `KeyError` 즉시 실패** ③ `serve_xvla.load_policy` 재로드 성공 ④ `infer_chunk` 출력 **(30, 5)**, a4가 sigmoid 확률값(0.446~0.454)까지 확인. 39단계까지 🔴였던 "체크포인트 왕복" 항목이 해소됐다
  - **`build_observation` 상태 차원이 5로 내려간 것도 확인** — 파인튜닝 config의 상태 피처 정정이 추론 전송 차원에 그대로 반영된다(코드 변경 없이 config만으로 정합)
  - **Modal 실행 환경 기록**: 데이터셋 반입(1.2GB)·체크포인트 회수(편당 3.5GB)·베이스 캐시와 함께, **선점 중단 시 §7.4 이어 학습 금지와 충돌**한다는 점을 결정 항목으로 등록. GPU는 팀 결정대로 **L40S(48GB)** — 옵티마이저 상태 포함 14.4GB에 여유 33GB라 메모리는 병목이 아니며, 대역폭이 A100보다 낮은 만큼 첫 100 step 실측으로 총 소요를 확정한다
- **후속**: ① Modal 앱 정의(이미지·Volume·엔트리포인트) 작성 ② #11 팀 승인 ③ 실학습

### 🕒 [2026-07-29 17:20] - Modal 앱 작성 (L40S · Volume 업로드 방식)

- **변경 목적**: 학습 실행 환경을 코드로 고정한다. GPU는 팀 결정대로 L40S(48GB), 데이터셋 반입은 Volume 업로드로 확정
- **수정/추가된 파일**:
  - [modal_train.py](file:///C:/mainproject/vla_server/modal_train.py) (신규 — Modal 이미지·Volume·엔트리포인트)
  - [train_xvla.py](file:///C:/mainproject/vla_server/train_xvla.py) (수정 — `build_parser`/`parse_args` 분리, `train(args, on_checkpoint=...)` 훅 추가)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §7.8에 Modal 앱 구성·설계 근거·미검증 항목 기재)
  - [README.md](file:///C:/mainproject/vla_server/README.md) (수정 — Modal 실행 절차)
- **세부 변경점**:
  - **역할 분리**: Modal 쪽은 실행 환경(이미지·Volume·GPU)만 책임지고 학습 로직은 `train_xvla`가 그대로 수행한다. 인자는 **같은 CLI 파서**를 통과시켜 기본값과 §7.4 가드를 한 곳에서만 유지한다
  - **재개 불가 실행에 맞춘 설계 3가지**: ① `retries=0` — 자동 재시도는 §7.4상 "처음부터 다시"를 조용히 반복한다 ② **체크포인트마다 Volume 커밋**(`on_checkpoint` 훅) — 커밋 전 쓰기는 컨테이너 로컬에만 있어 끝에서 죽으면 중간분까지 사라진다 ③ **CPU 전용 `verify` 엔트리포인트** — 업로드 누락·스키마 불일치(§7.3)를 L40S 요금 없이 먼저 잡는다
  - **버전 고정**: 이미지의 torch 2.10.0 / lerobot 0.4.4 / transformers 4.57.6은 로컬 검증 환경과 동일하다. cu128 지정은 로컬 Blackwell 사정이라 L40S(Ada)에서는 불필요해 뺐다
- **미검증**: 로컬에 `modal`이 없어 **원격 실행을 한 번도 하지 않았다**. 첫 `modal run`에서 이미지 의존 해상·`add_local_python_source` 경로·실측 스텝 시간(24시간 상한 대비)을 확인해야 한다
- **후속**: ① `--steps 100` 실측으로 총 소요·비용 확정 → 30k step 확정 ② #11 팀 승인 ③ 본 학습

### 🕒 [2026-07-29 18:05] - §7.5 미확인 항목 해소 — 전처리기 누락 시 동작 실측

- **변경 목적**: 학습 모델을 HuggingFace에 올리기로 한 만큼, "가중치만 올렸을 때" 조용히 잘못된 눈금으로 도는지 여부를 배포 전에 확정한다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.32 → **v0.33**, §7.5 🔴 항목 해소)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 본 이력 추가)
- **세부 변경점**:
  - **실측 방법**: 정상 체크포인트를 만든 뒤 파일을 실제로 지워 두 가지 부분 업로드를 재현했다 — ① 가중치만(`config.json` + `model.safetensors`) ② 전처리기 json은 있고 통계 `.safetensors`만 누락
  - **결과: 둘 다 로드가 실패한다.** ①은 `ProcessorMigrationError`(`policy_preprocessor.json` 없음), ②는 로더가 누락 파일을 Hub에서 받으려다 실패. 코드 근거로 `pipeline.py`의 `_load_step_state`에 **예외 처리가 없어** 조용히 넘어가는 분기 자체가 존재하지 않음을 확인했다
  - **함의**: §7.5의 "전처리기 동반 push 필수"는 사람이 지켜야 하는 규율이 아니라 **로더가 강제**하는 조건이다. 잊으면 배포 시점에 즉시 드러나므로 통계 출처 로깅은 불필요하다
  - **부수 확인**: 상태 `[0.5, −0.2, 60.0, 1.0, 10.0]` → `[−0.822, −0.128, 0.822, 0.858, 0.036]`로 정규화돼 데이터셋 통계(s0 mean 1.871/std 1.667, s2 mean 0.993/std 71.775)와 정확히 일치했다. **§1.2.1 A안(`STATE: MEAN_STD`)이 실제 체크포인트에서 작동**함을 확인한 것이다
- **코드 변경 없음** (조사·문서 전용)
- **후속**: ① `modal_train.py`에 학습 종료 후 HF push 단계 추가(토큰은 `modal secret`) ② `--steps 100` 실측 ③ #11 팀 승인

### 🕒 [2026-07-29 18:40] - 체크포인트 HF 업로드 단계 추가 (Modal `push`)

- **변경 목적**: 학습 산출물을 HuggingFace private repo로 올리는 경로를 코드로 고정한다(§7.5). 편당 3.5GB라 랩톱을 경유하면 전송이 두 번이므로 컨테이너에서 바로 올린다
- **수정/추가된 파일**:
  - [modal_train.py](file:///C:/mainproject/vla_server/modal_train.py) (수정 — `push` 함수 및 업로드 사전 검사 추가)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §7.5·§7.8 반영)
  - [README.md](file:///C:/mainproject/vla_server/README.md) (수정 — push 명령 추가)
- **세부 변경점**:
  - **`push`를 학습 함수와 분리**: ① 업로드는 외부로 나가는 동작이라 결과를 본 뒤 명시적으로 실행하는 편이 낫고(발산한 실행의 자동 배포 방지) ② HF 토큰 시크릿을 학습 실행의 조건으로 만들지 않기 위해서다
  - **업로드 사전 검사**: `config.json` / `model.safetensors` / `policy_preprocessor.json` / 전처리기 통계 safetensors가 모두 있어야 올린다. 직전 실측(§7.5)에서 확인한 실패 조합 세 가지를 오프라인 재현 테스트로 전부 차단함을 확인했다 — 가중치만·통계 누락·**후처리기 통계만 있는 경우**(패턴을 `preprocessor_step`으로 잡아 `policy_postprocessor_step_*`과 겹치지 않게 했다). 스텝 인덱스가 바뀌어도 통과한다
  - **덮어쓰기 방지**: `--revision`으로 트랜치별 브랜치/태그를 쓰거나 repo를 나눈다. 덮어쓰면 도달률 곡선의 앞 점이 사라진다(§7.5)
  - 기본값 `private=True` — 게임 자산 파생물이므로 공개 repo로 나가지 않게 한다
- **미실행**: HF 업로드는 계정·토큰이 필요한 외부 동작이라 **실행하지 않았다.** 검증한 것은 사전 검사 로직의 오프라인 재현뿐이다

### 🕒 [2026-07-29 20:40] - Modal 원격 실행 개시 — 데이터셋 업로드·verify 통과, push 앱 분리

- **변경 목적**: 학습 착수를 위해 Modal 계정·볼륨·데이터셋을 실제로 구성하고, 업로드 무결성을 GPU 요금 없이 검증한다
- **수정/추가된 파일**:
  - [modal_push.py](file:///C:/mainproject/vla_server/modal_push.py) (신규 — 업로드 전용 앱으로 분리)
  - [modal_train.py](file:///C:/mainproject/vla_server/modal_train.py) (수정 — `push` 제거, 분리 사유 주석)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §7.8에 원격 실행 결과·시크릿 해석 실측 기록)
  - [README.md](file:///C:/mainproject/vla_server/README.md) (수정 — push 명령 경로 갱신)
- **세부 변경점**:
  - **볼륨 3개 생성 및 데이터셋 업로드**: 1차 트랜치 1.16GB. LeRobot v3가 이미지를 parquet에 담아 **파일이 17개뿐**이라 전송이 빨랐다(개별 PNG 23,827개가 아니다)
  - **`verify` 통과**: 에피소드 239편 / 프레임 23,827 / 청크 30 / `pos_weight` **46.1** — 로컬 실측과 동일해 업로드 무결성이 확인됐다. 이미지 빌드(torch 2.10.0 · lerobot 0.4.4) 의존 해상과 `add_local_python_source` 경로도 함께 검증됐다
  - **⚠️ `push` 앱 분리 (실측 기반 수정)**: 첫 `verify` 시도가 `NotFoundError: Secret 'huggingface' not found`로 **앱 로드 단계에서** 실패했다. Modal은 앱의 모든 함수 시크릿을 로드 시 해석하므로, 업로드 함수가 같은 앱에 있으면 HF 토큰 없는 사람은 학습·검증조차 못 한다. 가짜 시크릿으로 우회하지 않고 `modal_push.py`로 앱을 분리했다 — 자격증명 결합을 남긴 채 증상만 가리는 방식이기 때문이다
- **다음**: GPU 스텝 시간 실측(`--steps 100`). GPU 등급(L40S vs RTX PRO 6000)은 단가 확인 후 결정 대기

### 🕒 [2026-07-29 21:30] - GPU 프로브 실측(L40S vs RTX PRO 6000) 및 진행 표 도입

- **변경 목적**: 30k step 본 학습 전에 GPU 등급을 실측으로 정하고, 학습 중 추세를 읽을 수 있는 로그 형식을 갖춘다
- **수정/추가된 파일**:
  - [train_xvla.py](file:///C:/mainproject/vla_server/train_xvla.py) (수정 — 구간 평균 진행 표, `metrics.csv`, `format_elapsed`)
  - [modal_train.py](file:///C:/mainproject/vla_server/modal_train.py) (수정 — GPU·CPU·RAM 환경변수화, 프로필 인자 전달, 로그 주기 기본 100)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §7.8에 프로브 실측·GPU 결론·표 형식 기록)
- **세부 변경점**:
  - **GPU 프로브 결론**: 정상 처리량 L40S **2.71 it/s** vs RTX PRO 6000 **4.41 it/s** = **속도비 1.63×**. 손익분기(단가비) 1.28×를 넘으므로 **RTX PRO 6000이 더 싸고 빠르다**(30k step 기준 $9.3 / 1.9시간 vs $11.8 / 3.1시간). 실행이 짧으면 §7.4 재개 불가 리스크도 줄어든다
  - **손익분기의 비직관적 성질**: CPU·RAM 추가분($1.88/hr)이 두 GPU에 공통으로 붙어, **프로필을 키울수록 손익분기 비율이 내려간다**(1.55 → 1.28). 고정비를 짧게 쓰는 쪽이 유리해지기 때문이다
  - **Blackwell 커널 우려 해소**: PyPI `torch==2.10.0`이 sm_120에서 그대로 동작했다. 로컬 RTX 5060에서 cu128 인덱스를 따로 지정해야 했던 것과 달리 이미지 수정이 불필요하다
  - **진행 표 도입**: 로그를 100 step 구간 **평균**으로 바꾸고 `metrics.csv`를 남긴다. 마지막 배치 값은 튀어서 추세를 못 읽고, 누적 it/s는 워밍업이 섞여 GPU 비교에 쓸 수 없었다(이번 비교도 손으로 역산했다). 구간 it/s로 바꿔 그 작업이 사라졌다
  - **버그 수정**: Modal 로그의 프로필 표기가 실제 GPU와 달랐다(RTX 실행인데 L40S로 출력). 컨테이너가 모듈을 다시 import해 `os.environ` 기본값을 읽은 탓 — 데코레이터는 로컬 평가라 GPU 자체는 정상이었고 **로그만 거짓말**했다. 프로필을 로컬에서 문자열 인자로 전달하도록 수정
  - 로컬 CPU 2 step 실행으로 표·CSV 출력 형식을 검증했다(GPU 요금 없이)
- **관찰 — 후속 확인 필요**: grad norm이 클립 한계(10)를 계속 초과한다(L40S 40~48, RTX 19~24). 초반이라 정상 범위일 수 있으나 본 학습에서 수천 step 뒤에도 유지되면 학습률을 재검토한다
- **다음**: #11 팀 승인 후 RTX PRO 6000으로 30k step 본 학습

### 🕒 [2026-07-29 23:55] - 1차 트랜치 파인튜닝 완료 (RTX PRO 6000, 30k step)

- **변경 목적**: 1차 트랜치 239편으로 X-VLA 파인튜닝을 수행해 §5.1 도달률 측정 대상 체크포인트를 확보한다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §7.8에 학습 결과·손실 추이·후속 확인 항목 기록)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (수정 — 본 이력 추가)
  - 산출물: Modal Volume `vla-serve-checkpoints`의 `/t1/step_{010000,020000,030000}` + `metrics.csv`
- **세부 변경점(실행 결과)**:
  - **30,000 step / 1시간 55분 / 평균 4.34 it/s / 약 $9.5.** 프로브 예측(1.9시간)과 일치
  - **손실 1.96 → 0.107 단조 감소**, 발산·정체 없음. 체크포인트에 전·후처리기와 정규화 통계가 모두 포함돼 §7.5 요건을 충족
  - **후반 학습은 a4에 집중**: `continuous_loss`가 20k 이후 0.044 → 0.042로 멈춘 반면 `interact_loss`는 0.159 → 0.065로 계속 하강. 양성 2.12%의 희소 신호라 늦게까지 배우는 것이 자연스럽다
  - **grad norm이 전 구간 클립 한계(10) 초과**(21 → 11.7 → 16 진동). 매 스텝 클리핑이 걸려 실효 학습률이 눌린 상태로 학습됐다 — 도달률 미달 시 1순위 재검토 대상
  - 로그 `lr`은 `XVLAAdamW`의 param group 0(VLM, 기준 lr × 0.1) 값이라 해석 주의
- **판단 유보**: 위 숫자는 **학습 손실**이며 정책 성능이 아니다. §5.1 도달률 측정 전까지 "잘 배웠다"고 결론짓지 않는다. §1.1.7(224×224 두 자릿수 배지 판독 미확인)이 실패 시 후보 1순위다
- **미해결 채무**: #11(`STATE: MEAN_STD`) 팀 승인 없이 실행했다. 팀이 다른 안을 택하면 이 체크포인트는 폐기·재학습 대상이다(약 $9.5 규모)
- **다음**: ① 체크포인트 로드·a4 분포 확인 ② HF 업로드 또는 로컬 회수 ③ 평가 러너로 §5.1 도달률 측정

### 🕒 [2026-07-30 00:40] - 체크포인트 점검 — BCE 작동 확인, 클램프 경로 재확인

- **변경 목적**: 파인튜닝 산출물이 추론 배관에서 실제로 동작하는지, 특히 §2.1 BCE가 상호작용을 학습했는지 확인한다
- **수정/추가된 파일**:
  - [modal_check.py](file:///C:/mainproject/vla_server/modal_check.py) (신규 — 추론 경로 로드 + 정답 프레임 대조)
  - [modal_train.py](file:///C:/mainproject/vla_server/modal_train.py) (수정 — `base_image` 분리, 로컬 소스 미포함 이미지를 다른 앱이 확장할 수 있게)
  - [modal_push.py](file:///C:/mainproject/vla_server/modal_push.py) (수정 — 같은 import 버그 선제 수정)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §7.8에 점검 결과·클램프 경로 기록)
- **세부 변경점**:
  - **BCE 작동 확인**: 양성 20 / 음성 20 프레임 대조에서 **양성 평균 a4 0.704(13/20이 0.5 초과) / 음성 평균 0.0005(0/20)**. 베이스는 전 상황 0.446~0.454로 발화 자체가 불가능했다 — `pos_weight` 46이 희소 신호(양성 2.12%)를 실제로 살렸다. **오발 0건**
  - 재현율 13/20은 하한이다 — 청크 0번 스텝만 대조해 한 틱 오차를 실패로 센다
  - **Modal 로컬 소스 버그**: 실행 파일이 import하는 **형제 모듈은 자동으로 올라가지 않는다**. `modal_check`가 `ModuleNotFoundError: modal_train`으로 죽었고, 같은 결함이 `modal_push`에도 있어 함께 고쳤다(HF 업로드 시도 시 동일하게 죽었을 것)
  - **⚠️ 자기 진단 정정**: "추론 경로에 클램프가 없다"는 앞선 판단은 **틀렸다**. `VlaInferenceClient:360`에 클램프 코드가 없어 그렇게 봤으나, `TeleopActionChunk.At`이 `new TeleopAction(...)`을 거치고 그 생성자가 `ClampSigned`로 [-1,1]을 강제하며 `AI_Movement.SetMoveInput`이 크기까지 제한한다. **코드 변경 없이 종결**
  - 모델 출력 실측 범위 **[−1.216, +1.370]** — `ACTION:IDENTITY`의 자연스러운 결과이며 클램프가 흡수한다. yaw 1.37은 1.0으로 잘려 180°/s 상한을 지킨다(과속이 아니라 포화)
- **다음**: ① HF 업로드 또는 로컬 회수 ② 평가 러너로 §5.1 도달률 측정 ③ #11 팀 승인

---

## 📌 41단계: 평가 러너 Phase 1·2 구현과 도달률 1차 실측

### 사용자 지시 프롬프트

> 평가 러너로 도달률 측정하는거 해줘
>
> 아무도 씬 안 만지고 있으니까 해
>
> 응 계측 추가하고 스모크 다시 돌려줘 그리고 우리 처음엔 네비메쉬 사용할거야 (…) 일단 네비메쉬는 나중에 해보자
>
> 아니 근데 손님이 주문을 하고 좌석에 앉으면 그때 머리위에 배지가 뜨고 음식이 나오면 요리하는 플레이어가 서빙하라는 명령을 내리고 그 때 부터 서빙을 시작하는건데 왜 맨 처음에 주문대에 사람이 있다고 좌석을 헷갈리는거야?
>
> 아니 배선대가 거기가 아니잖아 옆에 빨간색 구역이 배선대야
>
> 빨간 매트에 올라온것을 잡는거야 빨간 매트가 배선대를 나타내는거야

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**씬 파일을 건드리지 않는 배관 조립을 택했다**

Phase 1이 요구한 씬 변경(`VlaInferenceClient` 배치)을 **에디터 메뉴의 런타임 조립**으로 대체했다. 씬은 97,760줄이고 텍스트 병합이 불가능해 팀 규칙 6-5가 동시 작업을 금지한다. 평가 배관은 출시 빌드에 들어갈 물건도 아니다. `ServeModeBootstrap`이 스포너를 `GetOrAdd`하는 기존 관례와 같은 방식이며, 되돌리기가 "플레이 중지"로 끝난다.

**측정보다 먼저 하네스 결함 4건을 잡아야 했다 — 첫 실행은 도달률 0%였다**

| # | 증상 | 원인 |
|---|---|---|
| 1 | 최소거리 2.47m → 37.51m 단조 증가 | 시작 앵커 미지정 → 직전 롤아웃 종료 지점에서 출발 |
| 2 | `setup_failed` | `JumpToOpen()`이 이미 Open이면 no-op → 시계가 주문 마감을 넘김 |
| 3 | 좌석이 항상 `Seat_04_West` | 좌석 이름을 손님 최근접 좌석으로 계산(그 시점 손님은 주문대 앞) |
| 4 | 트레이·상호작용 0회 | 주문 접수 직후 시작 → 음식이 배선대에 오르기 전 |

**#3은 제 잘못된 결론을 낳았다.** "시드가 좌석을 못 바꾼다 → 100회가 무의미하다"고 판단했는데, 난수 스트림을 직접 재현해 보니 시드마다 정상적으로 갈렸다(첫 좌석 pick 0/8/8/11/9). **라벨만 틀렸고 좌석 다양성은 처음부터 정상이었다.**

**#4는 사용자의 게임 흐름 설명으로 드러났다** — 주문 → 착석 → 배지 → 조리 → **배선대에 오름** → 서빙 지시. 러너가 주문 접수 시점에 시작해 "빈 배선대" 상황을 재고 있었다. 계측(트레이 획득·상호작용 발화·배선대 최근접)을 넣자 배선대 1.3m까지 접근하고도 획득 0·발화 0으로 정확히 이 진단이 나왔다.

**1차 실측: 도달률 7/10 = 70%, 서빙 0/10**

정책은 **내비게이션을 학습했다**(지정 손님까지 0.02~1.12m). 병목은 트레이 획득과 상호작용이며, 오배달 0건은 "잘못 배달"이 아니라 **배달 시도 자체가 없음**을 뜻한다. 학습 곡선과 일치한다 — 이동·회전 손실은 1,000스텝에 수렴했고 상호작용 손실만 끝까지 하강 중이었다.

**추론 지연도 함께 개선했다 (§2.2 #2)**

청크를 액티브 소진 후 교체하는 구조 때문에 도착한 계획이 버퍼에서 늙었다(스왑 시점 1.6~2.3초 경과, 30틱 중 16~23틱 폐기). **도착 즉시 교체 + 항상 요청 1건 파이프라인**으로 바꿔 실행 행동의 나이를 약 2.3초 → 0.7~1.0초로 줄였다(버퍼 잔여 2~12 → 16~22틱). 대가는 서버 상시 추론이므로 타깃 GPU 동거 시 재평가가 필요하다.

### 🕒 [2026-07-30 01:20] - 평가 하네스 구현·결함 4건 수정 및 도달률 1차 실측

- **변경 목적**: 파인튜닝 체크포인트의 §5.1 도달률을 실제로 측정한다
- **수정/추가된 파일**:
  - [TeleopEvalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalBatch.cs) (신규 — 배치 집계·Wilson CI·JSON 리포트)
  - [TeleopEvalLauncher.cs](file:///C:/mainproject/Assets/Editor/TeleopEvalLauncher.cs) (신규 — 런타임 배관 조립 메뉴)
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (수정 — 결함 4건 수정 + 단계 진단 계측)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정 — 도착 즉시 교체·파이프라인, `InteractFireCount`)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §5.4.5 신설)
- **세부 변경점**:
  - **런타임 조립**: `AICameraRig`이 ServeMode에 없어 런처가 관측 카메라에 부착하고 1인칭 앵커를 물린다. 카메라 `enabled`는 끈 채로 둔다(수동 `camera.Render()`)
  - **평가 시드** 900000부터 연속 블록 — 녹화분 367편과 미중복 확인
  - **단계 진단 계측** 추가: `everHeldItem`·`firstHoldSeconds`·`minDistanceToServingMat`·`interactFires`. 이 셋이 "배선대에 못 감 / 갔는데 못 집음 / 집고도 못 줌"을 가른다
  - **§1.1.8 #12 해소**: 관측 프레임 상하 방향 정상 확인(천장이 위)
- **미결**: ① `ServingMat.CurrentTray` 기준 재측정 ② 조리 완료 트레이를 누가 배선대에 올리는지 확인 ③ 계측 기준점을 타깃 트레이로 정정 ④ 게이트 100회
- **운영 교훈**: 플레이 모드 중 스크립트 수정·`execute_code`는 도메인 리로드로 런타임 조립분을 파괴한다(배치 10회 손실). 실행 중에는 콘솔 읽기만 한다

### 🕒 [2026-07-30 01:35] - 조리·배선 규약 확인 (평가 미결 항목 해소)

- **변경 목적**: 평가 러너가 조리 완료 트레이를 기다리는 것이 맞는지, 아니면 요리사 역할을 대행해야 하는지 확정한다
- **수정/추가된 파일**: [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §5.4.5 "조리·배선 규약" 추가)
- **세부 변경점**:
  - **ServeMode에서는 주문 접수 후 몇 초 뒤 트레이가 자동으로 배선대에 올라온다** → 러너는 기다리기만 하면 되고, 현재 구현(`ServingMat.CurrentTray` 대기)이 정확하다. 요리사 대행 코드는 불필요
  - **실제 게임플레이는 플레이어가 직접 조리해 올린다** — 평가 환경과 다르다. 도달률·서빙률은 "트레이가 준비된 상태" 전제의 수치임을 명시
  - **학습분 239편도 ServeMode 녹화**이므로 학습·평가가 같은 조건을 공유한다(분포 불일치 없음)
- **코드 변경 없음** (확인·문서 전용)

### 🕒 [2026-07-30 02:30] - 평가 재측정 시도 — 하네스 결함 2건 추가 발견·수정, 리그 동일성 재확인

- **변경 목적**: `ServingMat.CurrentTray` 기준으로 도달률을 재측정한다
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (수정 — 결함 #5·#6)
- **세부 변경점(결함 2건)**:
  - **#5 배선대·배식 대기열 미정리**: `ResetHall`이 손님만 정리했다. `OrderManager.HandleDayStarted`는 **번호만 리셋**하고 주문 큐를 비우지 않으며 `ServingCounterManager`는 `DayStarted`를 **구독하지 않는다.** 그 결과 주문이 누적(대기 10건)되고 이전 롤아웃 트레이가 선입선출 큐 앞자리를 막아 타깃 트레이가 매트에 오르지 못했다 → 조리 대기 90초 타임아웃. 게임 자신의 정리 절차인 **`ServingCounterManager.CollectAllTraysToStack()`** 을 리셋에 추가
  - **#6 손에 든 트레이 파괴가 배식을 깨뜨렸다**: 리셋에서 `Destroy(held)`로 처리했더니 배식 디스패처가 그 인스턴스를 참조한 채 돌아 `"destroyed but you are still trying to access it"` 예외로 배식이 중단됐다. 트레이는 게임의 유한한 풀에서 나오므로 파괴 자체가 부적절하다 → **`TrayStation.ReturnTrayFrom(actor)`**(게임 자신의 반납 경로)로 교체, 실패 시에만 씬 밖으로 치운다
- **관측 — "트레이를 들면 주행이 무너진다"**: 빈손 회차의 손님 최소거리는 0.02~1.12m인데 트레이를 든 회차는 1.97·2.50·9.35m였다. 다만 표본이 3~4회이고 #5·#6 결함과 섞여 있어 **결론 보류**
- **리그 동일성 재확인 (사용자 가설 검증)**: 녹화는 `Player`, 평가는 `TeleopWorkerRig`이므로 카메라 높이 차이를 의심했으나 실측 결과 **완전 동일**했다 — `root.y=0.033 / anchor.local.y=2.350 / anchor.world.y=2.383 / cc.height=1.90 / center.y=0.95` 양쪽 일치. 손 뼈대(`Hand_Right_jnt`)의 카메라 기준 상대 위치도 `(0.676, −1.298, −0.150)` vs `(0.656, −1.298, −0.150)`로 x 2cm 차이뿐이다. **카메라 높이·손 자세 가설 모두 기각**
- **다음 세션 시작점**: 결함 #5·#6 수정본으로 스모크 10회 재실행 → 트레이를 든 상태의 주행 성적을 표본 충분히 확보해 판정

---

## 📌 42단계: 학습·추론 부호/그림자 갭 실측 확정과 평가 하네스 안정화

### 사용자 지시 프롬프트

> 서브모드씬에서 이제 우리가 평가러너를 돌려야 하잖아 근데 우리가 녹화할때는 플레이어로 해서 녹화를 했으면 평가 러너를 돌릴때도 플레이어로 해서 돌려야 하는거 아니야? 플레이어 캐릭터를 복제해서 거기에 넣고 카메라도 플레이어 카메라랑 똑같이 복사해서 넣으면 녹화했던 환경이랑 똑같아서 문제점을 찾는데 더 쉬울거 같은데
> / A/B/C 먼저 돌려줘 / ①④ 수정하고 스모크 10회 다시 돌려줘 / step_030000으로 진행해 / 2 → 1 순서로 진행해줘 / 응 하네스 수정하고 계측 추가해서 다시 돌려줘 / 응 진행해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**"플레이어 복제" 제안의 검증 — 방향은 옳았고 실현형이 달랐다**

복제는 3중으로 불가함을 확인했다: ① `Player_Movement`는 `Input.GetAxis` 직독이라 정책이 주입할 API가 없다 ② `TeleopEpisodeRecorder`의 유일성 검증 3건(`Player_Movement`/`Player_ItemPickup`/`CameraRig` 각 1개)이 깨져 녹화가 불가능해진다 ③ `ServingTray` 등의 싱글턴 캐싱(`FindFirstObjectByType` + `Camera.main`)이 비결정적으로 엉킨다. 대신 **"녹화 환경과 같게"의 실현형 = 눈·손 규약의 1:1 정렬**로 재정의하고 A/B/C 삼중 측정으로 갭을 실측했다.

**A — s4 부호 확정 (33,901프레임 전량, 쿼터니언 역산 회귀)**

- s4 ↔ 실제 앙각: 상관 **−1.0000** → 데이터는 "양수=아래" 확정 (§1.2.2 유지)
- a3 ↔ Δ앙각: 상관 **+0.74** → **a3는 "양수=위"가 맞았다** — §1.2.2가 a3까지 반대로 본 것은 과잉 일반화였음을 정정
- 핵심 발견: 레코더는 `CameraRig`(양수=아래), 추론은 `AICameraRig.PitchDegrees`(양수=위)를 써서 **추론 s4가 학습 대비 부호 반대**. `STATE: MEAN_STD` 통계(mean +9.64, std 10.02)로 환산하면 아래 20° 자세에서 **약 4σ 오염**이 매 관측 들어가고 있었다
- 리플레이 교차 검증: 이 부호 오류만으로 pitch 오차 = 2·|s4|가 되어 **367편 전량이 허용 오차 1°를 통과 불가**(중앙값 47.8°). 실재생 1편의 보고값 38.406°가 산술로 소수점까지 재현됨

**B — 눈은 픽셀 단위로 동일, 그림자만 달랐다**

같은 포즈 렌더 비교: near clip 정렬 시 **평균 차이 0.00/255**. 유일한 실질 갭은 **자기 그림자** — 녹화는 Player 스킨이 `ShadowsOnly`로 그림자를 남기는데 평가 리그는 활성 스킨 0개. 아래 35°에서 픽셀 32% 차이(배선대·바닥 집중). near 0.3 차이는 0.07/255로 기각, JPEG q85 왕복은 1.44/255로 수용.

**C — 리플레이 실측: 명령 재현은 완벽, pitch 오차는 부호 산술로 전액 설명**

성공 에피소드 재생 결과 interact 발화 틱 완전 일치·actionMismatch 0. yaw 2.806°는 해당 에피소드의 a2 클램프 손실 총량 2.81°와 일치(라벨링 규약이지 리그 문제 아님). 가속 프로파일 우려는 기각 — 정지→전진 353건에서 s0이 첫 틱부터 3.500(스무딩이 10Hz 해상도에서 포화).

**수정 4건 + 평가 전용 조립 원칙**

① `VlaInferenceClient` s4 부호 정렬(1줄) ② `TeleopReplayPlayer` 시작 복원·종단 비교에 `ToSemanticPitch` 변환 ③ `TeleopEvalLauncher.MatchRecordingSilhouette` — 조종 리그에 `CH_Waitress`를 `ShadowsOnly` 착용 + Player 렌더러 숨김(본편 `ServeModeCharacterSwap`에 넣으면 녹화 프레임에 NPC로 찍히므로 평가 조립에 한정) ④ `.gitignore`에 `/runs/`(체크포인트 3.5GB 커밋 방지).

**하네스 결함 2차 4건(#5~#8) — 측정 도구 자체가 멈추던 것들**

A/B 시도 중 추론 클라이언트가 `IsRunning=true`인 채 22분 정지하는 wedge를 발견, 4겹으로 차단했다: 틱 예외 격리+커서 재검사(#5), 배치의 자식 코루틴 분리+벽시계 상한 240초+`AbortRollout`(#6), 통계 로그 도배 차단(#7), async `StartInference`의 카운터 리셋 순서로 생긴 유령 발화(#8 — 유령 거리값이 직전 롤아웃 발화 수와 정확히 일치함을 검산으로 확정).

**계측 확장과 병목 재정의**

`heldTargetTray`/`firstHeldItemName`/`cookWaitSeconds`/`detail`/발화 시점 스냅샷(`firesHoldingTargetTray`·`minFireDistance`·`fireLog`)을 추가했다. 결과: 트레이 획득 7/10·손님 근접 0.74~1.25m은 각각 성립하는데 **서빙 반경 2.5m 내 트레이 보유 발화가 0회** — seed 900000의 최초 오배달(타깃 트레이를 들고 10m 지점 발화 → 그 자리 손님에게 서빙 확정)로 기계장치 전체가 작동함이 입증됐다. 실패는 배관이 아니라 "누구 앞에서 누르는가"라는 정책 판단으로 좁혀졌다(§8 사다리 영역). 부수 확정: `setup_failed`는 조리 대기 90초 타임아웃이며 요리사 NPC 타이밍은 시드로 고정되지 않는다.

**모델 스택 순서 질의 응답 (PRD §6 근거)**

"3종(STT·VLM·VLA)을 다 넣고 테스트하지 않는 이유"에 대해: PRD §6이 VLA 단독 검증(3단계)을 Qwen(5)·Whisper(6) 연결보다 앞에 두는 이유를 정리했다 — ① Qwen 연결은 지시문 문자열의 생산 주체만 바꾸고 VLA 입력 분포를 바꾸지 않는다(기본 경로가 힌트 `unavailable`) ② 로컬 8GB로는 3종 동거가 물리적으로 불가(A40 48GB 필요) ③ §11 손절 지점이 3단계에 설계돼 있다. 단 지연 임계값 동결·30분 게이트·타깃 소실 대응은 통합(5~7단계)에서만 가능함을 병기.

### 🕒 [2026-07-30 15:10] - 부호·그림자 수정과 하네스 안정화, 계측판 스모크 완료

- **변경 목적**: 42단계 상기 결정의 구현 — 학습·추론 관측 정렬, 평가 하네스의 자기 방어, 서빙 0% 원인의 계측 확정
- **수정/추가된 파일**:
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정 — s4 부호 정렬, 틱 예외 격리, 커서 범위 재검사, 요청 3초 워치독, 로그 도배 차단, 카운터 리셋 순서)
  - [TeleopReplayPlayer.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopReplayPlayer.cs) (수정 — `ToSemanticPitch` 변환 2곳)
  - [TeleopEvalLauncher.cs](file:///C:/mainproject/Assets/Editor/TeleopEvalLauncher.cs) (수정 — `MatchRecordingSilhouette` 그림자 실루엣 정렬)
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (수정 — 타깃 트레이·발화 스냅샷 계측, `AbortRollout`)
  - [TeleopEvalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalBatch.cs) (수정 — 자식 코루틴+벽시계 워치독, 신규 필드 로그·JSON, `detail` 이스케이프)
  - [.gitignore](file:///C:/mainproject/.gitignore) (수정 — `/runs/` 제외)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.34: §1.2.2 재실측 정정, §5.4.3 실측 보강, §5.4.5 2차 실측·하네스 결함 2차)
- **세부 변경점**:
  - 체크포인트 `t1/step_030000`(3.28GB)을 Modal 볼륨에서 회수, `train_meta.json`으로 `STATE: MEAN_STD`·`ACTION: IDENTITY`(#11 A안 반영) 확인. 정규화 통계의 s4 분포(mean +9.64)가 부호 진단을 교차 확인
  - 스모크 3회 실측: 수정 전 도달 70%/아이템 1/10/발화 5회 → 수정 후 30~50%/5~7/10/41회. 도달률 변동은 추론 타이밍 비결정성에 의한 노이즈(같은 구성 2회가 30↔50%), 아이템 획득·발화 증가는 일관 재현
  - 최초 오배달 1건 관측(seed 900000) — 서빙 기계장치 전체 작동 입증
  - `TeleopActionChunk.At`의 `[0, 0)` 예외는 스왑 직후 커서=chunk_len 경로로 재현 가능성 확인(가드 추가). 근본 원인의 완전 확정은 미해결로 남김
- **미결**: ① s4 부호 단독 효과 A/B(진행 중 — A 조건 배치 실행 중) ② 발화 위치 정책 문제는 §8 사다리(데이터 증량/Qwen 힌트) 결정 필요 ③ 조리 대기 타임아웃(시드 비고정)으로 롤아웃 2/10 손실 — 상한 연장 또는 요리사 NPC 대기 로직 검토

### 🕒 [2026-07-30 15:30] - s4 부호 단독 효과 A/B 완료 — 발화 4배·획득 2배, 도달률 무관

- **변경 목적**: 42단계 미결 ① 해소 — 부호 수정의 효과를 다른 변경(러너 개선·그림자·계측)과 분리해 측정한다
- **수정/추가된 파일**:
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정 — A 측정용 부호 원상 후 **복원 완료**, 컴파일 확인)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §5.4.5에 A/B 결과표 추가)
- **세부 변경점 (측정 결과, 시드 900000~900009 동일·코드 차이 s4 한 줄)**:
  - A(버그)  : 도달 50% · 아이템 3/10 · 발화 5롤아웃 10회 · 서빙 0
  - B(수정)×2: 도달 30/50% · 아이템 5/10·7/10 · 발화 8롤아웃 41회·41회 · 서빙 0
  - **판정**: 도달률은 부호 무관(노이즈 대역 내). **발화 총량 4배·아이템 획득 약 2배가 B 2회에서 동일 재현** — 부호 수정은 상호작용 관여를 실질 개선. 서빙 0%(근거리 발화 부재)는 양쪽 동일 잔존 → §8 사다리 대상
  - #8(유령 발화) 수정 검증: A 실행에서 t=0.0 유령 소멸, 발화 수 = 로그 항목 수 전 롤아웃 일치
  - 부수 관측: A에서 `CupEmpty` 오픽업 1건(seed 900006) — 무조준 픽업 오작동의 첫 실측, 단 1건이라 조준 픽업 구현은 보류 유지

### 🕒 [2026-07-30 16:10] - 지시문 형식 결함 수정, oracle 진단 완료 — 판정: 제어 문제, 사다리 1칸

- **변경 목적**: 서빙 0%의 원인을 §4.8 oracle 진단으로 인지 vs 제어로 격리하고, 사다리 칸을 결정한다
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (수정 — 지시문에 `VISUAL_HINT` 접미사 상시 포함, oracle 힌트 계산·계측)
  - [TeleopEvalLauncher.cs](file:///C:/mainproject/Assets/Editor/TeleopEvalLauncher.cs) (수정 — oracle 메뉴, 몸 마스크 부착, 힌트 카메라 배선)
  - [TeleopEvalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalBatch.cs) (수정 — `hintStats` 로그·JSON)
  - [ServeModeObservationBodyMask.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeObservationBodyMask.cs) (신규 — 관측 카메라 렌더 순간에만 몸 숨김, 관전·출시용)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §5.4.5 형식 결함·oracle 진단 기록)
- **세부 변경점**:
  - **지시문 형식 결함**: 학습은 항상 `{task} VISUAL_HINT={hint}` 합성(unavailable 포함) — 평가의 접미사 없는 문자열은 학습 분포 밖이었다. 수정 후 두 실행에서 **최초 서빙 성공 각 1건**(접미사 없는 40롤아웃 누적 0건 대비)
  - **oracle 진단(n=10 ×2)**: 대조군(unavailable) 서빙 1/10 ↔ oracle(정답 힌트) 서빙 1/10 — **정답 위치를 알려줘도 서빙이 뚫리지 않는다**
  - **판정: 제어(행동) 문제 → 사다리 1칸(데이터 증량).** 결핍 행동 = "타깃 트레이를 든 채 접근 유지 + 2.5m 내 발화"(oracle 900003: 트레이 보유 발화 21회 전부 18~25m 원거리). 한계 병기: 힌트 72~89% not_visible(탐색 유도 불가), oracle의 100% 정답 비율은 학습 30%와 다름
  - 관전 개선: AI 몸이 사람 화면에 보이고 관측에는 안 들어가는 마스크 방식으로 전환(유령 문제 해소, 출시 동작과 동일 원리)
  - 부수: 체크포인트 무결성 검증 1건 — "t1이 pos_weight=100으로 덮어써졌다"는 대화 내 미확인 주장(출처 불명)을 실측으로 반박(로컬 train_meta pos_weight=46.089, t1_backup 부재). 오늘 결과 유효
- **미결**: ① 사다리 1칸 실행 계획(2차 트랜치 구성 — 서빙 접근 구간 보강)은 팀 결정 필요 ② 조리 대기 간헐 실패(매 배치 1~2회, 시드 비고정) 원인 미확정 ③ 오픽업 2건 누적(CupEmpty·Potato) — 조준 픽업 재론 여지

### 🕒 [2026-07-30 16:35] - n=100 게이트 기준선 착수 + 2차 트랜치 계획 제안 작성

- **변경 목적**: 2차 학습 효과를 잴 정밀 기준선 확보(§5.1 n≥100 최초 충족)와, 사다리 1칸의 실행 계획을 팀 결정용으로 문서화
- **수정/추가된 파일**: [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — v0.35: §7.2 "2차 트랜치 계획 🟡 제안" 신설)
- **세부 변경점**:
  - **n=100 게이트 실행 중** — 16:23 시작, 시드 900000~900099, 기준 형식(unavailable)·비(非)oracle, 로컬 서버(step_030000). 완료 예상 약 19:05, 리포트 자동 감시 중
  - **2차 트랜치 제안 요지**: `Serve` 200편(1차 209편과 동급, 병합 후 약 2배) / 수거는 기회 수집. 1차 커버리지 규칙 승계 + 신규 강조 2(서빙 접근 다양화, 복구 케이스 약 20% — 실측 결핍 행동 직접 대응). 판정선: 재학습 후 같은 시드 n=100에서 서빙 40%대면 증량 유효, 정체면 사다리 2칸(Qwen 힌트) 전환
  - 팀 결정 항목 4: 규모 / 복구 비중 / 수거 목표 0 / 홀드아웃 신규 예약
  - 소요 재계산: 순녹화 200편 ≈ 2.5시간(4인 분담 1인 40분), 전체 파이프라인 2~3일, 학습비 ~$10대

### 🕒 [2026-07-30 19:10] - n=100 게이트 기준선 완료 — 오배달 15% 발견, 타깃 선별이 우연 수준

- **변경 목적**: §5.1 규격(n≥100)을 최초 충족하는 기준선 확정 — 2차 트랜치의 비교점
- **수정/추가된 파일**: [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §5.4.5 게이트 기준선·판정 갱신)
- **세부 변경점 (측정 결과, 154분·시드 900000~900099)**:
  - 게이트 3종 전부 미달: 도달 **24.0%** CI[16.7,33.2] / 서빙 **4.0%** CI[1.6,9.8] / 오배달 **15.0%**
  - **신규 발견**: 완주 회차 19회(성공 4+오배달 15)의 정답 선택률 4/19=21% ≈ 무작위(1/5). n=10에서 안 보이던 것 — **운동 프로그램 빈도(제어)와 타깃 식별(인지)의 복합 결핍**으로 oracle 판정을 갱신. 2차 판정 시 서빙률과 오배달률을 반드시 함께 읽어야 함(서빙↑+오배달↑ = 운동만 개선)
  - `setup_failed` **18/100** — 측정 손실 큼. 조리 대기 실측 평균 18.4s/최대 22.1s로 상한 90→45s 축소 여지 확정, 디스패처 간헐 정지 조사와 함께 하네스 1순위 등록
  - 스모크(n=10) 예비치 10%가 4.0%로 수렴 — n=100의 필요성 실증
- **다음**: ① 2차 트랜치 녹화(승인 대기 3건) ② 하네스: 조리 대기 상한 45s + 디스패처 조사 ③ 재학습 후 같은 시드 재측정

### 🕒 [2026-07-30 19:40] - 2차 트랜치 팀 결정 전부 확정 — 녹화 진행 중

- **변경 목적**: §7.2 2차 트랜치 계획의 미결 항목을 팀 결정으로 닫는다
- **수정/추가된 파일**: [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §7.2 결정 확정·실제 녹화 구성 기록)
- **세부 변경점**:
  - ① 규모 **200편** ② 복구 케이스 **30~40%**(제안 20%에서 상향) ③ 수거 **0편** ④ 홀드아웃 **1차 규칙 유지·신규 예약 없음**(트랜치 간 시험지 고정 — 곡선 비교 성립 조건)
  - 실제 구성: **2인×100편**. 1인 표준 접근, 1인 홀 순회(배지 훑기) 후 서빙 — 순회는 탐색 시연으로 수행하되 직행 서빙을 절반쯤 섞도록 권고, 두 자릿수·조명 배분은 각자 세션 반분으로 충족
  - 배선대 스크린 응시 문의에 관측 순수성(§4.5) 기준으로 답변 — 카메라에 찍히는 씬 물체는 허용, 1차와 동일하게 자연스럽게 녹화

### 🕒 [2026-07-30 19:45] - 하네스 후속: 조리 대기 45s 축소 + 배선 정지 스냅샷 계측·재현·원인 압축

- **변경 목적**: n=100에서 측정의 18%를 잃은 `setup_failed`(배선 정지)의 원인 확정 준비와 대기 낭비 제거
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (수정 — 조리 대기 상한 90→45s, `DescribeServingPipeline` 타임아웃 스냅샷)
  - [TeleopEvalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalBatch.cs) (수정 — 벽시계 워치독 240→180s)
  - [TeleopEvalLauncher.cs](file:///C:/mainproject/Assets/Editor/TeleopEvalLauncher.cs) (수정 — 몸 마스크 반영 로그 문구)
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §5.4.5 원인 조사 기록)
- **세부 변경점**:
  - 콘솔 산술: 자리 배치 100/100 vs 매트 이동(No.1) 82회(=유효 수) → 고장은 전부 "자리→매트" 구간
  - 검증 스모크(13.4분)에서 고장 1회 재현, 스냅샷 확보: **매트=No.2, 자리=[3,4,5], 스택=7, 타깃(No.1) 태그 소멸** — #1 트레이가 배치 후 태그째 스택으로 회수된 정황. 조리 대기 중엔 러너가 반납 경로를 부르지 않으므로 **직전 롤아웃 잔존 참조의 뒤늦은 반납** 가설 유력(스택 맨 위 재사용 경합)
  - 45s 상한 정상 동작 확인(정상 롤아웃 오판 0), 스냅샷이 detail로 리포트에 저장됨
- **미결(다음 세션)**: ① 조리 대기 중 "태그 소멸 즉시 감지" 추가 → 소멸 시각으로 범인 코드 특정 ② 수정 방향 결정(소멸 경로 차단 vs 스택 맨 아래 인출) ③ 오배달 3/10 재관측 — n=100의 15%와 정합

### 🕒 [2026-07-30 20:15] - 멘토 전달 패키지 제작 + 트랜치 혼입 발견·경계 규칙 기록

- **변경 목적**: 멘토 요청(데이터셋·학습 코드) 대응과, 패키지 제작 중 발견한 1·2차 트랜치 혼입의 관리 규칙 확정
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §7.2에 트랜치 구분 미결·경계 규칙·2차 변환 시 준수사항 3건 기록)
  - 바탕화면 `mentor_package_20260730.zip` (신규, 저장소 외부 — 코드 전체 + 1차 대표 에피소드 1편 + 변환 메타 + 스펙 + 미리보기 PNG 4장 + 안내문, 10.2MB)
- **세부 변경점**:
  - **트랜치 혼입 발견**: 2차 녹화분 218편이 `tranche1_merged`에 합류 중(날짜별 07-27 7 / 07-28 212 / 07-30 218). 경계 규칙 확정 — **폴더명 날짜 ≤07-28 = 1차, ≥07-30 = 2차** (07-29 없음 확인). 1차 변환본은 별도 보존돼 곡선 앞 점 안전
  - 2차 변환 시 준수 3건 기록: 새 repo-id로 변환(`tranche1_lerobot` 덮어쓰기 금지) / 2차 단독 검수는 `--since 2026-07-30` / 경계 규칙을 변환 명령과 함께 기록. 재발 방지로 다음 트랜치는 별도 원본 폴더 권고
  - 패키지 샘플이 처음에 07-30(2차)분으로 뽑혀 **1차(07-28)분으로 교체** — 전달 샘플은 변환된 학습 데이터셋의 일원이어야 하기 때문. 민감정보 하드코딩 없음 검사 통과

### 🕒 [2026-07-31 10:40] - `setup_failed` 범인 특정 — 롤아웃 정리의 트레이 이중 반납 (스택 중복 등록)

- **변경 목적**: 태그 소멸 즉시 감지 계측을 넣어 `setup_failed` 18%의 소멸 주체를 특정한다 (07-30 미결 ① 이행)
- **수정/추가된 파일**:
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정 — `ResetTag()`에 번호 보유 시 호출 스택 로그, 조사 종료 후 제거 예정)
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (수정 — 조리 대기 루프에 타깃 태그 포착·소멸 즉시 감지, 소멸 시 45s 대기 없이 스냅샷과 함께 즉시 종료)
- **세부 변경점**:
  - **범인 확정 (스모크 10회 재현, 시드 900000~900009)**: 롤아웃 정리 순서 결함 — `CollectAllTraysToStack()`(TeleopEvalRunner.cs:583)이 AI가 든 트레이를 손 참조를 비우지 않은 채 스택에 회수 → 직후 `ReturnTrayFrom(actor)`(:606)가 `IsHoldingItem=true`로 성공해 **같은 트레이를 스택에 두 번째 Add**. 콘솔 물증 `[TrayStation] 트레이 반납 (스택 12)` 2회 (트레이 총 11개인데 12)
  - **발현 메커니즘**: 다음 롤아웃 배식이 중복 항목을 두 주문에 배정 → 두 번째 배정(`SpawnCompletedTray`)이 첫 번째 번호를 덮어씀(예: No.1→No.3, ServingTray_11 리셋 로그로 확인) → `FindReadyTray(타깃)` 기아 → `setup_failed`. 트리거 = **직전 롤아웃이 트레이를 든 채 종료**(n=100의 트레이 보유 종료율과 18% 정합, "실패 시드가 실행마다 다름"도 설명됨)
  - **추가 발견 — 평가 오염**: 덮어쓰기가 조리 대기 통과 후 일어나면 `setup_failed` 대신 **에피소드 중 타깃 강탈**(매트/손의 트레이가 자리로 소환·개번호)로 나타나 timeout/wrong_serve로 집계됨. 이번 스모크에서 롤아웃 2·7이 이 경로로 오염 — **n=100 기준선의 정책 실패 일부는 하네스 결함**
  - 스펙의 "본편 잔존 참조의 뒤늦은 반납" 가설은 기각 — 본편이 아니라 러너 정리 코드 자체의 순서 결함
- **수정 방향 (제안, 미적용)**: 정리 순서 교체 — 손 반납(`ReturnTrayFrom`)을 **먼저**, `CollectAllTraysToStack()`을 **나중에**. 반납이 손을 비우고 1회 Add하며, 회수의 `Contains` 중복 검사가 재등록을 막는다. 러너 한정 수정이라 본편 무접촉

### 🕒 [2026-07-31 11:35] - 이중 반납 수정 적용 + 스모크 검증 통과, 임시 계측 제거

- **변경 목적**: 특정된 범인(롤아웃 정리의 트레이 이중 반납)을 수정하고 재발 없음을 스모크로 검증한다
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (수정 — 정리 순서 교체: 손 반납(`ReturnTrayFrom`)을 `CollectAllTraysToStack()`보다 **먼저** 실행. 순서 제약을 주석으로 명문화. 조리 대기 중 태그 소멸 즉시 감지는 하네스 안전망으로 존치)
  - [TrayOrderTag.cs](file:///C:/mainproject/Assets/Scripts/TrayOrderTag.cs) (수정 — 임시 계측(리셋 호출 스택 로그) 제거, 원상 복구)
- **세부 변경점 (검증 스모크, 시드 900000~900009, 수정 후)**:
  - **"스택 12"(중복 등록) 0회 / 태그 소멸 0회 / `setup_failed` 0회** — 10/10 완주
  - 트리거 조건(트레이 든 채 종료)이 롤아웃 3·6·7·10 등에서 반복 발생했는데도 재발 없음
  - 건강 신호: 매 롤아웃 경계 리셋에 **No.01이 항상 포함** — 타깃 번호가 에피소드 끝까지 생존 (수정 전에는 덮어써져 경계 리셋 목록에서 사라졌음)
- **주의(다음 n=100 해석)**: 이 버그는 `setup_failed` 손실 외에 **에피소드 중 타깃 강탈**(timeout/wrong_serve로 오집계)도 일으켰으므로, 07-30 n=100 기준선(서빙 4.0%·도달 24.0%)은 하네스 결함 오염분을 포함한다. 2차 트랜치 비교 시 **수정된 하네스로 기준선 재측정** 권고

## 📌 43단계: 2차 트랜치 재변환(459편)과 데이터셋 배포 채널 HuggingFace Hub 전환

**사용자 지시 프롬프트 (요지)**
- "지금 에피소드를 더 늘렸으니까 이제 이거 돌려보고 싶어 … 내가 modal 사이트에서 직접 돌려 보고 싶으니까 학습 스크립트 셀 별로 나눠서 줘봐"
- "우리가 만든 학습 데이터셋들을 어디에 올려서 받아오는식으로는 못해? 우리가 지금 구글드라이브에 올려놨는데"
- "그럼 허깅페이스로 갈래 업로드부터 셀까지 다시 정리해줘" → "그럼 재변환부터 돌려줘"

**기술적 해결책 및 ADR 요약**
- **Modal 노트북 셀 구성 확정**: 기존 `modal_train.py`(@app.function 기반)는 노트북에서 못 쓰므로, 동일 로직을 셀 6개(의존성 설치 → 환경/데이터 준비 → 계약 검증 → 100 step 프로브 → 본 학습 → 결과 확인)로 재구성. §7.4 재개 불가 특성상 "프로브로 소요 확정 후 본 학습" 순서를 규약화
- **배포 채널 ADR**: 구글드라이브(zip+gdown) 대비 HuggingFace Hub 채택 — ① LeRobotDataset의 네이티브 저장소라 어댑터 코드 소멸 ② git 기반 커밋 히스토리로 트랜치 버전 관리(§7.4 재학습 규약과 정합) ③ 체크포인트 업로드용 HF 토큰 흐름이 이미 존재. 소스 3개(`train_xvla`·`unity_action_space`·`convert_to_lerobot`)도 같은 repo `src/`에 동봉해 데이터-코드 버전을 한 커밋에 결속
- **팀 공유 ADR**: 개인 계정 private repo는 팀원별 권한 관리 불가 → **HF Organization `TeamMechu`(Classroom)** 생성, 멤버 초대 후 org 소유 private repo로 운영
- **2차 재변환**: `tranche1_lerobot`(07-28, 239편)이 07-30 신규 세션을 미포함한 사실을 수정 시각 대조로 발견 → `tranche2_lerobot`으로 전체 재변환. 선별: 채택 459편(serve 429 / collect_and_return_tray 30) / 제외 126편(전량 `not_valid_for_bc` = 레코더가 녹화 시점에 BC 부적합 표시한 테이크). 산출: 프레임 50,679개 / 2.5GB / pos_weight 51.5. 로컬에서 §7.3 계약 검증 통과 확인 후 업로드 진행

### 🕒 [2026-07-31 11:55] - 2차 트랜치 재변환 실행과 HF 업로드 준비

- **변경 목적**: 에피소드 증량분(07-30 세션)을 포함한 2차 학습 데이터셋을 만들고, 팀이 공유 가능한 배포 채널(HF Hub)로 전환한다
- **수정/추가된 파일**:
  - [tranche2_lerobot](file:///C:/mainproject/TeleopData/tranche2_lerobot) (신규 — 459편/50,679프레임/2.5GB, `--repo-id unity/serve_teleop_t2`로 변환)
  - [hf_upload/src](file:///C:/mainproject/TeleopData/hf_upload/src) (신규 — 웹 업로드용 소스 3개 스테이징 사본)
- **세부 변경점**:
  - 재변환 전 dry-run으로 선별 결과 확정(채택 459/제외 126, 누락 프레임 0) 후 본 변환 실행
  - LeRobot v3.0은 프레임 이미지를 parquet 인라인 저장 — `images/` 디렉토리가 비는 것은 정상(tranche1도 동일 구조)임을 확인
  - 변환 산출물 로컬 계약 검증(§7.3) 통과: 청크 30, pos_weight 51.5 (1차 46.0 → 재계산 반영)
  - HF org `TeamMechu` 생성·데이터셋 repo(private) 생성 안내, repo 루트에 `meta/`·`data/`·`src/` 배치 규약 확정 (사용자가 웹 UI로 업로드 수행)
  - 태스크 불균형 기록: serve 429 vs collect 30 — collect 성능 미달 시 최우선 의심 지점

## 📌 44단계: SmolVLA(0.45B) 대조 학습기 구현 — 모델 크기 비교 실험 착수

**사용자 지시 프롬프트 (요지)**
- "팀원이 x-vla 0.9b으로 학습 시켜본다해서 나는 다른 모델을 학습 시켜 볼까 하는데 뭐가 좋을까" → "그럼 smolvla로 갈게 학습 스크립트 만들어줘" / "참고로 학습은 modal 사이트에서 내가 직접 돌릴거야"

**기술적 해결책 및 ADR 요약**
- **모델 선정 ADR**: SmolVLA 0.45B 채택 — ① 같은 언어 조건 VLA라 X-VLA 0.9B와 비교가 성립 ② lerobot 0.4.4 네이티브라 파이프라인 재사용률 최대 ③ L40S 여유·비용 절반. 2B급은 lerobot 생태계에 부재(0.45B→0.9B→π₀ 3.3B로 건너뜀), π₀는 A100-80GB 필요로 이번 범위에서 제외
- **§2.1 손실 번안 ADR**: SmolVLA는 flow matching(속도장 회귀)이라 로짓 BCE 불가 → interact 채널의 원소별 MSE에 pos_weight 가중(타깃 1인 프레임 ×51.5)으로 번안. 손실은 실행 5채널만 집계(패딩 27채널 혼입 시 interact 신호 1/32 희석)
- **§1.2.1 번안**: ACTION 정규화를 기본 MEAN_STD에서 IDENTITY로 강제 — a4의 0/1이 유지돼야 추론 시 0.5 임계값이 성립. STATE는 MEAN_STD 동일
- **upstream 버그 우회**: 스톡 forward가 패딩 마스크를 존재하지 않는 `actions_id_pad` 키로 찾아 마스크가 무시됨 → 서브클래스 forward에서 실제 키 `action_is_pad` 사용
- **구조 결정**: `UnitySmolVLAPolicy(SmolVLAPolicy)` 서브클래스로 집계만 교체(파라미터 무추가 → 베이스 가중치 strict 로드 유지). 공통 로직(힌트 합성·계약 검증·저장)은 train_xvla에서 import(DRY). CLI·metrics.csv 스키마를 train_xvla와 동일하게 유지해 두 실험 곡선을 그대로 겹쳐 볼 수 있게 함. chunk_size 50(베이스 고정값)·train_expert_only(베이스 권장 레시피)는 유지

### 🕒 [2026-07-31 12:10] - train_smolvla.py 구현 및 로컬 2-step 스모크 검증 통과

- **변경 목적**: 팀원의 X-VLA 0.9B 학습과 병행할 SmolVLA 0.45B 대조 실험용 학습기를 만든다 (본 학습은 사용자가 Modal 노트북에서 직접 실행)
- **수정/추가된 파일**:
  - [train_smolvla.py](file:///C:/mainproject/vla_server/train_smolvla.py) (신규 — SmolVLA 파인튜닝 학습기, §7.4 가드·§7.5 동반 저장 포함)
  - [hf_upload/src](file:///C:/mainproject/TeleopData/hf_upload/src) (수정 — train_smolvla.py 스테이징 추가, HF repo `src/` 업로드 대상)
- **세부 변경점**:
  - 스모크 검증(RTX 5060, 배치 2, 2 step): 계약 검증 → 가중치 로드 → 학습 스텝 → 손실 분리 로깅(cont 0.67/inter 2.37) → 체크포인트+전후처리기 저장까지 전 구간 통과
  - 스모크 중 발견·수정 2건: ① SmolVLM 프로세서의 `num2words` 의존성 누락(로컬 설치, 노트북 셀 1에도 추가 필요) ② SmolVLA 옵티마이저 프리셋이 파라미터 리스트를 요구(X-VLA와 달리 named dict 불가) → `policy.get_optim_params()`로 교체
  - 추론 연결 시 주의 기록: 체크포인트의 interact 출력은 sigmoid가 아닌 연속 회귀값 — 서빙에서 0.5 임계값 이진화 필요, SmolVLA용 로더 별도 작성 필요

### 🕒 [2026-07-31 13:05] - SmolVLA Modal 실행 정의 추가 + 2-GPU 프로브 실측 (L40S 확정)

- **변경 목적**: 사용자가 Modal에서 직접 돌릴 SmolVLA 본 학습의 GPU를 실측으로 확정한다
- **수정/추가된 파일**:
  - [modal_train_smolvla.py](file:///C:/mainproject/vla_server/modal_train_smolvla.py) (신규 — HF Hub→볼륨 `fetch_dataset` + SmolVLA `train`, `huggingface` 시크릿은 fetch에만 부착)
- **세부 변경점**:
  - `fetch_dataset`으로 `TeamMechu/serve-teleop-dataset`(459편/50,679프레임) → 볼륨 `/data/tranche2` 캐시 완료 (시크릿 토큰의 org 접근 권한 정상)
  - 100 step 프로브 실측: **L40S 2.82 it/s vs RTX PRO 6000 2.66 it/s** — 0.45B는 큰 GPU를 못 채워 성능 역전 없음. 30k 환산 L40S 약 3.0시간·$11대 vs RTX 약 3.1시간·$15대 → **본 학습 L40S 확정**
  - 두 GPU의 100 step 손실 곡선 일치(cont 0.317 / inter 1.38~1.42) — 구현 재현성 방증. interact 손실 2.37(스모크 초기)→1.4로 감소 추세 확인

### 🕒 [2026-07-31 13:50] - t1 기준선 재측정 n=100 완료 (수정된 하네스) — 새 비교 기준선 확정

- **변경 목적**: 이중 반납 수정 후, 2차 트랜치 비교의 앞 점(t1 기준선)을 오염 없는 하네스로 다시 측정한다
- **수정/추가된 파일**:
  - [vla_spec.md](file:///C:/mainproject/vla_spec.md) (수정 — §5.4.5에 재측정 결과표·판정선 유지 결론 기록)
  - 리포트: `teleop_eval_100회_20260731_110833.json` (persistentDataPath, 152.5분)
- **세부 변경점 (시드 900000~900099, t1/step_030000)**:
  - 게이트: 도달 **21.0%** CI[14.2,30.0] / 서빙 **5.0%** CI[2.2,11.2] / 오배달 **10.0%**
  - **`setup_failed` 0/100** (07-30은 18/100) — 이중 반납 수정이 n=100 규모에서도 유효함을 확정
  - 깔때기(유효 100): 아이템 63% → 타깃 트레이 61% → 보유 발화 61% → **발화 ≤2.5m 10%** → 성공 5%
  - 해석: 오염(타깃 강탈)은 서빙률을 크게 누르고 있지 않았다(4.0→5.0%, CI 중첩). **§7.2 판정선 유지.** 실질 이득은 유효 표본 82→100(측정 손실 0)과 오배달 정화(15→10%)
  - 정답 선택률 5/15=33%(무작위 20%) — 타깃 식별 인지 결핍 진단 유지

### 🕒 [2026-07-31 14:30] - 배식 디스패처 "번호 건너뛰기" 결함 수정·검증 (트레이 스택 고갈 시 주문 영구 스킵)

- **변경 목적**: 팀원 관측(수거 없이 스택 고갈 → 회수 후 반납하면 원래 번호를 건너뛰고 다음 번호 배식) 재현 원인 수정
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정 — 디스패처 대기 조건 대칭화)
- **세부 변경점**:
  - 원인: 디스패처의 비대칭 가드 — 배치 자리 부족은 `while` 대기하지만 스택 고갈은 대기 없이 진행, `SpawnCompletedTray`가 경고 후 조기 반환해도 `Dequeue`가 주문을 소비 → 그 주문 영구 스킵(손님은 인내심 소진 퇴장)
  - 수정: 대기 조건을 "자리 있음 **그리고** 스택 비어 있지 않음"으로 대칭화 + 스택 고갈 시 "배식 보류 — 빈 트레이를 회수해 주세요" 안내 로그 + 대기 중 손님 이탈 시 대기 해제(빈 스택 하나가 뒤 주문을 볼모로 잡지 않게, 기존 최종 확인이 건너뜀 처리)
  - 검증(플레이 모드 재현): 스택 11개 전량 제거 → 손님 소환 → 주문 #1 **보류 로그 확인**(소비 안 됨) → 트레이 1개 반납 → **"배식 완료: 주문 #1, 표시 번호 1"** — 번호 건너뜀 없음
  - 영향 범위: 녹화·수동 플레이 세션(수거 없이 스택이 마르는 경우). 평가 구성(트레이 11/주문 5)은 원래 미발생
- **운영 교훈(재확인)**: 스크립트 컴파일 요청 직후 플레이 진입 금지 — 컴파일이 플레이 중에 끝나면 도메인 리로드로 static 싱글턴(`OrderManager.Instance` 등)이 소실된다. 에디터 idle 확인 후 진입할 것

### 🕒 [2026-07-31 16:45] - SmolVLA t2 본 학습 완주 (30k step, L40S, 3시간 15분)

- **변경 목적**: 44단계 대조 실험의 SmolVLA 본 학습 실행 결과 기록 (실행은 사용자가 cmd에서 `modal run --detach`로 직접 수행)
- **수정/추가된 파일**: 없음 (산출물은 Modal 볼륨 `vla-serve-checkpoints/smolvla_t2/` — step_005000~030000 6개 + metrics.csv)
- **세부 변경점**:
  - 완주 실측: 30,000 step / 11,677초(3시간 15분) / 평균 2.57 it/s / 비용 약 $12.5
  - 손실 궤적(구간 평균): loss 0.77(5k)→0.50(30k), cont 0.193→0.161, inter(가중) 0.578→0.338 — 전 구간 안정 하강, 발산·요동 없음
  - **30k 예산 충분성 판단**: 마지막 5k 구간 개선이 loss 0.507→0.499(1.6%), inter 0.346→0.338(2.3%)로 사실상 평탄 — 예산 증액 불요, 다음 트랜치도 30k 유지 타당
  - 다음 작업: SmolVLA용 서빙 로더(interact 0.5 임계값 이진화 포함) 작성 후 Unity 평가 러너로 X-VLA t2와 도달률 비교

### 🕒 [2026-07-31 17:20] - SmolVLA t2 체크포인트 HF 업로드 (TeamMechu org)

- **변경 목적**: 학습 완료된 SmolVLA step_030000을 팀 공유 저장소로 배포한다 (§7.5)
- **수정/추가된 파일**: 없음 (기존 `modal_push.py`를 `--run-name smolvla_t2`로 재사용 — 범용 설계 덕에 무수정)
- **세부 변경점**:
  - `TeamMechu/smolvla-unity-serve-t2` (private) 생성·업로드 완료 — 0.91GB, 파일 8개
  - `repo_files` 검증: 로드 필수 파일(config·가중치·전처리기 정의·정규화 통계) 전부 존재 확인
  - 시크릿 진단(`whoami`)으로 Modal `huggingface` 시크릿의 토큰 계정이 E70(write)임을 확인 — org 쓰기 권한 정상

### 🕒 [2026-07-31 17:50] - SmolVLA 서빙 로더(serve_smolvla.py) 구현 및 추론 경로 스모크 통과

- **변경 목적**: 학습 완료된 SmolVLA 체크포인트를 Unity 평가 러너에 연결할 추론 서버를 만든다 (serve_xvla와 동일 프로토콜 → 클라이언트 무수정)
- **수정/추가된 파일**:
  - [serve_smolvla.py](file:///C:/mainproject/vla_server/serve_smolvla.py) (신규 — WebSocket 추론 서버, 기본 포트 8766으로 X-VLA(8765)와 병행 A/B 가능)
- **세부 변경점**:
  - X-VLA 서버와의 필연적 차이 4건 구현: ① 액션 스페이스 등록 불필요(스톡 SmolVLAPolicy 로드) ② 이미지 float32 [0,1] 공급(SmolVLA 파이프라인에 ImageToFloat 부재 — 학습 눈금 일치) ③ interact는 회귀 출력이라 [0,1] 클램프만, 이진화는 Unity 에지 판정 계약 유지 ④ 청크 50
  - WebSocket 서버부는 serve_xvla와 의도적 중복 — 팀원 운용 중인 X-VLA 서버 리팩터링 회피, 프로토콜 변경 시 양쪽 동시 수정 필요를 docstring에 명기
  - 스모크(로컬 RTX 5060, 2-step 체크포인트): 로드→관측 계약(256² float [0,1]·상태 5D)→청크 (50,5)→interact 클램프 검증 통과, 추론 333ms/청크
  - 다음 작업: `--checkpoint TeamMechu/smolvla-unity-serve-t2`로 기동해 Unity 평가 러너 연결, X-VLA t2와 도달률 비교

### 🕒 [2026-07-31 18:10] - serve_smolvla 실서버 검증 통과 (학습 완료 체크포인트, E2E 왕복)

- **변경 목적**: 학습 완료된 step_030000으로 추론 서버를 실제 기동해 Unity 접속 전 E2E 배관을 검증한다
- **수정/추가된 파일**:
  - [runs/smolvla_t2/step_030000](file:///C:/mainproject/runs/smolvla_t2/step_030000) (신규 — Modal 볼륨에서 내려받은 로컬 사본 865MB. `modal volume get`은 대상 폴더가 미리 존재해야 디렉터리로 받힘 — 없으면 단일 파일로 병합되는 함정 2회 실측)
- **세부 변경점**:
  - 기동: 로드 → 입력 피처 선언(이미지 256²·상태 5D) 확인 → ws://127.0.0.1:8766/infer 대기
  - 왕복 테스트(Unity 동일 형식: 512x288 JPEG b64 + 원시 상태 5D + 지시문): /health OK → chunk_len 50 / action_dim 5 / 왕복 361ms / interact [0,1] / obs_id·capture_time 반사 확인 — TeleopActionChunk.TryValidate 통과 조건 전부 충족
  - 무작위 노이즈 이미지 입력에 대해 첫 스텝 행동이 근-정지([-0.04, -0.02, 0.02, 0.04, 0.0])로 나옴 — 무의미 관측에 과격한 행동을 내지 않는 건강한 신호
  - 검증 후 서버 종료. Unity 평가 러너 연결 준비 완료 (X-VLA 8765와 병행 A/B 가능)

### 🕒 [2026-07-31 19:15] - SmolVLA t2 n=10 스모크 평가 완주 — 도달 10% / 서빙 0% / 오배달 30%

- **변경 목적**: SmolVLA 체크포인트를 Unity 평가 러너에 연결해 배관 검증 겸 1차 성적을 잰다 (수정된 하네스 기준)
- **수정/추가된 파일**: 없음 (산출물: `%USERPROFILE%/AppData/LocalLow/DefaultCompany/mainproject/teleop_eval_10회_20260731_170333.json`)
- **세부 변경점**:
  - 실행 절차: serve_smolvla를 **8765 포트**로 기동(런처가 X-VLA 기본 주소를 하드코딩 — Unity 무수정 원칙 우선) → `Tools/VLA 평가/스모크 10회 시작` → 13.7분 완주, watchdog·setup_failed 0건
  - 게이트: 도달 1/10 (CI [1.8%, 40.4%]) / 서빙 0/10 / 오배달 3/10 / 종료 사유 timeout 7·wrong_serve 3
  - **실패 모드 이분화**: ① 타깃 트레이 신속 획득(5/10회, 그중 4회 1.0~2.2초) 후 엉뚱한 손님에게 배달(오배달 3건) — 배선대·트레이 인지는 학습됨, **손님 배지 식별이 병목** ② 트레이 미획득 배회(4/10) — 타깃 1.6~3.5m 접근 사례도 있으나 획득 단계 실패. 10번 시드는 걸레(Mop)를 집는 오획득
  - **interact 과발화**: 롤아웃당 10~41회(전 회 발화) — pos_weight 51.5의 가중 MSE 번안이 BCE 대비 발화 임계를 과도하게 낮췄을 가능성. 다음 트랜치 학습 시 pos_weight 하향 또는 발화 빈도 정칙화 검토 항목으로 등록
  - 사용자 제기 "빨간 벽=배선대 오인" 가설: 배선대최근접 전 회 1.1~1.6m + 트레이 신속 획득으로 **매트 인지 자체는 정상** — 기각 쪽 우세. 배회 4건의 유인 대상은 fireLog(거리만 기록)로 특정 불가, oracle 힌트 스모크로 인지/제어 격리 가능
  - 관측 부작용 확인: 평가 중 배지 깜빡임은 관측 전용 배지 확대(§1.1.4)가 10Hz 수동 렌더와 에디터 화면 갱신에 겹쳐 보이는 것 — 판정·모델 입력 무영향
  - X-VLA 구기준선(도달 24%, 07-30)과의 직접 비교는 불가 — 하네스 수정 전 수치 + n=10 표본. 결론은 **X-VLA도 수정 하네스로 n=100 재측정 후** 판단

### 🕒 [2026-07-31 21:40] - ADR: NavMesh 병용안 검토 후 기각 — 순수 VLM+VLA 유지

- **변경 목적**: 항법 약점 대응으로 제기된 NavMesh 병용안 3종을 검토하고 아키텍처를 확정한다
- **수정/추가된 파일**: 없음 (결정 기록)
- **세부 변경점 (검토 경과)**:
  - 검토안: ① NavMesh 교사 증류(데이터 생성 전용) ② 계층 분담(원거리 NavMesh + 근접 VLA) ③ VLA가 배지 좌표를 찍고 NavMesh 경로를 VLA가 추종
  - ③은 구조적 결함으로 즉시 기각 — VLA는 좌표 출력이 불가(행동 5채널 전용)하고, 경로 입력은 §4.5 금지이자 재학습 필요이며, 경로를 아는 순간 스크립트 팔로워가 항상 우월
  - 최종 결정: **NavMesh 전면 배제, 스펙 원안(순수 VLM+VLA, §4.5 관측 순수성) 유지** — 코드 영향 0 (NavMesh는 미연동 상태였음)
  - 항법 약점의 정공법 로드맵: pos_weight 수정(pw25) → Qwen 힌트 연동(oracle 실측: 길잃음 3→1회 근거) → 3차 트랜치 증량
  - 원칙 기록: "좌표·경로의 세계와 픽셀·행동의 세계는 데이터 교환이 아니라 구간으로 나눈다" — 향후 하이브리드 재論 시 참조

### 🕒 [2026-08-03 15:20] - n=100 무동작 사고 근본 원인 = Windows TDR(GPU 드라이버 리셋) — 3중 대책 후 재시작

- **변경 목적**: n=100 1·2차 시도의 "롤아웃 중반부터 리그 무동작" 사고를 진단·복구한다
- **수정/추가된 파일**:
  - [serve_smolvla.py](file:///C:/mainproject/vla_server/serve_smolvla.py) (수정 — 추론 직렬화 락, 요청별 지연 로그, bf16 autocast, 2연속 타임아웃 시 자기 종료)
- **세부 변경점 (진단 체인)**:
  - 증상: 1차 시도 롤아웃 9부터 42회, 2차 시도 롤아웃 6부터 무동작 (발화 0회·최소거리가 좌석별 상수 = 리그 정지 시그니처)
  - 1차 가설(겹침 추론에 의한 정책 상태 오염) → 직렬화 락 투입 후에도 재발해 기각
  - 요청별 로그 궤적: obs 260까지 500~700ms 안정 → obs 261에서 돌연 30초+ 영구화 (점진 고갈 아님)
  - VRAM 여유(2.2/8GB)·좀비 프로세스 없음 확인 → **Windows 이벤트 로그에서 nvlddmkm 153 (GPU 드라이버 리셋) 발견, 시점 일치로 확정**: Unity 렌더와 추론이 RTX 5060을 공유하다 긴 커널이 TDR 워치독(2초)에 걸림 → 파이썬 CUDA 컨텍스트 영구 사망
  - **대책 3중**: ① 추론 bf16 autocast (커널 시간 절반, 학습 amp와 정합) ② 2연속 타임아웃 → `os._exit(3)` + 셸 감시 루프 재기동 (재발 시 피해를 롤아웃 1~2개로 국한) ③ Unity `targetFrameRate=30` (경합 완화, 관측은 10Hz 수동 렌더라 무영향)
  - 미적용 옵션 기록: 레지스트리 TdrDelay 연장(시스템 설정 변경+재부팅 필요 — 사용자 판단 사안), Modal 원격 서빙(경합 원천 제거, 데모 때 검토 가치)
  - n=100 3차 재시작 (시드 900000~900099, bf16 서빙 — 이전 시도와 정밀도 조건이 달라졌음을 비교 시 명시할 것)

### 🕒 [2026-08-03 15:55] - 추론 서버 Modal 원격 이전 — TDR 원천 차단, n=100 4차 개시

- **변경 목적**: 자동 복구 체제로도 TDR 오염이 기준(15%)을 초과(22롤아웃에 재기동 4회)해, 사전 합의대로 추론을 클라우드로 이전한다
- **수정/추가된 파일**:
  - [modal_serve_smolvla.py](file:///C:/mainproject/vla_server/modal_serve_smolvla.py) (신규 — `serve_smolvla.create_app`을 Modal ASGI로 배포. L40S, max_containers=1(정책 비스레드안전), scaledown 10분, 체크포인트는 볼륨 직독)
- **세부 변경점**:
  - 배포 URL: `https://seyeon3331--vla-smolvla-serve-serve.modal.run` (WS: `wss://…/infer`) — FastAPI 앱 재사용이라 프로토콜·관측 변환 로컬과 동일
  - 배포 함정 재확인: 형제 모듈(`modal_train_smolvla`)을 `add_local_python_source`에 명시해야 함 (modal_push 교훈 재발)
  - 원격 왕복 실측 503ms — 로컬(fp32) 대비 동급 (L40S 추론 단축이 네트워크 지연 상쇄)
  - Unity 연결: 런처 "배관만 조립" 후 `_serverUrl` 리플렉션 교체 + `batch.Configure(100)` 수동 시작 (런처 코드 무수정)
  - n=100 4차 개시 (시드 900000~900099, bf16·원격). 1롤아웃 정상 완주 확인. 8/21 데모에도 동일 방식 재사용 가치 — 트랙 1에 전파 예정

### 🕒 [2026-08-03 18:10] - SmolVLA t2 n=100 기준선 확정 — 도달 12% / 서빙 8% / 오배달 42% (오염 0)

- **변경 목적**: 수정 하네스 + Modal 원격 서빙으로 SmolVLA t2(pos_weight 51.5)의 공식 게이트 기준선을 확보한다 (pw25 before/after의 before)
- **수정/추가된 파일**: 없음 (산출물: `teleop_eval_100회_modal_20260803_155245.json`, 129분 완주)
- **세부 변경점 (게이트·분해)**:
  - 게이트: **도달 12% CI[7.0, 19.8] / 서빙 8% CI[4.1, 15.0] / 오배달 42%** · 종료 사유 timeout 50 / wrong_serve 42 / success 8 · 오염(무동작·재기동) **0건** — Modal 이전으로 측정 신뢰성 확보
  - 파이프라인 분해: 트레이 획득 64%(평균 10.0초) → 그중 서빙 완주 8건 — **오배달 42건 전원이 트레이 보유 상태** = 병목이 "타깃 손님 식별·도달 전 과발화"에 집중됨을 대표본으로 확정
  - 발화 평균 21회/롤아웃 (0회 없음) — a4 과발화 진단(10배 과잉)과 정합. 문턱 사례 다수(1.2~1.3m 근접 후 오배달·타임아웃) → pw25의 회수 여지
  - 비교 주의 기록: 서빙 정밀도 bf16·원격(503ms), 스모크(fp32·로컬)와 조건 상이. X-VLA 구기준선(도달 24%/서빙 4%)은 오염 하네스라 직접 비교 불가 — X-VLA 재측정 필요
  - 다음: pw25 체크포인트 완성 시 동일 조건(Modal·같은 시드) n=100 → before/after

### 🕒 [2026-08-04 12:55] - pw25 재학습 완주(본인 Modal 계정) + HF 자동 업로드 성공

- **변경 목적**: 노트북 볼륨 미부착 사고(체크포인트 유실, 3시간·$12 손실)를 CLI 경로 재학습으로 복구하고, 완주 즉시 자동 업로드로 유실 재발을 차단한다
- **수정/추가된 파일**: 없음 (산출물: 볼륨 `smolvla-t2-pw25/` + HF `TeamMechu/smolvla-unity-serve-t2-pw25`)
- **세부 변경점**:
  - **사고 기록**: 노트북 실행은 볼륨 3개가 attach되지 않아 `/mnt/...`가 컨테이너 로컬 폴더였음 — 유휴 종료와 함께 30k 완주분 유실. 징후(모델 재다운로드 진행바)를 놓친 확인 실패. **운영 원칙 확정: 장시간·유료 작업은 볼륨 마운트가 코드에 박힌 CLI 앱으로**
  - Modal 계정 전환: seyeon3331 → **ebtvvnn(본인)** — 시크릿 재생성·데이터셋 re-fetch 후 CLI로 재학습 (과금 주체 본인 크레딧)
  - 완주: 30,000 step / 2시간 57분 / 평균 2.83 it/s / pos_weight **25.0** 적용 확인 / 5k마다 볼륨 커밋 확인
  - 완주 감시(5분 폴링) → step_030000 감지 즉시 `modal_push`로 자동 업로드: **0.91GB·파일 8개·로드 필수 파일 전부 존재** 검증 통과
  - 다음: a4 분포 재실측(발화율 2~5%대 확인) → 스모크 10회 → 같은 시드 n=100 before/after

### 🕒 [2026-08-04 15:10] - pw25 검증: 가설 기각(과발화 미해결) + 진짜 기전 규명(예측 지평별 정밀도 붕괴)

- **변경 목적**: pos_weight 25 재학습이 interact 과발화를 잡았는지 검증하고, 아니라면 기전을 다시 좁힌다
- **수정/추가된 파일**: 없음 (스크래치 프로브 3종으로 실측)
- **세부 변경점**:
  - **진단 방법 정정**: 07-31 실측은 에피소드 끝 **패딩 구간**(마지막 행동 반복, 청크의 21%)을 포함해 정답 눈금이 왜곡돼 있었다. `action_is_pad` 마스킹을 적용해 재측정 — 학습 손실과 동일 조건
  - **가설 기각**: 패딩 제외 기준 과잉배율 t2 **8.4x** → pw25 **7.5x** (정밀도 5.8%→7.7%, 재현율 48.5%→57.6%). 방향은 맞지만 폭이 미미 — 목표(2.1%)까지 갈 길이 멀고, 51.5→25의 절반 인하로 이 정도면 추가 인하의 기대 이득도 낮다. **$12·3시간의 비용 대비 소득 = 진단 정보**
  - **진짜 기전 규명 — 예측 지평별 정밀도 붕괴** (pw25, 120프레임):
    | 청크 위치 | 예측 발화율 | 정밀도 |
    |---|---|---|
    | 0~4스텝(0.5초) | 6.2% | **24.3%** |
    | 5~9 | 8.9% | 10.0% |
    | 10~19 | 11.8% | 9.6% |
    | 20~34 | 13.7% | 6.8% |
    | 35~49(3.5~5초) | 19.5% | **6.2%** |
    → 모델은 **"누를지"가 아니라 "언제 누를지"를 못 맞춘다.** 먼 미래일수록 발화를 남발하며 정밀도가 1/4로 붕괴. 정답 발화율은 전 구간 2.1~2.5%로 일정하므로 데이터 편향이 아니라 모델의 시간 국소화 실패
  - **무료 처방 발견**: [VlaInferenceClient.cs:70](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) `_refillThreshold=16`(청크 50 기준) → Unity가 **0~38스텝**을 소비 = 정밀도 6~7%의 노이즈 구간을 그대로 실행 중. 40으로 올리면 소비 구간이 0~14로 좁아져 발화율 약 12.2%→9.0%, 정밀도 약 2배. **재학습·코드 수정 없이 인스펙터 값 하나** (평가 하네스는 리플렉션으로 주입 가능)
  - 다음 검증안: pw25 + `_refillThreshold=40` 스모크 10회 → 효과 확인 시 n=100. pos_weight 추가 인하(5 등)는 기대 이득 낮아 **보류 권고**

### 🕒 [2026-08-04 15:20] - pw25 + 청크 소비 축소 스모크 — 게이트 개선 없음, 병목이 배지 식별로 이동 확인

- **변경 목적**: pw25 모델과 `_refillThreshold` 16→40(청크 앞 구간만 소비)의 조합 효과를 스모크로 검증한다
- **수정/추가된 파일**:
  - [modal_serve_smolvla.py](file:///C:/mainproject/vla_server/modal_serve_smolvla.py) (수정 — CHECKPOINT_PATH를 smolvla-t2-pw25로, 라운드별 교체 주석 추가). 서빙은 새 워크스페이스 `ebtvvnn`에 배포, 왕복 518ms
- **세부 변경점 (같은 시드 900000~900009 비교)**:
  | 지표 | 기준선(pw51.5+refill16) | pw25+refill40 |
  |---|---|---|
  | 도달 / 서빙 | 10% / 0% | **10% / 0%** (변화 없음) |
  | 오배달 | 30% | **60%** |
  | 타깃 트레이 획득 | 5/10 | **9/10** |
  | 발화 밀도 | 0.48회/초 | 0.44회/초 (−8%) |
  | 최소거리 평균 | 5.76m | **3.48m** |
  - **판정: 게이트 개선 실패.** 트레이 획득(5→9)과 접근(5.76→3.48m)은 뚜렷이 개선됐으나 도달·서빙은 그대로고 오배달만 2배. 파이프라인 앞단이 좋아지면서 **뒷단 병목(타깃 손님 식별)이 더 드러난 형태**
  - 발화 억제 효과가 예측(−40%)보다 훨씬 작음(−8%) — 예측이 평균 2.1스텝짜리로 파편화돼 있어 상승 에지 판정이 자주 걸리는 탓으로 추정. 소비 구간 축소만으로는 에지 수가 잘 안 줄어든다
  - **한계 명시**: n=10 표본(오배달 30↔60%는 CI 중첩), 변인 2개 동시 변경(pos_weight·refill), 서빙 조건 상이(로컬 fp32 ↔ 원격 bf16) — 인과 분리 불가. 이 결과는 방향 판단용이지 게이트 수치가 아님
  - **다음 판단**: n=100(2시간) 투입 근거가 약하다. 남은 레버는 배지 식별 직접 공략 — ① Qwen 힌트 연동(oracle 실측: 길잃음 3→1회) ② 3차 트랜치(배지 식별 상황·복구 시연 집중)

## 📌 45단계: X-VLA-FSM 평가 배관 구축과 실패 기전 규명 (pitch·interact 두 채널)

**사용자 지시 프롬프트 (요지)**
- "우리 팀메추 허깅페이스에 올라와 있는 TeamMechu/xvla-FSM-serve-tray 이 모델을 사용해서 지금 서브모드에서 평가러너 돌려보고 싶어"
- "트레이 든 다음에 왜 배회하는지 좀 봐줘" → "클램프 실험 해줘"

**기술적 해결책 및 ADR 요약**
- **ADR-1 (지시문 규약 분기)**: 기존 러너는 V2 규약 `serve customer N VISUAL_HINT=x`를 보내는데 `serve_xvla_FSM.py`는 `TASK_STAGE=`/`VLM_RESULT=` 없는 관측을 **전부 반려**한다(체크포인트 `train_meta.json`의 `visual_hint_token_omitted=true` — 모델은 VISUAL_HINT 토큰을 본 적조차 없다). 러너를 갈아엎지 않고 `_fsmDriver` 유무로 분기시켜 V2 경로를 무손상 보존
- **ADR-2 (방출 단계 3종 제한)**: 로컬 녹화 코퍼스(서빙 437편·49,626스텝)에 `relabel_fsm_steps`를 적용해 실측한 결과, 서빙 라벨은 `APPROACH_CUSTOMER/CONFIRMED` 60.9% · `ACQUIRE_SERVING_TRAY/UNCLEAR` 37.4% · `DONE` 0.9% · `SERVE` 0.9%의 **4종이 전부**였다(레거시 라벨이 `legacy_stage_map`으로 접힘). `SEARCH_CUSTOMER`·`CHECK_NUMBER`·`RECHECK_TARGET`은 0개이므로 드라이버는 **ACQUIRE→APPROACH→SERVE 3종만** 방출한다. `DONE`은 러너가 `OrderState.Completed`에서 즉시 루프를 깨 서버에 도달할 수 없어 미구현
- **ADR-3 (한 프레임 연쇄 전이)**: `FirstPersonFSMTaskStateMachine`은 ACQUIRE에서 APPROACH로 직행할 수 없다(SEARCH_CUSTOMER→CHECK_NUMBER→TARGET_CONFIRMED 경유 강제). `TrySetInstruction`이 필드만 갱신하고 관측은 다음 캡처에 실리는 성질을 이용해 **네 전이를 같은 프레임에 연쇄 호출** — FSM 불변식(`RequireConfirmed`)은 지키면서 중간 단계 문자열은 서버로 나가지 않는다
- **ADR-4 (모드별 명시 설정)**: 하네스가 플레이 세션 내내 살아남으므로 `_serverUrl`(FSM 8766 / V2 8765)과 `_fsmDriver`를 **매번 명시 설정**한다. 기존 `_oracleHintEnabled` 주석이 지적한 상태 전이 오염과 동일 함정. 두 규약 동시 사용은 `TryValidateSetup`에서 차단
- **실패 기전 규명 ADR**: 배회의 원인은 FSM 토큰도, 자기 몸 마스크도 아니고 **pitch 채널 미학습**이다. 시선이 학습 대역을 이탈하면 화면이 분포 밖이 되고 이동 명령이 붕괴하는데 **복귀 항이 없어** 회복하지 못한다. `interact`는 이와 독립된 별개 결함으로 서빙 0%의 직접 원인

### 🕒 [2026-08-05 15:30] - X-VLA-FSM 평가 배관 구현 (오라클 FSM 드라이버 신설)

- **변경 목적**: HF의 `TeamMechu/xvla-FSM-serve-tray` 체크포인트로 ServeMode 평가 러너를 돌린다
- **수정/추가된 파일**:
  - [TeleopEvalFsmOracleDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalFsmOracleDriver.cs) (신규 — 게임 상태를 정답으로 읽어 FSM 단계를 전이시키는 지시문 공급기)
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (수정 — `_fsmDriver` 분기, 매 프레임 Tick, 규약 충돌 차단)
  - [TeleopEvalLauncher.cs](file:///C:/mainproject/Assets/Editor/TeleopEvalLauncher.cs) (수정 — FSM 스모크/게이트 메뉴 2종, 모드별 서버 주소·드라이버 명시 설정)
- **세부 변경점**:
  - 전이 조건을 레코더 `FirstPersonPipelineAutoLabeler`와 대칭으로 맞춤 — 타깃 트레이 미보유 시 ACQUIRE, 보유 시 APPROACH, 손님까지 수평 2.6m(`_serveReadyDistance` 동일값, **관측 카메라 기준**) 이내 시 SERVE. 레코더와 같이 단조 전이(역행 없음)
  - 기존 V2 평가 메뉴 4종은 무변경 보존. Unity 컴파일 CS 에러 0건
  - **교차 언어 계약 검증**: Unity `FirstPersonFSMTaskStateMachine`이 실제 방출하는 문자열 3종을 서버 파서 `parse_fsm_task`에 그대로 투입 → 전부 통과, 기존 V2 문자열은 정상 거부 확인
  - **미해결 한계**: 학습 코퍼스는 600편·80,271프레임인데 로컬 녹화본은 585편·60,472스텝으로 동일하지 않다. 데이터셋 repo `TeamMechu/serve-tray-FSM`은 HF에 없고(404) Modal 볼륨도 본인 계정(`ebtvvnn`)에 없어 **단계 분포 교차 검증 불가**. 3종 제한은 어느 혼합비에서도 분포 안쪽인 보수적 선택

### 🕒 [2026-08-05 16:35] - FSM 스모크 10회 1차 — 배관 성립, 도달 10% / 서빙 0% / 트레이 3-10

- **변경 목적**: 배관이 런타임에 성립하는지와 모델의 게이트 지표를 확인한다
- **수정/추가된 파일**: 없음 (평가 실행)
- **세부 변경점**:
  - **1차 확인 지점 통과**: 서버가 클라이언트 접속을 받고 관측을 처리, Unity 콘솔에 `chunk 타입이 아닌 메시지 수신 (폐기)` 경고 **0건**. 계약 반려가 있었다면 매 틱 발생했을 경고
  - 게이트: 도달 10%(1/10) · **서빙 0%**(95% CI [0, 0.28]) · 오배달 0% · 타깃 트레이 획득 3/10 · 종료 사유 timeout 10/10 · 벽시계 956초
  - **n=10 한계 명시**: 기존 V2 스모크 18건의 산포(도달 0~70%, 서빙 대부분 0%, 최고 V2 100회가 서빙 8%) 안쪽이라 **FSM의 우열을 판정할 수 없다**
  - 특이 패턴: 트레이를 든 3회가 오히려 손님에게서 가장 멀었다(8.9 / 4.8 / 17.8m). 트레이를 못 든 7회는 0.83~3.5m까지 접근

### 🕒 [2026-08-05 17:05] - 배회 기전 규명 — pitch 채널 미학습에 의한 시선 이탈과 회복 불능

- **변경 목적**: "트레이 획득 후 배회"의 원인을 게임 내 반복 관찰이 아닌 통제 실험으로 특정한다
- **수정/추가된 파일**: 없음 (스크래치 프로브 5종으로 실측)
- **세부 변경점**:
  - **배제 1 — FSM 토큰 무죄**: 같은 프레임에 `TASK_STAGE`만 교체 시 출력 변화 0.03~0.19로 행동 자체 편차(0.28~0.41)보다 작다. 오라클 드라이버의 단계 공급 탓이 아니다
  - **배제 2 — 자기 몸 마스크 무죄**: 렌더 파이프라인이 **빌트인**이라 `ServeModeObservationBodyMask`의 `onPreCull`/`onPostRender` 콜백은 정상 발화(URP였다면 죽은 코드). 마스크 on/off를 pitch별로 렌더 비교 → **−45°에서만** 몸이 3.4% 픽셀로 진입, −35° 위로는 차이가 정확히 0
  - **행동 복제 정합성 (녹화 프레임 재생, 런타임과 동일 경로 512×288→JPEG q85)**:
    | 단계 | forward MAE / 정답std | 부호일치 | pitch MAE / 정답std | pitch 부호일치 | interact |
    |---|---|---|---|---|---|
    | ACQUIRE (n=40) | 0.051 / 0.331 | 1.00 | 0.062 / 0.046 | 0.25 | — |
    | APPROACH (n=40) | 0.169 / 0.342 | 1.00 | **0.320 / 0.249** | **0.42** | 정답 0 / 예측 0.050 |
    | SERVE (n=12) | — | — | 0.704 / 0.090 | 0.50 | **정답 1.0 / 예측 0.052** |
    → 이동 3채널은 방향 일치 92~100%로 정상. **pitch는 오차가 정답 편차보다 크고 부호 일치가 동전 던지기 이하**, interact는 발화 임계 0.5의 1/10
  - **시선 분포 실측**(437편): APPROACH 평균 8.4° p5 −3.3° p95 27.3° / SERVE 평균 20.8° p50 24.1°(양수=아래). 평가 종료 시점 카메라는 **−7.3°**로 **학습 APPROACH 프레임의 하위 1.2%**, 위치는 배선대에서 **16.9m 떨어진 매장 밖**
  - **부호 규약 확정**: `action.pitch`와 다음 프레임 `cameraPitch` 변화량의 상관 **−0.710**(n=6,651) → 양수=위, 음수=아래. 기존 [VlaInferenceClient.cs:525](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) 주석의 규약과 일치
  - **회복 불능 입증**: 같은 위치에서 시선만 바꿔 찍은 프레임 투입 → −7.3°(분포 밖)에서 전진 0.027·yaw −0.394로 **제자리 회전만 하고 pitch는 +0.016으로 복귀 명령이 없다**. +6.8°(학습 중앙값)로 돌리면 전진 0.421로 회복. **행동이 시선에 좌우되는데 시선 복귀항이 없다**
  - **인과 사슬**: pitch 미학습 → 학습 시선대(−3.3~27.3°) 이탈 → 화면 분포 이탈 → 전진 붕괴·회전만 잔존(배회) → 복귀 불가. `interact`는 사람이 +24.1° 내려다볼 때 발화하는데 그 시선에 도달하지 못해 조건 자체가 미성립 → 서빙 0%
  - **가설 정정**: 조사 초반 유력 가설이던 "아래쪽 화면일수록 관측 갭 확대(07-30 실측 근거)"는 **오답**. 마스크는 정상이고 실제 이탈 방향은 반대(위쪽)였다
  - **한계**: OOD 프로브는 위치 한 곳(손님 없는 매장 밖) 표본. 행동 복제 비교는 **학습 코퍼스** 프레임이라 pitch·interact 실패는 강한 근거(학습 데이터에서조차 틀림)이나 이동 정확도는 암기 가능성이 있어 일반화 근거가 못 된다

### 🕒 [2026-08-05 17:15] - pitch 클램프 실험 — 도달 10%→40%(미입증), 서빙 0% 불변

- **변경 목적**: 재학습 없이 "시선만 학습 대역에 묶으면 이동이 살아나는가"를 검증한다
- **수정/추가된 파일**: 없음 (**소스 무수정** — [AICameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/AICameraRig.cs)에 이미 있는 클램프 필드를 런처와 같은 리플렉션 방식으로 런타임에만 조정)
- **세부 변경점**:
  - `_minPitch` −60→**−35.2**, `_maxPitch` 80→**3.3** (AICameraRig는 양수=위 규약. 학습 분포 기준 `[-3.3°, +35.2°]` — 위쪽은 APPROACH p5로 이탈 차단, 아래쪽은 SERVE p95로 서빙 시선 전량 허용)
  - 동일 시드(900000~900009) 비교:
    | 지표 | 클램프 전 | 클램프 후 | Fisher 양측 p |
    |---|---|---|---|
    | 도달 | 10% (1/10) | 40% (4/10) | **0.303** |
    | 트레이 획득 | 3/10 | 5/10 | 0.650 |
    | 서빙 | 0% | **0%** | 1.000 |
    | 타깃 보유 중 발화 비율 | 52/76 (68%) | 66/70 (**94%**) | — |
  - **판정: 방향은 맞아 보이나 미입증.** p=0.303으로 우연 배제 불가이며 개선이 균일하지도 않다 — 손님까지 최소거리 중앙값은 오히려 악화(3.48→3.79m), 5m 초과 이탈은 2→4회 증가. 같은 시드에서 900009는 17.8→0.76m로 개선, 900003은 3.46→15.31m로 악화
  - **종료 시선이 −3.3°, 정확히 클램프 상한**이었다 → 모델은 여전히 위로 밀고 있고 클램프가 붙잡은 것. **pitch 결함 자체는 불변**이며 도주만 차단
  - 서빙 0% 불변은 사전 예측대로. 발화의 **질**은 개선(타깃 보유 중 발화 68%→94%)됐으나 눌러야 할 순간에는 여전히 미발화 → `interact`가 독립 결함임을 재확인
  - **다음 판단**: n=100(2.7시간) 투입은 근거가 약하다 — 서빙률이 어차피 0에 가까워 게이트 판정 용도로 가치가 낮다. 남은 레버는 **학습 쪽 두 채널 수정**(pitch 손실 가중·interact 캘리브레이션)이며, 두 채널 모두 학습 데이터에서조차 맞지 않으므로 평가 하네스를 더 손봐서 해결될 문제가 아니다
  - 클램프는 **런타임 전용**이라 플레이 모드 종료 시 소멸. 소스 반영 여부는 n=100 검증 후 판단 보류

---

## 📌 46단계: V2 트랙 착수 — 오라클 + V2 기준선 측정 배관 (평가 러너·데모 조건)

### 사용자 지시 프롬프트

> v2로 지금 평가러너 다시 해볼려는데 plan_v2_track.md 파일보고 해보자
>
> (중간 확인) 잠시만 우리 지금 이거 fsm이랑 내비메쉬 들어가 있는거야?
>
> 진행하고 스모크 10번만 돌려
>
> 지금 멈춰봐 내비메쉬가 맵 전체로 되어 있는데 지금 이거 홀에만 돌아다니게 해줘 주방이랑 식당 밖은 못가게 해줘

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**① 오라클 + V2 풀 태스크 스모크 (기존 배관 재사용, 코드 무수정)**

- V2 서버: `serve_xvla.py --checkpoint kimps005/xvla-unity-serve-v2 --port 8765` (FSM 8766과 포트 분리, plan §3.2)
- 기존 `Tools/VLA 평가/스모크 10회 (oracle 힌트)` 경로가 V2 힌트 규약을 이미 지원 — 서빙 성공 2/10, 오배달 0/10, 트레이 미획득 4/10. 게이트 ③(성공 1회 이상) 통과
- 단, 이 측정은 **풀 태스크(60초 단일 창) 프로토콜**이라 데모 조건 92%(6초×6창)와 직접 비교 불가 — 사용자 지적으로 중단하고 데모 조건 측정으로 전환

**② DemoServeDirector에 V2 힌트 지시문 모드 신설 (plan §5.3 "오라클 + V2" 기준선)**

- FSM/VLM 드라이버 없이 `ServeModeOracleHint.ComputeVisibleDirection`(판정 기하 단일 출처)으로 매 프레임 oracle 방향을 계산해 `serve customer {N} VISUAL_HINT={방향}` 지시문을 갱신하는 `_v2OracleHintMode` 플래그 추가
- 두 지시문 규약(FSM vs V2 힌트)은 배타 — 검증에서 V2 모드 + 모델 픽업(FSM 계약 전용 지시문) 조합을 차단, 빈 트레이 수거(VLM 전용)는 V2 모드에서 건너뜀
- oracle은 지연 0이라 plan §4.3의 자세 고정(ActionsSuspended) 대기는 불필요 — VLM 전환 시에만 필요
- 런처에 `리허설 스모크 10회 (V2 oracle)` 메뉴 추가. 하네스가 플레이 세션 동안 살아남으므로 모드·판수를 **매번 명시 설정** (기존 oracle 플래그와 같은 원칙)

**③ NavMesh 홀 전용 베이크 회귀 (사용자 요구)**

- 8/7의 "전역 베이크 + 홀 밖 고비용 영역(비용 100배)" 방식은 주방·매장 밖에 메시가 깔리는 것 자체가 요구사항 위반 → 홀 박스(절단면 포함)만 굽는 방식으로 회귀
- 트레이드오프 명시: 리그가 VLA 창에 홀 밖으로 나가면 경로 계산이 실패하나, 배치의 `RecoverActorToHome`이 한 판 손실로 복구. NavMesh는 대본 주행만 제약하며 VLA 창 동안의 물리적 이동은 콜라이더가 담당

### 🕒 [2026-08-07 16:30] - V2 oracle 데모 조건 스모크 10판 완료

- **변경 목적**: plan_v2_track §5.3 미측정 기준선 "오라클 + V2"를 데모 조건(NavMesh 앵커 + 6초×6창)에서 측정할 배관 구축 + NavMesh를 홀 전용으로 제한
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — `_v2OracleHintMode` 플래그·`ComputeCustomerHint`·`RunVlaAttempt` 분기·홀 전용 베이크 회귀)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정 — `AssembleDirector(v2Oracle)` 매개변수화·`StartRehearsalCore` 공통화·V2 스모크 메뉴)
- **세부 변경점**:
  - `RunVlaAttempt`: V2 모드에서 FSM 드라이버 호출 대신 oracle 방향을 VISUAL_HINT로 합성(값 변경 시에만 재조립), 종료 로그에 힌트 분포(L/C/R/NV 틱) 기록
  - `EnsureNavMeshBaked`: 베이크 볼륨 = 홀 박스만. `OUTSIDE_BAKE_MARGIN`·`COSTLY_AREA`·`CreateCostVolumes`·`SetAreaCost` 제거. 베이크 실측 x[1.6..28.4] z[1.0..13.6] — 주방(z>14)·매장 밖(z<1) 메시 없음
- **측정 결과 (스모크 10판, 오라클 + V2, Frontal, 손님 3명)**:
  - 서빙 성공 **6/10**, 오배달 **0/10**, 실패 4판 전부 vla_timeout_exhausted (6창 소진)
  - 창당 성공 ≈ 6/36+ 시도 — 타임아웃 창 다수에서 발화 0회 + not_visible 틱 다량 (창 중 타깃 이탈)
  - ⚠ n=10 스모크라 §2.5 원칙(조건 비교는 50판 이상)상 92%(FSM)와의 우열 결론은 보류. 본 측정 50판 필요

---

## 📌 47단계: V2 모델 픽업 — 트레이 획득을 VLA에게 (V2 힌트 지시문으로)

### 사용자 지시 프롬프트

> 트레이 획득을 vla가 하게 하고 싶은데 이렇게 바꿔서 다시 스모크 10번 돌려보면 안되나

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 기존 모델 픽업 경로(`_modelPickup`)는 지시문이 FSM 계약(`TASK_STAGE=ACQUIRE_SERVING_TRAY`) 전용이라 V2 모드에서 차단돼 있었다. `RunVlaPickupAttempt`에 V2 분기를 추가해 **트레이 방향 oracle을 `VISUAL_HINT`로 공급** — 학습 라벨러가 획득 단계의 힌트 조준 대상을 트레이로 삼았으므로(러너 `ComputeOracleHint`와 동일 규약) 분포 안 지시문이다. 차단 검증은 제거.
- 진단용으로 이미 매 프레임 계산하던 트레이 방향(`ComputeVisibleDirection`)을 지시문에 배선만 했다 — 판정 기하 추가 없음.
- 런처에 `리허설 스모크 10회 (V2 oracle + 모델 픽업)` 메뉴 추가. `_modelPickup`은 조립 시 false로 명시 초기화하고 리허설 시작 절차만 켠다 (하네스 생존에 따른 조건 오염 방지).
- 측정 구조는 기존 그대로: 시작 위치 랜덤(배선대 앞 2~5m + 랜덤 yaw, 수집 분포), 30초 상한, 실패 시 대본 폴백 → 서빙 성공률과 분리 집계(pickupMode).

### 🕒 [2026-08-07 16:56] - V2 모델 픽업 스모크 10판 완료

- **변경 목적**: 트레이 획득 단계를 V2 모델에게 맡기는 측정 경로 구축 (플랜 §2.1 "모델 픽업" 수치의 V2 버전)
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — `RunVlaPickupAttempt` V2 분기, V2+모델픽업 차단 제거)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정 — `StartRehearsalCore`에 modelPickup 매개변수, 모델 픽업 스모크 메뉴, 조립 시 `_modelPickup=false` 명시 초기화)
- **측정 결과 (스모크 10판, V2 oracle + 모델 픽업, 랜덤 시작 2~5m)**:
  - **모델 픽업 3/10** (FSM 모델의 랜덤 시작 2/30 대비 개선 경향이나 n=10이라 미확정)
  - 픽업 실패 7판의 공통 패턴: 트레이 방향 not_visible 틱이 지배적(1400~2400/약 3300틱) — 원거리에서 트레이를 화면에 잡지 못하고 배회. V2 거리 사다리 실측(4.5m=1/10)과 일관된 양상
  - 서빙 성공 4/10, 오배달 0/10 (픽업 폴백 덕에 서빙 측정은 유지. 모델 픽업 성공 3판은 공교롭게 모두 서빙 실패 — n=3이라 해석 보류)
  - ⚠ 스모크 판수 원칙(§2.5): 조건 비교·결론은 50판 이상에서

---

## 📌 48단계: VLM + V2 — 최종 목표 구성의 배관 구축과 첫 스모크

### 사용자 지시 프롬프트

> 오라클이 아니라 vlm을 넣어서 해보고 싶어
>
> (중간 확인) 근데 우리 v2에는 fsm을 생각해서 학습을 안시켰는데 fsm은 빼고 돌려야지
>
> 키 넣었어 다시 돌려봐 / 다시 넣었어 테스트부터 해봐

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**plan_v2_track §4.2의 신규 작업 — FSM 없이, V2 계약 그대로**

- `QwenVlmFsmClient`에 방향 판정 경로 신설: 캡처+HTTP 왕복을 `ExecuteVisionExchange` 공용 코루틴으로 추출(FSM 판정 경로 동작 무변경), 응답 봉투 파싱을 `TryParseEnvelope`로 분리, `TryRequestDirectionDecision` + 방향 프롬프트(4어휘 강제, 화면 3분할=oracle 뷰포트 0.4/0.6 정렬, 배지 번호 확인된 손님만 방향 답변 — 오배달 방지 보수성) 추가. 어휘 밖·저신뢰는 not_visible로 정규화(학습 분포 내 정상 입력, §3.3).
- `V2VlmHintDriver` 신규 — 상태 기계 없음: 주기 질의(0.75초, in-flight 스킵) → 마지막 답 캐시. **게이트 ②**: 요청 발사 순간의 oracle 방향을 스냅샷해 응답과 비교, 일치율 집계.
- `DemoServeDirector`: `_v2VlmDriver` 연결 시 힌트 출처 = VLM 캐시(미연결 시 oracle 유지). 자세 고정(plan §4.3) — 핸드오프 후 `ActionsSuspended=true`로 첫 판정(상한 4초)까지 얼리고, 창 타이머는 해제 후 시작. 첫 판정 전 지시문은 `VISUAL_HINT=unavailable`.
- 런처 메뉴 `리허설 스모크 10회 (V2 VLM)` — 픽업은 대본 유지(변수 1개 원칙). FSM 드라이버는 미배선.
- 모델이 받는 지시문은 끝까지 `serve customer N VISUAL_HINT={...}` — TASK_STAGE/VLM_RESULT 등 FSM 토큰 없음 (사용자 확인 질문에 답변).
- 장애 2건: ① 이 PC Unity에 DashScope 키 부재 → 사용자 직접 입력 안내 ② 첫 키 401(invalid_api_key) → 리전 불일치/오타 안내 후 재입력, API 스모크 테스트 15/15 통과 확인 뒤 배치 시작.

### 🕒 [2026-08-07 17:44] - VLM + V2 스모크 10판 완료 (게이트 ② 일치율 확보)

- **변경 목적**: 플랜 최종 목표 구성(VLM + V2)의 배관 구축 및 첫 측정
- **수정/추가된 파일**:
  - [QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) (수정 — 공용 왕복 추출·방향 판정 경로·프롬프트)
  - [V2VlmHintDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/V2VlmHintDriver.cs) (신규)
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — VLM 힌트 출처·자세 고정·일치율 로그)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정 — V2 VLM 조립·메뉴)
- **측정 결과 (스모크 10판, VLM + V2, 대본 픽업, 14.4분)**:
  - 서빙 성공 **2/10**, 오배달 0/10, 실패 8판 전부 vla_timeout_exhausted — 오라클+V2(6/10) 대비 하락, 원인은 모델이 아니라 **VLM 힌트** (§5.3 변수 분리 원칙이 작동)
  - 게이트 ② 일치율: 시도별 약 70~85% (예: 4/7, 6/7, 5/7, 6/6). **불일치의 지배 유형 = "oracle center ↔ VLM not_visible"** — 배지가 프레임 상단에서 잘려 번호 판독 실패로 추정 (§2.3 pitch 10° 문제와 동일 시그니처, 미확정)
  - 성공 2판의 공통점: VLM이 초반에 center를 답하자 즉시 발화 — 방향이 오면 모델은 서빙할 수 있다
  - VLM 왕복 평균 1,141ms, 총 321요청 / 토큰 124,511 (판당 약 1.2만)
- **다음 후보**: ① `_debugDumpFrames`로 VLM 수신 프레임 실물 확인(§2.5 원칙) ② 핸드오프 pitch 0° 스모크(§8-4)

## 📌 49단계: VLA 트레이 픽업 실패 시 코드 fallback 제거

### 사용자 지시 프롬프트

> 그렇게 하자 그럼 그냥

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- V2 VLM 모델 픽업 모드에서 VLA가 30초 동안 트레이를 획득하지 못하면 코드가 대신 `TryReceiveItem`을 호출하던 fallback 경로를 제거했다.
- VLA 성공 시에만 `pickupMode=model`로 기록하고, 실패 시 `pickupMode=model_failed`, 빈손 상태 및 `pickup_failed`로 회차를 종료한다.
- 기존 비모델 픽업 모드의 스크립트 경로는 유지해 비교 실험 구성을 보존했다.

### 🕒 [2026-08-10 00:00] - VLA 전용 트레이 픽업 검증

- **변경 목적**: VLA가 직접 트레이를 집었을 때만 픽업 성공으로 인정
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (기록 추가)
- **세부 변경점**:
  - 모델 픽업 실패 시 `fallback` 라벨과 코드 `TryReceiveItem` 호출을 차단
  - Unity 스크립트 검증 결과 오류 0건
  - 첫 회차 로그: `성공=False, 경로=model_failed, 손=빈손`, `pickup_failed` 확인

## 📌 50단계: 화면 주문 번호 VLM 판독을 V2 VLA 파이프라인에 연결

### 사용자 지시 프롬프트

> 아니 잠깐만 우리 왜 스크린에 있는 번호를 vlm이 안봐? 내가 vlm이 보게 해달라고 했잖아
>
> 붙여서 다시 해 지금 하는거 멈추고

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 기존 `TrayOrderTag.Number` 직접 사용을 V2 모델 픽업 스모크에서 제거하고, 배선대 관측 지점으로 NavMesh 이동한 뒤 Qwen VLM에 현재 프레임의 주문 번호 판독을 요청한다.
- VLM은 읽은 번호와 신뢰도를 반환하며, 판독 실패 시 코드 번호로 대체하지 않고 `vlm_tray_number_unreadable`로 회차를 종료한다.
- VLM이 판독한 번호만 `serve customer N VISUAL_HINT=not_visible` 지시문에 삽입하고, 이후 VLA가 트레이 픽업을 수행한다.
- 모델 픽업 랜덤 시작 자세는 번호 판독 이후에 적용해 OCR 관측과 픽업 능력 실험을 분리했다.

### 🕒 [2026-08-10 15:51] - 화면 번호 VLM 판독 및 VLA 전달 검증

- **변경 목적**: 화면의 숫자를 VLM이 읽고 그 번호를 VLA에 전달
- **수정/추가된 파일**:
  - [QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) (수정)
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (기록 추가)
- **세부 변경점**:
  - `TryRequestTrayNumberDecision`과 화면 번호 전용 JSON 프롬프트 추가
  - VLM 판독 번호를 VLA 지시문으로 전달하는 실제 로그 확인: `번호=2` → `instruction="serve customer 2 VISUAL_HINT=not_visible"`
  - 첫 회차는 VLM 판독 성공 후 VLA 픽업 실패로 `pickup_failed` 처리됨

### 🕒 [2026-08-10 16:00] - 화면 번호 VLM + VLA 모델 픽업 스모크 10회 결과

- **변경 목적**: 코드 번호 대체 없이 화면 번호 VLM 판독과 VLA 직접 픽업을 함께 측정
- **수정/추가된 파일**:
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (결과 기록 추가)
- **세부 변경점**:
  - 서빙 성공 `0/10`, 오배달 `0/10`
  - 화면 번호 VLM 판독 성공 `2/10`, 판독 실패 `8/10`
  - 판독 성공 2회는 모두 VLA 픽업 실패(`pickup_failed`)
  - 코드 픽업 fallback `0회`
  - 최종 리포트: `C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/demo_rehearsal_10회_20260810_155714.json`

### 🕒 [2026-08-10 16:30] - 주문 화면 OCR 고정 관측 및 VLA 전송 경쟁 조건 보강

- **변경 목적**: 손님 배지가 아닌 주문 모니터만 판독하고, 픽업 창 재시작 중 VLA 전송 실패를 차단
- **수정/추가된 파일**:
  - [QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) (화면 전용 프롬프트)
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (모니터 정면 관측·3회 다수결)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (소켓/취소 토큰 경쟁 조건 방어)
- **세부 변경점**:
  - 모니터 정면을 바라본 뒤 3회 중 2회 일치 번호만 인정
  - 손님 머리 배지·트레이 라벨·벽 숫자는 VLM 판독 대상에서 제외
  - 이전 소켓을 참조하는 비동기 전송은 상태 검증 후 폐기
  - Unity 검증: 오류 0건, 기존 성능 경고만 존재

### 🕒 [2026-08-10 16:50] - 화면 전용 OCR 다수결 스모크 10회 결과

- **변경 목적**: 주문 모니터 전용 판독과 3회 다수결 적용 후 재측정
- **수정/추가된 파일**:
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (결과 기록 추가)
- **세부 변경점**:
  - 서빙 성공 `0/10`, 오배달 `0/10`
  - 10회 모두 `vlm_tray_number_unreadable`
  - 각 회차 3회 OCR 샘플과 2표 다수결 조건은 정상 실행됨
  - VLA 전송 오류(`Object reference not set`) 재발 없음
  - 최종 리포트: `C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/demo_rehearsal_10회_20260810_162038.json`

### 📌 [2026-08-10 16:51] - 주문 모니터 카메라 조준 진단 및 재검증

- **변경 목적**: 저장된 관측 프레임에서 주문 모니터가 보이지 않던 원인을 카메라 참조/피치 조준 경로에서 확인하고 화면 OCR을 재검증
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (조준 직전 카메라 리그 재확보 및 진단 로그 추가)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (진단용 프레임 저장 비활성화)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (결과 기록 추가)
- **세부 변경점**:
  - 런타임 모니터의 `OrderNumberText` 위치 `(8.77, 4.39, 13.96)`를 조준 대상으로 사용하고 피치 `약 45~50도` 적용을 로그로 검증
  - 관측 프레임에서 모니터 숫자 `1`이 중앙에 표시되는 것을 확인
  - V2 VLM 스모크 10회 결과: 화면 조준/판독 성공 8회, OCR 판독 실패 0회(나머지 2회는 NavMesh 출발점 이탈로 OCR 단계 전 종료)
  - 전체 서빙 성공 `0/10`; `vla_target_search_timeout` 8회, `tray_number_observation_navigate_failed` 2회
  - 이번 메뉴의 트레이 픽업 경로는 `script`이며, VLA는 손님 배지 탐색/접근 단계에서 시간 초과
  - Unity 스크립트 검증: 수정 파일 오류 0건
  - 최종 리포트: `C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/demo_rehearsal_10회_20260810_164843.json`

### 📌 [2026-08-10 17:11] - V2 VLM 모델 트레이 픽업 스모크 10회 재실행

- **변경 목적**: 사용자가 요청한 대로 코드 픽업이 아닌 VLA 모델이 트레이 획득을 직접 시도하는 V2 VLM 평가러너를 10회 검증
- **수정/추가된 파일**:
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (실행 결과 기록 추가)
- **세부 변경점**:
  - `Tools/데모 서빙/V2 VLM 모델 픽업 스모크 10회` 메뉴로 실행하여 `v2Vlm=true`, `modelPickup=true` 설정을 확인
  - 트레이 픽업은 매 회차 VLA 추론이 직접 수행했으며 코드 픽업 fallback은 사용되지 않음
  - 픽업 창은 6초 단위로 재시작되고 전체 픽업 타임아웃은 약 30초로 동작
  - 서빙 성공 `0/10`, 오배달 `0/10`
  - `pickupMode=model_failed` 8회, `pickupMode=model` 2회이며 `script`/`fallback` 0회
  - 실패 원인: `pickup_failed` 8회, `vla_target_search_timeout` 2회
  - 최종 리포트: `C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/demo_rehearsal_10회_20260810_171019.json`

### 📌 [2026-08-10 17:15] - 반납 트레이 음식 잔류 버그 수정

- **변경 목적**: 음식이 실린 트레이가 빈 트레이 모음에 다시 들어가는 문제를 차단
- **수정/추가된 파일**:
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정)
  - [TrayStation.cs](file:///C:/mainproject/Assets/Scripts/TrayStation.cs) (수정)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (결과 기록 추가)
- **세부 변경점**:
  - `ServingTray.ClearLoadedItems()`를 추가해 `_loadedItems` 참조와 슬롯 하위 음식 오브젝트를 함께 제거
  - `TrayStation.ReturnTrayFrom()`이 트레이 반납 직전에 해당 정리 메서드를 호출하도록 변경
  - 반납된 트레이는 번호표 초기화와 함께 음식이 제거된 빈 트레이 상태로 스택에 재입고
  - Unity 콘솔 컴파일 오류 0건, `git diff --check` 오류 없음

### 📌 [2026-08-10 17:45] - 오라클 힌트 + V2 모델 픽업 기준선 스모크 10회

- **변경 목적**: VLM 방향 판정 변수를 제거하고 오라클 힌트만 공급해 V2 모델/학습 데이터 자체의 픽업 성능을 분리 측정
- **수정/추가된 파일**:
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (측정 결과 기록 추가)
- **세부 변경점**:
  - `Tools/데모 서빙/리허설 스모크 10회 (V2 oracle + 모델 픽업)` 메뉴로 실행
  - `v2Oracle=true`, `v2Vlm=false`, `modelPickup=true`를 로그로 확인
  - 서빙 성공 `0/10`, 오배달 `0/10`
  - `pickupMode=model_failed` 9회, `pickupMode=model` 1회
  - 실패 원인: `pickup_failed` 9회, `vla_timeout_exhausted` 1회
  - VLM 없이도 픽업 단계에서 실패하므로 현재 주 병목은 VLM OCR이 아니라 V2 모델의 픽업 정책/학습 데이터 분포로 판단
  - 최종 리포트: `C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/demo_rehearsal_10회_20260810_174317.json`

### 📌 [2026-08-11~2026-08-12] - 트레이 수거·반납 전용 FSM 스모크 테스트 구축 및 재학습 데이터 요구사항 정리

- **사용자 지시 프롬프트 원문**:
  - `이 파일 보고 우리 트레이 수거 테스트 스모크 10번만 일단 돌려보고 싶은데 지금 있는 서브모든 씬에서 저걸 할 수 있나? 아니면 씬을 새로 만들어서 트레이 수거 테스트 전용 씬을 하나 만들어야 하나?`
  - `너가 해줘 그럼`
  - `그 기능을 추가하자 그럼`
  - `응 일단 그 방식으로 10회 돌리자 그리고 1회 돌릴때마다 보고해`
  - `큰 타임아웃 하나를 30초로 설정하고 그 안에 10초씩 세번으로 초기화되게 하자`
  - `테스트로 스모크 한번만 돌려봐봐 그리고 뭐가 문제인지 너가 판단하고 말해줘`
  - `아니면 내비메쉬로 트레이 근처 4.5m 까지만 가고 나머지는 vla가 하게 할 수 있나?`
  - `그래 그럼 3m로 설정하고 해보자`
  - `일단 그럼 자동 조준하게 해보자`
  - `반납 위치 근처 3m로 내비메쉬가 이동시키게 하자 이것도`
  - `최종 반납 성공 맞아? 방금 내가 봤을때는 제자리에서 빙글빙글 돌고 있었는데`
  - `일단 그럼 스모크 10번 돌려봐`
  - `지금 근데 트레이를 집는거랑 다시 반납하는거 코드로 작동하는게 아니라 vla가 직접 상호작용하는거야?`
  - `그러면 반납 단계만 시간을 좀 늘리자`
  - `지금 계속 트레이를 손에 들고 트레이 모음 앞에서 빙글빙글 돌다가 타임 아웃 되는데 왜 그러지 지금 거리가 3m로 해놔서 뭔가 끼는건가`
  - `그럼 이제 1.25m에서 2m로 한번 늘려서 해보자 지금은 너무 가까워`
  - `그럼 학습 데이터가 부족해서 그런거라고 보면 되나?`
  - `일단 그럼 지금 우리가 하는 트레이 수거 및 반납의 구조를 자세히 말해줘봐 팀원한테 말해서 우리가 다시 재학습 시킬 때 필요한 데이터셋을 알아야하니까`
  - `지금 이거 우리가 했던 모델이 뭐야`

- **에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:
  - 기존 서브모든 씬을 변경하지 않고 현재 데모 씬에서 반복 실행 가능한 트레이 수거 전용 스모크 러너를 추가했다. 테스트 시나리오를 별도 씬으로 복제하지 않아 씬 상태 중복과 유지보수 비용을 줄였다.
  - `DemoTrayCollectionSmokeRunner`에 `Tools/데모 서빙/수거 스모크 10회 시작` 메뉴를 추가하고, 각 회차 시작 전에 빈 트레이 1개를 준비하도록 구성했다. 회차별 성공·실패와 원인을 로그로 남기도록 했다.
  - 타임아웃 정책은 전체 30초를 상한으로 두고, 시도 단위 10초를 최대 3회 사용하는 구조로 구현했다. 반납 단계는 별도 VLA 제한 시간을 20초로 늘렸으며, 반납 선행 접근 완료 후 반납 단계 타이머를 다시 시작한다.
  - 빈 트레이 접근은 NavMesh가 트레이에서 3m 떨어진 위치까지 이동하고, 이후 VLA가 시각 관측 기반으로 최종 접근·상호작용을 수행한다.
  - 트레이 접근 중에는 카메라를 트레이 중심으로 자동 조준하도록 하여 트레이가 화면 중앙에 오도록 보정했다. 반납 접근에서는 NavMesh가 반납 스테이션에서 지정 거리까지 이동한 뒤, 스테이션을 향해 한 번만 수평 회전 및 피치 조준한다. 반납 중 매 프레임 조준을 강제하면 VLA의 회전 행동과 충돌해 제자리 회전이 지속될 수 있어 연속 조준은 제거했다.
  - 픽업과 반납의 실제 `interact` 동작은 코드가 강제로 실행하지 않고 VLA가 직접 수행한다. 코드의 역할은 FSM 상태에 따른 interact 허용/차단, 들고 있는 트레이 판정, 반납 후 트레이가 스테이션의 자식인지 확인하는 성공 검증 및 실패 시 정리다.
  - FSM 상 주요 흐름은 `SEARCH_EMPTY_TRAY → CHECK_EMPTY_TRAY → APPROACH_EMPTY_TRAY → VLA interact(픽업) → SEARCH_TRAY_STATION → CHECK_TRAY_STATION → RETURN_TRAY → VLA interact(반납) → 성공 검증`이다. 인식이 불확실하면 `RECHECK_EMPTY_TRAY` 또는 `RECHECK_TRAY_STATION`으로 복귀한다.
  - 반납 선행 접근 거리는 처음 3m 요청에서 실제 운용상 1.25m로 조정했다가, 너무 가까워 조작 여유가 부족하다는 판단으로 최종 2m로 변경했다.

### 🕒 [2026-08-12 14:31] - 트레이 수거·반납 FSM 스모크 테스트 결과 및 모델 기록

- **변경 목적**: 트레이 수거 및 반납 VLA 동작을 동일한 데모 씬에서 10회 반복 측정하고, 실패 원인과 재학습 데이터 요구사항을 팀 공유 문서에 남김
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [DemoTrayCollectionSmokeRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoTrayCollectionSmokeRunner.cs) (신규)
  - [TrayCollectionSmokeSession.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/TrayCollectionSmokeSession.cs) (신규)
  - [TrayCollectionRetryPolicy.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/TrayCollectionRetryPolicy.cs) (신규)
  - [TrayCollectionSmokeSessionTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/TrayCollectionSmokeSessionTests.cs) (신규)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (기록 추가)
- **세부 변경점**:
  - 최신 설정: 전체 타임아웃 30초, 시도 타임아웃 10초, 최대 3회 재시도, 빈 트레이 접근 NavMesh 거리 3m, 반납 스테이션 접근 거리 2m, 반납 VLA 제한 20초
  - 2m 반납 선행 접근 설정으로 10회 실행한 결과: 성공 8회, 실패 2회
  - 성공 회차는 트레이가 반납 스테이션의 자식으로 편입된 것을 코드로 확인하고 `VLM 트레이 수거 종료 — 사유=success`, `TASK_STAGE=DONE`으로 종료
  - 실패 회차는 반납 스테이션 앞에서 `RECHECK_TRAY_STATION`, `TARGET_UNCLEAR`가 발생한 뒤 재시도 과정에서 다시 `RECHECK_EMPTY_TRAY`로 빠지며 타임아웃
  - 1.25m와 2m의 성공률은 모두 8/10으로, 현재 병목은 단순 거리보다 반납 스테이션 시각 인식, 반납 상호작용 타이밍, 회전 행동 분포일 가능성이 높다고 판단
  - 코드 기반 성공 판정은 실제 스테이션 편입 여부를 검증하지만, 화면상 로봇이 회전을 멈췄는지까지 보장하지 않으므로 시각적 정지·자세 안정성 지표를 별도 라벨로 수집할 필요가 있음
  - 재학습 데이터셋은 최소한 다음 에피소드를 포함해야 함: 빈 트레이 탐색 양성/음성, 3m 지점에서 최종 접근, 픽업 interact 직전·직후, 반납 스테이션을 다양한 각도·거리·가림 상태에서 인식, 0.5/1/1.25/2m 지점에서 반납 interact, 반납 성공 후 정지 상태, 실패 후 재탐색·재접근 회복 시퀀스
  - 특히 현재 실패 비중이 반납 스테이션 인식에 있으므로 `RETURN_TRAY`, `RECHECK_TRAY_STATION`, `TARGET_UNCLEAR`, 회전 중단, interact 성공 프레임을 명시적으로 라벨링해야 함
  - 현재 테스트에 사용한 모델은 `TeamMechu/xvla-FSM-serve-tray`이며, `serve_xvla_FSM.py`에서 실행한 X-VLA 기반 FSM 파인튜닝 체크포인트다. 일반 베이스 모델 `lerobot/xvla-base`가 아닌 트레이 수거·반납 전용 체크포인트다.

### 🕒 [2026-08-12 15:08] - 트레이 수거 interact 감사 10회 실행 및 원인 보고

- **변경 목적**: 트레이가 없는 위치 5회와 트레이가 있는 위치 5회를 동일한 수거·반납 흐름으로 실행하고, VLA interact 발화와 실제 FSM 상호작용 성공을 분리해 검증
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [TrayInteractionAuditPolicy.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/TrayInteractionAuditPolicy.cs) (신규)
  - [TrayInteractionAuditPolicyTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/TrayInteractionAuditPolicyTests.cs) (신규)
  - [DemoTrayCollectionSmokeRunner.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정)
  - [TrayCollectionInteractionAuditReport.md](file:///C:/mainproject/Docs/TrayCollectionInteractionAuditReport.md) (신규)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (기록 추가)
- **세부 변경점**:
  - 10회 실행 결과: 픽업 0/10, 반납 0/10, `TrayStation` 편입 0/10
  - 트레이 없음 1~4회차에서 VLA interact 발화 67회가 발생했으나 모두 `heldTray=False`, `unknown_action`으로 FSM에서 거부됨
  - 트레이 없음 5회차와 트레이 있음 6~10회차는 3m 접근 단계에서 `tray_approach_failed`로 종료되어 VLA 픽업·반납 단계에 도달하지 못함
  - 실행 후 집계 조건을 `tray_absent && !heldTray`로 보정해 `RECHECK_EMPTY_TRAY` 단계의 오탐 발화도 기록하도록 수정
  - 픽업·반납 성능을 판단하기 전에 3m 접근점의 NavMesh 샘플링 및 경로 연결성 진단이 선행되어야 한다는 결론을 보고서에 기록

### 📌 다음 단계: 외부 주문 메모리 기반 서빙 FSM 계약 교체

- **사용자 지시 원문**: `LOOK_AT_ORDER_MONITOR → 외부 VLM/OCR → ExternalOrderMemory에 번호 저장 → LOOK_AT_SERVING_TRAY → PICKUP_SERVING_TRAY → SEARCH_CUSTOMER + serve customer N` 흐름으로 적용하고, OCR 오인식은 교정하지 않고 읽은 값 그대로 사용한다.
- **기술적 해결책 및 ADR 요약**:
  - 초기 모델 입력에서 고객 번호를 제거하고 `look at order monitor`를 사용한다.
  - OCR 결과가 1~15이면 그대로 저장하고, 1~15 밖이거나 판독 실패면 `OCR_INVALID`로 서빙을 중단한다.
  - `serve customer N`은 `SEARCH_CUSTOMER` 단계에서만 허용하며 Unity 정답 번호를 보정 경로로 사용하지 않는다.

### 🕒 [2026-08-14 11:00] - 외부 주문 메모리 서빙 FSM 1차 적용

- **변경 목적**: 허깅페이스 `TeamMechu/xvla-FSM-final-1110-30k`의 4단계 서빙 계약에 맞춰 평가 러너의 번호 전달 시점을 외부 VLM/OCR 이후로 이동
- **수정/추가된 파일**:
  - [FSM_task_contract.py](file:///C:/mainproject/vla_server/FSM_task_contract.py) (수정)
  - [test_FSM_task_contract.py](file:///C:/mainproject/vla_server/test_FSM_task_contract.py) (수정)
  - [FirstPersonFSMTaskStateMachine.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMTaskStateMachine.cs) (수정)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (수정)
  - [VlaInferenceFSMInstructionBridge.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceFSMInstructionBridge.cs) (수정)
  - [QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) (수정)
  - [TeleopEvalVlmFsmDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) (수정)
- **세부 변경점**:
  - 서빙 시작을 `LOOK_AT_ORDER_MONITOR`로 변경하고 OCR 결과 이후 트레이 응시·픽업 단계로 전이
  - OCR 판독값을 정답 번호와 비교하지 않고 그대로 `_targetOrderNumber`에 반영
  - Python 계약에서 초기 단계에 `serve customer N`을 금지하고 SEARCH_CUSTOMER에서만 1~15를 허용
  - Python 단위 테스트 6개 통과, Unity 스크립트 검증에서 오류 없음 확인
  - Unity EditMode 전체 테스트는 기존 56개가 통과했으나, 새 테스트가 포함된 재실행은 Editor 도메인 재로드 상태 때문에 별도 확인이 필요함

### 🕒 [2026-08-12 14:35] - 트레이 수거·반납 스모크 테스트 팀 공유 보고서 작성

- **변경 목적**: 트레이 수거 테스트의 실행 횟수, 성공·실패 통계, 실패 원인, 실행 구조와 재학습 데이터 요구사항을 팀원에게 공유
- **수정/추가된 파일**:
  - [TrayCollectionSmokeTestReport.md](file:///C:/mainproject/docs/TrayCollectionSmokeTestReport.md) (신규)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (기록 추가)
- **세부 변경점**:
  - 최종 2m 조건 10회 실행 결과를 성공 8회, 실패 2회, 성공률 80%로 정리
  - 1.25m와 2m 비교 결과 및 반납 스테이션 재인식 실패 패턴을 기록
  - NavMesh 선행 접근, 자동 조준, FSM 전이, VLA interact, 코드 성공 판정의 역할을 분리해 문서화
  - 타임아웃·재시도 설정과 재학습에 필요한 반납 스테이션·interact·실패 복구 샘플 요구사항을 정리

### 🕒 [2026-08-14 11:10] - 주문 번호 판독을 OCR 명칭에서 VLM 계약으로 정정

- **변경 목적**: 주문 번호는 별도 OCR 엔진이 아니라 외부 Qwen VLM이 카메라 프레임에서 판독한다는 실제 아키텍처를 코드에 반영하고, VLM 호출이 VLA 정책 준비 상태 때문에 차단되던 문제를 수정
- **수정/추가된 파일**:
  - [QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) (수정)
  - [TeleopEvalVlmFsmDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) (수정)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (기록 추가)
- **세부 변경점**:
  - `VlmTrayNumberResult/TryRequestTrayNumberDecision`을 `VlmOrderNumberResult/TryRequestOrderNumberByVlm`으로 변경
  - 요청 도메인을 `OrderNumberVLM`으로 명시하고 `OCR` 명칭을 제거
  - FSM 드라이버의 Tick을 `VlaInferenceClient.IsRunning`과 분리해 VLA 연결 대기 중에도 외부 VLM 주문 번호 판독이 실행되도록 수정
  - Unity 스크립트 검증 결과 오류 0건 확인

### 🕒 [2026-08-14 11:20] - VLM 호출 순서와 FSM 서버 런타임 갱신 수정

- **변경 목적**: VLA가 주문 모니터를 바라보기 전에 VLM을 호출하던 순서 오류와, 계약 변경 전 Python 서버가 계속 실행되던 런타임 문제 해결
- **수정/추가된 파일**:
  - [TeleopEvalVlmFsmDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) (수정)
  - [QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) (수정)
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (기록 추가)
- **세부 변경점**:
  - `LOOK_AT_ORDER_MONITOR` 진입 후 3초 정렬 대기 뒤 `OrderNumberVLM` 호출
  - 구참조 `VlmTrayNumberResult`, `TryRequestTrayNumberDecision`, 이전 필드명을 모두 제거
  - Unity 컴파일 오류 3건을 수정하고 AssetDatabase 재컴파일 완료
- 기존 8766 포트 서버를 종료하고 최신 FSM 계약을 로드한 서버로 재시작
- 재실행 로그에서 `ExternalOrderMemory 저장 — vlmReadOrderNumber=4, confidence=0.95`를 확인

### 📌 다음 단계: 테이블 홀 전용 NavMesh 선행 접근

- **사용자 지시 원문**: `내비메쉬 범위를 테이블이 있는 홀만 범위로 하고, 배식대 근처 3m까지 내비메쉬가 가게 한 뒤부터 VLM/VLA가 수행하도록 일단 1번만 적용한다.`
- **기술적 해결책 및 ADR 요약**:
  - 평가 러너 시작 시 좌석(`Seat`)들의 AABB에 3m 여유를 둔 런타임 `NavMeshSurface`를 생성해 테이블 홀만 베이크한다.
  - `ServingMat` 방향의 3m 접근점을 `NavMesh.CalculatePath`로 계산하고, 기존 `AI_Movement` 입력 API로 경로 코너를 추종한다.
  - 접근 완료 후 기존 외부 VLM 주문번호 판독 및 VLA FSM을 실행하며, 모니터 카메라 피치·고객 탐색 NavMesh는 변경하지 않는다.

### 🕒 [2026-08-14 11:47] - 테이블 홀 전용 NavMesh 선행 접근 적용

- **변경 목적**: 평가 시작 위치에서 배식대 근처 3m까지의 전역 이동을 NavMesh로 안정화하고, 이후 구간만 VLM/VLA FSM에 위임
- **수정/추가된 파일**:
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (신규)
  - [TeleopEvalHallNavMeshAssist.cs.meta](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs.meta) (신규)
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (수정)
  - [TeleopEvalLauncher.cs](file:///C:/mainproject/Assets/Editor/TeleopEvalLauncher.cs) (수정)
- **세부 변경점**:
  - 좌석 좌표 기반 홀 전용 NavMesh를 런타임 베이크
  - 배식대 3m 접근 성공 후 기존 FSM으로 제어권 전환
- Unity 스크립트 검증 오류 0건 및 실제 플레이 로그에서 `홀 NavMesh 접근 완료 — 배식대까지 3.15m` 확인

### 🕒 [2026-08-14 12:06] - 홀 전용 NavMesh 적용 후 FSM 스모크 10회 실행

- **변경 목적**: 테이블 홀 전용 NavMesh 선행 접근을 포함한 최신 서빙 FSM 평가 동작과 성능을 확인
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260814_114947.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260814_114947.json) (신규 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (기록 추가)
- **세부 변경점**:
  - 10회 전체 실행 완료: 15.9분, 전 회차 `timeout`
  - 도달률 0/10, 서빙 성공률 0/10, 아이템 획득 0/10, 상호작용 0/10
  - 홀 NavMesh 배식대 최근접 거리는 회차별 1.12~3.16m로 기록됨
  - VLM 주문번호 판독은 `read=0`으로 실패해 FSM의 트레이 픽업 이후 단계에 진입하지 못함

### 🕒 [2026-08-14 12:13] - 주문번호 VLM 1회 프레임 진단

- **변경 목적**: `read=0 / short visual evidence`의 원인을 원본 VLM 입력 프레임과 원문 응답으로 확인
- **수정/추가된 파일**:
  - [TeleopEvalLauncher.cs](file:///C:/mainproject/Assets/Editor/TeleopEvalLauncher.cs) (진단 메뉴 추가)
  - [QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) (주문번호 원문 응답 로그 추가)
  - [vlm_000_OrderNumberVLM.jpg](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/vlm_frames/vlm_000_OrderNumberVLM.jpg) (진단 프레임)
- **세부 변경점**:
  - 3초 모니터 응시 안정화 이후 캡처한 프레임에도 모니터가 없고 회색 배경과 조명만 보임
  - VLM 원문은 `{"number":0,"confidence":0.0,"reason":"short visual evidence"}`
  - 1차 원인은 모델 판독 능력보다 `AICamera` 렌더링/카메라 구도 또는 모니터가 관측 카메라에 포함되지 않는 문제로 판정

### 🕒 [2026-08-14 12:28] - NavMesh 도착 후 주문 모니터 정렬 보정

- **변경 목적**: 배식대 3m 접근 후 경로 방향을 그대로 유지해 모니터를 놓치던 문제 수정
- **수정/추가된 파일**:
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (수정)
  - [TeleopEvalLauncher.cs](file:///C:/mainproject/Assets/Editor/TeleopEvalLauncher.cs) (수정)
  - [vlm_000_OrderNumberVLM.jpg](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/vlm_frames/vlm_000_OrderNumberVLM.jpg) (검증 프레임 갱신)
- **세부 변경점**:
  - 실제 회전 주체인 `AI_Movement.transform`을 기준으로 주문 모니터 yaw 정렬
  - `OrderNumberText`를 목표점으로 사용해 관측 카메라 pitch도 모니터 화면으로 정렬
  - 검증 로그: 수평오차 `0.0도`, pitch 목표·현재 `31.8도`, 배식대 거리 `3.16m`
  - 저장 프레임에서 모니터 숫자 `1`이 화면 중앙에 표시되는 것을 확인

### 🕒 [2026-08-14 12:48] - 모니터 yaw/pitch 정렬 후 FSM 스모크 10회

- **변경 목적**: NavMesh 3m 접근 후 주문 모니터 정렬 보정이 실제 FSM 평가 성능에 미치는 영향 확인
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260814_123222.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260814_123222.json) (신규 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (기록 추가)
- **세부 변경점**:
  - 10회 실행 완료: 15.9분, timeout 10회
  - 고객 도달 1/10, 서빙 성공 0/10, 아이템 획득 0/10
  - 상호작용 4/10, 타깃 트레이 보유 발화 0/10
  - VLM 주문번호 판독은 1번을 5회 성공(`confidence=0.95`), 0/short visual evidence 5회
  - 모니터 정렬 및 NavMesh 선행 접근은 정상이나, 픽업 전 빈손 interact와 고객 접근 문제가 남음

### 🕒 [2026-08-14 13:12] - VLM 주문번호 입력 프레임 저장형 FSM 스모크 10회

- **변경 목적**: 주문번호 판독 실패 회차의 실제 VLM 입력 화면을 저장해 실패 원인을 시각적으로 검증
- **수정/추가된 파일**:
  - [TeleopEvalLauncher.cs](file:///C:/mainproject/Assets/Editor/TeleopEvalLauncher.cs) (VLM 프레임 저장 전용 메뉴 및 10장 저장 한도 추가)
  - [teleop_eval_10회_fsm_20260814_125547.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260814_125547.json) (신규 평가 리포트)
  - [vlm_003_OrderNumberVLM.jpg](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/vlm_frames/vlm_003_OrderNumberVLM.jpg) (판독 실패 프레임)
  - [vlm_004_OrderNumberVLM.jpg](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/vlm_frames/vlm_004_OrderNumberVLM.jpg) (판독 실패 프레임)
- **세부 변경점**:
  - VLM 주문번호 입력 프레임 10장 저장을 확인
  - 주문번호 판독 8/10 성공, 2/10 실패(`short visual evidence`)
  - 실패 프레임 003·004에서 모니터가 우측 상단에 잘려 있고 천장 비중이 커지는 구도 이탈을 확인
  - 실패 원인은 VLM 인식 자체보다 회차별 카메라 pitch/yaw 안정화 전에 캡처되는 타이밍·구도 변동으로 좁힘

### 🕒 [2026-08-14 13:31] - FSM 진입 시 주문 모니터 1회 초기 정렬 및 5회 검증

- **변경 목적**: NavMesh 배식대 접근 후 `LOOK_AT_ORDER_MONITOR` 진입 시 스크린을 한 번 중앙 정렬하고 이후 제어권을 VLA에 반환
- **수정/추가된 파일**:
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (FSM용 1회 정렬 API)
  - [TeleopEvalVlmFsmDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) (초기 정렬·0.4초 안정화 전이)
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (NavMesh 보조기 연결 전달)
  - [TeleopEvalLauncher.cs](file:///C:/mainproject/Assets/Editor/TeleopEvalLauncher.cs) (5회 프레임 저장 메뉴)
  - [teleop_eval_5회_fsm_20260814_132227.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_5회_fsm_20260814_132227.json) (신규 평가 리포트)
- **세부 변경점**:
  - NavMesh 접근 직후 정렬을 제거하고 `LOOK_AT_ORDER_MONITOR` 첫 Tick에서 1회 정렬
  - 정렬 후 0.4초 대기 뒤 VLM 주문번호 판독 요청
  - 5회 모두 NavMesh 접근 및 초기 중앙 정렬 로그 확인
  - VLM 주문번호 판독 5/5 성공
  - 저장 프레임 5장 모두 모니터가 화면에 들어오고 번호 `1`이 판독 가능한 상태로 확인
  - 초기 실행 1회는 플레이 초기화 타이밍으로 `OrderManager` setup 실패했으나, 재시작 후 정상 평가 완료

### 🕒 [2026-08-14 13:37] - FSM 배식대 NavMesh handoff 거리 2m 조정

- **변경 목적**: 3m handoff에서 트레이 픽업이 발생하지 않아 VLA가 트레이를 더 가까운 거리에서 획득하도록 접근 지점 조정
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (NavMesh 접근 거리 3m→2m)
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (실제 요청 거리 기반 진단 로그)
- **세부 변경점**:
  - 평가 러너의 `NavigateToServingMatApproach` 인자를 `2f`로 변경
  - NavMesh 홀 범위, FSM 단계, VLM/VLA 지시문은 변경하지 않음
  - Unity 컴파일 오류 없음
  - EditMode 테스트 58/58 통과

### 🕒 [2026-08-14 13:43] - 3m handoff 및 트레이 초기 중앙 정렬 추가

- **변경 목적**: 3m 접근 구조를 유지하면서 주문번호 판독 후 트레이 픽업 단계의 초기 시야를 보정
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (NavMesh 접근 거리 2m→3m 복구)
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (트레이 중앙 정렬 API 추가)
  - [TeleopEvalVlmFsmDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) (LOOK_AT_SERVING_TRAY one-shot 정렬 전이 추가)
- **세부 변경점**:
  - 현재 `ServingMat.CurrentTray`를 초기 조준점으로 사용
  - 트레이 yaw/pitch를 한 번 정렬하고 0.4초 안정화 후 VLA에 제어권 반환
  - EditMode 테스트 58/58 통과 및 컴파일 오류 없음

### 🕒 [2026-08-14 13:47] - 3m handoff 및 트레이 초기 정렬 1회 스모크

- **변경 목적**: 주문번호 판독 후 트레이를 초기 중앙 정렬하는 새 FSM 경로가 실제 픽업 단계에서 작동하는지 검증
- **수정/추가된 파일**:
  - [teleop_eval_1회_fsm_20260814_134547.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_1회_fsm_20260814_134547.json) (신규 평가 리포트)
- **세부 변경점**:
  - NavMesh 배식대 접근 완료: 3.16m
  - 모니터 초기 중앙 정렬 및 주문번호 1 저장 성공
  - 트레이 yaw/pitch 초기 중앙 정렬 성공: yaw 오차 0도, pitch 목표·현재 -16.1도
  - 트레이 픽업 단계 진입은 확인했으나 VLA interact 0회, 타깃 트레이 보유 0/1
  - 결론: 초기 트레이 시야 정렬은 작동하지만 VLA가 이후 이동·interact를 출력하지 않아 픽업 실패

### 🕒 [2026-08-14 13:57] - 트레이 픽업 실패 원인 진단

- **변경 목적**: 3m NavMesh handoff와 트레이 초기 중앙 정렬 이후에도 픽업이 실패한 직접 원인을 VLA·클라이언트·물리 범위별로 분리
- **수정/추가된 파일**:
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (진단 기록 추가)
- **세부 변경점**:
  - NavMesh 접근은 `3.16m`, 트레이 초기 yaw 수평오차는 `0.0도`, pitch는 `-16.1도`, `minDistanceToMat`은 `1.255m`로 확인되어 거리·초기 조준은 주원인에서 제외
  - FSM은 `ExternalOrderMemory 저장` 후 `LOOK_AT_SERVING_TRAY` 정렬을 거쳐 `PICKUP_SERVING_TRAY`에 진입했으며, `holdingServingTray=false`에서 대기하는 정상 순서 확인
  - VLA RTT는 `853~896ms`, 언더플로 `24틱`, staleness 스킵 `553틱`으로 지연은 존재하지만 청크가 계속 수신되고 이동은 일부 적용됨
  - `INTERACT_AUDIT`가 0건이므로 Unity 픽업 판정에서 실패한 것이 아니라 VLA `a4(interact) >= 0.5` 상승 에지 자체가 발생하지 않은 것으로 판정
  - 단계 전환 때 구 지시문 청크 `obs_id=2`가 폐기되는 구조는 추가 지연을 만들지만, 이번 60초 전부의 직접 원인은 아니며 1순위 수정 대상은 `PICKUP_SERVING_TRAY`의 interact 출력·캘리브레이션 진단임

### 🕒 [2026-08-14 14:04] - 픽업 action 채널 직접 계측 및 원인 정정

- **변경 목적**: `PICKUP_SERVING_TRAY` 구간에서 VLA의 5채널 행동값을 직접 확인해 interact 미발화와 시선·이동 이탈을 분리
- **수정/추가된 파일**:
  - [teleop_eval_1회_fsm_20260814_140153.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_1회_fsm_20260814_140153.json) (신규 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (진단 결과 및 기존 결론 정정 기록)
- **세부 변경점**:
  - 픽업 단계 최초 40틱에서 `interact=0.000`인 동안 `forward`가 최대 `0.932`까지 출력되어, 모델이 집기보다 먼저 전진하도록 확인
  - 카메라 pitch가 `-16.17°`에서 `-9.49°`로 상승해 트레이를 향한 초기 시야에서 이탈
  - `t=39.6초`에 interact가 1회 발화했지만 손은 빈 상태이고 `not_found`, 발화 시점 손님 거리 `13.63m`로 늦은 오발화였음
  - 최종 판정: NavMesh 3m handoff와 초기 트레이 정렬은 정상이며, 직접 병목은 **픽업 시점의 pitch·이동 제어가 트레이 중심을 유지하지 못하고, interact가 늦게 발화하는 VLA 행동 출력 문제**임
  - 계측용 action trace는 검증 후 제거했으며, 최종 런타임 동작에는 진단용 동작 변경을 남기지 않음

### 🕒 [2026-08-14 14:29] - 픽업 단계 전진 통로 제약 적용 및 1회 스모크

- **사용자 지시 프롬프트 원문**: 그래 일단 그럼 이 방식으로 해보자
- **변경 목적**: 초기 NavMesh handoff 거리 3m는 유지하되, `PICKUP_SERVING_TRAY`에서 VLA가 트레이 중심을 잃지 않도록 2m 바깥에서는 전진만 허용하고 2m 안에서는 연속 이동·회전·pitch를 정지한다. `interact`와 FSM 전이는 VLA 및 실제 보유 상태에 맡긴다.
- **수정/추가된 파일**:
  - [VlaPickupMotionConstraint.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/VlaPickupMotionConstraint.cs) (신규)
  - [VlaPickupMotionConstraint.cs.meta](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/VlaPickupMotionConstraint.cs.meta) (신규)
  - [PickupMotionConstraintTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/PickupMotionConstraintTests.cs) (신규)
  - [PickupMotionConstraintTests.cs.meta](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/PickupMotionConstraintTests.cs.meta) (신규)
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (픽업 목표 위치 1회 조회 API)
  - [TeleopEvalVlmFsmDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) (픽업 단계 진입 시 제약 활성화 및 런 초기화)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (FSM 단계 한정 action 후처리)
  - [teleop_eval_1회_fsm_20260814_142609.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_1회_fsm_20260814_142609.json) (신규 평가 리포트)
- **세부 변경점**:
  - 트레이 목표 위치는 `LOOK_AT_SERVING_TRAY` 초기 정렬 직후 1회 조회하고, `VlaInferenceClient`가 이후 매 프레임 수평 거리만 계산한다.
  - 현재 FSM 단계가 `PICKUP_SERVING_TRAY`일 때만 `forward=max(0, forward)`를 적용하고 `strafe/yaw/pitch=0`으로 제한한다.
  - `interact`는 원본 action 값을 유지하며, `holdingServingTray=true`가 되기 전에는 `SEARCH_CUSTOMER`로 전이하지 않는다.
  - Unity 컴파일 오류 없음, EditMode 테스트 61/61 통과.
  - 1회 스모크 결과: 홀 전용 NavMesh handoff 3.11m, 트레이까지 최소 거리 1.8458m, 그러나 `interactFires=0`·트레이 미보유·60.0109초 timeout.
  - 따라서 전진 통로 제약은 의도대로 작동했으며, 다음 수정 대상은 2m 이내에서 VLA가 `interact`를 발화하지 않는 출력 문제다.

### 🕒 [2026-08-14 14:39] - 픽업 raw action interact 채널 진단

- **사용자 지시 프롬프트 원문**: 해보자
- **변경 목적**: `interactFires=0`의 원인이 VLA 서버 출력인지 Unity 클라이언트 threshold·FSM 적용 단계인지 분리한다.
- **수정/추가된 파일**:
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (최초 60틱 raw/applied action 임시 계측 후 제거)
  - [teleop_eval_1회_fsm_20260814_143632.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_1회_fsm_20260814_143632.json) (신규 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (진단 결과 기록)
- **세부 변경점**:
  - `PICKUP_SERVING_TRAY` 최초 60 action tick에서 raw `interact=0.000`이 전부였고, 적용 후 `interact`도 동일하게 0.000이었다.
  - 2m 바깥에서는 raw forward 약 0.93~1.00이 출력됐고, 2m 진입 후 제약에 의해 연속 이동은 0으로 제한됐다.
  - 따라서 interact가 클라이언트에서 threshold에 걸러진 것이 아니라, 모델 서버가 픽업 구간에서 interact를 출력하지 않는 것으로 확정했다.
  - 스모크는 `minDistanceToMat=1.9950m`, `interactFires=0`, 트레이 미보유, 60.0010초 timeout이었다.
  - 임시 raw action 계측 코드는 제거했으며, 정상 코드 재컴파일 오류 없음 및 EditMode 테스트 61/61 통과를 확인했다.

### 🕒 [2026-08-14 16:55] - 최종 픽셀 서빙 계약과 레거시 수거 계약 분리

- **사용자 지시 프롬프트 원문**: 그럼 제대로 분리해서 해봐
- **변경 목적**: 최종 학습 모델 `TeamMechu/xvla-FSM-final-1110-30k`의 외부 주문번호 메모리 기반 서빙 계약과 기존 트레이 수거용 `VLM_RESULT` 계약을 런타임에서도 동일하게 분리한다.
- **수정/추가된 파일**:
  - [FirstPersonFSMTaskStateMachine.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMTaskStateMachine.cs) (서빙 주문번호 메모리 및 픽셀 프롬프트 투영)
  - [VlaInferenceFSMInstructionBridge.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceFSMInstructionBridge.cs) (서빙 기본 지시문 및 저장 번호 노출)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (최종 계약 테스트 추가)
  - [FSM_task_contract.py](file:///C:/mainproject/vla_server/FSM_task_contract.py) (픽셀/결과 기반 계약과 파서 분리)
  - [test_FSM_task_contract.py](file:///C:/mainproject/vla_server/test_FSM_task_contract.py) (Python 계약 회귀 테스트 추가)
  - [serve_xvla_FSM.py](file:///C:/mainproject/vla_server/serve_xvla_FSM.py) (서버 계약 상태 표시 갱신)
  - [teleop_eval_1회_fsm_20260814_165408.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_1회_fsm_20260814_165408.json) (1회 런타임 검증 리포트)
- **세부 변경점**:
  - `LOOK_AT_ORDER_MONITOR`, `LOOK_AT_SERVING_TRAY`, `PICKUP_SERVING_TRAY`는 번호와 `VLM_RESULT` 없이 단계 토큰만 전송한다.
  - 외부 VLM이 읽어 FSM 메모리에 저장한 1~15 번호를 트레이 획득 이후 `serve customer N TASK_STAGE=SEARCH_CUSTOMER`로 주입한다. 번호를 자동 보정하지 않는다.
  - 내부 고객 확인 상태는 게임 FSM에만 남기고 모델 입력에서는 `SEARCH_CUSTOMER`로 투영한다.
  - 트레이 수거 8단계는 기존 `TASK_STAGE + VLM_RESULT` 검증을 유지한다.
  - Python 계약 테스트 10/10, Unity EditMode 테스트 63/63 통과.
  - 실제 1회 실행에서 모니터 응시 입력이 `VLM_RESULT` 없이 서버에 전달되고, VLM이 주문번호 1을 저장했으며, 트레이 획득까지 성공했다. 서빙 결과는 기존 고객 접근/오배식 문제로 실패했으며 계약 분리 실패가 아니다.

### 🕒 [2026-08-14 17:25] - FSM 서빙 스모크 10회 평가

- **사용자 지시 프롬프트 원문**: 일단 스모크 10번돌려서 얼마나 잘하는지 확인해보자
- **변경 목적**: 최종 모델 `TeamMechu/xvla-FSM-final-1110-30k`과 현재 분리된 FSM 계약의 트레이 픽업·고객 접근·서빙 성공률을 10회 반복 측정한다.
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260814_170820.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260814_170820.json) (신규 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (평가 결과 기록)
- **세부 변경점**:
  - 단일 배치로 시드 `900000~900009`를 사용해 총 10회 실행했으며, 10회 총 벽시계 시간은 886.8초였다.
  - 아이템 및 타깃 트레이 획득은 각각 7/10회(70%)였고, 성공한 픽업의 최초 보유 시점은 3.1~8.5초였다.
  - 고객 도달은 2/10회(20%), 최종 서빙 성공은 1/10회(10%), 오배달은 2/10회(20%)였다.
  - 종료 사유는 `success=1`, `timeout=7`, `wrong_serve=2`였으며 평균 고객 최소 거리는 5.13m였다.
  - 평가 종료 후 Unity Play Mode는 정지했고, FSM VLA 서버 헬스체크는 `status=ok`, `device=cuda` 및 분리된 계약 상태를 유지했다.

### 🕒 [2026-08-14 17:44] - 세션 종합 정리 및 현재 보류 지점

- **사용자 지시 프롬프트 원문**: 여기까지하고 정리해서 내 프롬프트.MD에 저장해놔
- **변경 목적**: 이번 세션에서 확정한 서빙 FSM 구조, 모델 계약, 검증 결과 및 현재 병목을 다음 작업에서 재현할 수 있도록 종합 기록한다.
- **수정/추가된 파일**:
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (세션 종합 요약 append)
- **세부 변경점**:
  - **사용 모델**: `TeamMechu/xvla-FSM-final-1110-30k`를 `serve_xvla_FSM.py` 포트 `8766`에서 사용한다.
  - **최종 서빙 흐름**: 테이블 홀 내비게이션으로 배선대 앞 약 3m 핸드오프 지점까지 이동 → `LOOK_AT_ORDER_MONITOR` → 외부 VLM이 모니터의 주문번호를 읽어 `ExternalOrderMemory`에 1~15로 저장 → `LOOK_AT_SERVING_TRAY` → `PICKUP_SERVING_TRAY`에서 실제 트레이를 획득할 때까지 유지 → 저장된 번호를 넣어 `serve customer N TASK_STAGE=SEARCH_CUSTOMER`로 고객을 탐색·서빙한다.
  - **픽셀 입력 계약**: 모니터 보기, 트레이 보기, 트레이 픽업 단계는 `TASK_STAGE`만 모델에 전달하며 `VLM_RESULT`나 고객번호를 전달하지 않는다. 고객번호는 트레이 획득 이후에만 최종 지시문에 주입한다. VLM이 잘못 읽은 번호도 자동 보정하지 않고 그대로 사용한다.
  - **레거시 수거 계약**: 트레이 수거 8단계(`SEARCH_EMPTY_TRAY`부터 `RECHECK_TRAY_STATION`까지)는 기존 `TASK_STAGE + VLM_RESULT` 계약을 유지한다.
  - **검증 결과**: Python 계약 테스트 10/10, Unity EditMode 테스트 63/63 통과. 서버 헬스체크는 `status=ok`, `device=cuda`, `serve: TASK_STAGE-only / collect: TASK_STAGE + VLM_RESULT`였다.
  - **10회 스모크 결과**: 시드 `900000~900009`, 총 886.8초. 타깃 트레이 획득 7/10(70%), 고객 도달 2/10(20%), 최종 서빙 1/10(10%), 오배달 2/10(20%), 타임아웃 7/10, 평균 고객 최소거리 5.13m. 픽업 성공 시 최초 보유 시점은 3.1~8.5초였다.
  - **진단 결론**: 현재 계약 분리와 트레이 픽업은 실제 런타임에서 동작한다. 전체 성공률의 주 병목은 트레이 획득 이후 고객 탐색·접근·오배식 방지이며, 트레이 획득 전 실패는 10회 중 3회였다.
  - **현재 상태**: 이번 세션에서는 추가 소스 수정 없이 평가만 종료했다. Unity Play Mode는 정지했고, VLA 서버는 다음 실험을 위해 실행 상태로 유지했다.
  - **평가 원본**: [teleop_eval_10회_fsm_20260814_170820.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260814_170820.json)

### 🕒 [2026-08-18 10:06] - FSM 트레이 픽업부터 서빙까지 스모크 10회 재평가

- **사용자 지시 프롬프트 원문**: 지금 그럼 스모크 10번 돌려서 트레이 픽업부터 서빙까지 다 해보고 각각 실패 원인도 알려줘
- **변경 목적**: 현재 모델 `TeamMechu/xvla-FSM-final-1110-30k`, 외부 VLM 주문번호 메모리, 홀 전용 NavMesh handoff, 분리된 FSM 계약을 적용한 상태에서 트레이 픽업부터 고객 서빙까지의 실제 성공률과 실행별 실패 원인을 재측정한다.
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260818_094956.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260818_094956.json) (신규 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (평가 결과 기록)
- **세부 변경점**:
  - 시드 `900000~900009`를 사용해 10회를 실행했다. 총 벽시계 시간은 839.7초(약 14.0분)였다.
  - 타깃 트레이 획득은 7/10회(70%), 최종 서빙 성공은 2/10회(20%), 오배달은 1/10회(10%), 타임아웃은 7/10회였다.
  - `reached` 지표의 1.2m 게이트는 0/10으로 집계됐지만, 서빙 성공 2회는 각각 고객 최소거리 1.82m·2.27m에서 성공했다. 따라서 이 지표는 최종 서빙 성공과 동일하지 않다.
  - 900000은 트레이 획득 후 VLM이 `TARGET_UNCLEAR`를 반복했고 `Seat_01_West` 대신 `Customer_SimplePeople_Doctor_Brown`에게 오배달했다.
  - 900001·900002·900003은 배선대 근처 1.90~1.99m까지 접근했지만 상호작용을 17·52·17회 발화하는 동안 아이템을 한 번도 보유하지 못했다. 현재 계측만으로는 3m 픽업 범위 밖인지 중심 레이 조준 실패인지 세부 분리는 불가능하다.
  - 900004·900006·900008·900009는 트레이 획득 후 고객 최소거리가 각각 6.26m·1.98m·2.74m·16.53m에 머물러 고객 탐색·접근·서빙 조건을 충족하지 못하고 타임아웃됐다.
  - 평가 종료 후 Unity Play Mode는 정지했고, FSM 서버 헬스체크는 `status=ok`, `device=cuda`, `serve: TASK_STAGE-only / collect: TASK_STAGE + VLM_RESULT` 상태였다. 이번 평가에서는 소스 코드를 수정하지 않았다.

### 🕒 [2026-08-18 11:21] - 고객 배지 인식을 VLA 소유로 전환

- **사용자 지시 프롬프트 원문**: vla가 고객 배지 번호를 인식하게 하고 싶은데 / 구현해
- **변경 목적**: 고객 배지 번호 판독·고객 탐색·접근·interact를 외부 Qwen VLM의 판정 결과가 아니라 `TeamMechu/xvla-FSM-final-1110-30k`의 시각 입력과 행동 정책이 직접 수행하도록 런타임 계약을 수정한다. 외부 Qwen VLM은 주문 모니터 번호 판독과 기존 트레이 수거 FSM에만 남긴다.
- **수정/추가된 파일**:
  - [TeleopEvalVlmFsmDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) (수정)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (고객 내부 상태의 픽셀 지시 투영 회귀 테스트 추가)
  - [vla-customer-badge-ownership-design.md](file:///C:/mainproject/Docs/superpowers/specs/2026-08-18-vla-customer-badge-ownership-design.md) (설계 명세 신규)
  - [2026-08-18-vla-customer-badge-ownership.md](file:///C:/mainproject/Docs/superpowers/plans/2026-08-18-vla-customer-badge-ownership.md) (구현 계획 신규)
  - [teleop_eval_10회_fsm_20260818_110618.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260818_110618.json) (VLA 전용 고객 단계 10회 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 실제 타깃 트레이를 획득하면 런타임을 `SearchCustomer`로 전환하고, 고객 배지 인식·접근·interact를 VLA에 위임한다.
  - 고객 단계(`SearchCustomer`, `ApproachCustomer`, `Serve`)에서는 `TryRequestServeDecision`을 호출하지 않도록 조기 반환한다. 주문 모니터 번호 판독과 트레이 수거 8단계의 외부 VLM 계약은 유지한다.
  - FSM 내부 고객 확인 상태는 호환성을 위해 유지하되, 모델 입력은 모든 내부 고객 상태에서 `serve customer N TASK_STAGE=SEARCH_CUSTOMER`로 투영하며 `VLM_RESULT`를 붙이지 않는다. 잘못 읽은 주문번호를 자동 보정하지 않는다.
  - Unity 로그에서 외부 VLM 호출은 주문번호 판독으로만 나타났고, 트레이 획득 이후에는 고객 단계 위임 로그만 나타났다. 고객 단계의 Qwen 판정 로그는 발생하지 않았다.
  - 검증: Unity EditMode 69/69 통과, Python FSM 계약 unittest 9/9 통과. `pytest`는 환경에 설치되어 있지 않아 unittest 직접 실행으로 대체했다.
  - VLA 전용 고객 단계 10회 평가(시드 `900000~900009`, 812.9초): 트레이 획득 9/10, 고객 도달 게이트(1.2m) 1/10, 서빙 성공 2/10, 오배달 4/10, 타임아웃 4/10. 종료사유는 `success=2`, `wrong_serve=4`, `timeout=4`였다. 트레이 획득 이후 고객 탐색·접근 정책의 성능은 낮게 관측되었으며, 이는 외부 VLM 제거 계약이 적용된 상태의 기준선 평가 결과다.
  - 평가 후 Unity Play Mode는 정지했고, FSM 서버 헬스체크는 `status=ok`, `device=cuda`, `serve: TASK_STAGE-only / collect: TASK_STAGE + VLM_RESULT`였다.

### 🕒 [2026-08-18 11:48] - 고객 4m NavMesh 핸드오프 추가

- **사용자 지시 프롬프트 원문**: 그럼 내비메쉬로 고객 근처 4m까지 가게 해주고 그 뒤에는 vla가 직접하게 해보자
- **변경 목적**: 트레이 픽업 이후 VLA가 홀 전체를 탐색하는 부담을 줄이고, 홀 전용 NavMesh가 타깃 고객 좌석의 배선대 방향 4m 핸드오프 지점까지 이동한 뒤 VLA가 고객 배지 확인·최종 접근·interact를 직접 수행하게 한다.
- **수정/추가된 파일**:
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (고객 핸드오프 경로 추가)
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (트레이 획득 시 NavMesh 전환 및 VLA 행동 잠금/해제)
  - [teleop_eval_1회_fsm_20260818_114735.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_1회_fsm_20260818_114735.json) (신규 런타임 검증 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 고객 좌석과 배식대 방향으로 계산한 4m 후보 지점을 홀 NavMesh에 스냅하고, 기존 경로 추종 로직을 공통화해 고객 핸드오프에도 재사용한다.
  - 타깃 트레이를 실제로 든 프레임에서만 `VlaInferenceClient.ActionsSuspended`를 켜고 고객 핸드오프 NavMesh를 실행한다. 도착 후 잠금을 해제해 VLA가 같은 `serve customer N TASK_STAGE=SEARCH_CUSTOMER` 지시로 배지 인식·최종 서빙을 이어간다.
  - FSM 평가에서 고객 NavMesh 보조기가 연결되지 않으면 조용히 VLA 전체 이동으로 폴백하지 않고 명시적으로 설정 실패 처리한다.
  - Unity EditMode 전체 테스트 69/69 통과.
  - 1회 런타임 검증: 고객 핸드오프 로그에서 `distance=4.0m`, NavMesh 도착 오차 `0.29m` 확인. 이후 VLA가 최종 interact를 수행해 `success`로 종료했고, 타깃 트레이 보유 발화 1회·최소 고객 거리 1.25m였다.
  - 검증 후 Unity Play Mode는 정지했고, FSM 서버 헬스체크는 `status=ok`, `device=cuda`였다.

### 🕒 [2026-08-18 12:08] - 고객 4m NavMesh 핸드오프 FSM 스모크 10회

- **사용자 지시 프롬프트 원문**: 10번 돌려보자
- **변경 목적**: 고객 4m NavMesh 핸드오프를 적용한 `TeamMechu/xvla-FSM-final-1110-30k` FSM 평가에서 트레이 픽업·고객 핸드오프·VLA 직접 서빙의 반복 성능을 확인한다.
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260818_115216.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260818_115216.json) (신규 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 시드 `900000~900009`, 총 벽시계 시간 912.6초(약 15.2분)로 10회를 실행했다.
  - 성공 1/10, 타임아웃 9/10, 오배달 0회였다. 아이템 및 타깃 트레이 획득은 1/10이었다.
  - 유일한 픽업 성공 회차에서 고객 NavMesh 핸드오프 시작 거리 `4.0m`와 도착 오차 `0.32m`를 확인했고, 이후 VLA가 직접 서빙해 성공했다.
  - 나머지 9회는 배선대 최근접 2.66~3.17m까지 접근했지만 트레이 획득 전 상호작용 0회로 타임아웃됐다. 따라서 이번 배치는 고객 NavMesh 핸드오프 성능보다 트레이 픽업 분산을 측정한 결과이며, 고객 단계 표본은 1회뿐이다.
  - 평가 종료 후 Unity Play Mode는 정지했고, FSM 서버 헬스체크는 `status=ok`, `device=cuda`, `serve: TASK_STAGE-only / collect: TASK_STAGE + VLM_RESULT`였다.

### 🕒 [2026-08-18 15:06] - 고객 배지 초기 중앙 정렬 계약 보정 및 FSM 스모크 10회

- **사용자의 지시 프롬프트 원문**: 수정해서 스모크 10번 돌려보자
- **변경 목적**: 고객 4m NavMesh 핸드오프 직후 VLA가 고객 배지를 읽기 전에 화면을 한 번 중앙 정렬하고, 정렬이 끝난 뒤에만 VLA의 이동·시선·interact 제어를 재개하는 최종 계약을 검증한다.
- **수정/추가된 파일**:
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (고객 배지 1회 중앙 정렬 API 및 방어적 실패 처리)
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (4m 핸드오프 후 정렬 완료까지 `ActionsSuspended` 유지)
  - [FinalFsmRehearsalDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/FinalFsmRehearsalDriver.cs) (현재 VLM 주문번호 응답 타입 API 호환성 수정)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (고객 배지 VLA 소유권 및 초기 정렬 실패 안전성 계약 테스트)
  - [teleop_eval_10회_fsm_20260818_145034.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260818_145034.json) (최종 코드 기준 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 고객 핸드오프 NavMesh 거리 4.0m는 유지하고, 타깃 트레이를 실제로 든 순간 `ActionsSuspended=true`로 전환한다.
  - 4m 도착 후 고객의 실제 배지 월드 좌표를 이용해 카메라 yaw/pitch를 한 번 중앙 정렬하고, 이 정렬이 끝난 뒤에만 `ActionsSuspended=false`로 전환한다. 번호 판독과 최종 접근·서빙은 계속 VLA가 담당하며 번호를 VLA 입력에 주입하지 않는다.
  - Unity 컴파일은 오류 없이 완료됐다. 재컴파일 직후 한 차례 `OrderManager.Instance`가 null인 무효 배치가 발생해 Play Mode를 완전히 재시작한 뒤 최종 배치를 실행했다.
  - 최종 시드 `900000~900009` 10회, 벽시계 859.4초(약 14.3분): 성공 2/10, 도달 4/10, 서빙 성공 2/10, 오배달 1/10, 타임아웃 7/10, 타깃 트레이 획득 8/10.
  - 고객 4m 핸드오프 로그 8회와 `FSM 고객 배지 초기 중앙 정렬 1회 완료 — 이후 제어권은 VLA` 로그 8회를 확인해, 고객 단계에 진입한 모든 회차에서 초기 정렬이 정확히 1회 실행된 것을 검증했다.
  - 실패 원인은 트레이 미획득 2회, 트레이 획득 후 고객 미도달/타임아웃 3회, 고객 도달 후 서빙 타임아웃 1회, 오배달 1회였다. 평가 후 Unity Play Mode는 정지했고, FSM 서버 헬스체크는 `status=ok`, `device=cuda`였다.

### 🕒 [2026-08-18 15:34] - 고객 인터랙션 거리 게이트 및 홀 직사각형 NavMesh 적용

- **사용자의 지시 프롬프트 원문**: 고객과 1.2m보다 멀면이 아니라 2~3m 정도로 하자 / 그리고 지금 내비메쉬 경로가 식당 밖에도 되어 있는데 이거 홀만 구역으로 지정해주고 자꾸 뭔가 테이블에 끼는거 같은데 테이블쪽 구역을 지금처럼 살짝 십자가? 같은 모양이 아니라 그냥 직사각형으로 해줘 / 구현해
- **변경 목적**: 고객 앞 최종 접근 중 1.2m에 묶인 기존 인터랙션 조건을 2.5m로 완화하되, 그보다 먼 거리의 오발화는 차단한다. 동시에 씬의 전체 물리 콜라이더를 수집하던 런타임 NavMesh를 홀 직사각형과 테이블별 직사각형 차단 영역으로 제한해 식당 외부 이탈과 테이블 끼임을 줄인다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (고객 interact 2.5m 게이트 및 종료 시 잠금 해제 추가)
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (홀 바닥 프록시·6개 직사각형 테이블 차단 영역으로 NavMesh 수집 방식 변경)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (2.5m 경계값 회귀 테스트 추가)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 고객 핸드오프 NavMesh 도착 이후 수평 거리가 2.5m보다 크면 `VlaInferenceClient.InteractionsSuspended`만 켜고, VLA의 이동·회전·pitch는 계속 적용한다. 2.5m 경계값은 허용하고 2.5001m는 차단하는 정적 메서드와 회귀 테스트를 추가했다.
  - `NavMeshSurface`의 수집 대상을 `Children`으로 바꾸고, x=2.5~27.5·z=2.0~13.0의 홀 바닥 프록시만 입력으로 사용한다. 주방·식당 외부의 기존 Default 레이어 바닥 콜라이더는 베이크 입력에서 제외된다.
  - `Table_01`~`Table_06`에 `Not Walkable` 직사각형 `NavMeshModifierVolume`을 각각 생성하고, 테이블 콜라이더 기준 1.1m 여유를 둬 의자까지 포함하는 차단 영역으로 만들었다.
  - 검증: Unity 컴파일 오류·경고 0건, FSM EditMode 테스트 16/16 통과. 임시 런타임 베이크에서 바닥 프록시 1개·차단 영역 6개, 테이블 중앙 샘플 차단, 테이블 사이 통로 통과, 홀 외부 샘플 차단을 확인했다. 검증용 오브젝트와 NavMesh 데이터는 확인 후 제거했으며 씬은 저장하지 않았다.

### 🕒 [2026-08-18 15:52] - VLA 고객 단계 1.2m 인터랙션 게이트 및 관측 안정화

- **사용자의 지시 프롬프트 원문**: 재학습 없이 VLA 주도권을 유지하려면 ... 고객과 1.2m보다 멀면 interact 무시 ... 배지 정렬 직후 0.5~1초 정도만 이동·interact를 막고 ... 우선 4m는 유지 ... 이것도 하자
- **변경 목적**: 고객 선택·번호 판독·이동 방향은 VLA에 계속 맡기고, 고객 단계의 원거리 interact만 1.2m 기준으로 제한한다. 배지 초기 정렬 직후에는 짧은 관측 안정화 구간을 둬 정렬 순간의 불안정한 행동 청크가 실행되지 않게 한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (1.2m interact 게이트 및 0.75초 안정화 구간 추가)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (1.2m 경계값·안정화 시간 계약 테스트 갱신/추가)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 4m NavMesh 핸드오프와 고객 배지 1회 중앙 정렬은 유지한다. 고객 단계에서 1.2m보다 멀면 `InteractionsSuspended`만 켜며, VLA의 이동·회전·pitch 액션은 계속 전달한다.
  - 배지 정렬 직후 `ActionsSuspended=true`와 `InteractionsSuspended=true`를 0.75초 유지한다. 안정화가 끝나면 카메라를 다시 조정하지 않고 VLA 제어를 재개한다.
  - 1.2m 경계 및 1.2001m 차단, 안정화 시간 0.5~1초 계약을 테스트했다. FSM EditMode 테스트 17/17 통과, 컴파일 직후 Unity 콘솔 오류 0건을 확인했다.

### 🕒 [2026-08-18 16:14] - 홀 전체 NavMesh 및 소형 직사각형 테이블 차단영역 보정

- **사용자 지시 프롬프트 원문**: 지금 내비메쉬 구역이 이상하게 잘렸네 홀 전체가 다 되게 해주고 직사각형 크기도 좀 줄여봐 지금 너무 커서 어색하네 테이블이랑 의자를 포함한 크기보다 약간 더 크게해서 수정해
- **변경 목적**: 시각적으로 잘려 보이던 홀 NavMesh 범위를 식당 홀 전체로 확장하고, 테이블 주변의 과도하게 큰 차단영역을 테이블과 의자를 포함하는 최소 직사각형으로 줄여 경로 끼임과 불필요한 통로 차단을 완화한다. 첨부 이미지는 씬 상태를 확인하기 위한 시각적 참고로만 사용했다.
- **수정/추가된 파일**:
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (홀 범위 및 테이블 차단영역 수정)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (테이블·의자 포함 차단영역 회귀 테스트 추가)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - NavMesh 바닥 프록시 범위를 홀 전체에 해당하는 `x=0.5~29.5, z=0.5~13.8`로 조정해 외부와 주방 영역을 계속 제외한다.
  - 기존 고정 1.1m 확장 대신 각 테이블에 인접한 좌석 위치와 테이블 콜라이더를 합집합한 뒤 0.15m 여유만 추가한다. 좌석 footprint는 `1.10m × 0.93m`로 반영하고 차단 높이는 `2.1m`로 유지한다.
  - 6개 테이블 모두 `4.20m × 2.13m` 직사각형 차단영역으로 생성되는 것을 확인했다.
  - 검증: Unity 컴파일 오류·경고 0건, 신규 차단영역 단위 테스트 1/1 통과, FSM EditMode 테스트 18/18 통과. 임시 런타임 베이크에서 홀 내부·홀 가장자리·테이블 사이 통로는 NavMesh로 판정되고, 주방 방향 외부·테이블 중앙은 차단되는 것을 확인했다. 검증용 오브젝트와 NavMesh 데이터는 제거했으며 씬은 저장하지 않았다.

### 🕒 [2026-08-18 16:21] - 홀 전체 NavMesh 수정본 FSM 1회 평가

- **사용자 지시 프롬프트 원문**: 이걸로 일단 테스트 1회만 돌려봐
- **변경 목적**: 홀 전체 NavMesh와 테이블·의자 기준 소형 직사각형 차단영역을 적용한 상태에서 `TeamMechu/xvla-FSM-final-1110-30k` FSM 평가를 1회 실행해 트레이 픽업부터 서빙까지의 실제 동작을 확인한다.
- **수정/추가된 파일**:
  - [teleop_eval_1회_fsm_20260818_161854.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_1회_fsm_20260818_161854.json) (1회 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 시드 `900000`, `serve_xvla_FSM.py` 8766 포트, 새 홀 NavMesh 범위 `x[0.5..29.5] z[0.5..13.8]`, 테이블 차단영역 6개 조건으로 실행했다.
  - 주문 모니터 초기 정렬과 VLM 번호 판독은 성공했다. VLM은 주문번호 `1`을 confidence `0.95`로 읽어 외부 메모리에 저장했다.
  - NavMesh는 배식대 3m 스테이징 지점까지 오차 `0.35m`로 접근했다. 그러나 트레이 픽업 지점에서 최종 거리 `1.79m`까지 접근한 뒤 17회 interact가 모두 `reason=not_found`로 실패해 트레이를 보유하지 못했다.
  - 결과: 도달 `0/1`, 서빙 `0/1`, 오배달 `0/1`, 아이템 획득 `0/1`, 타깃 트레이 획득 `0/1`, 종료사유 `timeout 1회`, 총 평가시간 `94.7초`(롤아웃 제한 60초). Play Mode는 정지했고 씬은 저장하지 않았다.

### 🕒 [2026-08-18 16:51] - 홀 전체 NavMesh 수정본 FSM 10회 평가

- **사용자 지시 프롬프트 원문**: 10번 돌려보자
- **변경 목적**: 홀 전체 NavMesh와 테이블·의자 기준 소형 직사각형 차단영역을 적용한 상태에서 `TeamMechu/xvla-FSM-final-1110-30k` FSM 평가를 10회 실행해 트레이 픽업·고객 접근·서빙 성공률을 정량 확인한다.
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260818_163324.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260818_163324.json) (10회 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 시드 `900000~900009`, VLA FSM 서버 `8766` 포트, 홀 NavMesh 범위 `x[0.5..29.5] z[0.5..13.8]`, 테이블 차단영역 6개 조건으로 10회 실행했다. 총 벽시계 시간은 `15.6분`이다.
  - 트레이 획득은 `8/10(80%)`, 고객 1.2m 도달은 `5/10(50%)`, 최종 서빙 성공은 `1/10(10%)`, 오배달은 `0/10`이었다. 종료사유는 `timeout 9회`, `success 1회`였다.
  - 배식대 최근접 거리는 전체 회차에서 `1.12~2.86m` 범위였다. NavMesh가 홀 외부로 이탈하거나 테이블 차단영역 때문에 평가 전체가 중단된 양상은 없었다.
  - 트레이 미획득 2회와 트레이 획득 후 고객 최종 접근·배지 확인·interact 단계의 타임아웃 7회가 관찰됐다. 현재 실패의 중심은 홀 경로보다 VLA의 트레이 타깃 미세 접근 및 고객 최종 서빙 동작이다.
  - Unity Play Mode는 평가 후 정지했고 씬은 저장하지 않았다. 콘솔에는 치명적 오류는 없었으며, 트레이 미보유 상태 전이와 슬롯 부족 관련 경고만 확인됐다.

### 🕒 [2026-08-18 16:58] - FSM 픽업·서빙 단계별 타임아웃 및 10초 청크 계측

- **사용자 지시 프롬프트 원문**: 일단 그렇게 해보고 안되면 각 10초마다 목표를 화면 중앙에 1회만 고정 후 vla가 진행 이걸로 해보자
- **변경 목적**: 기존 픽업부터 서빙까지 단일 60초 타임아웃을 픽업 30초와 서빙 30초로 분리하고, 각 단계를 10초 청크 3개로 관찰한다. 1차에서는 청크 경계마다 VLA를 재시작하거나 목표를 코드로 재정렬하지 않고 연속 제어를 유지한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (단계별 타이머·청크 계측 추가, 기존 단일 타임아웃 제거)
  - [TeleopEvalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalBatch.cs) (롤아웃 벽시계 상한 Tooltip 갱신)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (30/30초 및 10초 청크 계약 테스트 추가)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 픽업 타이머는 추론 시작 시점부터 시작하고, 타깃 `ServingTray`를 실제로 든 순간 서빙 타이머를 0초로 재시작한다. 픽업 30초 초과 시 서빙 단계로 전이하지 않는다.
  - 각 단계에 `10초 × 3청크` 계약을 추가하고 `1/3`, `2/3`, `3/3` 진행·종료 로그와 단계별 타임아웃 상세를 남긴다. 기존 리포트 호환을 위해 `terminationReason=timeout`은 유지한다.
  - 청크 경계에서는 VLA 추론 세션, FSM 단계, 현재 위치·카메라를 초기화하지 않는다. 즉 1차 실험은 VLA의 연속 제어 성능을 측정하며, 성능이 부족할 때 후속으로 청크 시작 시 목표 1회 중앙 정렬을 추가한다.
  - 검증: Unity 컴파일 완료, `FirstPersonFSMTaskStateMachineTests` EditMode 테스트 `24/24` 통과, 테스트 후 Play Mode가 아닌 편집 모드 상태를 확인했다. 이번 변경 후 스모크 평가는 아직 실행하지 않았다.

### 🕒 [2026-08-18 17:13] - 단계별 타임아웃 적용 FSM 스모크 10회

- **사용자 지시 프롬프트 원문**: 스모크 10번 돌려봐
- **변경 목적**: 픽업 30초·서빙 30초 및 각 단계 10초 청크 3회 계측을 적용한 상태에서 `TeamMechu/xvla-FSM-final-1110-30k` FSM 스모크 10회를 실행해 단계별 타임아웃 분포와 최종 서빙 성능을 확인한다.
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260818_170042.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260818_170042.json) (10회 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 시드 `900000~900009`, FSM 서버 `8766` 포트로 총 `703.3초(11.7분)` 실행했다. 홀 NavMesh의 배식대 최근접 거리는 `1.12~2.93m` 범위였다.
  - 타깃 트레이 획득은 `9/10(90%)`, 고객 1.2m 도달은 `2/10(20%)`, 최종 서빙 성공은 `0/10`, 오배달은 `0/10`이었다. 종료사유는 전체 `timeout 10회`이며, 픽업 단계 타임아웃 `1회`, 서빙 단계 타임아웃 `9회`로 분리됐다.
  - 9회는 픽업 후 서빙 단계에 진입했고 모두 `서빙 단계 타임아웃 — 30초/3청크, 마지막 청크 3/3`으로 종료됐다. 1회는 타깃 트레이를 들지 못해 `픽업 단계 타임아웃 — 30초/3청크, 마지막 청크 3/3`으로 종료됐다.
  - 1차 방식은 VLA 세션·FSM·카메라를 청크마다 리셋하지 않고 연속 제어를 유지했다. 결과상 픽업 분리는 정상적으로 작동했지만 고객 최종 접근·interact·서빙 성공은 발생하지 않아, 다음 실험에서는 사용자 승인대로 각 10초 청크 시작 시 목표 1회 중앙 정렬을 검토할 근거가 확보됐다.
  - 평가 후 Unity Play Mode는 정지했고 씬은 저장하지 않았다. 치명적 컴파일·런타임 오류는 없었고, 단계 타임아웃·트레이 미보유·배식 슬롯 부족 관련 경고만 확인됐다.

### 🕒 [2026-08-18 17:35] - 10초 청크별 목표 중앙 정렬 적용 FSM 스모크 10회

- **사용자의 지시 프롬프트 원문**: 그렇게 해서 한번 다시 10번만 돌려보자
- **변경 목적**: 픽업·서빙 각 30초 단계를 10초 청크 3개로 유지하면서, 첫 청크는 기존 FSM 초기 정렬을 사용하고 청크 2·3 시작 시 목표를 한 번 중앙 정렬한 뒤 VLA가 연속 제어하도록 수정한 상태의 실제 성능을 측정한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (청크 2·3 시작 시 트레이·배지 1회 정렬 및 0.75초 안정화)
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (반복 호출 가능한 중앙 정렬 로그 의미 보정)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (청크별 정렬 계약 테스트 추가)
  - [teleop_eval_10회_fsm_20260818_172251.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260818_172251.json) (10회 평가 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 픽업·서빙 청크 1은 기존 FSM 초기 정렬을 사용하고, 청크 2·3 시작 시에만 각각 서빙 트레이 또는 고객 배지를 화면 중앙에 1회 정렬한다. 정렬 중에는 이동·interact를 0.75초 차단한 뒤 VLA 제어를 재개한다.
  - Unity EditMode 계약 테스트는 `29/29` 통과했다. 10회 평가는 시드 `900000~900009`, FSM 서버 `8766` 포트로 `713.2초(11.9분)` 실행했다.
  - 트레이 획득 `10/10(100%)`, 고객 1.2m 도달 `4/10(40%)`, 최종 서빙 `0/10(0%)`, 오배달 `0/10`이었다. 종료사유는 `timeout 10회`이며 전부 서빙 단계 `30초/3청크` 타임아웃이었다.
  - 평균 고객 최소거리는 `1.36m`였다. 최소거리 `0.73~0.90m`까지 접근한 회차도 서빙 완료로 이어지지 않았고, 원거리 interact는 1.2m 인터록으로 차단됐다. 즉 중앙 정렬은 정상 적용됐지만 고객 최종 이동·interact·서빙 성능은 개선되지 않았다.
  - 콘솔 치명적 오류는 없었고, 서빙 타임아웃·초기 트레이 미보유·배식 슬롯 부족·트레이 아이템 겹침 경고가 확인됐다. 평가 후 Play Mode는 정지했고 씬은 저장하지 않았다.

### 🕒 [2026-08-18 17:42] - ServeMode VLA-FSM 전체 파이프라인 발표 문서 작성

- **사용자의 지시 프롬프트 원문**: 일단 지금까지 한 서빙부터 픽업까지의 전체 구조 파이프라인을 설명하는 md 파일 작성해줘 이 작업에 대해 발표하는 팀원이 이해할 수 있어야 하니까 가독성 좋고 이해하기 쉽게 작성해줘
- **변경 목적**: 현재 구현된 주문 번호 판독, 외부 메모리 저장, 트레이 픽업, 고객 핸드오프, VLA 최종 서빙, 평가 판정의 전체 흐름을 발표자가 이해하기 쉬운 하나의 문서로 정리한다.
- **수정/추가된 파일**:
  - [ServeModeVlaFsmPipeline.md](file:///C:/mainproject/Docs/ServeModeVlaFsmPipeline.md) (신규 발표용 파이프라인 문서)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - Mermaid 전체 흐름도와 제어권 분배 표를 추가해 NavMesh·외부 VLM·VLA·Unity 게임 판정의 책임 경계를 시각화했다.
  - FSM 4단계별 실제 지시문, `ExternalOrderMemory` 저장 시점, 트레이 획득 조건, 고객 4m 핸드오프, 1.2m interact 인터록, 30초/10초×3 청크 타임아웃을 설명했다.
  - 컴포넌트 역할, 성공·오배달·도달 판정 기준, 최근 10회 스모크 결과, 발표용 1분 설명과 관련 소스 링크를 포함했다.

### 🕒 [2026-08-18 17:45] - 2026-08-18 데일리 스크럼 문서 작성

- **사용자의 지시 프롬프트 원문**: 오늘 작업한거 데일리 스크럼으로 작성해줘
- **변경 목적**: 오늘 수행한 VLA 고객 단계 분리, 홀 전용 NavMesh, 픽업·서빙 타임아웃, 청크별 중앙 정렬, 스모크 평가 결과와 다음 작업을 팀 공유용 데일리 스크럼으로 정리한다.
- **수정/추가된 파일**:
  - [DailyScrum_2026-08-18.md](file:///C:/mainproject/Docs/DailyScrum_2026-08-18.md) (신규 데일리 스크럼 문서)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 오늘 완료한 구현을 고객 VLA 소유권, NavMesh 핸드오프, 관측 안정화, 단계별 판정으로 나눠 기록했다.
  - 최종 스모크 결과 `픽업 10/10`, `고객 1.2m 도달 4/10`, `서빙 0/10`, `오배달 0/10`, `서빙 타임아웃 10회`를 요약했다.
  - 현재 고객 최종 접근·interact 병목과 다음 비교 실험·데이터 분포 점검 항목을 명시했다.

### 🕒 [2026-08-19 09:23] - 새 채팅 작업 재개용 인수인계 프롬프트 작성

- **사용자의 지시 프롬프트 원문**: 새 채팅에서 작업하게 지금한거 이어서 할 수 있게 프롬프트 작성해 / 생성해
- **변경 목적**: 새 채팅의 에이전트가 기존 FSM·VLA·NavMesh 구현과 최신 평가 결과를 반복 확인하지 않고, 고객 최종 서빙 병목 분석부터 바로 이어서 작업할 수 있도록 실행 가능한 인수인계 프롬프트를 제공한다.
- **수정/추가된 파일**:
  - [ContinuationPrompt_2026-08-19.md](file:///C:/mainproject/Docs/ContinuationPrompt_2026-08-19.md) (신규 새 채팅 인수인계 프롬프트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 프로젝트 경로·Unity 씬·VLA 서버·모델 체크포인트와 현재 FSM 4단계 계약을 정리했다.
  - 3m/4m NavMesh 핸드오프, 현재 실제 1.2m interact 게이트, 0.75초 안정화, 30초×2 단계 타임아웃, 10초×3 청크 중앙 정렬 값을 명시했다.
  - 최신 스모크 `픽업 10/10`, `고객 도달 4/10`, `서빙 0/10`과 고객 단계의 다음 분석 순서를 포함했다.
  - 새 채팅에서 AGENTS.md·소스·리포트·서버 상태를 먼저 확인하고, 자동 수정·10회 평가를 하지 않도록 작업 절차와 승인 규칙을 추가했다.

### 🕒 [2026-08-19 11:18] - 고객 interact 거리 제한 제거

- **사용자 지시 프롬프트 원문**: 그럼 interect 발화 거리 제한을 그냥 없애봐
- **변경 목적**: 고객 핸드오프 이후 VLA의 interact 발화를 2m 거리 조건으로 차단하지 않고, 거리 제한 자체가 서빙 실패 원인인지 분리한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (고객 interact 거리 인터록 제거)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (거리 무관 허용 계약 테스트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 고객 단계의 `2m` 최대 거리 상수와 거리 기반 차단을 제거하고, NavMesh 이동·카메라 정렬·0.75초 안정화 구간의 행동 잠금은 유지했다.
  - 안정화 종료 후에는 고객과의 거리에 관계없이 `InteractionsSuspended=false`로 전환하도록 제어 흐름을 단순화했다.
  - TDD RED에서 `2.0001m` 허용 기대가 실패하는 것을 확인한 뒤 구현했으며, Unity EditMode `AI.Teleop.Tests`는 `89/89` 통과했다.
  - 1회 진단 메뉴는 기존 `FinalFsmRehearsal` 런처 시그니처 불일치로 실행되지 않아, 해당 오류는 별도 수정하지 않았다.

### 🕒 [2026-08-19 11:32] - interact 거리 제한 제거 후 FSM 스모크 10회

- **사용자의 지시 프롬프트 원문**: 일단 이걸로 10회 스모크 다시 돌려봐
- **변경 목적**: 고객 interact 발화 거리 제한을 제거한 현재 빌드에서 동일한 FSM 평가 시드를 10회 재실행해 발화 허용 여부와 서빙 성공률 변화를 확인한다.
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260819_112155.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260819_112155.json) (신규 실행 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 시드 `900000~900009`로 10회 FSM 스모크를 실행했고, 약 9.8분 후 완료했다.
  - 타깃 트레이 획득 `10/10`, 고객 1.2m 도달 `6/10`, 서빙 성공 `3/10`, 오배달 `1/10`으로 집계됐다.
  - 상호작용 시도와 타깃 트레이 보유 상태의 발화가 모두 `10/10`이었으며, 발화 최근접 거리가 `15.23m`, `16.82m`인 회차도 있어 거리 인터록 제거가 런타임에 반영된 것을 확인했다.
  - 종료 사유는 성공 3회, 서빙 타임아웃 6회, 오배달 1회였다. 평가 후 Play Mode는 종료했고 FSM 서버 `/health`는 CUDA·HTTP 200 정상 상태였다.

### 🕒 [2026-08-19 11:43] - 고객 NavMesh 핸드오프 2m 조정

- **사용자의 지시 프롬프트 원문**: 일단 그걸로 진행해봐
- **변경 목적**: 실제 게임 서빙 반경 2.5m보다 바깥인 기존 고객 NavMesh 핸드오프 3m를 2m로 낮춰, VLA가 유효한 서빙 상호작용 범위 안에서 최종 조준·interact를 수행하게 한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (고객 핸드오프 상수 및 진단 문구 수정)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (2m 핸드오프 계약 테스트 추가 및 테스트명 정리)
  - [teleop_eval_1회_fsm_20260819_114139.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_1회_fsm_20260819_114139.json) (1회 런타임 진단 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - TDD RED에서 기존 `3.0m` 값이 기대 `2.0m`와 불일치하는 것을 확인한 뒤 `CUSTOMER_NAVMESH_HANDOFF_DISTANCE_METERS`를 `2.0f`로 변경했다.
  - 2m 핸드오프 로그를 실제 런타임에서 확인했고, 시드 `900000`은 타깃 트레이 획득·타깃 보유 interact·서빙 완료까지 성공했다.
  - 1회 진단 결과 `서빙 성공 1/1`, 오배달 `0/1`, 발화 최근접 `1.49m`였으며, 평가 후 Play Mode를 종료했다.
- Unity EditMode `AI.Teleop.Tests`는 최종 `90/90` 통과했고, FSM 서버 `/health`는 CUDA·HTTP 200 정상 상태였다.

### 🕒 [2026-08-19 11:58] - 고객 NavMesh 핸드오프 2m 기준 FSM 스모크 10회 재실행

- **사용자 지시 프롬프트 원문**: 돌려
- **변경 목적**: 고객 NavMesh 핸드오프를 2m로 낮춘 현재 빌드에서 FSM 스모크 10회를 실행해 서빙 성공률과 잔여 실패 지점을 검증한다.
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260819_114643.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260819_114643.json) (신규 실행 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 시드 `900000~900009`로 10회를 완료했다.
  - 고객 도달 `5/10`, 서빙 성공 `4/10`, 오배달 `0/10`으로 집계됐다.
  - 종료 사유는 성공 4회, 타임아웃 6회이며, 픽업 단계 타임아웃 1회와 서빙 단계 타임아웃 5회였다.
  - 서빙 실패 회차에서도 타깃 트레이는 획득했지만, 실제 발화 거리가 `3.86m~6.78m`로 2m 핸드오프 이후 유효 범위를 벗어난 경우가 확인됐다. 2m 안쪽에서 발화한 회차는 서빙에 성공했다.
  - 평가 후 Play Mode를 종료했고, 에디터 텔레메트리 상태를 정상 확인했다.

### 🕒 [2026-08-19 13:23] - 실제 서빙 반경 2.5m interact 게이트 적용 및 FSM 스모크 10회

- **사용자의 지시 프롬프트 원문**: 일단 그럼 해보자
- **변경 목적**: 고객 핸드오프 이후 이동은 계속 허용하되, 실제 게임의 서빙 반경 2.5m 밖에서 발생한 고객 interact를 서빙 성공으로 처리하지 않도록 서빙 전용 거리 게이트를 적용하고 동일 시드 10회로 검증한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (서빙 interact 거리 게이트 및 실행 순서 보정)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (2.5m 게이트·실행 순서 계약 테스트)
  - [teleop_eval_10회_fsm_20260819_131202.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260819_131202.json) (10회 검증 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 거리 계약을 `0m 이상 && 2.5m 이하`로 고정하고, 거리 밖에서는 고객 interact를 일시 중단해 실제 `ServingTray._serveRange`와 동일한 반경을 사용하도록 했다.
  - VLA 클라이언트의 `Update()`가 코루틴보다 먼저 실행되는 프레임 순서를 고려해 `TeleopEvalRunner`를 `DefaultExecutionOrder(-100)`으로 배치하고, 매 프레임 게이트를 선갱신하도록 수정했다.
  - TDD RED에서 거리 계약 실패를 확인한 뒤 구현했으며, Unity EditMode `AI.Teleop.Tests`는 `91/91` 통과했다.
  - 시드 `900000~900009` 스모크 결과는 고객 도달 `5/10`, 서빙 성공 `4/10`, 오배달 `0/10`, 종료사유 성공 `4`·타임아웃 `6`이었다. 성공 4건의 최종 발화 거리는 모두 `2.5m` 이내였고, 서빙 실패 5건은 `4.73~9.28m`에서 트레이를 든 단일 발화 후 재접근하지 않아 타임아웃됐다.
  - 픽업 단계 타임아웃은 `1/10`으로 별도 발생했으며, 평가 후 Play Mode를 종료하고 FSM 서버 `/health`의 CUDA·HTTP 정상 상태를 확인했다.

### 🕒 [2026-08-19 13:41] - 차단 중 interact 상승 에지 재생성 보정 및 FSM 스모크 10회

- **사용자의 지시 프롬프트 원문**: 해보자
- **변경 목적**: 고객 서빙 반경 밖의 첫 interact 이후 `_prevInteractFiring` 상태가 유지되어, 고객 근처에서 동일한 interact 입력이 재발화되지 않는 문제를 보정하고 실제 재시도 효과를 검증한다.
- **수정/추가된 파일**:
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (interact 에지 기억 정책 보정)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (차단 중 에지 재생성 계약 테스트)
  - [teleop_eval_10회_fsm_20260819_132926.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260819_132926.json) (10회 검증 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - `InteractionsSuspended=true`인 프레임에는 `_prevInteractFiring`을 기억하지 않고, 게이트 해제 후 현재 입력을 새 상승 에지로 인식하도록 `ShouldLatchInteractFiring` 정책을 추가했다.
  - 구현 전 신규 계약 테스트는 메서드 부재로 `4개 실패(RED)`했고, 구현 후 Unity EditMode `AI.Teleop.Tests`는 `95/95 통과`했다.
  - 동일 시드 10회 결과는 고객 도달 `8/10`, 서빙 성공 `3/10`, 오배달 `0/10`, 타깃 트레이 획득 `9/10`이었다. 1·2·10회는 원거리 첫 발화 뒤 각각 `1.02m`, `0.98m`, `2.22m`에서 재발화해 성공했고, 4회는 `0.80m` 재발화까지 갔지만 서빙 판정에 실패했다.
  - 기준 리포트의 서빙 `4/10`보다 이번 집계는 `3/10`으로 개선되지 않았다. 따라서 interact 에지 재생성은 재발화 자체는 해결했지만, 근거리 에임·주문 일치·재시도 유도까지 보장하지는 않는다는 결론이다.
  - 평가 후 Play Mode를 종료했고 FSM 서버 `/health`의 CUDA·HTTP 정상 상태를 확인했다.

### 🕒 [2026-08-19 13:59] - 서빙 반경 재진입 고객 중앙 정렬 및 FSM 스모크 10회

- **사용자의 지시 프롬프트 원문**: 해보자
- **변경 목적**: 고객이 실제 서빙 반경 안으로 재진입했는데도 이동 중 카메라가 틀어져 `no_customer`가 발생하는 회차를 줄이기 위해, 반경 재진입 순간 고객 중앙 정렬과 관측 안정화를 수행한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (반경 재진입 정렬·안정화 상태 머신)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (재진입 중앙 정렬 1회 계약 테스트)
  - [teleop_eval_10회_fsm_20260819_134756.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260819_134756.json) (10회 검증 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 반경 밖으로 나가면 고객 조준 상태를 초기화하고, `2.5m` 안으로 재진입할 때 `AlignCustomerBadgeForFsm`을 1회 호출하도록 했다.
  - 중앙 정렬 후 `0.75초` 동안 `ActionsSuspended`·`InteractionsSuspended`를 함께 유지한 뒤 최신 VLA 행동과 interact를 재개하도록 제어 흐름을 보강했다.
  - TDD RED에서 신규 계약 테스트 `4개 실패`를 확인한 뒤 구현했으며, Unity EditMode `AI.Teleop.Tests`는 `99/99 통과`했다.
  - 스모크 10회 결과는 도달 `5/10`, 서빙 성공 `3/10`, 오배달 `0/10`, 타깃 트레이 획득 `6/10`, 픽업 타임아웃 `4회`, 서빙 타임아웃 `3회`였다.
  - 중앙 정렬 로그는 `10회` 확인됐고, 이전 `0.80m + no_customer` 사례와 같은 시드 계열에서 `1.69m` 재발화 후 서빙 성공을 확인했다. 다만 픽업 실패 분포가 커 전체 서빙 성공률의 통계적 개선 여부는 추가 반복이 필요하다.
  - 평가 후 Play Mode를 종료했고 FSM 서버 `/health`의 CUDA·HTTP 정상 상태를 확인했다.

### 📌 다음 단계: 서빙·픽업 타임아웃 청크 세분화

- **사용자 지시 프롬프트 원문**: 혹시 서빙 단계의 타임아웃이 지금은 크게 30초를 10초 10초 10초로 나눴는데 이걸 처음만 10초 그 뒤는 5초로 5번해서 총 30초 이런식으로 바꿔 볼 수 있나? / 해보자
- **에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:
  - 총 픽업·서빙 타임아웃 30초는 유지하고, 단계 경계를 `0~10초=1청크`, `10~15초=2청크`, `15~20초=3청크`, `20~25초=4청크`, `25~30초 이상=5청크`로 변경한다.
  - 기존 `ShouldAlignPhaseTarget` 및 서빙 단계 고객 재접근 제어 흐름은 재사용해 2~5청크 시작 시에만 각 1회 정렬·재접근이 실행되도록 한다.

### 🕒 [2026-08-19 14:23] - 첫 10초 이후 5초 청크 기반 타임아웃 적용

- **변경 목적**: 30초 단계 타임아웃을 첫 10초와 이후 5초 단위 4개 청크로 나눠, 서빙·픽업 중간 보조 동작의 재시도 간격을 짧게 조정한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (청크 상수·경계 계산·로그 설명 수정)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (10/15/20/25초 경계 계약 테스트 추가·갱신)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - `PHASE_INITIAL_CHUNK_SECONDS=10`, `PHASE_REPEATING_CHUNK_SECONDS=5`, `PHASE_CHUNK_COUNT=5`로 변경하고, 30초 이후에는 5청크로 고정한다.
  - 서빙 단계에서는 10·15·20·25초에 고객 2m 핸드오프 재접근 후 중앙 정렬을 1회씩 수행하며, 픽업 단계에서는 같은 경계에 트레이 중앙 정렬만 수행한다.
  - TDD RED에서 구버전 청크 계산 실패를 확인한 뒤 Unity 스크립트 강제 컴파일·도메인 리로드를 수행했고, EditMode 전체 `110/110` 통과를 확인했다.
  - 콘솔에는 컴파일 오류가 없었으며, 고객이 없는 배지 정렬 테스트에서 발생하는 기존 의도 경고만 확인됐다. 10회 스모크는 이번 변경 검증에 포함하지 않았다.

### 🕒 [2026-08-19 14:39] - 5초 청크 적용 후 FSM 스모크 10회 실행

- **변경 목적**: 첫 10초 이후 5초 단위로 재시도하는 신규 픽업·서빙 타임아웃 제어가 실제 FSM 평가 파이프라인에서 적용되는지 10회 검증한다.
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260819_142905.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260819_142905.json) (스모크 결과 생성)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 시드 `900000~900009`로 유효한 FSM 스모크 10회를 완료했으며, 서빙 성공 `6/10(60.0%)`, 도달 `5/10(50.0%)`, 오배달 `0/10`을 기록했다.
  - 아이템·타깃 트레이 획득은 `7/10`, 종료 사유는 성공 `6회`·타임아웃 `4회`였고, 타임아웃은 픽업 `3회`, 서빙 `1회`였다.
  - 타임아웃 로그에 `30초/5청크, 마지막 청크 5/5`가 기록되어 `10초+5초×4` 청크 스케줄이 런타임에 적용된 것을 확인했다.
  - 초기 실행에서 `OrderManager.Instance` 초기화 전 `setup_failed`가 발생한 10회는 폐기하고, Play Mode 재시작 후 `InstanceMatch=True`를 확인한 유효 실행만 집계했다.
  - 실행 종료 후 Play Mode를 종료했고 FSM 서버 `/health`의 CUDA·HTTP 정상 상태를 확인했다.

### 🕒 [2026-08-19 15:01] - 픽업 단계 10+5초 청크 FSM 스모크 재검증

- **변경 목적**: 트레이 픽업 단계도 서빙 단계와 동일한 `10초 + 5초×4 = 총 30초` 청크 스케줄로 동작하는지 실제 FSM 스모크 10회로 검증한다.
- **수정/추가된 파일**:
  - [teleop_eval_10회_fsm_20260819_144947.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260819_144947.json) (스모크 결과 생성)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 현재 `TeleopEvalRunner`의 공통 단계 청크 로직이 픽업·서빙 모두에 이미 적용되어 있어 중복 소스 수정은 하지 않았다.
  - EditMode 전체 `110/110` 통과 후 새 Play Mode 세션에서 시드 `900000~900009`로 FSM 스모크 10회를 실행했다.
  - 서빙 성공 `5/10(50.0%)`, 고객 1.2m 도달 `5/10(50.0%)`, 오배달 `0/10`, 타깃 트레이 획득 `7/10`, 상호작용 시도 `9/10`을 기록했다.
  - 종료 사유는 성공 `5회`, 타임아웃 `5회`이며, 픽업 타임아웃 `3회`, 서빙 타임아웃 `2회`였다.
  - 픽업·서빙 타임아웃 로그 모두 `30초/5청크, 마지막 청크 5/5`로 기록되어 런타임 청크 스케줄을 확인했다.
  - Play Mode 종료 후 `is_playing=false`, 컴파일·도메인 리로드 대기 없음, FSM 서버 `/health` CUDA 정상 상태를 확인했다.

### 🕒 [2026-08-19 15:17] - 주문 번호 미인식 청크 재시도 보강

- **변경 목적**: 픽업 청크 1에서 주문 모니터 번호를 읽지 못해도 청크 2~5에서 모니터 재인식과 VLM 재시도를 수행하고, 번호 인식 전 트레이 정렬이 먼저 실행되지 않도록 한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (청크별 재시도·트레이 정렬 조건 수정)
  - [TeleopEvalVlmFsmDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) (주문 모니터 재시도 상태·무효 판독 재요청 추가)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (재시도·정렬 차단·무효 판독 회귀 테스트 추가)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 픽업 청크 2~5에서 FSM이 `LOOK_AT_ORDER_MONITOR` 및 주문 번호 미확정 상태이면 진행 중인 Qwen VLM 요청을 취소하고, 주문 모니터 정렬 후 새 주문 번호 요청을 준비한다.
  - 해당 상태에서는 트레이 중앙 정렬을 보류하고, 주문 번호를 읽은 뒤에만 기존 트레이 정렬 보조를 수행한다.
  - VLM이 무효 번호나 실패 결과를 반환해도 즉시 `Done`으로 종료하지 않고 주문 모니터 인식을 재시도한다.
  - TDD RED에서 신규 119개 테스트 중 재시도 계약 테스트 실패를 확인한 뒤 구현했으며, 최종 EditMode 전체 `123/123` 통과와 `git diff --check` 통과를 확인했다.
  - 이번 변경에서는 스모크 실행은 수행하지 않았다.

### 🕒 [2026-08-19 15:41] - 직원 위치 기준 고객 NavMesh 접근 후보 선택 및 FSM 스모크 10회

- **사용자 지시 프롬프트 원문**: 그럼 이거 수정해서 스모크 10번 돌려봐
- **변경 목적**: 고객 핸드오프 지점을 배식대 방향 한 점으로 고정하지 않고, 현재 직원 위치에서 접근하기 쉬운 고객 주변 NavMesh 후보를 선택해 서빙 접근 동선을 자연스럽게 만든다.
- **수정/추가된 파일**:
  - [TeleopEvalHallNavMeshAssist.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) (직원 기준 후보 생성·최단 경로 선택 추가)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (후보 순서·최단 선택 회귀 테스트 추가)
  - [teleop_eval_10회_fsm_20260819_154118.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_10회_fsm_20260819_154118.json) (FSM 스모크 결과 생성)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 고객 기준 직원 방향을 첫 후보로 만들고, 기존 배식대 방향과 직원 방향의 좌우·반대 보조 후보를 추가한 뒤 중복 후보를 제거한다.
  - 각 후보를 홀 NavMesh에 스냅하고 직원 현재 위치에서 `NavMesh.CalculatePath`를 계산해 `PathComplete`인 경로의 길이를 비교한 뒤 최단 후보를 선택한다. 모든 후보가 유효하지 않으면 기존 배식대 방향 핸드오프로 폴백한다.
  - TDD RED에서 신규 메서드 부재로 후보 테스트 2개가 실패하는 것을 확인한 뒤 구현했고, Unity EditMode 전체 `125/125` 통과 및 `git diff --check` 통과를 확인했다.
  - FSM 스모크는 시드 `900000~900009`로 10회, `652.1초(10.9분)` 실행했다. 타깃 트레이 획득 `0/10`, 고객 도달 `0/10`, 서빙 성공 `0/10`, 오배달 `0/10`, 종료 사유 `timeout 10회`였다.
  - 10회 모두 주문 모니터 VLM이 `short visual evidence`로 번호를 확정하지 못해 픽업 단계에서 `30초/5청크` 타임아웃으로 종료됐으므로, 고객 NavMesh 접근 후보 로직은 이번 런타임에서 호출되지 않았다. 따라서 접근점 변경의 서빙 성공률 효과는 이번 리포트로 판단하지 않는다.
  - 실행 후 Play Mode를 종료했고 Unity는 편집 모드·컴파일 대기 없음·치명적 콘솔 오류 없음 상태이며, FSM 서버 `/health`는 HTTP 200·CUDA 정상이다.

### 🕒 [2026-08-19 15:48] - 픽업 실패 원인 1회 FSM 스모크 진단

- **사용자 지시 프롬프트 원문**: 지금 1회만 돌려봐 왜 갑자기 트레이를 못 얻어 괜히 청크를 나눴나
- **변경 목적**: 현재 `10초 + 5초×4` 픽업 청크 구조가 트레이 픽업 실패를 직접 유발하는지, 단일 FSM 스모크로 주문 인식·트레이 접근·interact 발화를 분리해 검증한다.
- **수정/추가된 파일**:
  - [teleop_eval_20260819_154644.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_20260819_154644.json) (1회 FSM 스모크 결과 생성)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 시드 `900000`으로 1회 실행했고, 픽업 단계가 `30.0초/5청크` 타임아웃으로 종료됐다. 타깃 트레이 획득 `0/1`, interact 발화 `0회`, 배선대 최근접 거리 `1.90m`였다.
  - 주문 번호는 초기 `short visual evidence` 무효 판독 4회 뒤 `1`로 확정됐고, 픽업 청크 2~5의 중앙 정렬도 모두 실행됐다. 따라서 번호 미인식으로 청크가 영구 정지한 사례는 아니다.
  - 픽업 행동 로그에서 직원이 트레이까지 `7.08m → 1.90m`로 접근한 뒤에도 `rawInteract=0`, `appliedInteract=0`, `suspended=false`가 유지됐다. 즉 `VlaPickupMotionConstraint`나 청크 경계의 interact 차단이 발화를 제거한 것이 아니라, VLA가 interact 상승 입력을 한 번도 출력하지 않은 것이 직접 원인이다.
  - 청크 분할은 각 경계에서 트레이 중앙정렬과 `0.75초` 안정화를 추가해 이동을 잠시 끊는 부작용은 있지만, 이번 실행에서는 모든 청크가 정상 진행됐고 실패의 1차 원인으로 확정할 근거가 없다. 다음 조치는 픽업 상태에서 VLA의 interact 출력·학습 분포·관측 프레임을 별도 검증하는 것이다.
  - 실행 후 Play Mode를 종료했고 Unity 콘솔 오류 `0건`, FSM 서버 `/health` HTTP 200·CUDA 정상 상태를 확인했다.

### 🕒 [2026-08-19 15:59] - 픽업만 10초×3으로 분리 롤백 후 FSM 스모크 1회

- **사용자 지시 프롬프트 원문**: 지금 이게 트레이 픽업만 10초 3청크 맞지? 서빙 쪽은 10초+5초4/ 5청크 그대로 놔두고 해
- **변경 목적**: 픽업 단계만 이전 `10초×3청크` 스케줄로 되돌리고, 서빙 단계의 `10초+5초×4=5청크` 정책은 유지한 상태에서 트레이 픽업 실패 원인을 1회 비교한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (픽업·서빙 청크 정책 분리)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (단계별 청크 계약·경계 회귀 테스트 갱신)
  - [teleop_eval_20260819_155857.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_20260819_155857.json) (1회 FSM 스모크 결과 생성)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - `TeleopEvalRunner`에 픽업 전용 `10초×3` 상수와 서빙 전용 `10초+5초×4` 상수를 분리하고, 청크 계산·로그·타임아웃 상세가 현재 단계의 청크 수를 사용하도록 수정했다.
  - TDD RED에서 기존 공통 5청크 API와 새 단계별 계약의 불일치를 확인한 뒤 구현했으며, Unity EditMode 전체 `132/132` 통과와 컴파일 오류 `0건`을 확인했다.
  - 시드 `900000` 1회는 픽업 `1/3→2/3→3/3`으로 진행됐고, 서빙 전환 없이 `30초/3청크` 픽업 타임아웃으로 종료됐다. 타깃 트레이 획득 `0/1`, interact 발화 `0회`, 배선대 최근접 거리 `1.92m`였다.
  - 직원이 트레이 근처까지 이동했지만 `rawInteract=0`이 유지되어, 10초×3으로 되돌려도 이번 회차의 직접 실패 원인은 VLA interact 미출력으로 동일했다. 서빙 정책은 상수·계약 테스트에서 `10초+5초×4/5청크`로 유지됨을 확인했다.
  - 실행 후 Play Mode를 종료했고 Unity 콘솔 오류 `0건`, FSM 서버 `/health` HTTP 200·CUDA 정상 상태를 확인했다.

### 🕒 [2026-08-19 16:15] - 100% 픽업 기준 FSM 흐름 복원 후 1회 검증

- **변경 목적**: 과거 트레이 픽업률 100% 실행과 현재 실행의 차이를 분리하기 위해, 픽업 단계만 주문번호 청크 재인식·정렬 보류 변경 이전의 FSM 흐름으로 복원하고 서빙 정책은 유지한다.
- **수정/추가된 파일**:
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (픽업 청크 재인식 분기 제거 및 기존 청크 정렬 흐름 복원)
  - [TeleopEvalVlmFsmDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) (무효 주문번호 즉시 종료 흐름 복원)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (픽업 단계 interact 상승 에지 기억 정책 복원, 서빙 정책 유지)
  - [FirstPersonFSMTaskStateMachineTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) (제거된 픽업 재시도 계약 테스트 정리)
  - [teleop_eval_1회_fsm_20260819_161236.json](file:///C:/Users/USER/AppData/LocalLow/TeamMechu/Lets_Him_Cook/teleop_eval_1회_fsm_20260819_161236.json) (1회 FSM 검증 리포트)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 픽업 단계는 `10초×3청크`를 유지하면서, 주문번호 미인식 시 청크마다 VLM 세션을 재설정하고 트레이 정렬을 보류하던 경로를 제거했다.
  - 픽업 단계의 무효 주문번호 처리와 interact 상승 에지 기억을 과거 기준 동작으로 되돌렸고, 서빙 단계의 `10초+5초×4/5청크`, 고객 2m 핸드오프, 실제 서빙 반경 2.5m 게이트는 유지했다.
  - Unity EditMode `AI.Teleop.Tests`는 `119/119` 통과했다.
  - 시드 `900000` 1회 결과는 타깃 트레이 획득 `1/1`, 첫 획득 `3.5186초`, 픽업 interact `2회`, 트레이 보유 상태 interact `2회`였고 서빙 단계로 정상 전환했다. 서빙은 현재 서빙 제어에서 `30초/5청크` 타임아웃으로 종료됐다.
  - 실행 후 Play Mode를 종료했고 Unity 컴파일 대기 없음·치명적 콘솔 오류 없음 상태를 확인했다.

## 📌 9단계: MAPS 씬 X-VLA-FSM 음성 서빙 통합

- **사용자의 지시 프롬프트 원문**: "아 팀원이 못한다해서 내가 ai-voice-serve 브랜치를 main 브랜치랑 병합하고 maps 씬에 있는 stt/tts 구조에 우리가 방금 servemode 씬에서 했던 모델 구조를 합쳐야 할거 같아 너가 방금 만든 그 md 파일을 너가 보고 해보자 servemode 씬에서 평가했던 모델 타임아웃, 청크, 내비메쉬 등 이런것들 달라지는거 없이 잘 옮겨줘" / "진행"
- **기술적 해결책 및 아키텍처 의사결정(ADR)**:
  - `origin/ai-voice-serve`를 `main`에 병합하되, 현재 ServeMode 평가 파이프라인·FSM 서버 계약·평가 문서는 `main` 버전을 보존했다.
  - STT/TTS는 음성 계층으로 유지하고, STT 주문 번호는 작업 시작 이벤트로만 사용한다. 실제 트레이 탐색·픽업·고객 접근·interact는 기존 `VlaInferenceClient`와 FSM instruction bridge가 담당한다.
  - 픽업 `10+10+10초`, 서빙 `10+5+5+5+5초`, 고객 NavMesh 2m 핸드오프, 청크 경계 목표 재정렬·0.75초 안정화, 실제 게임 주문 완료 판정을 MAPS 코디네이터에 동일하게 적용한다.
  - NavMesh 알고리즘은 새로 복제하지 않고 ServeMode에서 검증한 `TeleopEvalHallNavMeshAssist`를 런타임 컴포넌트로 재사용한다.
  - MAPS 공식 서빙 경로에서 기존 음성 브리지의 직접 `TryReceiveItem`/`DeliverTrayToCustomer` 경로는 호출하지 않도록 X-VLA 코디네이터 위임을 우선한다.

### 🕒 [2026-08-19 17:28] - MAPS X-VLA-FSM 음성 서빙 통합 구현

- **변경 목적**: 팀원의 `ai-voice-serve` 브랜치 STT/TTS 구조를 유지하면서 ServeMode에서 검증한 X-VLA-FSM의 타임아웃·청크·NavMesh·실제 interact 구조를 MAPS 씬에 연결.
- **수정/추가된 파일**:
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정)
  - [MapsVoiceServeBootstrap.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/MapsVoiceServeBootstrap.cs) (수정)
  - [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs) (수정)
  - [MapsVlaPhaseSchedule.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Maps/MapsVlaPhaseSchedule.cs) (신규)
  - [MapsVlaServeCoordinator.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Maps/MapsVlaServeCoordinator.cs) (신규)
  - [MapsVlaPhaseScheduleTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/MapsVlaPhaseScheduleTests.cs) (신규)
  - [Maps.meta](file:///C:/mainproject/Assets/_Project/Scripts/AI/Maps.meta) 및 신규 스크립트 `.meta` 파일 (신규)
- **세부 변경점**:
  - `MapsVlaPhaseSchedule`에 픽업·서빙 청크 경계와 목표 재정렬 정책을 순수 함수로 고정하고 경계값 테스트를 추가했다.
  - `MapsVlaServeCoordinator`가 STT 주문 번호를 기존 FSM 전이로 기록하고, 배선대 3m NavMesh 접근 → VLA 픽업 → 고객 현재 위치 기준 2m NavMesh 핸드오프 → 고객 배지 안정화 → VLA 실제 서빙으로 연결한다.
  - 고객 `2.5m` interact 게이트는 이동·회전·pitch를 막지 않고 interact만 제한하도록 구성했다.
  - `MapsVoiceServeBootstrap`이 STT/TTS 프리팹에 VLA client·FSM bridge·ServeMode NavMesh 보조기·코디네이터를 런타임 조립하고, ServeMode 씬 에셋은 변경하지 않았다.
  - Unity 프로젝트 잠금으로 EditMode 테스트 XML 실행은 완료하지 못했으나, 시간축 계약·코디네이터·부트스트랩·브리지·VLA client를 Unity 참조 어셈블리 기반 Roslyn 검사로 컴파일 확인했다.

### 🕒 [2026-08-19 19:48] - MAPS 음성 통합 컴파일 오류 수정

- **변경 목적**: `ai-voice-serve` 병합 후 MAPS X-VLA-FSM 통합 코드에서 발생한 Unity Safe Mode 진입 원인인 어셈블리 참조 누락과 `EnsureReady` named argument 불일치를 해결한다.
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [MapsVlaServeCoordinator.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Maps/MapsVlaServeCoordinator.cs) (수정)
  - [MapsVlaPhaseScheduleTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/MapsVlaPhaseScheduleTests.cs) (수정)
  - [MapsVlaPhaseSchedule.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/Maps/MapsVlaPhaseSchedule.cs) (이동·네임스페이스 수정)
  - [MapsVlaPhaseSchedule.cs.meta](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/Maps/MapsVlaPhaseSchedule.cs.meta) (이동, 기존 GUID 유지)
  - [Maps.meta](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/Maps.meta) (신규 폴더 메타데이터)
  - [prompts_2-70.md](file:///C:/mainproject/prompts_2-70.md) (작업 이력 append)
- **세부 변경점**:
  - 순수 시간 계약인 `MapsVlaPhaseSchedule`을 기존 `AI.Teleop.Core` 어셈블리 하위로 이동해 `AI.Teleop.Tests`가 이미 보유한 참조를 재사용했다. 런타임 의존성이 많은 `MapsVlaServeCoordinator`까지 새 asmdef에 묶는 구조는 피했다.
  - `MapsVlaServeCoordinator`와 `MapsVlaPhaseScheduleTests`의 네임스페이스 참조를 `AI.Teleop.Core.Maps`로 갱신했다.
  - `DemoServeDirector.EnsureReady(bool alignRigToStart = true)`를 도입해 기존 호출은 배선대 정렬을 유지하고, 음성 경로의 `false` 호출은 현재 위치를 유지하면서 복구용 홈 포즈만 캡처하도록 했다.
  - `git diff --check`를 통과했고, Unity 6 Roslyn 응답 파일 기반 임시 컴파일에서 `AI.Teleop.Core`, `Assembly-CSharp`, `AI.Teleop.Tests` 전체가 `EXIT_CODE=0`으로 통과했다. 순수 계약 클래스의 픽업·서빙 청크 경계값도 검증했다.
  - 현재 실행 중인 Unity 프로세스의 `Library/ScriptAssemblies` 산출물은 수정 전 타임스탬프이므로 실제 에디터 도메인 리로드 및 Unity Test Runner 실행 결과는 Unity 재임포트 후 별도 확인이 필요하다.

## 📌 10단계: STT → VLM Task Planner → FSM → VLA → TTS 음성 작업 파이프라인

### 사용자 지시 프롬프트 원문

> 해보자 일단 우리 구조가 stt -> vlm -> vla -> tts 이런 느낌이 되야해
>
> 플레이어가 음성으로 서빙해나 트레이 수거해 같은 명령을 내리면 이제 vlm이 그걸 듣고 fsm 단계를 정해주면 이제 그걸 vla가 움직이게 하자 서빙해라고 하면 이제 트레이 픽업 단계로 넘어가서 직원이 트레이 픽업부터 서빙까지 하게

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- STT transcript를 기존 문자열 키워드 브리지에 바로 연결하지 않고 `QwenVoiceTaskPlanner`로 보내 `VoiceTaskPlan` JSON으로 구조화했다. text VLM은 작업 종류와 허용된 초기 FSM 단계만 결정하고, 이동·interact는 실행하지 않는다.
- `서빙해`는 `PICKUP_SERVING_TRAY`, `트레이 수거해`는 `SEARCH_EMPTY_TRAY`를 초기 계약으로 강제한다. 불일치 응답은 FSM에 전달하지 않고 TTS 오류로 종료한다.
- `VoiceServeBridge`는 구조화 계획의 라우터로 축소하고, Maps의 서빙·수거 계획은 `MapsVlaServeCoordinator`로만 위임한다. 코디네이터는 기존 X-VLA-FSM instruction bridge와 `VlaInferenceClient`를 통해 실제 동작을 실행한다.
- 트레이 수거는 기존 `TeleopEvalVlmFsmDriver`와 `QwenVlmFsmClient`의 시각 판정 로직을 런타임 조립해 빈 트레이·반납 스테이션 세부 FSM 전이를 담당하게 했다. 서빙 픽업·고객 접근·실제 interact 및 기존 시간축은 유지했다.
- planner가 `none`을 반환한 일반 발화만 기존 Qwen 대화 클라이언트로 전달하고, 작업 계획 오류·모델 미준비·중복 명령은 안전한 TTS 안내로 격리한다.

### 🕒 [2026-08-20 12:50] - Maps 음성 VLM-FSM-VLA 파이프라인 연결

- **변경 목적**: Maps 씬에서 플레이어의 STT 명령을 text VLM이 FSM 작업으로 구조화하고, VLA가 트레이 픽업·서빙·트레이 수거를 실행하도록 연결
- **수정/추가된 파일**:
  - [VoiceTaskPlan.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/VoiceTaskPlan.cs) (신규)
  - [VoiceTaskPlan.cs.meta](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/VoiceTaskPlan.cs.meta) (신규)
  - [QwenVoiceTaskPlanner.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/QwenVoiceTaskPlanner.cs) (신규)
  - [QwenVoiceTaskPlanner.cs.meta](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/QwenVoiceTaskPlanner.cs.meta) (신규)
  - [VoiceTaskPlanTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/VoiceTaskPlanTests.cs) (신규)
  - [VoiceTaskPlanTests.cs.meta](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/VoiceTaskPlanTests.cs.meta) (신규)
  - [AiVoiceRig.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/AiVoiceRig.cs) (수정)
  - [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs) (수정)
  - [MapsVoiceServeBootstrap.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/MapsVoiceServeBootstrap.cs) (수정)
  - [MapsVlaServeCoordinator.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Maps/MapsVlaServeCoordinator.cs) (수정)
  - [2026-08-20-voice-vlm-fsm-vla-design.md](file:///C:/mainproject/Docs/superpowers/specs/2026-08-20-voice-vlm-fsm-vla-design.md) (신규)
  - [2026-08-20-voice-vlm-fsm-vla-pipeline.md](file:///C:/mainproject/Docs/superpowers/plans/2026-08-20-voice-vlm-fsm-vla-pipeline.md) (신규)
- **세부 변경점**:
  - VLM JSON 계약 파싱·코드 펜스 제거·작업/초기 FSM 단계 검증과 `serve`, `collect_and_return_tray` 테스트를 추가했다.
  - Maps 런타임 부트스트랩에 text planner와 visual VLM FSM driver를 조립하고, `AiVoiceRig`가 STT 이후 planner 이벤트를 통해서만 Maps 작업을 발차시키도록 변경했다.
  - 서빙 계획은 기존 픽업 `10+10+10초`, 서빙 `10+5+5+5+5초`, NavMesh 2m 핸드오프, 실제 interact 완료 판정을 유지한다.
  - 수거 계획은 빈 트레이 검색·픽업·반납 스테이션 검색·반납 interact를 FSM/VLA 루프로 연결하고 60초 타임아웃 및 취소·실패 TTS를 추가했다.
  - Unity 실제 EditMode Test Runner는 기존 Unity 프로세스의 프로젝트 잠금으로 실행하지 못했지만, Unity Roslyn 참조 응답 파일 전체 컴파일과 Unity 타깃 계약 하네스는 통과했다.
