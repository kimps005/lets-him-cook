# 인수인계 — VLM 트랙 (2026-08-07 마감 시점)

다음 세션은 이 문서부터 읽으면 된다. 상세 이력은 `prompts_dainyeyo.md` 12단계, 하루 요약은 `report_20260807_vlm_track.md`.

---

## 1. 지금 당장 할 일

> **⑥ 관측 배지 결함을 고친 직후 상태다. 그 효과를 아직 판수로 못 쟀다.**

**서빙 15판을 완주해 새 성공률을 확보하는 것**이 다음 액션이다. 조건은 이미 세팅돼 있고 코드도 컴파일 통과 상태다.

### 실행 절차

```bash
# 1. 추론 서버 (현재 죽어 있음 — 반드시 먼저)
python vla_server/serve_xvla_FSM.py --checkpoint TeamMechu/xvla-FSM-serve-tray --port 8765
```
- conda 환경 `vla` (경로: `C:\Users\USER\miniforge3\envs\vla\python.exe`)
- `ws://127.0.0.1:8765/infer 대기 중` 로그가 뜬 뒤에 Unity를 켠다

```
# 2. Unity
Play → Tools → 데모 서빙 → 리허설 배치 시작
```
- `Tools → VLM → 현재 화면 API 스모크 테스트`는 **건너뛸 것** (호출을 낭비하고, 예전에 클라이언트를 잠근 전력이 있다)
- **DashScope API 키**가 환경변수 `DASHSCOPE_API_KEY` 또는 `Tools → VLM → FSM 연결 설정`에 있어야 한다

### 완주 후 나오는 것

```
===== 배치 완료 (15회, XX분) =====
서빙 성공: N/15 | 오배달: N/15
모델 픽업: M/15
```
JSON 리포트는 **완주 시에만** 저장된다 → `%LOCALAPPDATA%Low\DefaultCompany\mainproject\demo_rehearsal_15회_*.json`

---

## 2. 현재 설정값 (전부 로컬, 미커밋)

| 항목 | 값 | 비고 |
|---|---|---|
| `_handoffPitchDownDegrees` | **0** | 배지가 프레임에 들어오게. 원래 10(학습 평균) — **미검증** |
| `_handoffDistanceMeters` | 2.5 | 학습 분포. 건드리지 말 것 |
| `_vlaTimeoutSeconds` / `_vlaRetryCount` | 6초 / 5 | 92% 구성과 동일(6창) |
| `_suspendUntilVlmConfirm` / `_vlmConfirmWaitSeconds` | true / 2.5초 | 판정 올 때까지 자세 고정 |
| `_modelPickup` | **true** | 픽업도 VLA가 |
| `_pickupRandomStart` | false | **정위치**(배선대 앞) |
| `_pickupStartYawSpreadDegrees` | 90 | 매트 정면 기준 ±90° 무작위 |
| `_vlaPickupTimeoutSeconds` | 10초 | 30초면 사이클이 길어져 손님이 퇴장한다 |
| `_cycles` / `_customersPerCycle` | 15 / 3 | 토큰 잔량에 맞춘 값 |
| `_captureWidth` × `Height` (VLM) | 512×288 | 1024×576은 토큰 4배라 무료로는 불가 |
| `_debugDumpFrames` | false | 켜면 `vlm_frames/`에 관측 프레임 저장 |

---

## 3. 미커밋 변경 — 올릴 때 주의

```
M Assets/Editor/DemoServeLauncher.cs           ApproachAlreadyDone 배선
M Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs   배치 판수
M Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs    pitch·픽업 조건·진단
M Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs    ApproachAlreadyDone
M Assets/Scripts/VLA/ObservationFrameCapture.cs         ⭐ 배지 규격 강제
M Assets/Scripts/VLA/QwenVlmFsmClient.cs                해상도 되돌림·덤프 스위치
M prompts_dainyeyo.md
M Assets/SBAggroBSDF.asset                     ← 의도한 변경인지 확인 필요
?? report_20260807_vlm_track.md / .pdf
```

**⚠️ main 직행 금지.** `_handoffPitchDownDegrees = 0`, `_modelPickup = true`, `_cycles = 15`는 **검증 안 된 측정 조건**이라 올리면 팀 기준선이 말없이 바뀐다. **브랜치로 올릴 것.**

```bash
git checkout -b vlm-track-fixes
```

**예외** — `ObservationFrameCapture.cs`는 **버그 수정**이라 우선순위가 높다. VLA·VLM 공용 경로이므로 팀 전체에 영향을 준다(4절 참조). 최민수님과 상의해 별도로 먼저 올려도 좋다.

**이미 main 반영된 것**: `QwenVlmFsmClient`(WaitForEndOfFrame·ResetSession), `VlaInferenceClient`(ActionsSuspended), `plan_v2_track.md`

---

## 4. 팀에 전할 것 (우선순위)

### 🔴 관측 배지 결함 — 최민수님

`ObservationFrameCapture.CaptureJpg`가 `onPreCull` 발화에 의존해 관측 배지 규격이 적용된다고 가정했으나 **실측에서 적용되지 않았다**(게이지 링 노출·×1 크기·빌보드 미회전). VLM 확정률이 0.6%였고, **VLA도 같은 캡처를 쓰므로 학습 분포와 다른 그림을 받고 있었다.**

캡처 직전 `CustomerStatusUI.OrientToCamera`를 직접 호출하도록 우회 수정 → **확정률 48%.** 근본 수정(`CustomerStatusUI` 쪽)은 본편 코드라 협의 필요.

증거 프레임 4장: `C:\Users\USER\mainproject_oracle_track\vlm_frames_badge_bug\`

> **창당 32%라는 수치가 이것 때문일 가능성이 있다. 재측정 가치가 크다.**

### 🟡 리플렉션 계약

`TeleopEvalLauncher.Assemble` 시그니처가 바뀌면 데모 런처가 **실행 시점에** 죽는다(컴파일러가 못 잡는다). 오늘 실제로 당했고 `GetParameters().Length` 검증을 넣어뒀다.

### ⚪ 위생

- `Assets/_Recovery/0 (1).unity` (97,923줄) 커밋돼 있음 — 제거 권장
- `vla_server/__pycache__/*.pyc` 추적 중 — `.gitignore` 누락

---

## 5. 오늘 배운 함정 (반복 금지)

| 함정 | 내용 |
|---|---|
| **Console 탭이 VLM을 죽인다** | `WaitForEndOfFrame`은 Game 뷰가 안 그려지면 재개되지 않는다. 지금은 고쳤지만, 다른 코루틴에도 같은 패턴이 있는지 주의 (`DatasetCapture.cs:95`에 하나 남아 있음) |
| **10~20판으로 판단 금지** | 조건 비교는 **조건당 50판 이상**. 사후에 부분집합 골라 비교하지 말 것 |
| **한 번에 한 변수만** | 조건을 바꾸면 판수가 리셋된다. 앞 배치와 합칠 수 없다 |
| **추측하지 말고 프레임을 봐라** | 오늘 세 번(배지 잘림·관측 규격·천장 조준) 다 저장된 이미지를 열어보고 풀었다. `_debugDumpFrames`를 켜면 된다 (API 토큰 추가 소모 없음) |
| **Unity 크래시 시 로그 회수 불가** | `Editor-prev.log`가 항상 직전 세션인 것은 아니다. 중간 결과는 즉시 `prompts_dainyeyo.md`로 옮길 것 |
| **사이클이 길어지면 손님이 퇴장한다** | 판이 100초를 넘으면 게임 시간이 영업 마감에 도달한다. `영업 마감으로 퇴장`이 **판 도중**에 뜨면 재시도를 줄일 것 (판 종료 후 퇴장은 리셋 동작이라 정상) |
| **학습에 없는 문자열은 조용히 성능을 깎는다** | `SERVE+UNCLEAR`로 47%까지 떨어진 전례. `ACQUIRE+CONFIRMED`도 학습에 없다 |

---

## 6. 미해결 과제

| 순위 | 과제 | 메모 |
|---|---|---|
| 1 | **⑥ 적용 후 서빙 성공률** | 15판 완주. 오라클 92%와 비교 |
| 2 | **픽업 초기 pitch** | 현재 수평(0°)인데 모델이 **천장을 본다**(조준 타깃 0/1175틱, 막은것=CeilingPlate). 배선대는 눈높이보다 아래라 아래로 기울여야 할 가능성 |
| 3 | 핸드오프 pitch 0° 검증 | 학습 평균(10°)과 상충. 성공률로 판단 |
| 4 | VLM 판독률 추가 개선 | 512×288 → 1024×576. **유료 키 필요**(무료 잔량으로 4판밖에 못 돔) |
| 5 | 픽업에 VLM 판정 붙이기 | **재학습 필요** — `ACQUIRE`에는 `UNCLEAR` 라벨뿐 |

### 토큰 실측 (DashScope 무료)

```
11 사이클 / VLM 호출 249회 / 334K
→ 호출당 약 1.3K, 사이클당 약 31K
```
잔량은 DashScope 콘솔에서 확인할 것. **15판 ≈ 465K 필요.** 중간에 끊기면 그 판들은 무효이고 JSON도 안 남는다.

---

## 7. 비상 계획 — 반드시 유지

**`oracle-track` 브랜치를 삭제하지 말 것.**

- 커밋 `3e0ea72d`
- 백업 패치 `C:\Users\USER\mainproject_oracle_track\oracle-track.patch`
- 오라클 조건 **46/50 (92%)** 구성이 그대로 있다
- **완전 오프라인** — VLM은 DashScope 클라우드 의존이라 발표장 네트워크 장애에 취약하다
- **8/13까지 VLM 트랙이 안 풀리면 이것이 발표용 데모다**

---

## 8. 참고 파일

| 위치 | 내용 |
|---|---|
| `prompts_dainyeyo.md` | 전체 이력 (12단계가 오늘) |
| `report_20260807_vlm_track.md` / `.pdf` | 하루 작업 보고서 (7페이지) |
| `plan_v2_track.md` | V2(비FSM) 트랙 계획서 — 다른 팀원 담당 |
| `C:\Users\USER\mainproject_oracle_track\` | oracle-track 패치, 배지 결함 증거 프레임, Editor 로그 백업 |

---

## 9. 발표용 서술 (합의된 표현)

> 이동은 NavMesh가, **타깃 식별과 서빙은 AI가 화면만 보고** 수행합니다. 로봇 시스템의 표준 분업(내비게이션 스택 + 비전 + 조작 정책)을 게임에 옮긴 구조이며, **좌표·좌석 정보는 VLM과 VLA에 일절 전달하지 않습니다.**

- 수치는 **시스템 성공률과 모델 창당 성공률을 함께** 제시할 것 (오라클 조건: 시스템 92% / 창당 32%)
- 픽업은 "못 한다"가 아니라 **"데모에 넣을 만큼 안정적이지 않다"** — 정위치 5/10(n=10)
- "AI가 진짜 보고 하느냐"는 질문에는 코드 한 줄로 답할 수 있다:
  `// 좌표·좌석·Transform은 VLM/FSM/VLA에 전달하지 않는다.`
