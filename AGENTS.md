# AGENTS.md

Behavioral guidelines to reduce common LLM coding mistakes. Merge with project-specific instructions as needed.

**Tradeoff:** These guidelines bias toward caution over speed. For trivial tasks, use judgment.

## 1. Think Before Coding

**Don't assume. Don't hide confusion. Surface tradeoffs.**

Before implementing:
- State your assumptions explicitly. If uncertain, ask.
- If multiple interpretations exist, present them - don't pick silently.
- If a simpler approach exists, say so. Push back when warranted.
- If something is unclear, stop. Name what's confusing. Ask.

## 2. Simplicity First

**Minimum code that solves the problem. Nothing speculative.**

- No features beyond what was asked.
- No abstractions for single-use code.
- No "flexibility" or "configurability" that wasn't requested.
- No error handling for impossible scenarios.
- If you write 200 lines and it could be 50, rewrite it.

Ask yourself: "Would a senior engineer say this is overcomplicated?" If yes, simplify.

## 3. Surgical Changes

**Touch only what you must. Clean up only your own mess.**

When editing existing code:
- Don't "improve" adjacent code, comments, or formatting.
- Don't refactor things that aren't broken.
- Match existing style, even if you'd do it differently.
- If you notice unrelated dead code, mention it - don't delete it.

When your changes create orphans:
- Remove imports/variables/functions that YOUR changes made unused.
- Don't remove pre-existing dead code unless asked.

The test: Every changed line should trace directly to the user's request.

## 4. Goal-Driven Execution

**Define success criteria. Loop until verified.**

Transform tasks into verifiable goals:
- "Add validation" → "Write tests for invalid inputs, then make them pass"
- "Fix the bug" → "Write a test that reproduces it, then make it pass"
- "Refactor X" → "Ensure tests pass before and after"

For multi-step tasks, state a brief plan:
```
1. [Step] → verify: [check]
2. [Step] → verify: [check]
3. [Step] → verify: [check]
```

Strong success criteria let you loop independently. Weak criteria ("make it work") require constant clarification.

---

**These guidelines are working if:** fewer unnecessary changes in diffs, fewer rewrites due to overcomplication, and clarifying questions come before implementation rather than after mistakes.

Antigravity 글로벌 협업 룰 (CS 3학년 수준 표준 스펙)
1. 소통 및 설명 방식 (Communication Standard)
1.1 모든 답변, 주석 및 설명 문서는 한글(한국어)로 작성한다. 
1.2 설명의 지식 수준은 컴퓨터공학과 3학년 전공자 수준에 맞춘다. (디자인 패턴, 자료구조 복잡도, 시스템 아키텍처 등의 전공 용어를 적극 활용한다.) 
1.3 추상적이거나 복잡한 아키텍처 개념은 직관적인 비유(Metaphor)를 활용하여 쉽고 간결하며 일목요연하게 구조화하여 설명한다.

2. 코드 변경 및 문제 해결 프로세스 (Process & Debugging)
2.1 사전 설명 및 컨펌: 실제 소스코드 파일을 수정 또는 생성하기 전에, 변경 대상 파일 목록, 변경 목적, 구체적인 논리 구조 및 제어 흐름 변경 사항을 사전에 텍스트로 설명하고 사용자의 명시적인 승인(Confirm)을 얻은 후 수행한다. 
2.2 의존성 변경 사전 승인: 외부 라이브러리 추가, 패키지 설치 또는 중요 프레임워크 설정 파일 변경 시 반드시 사전에 변경 배경을 고지하고 승인을 받는다. 
2.3 장애 디버깅 사양: 런타임 오류나 빌드 실패 발생 시, 발생 원인(Root Cause)을 정확히 진단하고, 해결 방법(Approach), 수정 후 예상되는 아키텍처적 결과(Expected Result)를 명확히 구조화하여 사용자에게 제시한다. 
2.4 디버깅 중단 제약: 동일 오류에 대한 수정 시도가 5회 이상 실패할 경우, 독단적인 수정을 중지하고 최종 에러 로그와 함께 원인 분석 보고서를 사용자에게 즉각 보고한다. 
2.5 PRD 관리: 제품 요구사항 정의서(PRD) 초안 및 갱신본 요청 시, 작성 즉시 현재 활성화된 프로젝트 루트 디렉토리에 prd.md 파일로 동기화하여 저장한다.

3. 코드 작성 표준 (Clean Code & Efficiency)
3.1 가독성 및 문서화: 코드 작성 시 핵심 알고리즘, 조건 제어 블록, 예외 처리 파이프라인 내부에 친절하고 상세한 한글 주석을 첨부한다. 
3.2 단일 책임 원칙 (SRP): 하나의 함수 및 메서드는 오직 하나의 비즈니스 논리 역할만 수행하도록 가급적 짧고 직관적으로 모듈화한다. 
3.3 중복 제거 (DRY): 중복되는 제어 흐름 및 공통 기능은 유틸리티 헬퍼 또는 공통 클래스로 캡슐화하여 재사용성을 극대화한다. 
3.4 방어적 프로그래밍 (Defensive Programming): Null/Undefined 참조 가능성, 경계값 데이터 예외 등을 사전에 철저히 검증(Validation)하고, 적절한 Try-Catch 블록으로 예외를 격리한다. 
3.5 자료구조 및 성능 최적화: 대량의 데이터 처리 연산 시 시간 및 공간 복잡도를 분석하여 최적의 시간 복잡도(O-notation)를 지닌 자료구조와 알고리즘을 선정한다. 
3.6 보안 자격증명 격리: API Key, JWT Credentials, 비밀번호 등 일체의 민감 자격증명은 소스코드에 하드코딩하지 않으며, 반드시 로컬 환경변수 파일(.env.local 등)로 분리하고 버전 관리 대상(.gitignore)에서 제외한다.

4. 프롬프트 추적 및 작업 이력(Changelog) 기록 표준
4.0 기록 파일 결정 (작업자별 분리): 프롬프트/Changelog 기록 파일은 팀원별로 분리한다. 세션에서 최초 기록이 필요해지는 시점에 `git config user.name` 값을 조회하여, 프로젝트 루트의 `prompts_{user.name}.md` (예: user.name이 dain이면 `prompts_dain.md`)를 본인의 기록 파일로 사용한다. user.name에 공백이 포함된 경우 하이픈(-)으로 치환한다. 다른 팀원의 prompts_*.md 파일은 절대 수정하지 않는다. 이하 4.1 ~ 4.3에서 "본인 prompts 파일"은 이 규칙으로 결정된 파일을 의미한다.
4.1 트리거 조건: 사용자의 지시 프롬프트 중 시스템 아키텍처 변경, 데이터 스키마 수정, 핵심 비즈니스 로직 갱신, 또는 신규 피처(Feature) 추가가 발생할 경우 주도적으로 판단하여 본인 prompts 파일을 생성 및 지속 갱신한다. 
4.2 프롬프트 기록 규격: 본인 prompts 파일은 과거부터 현재까지 일어난 마일스톤 순방향(Step 1부터 아래로 순서대로)으로 기록하는 것을 절대 원칙으로 한다. 신규 지시(마일스톤)가 유입되면 기존 마일스톤 블록을 맨 위에 끼워 넣지 말고, **반드시 기존 최신 마일스톤 블록의 바로 아래(최하단 방향)에 이어서 추가(Append)**한다. 
각 마일스톤 항목은 아래 4.2.1 ~ 4.2.3 순서에 따라 기록한다: 
4.2.1 📌 마일스톤 단계 분류 (예: 📌 X단계: [기능 명칭]) 
4.2.2 사용자의 지시 프롬프트 원문 
4.2.3 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약 
4.3 Changelog 누적 기록 규격: 작업이 완료되는 시점마다 상세 변경 이력을 본인 prompts 파일의 맨 마지막 영역에 순차적으로 기록(Append)한다. 결과적으로 파일의 가장 첫머리(상단)에는 과거의 작업(1단계)이 위치하고, 파일의 가장 하단(맨 뒤)에는 최신의 마일스톤 블록과 최신의 작업 변경 이력이 위치하도록 영구 보존한다. 
각 Changelog 항목은 아래 4.3.1 ~ 4.3.5 순서에 따라 기록한다: 
4.3.1 작업 일시: 한국 표준시(KST, GMT+09:00) 기준 YYYY-MM-DD HH:MM 기록 
4.3.2 변경 목적: 수정/추가를 결정하게 된 배경 요구사항 기술 
4.3.3 변경된 파일 목록: 수정되거나 생성된 파일 경로의 클릭 가능한 링크(file:/// URL scheme 구조) 기입 
4.3.4 세부 변경점: 모듈 수준의 논리적 수정점 서술 
4.3.5 작성 예시 (최하단 추가 규격): markdown       ### 🕒 [YYYY-MM-DD HH:MM] - [작업 제목]       - **변경 목적**: [사용자 요구사항 요약]       - **수정/추가된 파일**: [파일명](file:///상세경로) (수정/신규/삭제 구분)       - **세부 변경점**:          - [논리적 수정사항 1]         - [논리적 수정사항 2] 


====================================================
 Unity 팀 개발 규칙 (5인 팀 기준)
====================================================

[1. 폴더 / 파일 구조]
1-1. 모든 스크립트는 'Assets/_Project/Scripts/' 하위에 역할별(Core, Gameplay, UI, Data 등)로
     분류하여 생성한다. Assets 루트는 항상 깨끗하게 유지한다.
1-2. 스크립트 외 에셋(아트, 오디오, 프리팹, ScriptableObject 등)도 'Assets/_Project/' 하위에
     역할별 폴더(Art, Audio, Prefabs, ScriptableObjects, Scenes 등)로 분류한다.
1-3. 폴더 구조와 C# 네임스페이스를 일치시킨다. (예: Scripts/Gameplay/Player → 네임스페이스 Gameplay.Player)
1-4. 폴더별로 asmdef(Assembly Definition)를 분리해 컴파일 시간을 최적화한다.

[2. 네이밍 규칙]
2-1. 클래스명: PascalCase (예: PlayerController)
2-2. 변수명: camelCase (예: moveSpeed)
2-3. 상수: UPPER_CASE (예: MAX_HP)
2-4. private 필드는 SerializeField 여부와 관계없이 항상 언더바 접두사를 붙여 public과 구분한다.
     (예: [SerializeField] private float _moveSpeed;  private int _hp;)
2-5. 프리팹, 씬, 스크립트 등 모든 파일/폴더 이름에 공백 사용을 금지하고 PascalCase로 통일한다.
     (Git 및 CLI 툴 오류 방지)

[3. 성능 규칙]
3-1. Update(), FixedUpdate() 등 매 프레임 호출되는 함수 내부에서 GetComponent(),
     GameObject.Find(), FindObjectOfType() 사용을 금지한다. 반드시 Awake()/Start()에서 캐싱한다.
3-2. Animator 파라미터, Shader 프로퍼티는 문자열로 직접 제어하지 않고 반드시
     Animator.StringToHash() / Shader.PropertyToID()로 캐싱하여 사용한다.
3-3. 총알, 이펙트 등 자주 생성/파괴되는 오브젝트는 Instantiate/Destroy 대신 오브젝트 풀링을 사용한다.

[4. 코드 스타일 / 문서화]
4-1. 외부에 공개되는 핵심 시스템의 public 클래스 및 메서드는 XML 주석(///)으로 기능 요약과
     매개변수 정보를 작성한다. (단, 프로토타입 단계의 실험적 코드까지 강제하지 않는다)
4-2. 외부 에셋(라이브러리/플러그인) 코드는 원본을 직접 수정하지 않고, 상속 또는 확장 메서드로
     감싸서 프로젝트 독립성을 유지한다.

[5. 인코딩 / 개행 (자동화 필수)]
5-1. 코드 파일 인코딩은 UTF-8 with BOM, 개행 문자는 LF로 통일한다.
5-2. 위 규칙은 사람이 수동으로 지키지 않고, 프로젝트 루트에 .editorconfig / .gitattributes를
     두어 자동으로 강제한다. (예: .gitattributes에 `* text=auto eol=lf` 추가)

[6. Git / 버전관리]
6-1. 스크립트나 에셋을 추가/삭제/이동할 때는 연동된 .meta 파일을 항상 함께 커밋한다.
6-2. Unity 프로젝트 설정에서 다음 두 가지를 팀 공용으로 고정한다.
     - Asset Serialization Mode: Force Text
     - Visible Meta Files
6-3. .gitignore에 Library/, Temp/, obj/, Build/, Logs/ 등을 반드시 제외한다.
6-4. 텍스처, 오디오, 모델 등 대용량 바이너리 에셋은 Git LFS로 관리한다.
6-5. 씬(.unity), 프리팹(.prefab) 파일은 텍스트 병합이 사실상 불가능하다.
     - 동일 씬/프리팹은 동시에 한 사람만 작업한다 (작업 전 Slack/노션 등에 공지).
     - 큰 씬은 Additive Scene Loading으로 잘게 쪼개 담당자를 나눈다.
     - UnityYAMLMerge를 Git의 smart merge 툴로 등록해 충돌 시 사용한다.



Behavioral guidelines to reduce common LLM coding mistakes. Merge with project-specific instructions as needed.

**Tradeoff:** These guidelines bias toward caution over speed. For trivial tasks, use judgment.

## 1. Think Before Coding

**Don't assume. Don't hide confusion. Surface tradeoffs.**

Before implementing:
- State your assumptions explicitly. If uncertain, ask.
- If multiple interpretations exist, present them - don't pick silently.
- If a simpler approach exists, say so. Push back when warranted.
- If something is unclear, stop. Name what's confusing. Ask.

## 2. Simplicity First

**Minimum code that solves the problem. Nothing speculative.**

- No features beyond what was asked.
- No abstractions for single-use code.
- No "flexibility" or "configurability" that wasn't requested.
- No error handling for impossible scenarios.
- If you write 200 lines and it could be 50, rewrite it.

Ask yourself: "Would a senior engineer say this is overcomplicated?" If yes, simplify.

## 3. Surgical Changes

**Touch only what you must. Clean up only your own mess.**

When editing existing code:
- Don't "improve" adjacent code, comments, or formatting.
- Don't refactor things that aren't broken.
- Match existing style, even if you'd do it differently.
- If you notice unrelated dead code, mention it - don't delete it.

When your changes create orphans:
- Remove imports/variables/functions that YOUR changes made unused.
- Don't remove pre-existing dead code unless asked.

The test: Every changed line should trace directly to the user's request.

## 4. Goal-Driven Execution

**Define success criteria. Loop until verified.**

Transform tasks into verifiable goals:
- "Add validation" → "Write tests for invalid inputs, then make them pass"
- "Fix the bug" → "Write a test that reproduces it, then make it pass"
- "Refactor X" → "Ensure tests pass before and after"

For multi-step tasks, state a brief plan:
```
1. [Step] → verify: [check]
2. [Step] → verify: [check]
3. [Step] → verify: [check]
```

Strong success criteria let you loop independently. Weak criteria ("make it work") require constant clarification.

---

**These guidelines are working if:** fewer unnecessary changes in diffs, fewer rewrites due to overcomplication, and clarifying questions come before implementation rather than after mistakes.

Antigravity 글로벌 협업 룰 (CS 3학년 수준 표준 스펙)
1. 소통 및 설명 방식 (Communication Standard)
1.1 모든 답변, 주석 및 설명 문서는 한글(한국어)로 작성한다. 
1.2 설명의 지식 수준은 컴퓨터공학과 3학년 전공자 수준에 맞춘다. (디자인 패턴, 자료구조 복잡도, 시스템 아키텍처 등의 전공 용어를 적극 활용한다.) 
1.3 추상적이거나 복잡한 아키텍처 개념은 직관적인 비유(Metaphor)를 활용하여 쉽고 간결하며 일목요연하게 구조화하여 설명한다.

2. 코드 변경 및 문제 해결 프로세스 (Process & Debugging)
2.1 사전 설명 및 컨펌: 실제 소스코드 파일을 수정 또는 생성하기 전에, 변경 대상 파일 목록, 변경 목적, 구체적인 논리 구조 및 제어 흐름 변경 사항을 사전에 텍스트로 설명하고 사용자의 명시적인 승인(Confirm)을 얻은 후 수행한다. 
2.2 의존성 변경 사전 승인: 외부 라이브러리 추가, 패키지 설치 또는 중요 프레임워크 설정 파일 변경 시 반드시 사전에 변경 배경을 고지하고 승인을 받는다. 
2.3 장애 디버깅 사양: 런타임 오류나 빌드 실패 발생 시, 발생 원인(Root Cause)을 정확히 진단하고, 해결 방법(Approach), 수정 후 예상되는 아키텍처적 결과(Expected Result)를 명확히 구조화하여 사용자에게 제시한다. 
2.4 디버깅 중단 제약: 동일 오류에 대한 수정 시도가 5회 이상 실패할 경우, 독단적인 수정을 중지하고 최종 에러 로그와 함께 원인 분석 보고서를 사용자에게 즉각 보고한다. 
2.5 PRD 관리: 제품 요구사항 정의서(PRD) 초안 및 갱신본 요청 시, 작성 즉시 현재 활성화된 프로젝트 루트 디렉토리에 prd.md 파일로 동기화하여 저장한다.

3. 코드 작성 표준 (Clean Code & Efficiency)
3.1 가독성 및 문서화: 코드 작성 시 핵심 알고리즘, 조건 제어 블록, 예외 처리 파이프라인 내부에 친절하고 상세한 한글 주석을 첨부한다. 
3.2 단일 책임 원칙 (SRP): 하나의 함수 및 메서드는 오직 하나의 비즈니스 논리 역할만 수행하도록 가급적 짧고 직관적으로 모듈화한다. 
3.3 중복 제거 (DRY): 중복되는 제어 흐름 및 공통 기능은 유틸리티 헬퍼 또는 공통 클래스로 캡슐화하여 재사용성을 극대화한다. 
3.4 방어적 프로그래밍 (Defensive Programming): Null/Undefined 참조 가능성, 경계값 데이터 예외 등을 사전에 철저히 검증(Validation)하고, 적절한 Try-Catch 블록으로 예외를 격리한다. 
3.5 자료구조 및 성능 최적화: 대량의 데이터 처리 연산 시 시간 및 공간 복잡도를 분석하여 최적의 시간 복잡도(O-notation)를 지닌 자료구조와 알고리즘을 선정한다. 
3.6 보안 자격증명 격리: API Key, JWT Credentials, 비밀번호 등 일체의 민감 자격증명은 소스코드에 하드코딩하지 않으며, 반드시 로컬 환경변수 파일(.env.local 등)로 분리하고 버전 관리 대상(.gitignore)에서 제외한다.

4. 프롬프트 추적 및 작업 이력(Changelog) 기록 표준
4.0 기록 파일 결정 (작업자별 분리): 프롬프트/Changelog 기록 파일은 팀원별로 분리한다. 세션에서 최초 기록이 필요해지는 시점에 `git config user.name` 값을 조회하여, 프로젝트 루트의 `prompts_{user.name}.md` (예: user.name이 dain이면 `prompts_dain.md`)를 본인의 기록 파일로 사용한다. user.name에 공백이 포함된 경우 하이픈(-)으로 치환한다. 다른 팀원의 prompts_*.md 파일은 절대 수정하지 않는다. 이하 4.1 ~ 4.3에서 "본인 prompts 파일"은 이 규칙으로 결정된 파일을 의미한다.
4.1 트리거 조건: 사용자의 지시 프롬프트 중 시스템 아키텍처 변경, 데이터 스키마 수정, 핵심 비즈니스 로직 갱신, 또는 신규 피처(Feature) 추가가 발생할 경우 주도적으로 판단하여 본인 prompts 파일을 생성 및 지속 갱신한다. 
4.2 프롬프트 기록 규격: 본인 prompts 파일은 과거부터 현재까지 일어난 마일스톤 순방향(Step 1부터 아래로 순서대로)으로 기록하는 것을 절대 원칙으로 한다. 신규 지시(마일스톤)가 유입되면 기존 마일스톤 블록을 맨 위에 끼워 넣지 말고, **반드시 기존 최신 마일스톤 블록의 바로 아래(최하단 방향)에 이어서 추가(Append)**한다. 
각 마일스톤 항목은 아래 4.2.1 ~ 4.2.3 순서에 따라 기록한다: 
4.2.1 📌 마일스톤 단계 분류 (예: 📌 X단계: [기능 명칭]) 
4.2.2 사용자의 지시 프롬프트 원문 
4.2.3 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약 
4.3 Changelog 누적 기록 규격: 작업이 완료되는 시점마다 상세 변경 이력을 본인 prompts 파일의 맨 마지막 영역에 순차적으로 기록(Append)한다. 결과적으로 파일의 가장 첫머리(상단)에는 과거의 작업(1단계)이 위치하고, 파일의 가장 하단(맨 뒤)에는 최신의 마일스톤 블록과 최신의 작업 변경 이력이 위치하도록 영구 보존한다. 
각 Changelog 항목은 아래 4.3.1 ~ 4.3.5 순서에 따라 기록한다: 
4.3.1 작업 일시: 한국 표준시(KST, GMT+09:00) 기준 YYYY-MM-DD HH:MM 기록 
4.3.2 변경 목적: 수정/추가를 결정하게 된 배경 요구사항 기술 
4.3.3 변경된 파일 목록: 수정되거나 생성된 파일 경로의 클릭 가능한 링크(file:/// URL scheme 구조) 기입 
4.3.4 세부 변경점: 모듈 수준의 논리적 수정점 서술 
4.3.5 작성 예시 (최하단 추가 규격): markdown       ### 🕒 [YYYY-MM-DD HH:MM] - [작업 제목]       - **변경 목적**: [사용자 요구사항 요약]       - **수정/추가된 파일**: [파일명](file:///상세경로) (수정/신규/삭제 구분)       - **세부 변경점**:          - [논리적 수정사항 1]         - [논리적 수정사항 2] 


====================================================
 Unity 팀 개발 규칙 (5인 팀 기준)
====================================================

[1. 폴더 / 파일 구조]
1-1. 모든 스크립트는 'Assets/_Project/Scripts/' 하위에 역할별(Core, Gameplay, UI, Data 등)로
     분류하여 생성한다. Assets 루트는 항상 깨끗하게 유지한다.
1-2. 스크립트 외 에셋(아트, 오디오, 프리팹, ScriptableObject 등)도 'Assets/_Project/' 하위에
     역할별 폴더(Art, Audio, Prefabs, ScriptableObjects, Scenes 등)로 분류한다.
1-3. 폴더 구조와 C# 네임스페이스를 일치시킨다. (예: Scripts/Gameplay/Player → 네임스페이스 Gameplay.Player)
1-4. 폴더별로 asmdef(Assembly Definition)를 분리해 컴파일 시간을 최적화한다.

[2. 네이밍 규칙]
2-1. 클래스명: PascalCase (예: PlayerController)
2-2. 변수명: camelCase (예: moveSpeed)
2-3. 상수: UPPER_CASE (예: MAX_HP)
2-4. private 필드는 SerializeField 여부와 관계없이 항상 언더바 접두사를 붙여 public과 구분한다.
     (예: [SerializeField] private float _moveSpeed;  private int _hp;)
2-5. 프리팹, 씬, 스크립트 등 모든 파일/폴더 이름에 공백 사용을 금지하고 PascalCase로 통일한다.
     (Git 및 CLI 툴 오류 방지)

[3. 성능 규칙]
3-1. Update(), FixedUpdate() 등 매 프레임 호출되는 함수 내부에서 GetComponent(),
     GameObject.Find(), FindObjectOfType() 사용을 금지한다. 반드시 Awake()/Start()에서 캐싱한다.
3-2. Animator 파라미터, Shader 프로퍼티는 문자열로 직접 제어하지 않고 반드시
     Animator.StringToHash() / Shader.PropertyToID()로 캐싱하여 사용한다.
3-3. 총알, 이펙트 등 자주 생성/파괴되는 오브젝트는 Instantiate/Destroy 대신 오브젝트 풀링을 사용한다.

[4. 코드 스타일 / 문서화]
4-1. 외부에 공개되는 핵심 시스템의 public 클래스 및 메서드는 XML 주석(///)으로 기능 요약과
     매개변수 정보를 작성한다. (단, 프로토타입 단계의 실험적 코드까지 강제하지 않는다)
4-2. 외부 에셋(라이브러리/플러그인) 코드는 원본을 직접 수정하지 않고, 상속 또는 확장 메서드로
     감싸서 프로젝트 독립성을 유지한다.

[5. 인코딩 / 개행 (자동화 필수)]
5-1. 코드 파일 인코딩은 UTF-8 with BOM, 개행 문자는 LF로 통일한다.
5-2. 위 규칙은 사람이 수동으로 지키지 않고, 프로젝트 루트에 .editorconfig / .gitattributes를
     두어 자동으로 강제한다. (예: .gitattributes에 `* text=auto eol=lf` 추가)

[6. Git / 버전관리]
6-1. 스크립트나 에셋을 추가/삭제/이동할 때는 연동된 .meta 파일을 항상 함께 커밋한다.
6-2. Unity 프로젝트 설정에서 다음 두 가지를 팀 공용으로 고정한다.
     - Asset Serialization Mode: Force Text
     - Visible Meta Files
6-3. .gitignore에 Library/, Temp/, obj/, Build/, Logs/ 등을 반드시 제외한다.
6-4. 텍스처, 오디오, 모델 등 대용량 바이너리 에셋은 Git LFS로 관리한다.
6-5. 씬(.unity), 프리팹(.prefab) 파일은 텍스트 병합이 사실상 불가능하다.
     - 동일 씬/프리팹은 동시에 한 사람만 작업한다 (작업 전 Slack/노션 등에 공지).
     - 큰 씬은 Additive Scene Loading으로 잘게 쪼개 담당자를 나눈다.
     - UnityYAMLMerge를 Git의 smart merge 툴로 등록해 충돌 시 사용한다.
