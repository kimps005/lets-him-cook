# Prompts & Changelog — dainyeyo

## 📌 1단계: 설정창 전면 확장 (그래픽/오디오/조작 탭)

### 사용자 지시 프롬프트 원문
> 구현 계획(다른 대화에서 수립): ① 그래픽 탭 — 테두리 없는 창 버튼, 해상도 TMP_Dropdown(중복 제거·현재 해상도 기본 선택), 그래픽 품질 행 재활성화, VSync ON/OFF, 프레임 30/60/120/무제한, 우하단 적용 버튼(pending 일괄 적용), 저장 키 마이그레이션. ② 오디오 탭 — AI 음성 슬라이더, 음소거 ON/OFF(전체 볼륨 보존), AudioMixer는 추후 수동 생성. ③ 조작 탭 — 기본값 복원 버튼, 달리기/일시정지 고정 안내 행. ④ PlayerPrefs 저장 + 부팅 부트스트랩 반영.
> 검토 요청 → 검토 결과(오류 1건 + 보완 3건) 반영 승인: "그럼 그렇게 하렴"

### 에이전트의 기술적 해결책 및 ADR 요약
- **pending-적용 모델**: 그래픽 항목(화면모드/해상도/품질/VSync/프레임)은 선택 시 `_pending*` 필드에만 보관, [적용] 버튼에서 일괄 저장+반영. 기존 setter가 저장·적용·시각 갱신을 한 함수에 몰아두던 구조를 Select*/Apply/UpdateVisuals 로 분리(SRP). 밝기·오디오·조작은 기존대로 즉시 적용.
- **저장 키 마이그레이션**: 해상도는 인덱스 대신 실제 `ResolutionWidth/Height` 저장(구 `ResolutionIndex` 폴백), 프레임은 실제 fps 값을 `FrameRateLimit`에 저장(-1=무제한, 구 `FrameRateIndex` 폴백), `ScreenMode`는 기존 0/2에 1=테두리 없는 창 추가.
- **VSync-프레임 상호배제**: VSync ON이면 `targetFrameRate`가 무시되므로 프레임 버튼을 `interactable=false`로 비활성화하고 적용 시 -1로 통일.
- **음소거 규칙**: `Muted` 키로 상태 저장, 전체 볼륨 값은 보존. 음소거 중 마스터 슬라이더 조작 시 자동 해제. 슬라이더 UI 갱신은 `SetValueWithoutNotify`로 핸들러 오작동 차단.
- **AudioMixer 대체**: `.mixer` 에셋의 스크립트 생성은 내부 API 의존이라 보류. 정적 헬퍼 `AudioVolumes`(Master/Bgm/Sfx/Voice/Muted)로 저장값을 노출해 추후 TTS/BGM 코드가 소비하도록 설계.
- **프리팹 편집(UnityMCP)**: Panel_Audio는 프리팹 체인의 VerticalLayoutGroup+ContentSizeFitter가 행을 자동 배치 — CSF가 pivot(0.5) 기준 양방향 확장하며 5행일 때 타이틀을 침범하던 것을 pivot(0.5,1) 상단 고정으로 해결. 그래픽 행은 700폭으로 확장해 라벨(210폭)과 버튼 영역을 분리. 해상도 드롭다운은 `TMP_DefaultControls.CreateDropdown`으로 생성 후 기존 버튼 스프라이트/SB어그로B 폰트로 재스타일.
- **검증**: 플레이 모드에서 탭별 스크린샷 + 기능 실측 7건 전부 통과(레거시 마이그레이션, pending 적용, VSync 상호배제, 음소거 자동 해제, 기본값 복원 등). 테스트로 변경된 사용자 PlayerPrefs는 백업 후 원상 복원.

---

### 🕒 [2026-07-20 13:47] - 설정창 전면 확장 (그래픽/오디오/조작 탭)
- **변경 목적**: 설정창에 화면 모드 3종·해상도 드롭다운·품질·VSync·프레임 제한·적용 버튼(그래픽), AI 음성 볼륨·음소거(오디오), 기본값 복원·고정 키 안내(조작)를 추가하고 저장 키를 마이그레이션.
- **수정/추가된 파일**:
  - [SettingsManager.cs](file:///C:/mainproject/Assets/Scripts/UI/SettingsManager.cs) (수정 — 전면 재작성)
  - [AudioVolumes.cs](file:///C:/mainproject/Assets/Scripts/UI/AudioVolumes.cs) (신규)
  - [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정 — 행 추가/재배치/신규 필드 연결)
- **세부 변경점**:
  - 그래픽 탭 6행 재구성: 화면 모드 3버튼(전체/테두리 없는 창/창), TMP_Dropdown 해상도(모니터 지원 목록 중복 제거+저장값 보전), Row_Quality 재활성화, VSync 행 신규, 프레임 30/60/120/무제한 4버튼, 우하단 [적용] 버튼. pending 상태로 보관 후 일괄 적용.
  - 저장 키: `ResolutionWidth/Height`(구 인덱스 폴백), `FrameRateLimit`(실제 fps, 구 인덱스 폴백), `ScreenMode=1` 테두리 없는 창, `VSync`, `Muted`, `VoiceVolume` 신규. 부팅 부트스트랩(`ApplySavedSettingsOnBoot`)에 전부 반영.
  - 오디오 탭: AI 음성 슬라이더 행(List_Voice)·음소거 행(Row_Mute) 추가, Panel_Audio pivot 상단 고정으로 5행 확장 시 타이틀 침범 해결. `AudioVolumes` 정적 헬퍼 신설.
  - 조작 탭: 키 행 간격 압축, 달리기(Left Shift)/일시정지(ESC) 고정 안내 행 추가(Button 컴포넌트 제거), [기본값 복원] 버튼(감도 2.0·상하반전 OFF·키 7종 초기화).
  - 설정창 재오픈 시 미적용 pending 폐기(OnEnable에서 저장값 기준 UI 복원).

### 🕒 [2026-07-20 14:11] - 설정창 레이아웃 다듬기 (비율 정렬 + 조작키 2열 배치)
- **변경 목적**: 그래픽 탭의 행별 버튼 폭/시작점이 제각각이던 것을 정렬하고, 조작 탭 키 목록이 한 줄로 몰려 답답하다는 피드백 반영.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - 그래픽 탭: 모든 행의 컨트롤을 동일 구간(라벨 0~210 / 컨트롤 220~640)에 정렬 — 3버튼 폭 132, 2버튼 폭 204, 4버튼 폭 96, 드롭다운 420으로 좌우 끝선 통일. 상단 공백을 줄이고 행 간격 75px 균등화, 적용 버튼을 컨트롤 우측 끝선(640)에 정렬.
  - 조작 탭: 키 6종을 2열×3행 그리드(좌: 앞/왼쪽/상호작용, 우: 뒤/오른쪽/아이템, 열 중심 ±190)로 재배치, 달리기/일시정지 고정 안내도 좌우 배치, 기본값 복원 버튼은 하단 중앙 이동.
  - 밝기 값 텍스트 폭 110으로 확대(100% 한 줄 표기).

### 🕒 [2026-07-20 14:26] - 수직 동기화 버튼 열 정렬
- **변경 목적**: VSync 끄기/켜기 버튼이 다른 행 버튼들과 열이 어긋나 보이는 문제 수정.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - Btn_VSync_Off/On의 pivot이 (0,0.5)로 남아 있어 같은 좌표에서도 반 칸 밀려 보이던 것을 (0.5,0.5)로 통일.
  - 폭 132로 축소해 3버튼 행과 동일 규격, 1·2열(286/430) 위치에 정렬.

### 🕒 [2026-07-20 14:36] - 밝기 % 폰트 축소 + 적용 버튼 우측 정렬
- **변경 목적**: 화면 밝기 퍼센트 표기가 커 보인다는 피드백, 적용 버튼을 팝업 우측 끝으로 정렬 요청.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - Row_Brightness/Text_Value 폰트 28→21 (자동 크기 조절 해제).
  - Button_Apply를 팝업 우측 안쪽 여백 30px 기준(중심 x=300)으로 이동.

### 🕒 [2026-07-20 14:52] - 오디오 슬라이더 확장 + 적용 버튼 전 탭 표시
- **변경 목적**: 오디오 슬라이더가 좌측에 치우쳐 짧다는 피드백(약 2배 확장), 적용 버튼을 그래픽·오디오·조작 모든 탭에서 보이게 요청.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - 오디오 4개 슬라이더(전체/배경음/효과음/AI 음성) 폭 220→420, 시작점 유지한 채 우측으로 확장. % 값 텍스트를 우측 끝(x=570)으로 이동.
  - Button_Apply를 Panel_Graphics 소속에서 Popup 직속으로 재부모화(우하단 고정 앵커) → 탭과 무관하게 항상 표시. 오디오/조작 항목은 즉시 적용이므로 버튼 역할(그래픽 pending 일괄 적용)은 동일, 스크립트 수정 없음.

### 🕒 [2026-07-20 15:03] - 기본값 복원 버튼 전 탭 표시 (적용 왼쪽 배치)
- **변경 목적**: 기본값 복원 버튼을 적용 버튼 왼쪽에 나란히 두고 모든 탭에서 보이게 요청.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - Button_ResetControls를 Panel_Controls 소속에서 Popup 직속으로 재부모화, 적용 버튼 왼쪽(간격 15px, 중심 x=-305)에 우하단 고정 앵커로 배치.
  - 동작은 기존과 동일(조작 설정만 초기화). 그래픽/오디오까지 초기화하는 전역 복원으로 바꿀지는 추후 결정 사항.

### 🕒 [2026-07-20 15:14] - 오디오 행 하향 + 조작키 안내 섹션 간격 확대
- **변경 목적**: 오디오 탭 행들이 타이틀에 붙어 보여 전체를 아래로, 조작 탭의 [조작 설정]과 [조작키 안내] 섹션 사이가 좁다는 피드백 반영.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - Panel_Audio 상단 고정점 y 235→200 (행 5개 전체 35px 하향).
  - [조작키 안내] 타이틀·키 6행·고정 안내 2행을 일괄 30px 하향해 섹션 간 여백 확보.

### 🕒 [2026-07-20 15:27] - 세 탭 첫 요소 시작 높이 통일
- **변경 목적**: 그래픽/오디오/조작 탭의 첫 텍스트가 시작하는 높이가 제각각(165/175/211)이라 통일 요청.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - 오디오 탭(y=175)을 기준으로: 그래픽 6행 일괄 10px 상향, 조작 탭 전 요소(타이틀 2·행 10) 일괄 36px 하향.
  - 결과: 세 탭 모두 첫 텍스트 중심 y≈175로 정렬(스크린샷 실측 확인).

### 🕒 [2026-07-20 14:41] - 조작법 탭 전체 20px 상향
- **변경 목적**: 조작법 탭이 너무 아래로 처져 보인다는 피드백.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - 조작법 탭 전 요소(타이틀 2개·행 10개) 일괄 20px 상향. 하단 버튼과의 여백 확보.
  - 이 조정으로 조작법 첫 요소는 다른 탭(y≈175)보다 20px 높게 시작(사용자 요청 우선).

### 🕒 [2026-07-20 14:50] - 감도 슬라이더 확장 + 조작법 라벨 왼쪽 정렬
- **변경 목적**: 마우스 감도 슬라이더를 볼륨 슬라이더와 같은 길이로, 조작법 탭 모든 라벨을 왼쪽 정렬로 요청.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - Row_Sensitivity 700폭 확장, 슬라이더 220~640(폭 420, 볼륨과 동일 규격), 값 텍스트 x=660.
  - Row_InvertY 700폭, 라벨 왼쪽 정렬, 일반/반전 버튼을 그래픽 탭 1·2열(286/430, 폭132)에 정렬.
  - 키/안내 8행: 행 380폭으로 축소, 라벨 pivot(0,0.5)+MidlineLeft 정렬(폭 230, 줄바꿈 방지), 키 칩 x=300 통일.

### 🕒 [2026-07-20 14:58] - 세 탭 시작 높이·왼쪽 시작선 완전 통일
- **변경 목적**: 탭마다 글 시작 높이와 왼쪽 시작 위치가 달라 보인다는 피드백 → 전 탭 동일 기준 적용.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - 높이: 그래픽 6행 +20px, Panel_Audio 상단 200→220 → 세 탭 첫 텍스트가 조작법과 동일 높이(중심 y≈195)에서 시작.
  - 왼쪽: 오디오 라벨 5종을 가운데 정렬→MidlineLeft + pivot(0,0.5), x=-80(팝업 기준 -350 시작)으로 고정(글자 수에 따라 시작점이 흔들리던 문제 해소). 조작 키 2열을 +30px 이동(좌열 -160/우열 220)해 좌열 라벨도 -350에서 시작.
  - 런타임 실측으로 4개 대표 라벨 모두 popupX=-350, margin 0 확인.

### 🕒 [2026-07-20 15:05] - 조작키 칩 좌측 이동
- **변경 목적**: 조작키 칩(W/S/A/D 등)이 라벨에서 너무 멀리(오른쪽) 떨어져 보인다는 피드백.
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - 키/안내 8행의 Button(칩) anchoredPosition.x 300→260 (40px 좌측). 긴 라벨(상호작용/오른쪽으로 이동/일시정지)과도 겹치지 않음(스크린샷 확인).

### 🕒 [2026-07-20 15:20] - 인게임 '메인메뉴로' 버튼 위치 이동 (적용 버튼과 겹침 해소)
- **변경 목적**: 인게임(Maps 씬) ESC 설정창에서 적용 버튼 아래로 다른 버튼이 삐져나와 보인다는 피드백. 원인 분석 결과 `Button_Exit`(메인메뉴로 나가기, InGameSettingsController가 인게임에서만 활성화)이 우하단에 있는데, 앞선 작업에서 적용/복원 버튼을 우하단으로 옮기면서 겹친 것. 사용자 확인 결과 '삭제'가 아니라 '위치만 이동'으로 결정(나가기 기능 보존).
- **수정/추가된 파일**: [Popup_Setting.prefab](file:///C:/mainproject/Assets/Prefabs/Popup_Setting.prefab) (수정)
- **세부 변경점**:
  - Button_Exit 앵커를 우하단(1,0)→좌하단(0,0), pivot (1,0)→(0,0), pos (-25,20)→(30,33)로 이동. 적용/복원(우하단)과 반대편에 배치해 겹침 제거(다이얼로그 관례: 나가기 좌측 / 확정 우측).
  - 프리팹 기본 활성 상태는 비활성 유지(메인메뉴 노출 방지). 인게임 임시 활성화로 세 탭 모두 겹침 없음 실측 확인.
  - 스크립트(InGameSettingsController) 수정 없음 — 위치 변경만.

## 📌 2단계: 서빙 모드 (Serve Mode) 신규 씬 개발 착수

**사용자 지시 프롬프트 원문:**
> 기존에 있던 mainproject를 복사해서 servemode 프로젝트를 새로 만들었어
> <서빙 모드>
> -1 영업시간 10:00~18:00, 18시가 되면 다음날 10:00로 돌아가도록 누를 수 있는 버튼 만들기
> -2 자동으로 손님이 오게 x, 버튼을 누르면 손님이 생성되도록
> -3 손님이 주문을 하면 자동으로 배선대 위에 차례대로 메뉴가 생성되는 방식(트레이 위에 음식 완제품)
> -4 주문번호에 맞는 번호가 자동으로 생성되도록(잘못된 번호 입력·잘못된 음식 배출 케이스 포함)
> -5 손님이 음식을 다 먹고 나면 빈 트레이가 나옴 → 플레이어가 치울 수 있도록
> 원래 프로젝트에서 씬을 추가하는 게 나을까? 복사한 servemode 프로젝트에서 새로 만드는 게 나을까?

**에이전트의 기술적 해결책 및 ADR 요약:**
- 프로젝트 통째 복사(fork) 방식은 추후 재통합 시 수작업 병합·공용 코드 divergence 위험이 커서 기각.
- mainproject 내 `feature/serve-mode` 브랜치에서 신규 씬(ServeMode.unity) + 전용 스크립트 폴더로 격리 개발하기로 결정.
- 신규 파일 위주 작업이므로 merge 충돌 위험 최소화. 기존 공용 스크립트·ProjectSettings 수정 시에만 주의, 주기적으로 main을 브랜치로 merge하여 divergence 관리.
- 복사해 둔 servemode 프로젝트는 실험용 샌드박스로 보존.

### 🕒 [2026-07-22 10:32] - feature/serve-mode 브랜치 생성
- **변경 목적**: 서빙 모드 신규 씬/기능 개발을 main과 격리하기 위한 작업 브랜치 확보.
- **수정/추가된 파일**: 없음 (git 브랜치 생성만 수행: main → feature/serve-mode)
- **세부 변경점**:
  - main 최신화(pull) 후 `feature/serve-mode` 브랜치 생성 및 전환.
  - 이후 씬·스크립트 뼈대 세팅은 사용자 컨펌 후 진행 예정.

### 🕒 [2026-07-22 10:56] - 서빙 모드 뼈대 생성 (씬 + 스크립트 6종)
- **변경 목적**: AI 학습 데이터셋 수집용 서빙 모드의 기반 구조 마련. Maps 씬이 아직 개발 중이므로 맵과 무관한 로직·프리팹을 먼저 개발하고, Maps 완성 후 복제 씬에 이식하는 2단계 전략 채택.
- **수정/추가된 파일**:
  - [ServeMode.unity](file:///C:/mainproject/Assets/Scene/ServeMode.unity) (신규) — 임시 그레이박스 씬 (카메라·조명·바닥)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (신규) — 진입점: 매니저 자동 구성 + Canvas_Operator 런타임 조립
  - [BusinessHoursManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/BusinessHoursManager.cs) (신규) — 영업시간 10:00~18:00 시계, 마감 후 '다음날' 버튼 전환
  - [ManualCustomerSpawner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ManualCustomerSpawner.cs) (신규) — 버튼 수동 손님 생성 (자동 스폰 없음)
  - [OrderNumberManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/OrderNumberManager.cs) (신규) — 주문번호 순차 발급 + 오입력/오배식 케이스 확률 생성 (ServeCase)
  - [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (신규) — 주문 시 배선대 슬롯에 완제품 트레이 자동 생성
  - [DatasetCapture.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/DatasetCapture.cs) (신규) — 캡처 전용 복제 카메라 + RenderTexture로 주기적 PNG/JSON 저장 (오버레이 UI 자동 제외)
- **세부 변경점**:
  - 데이터 수집 설계: 플레이는 사람이 직접, 캡처는 백그라운드 자동. Screen Space - Overlay UI는 RenderTexture 캡처에 미포함이므로 UI를 끄지 않고 수집 가능. 월드 스페이스 번호표(TrayOrderTag/CustomerStatusUI/MonitorOrderDisplay)는 씬 사물이라 자동 포함.
  - Canvas_Operator(운영자 전용 UI): 시계 + 손님생성/다음날/수집시작·종료 버튼을 코드로 조립 (CustomerStatusUI의 런타임 UI 조립 규약 준수).
  - 기존 코드 수정 없음 — 전부 신규 파일, 네임스페이스 Scripts.ServeMode로 격리.
  - 남은 통합 TODO: 손님 프리팹 연결, TrayOrderTag 번호 표시 연동, 상태 로그(JSON) 항목 확정.

### 🕒 [2026-07-22 11:13] - CS0118 컴파일 에러 수정 + 뼈대 동작 검증 완료
- **변경 목적**: 프로젝트 열기 시 Safe Mode 진입(컴파일 에러). 원인: 프로젝트에 Scripts.Camera 네임스페이스가 존재해 bare 'Camera' 타입 참조가 네임스페이스로 해석됨.
- **수정/추가된 파일**: [DatasetCapture.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/DatasetCapture.cs) (수정)
- **세부 변경점**:
  - Camera 타입 참조 4곳을 UnityEngine.Camera 풀네임으로 변경 (CustomerStatusUI와 동일한 기존 프로젝트 규약).
  - ServeModeBootstrap의 EventSystem.current 확인을 FindFirstObjectByType 방식으로 교체 (Awake 시점 미등록 대비).
  - 검증 완료: Play 테스트에서 시계 동작, 수집 시작/종료로 6초간 PNG 30장 + JSON 30개 저장 확인. 캡처에 오버레이 UI 미포함(설계 의도) 실증.

### 🕒 [2026-07-22 11:41] - Maps 복제 씬 전환 + 본편 TimeManager 통합 + 운영자 단축키
- **변경 목적**: (1) 실제 게임과 동일한 환경 확보를 위해 ServeMode 씬을 Maps 복사본으로 교체, (2) 기존 게임에 완전한 시간 시스템(TimeManager, 08~18시)이 이미 존재함을 발견 → 중복 시계 제거 및 통합, (3) 운영자 버튼이 기존 HUD와 겹치는 문제 + 키보드 단축키 요청 반영.
- **수정/추가된 파일**:
  - [ServeMode.unity](file:///C:/mainproject/Assets/Scene/ServeMode.unity) (교체) — 그레이박스를 Maps 전체 복사본으로 교체, ServeModeBootstrap 오브젝트를 씬에 내장 (수동 부착 불필요)
  - [TimeManager.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeManager.cs) (수정) — 서빙 모드 전용 JumpToOpen() 추가: 준비 단계 스킵/다음날 10:00 직행, 본편 취침 절차(정산·자동 저장) 미수행으로 세이브 오염 격리
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정) — 시계 UI 제거(본편 HUD 재사용), 단축키 F2(손님 생성)/F3(다음날)/F4(수집 토글) + 버튼 라벨에 키 표기, 버튼 왼쪽 중앙 재배치, 본편 자동 CustomerSpawner 비활성화, 시작 시 10:00 점프
  - BusinessHoursManager.cs (삭제) — TimeManager와 중복이라 제거
  - [ManualCustomerSpawner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ManualCustomerSpawner.cs) / [OrderNumberManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/OrderNumberManager.cs) / [DatasetCapture.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/DatasetCapture.cs) (수정) — 영업 판정·번호 리셋·로그 시각을 TimeManager 기준으로 전환
- **세부 변경점**:
  - 단축키 선정 근거: 본편 사용 키(WASD/E/F/ESC/숫자 0~9/F8/F9) 회피 → F2/F3/F4.
  - 손님 생성 가드는 IsOpenForOrders(주문 마감 17:30 이전) 기준으로 본편과 동일 규칙 적용.

### 🕒 [2026-07-22 11:46] - 기존 코드 무수정 원칙 적용: 리플렉션 브리지로 재구현
- **변경 목적**: 사용자 절대 규칙 '기존 코드는 절대 수정 금지' 반영 + F2 손님 생성이 프리팹 미연결로 동작하지 않던 문제의 근본 해결.
- **수정/추가된 파일**:
  - TimeManager.cs (원상복구) — 이전에 추가했던 JumpToOpen() 제거, 커밋 상태로 복원
  - [ServeModeTimeBridge.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeTimeBridge.cs) (신규) — TimeManager의 private 상태를 리플렉션으로 제어하는 정적 브리지 (10:00 점프/다음날 전환, 저장 절차 미수행)
  - [ManualCustomerSpawner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ManualCustomerSpawner.cs) (재작성) — 프리팹 직접 연결 대신 본편 CustomerSpawner를 리플렉션으로 재사용: 스폰 타이머·일차 상한을 무한대로 바꿔 자동 스폰만 차단하고(컴포넌트는 켜둠 — 대기줄 착석 로직 유지), TrySpawnCustomer() 직접 호출로 본편과 동일한 손님 생성 흐름 확보
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정) — 시간 점프를 브리지 경유로 변경, 스포너 비활성화 코드 제거
- **세부 변경점**:
  - 변경 범위 검증: git diff 기준 기존 코드(Assets/_Project, Scripts/Camera, Scripts/UI) 변경 0건 확인.
  - 리플렉션 대상 이름이 바뀌면 명확한 한글 에러 로그로 원인을 알리도록 방어 처리.

### 🕒 [2026-07-22 12:22] - 음식 자동 배식 구현 (요구사항 3·4) + 리플렉션 유틸 통합
- **변경 목적**: 손님 주문 시 배선대에 완제품 트레이(음식+번호표)가 자동 생성되는 핵심 기능 구현. 실전 구조는 '사람 요리 + AI 서빙' 협동으로 확정 (주방 요리사 NPC는 수집 시작 전 추가 예정).
- **수정/추가된 파일**:
  - [ServeModeReflection.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeReflection.cs) (신규) — 공용 리플렉션 유틸 (DRY: 3개 파일의 중복 헬퍼 통합)
  - [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (재작성) — OrderCreated 구독 → 조리 시간(기본 4초) 후 본편 트레이 스택에서 트레이 인출 → 배치 자리(왼쪽부터) 배치 → 번호표 표시(오입력 반영) → resultPrefab 음식 적재(오배식 반영). 이름 접두사 규약(Burger_/기계메뉴 매핑)을 따라 본편 서빙 판정(TryServeFrom)과 100% 호환
  - [OrderNumberManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/OrderNumberManager.cs) (재작성) — 자체 번호 발급 제거(OrderManager가 발급), 오류 케이스 생성기로 축소: CreateServeCase(정답번호) → 오입력/오배식 확률 적용
  - [ServeModeTimeBridge.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeTimeBridge.cs) / [ManualCustomerSpawner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ManualCustomerSpawner.cs) (수정) — 자체 리플렉션 헬퍼 제거, 공용 유틸 사용
- **세부 변경점**:
  - 배치 트레이 부모 규약 준수: 본편 PlaceTrayFrom과 동일하게 부모=스테이션/위치=자리 (ReleaseTakenTrays 오인 방지).
  - 트레이 스택 공유: 배식이 실제 스택을 소모하므로 빈 트레이 회수(요구사항 5)가 자연스럽게 순환 구조가 됨.
  - 기존 코드 변경 0건 유지.

### 🕒 [2026-07-22 12:43] - 배선대 선입선출 큐 + 번호표 본편 규약 적용
- **변경 목적**: (1) 빨간 깔개(ServingMat)에도 트레이가 올라가고 총 4자리(깔개1+배치3)가 주문 순서대로 앞으로 밀리는 큐 요청, (2) 트레이 번호 배지가 안 보이는 문제 — 원인: 본편 공개 API(OnPlacedOnSpot) 대신 번호 값만 리플렉션 주입해 배지 상태 전이가 누락됨.
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
- **세부 변경점**:
  - 선입선출 큐: 매 프레임 AdvanceQueue — 깔개 비면 맨 앞 트레이를 깔개로 이동(본편 PlaceTrayFrom 절차를 행위자 없이 재현: 앵커 부착/위치 정렬/콜라이더 복원/LockOnServingMat/모니터 Show), 배치 자리는 압축(빈 자리를 앞으로 당김)으로 순서 유지.
  - 번호표: tag.OnPlacedOnSpot(false) 공개 API 호출(본편 자동 배정 + 배지 상태) 후 표시 번호가 케이스와 다르면 오버라이드 — 오입력 케이스 유지.
  - 자리 만석 시 코루틴이 빈자리 날 때까지 대기 (코루틴 시작 순서 = 주문 순서 = 배식 순서 보장).
  - 본편 내부 배열(스택/자리) 참조를 Start에서 1회 캐싱 — 매 프레임 리플렉션 탐색 방지.

### 🕒 [2026-07-22 12:49] - 빈 트레이 인벤토리 아이콘 버그 수정
- **변경 목적**: 손님 식사 후 빈 트레이를 집으면 인벤토리에 음식 실린 트레이로 표시되는 문제. 원인: ItemIconGenerator가 오브젝트별 최초 1회 촬영·영구 캐싱하는 구조인데, 서빙 모드는 트레이 최초 픽업 시점이 '음식 실린 상태'라 그 사진이 캐시에 굳음 (본편은 최초 픽업이 항상 빈 스택 트레이라 문제없음).
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
- **세부 변경점**:
  - Start에서 스택의 빈 트레이 11개 아이콘을 선촬영(캐시 예열) — 본편과 동일하게 '빈 트레이' 아이콘이 캐시에 고정됨. 기존 코드 무수정 유지.

### 🕒 [2026-07-22 12:55] - 트레이 부족 해결(복제 충당) + 번호 배지 상시 표시
- **변경 목적**: (1) 씬의 트레이가 3개뿐(TrayStation 주석의 11개는 과거 값)이라 큐 4자리+순환분이 부족, (2) 번호 배지가 KitchenZone(주방 구역) 안에서만 보이는 본편 규약 때문에 홀에 있는 서버 시점에선 항상 숨겨지던 문제.
- **수정/추가된 파일**:
  - [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정) — TopUpTrays: 시작 시 스택 트레이를 복제해 목표 수(기본 8, 인스펙터 조절)까지 충당, ResetTag로 번호 초기화
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정) — KitchenZone 오브젝트 런타임 제거: 본편 자체 폴백('존 없으면 어디서나 표시') 활용, 사용처가 트레이 배지뿐임을 확인
- **세부 변경점**: 기존 코드 변경 0건 유지. 깔개 위 트레이는 본편 규약대로 배지 대신 모니터에 번호 표시.

### 🕒 [2026-07-22 13:01] - KitchenZone 원복 (배지 주방 내 전용 표시 유지)
- **변경 목적**: 사용자 확인 결과 '밖에서 번호 안 보임'이 본편 의도된 규약 — 데이터 수집도 실제 게임과 동일 규칙이어야 하므로 존 제거를 되돌림.
- **수정/추가된 파일**: [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정) — KitchenZone 런타임 제거 코드 삭제. 트레이 8개 충당(TopUpTrays)은 유지.

### 🕒 [2026-07-22 13:14] - 좌석 가드 + 트레이 아이콘 상태 동기화
- **변경 목적**: (1) 빈 트레이가 안 치워진 좌석에 새 손님이 앉는 문제, (2) 트레이 아이콘이 최초 촬영본으로 고정되어 실제 적재 상태(빈/음식)와 불일치하는 문제.
- **수정/추가된 파일**:
  - [ServeModeSeatGuard.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeSeatGuard.cs) (신규) — 서빙된 트레이-좌석 짝을 추적, 손님이 떠나 좌석이 풀리는 순간 Seat.Reserve()(공개 API)로 재잠금, 트레이가 치워지면(부모 변경/파괴) Release로 해제. 0.25초 주기 감시.
  - [ServeModeTrayIconSync.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeTrayIconSync.cs) (신규) — 트레이 적재 상태(_loadedItems 생존 항목) 변화 감지 시 ItemIconGenerator의 정적 캐시에서 해당 항목 제거 → 인벤토리 UI가 매 프레임 GetIcon을 호출하므로 다음 프레임에 현재 모습으로 재촬영됨.
  - [ServeModeReflection.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeReflection.cs) (수정) — GetStaticField 헬퍼 추가.
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정) — 두 컴포넌트 자동 부착.
- **세부 변경점**: 기존 코드 변경 0건 유지. 아이콘은 이제 빈 트레이=빈 모습, 음식 트레이=해당 메뉴 담긴 모습으로 동적 표시.

### 🕒 [2026-07-22 13:33] - 다음날 잔여물 자동 회수 + 캐릭터 교체 + 주방 요리사 NPC
- **변경 목적**: (1) 다음날 전환 시 배선대·테이블 잔여 트레이 자동 정리, (2) 실전('사람 요리 + AI 서빙')과 동일한 화면을 위해 플레이어를 AI 직원 캐릭터로 교체하고, 기존 플레이어 캐릭터(요리사 스킨)를 주방에서 움직이는 요리사 NPC로 연출.
- **수정/추가된 파일**:
  - [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정) — CollectAllTraysToStack: 조리 대기 코루틴 취소, 플레이어 인벤토리 제외 전 트레이의 음식 제거·태그 리셋·스택 반납, 배치자리/깔개/모니터 초기화
  - [ServeModeCharacterSwap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeCharacterSwap.cs) (신규) — 플레이어 rig와 AI rig의 활성 스킨(SC_Character_*)을 맞교환 (두 rig가 동일 스킨 세트 공유, Player_BodyVisibility는 비활성 스킨까지 캐싱하는 설계라 1인칭 숨김 유지)
  - [ServeModeCookNpc.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeCookNpc.cs) (신규) — AI rig를 AI_Movement 공개 API(SetMoveInput/RotateBy)로 구동해 주방 스테이션(조립대/조리기/배선대) 순회, 도착 시 2~5초 '조리 중' 정지, 막힘 감지 시 다음 지점, DebugControlSuppressed로 본편 디버그 키 차단
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정) — 두 컴포넌트 부착, F3 다음날 전환 직후 잔여 트레이 회수 호출
- **세부 변경점**: 기존 코드 변경 0건 유지. 요리사 걷기는 AI_Movement의 절차적 애니메이션(다리 스윙·호흡)을 그대로 사용.

### 🕒 [2026-07-22 13:39] - 캐릭터 교체 실패 수정 (CH_Waitress 이식 + 뼈 재바인딩)
- **변경 목적**: 스킨 교체가 동작하지 않던 문제. 원인: AI 직원의 겉모습은 SC_Character_* 세트가 아니라 별도 팩의 CH_Waitress(노란 옷)이고, 플레이어 rig에는 이 스킨이 존재하지 않아 이름 매칭 교체가 불가했음.
- **수정/추가된 파일**: [ServeModeCharacterSwap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeCharacterSwap.cs) (재작성)
- **세부 변경점**:
  - 조사로 확인: 두 rig는 동일 공유 스켈레톤(Hips_jnt 경로)의 복제 관계, CH_Waitress 메시도 그 스켈레톤에 바인딩됨 (AI_Movement 절차 애니메이션이 고정 경로 뼈를 구동).
  - 플레이어 쪽: CH_Waitress 오브젝트를 플레이어 rig로 이식 후 SkinnedMeshRenderer의 bones/rootBone을 이름 매칭으로 재바인딩 (동일 스켈레톤 복제라 안전).
  - 요리사 쪽: AI rig에 내장된 비활성 SC_Character_Cook 활성화.
  - Player_BodyVisibility를 파괴 후 재부착해 렌더러 캐시 갱신 (1인칭 몸 숨김이 이식된 스킨에도 적용).

### 🕒 [2026-07-22 14:33] - 버거 겉모습을 본편 조립 방식과 동일하게 수정
- **변경 목적**: 자동 배식 버거가 실제 게임에서 조립한 버거와 다르게 보이는 문제. 원인: MenuItemData.resultPrefab(범용 완성품 모델)을 사용했으나, 본편 버거는 조립대가 재료 모델을 층층이 쌓아 런타임 생성하는 구조.
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
- **세부 변경점**:
  - BuildAssembledBurger: 본편 RECIPES/INGREDIENT_TABLE(리플렉션)을 읽어 '번아래→속재료→번위' 스택을 본편 AlignToStackTop과 동일한 바운드 정렬로 적층, 층 PickupableItem 제거 후 루트에만 부착 (FinishAssembly 규약).
  - BuildIngredientCatalogOnce: 씬의 재료통(_itemPrefab)·가공대(_recipes[].resultPrefab + _resultNamePrefix)에서 재료 키→프리팹 카탈로그 1회 수집.
  - 조립 실패 시 기존 resultPrefab 폴백. 기계 메뉴(감튀/콜라)는 기존 방식 유지. 기존 코드 변경 0건.

### 🕒 [2026-07-22 14:42] - 서빙 모드 상태 점검 (커밋 04aa768c 기준)
- **변경 목적**: 개발 일단락 시점의 결정·검증 상태 기록 (코드 변경 없음).
- **수정/추가된 파일**: 없음
- **세부 변경점**:
  - ✅ 검증 완료: 18시 마감 → F3 다음날 전환 → 잔여 트레이 자동 회수 풀 사이클 (사용자 직접 테스트).
  - ✅ 확정: 오류 케이스 확률 각 10% 유지 (첫 학습 결과 후 재검토).
  - ⏸ 보류: JSON 라벨 스키마(팀의 학습 방식 결정 대기), 캡처 간격·해상도 확정, 주인 없는 트레이 처리 방침.
  - 📌 예정: 본 데이터 수집 직전 최종 Maps로 씬 재복제 (자동화 절차 확보됨).

### 🕒 [2026-07-22 14:46] - 배식 타이밍 변경: 고정 조리시간 → 착석 후 1초
- **변경 목적**: 손님이 자리에 앉기 전에 음식이 먼저 나오는 어색함 제거 — 배식 시점을 '주문 후 4초'에서 '착석(음식 대기 상태) 후 1초'로 변경 요청.
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
- **세부 변경점**:
  - CookThenServe: Customer.State가 WaitingForFood(착석·대기)가 될 때까지 대기 후 _serveDelayAfterSeated(기본 1초, 인스펙터 조절) 경과 시 배식.
  - 손님이 착석 전 떠나면(파괴/Leaving) 배식 취소 — 주인 없는 트레이 예방.
  - _cookSeconds 필드는 _serveDelayAfterSeated로 대체.

### 🕒 [2026-07-22 14:52] - 배식 지연 3초 확정 + 주문 순서 역전 버그 수정 (단일 디스패처)
- **변경 목적**: (1) 착석 후 배식 지연 기본값 1→3초, (2) 2번 손님이 1번보다 먼저 앉으면 2번 메뉴가 먼저 나오는 순서 역전 — 착석 기준 개별 타이머로 바꾸며 생긴 회귀(요구사항 3 '차례대로' 위반).
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
- **세부 변경점**:
  - 주문별 개별 코루틴 → 주문 접수 순서를 보존하는 Queue + 단일 디스패처 코루틴으로 교체: 앞 주문이 나가기 전엔 뒤 주문이 먼저 앉아도 대기.
  - 착석 전 이탈 시 해당 주문만 건너뜀, 조리 대기(3초) 중 이탈 시 배식 취소(최종 상태 재확인).
  - 다음날 정리(CollectAllTraysToStack)에서 대기열·디스패처 초기화 추가.

### 🕒 [2026-07-22 15:04] - 최종 Maps로 ServeMode 씬 재복제
- **변경 목적**: 팀원이 완성한 최신 Maps(병합 커밋 5920ad92로 수령)를 기준으로 데이터 수집용 씬 갱신.
- **수정/추가된 파일**: [ServeMode.unity](file:///C:/mainproject/Assets/Scene/ServeMode.unity) (교체) — 최신 Maps 전체 복사 + ServeModeBootstrap 오브젝트 삽입 (기존 자동화 절차 재사용, 씬 GUID 유지)
- **세부 변경점**: fileID 충돌 0건 확인 후 삽입. 검증: SceneRoots 등록·Bootstrap 참조 정상.

### 🕒 [2026-07-22 15:10] - 오배식 교체를 같은 계열로 제한
- **변경 목적**: 오배식 케이스가 감자튀김을 버거로 교체해 트레이에 버거 2개가 겹쳐 보이는 문제(사용자 리포트: 햄버거 세트 주문에 버거+버거+콜라 배식). 비현실적 실수 유형 + 시각 데이터 오염.
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
- **세부 변경점**: BuildServeMenus의 교체 후보를 같은 계열로 필터 — 버거(재료 있음)↔버거, 기계 메뉴(감튀/콜라)↔기계 메뉴. 예: 햄버거 세트의 오배식 → 치즈버거 세트 또는 감튀→콜라.

### 🕒 [2026-07-22 15:14] - 트레이 담김새를 본편 슬롯 배정 규칙과 일치시킴
- **변경 목적**: 자동 배식 세트(버거+감튀+콜라)의 배치가 어수선한 문제. 팀원(전세연, 커밋 6d6a265a)이 본편에 추가한 슬롯 배정 규칙(FindSlotIndexFor: 버거는 오른쪽 끝 지정석, 사이드는 버거 옆부터 + 주방 기준 좌우 보정)을 자동 배식이 우회하고 0번 슬롯부터 채우고 있었음.
- **수정/추가된 파일**:
  - [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정) — LoadFoods의 슬롯 배정을 본편 FindSlotIndexFor(리플렉션 호출)에 위임, 적재 배열도 배정된 슬롯 인덱스 사용
  - [ServeModeReflection.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeReflection.cs) (수정) — Invoke를 매개변수·반환값 지원으로 확장 (기존 호출부 호환)
- **세부 변경점**: 기존 코드 변경 0건 유지 — 팀원의 규칙 코드를 그대로 재사용하므로 규칙이 바뀌어도 자동 추종.

### 🕒 [2026-07-22 15:21] - 감튀·콜라를 본편 기계 산출물 프리팹으로 교체
- **변경 목적**: 세트 담김새가 팀원이 실측 조정한 것보다 어수선한 문제. 원인: 실제 서빙물은 히터/콜라기계의 산출 프리팹(Packed_/Filled_)인데 자동 배식은 메뉴의 범용 resultPrefab(다른 모델·폭)을 사용 — 팀원의 슬롯 간격 실측(콜라 폭 0.19 등)과 어긋남.
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
- **세부 변경점**: 가공대 순회 시 기계 산출물 카탈로그(_machineOutputs: 산출 이름→프리팹)를 함께 수집, 기계 메뉴 배식 시 트레이 매핑 접두사(Packed_Fries 등)와 일치하는 실제 산출 프리팹을 우선 사용 (없으면 resultPrefab 폴백). 슬롯 배정(FindSlotIndexFor 위임)과 합쳐져 본편과 동일한 담김새 확보.

### 🕒 [2026-07-22 15:27] - 재료통 재고 채움 + 주방 연출 수준 결정
- **변경 목적**: 실전 플레이에서는 재료통이 채워져 있으므로 수집 화면도 동일해야 함(항상 빈 재료통 = 모델이 학습할 일관된 가짜 단서). 요리사의 썰기/굽기 모션은 순간적 배경 노이즈라 미구현으로 결정 — 세세함 기준은 'AI 시야에서 실전과 체계적으로 달라지는 것만 제거'.
- **수정/추가된 파일**:
  - [ServeModeBinStocker.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBinStocker.cs) (신규) — 시작 시 + 매일 아침(DayStarted) 각 재료통을 무작위 60~100% 수준으로 입고. 본편 공개 API(AddStock — 택배 입고 통로)만 사용, 리플렉션 불필요
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정) — 컴포넌트 부착
- **세부 변경점**: 무작위 수준 입고로 '영업 중 자연스러운 재고 상태'의 다양성을 데이터에 포함. 기존 코드 변경 0건 유지.

### 🕒 [2026-07-22 15:30] - 재료통 입고가 비어 보이던 문제 수정 (실행 순서)
- **변경 목적**: 입고했는데 재료통이 빈 상태 — IngredientBin.Start()가 초기화 시 자식(재고 모형)을 전부 정리하는데, 스토커의 입고가 그보다 먼저 실행되면 채운 모형이 삭제됨.
- **수정/추가된 파일**: [ServeModeBinStocker.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBinStocker.cs) (수정)
- **세부 변경점**: Start를 코루틴으로 바꿔 1프레임 대기 후 입고 — 모든 초기화가 끝난 뒤 실행 보장.

### 🕒 [2026-07-22 15:44] - 간헐적 겹침 조사 (진행 중) + 진단 로그 추가
- **변경 목적**: 같은 세트 메뉴가 트레이에 따라 겹치기도 안 겹치기도 하는 간헐 문제. 씬 트레이 9개 슬롯 앵커 전수 조사 결과 전부 팀원 최종값(-0.34/-0.06/0.28)으로 정상 — 씬 데이터 문제 아님. 남은 용의자: 버거 조립 층 정렬 or 슬롯 오배정.
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
- **세부 변경점**: 적재 시 트레이 이름·배정 슬롯·앵커 로컬 x를 콘솔에 남기는 진단 로그 추가 — 겹침 재현 시 슬롯 오배정 여부를 즉시 판별 가능.

## 📌 3단계: 서빙 모드 조작 단순화 및 배식·오배식 규칙 개편

**사용자 지시 프롬프트 원문:**
> servemode 씬에서 작업 할 거야. 수정 사항은
> 1. 댄스 모드 뻬기
> 2. 스태미너 없애기, 달리기, 점프
> 3. 배선대에 자동으로 메뉴 순차적으로 올라가는 거 3초?? 정도 늦게 올라가게 하기
> 4. 배선대 위 트레이에 있는 메뉴는 합쳐져서 들 수 있게 (콜라는 안그러는 것 같은데 감자튀김이 따로 들어짐)
> 4-1 감자튀김이랑 햄버거 겹치는 거
> 5. 빨간색 표시된 부분만 ai가 건드릴 수 있도록 설정
> 잘못된 메뉴를 전달했을 때: 손님에게 잘못된 메뉴를 줌 → 잘못된 메뉴주면 먹고 화내면서 바로 나감(빈 트레이 남기고)

(후속 확인: 2번은 달리기·점프까지 제거, 3번은 "깔개로 트레이가 밀려 올라가는 이동"을 5초 지연, 5번의 빨간 부분 = 배선대 깔개(ServingMat) 스크린샷 확인)

**에이전트의 기술적 해결책 및 ADR 요약:**
- 기존 코드 무수정 원칙 유지 — 전부 ServeMode 전용 파일(신규 2, 수정 2)로 처리.
- 조작 단순화: 신규 ServeModePlayerTweaks가 본편 Player_Movement의 직렬화 필드(_danceKey/_dashKey/_jumpHeight/_jumpStaminaCost)를 리플렉션으로 주입해 댄스·대쉬·점프를 비활성화 (필드는 매 프레임 재독되므로 시작 시 1회 주입으로 충분). 스태미너 UI는 오브젝트 비활성화로 숨김.
- 깔개 이동 지연: AdvanceQueue에 "깔개 빔 + 맨 앞 트레이 존재" 조건 충족 시점부터 5초(인스펙터 조절) 타이머를 두는 방식 — 조건이 깨지면 리셋되는 단순 상태 기계.
- 트레이째 픽업: 오배식 원인은 자동 적재 음식(Packed_Fries 등)의 콜라이더가 조준 레이를 가로채는 것 — 자동 적재 음식의 콜라이더를 제거해 조준이 항상 트레이에 맞게 함 (본편의 "트레이 위 음식 개별 집기"는 서빙 모드에서 불필요).
- 깔개 전용 접근(빨간 부분): 본편 AI 탐색(InteractionSystem)과 플레이어 조준 모두 "켜진 콜라이더 없는 아이템 제외" 규약을 공유하는 점을 이용 — 배치 자리 트레이는 콜라이더를 꺼서 잠그고, 깔개로 올라갈 때(PlaceTrayOnMat) 되살려 깔개 위 트레이만 집을 수 있게 함. 기존 코드 수정 0건.
- 오배식 전달: 본편은 주문 불일치 트레이를 거절(TryServeFrom 실패 + IsGrumbling 점화)하므로, 신규 ServeModeWrongServeHandler가 IsGrumbling 상승 에지를 0.1초 폴링으로 감지 → 근처에서 음식 실린 트레이를 든 행위자를 찾아 본편 규약(PlaceTrayOnTable/ReceiveMeal 리플렉션 재사용)으로 강제 전달 → 3초 식사(State=Eating 강제, 타이머 봉인으로 본편 결제 경로 차단) → 주문 취소(결제 없음) + BecomeAngry/BeginLeaving 호출로 화내며 즉시 퇴장, FinishMeal 규약에 따라 빈 트레이만 테이블에 남음. 사람 서빙(F)과 AI 서빙(InteractionSystem.Serve)이 같은 판정을 지나므로 양쪽 모두 적용.
- 4-1(감튀·버거 겹침)은 원인 미확정 — 기존 진단 로그 유지, 음식 개별 집기 차단으로 유력 경로 하나 제거. 재현 시 로그로 슬롯 오배정 판별 예정.

### 🕒 [2026-07-23 12:48] - 서빙 모드 조작 단순화·깔개 규칙·오배식 퇴장 구현
- **변경 목적**: 데이터 수집 환경 정리 — 불필요 동작(댄스/대쉬/점프) 제거, 깔개(빨간 매트) 중심의 트레이 접근 규칙 확립, 오배식 시 손님 반응(먹고 화내며 퇴장) 추가.
- **수정/추가된 파일**:
  - [ServeModePlayerTweaks.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModePlayerTweaks.cs) (신규) — 댄스/대쉬/점프 비활성화(리플렉션 주입) + 스태미너 UI 숨김
  - [ServeModeWrongServeHandler.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeWrongServeHandler.cs) (신규) — 오배식 트레이 강제 전달 → 3초 식사 → 주문 취소 + 화내며 퇴장(빈 트레이 남김)
  - [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정) — 깔개 이동 5초 지연(_matAdvanceDelay), 자동 적재 음식 콜라이더 제거(트레이째 픽업), 배치 자리 트레이 콜라이더 잠금(깔개 위만 집기 가능)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정) — 신규 컴포넌트 2종 자동 부착
- **세부 변경점**:
  - AdvanceQueue: 깔개가 비고 다음 트레이가 준비된 시점부터 5초 경과 후에만 깔개로 이동 (조건 깨지면 타이머 리셋)
  - LoadFoods/BuildAssembledBurger: 적재 음식 콜라이더 전부 제거 — 조준 레이가 항상 트레이에 맞아 세트가 한 덩어리로 들림 (감튀만 따로 집히던 문제 해결)
  - SpawnCompletedTray: 배치 자리 트레이 콜라이더 비활성화 — 플레이어 조준·AI 탐색 양쪽에서 대기줄 트레이 집기 차단, PlaceTrayOnMat이 복원
  - 오배식 판정 신호(IsGrumbling)를 이용해 기존 코드 수정 없이 사람/AI 서빙 양쪽에 새 반응 적용

### 🕒 [2026-07-23 13:05] - 번호 기준 서빙 판정 + 오류 확률 하향
- **변경 목적**: (1) 같은 메뉴를 주문한 두 손님에게 번호가 다른 트레이를 줘도 정상 결제되는 문제 — 본편 서빙 판정이 음식 구성만 비교하고 번호표를 보지 않기 때문. 번호가 다르면 오배식 취급하도록 변경. (2) 플레이 체감상 오류 케이스가 너무 잦아 확률 하향.
- **수정/추가된 파일**:
  - [ServeModeWrongServeHandler.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeWrongServeHandler.cs) (수정) — 식사 시작(Eating) 에지 감지 추가: 전달된 트레이의 번호표(TrayOrderTag.Number)가 손님 주문 번호와 다르면, 본편 서빙이 성공했더라도 결제 경로(_stateTimer 만료)를 봉인하고 3초 후 화내며 퇴장 처리. 구성 불일치 경로와의 중복 처리는 _handled 집합으로 방지.
  - [OrderNumberManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/OrderNumberManager.cs) (수정) — 오입력/오배식 확률 각 10% → 5% (하나라도 틀릴 확률 약 19% → 약 9.8%)
- **세부 변경점**:
  - 번호 불일치 판정은 이미 완료(Complete)된 주문이어도 안전 — Order.Cancel은 완료 주문에 무동작이고, 결제(PayForMeal)는 봉인된 UpdateEating 만료 경로에서만 일어난다.
  - 트레이 슬롯 위치는 코드가 아니라 씬 데이터 — ServeMode.unity의 ServingTray_9/10/11 각각의 자식 TraySlot_1(-0.34)/TraySlot_2(-0.06)/TraySlot_3(0.28)이 앵커이며, 사용자가 직접 수정하기로 함.

### 🕒 [2026-07-23 13:20] - 감튀·버거 겹침 원인 규명 및 수정 (바운드 정렬 누락)
- **변경 목적**: 트레이 위 감자튀김이 버거를 파고드는 겹침이 계속 재현됨 (사용자 스크린샷 2장). 조사 결과 두 가지 확인: ① 사용자의 TraySlot 위치 수정이 씬에 저장된 적 없음(git diff 0건 — 플레이 모드 중 수정 추정), ② 자동 배식의 기계 메뉴(감튀/콜라)가 본편 수동 적재와 달리 바운드 정렬 없이 프리팹 피벗 기준으로 놓여, 피벗-메시 중심 어긋남만큼 옆 슬롯으로 밀림. 트레이 좌우 반전 상태에 따라 밀리는 방향이 바뀌어 간헐성 발생.
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
- **세부 변경점**:
  - LoadFoods 기계 메뉴 분기에서 본편 ServingTray.AlignToAnchor(렌더러 바운드 기준 수평 중심·바닥 정렬)를 리플렉션으로 재사용 — 자동 배식 담김새가 본편 수동 적재와 완전히 동일해짐.
  - 진단 로그(적재 슬롯·앵커 x)는 유지 — 재발 시 판별용.

### 🕒 [2026-07-23 13:40] - 간헐 겹침 진범 확정: 프리팹 트레이 8개의 슬롯 오버라이드 — 런타임 정규화로 해결
- **변경 목적**: 바운드 정렬 수정 후에도 겹침 재현(사용자 스크린샷·콘솔 로그). 로그의 "ServingTray_4"를 단서로 씬 재조사 — 씬에는 일반 오브젝트 트레이 3개(9/10/11) 외에 **프리팹 인스턴스 트레이 8개(ServingTray_1~8)** 가 더 있었고, 그중 일부에 슬롯 위치 오버라이드(TraySlot_1 x=+0.571, TraySlot_3 x=-0.525, y=0.03 등 제각각)가 저장되어 있었음. 어떤 트레이가 배식 순환에 걸리느냐에 따라 겹침 여부가 달라진 것. Maps(본편)에도 동일 오버라이드 존재 확인.
- **수정/추가된 파일**: [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
- **세부 변경점**:
  - NormalizeTrayAnchors 신설: 시작 시 씬의 모든 ServingTray 슬롯 앵커를 표준값(-0.34/-0.06/0.28, y 0.0687)으로 통일. 본편 반전 로직 캐시(_anchorBaseX/_anchorsFlipped)도 함께 갱신 — 위치만 바꾸면 반전 로직이 어긋난 캐시값으로 되돌리기 때문.
  - 씬 데이터를 고치지 않고 런타임 교정을 택한 이유: ServeMode 씬은 본 수집 직전 Maps에서 재복제할 예정이라 씬 수정은 재복제 때 유실됨. 런타임 정규화는 재복제에도 유효.
  - 호출 순서: TopUpTrays(복제)보다 먼저 실행해 복제본이 어긋난 값을 물려받지 않게 함.
  - LoadFoods 직후 배치 결과 자동 검증(LogTrayLayout) 추가 — 품목별 슬롯/앵커/바운드 로그 + 바운드 침범 시 "⚠ 겹침 감지" 경고.
  - 참고: 본편 Maps에도 같은 오버라이드가 있어 본편 서빙에서도 재현될 수 있음 — 팀 공유 필요 (본편 씬은 무수정 원칙상 건드리지 않음).

### 🕒 [2026-07-23 13:55] - 빈 트레이 좌석에 새 손님 착석하는 문제 수정 (좌석 가드 재설계)
- **변경 목적**: 빈 트레이가 안 치워진 좌석에 새 손님이 앉는 문제 재발. 기존 가드는 "좌석이 풀리는 순간을 0.25초 폴링으로 감지해 재잠금"하는 방식인데, 본편 스포너가 좌석이 풀린 같은 프레임에 대기 손님을 즉시 배정하면 가드가 항상 지는 경쟁 상태(race) — Seat가 단순 bool이라 선점 우선권도 없음. 오배식 퇴장(트레이 남기는 손님 급증)으로 이 틈이 드러남.
- **수정/추가된 파일**: [ServeModeSeatGuard.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeSeatGuard.cs) (재설계)
- **세부 변경점**:
  - 전략 교체: "풀리면 재잠금" → "아예 풀리지 않게". 트레이가 서빙된 손님의 _seat 참조를 가드의 더미 Seat로 리플렉션 교체 — 손님이 어떤 경로로 떠나든 Release()는 더미가 받고, 진짜 좌석은 점유 유지. 트레이가 치워지는 순간 가드가 직접 Release. 경쟁 창(race window) 자체가 소멸.
  - 안전성 근거: _seat은 Customer 내부에서만 사용 — 착석 이동(교체 이전 시점)과 퇴장 반납(더미가 흡수)뿐. 퇴장 동선 경유지는 착석 시점에 미리 계산·저장되어 좌석 참조와 무관. 스포너의 좌석 후보는 씬 직렬화 배열이라 더미가 배정 대상이 될 수 없음.
  - 교체 타이밍: 식사 시간이 최소 3초라 0.25초 폴링으로 충분.

### 🕒 [2026-07-23 14:10] - 음식 실린 트레이가 손님 없이 남는 문제 진단·수정 (초과 품목 잔여)
- **변경 목적**: 손님 없는 테이블에 감튀+콜라 실린 트레이가 남는 현상(사용자 리포트). 진단: 인내심 소진 아님(음식을 받은 적 없는 손님은 트레이를 남길 수 없음). 원인은 본편 서빙 판정의 허용 범위 — 주문 품목이 트레이에 다 있으면 초과 품목이 있어도 서빙 성공. 세트 트레이(버거+감튀+콜라)를 버거 단품 손님에게 서빙하면 버거만 식사 정리(FinishMeal)되고 감튀·콜라는 트레이에 남은 채 손님이 퇴장(번호 불일치면 오배식 퇴장).
- **수정/추가된 파일**: [ServeModeWrongServeHandler.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeWrongServeHandler.cs) (수정)
- **세부 변경점**:
  - FinishWrongMeal 퇴장 처리 후 CleanLeftoverFoods 호출 — 트레이 잔여 적재물(_loadedItems)을 전부 제거해 "빈 트레이만 남기고 퇴장" 규약 유지.
  - 트레이 참조는 BeginLeaving(FinishMeal이 _deliveredTray를 정리) 전에 확보.
  - 부수 효과 예방: 잔여 음식이 실린 트레이가 스택에 반납될 때 다음 배식의 슬롯 배정이 밀리는 2차 문제 차단.

### 🕒 [2026-07-23 14:20] - 식사 종료 시 트레이 잔여 음식 전부 정리 (단일 규칙화)
- **변경 목적**: 사용자 요청 — 잘못된 메뉴를 받은 손님이 "자기가 시킨 것만 먹고" 나가는 게 아니라 준 것을 다 먹고 무조건 빈 트레이만 남게. 직전 수정(오배식 퇴장 경로에만 잔여 정리)을 일반화 — 번호가 우연히 일치해 정상 결제되는 초과 품목 케이스 등 모든 경로를 포괄.
- **수정/추가된 파일**: [ServeModeWrongServeHandler.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeWrongServeHandler.cs) (수정)
- **세부 변경점**:
  - 식사 시작 에지에서 손님→트레이 짝 기록(RegisterEatingTray — FinishMeal이 참조를 지우기 전에 확보), 식사 종료(Eating 이탈/손님 소멸) 감지 시 트레이 잔여 적재물 전부 제거(CleanTraysOfFinishedEaters).
  - 정상 식사·오배식 퇴장·마감 강제 퇴장 어떤 경로든 "떠난 자리에는 빈 트레이만"이 단일 규칙으로 보장됨.
  - FinishWrongMeal의 개별 잔여 정리 코드는 공통 규칙과 중복이라 제거(DRY).

---

## 📌 4단계: 온디바이스 TTS(Supertonic) 도입 타당성 검토

### 지시 프롬프트 원문
1. "https://github.com/supertone-inc/supertonic 이거 빌드해서 테스트해보고싶은데 어떻게 해야 해? 해줘"
2. "한국어 여성만 있는 거 다 예시로 볼 수 있게 해줘"
3. "f2 좋은데 그걸로 우리 게임에 맞는 느낌으로 예시 문장들 좀 더 뽑아줘"
4. "라이선스 문제는 없어?"
5. "우리 게임에서 ai 모델에게 적용시켜서 텍스트로 나오는 걸 음성으로 받을건데 그거 해도 돼?"
6. "스팀 출시해서 돈 받고 팔건데"
7. "실시간으로 ai가 이야기하는 재미의 게임이라면 우리가 준비해야할 거가 뭘"
8. "비용은 얼마나 들어?"

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**검증 결과**: Supertonic-3(ONNX 기반 다국어 TTS)을 `C:\supertonic`에 독립 설치·빌드하여 한국어 합성 동작을 확인. 4개 모델 파이프라인(text_encoder → duration_predictor → vector_estimator → vocoder, 총 395MB)이며 `vector_estimator`가 확산 모델 계열이라 `total_step` 파라미터가 품질/속도를 선형 트레이드오프한다. CPU 실측 지연은 짧은 게임 대사 1줄 기준 **0.71~0.78초**.

**ADR-1 — TTS는 클라이언트가 아닌 서버(기존 GPU Pod)에 배치한다.**
`ai_prd.md`의 자가 호스팅 스택(X-VLA + Qwen3-VL-8B + Whisper, vLLM/WebSocket)에 Supertonic을 동거시킨다. 근거: ① C# 예제가 `net9.0` 타깃이라 Unity(Mono/IL2CPP)에 직접 이식 불가 — 서버 배치로 Unity ONNX 통합 자체를 회피 ② `VlaInferenceClient`의 WebSocket 패턴을 그대로 복제해 오디오 바이트만 수신하면 되므로 클라이언트 신규 개발 최소 ③ A40 48GB 기준 380MB 추가는 무시 가능(기존 스택 ~20GB) ④ 빌드 용량 증가 0.

**ADR-2 — `.onnx` 모델을 게임 빌드에 동봉하지 않는다 (원칙).**
모델 라이선스가 BigScience **OpenRAIL-M**으로, 기존 스택 전 구성요소(Apache 2.0 / MIT)와 성격이 다르다. 4조는 Model을 Distribution할 때 ① EULA에 Attachment A 용도제한을 **집행 가능한 조항으로** 삽입 ② 라이선스 사본 제공 ③ 수정 파일 고지 ④ 고지 유지를 요구한다. 클라이언트 미동봉으로 이 부담을 회피하고, 동시에 Steam 심사에서 "가드레일이 서버측에 있어 개발사가 100% 통제한다"는 유리한 소명 논리를 확보한다. 단 정의 (g)가 hosted service도 Distribution에 포함하므로, 유료 출시 시 4a는 보수적으로 이행할 것.

**ADR-3 — 폴백 대사는 사전 렌더링 wav로 준비한다.**
가드레일 필터 위반 시 재생할 안전 대사 + 지연 은폐용 필러 사운드를 미리 합성해 에셋화. 6조에 따라 생성된 오디오의 권리는 당사에 있으며 로열티 의무가 없다.

**핵심 리스크 식별 (미해결)**: 비용 구조가 買い切り 판매와 미스매치. Pod 가동 시간이 곧 비용이며 출시 후에는 스위치가 플레이어 손에 있다. **A40 1대당 동시 수용 플레이어 수**가 운영비를 4~5배 좌우하는 단일 변수인데 미측정 상태 — X-VLA 상주 10Hz 루프가 병목. 파인튜닝 본격 착수 전 측정 권고.

### 🕒 [2026-08-04 10:18] - 온디바이스 TTS(Supertonic) 도입 타당성 검토 (조사 전용 — 본 저장소 무수정)
- **변경 목적**: 게임 내 AI NPC의 실시간 발화 기능 도입 가능 여부를 기술·라이선스·비용 세 축으로 사전 검증. 유료 Steam 출시를 전제로 함.
- **수정/추가된 파일**: **없음** — `C:\mainproject` 내 소스코드·에셋 변경 0건. 검증 산출물은 전부 저장소 외부(`C:\supertonic`)에 격리 생성. 후속 PRD 갱신([ai_prd.md](file:///C:/mainproject/ai_prd.md) §11·§12·§14·§15)은 사용자 승인 대기 중.
- **세부 변경점**:
  - **환경 구축**: `C:\supertonic`에 저장소 클론 + HuggingFace `Supertone/supertonic-3` 모델(395MB) LFS 취득 + `uv sync`(의존성 39종). 한국어/영어 합성 정상 동작 확인.
  - **보이스 선정**: 한국어 여성 F1~F5를 동일 문장·동일 파라미터로 합성해 비교, **F2 채택**. 참고: `voice_styles/*.json`은 실수 임베딩 벡터 단일 필드로 성별 메타데이터가 없어 F/M 접두사의 의미는 문서상 미확인(관례 추정).
  - **대사 샘플 15종 생성**: 게임 메뉴 데이터(`ScriptableObjects/Menu/*.asset`의 `displayName` 8종)를 그대로 인용해 주문/대기/수령/오배식/퇴장/시스템안내 상황별 대사 생성. 숫자는 TTS 읽기 규칙 불안정 구간을 회피하려 한글로 표기("30초"→"삼십 초").
  - **라이선스 분석**: 예제 코드 MIT / 모델 OpenRAIL-M. 6조로 출력물 권리는 당사 귀속·로열티 없음, Attachment A에 비상업 조항 없어 **유료 판매 가능**. 단 9조가 NON-INFRINGEMENT 보증을 명시 배제하고 10조가 배상책임을 전면 배제 — 음성은 퍼블리시티권과 맞닿아 Apache 2.0 모델과 리스크 성격이 다름.
  - **Steam 심사 요건 확인**: 실시간 생성은 Valve의 **Live-Generated** 등급에 해당, 가드레일 소명 자료 제출 필요. 공시는 상점 페이지에 공개 표시되며 오버레이 신고 기능에 따른 운영 부담 수반.
  - **지연 예산 식별**: STT → Qwen → TTS 직렬 누적으로 2~4초 예상. 문장 단위 스트리밍 파이프라이닝(첫 문장 완성 즉시 TTS 착수)이 필수 대응. §14 NFR에 "발화 종료 → 첫 오디오 재생" p99 기준 신설 필요.
  - **비용 분석**: TTS **한계비용 0**(기존 Pod 동거, 파인튜닝 불요). 실제 비용은 Pod 가동 시간이며 RunPod A40 $0.44/hr 가정은 현행 시세로 재확인됨. $15 판매가·Steam 수수료 30% 기준 손익분기는 전용 Pod(1인 1팟) 시 **약 24 플레이 시간**, 5인 공유 시 약 119시간.

---

## 📌 5단계: 주문서 HUD 영수증 스타일 개편

**사용자 지시 프롬프트 원문**:
> c 아래에 mainproject 안에 incoming 폴더에 있는 png파일 확인해. 내 게임에 오른쪽 위에 메뉴 주문 들어오면 뜨는 ui를 저렇게 변경하고 싶어

**기술적 해결책 및 ADR 요약**:
- **ADR-1 — 크로마키 소스의 오프라인 전처리.** incoming의 PNG 4장(영수증 프레임·햄버거·감자튀김·콜라)은 초록 배경이 불투명 픽셀로 구워진 상태라 런타임 셰이더 키잉 대신 Python(PIL) 일회성 전처리로 알파 변환(greenness = G − max(R,B) 소프트 임계 + despill). 결과물만 저장소에 커밋해 런타임 비용 0.
- **ADR-2 — 헤더 상태색은 흰색 마스크 × Image.color 곱셈 틴트로 재현.** 프레임에 구워진 주황 헤더 위에, 헤더 밴드만 흰색으로 추출한 동일 캔버스 마스크 스프라이트를 겹치고 UGUI의 버텍스 컬러 곱셈으로 대기(주황)/조리중(파랑)/취소(빨강)를 입힌다. 기존 상태 전이 로직(`ticket.Header.color` 대입)을 한 줄도 바꾸지 않고 비주얼만 교체하는 개방-폐쇄 원칙(OCP)적 접근.
- **ADR-3 — 에셋 로딩은 기존 `Resources/UI/Ingredients` 패턴 답습.** OrderTicketUI가 프리팹 없이 코드로 캔버스를 조립하는 구조라 SerializeField 주입이 불가능하므로, 프로젝트에 이미 존재하는 `Resources.Load<Sprite>` 관례를 따라 `Resources/UI/OrderTicket/`에 배치. .meta는 기존 Ingredients의 TextureImporter 설정(Sprite 모드)을 템플릿으로 새 GUID를 발급해 수기 생성(팀 규칙 6-1: meta 동반 커밋).
- **아이콘 매핑**: `menuId` 기준 `cola`→콜라, `fries`→감자튀김, 그 외(burger 계열·chicken)→햄버거 아이콘. 치킨 전용 아이콘은 추후 소스 수급 시 `GetMenuIcon()` 분기 한 줄 추가로 확장.

### 🕒 [2026-08-05 14:12] - 주문서 HUD 영수증 스타일 개편
- **변경 목적**: 우상단 주문서 HUD가 단색 사각형+텍스트로 밋밋했던 것을, 제공받은 영수증 컨셉 이미지(주황 헤더·점선·품목 아이콘·톱니 하단)와 동일한 룩으로 교체.
- **수정/추가된 파일**:
  - [OrderTicketUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderTicketUI.cs) (수정)
  - [TicketFrame.png](file:///C:/mainproject/Assets/_Project/Resources/UI/OrderTicket/TicketFrame.png) 외 TicketHeader/IconBurger/IconFries/IconCola.png 및 각 .meta, 폴더 .meta (신규)
- **세부 변경점**:
  - 이미지 전처리: 크로마키 제거·여백 트림 후 프레임 400×476px, 아이콘 128px로 축소 저장. 헤더 밴드(측정값: 높이 방향 3.0%~22.2%)를 흰색 마스크로 별도 추출.
  - 주문서 크기를 150×96 → 150×178(스프라이트 원본 비율 0.84)로 변경하고 배경 Image를 프레임 스프라이트로 교체. 스프라이트 누락 시 기존 단색 룩으로 폴백하는 방어 분기 유지.
  - 본문을 "이름 줄바꿈 나열" 방식에서 품목별 [아이콘(22px) + 한글 이름] 행 목록(행높이 28, 점선 아래 y=64 시작)으로 재구성 (`CreateItemRow`/`GetMenuIcon` 신설).
  - 헤더 번호 17pt→22pt, 상태 문구 12pt→14pt Bold로 확대. 인내심 게이지는 하단 중앙(80×8, y=22)으로 이동 — 초록→빨강 동기화 로직은 무변경.
  - 등장 슬라이드/취소 페이드/재정렬 로직 무변경. 레이아웃 상수를 실제 스프라이트에 합성한 미리보기 이미지로 사전 검증 완료.

### 🕒 [2026-08-05 14:26] - 주문서 HUD 디테일 조정 (1.3배 확대·3칸 게이지·SB어그로체)
- **변경 목적**: 사용자 피드백 반영 — 인내심 게이지가 얇고 짧아 시인성이 낮고, 주문서 전체가 작으며, 폰트가 ESC 설정창(SB어그로체)과 달라 톤이 어긋남.
- **수정/추가된 파일**:
  - [OrderTicketUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderTicketUI.cs) (수정)
  - [SBAggroB.ttf](file:///C:/mainproject/Assets/_Project/Resources/UI/Fonts/SBAggroB.ttf) + .meta, Fonts 폴더 .meta (신규 — 원본 `Assets/SBAggroB.ttf`의 복사본. 코드 조립형 HUD는 인스펙터 주입이 불가해 `Resources.Load<Font>` 경로가 필요하며, 원본 이동 시 Popup_Setting/MainMenu 참조 위험이 있어 복사로 격리)
- **세부 변경점**:
  - 레이아웃 상수 일괄 1.3배: 주문서 150×178 → 195×232, 헤더/점선/행높이/아이콘/폰트 크기 및 인셋 동비율 확대.
  - 인내심 게이지 단일 바(80×8) → 3칸 분할 바(전체 140×14, 칸 간격 4)로 교체. `TicketView.PatienceFill`을 `Image[] PatienceFills`로 바꾸고, Update에서 전체 비율 p를 칸 i에 `clamp01(p·3−i)`로 배분(왼쪽 칸부터 차오르고 빈 칸은 숨김). 초록→빨강 색 보간은 유지.
  - 폰트를 LegacyRuntime(Arial) → SB어그로체B로 교체. 자체 볼드 웨이트이므로 FontStyle은 Bold → Normal로 조정, 미로드 시 기본 폰트 폴백.

### 🕒 [2026-08-05 14:31] - 주문서 HUD 폰트 원복 (SB어그로체 → 기본 폰트)
- **변경 목적**: 사용자 피드백 — 어그로체 적용 결과가 기대와 달라 이전 기본 폰트(LegacyRuntime) 룩으로 되돌림. 1.3배 확대와 3칸 게이지는 유지.
- **수정/추가된 파일**:
  - [OrderTicketUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderTicketUI.cs) (수정)
  - `Assets/_Project/Resources/UI/Fonts/` (삭제 — 직전 작업에서 복사한 SBAggroB.ttf 사본과 .meta 일괄 제거, 원본 `Assets/SBAggroB.ttf`는 무관)
- **세부 변경점**:
  - Awake의 폰트 로드를 `Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")` 단일 경로로 원복.
  - 어그로체 전제로 Normal로 낮췄던 FontStyle을 다시 Bold로 복원 (번호/상태/품목 텍스트, 크기는 확대값 유지).

### 🕒 [2026-08-05 14:35] - 품목 아이콘 광학 크기 균등화 + 대걸레 타격 범위 확대
- **변경 목적**: ① 햄버거/감자튀김/콜라 아이콘이 원본 비율 그대로 박스에 맞춰져 시각적 크기가 제각각(햄버거가 콜라 대비 면적 약 2배)이라는 피드백. ② 대걸레 스윙이 화면상 닿아 보이는데 타격 판정이 안 되는 문제 — 판정 거리가 모션의 시각적 리치보다 짧음.
- **수정/추가된 파일**:
  - [IconBurger.png](file:///C:/mainproject/Assets/_Project/Resources/UI/OrderTicket/IconBurger.png) 외 IconFries/IconCola.png (재생성 — .meta/GUID 불변)
  - [OrderTicketUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/OrderTicketUI.cs) (수정)
  - [Player_MopCleaning.cs](file:///C:/mainproject/Assets/Scripts/Player_MopCleaning.cs) (수정)
- **세부 변경점**:
  - 아이콘 균등화: 글리프별 불투명 픽셀 면적을 측정해, fit-box 방식과 완전 면적 균등(equal-area)의 **기하평균 블렌드**로 캔버스 내 스케일을 보정(햄버거 0.814 / 감자튀김 0.889 / 콜라 1.0 높이 비율). 완전 균등은 밀도 높은 햄버거가 과도하게 축소되는 부작용이 있어 50% 블렌드 채택.
  - UI 아이콘 박스 29→33px, 아이콘 중심 x 18→20, 품목 텍스트 시작 44→46으로 미세 조정.
  - 대걸레 타격: `_whackRange` 기본값 1.8 → 2.4m (부채꼴 각도 120°는 유지). Player/AI 프리팹에 `_whackRange`가 직렬화돼 있지 않아(필드 추가 후 프리팹 미저장) 코드 기본값이 그대로 적용됨을 확인 — 추후 에디터에서 프리팹을 재저장하면 그 시점 값으로 고정되므로 주의.

---

## 📌 6단계: 상태 HUD(일차/시간/돈) 리디자인 — 에셋 선행 제작

**사용자 지시 프롬프트 원문**:
> ui 에셋 만들 건데, 일차, 돈, 시간을 뜨게 해야 해. 일차는 Day 1, 2 요론 식으로 뜨게 하고 싶고 시간은 시계로 해야하나 고민되네. 돈도 어떻게 해야할지 고민되는데 너가 디자인 좀 해줘 → (시안 3종 중 C안 선택) → 저거 에셋으로 게임에 적용하려면 하나하나 다 나눠서 이미지 만들어야 하나? 팀원꺼 받아오기 전에 실 개발 들어가기 전에 할 수 있는 건 미리 해두자

**기술적 해결책 및 ADR 요약**:
- **디자인 확정 — C안(시계 겹침 하이브리드)**: 크림 카드 + 주황 헤더(DAY N/영업 상태 배지) + 디지털 시간 + 코인/금액, 카드 왼쪽에 아날로그 시계를 반 겹침. 시계 안쪽 주황 링이 영업시간 진행률을 표시(바늘=분위기, 링=마감 압박 게이지). 주문서 영수증과 같은 아트 문법(굵은 진갈색 테두리 + 흰 외곽 스트로크)으로 통일.
- **ADR-1 — 낱장 분리 기준은 "런타임에 변하는가"**: 정적 요소(카드+헤더, 시계판+눈금, 코인+$ 각인)는 각 1장으로 통합, 동적 요소만 분리 — 시침/분침(회전), 진행률 링(Image Radial360 fill), 배지(흰색 1장 → 상태별 틴트). 텍스트(DAY/시각/금액/상태문구)는 전부 런타임 Text.
- **ADR-2 — 시계 레이어 5장(판/링/시침/분침/중심캡)은 전부 380×380 동일 캔버스에 굽는다**: 유니티에서 같은 RectTransform 크기로 겹치기만 하면 정렬이 끝나고, 바늘의 회전 피벗이 자동으로 캔버스 중심(0.5,0.5)과 일치한다. 텍스처 낭비(투명 여백)는 소량이지만 정렬 실수 가능성을 구조적으로 제거.
- **ADR-3 — 코드 착수 보류**: 팀원 작업물 pull 전이라 기존 파일(TimeHudUI.cs/MoneyHudUI.cs) 수정은 대기. 신규 폴더 추가는 병합 충돌이 원천적으로 불가능하므로 에셋만 선행 커밋 가능 상태로 준비. 적용 시 TimeHudUI가 카드+시계, MoneyHudUI가 코인+금액 행을 맡는 기존 2-컴포넌트 구조 유지 예정 (진행률 = (CurrentHour-OPEN_HOUR)/(CLOSE_HOUR-OPEN_HOUR), TimeManager.CurrentHour 사용).

### 🕒 [2026-08-05 15:08] - 상태 HUD 스프라이트 8종 선행 제작 (코드 무수정)
- **변경 목적**: C안 확정에 따라, 팀원 작업물 병합 전에 충돌 위험이 없는 신규 에셋만 미리 제작.
- **수정/추가된 파일**: [Assets/_Project/Resources/UI/StatusHud/](file:///C:/mainproject/Assets/_Project/Resources/UI/StatusHud) (신규 폴더) — HudCard(680×420)/ClockFace/ClockRing/ClockHandHour/ClockHandMinute/ClockCap(각 380×380)/Coin(108×108)/Badge(176×80).png + 각 .meta(신규 GUID) + 폴더 .meta. 기존 파일 변경 0건.
- **세부 변경점**:
  - PIL로 처음 C안 스타일 그대로 8종 낱장 베이크 (UI 기준 크기의 2배 해상도).
  - 낱장만으로 원 시안을 재조립(13:18, 링 55%)해 컷 분리가 올바름을 사전 검증.
  - 다음 단계(팀원 pull 이후): TimeHudUI/MoneyHudUI를 스프라이트 기반으로 개편.

### 🕒 [2026-08-05 15:14] - 코인 스프라이트 $ 각인 중앙 정렬 보정
- **변경 목적**: 사용자 피드백 — Coin.png의 $ 표시가 중심에서 우하단으로 치우침 (폰트 메트릭 기준 정렬과 실제 글리프 픽셀의 편차).
- **수정/추가된 파일**: [Coin.png](file:///C:/mainproject/Assets/_Project/Resources/UI/StatusHud/Coin.png) (재생성 — GUID 불변)
- **세부 변경점**: $ 글리프의 실제 픽셀 bbox를 측정해 중심 편차(x −1px, y −4.5px)를 보정한 위치로 다시 베이크. 십자선 확대본으로 검증.

### 🕒 [2026-08-05 15:59] - 상태 HUD C안 적용 (TimeHudUI/MoneyHudUI 개편)
- **변경 목적**: 6단계에서 선행 제작한 StatusHud 스프라이트를 실제 HUD에 적용. 사용자 지시에 따라 서브모드/학습 관련 파일은 일절 미접촉, UI 2개 파일만 수정.
- **수정/추가된 파일**:
  - [TimeHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeHudUI.cs) (전면 개편)
  - [MoneyHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyHudUI.cs) (전면 개편)
- **세부 변경점**:
  - TimeHudUI: 반투명 검정 패널 → 카드 스프라이트 기반으로 교체. DAY N(헤더)/디지털 시각/상태 배지(흰 스프라이트 틴트: 준비중 하늘·영업중 초록·주문마감 주황·마감 빨강)/아날로그 시계 5레이어(판·진행률 링·시침·분침·캡, 380px 동일 캔버스 스프라이트를 같은 Rect에 겹침) 구성. 링은 Image Radial360(Top, 시계방향) fill로 영업시간(10~18시) 경과율, 바늘은 CurrentHour 기반 z회전. 마감 후 남은 주문 건수는 카드 아래 캡션으로 이동.
  - MoneyHudUI: 별도 패널 제거, TimeHudUI의 공개 레이아웃 상수(CARD_X/CARD_Y/MONEY_ROW_Y)를 참조해 카드 돈 행에 코인+금액을 겹쳐 그림(캔버스 sortingOrder 6). $ 기호는 코인 각인으로 대체해 숫자만 표시. "+$N" 수입 연출과 F10 치트는 로직 무변경 유지.
  - 씬 5곳에 구 색상 필드(_openColor 등)가 직렬화돼 있어 새 기본값이 무시되는 문제를 피하려고 색상 필드를 전부 새 이름(_badge*, _amountColor)으로 교체 — 씬 파일 무수정으로 해결.

### 🕒 [2026-08-05 16:05] - 상태 HUD 배지 라벨 앵커 버그 수정 + 전체 0.7배 축소
- **변경 목적**: 사용자 피드백 — ① 배지 문구("준비중")가 배지 밖으로 이탈(레이아웃 헬퍼가 앵커를 부모 좌상단으로 고정하는데 라벨 위치를 (0,0)으로 지정해 모서리에 정렬된 버그) ② HUD 전체가 화면 대비 과대.
- **수정/추가된 파일**:
  - [TimeHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/TimeHudUI.cs) (수정)
  - [MoneyHudUI.cs](file:///C:/mainproject/Assets/_Project/Scripts/Gameplay/MoneyHudUI.cs) (수정)
- **세부 변경점**:
  - 배지 라벨 위치를 (0,0) → (44,-20)(배지 중앙)으로 교정.
  - 공용 스케일 상수 `HUD_SCALE = 0.7` 신설 — 디자인 원본 수치(340×210 등)는 그대로 두고 카드 루트와 MoneyHudUI 컨테이너의 localScale로 일괄 축소. 좌표 재산정 없이 한 상수로 크기 조절 가능.
  - MoneyHudUI를 화면 절대좌표 배치 → 카드와 동일 위치/스케일의 컨테이너 내부 카드 로컬 좌표 배치로 변경 (스케일 변경 시에도 자동 정렬).
  - 시계 돌출량이 스케일을 타므로 CARD_X 112 → 82로 보정 (왼쪽 여백 16 유지).

## 📌 7단계: 데모 트랙 FSM 모델 전환 리허설 (로컬 전용, 미커밋)

- **사용자 지시 프롬프트**: "이 모델(TeamMechu/xvla-FSM-serve-tray) 사용해서 데모 트랙 테스트했던 거 이어서 리허설 하고싶어. navmesh 섞어서 하는 버전으루." + "팀원들이랑 공유할 필요가 없고 그냥 로컬에서 돌리고 확인만 하면 되는데" (2026-08-05)
- **기술적 해결책 및 ADR**:
  - 데모 트랙 산출물은 demo-track 브랜치에만 있고 FSM 파이프라인은 main에만 있는 분단 상황. 머지 대신 `git restore --source=demo-track`으로 데모 파일만 main 워킹트리에 반입(커밋 없음) — 로컬 확인 목적에 부합하고 팀 이력 오염 없음.
  - TeleopEvalRunner.cs는 양 브랜치가 수정(충돌 소지)했으나 데모 코드가 public 멤버만 쓰므로 main 버전(이진영 태그 소멸 진단 포함) 유지. ServeMode.unity 차이는 ServingTray 신규 필드의 디폴트 재직렬화 노이즈로 판정, 미반입.
  - FSM 지시문 규약 전환: V2의 `VISUAL_HINT` 매 프레임 갱신 제거, `serve customer {N} TASK_STAGE=SERVE VLM_RESULT=TARGET_CONFIRMED` 1회 설정. NavMesh가 탐색·접근을 끝낸 시점이므로 FSM 관점 단계는 SERVE. 서버는 serve_xvla_FSM.py를 `--port 8765`로 구동해 Unity 주소 무변경.
  - private 모델 접근: fine-grained 토큰의 Org permissions(TeamMechu 읽기) 추가로 해결.

### 🕒 [2026-08-05 16:49] - FSM 모델 데모 리허설 1차 배치 (성공 7/10)
- **변경 목적**: xvla-FSM-serve-tray(팀 신규 학습 모델)로 NavMesh+핸드오프 데모 파이프라인 재검증.
- **수정/추가된 파일**: [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 로컬 전용, 커밋 금지) 외 demo-track 반입 파일 일체(미커밋 유지).
- **세부 변경점**:
  - 핸드오프 지시문을 FSM 규약으로 교체, 매 프레임 힌트 갱신 루프 제거(힌트 분포 집계는 진단용 유지).
  - 1차 배치(n=10, 손님 3명 실전 밀도): **성공 7/10, 오배달 1/10** — V2 최고 기록(4/10, 오배달 3) 대비 대폭 개선. 시연 기회 3회 연출 기준 성공 확률 ~97%.
  - 실패 패턴: timeout 시도는 힌트 NV(타깃 화면 이탈) 3000틱+ — 모델이 손님을 놓치고 배회. 재시도 1회 규칙이 유효하게 구제.
  - 진단 로그의 발화 수 음수 표기(InteractFireCount 시도 간 리셋에 의한 차분 오류)는 통계 표시 버그로 확인, 결과 판정 무영향.

### 🕒 [2026-08-05 17:20] - FSM 데모 리허설 2차 배치 (성공 6/10, 오배달 0)
- **변경 목적**: 1차 배치 7/10의 재현성 확인 (동일 설정: n=10, 손님 3명).
- **수정/추가된 파일**: 코드 변경 없음 (측정만).
- **세부 변경점**:
  - 합산 13/20(65%), 오배달 1/20. 시연 기회 3회 연출 기준 성공 ~96%.
  - 실패 4판 전부 재시도 소진(30초×2) — 힌트 NV 2500틱+ 공통. 초반 타깃 화면 포착 여부가 판의 성패를 결정.
  - FSM의 실패 양상은 "못 주고 배회"로, V2의 "오배달"보다 데모 연출상 안전 (컷 가능).

### 🕒 [2026-08-05 18:05] - FSM 데모 리허설 3차 배치 (성공 6/10, 오배달 3)
- **변경 목적**: 재현성 확인 3차 (동일 설정).
- **수정/추가된 파일**: 코드 변경 없음 (측정만).
- **세부 변경점**:
  - 누적 19/30(63%), 오배달 4/30(13%). 성공률은 배치 간 안정(7/6/6), 오배달은 변동 큼(1/0/3).
  - 오배달 패턴: 배회(NV 수백~2000틱) 후 발생 — 타깃을 놓친 뒤 눈에 띈 다른 손님에게 서빙. 3건 중 2건이 타임아웃 후 재시도에서 발생 — 재시도는 성공도 구제하지만(3건) 오배달 위험도 동반.
  - "FSM 실패는 전부 무해한 배회"라는 2차까지의 관찰은 수정 필요 — 오배달 리스크 상존(13%). 시연 3회 기준 오배달 1회 이상 목격 확률 ~34% → 데모 연출로 타깃 주변 좌석 비우기(기존 우선순위 ②) 재부상.

### 🕒 [2026-08-05 18:40] - 4차 배치 중단 — FSM 서버 무응답 결함 재발 진단
- **변경 목적**: 4차 배치 중 클라이언트 "요청 응답 3초 초과" 경고 연발 → 서버 영구 무응답. 원인 진단 후 금일 리허설 종료 (3차까지 유효, 누적 19/30).
- **수정/추가된 파일**: 없음 (진단만, 서버 프로세스 종료).
- **세부 변경점**:
  - 진단: GPU/드라이버 정상(TDR 아님), 헬스 엔드포인트 정상 응답. 서버 로그에 "클라이언트 접속"이 종료 없이 5건 누적 — 동시 접속 상태.
  - 근본 원인: serve_xvla_FSM.py의 create_app이 자체 websocket 핸들러에서 infer_chunk를 **직렬화 잠금 없이** run_in_executor로 호출. 직렬화 잠금 패치는 serve_xvla.py의 자체 핸들러 내부에 있어 FSM 경로에는 미적용 — "동시 추론 호출 → 영구 무응답" 기지(旣知) 결함이 FSM 서버에서 재발한 것. 클라이언트의 3초 재요청 정책이 지연 순간에 동시 호출을 유발.
  - 재발 방지책(미적용): serve_xvla_FSM.create_app에 asyncio.Lock으로 추론 직렬화 추가(레거시 패치와 동일 패턴, ~5줄). 팀 공유 필요 — FSM 서버 쓰는 전원이 같은 지뢰 위에 있음.

### 🕒 [2026-08-05 19:30] - 4차 배치(잠금 패치 검증) — 성공 5/10, 오배달 2
- **변경 목적**: 직렬화 잠금 패치 후 재발 여부 검증 + 수치 누적.
- **수정/추가된 파일**: 코드 변경 없음 (측정만).
- **세부 변경점**:
  - **패치 검증 성공**: 3초 재요청 경고(언더플로 271틱 정체 포함)가 여러 번 발생했으나 서버가 매번 회복, 배치 완주. 패치 전에는 동일 상황에서 영구 무응답.
  - 누적 24/40(60%), 오배달 6/40(15%). 배치별 성공 7/6/6/5 — 60% 수렴.
  - 특이 판: 힌트 C 3497/3497틱(30초 내내 정면)인데 발화 0 — 정체 구간에 청크 미도착으로 캐릭터 동결. 이 실패는 모델이 아닌 인프라 요인. 간헐 수 초 정체의 근본 원인(추론 1회 급증)은 미해결.
  - 사용자 제기: 게임에 DayNightVisuals 낮-밤 조명 시스템 존재 — 현 수치는 "10시(개점) 조명" 조건부. 시연을 개점 리셋 직후로 고정하거나, 일몰(17시대) 배치로 조명 민감도 실측 필요.

### 🕒 [2026-08-05 20:10] - 5차 배치 — 동일 조건 측정 종료 (최종 30/50, 60%)
- **변경 목적**: 동일 조건(10시 조명, 손님 3명, 재시도 1회) 측정 마감.
- **수정/추가된 파일**: 코드 변경 없음 (측정만).
- **세부 변경점**:
  - 5차 6/10·오배달 2. **최종 누적 성공 30/50(60% ±14%p), 오배달 8/50(16%)**. 배치별 7/6/6/5/6 — 60%에 안정 수렴.
  - 판수 추가의 한계효용 분석(오차 √n 감소)에 따라 동일 조건 반복은 50판에서 종료. 이후 배치는 조건 비교(일몰 조명 / 재시도 오프)에 배정하기로.
  - 4차 후 서버가 에러 로그 없이 조용히 종료된 건(코드 4) 1회 있었음 — 외부 요인(드라이버/메모리) 추정, 재발 시 이벤트 로그 조사 예정. 재기동 후 5차는 무사고 완주.

### 🕒 [2026-08-05 21:05] - 데모 최종 후보 구성 4종 패치 (오배달 원인 규명 후속)
- **변경 목적**: 오배달 원인 규명(수집 모드용 오배식 강제 전달 핸들러가 오발을 오배달로 확정) + 입구 문틀 끼임 사고(배치 후반 4판 연쇄 mat_navigate_failed) 대응. 데모 당일 구성 후보로 50판 재측정 준비.
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 로컬 전용)
  - [DemoRehearsalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs) (수정 — 로컬 전용)
- **세부 변경점**:
  - ① 재시도 복원(_vlaRetryCount 0→1): 오프 실험은 전제(재시도=오배달 원인)가 무너져 1배치 만에 종료. 참고치 8/10.
  - ② 오배식 강제 전달 비활성화: EnsureReady에서 ServeModeWrongServeHandler를 Destroy (폴링이 Start 코루틴이라 enabled=false로는 정지 불가). 데모는 본편 규칙(잘못된 트레이 거절)로 동작, 수집 모드 파일은 무손상.
  - ③ 낀 몸 복구: EnsureReady에서 리그 시작 자세 캡처 → 배치가 navigate_failed 판 직후 RecoverActorToHome() 호출 (CC 잠시 끄고 순간이동). 연쇄 실패를 한 판 손실로 절단.
  - ④ NavMesh 홀 한정 볼륨 베이크: CollectObjects.All → Volume. 좌석+배선대+시작점에서 경계를 런타임 유도(+여유 2.5m), 높이 1m 박스로 매장 밖·주방·상판 제외. 출입문 경유 경로 원천 차단 — 끼임 재발 확률 축소. 사용자 관찰(NavMesh가 상판·매장 밖까지 덮임) 대응.

### 🕒 [2026-08-05 21:20] - NavMesh 볼륨 재조정 (주방·매장 밖 잔존 베이크 제거)
- **변경 목적**: 1차 볼륨 베이크 후에도 주방 안·매장 밖이 하늘색으로 남음(사용자 스크린샷 확인) — 여유 2.5m가 배선대 너머·출입문 너머로 번진 것.
- **수정/추가된 파일**: [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 로컬 전용)
- **세부 변경점**:
  - 경계 산정에 배선대 좌표 대신 **배선대 앞 대기 지점**(ResolveMatStand) 사용 — 목적지 도착 샘플링(2m)이 커버하므로 배선대 포함 불필요.
  - 여유 마진 2.5→1.2m (출입문 너머 길바닥 번짐 차단).
  - 주방 절단면 신설: "좌석 중심→대기 지점" 지배 축의 면을 대기 지점 +0.6m에서 절단 — 주방 바닥이 볼륨 밖으로.
  - (2차 조정, 21:30) 출입문 절단면 추가: 길 방향을 가로등 프랍(street lamp*, DayNightVisuals 규약) 중심으로 판별해 그쪽 면을 최전방 좌석 +1.0m에서 절단 — 문틈으로 새던 길바닥 베이크 제거.
  - (3차 조정, 21:50) 씬 YAML 직접 파싱으로 좌표 실측: 좌석 12개 전부 실내(x 4.6~25.4, z 4.0~9.5), 가로등 열은 z=-4.3에 x −20~84로 104m 뻗음, TeleopWorkerRig 시작점은 주방 안 (24.5, 23.3). 이에 따라: ⓐ 길 방향 판별을 "가로등 중심 방향"→"가로등 열의 퍼짐이 작은 축"으로 교체(축 오판 수정) ⓑ EnsureReady에서 리그를 배선대 앞 대기 지점으로 순간이동(주방 비활성화 시 첫 이동 전멸 방지, 복구 지점도 동일점으로) ⓒ 베이크 로그에 볼륨 경계 좌표 출력(스크린샷 없이 검증).
  - (4차 조정, 22:10) 베이크 진단 로그로 최종 범인 확정: FindObjectsByType<Seat>에 **SeatGuard의 더미 Seat(원점 생성, "SeatGuard_DummySeat")**가 섞여 좌석 경계가 (0,0,0)까지 끌려감 — 측정 볼륨 x[-1.2..], z[-1.0..]과 정확히 일치. 좌석 루프에서 이름 접두사 "SeatGuard_" 제외로 해결. 리그 순간이동·가로등 축 판별은 진단 로그로 정상 확인(rig=stand=(10,13), lamps 32개 span 104×0).
  - (5차 조정, 22:30) 사용자 피드백 "범위가 너무 좁다(홀 가장자리 잘림)" — 화이트리스트를 좁게 잡는 대신 마진을 3.0m로 벌리고 금지 두 면(주방 절단 z=13.6, 길 절단 z≈1.0)만 정밀 절단하는 구성으로 전환. 벽은 물리 콜라이더가 자연 차단.

## 📌 8단계: 픽업 단계 모델 이양 + 오라클 VLM 판정 도입

- **사용자 지시 프롬프트**: "그럼 일단 배선대 위에 있는 트레이를 잡는 것까진 모델이 하게 해야할 것 같은데?" / "2번은 오라클 껴서 해줘" (2026-08-05~06)
- **기술적 해결책 및 ADR**:
  - 픽업(ACQUIRE_SERVING_TRAY)은 FSM 계약·학습 데이터에 존재하는 단계다. 데모가 이를 대본(TryReceiveItem)으로 처리한 것은 V2 시절 "서빙 실력만 분리 측정"을 위한 한시 조치였으므로, FSM 모델 전환에 맞춰 모델에게 이양한다.
  - **폴백 유지 결정**: 픽업 실패가 사이클을 죽이면 서빙 성공률이 픽업 실패에 오염된다(측정 목적 훼손). 모델 픽업 실패 시 대본 폴백으로 사이클을 이어가고, 픽업 성패는 `pickupMode`(model/fallback/script/carried)로 **분리 집계**한다. 한 배치에서 두 능력을 독립적으로 측정.
  - **오라클 도입**: 기존 고정 `VLM_RESULT=TARGET_CONFIRMED`는 모델이 배회 중일 때도 "확인됐으니 줘라"를 계속 말해 오발의 문을 여는 구조였다. FSM 설계는 VLM(또는 녹화용 oracle)이 확인 관문을 담당하는 전제이므로, 게임이 진실을 아는 이점으로 오라클을 구현한다. 판정 규칙은 **가시성 + 화면 중앙(center)일 때만 CONFIRMED** — convert_to_lerobot_FSM이 학습 라벨을 합성한 근거(targetVisible + screenDirection=CENTER)와 동일해야 학습 분포 안에 있다.

### 🕒 [2026-08-06 00:40] - 모델 픽업 + 오라클 VLM 판정 구현
- **변경 목적**: 위 8단계 지시 이행.
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 로컬 전용)
  - [DemoRehearsalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs) (수정 — 로컬 전용)
- **세부 변경점**:
  - FSM 문자열 상수(STAGE_ACQUIRE_TRAY/STAGE_SERVE/RESULT_*) 및 `BuildFsmInstruction` 헬퍼 신설 — 지시문 조립 단일 출처.
  - `ComputeVlmResult(target, aimHeight)`: ServeModeOracleHint 판정 재사용, center면 CONFIRMED 아니면 UNCLEAR.
  - `AimAtPoint(worldPoint)`: yaw(몸)+pitch(카메라)를 대상 지점으로 기하 계산해 스냅 — 트레이가 낮아 고정 10° pitch로는 화면에 안 들어온다.
  - `RunVlaPickupAttempt`: 트레이 조준 → ACQUIRE_SERVING_TRAY 지시문(오라클 매 프레임 갱신) → 추론 → 손에 타깃 트레이 들어오면 성공, 20초 타임아웃. 종료 시 엉뚱한 물건은 TryPlace로 반환(폴백 픽업 실패 방지).
  - ServeCycle 픽업 구간: carried → 모델 → (실패 시) 대기 지점 복귀 후 대본 폴백 순으로 재구성.
  - RunVlaAttempt(서빙): 고정 CONFIRMED → 오라클 매 프레임 갱신(값 변화 시에만 재조립). 힌트 분포 집계는 진단용 유지.
  - 배치 리포트에 "모델 픽업: N/M" 지표 추가.

### 🕒 [2026-08-06 14:55] - 모델 픽업 1차 배치 결과 + 평가 조건 강화(랜덤 시작)
- **변경 목적**: 픽업 9/9는 시선 스냅 때문에 "발화 1회"로 축소된 무의미한 측정임이 확인돼(오라클 확정 127/1틱), 사용자 지적대로 수집 시 랜덤 시작 분포에 맞춰 평가 조건을 강화.
- **수정/추가된 파일**: [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 로컬 전용)
- **세부 변경점**:
  - **1차 배치 실측(시선 스냅 조건)**: 모델 픽업 9/9(전부 1~2초, 발화 0~1회), 서빙 4/10, 오배달 0/10(핸들러 제거로 구조상 0 — 오라클 효과와 구분 불가). 실패 10판 중 2판은 모델이 메시 밖으로 이탈해 발생한 navigate_failed(0초/37초)로 소실.
  - `AimAtPoint`(시선 스냅) 제거 → `ApplyRandomPickupStart` 신설: 대기 지점 기준 반경 2~5m의 NavMesh 유효 지점으로 순간이동 + 랜덤 yaw + pitch 수평. 모델 픽업 시 대본 이동(NAVIGATE 1/2)을 건너뛴다 — 접근부터 모델 몫.
  - 픽업 타임아웃 20 → 30초(탐색·접근 시간 포함).
  - `NavigateTo` 진입부에 출발점 오프메시 복구 추가 — 메시 밖이면 최근접 지점(반경 12m)으로 끌어올리고, 실패 시 시작 지점 복귀. 위 2판 소실 유형을 판 손실 없이 흡수.

### 🕒 [2026-08-06 15:40] - 랜덤 시작 조건 픽업 배치 = 0/10 + 원인 분해 진단 추가
- **변경 목적**: 랜덤 시작(2~5m, 랜덤 yaw, 수평 pitch) 조건에서 모델 픽업이 0/10. 오라클 확정 틱이 거의 전부 0(예: 0/3522, 0/3517)이고 발화도 사실상 0 — 원인이 ①조준 실패인지 ②트레이 미가시(가림/화면 밖)인지 ③오라클 UNCLEAR 지속에 의한 행동 억제인지 분해 필요.
- **수정/추가된 파일**: [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 로컬 전용)
- **세부 변경점**:
  - 배치 결과: 모델 픽업 0/10(전부 30초 타임아웃 후 대본 폴백), 서빙 6/10, 오배달 0/10. 오프메시 복구 4회 발동 — 이번엔 navigate_failed 판 손실 0(직전 배치 2판 손실에서 개선). 배치 시간 12.2→18.1분(픽업 30초 소진).
  - 픽업 로그에 **트레이 방향 분해(L/C/R/NV)** 추가 — NV가 지배적이면 기하(가림·화면 밖) 문제, L/R이 많으면 조준 문제.
  - `_pickupOracleFixedConfirmed` 진단 스위치 추가 — 오라클을 항상 확정으로 고정해 "UNCLEAR 지속이 모델 행동을 억제하는가"를 A/B로 가린다. FSM 학습상 UNCLEAR는 "아직 확인 안 됨 → 계속 탐색"이라 우리 오라클이 스스로 교착을 만들었을 가능성이 있다.

### 🕒 [2026-08-06 16:20] - 오라클 규약 정정 (학습 라벨러 실측 기반)
- **변경 목적**: 방향 분해 진단 결과 + 학습 라벨러(FirstPersonPipelineStateMachine/AutoLabeler) 코드 실측으로, 우리 오라클이 **학습에 없는 단계·결과 조합**을 보내고 있었음이 확인됨.
- **수정/추가된 파일**: [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 로컬 전용)
- **세부 변경점**:
  - **라벨러 실측**: ACQUIRE_SERVING_TRAY는 **항상 UNCLEAR**(라벨러가 이 단계에서 가시성 판정을 건너뛰고, 픽업 상호작용 성공 시에만 다음 단계로 전이). APPROACH/SERVE/DONE=CONFIRMED, 놓친 프레임=RECHECK_TARGET+UNCLEAR. 즉 `ACQUIRE+CONFIRMED`와 `SERVE+UNCLEAR`는 학습에 없는 문자열이었다.
  - 픽업 오라클: 화면 중앙 기준 CONFIRMED → **항상 UNCLEAR**(학습 일치)로 정정.
  - 서빙 지시문: 타깃이 보이면 `SERVE+CONFIRMED`, 안 보이면 `RECHECK_TARGET+UNCLEAR`로 정정. 판정 기준도 "중앙"→"보임(L/C/R)"으로 완화(라벨러는 접근 중 중앙 이탈에도 CONFIRMED 유지).
  - 배치 실측(정정 전): 픽업 2/10(직전 0/10), 서빙 4/10. 오라클 도입 후 서빙 누계 14/30(47%)로 고정 CONFIRMED 기준선 30/50(60%)보다 낮음 — `SERVE+UNCLEAR` 분포 이탈이 유력 원인.
  - 픽업 성공 2건은 **둘 다 center 틱 0**에서 발생(0/0/0/2030, 111/0/0/481) — 화면 중앙 여부가 픽업 성패와 무관함을 보여, 중앙 기준 오라클이 잘못된 신호였다는 정정 근거를 뒷받침.

### 🕒 [2026-08-06 17:05] - 라벨 정정 검증 배치 — 서빙 8/10 (진단 적중)
- **변경 목적**: 학습 라벨러 기준으로 정정한 지시문의 효과 검증.
- **수정/추가된 파일**: 코드 변경 없음 (측정만).
- **세부 변경점**:
  - **서빙 8/10** — 잘못된 라벨 구간 14/30(47%), 고정 CONFIRMED 기준선 30/50(60%) 대비 최고치. 분포 이탈(`SERVE+UNCLEAR`)이 성능 저하의 원인이었다는 진단이 실측으로 뒷받침됨(n=10이라 확정은 추가 판수 필요).
  - **픽업 0/10** — 예측대로 라벨 정정의 혜택 없음. 방향 분해에서 NV가 3273~3504/3450틱으로 지배적이고 center는 0~135틱 — 모델이 트레이를 화면에 거의 못 잡는다. 원인은 라벨이 아니라 **원거리 탐색 능력**(V2 거리 사다리에서 4.5m 1/10로 이미 측정된 약점) + RTT 0.9초.
  - 팀 공유 가치: FSM 모델은 단계·결과의 **조합**이 학습 분포 안에 있어야 한다. 계약(FSM_task_contract)이 허용해도 라벨러가 만든 적 없는 조합(`ACQUIRE+CONFIRMED`, `SERVE+UNCLEAR`)은 성능을 떨어뜨린다. 본선 트랙(모델 단독 서빙)에도 동일 적용.

### 🕒 [2026-08-06 17:20] - 픽업 대본 복귀 (모델 픽업 스위치 오프)
- **변경 목적**: 모델 픽업이 랜덤 시작 조건에서 0~2/10으로 데모 투입 불가. 판당 30초 소모 비용까지 고려해 대본 픽업으로 복귀.
- **수정/추가된 파일**: [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 로컬 전용)
- **세부 변경점**: `_modelPickup` 기본값 true → false. 구현(RunVlaPickupAttempt·ApplyRandomPickupStart·방향 분해 로그·오라클 고정 스위치)은 전부 보존 — 모델 갱신/빠른 GPU 시 스위치만 켜서 재측정 가능. 정정된 서빙 라벨 규약은 유지.

### 🕒 [2026-08-06 17:50] - 데모 최종 구성 배치 — 서빙 7/10 (정정 라벨 누계 15/20)
- **변경 목적**: 픽업 대본 복귀 후 최종 구성(정정 라벨 + 강제전달 오프 + 재시도 1회 + 홀 NavMesh + 오프메시 복구) 수치 확정.
- **수정/추가된 파일**: 코드 변경 없음 (측정만).
- **세부 변경점**:
  - 서빙 7/10, 오배달 0/10, 픽업 전부 script 경로(의도대로).
  - **정정 라벨 누계 15/20(75%)** — 잘못된 라벨 14/30(47%), 고정 CONFIRMED 기준선 30/50(60%) 대비 개선. n=20 신뢰구간(±19%p)이 60%와 겹치므로 확정에는 추가 판수 필요.
  - 성공 판 소요가 3~11초로 짧아짐(픽업 30초 소모 제거 효과). 실패는 전부 vla_timeout_exhausted 65~70초.

### 🕒 [2026-08-06 18:10] - 최종 구성 2차 배치 — 서빙 7/10 (현 구성 누계 14/20)
- **변경 목적**: 최종 구성 판수 누적.
- **수정/추가된 파일**: 코드 변경 없음 (측정만).
- **세부 변경점**: 서빙 7/10, 오배달 0/10, 배치 12.4분. **현 구성(정정 라벨 + 코드 픽업) 누계 14/20(70%)** — 배치별 7/7로 안정. 기준선 30/50(60%) 대비 +10%p이나 n=20 기준 신뢰구간이 겹쳐 확정에는 판수 추가 필요.

### 🕒 [2026-08-06 18:30] - 최종 구성 3차 배치 — 서빙 7/10 (누계 21/30)
- **변경 목적**: 최종 구성 판수 누적.
- **수정/추가된 파일**: 코드 변경 없음 (측정만).
- **세부 변경점**: 서빙 7/10, 오배달 0/10, 11.4분. **현 구성 누계 21/30(70%)** — 배치별 7/7/7로 완전 일치. 기준선 30/50(60%) 대비 +10%p. 시연 3회 기회 기준 성공 확률 ~97%, 오배달 구조상 0.

### 🕒 [2026-08-06 18:50] - 최종 구성 4차 배치 — 서빙 7/10 (누계 28/40)
- **세부 변경점**: 서빙 7/10, 오배달 0/10, 11.4분. **누계 28/40(70%)** — 배치별 7/7/7/7 완전 일치. 목표 100판 중 40판 완료.

### 🕒 [2026-08-06 19:00] - "매번 7/10"의 정체 = 앵커 전략 A/B 격차 (Frontal 80% vs AngleSearch 60%)
- **변경 목적**: 4배치 연속 정확히 7/10이 나온 것이 결정론적 결함인지 확인 (사용자 의문 제기).
- **수정/추가된 파일**: 코드 변경 없음 (배치 JSON 리포트 재집계).
- **세부 변경점**:
  - 실패 판 **위치는 배치마다 다름**(결정론적 고정 아님) — 정상 확률 변동.
  - 배치 JSON 집계 결과 **AngleSearch 12/20(60%), Frontal 16/20(80%)**. 배치가 두 전략을 5판씩 교차하므로 배치 기대값 = 5×0.8 + 5×0.6 = **정확히 7.0** → 7이 최빈값이라 반복 출현이 자연스럽다(P(7)≈27%, 4연속 ≈0.5%).
  - **8월 4일부터 미결이던 앵커 전략 A/B에 답이 나옴**: 오배식 강제 전달을 끈 뒤로는 AngleSearch(옆 손님 회피 각도 탐색)의 이점이 사라지고 비스듬한 접근의 비용만 남아 Frontal이 우세. n=20씩이라 확정은 아니며(차이 20%p, 유의하지 않음) 100판(50판씩)에서 재확인 예정.
  - 확정되면 데모는 Frontal 고정 → 기대 성공률 ~80%.

### 🕒 [2026-08-06 19:15] - 앵커 전략 단일 조건으로 고정 (A/B 교차 기본 해제)
- **변경 목적**: 사용자 지적 — 배치가 두 전략을 5판씩 섞어 돌려 수치가 두 조건의 평균이 되고 있었다(8월 4일 데모 트랙 코드에 있던 A/B 교차가 그대로 유지된 것). 단일 조건 측정으로 전환.
- **수정/추가된 파일**: [DemoRehearsalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs) (수정 — 로컬 전용)
- **세부 변경점**:
  - `_fixedStrategy`(기본 Frontal) + `_alternateStrategies`(기본 off) 신설. 이제 배치 전체가 단일 전략으로 돈다. A/B 교차는 스위치로 보존.
  - Frontal 선정 근거: 오배식 강제 전달을 끈 뒤 AngleSearch의 목적(옆 손님 조준 혼선 회피)이 무의미해졌고, 비스듬한 접근의 비용만 남았다. 실측 Frontal 16/20(80%) > AngleSearch 12/20(60%).
  - 이전 40판(28/40=70%)은 두 조건 평균값으로 해석해야 하며, Frontal 단일 조건 수치는 현재 16/20.

### 🕒 [2026-08-06 19:30] - 배치 길이 50판으로 확대
- **변경 목적**: 10판씩 수동 재시작하는 번거로움 제거.
- **수정/추가된 파일**:
  - [DemoRehearsalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs) (수정 — `_cycles` 10 → 50)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정 — 메뉴 라벨 "리허설 10회 시작" → "리허설 배치 시작", 사이클 수가 인스펙터 값이므로 라벨에서 숫자 제거)
- **세부 변경점**: 중간에 중단돼도 사이클별 결과는 콘솔 로그에 남아 집계 가능(JSON 리포트만 완료 시 저장). 예상 소요 약 60분.

### 🕒 [2026-08-06 21:30] - 최종 구성 80판 완주 — 45/80 (56%)
- **변경 목적**: 데모 최종 구성(정정 라벨 + 코드 픽업 + Frontal 고정 + 강제전달 오프 + 홀 NavMesh + 오프메시 복구)의 확정 수치 확보.
- **수정/추가된 파일**: 코드 변경 없음 (측정만).
- **세부 변경점**:
  - **45/80 = 56% (95% CI 45~67%)**, 오배달 0/80, 109.7분. 실패 35건 전부 vla_timeout_exhausted.
  - 10판 구간: 7 2 5 3 5 8 9 6 — 표준 이항 변동 범위. 중간의 2/10·8/10은 각각 발생확률 5~6%로 정상 노이즈였음(세션 중 이를 "성능 저하"·"전략 효과"로 해석한 것은 오류).
  - 성공 소요 중앙값 35초, 실패는 66초(30초×2 시도 소진).
  - 시연 기회 환산: 2회 81%, 3회 92%, 4회 96%.
  - **세션 결론(측정 방법론)**: 10~20판 표본으로 조건 비교·추세 판단을 하면 안 된다. 오늘 Frontal 80%·연속실행 저하·로그누적/GPU 과부하 가설이 모두 판수 증가로 소멸했다. 조건 비교는 조건당 50판 이상.

## 📌 9단계: 재시도 구조 개선 — 짧은 기회를 여러 번

- **사용자 지시 프롬프트**: "그럼 만약에 우리가 이걸 실제 게임에 적용하면 문제가 없나?" / "지금 그럼 잘 못찾는 원인이 뭐인 것 같아? 확률이 56퍼인 이유" (2026-08-06)
- **기술적 해결책 및 ADR**:
  - 80판 로그 분해로 원인 규명: 성공 시도는 **길이 3.0초·타깃 노출 98%**, 실패 시도는 **길이 30.2초·타깃 노출 8%**인데 **두 경우의 "타깃이 보인 절대 시간"은 똑같이 약 2.4초**였다. 이는 핸드오프 직후 시선 스냅으로 열리는 창이며, 그 안에 발화하면 성공·놓치면 남은 27초를 배회한다는 뜻이다.
  - 따라서 "긴 한 번의 기회"보다 "짧은 여러 번의 기회"가 유리하다고 판단 — 타임아웃 30초→6초(성공 시도의 71%가 6초 이내라는 분포로 결정), 재시도 1→5회. 총 시간은 종전과 동일(30×2 ≈ 6×6).
  - 창당 모델 성공률 34%가 관측되었고, 시스템 성공률은 1-(1-0.34)^k 로 잘 설명된다(k=2일 때 56% = 종전 실측과 일치).

### 🕒 [2026-08-06 22:40] - 재시도 구조 개선 50판 — 46/50 (92%)
- **변경 목적**: 6초×6창 구조 검증.
- **수정/추가된 파일**: [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — `_vlaTimeoutSeconds` 30→6, `_vlaRetryCount` 1→5)
- **세부 변경점**:
  - **46/50 = 92% (95% CI 81~97%)**, 오배달 0/50, 47.9분. 종전 구성 45/80(56%) 대비 유의한 개선(p<0.0001).
  - 성공 소요 중앙값 35초 → **12초**. 10판 구간 10/10/9/7/10.
  - 시도 단위: 성공 46 / 타임아웃 99 → **창당 모델 성공률 32%** (32판 시점 34%와 일관).
  - 오조준(잘못된 손님에게 서빙 시도) 10회 — 본편 규칙대로 거절되어 회복됨. 모델의 오조준 성향 자체는 개선되지 않았다.
  - **보고 원칙**: 이 개선은 모델 능력 향상이 아니라 **보조(시선 스냅) 제공 횟수를 1→6으로 늘린 구조 변경**이다. 보고 시 시스템 성공률(92%)과 모델 창당 성공률(32%)을 함께 제시할 것.

## 📌 10단계: NavMesh 영역 비용 방식 전환 — 순간이동 복구 제거

- **사용자 지시 프롬프트**: "작업 의뢰: NavMesh 영역 비용 방식으로 전환 / 배경: 데모 트랙에서 현재 NavMesh를 홀만 굽고 주방·매장 밖은 제외하고 있음. 그래서 모델이 서빙 중 주방으로 걸어 들어가면 '출발점이 걷기 영역 밖'이 되어 경로 계산이 실패하고, 이를 순간이동으로 복구하는 임시 장치가 들어가 있음. 측정용으로는 잘 작동하나(50판 중 1회 발동, 판 손실 0) 실제 게임에 순간이동은 부적절하므로 정석 방식으로 바꾸려는 것." (2026-08-07)
- **기술적 해결책 및 ADR**:
  - **문제의 성격**: 종전 구조는 "갈 수 없다"를 *메시를 안 깐다*로 표현했다. 이는 A\*에게 "출발점이 존재하지 않음"이라는 정의되지 않은 상태를 만들 수 있고, 순간이동 복구는 그 상태를 틀어막던 반창고였다. NavMesh 영역 비용(Area Cost)은 유니티가 "가지 마라, 하지만 갈 수는 있다"를 표현하라고 제공하는 표준 기능이다.
  - **ADR-1 (베이크 범위)**: `CollectObjects.Volume` + 높이 1m를 **유지**하고 XZ만 넓혔다. 높이 1m는 절약이 아니라 테이블 상판(~0.75m)·배선대 상판(~0.9m)을 걷기 영역에서 빼는 장치다. 씬 전역(`CollectObjects.All`)으로 바꾸면 천장고가 충분한 실내에서 상판이 걷기 섬(island)이 되어 경로가 상판을 탄다. 기각.
  - **ADR-2 (영역 칠하는 방향)**: `surface.defaultArea`를 고비용으로 두고 홀만 Walkable 볼륨으로 되돌리는 반대 설계를 기각했다. `NavMeshModifierVolume` 문서가 보장하는 우선순위는 "값이 큰 area가 이긴다"뿐이라 area 0 볼륨이 기본값을 덮어쓴다는 보장이 없다. 기본값 0 + 고비용 볼륨(area 3) 방향만 문서로 안전하다. 홀 박스 바깥은 축정렬 박스 차집합이므로 슬래브 4장으로 빈틈없이 덮인다.
  - **ADR-3 (영역 인덱스·비용)**: `NavMeshAreas.asset`의 3~31번은 전부 미사용(빈 이름, cost 1)이므로 3번을 전용하되, 비용은 `NavMesh.SetAreaCost(3, 100f)`로 **런타임에만** 부여한다 — 프로젝트 설정 에셋을 커밋 대상으로 만들지 않기 위함(협업 룰 2.2). 비용 100 근거: 홀 최장 동선(~25m)보다 고비용 영역 1m 횡단이 비싸므로 A\*가 지름길로 고를 수 없다.
  - **ADR-4 (질의 마스크 분리)**: 전역 베이크로 바뀌면 `SamplePosition`이 벽 너머·주방에 스냅될 수 있다. 종전에는 "볼륨 밖"이라는 성질이 이를 막았으므로 그 성질을 마스크가 대신한다 — **목적지·후보 지점**은 `HALL_AREA_MASK`(홀만), **출발점**은 `NavMesh.AllAreas`(고비용 영역에 서 있어도 걸어 나올 경로가 나와야 하므로). `CalculatePath`도 `AllAreas` 유지.
  - **ADR-5 (복구 장치 처분)**: `NavigateTo` 진입부의 순간이동 복구는 제거하고 진단 경고만 남겼다(찍히면 베이크 볼륨 부족 신호). 반면 `RecoverActorToHome`과 `DemoRehearsalBatch`의 호출부는 **존치** — 게임 런타임 경로가 아니라 측정 하네스의 최후 보험이고, 검증 기준 자체가 "이것이 0회 발동"이라 지우면 계측기가 사라진다.
  - **위험 평가**: 유일하게 방법론 밖의 변수는 주방↔홀 통로 폭(에이전트 반경 0.5m)이다. 막혀 있으면 늪에서 못 나오지만 그 경우 결과는 종전과 동일하므로, 이 변경은 위쪽으로만 열린 변화다. 애초에 CharacterController가 통과한 폭이라는 방증이 있다.

### 🕒 [2026-08-07 09:48] - NavMesh 영역 비용 전환 구현
- **변경 목적**: 순간이동 복구 장치 제거 — 주방·매장 밖을 고비용 영역으로 굽고 평소 경로는 그리로 가지 않되, 그 안에 있어도 걸어서 나올 경로가 항상 존재하게 한다.
- **수정/추가된 파일**: [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 로컬 전용)
- **세부 변경점**:
  - 상수 신설: `OUTSIDE_BAKE_MARGIN`(15m), `COSTLY_AREA`(3), `COSTLY_AREA_COST`(100), `COST_VOLUME_HEIGHT`(4m), `HALL_AREA_MASK`(1<<0).
  - `EnsureNavMeshBaked()` — 좌석 유도 홀 박스 산출식과 절단면 로직은 **무수정**, 역할만 "베이크 경계"에서 "저비용 영역의 경계"로 변경. 베이크 볼륨 = 홀 박스 + 15m(XZ만, 높이 1m 유지).
  - `CreateCostVolumes()` / `AddCostVolume()` 신설 — 베이크 볼륨 − 홀 박스를 슬래브 4장의 런타임 `NavMeshModifierVolume`(area 3)으로 칠한다. `BuildNavMesh` **이전에** 생성해야 수집된다(`NavMeshSurface.AppendModifierVolumes`).
  - `TrySampleOnNavMesh()` — `areaMask` 인자 추가. 목적지·앵커 후보·픽업 랜덤 시작점은 홀 마스크, `NavigateTo`의 repath 출발점만 AllAreas.
  - `NavigateTo()` — 출발점 순간이동 복구 블록 삭제, 진단 경고로 대체.
  - 베이크 로그에 베이크 범위·저비용 홀 범위·영역 비용을 함께 출력해 Scene 뷰 확인 없이도 볼륨 부족을 진단할 수 있게 했다.
  - 검증: Unity Roslyn(`csc`)으로 프로젝트 어셈블리 참조 하에 단독 컴파일 — 에러 0. 리허설 실측은 사용자 실행 대기.

### 🕒 [2026-08-07 10:05] - 팀 main 병합 후 리플렉션 계약 복구
- **변경 목적**: 팀원 커밋(750d2612 이진영, 1589533f 전세연) 병합 시 `TeleopEvalLauncher.Assemble`에 `fsm` 인자가 추가됐다. 데모 런처는 이 메서드를 **리플렉션으로** 호출하므로 컴파일러가 못 잡고 실행 시점에 `TargetParameterCountException`으로 죽는 상태였다.
- **수정/추가된 파일**: [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정)
- **세부 변경점**:
  - `Assemble` 호출을 `{ false, null, null }`로, out 수신을 `args[1]`로 교정.
  - `fsm=false` 선택 근거: 원격 구현에서 `fsm=true`는 서버를 8766으로 바꾸고 `TeleopEvalFsmOracleDriver`를 부착한다. 데모는 `serve_xvla_FSM.py`를 **8765**로 띄우고 지시문(TASK_STAGE/VLM_RESULT)도 `DemoServeDirector`가 매 프레임 직접 만들므로, true를 쓰면 포트가 어긋나고 지시문 주인이 둘이 된다. false가 종전 동작과 정확히 일치한다.
  - `GetParameters().Length` 사전 검증 추가 — 다음에 시그니처가 또 바뀌면 조용한 런타임 파손 대신 원인이 적힌 콘솔 에러로 끊는다.
  - 부수 확인: 원격이 `SetField(policy, "_serverUrl", ...)`를 Assemble에 추가해, 종전에 코드 기본값으로만 결정되던 서버 주소에 주입 지점이 생겼다(팀 공유용 오버라이드 구현이 쉬워짐).
- **병합 검증**: 파일 겹침 0건, `ServeMode.unity` 무변경(양쪽 모두), 데모 리플렉션 대상 4종·팀원 수정 파일의 공개 API 4종 전부 생존 확인, 변경 2파일 Roslyn 단독 컴파일 에러 0.

## 📌 12단계: VLM(Qwen) 트랙 — 연쇄 차단 해소

- **사용자 지시 프롬프트**: "vlm 붙인 걸로 50번 리허설 돌릴 거야" / "우리가 vlm으로 가기로 한 이유는 코드적으로 하는 게 아니라 ai로 실제 사람처럼 하고 싶어서" (2026-08-07)
- **배경**: 팀원(최민수) 커밋 `e724efc1`로 Qwen3-VL-Flash 기반 VLM FSM 드라이버가 들어왔다. 서빙 단계의 판정 주체가 **기하 오라클 → 실제 VLM**으로 바뀐다. 채택 이유는 성능이 아니라 **"화면만 보고 판단한다"는 주장**을 성립시키기 위함이다(오라클은 지연 0·정확도 100%로 모든 지표에서 우위).
- **기술적 해결책 및 ADR**: 붙이자마자 서빙이 전패했고, 원인이 **직렬로 5개** 겹쳐 있었다. 하나씩 벗겨낸 순서가 곧 진단 기록이다.

  1. **`WaitForEndOfFrame` 영구 정지** — `QwenVlmFsmClient.RequestDecision` 첫 줄. 에디터에서 Game 뷰가 렌더링되지 않으면(Console/Scene 탭이 앞) 코루틴이 재개되지 않아 `IsRequestInFlight`가 true로 박히고 **이후 모든 요청이 조용히 거부**된다. 캡처는 `camera.Render()` + 전용 RenderTexture 방식이라 프레임 종료를 기다릴 이유가 없어 `yield return null`로 교체. **로그를 보려고 Console을 띄우는 순간 VLM이 멎는, 재현 조건이 관측 행위와 얽힌 형태였다.** 아울러 `ResetSession()`이 진행 중 요청을 취소하도록 수정(같은 잠금이 재발해도 롤아웃마다 복구).
  2. **배지가 화면 밖으로 잘림** — 핸드오프 pitch가 아래 10°라 손님 머리 위 배지가 상단으로 벗어났다(관측 프레임 실물 확인). `_handoffPitchDownDegrees` 10 → 0으로 하자 **VLM이 conf 0.95로 '1'을 식별**. 근거: 학습 라벨러는 배지가 뷰포트 중앙 박스(가로 ±0.12 / 세로 ±0.18) 안에 있을 때만 `TARGET_CONFIRMED`를 붙였으므로, 배지가 잘린 화면은 VLA한테도 분포 밖이다. ⚠ 상충 근거 — 원래 10°는 "학습 camera_pitch 평균"에 맞춘 값이다. 성공률로 검증 필요.
  3. **판정 대기 중 구도 붕괴** — VLM 왕복 0.86~2.1초 동안 정책은 `SEARCH_CUSTOMER+UNCLEAR`("계속 찾아라")를 듣고 움직여, 판정이 도착하기 전에 핸드오프 구도가 무너진다. `VlaInferenceClient.ActionsSuspended`(추론·수신은 돌고 행동 적용만 건너뜀) 신설 + `DemoServeDirector.WaitForVlmConfirm()`으로 첫 확정까지 자세를 얼린다. 대기 시간은 창에서 빼지 않는다.
  4. **⭐ FSM이 `SERVE`에 도달 못 함 (최대 병목)** — 확정이 나와도 VLM이 `ProposedStage=APPROACH_CUSTOMER`를 제안해, 이미 2.5m 앞인데 더 접근 → 배지가 화면을 벗어남 → `UNCLEAR` → `NotifyCustomerLost()` → 처음으로. 실측 지시문 60회 중 `RECHECK_TARGET` 27회, **`SERVE` 0회**. 데모는 NavMesh가 앵커까지 운반하므로 접근 단계가 불필요하다(오라클 트랙은 `SERVE+CONFIRMED` 직행으로 92%). `TeleopEvalVlmFsmDriver.ApproachAlreadyDone`(기본 false, 데모 런처에서만 true) 신설 — 확정 즉시 Serve로 전이. **평가 트랙 동작은 무변화.**
  5. **사이클 초과로 손님 퇴장** — 위 장치들이 사이클을 74초 → 103초로 늘려 게임 시간이 **영업 마감**에 도달, 손님이 전원 퇴장했다(VLM 판정: "only tables, chairs, wall posters" — 정확한 관찰이었다). `_modelPickup` 끄고(픽업은 전부 fallback이라 30초 순손실) 대기 4초 → 2.5초.

- **집기 규칙 정정**: 데모/평가 경로의 집기는 "2m 최근접"이 아니라 **화면 정중앙 조준**이다(`AI_Movement.FindAimedItem` — 뷰포트 (0.5,0.5) 레이, 조준 거리 8m, 집기 거리 3m). 모델은 a4(interact) 비트만 올리고 **무엇이 집힐지는 게임이 조준으로 정한다**. 따라서 픽업 5/10은 "아무거나 집힌 것"이 아니라 실제 조준 성공이며, 실패 판은 손이 비어 있다(잘못 집은 게 아니라 못 집은 것).
- **레이캐스트 3종 구분**: ① 가림 판정(오라클/라벨러, 카메라→타깃 한 점) ② 집기 조준(화면 중앙→8m). **픽업 성패를 가르는 건 ②인데 지금까지 진단은 ①의 NV 숫자로 해왔다.** 8/6의 "원거리 탐색 능력 부재" 결론은 잘못된 계측기 위에 세워졌을 수 있다. `RaycastAll`은 답이 아니다(벽투시 유발) — ①은 다중 조준점, ②는 SphereCast가 맞는 도구이며, ②는 본편 규칙이자 학습 조건이라 바꾸면 과제 난이도 하향임을 밝혀야 한다.

### 🕒 [2026-08-07 16:32] - VLM 조건 첫 성공 + 로그 유실 대비 기록
- **변경 목적**: 위 5개 차단 요인 해소 후 첫 유효 측정. Unity가 16:28에 크래시·재시작하며 `Editor.log`를 덮어써 원본 로그가 유실됐으므로, 추출해 둔 수치를 여기 보존한다.
- **수정/추가된 파일**:
  - [QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) (수정 — **main 반영 완료**)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정 — **main 반영 완료**)
  - [TeleopEvalVlmFsmDriver.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) (수정 — 로컬)
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 로컬)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정 — 로컬)
  - [DemoRehearsalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs) (수정 — 로컬)
  - [plan_v2_track.md](file:///C:/mainproject/plan_v2_track.md) (신규 — **main 반영 완료**)
- **세부 변경점 / 실측**:
  - **VLM 조건 서빙 4/6** (배치 미완주, JSON 리포트 없음). 성공 소요 **36 / 16 / 16 / 23초**. 오배달 0.
  - **`TASK_STAGE=SERVE` 6회 도달** — 접근 건너뛰기 이전엔 0회였다. 교착 해소 확인.
  - **VLM 확정률 9/20 (45%)** — 2.5초 안에 `TARGET_CONFIRMED`. 다음 병목은 여기다(캡처 512×288 해상도, 배지 관측 확대 ×2가 손잡이).
  - 발화 카운터 버그 수정: `firesBefore`를 `StartInference()` **뒤에** 읽는다. 리셋 전 값을 기준선으로 삼아 `발화=-3회` 같은 음수가 찍혀 진단이 무의미했다. 이제 실패 판에서 "안 누름(0회)"과 "눌렀는데 거절(1회 이상)"이 갈린다.
  - 다음 실행: `_cycles = 30`, 앞선 6판과 조건 동일이라 합산 가능(목표 36판).
  - **교훈 — Unity 크래시 시 `Editor.log`는 회수 불가**할 수 있다(`Editor-prev.log`가 항상 직전 세션인 것은 아니다). 배치 수치는 완주해 JSON으로 남기거나, 중간 결과를 즉시 이 파일에 옮길 것.

### 🕒 [2026-08-07 17:32] - ⚠️ 미해결: 관측 배지가 학습 규격으로 렌더되지 않음
- **변경 목적**: 픽업을 켠 뒤 VLM 확정률이 26% → 0.6%(163/164 UNCLEAR)로 무너져 원인을 추적. 결과적으로 **VLM만의 문제가 아닌 관측 렌더링 결함**을 발견했다.
- **수정/추가된 파일**: 진단 목적의 스위치만 조정([QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) `_debugDumpFrames` 임시 ON). 원인 수정은 미착수.
- **증거**: `C:\Users\USER\mainproject_oracle_track\vlm_frames_badge_bug\` (4장 보존)
- **세부 내용**:
  - **증상** — VLM에 보낸 프레임의 손님 번호 배지가 **관측 규격이 아니다**: ① 게이지 링이 보임(관측 모드는 스케일 0으로 감춰야 함) ② 배지가 작음(관측 모드는 ×2) ③ **빌보드가 카메라를 향하지 않아 비스듬함**. 팀 합의는 "수집 때도 AI가 볼 때도 네모 배지"인데 그 규격이 안 나온다.
  - **VLM의 판정은 정확한 관찰이었다** — "No customer/order badge is visible in the frame". 저 상태의 배지는 실제로 판독 불가다.
  - **정상 확인된 것들** — 렌더 파이프라인은 **빌트인**(URP 아님, `m_CustomRenderPipeline: {fileID: 0}`)이라 `Camera.onPreCull`은 수동 `camera.Render()`에서도 발화해야 한다. `CustomerStatusUI.OnEnable`의 `Camera.onPreCull += OrientToCamera` 구독 정상. 캡처 시점 `ObservationCameraRegistry.IsObservation(관측카메라)` = **True**(4프레임 전부). 즉 **코드상 조건은 모두 만족하는데 그림만 틀리다.**
  - **⭐ 영향 범위 — VLM에 그치지 않는다**: VLA도 같은 관측 카메라를 본다. 수집은 `TeleopEpisodeRecorder`가 관측 등록한 상태(네모 배지)로 이뤄졌으므로, 지금 데모/평가 경로가 일반 배지를 렌더한다면 **VLA에게도 학습 분포 밖**이다. 창당 32%라는 수치가 이것 때문일 가능성을 배제할 수 없다.
  - **다음 진단** — `CustomerStatusUI.OrientToCamera` 내부에 진입 여부와 `isObservation` 값을 찍어야 확정된다. 본편 코드라 팀(최민수) 협의 필요. 확인 지점: ① 콜백이 수동 Render에서 실제로 도는가 ② `renderCamera.cameraType` 게이트(128행)를 통과하는가 ③ 같은 프레임에 다른 카메라가 나중에 렌더하며 원복하는가.
  - **이번 배치 실측(참고)** — 서빙 0/5, VLM 판정 164회 중 확정 1회. 픽업은 **조준 분해에서 타깃 0틱 / 천장(CeilingPlate) 458틱 / 허공 717틱**, 행동량 yaw 500~660°·이동 7~17m. 즉 **모델은 활발히 탐색하되 엉뚱한 높이를 본다** — 8/6의 "원거리 탐색 능력 부재" 결론은 정정이 필요하다. 초기 pitch를 수평(0°)으로 둔 것이 원인 후보다(배선대는 눈높이보다 아래).
  - **토큰** — DashScope 무료 잔량 실측 소모: 11사이클 / VLM 호출 249회 / 334K → 호출당 약 1.3K, 사이클당 약 31K. 1024×576(픽셀 4배)은 호출당 약 5K로 남은 잔량에 감당 불가라 512×288로 되돌렸다. 판독률 개선은 유료 키 확보 후 재시도.

### 🕒 [2026-08-07 17:41] - ⭐ 관측 배지 결함 해결 — VLM 확정률 0.6% → 48%
- **변경 목적**: 직전 항목에서 미해결로 남긴 "배지가 관측 규격으로 렌더되지 않음"을 해결한다.
- **수정/추가된 파일**:
  - [ObservationFrameCapture.cs](file:///C:/mainproject/Assets/Scripts/VLA/ObservationFrameCapture.cs) (수정 — **VLA·VLM 공용 캡처 경로**)
  - [report_20260807_vlm_track.md](file:///C:/mainproject/report_20260807_vlm_track.md) (신규 — 팀 공유용 보고서)
- **세부 변경점**:
  - **해법 — 렌더 순서 의존을 끊는다**: `CaptureJpg`가 `camera.Render()` **직전에** 씬의 모든 `CustomerStatusUI.OrientToCamera(관측카메라)`를 직접 호출한다. 원인이 ①콜백 미발화 ②`cameraType` 게이트 ③다른 카메라의 사후 원복 중 무엇이든 **셋 다 무력화**된다. 본편 코드는 수정하지 않고 private 메서드를 리플렉션으로 호출(프로젝트 관례). 타입·메서드는 1회 캐시하고 인스턴스는 매 캡처 탐색한다(손님이 사이클마다 생성·소멸하므로 캐시하면 MissingReference로 죽는다).
  - **실측 효과** — 확정률 **0.6%(1/164) → 48%(12/25)**, 확정까지 대기 2.5초 소진(실패) → **1.1~1.6초**. 저장 프레임에서 배지가 네모·정면·게이지 없음으로 렌더됨을 눈으로 확인(팀 합의 규격과 일치).
  - **VLM 판정문 변화**: `"No customer/order badge is visible in the frame"` → `"Customer with badge '1' is clearly visible and centered in the foreground..."`
  - **⭐ 파급** — `ObservationFrameCapture`는 VLA와 VLM이 공유한다. 수집은 관측 등록 상태(네모 배지)로 이뤄졌으므로 **VLA도 그동안 학습 분포 밖의 그림을 받고 있었다.** 창당 32%가 이것 때문일 가능성이 있어 재측정 가치가 크다. 근본 수정(`CustomerStatusUI` 쪽)은 본편 코드라 팀 협의 필요.
  - 프레임 덤프는 다시 OFF. 증거 4장은 `C:\Users\USER\mainproject_oracle_track\vlm_frames_badge_bug\`에 보존.

---

## 📌 13단계: PRD 원설계 복원 시도 — 배선대 번호 판독 + 홀 탐색

### 사용자 지시 프롬프트 (요지)

> "오라클은 AI를 쓴다는 느낌이 없어서 지금 로직으로 갈 거야."
> "배선대/스크린의 번호 → VLM이 판독 → VLA 지시문에 N 전달 → VLA가 홀을 보면서 배지 N인 손님을 탐색 → 위치가 정해지면 NavMesh가 근처까지 이동 → 손님 앞에서 VLA 미세 조정 → interact로 전달. 이렇게 하고 있는 거 맞아?"
> "AI가 더 많이 관여하게 만들고 싶어."

### 에이전트의 기술적 해결책 및 ADR

- **ADR-1 (판독 주체 이양)**: 주문 번호를 `FindReadyTrayOnMat`이 게임 오브젝트에서 꺼내던 것을 VLM 판독으로 바꾼다. 기존 `DecisionDomain` 파이프라인에 도메인을 추가해 잠금·세션 취소·토큰 집계·프레임 덤프를 재사용한다. 판정 규약이 달라(bbox·stage 없음) 정규화만 분기한다.
- **ADR-2 (탐색 복원과 그 철회)**: `ApproachAlreadyDone=false` + 앵커 4.5m로 모델에게 접근 단계를 되돌려주고, 좌석 정보를 쓰지 않는 타깃 탐색을 신설했다. **15판(5판×3배치) 전부 잠금 0으로 철회.** 구현은 스위치(`_modelTargetSearch`)로 남겨 재학습 후 재측정이 가능하게 했다.
- **ADR-3 (앵커 4.5m는 존치)**: 탐색은 철회하되 앵커 거리와 접근 단계는 유지한다. 확정률이 32.6% → 48.5%로 **신뢰구간이 겹치지 않게** 올랐고 서빙도 8/15 → 12/15가 됐다. 모델이 스스로 접근하며 배지 구도가 잡히는 효과로 해석한다.
- **ADR-4 (측정과 진행의 분리)**: 판독·탐색·픽업은 각각 폴백을 두거나(판독·픽업) 두지 않아(탐색) 성격을 나눴다. 폴백이 있으면 서빙 성공률이 오염되지 않고, 없으면 그 능력의 성공률이 그대로 측정된다.

### 🕒 [2026-08-10 15:20] - 배선대 번호 VLM 판독 신설 + 4.5m 접근 조건

- **변경 목적**: PRD §2.1의 "N은 Qwen이 배선대 스크린을 카메라로 읽어 채운다"를 복원하고, 모델에게 접근 단계를 되돌려준다.
- **수정/추가된 파일**:
  - [QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) (수정 — `DecisionDomain.OrderNumberBoard`, `TryRequestOrderNumber`, `NormalizeOrderNumber`)
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 판독 단계, 앵커 4.5m)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정 — `_vlm` 주입, `ApproachAlreadyDone=false`)
  - [DemoRehearsalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs) (수정 — 판독 정확도 집계)
- **세부 변경점**:
  - 판독은 **픽업 무작위 yaw 이전**에 수행해야 한다. 뒤에 두면 화면이 배선대를 벗어나 구조적으로 불가능하다.
  - 프롬프트에 "확신 없으면 0, 추측 금지"를 명시 — 오독이 곧 오배달이다.
  - 읽은 번호로 주문을 다시 해석해 이후 지시문을 구동한다. 판독 실패나 착석 주문 부재 시에만 게임 값 폴백.
  - **실측 5판: 서빙 4/5, 오배달 0/5, 픽업 1/5, 판독 0/5.**
  - ⚠ **정정**: 거리 사다리 `4.5m 1/10`은 **V2 모델** 값이다(`plan_v2_track.md` 2.1). 이번 4/5는 FSM 모델이라 직접 비교할 수 없다. "배지 수정 덕에 탐색이 됐다"는 해석은 근거가 약하다.

### 🕒 [2026-08-10 16:30] - ④ 타깃 탐색 신설 → 3배치 0/15로 철회

- **변경 목적**: 좌석 정보를 쓰지 않고 모델이 홀에서 배지 N인 손님을 찾게 한다(PRD §2.1).
- **수정/추가된 파일**: [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — `SearchAndLockCustomer`/`ScanForCandidate`/`ApproachAndVerifyBadge`/`FindAimedCustomer`)
- **세부 변경점 / 실패 이력**:
  - 손님 프리팹에 콜라이더가 없어 물리 레이캐스트가 안 통한다. 본편 `ServingTray.FindAimedWaitingCustomer`와 같은 **각도 비교** 방식을 쓰되, 서빙 반경 제한만 뺀 판을 디렉터에 새로 만들었다(본편 무수정).
  - **1차 실패 — 정책 미기동**: 드라이버 `Tick()`만으로는 몸이 움직이지 않는다. 실제 행동은 `_policy.StartInference()`가 만든다. 드라이버는 `policyRunning=False`면 VLM 요청조차 보내지 않아 30초 동안 아무 일도 일어나지 않았다.
  - **2차 실패 — 원거리 판독 불가**: 탐색 거리에서 확정률 **3/85 = 3.5%**(2.5m 앵커는 32.6%). `RECHECK_TARGET` 교착 — 접근해야 배지가 보이는데 배지가 안 보여 접근 지시가 안 나온다.
  - **대응: 2단계 잠금** — 후보 포착(배지 확인 없음) → 접근 → 읽을 수 있는 거리에서 검증 → `NOT_CONFIRMED`면 배제 후 재탐색. 검증 중에는 `ActionsSuspended`로 행동만 멈춘다.
  - **3차 실패 — 모델이 손님을 보지 않는다**: 후보 포착이 5판 중 1회. 각도 문턱을 12°→30°로 넓히고 진단 로그를 넣어 측정한 결과, **최근접 손님 각도 중앙값 100°, 최소 75°**(75샘플). 문턱에 한 번도 들어오지 않았다.
  - **판정: 모델 한계.** 픽업의 천장 조준(타깃 0틱), V2 사다리 4.5m 1/10, 오라클 발화 18~25m와 같은 결함이다 — **지시문대로 움직이나 방향이 목표와 무관하다.** 프롬프트·파라미터가 아니라 재학습 영역(PRD §8 "데이터 증량").
  - `_modelTargetSearch = false`로 철회. **구현은 존치** — 재학습 후 스위치만 켜면 재측정된다.
  - 2단계 잠금 자체는 정상 동작했다: 유일하게 포착된 후보에서 `not_confirmed` → 배제 → 재탐색이 설계대로 돌았다.

### 🕒 [2026-08-10 17:15] - ⭐ 발표용 확정 구성 — 서빙 12/15, 확정률 48.5%

- **변경 목적**: 탐색을 끄고 발표용 수치를 확보한다.
- **세부 변경점 / 실측**:
  - **서빙 12/15 = 80%** (Wilson 95% CI **54.8~93.0%**), 오배달 0/15, 배치 21.5분.
  - **VLM 확정률 148/305 = 48.5%** (CI **43.0~54.1%**). 오전 2.5m 직행 구성의 32.6%(CI 28.3~37.1)와 **구간이 겹치지 않는다** — 4.5m 접근이 판독 조건을 실질 개선했다.
  - **오라클 92%(CI 81.2~96.8)와 신뢰구간이 겹친다.** 오전 8/15(53.3%)는 겹치지 않아 "유의하게 낮다"였으나, 이제 **통계적으로 구분되지 않는다.**
  - 성공 12판 중 6판이 2회 이내 성공(오전에는 8판 중 2판).
  - 실패 3판은 전부 `vla_timeout_exhausted`.
  - 모델 픽업 0/15, 배선대 판독 0/15 — **둘 다 발표에서 주장 불가.**
  - 구성: `_modelTargetSearch=false`, `_handoffDistanceMeters=4.5`, `ApproachAlreadyDone=false`, `_modelPickup=true`, `_cycles=15`, VLM `qwen3-vl-plus`.

### 🕒 [2026-08-10 17:40] - 배선대 판독 0/15 원인 추적 (진행 중)

- **변경 목적**: 판독이 5판 배치에서 4/5·3/5·4/5였다가 15판에서 0/15로 무너진 원인을 가린다.
- **수정/추가된 파일**:
  - [QwenVlmFsmClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/QwenVlmFsmClient.cs) (수정 — 판독 프롬프트에 게임 맥락 추가, `_debugDumpFrames` 임시 ON)
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — 모니터 조준·표시값 진단)
- **세부 변경점**:
  - **VLM 응답이 원인을 지목했다**: `"monitor shows green vertical bar only"` 9회. `MonitorOrderDisplay._textColor`는 **초록색**(0.35, 1, 0.45)이므로 **그때 숫자는 켜져 있었고**, 주문이 전부 #1이라 `'1'`이 세로획 하나로 뭉개져 막대로 보인 것이다.
  - **트레이 태그는 판독 근거가 될 수 없다** — `TrayOrderTag`는 배선대에 오르면 라벨을 숨긴다. 근거는 모니터 하나뿐이다.
  - 프롬프트에 게임 맥락 4종을 추가(렌더 프레임임 / 모니터에 밝은 텍스트 / 한 자리 숫자 / 저해상도 정상이니 형태로 판단). "추측 금지"는 유지하되 "형태를 식별할 수 있으면 보고하라"로 완화.
  - 프롬프트 수정 후 응답이 `"모니터는 보이나 화면이 어둡고 아무 표시 없음"`으로 바뀌었고, **저장 프레임에서 모니터가 화면 상단으로 잘려 있음을 눈으로 확인**했다. 벽걸이 모니터를 수평 시선으로 보면 숫자 영역이 프레임 밖이다 — 8/07 ②번(배지 상단 이탈)과 같은 유형.
  - 대응: 판독 직전 조준 목표를 `MonitorOrderDisplay`의 자식 `TextMesh` Transform으로 잡고 **yaw뿐 아니라 pitch도 앙각에 맞춘다**(`AimPitchToward`). 아울러 판독 회차마다 `TextMesh.text` 실제값을 로그에 찍어 "표시 꺼짐"과 "안 보임"을 구분한다.
  - **결과: 3/3 전건 첫 회차 성공.** 로그의 `모니터표시="1"`로 **표시는 원래 켜져 있었음**이 확정됐다 — 원인은 잘림이었고, "집으면 숫자가 사라져서"라는 가설은 기각. VLM 판정문도 바뀌었다: `"green vertical bar only"` → `"a bright green vertical stroke ... consistent with a stylized digit '1' in low-resolution rendering"`. **프롬프트에 넣은 맥락 한 문장이 판단을 뒤집었고, 해상도를 올릴 필요가 없었다.**
  - 프레임 덤프는 다시 OFF.

### 🕒 [2026-08-10 19:04] - ⭐ 발표용 확정 측정 50판 — 서빙 70%, 배선대 판독 50/50

- **변경 목적**: 팀 기준(조건당 50판 이상)과 오라클(46/50)에 맞춘 확정 수치 확보.
- **세부 변경점 / 실측** (배치 50회 / 72.4분 / `demo_rehearsal_50회_20260810_190420.json`):

| 지표 | 값 | 95% CI |
|---|---|---|
| 시스템 서빙 성공률 | **35/50 = 70.0%** | 56.2 ~ 80.9% |
| 오라클 기준선(좌표 주입) | 46/50 = 92.0% | 81.2 ~ 96.8% |
| **창당 모델 성공률** | **35/195 = 17.9%** | 13.2 ~ 23.9% (오라클 32%) |
| VLM 확정률 | **619/1265 = 48.9%** | 46.2 ~ 51.7% |
| 배선대 번호 판독 | **50/50 = 100%** | 92.9 ~ 100% |
| 모델 픽업 | 1/50 | — |

  - **구성**: `qwen3-vl-plus`, 캡처 512×288, 앵커 4.5m, `ApproachAlreadyDone=false`, 재시도 6초×6, `_modelTargetSearch=false`.
  - **오라클과 신뢰구간이 겹치지 않는다**(56.2~80.9 vs 81.2~96.8). 좌표 주입을 화면 판독으로 대체한 대가이고, 창당 32%→17.9%가 그 총합이다. 원인 셋: 판정 지연 0→0.86~2.1초, 확정률 100%→48.9%, 앵커 2.5→4.5m.
  - 성공 35판 중 **첫 시도 성공은 6판**(2회 10, 3회 7, 4회 4, 5회 6, 6회 2). 재시도 5회가 70%를 만든 구조이므로 시스템 성공률과 창당 성공률을 반드시 함께 제시할 것.
  - **⭐ 오배달 계측은 신뢰할 수 없다**: 리포트의 `오배달 0/50`은 `DisableWrongServeForcedDelivery()`가 강제 전달 핸들러를 파괴해 **사건이 성립하지 않는** 결과다. 실제로는 **잘못된 손님에게 건네려 한 시도가 7건** 있었고(`Customer.OnWrongOrderServed` 로그 = "주문과 다른 음식이 왔다"), 게임 규칙(번호 불일치 시 거절)이 매번 막았다. VLM의 `TARGET_NOT_CONFIRMED` **70건**이 실제 식별 성과다. 발표에서 "오배달 0"을 성과로 말하면 안 된다.
  - **연출 문제 진단**: `RTT 중앙값 749ms`, 언더플로 중앙값 3틱(최대 31), staleness 스킵 최대 47틱. 회전 최대 180°/s이므로 **지연 한 번에 최대 135° 오버슈트**한다. 수집 때는 지연 0이라 같은 18°/틱이 문제되지 않았다 — **행동 스케일이 아니라 제어 루프 지연이 새 변수**다. 근본 해법은 RTT 개선이며, 회전 속도 하향은 증상 보상이자 또 다른 분포 이탈이라 실측 없이 채택 불가.
  - **무료 토큰**: `qwen3-vl-plus` 쿼터 소진(50판 완주). `qwen3-vl-flash`도 기소진. 모델별 쿼터는 독립이므로 `qwen3.7-flash`/`qwen-vl-max`/`qwen2.5-vl`에 각각 잔량이 있으나, **모델을 바꾸면 이 50판 수치가 그 모델의 것이 아니게 된다.**

### 🕒 [2026-08-11 12:25] - 회전 90 실험 50판 — 68%, 효과 없음 판정 + 배선대 판독 전 범위 검증

- **변경 목적**: 회전 속도 하향(180→90)의 서빙 성공률 효과를 50판으로 판정한다.
- **조건**: `vlm-track-smoothing` — 회전 90°/s·창 9초×4(런처 주입), 번호 1~13 무작위, VLM `qwen-vl-max`(plus/flash 쿼터 소진; `qwen3.7-flash`는 HTTP 400 형식 불일치, `qwen2.5-vl-72b-instruct`는 국제 엔드포인트 403).
- **측정 사고와 대응**: 배치1의 27~34판이 **0/8로 붕괴** — 원인은 모델이 아니라 ① GPU 경쟁(Desktop·브라우저 등 20여 프로세스) ② 추론 서버 노화(1.7h 가동, **스레드 51개** 누적, 워치독 "3초 무응답" 반복). 서버 재시작으로 해소. **오염 구간은 집계에서 제외**하고 배치2(새 서버 24판)와 합산했다. 사이클별 JSON 저장(오전 신설)이 이 복구를 가능하게 했다.
- **실측 (정상 환경 합산 n=50)**:

| 지표 | 회전 90 | 기준선 회전 180 |
|---|---|---|
| 서빙 성공률 | **34/50 = 68.0%** [54.2~79.2] | 35/50 = 70.0% [56.2~80.9] |
| 배선대 판독 | **50/50 = 100%** (#1~#13 전 범위, 두 자리 포함, 전건 첫 회차) | 50/50 (전부 #1) |
| 모델 픽업 | 0/50 | 1/50 |
| 성공 소요 중앙값 | 34초 (18~57) | 유사 대역 |

- **판정**:
  - **회전 하향 효과 없음** — 구간이 거의 완전히 겹친다. 용량을 절반 바꿔 반응이 없으므로 이 변수는 병목이 아니다(포화율 추정 10~30%와 부합). **회전·이동 속도 튜닝 계열은 기각.** 이동 속도 하향도 같은 이유 + 실패 시도의 86%가 "발화 0회"(손님 0.8m 앞에서도 안 누름)라 기각.
  - **배선대 판독은 전 범위 검증 완료** — "전부 #1" 각주가 필요 없어졌다. `qwen-vl-max` + 1~15 프롬프트 확장 조합 확정.
  - 병목 순위: ① VLM 확정률 ~49% ② 근거리 발화 결핍(재학습 영역) ③ RTT 770ms.
- **근거리 발화 결핍의 해석(팀 논의용)**: 수집을 전부 근거리 서빙으로 찍었어도 부족한 이유는 **공변량 이동** — 사람 시연은 "깨끗한 근거리"만 담고, 모델은 자기 오차가 누적된 "지저분한 근거리"에 도달한다. 같은 0.8m라도 분포가 다르다. 창당 32%(오라클)·재시도로만 회복되는 패턴이 이 해석을 지지한다. 처방은 양이 아니라 **구성**: 어긋난 시작 상태 → 재정렬 → 발화의 복구 케이스 시연(2차 트랜치 제안의 "복구 케이스 20%"와 동일 사상). 픽업(천장 조준)과 같은 병이므로 3차 트랜치로 묶을 수 있다. 재학습은 `xvla-base`부터 병합 재학습이 표준(효과 귀속·학습률 스케줄·과적합 사유).

### 🕒 [2026-08-11 12:50] - 배지 깜빡임 제거 — 캡처 직후 사람 화면용 원복

- **변경 목적**: 플레이 촬영 시 손님 배지가 링↔네모로 깜빡이는 문제(사용자 관찰)를 없앤다.
- **수정/추가된 파일**: [ObservationFrameCapture.cs](file:///C:/mainproject/Assets/Scripts/VLA/ObservationFrameCapture.cs) (수정 — VLA·VLM·수집 공용 경로)
- **세부 변경점**:
  - 원인: 8/07의 "캡처 직전 관측 규격 강제"가 그 프레임의 사람 화면 렌더에 새어 들어간다. 카메라별 onPreCull 원복은 신뢰 불가(8/07에 확인된 그 결함)라 콜백에 기댈 수 없다.
  - 수정: 캡처(픽셀 리드백)가 끝난 직후 **비관측 Game 카메라 기준으로 일반 규격을 확정 적용**한다. `OrientToCamera`가 카메라의 관측 등록 여부로 규격을 고르므로 같은 메서드를 재사용한다. AI 입력에는 영향 없음(리드백 후 실행).
  - 보강: `Camera.main` 태그에만 기대지 않는다 — 서빙 모드는 카메라를 스왑하므로 태그가 없을 수 있다. 폴백으로 `Camera.allCameras`에서 비관측 Game 카메라를 찾는다.
  - **실측: Game 뷰 깜빡임 소멸(사용자 확인).** Scene 뷰의 잔여 깜빡임은 에디터 전용 현상으로 허용 — 촬영은 Game 뷰 기준이다.
- **미결**: ① 트레이 수거 "카메라에 트레이 안 잡힘"(팀원 보고) — 배지·모니터·픽업과 같은 pitch 계열로 추정, 팀원의 프레임 덤프 확인 대기. 확인되면 수거 판정 직전 트레이 조준 스냅(`AimPitchToward` 재사용) 투입. ② 포화율 계측(기획서 1단계) 미구현.

## 📌 14단계: ⑥ 손님 배지 확인 주체 전환 — VLM 게이트 배제, VLA 단독 측정

- **사용자 지시 프롬프트 원문**: "6번에서 손님 배지 확인을 vla가 하게 바꿔야 대는데 그렇게 바꾸고 리허설 돌리고 싶어" → 지시문 모드 선택지 중 "1번 추천대로 진행해줘(SERVE+CONFIRMED 고정)".
- **기술적 해결책 및 ADR 요약**:
  - X-VLA는 액션 모델이라 배지 판독을 텍스트로 답할 수 없다 — 판별력은 **행동(옳은 손님에게만 발화)**으로만 측정된다. 서빙 성공 = 게임의 번호 일치 검사 통과, 오배달 시도율 = 판별 실패 지표.
  - 고정 지시문은 `SERVE + TARGET_CONFIRMED` 채택: 학습에 있는 조합이고(라벨러 규칙표), 오라클 트랙이 같은 지시문 직행으로 92%를 냈다. 대안(`SEARCH + UNCLEAR` 고정)은 학습 라벨상 그 상태의 발화 데이터가 없어 전패가 예상돼 기각.
  - 구현은 픽업 경로(`RunVlaPickupAttempt`)의 선례를 따랐다 — FSM 드라이버 롤아웃 없이 `TrySetInstruction`만 쓰면 지시문 브리지가 유휴라 덮어쓰지 않는다. 토글 기본 false + 런처 주입 방식이라 기준선·평가·V2 트랙은 무변화.
  - 배선대 판독(①)의 VLM은 유지 — 이번 실험 대상은 ⑥뿐이다.

### 🕒 [2026-08-12 09:48] - ⑥ 배지 확인 VLA 단독 모드 구현 (리허설 전)

- **변경 목적**: "지금까지 서빙 70%에서 VLM 게이트의 몫이 얼마인가"를 재기 위해, 서빙 시도에서 VLM-FSM을 배제하고 VLA가 관측 화면만으로 손님을 판별하는 구성을 만든다.
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정)
- **세부 변경점**:
  - `_vlaBadgeConfirm` 토글 신설(기본 false) + 상수 `STAGE_SERVE_INTERACT("SERVE")` 추가.
  - `RunVlaAttempt` 분기: 토글 on이면 ① 드라이버 `TryBeginRollout` 대신 지시문을 `serve customer N TASK_STAGE=SERVE VLM_RESULT=TARGET_CONFIRMED`로 직접 고정 ② `WaitForVlmConfirm` 생략(판정 주체 없음) ③ 루프의 `_fsmDriver.Tick`·`HasFatalVlmError` 생략 ④ finally의 `EndRollout` 생략, 종료 로그는 `_policy.Instruction` 기준으로 전환.
  - `DemoCycleResult.badgeConfirmMode` 필드 추가("vlm"/"vla") — JsonUtility가 자동 직렬화하므로 리허설 JSON에 판별 모드가 판마다 남는다. 배치 코드는 무변경.
  - 런처: `_vlaBadgeConfirm=true` 주입 블록 추가(회전 실험 주입과 같은 패턴, 되돌릴 때 블록만 삭제). 짝 기준선을 주석에 명기 — 회전 90 조건이 함께 주입되므로 비교 대상은 34/50(68%)이다.
- **예상 판독 포인트(리허설 전 기록)**: 성공률이 68% 대비 크게 무너지고 오배달 시도가 늘면 "식별은 VLM의 몫이었다"가 입증된다. 성공률이 유지되면 게이트는 불필요한 지연이었다는 뜻이 된다. 실패 시도의 86%가 발화 0회였던 기존 관찰이 어느 쪽으로 움직이는지도 함께 볼 것.

### 🕒 [2026-08-12 09:55] - 리허설 스모크 10회 메뉴 신설 + VLA 서버 기동

- **변경 목적**: ⑥ VLA 단독 모드 첫 측정은 10판 스모크가 적절(8/11 프롬프트 스모크와 동일 규모). 종전 스모크는 인스펙터에서 `_cycles`를 손으로 바꿔 재현이 안 됐다.
- **수정/추가된 파일**: [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정)
- **세부 변경점**:
  - `StartRehearsalBatch(int cycles)` 공통화 — "리허설 배치 시작"(50회)과 "리허설 스모크 10회 시작" 메뉴가 판수를 **항상 명시 설정**해, 직전 실행이 남긴 값이 다음 배치로 새지 않는다.
  - VLA 서버는 conda `vla` 환경에서 `serve_xvla_FSM.py --checkpoint TeamMechu/xvla-FSM-serve-tray --port 8765`로 기동.

### 🕒 [2026-08-12 10:20] - ⑥ VLA 단독 스모크 10판 — 70%, 오배달 시도 0건

- **변경 목적**: VLM 게이트 배제 구성의 첫 실측 (조건: VLA 단독 + 회전 90 + 번호 무작위, 새로 기동한 추론 서버).
- **수정/추가된 파일**: 코드 무변경 — 측정만. 리포트 `demo_rehearsal_10회_20260812_095610.json`.
- **세부 결과**:
  - **서빙 7/10 = 70%** (짝 기준선: 회전 90 + VLM 게이트 34/50 = 68%). 실패 3판 전부 `vla_timeout_exhausted` — 대본이 서빙한 판은 없다.
  - **오배달 시도 0건** ('주문과 다른 음식이 왔다' 로그 0). 서빙 구간 VLM 판정 0건 확인(조건 청정), 전 판 `badgeConfirmMode="vla"`.
  - 배선대 판독 10/10 전건 첫 회차. 모델 픽업 **2/10** (기준선 0~1/50 — 주목, 표본 부족).
  - 첫 시도 성공 4/7 — 기준선(첫 시도 6/35)보다 비율 높음. VLM 확정 대기(최대 2.5초)와 판정 지연이 사라져 창 전체가 행동에 쓰인 효과로 추정.
  - 발화 패턴: 성공 시도는 전부 발화 1~2회 + 손=빈손. 실패 판에도 발화 1~5회가 있으나 오배달 시도 0 → 잘못된 손님이 아니라 비대상(허공)에 발화한 것.
- **판정(잠정, n=10)**: VLM 게이트를 빼도 성공률이 유지된다 — 이 구성(자세 스냅이 타깃을 향한 상태)에서 VLM ⑥ 게이트는 식별 기여보다 지연 비용이 컸을 가능성. 단 CI [39.7~89.2]가 넓어 확정은 50판 본배치 필요. "VLA가 배지를 읽었다"의 직접 증명은 아님 — 옳은 손님만 골라 발화(번호 일치 검사 통과)했다는 행동 증거다.

## 📌 15단계: 판별 교차 실험 — "일치해서 줬다" vs "정면이라 줬다" 분리 측정

- **사용자 지시 프롬프트 원문**: "'일치해서 준 것'과 '정면에 있는 사람에게 준 것' 이걸 구분하고싶은데 이걸 구분할 수 있는 테스트 10회 어떻게 진행하면 될까" → "ServeMode 씬 복사해서 복사한 씬에서 테스트 해 씬 이름은 TESTDAIN"
- **기술적 해결책 및 ADR 요약**:
  - VLA 단독 스모크(70%, 오배달 0)는 자세 스냅이 항상 정답 손님을 향해 판별력의 직접 증명이 아니었다. 홀수 판 일치(대조군) / 짝수 판 불일치(실험군) 5:5 교차 설계로 분리한다.
  - 불일치 판은 기존 `navOrder`(목적지≠과제) 분리 구조를 재사용 — navOrder만 데코이(다른 번호 착석 손님)로 바꾸면 앵커·자세·후퇴 판정이 전부 데코이 기준으로 따라오고, 지시문·트레이·성공 판정은 원래 주문 그대로다.
  - 판정 지표: 실험군에서 데코이에게 발화하면 게임 규칙이 거절하며 '주문과 다른 음식이 왔다' 로그가 남는다 — 그 빈도가 "정면이라 줬다"의 증거. 발화를 참으면(대조군 발화율과 대비해) "번호 대조"의 증거.
  - 테스트는 ServeMode 씬 사본(TESTDAIN.unity)에서 수행 — 팀 공용 씬 동시 작업 회피(협업 룰 6-5).

### 🕒 [2026-08-12 10:35] - 판별 교차 실험 구현 + TESTDAIN 씬 생성

- **변경 목적**: VLA의 번호 대조 능력을 정면 편향과 분리 측정하는 5:5 교차 실험 장치.
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정)
  - [TESTDAIN.unity](file:///C:/mainproject/Assets/Scene/TESTDAIN.unity) (신규 — ServeMode.unity 사본, 메타는 유니티가 새 GUID로 생성)
- **세부 변경점**:
  - `_badgeCrossCheck` 토글 + `_crossCheckCycleIndex` 홀짝 카운터 신설. 짝수 사이클에서 `FindSeatedDecoyOrder`(타깃과 다른 번호의 착석 주문 첫 번째)를 골라 `navOrder`를 데코이로 교체. 데코이가 없으면 일치 판으로 진행하고 경고 로그.
  - `DemoCycleResult`에 `poseMismatch`·`poseTargetOrderNumber` 추가 — JSON에서 두 군 분리 집계.
  - 런처: "판별 교차 실험 10회 시작" 메뉴 신설. 배치 시작 시 `_badgeCrossCheck`·카운터를 항상 명시 설정/리셋해 패리티 누수 방지.

### 🕒 [2026-08-12 10:50] - 불일치 전판 속행 모드 + 판별 관측 로그 (사용자 지시 반영)

- **변경 목적**: "시간 없으니 일치 5판 빼고 불일치로 10번" + "모델이 일치/불일치로 판단하는지 로그로 보고 싶다"는 지시 반영. 대조군(일치)은 같은 날 VLA 단독 스모크 7/10이 대신한다.
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정)
- **세부 변경점**:
  - `_crossCheckMismatchOnly` 토글 — 켜면 전 사이클 불일치(데코이 정면).
  - **판별 관측 로그** — VLA의 판단은 내부 값이 없으므로 행동으로 읽는다. `RunVlaAttempt` 루프에 틱 단위 응시 분류(`FindAimedCustomer` 재사용: 지시타깃/데코이/타손님/허공)와 발화 순간 조준 귀속을 추가. 발화 즉시 `판별 관측 — 발화 N회, 조준=데코이 #M` 로그, 시도 종료 시 `판별 관측 요약 — 응시틱(…)=a/b/c/d, 발화(…)=e/f/g/h` 로그. 해석: 데코이 응시 많음+데코이 발화 0 = 불일치 판단(거부) / 데코이 발화>0 = 일치 오판 / 응시 0 = 판단 이전(조준 문제).
  - 런처 "판별 불일치 10회 시작 (속행)" 메뉴 — 모델 픽업 off(대본이 즉시 들려줌) + 배선대 판독 생략(`_vlm` null, Qwen 불필요)으로 판당 시간 단축. 손님 스폰·조리는 배지·트레이의 전제라 유지. 모든 주입값은 배치마다 명시 설정해 잔여값 누수 방지.

### 🕒 [2026-08-12 11:05] - 판별 불일치 10판 결과 — 번호 대조 능력 없음 판정

- **측정**: `demo_rehearsal_10회_20260812_104130.json` (10판 전부 불일치, 13.7분 완주).
- **핵심 결과**:
  - 데코이(틀린 번호 손님)에게 **조준 발화 25회**, 그중 **17회는 게임 서빙 판정까지 도달**해 '주문과 다른 음식이 왔다'로 거절됨. 데코이 발화가 나온 판 6/10.
  - 데코이 응시틱은 충분했다(시도당 수백~1000+틱, 최대 1066/1067틱 = 창 내내 응시) — **배지를 볼 기회가 없어서가 아니라, 보고도 번호를 대조하지 않은 것.**
  - 데코이 발화 0인 4판은 "거부"가 아니라 허공 발화·낮은 응시(조준 문제)로 설명된다.
- **판정**: 대조군(같은 날 일치 스모크 7/10 서빙)과 합치면 — **같은 지시문(SERVE+CONFIRMED) 아래에서 정면 손님이 정답이든 오답이든 발화 행동이 동일하다. 배지 번호는 행동에 영향을 주지 않는다.** "일치해서 준 것"이 아니라 "정면이라 준 것"이 맞다. 아침 스모크의 오배달 0은 판별력이 아니라 정면 배치의 결과였고, 실제 번호 판별은 게임 규칙(불일치 거절)과 VLM 게이트가 해온 것이다.
- **함의**: ⑥ 손님 배지 확인을 VLA에 맡길 수 없다(현 체크포인트 기준). 파이프라인에 VLM 게이트(또는 재학습: 불일치 상황 + 거부 행동 시연 데이터)가 필요하다는 기존 진단 재확인. 발표에서 "VLA가 번호를 확인한다"고 말하면 안 된다.

### 🕒 [2026-08-12 11:30] - NOT_CONFIRMED(거부 시연) 집계 스크립트 신설

- **변경 목적**: 재라벨링 전략(정답 토큰 누수 제거)의 실행 가능성을 판단하려면 300편 서빙 데이터에 거부 시연이 실제로 몇 편·몇 구간·몇 프레임인지 필요하다.
- **수정/추가된 파일**: [count_fsm_labels.py](file:///C:/mainproject/vla_server/count_fsm_labels.py) (신규, 읽기 전용)
- **세부 변경점**:
  - 변환기(convert_to_lerobot_FSM.py)와 **같은 에피소드 순회·선별 규칙 + 같은 재라벨(relabel_fsm_steps)**을 거친 뒤 집계 — 결과가 "모델이 실제로 학습한 분포"와 일치한다. 원본(재라벨 전) 분포도 병기해 재라벨 효과를 비교 가능.
  - 출력: VLM_RESULT 분포, 단계+결과 조합, NOT_CONFIRMED의 에피소드/연속구간/프레임 수와 비율, 상위 20 에피소드.
  - 의존성은 표준 라이브러리 + FSM_task_contract뿐(legacy의 numpy/PIL 미사용) — 어느 PC에서든 python만 있으면 돈다. Windows cp949 콘솔 대비 UTF-8 출력 강제.
  - ⚠ 이 PC에는 원본 녹화(steps.jsonl)가 없다(FirstPersonVlmVlaDataset_MainGameParityV3/Serve 비어 있음) — 녹화 보관 PC 또는 Modal 볼륨(vla-fsm-dataset)에서 실행해야 한다.

### 🕒 [2026-08-12 12:10] - 번호×좌석 상관 검사 스크립트 신설 (재라벨링 사전 점검 1번)

- **변경 목적**: 재라벨링 후에도 남을 수 있는 두 번째 지름길(번호↔좌석 상관 → 숫자 대신 자리 암기) 검사. 좌석 정보는 원본 manifest(orderNumber/seatId/customerAppearanceId)에만 있고 HF 변환본에는 없음(컬럼 전수 확인) — 원본 보관 PC에서 실행해야 한다.
- **수정/추가된 파일**: [count_seat_number.py](file:///C:/mainproject/vla_server/count_seat_number.py) (신규, 읽기 전용)
- **세부 변경점**:
  - manifest.json만 읽는 초경량 집계 — count_fsm_labels.py와 같은 학습 선별 규칙 적용.
  - 출력: 번호×좌석 / 번호×외모 Cramér's V(scipy 없이 직접 계산, <0.3 안전 / 0.3~0.5 주의 / >0.5 위험), 번호별 최빈 좌석 점유율(≥50% 경고 플래그), 관측/가능 조합 수.
  - 참고: 수집 파이프라인에 TeleopHoldoutKey(번호×외모×좌석 조합 추적)가 이미 존재 — 의도적 분산의 흔적이나 실분포는 실측 필요.

### 🕒 [2026-08-12 13:05] - HF 변환본 거부 데이터 전수 집계 완료 (재라벨링 사전 점검 3번 확정)

- **측정**: `TeamMechu/serve-tray-FSM-dataset` 전체 52파일 원격 집계 (task_index 컬럼 스트리밍).
- **결과**:
  - 전체 80,271프레임 (메타 합계와 일치 — 교차 검증 통과) 중 거부(NOT_CONFIRMED) **3,867프레임**.
  - **서빙 프레임(49,979) 기준 7.7%** — 걱정 기준선(3%)의 2.5배 여유.
  - 거부 사건(연속 구간) **459개** / 에피소드 201개 (편당 평균 2.3회 거부), 에피소드당 거부 프레임 중앙값 15(≈1.5초), 최대 104.
- **판정**: **가중 샘플링 불필요.** 거부 사례 459건은 재라벨링만으로 판독 학습 유인을 만들기에 충분한 규모. 좌석 상관(1번)은 프레임 군집 검사 진행 중.

### 🕒 [2026-08-12 13:20] - 재라벨링 설계 결정: 서빙 지시문 VLM_RESULT 꼬리표 제거 (A안)

- **사용자 결정**: "A안으로 가자" — 재라벨링 시 서빙 과제 지시문에서 `VLM_RESULT` 꼬리표를 제거한다.
- **확정 계약**: 서빙 `serve customer <N> TASK_STAGE=<ACQUIRE_SERVING_TRAY|SEARCH_CUSTOMER|DONE>` (판정 축 없음) / 수거는 기존 계약 그대로 (`... VLM_RESULT=<결과>` 유지).
- **근거**: UNCLEAR 고정안(B)은 같은 체크포인트 안에서 수거 과제의 실제 판정값 UNCLEAR와 의미가 충돌한다. 죽은 토큰을 남길 이유가 없음.
- **영향 범위**: 변환기 문자열 조립(서빙만 꼬리표 생략) + Unity VLA 단독 지시문 상수 1줄. 추론 서버는 문자열 통과라 무변경. vla_spec 계약 문서 갱신 필요(팀 공유).
- 사전 점검 현황: ③ 거부 데이터 459건/7.7% 확정(가중 샘플링 불필요), ① 좌석 상관 프레임 군집 검사 진행 중, ② 본 결정으로 종결.

### 🕒 [2026-08-12 13:40] - 좌석-번호 상관 검사 완료 (사전 점검 1번 잠정 통과) — 재라벨링 사전 점검 전체 종료

- **측정**: 서빙 300편의 서빙 성사 프레임을 HF에서 추출, 배경 군집화(k=8~16, 시드 3개) × 주문 번호 상관.
- **결과**: **번호×좌석군집 Cramér's V = 0.21** (0.196~0.227, k·시드 전반에 안정) — 안전선 0.3 미만. 에피소드 이미지 통계 프록시(V=0.23)와 독립적으로 일치.
- **몽타주 눈검증**: 군집이 조명·색감 영향으로 좌석 단위로 깨끗하진 않음(근사 한계). 단 유사 장면 군집 안에 서로 다른 번호(#3·#13·#11·#6 등)가 섞여 있음을 직접 확인 — 같은 장면류에 여러 번호가 나온다는 정성적 방증.
- **판정**: **강한 좌석 지름길 신호 없음 — 잠정 통과.** 군집≈좌석이 근사인 만큼 정밀 확정은 원본 manifest 기반 count_seat_number.py(팀원 PC, 선택 사항)로, 행동 수준 최종 안전망은 재학습 후 옆자리 데코이 교차 실험으로 잡는다.
- **사전 점검 종합**: ① 좌석 상관 잠정 통과(V=0.21) ② 지시문 계약 A안 확정(VLM_RESULT 제거) ③ 거부 데이터 459건/7.7%(가중 샘플링 불필요) → **재라벨링 구현 착수 조건 충족.**

## 📌 16단계: 배지 판독 재라벨링(픽셀 계약 A안) 구현

- **사용자 지시 프롬프트 원문**: "A안으로 가자" → "검토 최종으로 한 번 해봐 이제 재라벨링 해도 되는지" → "그럼 어케하라고" (구현 착수).
- **기술적 해결책 및 ADR 요약**:
  - 정답 누수 3곳(거부 NOT_CONFIRMED, 확정 CONFIRMED 전환, 성공 프레임 SERVE+CONFIRMED 강제)을 제거하는 픽셀 계약 신설: `serve customer N TASK_STAGE=<ACQUIRE_SERVING_TRAY|SEARCH_CUSTOMER|DONE>` — 판정 축 없음, 단계 경계는 객관적 이벤트(트레이 획득/종료)만.
  - 최종 검증에서 "서버 무변경" 가정이 틀렸음을 발견 — `serve_xvla_FSM.py`가 매 요청을 `parse_fsm_task`로 검증하므로, parse를 두 계약(기존/픽셀) 수용으로 확장. 기존 클라이언트는 항상 VLM_RESULT를 보내므로 동작 무변화.
  - 기존 경로 완전 보존: 신규 함수(`_relabel_serve_pixel`, `compose_pixel_task`) + 변환기 opt-in 플래그. 수거 과제는 어느 모드든 기존 계약.

### 🕒 [2026-08-12 14:05] - 픽셀 계약 재라벨링 구현 + 테스트 7/7 통과

- **변경 목적**: VLA가 배지 숫자를 픽셀로 읽어야만 행동을 맞출 수 있는 학습 데이터 계약(16단계 ADR).
- **수정/추가된 파일**:
  - [FSM_task_contract.py](file:///C:/mainproject/vla_server/FSM_task_contract.py) (수정 — PIXEL_SERVE_STAGES·compose_pixel_task·_relabel_serve_pixel 신설, parse_fsm_task 이중 계약, relabel_fsm_steps serve_pixel 인자, compose_step_task 빈 결과 분기)
  - [convert_to_lerobot_FSM.py](file:///C:/mainproject/vla_server/convert_to_lerobot_FSM.py) (수정 — `--serve-pixel-labels` 플래그 전 구간 배선)
  - [serve_xvla_FSM.py](file:///C:/mainproject/vla_server/serve_xvla_FSM.py) (수정 — /health 계약 표기만; 검증 로직은 contract 모듈 공용)
  - [count_fsm_labels.py](file:///C:/mainproject/vla_server/count_fsm_labels.py) (수정 — `--serve-pixel` 검증 모드)
  - [test_FSM_task_contract.py](file:///C:/mainproject/vla_server/test_FSM_task_contract.py) (수정 — 픽셀 계약 4케이스: 접미사 생략+parse 왕복, 판정 단계 거부, 재라벨 축 제거, 레거시 보존)
- **세부 변경점**:
  - 픽업 성공 프레임은 ACQUIRE 유지(행동 조건이 '집기' — 기존 SERVE 프레임 규약과 동일), 다음 프레임부터 SEARCH_CUSTOMER.
  - 테스트 7/7 통과, 수정 4파일 py_compile 통과.
- **남은 실행(팀 조율)**: ① 팀원 PC 재변환 `--serve-pixel-labels` + 새 repo-id → 검증 `count_fsm_labels.py --serve-pixel` → 업로드·Modal 재학습(xvla-base부터) ② (선택) `count_seat_number.py`로 좌석 상관 정밀 확인 ③ 신모델 도착 후 Unity 지시문 상수 2곳(서빙 단독·픽업) 픽셀 계약으로 수정 → 판별 교차 실험 재측정. ⚠ 신모델은 서빙에서 VLM 게이트 모드와 비호환 — VLA 단독 모드 전용. 기존 체크포인트·데이터셋은 이름 분리로 보존, 8/13 발표는 기존 구성 그대로.

## 📌 17단계: 트레이 수거 판별 스모크 (정상 5 · 음성 5)

- **사용자 지시 프롬프트 원문**: "트레이 수거 평가러너를 돌리고 싶어 방식은 트레이 배치 → NavMesh로 트레이 3m 전까지 이동 → AI 카메라가 트레이를 조준 → VLM이 트레이 인식 → VLA가 마지막 접근 및 interact로 픽업 → NavMesh로 반납 스테이션 2m 전까지 이동 → VLA가 반납 스테이션을 인식 → VLA가 interact로 트레이 반납 → 트레이가 TrayStation 하위로 들어갔는지 확인. 이거 그대로 해주고 스모크 10번을 돌리는데 그 중 5번은 정상적으로 해주고 나머지 5번은 일부러 빈 트레이가 없는 테이블 근처로 가게 해줘. 지금 해보고 싶은게 테이블에 빈 트레이가 있는걸 인식해서 상호작용을 하는지 알아보고 싶은거야."
- **기술적 해결책 및 ADR 요약**:
  - 요청한 정상 파이프라인은 기존 `수거 스모크 10회`(RunOneCollectionCycle: 3m 접근 → 조준 → VLM 확인 → VLA 픽업 → 2m 반납 접근 → VLM 확인 → VLA 반납 → IsChildOf(TrayStation) 판정)와 정확히 일치 — 재사용하고 음성(트레이 없음) 판만 신설.
  - 음성 판은 홀을 초기화(트레이 0개)한 뒤 무작위 실좌석의 테이블 지점(ServingTray.PlaceTrayOnTable과 동일 기하)을 동일한 3m 접근·조준 경로로 조사하고, 동일 수거 FSM을 제한 시간(30초) 동안 돌린다. 판정: correct_reject(성공) / vlm_false_confirm(지시문 APPROACH_EMPTY_TRAY 관측) / false_interact(발화≥1) / false_pickup(오집기).
  - 접근 기하는 위치 기반 본체로 분리해 정상·음성 두 조건이 같은 기하를 쓴다(조건 등가성). 홀짝 규약(홀수=정상, 짝수=음성)은 기존 판별 교차 실험과 통일.

### 🕒 [2026-08-12 15:00] - 수거 판별 스모크 구현 (정상5·음성5)

- **변경 목적**: 빈 트레이가 "보일 때만" 상호작용하는지(참 양성/참 음성 판별력) 측정 — 17단계 지시.
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정 — RunOneNegativeCollectionProbe·ComputeSeatTableFocusPoint 신설, TryGetCollectionApproachPose를 위치 기반 본체로 분리)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정 — PrepareNegativeCollectSmokeScenario·TryPickRandomProbeSeat 신설)
  - [DemoTrayCollectionSmokeRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoTrayCollectionSmokeRunner.cs) (수정 — StartMixedSmoke/RunMixedSmoke 신설, 기존 StartSmoke 무변경)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정 — 메뉴 "수거 판별 스모크 10회 시작 (정상5·음성5)" 신설, 기존 수거 스모크와 조립 공용화)
- **세부 변경점**:
  - 음성 판은 좌석·테이블 좌표를 접근·조준에만 쓰고 VLM/VLA에는 화면·FSM 문자열만 전달(정상 판과 동일 규약).
  - 회차별 로그 `[TrayCollectionSmoke] N/10 [정상|음성] — 성공/실패 (reason=...)`, 최종 집계는 정상 x/5 성공·음성 y/5 정상 거부로 분리 출력.
  - 실행: Play → Tools → 데모 서빙 → "수거 판별 스모크 10회 시작 (정상5·음성5)" (VLA 서버 8765 선행 필수).

### 🕒 [2026-08-12 16:10] - 수거 판별 스모크 10판 측정 결과 (회전 90 조건)

- **결과**: 정상 4/5 성공(1건 timeout) · 음성 0/5 정상 거부(5건 전부 false_interact).
- **핵심 분해 — 판별력은 층별로 갈린다**:
  - **VLM 게이트는 5/5 정상**: 없는 트레이를 "있다"고 오확정한 판 0회. 음성 판 내내 UNCLEAR → RECHECK_EMPTY_TRAY 유지, APPROACH 전이 없음. 배치 전체 VLM 수거 판정 89건 중 CONFIRMED 11(전부 정상 판)·UNCLEAR 78·NOT_CONFIRMED 0.
  - **VLA는 게이트를 무시하고 발화**: 지시문이 RECHECK+UNCLEAR(미확정)인데도 5판 모두 interact 1~10회 발화. 빈 테이블이라 집을 것이 없어 false_pickup은 0건.
- **결론**: "빈 트레이 인식 → 상호작용" 조건화는 VLM 층에만 존재. VLA 발화는 지시문 판정 축과 무관하게 나온다 — 16단계(서빙 VLM_RESULT 꼬리표 무시 정황)와 같은 계열. 실전 위험은 빈 테이블이 아니라 "집을 것이 있는" 테이블(식사 중 트레이) 앞 오발화이며, 이는 wrong_or_loaded_tray 가드가 막는다.
- **조건 명시**: vlm-track-smoothing @ 회전 90°/s 주입 + qwen-vl-max, n=10 (탐색 규모).

---

## 📌 18단계: 구간 ④(손님 탐색) 모델화 방안 검토 + 홀 끝-끝 관측 실물 진단

**사용자 지시 프롬프트 (요약)**: 배선대 픽업 후 트레이 번호와 맞는 손님을 찾는 과정이 현재 코드(번호→좌표→NavMesh)로 동작한다. 코드를 쓰지 않고 모델을 쓰는 방법을 찾아라. 민수 제안(VLM이 화면을 보며 VLA를 연속 조종해 탐색)의 지연·토큰도 평가하라. 이후: 대안들의 장단점 설명, VLM/VLA 관측 해상도 확인, 홀 "끝에서 끝" 거리에서 배지가 실제 몇 픽셀로 보이는지 실물 캡처 요청.

**에이전트 기술 해결책 및 ADR 요약**:
- 민수 안(연속 조종)은 종이 계산으로 기각 권고: RTT 802ms → 스텝당 2~3초 × 15~40스텝, 판당 +20~52K 토큰. 치명 결함은 별도 — 탐색 거리 배지 확정률 3.5% 실측(멀리서는 번호 판독 자체가 불가)이라 조종을 개선해도 상속됨.
- 대안 축: "모델에게 언제·몇 번 묻나". ① 파노라마 원샷(스윕 6~8프레임 → 멀티이미지 1콜로 손님 방향만 질의) ② 순회+근거리 확인(사이클당 손님 3명이라 최악 3방문) ③ 장부(사전 스캔 캐싱) ④ VLM 전용 해상도 상향. **권고: ①+② 하이브리드** (탐색 질의 1콜, 번호 확인은 기존 ⑥ 재사용, 커닝(번호→좌표) 제거). 진짜 최종형은 VLA 탐색 재학습(3차 트랜치)이며 하이브리드는 징검다리.
- 관측 경로 확인: 원본 512×288(16:9) 공용 — VLM은 그대로, VLA는 서버에서 256×256(1:1, 종횡비 무시)으로 리사이즈(학습 분포 고정이라 변경 금지).

### 🕒 [2026-08-12 17:40] - 홀 끝-끝 관측 프레임 진단 도구 신설

- **변경 목적**: 원거리(홀 대각선)에서 손님 배지가 VLM 실규격 512×288 프레임에 몇 픽셀로 찍히는지 실물 확인 — 파노라마 스윕 안의 "원거리에선 방향만, 번호는 근거리" 2단 설계 근거 확보.
- **수정/추가된 파일**: [HallEndFrameCapture.cs](file:///C:/mainproject/Assets/Editor/HallEndFrameCapture.cs) (신규 — 에디터 전용 1회성 진단 도구, 본편·서빙 모드 코드 무수정)
- **세부 변경점**:
  - 메뉴 Tools > 데모 서빙 > "홀 끝-끝 프레임 캡처". 2클릭 구조(1클릭: 손님 1명 스폰, 2클릭: 캡처).
  - (코너, 좌석) 수평 거리 최대 짝 선택 → 손님을 그 좌석으로 이동 → 리그를 반대편 코너(경계 +1.2m 바깥, NavMesh 스냅, 손님 반경 2.5m 코너 회피)로 텔레포트 → 관측 카메라로 512×288 JPG 저장(persistentDataPath/vlm_frames_manual/).
  - 시행착오 3건 반영: 리그는 이름이 아니라 ServeModeCharacterSwap 역할 바인딩으로 해석(CookRig 오선택 방지) / 착석 로직이 손님을 매 프레임 되돌리므로 손님 이동은 수동 렌더 직전에 적용 / 관측 배지 규격(네모·×2·링 숨김)은 ObservationCameraRegistry에 캡처 순간만 등록·해제로 강제.
  - **실측 결과: 22.7m에서 배지 폭 약 12px** — 숫자 획 1~2px로 판독 불가(사람 눈으로 "1"만 간신히 추정). 손님 몸통은 색 덩어리로 식별 가능. → "원거리 번호 직독 불가, 사람 존재 검출은 가능" 전제 실증. 탐색 거리 확정률 3.5% 실측과 부합.
