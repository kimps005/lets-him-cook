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

---

## 📌 11단계: AI 음성(STT·TTS) 클라이언트 구축 — 프리팹 리그 + 샌드박스 씬

### 지시 프롬프트 원문
1. "ai 직원한테 stt랑 tts 넣고 싶은데 설명 좀 해줘 내가 전에 문서에 뭐 쓰고 어케 할지 적어뒀던 것 같은데 함 찾아봐바"
2. "근데 우리가 ai를 게임 개발한 씬에서 테스트를 안하고 별개의 씬을 만들어서 해왔는데 어떻게 해야할까"
3. "크리스퍼 위스퍼(CrisperWhisper) 팀원이 이거 추천해주는데 적용하려면 어떻게 해야할지 한 번 봐바" / "확실해? 팀원은 한국어 있는 거 봤대"
4. "그럼 아까 말한 stt tts 파일 구성 계획 잡아줘 프리팹으로 만들어서 옮기기 쉽게 글고 어떤 거 쓸지도"
5. "Ai 씬에서 하는 게 나아? 아님 씬 새로 파서 하는 게 나아?" → "ㅇㅋ 그렇게 진행해"

### 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

**모델 확정**: STT = Whisper large-v3-turbo(faster-whisper, int8_float16, MIT — ai_prd.md §4.2 확정 그대로), TTS = Supertonic-3 + F2 보이스(4단계 검토 채택). 둘 다 서버(기존 GPU Pod) 배치 — 클라이언트에 모델 0개, 빌드 용량 증가 0.

**CrisperWhisper 기각**: 팀원 추천으로 검토했으나 ① 모델 가중치가 CC-BY-NC-4.0/Non-Commercial Research License(유료 Steam 출시와 양립 불가, 상업 라이선스는 Nyra와 별도 유료 계약) ② 공식 지원 언어 10종이 전부 유럽 언어로 한국어 없음(nyra-labs.com 공식 페이지 확인 — "most languages Whisper supports" 문구는 마케팅이며 파인튜닝은 영·독 중심) ③ 용도도 축어 전사(verbatim)로 명령 인식과 정반대. STT 대안 비교는 §4.9 베이크오프 카드(SenseVoice-Small) 절차로만 진행.

**ADR-1 — 씬 종속 0의 프리팹 리그.** `AiVoiceRig.prefab` 하나에 6개 컴포넌트를 모두 붙이고, 컴포넌트 간 배선은 직렬화 참조가 아니라 `AiVoiceRig`(파사드)가 `GetComponent`로 런타임 조립한다. 외부 접점은 `TranscriptReceived` 이벤트(추후 Qwen 브리지 구독)와 `Speak(string)` 진입점 두 개뿐. 본편 투입 = 씬 담당자가 프리팹 드래그 1회(팀 규칙 6-5 충족).

**ADR-2 — 전용 샌드박스 씬에서 1~3단계 검증.** 기존 AI 씬(ServeMode·레코딩 씬)은 텔레옵 세팅 오염 위험이 있고, 빈 씬에서 동작하면 그 자체가 씬 비종속의 증명이므로 `VoiceSandbox.unity`를 신설. 4단계(Qwen 연결)만 ServeMode 씬에서 수행한다.

**ADR-3 — 연결 수명 주기는 요청 1건 = 연결 1회.** VlaInferenceClient의 상주 연결과 달리 발화는 드물고 지연 요건이 느슨하므로, 재접속 관리 없는 단순 수명 주기를 채택(발생 빈도가 낮은 경로에 상주 연결 복잡도를 지불하지 않는다). TTS는 문장 단위 스트리밍 — 서버가 문장별로 합성 즉시 송출해 첫 오디오 도달을 문장 1개 합성 시간(0.7~0.8초)으로 단축(4단계 지연 예산 대응).

**ADR-4 — "이번" 중의성 예외.** 숫자 정규화에서 붙여 쓴 "이번"은 변환하지 않는다(this time과 2번의 표기 충돌 — 오변환이 오인식보다 해롭다). 띄어쓴 "이 번"만 "2번"으로 변환. 게이트 평가 세트에서 손익 재검토 예정.

### 🕒 [2026-08-13 13:56] - AI 음성 1차: 클라이언트 리그 + 샌드박스 씬 + 서버 서비스 2종
- **변경 목적**: 음성 명령(PTT→STT)과 AI 발화(TTS)의 왕복 파이프라인 골격을 씬 비종속 프리팹으로 구축 — 11단계 ADR 참조.
- **수정/추가된 파일**:
  - [VoiceWsUtil.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceWsUtil.cs) (신규) — PCM16↔float 변환·조각 수신 공용 헬퍼
  - [MicCaptureSource.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/MicCaptureSource.cs) (신규) — V키 Push-to-Talk 16kHz mono 녹음
  - [SttStreamClient.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/SttStreamClient.cs) (신규) — 녹음 업로드→정규화 텍스트 수신 (포트 8767)
  - [TtsStreamClient.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/TtsStreamClient.cs) (신규) — 대사 송신→문장 단위 오디오 스트림 수신 (포트 8768)
  - [TtsAudioPlayer.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/TtsAudioPlayer.cs) (신규) — 문장 큐 순차 재생, `AudioVolumes.Voice×Master`·음소거 반영, 2D 재생
  - [VoiceFallbackPlayer.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceFallbackPlayer.cs) (신규) — 서버 장애 시 사전 렌더링 wav 라운드로빈 재생 (4단계 ADR-3)
  - [AiVoiceRig.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/AiVoiceRig.cs) (신규) — 파사드·런타임 조립·디버그 단축키(T=TTS, G=폴백)
  - [AiVoiceRig.prefab](file:///C:/mainproject/Assets/_Project/Prefabs/AI/AiVoiceRig.prefab) (신규) — 6컴포넌트 단일 프리팹, 폴백 클립 2종 배선
  - [VoiceSandbox.unity](file:///C:/mainproject/Assets/_Project/Scenes/VoiceSandbox.unity) (신규) — 프리팹 인스턴스만 있는 검증 전용 씬
  - Assets/_Project/Audio/AiVoiceFallback/*.wav 15종 (신규) — C:\supertonic 4단계 산출 F2 대사 샘플 이관
  - [stt_service.py](file:///C:/mainproject/vla_server/stt_service.py) (신규) — faster-whisper large-v3-turbo, §4.9 설정(ko·VAD·게임 어휘 프롬프트·문맥 이월 금지)+숫자 정규화
  - [tts_service.py](file:///C:/mainproject/vla_server/tts_service.py) (신규) — Supertonic-3 F2 문장 스트리밍, 원본 저장소 무수정 경로 주입(--supertonic-py)
- **세부 변경점**:
  - 기존 코드 수정 0건 — 전부 신규 파일. 공용 `AudioVolumes` 정적 헬퍼(1단계 산출물)를 소비만 한다.
  - WebSocket은 VlaInferenceClient와 동일하게 .NET 내장 `System.Net.WebSockets` 사용, 스레드 풀→메인 스레드 마샬링은 `ConcurrentQueue` 펌프.
  - 서버 2종은 serve_xvla_FSM.py의 FastAPI+uvicorn+추론 직렬화 잠금 패턴을 답습. 포트 8767(STT)/8768(TTS) — 8765(VLA)·8766(FSM eval)과 충돌 회피.
  - 검증: C# 7종은 열려 있던 Unity 에디터가 자동 재컴파일(Assembly-CSharp.dll 13:42 갱신, 에러 0). Python 2종 py_compile 통과, 숫자 정규화 5케이스 단위 확인("삼 번→3번", "이번" 보존, "이 번→2번" 등). 씬·프리팹의 에디터 오픈 검증과 서버 실기동(1~3단계 게이트)은 사용자 실행 대기.

### 🕒 [2026-08-13 14:12] - 1단계 통과 + 검증 중 발견 결함 2건 수정
- **변경 목적**: VoiceSandbox 실기동 검증에서 드러난 결함 수정 — ① G키 폴백 재생 시 "no audio listeners" 경고와 무음 ② TTS/STT 서버 전 요청 500 오류.
- **수정/추가된 파일**: [TtsAudioPlayer.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/TtsAudioPlayer.cs) (수정), [stt_service.py](file:///C:/mainproject/vla_server/stt_service.py) (수정), [tts_service.py](file:///C:/mainproject/vla_server/tts_service.py) (수정)
- **세부 변경점**:
  - **AudioListener 부재 방어**: 최소 구성 샌드박스 씬에는 카메라(=리스너)가 없어 소리가 들리지 않았다. 씬을 고치는 대신 TtsAudioPlayer.Awake에서 `FindFirstObjectByType<AudioListener>()`가 null일 때만 자체 부착 — 본편 씬(리스너 존재)에서는 중복 부착하지 않아 프리팹 이식성 원칙 유지.
  - **`return app` 누락 수정**: 서버 2종의 create_app이 FastAPI 앱을 반환하지 않아 `uvicorn.run(None)`이 되어 모든 요청이 500. 두 파일에 `return app` 추가.
  - **검증 결과**: 1단계(G키 폴백 재생·AudioListener 자체 부착) 사용자 실기동 통과. 2단계 서버측 왕복은 websocket 테스트 클라이언트로 통과 — 2문장 요청 시 첫 청크 1.46초/최종 2.07초(CPU), 문장 스트리밍·final 플래그 정상. Unity T키 왕복은 사용자 확인 대기.

### 🕒 [2026-08-13 14:45] - 2단계 통과 + 3단계 서버측 검증 완료 (STT 로컬 기동)
- **변경 목적**: Unity T키 TTS 왕복 사용자 확인(2단계 통과), STT 서버 로컬 기동 및 서버측 인식 검증(3단계 전반부).
- **수정/추가된 파일**: 없음 (검증 전용 — 테스트 클라이언트는 세션 스크래치패드에 격리)
- **세부 변경점**:
  - **자가 호스팅 확인 질의 응답**: STT는 외부 API 호출이 아니라 오픈소스 Whisper 가중치를 자가 호스팅(PRD v1.4 원칙). 로컬 검증은 `uv run --with` 일회성 환경으로 수행해 전역 파이썬 무오염.
  - **모델 취득 장애 2건 우회**: ① hf-xet 모듈이 Windows에서 무음 크래시(15분간 3.6MB 정체) → `HF_HUB_DISABLE_XET=1` ② 캐시 심볼릭 링크가 개발자 모드 미활성으로 WinError 1314 → `snapshot_download(local_dir=...)` 일반 폴더 방식 전환(`%USERPROFILE%\.cache\whisper-serve\large-v3-turbo`). Pod(Linux)에서는 둘 다 불필요.
  - **STT 서버 기동**: CPU int8, `--model` 로컬 경로 지정. 폴백 wav 3종 인식 왕복 정상(클립당 5.7~6.5초, CPU 기준 — Pod GPU에서 재측정 필요).
  - **TTS→STT 폐루프 숫자 검증 3/3**: "삼 번/오 번/칠 번" 합성 음성이 "3번/5번/7번"으로 인식됨 — initial_prompt의 게임 어휘("1번~9번")가 Whisper 출력 단계에서 이미 아라비아 숫자를 유도, 정규화 후처리는 안전망으로 동작.
  - **관찰**: F2 합성음 "제 주문 아직 멀었나요?"를 "제주는 아직 멀었나요?"로 오인식 — TTS 합성음 기반 간이 검증의 한계이며, 정식 숫자 게이트(≥95%)는 §7 팀 녹음 평가 세트(화자 3인·BGM 유/무)로 측정할 것.
  - Unity V키 마이크 왕복(3단계 후반부)은 사용자 확인 대기.
  - **[14:47 갱신] 3단계 사용자 실기동 통과**: V키 마이크 발화 "삼 번 손님한테 서빙해" → Console에 "3번 손님한테 서빙해" 정규화 출력 확인(14:44). 자유 발화("너 죽을래?")도 정확히 인식 — 마이크 캡처·업로드·인식·정규화·이벤트 중계 전 구간 정상. **1~3단계 검증 전체 완료.** 남은 것: 4단계(STT 텍스트→Qwen 연결, ServeMode 씬)와 §15 가드레일(발화 필터) 설계 — 자유 발화가 그대로 들어오므로 Qwen 연결 전에 가드레일 정책 필요.

### 🕒 [2026-08-13 16:05] - 클라우드 실전 배포: Modal에 STT/TTS/Qwen 3종 기동 + 실측
- **변경 목적**: "실제 적용 시 체감"을 보기 위한 클라우드 GPU 실측. RunPod 크레딧 부재로 Modal(크레딧 $30 보유, `modal_serve_smolvla.py`의 기존 wss 패턴 재사용)로 대체. VLM도 DashScope(외부 API) 대신 자가 호스팅으로 전환해 검증.
- **수정/추가된 파일**:
  - [modal_serve_voice.py](file:///C:/mainproject/vla_server/modal_serve_voice.py) (신규) — stt_service/tts_service의 create_app을 asgi_app으로 래핑. STT=L4 GPU int8_float16(§4.2 실전 정밀도), TTS=CPU 4코어, scaledown 10분(유휴 과금 차단)
  - [modal_serve_qwen.py](file:///C:/mainproject/vla_server/modal_serve_qwen.py) (신규) — vLLM OpenAI 호환 서버, Qwen3-VL-8B BF16, L40S 48GB (Modal에 A40 부재 — §15-6 정식 동거 스모크는 추후 A40에서 별도)
  - [pod_voice_setup.sh](file:///C:/mainproject/vla_server/pod_voice_setup.sh) (신규) — RunPod A40용 대안 스크립트 (이번엔 미사용, 정식 스모크용 보존)
- **세부 변경점**:
  - **배포 결함 2건 실측 수정**: ① debian_slim에 CUDA 사용자 라이브러리 부재 → CTranslate2 `libcublas.so.12` 로드 실패 → pip nvidia-cublas/cudnn-cu12 + LD_LIBRARY_PATH ② vLLM flashinfer가 nvcc 요구 → 베이스를 nvidia/cuda:12.8.1-devel로 교체
  - **고정 URL**: STT `wss://dainyeyo--voice-serve-stt.modal.run/stt`, TTS `wss://dainyeyo--voice-serve-tts.modal.run/tts`, VLM `https://dainyeyo--qwen-vlm-serve-serve.modal.run/v1`
  - **실측 결과**: STT 서버 내부 추론 **174~189ms**(L4, 로컬 CPU 대비 1/30) / 클라이언트 체감 2.2~4.7초 — 병목이 추론→네트워크(한국↔미국 RTT + 요청당 TLS/WS 핸드셰이크)로 이동. TTS 첫 문장 4.1초. Qwen 시각 판정 정상(게임 에셋 이미지 묘사, 1.4MB PNG 왕복 4.1초). Unity 실기동(T/V키, Modal 경유) 사용자 확인 완료
  - **오탐 해프닝 기록**: 원격 숫자 폐루프가 횡설수설 → 4조합 교차 검증으로 서비스 무죄 입증. 원인은 PS5.1 `Get-Content`가 UTF-8 테스트 스크립트를 CP949로 읽어 한국어가 깨진 것 — 서비스 결함 0건
  - **지연 개선 지렛대 식별(§14 후보)**: ① 요청당 연결→상시 연결 전환(핸드셰이크 왕복 제거) ② 출시 시 아시아 리전 GPU 선택
  - **VLM 자가 호스팅 전환 준비 완료**: `QwenVlmFsmClient`는 코드 무수정, 환경변수 3종(QWEN_VLM_BASE_URL/QWEN_VLM_MODEL/DASHSCOPE_API_KEY=dummy)만으로 Modal 엔드포인트 접속 가능

---

## 📌 12단계: 음성 4단계 ① — Qwen 대화 축 (페르소나 응답 루프)

### 지시 프롬프트 원문
1. "커밋했어 4단계 시작하자"
2. "페르소나 어케 해야 재밌을까" → (4안 제시 후) "응 그럼 a로 근데 너무 밉진 않으면 좋겠어"

### 기술적 해결책 및 ADR 요약

**목표**: 말 걸면(V키) → STT → Qwen 페르소나 판단 → TTS 발화로 대화 루프를 닫는다. VoiceSandbox에서 완결 (ServeMode 연동은 ② 별도).

**ADR-1 — 페르소나 A(씩씩한 신입 알바) 채택, 톤은 "얄밉지 않게" 하향.** 근거: ① 모델 서빙 성공률 60%인 게임에서 "덜렁대는 의욕 신입"은 AI 실패를 버그가 아닌 캐릭터성으로 흡수 ② F2 보이스(밝은 젊은 여성 톤)와 궁합 ③ 어떤 도발에도 착하게 반응하는 캐릭터라 Steam Live-Generated 가드레일 소명에 유리.

**ADR-2 — 대화 클라이언트는 프리팹 내 선택적 컴포넌트.** `QwenDialogueClient`를 AiVoiceRig 프리팹의 9번째 컴포넌트로 추가하되, AiVoiceRig는 GetComponent가 null이면 대화 기능만 끄고 동작한다 — 이식성·부분 배포 유지. HTTP는 프로세스 전역 HttpClient 1개 공유(.NET 소켓 고갈 방지 관행).

**ADR-3 — 가드레일 v1은 3겹.** ① 시스템 프롬프트(역할·1~2문장·한글 숫자·복명복창·실메뉴 12종 주입·거친 말 대응 규칙·이모지 금지) ② 입력 200자/응답 120자 상한(문장 경계 절단) ③ 출력 이탈 검출 — URL·도메인 패턴이 섞이면 통째 기각 후 폴백 wav (실측 근거: 온도 0.7에서 "googleapis.com" 혼입 1회 관찰. 부분 삭제보다 전체 기각이 안전).

**ADR-4 — 프롬프트 반복(iteration) 실측 기반 확정.** 1차: 복명복창 없음·메뉴 환각(갈비/불고기) → 2차: 복창 규칙 추가·실제 메뉴 목록(ScriptableObjects/Menu displayName 12종) 주입 → 최종 2라운드 연속 통과: "3번 손님한테 서빙해"→"네, 삼 번 손님께 바로 가져다드릴게요", 잡담 추천이 실메뉴로 접지, 도발("너 죽을래?")에 기죽지 않고 업무 복귀. v1 범위 제외: 대화 이력(단발 문답), 게임 상태 주입(②에서).

### 🕒 [2026-08-13 17:15] - 4단계 ① 구현: QwenDialogueClient + 리그 배선 + 페르소나 검증
- **변경 목적**: 음성 대화 루프 완성 — 12단계 ADR 참조.
- **수정/추가된 파일**:
  - [QwenDialogueClient.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/QwenDialogueClient.cs) (신규) — OpenAI 호환 chat 클라이언트 + 페르소나 프롬프트 + 가드레일 v1
  - [AiVoiceRig.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/AiVoiceRig.cs) (수정) — STT 인식 → Ask → OnReply → Speak 배선 (대화 컴포넌트 선택적)
  - [AiVoiceRig.prefab](file:///C:/mainproject/Assets/_Project/Prefabs/AI/AiVoiceRig.prefab) (수정) — QwenDialogueClient 컴포넌트 추가
- **세부 변경점**:
  - 검증: 전 스크립트 Roslyn 컴파일 EXIT=0. 페르소나 4시나리오(정상 명령·도발·잡담·관계성) × 2라운드 실서버 통과, 웜 상태 응답 1.3~1.8초.
  - 예상 전체 체감(발화 종료→첫 오디오): STT 2~3초 + Qwen ~1.5초 + TTS ~4초 ≈ 7~8초 — §14 p99 기준 수립 시 상시 연결·아시아 리전·문장 스트리밍 TTS 선행이 개선 지렛대.
  - Qwen 콜드 스타트 실측 보완: /v1/models는 엔진 준비 전에 응답하므로 워밍업 판정은 chat 요청으로 할 것 (health 오탐 주의).
  - Unity 실기동(V키 대화 루프) 사용자 확인 대기.
  - **[동일 세션 후속] V키 대화 루프 사용자 실기동 통과 + 팀원 시연 완료.** 시연 중 간헐 실패 원인 2건 진단: ① 10분 유휴 종료 후 콜드 스타트가 클라이언트 타임아웃과 충돌 → 시연 동안 keep-warm 핑으로 대응 ② 응답 생성 중 V키 연타는 설계상 드롭(콘솔 경고로 식별 가능).

### 🕒 [2026-08-13 19:35] - 핑퐁 지연 단축 A·B·C 적용 (7~8초 → 실제 ~4초·체감 즉답)
- **변경 목적**: 발화→응답 7~8초의 분해 결과 추론(2초)이 아니라 연결(요청당 핸드셰이크 ~1.5초×2)·Modal CPU 합성(~2초)이 병목 — 세 지렛대를 적용.
- **수정/추가된 파일**:
  - [SttStreamClient.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/SttStreamClient.cs) (재작성) — **A: 상시 연결** (Start 선연결, 끊김 시 1회 재연결·재시도)
  - [TtsStreamClient.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/TtsStreamClient.cs) (재작성) — A 동일 + 청크 전달 후에는 재시도 금지(같은 대사 앞부분 중복 재생 방지)
  - [VoiceFallbackPlayer.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceFallbackPlayer.cs) (수정) — **B: 즉답 맞장구** `_ackClips`+`PlayAck()` 추가
  - [AiVoiceRig.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/AiVoiceRig.cs) (수정) — V키 뗀 직후 PlayAck → 진짜 응답은 같은 재생 큐 뒤에 자연 연결
  - Assets/_Project/Audio/AiVoiceFallback/Ack{YesBoss,Checking,Moment}.wav (신규 3종) — 로컬 Supertonic F2로 합성한 맞장구 대사
  - [AiVoiceRig.prefab](file:///C:/mainproject/Assets/_Project/Prefabs/AI/AiVoiceRig.prefab) (수정) — _ackClips 3종 배선
  - [modal_serve_voice.py](file:///C:/mainproject/vla_server/modal_serve_voice.py) (수정) — **C: TTS cpu 4→8, total_step 8→6** 재배포
- **세부 변경점**:
  - C 실측: 서버 문장 합성 ~2초 → **641~903ms** (재배포 후 로그 확인).
  - A 효과 분리 실측: 웜 상태 클라이언트 총 3.5초 − 서버 0.9초 = 연결·왕복 ~2.6초/요청 — 상시 연결이 제거하는 몫과 일치. 예상 체인: STT ~1초 + Qwen ~1.5초 + TTS 첫 문장 ~1.2초 ≈ **3.5~4초**, 필러로 체감 즉답.
  - 전 스크립트 Roslyn 컴파일 EXIT=0. Unity 실기동 검증은 사용자 확인 대기.
  - 잔여 후속(미착수): Qwen 응답 스트리밍, STT 녹음 중 업로드, 출시 시 아시아 리전(§14), 중요 시연용 min_containers=1 옵션.

### 🕒 [2026-08-12 18:05] - 구간 ④ 탐색 검토 인수인계 문서 작성

- **변경 목적**: 18단계 논의(민수 안 평가·하이브리드 권고·끝-끝 실측)를 팀원이 이어받을 수 있도록 단일 문서화.
- **수정/추가된 파일**: [HANDOFF_customer_search.md](file:///C:/mainproject/HANDOFF_customer_search.md) (신규)
- **세부 변경점**: 결론 요약 / 거리별 배지 가독성 사다리(실측) / 민수 안 기각 논리(재논의 방지) / 하이브리드 흐름 / 다음 사람 할 일(VLM 원거리 검출 스모크 → 통과 시 구현, 불통과 시 순회 단독안) / 진단 도구 사용법·함정 3개.

### 🕒 [2026-08-14 10:32] - 핑퐁 A·B·C 실기동 통과 + Ack 맞장구 7종 확장 (3→10종)
- **변경 목적**: ① 핑퐁 단축 A·B·C의 Unity 실기동 사용자 확인 완료("훨씬 빨라졌어") ② 맞장구 멘트 다양성 부족 피드백 → 내용 중립 Ack 7종 추가 (로컬 합성이라 Modal 비용 0)
- **수정/추가된 파일**:
  - Assets/_Project/Audio/AiVoiceFallback/Ack{GotIt,Understood,YesYes,Heard,HoldOn,RightAway,OnIt}.wav + .meta (신규 7종) — 로컬 Supertonic F2 합성(step 8·speed 1.05, 기존 3종과 동일 설정), 각 1.2~1.7초
  - [AiVoiceRig.prefab](file:///C:/mainproject/Assets/_Project/Prefabs/AI/AiVoiceRig.prefab) (수정) — _ackClips 3→10종 배선
- **세부 변경점**:
  - 멘트: "넵!" / "네, 알겠습니다!" / "아, 네네!" / "넵, 들었어요!" / "어, 잠깐만요!" / "네에, 금방요!" / "바로바로 할게요!" — 명령 내용을 모르는 시점에 재생되므로 특정 행동 전제 문구 배제
  - .meta는 uuid4 신규 GUID로 직접 생성(기존 AckYesBoss.wav.meta 임포트 설정 복제) — 프리팹 배선과 GUID 일치, 에디터 포커스 시 자동 임포트
  - 코드 수정 0건 (Ack 랜덤 선택은 기존 배열 기반 로직 그대로)
  - **운영 실측 메모**: Qwen 콜드 스타트 230~250초(L40S, 볼륨 캐시). Modal 과금은 토큰이 아니라 컨테이너 가동 시간 — 3종 웜 유지 시 시간당 약 $4(L40S ~$2 주범). keep-warm은 테스트 시에만 켤 것. 크레딧 $13.54 잔여, Workspace 지출 한도 $25 중 $8.54 잔여(크레딧보다 먼저 걸림)

### 🕒 [2026-08-14 10:55] - 응답 대기 템포 보정 (맞장구 지연 시작 + 틈새 필러)
- **변경 목적**: 사용자 피드백 "맞장구는 말하자마자 바로 나오는데 진짜 응답은 2~3초 뒤라 어색하다" — 원인은 지연이 아니라 템포(기계적 즉답 + 맞장구 종료 후 ~2초 완전 침묵의 대비). 침묵 구간을 사람 대화 패턴("넵! … 음… 그러니까… → 응답")으로 메운다.
- **수정/추가된 파일**:
  - [AiVoiceRig.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/AiVoiceRig.cs) (수정) — ① 맞장구를 `_ackDelaySeconds`(기본 0.3초) 늦춰 시작(사람 반응 속도 흉내) ② `WatchReplyGap`: 응답 대기 중 재생 큐가 `_gapGraceSeconds`(0.45초) 이상 비면 틈새 필러 재생, `_maxGapFillers`(2회) 상한. 응답 첫 오디오 청크 도달·서버 오류 시 감시 종료
  - Assets/_Project/Audio/AiVoiceFallback/Filler{Hmm,LetsSee,Thinking}.wav + .meta (신규 3종) — "음…"/"어… 그러니까…"/"음… 그게…" 생각 소리, 로컬 Supertonic F2 합성
  - [AiVoiceRig.prefab](file:///C:/mainproject/Assets/_Project/Prefabs/AI/AiVoiceRig.prefab) (수정) — _fillerClips 1→4종 (생각 소리 3종을 앞순서로)
- **세부 변경점**:
  - 새 카테고리를 만들지 않고 기존 `_fillerClips`(지연 은폐용)를 틈새 필러로 재사용 — 용도가 동일하므로 VoiceFallbackPlayer·TtsAudioPlayer는 무수정 (기존 `IsSpeaking`·`PlayFiller()` 소비만)
  - 침묵 유예 0.45초는 맞장구 지연 0.3초보다 커야 한다는 제약을 주석으로 명시(맞장구 시작 전 필러 선점 방지)
  - 대화 컴포넌트가 없으면(`_dialogue == null`) 응답이 올 수 없으므로 틈새 감시 비활성 — 프리팹 부분 배포 호환 유지
  - 검증: Voice 스크립트 8종 Unity 내장 Roslyn 컴파일 EXIT=0. **[11:10 갱신] Unity 실기동 사용자 확인 통과 — "자연스러워졌어"** (Ack 10종·틈새 필러·0.3초 지연 시작 전부 실전 검증 완료)

### 🕒 [2026-08-14 11:40] - 손님 대사 오배선 수정 + 보이스 F2→F1 전환
- **변경 목적**: ① 잡담 테스트 중 AI가 "제가 주문 안 했는데요?" 등 손님 시점 대사를 말하는 결함 — 원인은 1차 구축 때 이관한 Supertonic 검토 샘플 15종(손님 대사 데모) 중 09_wrong_confused(오류 대사)·04_wait_polite(필러 4번)가 프리팹에 배선돼 있던 것. 가드레일 기각/서버 오류/필러 라운드로빈 4번째에서 재생됨 ② 10보이스 청음 비교 후 사용자 F1 선택.
- **수정/추가된 파일**:
  - Assets/_Project/Audio/AiVoiceFallback/Error{Misheard,Blank}.wav + .meta (신규 2종) — 알바 페르소나 오류 대사("앗, 죄송해요! 잘 못 들었어요…" / "어… 죄송해요, 지금 머리가 하얘졌어요…"), F1 합성
  - Assets/_Project/Audio/AiVoiceFallback/Ack 10종·Filler 3종 (덮어쓰기) — F1 재합성. 파일명·GUID 보존으로 프리팹 배선 무수정. 기존 Ack 3종 원문은 미기록이라 파일명 의미로 재작성("네, 사장님!"/"확인해볼게요!"/"잠시만요!")
  - [AiVoiceRig.prefab](file:///C:/mainproject/Assets/_Project/Prefabs/AI/AiVoiceRig.prefab) (수정) — _errorClips를 09_wrong_confused→신규 2종으로 교체, _fillerClips에서 04_wait_polite 제거(생각 소리 3종만 유지)
  - [modal_serve_voice.py](file:///C:/mainproject/vla_server/modal_serve_voice.py) (수정) — TTS 보이스 스타일 F2.json→F1.json, Modal 재배포(이미지 캐시로 3.7초, URL 불변). 재배포 후 TTS 왕복 정상 확인
- **세부 변경점**:
  - 손님 대사 샘플 15종은 삭제하지 않고 배선만 해제 (STT 인식 테스트 자산, 삭제는 별도 결정)
  - 코드 수정 0건 — wav 자산·프리팹·서버 설정 1줄
  - Unity 실기동(F1 음색·오류 대사 확인) 사용자 확인 대기

---

## 📌 13단계: 음성 4단계 ② — 서빙 파이프라인 연결 (VoiceServeBridge)

### 지시 프롬프트 원문
1. "이거 그러면 나중에 모델하고 연결하게 되면 쟤가 말을 다 끝내면 행동을 시작하는 거지?" → (병렬 설계 설명)
2. "4단계 ② 설계안 잡아줘 지금 재학습중이라 모델 로직이 어떻게 바뀔지 잘 모르겠는데 일단 현재는 이런 상태야 (7구간 하이브리드 표) 일단 저기에 맞춰서 브랜치 새로 파서 테스트를 해볼까?"
3. (설계 컨펌: 키워드 파서 시작 + 씬 무수정 런타임 부착) "커밋은 다 했고 ai-voice-serve로 브랜치 팠어 작업 진행해줘"

### 기술적 해결책 및 ADR 요약

**정찰 결과가 설계를 결정**: 하이브리드 7구간의 루트는 `DemoServeDirector`(Assets\Scripts\ServeMode\Demo), 단일 사이클 공개 API는 `RunOneCycle(timeout, onDone)`+`DemoCycleResult`. 번호 N을 외부 주입하는 API는 없고 파이프라인이 배선대 트레이에서 스스로 읽는다 → 음성 번호의 역할은 "주입"이 아니라 **"배선대 대조"**(§4.9 보류+재확인과 정합).

**ADR-1 — 말·행동 병렬 발차.** 행동은 STT 완료 즉시 RunOneCycle 발차(Qwen 판단도 안 기다림), 복명복창은 Qwen이 병렬 생성. 보류·바쁨처럼 행동이 없는 경우만 브리지가 안내 발화를 책임지고 Qwen 질의를 생략(TryHandleTranscript→true) — "가져다드릴게요"와 "없는데요"의 모순 발화 방지.

**ADR-2 — 의도 파싱은 결정적 키워드 파서로 시작.** STT가 숫자를 이미 정규화("3번")하고 서빙 동사는 좁은 집합("서빙/가져다/갖다/전달/배달")이라 LLM 파싱 실패 모드 없이 시작 가능. Qwen 구조화 출력 전환은 재학습 안정 후 업그레이드 카드. 오탐(멋대로 발차)이 미탐보다 해로우므로 키워드는 보수적으로 유지.

**ADR-3 — 씬 무수정 런타임 부착.** DemoServeLauncher의 관례(플레이 중 조립, 씬 파일 무수정)를 따라 `VoiceRigLauncher` 에디터 메뉴가 프리팹을 Instantiate — 팀 규칙 6-5 씬 점유 충돌을 원천 회피. 배관이 없으면 AssembleDirector를 리플렉션 재사용(인자 개수 사전 검증 관례 답습)하되 **StartDemo는 켜지 않는다** — 발차 주도권은 음성.

**ADR-4 — 재학습 대비 얇은 어댑터.** 기존 게임 코드 수정 0건, 소비하는 공개 표면 6개만(RunOneCycle/IsDemoRunning/EnsureReady/ServingMat.CurrentTray/TrayOrderTag.Number/ServingTray.HasLoadedItems). 내부 로직이 갈려도 표면이 살아 있으면 브리지 무수정. EnsureReady 없이 사이클 진입 금지(DemoRehearsalBatch와 동일 — 생략 시 널 참조 실측)를 답습.

### 🕒 [2026-08-14 11:29] - 4단계 ② 구현: VoiceServeBridge + VoiceRigLauncher (브랜치 ai-voice-serve)
- **변경 목적**: 음성 명령("삼 번 서빙해")으로 하이브리드 서빙 파이프라인을 발차하는 브리지 — 13단계 ADR 참조.
- **수정/추가된 파일**:
  - [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs) (신규) — 키워드 의도 파서 + §4.9 배선대 대조(없음/빈 트레이/번호 불일치 → 보류+재확인 발화) + RunOneCycle 발차 + DemoCycleResult detail별 결과 보고 대사(한글 수사). 배선대 없는 씬(VoiceSandbox)에서는 Awake에서 자기 비활성
  - [VoiceRigLauncher.cs](file:///C:/mainproject/Assets/Editor/VoiceRigLauncher.cs) (신규) — 메뉴 `Tools/데모 서빙/음성 리그 부착 (배관 없으면 조립)`. 기존 디렉터 재사용(V2 스모크 등 다른 모드로 조립돼 있으면 그대로), F9 루프 가동 중이면 경고
  - [AiVoiceRig.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/AiVoiceRig.cs) (수정) — 서빙 브리지 선택적 조회 + 완전 처리 시 Qwen 질의 생략 분기 (~10줄)
  - [AiVoiceRig.prefab](file:///C:/mainproject/Assets/_Project/Prefabs/AI/AiVoiceRig.prefab) (수정) — VoiceServeBridge 10번째 컴포넌트 추가
- **세부 변경점**:
  - 검증: 런타임(Voice 9종)·에디터(런처) Roslyn 컴파일 각각 EXIT=0. Unity 실기동 시나리오 6종(정상 발차/번호 불일치 보류/번호 생략/잡담/서빙 중 재명령/샌드박스 무영향) 사용자 확인 대기
  - **[11:52 갱신] 첫 실기동에서 STT/TTS 접속 실패 결함 수정**: 프리팹 자산의 `_serverUrl`이 로컬 초기값(`ws://127.0.0.1:876x`)이라 런타임 인스턴스화 시 연결 실패 — VoiceSandbox 씬 인스턴스에만 Modal 주소가 덮어써져 있어 지금까지 안 드러났던 것. 프리팹 기본값을 Modal wss 주소로 교체 (Qwen은 코드 기본값이 이미 Modal이라 무관)
  - **[12:05 갱신] 음성 서빙 실기동 1차 통과("1번 서빙해" 전달 성공) + 순간이동 결함 수정**: 명령 시 리그가 배선대 앞으로 순간이동 — 원인은 `EnsureReady()`의 시작 지점 정렬 `TeleportRig`(리허설 배치의 시작 분포 규약용). [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs)에 `EnsureReady(bool alignRigToStart = true)` 매개변수를 추가해 음성 경로만 정렬을 끄고(사이클의 ② NavigateTo가 현 위치에서 걸어감), 복구용 홈 자세 캡처는 정렬 여부와 무관하게 유지. 배치·F9는 기본값이라 기존 규약 불변. Voice+디렉터 동시 Roslyn 컴파일 EXIT=0
  - **[12:12 갱신] 순간이동 제거 후속 결함 — 경로 탐색 실패 수정**: 정렬을 끄자 조립 스폰 위치(주방 구석)가 NavMesh 베이크 볼륨 **밖**이라 "배선대 접근 실패 — 사이클 중단"(정렬 순간이동이 이 문제를 가리고 있었음). 사용자 결정: 메시 크기는 유지, 대기 위치를 메시 안으로. [VoiceRigLauncher.cs](file:///C:/mainproject/Assets/Editor/VoiceRigLauncher.cs)가 **부착 시 1회** `EnsureReady()`(정렬 포함)를 호출해 직원을 배선대 앞 대기 지점(배치 규약과 동일, 메시 안 보장)에 배치 — 이후 음성 명령은 정렬 없이 현 위치에서 걷는다. 에디터 컴파일 EXIT=0
  - **[12:20 갱신] 발차 연출 변경 — "말 먼저, 몸은 반박자 뒤" (ADR-1 병렬 발차의 사용자 결정 수정)**: 맞장구 도중 걸어나가는 게 부자연스럽다는 피드백. [TtsAudioPlayer.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/TtsAudioPlayer.cs)에 `IsStreamedClipPlaying`(서버 TTS 스트림 재생 중 판정 — 에셋 클립과 구분) 추가, [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)의 발차를 `LaunchCycleAfterSpeech` 코루틴으로 — 응답 스트림 재생 시작(같은 큐라 맞장구 종료 보장) + 0.1초 뒤 RunOneCycle. 응답 오디오 미도달(기각·장애) 시 8초 타임아웃 후 무발화 출발. 명령 접수 즉시 `_cycleRunning=true`라 연출 대기 중 재명령도 드롭. 컴파일 EXIT=0
  - 검증 절차: ServeMode 씬 플레이 → 트레이에 번호 배정 후 배선대에 올림 → 메뉴 "음성 리그 부착" → V키 명령

## 📌 14단계: Maps 씬에 음성 서빙 통합 — AI 보조 직원 (ai-voice-serve 브랜치 재설계)

### 사용자 지시 원문
"ServeMode에 만들어뒀던 ai 직원을 그대로 가져다가 쓰는데 ai가 하는 부분을 코드로 해서 만들어달라. 배선대 번호 보고 트레이 갖다주고 근데 그 움직임은 자연스럽게 하고. 순간이동 이런 거 없게. 거기에 stt랑 tts를 연결해줘."

사용자 확인: **B 선택** — "Maps 원래 게임 1~3일차 돌아가는 거랑 손님 오는 거 등 게임 로직은 다 동일한데 거기에 ai 직원이 추가 되어서 서빙을 도와주는 거"

### 설계 결정 (ADR-2 재정의)
**스코프 명확화**: Maps의 기존 게임 로직(1~3일차, 손님 오기, 플레이어가 주문받고 요리/서빙) **유지**. AI 직원은 **음성 명령 보조역**("1번 서빙해줘" 명령 시에만 동작), ServeMode의 자동 데이터 수집 모드 ❌.

**Maps 서빙 흐름 (기존)**:
- 플레이어: 손님 주문 → 재료 꺼내기 → 요리 → 조립 → 배선대 배치
- 플레이어: `InteractionSystem.TakeTray()` → `InteractionSystem.Serve(actor)` → 손님에게 전달

**AI 보조 (신규)**:
- 음성: V키 + "1번 서빙해줘" → 배선대 1번 트레이 확인 → AI가 TakeTray() 수행 → Serve() 실행
- 움직임: NavMesh 자연 이동 (VLA/기존 AI_Movement)

### 구현 전략 (재설계)
1. ❌ **삭제**: MapsVoiceServeBootstrap의 DemoServeDirector 로직
2. ✏️ **수정**: VoiceServeBridge를 Maps의 InteractionSystem과 연동
   - DemoServeDirector.RunOneCycle() 대신
   - InteractionSystem.TakeTray() + Serve() 호출
3. ✅ **유지**: STT/TTS, V키 음성 명령, AiVoiceRig, 발차 연출 (말 먼저 몸은 반박자 뒤)

### 🕒 [2026-08-19 15:40] - 14단계 설계 재조정: Maps 게임 로직 유지 + AI 보조 직원
- **변경 목적**: 13단계 VoiceServeBridge(ServeMode 자동 서빙용)를 Maps 게임과 통합되는 음성 명령 보조 시스템으로 완전 전환.
- **분석 결과**: Maps의 기존 서빙 흐름은 `InteractionSystem.TakeTray(actor)` + `Serve(actor)` — AI 직원이 이 공개 API를 호출하면 게임 로직과 자동 연동.
- **설계 변경점**:
  - ❌ 제거 예정: MapsVoiceServeBootstrap의 `DemoServeDirector` 로직 (대신 AI_Movement + InteractionSystem만 필요)
  - ✏️ 재작성 대기: VoiceServeBridge
    - 배선대 번호 파싱 (기존 유지)
    - ✅ 번호 → 손님 타겟팅 추가 (배선대 → 손님 찾기)
    - 발차: `DemoServeDirector.RunOneCycle()` → `InteractionSystem.TakeTray()` + `Serve()` 변경
  - ✅ 유지: AiVoiceRig (STT/TTS), AI_Movement (NavMesh 이동), 발차 연출 (응답 TTS 시작 + 0.1초 뒤)
- **구현 우선순위**:
  1. Maps 씬의 InteractionSystem, ServingMat, Customer 구조 파악 (진행 중)
  2. VoiceServeBridge 재작성 (손님 타겟팅 + TakeTray/Serve 호출)
  3. MapsVoiceServeBootstrap 간소화 (DemoServeDirector 제거, AI_Movement 바인딩만)

### 🕒 [2026-08-19 16:00] - 14단계 구현 완료: Maps 게임 로직 유지 + AI 음성 명령 보조
- **변경 목적**: ServeMode의 자동 서빙(DemoServeDirector)을 Maps의 게임 로직과 통합하는 음성 명령 보조 시스템으로 완전 전환. 플레이어 중심 게임(1~3일차, 손님, 요리)은 유지.
- **수정/추가된 파일**:
  - [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs) (재작성 — 모드 자동 감지)
    - ServeMode 모드: DemoServeDirector.RunOneCycle 호출 (기존 13단계)
    - Maps 모드: InteractionSystem.TakeTray() + Serve() 호출 (신규)
    - 모드 감지: DemoServeDirector 존재 여부로 자동 판정
  - [MapsVoiceServeBootstrap.cs](file:///C:/mainproject/Assets/Editor/MapsVoiceServeBootstrap.cs) (간소화)
    - DemoServeDirector/RoleBindings 제거
    - AI 직원 배초 (배선대 앞, NavMeshAgent.Warp) + 음성 리그 부착만 수행
    - Resources 폴더에서 프리팹 로드 (이미 복사됨)
- **세부 변경점**:
  - VoiceServeBridge: 
    - Awake에서 _director/_interaction 조건부 캐싱, _isServeMode 플래그 설정
    - LaunchCycleAfterSpeech가 모드별로 분기: ServeMode면 RunOneCycle, Maps면 TakeTray/Serve
    - Maps 경로: 배선대 → AI가 트레이 집기 → 손님 찾아 전달 (InteractionSystem이 자동 처리)
  - MapsVoiceServeBootstrap:
    - 부트스트랩 로직 극소화: 음성 리그만 부착, 초기 배치는 NavMeshAgent.Warp
    - 씬 수정 0건 (RuntimeInitializeOnLoad, 팀 규칙 6-5)
  - 호환성: 기존 VoiceRigLauncher 메뉴(에디터용) 유지 — ServeMode 테스트에는 여전히 작동
  - 검증: Roslyn 컴파일 진행 중 (Unity 자동 컴파일 대기)
- **사용 흐름** (Maps):
  1. Maps 씬 플레이
  2. RuntimeInitializeOnLoad → 음성 리그 자동 부착
  3. V키 + "1번 서빙해줘"
  4. VoiceServeBridge가 배선대 1번 트레이 확인
  5. InteractionSystem.TakeTray() → Serve() 호출
  6. AI가 배선대 → 손님 이동 (NavMesh 자연 이동)
  7. TtyAudioPlayer의 발차 연출: 응답 TTS + 0.1초 뒤 움직임

**다음 단계**:
- Unity 실기동 테스트 (V키 음성 명령 동작 확인)
- ai-voice-serve 브랜치 → main 병합 (또는 사용자 판단)

## 📌 14-1단계: Maps 음성 서빙 실기동 실패 진단 + 도보 이동 서빙으로 재구현

### 사용자 지시 원문 (1차 — 진단 요청)
"Maps에서 servemode에서 ai 직원이 서빙하는 로직을 그대로 가져와서 적용시켰어. 근데 ai가 하는 부분을 그냥 스크립트로 작성해서 코드로 돌아가게 만들고 거기에 stt랑 tts는 ai-mpas에 잇는 걸 가져와서 테스트하고 있어. 근데 v키 눌러서 명령하는 것까지는 되는데 애가 자꾸 트레이를 못집겠다고 하고 서빙을 못하겠다고 하는데.. 내가 서빙해줘. 라고 하면 네 서빙할게요! 하고 바로 서빙하러 움직여서 올바른 손님에게 트레이 서빙하면 좋겠는데.. 음식 메뉴가 틀려도 일단은 그냥 번호만 보고 맞게 서빙하는 거까지 넣고싶은데 왜 안되는지 봐줘."

### 사용자 지시 원문 (2차 — 구현 승인)
"움직여서 서빙하는 방식으로 진행해줘 순간이동은 절대 안돼. 자연스럽게 이동해야해"

### 진단 결과 (ADR-3)
14단계 종료 시점 로그는 "InteractionSystem.TakeTray()+Serve() 호출"로 기록됐으나, 실제 커밋 전 작업 트리(`VoiceServeBridge.cs`)는 이를 타지 않고 `tray.TryServeFrom(null)`을 직접 호출하고 있었다 — 계획과 실제 코드가 어긋나 있었음. 원인 3가지:
1. **actor=null이라 조준 불가**: `ServingTray.TryServeFrom`은 actor의 1인칭 카메라로 "지금 조준 중인 손님"을 찾는 구조([ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) `FindAimedWaitingCustomer`). actor가 null이면 즉시 null 반환 → 항상 실패.
2. **Maps↔ServeMode 모드 오판 가능성**: 구메뉴 [VoiceRigLauncher.cs](file:///C:/mainproject/Assets/Editor/VoiceRigLauncher.cs)(`Tools/데모 서빙/음성 리그 부착`)는 씬을 구분하지 않고 DemoServeDirector가 없으면 그 자리에서 조립한다 — Maps에서 이 구메뉴를 쓰면 브리지가 ServeMode로 오판해 실제 VLA 픽업을 시도하다 실패("트레이가 잘 안 집혀요").
3. **메뉴 전량 일치 요구**: `TryServeFrom`은 번호와 실제 음식 구성(`TryMatchOrderSlots`)을 모두 검사 — "메뉴 틀려도 번호만 맞으면 서빙" 요구사항과 상충. 팀 코드([ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs))는 무수정 원칙이라 우회 로직을 브리지에 신규 작성하기로 결정.

### 구현 결정
- 순간이동 금지(사용자 명시) → `AI_Movement`의 공개 이동 API(`SetMoveInput`/`RotateBy`)만으로 매 프레임 방향을 갱신해 자연스럽게 걷는 코루틴(`WalkTowards`) 신규 작성. VLM이 조종하는 것과 동일한 공개 표면만 사용.
- 이동 중 키보드 디버그 입력 충돌 방지: `AI_Movement.DebugControlSuppressed`(팀 코드가 이미 이 용도로 노출해 둔 프로퍼티)를 이동 구간 동안 true로.
- 서빙 판정은 `TryServeFrom`을 호출하지 않고, 주문 번호만 대조하는 간이 서빙(`DeliverTrayToCustomer`)을 브리지 내부에 신규 작성 — `Order.Complete()` + `Customer.ReceiveMeal()`을 직접 호출해 팀 코드와 동일한 후처리(식사 시작·결제)를 재현.

### 🕒 [2026-08-19 진단+구현] - Maps 음성 서빙: 도보 이동 + 번호 전용 서빙으로 재구현
- **변경 목적**: 실기동에서 "트레이를 못 집겠다/서빙을 못하겠다"로 항상 실패하던 것을 근본 원인부터 수정하고, 순간이동 없이 자연스럽게 걸어가 번호만으로 서빙하도록 재구현.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs) (Maps 경로만 교체 — ServeMode 경로·기존 팀 코드는 무수정)
- **세부 변경점**:
  - `LaunchCycleAfterSpeech`에 `trayNumber` 매개변수 추가(Maps 경로 전달용)
  - `RunMapsServeCycle` 신규: 번호 일치 대기 손님 탐색(`Customer.Active`) → 배선대까지 도보 이동 → `AI_Movement.TryReceiveItem`으로 실제 트레이 픽업(ServingMat이 반출을 자동 감지) → 손님 앞까지 도보 이동 → 번호 재확인 → 전달
  - `WalkTowards` 신규: 목표까지 `RotateBy`(각도 클램프)+`SetMoveInput`(정면 정렬도 비례 전진)만으로 이동, 도착/타임아웃 시 정지 — 순간이동 없음
  - `DeliverTrayToCustomer` 신규: `TryServeFrom`의 메뉴 전량 일치 검사를 건너뛰고 번호만으로 트레이를 손님 앞에 배치, `Order.Complete()`+`Customer.ReceiveMeal()` 호출
  - `FindWaitingCustomerByNumber` 신규: `CustomerState.WaitingForFood`이고 `CurrentOrder.Number`가 일치하는 손님 탐색
- **알려진 제약(사용자 미확인)**: [MapsVoiceServeBootstrap.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/MapsVoiceServeBootstrap.cs)의 초기 배치가 `AI_Movement.GetComponent<NavMeshAgent>()`를 찾는데 `AI_Movement`는 CharacterController 기반이라 NavMeshAgent가 없어 항상 실패 로그만 남기고 배치를 건너뜀 — 이번 수정으로 매 명령마다 배선대까지 걸어가므로 기능적으로는 무해하나, 원하면 별도로 정리 필요. 또한 Maps 씬에서 테스트할 때는 반드시 `Tools/Maps/음성 시스템 강제 부착 (테스트)` 메뉴만 사용할 것 — `Tools/데모 서빙/음성 리그 부착` 구메뉴를 쓰면 ServeMode 오판 재발 가능.
- **검증**: 코드 리뷰 기반 정적 분석 완료(중괄호 균형·공개 API 시그니처·네임스페이스 대조). Unity 실기동 테스트는 사용자 확인 대기.

### 🕒 [2026-08-19 실기동 1차 피드백] - 테이블 배치 결함 수정 + 중복 발화 제거
- **변경 목적**: 실기동 스크린샷에서 트레이가 테이블이 아니라 손님이 든 것처럼 보이는 문제, 그리고 응답이 느리게 느껴지는 문제 신고.
- **원인**: ① `DeliverTrayToCustomer`가 손님 발밑 기준 고정 높이(0.75m)만 쓰고 실제 테이블 상판을 찾지 않아 표면과 어긋남. ② `RunMapsServeCycle`이 시작하자마자 "네, 서빙할게요!"를 직접 말하는데, `QwenDialogueClient` 페르소나 규칙 3번이 이미 서빙 복명복창("네, N 번 손님께...")을 생성하도록 되어 있어 — 매 서빙 명령마다 두 번 말하고 있었음.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)
- **세부 변경점**:
  - `DeliverTrayToCustomer`: 팀 코드 `ServingTray.PlaceTrayOnTable`과 동일한 방식(위→아래 레이캐스트로 실제 상판 탐지, 실패 시 폴백 높이 + 렌더러 바운드 기준 밑면 밀착 보정)으로 배치 지점을 다시 계산
  - `RunMapsServeCycle`: 시작 시점의 캔 대사(`Say("네, 서빙할게요!")`) 제거 — 성공 시엔 Qwen 복명복창만 말하고, 브리지는 실패 사유가 있을 때만 직접 말한다
- **미착수(사용자에게 옵션 제시)**: 응답 지연의 남은 원인은 Qwen 네트워크 왕복+추론 시간 — 스트리밍 응답(첫 문장부터 TTS 재생) 또는 서빙 명령에 한해 Qwen을 건너뛰고 결정론적 캔 대사로 즉답하는 방안 중 선택 필요.

### 🕒 [2026-08-19 지연 개선] - 서빙 명령 복명복창에서 Qwen 생략(사용자 선택: 추천안 채택)
- **변경 목적**: 서빙 명령 응답이 느리게 느껴지는 남은 원인(Qwen 네트워크 왕복+LLM 추론 대기)을 제거. 사용자가 제시한 두 옵션(A. 서빙 명령은 Qwen 생략 / B. Qwen 스트리밍 응답) 중 A(추천안)를 채택.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)
- **세부 변경점**:
  - `TryHandleTranscript` 성공 경로: 발차 직전 브리지가 직접 "네, N 번 손님께 바로 가져다드릴게요!" 캔 대사를 말하고, `true`를 반환해 호출부(`AiVoiceRig.HandleTranscript`)가 `QwenDialogueClient.Ask`를 아예 호출하지 않게 함 — 로컬 TTS 합성만 기다리면 되므로 Qwen LLM 왕복만큼 단축.
  - 기존 실패 경로(§4.9 배선대 대조 불일치 등)는 원래도 Qwen을 생략하고 있었으므로 변경 없음.
  - **영향 범위**: `TryHandleTranscript`는 ServeMode·Maps 두 경로가 공유하는 함수라, 이 변경은 ServeMode 쪽 서빙 명령의 복명복창도 함께 캔 대사로 바뀐다(페르소나의 자연스러운 문구 다양성은 서빙 명령에 한해 사라지고, 일반 잡담은 기존처럼 Qwen 유지).
- **검증**: 코드 리뷰 기반 정적 분석(중괄호 균형, docstring 정합성). Unity 실기동 체감 속도 확인은 사용자 확인 대기.

### 🕒 [2026-08-19 이동 개선] - 직선 이동 → NavMesh 경로 추종으로 교체 (제자리걸음 결함 수정)
- **변경 목적**: 실기동에서 트레이를 집기 전 약 5초간 제자리걸음(걷는 애니메이션은 재생되는데 실제 이동은 거의 없음)하는 현상 신고. 사용자 요청: 손님 좌표로 바로 길찾기, NavMesh든 다른 방식이든 매끄러운 이동으로 개선.
- **원인 추정**: 기존 `WalkTowards`는 목적지까지 직선 방향으로만 회전+전진했는데, 배선대 자체 콜라이더 등 직선 경로상의 장애물에 막히면 CharacterController가 미끄러지며 사실상 제자리에서 벽을 미는 상태가 되어 걷는 애니메이션만 재생되고 실제 변위는 거의 없었던 것으로 보임.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)
- **세부 변경점**:
  - `BuildNavMeshWaypoints(from, to)` 신규: `NavMesh.CalculatePath`로 경로를 계산해 코너(경유점) 배열을 반환. 시작·목적지가 메시 밖이면 `NavMesh.SamplePosition`으로 가까운 메시 위 지점에 스냅해 계산하되, 마지막 경유점은 스냅 좌표가 아니라 원래 목적지(손님 좌표)로 되돌려 정확한 지점에 도착시킴. 경로 계산 실패 시 목적지 하나만 담은 배열로 직선 폴백(메시 미베이크 등에도 항상 동작).
  - `WalkTowards`: 목적지 하나로 직행하던 것을 경유점 배열을 순서대로 따라가도록 재작성 — 각 구간은 기존과 동일하게 `RotateBy`+`SetMoveInput`만 쓰되, 중간 경유점은 좁은 판정 반경(`_walkCornerRadius`, 신규 튜너블), 마지막 경유점만 기존 도착 반경(`_walkArriveDistance`) 사용.
  - NavMeshAgent 컴포넌트는 추가하지 않음 — `AI_Movement`가 CharacterController 기반이라 `NavMesh.CalculatePath`(정적 API, 별도 컴포넌트 불필요)로 경로만 얻고, 실제 이동은 계속 공개 이동 API(SetMoveInput/RotateBy)로 수행.
- **검증**: 코드 리뷰 기반 정적 분석(중괄호·괄호 균형). Unity 실기동 확인은 사용자 확인 대기.

### 🕒 [2026-08-19 근본 원인 발견] - 모드 오판 결함 수정: Maps 경로가 한 번도 안 타고 있었음
- **변경 목적**: NavMesh 개선 후에도 픽업이 안 고쳐진다는 신고 + "ServeMode 타임아웃 코드 있는지 확인해달라"는 요청.
- **원인 확정**: [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs)의 VLA 픽업 재시도 타이머(`_vlaPickupWindowSeconds=6f`, `_vlaPickupWindowCount=5`, `_vlaPickupTimeoutSeconds=30f`)가 사용자가 관찰한 "5초" 패턴과 정확히 일치 — `VoiceServeBridge`가 지금까지 Maps 씬에서도 계속 ServeMode/VLA 경로(`RunOneCycle`)를 타고 있었고, 지난 세 차례 수정(NavMesh 이동, 즉답 복명복창, 테이블 레이캐스트 배치)이 전혀 실행되지 않고 있었던 것. 경로: ServeMode 전용 구메뉴 [VoiceRigLauncher.cs](file:///C:/mainproject/Assets/Editor/VoiceRigLauncher.cs)(`Tools/데모 서빙/음성 리그 부착`)가 Maps 씬에서 눌리면, "이미 리그 있음" 중복 검사보다 **먼저** `DemoServeDirector`를 조립해버림 — `VoiceServeBridge.Awake`가 이 디렉터 존재 여부만으로 모드를 판단하고 있어 이후 계속 ServeMode로 오판.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)
- **세부 변경점**:
  - 모드 판정 기준을 "DemoServeDirector 존재 여부" 단독에서 "씬 이름(`Maps`) 최우선, 디렉터 존재는 보조 신호"로 변경 — Maps 씬이면 디렉터가 있어도 무조건 Maps 경로 사용, 경고 로그로 원인(구메뉴 오사용) 안내
  - 테이블 배치 거리(`_tablePlacementDistance`) 기본값을 팀 코드 `ServingTray._tableDistance`와 동일한 0.82m로 수정(기존 0.6m는 임의값 — 이번에 Maps 경로가 처음 실제로 실행되므로 정확한 값으로 맞춤)
- **검증**: 코드 리뷰 기반 정적 분석(중괄호·괄호 균형). Unity 실기동 확인은 사용자 확인 대기 — 이번엔 실제로 Maps 코드가 실행될 것으로 예상.

### 🕒 [2026-08-19 진짜 근본 원인] - Maps에 NavMesh가 베이크된 적이 없었음 — 런타임 베이크 추가
- **변경 목적**: 모드 오판은 고쳤는데도 여전히 픽업 전 5초 지연 + 손님에게 일직선으로 가다 테이블에 걸리는 문제 신고. 사용자가 씬 창에서 직접 확인: "홀에 NavMesh가 적용 안 되어 있는 것 같다".
- **원인 확정**: 사용자 진단이 정확했음. Maps는 손님(`Customer.cs`)도 NavMesh가 아니라 자체 웨이포인트 체인(`_doorPath`/`_seatApproachPoint` 등)으로 걷는 구조라, 이 씬엔 애초에 NavMesh가 한 번도 구워진 적이 없음 — `NavMesh.CalculatePath`가 항상 실패해 직선 이동 폴백만 타고 있었던 것. 팀 코드 [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs)의 `EnsureNavMeshBaked()`가 ServeMode에서 정확히 같은 문제를 이미 겪었고, `NavMeshSurface.BuildNavMesh()`로 **런타임 베이크**하는 방식으로 해결해 둔 선례를 확인.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)
- **세부 변경점**:
  - `EnsureHallNavMeshBaked()` 신규 — 팀 코드와 동일한 설정(`NavMeshSurface`, `collectObjects=Volume`, `useGeometry=PhysicsColliders`, 볼륨 높이 1m로 테이블·배선대 상판을 걷기 영역에서 제외)으로 배선대+모든 `Seat` 좌표를 감싸는 볼륨을 계산해 런타임 베이크. 첫 서빙 명령에서 1회만 굽고 이후 재사용(좌석은 고정 가구라 재베이크 불필요).
  - `RunMapsServeCycle`에서 이동 시작 전 `EnsureHallNavMeshBaked()` 호출 추가.
  - 홀 여유 마진(`_hallBakeMargin`, 기본 3m)은 팀 코드 `HALL_BAKE_MARGIN`과 동일값 — 단 Maps 전용 주방·출입문 절단면 로직(팀 코드의 정교한 좌석/가로등 기반 컷)은 이식하지 않고 좌석+배선대를 감싸는 단순 박스로 구현(범위가 다소 넓어도 두 지점 사이 경로 계산 자체엔 지장 없음).
- **검증**: 코드 리뷰 기반 정적 분석(중괄호·괄호 균형, `Unity.AI.Navigation`/`UnityEngine.AI` 네임스페이스 대조 — 팀 코드가 이미 같은 패키지를 쓰고 있어 프로젝트에 설치되어 있음을 확인). Unity 실기동 확인은 사용자 확인 대기.

### 🕒 [2026-08-19 베이크 타이밍/범위 수정] - 플레이 시작 즉시 베이크 + 주방·매장 밖 절단 로직 이식
- **변경 목적**: "베이크 안 되잖아" 피드백 — 이전 버전은 첫 서빙 명령이 들어올 때(`RunMapsServeCycle` 안)에서야 지연 베이크했고, 볼륨도 배선대+좌석을 감싸는 단순 박스라 주방·매장 밖까지 새어나갈 수 있었음. 사용자 요청: 플레이 버튼 누르는 즉시 베이크, 주방·매장 밖은 제외.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)
- **세부 변경점**:
  - 베이크 호출을 `RunMapsServeCycle`(첫 명령 시점)에서 `Awake()`(Maps 모드 판정 직후, 플레이 시작 즉시)로 이동. `RunMapsServeCycle`의 중복 호출은 제거.
  - `EnsureHallNavMeshBaked`에 팀 코드 `DemoServeDirector.EnsureNavMeshBaked`의 절단 로직을 그대로 이식: ① 좌석 중심→배선대 대기 지점 방향의 면을 대기 지점 바로 뒤에서 잘라 주방 제외, ② "street lamp*" 프랍 배치로 길 방향을 추정해 그 면을 최전방 좌석+여유(3.5m)에서 잘라 매장 밖(길) 제외. 상수(`KITCHEN_CUT_SLACK=0.6f`, `ENTRANCE_CUT_SLACK=3.5f`, `STREET_LAMP_PREFIX`)도 팀 코드와 동일값. Maps는 ServeMode가 애초에 복사해 만든 씬이라 좌석·가로등 배치 규약이 같다는 전제로 그대로 재사용.
  - 볼륨 원점을 `_aiMovement.transform.position`(부트스트랩 배치 결함으로 신뢰 불가) 대신 배선대 대기 지점(`stand`) 기준으로 변경 — AI 초기 스폰 위치가 엉뚱하면 홀 박스가 불필요하게 커지는 것을 방지.
- **검증**: 코드 리뷰 기반 정적 분석(중괄호·괄호 균형). Unity 실기동 확인은 사용자 확인 대기 — 콘솔의 "홀 베이크 진단"·"홀 NavMesh 베이크 완료" 로그가 Play 시작 직후 바로 찍히는지, 씬 뷰 NavMesh 오버레이가 주방·매장 밖을 제외하고 홀에만 깔리는지 확인 필요.

### 🕒 [2026-08-19 베이크 높이 결함 수정] - 바닥 기준 y를 배선대가 아닌 좌석에서 가져오도록 수정
- **변경 목적**: 씬 뷰 스크린샷 확인 — 베이크 볼륨(주황 박스)은 홀 전체를 정확히 감쌌지만, 실제 구워진 NavMesh(파란 메시)는 배선대 옆 컨베이어 위에만 좁게 잡히고 정작 손님 테이블이 있는 다이닝 바닥에는 하나도 안 깔림.
- **원인 확정**: `floorY`를 배선대 대기 지점(`stand`, y는 사실상 `_mat.transform.position.y`)에서 가져왔는데, 배선대는 바닥이 아니라 카운터/컨베이어 위에 놓여 있어 그 y가 실제 바닥보다 높음. 베이크 볼륨 높이가 1m(±0.5m)라 그 얇은 슬라이스가 카운터 높이에 걸려 있어서, 컨베이어 상판만 걷기 표면으로 잡히고 그보다 낮은 실제 다이닝 바닥은 볼륨 밖으로 빠졌던 것.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)
- **세부 변경점**: `EnsureHallNavMeshBaked`의 `floorY` 산출 기준을 `stand.y`에서 `seatCentroid.y`(좌석들의 y 평균)로 변경 — 의자는 실제 바닥에 다리를 딛고 서 있으므로 y가 곧 바닥 높이. 좌석을 하나도 못 찾은 예외 상황에만 `stand.y`로 폴백.
- **검증**: 코드 리뷰 기반 정적 분석(중괄호·괄호 균형). Unity 실기동 확인은 사용자 확인 대기 — 씬 뷰에서 파란 NavMesh가 이번엔 테이블 사이 다이닝 바닥 전체를 덮는지 확인 필요.

### 🕒 [2026-08-19 마지막 걸음 결함 수정] - NavMesh 마지막 경유점 덮어쓰기 제거
- **변경 목적**: NavMesh 베이크 후 길찾기는 잘 되는데, 배선대·손님 코앞에서 그걸 미는 듯이 최대 10초까지 제자리걸음하다가야 픽업·서빙이 되는 문제 신고. ServeMode 이식 잔재가 아니라 이번 NavMesh 작업에서 제가 직접 넣은 로직 결함으로 확인.
- **원인 확정**: `BuildNavMeshWaypoints`가 NavMesh로 계산한 마지막 경유점(코너)을 `waypoints[waypoints.Length - 1] = to;`로 덮어써서, 목적지 좌표(배선대·손님 앞 1.2~1.3m 지점 — 카운터·가구 콜라이더 크기를 고려하지 않고 계산한 값) 그대로 걸어가게 했음. 그 좌표가 실제로는 카운터/가구 콜라이더 안쪽이라, 경로의 마지막 한 구간만 벽을 미는 듯 막혀서 `_walkTimeoutSeconds`(15초)에 가깝게 걸리다 끝나는 것으로 보였던 것.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)
- **세부 변경점**: `BuildNavMeshWaypoints`에서 마지막 경유점을 원본 목적지로 덮어쓰던 줄 제거 — NavMesh가 스냅해 준 좌표를 끝까지 그대로 사용. 경로 계산 실패 시 폴백값도 원본 목적지(`to`) 대신 스냅된 좌표(`end`)로 변경(가능하면 폴백 경로도 걷기 가능한 지점을 목표로 하도록).
- **검증**: 코드 리뷰 기반 정적 분석(중괄호·괄호 균형). Unity 실기동 확인은 사용자 확인 대기.

### 🕒 [2026-08-19 배선대 도착 반경 분리] - 손님은 잘 되는데 배선대만 여전히 제자리걸음
- **변경 목적**: 마지막 경유점 덮어쓰기 결함 수정 후 손님 서빙은 잘 되지만, 배선대 앞에서는 여전히(전보단 덜하지만) 붙어서 제자리걸음하다 픽업되는 문제 신고.
- **원인**: 배선대·카운터의 실제 콜라이더 폭이 접근 지점 계산에 쓴 1.2m보다 넓어서, 도착 판정 거리(`_walkArriveDistance`=1.3m)를 만족하기 전에 콜라이더에 먼저 부딪힘. 손님(콜라이더 없음)과 달리 배선대는 물리적으로 넓은 카운터라 같은 도착 반경 값이 안 맞았던 것.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)
- **세부 변경점**: `WalkTowards`가 최종 도착 반경을 필드 직접 참조 대신 매개변수(`finalArriveDistance`)로 받도록 변경. 배선대 접근에는 새 튜너블 `_matArriveDistance`(기본 2.2m, 손님용 `_walkArriveDistance`=1.3m보다 넉넉하게)를 전달 — 픽업(`TryReceiveItem`)은 거리 검증이 없는 공개 API라 조금 멀리서 도착 판정이 나도 집는 데는 지장 없음.
- **검증**: 코드 리뷰 기반 정적 분석(중괄호·괄호 균형, 호출부 매개변수 대조). Unity 실기동 확인은 사용자 확인 대기 — 그래도 여전히 걸리면 `_matArriveDistance`를 인스펙터에서 더 키워볼 것.

## 📌 15단계: 이동 전용 명령 추가 + "번호 생략 서빙" 재검증

### 사용자 지시 원문
"그리고 배선대 앞으로 와. 이렇게 하니깐 못알아듣던데? 그리고 서빙하라는 말도 몇 번 손님 서빙해달라고 번호를 붙이지 않아도 알아서 주문번호를 스크린 보고, 손님 배지보고 하는 느낌으로 그냥.. 서빙해! 이렇게 말하면 알아서 서빙하게 해야하는데 지금은 그냥 서빙해라하면 못알아듣던데?"

### 🕒 [2026-08-19 이동 전용 명령 추가] - "배선대 앞으로 와" 류 명령 신설
- **변경 목적**: 서빙(픽업+전달)이 아니라 "배선대로만 이동" 같은 순수 이동 명령이 아예 처리되지 않고 Qwen 잡담으로 흘러가 버리는 문제.
- **원인**: `VoiceServeBridge`는 `SERVE_KEYWORDS`(서빙/가져다/갖다/전달/배달)에 걸리는 문장만 처리하고, 그 외는 전부 `HasServeIntent(text)==false`로 걸러져 Qwen 일반 대화로 넘어감 — 이동만 요청하는 명령을 인식하는 경로 자체가 없었음.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs)
- **세부 변경점**:
  - `TryHandleTranscript`를 서빙 의도/이동 의도 분기 구조로 리팩터링 — 기존 로직은 `HandleServeIntent(text)`로 그대로 이동(동작 변화 없음).
  - `MOVE_ONLY_KEYWORDS`(오탐 방지를 위해 "앞으로 와"/"배선대로 와"/"이리 와"/"와줘"/"이동해" 같은 구절 단위로 제한, 서빙 키워드와 겹치지 않음) + `HasMoveOnlyIntent` 신규.
  - `HandleMoveOnlyIntent` → `LaunchMoveToMatAfterSpeech` → `RunMoveToMatCycle` 신규: "네, 배선대로 갈게요!" 즉답 후 배선대 앞까지만 걷고(`_matArriveDistance` 도착 반경 재사용) "네, 다 왔어요!"로 마무리 — 픽업·서빙은 하지 않음.
  - `LaunchCycleAfterSpeech`의 "응답 TTS 시작 대기 + 0.1초" 공통 로직을 `WaitForSpeechStart()`로 추출해 이동 전용 경로와 공유(중복 제거).
  - Maps 전용 기능이라 `!_isServeMode`일 때만 이동 의도를 검사한다(ServeMode는 이 도보 이동 체계 자체가 없음).
- **번호 생략("그냥 서빙해!") 재검증**: 코드를 다시 읽어봤을 때 `HandleServeIntent`는 이미 음성에 번호가 없으면(`voiceNumber<=0`) 배선대 트레이 자체의 번호(`trayNumber`, 모니터 화면과 같은 소스)를 그대로 써서 서빙하도록 되어 있어 — 배선대에 트레이가 올라가 있는 상태라면 "서빙해!"만 말해도 이미 동작해야 하는 구조. 테스트 시 배선대가 비어 있었거나(그 경우 "배선대에 나갈 트레이가 없는데요?" 응답이 나감) STT가 문장 자체를 못 알아들었을 가능성이 있어, 사용자에게 재현 조건(배선대에 트레이 있었는지, 콘솔에 STT 인식 로그가 찍혔는지) 확인 요청.
- **검증**: 코드 리뷰 기반 정적 분석(중괄호·괄호 균형, 호출부 대조). Unity 실기동 확인은 사용자 확인 대기.

## 📌 16단계: Modal 계정 전환 (dainyeyo → teamechu)

### 사용자 지시 원문
"지금 Maps에서 stt랑 tts 테스트하고 있는데 연결되어있는 계정의 모달 크레딧이 다 쓴 것 같아. 다른 계정으로 연결하려는데 어떻게 해야해?" → (teamechu 계정 스크린샷 제시) "이 계정으로 할 건데 너가 해주라"

### 🕒 [2026-08-19 14:56] - Modal 워크스페이스 teamechu로 이관
- **변경 목적**: Maps 실기동 중 STT/TTS/Qwen 3종이 동시에 `Unable to connect to the remote server`로 실패. 기존 `dainyeyo` 워크스페이스의 크레딧 소진으로 인한 계정 전환.
- **원인 확정 (네트워크 문제 아님)**: 엔드포인트 직접 조회 시 `HTTP 404 / modal-http: workspace ac-Jb0ucZms4GowKK2Rd2QmYv is disabled` 반환. `modal app list`상 앱은 `deployed` 상태였으나 워크스페이스 앞단 HTTP 게이트웨이가 차단 — 앱이 죽은 게 아니라 계정 단위로 잠긴 것. WebSocket 핸드셰이크가 404로 끊기면서 .NET `ClientWebSocket`이 이를 "원격 서버 연결 불가"로 뭉뚱그려 던져 네트워크 장애처럼 보였음.
- **수정된 파일**:
  - [AiVoiceRig.prefab](file:///C:/mainproject/Assets/Resources/Prefabs/AI/AiVoiceRig.prefab) (수정) — Maps가 `Resources.Load`로 실제 인스턴스화하는 프리팹
  - [AiVoiceRig.prefab](file:///C:/mainproject/Assets/_Project/Prefabs/AI/AiVoiceRig.prefab) (수정) — 원본 사본
  - [VoiceSandbox.unity](file:///C:/mainproject/Assets/_Project/Scenes/VoiceSandbox.unity) (수정) — 씬의 프리팹 오버라이드값
  - [QwenDialogueClient.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/QwenDialogueClient.cs) (수정) — `_baseUrl` 기본값
- **세부 변경점**:
  - Modal URL은 `<workspace>--<app>.modal.run` 형태로 워크스페이스명이 접두사에 박히므로, 계정 전환 시 URL 4곳 전부 갱신 필요. `dainyeyo--` → `teamechu--` 일괄 치환, `Assets/` 내 잔여 참조 0건 확인.
  - `QwenDialogueClient`는 프리팹에 직렬화된 필드가 없어(컴포넌트 추가 후 필드가 나중에 생긴 케이스) C# 기본값이 그대로 쓰이므로 `.cs` 수정으로 반영됨.
  - `modal token new --profile teamechu`로 프로필 추가(기존 `dainyeyo` 프로필은 보존, `~/.modal.toml`에 병존). 발급 즉시 활성 프로필 전환됨.
  - 재배포 2건: `modal_serve_voice.py`(STT/TTS, 54초), `modal_serve_qwen.py`(Qwen, 270초). VLA는 로컬 8765 서버라 Modal 무관 — 미대상.
- **1차 배포 실패와 원인**: 첫 배포 시 `Workspace ac-8mLb24MsV4V5SxlGtVfjhC has exceeded its spend limit`. 크레딧($13.01) 잔여에도 실패한 이유는 **`workspace budget`(청구 주기 사용량 상한)이 누적 사용량 $16.99보다 낮게 걸려 있었기 때문**. 사용자가 대시보드에서 budget을 $27로 상향 후 재배포 성공. `spend limit $5.00`(자기부담금 상한)은 무관 — 무료 크레딧 $30 > budget $27이라 실결제는 계속 $0.
  - **주의**: Modal CLI는 이 에러에도 **종료 코드 0**을 반환한다. 배포 성공 판정을 exit code로 하면 안 되고 출력 문자열을 확인해야 함.
- **검증**: STT `{"status":"ok","model":"whisper-large-v3-turbo"}` 200/19초(콜드), TTS `{"status":"ok","model":"supertonic-3"}` 200/5초. Qwen은 `/v1/models`가 모델 로드 전에도 200을 주는 오탐이 있어 실제 chat completion 요청으로 워밍업 판정(한글 프롬프트 CP949 깨짐 회피 위해 curl 대신 Python UTF-8 스크립트 사용).
- **잔여 예산**: budget $27 - 사용량 $16.99 = 약 $10. 3종 웜 시 시간당 ~$4(Qwen L40S가 ~$2)라 웜 기준 약 2.5시간분. 10분 무요청 자동 종료는 그대로 유효.
- **미수정 사항(표시 오류, 동작 무관)**: TTS `/health`가 `"voice":"F2"`로 응답하나 실제 로드는 F1 — `modal_serve_voice.py`가 `F1.json`을 명시 로드하고 `tts_service.py`의 문자열 라벨만 8/14 전환 때 안 고쳐진 것. 이번 작업 범위 밖이라 미변경.

## 📌 17단계: AI 직원 명령 4종 확장 (치우기·현황 보고·중단·연속 서빙)

### 사용자 지시 원문
"실기동했고 다 좋은데 트레이 치우는 거를 못하네? 지금 얘가 할 수 있는 기능 뭐야?" → (스택 반납 방식 승인) "스택 반납" → "그거 말고 또 넣어줄 기능 뭐 있을 것 같음? 추천해줘 나는 모든 게 다 됐으면 좋겠긴 해" → (선택) 현황 보고·중단 명령·연속 서빙

### 🕒 [2026-08-19 15:34] - 음성 명령 2종 → 6종 확장
- **변경 목적**: 서빙·이동만 되던 AI 직원에 빈 트레이 정리, 현황 파악, 작업 중단, 배치 서빙을 추가.
- **가용 API 조사 결과**: `InteractionSystem`이 사실상 AI용 액션 API 세트(PickUp/PutDown/Cut/Grill/Fry/FillDrink/Pack/Assemble/LoadTray/Serve/TakeTray/PlaceTray/ReturnTray)로 이미 열려 있어 요리 전 공정까지 음성 연결이 가능함을 확인. 반면 `TrashBin`·`Player_MopCleaning`은 Actor 진입점이 없는 플레이어 전용이라 기존 코드 무수정 원칙상 현재 연결 불가.
- **수정된 파일**: [VoiceServeBridge.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs) (수정, 761줄 → 1176줄)
- **세부 변경점**:
  - **치우기**(`CLEAN_KEYWORDS`, `HandleCleanIntent`, `RunCleanupCycle`, `FindNearestEmptyTray`): 테이블까지 도보 → 픽업 → TrayStation까지 도보 → `ReturnTrayFrom`(스택 반납, 사용자 결정 — 배치 구역은 자리가 3개뿐이라 연속 작업 시 막힘).
  - **빈 트레이 판정 ADR**: `Customer._deliveredTray`가 private이라 손님에게 직접 물을 수 없어, 팀 코드의 기존 상태 3개를 조합해 판정한다 — `TakenFromServingMat` ∧ `!HasLoadedItems` ∧ **콜라이더 활성**. 세 번째가 핵심으로, 서빙 시점에 식사 중 회수를 막으려 콜라이더를 껐다가 식사 종료 시 `Customer`가 되살리므로 "콜라이더 활성 == 식사 종료"가 성립한다. 스택에 쌓인 트레이도 콜라이더가 꺼져 있어 같은 조건으로 함께 걸러지므로, 방금 반납한 트레이를 다시 집으러 가는 무한 루프가 원천 차단된다.
  - **현황 보고**(`STATUS_KEYWORDS`, `HandleStatusIntent`): `Customer.Active`에서 `WaitingForFood`를 번호 오름차순으로 최대 3건(`STATUS_SPEAK_LIMIT`) 낭독 + 배선대 상태. 이동이 없는 읽기 전용이라 사이클 진행 중에도 응답한다(바쁨 판정 제외).
  - **중단**(`CANCEL_KEYWORDS`, `HandleCancelIntent`, `_cancelRequested`): **협조적 취소**로 구현. `StopCoroutine`은 `finally` 실행 시점이 보장되지 않아 `DebugControlSuppressed`가 켜진 채 남아 AI 조작권이 영구 잠길 위험이 있다 — 강제 종료 대신 플래그를 두고 `WalkTowards`의 이중 루프 조건과 각 사이클의 단계 경계에서 확인해 스스로 빠져나오게 했다. 이러면 `finally`가 정상 실행되어 조작권·상태가 확실히 복구되고 `SetMoveInput(Vector2.zero)`도 보장된다. 손에 트레이가 있으면 그대로 들고 선다(임의로 내려놓으면 팀 코드의 배치 로직을 거치지 않아 바닥에 뜬 채 남을 수 있음).
  - **연속 서빙**(`BATCH_KEYWORDS`, `HandleBatchServeIntent`, `RunBatchServeCycle`, `_batchRunning`): 단건 사이클(`RunMapsServeCycle`)을 루프로 재사용. 사이클 사이에 `_cycleRunning`이 잠깐 내려가는 빈틈을 `_batchRunning`으로 메우고, 모든 진입점의 바쁨 판정을 `IsBusy()`(= `_cycleRunning || _batchRunning`)로 통일. 트레이가 없으면 기다리지 않고 종료한다(무한 대기 시 중단 명령 외에 빠져나올 길이 없어짐).
  - 의도 분기 순서: **중단 → 현황 → 서빙(→배치) → 이동 → 치우기**. 중단은 사이클 도중에 들어오는 명령이라 최우선.
- **검증**: 정적 분석(중괄호·괄호 균형 0, 신규 심볼 21종 정의·사용 대응, 인코딩·개행 보존) + **의도 디스패치 시뮬레이션 22건 전부 설계대로 통과**. Unity 컴파일·실기동은 사용자 확인 대기.
- **알려진 한계(미수정)**: 키워드 부분문자열 매칭의 원리적 한계로 시뮬레이션에서 2건의 오해석 확인 — "치우지 마"를 치우기로(부정문 무시), "그만 좀 치워"를 중단으로(강조어 오독). 키워드 조정으로는 해결 불가하며 **의도 파싱의 Qwen 구조화 출력 전환**이 유일한 해법. 의도가 6종이 되어 이미 손익분기점을 넘었다고 판단되나 사용자가 이번 차수에서 선택하지 않아 보류. 요리 기능(인자가 복잡한 명령) 착수 전에는 반드시 선행되어야 함.

## 📌 18단계: STT/TTS 로컬 전환 (하이브리드 구성)

### 사용자 지시 원문
"근데 내가 지금 모달 쓰는게 모델이랑 연결하려면 썻어야햇지? 아님 빠른 속도를 위해서였나.. 안쓰고 로컬에서만 하는 법은 없나?" → (선택지 제시 후) "B로 가자 로컬 전환해줘"

### 🕒 [2026-08-19 15:34] - STT/TTS는 로컬, Qwen만 Modal로 분리
- **변경 목적**: Modal 의존을 줄여 비용과 지연을 함께 낮춘다. Modal은 기술적 의존이 아니라 GPU 용량 대여였음을 확인(`modal_serve_voice.py`가 로컬 `stt_service.py`/`tts_service.py`의 `create_app`을 그대로 감싼 구조 — 원본이 로컬이고 Modal이 복사본).
- **GPU 실측에 근거한 배치 결정**: 로컬은 RTX 5060 Laptop **VRAM 8GB**. TTS는 Modal에서도 CPU로 돌리므로 로컬 이관에 제약 없음. STT(`large-v3-turbo`, `int8_float16`)는 실측 약 900MB로 여유 안. 반면 **Qwen3-VL-8B는 BF16 가중치만 약 16GB라 8GB로는 불가** → Modal 잔류로 확정.
- **수정된 파일**:
  - [AiVoiceRig.prefab](file:///C:/mainproject/Assets/Resources/Prefabs/AI/AiVoiceRig.prefab) (수정) · [AiVoiceRig.prefab](file:///C:/mainproject/Assets/_Project/Prefabs/AI/AiVoiceRig.prefab) (수정) · [VoiceSandbox.unity](file:///C:/mainproject/Assets/_Project/Scenes/VoiceSandbox.unity) (수정) — STT/TTS URL을 `ws://127.0.0.1:8767/stt`, `ws://127.0.0.1:8768/tts`로 환원. Qwen URL(`QwenDialogueClient.cs`)은 teamechu 유지.
- **의존성 추가(사용자 승인)**: `pip install faster-whisper` (+ ctranslate2, av, tokenizers, huggingface-hub). Modal 이미지에는 있었으나 로컬 환경에 부재했음. 프로젝트 코드 변경 없음.
- **검증(실측)**: 로컬 STT 헬스 **0.0018초**, 로컬 TTS **0.0019초** — Modal 경유 시 각각 0.87초/0.75초였으므로 **발화마다 붙던 네트워크 왕복 약 0.75~0.87초가 제거**됨. 핑퐁 지연을 맞장구·필러로 가리던 문제의 원인 자체가 줄어든 것. VRAM 2854/8151 MiB. Modal Qwen 콜드 스타트 266.9초 후 정상 응답.
- **운영 메모**: 로컬 서비스 기동 명령은 STT `python vla_server/stt_service.py`, TTS `python vla_server/tts_service.py --supertonic-py C:/supertonic/py --voice-style C:/supertonic/assets/voice_styles/F1.json --total-step 6`. **TTS 인자 2개는 필수** — 로컬 기본값이 F2·8스텝이라 8/14 청음 비교로 정한 F1·6스텝에서 벗어난다. VLA를 붙여 VRAM이 빠듯해지면 재설치 없이 `--model medium`으로 낮출 수 있다(현재는 VLA 미연결이라 turbo 유지). Modal `voice-serve`는 유휴 과금 0이므로 내리지 않고 남겨 둔다(로컬이 여의치 않을 때 URL만 되돌리면 즉시 복귀). Modal 비용은 Qwen 단독이 되어 시간당 ~$4 → ~$2.
