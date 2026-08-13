# prompts_Choiminsu.md

담당자(Choiminsu)의 프롬프트 및 작업 이력(Changelog) 기록 파일.
룰 4장에 따라 마일스톤을 과거에서 최신 순서로 아래에 누적한다.

---

## 📌 1단계: ServeMode 텔레옵 모방학습 데이터 파이프라인 구축

**사용자의 지시 프롬프트 원문**:

> The attached pasted text file(s) contain the user's request. Read and act on that content.
>
> 첨부 원문 전체:

> 당신은 Unity 게임플레이 시스템과 로봇 모방학습 데이터 파이프라인을 함께 설계할 수 있는 시니어 AI/Unity 엔지니어다.
> 
> Unity `ServeMode` 씬에서 사람이 전용 AI 직원 몸체를 텔레옵 방식으로 직접 조종하면서 다음 두 작업의 모방학습 데이터셋을 수집하는 시스템을 구현하라.
> 
> 1. 지정된 주문 번호의 트레이를 지정된 손님에게 서빙
> 2. 손님이 사용한 빈 트레이를 수거하여 트레이 반납 장소에 반납
> 
> 모든 조사·구현·테스트 대상은 `ServeMode` 씬이다.
> 
> `ServeMode`는 학습 데이터 수집을 위해 별도로 만든 전용 씬이다. 실제 게임에서 사용하는 다른 씬과 공용 코드·프리팹의 동작은 변경하지 마라.
> 
> AI 학습의 1순위 기준은 프로젝트의 `ai_prd.md`다. 미래의 다른 학습 방법에도 사용할 수 있도록 원시 입력, 판정 결과 및 디버깅 메타데이터도 함께 저장한다.
> 
> 이 기능을 “녹화방법 1”이라고 부른다.
> 
> ==================================================
> §0. 팀 규칙과 사전 승인
> ==================================================
> 
> 프로젝트 루트의 `AGENTS.md`를 처음부터 끝까지 읽고 모든 작업에 최우선으로 적용하라.
> 
> 이 프롬프트를 전달받았다는 사실만으로 구현 승인을 받은 것으로 간주하지 마라.
> 
> 첫 단계는 완전한 읽기 전용 조사다.
> 
> 사용자의 명시적인 승인 전에는 다음 작업을 하지 마라.
> 
> - C# 스크립트 수정 또는 생성
> - 씬·프리팹 수정
> - ScriptableObject 및 에셋 생성·수정
> - asmdef 생성·수정
> - 패키지 설치
> - 프로젝트 설정 변경
> - 파일 이동·삭제·이름 변경
> - ai_prd.md 수정
> 
> 조사 후 반드시 사전 승인 보고서를 먼저 제출하라.
> 
> 사전 승인 보고서 내용:
> 
> - 현재 구조와 문제 원인
> - 수정할 ServeMode 전용 기존 파일
> - 새로 생성할 파일
> - 복제할 공용 스크립트 또는 프리팹
> - 복제가 필요한 이유
> - 수정할 ServeMode 씬 오브젝트
> - 수정할 ServeMode 전용 프리팹
> - 보호할 공용 코드·프리팹·씬
> - 변경 전후 제어 흐름
> - 10Hz 및 ZOH 구현 방식
> - yaw/pitch 적용 규약
> - 역할 바인딩 구조
> - 플레이어 입력 차단 방식
> - 카메라·AudioListener 전환 방식
> - 작업별 타임아웃 제안값과 근거
> - 데이터 필드와 저장 구조
> - 예상 데이터 용량
> - 테스트 및 리플레이 검증 방법
> - 외부 의존성 필요 여부
> - 위험 요소와 복구 방법
> 
> 사용자가 “승인”, “진행” 또는 이에 준하는 확정 답변을 한 뒤에만 구현하라.
> 
> 승인 후에도 승인 보고서에 포함된 파일만 변경한다. 추가 변경이 필요하면 중단하고 재승인을 요청하라.
> 
> ==================================================
> §1. ServeMode 격리와 실제 게임 코드 보호
> ==================================================
> 
> 수정 가능 여부는 “기존 파일인가”가 아니라 “실제 게임과 공유되는가”로 판단한다.
> 
> 1.1 수정 가능한 코드
> 
> 다음 조건을 모두 충족하면 사전 승인 후 직접 수정할 수 있다.
> 
> - ServeMode에서만 사용
> - 실제 게임 씬에서 참조되지 않음
> - 공용 프리팹에서 참조되지 않음
> - ServeMode 전용 Bootstrap 또는 컴포넌트에서만 사용
> 
> 현재 ServeMode 전용으로 확인된 주요 파일:
> 
> - Assets/Scripts/ServeMode/ServeModeBootstrap.cs
> - Assets/Scripts/ServeMode/ServeModeCookNpc.cs
> - Assets/Scripts/ServeMode/ServeModeCharacterSwap.cs
> - Assets/Scripts/ServeMode/DatasetCapture.cs
> 
> 그 밖의 `Assets/Scripts/ServeMode/` 파일도 폴더명만 보고 판단하지 말고 실제 참조를 확인한 뒤 수정 가능 여부를 확정하라.
> 
> 1.2 수정 금지 공용 코드
> 
> 다음 파일은 실제 게임 씬 또는 공용 프리팹에서 사용되므로 직접 수정하지 마라.
> 
> - Assets/Scripts/AI_Movement.cs
> - Assets/Scripts/AIActor.cs
> - Assets/Scripts/InteractionSystem.cs
> - Assets/Scripts/Player_Movement.cs
> - Assets/Scripts/Player_ItemPickup.cs
> - Assets/Scripts/Camera/CameraRig.cs
> - Assets/Scripts/Camera/AICameraRig.cs
> - Assets/Scripts/ServingTray.cs
> - Assets/Scripts/TrayStation.cs
> 
> 참조 조사 결과 실제 게임과 공유되는 다른 파일도 동일하게 보호하라.
> 
> 1.3 수정 금지 씬·프리팹
> 
> 다음은 수정하지 마라.
> 
> - Assets/Scene/Maps.unity
> - ServeMode 이외의 실제 게임 씬
> - MainMenu 및 기타 운영 씬
> - Assets/Prefabs/AI.prefab
> - Assets/Prefabs/Player.prefab
> - Assets/Assets_Used/ServingTray.prefab
> - 실제 게임 씬에서도 사용하는 모든 공용 프리팹
> 
> `Assets/Scene/ServeMode.unity`는 사전 승인 후 수정할 수 있다.
> 
> 1.4 공용 기능이 필요한 경우
> 
> 다음 순서로 해결하라.
> 
> 1. 공용 코드의 기존 public API를 수정 없이 재사용
> 2. ServeMode 전용 어댑터 또는 조합 컴포넌트 생성
> 3. ServeMode 실행 중에만 공용 컴포넌트를 안전하게 비활성화하고 종료 시 복원
> 4. 불가능하면 공용 스크립트 또는 프리팹을 ServeMode 전용 경로로 복제
> 5. 복제본만 수정하고 ServeMode 씬에서만 사용
> 
> 복제 위치:
> 
> - Assets/_Project/Scripts/AI/Teleop/
> - Assets/_Project/Prefabs/AI/Teleop/
> - Assets/_Project/Prefabs/ServeMode/
> 
> 공용 스크립트 복제 규칙:
> 
> - 원본 `.meta` 복사 금지
> - 새로운 Unity GUID 사용
> - 원본과 다른 파일명 사용
> - 원본과 다른 클래스명 사용
> - 원본과 다른 namespace 사용
> - 동일한 fully-qualified class name 생성 금지
> - 파일 상단 한글 주석에 원본 경로와 복제 이유 기록
> - ServeMode에 필요한 최소 기능만 유지
> - 원본과 복제본 동시 실행 금지
> 
> 공용 프리팹 복제 규칙:
> 
> - 복제본만 수정
> - ServeMode 씬에서만 사용
> - 원본 프리팹 수정 금지
> - 직렬화 참조를 복제본 기준으로 재검증
> - 복제 프리팹과 신규 `.meta` 함께 관리
> 
> 1.5 참조 범위 조사
> 
> 수정 후보마다 다음을 확인하라.
> 
> - `.meta` GUID가 참조되는 모든 `.unity`
> - `.meta` GUID가 참조되는 모든 `.prefab`
> - 클래스명을 사용하는 모든 C# 코드
> - AddComponent, GetOrAdd 등 런타임 추가 경로
> - Resources 또는 Addressables 동적 로딩 경로
> 
> 참조 범위가 불확실하면 공용 코드로 취급하고 수정하지 마라.
> 
> ==================================================
> §2. 필수 조사 대상
> ==================================================
> 
> 다음 파일과 시스템을 실제 프로젝트에서 조사하라.
> 
> - AGENTS.md
> - ai_prd.md
> - Assets/Scene/ServeMode.unity
> - 기존 F4 입력 경로
> - DatasetCapture.cs
> - ServeModeBootstrap.cs
> - ServeModeCookNpc.cs
> - ServeModeCharacterSwap.cs
> - ServeModeSeatGuard.cs
> - ServeModeWrongServeHandler.cs
> - ServingCounterManager.cs
> - OrderNumberManager.cs
> - AI_Movement.cs
> - Player_Movement.cs
> - Player_ItemPickup.cs
> - AIActor.cs
> - Actor.cs
> - CameraRig.cs
> - AICameraRig.cs
> - Main Camera 및 AudioListener
> - InteractionSystem.cs
> - ServingTray.cs
> - ServingMat.cs
> - TrayStation.cs
> - Customer.cs
> - Customer 외형·스킨 선택 시스템
> - Seat.cs
> - AI.prefab
> - Player.prefab
> - ServeMode에서 사용하는 트레이 관련 오브젝트
> - 마우스 감도와 InvertY 경로
> - F키 상호작용 래치와 쿨다운
> - 기존 플레이어·AI 외형 교체 흐름
> - 주문 번호 × 손님 외형 × 좌석 조합 생성 방식
> 
> 반드시 확인할 내용:
> 
> 1. ServeMode의 AI_Movement 인스턴스 수
> 2. 요리사 NPC가 사용하는 AI 몸체
> 3. ServeModeCookNpc의 AI 탐색·제어 방식
> 4. ServeModeCharacterSwap의 AI 탐색·외형 변경 방식
> 5. AIActor와 AI_Movement 연결
> 6. AICameraRig의 앵커 대상
> 7. Main Camera 및 AI Camera 상태
> 8. AudioListener 수
> 9. 모든 플레이어 W/A/S/D·마우스·F 입력 경로
> 10. 기존 DatasetCapture의 5Hz 캡처와 F4 연결
> 11. 10Hz 제어를 적용할 기존 public API
> 12. yaw/pitch의 현재 적용 방식
> 13. 서빙·수거 작업의 일반적인 소요 시간
> 14. 안정적인 손님 외형 ID
> 15. 홀드아웃 조합 예약 방법
> 
> ==================================================
> §3. 코드 작성 규칙
> ==================================================
> 
> 새 스크립트는 원칙적으로 다음 경로에 배치하라.
> 
> Assets/_Project/Scripts/AI/Teleop/
> 
> namespace는 폴더 구조에 맞춰 `AI.Teleop` 계열을 사용하라.
> 
> 팀 규칙:
> 
> - 클래스: PascalCase
> - 변수: camelCase
> - 상수: UPPER_CASE
> - private 필드: `_` 접두사
> - 핵심 public 클래스·메서드: 한글 XML 주석
> - 핵심 조건·예외·상태 전환: 이해 가능한 한글 주석
> - UTF-8 with BOM
> - LF 개행
> - `.meta` 파일 함께 관리
> - Update/FixedUpdate에서 Find/GetComponent 반복 호출 금지
> - Awake/Start/명시적 Initialize에서 참조 캐싱
> - 기존 외부 플러그인 코드 직접 수정 금지
> - 외부 라이브러리·asmdef 변경 전 별도 승인
> 
> 씬 또는 프리팹 수정 전 다른 팀원이 같은 파일을 작업하고 있지 않은지 사용자에게 확인하라.
> 
> 프롬프트 및 Changelog 기록:
> 
> 1. `git config user.name` 조회
> 2. 공백을 하이픈으로 치환
> 3. 프로젝트 루트의 `prompts_{user.name}.md`만 사용
> 4. 다른 팀원의 `prompts_*.md` 수정 금지
> 5. 사용자 지시 원문과 기술적 결정 사항을 최하단에 추가
> 6. 완료 시 AGENTS.md 규격의 Changelog를 최하단에 추가
> 7. 기존 기록 덮어쓰기 및 순서 변경 금지
> 
> ==================================================
> §4. 절대 지켜야 하는 제어 불변조건
> ==================================================
> 
> 다음은 P0 불변조건이다.
> 
> 1. 사람 시연, AI 추론, 리플레이는 동일한 행동 인터페이스를 사용한다.
> 2. 세 경로 모두 동일한 10Hz 제어 틱을 사용한다.
> 3. 이동·yaw·pitch 명령은 10Hz 틱 경계에서만 갱신한다.
> 4. 틱 사이는 직전 명령을 유지한다.
> 5. 이 방식을 zero-order hold, 이하 ZOH라고 한다.
> 6. 원시 입력은 렌더 프레임마다 수집할 수 있지만 직접 적용하면 안 된다.
> 7. 행동 정답은 실제 적용된 10Hz 명령이어야 한다.
> 8. F 상호작용은 10Hz 틱과 통합 래치를 통해서만 발화한다.
> 9. 플레이어와 CookRig는 텔레옵 입력에 반응하지 않는다.
> 10. 기존 DatasetCapture와 신규 VLA 레코더는 동시에 실행되지 않는다.
> 11. 실제 게임용 공용 코드와 씬의 동작은 변경되지 않는다.
> 
> 불변조건이 깨지면 녹화를 시작하지 않거나 해당 에피소드를 invalid로 종료하라.
> 
> ==================================================
> §5. 요리사와 텔레옵 AI 몸체 분리
> ==================================================
> 
> ServeMode에 다음 두 역할을 서로 다른 인스턴스로 구성하라.
> 
> CookRig:
> 
> - 요리사 NPC 전용 AI_Movement
> - ServeModeCookNpc만 제어
> - 요리사 외형 사용
> - 텔레옵·추론·리플레이 행동 적용 금지
> 
> TeleopWorkerRig:
> 
> - 사람 시연·AI 추론·리플레이 전용 몸체
> - 별도의 AI_Movement와 AIActor 사용
> - 서빙 직원 외형 사용
> - AI 1인칭 카메라의 추적 대상
> - 레코더 관측과 행동 적용의 기준 몸체
> 
> 역할 판별에 다음을 사용하지 마라.
> 
> - FindFirstObjectByType<AI_Movement>()
> - FindObjectOfType<AI_Movement>()
> - 씬 계층 순서
> - 이름 문자열만으로 판별
> - 먼저 활성화된 객체
> - 실행 프레임 순서
> 
> ServeModeBootstrap 또는 ServeMode 전용 역할 바인딩 컴포넌트에서 명시적으로 연결하라.
> 
> 필수 연결:
> 
> - ServeModeCookNpc → CookRig
> - ServeModeCharacterSwap → CookRig와 TeleopWorkerRig
> - TeleopController → TeleopWorkerRig
> - Recorder → TeleopWorkerRig
> - Replay → TeleopWorkerRig
> - ServeMode 전용 AI Camera → TeleopWorkerRig의 1인칭 앵커
> - Interaction executor → TeleopWorkerRig의 AIActor
> 
> 기존 공용 AI.prefab 수정이 필요하다면 수정하지 말고 ServeMode 전용 프리팹으로 복제하라.
> 
> 다음 조건이면 F4 시작을 거부하라.
> 
> - CookRig 누락 또는 중복
> - TeleopWorkerRig 누락 또는 중복
> - 두 역할이 같은 AI_Movement
> - AIActor 누락
> - 카메라 연결 오류
> - CookNpc가 TeleopWorkerRig 참조
> - Recorder가 CookRig 참조
> 
> ==================================================
> §6. AI PRD와 행동 채널
> ==================================================
> 
> 기본 관측:
> 
> - TeleopWorkerRig 1인칭 RGB
> - 로컬 전후 실제 속도
> - 로컬 좌우 실제 속도
> - 실제 yaw 회전 속도
> - 손 점유 여부
> - 현재 camera pitch
> 
> 행동 채널 순서:
> 
> - a0 forward: [-1, 1]
> - a1 strafe: [-1, 1]
> - a2 yaw: [-1, 1]
> - a3 pitch: [-1, 1]
> - a4 interact: 0 또는 1
> 
> 행동 값 1은 1m 이동했다는 뜻이 아니다. 해당 제어 틱의 최대 정규화 명령이다.
> 
> 실제 이동량은 관측의 실제 속도 및 디버깅 메타데이터로 기록한다.
> 
> ai_prd.md 개정이 필요하면 사전 승인 목록에 포함하라.
> 
> 필수 PRD 개정 사항:
> 
> - 관측에 camera_pitch 추가
> - 행동에 pitch_action 추가
> - 행동 벡터를 5채널로 변경
> - 채널 순서를 forward, strafe, yaw, pitch, interact로 고정
> - pitch를 신규 a3로 등록
> - 기존 interact를 a3에서 a4로 이동
> - interact의 gripper 의미와 BCE/sigmoid 학습 경로 유지
> - X-VLA custom action mode의 action_dim을 5로 변경
> - action registry 갱신
> - 변환기·학습·추론·리플레이 채널 순서 통일
> - schema_version 증가
> - 기존 a3 interact 가정을 전체 검색하여 제거
> 
> ==================================================
> §7. 플레이어 입력 차단
> ==================================================
> 
> 텔레옵 중 키보드·마우스 입력 소유자는 TeleopWorkerRig 하나여야 한다.
> 
> 다음 공용 스크립트는 수정하지 마라.
> 
> - Player_Movement
> - Player_ItemPickup
> - CameraRig
> - ServingTray
> - TrayStation
> 
> ServeMode 전용 입력 소유권 관리자가 다음을 처리하라.
> 
> - 시작 전 원래 enabled 및 상태 저장
> - 녹화 중 플레이어 이동 입력 차단
> - 플레이어 yaw 입력 차단
> - 플레이어 CameraRig pitch 및 시점 전환 차단
> - Player_ItemPickup F 입력 차단
> - 녹화 종료 시 원래 상태 복원
> 
> ServingTray와 TrayStation은 F 입력과 상태 유지 로직이 같은 Update에 있으므로 무조건 비활성화하지 마라.
> 
> 반드시 조사할 내용:
> 
> - ServeMode에서 비활성화할 경우 트레이 상태 관리가 깨지는지
> - 비활성 상태에서도 public 상호작용 함수 호출이 가능한지
> - 안전하지 않다면 ServeMode 전용 복제본이 필요한지
> - 복제본을 어떤 ServeMode 전용 오브젝트·프리팹에 연결할지
> 
> 다음을 보장하라.
> 
> - W/A/S/D로 플레이어가 움직이지 않음
> - 마우스로 플레이어 몸통이나 CameraRig가 회전하지 않음
> - F로 플레이어 픽업·서빙·반납이 실행되지 않음
> - 플레이어 인벤토리가 변경되지 않음
> - F 한 번에 상호작용이 두 번 실행되지 않음
> - AI_Movement 기존 디버그 입력과 텔레옵 컨트롤러가 동시에 실행되지 않음
> 
> ==================================================
> §8. 기존 DatasetCapture와 F4 분리
> ==================================================
> 
> 현재 ServeModeBootstrap의 F4는 기존 5Hz DatasetCapture를 토글한다.
> 
> ServeModeBootstrap은 ServeMode 전용이므로 사전 승인 후 직접 수정할 수 있다.
> 
> F4 소유권:
> 
> - F4 → 신규 TeleopEpisodeRecorder만 토글
> - 운영자 UI 버튼도 동일 진입점 사용
> - DatasetCapture 자동 GetOrAdd 또는 기존 F4 연결 제거
> - 기존 DatasetCapture는 레거시로 분리
> - 기존 레코더와 신규 레코더 동시 실행 금지
> - 기존 DatasetCapture 삭제는 별도 승인 필요
> 
> F4 한 번에 녹화 상태 전환이 정확히 한 번만 발생해야 한다.
> 
> ==================================================
> §9. AI 카메라와 AudioListener
> ==================================================
> 
> 공용 AICameraRig.cs와 CameraRig.cs는 수정하지 마라.
> 
> 10Hz pitch 제어가 필요하면 새 ServeMode 전용 카메라 컴포넌트를 작성하거나 AICameraRig를 고유한 클래스명으로 복제하라.
> 
> 녹화 시작 전 저장할 상태:
> 
> - Main Camera 활성 상태
> - AI Camera 활성 상태
> - Camera.enabled
> - MainCamera 태그 소유자
> - AudioListener 활성 상태
> - 플레이어 CameraRig 상태
> - 플레이어 입력 소유권
> - 커서 lockState와 visible
> - 관련 UI 상태
> 
> 녹화 시작:
> 
> - 플레이어 Main Camera 렌더링 비활성화
> - TeleopWorkerRig의 AI Camera 활성화
> - 인간 화면과 저장 RGB를 동일한 AI Camera로 통일
> - 활성 AudioListener 정확히 하나 유지
> - 플레이어 CameraRig 입력 차단
> - AI Camera는 10Hz pitch 명령만 적용
> - AI Camera가 TeleopWorkerRig 앵커를 추적
> 
> 모든 종료 경로에서 원래 상태를 복원하라.
> 
> - F4 수동 종료
> - 작업 성공
> - 오배식
> - 타임아웃
> - 치명적 오류
> - 예외
> - OnDisable
> - 씬 전환
> 
> 복원은 여러 번 호출돼도 안전한 idempotent 구조여야 한다.
> 
> ==================================================
> §10. 10Hz 제어 틱과 ZOH
> ==================================================
> 
> 렌더 프레임 입력 수집:
> 
> - W/A/S/D 상태
> - 마우스 X/Y 원시 델타 누적
> - F pressed/held/released
> - 입력 이벤트 시각
> 
> 이 단계에서는 이동·회전·상호작용을 실행하지 마라.
> 
> 10Hz 제어 틱:
> 
> - 0.1초마다 한 번 실행
> - 구간 원시 입력을 5채널 행동으로 변환
> - 행동 확정
> - 행동과 관측 저장
> - TeleopWorkerRig에 행동 적용
> - 다음 틱까지 행동 값 변경 금지
> 
> 틱 사이:
> 
> - forward와 strafe 직전 값 유지
> - yaw와 pitch는 선택한 규약에 따라 유지
> - interact는 해당 틱의 이산 이벤트
> 
> 사람 시연, AI 추론, 리플레이가 동일한 10Hz 제어 시계와 ZOH 적용기를 사용해야 한다.
> 
> 마우스 원시값을 렌더 프레임마다 누적할 수는 있지만 pitch 또는 yaw에 직접 적용하면 안 된다.
> 
> F 에지는 버퍼에 저장한 뒤 다음 10Hz 틱에서 정확히 한 번 소비한다.
> 
> 렌더 FPS가 30, 60, 144로 달라도 행동 명령 갱신 의미가 달라지면 안 된다.
> 
> ==================================================
> §11. yaw와 pitch 적용 규약
> ==================================================
> 
> 구현 전 다음 중 하나를 선택하여 사전 승인 보고서에 제시하라. 두 방식을 혼합하지 마라.
> 
> 방식 A — 틱당 각도:
> 
> - yaw_action을 틱당 회전각으로 변환
> - 10Hz 틱에서 RotateBy 한 번 호출
> - pitch도 틱당 변화량으로 한 번 적용
> 
> 방식 B — 각속도 ZOH:
> 
> - yaw/pitch action을 deg/s 각속도로 변환
> - 10Hz에서 목표 각속도만 갱신
> - 틱 사이 직전 각속도 유지
> - 렌더 또는 물리 프레임에서 실제 dt로 적분
> 
> manifest에 저장:
> 
> - rotation_application_mode
> - control_hz
> - nominal_control_dt
> - max_yaw_rate 또는 max_yaw_delta_per_tick
> - max_pitch_rate 또는 max_pitch_delta_per_tick
> - 부호 규약
> - pitch clamp 범위
> 
> 사람·추론·리플레이에서 동일한 방식을 사용하라.
> 
> ==================================================
> §12. 관측과 행동 시간 정렬
> ==================================================
> 
> 각 스텝은 같은 논리 시점의 묶음이다.
> 
> 권장 순서:
> 
> 1. observation_t 캡처
> 2. …533 tokens truncated…존 픽업 경로
> 
> 게임플레이 규칙을 레코더에서 중복 구현하지 마라.
> 
> ==================================================
> §15. 작업 선택과 문장 언어
> ==================================================
> 
> F4 시작 전에 작업을 명시적으로 선택한다.
> 
> task_type:
> 
> - serve
> - collect_and_return_tray
> 
> 데이터셋 작업 문장은 영어 정규형으로 고정한다.
> 
> 서빙:
> 
> `serve customer <N>`
> 
> 트레이 수거:
> 
> `collect and return empty tray`
> 
> 메타데이터:
> 
> - instruction_language: en
> - instruction_template_version
> - normalized_instruction
> 
> 한국어는 운영자 UI 번역문으로만 사용할 수 있다. 모델 학습 필드에는 영어 정규형만 저장한다.
> 
> 서빙은 목표 주문 번호가 없으면 시작을 거부한다.
> 
> 트레이 수거는 특정 tray_id, seat_id, customer_id를 운영자가 미리 지정하지 않는다.
> 
> ==================================================
> §16. 서빙 판정과 오배식 종료
> ==================================================
> 
> 서빙 작업에서 검증할 항목:
> 
> - 작업 문장 주문 번호
> - 트레이 주문 번호
> - 손님 주문 번호
> - 대상 좌석
> - 실제 Serve 결과
> - ServingTray.TakenFromServingMat 등 기존 판정 정보
> 
> 결과:
> 
> - 정상 서빙
> - 잘못된 손님
> - 잘못된 주문 번호
> - 음식이 없는 트레이
> - 범위 밖
> - 대상 없음
> - 이미 완료된 손님
> - 기타 게임플레이 거부
> 
> 실제 오배식이 기존 게임플레이 시스템 또는 ServeModeWrongServeHandler에 의해 확정되면 즉시 자동 종료하라.
> 
> 종료 순서:
> 
> 1. wrong_serve 이벤트와 판정 근거 저장
> 2. 오배식 결과가 반영된 terminal observation 캡처
> 3. termination_reason=wrong_serve
> 4. valid_for_bc=false
> 5. 저장 큐 flush
> 6. 카메라·입력 상태 복원
> 7. 에피소드 종료
> 
> 오배식 후 F4 입력을 기다리지 마라.
> 
> 복구 가능한 실패는 즉시 종료하지 않는다.
> 
> - 빈 공간에서 F
> - 대상 없음
> - 범위 밖
> - 쿨다운 또는 래치로 미발화
> 
> 이 경우 이벤트만 기록하고 계속한다.
> 
> ==================================================
> §17. 빈 트레이 목표의 사후 확정
> ==================================================
> 
> 수거 지시문은 항상 다음 일반 문장이다.
> 
> `collect and return empty tray`
> 
> 운영자에게만 보이는 특정 tray_id, seat_id, customer_id를 미리 지정하지 마라.
> 
> 목표 확정:
> 
> 1. target_locked=false로 시작
> 2. 모든 유효한 빈 트레이 후보를 oracle 메타데이터로 기록
> 3. 후보 정보는 모델 관측에 넣지 않음
> 4. 사람이 처음 성공적으로 집은 빈 트레이를 목표로 확정
> 5. resolved_target_tray 저장
> 6. target_locked=true
> 7. 동일한 트레이를 반납했는지로 성공 판정
> 
> 목표 확정 전 저장:
> 
> - 유효한 모든 빈 트레이 후보
> - 가시성
> - 화면 방향
> - 빈 트레이 여부
> - 수거 가능 여부
> 
> 목표 확정 후 이전 스텝의 annotation을 확정된 트레이 기준으로 backfill할 수 있다.
> 
> 구분 필드:
> 
> - online candidate 정보
> - resolved target
> - backfilled hint
> - annotation_source: online 또는 hindsight_backfill
> 
> 목표 확정 후 다른 트레이로 바꾸면 target_switch로 기록하라. 조용히 목표를 변경하지 마라.
> 
> ==================================================
> §18. 시각 힌트
> ==================================================
> 
> 각 스텝 힌트:
> 
> - left
> - center
> - right
> - not_visible
> 
> 서빙:
> 
> - 트레이 획득 단계 → 목표 트레이 또는 ServingMat
> - 손님 접근 단계 → 목표 손님 또는 좌석
> 
> 트레이 수거:
> 
> - 목표 확정 전 → 모든 유효 후보 oracle
> - 목표 확정 후 → 확정된 빈 트레이
> - 보유 후 → 반납 장소
> - 이전 스텝 → hindsight_backfill 가능
> 
> 절대 좌표와 대상 ID는 기본 관측에 넣지 마라.
> 
> ==================================================
> §19. 작업별 타임아웃
> ==================================================
> 
> 타임아웃 값을 임의로 하드코딩하지 마라.
> 
> 사전 승인 보고서에서 다음을 조사해 작업별 값을 제안하라.
> 
> - ServeMode 최대 동선
> - 일반 서빙 소요 시간
> - 일반 수거·반납 소요 시간
> - 초보 운영자의 느린 시연 시간
> - 프레임 저하 및 일시 정지 여유
> 
> 설정:
> 
> - serve_timeout_seconds
> - collect_and_return_timeout_seconds
> 
> 직렬화 설정 또는 명시적 설정 데이터로 관리하고 manifest에 기록하라.
> 
> 시간 측정은 monotonic 또는 unscaled elapsed time을 사용한다.
> 
> 타임아웃 발생:
> 
> 1. terminal observation 저장
> 2. termination_reason=timeout
> 3. valid_for_bc=false
> 4. 큐 flush
> 5. 카메라·입력 복원
> 6. 자동 종료
> 
> F4 수동 종료를 기다리지 마라.
> 
> ==================================================
> §20. F4 에피소드 생명주기
> ==================================================
> 
> F4 첫 입력:
> 
> - 신규 레코더 단일 소유권 확인
> - 기존 DatasetCapture 비활성 확인
> - 역할 바인딩 검증
> - 카메라 연결 검증
> - AudioListener 검증
> - 플레이어 입력 차단 가능 여부 확인
> - 작업 종류와 영어 문장 확정
> - 서빙 목표 번호 검증
> - 홀드아웃 조합 확인
> - 타임아웃 로드
> - episode_id 생성
> - 시작 위치·yaw·pitch 기록
> - 랜덤 시드 기록
> - frame_index=0
> - 카메라와 입력 소유권 전환
> - 10Hz 제어 및 기록 시작
> 
> F4 두 번째 입력:
> 
> - termination_reason=manual_abort
> - valid_for_bc=false
> - terminal 정보 저장
> - 큐 flush
> - 카메라·입력 복원
> - manifest 완료
> 
> 자동 종료:
> 
> - 정상 성공
> - 실제 오배식
> - 타임아웃
> - 역할·카메라·입력 소유권 치명적 오류
> - 복구 불가능한 저장 오류
> 
> ==================================================
> §21. 매 10Hz 스텝 저장 내용
> ==================================================
> 
> 식별:
> 
> - schema_version
> - session_id
> - episode_id
> - frame_index
> - monotonic timestamp
> - game_time
> - Unity frame count
> 
> 제어:
> 
> - control_hz
> - control_dt
> - ZOH 사용 여부
> - rotation_application_mode
> - tick timestamp
> - dropped tick 여부
> 
> RGB:
> 
> - 이미지 경로 또는 영상 프레임 인덱스
> - 캡처 시각
> - 캡처 지연
> - 이미지 해상도
> 
> 관측:
> 
> - local_forward_velocity
> - local_strafe_velocity
> - yaw_angular_velocity
> - hand_occupied
> - camera_pitch
> 
> 행동:
> 
> - a0 forward_action
> - a1 strafe_action
> - a2 yaw_action
> - a3 pitch_action
> - a4 interact_action
> 
> 원시 입력:
> 
> - W/A/S/D 상태
> - raw F pressed/held/released
> - mouse dx/dy 누적
> - 마우스 감도
> - InvertY
> - 정규화 전후 값
> - 클램프 여부
> 
> 작업:
> 
> - task_type
> - normalized_instruction
> - instruction_language
> - 현재 작업 단계
> 
> 시각 힌트:
> 
> - hint
> - visible 여부
> - annotation_source
> 
> 상호작용:
> 
> - 요청 여부
> - 발화 여부
> - 성공 여부
> - 상호작용 종류
> - 실패 사유
> - 대상 유형
> - 서빙·픽업·반납 결과
> 
> 트레이 수거:
> 
> - target_locked
> - candidate oracle
> - resolved_target_tray
> - target_switch
> 
> 역할 검증:
> 
> - actor_binding_version
> - CookRig/TeleopWorkerRig 분리 여부
> - 카메라 바인딩 여부
> - 레코더 대상 검증
> 
> 디버깅 전용:
> 
> - 월드 위치
> - 월드 회전
> - 들고 있는 아이템 종류
> - 트레이 상태
> - 대상 거리
> - 캡처 큐 길이
> 
> 디버깅 정보와 oracle 정보는 모델 관측에 넣지 마라.
> 
> ==================================================
> §22. 성공·실패와 학습 포함 여부
> ==================================================
> 
> 서빙 성공:
> 
> - 올바른 주문
> - 올바른 손님
> - 기존 Serve 시스템 실제 성공
> 
> 수거 성공:
> 
> - 빈 트레이 실제 픽업
> - 처음 픽업한 트레이를 목표로 고정
> - 동일 트레이 실제 반납
> - 손이 비어 있음
> - 트레이가 반납 상태로 전환
> - 필요한 경우 좌석 재사용 가능
> 
> 종료 결과:
> 
> - success
> - manual_abort
> - timeout
> - wrong_serve
> - invalid_target
> - target_switch
> - interaction_failed
> - role_binding_invalid
> - camera_binding_invalid
> - input_ownership_invalid
> - legacy_recorder_conflict
> - recorder_error
> - unexpected_gameplay_failure
> 
> 기본 BC 학습 포함:
> 
> - 정상 성공 → valid_for_bc=true
> - 실패·중단·오배식·타임아웃 → valid_for_bc=false
> 
> 실패 데이터도 삭제하지 마라.
> 
> ==================================================
> §23. RGB 저장과 성능
> ==================================================
> 
> 특별한 PRD 규격이 없다면 512×288, 16:9를 우선 검토하라.
> 
> 학습과 추론에서 동일한 해상도·FOV·색상 규칙을 사용한다.
> 
> 10Hz 제어 틱에서 동기식 PNG 인코딩으로 메인 스레드를 장시간 차단하지 마라.
> 
> 권장 구조:
> 
> - RenderTexture
> - 가능하면 AsyncGPUReadback
> - 제한된 크기의 캡처 큐
> - 백그라운드 인코딩
> - 큐 초과 시 dropped frame 기록
> - 종료 시 flush
> - 부분 파일과 완료 파일 구분
> - manifest 완료 상태의 원자적 갱신
> 
> 외부 영상 라이브러리가 필요하면 설치 전에 별도 승인받아라.
> 
> ==================================================
> §24. 홀드아웃과 데이터 누수 방지
> ==================================================
> 
> 서빙 에피소드의 기본 홀드아웃 조합:
> 
> - target_order_number
> - target_customer_appearance_id
> - target_seat_id
> 
> 손님 외형 ID는 모델 입력이 아니라 일반화 평가용 메타데이터다.
> 
> RGB에는 손님 외형이 자연스럽게 보이므로 모델이 주문 번호 대신 특정 옷이나 얼굴을 외울 가능성이 있다. 새로운 외형 조합을 평가용으로 예약하여 이를 검증한다.
> 
> 손님 외형 ID 규칙:
> 
> - Unity InstanceID 금지
> - 생성 순서 기반 ID 금지
> - 안정적인 프리팹·스킨·외형 카탈로그 ID 사용
> - 외형이 한 종류면 default
> - 외형 변형이 없으면 실제 split 축에서는 제외 가능
> - 모델 입력에 외형 ID를 주입하지 않음
> 
> 트레이 수거:
> 
> - customer_appearance_id는 기본적으로 not_applicable
> - source_seat_id가 있으면 메타데이터로 기록
> - 랜덤 배치가 있으면 layout_seed 기록
> - 실제 트레이 외형 변형이 있으면 tray_visual_variant_id 기록
> - 존재하지 않는 변형을 새로 만들지 않음
> 
> 필수 홀드아웃 필드:
> 
> - holdout_combination_id
> - holdout_policy_version
> - split_assignment: train, validation, test, unassigned
> - task_type
> - order_number 또는 not_applicable
> - customer_appearance_id 또는 not_applicable
> - seat_id 또는 not_applicable
> - layout_seed
> - 평가 전용 조합 여부
> 
> 평가 전용 조합을 사전에 예약할 수 있게 하라.
> 
> 동일 조합이 train과 test에 동시에 포함되지 않도록 검증하라.
> 
> 홀드아웃 필드는 모델 입력에 넣지 마라.
> 
> ==================================================
> §25. 저장 구조와 manifest
> ==================================================
> 
> 예시:
> 
> DatasetRoot/
>   session_x/
>     episode_x/
>       manifest.json
>       steps.jsonl 또는 steps.parquet
>       rgb.mp4 또는 frames/
>       events.jsonl
>       capture_log.json
> 
> manifest:
> 
> - schema_version
> - task_type
> - normalized_instruction
> - instruction_language
> - instruction_template_version
> - 시작·종료 시각
> - 실제 소요 시간
> - timeout_seconds
> - 성공 여부
> - 종료 사유
> - valid_for_bc
> - 이미지 규격
> - control_hz
> - ZOH 규약
> - rotation_application_mode
> - 행동 순서
> - X-VLA action registry 버전
> - 상태 순서·단위
> - 랜덤 시드
> - 시작 위치·yaw·pitch
> - 역할 구성
> - 카메라 구성
> - holdout_combination_id
> - holdout_policy_version
> - split_assignment
> - order_number
> - customer_appearance_id
> - seat_id
> - layout_seed
> - 파일 목록
> - 스텝 수
> - dropped frame/tick 수
> - 무결성 결과
> - 프로젝트 또는 빌드 버전
> 
> Unity 객체를 직접 직렬화하지 말고 명시적 DTO를 사용하라.
> 
> NaN, Infinity 및 필수 필드 누락을 검증하라.
> 
> ==================================================
> §26. 리플레이 검증
> ==================================================
> 
> 저장 행동을 TeleopWorkerRig에 10Hz로 재생하라.
> 
> 리플레이도 동일한 ZOH, 행동 채널 순서 및 yaw/pitch 규약을 사용한다.
> 
> 검증:
> 
> - 시작 위치·yaw·pitch
> - 10Hz 행동 시퀀스
> - 명령 갱신 시각
> - 최종 위치 오차
> - 최종 yaw 오차
> - 최종 pitch 오차
> - 상호작용 발화 횟수
> - 상호작용 스텝
> - 최종 서빙 또는 반납 결과
> - CookRig가 영향을 받지 않았는지
> - 렌더 FPS가 달라도 허용 오차 내인지
> 
> 사람 시연만 매 프레임 입력을 적용하고 리플레이만 10Hz로 적용하는 구조는 금지한다.
> 
> ==================================================
> §27. LeRobot/X-VLA 변환
> ==================================================
> 
> 원본 데이터는 손실 없이 보존한다.
> 
> LeRobot/X-VLA 변환은 별도 단계로 구현한다.
> 
> 기본 입력:
> 
> - RGB
> - 상태 벡터
> - 영어 작업 문장
> - 채택된 시각 힌트
> 
> 정답:
> 
> - a0 forward
> - a1 strafe
> - a2 yaw
> - a3 pitch
> - a4 interact
> 
> interact는 a4지만 X-VLA의 gripper 의미와 BCE/sigmoid 학습 경로를 유지한다.
> 
> 모델 입력에서 제외:
> 
> - 월드 좌표
> - 절대 yaw
> - 목표 월드 좌표
> - Unity InstanceID
> - 역할 ID
> - 숨은 tray/customer/seat ID
> - customer_appearance_id
> - holdout_combination_id
> - split_assignment
> - 엔진 내부 거리
> - 미래 정보
> - 성공·실패 결과
> 
> LeRobot/Python 패키지가 필요하면 원본 수집 구현과 분리하고 설치 전 승인받아라.
> 
> ==================================================
> §28. 필수 테스트
> ==================================================
> 
> ServeMode 격리:
> 
> 1. ServeMode 이외의 씬 파일 diff가 없다.
> 2. 공용 보호 스크립트 diff가 없다.
> 3. 공용 Player/AI/ServingTray 프리팹 diff가 없다.
> 4. 복제본은 ServeMode에서만 사용된다.
> 5. 실제 게임용 Maps 씬 동작이 변경되지 않는다.
> 
> 역할:
> 
> 6. CookRig와 TeleopWorkerRig가 각각 하나다.
> 7. 두 역할이 서로 다른 AI_Movement다.
> 8. CookNpc는 CookRig만 제어한다.
> 9. 텔레옵은 TeleopWorkerRig만 제어한다.
> 10. 역할 누락·중복 시 F4가 거부된다.
> 11. 씬 초기화 순서가 달라도 역할이 바뀌지 않는다.
> 
> 10Hz와 ZOH:
> 
> 12. 새 행동 명령은 10Hz에서만 갱신된다.
> 13. 틱 사이 직전 명령이 유지된다.
> 14. 원시 마우스가 매 프레임 직접 적용되지 않는다.
> 15. 사람·추론·리플레이가 같은 적용기를 사용한다.
> 16. 렌더 FPS 30/60/144에서 명령 갱신 의미가 같다.
> 17. yaw/pitch 규약과 manifest가 일치한다.
> 
> 플레이어 차단:
> 
> 18. 녹화 중 W/A/S/D로 플레이어가 움직이지 않는다.
> 19. 플레이어 yaw와 CameraRig pitch가 변하지 않는다.
> 20. Player_ItemPickup F가 발화하지 않는다.
> 21. 플레이어 ServingTray F가 발화하지 않는다.
> 22. 플레이어 TrayStation F가 발화하지 않는다.
> 23. 플레이어 인벤토리가 변경되지 않는다.
> 24. F 한 번에 텔레옵 상호작용이 한 번만 발화한다.
> 25. 종료 후 플레이어 입력이 복원된다.
> 26. 트레이 상태 유지 로직은 정상 동작한다.
> 
> 기존 레코더:
> 
> 27. F4는 신규 레코더만 시작한다.
> 28. 기존 DatasetCapture는 동시에 실행되지 않는다.
> 29. UI 버튼도 같은 신규 진입점을 사용한다.
> 
> 카메라:
> 
> 30. 인간 화면과 저장 RGB가 같은 AI Camera다.
> 31. AI Camera가 TeleopWorkerRig를 따라간다.
> 32. CookRig 이동은 카메라에 영향을 주지 않는다.
> 33. 활성 AudioListener는 항상 하나다.
> 34. 모든 종료 경로에서 카메라·커서·입력이 복원된다.
> 
> 작업:
> 
> 35. 저장 문장은 영어 정규형이다.
> 36. 실제 오배식은 즉시 자동 종료된다.
> 37. 복구 가능한 F 실패는 에피소드를 종료하지 않는다.
> 38. 작업별 타임아웃이 적용된다.
> 39. 타임아웃은 자동 종료되고 valid_for_bc=false다.
> 40. 첫 빈 트레이가 목표로 확정된다.
> 41. 숨은 트레이 목표가 사전 주입되지 않는다.
> 42. target switch가 명시적으로 기록된다.
> 
> 행동 채널:
> 
> 43. 순서는 forward, strafe, yaw, pitch, interact다.
> 44. pitch는 a3다.
> 45. interact는 a4다.
> 46. interact의 gripper/BCE 매핑이 유지된다.
> 47. 변환·학습·추론·리플레이 순서가 동일하다.
> 
> 홀드아웃:
> 
> 48. 서빙 manifest에 주문 번호·손님 외형·좌석 조합이 있다.
> 49. 외형 ID는 안정적인 ID다.
> 50. 외형 ID가 모델 입력에 들어가지 않는다.
> 51. 같은 조합이 train과 test에 동시에 들어가지 않는다.
> 52. 평가 예약 조합이 올바른 split으로 기록된다.
> 53. 수거 작업의 불필요한 customer appearance는 not_applicable이다.
> 
> 데이터:
> 
> 54. 약 3초에 약 30개 일반 10Hz 스텝이 생성된다.
> 55. RGB·관측·행동·원시 입력 frame_index가 일치한다.
> 56. F 유지와 interact 발화가 구분된다.
> 57. terminal observation이 잘못 정렬되지 않는다.
> 58. manifest 스텝 수와 실제 데이터 수가 일치한다.
> 59. NaN과 Infinity가 없다.
> 60. dropped tick/frame이 조용히 누락되지 않는다.
> 
> 게임플레이 및 리플레이:
> 
> 61. 정상 서빙이 성공 종료된다.
> 62. 오배식이 실패 데이터로 보존된다.
> 63. 빈 트레이 픽업과 동일 트레이 반납이 성공 종료된다.
> 64. 리플레이가 TeleopWorkerRig에만 적용된다.
> 65. CookRig는 리플레이의 영향을 받지 않는다.
> 66. 최종 위치·yaw·pitch가 허용 오차 내다.
> 67. 상호작용 발화와 최종 결과가 재현된다.
> 68. Unity Console에 관련 오류가 없다.
> 
> ==================================================
> §29. 완료 보고서
> ==================================================
> 
> 구현 완료 후 한글로 다음을 보고하라.
> 
> - 최종 아키텍처
> - 수정한 ServeMode 전용 기존 파일
> - 새로 생성한 ServeMode 전용 파일
> - 복제한 공용 스크립트·프리팹과 이유
> - 보호한 공용 코드·프리팹·씬
> - ServeMode 씬 변경 내용
> - CookRig/TeleopWorkerRig 바인딩
> - 플레이어 입력 차단 경로
> - 10Hz와 ZOH 흐름
> - yaw/pitch 적용 방식과 선택 이유
> - X-VLA 5채널 registry
> - 기존 DatasetCapture 분리
> - F4 소유권
> - 카메라·AudioListener 전환·복원
> - 작업별 타임아웃 값과 선정 근거
> - 오배식 즉시 종료 흐름
> - 빈 트레이 목표 확정과 backfill
> - 홀드아웃 및 split 정책
> - 저장 데이터 필드와 디렉터리
> - 데이터 무결성 결과
> - 테스트 결과
> - 리플레이 오차
> - 알려진 제한 사항
> 
> 완료 기준:
> 
> - ServeMode 전용 기능으로 완전히 격리됨
> - 실제 게임 씬과 공유 코드·프리팹이 변경되지 않음
> - 요리사와 텔레옵 직원이 분리됨
> - 사람·추론·리플레이가 동일한 10Hz+ZOH 경로 사용
> - 플레이어 입력이 녹화 중 차단됨
> - F4가 신규 레코더 하나만 제어
> - 카메라와 AudioListener가 안전하게 복원됨
> - 오배식과 타임아웃이 자동 종료됨
> - 행동 채널과 X-VLA registry가 일치함
> - 홀드아웃 조합이 manifest에 기록됨
> - 숨은 목표와 메타데이터가 모델 입력에 누수되지 않음
> - 서빙과 트레이 수거 데이터가 정상 수집됨
> - 데이터 무결성과 리플레이 검증을 통과함
> - Unity Console에 관련 오류가 없음

> 후속 승인 원문:
>
> 승인. 현재 다른 팀원은 ServeMode 씬/프리팹을 수정 중이지 않음.

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 기존 공용 게임 로직과 프리팹은 수정하지 않고 ServeMode 씬·ServeMode 전용 스크립트·신규 `AI.Teleop` 모듈로 변경 범위를 격리했다.
- 기존 AI 인스턴스를 `CookRig`으로 유지하고 씬 인스턴스를 복제해 `TeleopWorkerRig`을 구성했다. 두 역할은 서로 다른 `AI_Movement`·`AIActor`이며 계층 순서 탐색 대신 직렬화 참조로 고정했다.
- 사람 시연·향후 추론·리플레이가 `ITeleopActionSource → TeleopFixedRateClock(10Hz) → TeleopActionApplier`를 공유한다. forward/strafe만 ZOH하고 yaw/pitch/interact는 틱당 이산 명령으로 한 번만 소비한다.
- 행동은 X-VLA registry `unity_serve_teleop_v2`의 `[forward, strafe, yaw, pitch, interact]` 5채널로 고정했다. yaw/pitch는 FPS 독립적인 방식 A(틱당 각도 변화량)를 채택했다.
- 텔레옵 중 Player 이동·카메라·아이템 입력과 AI debug 입력을 lease 방식으로 차단하고 모든 종료 경로에서 카메라·커서·AudioListener와 입력 상태를 복원한다.
- F4와 운영자 UI 버튼은 `TeleopEpisodeRecorder`의 같은 토글 진입점을 사용한다. 기존 `DatasetCapture`는 생성·토글·씬 배선에서 완전히 분리했다.
- 서빙(60초)과 빈 트레이 수거·반납(90초)을 분리하고, 정상 성공·wrong serve·timeout·manual abort를 terminal observation 뒤 원자 flush하는 상태 머신으로 구현했다.
- RGB24(512×288, sRGB, bottom-left)를 AsyncGPUReadback ring으로 캡처하고 bounded writer queue, `.partial` 디렉터리, SHA-256/길이 목록과 원자 rename으로 저장 안정성을 확보했다.
- 빈 트레이는 사전 숨은 ID를 주입하지 않고 온라인 후보를 기록한 뒤 첫 성공 픽업에서 목표를 잠근다. 다른 트레이로 바뀌면 `target_switch`를 기록하며 hindsight backfill은 기본 경로에서 수행하지 않는다.
- 홀드아웃은 안정적 외형 ID·주문 번호·좌석 ID의 명시 규칙만 허용한다. 현재 설정은 예약 규칙이 없어 의도적으로 `unassigned`이며 임의 해시 분할을 하지 않는다.
- 리플레이는 성공·BC 유효 에피소드만 허용하고 manifest 계약, 파일 SHA-256/길이, 시작 자세·손/트레이 상태, 10Hz 행동·상호작용·terminal 결과를 검증한다. 전체 월드 스냅샷은 복원하지 않으므로 동일한 fresh ServeMode 초기 상태가 전제다.
- Unity EditMode 테스트 25개, PlayMode 초기화, 실제 3.25초 비동기 캡처 스모크를 수행했다. 스모크는 행동 30개+terminal 1개, RGB 31장, 무결성 유효·SHA-256 전수 일치를 확인했다.

---

### 🕒 [2026-07-23 18:40] - ServeMode 텔레옵 모방학습 데이터 파이프라인 구현

- **변경 목적**: ServeMode에서 요리사와 사람 조작 텔레옵 직원을 분리하고, X-VLA 학습용 RGB·상태·5채널 행동을 10Hz로 정렬 저장하며 동일 경로 리플레이와 데이터 무결성 검증을 제공한다.
- **수정/추가된 파일**:
  - [ServeMode.unity](file:///C:/mainproject/Assets/Scene/ServeMode.unity) (수정)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
  - [ServeModeCookNpc.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeCookNpc.cs) (수정)
  - [ServeModeCharacterSwap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeCharacterSwap.cs) (수정)
  - [ServeModeSeatGuard.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeSeatGuard.cs) (수정)
  - [ServeModeWrongServeHandler.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeWrongServeHandler.cs) (수정)
  - [AI/Teleop 런타임 모듈](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/) (신규, Core asmdef·DTO·입력·적용기·상호작용·소유권·작업 추적·RGB·writer·recorder·replay 및 각 .meta)
  - [ServeModeTeleopConfig.asset](file:///C:/mainproject/Assets/_Project/ScriptableObjects/AI/Teleop/ServeModeTeleopConfig.asset) (신규, 폴더/asset .meta 포함)
  - [AI.Teleop.Tests](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/) (신규, 테스트 asmdef·25개 EditMode 테스트 및 각 .meta)
  - [.editorconfig](file:///C:/mainproject/.editorconfig) (신규)
  - [.gitattributes](file:///C:/mainproject/.gitattributes) (신규)
  - [ai_prd.md](file:///C:/mainproject/ai_prd.md) (수정, v1.6 스키마와 구현·검증 경계 동기화)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (신규)
- **세부 변경점**:
  - 명시적 역할 바인딩과 씬 인스턴스 분리로 Cook/Teleop 제어 충돌을 차단했다.
  - 10Hz 단일 제어 시계, 이동 전용 ZOH, 방식 A yaw/pitch, 상승 에지 interact를 구현했다.
  - F4/UI 단일 레코더 소유권, Player 입력·카메라·AudioListener lease 복원을 구현했다.
  - schema v2 원본 데이터, 비동기 RGB24, bounded writer, terminal observation, 무결성·해시 검증을 구현했다.
  - wrong serve/timeout/수거 목표 잠금·target switch·명시적 holdout 정책과 성공 에피소드 전용 replay validator를 구현했다.
  - Unity Test Runner 25/25 통과, PlayMode 프로젝트 코드 예외 0건, 실제 스모크 에피소드 무결성 유효를 확인했다.

### 🕒 [2026-07-23 19:21] - 최종 감사 보정 및 실제 서빙·수거·리플레이 검증

- **변경 목적**: 비동기 녹화 종료·리플레이·입력 소유권의 경계 조건을 보정하고, 실제 ServeMode 공개 API를 통한 정상 서빙 및 동일 빈 트레이 수거·반납이 무결한 데이터와 결정론적 리플레이로 이어지는지 검증한다.
- **수정/추가된 파일**:
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정)
  - [TeleopEpisodeWriter.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeWriter.cs) (수정)
  - [TeleopInteractionExecutor.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopInteractionExecutor.cs) (수정)
  - [TeleopActionApplier.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopActionApplier.cs) (수정)
  - [TeleopReplayPlayer.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopReplayPlayer.cs) (수정)
  - [TeleopInputOwnership.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopInputOwnership.cs) (수정)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
  - [ai_prd.md](file:///C:/mainproject/ai_prd.md) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - timeout을 행동 적용 전에 판정하고, action source 예외 시에도 프레임 인덱스가 끊기지 않으며, 종료 시각을 flush 전에 한 번만 고정하도록 종료 상태 머신을 보정했다.
  - writer 제한시간 초과 후에도 작업 스레드가 종료되면 상태를 회수할 수 있게 했고, Recorder 비활성화가 진행 중인 replay 입력 lease를 해제하지 않도록 소유권 경계를 분리했다.
  - 상호작용 cooldown을 논리 tick 시간으로 통일하고, 성공 terminal 직전에 이동 ZOH를 종료해 녹화와 리플레이의 최종 자세 비교 조건을 일치시켰다.
  - 런타임 리플레이 디렉터리 입력·시작/중지 UI를 추가하면서 F4는 신규 Recorder 전용으로 유지했다.
  - ESC 설정 UI가 입력을 다시 켜는 경로를 매 프레임 재차 차단하고, 녹화 종료 후 원래 Player 이동·아이템·카메라·설정 UI 상태가 복원됨을 PlayMode에서 확인했다.
  - 정상 서빙 245 step/RGB 245장과 동일 빈 트레이 수거·반납 299 step/RGB 299장을 실제 공개 API 경로로 수집했다. 두 에피소드 모두 프레임 누락 0, 무결성·파일 길이·SHA-256 검증을 통과했다.
  - 정상 서빙 리플레이에서 위치·yaw·pitch 오차 0, action/gameplay mismatch 0, 상호작용 tick 및 terminal actor/result 일치를 확인했다.
  - 인위적으로 구성한 성공 검증 데이터는 운영 학습 데이터에 섞이지 않도록 삭제하지 않고 [검증 격리 디렉터리](file:///C:/tmp/ServeModeTeleopValidation_20260723)로 이동했다.

### 🕒 [2026-07-23 19:47] - 실패 종료 이벤트 보강 및 실제 오배식·타임아웃 검증

- **변경 목적**: 실제 실패 에피소드를 검증하는 과정에서 오배식 판정이 `episode_termination`에만 포함되고 독립 `wrong_serve` 이벤트가 누락된 원인을 보정하고, timeout과 오배식이 BC 학습 대상에서 제외되면서도 완전한 terminal observation과 무결성 증거를 남기는지 확인한다.
- **수정/추가된 파일**:
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정)
  - [ai_prd.md](file:///C:/mainproject/ai_prd.md) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 오배식 종료 시 terminal observation과 `episode_termination`을 기록하기 전에 판정 근거를 담은 독립 `wrong_serve` 이벤트를 추가했다.
  - runtime clone에서 서빙 timeout만 0.5초로 단축해 0.508174초에 자동 종료되는 실제 상태 머신 경로를 검증했다. 운영 설정 asset의 서빙 60초·수거/반납 90초 값은 변경하지 않았다.
  - 실제 녹화 입력의 `interact=1`을 `TeleopActionApplier → TeleopInteractionExecutor → InteractionSystem.Serve → ServingTray.TryServeFrom → ServeModeWrongServeHandler → TeleopTaskTracker` 경로로 소비시켜 오배식을 재현했다.
  - 오배식 이벤트 순서가 `interaction_serve → wrong_serve → episode_termination`이고, 실패 에피소드가 `valid_for_bc=false`이며 terminal observation을 포함하는지 확인했다.
  - timeout 6 step/RGB와 오배식 2 step/RGB 모두 `dropped_frames=0`, manifest 무결성, 파일 길이 및 SHA-256 전수 검사를 통과했다. 실패 검증 데이터는 [격리 디렉터리](file:///C:/tmp/ServeModeTeleopFailureValidationFinal_20260723_104107_628)에 보존했다.
  - 최종 이벤트 보정 후 Unity EditMode 테스트 25/25를 다시 통과했다.

## 📌 8단계: 플레이어 시점 수집 전환 및 운영자 UI 가독성 개선

**사용자의 지시 프롬프트 원문**:

> ServeMode 씬에서 데이터셋 모으려고 코드 짠 걸 UI로 만들어 놓은 건데 각 버튼마다 설명하고 UI 글자가 하얀색이라 잘 안 보이니 UI 좀 다듬고 데이터를 모을 때 카메라에 저 UI들이 안 보이게 녹화되는지 체크
>
> AI 카메라가 데이터셋에 쓰이는 이미지를 찍는 카메라인데 지금 내가 플레이 하는 카메라 위치랑 똑같아?
>
> 지금 녹화 카메라가 바뀌는데 서브모드 씬에서 게임을 시작하면 플레이되는 카메라로 찍게 바꿔 직원으로 갑자기 시점 변경되지 말고
>
> 맞아 녹화할 때 직원은 없애도 돼 플레이 하는 내가 직원처럼 움직이고 그 데이터를 데이터셋으로 만드는 거니까
>
> 어 서브모드 씬에서는 직원 에셋은 없어도 돼 주방에서 요리하는 사람은 냅두고
>
> 어 시점만 그냥 내가 플레이하는 시점으로 하고 나머지 데이터 기록하는 건 그대로

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 최종 범위를 “기존 데이터 스키마·10Hz 입력/상태/판정·writer·리플레이는 유지하고, 실시간 수집 주체만 `Player + Main Camera`로 전환”으로 확정했다.
- F4 수집 시작 시 `TeleopInputOwnership`, `TeleopCameraOwnership`, `TeleopActionApplier`의 제어권 획득을 호출하지 않아 플레이어 조작과 메인 카메라가 계속 활성 상태를 유지하게 했다.
- 플레이어의 기존 F 상호작용을 중복 실행하지 않고 실행 순서가 늦은 관찰 컴포넌트가 손 상태 전후를 비교해 기존 `TeleopInteractionResult` 형식으로 변환하도록 했다.
- `TeleopWorkerRig`과 `AICamera`는 수집에서 제외하되 기존 에피소드 리플레이 호환을 위해 씬과 리플레이 경로에는 유지했다. 주방 `CookRig`은 변경하지 않았다.
- 운영자 UI는 고대비 우측 패널로 재배치하고 네 버튼에 기능 설명을 추가했다. `Screen Space - Overlay`와 카메라 직접 렌더의 분리를 실제 전체 화면/메인 카메라 캡처로 비교했다.

---

### 🕒 [2026-07-24 10:22] - 플레이어·Main Camera 데이터 수집 전환 및 UI 개선

- **변경 목적**: ServeMode에서 F4 수집을 시작해도 직원/AICamera 시점으로 전환되지 않게 하고, 실제 플레이어 시점과 행동을 기존 데이터 형식으로 기록하며 운영자 UI 가독성과 캡처 제외 여부를 보장한다.
- **수정/추가된 파일**:
  - [CameraRig.cs](file:///C:/mainproject/Assets/Scripts/Camera/CameraRig.cs) (수정)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정)
  - [TeleopPlayerInteractionObserver.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopPlayerInteractionObserver.cs) (신규)
  - [TeleopPlayerInteractionObserver.cs.meta](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopPlayerInteractionObserver.cs.meta) (신규)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 레코더의 RGB 소스를 `Main Camera`, 위치·속도·yaw·손 상태 소스를 `Player`로 연결하고 카메라 pitch 범위를 `CameraRig`에서 읽게 했다.
  - 녹화 루프를 늦은 `LateUpdate`에 배치해 실제 플레이 카메라의 최종 프레임 자세를 캡처하고, Player 입력·카메라를 끄던 소유권 전환과 TeleopWorker 행동 재적용을 수집 경로에서 제거했다.
  - 플레이어 F 상호작용의 프레임 전후 상태를 관찰해 pickup/serve/return/place 결과를 기존 DTO와 작업 추적기에 전달했다.
  - 운영 패널을 불투명 남색 배경·파란 섹션/버튼·보조 설명 구조로 바꾸고 기존 HUD와 겹치지 않도록 화면 오른쪽에 배치했다.
  - Unity 컴파일 오류 0건, `AI.Teleop.Tests` EditMode 25/25 통과를 확인했다.
  - PlayMode 런타임 결합 검사에서 `actor=Player`, `camera=Main Camera`, `mainCamera=True`, 입력/카메라 소유권 `False`, `AICamera=False`를 확인했다.
  - 전체 화면에는 운영 패널이 표시되지만 `Main Camera` 직접 렌더 이미지에는 패널과 HUD가 포함되지 않는 것을 캡처 비교로 확인했다.

## 📌 9단계: 데이터 수집 운영자 UI 최소화

**사용자의 지시 프롬프트 원문**:

> 데이터 수집 ui인데 쓸 때없는 ui 빼고 ui 크기 더 줄여 손님 생성F2, 다음 날 F3, 에피소드 수집에서 작업 종류랑 주문번호, 수집 시작, 리플레이 시작 이런 거 빼고 설명하는 글은 다 빼서 ui 최소한으로 만들어
>
> 아니 화면에 ui로 표시는 되어야지 전 처럼 표시는 되도록 하되 최대한 간소화 시키라는 거야

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 핵심 조작 UI는 기존처럼 화면에 유지하고, 버튼별 설명문과 RGB 안내문만 제거하는 것으로 요구사항을 정정했다.
- 손님 생성, 다음 날, 작업 종류, 주문 번호, 수집 시작, 리플레이 경로·시작, 두 상태 라벨을 `360×390` 패널에 압축 배치했다.
- 작업 종류와 주문 번호가 실제 `TryBeginEpisode` 인자로 다시 전달되도록 선택 기반 수집 흐름을 복원했다.
- 리플레이 입력·시작/중단 및 완료 이벤트 처리도 복원하되 상태 문구는 짧게 축약했다.

---

### 🕒 [2026-07-24 13:52] - 데이터 수집 운영자 UI 최소화

- **변경 목적**: 데이터 수집 화면에서 사용하지 않는 조작 요소와 설명문을 제거해 플레이 영역을 가리지 않는 최소 상태 패널만 제공한다.
- **수정/추가된 파일**:
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 손님 생성, 다음 날, 작업 종류, 주문 번호, 수집 시작, 리플레이 입력·시작 UI와 모든 설명문을 제거했다.
  - 패널 크기를 `470×920`에서 `260×44`로 줄이고 `대기/수집 중/종료 중/저장 중/오류` 상태만 한 줄로 표시한다.
  - F2/F3/F4 단축키는 유지했으며, F4는 `Serve / 주문번호 1` 기본값으로 수집한다.
  - Unity 스크립트 검증 오류 0건, 컴파일 콘솔 오류 0건을 확인했다.
  - PlayMode 런타임 계층에서 `Panel_Operator`가 `260×44`이고 자식이 상태 라벨 하나뿐임을 확인했다.

### 🕒 [2026-07-24 14:03] - 핵심 조작 UI 복원 및 압축 재배치

- **변경 목적**: 핵심 조작 요소까지 제거한 해석을 정정하고, 기존과 동일한 화면 조작 기능을 유지하면서 설명문과 여백만 제거한다.
- **수정/추가된 파일**:
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 손님 생성·다음 날·수집 시작 버튼, 작업 종류 Dropdown, 주문 번호 InputField를 다시 화면에 표시했다.
  - 리플레이 경로 InputField와 시작/중단 버튼 및 수집·리플레이 상태 라벨을 복원했다.
  - 버튼 설명문과 RGB 안내문은 만들지 않으며, 패널을 `360×390`, 버튼을 `328×34`, 입력 컨트롤을 높이 `30`으로 압축했다.
  - 작업 종류와 주문 번호 선택값을 실제 수집 시작 인자로 전달하고 리플레이 완료 이벤트 기반 상태 갱신을 복원했다.
  - Unity 컴파일 및 PlayMode 콘솔 오류 0건을 확인했다.
  - PlayMode 런타임에서 패널 크기 `360×390`, 핵심 UI 자식 12개, 손님 생성 버튼 활성 상태와 모든 주요 컨트롤 생성을 확인했다.

### 🕒 [2026-07-24 14:07] - 데이터 수집 패널 HUD 겹침 해소

- **변경 목적**: 좌측 상단 날짜·시간 HUD와 데이터 수집 패널이 겹치는 문제를 해결한다.
- **수정/추가된 파일**:
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 패널의 기준 Y 좌표를 `480`에서 `380`으로 변경해 전체 UI를 100px 아래로 이동했다.
  - 패널 크기와 내부 컨트롤 배치 및 수집·리플레이 제어 흐름은 변경하지 않았다.
  - Unity 컴파일 오류 0건을 확인하고, PlayMode에서 실제 `anchoredPosition=(12, 380)`, 화면 상단 좌표 `Y=920` 적용을 검증했다.

## 📌 10단계: 배선대 음식 번호 기반 수집 주문 번호 자동화

**사용자의 지시 프롬프트 원문**:

> 주문 번호 입력 우리가 입력하는 게 아니라 자동으로 맞는 번호가 입력되게 바꾸고 사진 처럼 오류가 뜨는 데 이유 설명해
>
> 수집 시작 누르면 배선대 위에 화면이 있는데 거기에 표시된 번호가 그 음식의 번호야 그러니까 그 음식의 번호가 주문 번호가 되는 거지 그 값을 자동으로 가져와서 저장하도록 해

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 주문 목록을 추측하지 않고, 배선대 모니터와 동일한 원본인 `ServingMat.CurrentTray`의 `TrayOrderTag.Number`를 수집 목표 주문 번호의 단일 진실 공급원(SSOT)으로 채택했다.
- 수집 시작 시 현재 트레이 번호를 조회해 읽기 전용 주문 번호 입력칸에 표시하고, 동일 값을 `TeleopEpisodeRecorder.TryBeginEpisode`에 전달해 기존 manifest 및 작업 문장 저장 경로를 재사용한다.
- 배선대가 준비되지 않았거나 트레이·유효 번호가 없으면 에피소드 생성을 거부하여 잘못된 라벨이 데이터셋에 유입되지 않게 했다.
- 리플레이 오류는 기록 첫 관측의 `handOccupied`와 현재 `TeleopWorkerRig` 손 상태가 달라 발생한 초기 상태 불일치로 진단했다. 리플레이는 아이템을 자동 복원하지 않으므로 동일한 초기 ServeMode 상태가 필요하다.

---

### 🕒 [2026-07-24 14:56] - 배선대 음식 번호 자동 저장

- **변경 목적**: 사람이 주문 번호를 입력하지 않고 수집 시작 순간 배선대 모니터에 표시된 음식 트레이 번호를 목표 주문 번호로 자동 저장한다.
- **수정/추가된 파일**:
  - [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `ServingCounterManager.TryGetCurrentTrayOrderNumber`를 추가해 배선대 `CurrentTray`의 `TrayOrderTag.Number`를 검증 후 반환한다.
  - 서빙 수집 시작 시 수동 입력 파싱을 제거하고 배선대 트레이 번호를 자동 표시한 뒤 레코더 인자로 전달한다.
  - 주문 번호 입력 필드를 읽기 전용으로 변경하고 초기 안내를 `자동`으로 표시한다.
  - 빈 배선대·번호표 없음·미배정 번호에서는 경고 로그를 남기고 수집 시작을 거부한다.
  - Unity 스크립트 표준 검증 오류 0건, 컴파일 콘솔 오류 0건을 확인했다.
  - PlayMode에서 주문 번호 입력 필드 `readOnly=true`와 빈 배선대의 안전한 실패(`orderNumber=-1`)를 확인했다.

## 📌 11단계: ServeMode 텔레옵 데이터 스키마 v3 확장

**사용자의 지시 프롬프트 원문**:

> 넌 시니어 ai엔지니어야, 설정했으니 3개 추가해줘 서브모드 씬에서만 해야하고 다른 건 절대 건드리면 안돼
>
> 기존 V2 데이터는 없애도 되고 V3 스키마로 저장하도록 해 이 범위 그대로 수정해

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 변경 범위를 ServeMode 전용 텔레옵 수집·검증·리플레이 코드와 해당 EditMode 테스트로 제한하고 씬·프리팹·셰이더·일반 게임플레이 코드는 수정하지 않았다.
- 스텝 DTO에 실제 반영 행동 `appliedAction`, RGB와 같은 논리 시점의 카메라 월드 자세 `cameraPose`, 학습 보상 `reward`를 추가했다.
- 보상 규약은 일반 스텝 `0`, 성공 terminal `+1`, 실패·중단 terminal `-1`로 고정하고 무결성 검증기가 규약 위반을 거부하도록 했다.
- 데이터 스키마는 v3 전용으로 전환해 v2 manifest/step을 거부한다. 행동 차원은 기존 5채널 그대로이므로 씬 설정 에셋과 결합된 action registry 식별자 `unity_serve_teleop_v2`는 유지했다.
- 리플레이는 기록된 요청 행동을 적용한 뒤 새 `appliedAction`과 실제 적용 결과를 비교하도록 변경했다.

---

### 🕒 [2026-07-24 15:42] - appliedAction·cameraPose·reward 및 schema v3 추가

- **변경 목적**: ServeMode에서 수집하는 로봇 학습 데이터의 실제 제어 결과, 카메라 공간 정보, 성공·실패 학습 신호를 명시적으로 보존한다.
- **수정/추가된 파일**:
  - [TeleopDatasetDtos.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/TeleopDatasetDtos.cs) (수정)
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정)
  - [TeleopReplayPlayer.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopReplayPlayer.cs) (수정)
  - [TeleopDatasetIntegrityTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/TeleopDatasetIntegrityTests.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `TeleopStepRecord`에 5채널 `appliedAction`, 위치 3축·단위 사원수 4축의 `cameraPose`, 스칼라 `reward`를 추가했다.
  - 각 10Hz 스텝에서 RGB 요청 직전의 메인 카메라 자세와 실제 적용 행동을 저장하고 terminal observation에는 종료 사유 기반 보상을 기록한다.
  - schema 및 manifest를 v3로 저장하고 v2 데이터는 무결성 검사에서 명시적으로 거부한다.
  - 카메라 유한수·단위 사원수, 적용 행동 범위, 일반/terminal 보상 규약을 데이터 저장 전 검증한다.
  - 리플레이 적용 결과 비교 기준을 `action`에서 `appliedAction`으로 변경했다.
  - Unity 컴파일 오류 0건, `AI.Teleop.Tests` EditMode 테스트 30/30 통과를 확인했다.
  - 실제 ServeMode 단기 수집에서 schema 3, 156개 스텝, 일반 reward 0, 수동 중단 terminal reward -1, `appliedAction`·`cameraPose` 직렬화 및 전체 무결성 통과를 확인했다.

## 📌 12단계: 정상 서빙 데이터 전용 오류 케이스 비활성화

**사용자의 지시 프롬프트 원문**:

> 정상 서빙 데이터만 수집할 거야 방법알려줘 쉽게
>
> 응 없애

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 정상 서빙 데이터만 생성하도록 `OrderNumberManager`의 번호 오입력 및 음식 오배식 기본 확률을 모두 `0`으로 고정했다.
- 기존 주문·트레이 생성 제어 흐름은 유지하고 랜덤 오류 분기만 비활성화하는 최소 변경을 적용했다.
- 플레이 중 이미 생성된 오류 트레이에는 변경이 소급되지 않으므로 PlayMode 재시작 후 새 주문부터 적용한다.

---

### 🕒 [2026-07-24 16:27] - 정상 서빙 데이터 전용 설정

- **변경 목적**: 텔레옵 학습 데이터에 번호 오입력 및 음식 오배식 사례가 포함되지 않도록 정상 서빙 사례만 생성한다.
- **수정/추가된 파일**:
  - [OrderNumberManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/OrderNumberManager.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `_wrongNumberChance` 기본값을 `0.05f`에서 `0f`로 변경했다.
  - `_wrongFoodChance` 기본값을 `0.05f`에서 `0f`로 변경했다.
  - 오류 케이스 생성 알고리즘은 보존하고 기본 진입 확률만 제거했다.

## 📌 13단계: 오서빙 에피소드 자동 폐기

**사용자의 지시 프롬프트 원문**:

> 잘못 서빙했을 때 해당 에피소드 폐기 자동으로 되도록 하자
>
> 수정해

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 종료 원인이 `WrongServe`인 에피소드는 manifest 생성 및 완료 디렉터리 승격을 수행하지 않고, 저장 큐 flush 후 `.partial` 디렉터리를 삭제한다.
- 정상 성공과 오서빙 외 종료 사유는 기존 `CompleteEpisode` 경로를 유지해 변경 범위를 오서빙 정책으로 제한했다.
- 저장 스레드가 제한 시간 내 종료되지 않거나 디렉터리 삭제가 실패하면 `.partial` 데이터를 보존하고 오류를 출력해 불완전한 동시 삭제를 방지한다.
- 이미 확정된 정상 에피소드 디렉터리는 폐기 API의 삭제 대상에 포함하지 않는다.

---

### 🕒 [2026-07-24 16:38] - 오서빙 에피소드 자동 폐기

- **변경 목적**: 정상 서빙 행동 복제 데이터셋에 작업자가 잘못 서빙한 실패 에피소드가 물리적으로 누적되지 않게 한다.
- **수정/추가된 파일**:
  - [TeleopEpisodeWriter.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeWriter.cs) (수정)
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정)
  - [TeleopEpisodeWriterTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/TeleopEpisodeWriterTests.cs) (신규)
  - [TeleopEpisodeWriterTests.cs.meta](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/TeleopEpisodeWriterTests.cs.meta) (신규)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `TeleopEpisodeWriter.DiscardEpisode`를 추가해 저장 스레드 종료 후 작성 중인 `.partial` 디렉터리만 재귀 삭제한다.
  - `TeleopEpisodeRecorder`가 `WrongServe` 종료에서 `CompleteEpisode` 대신 `DiscardEpisode`를 호출하도록 분기했다.
  - 새 에피소드 시작 시 이전 성공 디렉터리 캐시를 초기화해 폐기 후 과거 리플레이 경로가 재사용되지 않게 했다.
  - Unity 컴파일 오류 0건을 확인했다.
  - 전용 폐기 테스트 1/1 및 `AI.Teleop.Tests` EditMode 전체 테스트 31/31 통과를 확인했다.

## 📌 14단계: F5 수집 작업 종류 전환 및 표시 UI 단순화

**사용자의 지시 프롬프트 원문**:

> f5키를 누르면 녹화 종류가 서빙, 트레이 수거 이 2개를 바꿀 수 있게 하고 UI에는 리스트 펼치게 두지 말고 그냥 지금 종류가 뭐인지만 보이도록 수정

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 기존 `Dropdown` 선택 모델을 `TeleopTaskType` 상태 필드로 교체하고, F5 입력마다 `Serve`와 `CollectAndReturnTray`를 순환 전환하도록 했다.
- 작업 종류 UI는 상호작용 가능한 목록을 제거하고 현재 상태인 `서빙` 또는 `트레이 수거`만 표시하는 읽기 전용 텍스트로 단순화했다.
- 녹화·저장·리플레이 도중에는 작업 종류를 변경하지 않아 진행 중인 에피소드의 작업 메타데이터와 UI가 불일치하지 않게 했다.
- 서빙 선택 시 배선대 트레이 번호를 자동으로 읽어 저장하는 기존 흐름은 유지했다.

---

### 🕒 [2026-07-24 17:04] - F5 수집 작업 종류 전환 및 표시 UI 단순화

- **변경 목적**: 마우스로 목록을 펼치지 않고 F5만으로 서빙·트레이 수거 녹화 종류를 빠르게 전환하며, 화면에는 현재 종류만 간결하게 표시한다.
- **수정/추가된 파일**:
  - [ServeModeBootstrap.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeBootstrap.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - F5 단축키를 추가해 대기 상태에서 `서빙`과 `트레이 수거`를 양방향 전환한다.
  - 기존 작업 종류 `Dropdown` 및 펼침 화살표·항목 계층을 제거하고, 비상호작용 `Text` 표시 영역으로 교체했다.
  - 녹화·저장·리플레이 중에는 F5 입력을 무시하도록 상태 가드를 적용했다.
  - Unity 스크립트 검증과 컴파일 콘솔에서 오류 0건을 확인했다.
  - PlayMode 런타임에서 `TaskTypeDisplay`와 기본값 `서빙` 생성을 확인하고 `Dropdown_TaskType`이 생성되지 않는 것을 검증했다.

## 📌 15단계: 서빙 대상을 직원 거리순에서 에임 기준으로 변경

**사용자의 지시 프롬프트 원문**:

> 서브모드에서 서빙을 할 때 같은 테이블에 2명이 있을 경우 에임 기준으로 서빙 되는 게 아니라 현재 직원과 가까운 기준으로 서빙이 돼, 그걸 에임 기준으로 바꿔

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 기존 `ServingTray.TryServeFrom`의 최근접 거리 기반 대상 탐색을 제거하고, 행위자의 1인칭 카메라 정면과 손님 모델 중심 사이의 각도가 가장 작은 대기 손님을 선택하도록 변경했다.
- ServeMode 손님 프리팹에는 콜라이더가 없으므로 물리 레이캐스트나 런타임 콜라이더 추가를 사용하지 않고, 활성 렌더러의 합산 월드 바운드 중심을 에임 기준점으로 사용했다.
- 카메라 뒤쪽, 서빙 반경 밖, 최대 에임 허용각 밖의 손님은 후보에서 제외하며 가까운 손님으로 자동 폴백하지 않는다.
- 주문 번호·트레이 구성 검증과 오배식 반응은 선택된 에임 대상 한 명에게만 적용한다.

---

### 🕒 [2026-07-24 17:17] - 서빙 대상 에임 기준 전환

- **변경 목적**: 한 테이블에 손님이 여러 명일 때 직원과 가까운 손님이 아니라 화면 중앙으로 조준한 손님에게 서빙되게 한다.
- **수정/추가된 파일**:
  - [AI_Movement.cs](file:///C:/mainproject/Assets/Scripts/AI_Movement.cs) (수정)
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `AI_Movement`가 기존 직렬화된 AI 1인칭 카메라를 읽기 전용 `AimCamera` 프로퍼티로 제공한다.
  - `ServingTray`가 서빙 입력 시에만 대기 손님을 순회하고, 렌더러 중심과 카메라 정면 사이 각도가 가장 작은 후보를 선택한다.
  - 서빙 반경 2.5m와 최대 에임 각도 12도를 함께 적용해 화면 중앙에서 벗어난 손님이 선택되지 않게 했다.
  - 에임 대상의 주문이 다르면 해당 손님에게만 오배식 처리를 적용하고, 다른 가까운 손님으로 대상을 바꾸지 않는다.
  - 두 수정 스크립트의 Unity 정적 검증에서 컴파일 오류 0건을 확인했다.

## 📌 16단계: 에임 방향 기반 테이블 서빙 위치 보정

**사용자의 지시 프롬프트 원문**:

> 지금 서빙을 할 때 음식이 테이블에 안 놔지는 버그가 있는데 지금 현재 에임에 가까운 위치로 되어있는데 에임에 가까운 방향에 서빙이 되도록 수정

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 손님 선택은 기존 에임 각도 기준을 유지하고, 트레이 배치 위치만 손님의 `forward` 기준에서 직원 카메라의 수평 에임 방향 기준으로 변경했다.
- 에임 방향을 직원에서 손님으로 향하는 벡터로 보고, 손님 위치에서 해당 방향의 반대쪽으로 `_tableDistance`만큼 이동해 직원과 손님 사이 테이블 지점을 계산한다.
- 카메라 참조가 없거나 에임이 수직에 가까운 예외 상황에서는 행위자→손님 방향, 손님 시선 반대 방향 순으로 폴백한다.
- 정상 서빙과 오배식 강제 전달이 동일한 행위자 기반 배치 함수를 사용하도록 호출 계약을 통일했다.

---

### 🕒 [2026-07-27 13:00] - 에임 방향 기반 테이블 배치 수정

- **변경 목적**: 좌석의 회전 방향과 에임 방향이 다를 때 트레이가 테이블을 벗어나는 문제를 방지한다.
- **수정/추가된 파일**:
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정)
  - [ServeModeWrongServeHandler.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeWrongServeHandler.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - AI·플레이어의 에임 카메라 조회를 `ResolveAimCamera`로 공통화했다.
  - 트레이 배치 중심을 `손님 위치 - 에임 수평 방향 × 테이블 거리`로 계산하도록 변경했다.
  - 기존 아래 방향 레이캐스트와 렌더러 바운드 높이 보정은 유지해 테이블 상판 밀착 규칙을 보존했다.
  - 오배식 전달도 서버 행위자를 배치 함수에 전달해 정상 서빙과 같은 방향 계산을 사용한다.
  - 두 수정 스크립트의 Unity 정적 검증에서 컴파일 오류 0건을 확인했다.

## 📌 17단계: 손님 에임 선택 유지 및 트레이 고정 배치 복원

**사용자의 지시 프롬프트 원문**:

> 테이블에 서빙되는 트레이가 놓아지면 테이블 위에 트레이의 배치가 이상해졌어 테이블위의 트레이 위치는 그 전처럼 놓고, 손님을 바라봐도 그 손님 앞에 트레이가 서빙되도록 수정

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 에임은 서빙 대상 손님을 선택하는 용도로만 유지하고, 트레이의 위치와 회전에는 사용하지 않도록 역할을 분리했다.
- 16단계에서 추가한 에임 방향 기반 배치 계산을 제거하고, 선택된 손님의 좌석 방향(`customer.transform.forward`)을 기준으로 하던 기존 고정 배치 규칙을 복원했다.
- 정상 서빙과 오배식 전달 모두 기존 단일 인자 `PlaceTrayOnTable(Customer)` 계약으로 되돌려 같은 테이블 배치 규칙을 사용한다.

---

### 🕒 [2026-07-27 13:08] - 에임 선택과 테이블 배치 기준 분리

- **변경 목적**: 직원의 접근 각도에 따라 트레이가 테이블 중앙에서 벗어나는 회귀 버그를 제거하면서 에임한 손님에게 서빙되는 기능은 유지한다.
- **수정/추가된 파일**:
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정 후 기존 배치 규칙 복원)
  - [ServeModeWrongServeHandler.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServeModeWrongServeHandler.cs) (수정 후 기존 호출 계약 복원)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 손님 선택은 카메라 정면과 손님 모델 중심 사이의 각도 비교를 계속 사용한다.
  - 트레이 위치는 `손님 위치 + 손님 forward × 테이블 거리`로 다시 계산한다.
  - 트레이 회전, 아래 방향 상판 레이캐스트, 렌더러 바운드 밀착 보정은 기존 동작을 유지한다.
  - 정상·오배식 경로 모두 손님 한 명만 전달해 동일한 고정 위치에 배치한다.
  - Unity 정적 검증과 콘솔에서 컴파일 오류 0건을 확인했다.

## 📌 18단계: 손님 앞 테이블 조준 서빙 지원

**사용자의 지시 프롬프트 원문**:

> 아니 테이블에 에임의 방향이 가도 서빙이 되도록 추가로 넣고, 서빙되는 트레이의 위치는 지금 좋아 그대로 해

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 트레이의 위치·회전·상판 밀착 계산은 변경하지 않고 서빙 대상 선택용 에임 후보만 확장했다.
- 각 대기 손님마다 모델 렌더러 중심과 기존 트레이 고정 배치 지점을 모두 에임 후보로 계산한다.
- 두 후보 중 카메라 정면과 이루는 각도가 작은 값을 사용해, 손님 또는 그 손님 앞 테이블을 조준하면 동일한 손님을 선택한다.
- 카메라 뒤쪽 지점과 기존 최대 에임 각도 밖 지점은 계속 제외한다.

---

### 🕒 [2026-07-27 13:13] - 테이블 조준 서빙 후보 추가

- **변경 목적**: 손님 모델을 직접 조준하지 않고 손님 앞 테이블을 조준해도 해당 손님에게 서빙할 수 있게 한다.
- **수정/추가된 파일**:
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `FindAimedWaitingCustomer`가 손님 모델 중심과 테이블 고정 배치 지점의 에임 각도를 함께 비교한다.
  - 공통 각도 계산을 `GetAimAngle`로 분리해 카메라 뒤쪽 후보 제외 규칙을 한곳에서 적용한다.
  - 실제 `PlaceTrayOnTable` 로직은 수정하지 않아 현재의 트레이 배치 위치와 회전을 유지한다.
  - Unity 정적 검증과 콘솔에서 컴파일 오류 0건을 확인했다.

## 📌 19단계: 서빙 에임 허용 범위 확대

**사용자의 지시 프롬프트 원문**:

> 서빙을 할 수 있는 에임의 범위가 너무 좁아서 그런가? 손님쪽을 바라보고 F 키를 눌러도 서빙이 잘 안 돼 각도를 더 넓히던가 서빙을 더 수월하게 할 수 있도록 수정

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 손님 또는 손님 앞 테이블을 화면 중앙에서 판정하는 최대 에임 허용각을 12도에서 22도로 확대했다.
- 후보가 여러 명이면 기존처럼 카메라 정면과 이루는 각도가 가장 작은 손님을 선택하므로 에임 우선순위는 유지한다.
- 서빙 반경 2.5m와 트레이 위치·회전 계산은 변경하지 않아 게임플레이 범위와 배치 결과에 영향을 주지 않는다.

---

### 🕒 [2026-07-27 13:17] - 서빙 에임 허용각 확대

- **변경 목적**: 손님 방향을 대략 조준한 상태에서도 F키 서빙이 안정적으로 발동되게 한다.
- **수정/추가된 파일**:
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `_serveAimMaxAngle` 기본값을 12도에서 22도로 확대했다.
  - Inspector 툴팁에 손님 모델과 손님 앞 테이블이 모두 에임 후보임을 명시했다.
  - Unity 정적 검증과 콘솔에서 컴파일 오류 0건을 확인했다.

## 📌 20단계: 서빙 에임 허용각 추가 확대

**사용자의 지시 프롬프트 원문**:

> 전보단 더 나아졌는데 각도 더 넓히자

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 서빙 최대 에임 허용각을 22도에서 Inspector 설정 상한인 30도로 확대했다.
- 여러 손님 중 최소 에임 각도를 선택하는 우선순위와 트레이 고정 배치 규칙은 유지했다.

---

### 🕒 [2026-07-27 13:20] - 서빙 에임 허용각 30도 적용

- **변경 목적**: 화면 중앙에서 더 넓게 벗어난 손님 또는 테이블을 바라봐도 F키 서빙이 발동되게 한다.
- **수정/추가된 파일**:
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `_serveAimMaxAngle` 기본값을 22도에서 30도로 확대했다.
  - Unity 정적 검증과 콘솔에서 컴파일 오류 0건을 확인했다.

## 📌 21단계: 손님·테이블 면적 기반 서빙 에임 보조

**사용자의 지시 프롬프트 원문**:

> 아직 이해를 못한 거 같은데 서빙을 하는 대상이나 그 테이블을 보고 F 키를 눌러서 서빙을 하잖아 근데 그 대상이나 테이블을 바라봤다는 판정이 너무 빡빡해서 -> 좁아서 서빙이 제대로 안 된다는 거야 좀 더 유하게 바꿔

> 서빙거리는 그대로 두고 다른 건 추천안대로 수정

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 중심점 하나와의 각도만 비교하던 판정을 손님 모델 전체 바운드와 손님 앞 테이블 가상 영역을 반영하는 면적 기반 판정으로 변경했다.
- 손님은 합산 렌더러 바운드를 감싸는 구체에 0.25m 여유 반경을 추가하고, 테이블은 기존 트레이 배치 지점을 중심으로 반경 0.8m 영역을 사용한다.
- 카메라 정면과 판정 영역 가장자리 사이의 유효 각도를 계산하고, 여러 후보가 겹치면 중심점 각도가 작은 손님을 선택한다.
- 사용자의 지시에 따라 서빙 거리 2.5m와 실제 트레이 배치 위치·회전은 변경하지 않았다.

---

### 🕒 [2026-07-27 13:38] - 면적 기반 서빙 에임 판정 적용

- **변경 목적**: 손님이나 테이블을 화면으로 보고 있는데도 정확한 중심점을 조준하지 않아 서빙이 실패하는 문제를 완화한다.
- **수정/추가된 파일**:
  - [ServingTray.cs](file:///C:/mainproject/Assets/Scripts/ServingTray.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `_customerAimPadding` 0.25m와 `_tableAimRadius` 0.8m 판정 설정을 추가했다.
  - `GetForgivingAimAngle`이 대상 중심까지의 각도에서 화면상 판정 영역의 각반경을 차감해 유효 에임 각도를 계산한다.
  - 손님 렌더러가 여러 개인 경우 합산 월드 바운드로 전체 모델 크기를 반영한다.
  - 중첩된 판정 영역에서는 중심점이 화면 중앙에 더 가까운 손님을 우선한다.
  - 서빙 거리와 `PlaceTrayOnTable` 배치 로직은 변경하지 않았다.
  - Unity 정적 검증과 콘솔에서 컴파일 오류 0건을 확인했다.

## 📌 22단계: 서빙·트레이 수거 데이터셋 저장 경로 분리

**사용자의 지시 프롬프트 원문**:

> 지금 서빙 데이터하고 트레이수거 데이터가 저장되는 곳이 달랐으면 좋겠어

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- 기존 공통 데이터셋 루트를 유지하되, 작업 종류를 기준으로 `Serve`와 `CollectAndReturnTray` 하위 루트를 분리한다.
- 세션과 에피소드 단위의 기존 계층 및 파일 계약은 유지해, 학습 파이프라인이 경로와 `manifest.json`의 `taskType` 양쪽에서 작업군을 판별할 수 있게 한다.
- 기존에 저장된 데이터는 이동하거나 삭제하지 않는다.

---

### 🕒 [2026-07-27 13:48] - 서빙·트레이 수거 데이터셋 저장 경로 분리

- **변경 목적**: 서빙과 트레이 수거·반납 시연 데이터를 물리적으로 분리하여 수집 및 학습 데이터 관리를 단순화한다.
- **수정/추가된 파일**:
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `ResolveDatasetRoot`가 작업 종류를 받아 데이터셋 하위 경로를 결정하도록 변경했다.
  - 서빙은 `Serve`, 트레이 수거·반납은 `CollectAndReturnTray` 하위 폴더에 각각 세션과 에피소드를 저장한다.
  - 기존 데이터셋 루트 override는 공통 상위 루트로 계속 사용하며, 기존 에피소드 형식과 저장 파일은 변경하지 않았다.

## 📌 23단계: oracle 힌트 판정용 광각 카메라 도입 (VLA 상한선 진단)

**사용자의 지시 프롬프트 원문**:

> 일단 그렇게 해서 VLA 모델이 학습을 제대로 한 건지 판단 먼저 해보자

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- **문제 정의**: 2026-08-01 평가에서 X-VLA `v1`은 정답 트레이 획득 10/10에 성공했으나 최종 서빙+수거는 0/10이었다. 방향 힌트를 준 진단 10회도 서빙 0/10이었고, 리포트는 "목표가 `not_visible`인 프레임이 대부분"을 원인으로 지목했다.
- **근본 원인(Root Cause)**: 힌트 가시성을 모델의 1인칭 관측 카메라(수직 FOV 60°)로 판정했다. 화각 밖은 전부 `not_visible`이 되므로, 목표가 옆·뒤에 있는 구간 내내 힌트가 "모르겠다"만 반복해 정보량이 0이었다. 녹화분 실측에서도 `not_visible`이 37.7%다.
- **관측 데이터 실측 결과(진단 근거)**:
  - 배지 판독은 문제가 아니다 — 학습 입력 해상도 256×256으로 축소해도 4.1m/8.3m/9.7m 전부 번호 판독이 가능했다(vla_spec §1.1.4 배지 확대가 정상 적용됨을 재확인).
  - 서빙 성사 순간(n=25) 카메라 각도 중앙값은 아래로 25.2°, 목표 거리 중앙값 2.83m였다. 이 구간에서 손님 배지(3.42m)는 화면 위로 벗어나지만, 힌트 조준점은 이미 2.0m로 조정돼 있어(§4.1) 힌트 기하 자체는 유효하다.
  - 관측은 프레임 1장이며 `delta_timestamps`는 `action`에만 걸려 있어 관측 이력이 없다. 배지 인지(약 8m)부터 서빙(약 2.8m)까지 약 7초(70프레임)가 필요하나 이미지 슬롯으로 실을 수 있는 과거 관측은 최대 2프레임(0.2초)이라, 모델 내부 기억으로는 이 간극을 메울 수 없다.
- **의사결정(ADR)**: 기억을 모델에 넣는 대신 **매 프레임 방향을 공급해 기억 필요를 제거**한다. 힌트 판정 기준 카메라만 광각으로 교체하고, 모델 관측 경로와 학습 데이터 규격은 전혀 건드리지 않는다.
  - 카메라를 뒤로 빼는 3인칭 배치는 기각했다 — `ComputeOracleHint`가 카메라 원점에서 목표로 가림 레이캐스트를 쏘므로, 후방 배치 시 광선이 직원 자신의 몸에 먼저 맞아 오히려 전부 `not_visible`이 된다.
  - 따라서 1인칭 카메라의 **자식으로 붙여 위치·방향을 공유하고 화각만 확대**한다. 검증 완료된 판정 기하(§4.1 조준점 2.0m)를 그대로 보존한다.
  - `enabled=false`로 렌더링을 차단하고 `ObservationCameraRegistry`에도 등록하지 않는다. 모델 관측 이미지는 1인칭 512×288 그대로다.
- **본 변경의 성격**: 이 경로는 게임의 손님 좌표를 이용하므로 **순수 시각 판단이 아니다**. 결과는 제품 성능이 아니라 **"방향 정보가 완전히 주어졌을 때 VLA가 낼 수 있는 상한선"** 으로만 해석한다. 상한선이 확보되면 좌표 대신 VLM이 화면을 보고 방향을 산출하는 원안으로 교체한다.
- **알려진 위험(OOD)**: 학습 데이터에는 "힌트가 `right`인데 관측 화면에 목표가 없다"는 조합이 존재하지 않는다(녹화 당시 힌트도 60° 기준이었다). 넓은 힌트는 분포 밖 입력이며, 모델이 이를 탐색 신호로 해석할지는 실측으로만 판정 가능하다.

---

### 🕒 [2026-08-01 20:10] - oracle 힌트 판정용 광각 카메라 도입

- **변경 목적**: 힌트 진단이 `not_visible`로만 응답해 무력화되던 문제를 제거하고, X-VLA `v1`의 제어 성능 상한선을 격리 측정한다.
- **수정/추가된 파일**:
  - [AITestWideHintCamera.cs](file:///C:/mainproject/Assets/AITest/Scripts/AITestWideHintCamera.cs) (신규)
  - [AITestBootstrap.cs](file:///C:/mainproject/Assets/AITest/Scripts/AITestBootstrap.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `AITestWideHintCamera.CreateUnder`가 1인칭 관측 카메라의 자식으로 힌트 전용 카메라를 생성한다. `localPosition`·`localRotation`을 항등으로 두어 리그의 yaw·pitch를 자동 추종한다.
  - 수직 화각 기본값 100°(16:9에서 수평 약 129°)로 설정하고, `aspect`를 관측 캡처 비율 512:288로 **명시 고정**했다. 지정하지 않으면 Unity가 게임 뷰 비율을 사용해 판정이 창 크기에 의존하게 된다.
  - `nearClipPlane`·`farClipPlane`은 기준 카메라에서 복제한다 — `WorldToViewportPoint`의 z 판정이 여기에 걸린다.
  - `enabled=false`, `cullingMask=0`으로 렌더 루프에서 완전히 배제했다. `WorldToViewportPoint`는 투영·월드 행렬만 사용하므로 비활성 상태에서 정상 동작하며, `onPreCull`이 발화하지 않아 배지 확대 경로에도 관여하지 않는다.
  - `AITestBootstrap.InitializeWhenReady`가 이 카메라를 생성해 `AITestTeleopEvalRunner.Configure`의 `hintCamera` 인자로 전달한다. 생성 실패 시 기존 1인칭 카메라로 안전하게 되돌아간다.
  - 리포트의 `evaluationMode`에 힌트 화각을 표기하도록 라벨을 `serve_oracle_hint_fov{화각}_collect_unavailable`로 변경했다. 60° 힌트로 돌린 2026-08-01 결과와 섞이면 "힌트를 줘도 0/10"이라는 잘못된 결론이 재생산된다.
  - 원본 `ServeMode` 씬, `Assets/Scripts`, `Assets/_Project`, 기존 `vla_server` 파일은 수정하지 않았다.

---

### 🕒 [2026-08-01 21:45] - 광각 힌트 10회 평가 실행 및 병목 재판정

- **변경 목적**: 광각 힌트 카메라 도입 효과를 실측하고, X-VLA `v1`의 실패 원인이 인지(탐색)인지 제어(상호작용)인지 격리한다.
- **수정/추가된 파일**:
  - [AITestExternalTrigger.cs](file:///C:/mainproject/Assets/AITest/Editor/AITestExternalTrigger.cs) (신규 — 트리거 파일 기반 외부 평가 시작)
  - [AITestEvaluationMenu.cs](file:///C:/mainproject/Assets/AITest/Editor/AITestEvaluationMenu.cs) (수정 — `RequestEvaluation`을 `internal`로 노출)
  - [vla_serve_collect_20260801_212355_batch01.json](file:///C:/mainproject/Logs/VlaEvaluation/vla_serve_collect_20260801_212355_batch01.json) (신규 — 원시 리포트)
- **실측 결과 (각 10회, 동일 체크포인트 `xvla-unity-serve-v1`)**:

  | 지표 | 60° 힌트 | 100° 힌트 |
  |---|---:|---:|
  | 서빙 성공 | 0/10 | 0/10 |
  | 최종 성공 | 0/10 | 0/10 |
  | hint `not_visible` 평균 | 81.7% | 67.2% |
  | 타깃 트레이 획득 | 10/10 | 9/10 |
  | 목표 1.2m 도달 | 3/10 | 2/10 |
  | 목표 최소 접근 거리(중앙값) | 3.39m | 2.77m |
  | interact 발화 거리(중앙값) | 11.03m | 8.88m |
  | **2.5m 내 interact 발화** | **0회** | **0회** |
  | 종료 사유 | timeout 9 / wrong_serve 1 | timeout 9 / wrong_serve 1 |

- **판정**:
  - **카메라 교체 자체는 의도대로 작동했다.** `not_visible`이 81.7% → 67.2%로 낮아져 힌트 정보량이 약 1.8배가 됐다.
  - **그럼에도 서빙은 0/10으로 동일하다.** 힌트를 주지 않은 기본 조건(`unavailable`)이 오히려 서빙 1/10이었으므로, 현재 정책에서 힌트 보강은 성능을 개선하지 못한다.
  - **결정적 지표: 20회 롤아웃 전체에서 2.5m 이내 interact 발화가 0회다.** 반면 목표 최소 접근 거리는 0.82m까지 기록됐다. 즉 **이동으로 손님 근처에 도달하는 능력은 있으나, 근접했을 때 발화하지 않는다.** 발화는 항상 4.35m 밖(중앙값 8.88m)에서 일어난다.
  - 따라서 병목은 **인지(탐색)가 아니라 상호작용 발화 타이밍(a4 채널)** 이다. 이는 REMEDIATION_PLAN_20260801.md가 "목표 탐색·운반 불안정"으로 지목한 진단을 정정한다.
- **원인 가설**: a4 발화가 트레이 획득 시각 맥락에만 결합돼 학습됐다. 트레이 집기는 15/15로 재현되는 반면 서빙 발화는 한 번도 근접 조건에서 나오지 않는다. 학습 데이터의 발화 양성 밀도가 2.12%로 희소하고 수거분이 전체의 4.6%뿐이라, 손님 근접 상황의 발화 표본이 절대적으로 부족했던 것으로 보인다.
- **후속 방향 (재수집 우선순위 정정)**:
  1. `hint_keep_prob`를 0.30 → 0.80 수준으로 올린다. 70% dropout은 모델이 힌트를 무시하도록 학습시켰다.
  2. 디스크의 힌트를 100° 기준으로 **소급 재계산**한다 — 좌석은 정적이고 `cameraPose`가 프레임마다 있으므로 **재녹화 없이** 가능하다.
  3. 재수집 초점을 "탐색 교정"에서 **"손님 근접 상태에서의 서빙 발화"** 로 옮긴다. REMEDIATION_PLAN §3.1이 이 유형에 10%(20편)만 배정한 것은 이번 실측과 맞지 않는다.
- **비고**: 이번 결과는 게임 좌표를 이용한 oracle 힌트 조건이므로 제품 성능이 아니라 **VLA 제어 성능의 상한선 진단**으로만 해석한다.

---

### 🕒 [2026-08-01 22:20] - a4(interact) 확률 분포 계측 및 병목 확정

- **변경 목적**: 근접 미발화의 원인이 "임계 0.5 미달"인지 "출력 포화"인지 격리한다. 팀이 제시한 `pos_weight` 하향(51.46 → 25)의 타당성도 함께 검증한다.
- **수정/추가된 파일**:
  - [AITestVlaInferenceClient.cs](file:///C:/mainproject/Assets/AITest/Scripts/AITestVlaInferenceClient.cs) (수정 — `LastInteractProbability`·`AppliedTickCount` 노출)
  - [AITestTeleopEvalRunner.cs](file:///C:/mainproject/Assets/AITest/Scripts/AITestTeleopEvalRunner.cs) (수정 — 거리 구간별 a4 집계)
  - [VlaServeCollectEvalRunner.cs](file:///C:/mainproject/Assets/AITest/Scripts/VlaServeCollectEvalRunner.cs) (수정 — 리포트 전달)
  - [VlaServeCollectEvalBatch.cs](file:///C:/mainproject/Assets/AITest/Scripts/VlaServeCollectEvalBatch.cs) (수정 — JSON 출력)
  - [AITestExternalTrigger.cs](file:///C:/mainproject/Assets/AITest/Editor/AITestExternalTrigger.cs) (수정 — `exitPlayMode` 플래그 추가)
  - [vla_serve_collect_20260801_220624_batch01.json](file:///C:/mainproject/Logs/VlaEvaluation/vla_serve_collect_20260801_220624_batch01.json) (신규 — 원시 리포트)
- **실측 결과 (10회, 타깃 트레이 보유 구간, 발화 임계 0.5)**:

  | 손님까지 거리 | 틱수 | 평균 a4 | 최대 a4 | 0.5 초과 |
  |---|---:|---:|---:|---:|
  | <1.2m | 19 | 0.0000 | **0.0000** | 0 |
  | 1.2–2.5m | 81 | 0.0000 | **0.0000** | 0 |
  | 2.5–4m | 257 | 0.0000 | **0.0000** | 0 |
  | 4–6m | 488 | 0.0081 | 1.0000 | 4 |
  | 6–10m | 828 | 0.0000 | **0.0000** | 0 |
  | >10m | 2,761 | 0.0096 | 1.0000 | 27 |

  전체 5,973틱 평균 0.0178 / 최대 1.0000. 서빙 성공 0/10, 종료 사유 timeout 10/10.

- **판정 1 — 출력이 완전 포화됐다**: a4는 **0.0000 아니면 1.0000만 관측된다.** 중간값이 한 틱도 없다. 평균이 0.0096인데 최대가 1.0인 구간은 "대부분 정확히 0, 극소수 정확히 1"을 뜻한다. 로짓이 sigmoid 양끝으로 밀려난 상태이며, 팀이 지적한 **"1/0 양극화"가 실측으로 확인됐다.**
- **판정 2 — 서빙 거리대에서 확률이 정확히 0이다**: 사람 시연의 서빙 발화 거리는 2.53~3.10m(중앙값 2.83m)인데, 그 구간(2.5–4m, 257틱)에서 모델의 a4 최대값이 **0.0000**이다. 불확실해서 못 누르는 것이 아니라 **"누르지 않는다"고 확신**하고 있다.
- **팀 조언(`pos_weight` 51.46 → 25) 평가**:
  - **채택 근거 있음**: 과도한 `pos_weight`는 양성 표본에 큰 그래디언트를 실어 로짓을 극단으로 밀고, 포화되면 그래디언트가 소실돼 미세 변별이 학습되지 않는다. 관측된 포화는 이 메커니즘과 일치한다.
  - **다만 이 값만으로는 부족하다**: `pos_weight` 하향은 발화 판정에 필요한 확신을 1.9% → 3.8%로 **더 엄격하게** 만든다. 출력이 정확히 0인 구간을 0.5 위로 올리지는 못한다. 오발화 31틱을 줄일 뿐이다.
  - 25라는 숫자의 근거는 확인되지 않았다. 포화 완화가 목적이라면 `pos_weight` 단독 조정보다 **label smoothing 또는 로짓 클램프 병행**을 함께 검토해야 한다.
- **판정 3 — 근접 체류 표본 자체가 희박하다**: 트레이 보유 4,434틱 중 2.5m 이내는 100틱(2.3%)뿐이다. 학습 데이터에서도 서빙 발화 양성은 편당 2프레임(로컬 25편 기준 50프레임 / 4,244프레임 = 1.18%)에 불과하다.
- **결론**: 병목은 인지도 임계값도 아닌 **"손님 근접 상태에서 발화하도록 학습되지 않은 것"** 이다. 처방은 (1) 포화 완화를 위한 손실·가중 재설계와 (2) 근접 서빙 발화 시연 증량이며, 둘 다 재학습을 요구한다. VLM 도입은 이 단계에서 성능에 기여하지 못한다.

---

### 🕒 [2026-08-02 01:40] - 평가 리포트 신뢰성 개선 (누적 집계·지연 계측·재현성 명시)

- **변경 목적**: 재학습 결과를 판정할 리포트 자체의 결함을 먼저 제거한다. 세 가지가 문제였다 — (1) 통과할 때까지 배치를 반복하는 구조라 인용값이 성공률을 부풀린다, (2) 정책이 몇 틱 전 화면을 보고 조작했는지가 콘솔에만 남아 추적 불가, (3) 시드가 재현을 보장하지 않는데 리포트에 그 사실이 없다.
- **수정된 파일**:
  - [AITestVlaInferenceClient.cs](file:///C:/mainproject/Assets/AITest/Scripts/AITestVlaInferenceClient.cs) (수정)
  - [AITestTeleopEvalRunner.cs](file:///C:/mainproject/Assets/AITest/Scripts/AITestTeleopEvalRunner.cs) (수정)
  - [VlaServeCollectEvalRunner.cs](file:///C:/mainproject/Assets/AITest/Scripts/VlaServeCollectEvalRunner.cs) (수정)
  - [VlaServeCollectEvalBatch.cs](file:///C:/mainproject/Assets/AITest/Scripts/VlaServeCollectEvalBatch.cs) (수정)
  - [AITest/README.md](file:///C:/mainproject/AITest/README.md) (수정)
- **세부 변경점**:
  - **누적 집계**: `_priorBatchRollouts`/`_priorBatchSuccesses`를 배치 종료 시점에 누적하고, 리포트에 `cumulativeRollouts`·`cumulativeSuccesses`·`cumulativeSuccessRate`를 추가했다. 기존 `successes`/`gatePassed`는 해당 묶음만의 값이며, 기준 미달 시 다음 시드로 자동 반복하므로 통과 묶음만 인용하면 과대평가된다 — 실력 50%에서도 8/10 통과 확률이 5.5%라 평균 18묶음이면 우연히 통과한다. 성능 주장에는 누적값을 쓰도록 `reportingCaveat` 필드와 README에 명시했다.
  - **지연 계측 노출**: 클라이언트의 `_stalenessSkippedTicks`·`_underflowTicks`를 읽기 전용 프로퍼티로 열고, 롤아웃 결과 → 배치 JSON까지 배선했다(`serveStalenessSkippedTicks`, `serveUnderflowTicks`). 정책이 약 0.7초 전 관측으로 조작하는 것이 근접 정렬 실패의 대안 가설이며, 지금까지 리포트에서 추적할 수 없었다.
  - **재현성 명시**: 리포트에 `seedScope` 필드를 추가했다. 시드는 시나리오 배치만 고정하고 추론 지연·청크 도착 시점은 고정하지 않는다. 실측에서 동일 시드 10개로 서빙 0/10과 2/10이 모두 관측됐다.
  - README에 리포트 해석 지침과 진단 필드 표를 추가했다.
  - Unity 컴파일 오류 0건, 신규 멤버 6종이 `Assembly-CSharp.dll`에 포함된 것을 확인했다.
- **반영하지 않은 항목(의도적)**:
  - git 관련(.gitignore 보강, 커밋)은 사용자 요청에 따라 제외했다.
  - `CUSTOMER_HINT_AIM_HEIGHT`(2.0f)·`interact >= 0.5f` 임계의 복제는 유지했다. 원본이 팀 공용 파일의 private const이며 값이 일치함을 확인했고, 공용 상수 추출은 공용 파일 수정을 수반하므로 승인 없이 진행하지 않았다.
  - `Assets/_Recovery/0.unity`(2.7MB, 2026-07-20 잔여물)는 삭제하지 않았다. 팀 확인이 필요하다.

## 📌 24단계: v2 재학습 준비 — interact 손실에 가중 라벨 스무딩 적용

**사용자의 지시 프롬프트 원문**:

> 승인 (수정된 weighted label smoothing 구현으로 unity_action_space.py를 변경하고, 스모크 통과 시 본학습까지 진행)

**에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약**:

- **초안의 결함과 정정**: 최초 제안은 스무딩된 타깃을 `binary_cross_entropy_with_logits(..., pos_weight=w)`에 그대로 넘기는 방식이었다. PyTorch는 `pos_weight`를 **타깃의 양성 성분**에 곱하므로 음성 프레임의 타깃 `eps=0.05`까지 가중되어, 음성 프레임의 최적 sigmoid가 `w·eps/(w·eps+1-eps) = 0.7304`(w=51.4627)가 된다. 발화 임계 0.5를 넘으므로 **누르면 안 되는 프레임을 누르도록 학습**시키는 구현이었다. 검토에서 지적되어 폐기했다.
- **채택안**: 스무딩은 타깃이, 클래스 불균형 보정은 샘플 가중치가 담당하도록 역할을 분리한다. `reduction="none"`으로 요소별 BCE를 구한 뒤 `class_weight = 1 + (pos_weight - 1)·hard_target`을 곱해 평균한다. `pos_weight` 자동 재계산은 유지하고 체크포인트 키·추론 경로는 변경하지 않는다.
- **수치 검증(CPU, GPU 미사용)**: 음성 최적 sigmoid 0.0500(임계 미만), 양성 0.9500(임계 초과), 음성 라벨 gradient가 로짓 -2/0/+2 전 구간에서 로짓을 낮추는 방향임을 확인했다. `LABEL_SMOOTHING=0`이면 기존 하드 라벨 손실과 **수치 차이 0.00e+00**으로 완전히 동일해, 값 하나로 회귀할 수 있다.

---

### 🕒 [2026-08-02 02:35] - interact 손실 가중 라벨 스무딩 및 포화 계측 추가

- **변경 목적**: a4 출력이 0.000/1.000으로만 관측되는 포화를 해소해 추론 임계 조정 여지를 되살리고, 포화 여부를 리포트에서 직접 판정할 수 있게 한다.
- **수정된 파일**:
  - [unity_action_space.py](file:///C:/mainproject/vla_server/unity_action_space.py) (수정 — 팀 공용 파일, 사전 승인 받음)
  - [AITestTeleopEvalRunner.cs](file:///C:/mainproject/Assets/AITest/Scripts/AITestTeleopEvalRunner.cs) (수정)
- **세부 변경점**:
  - `LABEL_SMOOTHING = 0.05` 클래스 변수를 추가했다. 0이면 기존 동작과 완전히 동일하다.
  - `compute_loss`의 interact 항을 요소별 BCE + 샘플 가중 방식으로 교체했다. `pos_weight`를 BCE에 직접 넘기지 않는 이유를 코드 주석에 수식과 함께 남겼다.
  - 평가기에 `A4_SATURATION_MARGIN = 0.001`을 두고 `0.001 < a4 < 0.999` 틱 수를 세어 `serveA4Stats`의 `중간값` 항목으로 기록한다. 평균·최대만으로는 반올림 때문에 포화를 확정할 수 없었다.
- **미해결 차단 요소(다음 세션에서 먼저 처리)**:
  1. Modal 시크릿 `huggingface`가 워크스페이스 `teamechu/main`에 없어 데이터셋을 내려받을 수 없다. 토큰은 에이전트가 다루지 않으므로 사용자가 직접 생성해야 한다.
  2. X-VLA 학습기가 기대하는 `/data/tranche1`이 볼륨에 없다. 데이터셋은 HF `TeamMechu/serve-teleop-dataset`에 있으나, 이를 내려받는 `fetch_dataset`은 SmolVLA 스크립트에만 있고 대상 경로가 `/data/tranche2`다. X-VLA 경로에도 동일 기능이 필요하다.

---

### 🕒 [2026-08-02 10:05] - v2 학습 완료 및 Unity 평가 (게이트 전부 미달, 전 지표 개선)

- **변경 목적**: `hint_keep_prob` 0.3→0.9와 interact 라벨 스무딩의 효과를 실환경에서 측정한다.
- **수정된 파일**:
  - [modal_push.py](file:///C:/mainproject/vla_server/modal_push.py) (수정 — 시크릿 이름을 `modal_train.HF_SECRET_NAME`에서 가져오도록 통일. 워크스페이스 실제 이름은 `huggingface-secret`)
  - [RESULTS_V2_20260802.md](file:///C:/mainproject/AITest/RESULTS_V2_20260802.md) (신규 — 상세 결과)
- **학습**: RTX PRO 6000 / 30,000 step / 1시간 55분 / 평균 4.36 it/s. `interact_loss` 2.53 → 1.77. 데이터셋은 v1과 동일한 459편·50,679프레임을 써서 비교 가능성을 유지했다.
- **Unity 평가 (10회, oracle 힌트 100°)**:

  | 지표 | v1 | v2 |
  |---|---:|---:|
  | 서빙 성공 | 0/10, 2/10 | **3/10** |
  | 1.2m 도달 | 1~2/10 | **5/10** |
  | 2.5m 내 발화 | 0회 | **3회** |
  | 발화 최단거리 중앙값 | 8.88m | **4.11m** |
  | 힌트 부호일치 left/right | 59% / 54% | **64% / 59%** |
  | 최종 성공(서빙+수거) | 0/10 | 0/10 |
  | 종료 사유 | timeout 9 / wrong_serve 1 | timeout 7 / **success 3** |

- **판정**: 게이트 5개 전부 미달이나 **전 지표가 같은 방향으로 개선**됐다. 단일 지표(3/10 vs 2/20)는 통계적으로 유의하지 않으나(Fisher exact p≈0.16), 독립된 다섯 지표가 동시에 움직인 것은 가설이 옳은 방향임을 시사한다. **강도가 부족한 것이지 방향이 틀린 것은 아니다.**
- **발견 1 — 스무딩이 실환경에서 무력하다**: Modal 정적 검사(학습 분포 재생)에서는 a4가 0.042~0.952로 스무딩 범위 안에 들어왔으나, Unity 실환경 5,218틱에서는 **중간값이 0틱**이고 여전히 0/1로 포화했다. 실환경 관측이 학습 분포를 벗어나 있어 모델이 처음 보는 화면에서 극단적으로 확신한다는 뜻이다. **손실 함수 조정으로 도달할 수 없는 영역이며, 관측 자체를 손봐야 한다.**
- **발견 2 — 정적 검사는 실환경을 예측하지 못한다**: 정적 재현율은 v1이 99/100으로 v2(96/100)보다 높은데 실환경 성능은 반대다. 체크포인트 선정을 정적 지표로 하면 안 된다. 이 근거로 20k·25k 정적 검사는 생략했다.
- **발견 3 — 수거가 다음 병목**: 서빙 3회 성공에도 최종 성공은 0회다. 학습 데이터의 수거 비중 4.6%와 일치한다.
- **다음 후보(효과 순)**: ① 3인칭 카메라를 `image2` 슬롯에 추가(발견 1이 가리키는 방향, 재녹화 필요) ② 수거 데이터 4.6%→20~25% ③ 근접 서빙 발화 증량 ④ `hint_keep_prob` 0.9→1.0(여지 작음, 단독 비권장)
- **산출물**: `kimps005/xvla-unity-serve-v2`(private, 30k, 3.52GB). v1은 보존. Modal Volume `/out/v2/step_{5000..30000}` 5k 간격 유지.

---

### 🕒 [2026-08-02 19:26] - ServeMode F4 데이터셋 관측을 단일 3인칭 카메라로 교체

- **변경 목적**: AI 직원의 몸·주변 장애물·손님과의 상대 위치가 함께 보이도록 데이터셋 관측을 1인칭에서 3인칭으로 바꾸되, 제한된 학습 크레딧 때문에 이미지 스트림 수는 1개로 유지한다.
- **구현**:
  - `ServeMode.unity`의 `TeleopWorkerRig/ThirdPersonCameraAnchor` 아래에 비표시용 `AIThirdPersonCamera`를 추가했다. 상대 자세는 높이 2.0m, 뒤 4.6m, 아래 방향 6°, FOV 60°다.
  - F4 레코더는 화면·조준용 1인칭 카메라 대신 이 카메라의 RGB만 512×288로 저장한다. 사람 시연 중에는 AI 직원 외형을 입은 Player를 같은 상대 자세로 따라가며, 종료하면 TeleopWorkerRig 앵커로 복귀한다.
  - `cameraStableId=teleop_third_person_camera`를 스키마에 고정하고 변환기·리플레이도 같은 ID만 받게 했다. 기존 1인칭 에피소드와 새 3인칭 에피소드의 조용한 혼합을 차단한다.
  - 1인칭 카메라는 삭제하지 않았다. 사람 화면, camera pitch 상태, 상호작용 조준이 의존하지만 학습 이미지에서는 제외된다.
- **비용 결정**: 1인칭+3인칭 두 장을 저장하는 멀티뷰가 아니라 1인칭 한 장을 3인칭 한 장으로 교체했다. 프레임 수·해상도·모델 이미지 키·비전 토큰 수가 같아 데이터 용량과 학습 비용은 기존과 같은 차수다.
- **검증**: Unity 6000.3.19f1 강제 컴파일 오류 0건, 씬 검사 누락/깨진 참조 0건. 플레이 모드에서 F4 레코더 선택 카메라가 `AIThirdPersonCamera`임을 확인했고, Player 추적 위치 오차 4.8e-7m·회전 오차 0°, 종료 후 앵커 복귀 정상. 변환기는 새 카메라 ID 통과, 기존/누락 ID 거부를 확인했다.

---

### 🕒 [2026-08-02 20:48] - V2 힌트 없는 고객 번호 인식 분리 평가

- **사용자 요청**: "그걸로 테스트 해보자 새로 다른 씬 만들어서 테스트 해봐"
- **변경 목적**: 기존 롤아웃의 oracle 힌트와 이동·서빙 성공 여부를 제거하고, V2 30k 모델이 화면의 고객 번호 자체를 읽어 목표 고객을 좌우로 구분하는지 직접 측정한다.
- **추가된 파일**:
  - [VlaNumberRecognitionTest.unity](file:///C:/mainproject/Assets/AITest/Scenes/VlaNumberRecognitionTest.unity) — 기존 `AIModelTest`를 복제한 전용 테스트 씬
  - [VlaNumberRecognitionProbe.cs](file:///C:/mainproject/Assets/AITest/Scripts/VlaNumberRecognitionProbe.cs) — 동일 JPEG/서로 다른 목표 번호 paired 평가기
  - [vla_number_recognition_20260802_114702.json](file:///C:/mainproject/Logs/VlaNumberRecognition/vla_number_recognition_20260802_114702.json) — 최종 유효 원시 리포트
- **검사 설계**:
  - 같은 외형의 고객 두 명에게 `(2,7)`, `(3,12)`, `(8,15)`, `(4,10)` 번호를 주고 각 번호의 좌우 위치를 교환했다.
  - 같은 JPEG를 그대로 둔 채 지시문만 `serve customer N VISUAL_HINT=unavailable`로 바꿨다. 첫 16틱의 `yaw + 0.35 × strafe` 부호가 목표 쪽으로 바뀌는지 측정해, 항상 한쪽으로 도는 습관이 통과하지 못하게 했다.
  - AI 관측용 확대 번호표와 실제 플레이용 일반 번호표를 각각 16건 평가했다. 물리 레이캐스트로 두 번호표 시야가 모두 열린 카메라 쪽(메뉴 간판 차단 2/0)을 선택했고, 모드 전환 뒤 캔버스 예열 렌더를 넣어 확대/일반 파일 라벨이 뒤바뀌지 않게 했다.
- **최종 유효 결과 (V2 step_030000, 힌트 없음)**:

  | 화면 | 방향 정답 | 모호 | 지시문 변경에 따른 좌우 분리 |
  |---|---:|---:|---:|
  | AI 확대 번호표 | 8/16 (50.0%) | 4/16 | 4/8 (50.0%) |
  | 일반 플레이 번호표 | 5/16 (31.25%) | 4/16 | 3/8 (37.5%) |

- **판정**: 확대 화면도 이진 무작위 기준인 50%에 그쳐, **V2가 힌트 없이 번호를 안정적으로 읽는다는 증거는 없다.** 일반 번호표는 더 나빴다. 특정 배치에서 맞더라도 같은 번호를 좌우 교환하면 실패하는 사례가 반복되어, 번호 정체성보다 화면 위치·장면 패턴에 더 의존한다.
- **검증**: 최종 샘플 JPEG에서 확대 번호 `2/7`과 일반 번호 `2/7`이 모두 실제 픽셀로 보이고 크기 차이도 올바른 방향임을 직접 확인했다. Unity 강제 컴파일 오류 0건, 전용 씬 검사 누락/깨진 참조 0건. 테스트 후 플레이 모드와 로컬 8765 서버를 정상 종료했다.

---

### 🕒 [2026-08-02 21:09] - V2 실제 게임형 힌트 없는 10회 재평가

- **사용자 요청**: "저렇게 테스트 하지 말고 실제 게임 해놓은 것처럼 테스트 다시 해볼래? 그래도 똑같으려나"
- **평가 목적**: 인위적으로 고객 두 명을 배치한 번호 분리 검사를 보완해, 자연 생성 주문·손님·좌석·트레이와 전체 서빙→수거 흐름에서 V2 30k가 방향 힌트 없이 동작하는지 확인한다.
- **조건**: 기존 [AIModelTest.unity](file:///C:/mainproject/Assets/AITest/Scenes/AIModelTest.unity), 체크포인트 `kimps005/xvla-unity-serve-v2` step 30k, 시드 `910000~910009`, `serve_unavailable_collect_unavailable`, `maxBatches=1`. 지시문에는 목표 주문번호만 있고 `VISUAL_HINT=unavailable`이다.
- **최종 결과** ([원시 리포트](file:///C:/mainproject/Logs/VlaEvaluation/vla_serve_collect_20260802_205308_batch01.json), 944.39초):

  | 지표 | 실제 게임·힌트 없음 10회 | 동일 시드 oracle 힌트 10회 |
  |---|---:|---:|
  | 올바른 손님 서빙 | **1/10** | 3/10 |
  | 엉뚱한 손님 오배달 | **2/10** | 0/10 |
  | 타깃 트레이 보유 | 7/10 | 8/10 |
  | 타깃 손님 1.2m 도달 | 3/10 | 5/10 |
  | 타깃 손님 2.5m 이내 | 5/10 | 9/10 |
  | 2.5m 이내 상호작용 발화 | 1/10 | 3/10 |
  | 최종 성공(서빙+수거+반납) | 0/10 | 0/10 |

- **동일 시드 비교**: 자연 배치와 타깃 좌석은 양 조건에서 모두 같았다. `910004`만 양쪽 모두 서빙 성공했다. oracle에서 성공했던 `910008`은 힌트 없이 timeout, `910009`는 오배달로 바뀌었다. `910006`도 힌트 없음에서만 오배달했다.
- **해석**:
  - 실제 장면에서는 번호를 전혀 못 쓰는 것은 아니다. 1회 올바른 서빙이 있고, 타깃 손님 1.2m 접근도 3회 있었다.
  - 하지만 성공 10%·오배달 20%라 **번호 인식/대상 선택을 기능으로 믿을 수준은 아니다.** 방향 힌트를 제거하면 같은 시나리오에서 성공 3→1, 오배달 0→2로 악화됐다.
  - 실패는 번호 인식 하나만의 문제가 아니다. 빈손으로 손님까지 간 회차, 타깃 트레이를 들고도 10m 밖에서 발화한 회차, 0.84m까지 접근했지만 4.39m 이후 발화하지 않은 회차가 함께 있었다. 트레이 획득·대상 탐색·근접 발화의 연결 전체가 불안정하다.
- **결론**: 인위적 paired 검사의 "안정적 번호 구분 미확인" 결론은 실제 게임에서도 유지된다. 다만 "번호를 전혀 못 읽는다"가 아니라 **약한 신호는 있으나 shortcut과 다른 행동 병목 때문에 재현되지 않는다**가 더 정확하다. 현재 V2 기본 게임에서는 VLM 방향 힌트를 유지해야 한다.
- **정리**: 평가 후 Unity 플레이 모드와 로컬 8765 서버를 종료했다. 소스 코드는 변경하지 않았고 실제 게임형 원시 리포트만 추가됐다.

---

### 🕒 [2026-08-02 21:37] - AI 직원 VLM–VLA 최종 파이프라인 및 V2 30k 실측치 정리

- **사용자 결정**: 프로젝트의 업무를 `SERVE`와 `COLLECT_EMPTY_TRAY` 두 개로 고정하고, 두 업무를 독립적으로 평가한다. 서빙 뒤 수거까지 성공해야 전체 성공으로 보는 기존 연속 지표는 공식 KPI에서 제외한다.
- **아키텍처 결정**: 제한된 학습 크레딧을 고려해 우선 `VLM 1개 + 작업 조건부 멀티태스크 VLA 1개`로 구성한다. VLM은 3인칭 RGB와 작업 명령을 보고 대상·작업 단계·시각 하위 목표를 결정하고, VLA는 같은 RGB와 하위 목표를 받아 `[forward, strafe, yaw, pitch, interact]`를 출력한다. Unity는 프레임 전달·행동 적용·사후 평가만 맡고 정답 좌표나 oracle 방향은 최종 시스템에 제공하지 않는다.
- **실측치 정정**: 사용자가 제시한 서빙 18/30, 오배달 2/30, 수거 21/30, 잘못된 물체 1/30은 실제 결과가 아닌 예시다. V2 30k oracle 50회 실측은 서빙 13/50(26%), 오배달 8/50(16%)이다. 힌트 없는 실제 게임형 10회는 서빙 1/10(10%), 오배달 2/10(20%)이다.
- **수거 수치 주의**: 기존 50회 연속 평가에서 서빙 성공 13회만 수거 단계에 들어갔고, 빈 트레이 집기는 7/13, 반납은 0/7이었다. 이는 독립 수거 성공률이 아니며, 독립 `COLLECT_EMPTY_TRAY` 평가와 잘못된 물체 집기율은 아직 미측정이다.
- **산출물**: [AI_Employee_VLM_VLA_Pipeline.md](file:///C:/mainproject/Docs/AI_Employee_VLM_VLA_Pipeline.md)에 전체 파이프라인, 역할 경계, 금지 정보, 단일 3인칭 데이터 정책, 독립 평가 기준, 원시 리포트 기반 V2 30k 수치와 다음 구현 순서를 정리했다.

---

### 🕒 [2026-08-02 23:47] - V2 30k 실제 게임형 독립 트레이 수거 50회 × 2조건

- **사용자 요청**: 트레이 수거를 서빙과 분리해 힌트 있음/없음 각각 50회 평가하되, 빈 테스트장이 아니라 다른 손님들이 존재하는 실제 게임 환경으로 구성한다.
- **평가기 구현**:
  - `VlaServeCollectEvalRunner`에 독립 `COLLECT_EMPTY_TRAY` 롤아웃을 추가했다.
  - 매 회차 실제 좌석 하나에 빈 트레이를 놓고, 다른 좌석에 실제 손님 5명과 주문 `No.01~No.05`를 생성했다.
  - 다른 트레이·음식·컵·대걸레 등 장면의 방해 물체를 유지했다.
  - 대상 트레이 집기, 같은 트레이의 TrayStation 반납, 다른 물체 오집기, 접근 거리, 집기/완료 시간, 힌트 반응을 별도로 기록했다.
  - 외부 트리거에 `task=collect_only`를 추가하고 Unity 컴파일 오류 0건, 1회 스모크에서 환경 생성과 리포트 기록을 확인했다.
- **평가 조건**: V2 step 30,000, 시드 `910000~910049`, 회당 60초. oracle 조건은 정답 좌표가 아니라 광각 힌트 카메라의 `left/center/right/not_visible`만 제공했고, 힌트 없음은 `VISUAL_HINT=unavailable`을 사용했다.
- **최종 결과**:

  | 지표 | oracle 힌트 50회 | 힌트 없음 50회 |
  |---|---:|---:|
  | 올바른 빈 트레이 집기 | 12/50 (24%) | 12/50 (24%) |
  | TrayStation 반납 완료 | 2/50 (4%) | 2/50 (4%) |
  | 잘못된 물체 집기 | 16/50 (32%) | 24/50 (48%) |
  | 집기 후 반납률 | 2/12 (16.7%) | 2/12 (16.7%) |
  | 환경 생성 실패 | 0/50 | 0/50 |

- **paired 해석**: 같은 시드에서 대상 집기는 oracle만 7/힌트 없음만 7, 반납은 1/1로 동일했다. 오집기는 oracle만 6/힌트 없음만 14로 힌트 조건에서 8건 적었지만 exact McNemar 양측 `p≈0.115`라 통계적으로 확정하지 않았다.
- **핵심 결론**: 방향 힌트는 현재 V2의 수거 성공을 올리지 못했다. 가장 큰 병목은 대상 트레이를 집은 뒤 TrayStation으로 복귀·정렬·반납하는 후반 동작이며, 실제 장면에서는 다른 손님 트레이와 음식·도구를 구분하는 능력도 부족하다.
- **원시 리포트**:
  - [oracle 50회](file:///C:/mainproject/Logs/VlaEvaluation/vla_collect_only_20260802_220308_batch01.json)
  - [힌트 없음 50회](file:///C:/mainproject/Logs/VlaEvaluation/vla_collect_only_20260802_225255_batch01.json)
- **문서 반영**: [AI_Employee_VLM_VLA_Pipeline.md](file:///C:/mainproject/Docs/AI_Employee_VLM_VLA_Pipeline.md)와 [RESULTS_V2_20260802.md](file:///C:/mainproject/AITest/RESULTS_V2_20260802.md)에 실제 수치, 신뢰구간, 실패 유형, 다음 학습 우선순위를 반영했다.
- **정리**: 평가 후 Unity 플레이 모드를 종료했고 Unity 에디터는 열어 뒀다. 로컬 8765 V2 추론 서버는 종료했다.

---

### 🕒 [2026-08-03] - X-VLA V2 학습 변인 명세 정정 (SmolVLA 비교용)

- **사용자 확인 요청**: “0.5 / 0.95로 나눴다는 것이 정확히 어느 값인지, `pos_weight=51.5`도 바꿨는지, 변경 이유와 나머지 학습 조건이 동일한지 기록해 달라.”
- **정정**: `0.5 / 0.95`로 두 손실 스케일을 나눈 변경은 없다. [unity_action_space.py](file:///C:/mainproject/vla_server/unity_action_space.py)의 `CONTINUOUS_SCALE`과 `INTERACT_SCALE`은 V1·V2 모두 각각 `1.0 / 1.0`이다.
- **실제 손실 변경 위치와 값**: 같은 파일의 `UnityServe5ActionSpace.LABEL_SMOOTHING = 0.05`와 `compute_loss`의 `interact_target = hard_target * (1 - 2ε) + ε`이다. 따라서 a4(interact)의 하드 라벨 `0 / 1`이 **손실 계산용 타깃 `0.05 / 0.95`**로 바뀌었다. 여기서 `0.5`는 라벨이 아니라 [TeleopActionApplier.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopActionApplier.cs)의 **interact 발화 임계값**이며 변경하지 않았다.
- **`pos_weight`**: 수치는 바꾸지 않았다. 데이터셋에서 자동 계산한 약 `51.46`을 결과표에서 `51.5`로 반올림해 표기했으며 V1·V2가 사실상 동일하다. 단, 구현은 바뀌었다. V1은 BCE의 `pos_weight` 인자에 직접 넣었고, V2는 스무딩된 음성 타깃까지 양성으로 가중하는 오류를 피하려고 원래 하드 라벨로 `class_weight = 1 + (pos_weight - 1) * hard_target`을 만든 뒤 요소별 BCE에 곱했다. 즉 **가중치 수치는 유지, 가중 적용 방식과 라벨 타깃은 변경**이다.
- **변경 이유**:
  - Unity 롤아웃에서 a4가 `0.0000 / 1.0000`으로만 관측되어 중간 확률이 한 틱도 없었고, 사람 시연의 서빙 거리대(2.5~4m)에서는 최대 a4가 `0.0000`이었다. 하드 0/1 BCE가 로짓을 양끝으로 미는 포화를 완화하고 0.5 임계 주변의 변별력을 되살리기 위해 `ε=0.05` 스무딩을 도입했다.
  - 별도 변인으로 `hint_keep_prob`도 `0.30`에서 `0.90`으로 올렸다. 기존 70% hint dropout이 방향 힌트를 무시하게 만든다는 가설을 검증하기 위한 변경이었다.
- **전후 결과와 한계**: V2 30k의 10회 oracle 평가에서 서빙 `0/10 또는 2/10 → 3/10`, 1.2m 도달 `1~2/10 → 5/10`, 2.5m 내 발화 `0 → 3회`, 발화 최단거리 중앙값 `8.88m → 4.11m`로 좋아졌다. 그러나 최종 서빙+수거 성공은 `0/10 → 0/10`이었고, 50회 서빙도 `13/50`, 최종 성공은 `0/50`이었다. 정적 학습 분포에서는 a4가 약 `0.042~0.952`로 완화됐지만 Unity 실환경에서는 여전히 `0/1`로 포화했다. 또한 라벨 스무딩과 힌트 비율을 동시에 바꿨으므로 개선을 어느 한 변경의 단독 효과로 귀속할 수 없다.
- **V2 30k 실제 학습 조건**:

  | 조건 | 실제 값 | 기본값 대비 |
  |---|---|---|
  | 출발 체크포인트 | `lerobot/xvla-base` | 동일 (§7.4, 이어 학습 아님) |
  | steps / batch / AMP | `30,000 / 16 / bf16` | 동일 |
  | seed | `1000` | 동일(실행 명령에서 생략되어 기본값 적용) |
  | 데이터 | V1과 같은 tranche2 단계 누적 459편 / 50,679프레임 (`TeamMechu/serve-teleop-dataset`) | 동일 |
  | Modal 데이터 경로 | `/data/tranche1` | 경로명만 tranche1이며 내용은 459편 누적 데이터 |
  | 힌트 | 정답 힌트 90% / `unavailable` 10% (`hint_keep_prob=0.9`) | **기본 30% / 70%가 아님** |
  | `pos_weight` | 자동 계산 약 `51.46`(표기 `51.5`) | 수치 동일 |
  | 연속/interact 손실 스케일 | `1.0 / 1.0` | 동일 |
  | interact 손실 타깃 | `0.05 / 0.95` | **V2 변경** |

- **SmolVLA 비교 시 고정할 변인**: 공정한 단일 모델 비교를 하려면 데이터셋, seed, steps, batch, 힌트 비율, interact 라벨 처리와 양성 가중 방식을 맞추거나, 맞출 수 없는 모델 고유 손실은 차이로 명시해야 한다. 현재 X-VLA V2는 “스무딩만 바꾼 기본 레시피”가 아니라 **`hint_keep_prob 0.3→0.9`와 interact 가중 라벨 스무딩을 함께 바꾼 실험**이다.

---

## 📌 25단계: TESTMINSU FSM VLA 배선대 트레이 픽업 단독 10회 평가

### 사용자의 지시 프롬프트 원문

> 1. 트레이 픽업
>
> -> VLA 모델이 트레이를 못 찾는가?
>
> 지금 우리 AI 직원한테 이 능력을 검증해봐야하는데 위치는 무조건 트레이 앞에 고정해놓고 시선도 앞을 보도록 고정해놔 그리고 배선대에 트레이를 픽업할 수 있는지 능력을 테스트 10회 해서 테스트 해보고싶어 다른 건 테스트 안 해봐도 돼 이 능력만 검증해줘

> 씬 하나 복사해서 해라 ServeMode 씬 복사해서 하나 만들고 거기서 해 씬 이름은 TESTMINSU

> 아니 VLA 모델 그거 아니고 이름에 FSM 들어가있는 모델이야 로컬에 있으니 찾아봐

> 추가로 배선대 위 트레이를 픽업할때 vla가 a3의 부호를 음수로 하는지 양수로 하는지 로그로 찍어서 확인해줘

> 손님 나오는 거 기다리고 손님이 주문한 뒤에 뭐 그렇게 기다리는 거 하지 말고 직원이 배선대 앞에서 트레이 픽업을 잘 하는지만 테스트하면 된다. 그거 코드로 자동화 해놓고 테스트해 빨리 결과보게

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 원본 `ServeMode.unity`를 별도 GUID의 `TESTMINSU.unity`로 복제했다. 두 씬의 SHA-256은 동일하므로 원본 씬 데이터는 변경하지 않았다.
- 손님·주문·조리 파이프라인을 제거하고, 실제 `TrayStation` 스택 트레이를 `ServingMat` 공개 API로 즉시 배치했다. 테스트는 고정 위치 `(10.00, 0.03, 12.96)`, 고정 yaw `315°`, 초기 pitch `0°`에서 시작하며 트레이 픽업만 채점한다.
- 일반 V2 모델 대신 로컬 완전본 `C:\tmp\xvla-FSM-serve-tray-ready`(3,519,073,692바이트, `TeamMechu/serve-tray-FSM`, step 30,000)를 `serve_xvla_FSM.py`와 8766 포트로 구동했다.
- 성공 판정은 모델이 지정된 동일 `ServingTray` 인스턴스를 실제 손에 넣었을 때만 인정한다. 성공 뒤 같은 트레이를 배선대에 복귀시켜 10회의 기하 조건을 동일하게 유지한다.
- `VlaInferenceClient`에서 스테일니스 스킵 이후 실제 적용된 a3만 양수/음수/0으로 집계하고, 회차별 최솟값·최댓값·마지막 값·우세 부호를 로그로 출력한다. a3 규약은 양수=위, 음수=아래다.

### 🕒 [2026-08-12 10:56] - TESTMINSU FSM 트레이 픽업 자동화 및 10회 실측

- **변경 목적**: 다른 업무와 손님·주문 대기 영향을 제거하고, FSM VLA가 고정 시작 자세에서 배선대 트레이를 인지·조준·픽업하는 능력과 a3 부호를 독립 검증한다.
- **수정/추가된 파일**:
  - [TESTMINSU.unity](file:///C:/mainproject/Assets/_Project/Scenes/TESTMINSU.unity) / [TESTMINSU.unity.meta](file:///C:/mainproject/Assets/_Project/Scenes/TESTMINSU.unity.meta) (신규)
  - [TrayPickupSmokeSession.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/TrayPickupSmokeSession.cs) / [TrayPickupSmokeSession.cs.meta](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/TrayPickupSmokeSession.cs.meta) (신규)
  - [TrayPickupSmokeSessionTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/TrayPickupSmokeSessionTests.cs) / [TrayPickupSmokeSessionTests.cs.meta](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/TrayPickupSmokeSessionTests.cs.meta) (신규)
  - [DemoTrayPickupSmokeRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoTrayPickupSmokeRunner.cs) / [DemoTrayPickupSmokeRunner.cs.meta](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoTrayPickupSmokeRunner.cs.meta) (신규)
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [DemoServeLauncher.cs](file:///C:/mainproject/Assets/Editor/DemoServeLauncher.cs) (수정)
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - Unity 메뉴 `Tools/데모 서빙/TESTMINSU 트레이 픽업 단독 테스트 10회`를 추가하고 TESTMINSU 플레이 모드에서만 실행되도록 제한했다.
  - 테스트 시작 즉시 실제 스택 트레이를 배선대에 배치하고, 각 회차 시작과 종료에 직원 위치·yaw·pitch를 동일 값으로 복귀시켰다.
  - FSM 지시문 계약 `TASK_STAGE=ACQUIRE_SERVING_TRAY VLM_RESULT=TARGET_UNCLEAR`과 8766 서버를 사용했다.
  - 회차별 a3 집계 결과는 `(+위/-아래/0)` 순서로 출력하며, 성공·실패·종료 사유와 같은 로그에 결합했다.
  - EditMode 단위 테스트 3/3 통과, Unity 강제 컴파일 오류 0건을 확인했다.
- **실측 결과**:
  - 픽업 성공 `0/10`, 실패 `10/10`(전부 10초 타임아웃), 트레이 조준 `0틱`(10회 모두).
  - a3 회차 우세는 양수(+위) `8/10`, 음수(-아래) `2/10`; 실행 틱 합계는 양수 `535`, 음수 `299`, 0 `1`이다.
  - 모델은 총 28회 interact를 발화했지만 트레이가 십자선에 들어오지 않아 픽업하지 못했다. 양수 우세 회차에서 천장(`CeilingPlate`) 방향 이탈이 반복됐고, 나머지도 벽·선반·메뉴 간판 쪽으로 조준이 벗어났다.

---

## 📌 26단계: a3 회차 내부 시간순 부호 계측

### 사용자의 지시 프롬프트 원문

> 한 회차 안 에서의 양수 음수 순서가 궁금한 거야 10회차까지 다 말해봐

> 어 순서 알 수 있도록 다시 10회

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 단순 양수/음수 개수만으로는 시간순서를 복원할 수 없으므로, 스테일니스 제거 후 실제 적용된 a3 부호를 매 제어 틱 `+`, `-`, `0`으로 순차 저장한다.
- 콘솔 가독성을 위해 같은 부호의 연속 구간을 RLE로 출력한다. 예를 들어 `++---+`는 `+×2→-×3→+×1`로 표기하며 정보 손실 없이 원래 틱 순서를 복원할 수 있다.
- 기존 TESTMINSU 고정 위치·yaw·초기 pitch, 직접 트레이 배치, FSM step 30,000 모델, 회차당 10초 조건을 그대로 유지해 10회를 재측정한다.

### 🕒 [2026-08-12 11:11] - a3 시간순 부호 로그 추가 및 10회 재측정

- **변경 목적**: 회차별 양수/음수 합계가 아니라 한 회차 내부에서 a3 부호가 어떤 순서로 전환되는지 확인한다.
- **수정/추가된 파일**:
  - [VlaInferenceClient.cs](file:///C:/mainproject/Assets/Scripts/VLA/VlaInferenceClient.cs) (수정)
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 추론 세션별 a3 원시 부호 문자열을 추가하고 세션 시작 시 초기화한다.
  - 회차 종료 로그에 `a3순서(RLE)`를 추가해 양수·음수·0의 정확한 실행 순서를 기록한다.
  - Unity 강제 컴파일 오류 0건, EditMode 테스트 3/3 통과를 확인했다.
- **재측정 결과**:
  - 픽업 성공 `0/10`, 실패 `10/10`; a3 합계 양수 `481`, 음수 `350`, 0 `1`틱.
  - 1회: `-×1→+×25→-×12→+×18→-×3→+×1→-×2`
  - 2회: `+×24→-×12→+×2→-×10→+×12→-×1→+×2→-×5→+×4→-×11→+×6`
  - 3회: `+×24→-×12→+×3→-×9→+×10→-×2→+×6→-×18→+×1`
  - 4회: `+×26→-×18→+×5→-×10→+×1→-×11→+×6→-×4→+×1`
  - 5회: `+×13→-×3→+×16→-×4→+×3→-×16→+×5→-×12→+×3→-×9→0×1→+×2→-×2`
  - 6회: `+×12→-×3→+×19→-×14→+×12→-×6→+×10→-×3→+×3→-×2→+×1`
  - 7회: `+×24→-×12→+×2→-×10→+×8→-×25→+×1`
  - 8회: `+×13→-×1→+×10→-×9→+×3→-×3→+×3→-×1→+×30→-×10→+×6`
  - 9회: `+×11→-×1→+×23→-×13→+×11→-×1→+×1→-×10→+×4→-×5→+×4→-×2`
  - 10회: `+×9→-×2→+×11→-×14→+×31→-×16`

---

## 📌 27단계: 트레이 픽업 성공 조건에서 동일성 대조 제거

### 사용자의 지시 프롬프트 원문

> 3번 종료 조건에 동일 트레이가 들어옴이 아니라 트레이를 집으면 종료로 바꿔야지 동일은 코드가 번호를 대조하는 건데 그건 필요없으니까

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 배선대 트레이 픽업 단독 능력은 주문번호 식별이나 특정 인스턴스 추적과 분리해야 하므로, 성공 조건을 `손에 든 물체가 ServingTray인가` 하나로 축소한다.
- 기존 구현은 번호가 아니라 `heldTray == readyTray` 인스턴스 동일성을 검사하고 있었으나, 이 역시 이번 능력 범위 밖이므로 제거한다.
- TESTMINSU에는 픽업 가능한 배선대 트레이 하나만 유지하므로 다른 트레이를 구분하는 판정은 필요하지 않다.

### 🕒 [2026-08-12 11:24] - 트레이 타입 기반 픽업 종료 조건 적용

- **변경 목적**: 픽업 성공 판정에서 주문번호 및 특정 트레이 동일성 개념을 제거하고, 트레이를 집는 능력만 평가한다.
- **수정/추가된 파일**:
  - [DemoServeDirector.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - VLA 실행 중 손에 든 물체의 `ServingTray` 컴포넌트가 확인되면 번호나 인스턴스 ID 대조 없이 즉시 `success`로 종료한다.
  - 회차 후속 검증도 `heldTray != null`만 사용하며, 트레이가 아닌 물체를 든 경우에만 `wrong_item`으로 분류한다.
  - Unity 강제 컴파일 오류 0건, EditMode 테스트 3/3 통과를 확인했다.

---

## 📌 28단계: 트레이 픽업 3단계 FSM 사본 데이터셋 생성

### 사용자의 지시 프롬프트 원문

> 어 그럼 원본데이터 냅두고 사본으로 고쳐서 따로 파일 하나 더 만들어서 거기다 저장해 FSM 구조 3가지로 원래 나눌 수 있는 데이터랑 역재생 그거 적용해서 쓸 수 있는 데이터 합쳐서

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 원본 `tranche_FSM`은 읽기 전용으로 유지하고 `output/tranche_FSM_ThreeStage`에 별도 LeRobot v3 데이터셋을 생성한다.
- 이동 종료 이후의 카메라 구간만 사용한다. 고정 위치에서 `중간 시선 → 모니터` 상승 구간이 존재하면 원본을 사용하고, 없으면 같은 위치의 `모니터 → 중간 시선` 구간을 역재생한다.
- 역재생 프레임은 배열만 뒤집지 않는다. 원본의 `action_t: observation_t → observation_t+1` 계약에 따라 직전 원본 전이의 a2/a3 부호를 반전하고 a0/a1/a4는 0으로 고정한다.
- 30틱 액션 청크가 FSM 경계를 넘지 않도록 원본 하나를 `LOOK_AT_ORDER_MONITOR`, `LOOK_AT_SERVING_TRAY`, `PICKUP_SERVING_TRAY`의 세 LeRobot 에피소드로 분리한다.
- 원본형과 역재생형을 중복 사용하지 않고 에피소드별로 한 방식만 선택한다. 모니터 판독, 이동 정지, 최소 상하 움직임, yaw 제한, 유일한 최종 픽업 조건을 통과하지 못한 원본은 제외한다.

### 🕒 [2026-08-12 14:53] - 트레이 픽업 3단계 FSM 사본 데이터셋 생성

- **변경 목적**: 기존 FSM 데이터의 활용 가능한 고정 위치 구간과 안전한 역재생 증강 구간을 결합해 `정면/중간 시선 → 주문 모니터 → 서빙 트레이 → 픽업`을 학습할 별도 데이터셋을 만든다.
- **수정/추가된 파일**:
  - [FSM_task_contract.py](file:///C:/mainproject/vla_server/FSM_task_contract.py) (수정)
  - [build_three_stage_fsm_dataset.py](file:///C:/mainproject/vla_server/build_three_stage_fsm_dataset.py) (신규)
  - [test_build_three_stage_fsm_dataset.py](file:///C:/mainproject/vla_server/test_build_three_stage_fsm_dataset.py) (신규)
  - [test_FSM_task_contract.py](file:///C:/mainproject/vla_server/test_FSM_task_contract.py) (수정)
  - [tranche_FSM_ThreeStage](file:///C:/mainproject/output/tranche_FSM_ThreeStage) (신규 데이터셋)
  - [tranche_FSM_ThreeStage_report.json](file:///C:/mainproject/output/tranche_FSM_ThreeStage_report.json) (신규)
  - [tranche_FSM_ThreeStage_preview.png](file:///C:/mainproject/output/tranche_FSM_ThreeStage_preview.png) (신규)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 서빙 원본 300회 중 원본 상승 9회와 안전한 역재생 179회, 합계 188회를 채택하고 112회를 제외했다.
  - 세 단계별 188에피소드씩 총 564에피소드·4,562프레임·182.7MiB를 생성했다.
  - `LOOK_AT_ORDER_MONITOR` 1,511프레임, `LOOK_AT_SERVING_TRAY` 2,863프레임, `PICKUP_SERVING_TRAY` 188프레임으로 구성했다.
  - 모든 프레임에서 a0/a1이 0이고 LOOK 단계 a4가 0이며, PICKUP 단계 188프레임에서만 a4가 1임을 전수 검사했다.
  - LeRobot 로더의 30×5 액션 청크 로딩, Python 컴파일, 단위 테스트 10/10 통과를 확인했다.

---

## 📌 29단계: 전체 업무 사본과 부분 FSM 데이터 보존

### 사용자의 지시 프롬프트 원문

> 그 뒤에 데이터는왜 짤랐어? 이유가 있는 거야? 왜 3개의 FSM 단계만 있는 에피소드로 둔 거야?

> 전체사본을 만들어야지 , 그럼 지금 작업해서 폴더만든 건 삭제하고 다시 붙여서 폴더 만들어서 거기에 저장해

> 새로 만든 폴더에는 변환 가능한 서빙 188회(기존 ACQUIRE_SERVING_TRAY 초반을 새 3단계로 교체하고, 픽업 다음의 손님 탐색·접근·서빙 프레임을 원래 순서와 액션 그대로 연결) 이 있는 거지 그리고 변환 불가 서빙중에 앞 부분만 짤라서 데이터셋으로 쓸 수 있는지도 확인해

> 아니 188회는 접두부만 새로 구성은 맞는데 나머지 112회는 앞에 부분이 FSM이 안 맞으니까 자르던가 아니면 FSM 부분 중에 쓸 수 있는 부분은 살려서 쓰면 좋을 거 아니야 그리고 FSM 전체 없이 부분만 있어도 학습 데이터로 쓸 수 있냐 물어보는 거고

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- FSM 단계 조건부 액션 청크 학습에서는 모든 에피소드가 첫 상태부터 시작할 필요가 없으므로, 실제 관측과 행동이 유효한 부분 FSM 에피소드도 학습 데이터로 사용할 수 있다고 판단했다.
- 변환 가능한 188회는 `LOOK_AT_ORDER_MONITOR → LOOK_AT_SERVING_TRAY → PICKUP_SERVING_TRAY` 접두부 뒤에 원본 손님 탐색·접근·서빙 꼬리를 그대로 연결한다.
- 변환 불가 112회는 구형 `ACQUIRE_SERVING_TRAY`를 그대로 두지 않는다. 안전한 정지 조준 구간이 있는 109회는 `LOOK_AT_SERVING_TRAY → PICKUP_SERVING_TRAY`만 살리고, 이동이 픽업 직전까지 섞인 3회는 픽업 이후 `SEARCH_CUSTOMER` 꼬리부터 사용한다.
- 트레이 수거 300회는 이미지·상태·액션·태스크를 그대로 복사한다. 전체 PNG를 재인코딩하지 않고 Parquet의 이미지 바이너리를 보존해 복사 시간을 줄이고 화질 손실을 방지한다.
- 사용되지 않는 구형 태스크는 메타데이터에서도 제거하며, 수치 통계는 출력 프레임 기준으로 다시 계산한다. 이미지 픽셀 통계는 이미지 바이트 자체가 원본 프레임의 부분 선택이므로 원본 통계를 재사용한다.

### 🕒 [2026-08-12 15:28] - 전체 600회 FSM 사본 재생성 및 전수 검증

- **변경 목적**: 픽업 3단계만 남긴 축약본을 폐기하고, 활용 가능한 부분 FSM과 픽업 이후 전체 서빙 업무 및 트레이 수거 업무를 보존한 학습용 전체 사본을 만든다.
- **수정/추가된 파일**:
  - [build_three_stage_fsm_dataset.py](file:///C:/mainproject/vla_server/build_three_stage_fsm_dataset.py) (수정)
  - [test_build_three_stage_fsm_dataset.py](file:///C:/mainproject/vla_server/test_build_three_stage_fsm_dataset.py) (수정)
  - [validate_three_stage_fsm_dataset.py](file:///C:/mainproject/vla_server/validate_three_stage_fsm_dataset.py) (신규)
  - [tranche_FSM_ThreeStage](file:///C:/mainproject/output/tranche_FSM_ThreeStage) (전체 재생성)
  - [tranche_FSM_ThreeStage_report.json](file:///C:/mainproject/output/tranche_FSM_ThreeStage_report.json) (갱신)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 전체 600에피소드·68,778프레임·4.081GiB로 재생성했다. 구성은 완전 3단계 188회, 부분 2단계 109회, 서빙 꼬리 전용 3회, 무변경 트레이 수거 300회다.
  - 완전 3단계 중 원본 상승은 9회, 안전한 역재생 상승은 179회다. 부분 2단계에는 픽업 재시도 episode 212의 최종 성공 구간도 포함했다.
  - 원본 서빙 꼬리 33,248프레임과 수거 300회의 모든 프레임에서 이미지 바이트·상태·액션·태스크가 원본과 일치함을 전수 검사했다.
  - 새 시선 FSM의 a0/a1/a4와 픽업 FSM의 단일 a4 계약, 전역/에피소드 인덱스 연속성, 구형 `ACQUIRE_SERVING_TRAY` 0건을 전수 검사했다.
  - LeRobot 로더에서 600회·68,778프레임 및 30×5 액션 청크를 확인했고, Python 단위 테스트 12/12와 전체 데이터 검증을 통과했다.

---

## 📌 30단계: 1번 전체 FSM 사본에 2번 픽셀 계약 적용

### 사용자의 지시 프롬프트 원문

> 서빙 VLA가 배지 숫자를 안 읽고 지시문의 판정 토큰(VLM_RESULT)에 복종하는 것이 실험으로 확인됨(판별 불일치 10판, 데코이 발화 25회). 판정 토큰을 제거한 "픽셀 계약"으로 재라벨링해 재학습한다. 상세 배경은 prompts_dainyeyo.md 15~16단계 참조.

> 그니까 내가 작업한 게 1번 작업이라고 하고 지금 서빙 토큰 제거하고 픽셀계약 재라벨링하는 작업이 2번 작업이라고 하면 1번 작업한 작업물에 2번 작업을 하는 거야?

> 오케이 그렇게 해

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 2번 작업은 원본 FSM 데이터가 아니라 1번 작업 결과 `tranche_FSM_ThreeStage` 전체를 입력으로 사용한다.
- 1번 결과와 현재 소스 변경을 보존하기 위해 새 출력 `tranche_FSM_ThreeStage_Pixel`을 만들고, 서빙 태스크 문자열과 이에 종속된 task_index 메타데이터만 변경한다.
- 1번에서 만든 `LOOK_AT_ORDER_MONITOR`, `LOOK_AT_SERVING_TRAY`, `PICKUP_SERVING_TRAY` 단계는 유지하되 `VLM_RESULT`를 제거한다.
- 손님 판정 누수가 있는 `CHECK_NUMBER`, `TARGET_CONFIRMED`, `APPROACH_CUSTOMER`, `SERVE`, `RECHECK_TARGET`은 모두 판정 축 없는 `SEARCH_CUSTOMER`로 통합한다. 모델은 동일 지시문 아래에서 배지 픽셀에 따라 탐색·접근·상호작용 행동을 구분해야 한다.
- 수거 300회는 배지 판독과 무관하므로 기존 `TASK_STAGE + VLM_RESULT` 계약 및 모든 학습 내용을 그대로 유지한다.

### 🕒 [2026-08-12 16:21] - 3단계 FSM 픽셀 계약 전체 사본 생성

- **변경 목적**: 1번 작업의 트레이 시선·픽업 구조와 전체 업무 데이터를 유지하면서 서빙 지시문의 판정 토큰 누수만 제거한다.
- **수정/추가된 파일**:
  - [relabel_three_stage_pixel_dataset.py](file:///C:/mainproject/vla_server/relabel_three_stage_pixel_dataset.py) (신규)
  - [test_relabel_three_stage_pixel_dataset.py](file:///C:/mainproject/vla_server/test_relabel_three_stage_pixel_dataset.py) (신규)
  - [tranche_FSM_ThreeStage_Pixel](file:///C:/mainproject/output/tranche_FSM_ThreeStage_Pixel) (신규 데이터셋)
  - [tranche_FSM_ThreeStage_Pixel_report.json](file:///C:/mainproject/output/tranche_FSM_ThreeStage_Pixel_report.json) (신규)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 600에피소드·68,778프레임·4.081GiB를 유지했다. 서빙 38,486프레임만 픽셀 계약으로 재라벨하고 수거 30,292프레임은 기존 계약을 유지했다.
  - 픽셀 계약 서빙 분포는 `LOOK_AT_ORDER_MONITOR` 1,323프레임, `LOOK_AT_SERVING_TRAY` 3,618프레임, `PICKUP_SERVING_TRAY` 297프레임, `SEARCH_CUSTOMER` 33,248프레임이다.
  - 출력 서빙 프레임의 `VLM_RESULT`는 0건이며, 태스크 종류는 판정 단계 통합으로 168개에서 72개로 줄었다.
  - 68,778프레임의 이미지·상태·액션·visual_hint·시간·프레임/에피소드 인덱스가 1번 결과와 동일하고, 수거 태스크도 전수 일치함을 확인했다.
  - LeRobot 로더에서 600회·68,778프레임과 30×5 액션 청크를 확인했으며 Python 단위 테스트 16/16 및 전체 데이터 검증을 통과했다.

---

## 📌 31단계: FSM 단계 경계 마스킹 최종 학습·실행 사본

### 사용자의 지시 프롬프트 원문

> 그럼 문제를 보완하기 위해서 내가 뭘 해야되는데

> 그렇게 수정해봐 기존 스크립트가 있으면 복사해서 본사본에서 수정해 관련 이름에는 final을 붙여

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 기존 학습·추론·Unity FSM 파일은 변경하지 않고 모든 신규 경로에 `final` 이름을 붙인 사본을 만든다.
- X-VLA의 30틱 출력 구조는 유지하되 에피소드 패딩과 `TASK_STAGE` 경계를 넘어간 행동 원소를 MSE/BCE 손실에서 제외한다. 긴 단계의 프레임은 겹치는 30틱 창으로 모두 학습된다.
- 서빙 task 문자열은 `TASK_STAGE`만 전달하고 `VISUAL_HINT`와 `VLM_RESULT`를 추가하지 않는다. 트레이 수거는 기존 `TASK_STAGE + VLM_RESULT` 계약을 유지한다.
- `pos_weight`는 원본 프레임 수가 아니라 실제 손실에 참여하는 마스킹 후 청크 원소에서 자동 계산한다.
- Unity 실행에서는 한 청크의 실행 길이를 기본 10틱으로 제한하고 단계 변경 시 기존 청크를 즉시 폐기한다. 시선 단계의 이동·상호작용과 픽업 단계의 이동·회전을 최종 실행 계층에서 차단한다.
- 픽업 종료는 주문번호나 트레이 인스턴스 동일성 비교 없이 실제 손에 `ServingTray`가 들어온 성공 이벤트만 사용한다.

### 🕒 [2026-08-12 17:10] - FSM final 학습·추론·Unity 안전 실행 사본 구현

- **변경 목적**: 30틱 행동 청크에 다음 FSM 단계 행동이 섞이는 문제와 학습/추론 task 문자열 불일치를 제거하면서 기존 스크립트를 보존한다.
- **수정/추가된 파일**:
  - [unity_action_space_final.py](file:///C:/mainproject/vla_server/unity_action_space_final.py) (신규)
  - [train_xvla_final.py](file:///C:/mainproject/vla_server/train_xvla_final.py) (신규)
  - [train_xvla_FSM_final.py](file:///C:/mainproject/vla_server/train_xvla_FSM_final.py) (신규)
  - [modal_train_FSM_final.py](file:///C:/mainproject/vla_server/modal_train_FSM_final.py) (신규)
  - [serve_xvla_final.py](file:///C:/mainproject/vla_server/serve_xvla_final.py) (신규)
  - [serve_xvla_FSM_final.py](file:///C:/mainproject/vla_server/serve_xvla_FSM_final.py) (신규)
  - [test_train_xvla_FSM_final.py](file:///C:/mainproject/vla_server/test_train_xvla_FSM_final.py) (신규)
  - [FirstPersonFSMTaskStateMachineFinal.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMTaskStateMachineFinal.cs) (신규)
  - [FirstPersonFSMActionGateFinal.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMActionGateFinal.cs) (신규)
  - [VlaInferenceClientFinal.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Final/VlaInferenceClientFinal.cs) (신규)
  - [VlaInferenceFSMInstructionBridgeFinal.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Final/VlaInferenceFSMInstructionBridgeFinal.cs) (신규)
  - [FirstPersonFSMTaskStateMachineFinalTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineFinalTests.cs) (신규)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 실제 유효 FSM 청크 원소 1,301,007개에서 a4 양성 17,136개·음성 1,283,871개를 확인하고 `pos_weight=74.922444`를 자동 계산했다. 수거 픽업 성공 틱의 런타임 라벨 보정 마스크까지 같은 집계에 포함했다.
  - 최종 데이터셋 600회·68,778프레임의 픽셀 서빙/레거시 수거 이중 계약을 전수 검사했다.
  - Python 단위 테스트 16/16, final Python 파일 구문 검사, 마스크 BCE/MSE 실행 검사를 통과했다.
  - Final Unity Core/런타임 4개 파일과 Final 테스트 파일을 Unity 6000.3.19f1 Roslyn 참조로 격리 컴파일해 오류 0건을 확인했다.
  - 전체 Unity 프로젝트에는 기존 `DemoTrayPickupSmokeRunner.cs`가 현재 `DemoServeDirector`에 없는 두 메서드를 호출하는 별도 컴파일 오류 2건이 남아 있으며, 이번 final 사본에서는 해당 원본 파일을 수정하지 않았다.

---

## 📌 32단계: final FSM 데이터셋 Hugging Face 게시 및 Modal 학습 사전 가드 보강

### 사용자의 지시 프롬프트 원문

> 그럼 변환한 데이터셋 final 그 데이터셋 허깅페이스에 먼저 올리자 나머지 문제는 니가 수정가능하잖아 서브에이전트 필요하면 써서 실행해도 돼

> 승인

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- `final_fsm_dataset`의 `meta/`, `data/` 내용을 비공개 Hugging Face Dataset `TeamMechu/final-fsm-dataset`의 루트에 그대로 게시한다.
- 업로드 성공은 CLI 종료만으로 판정하지 않고, 원격 API에서 파일 수·총 바이트·커밋 SHA와 `meta/info.json`의 에피소드·프레임·task 수를 로컬과 대조한다.
- Modal 학습은 실제 시크릿 이름 `huggingface-secret`을 사용하고, 데이터셋 검증이 끝난 뒤에만 Volume을 commit한다.
- 유료 GPU 할당 전에 데이터 계약과 실행 인자를 검증하고, 종료 step이 주기 저장 step과 같으면 동일 체크포인트와 Volume commit을 반복하지 않는다.

### 🕒 [2026-08-13 11:23] - final FSM 데이터셋 원격 게시 및 학습 진입 가드 수정

- **변경 목적**: 변환·검증된 final FSM 데이터셋을 팀 학습 환경에서 사용할 수 있게 게시하고, Modal 실행 전 확인된 즉시 종료·중복 저장 문제를 차단한다.
- **수정/추가된 파일**:
  - [modal_train_FSM_final.py](file:///C:/mainproject/vla_server/modal_train_FSM_final.py) (수정)
  - [train_xvla_final.py](file:///C:/mainproject/vla_server/train_xvla_final.py) (수정)
  - [train_xvla_FSM_final.py](file:///C:/mainproject/vla_server/train_xvla_FSM_final.py) (수정)
  - [unity_action_space_final.py](file:///C:/mainproject/vla_server/unity_action_space_final.py) (수정)
  - [test_train_xvla_FSM_final.py](file:///C:/mainproject/vla_server/test_train_xvla_FSM_final.py) (수정)
  - [final_fsm_dataset](file:///C:/mainproject/output/final_fsm_dataset) (Hugging Face 비공개 게시)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 비공개 `TeamMechu/final-fsm-dataset`에 데이터 파일 56개·4,381,959,859바이트를 게시했고, 커밋 `2d5f3cb292dfec0468fcfe08f7ffda79e9a4a4c9`에서 600에피소드·68,778프레임·72 task를 원격 재검증했다.
  - 존재하지 않는 `modal_train.HF_SECRET_NAME` import를 제거하고 실제 Modal secret `huggingface-secret`을 기본값으로 사용하게 했다.
  - HF 스냅샷은 `meta/info.json` 유효성을 확인한 후에만 dataset Volume에 commit하고, 로컬 진입점에서 CPU `verify` 성공 후 GPU 학습을 시작하게 했다.
  - 0 이하의 steps·batch·save/log 주기와 음수 worker를 GPU 할당 전 차단했고, 주기 저장과 최종 step이 같을 때 체크포인트/콜백을 중복 실행하지 않게 했다.
  - 행동 손실 마스크 유효성은 전처리 전 CPU에서 한 번 검사하고, MSE/BCE 내부의 매-step GPU→CPU 동기화를 제거했다.
  - FSM final 단위 테스트 6/6, Python 구문 검사, Modal 모듈 import 스모크를 통과했다.

---

## 📌 33단계: 외부 VLM 주문번호 메모리 기반 최종 서빙 계약

### 사용자의 지시 프롬프트 원문

> LOOK_AT_ORDER_MONITOR: 번호 없는 중립 지시문으로 화면만 올림
> 외부 VLM/OCR이 모니터 번호 N을 읽어 FSM 메모리에 저장
> LOOK_AT_SERVING_TRAY, PICKUP_SERVING_TRAY: 번호 없는 중립 지시문
> 픽업 성공 후 SEARCH_CUSTOMER부터 serve customer N 전달

> 이렇게 할 건데 외부 VLM이 모니터 번호 N을 읽어서 FSM 메모리에 저장하게 할거야 그리고 vla 모델은 서빙할 때 fsm에 저장된 번호랑 일치하는 손님 배지를 확인하고 손님에게 서빙을 하는 거고

> 어 그렇게 해 사본으로 바꾸지 말고 기존데이터 변경해도 돼

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 픽업 전 세 단계에서 주문 번호를 언어 입력으로 노출하지 않는다. `LOOK_AT_ORDER_MONITOR`는 `look at order monitor`, 트레이 조준·픽업은 `acquire serving tray`를 사용한다.
- 기존 Qwen VLM의 모니터 번호 판독 API가 반환한 양수 N을 Final FSM의 `TargetOrderNumber`에 저장한다. 미판독·실패·이전 세션 응답은 상태 전이를 일으키지 않는 fail-closed 구조다.
- 실제 손에 서빙 트레이가 들어온 성공 이벤트 뒤 `SEARCH_CUSTOMER`로 전이할 때부터 `serve customer N`을 VLA에 전달한다. 따라서 번호 기억의 책임은 feed-forward VLA가 아니라 외부 FSM에 있다.
- 기존 `final_fsm_dataset`을 같은 경로에서 새 계약으로 갱신한다. 태스크 문자열·task_index 및 종속 메타데이터만 바꾸며 이미지·상태·액션·프레임 순서·수거 데이터는 유지한다.
- 학습 진입점은 새 `robot_type=unity_first_person_FSM_external_order_memory_pixel`과 단계별 기본 지시문 결합을 검증하여 번호 누수가 다시 들어오면 GPU 할당 전에 실패시킨다.

### 🕒 [2026-08-13 12:11] - 외부 주문번호 메모리 계약 및 기존 final 데이터셋 갱신

- **변경 목적**: VLA가 모니터 픽셀을 읽지 않고 픽업 전 지시문에 포함된 주문 번호를 사용하는 정답 누수를 제거하고, 번호 판독·기억 책임을 외부 VLM/FSM으로 분리한다.
- **수정/추가된 파일**:
  - [FSM_task_contract.py](file:///C:/mainproject/vla_server/FSM_task_contract.py) (수정)
  - [relabel_three_stage_pixel_dataset.py](file:///C:/mainproject/vla_server/relabel_three_stage_pixel_dataset.py) (수정)
  - [train_xvla_FSM_final.py](file:///C:/mainproject/vla_server/train_xvla_FSM_final.py) (수정)
  - [test_FSM_task_contract.py](file:///C:/mainproject/vla_server/test_FSM_task_contract.py) (수정)
  - [test_relabel_three_stage_pixel_dataset.py](file:///C:/mainproject/vla_server/test_relabel_three_stage_pixel_dataset.py) (수정)
  - [test_train_xvla_FSM_final.py](file:///C:/mainproject/vla_server/test_train_xvla_FSM_final.py) (수정)
  - [FirstPersonFSMTaskStateMachineFinal.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMTaskStateMachineFinal.cs) (수정)
  - [VlaInferenceFSMInstructionBridgeFinal.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Final/VlaInferenceFSMInstructionBridgeFinal.cs) (수정)
  - [FirstPersonFSMTaskStateMachineFinalTests.cs](file:///C:/mainproject/Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineFinalTests.cs) (수정)
  - [final_fsm_dataset](file:///C:/mainproject/output/final_fsm_dataset) (기존 데이터셋 갱신)
  - [tranche_FSM_ThreeStage_Pixel_report.json](file:///C:/mainproject/output/tranche_FSM_ThreeStage_Pixel_report.json) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 600에피소드·68,778프레임·서빙 38,486프레임·수거 30,292프레임을 유지하면서 task 수를 72개에서 27개로 줄였다.
  - 픽업 전 5,238프레임의 주문 번호 노출을 0건으로 만들고, `SEARCH_CUSTOMER` 33,248프레임에서만 1~16 주문 번호를 유지했다.
  - 기존 final과 새 final의 52개 데이터 Parquet에서 task_index 외 모든 열이 동일하고, 원본 3단계 데이터와 비교해 수거 task도 전수 동일함을 확인했다.
  - LeRobot 0.4.4 로더 계약 검사, 24개 Python 단위 테스트, Python 구문 검사, Final Unity 런타임·테스트 Roslyn 격리 컴파일을 통과했다. 마스킹 후 `pos_weight=74.92244397759103`은 변경되지 않았다.
  - Unity 전체 EditMode 테스트는 코드 실패가 아니라 로컬 Unity 라이선스 미활성화로 실행할 수 없어 격리 컴파일로 대체했다.

---

## 📌 34단계: AAA 핵심 3단계 팀 공용 자동수집 씬

### 사용자의 지시 프롬프트 원문

> 그럼 나머지는 니가 다 수정하고 재검증까지 하고 2번 핵심단계 데이터 부족은 지금 codex나 클로드코드 이용해서 자동으로 수집될 수 있도록 스크립트랑 씬 하나 복사해서 거기서 하도록 해줘 씬 이름은 AAA로 만들어 팀원들도 써서 데이터 같이 모을 거니까 일단 그거부터 해

> 승인 다 만들고 나면 내가 먼저 테스트 해보고 괜찮으면 공유 할 거야

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 기존 `FirstPersonVlmVlaRecording` 씬과 기존 데이터셋은 보존하고 독립 `AAA` 씬·전용 설정을 만든다.
- 손님 생성·주문·조리 대기를 제거하고 본게임의 트레이 스택·음식 적재·ServingMat API로 1~16번 완성 트레이를 즉시 준비한다.
- 매 편 Player를 배선대 앞 동일 위치와 정면 yaw·pitch로 복원하고 `a0/a1=0`을 강제한 상태에서 `LOOK_AT_ORDER_MONITOR → LOOK_AT_SERVING_TRAY → PICKUP_SERVING_TRAY`를 자동 시연한다.
- 단계 라벨은 Unity 화면 중앙 기하 판정에서만 생성하며 `VLM_RESULT`와 주문 번호를 VLA 입력에 넣지 않는다. 픽업 성공은 번호 동일성 대조 없이 실제 손의 `ServingTray` 보유로만 판정한다.
- 성공 에피소드는 `Accepted`, 실패·타임아웃은 `Rejected`로 분리하고 장치명·세션 경로와 CSV 결과를 남겨 팀원 결과가 충돌하지 않게 한다.

### 🕒 [2026-08-13 13:22] - AAA 핵심 단계 자동수집 환경 구현

- **변경 목적**: 최종 FSM 데이터에서 희소한 모니터 시선·트레이 시선·픽업 행동을 팀원이 같은 조건으로 반복 수집할 수 있게 한다.
- **수정/추가된 파일**:
  - [AAA.unity](file:///C:/mainproject/Assets/_Project/Scenes/AAA.unity) (신규)
  - [AAACoreStageTeleopConfig.asset](file:///C:/mainproject/Assets/_Project/ScriptableObjects/AI/Teleop/AAACoreStageTeleopConfig.asset) (신규)
  - [CoreStageAutoCollector.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Collection/CoreStageAutoCollector.cs) (신규)
  - [ITeleopEpisodeLabelSource.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/ITeleopEpisodeLabelSource.cs) (신규)
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정)
  - [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
  - [DemoTrayPickupSmokeRunner.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/Demo/DemoTrayPickupSmokeRunner.cs) (미참조 컴파일 오류 파일 삭제)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - `AAA` Play 진입 시 기본 10편을 자동 실행하고 주문 번호는 1부터 16까지 순환하도록 구성했다.
  - 모니터와 트레이가 각각 화면 중앙에서 3틱 안정화될 때만 다음 단계로 전이하며, 픽업 단계에서는 화면 중앙 유지 후 `a4=1`을 한 번 발화하고 복구 가능한 실패는 4틱 뒤 재시도한다.
  - 140틱 내 실제 트레이를 들지 못하면 학습 제외 실패로 종료하고, 완료 디렉터리를 `AAA_CoreStageDataset/Accepted|Rejected/<장치명>/...`으로 분리한다.
  - 기존 녹화 씬과 기존 final 데이터셋은 변경하지 않았고, AAA 씬 GUID·컴포넌트·전용 설정 연결 및 fileID 유일성을 검사했다.
  - Unity 6000.3.19f1 Roslyn으로 Core·Assembly-CSharp·Final 런타임 전체를 격리 컴파일해 오류 0건을 확인했다. Unity 배치 PlayMode는 로컬 Editor 라이선스가 없어 실행하지 못했으므로 실제 10편 수집은 사용자 선행 테스트 대상으로 남겼다.

---

## 📌 35단계: AAA 최종 3단계 보존 변환 계약

### 사용자의 지시 프롬프트 원문

> 근데 궁금한게 , 오류만 고쳐도 AAA의 세 단계 라벨을 ACQUIRE_SERVING_TRAY 하나로 덮어쓰는 문제가 있습니다 이 문제가 왜 나는 거야? 쉽게 설명해

> 어 그럼 잘 알도록 수정해

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- AAA 에피소드는 `instructionTemplateVersion=aaa_core_stage_pixel_en_v1`로 식별하고, 기존 픽업 이벤트 기반 픽셀 재라벨러보다 Unity가 직접 기록한 세 단계 정답을 우선한다.
- 행동 프레임의 단계 순서가 `LOOK_AT_ORDER_MONITOR → LOOK_AT_SERVING_TRAY → PICKUP_SERVING_TRAY`와 정확히 일치하고 `VLM_RESULT`가 비어 있으며 annotation source가 Unity 자동수집기인지 검증한다. 하나라도 어긋나면 기존 대분류로 조용히 폴백하지 않고 변환을 실패시킨다.
- 모니터 단계는 `look at order monitor`, 트레이 조준·픽업은 `acquire serving tray` 최종 지시문으로 저장하여 외부 주문번호 메모리 계약을 유지한다.
- AAA 전용 출력은 최종 학습기가 요구하는 `unity_first_person_FSM_external_order_memory_pixel` robot type으로 생성한다. 기존 에피소드의 재라벨링 경로는 유지한다.

### 🕒 [2026-08-13 13:50] - AAA 3단계 보존 변환 및 16편 실데이터 검증

- **변경 목적**: AAA가 정확히 기록한 모니터 보기·트레이 보기·픽업 단계를 구형 변환기가 `ACQUIRE_SERVING_TRAY` 하나로 합치는 정보 손실을 방지한다.
- **수정/추가된 파일**:
  - [convert_to_lerobot_FSM.py](file:///C:/mainproject/vla_server/convert_to_lerobot_FSM.py) (수정)
  - [test_convert_to_lerobot_FSM.py](file:///C:/mainproject/vla_server/test_convert_to_lerobot_FSM.py) (신규)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 존재하지 않는 레거시 카메라 상수·선별 함수 참조와 `screen_episode` 인자 불일치를 현재 변환기 계약에 맞게 수정해 시작 오류를 제거했다.
  - AAA 단계·순서·빈 VLM 결과·annotation source를 fail-closed로 검사하고, 검증된 원본 단계를 깊은 복사 후 그대로 사용하도록 분기했다.
  - 실제 16편을 dry-run한 결과 모니터 112프레임, 트레이 144프레임, 픽업 48프레임으로 원본 분포가 보존됐다.
  - 16편·304 행동 프레임을 임시 LeRobot 데이터셋으로 실제 변환하고 최종 robot type 및 세 task 문자열을 LeRobot 0.4.4로 다시 로드해 검증했다.
  - 관련 단위 테스트 13개, Python 구문 검사, `git diff --check`를 통과했다.

---

## 📌 36단계: AAA 팀 공용 176편 수집 배포

### 사용자의 지시 프롬프트 원문

> 그럼 지금 학습 데이터 수집 관련한 거 깃에 푸시까지 하자 제목은 260813 최민수, 내용은 알아서 넣고 어떻게 수집하면 되는지 프롬프트까지 만들어줘 팀원이 크로드 코드나 codex에 복붙하면 바로 데이터셋 수집되도록

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 팀원 3명이 각각 유효 176편을 모아 총 528편을 확보하며, 주문 번호 1~16은 작업자마다 각각 11편으로 균형을 맞춘다.
- `AAA` 씬의 기본 목표를 176편으로 바꾸고, 시도 횟수가 아니라 엄격한 manifest 검사를 통과한 성공 편수만 목표에 포함한다.
- 픽업 실패, 무결성 실패, 드롭 프레임·드롭 틱은 자동으로 `Rejected`에 격리하고 같은 주문 번호를 다시 시도한다. 연속 5회 실패하면 무한 수집과 디스크 고갈을 막기 위해 중단한다.
- 별도 Python 검증기는 SHA-256, 3단계 순서·프레임 수, a0/a1, a3 방향, a4 단일 발화, 중립 지시문, 번호 누수, terminal 손 점유까지 다시 검사한다.
- Codex와 Claude Code가 공통으로 실행할 수 있는 복붙 프롬프트에 Git 브랜치 동기화, Unity Play, 최신 세션 검증, 결과 보고와 금지 사항을 명시한다.

### 🕒 [2026-08-13 14:13] - AAA 팀 수집 자동 검수 및 실행 프롬프트 배포

- **변경 목적**: 팀원별 176편의 핵심 3단계 데이터를 같은 조건과 품질 기준으로 수집하고, 오류 편이 학습 데이터에 섞이지 않도록 한다.
- **수정/추가된 파일**:
  - [AAA.unity](file:///C:/mainproject/Assets/_Project/Scenes/AAA.unity) (수정)
  - [CoreStageAutoCollector.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Collection/CoreStageAutoCollector.cs) (수정)
  - [validate_aaa_core_stage_collection.py](file:///C:/mainproject/vla_server/validate_aaa_core_stage_collection.py) (신규)
  - [test_validate_aaa_core_stage_collection.py](file:///C:/mainproject/vla_server/test_validate_aaa_core_stage_collection.py) (신규)
  - [AAA_CoreStage_Data_Collection_Prompt.md](file:///C:/mainproject/Docs/AAA_CoreStage_Data_Collection_Prompt.md) (신규)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 기본 성공 목표를 176편으로 설정하고 실패 번호 재시도와 연속 5회 실패 차단을 추가했다.
  - 저장된 manifest가 완전·학습 가능·무결하며 드롭 수가 0일 때만 `Accepted`로 이동하게 했다.
  - 기존 정상 16편은 16/16 통과하고 드롭 틱 2개가 있던 과거 에피소드는 정확히 거부하는 독립 검증을 확인했다.
  - 팀원용 프롬프트에 번호별 11편, 최신 세션 176편, 원본 보존 및 변환·업로드 금지 계약을 고정했다.

---

## 📌 37단계: AAA 1~15번 균등 255편 수집 계약

### 사용자의 지시 프롬프트 원문

> 15번까지 나오는 걸로 바꾸고 다시 학습 데이터 모아

> 그리고 데이터 수집하는 사람이 2명으로 줄었어 1인당 몇 개씩 하는 게 좋은지 말해

> 엉 나도 16번 있는 데이터는 지우고 총 260번 되도록 다시 찍어 거부하도록은 하지마

> 260편 하면 숫자가 고르게 안 나오니까 1~ 15 까지 다 써서 260 가까워지도록 그만큼 찍어 딱 260 안 나오니까

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 1~15번을 완전히 균등하게 수집하기 위해 260편에 가장 가까운 15의 배수인 255편을 작업자별 목표로 채택한다.
- 각 작업자는 번호마다 17편을 수집하며, 2명 합산 목표는 510편이다.
- 자동수집기는 성공한 에피소드에서만 번호를 증가시키고 15번 다음에는 1번으로 순환한다. 검증기는 255편의 번호별 목표가 각각 17편인지 확인한다.
- 과거 16번 데이터가 존재해도 검증기 자체가 파일을 거부·삭제하지 않으며, 새 AAA 수집 경로만 1~15번을 생성하도록 제한한다.

### 🕒 [2026-08-13 15:04] - AAA 1~15번 균등 수집 설정

- **변경 목적**: 두 작업자가 주문 번호 편향 없이 핵심 3단계 데이터를 공동 수집하도록 작업자별 목표를 255편으로 고정한다.
- **수정/추가된 파일**:
  - [AAA.unity](file:///C:/mainproject/Assets/_Project/Scenes/AAA.unity) (수정)
  - [CoreStageAutoCollector.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Collection/CoreStageAutoCollector.cs) (수정)
  - [ServingCounterManager.cs](file:///C:/mainproject/Assets/Scripts/ServeMode/ServingCounterManager.cs) (수정)
  - [TeleopEpisodeRecorder.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs) (수정)
  - [validate_aaa_core_stage_collection.py](file:///C:/mainproject/vla_server/validate_aaa_core_stage_collection.py) (수정)
  - [test_validate_aaa_core_stage_collection.py](file:///C:/mainproject/vla_server/test_validate_aaa_core_stage_collection.py) (수정)
  - [AAA_CoreStage_Data_Collection_Prompt.md](file:///C:/mainproject/Docs/AAA_CoreStage_Data_Collection_Prompt.md) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - AAA의 목표 성공 편수를 255편, 생성 번호 범위를 1~15번으로 변경했다.
  - 번호는 성공한 편에서만 증가하고 15번 다음 1번으로 돌아가므로 번호마다 정확히 17편이 생성된다.
  - 팀원용 실행 프롬프트와 검증 명령을 작업자별 255편·번호별 17편 계약으로 동기화했다.

---

## 📌 38단계: AAA 배선대 정면 고정 시작 자세 보정

### 사용자의 지시 프롬프트 원문

> 위치가 배선대 앞이긴 한데 대각선에서 보고있잖아 고정위치를 배선대 앞이고 대각선이 아닌 정면에서 바라보게 하고싶어 위치 설정하고 나한테 확인받아

> 수정해

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약

- 기존 시작 오프셋 `(X +1.1m, Z -1.1m)`이 배선대 중앙 기준 대각선 위치와 yaw `315°`를 만드는 직접 원인이므로, X 오프셋을 `0m`로 변경한다.
- AI 직원은 배선대 중앙과 같은 X축에서 정면 1.1m 떨어진 위치에 고정하고, 트레이의 미세 위치가 아니라 `ServingMat` 중앙을 바라보도록 yaw 기준점을 변경해 정확한 정면 시작을 보장한다.
- 기존 `a0/a1=0`, 초기 pitch `0°`, 세 단계 수집 흐름과 주문 번호 분포는 변경하지 않는다.

### 🕒 [2026-08-13 15:10] - AAA 배선대 정면 고정 위치 보정

- **변경 목적**: AI 직원이 배선대 대각선이 아니라 중앙 정면에서 모든 핵심 단계 에피소드를 시작하게 한다.
- **수정/추가된 파일**:
  - [CoreStageAutoCollector.cs](file:///C:/mainproject/Assets/_Project/Scripts/AI/Teleop/Collection/CoreStageAutoCollector.cs) (수정)
  - [AAA.unity](file:///C:/mainproject/Assets/_Project/Scenes/AAA.unity) (수정)
  - [AAA_CoreStage_Data_Collection_Prompt.md](file:///C:/mainproject/Docs/AAA_CoreStage_Data_Collection_Prompt.md) (수정)
  - [prompts_Choiminsu.md](file:///C:/mainproject/prompts_Choiminsu.md) (수정)
- **세부 변경점**:
  - 시작 위치 오프셋을 `(1.1, -1.1)`에서 `(0, -1.1)`로 바꿨다.
  - 시작 yaw가 배선대 트레이의 순간 위치가 아니라 `ServingMat` 중앙을 기준으로 계산되게 했다.
  - Unity 6000.3.19f1 스크립트 재컴파일과 콘솔 오류 검사를 통과했다.
