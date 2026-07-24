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
