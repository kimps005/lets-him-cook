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

## 📌 4단계: 데모 트랙(트랙 1) — 모델 확정 및 핸드오프 파라미터 결정

**사용자 지시 프롬프트 원문(요지):**
> 데모 모델은 X-VLA V2로 확정 (t1은 서빙 거리 발화 결핍, V2가 그걸 고친 버전). 조건: 데모 파이프라인이 힌트를 반드시 공급할 것 — V2는 힌트 90/10로 학습돼 VISUAL_HINT=unavailable에 약함. HANDOFF 단계에서 지시문을 `serve customer {N} VISUAL_HINT={힌트}`로 합성하고, 힌트 어휘·형식은 train_xvla.py의 HINT_VOCABULARY/HINT_TEMPLATE과 한 글자도 다르지 않게. 힌트 계산은 TeleopEvalRunner의 oracle 경로 재사용(데모 트랙은 특권 정보 허용). 핸드오프 반경·폴백·t1 교차 확인·VLM 포함 여부·카메라 튜닝은 에이전트가 정하고 정한 값만 prompts 파일에 기록. 일정: ~8/6 NAVIGATE, ~8/9 VLA 연결+리허설, ~8/13 통합 리허설.

**에이전트의 기술적 해결책 및 ADR 요약 (2026-08-03 결정값):**
- **데모 모델**: X-VLA V2 확정 (사용자 결정). 지시문은 항상 힌트 접미사 포함 — 템플릿·어휘의 단일 출처는 `train_xvla.py`(HINT_TEMPLATE/HINT_VOCABULARY)이며 TeleopEvalRunner.HINT_TEMPLATE과 일치함을 확인.
- **핸드오프 방식** (2026-08-03 사용자 후속 지시로 최종 확정): 트레이 전달의 **이동 전 구간을 NavMesh(대본)가 담당** — 배선대 앞 이동 → 트레이 픽업(대본, 확정적) → **좌석 앞 핸드오프 앵커(명목 4.5m)** 까지 운반. VLA는 앵커→손님의 마지막 구간(접근+서빙 발화)만 수행. 근거: ① 트레이 픽업은 알려진 실패 지점(TryPickup은 조준 무시 2m 최근접 — 학습 규약과 상이)이라 대본이 우회, ② "트레이 들고 손님 앞 4.5m"는 학습 에피소드 중반부에 항상 나오는 분포 내 상태, ③ VLA 잔여 구간이 정확히 V2가 고쳐진 검증 능력(서빙 거리 발화)과 일치. 앵커 거리는 리허설 성적에 따라 손님 쪽으로 당길 수 있는 조절 손잡이(극단은 서빙 반경 2.5m 부근 = 발화만 검증). 앵커는 씬이 아닌 코드 관리: 자동 산출(좌석→배선대 방향 4.5m + NavMesh 스냅) + 좌석별 수동 오버라이드 리스트. NavMesh 베이크는 **런타임 베이크**(NavMeshSurface.BuildNavMesh) — 씬 재복제 시 에디터 베이크 유실 문제 회피(NormalizeTrayAnchors 관례). 대본 주행은 NavMeshAgent가 아니라 **경로 계산(NavMesh.CalculatePath) + AI_Movement 공개 API 추종** — NavMeshAgent↔CharacterController의 위치 소유권 충돌(명세가 우려한 핸드오프 전환 막힘)을 원천 제거.
- **VLA 실패 폴백**: **타임아웃 30초 + 재시도 1회**만 우선 구현 (재시도 = 앵커 복귀 + 지시문 재설정 + 재발화). 재시도 실패 시 최종 처리(스크립트 서빙 마무리 vs 실패 처리)는 8/9 리허설 성공률 보고 확정 — 세 갈래 선구현은 과잉이라 배제.
- **t1 교차 확인**: 8/9 리허설에서 **동일 시드 10회씩** V2/t1 비교 (TeleopEvalBatch 재사용, 체크포인트 교체 2회 실행). 지표: served율 + firesHoldingTargetTray + minFireDistanceMeters. V2가 기대 이하일 때 되돌릴 근거 확보용.
- **VLM(번호 읽기)**: **데모 미포함**. 지시문 번호는 주문 시스템에서 직접 수급, VLM은 발표 자료 설명으로 대체. 근거: 데모 트랙은 이미 oracle 힌트로 특권 정보를 쓰므로 번호도 특권 경로가 일관되고, VLM 통합은 추론 지연·오독이라는 실패 요인만 추가. 8/9 리허설에서 일정 여유 확인 시 재검토(8/13 전 한정).
- **핸드오프 카메라/정렬**: yaw = **타깃 손님 방향 정면 스냅** (대본이 픽업을 끝낸 뒤라 힌트 타깃이 손님이므로; RotateBy 즉시 스냅). pitch 초기값 = **의미론적 +10°(아래)** — 학습 데이터 camera_pitch 평균 +10.0~10.3°(양수=아래, vla_spec §1.2.2)의 분포 중심. AICameraRig ApplyPitchDelta(양수=위) 기준 −10° 적용. 세부 튜닝은 리허설에서.

### 🕒 [2026-08-03 14:38] - 데모 트랙 NAVIGATE·HANDOFF·VLA 파이프라인 구현
- **변경 목적**: 트랙 1 데모 파이프라인 구축 — NavMesh가 트레이 픽업·운반을 담당하고 좌석 앞 앵커에서 VLA(X-VLA V2)에 조종권을 넘겨 마지막 접근+서빙을 수행. V2 학습 조건(힌트 90/10)에 맞춰 지시문에 oracle 힌트를 상시 합성.
- **수정/추가된 파일**:
  - [manifest.json](file:///C:/mainproject/Packages/manifest.json) (수정) — `com.unity.ai.navigation` 2.0.8 추가 (Unity 6은 NavMesh가 별도 공식 패키지; 사전 승인 완료)
  - [ServeModeOracleHint.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeOracleHint.cs) (신규) — 힌트 문자열 규약(TEMPLATE/어휘)과 가시성 판정 기하(뷰포트 경계→가림 레이캐스트→0.4/0.6 임계값)의 단일 출처. 평가 러너와 데모가 공유
  - [TeleopEvalRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/TeleopEvalRunner.cs) (수정) — 힌트 상수·판정 기하를 ServeModeOracleHint 위임으로 교체 (동작 불변, DRY)
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (신규) — 데모 오케스트레이터 (F9 토글)
- **세부 변경점**:
  - 감시: 깔개 위 번호 트레이 감지(ServingMat.CurrentTray + TrayOrderTag — 평가 러너와 동일 신호) → 활성 주문 매칭
  - NAVIGATE: 런타임 베이크(NavMeshSurface, 물리 콜라이더 기준·손님 스폰 전 1회) 후 NavMesh.CalculatePath 경유점을 AI_Movement 공개 API(RotateBy/SetMoveInput)로 추종. NavMeshAgent 미사용 — CharacterController와의 위치 소유권 충돌(핸드오프 전환 막힘) 원천 제거. 막힘 감지(2초/5cm) 시 경로 재계산, 30초 주행 타임아웃
  - 픽업: 배선대 앞(러너 시작 지점과 동일 오프셋)에서 TryPickup — 깔개 위 트레이만 콜라이더가 살아 있어 확정적. 오획득 시 TryPlace 반환, 낡은 트레이는 TrayStation.ReturnTrayFrom(파괴 금지 — 러너 ResetHall 실측 사고와 동일 이유)
  - HANDOFF: 좌석 앞 앵커(자동 산출 + 수동 오버라이드)에서 yaw 손님 정면 스냅, pitch 의미론적 +10°(아래), 지시문 `serve customer {N} VISUAL_HINT={힌트}` 설정 후 StartInference
  - VLA 관찰: 매 프레임 oracle 힌트 갱신(값 변경 시만 재설정), 성공 판정 = 주문 Completed. 30초 타임아웃 → 앵커 복귀 → 재시도 1회, 소진 시 실패 로그(최종 폴백은 8/9 리허설 후 확정)
  - 씬 배선은 수동(평가 러너 관례): ServeMode 씬에 DemoServeDirector 부착 후 _policy/_hintCamera(/_policyRig) 연결 필요. 기존(팀원) 코드 변경 0건

### 🕒 [2026-08-03 15:20] - 데모 원클릭 런처 추가 (씬 수동 배선 철회)
- **변경 목적**: 직전 항목의 "씬 수동 배선" 방침 정정 — 이 프로젝트는 평가 배관(VlaInferenceClient·AICameraRig 등)을 씬에 저장하지 않고 플레이 중 에디터 메뉴로 조립하는 관례(TeleopEvalLauncher, 씬 병합 금지 규칙 6-5)라, 씬에는 연결할 대상 자체가 없음. 데모도 같은 관례의 원클릭 메뉴로 전환.
- **수정/추가된 파일**: [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (신규)
- **세부 변경점**:
  - 메뉴 `Tools/데모 서빙/시작(배관 조립 포함)`: TeleopEvalLauncher.Assemble(검증된 조립 — 카메라·그림자 실루엣·몸 마스크 포함)을 리플렉션으로 재사용(팀원 코드 무수정 원칙상 private 노출 변경 대신) → 하네스에 DemoServeDirector 부착·배선 → StartDemo. 같은 카메라·리그를 물려받아 힌트 판정 기하가 관측 프레임과 일치
  - 메뉴 `Tools/데모 서빙/정지` + 이후 F9 토글 병용 가능

### 🕒 [2026-08-03 16:40] - V2 서버 로컬 구동 + 첫 실기 관측 반영 + 데모 리허설 배치
- **변경 목적**: 데모 PC에서 V2 추론 구동(HF 경유), 첫 실기(오배달·퇴장 추적) 관측의 파이프라인 결함 수정, 데모 조건 10회 자동 리허설 도구화
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정) — ① NavMeshPath 필드 초기화 → Awake 이동(UnityException 실측) ② 착석 검증(TryGetSeatedCustomerSeat, 좌석↔손님 2m): 오배식당한 손님이 퇴장 중에도 Customer가 살아 있어 **매장 밖까지 따라가던 결함** 수정 — 앵커는 좌석 기준으로만 산출 ③ 오배달 이벤트 구독 → 확정 즉시 시도 중단(30초 헛대기 제거) ④ 사이클 결과 구조체(DemoCycleResult)와 RunOneCycle 공개 — 배치 집계용
  - [DemoRehearsalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs) (신규) — 데모 조건 N회 반복: 홀 리셋(러너 ResetHall 리플렉션 재사용)→스폰 5명→사이클→채점, 성공/오배달/사유별 집계 + JSON 리포트(persistentDataPath)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정) — 조립 공용화(AssembleDirector), 메뉴 `리허설 10회 시작` 추가
- **환경/인프라 (코드 외)**:
  - V2 체크포인트 HF 전달 확정: `kimps005/xvla-unity-serve-v2` (gated 해제 후 공개). 서버: conda env `vla`(py3.11) + **torch 2.10.0+cu128**(lerobot이 torch<2.11 요구 — 2.11 설치 시 CPU판으로 강등되는 함정) + transformers(requirements.txt 누락분, 팀 전달 필요)
  - Windows 11 **Smart App Control이 새 conda env의 무서명 DLL 차단**(CodeIntegrity 3033/3077 실측) → 사용자가 직접 해제 후 정상화
  - 첫 실기 관측: RTT ~909ms·staleness 스킵 다수(RTX 5060 8GB — 팀원 PC 대비 저속), 오배달 1건(힌트 center 공급에도 발생 — 타깃 선별 결핍은 기존 n=100 소견과 정합). 대응 손잡이 = 핸드오프 거리 축소(4.5→3.0→2.5m), 리허설 수치로 확정 예정

### 🕒 [2026-08-03 18:40] - 데모 리허설 사다리 5회분 — 실패 원인 3종 순차 제거
- **변경 목적**: 데모 조건 리허설(n=10씩)을 반복하며 지배적 실패 원인을 하나씩 격리·제거하고 데모 확정 구성에 수렴
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정) — ① 픽업을 TryPickup(2m 최근접 추첨)→**TryReceiveItem(타깃 트레이 직접 전달)**로 교체: 1차에서 픽업 실패 4/10(경계 밖 3·오집기 1) 실측 ② 핸드오프 거리 4.5→3.0→**2.5m**(사다리 실측 하강) ③ 앵커 방향을 배선대 방향→**최근접 타 손님 반대 방향**으로: 게임 서빙 판정이 "조준점이 가리키는 손님"(ServingTray.TryServeFrom — 근접 아님)이라, 옆 손님과의 화면 각도를 벌려 조준 흔들림에 의한 오배달을 구조적으로 감소 ④ EnsureReady 공용화(리허설 경로가 초기화를 건너뛰어 널 참조로 죽던 결함 수정)
  - [DemoRehearsalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs) (수정) — EnsureReady 호출, 손님 5→**3명**(데모 실전 밀도로 측정 조건 전환 — 5명 밀집은 스트레스 조건이었고 조준 혼선의 지배 요인이 밀도임이 5차에서 확인됨)
  - [serve_xvla.py](file:///C:/mainproject/vla_server/serve_xvla.py) (수정 — **팀원 2-70 소유 파일, 사용자 승인 후**) — 추론 asyncio.Lock 직렬화 + 핸들러 예외 트레이스백 로깅. 근거: 데모 PC(느린 GPU)에서 요청이 걸린 채 끊는 재접속이 반복되면 정책 객체가 스레드 동시 호출돼 서버가 영구 무응답으로 굳는 결함 실측(접속 로그만 누적·응답 0·재시작 전까지 회복 불가). 프로토콜·모델 무변경. 팀원 공유 필요
- **리허설 사다리 결과 (n=10씩, 손님 5명 밀집)**:
  - 1차 4.5m: 성공 1 (픽업 실패 4가 지배)
  - 2차 3.0m+픽업 확정: 성공 3 (지연 판정 오배달 2)
  - 3차 2.5m: 무효 (서버 무응답 결함 발견 계기)
  - 4차 2.5m+서버 패치: 성공 3·오배달 5 (조준-옆손님 혼선이 진범으로 확정)
  - 5차 2.5m+반대편 앵커: 성공 4·오배달 3 (밀집 조건 정체 — 측정 조건을 데모 밀도로 전환)
  - 6차 3명 밀도: 진행 중 — 데모 확정 수치
- **부수 확인**: HF 레포 gated 차단(초기)→해제, hf_transfer 윈도우 잠금 오류→표준 다운로드 전환, requirements.txt에 transformers 누락(팀 전달 필요), MCP-FOR-UNITY 콘솔 에러는 데모 무관(플러그인 브리지 미등록 소음)

### 🕒 [2026-08-04 10:30] - 7차 리허설·A/B 진단 도구 구축 후 반복 중단 결정
- **변경 목적**: 각도 탐색 앵커 검증(7차)과, 정체 원인을 파이프라인 vs 모델로 확정할 A/B 진단 체계 구축. 7차 결과로 파이프라인 요인 소진을 판단하고 사용자 결정으로 반복 중단
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정) — AnchorStrategy enum(AngleSearch/Frontal) + ActiveAnchorStrategy 공개, 진단 로깅(사이클 시작 손 상태·픽업 결과·앵커 선택 각도/클리어런스·VLA 시도별 발화 수/힌트 분포/종료 사유), ReturnStaleHeldItem 최후 폴백(씬 밖 이동) 추가 — 사이클 간 상태 누수 차단
  - [DemoRehearsalBatch.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs) (수정) — 사이클마다 앵커 전략 A/B 교차 + 전략별 성공률 분리 집계
- **7차 결과 (2.5m + 각도 탐색 앵커, n=10)**: 성공 1 / 타임아웃 5 / 오배달 3 / 픽업 1 — 앵커 개선 무효과, 배치 간 분산 큼. 유령 현상 1건(2초 오배달 — 사이클 간 상태 누수 의심, 위 폴백으로 대응)
- **결론·결정**: 파이프라인 몫 실패 원인(픽업·서버·상태 관리) 제거 완료 후에도 VLA 구간 성공률 10~40% 정체 → 잔여 실패는 모델 실력(발화 타이밍·조준 흔들림)과 추론 지연(RTT ~0.9초) 영역으로 판단, **사용자 결정으로 리허설 반복 중단**. A/B 진단 배치는 구현 완료 상태로 보존 — 모델 갱신(3차 트랜치) 또는 빠른 GPU 서버 도입 시 메뉴 한 번으로 재측정 가능. 최종 보고서 전달(데모트랙_구축보고_20260804.md)
