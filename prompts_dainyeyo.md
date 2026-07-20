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
