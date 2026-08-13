# AAA 핵심 3단계 데이터 수집 프롬프트

## 팀 수집 목표

- 작업자: 2명
- 작업자별 유효 에피소드: 255편
- 주문 번호: 1~15번을 각각 17편
- 전체 목표: 510편
- 예상 시간: 작업자별 약 15~22분 수집 + 약 3~7분 무결성 검사
- 예상 원본 용량: 작업자별 약 2.3GB

`AAA` 씬은 아래 세 행동만 기록한다.

1. `LOOK_AT_ORDER_MONITOR`: 번호 없는 지시문으로 모니터를 올려 본다.
2. `LOOK_AT_SERVING_TRAY`: 번호 없는 지시문으로 트레이를 내려 본다.
3. `PICKUP_SERVING_TRAY`: 이동 없이 `a4`를 한 번 눌러 실제 트레이를 집는다.

매 에피소드는 AI 직원을 배선대 중앙과 같은 X축, 배선대 정면 1.1m 위치에 고정하고
배선대 중앙을 정확히 바라보는 yaw로 시작한다. 수집 중 `a0/a1` 이동은 항상 0이다.

수집기는 성공한 255편만 목표에 포함한다. 픽업 실패, manifest 무결성 실패,
드롭 프레임 또는 드롭 틱이 있는 편은 `Rejected`로 분리하고 같은 주문 번호를
다시 수집한다. 연속 5편이 실패하면 디스크가 계속 차는 것을 막기 위해 중단한다.

## Codex 또는 Claude Code에 그대로 붙여 넣을 프롬프트

아래 코드 블록 전체를 복사한다.

```text
당신은 Unity 학습 데이터 수집 실행 담당자다. 설명만 하지 말고 아래 절차를 실제로
수행하되, 데이터 삭제·기존 데이터 수정·LeRobot 변환·Hugging Face 업로드·Git 커밋은
하지 마라. 목표는 AAA 씬에서 검증을 통과한 핵심 3단계 원본 에피소드 255편을 모으는
것이다.

[성공 기준]
- Accepted 최신 세션에 유효 에피소드가 정확히 255편
- 주문 번호 1~15가 각각 정확히 17편
- 모든 편의 droppedFrameCount=0, droppedTickCount=0, integrity.isValid=true
- 단계 순서가 LOOK_AT_ORDER_MONITOR → LOOK_AT_SERVING_TRAY →
  PICKUP_SERVING_TRAY
- 단계별 행동 프레임이 7/9/3이고 a0/a1은 항상 0
- 모니터 단계 a3는 위 방향, 트레이 단계 a3는 아래 방향, 픽업 단계 a3는 0
- a4=1은 PICKUP_SERVING_TRAY에서 에피소드당 정확히 한 번
- VLM_RESULT와 픽업 전 고객 번호 텍스트가 없음
- 마지막 terminal observation에서 handOccupied=1

[실행 절차]
1. Unity 프로젝트 루트(Assets와 ProjectSettings가 있는 폴더)를 찾고 AGENTS.md를 먼저
   읽어라. 기본 경로가 C:\mainproject이면 그 경로를 사용한다.
2. git status를 확인한다. 추적 중인 로컬 변경이 있으면 절대 stash/reset/checkout하지
   말고 사용자에게 중단 사유를 보고한다. 깨끗하면 다음 명령으로 수집 브랜치를 받는다.
   git fetch origin
   git switch codex/260813-choiminsu-data-collection
   git pull --ff-only
3. Unity 6000.3.19f1로 Assets/_Project/Scenes/AAA.unity를 연다. Console의 기존 로그를
   지우고, CoreStageAutoCollector의 targetEpisodeCount가 255,
   firstOrderNumber가 1, maximumConsecutiveFailures가 5인지 확인한다. 씬이나 Inspector
   값을 저장해서 바꾸지 마라.
4. Unity 제어 도구가 있으면 Play Mode를 시작한다. 없으면 Unity Editor에서 AAA 씬을
   열어 둔 뒤 사용자에게 Play 버튼 한 번만 요청한다. 수집 중에는 게임 입력을 하지
   말고, [AAA AutoCollector] 자동수집 완료 로그가 나올 때까지 기다린다. 완료되면 Play
   Mode를 종료한다. 연속 실패 중단 로그가 나오면 즉시 종료하고 Rejected 원인을
   보고하며 임의 수정하지 마라.
5. 프로젝트 루트의 Python으로 아래 검증을 실제 실행한다. python 명령이 없으면 설치된
   Python 3 실행 파일을 찾아 같은 스크립트를 실행하되 새 패키지는 설치하지 마라.

   PowerShell:
   $accepted = Join-Path $env:USERPROFILE 'AppData\LocalLow\DefaultCompany\mainproject\AAA_CoreStageDataset\Accepted'
   python vla_server/validate_aaa_core_stage_collection.py --root $accepted --latest-session --expected 255 --expected-per-order 17

6. 검증 종료 코드가 0이 아니면 데이터를 삭제하거나 Accepted/Rejected 사이에서 임의로
   옮기지 마라. 실패 에피소드 경로와 모든 오류를 그대로 보고한다. 검증 종료 코드가
   0이면 수집 성공으로 판정한다.
7. 최종 보고에는 다음을 반드시 포함한다.
   - 사용한 Git 브랜치와 커밋 SHA
   - Accepted 최신 session의 절대 경로
   - 유효/무효 에피소드 수
   - 번호 1~15별 편수
   - Rejected가 있으면 편수와 사유
   - Accepted 최신 session 폴더의 전체 바이트와 GB 용량
   - 검증 명령과 종료 코드

[금지 사항]
- 기존 AAA_CoreStageDataset 폴더나 에피소드 삭제 금지
- final_fsm_dataset에 직접 합치기 금지
- LeRobot 변환 및 Hugging Face 업로드 금지
- AAA 씬, 수집 코드, 설정 에셋 저장 변경 금지
- 오류를 숨기거나 실패 편을 성공 편으로 수동 이동 금지
```

## 수집 결과 위치

Unity의 `Application.persistentDataPath` 아래에 저장된다. Windows 기본 경로는 다음과
같다.

```text
C:\Users\<사용자>\AppData\LocalLow\DefaultCompany\mainproject\AAA_CoreStageDataset
├─ Accepted\<장치명>\session_*\episode_*
├─ Rejected\<장치명>\session_*\episode_*
└─ AAA_collection_results.csv
```

팀원이 전달해야 하는 것은 검증을 통과한 `Accepted`의 최신 `session_*` 폴더다.
원본을 받은 담당자가 두 작업자의 255편씩, 총 510편을 다시 통합 검증한 뒤에만 최종
LeRobot 데이터셋에 합친다.
