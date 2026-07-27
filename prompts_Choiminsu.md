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
