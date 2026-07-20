# prompts_dain.md

담당자(dain / dainyeyo)의 프롬프트 및 작업 이력(Changelog) 기록 파일.
룰 4장(프롬프트 추적 및 작업 이력 기록 표준)에 따라 마일스톤 순방향(과거 → 최신, 아래로 Append)으로 기록한다.

---

## 📌 1단계: 메인메뉴 배경을 3D 맵 씬 회전 배경으로 교체

**사용자 지시 프롬프트 원문**:
> 그 메인메뉴 창에 지금은 배경 이미지가 캡쳐로 들어가있는데 맵씬 하나를 복제해서 카메라를 중앙에 놓고 느리게 천천히 360도로 돌아가는 느낌? 으로 메인메뉴 디자인 하고싶은데 뭔 말 알?
>
> (후속 확인) 회전 방식: 제자리 자전(Pan) / 배경 통합 방식: Additive 씬 로드

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:
- 기존 `MainMenu.unity`의 배경은 캡쳐 이미지가 아니라 카메라 Clear Flags = Solid Color(단색) 상태였음을 확인. 대체 대상 자체는 동일하게 진행.
- 맵 씬 후보가 `Maps.unity` 하나뿐임을 확인하고 이를 복제(`AssetDatabase` 기반 duplicate, GUID 자동 재발급)해 `MainMenuBackground.unity` 생성.
- `MainMenu.unity`의 Canvas가 `Screen Space - Camera` 모드로 Main Camera에 종속되어 있음을 확인 → 별도의 배경 전용 카메라를 추가하지 않고 **Main Camera 자체를 제자리에서 Y축 회전**시키는 방식을 채택. (Screen Space - Camera 캔버스는 매 프레임 카메라 기준으로 재계산되므로, 카메라가 요(Yaw) 회전해도 UI는 화면에 안정적으로 고정된 채 뒤쪽 3D 배경만 회전하는 것처럼 보임 → 별도 RenderTexture/서브카메라 없이 최소 구현으로 해결)
- `MainMenuBackground.unity`에는 카메라를 두지 않고, 게임플레이 전용 오브젝트(Player, AI, AICamera, InteractionSystem, 각종 게임플레이 UI Canvas 등 루트 18개)를 삭제해 환경/조명 루트 5개(`Directional Light`, `ZomBBistro_Map`, `Exterior`, `Restaurant`, `ShopLights`)만 남김.
- 신규 스크립트 2종을 `Assets/Scripts/Camera/`(기존 `CameraRig.cs`/`AICameraRig.cs`와 동일 네임스페이스 `Scripts.Camera` 컨벤션)에 추가:
  - `MainMenuBackgroundRotator`: `Update()`에서 `transform.Rotate(Vector3.up, speed * Time.deltaTime, Space.World)`로 초당 3도(인스펙터 조절 가능) 회전.
  - `MainMenuBackgroundLoader`: `Start()`에서 이미 로드되어 있지 않은 경우에만 `SceneManager.LoadSceneAsync(name, LoadSceneMode.Additive)` 호출 (중복 로드 가드).
- Build Settings(`EditorBuildSettings`)에 `MainMenuBackground.unity`를 추가로 등록 (씬 이름 기반 런타임 로드에 필수).
- git 히스토리 확인 결과 `MainMenu.unity`/`Maps.unity` 모두 최근 커밋까지 로컬-원격 동기화 상태였고 작업 당시 워킹트리가 깨끗해 팀원과의 병합 충돌 위험은 낮음으로 판단하고 진행.

---

### 🕒 [2026-07-20 16:52] - 메인메뉴 배경을 3D 맵 회전 배경으로 교체

- **변경 목적**: 메인메뉴의 단색 플레이스홀더 배경을, 실제 매장 맵이 카메라 시점에서 천천히 자전하는 3D 배경으로 교체해 완성도 있는 메인메뉴 연출을 구현.
- **수정/추가된 파일**:
  - [MainMenuBackground.unity](file:///C:/mainproject/Assets/Scene/MainMenuBackground.unity) (신규, `Maps.unity` 복제 후 환경 오브젝트만 남기도록 정리)
  - [MainMenuBackgroundRotator.cs](file:///C:/mainproject/Assets/Scripts/Camera/MainMenuBackgroundRotator.cs) (신규)
  - [MainMenuBackgroundLoader.cs](file:///C:/mainproject/Assets/Scripts/Camera/MainMenuBackgroundLoader.cs) (신규)
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정)
  - ProjectSettings/EditorBuildSettings.asset (수정 — Build Settings에 씬 등록)
- **세부 변경점**:
  - `MainMenuBackground.unity`: Main Camera, Boundaries, Player, AI, AICamera, InteractionSystem, OrderTicketUI, RecipeBoard, ServingMat, TimeSystem, SupplyKiosk, WorldTextOcclusion, EventSystem, Canvas_Settings, InventoryUI, StaminaCanvas, FadeCanvas, HomeDoor 등 게임플레이 전용 루트 18개 삭제. 환경/조명 루트 5개만 유지.
  - `MainMenu.unity`: Main Camera에 `MainMenuBackgroundRotator`(초당 3도 Y축 회전), `MainMenuBackgroundLoader`(배경 씬 Additive 로드) 컴포넌트 부착, 카메라 위치를 `(0, 1.6, 0)`으로 이동(매장 외부 거리뷰가 자연스럽게 잡히는 지점으로 스크린샷 확인 후 확정).
  - Build Settings에 `MainMenuBackground` 씬 추가.
  - Play 모드 진입 후 스크린샷으로 배경 로드 및 UI 가독성 확인, `execute_code`로 카메라 `eulerAngles.y`가 경과 시간 대비 예상값(0.06초 × 3°/s ≈ 0.24°)과 일치함을 확인해 회전 로직 자체는 검증. 단, 이 자동화 환경에서는 Unity 에디터 창이 OS 포커스를 못 받아 Game 뷰의 프레임이 진행되지 않는 현상이 있어, 여러 프레임에 걸친 매끄러운 회전을 육안으로 연속 확인하지는 못함 — 실제 포커스가 있는 로컬 환경에서 Play를 눌러 육안 확인 필요.

### 🕒 [2026-07-20 17:03] - 배경 카메라 위치를 문틀 걸림 없는 지점으로 수정

- **변경 목적**: 사용자가 로컬에서 Play로 직접 확인한 결과, 카메라가 회전하며 매장 출입구(문틀) 경계에 걸리는 각도에서 화면 왼쪽은 실내·오른쪽은 실외로 어색하게 갈라져 보이는 문제 발견. 회전 로직 자체는 정상 동작했으나(카메라가 계속 돌고 있었기 때문에 문제 각도로 흘러간 것) 고정 카메라 위치가 출입구 근처였던 것이 원인.
- **수정된 파일**:
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정)
- **세부 변경점**:
  - `Maps.unity`(원본, 미수정)에서 실제 플레이어 스폰 좌표 `(7.5, 0, 16)`을 확인 — 기획자가 이미 "막힘 없는 실내 지점"으로 검증해둔 좌표.
  - Main Camera 위치를 `(0, 1.6, 0)` → `(7.5, 1.6, 16)`으로 이동.
  - 에디터에서 `MainMenuBackground.unity`를 Additive로 임시 오픈한 뒤 0°/90°/180°/270° 네 방향으로 포지션드 스크린샷을 찍어 사방 모두 주방/카운터 내부가 자연스럽게 잡히고 문틀·벽 클리핑이 없음을 확인 후 임시 씬은 언로드.

### 🕒 [2026-07-20 17:16] - 배경 카메라 위치를 매장 내부 → 매장 앞 도로로 재변경

- **변경 목적**: 사용자가 요구사항을 재확인 — 카메라를 매장 "내부"가 아니라 매장 "밖 도로 위"에 두는 것이 원래 의도였음(주방 내부 배치는 오해였음). 실시간 `execute_code` 조회로 직전 위치(`(7.5, 1.6, 16)`, 주방 내부)가 Play 중에도 정확히 반영되어 있었음을 재확인했고, 문제는 회전/저장 로직이 아니라 애초에 "도로"가 아닌 "실내"를 원했다는 요구사항 해석 차이였음.
- **수정된 파일**:
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정)
- **세부 변경점**:
  - `execute_code`로 `Exterior/Street` 오브젝트의 렌더러 바운즈를 계산 — 도로는 X: -67.4~87.7, Z: -13~-5 범위의 좁고 긴 스트립임을 확인.
  - Main Camera 위치를 `(7.5, 1.6, 16)`(주방 내부) → `(15, 1.6, -9)`(매장 정면 도로 위, 횡단보도 부근)로 이동.
  - 같은 지점에서 0°/90°/180°/270° 포지션드 스크린샷으로 재검증: 3방향은 완전한 거리뷰(가로등·벤치·건물), 매장을 정면으로 보는 1방향은 "WELCOME" 간판이 보이는 매장 정면 샷으로 자연스럽게 나옴(예전의 문틀 분할 현상 없음).

### 🕒 [2026-07-20 17:23] - 진짜 원인 발견: 화면 전체를 덮는 정적 UI 배경 이미지 제거

- **변경 목적**: 카메라 위치를 여러 번 옮겨도 사용자 화면에서는 계속 똑같은 그림만 보인다는 피드백을 받고 재조사. `execute_code`로 씬 내 모든 `UnityEngine.UI.Image` 컴포넌트를 전수 조회한 결과, `Canvas/TitleUI/Background`에 1920×1080 풀스크린 크기로 `mainmenu_bg`라는 캡쳐 이미지 스프라이트를 물고 있는 `Image` 컴포넌트가 `active=True` 상태로 발견됨. 이 오브젝트는 `TitleUI`라는 **프리팹 인스턴스 내부**에 있어서, 1단계 작업 당시 `MainMenu.unity` 씬 파일 원문을 직접 grep했을 때는 걸리지 않았음(프리팹 기본값은 씬 파일이 아니라 프리팹 에셋 쪽에 저장되기 때문). 이 정적 이미지가 Canvas 최상단에서 3D 카메라 렌더링을 통째로 가리고 있었기 때문에, 카메라 위치·회전 로직이 전부 정상 동작했음에도 사용자 화면에는 항상 이 고정 캡쳐 이미지만 보였던 것 — 즉 애초에 사용자가 1번째 프롬프트에서 언급한 "캡쳐 이미지로 된 배경"의 실체가 바로 이것이었음.
- **수정된 파일**:
  - [MainMenu.unity](file:///C:/mainproject/Assets/Scene/MainMenu.unity) (수정)
- **세부 변경점**:
  - `Canvas/TitleUI/Background`(Image, sprite=`mainmenu_bg`) GameObject 삭제.
  - (주의) 최초 삭제 시도가 Play 모드 도중이라 Stop 시 자동 롤백됨을 확인 → Edit 모드로 돌아와 재삭제 후 저장해 반영.
  - 삭제 후 Play 모드 스크린샷으로 실제 3D 배경(매장 정면 "WELCOME" 뷰)이 처음으로 화면에 나타나는 것을 확인.
- **참고(미해결/범위 밖)**: 같은 `TitleUI` 프리팹 안에 `Button_Guest`, `Button_Facebook` 같은 소셜 로그인 버튼으로 보이는 미사용 UI가 남아있음 — 이번 작업 범위가 아니라 그대로 둠.
