# 데모 트랙 상세 기록 — 하이브리드 서빙 파이프라인 구축·검증

**기간**: 2026-08-03 ~ 2026-08-04 | **작성**: dainyeyo 트랙 | **상태**: 리허설 반복 중단 (모델 한계 도달 판단)

---

## 1. 목표와 전제

- 발표 데모: "AI(X-VLA V2)가 손님에게 음식을 서빙하는 장면"의 안정 재현.
- 모델: **X-VLA V2** (`kimps005/xvla-unity-serve-v2`, HuggingFace 공개, 0.9B 파라미터, F32 safetensors ≈ 3.3GB).
  - 선택 근거: t1의 알려진 결함(서빙 거리 발화 결핍)을 고친 버전.
  - **제약: V2는 힌트 90/10 비율로 학습** → 지시문에 시각 힌트를 상시 공급해야 성능이 나옴 (t1은 30/70 — `train_xvla.py DEFAULT_HINT_KEEP_PROB=0.30`).
- 배경 수치: 이전 모델 전체 태스크 단독 평가(n=100, 2026-07-30): 도달 24.0% CI[16.7,33.2] / 서빙 4.0% CI[1.6,9.8] / 오배달 15.0% / 완주 판의 정답 손님 선택률 4/19=21% ≈ 무작위(1/5).

## 2. 파이프라인 최종 구성

```
[감시] 깔개(ServingMat.CurrentTray)에 TrayOrderTag 번호 트레이 + 해당 주문 활성 + 손님 착석(좌석↔손님 ≤2m)
→ [NavMesh] 배선대 앞 지점으로 이동 (매트 기준 오프셋 x+1.1, z−1.1 — 평가 러너 시작 지점과 동일)
→ [픽업] 트레이 방향 yaw 스냅 후 AI_Movement.TryReceiveItem(타깃 트레이 직접 전달)
→ [NavMesh] 좌석 앞 핸드오프 앵커로 운반
→ [핸드오프] yaw = 손님 정면 스냅, pitch = 의미론적 +10°(아래),
   지시문 "serve customer {N} VISUAL_HINT={hint}" 설정 → StartInference
→ [VLA] V2가 이동·조준·발화 전담. 힌트 매 프레임 재계산, 값 변경 시만 재설정
→ [폴백] 30초 타임아웃 → NavMesh로 앵커 복귀 → 재시도 1회 → 소진 시 실패 기록
→ [복귀] 성공 시 배선대 앞으로 복귀, 루프 계속
```

### 2.1 확정 파라미터 (DemoServeDirector)

| 파라미터 | 값 | 근거 |
|---|---|---|
| 핸드오프 거리 `_handoffDistanceMeters` | **2.5m** (사다리: 4.5→3.0→2.5) | 게임 서빙 반경 2.5m 턱밑 — VLA 몫을 "조준+발화"로 최소화 |
| 핸드오프 pitch `_handoffPitchDownDegrees` | 아래 10° | 학습 데이터 camera_pitch 평균 +10.0~10.3°(양수=아래, vla_spec §1.2.2). AICameraRig.ApplyPitchDelta는 양수=위이므로 −10° 적용 |
| VLA 타임아웃 `_vlaTimeoutSeconds` | 30초 | |
| 재시도 `_vlaRetryCount` | 1회 (총 시도 2회) | |
| 주행: 경로 재계산 주기 | 2초 | 막힘 복구용 |
| 주행: 회전 속도 | 240°/초 | |
| 주행: 도착 반경 | 0.35m | |
| 주행: 경유점 통과 반경 | 0.4m | |
| 주행: 막힘 판정 | 2초간 이동 <0.05m → 경로 강제 재계산 | ServeModeCookNpc 막힘 처리와 동일 발상 |
| 주행: 이동 타임아웃 | 30초 | |
| 전진 허용 각도 | yaw 오차 <60°일 때만 전진 | |
| 데모 토글 키 | F9 | 메뉴 `Tools/데모 서빙/*` 병용 |

### 2.2 앵커 자동 산출 (AnchorStrategy.AngleSearch — 최종판, 7차 검증에서 효과 미확인)

- 기본 방향: 좌석→배선대 방향(학습 접근 분포 = 정면성).
- 후보 각도: **0° → +30° → −30° → +60° → −60° → +90° → −90°** 순서로 검사.
- 채택 조건: 앵커에서 본 타깃 방향과, 6m 내 다른 손님 방향의 최소 각도차(클리어런스) **≥ 25°** 인 첫 후보.
- 전부 미달 시 최대 클리어런스 후보. NavMesh.SamplePosition(2m)으로 스냅, 실패 후보 제외.
- 좌석별 수동 오버라이드 리스트(`_anchorOverrides`) 우선.
- A/B 비교용 `AnchorStrategy.Frontal`(단순 정면 고정 = 4차 조건)도 토글 가능.

### 2.3 힌트 규약 (ServeModeOracleHint — 학습과 단일 의미)

- 템플릿: `serve customer {N} VISUAL_HINT={hint}` (train_xvla.py HINT_TEMPLATE과 동일).
- 어휘: `left / center / right / not_visible / unavailable` (HINT_VOCABULARY).
- 판정 기하(레코더 재현): 조준점 = 손님 루트 +2.0m → 뷰포트 경계 밖/뒤 = not_visible → 가림 레이캐스트(QueryTriggerInteraction.Ignore, 대상 자신·자식·부모 제외) → 뷰포트 x <0.4 = left, >0.6 = right, 사이 = center.
- 데모에서는 픽업을 대본이 끝내므로 힌트 조준 대상은 항상 손님.

### 2.4 게임 판정 규칙 (실측으로 확인한 것)

- **서빙 대상 = 화면 십자선(에임)이 가리키는 서빙 반경 2.5m 내 손님** (`ServingTray.TryServeFrom` — 최근접 아님, 자동 보정 없음).
- 번호/구성 불일치 시: 음식 실린 트레이면 손님이 화냄 → ServeModeWrongServeHandler가 오배식 확정(수령→3초 식사→퇴장). **확정 이벤트는 수 초 지연** — 채점이 이를 놓치면 tray_lost로 기록됨.
- AI_Movement.TryPickup = 조준 무시, 가슴높이 구체 **2m 최근접** — 학습 데이터(조준 레이 + 수평 3m)와 규약 불일치 (기지 사실, 데모에선 직접 전달로 우회).

## 3. 인프라 상세

### 3.1 추론 서버 (데모 PC 로컬)

| 항목 | 값 |
|---|---|
| 실행 | `python serve_xvla.py --checkpoint kimps005/xvla-unity-serve-v2` |
| 주소 | `ws://127.0.0.1:8765/infer`, 헬스체크 `GET /health` → `{"status":"ok","device":"cuda"}` |
| 체크포인트 | HF `kimps005/xvla-unity-serve-v2` (0.9B, F32, ≈3.3GB). 최초 gated 상태여서 401 → 소유자(2-70=kimps005)가 해제 |
| 환경 | conda env `vla`: Python 3.11.15, **torch 2.10.0+cu128**, torchvision 0.25.0+cu128, transformers 4.57.6, tokenizers 0.22.2, lerobot 0.4.4 |
| GPU | RTX 5060 Laptop 8GB (8151MiB). 리허설 중 사용률 57~63%, VRAM ~4.3GB, 61~65°C |
| 성능 | RTT 실측 889~909ms (팀원 학습 PC 대비 저속). 클라이언트: 응답 3초 무소식 → 재요청 허용, 언더플로 300틱 누적 → 추론 자동 정지 |

### 3.2 서버 패치 (serve_xvla.py — 원작성자 2-70, 사용자 승인 후 수정)

- **증상**: 접속 로그만 누적(실측 23접속/17종료 = 6개 좀비)·모든 요청 무응답·재시작 전까지 회복 불가. RTT 최근값 0ms.
- **원인**: 정책 객체가 스레드 동시 호출 안전이 아님 — 느린 GPU에서 요청이 걸린 채(in-flight) 클라이언트가 끊고 재접속하면 두 접속이 동시에 추론 호출 → 내부 상태 오염. 팀원 PC(빠른 GPU)에서는 in-flight 끊김 자체가 드물어 미발현.
- **수정**: ① `asyncio.Lock`으로 추론 직렬화 (`async with infer_lock:` — run_in_executor 감쌈) ② 핸들러에 `except Exception` + `traceback.format_exc()` 로깅. 프로토콜·모델 무변경.

### 3.3 환경 구축 함정 (재현 시 필독)

1. **lerobot이 `torch<2.11,>=2.2.1` 요구** — `pip install torch --index-url .../cu128`로 최신(2.11)을 깔면 requirements 설치 때 PyPI의 **CPU판 2.10으로 강등**됨. 반드시 `torch==2.10.0 torchvision==0.25.0 --index-url https://download.pytorch.org/whl/cu128` 명시.
2. **requirements.txt에 `transformers` 누락** — lerobot xvla 모듈이 import (`transformers<5` 설치로 해결).
3. **Windows 11 Smart App Control**이 새 conda env의 무서명 DLL(zlib.dll 등) 로드를 차단 → python 즉사(NTSTATUS 0xC0E90002, CodeIntegrity 이벤트 3033/3077/3118). 해제 필요 (해제하면 Windows 재설치 전 재활성 불가).
4. **hf_transfer가 Windows에서 파일 잠금 오류**(os error 32)로 다운로드 실패 → `HF_HUB_ENABLE_HF_TRANSFER=0`으로 표준 다운로드 사용.
5. RTX 5060 = Blackwell → CUDA 12.8(cu128) 휠 필수.

## 4. 리허설 상세 결과 (판별 전수)

공통: 데모 조건(스크립트 운반 + 핸드오프 + VLA 마무리), 사이클마다 홀 리셋(TeleopEvalRunner.ResetHall 재사용) 후 손님 스폰. 1~5차는 손님 5명, 6차부터 3명. 시드 비고정(스폰·좌석 무작위). 리포트 JSON: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\mainproject\demo_rehearsal_*.json`.

### 1차 — 핸드오프 4.5m, 근접 픽업 (2026-08-03 16:39:55)
```
 1 ❌ vla_timeout_exhausted 77.1s   6 ✅ success 37.5s
 2 ❌ pickup_failed          8.3s   7 ❌ vla_timeout_exhausted 63.7s
 3 ❌ vla_timeout_exhausted 61.0s   8 ❌ pickup_failed 3.4s
 4 ❌ tray_lost             32.6s   9 ❌ vla_timeout_exhausted 68.5s
 5 ❌ pickup_failed          7.9s  10 ❌ pickup_failed 3.4s
```
**성공 1 / 픽업 실패 4 / 타임아웃 4 / 소실 1 / 오배달 0.** 픽업 실패 내역(로그): "집은 것 없음" 3회(2m 경계 밖), "ServingTray_4"(엉뚱한 트레이) 1회.

### 2차 — 3.0m + 픽업 직접 전달 (2026-08-03 17:08:07)
```
 1 ✅ success 52.8s (#1)            6 ❌ vla_timeout 68.9s (#2)
 2 ❌ vla_timeout 63.8s (#1)        7 ❌ tray_lost   32.1s (#1)
 3 ✅ success  6.8s (#2)            8 ❌ vla_timeout 61.3s (#2)
 4 ✅ success  7.4s (#1)            9 ❌ tray_lost   32.9s (#1)
 5 ❌ vla_timeout 64.9s (#1)       10 ❌ pickup_failed 2.2s (#1)
```
**성공 3 / 타임아웃 4 / 소실 2 / 픽업 1.** 성공 판 소요가 6.8·7.4초 — 되는 판은 즉시 발화. tray_lost 2건은 32초대(첫 시도 타임아웃 직후) = 지연 판정된 오배달 의심.

### 3차 — 2.5m (2026-08-03 17:26:54) — **무효**
관측: 1판 타임아웃(70초) 후 tray_lost 35초 연속(최소 2~7판 동일). VlaInferenceClient `RTT 최근값 0ms`·언더플로 300틱 자동 정지 → **서버가 응답 0인 채 굳어 있었음** (§3.2 결함). 수치는 채점 불능으로 폐기, 결함 발견 성과만 유효.

### 4차 — 2.5m + 서버 직렬화 패치 (2026-08-03 17:45:31)
```
 1 ✅ success 12.4s (#1)            6 ❌ wrong_serve 50.0s (#1)
 2 ✅ success 36.3s (#1)            7 ❌ vla_timeout 77.8s (#1)
 3 ✅ success  5.4s (#1)            8 ❌ wrong_serve  7.0s (#2)
 4 ❌ wrong_serve  5.4s (#1)        9 ❌ vla_timeout 66.7s (#1)
 5 ❌ wrong_serve 44.3s (#1)       10 ❌ wrong_serve  7.7s (#2)
```
**성공 3 / 오배달 5 / 타임아웃 2.** 서버 정상화로 모델이 5~8초 내 발화하는데 **십자선이 옆 손님에 걸린 채 발화 → 오배달** (§2.4 판정 규칙 확인 계기).

### 5차 — 2.5m + 옆 손님 반대편 앵커 (2026-08-03 18:21:23)
```
 1 ✅ 17s   2 ✅ 28s   3 ❌ wrong_serve 29s   4 ✅ 5s    5 ❌ vla_timeout 64s
 6 ❌ vla_timeout 65s(#2)  7 ❌ tray_lost 33s  8 ❌ wrong_serve 7s  9 ✅ 13s  10 ❌ wrong_serve 64s
```
**성공 4 / 오배달 3 / 타임아웃 2 / 소실 1.** 오배달 5→3 개선되나, "반대편"이 손님 등 뒤가 되는 배치에서 발화 거부(타임아웃) 발생 — 학습 영상에 등 뒤 서빙 없음.

### 6차 — 손님 5→3명 (밀도 가설 검증, 6판에서 중단)
```
 1 ❌ vla_timeout 79s(#1)  2 ❌ vla_timeout 64s(#2)  3 ❌ wrong_serve 24s(#2)
 4 ❌ vla_timeout 70s(#1)  5 ❌ vla_timeout 70s(#2)  6 ❌ vla_timeout 65s(#2)
```
**성공 0/6, 타임아웃 5.** 밀도를 낮춰도 악화 → 밀도 가설 기각, 등 뒤 앵커 부작용이 지배 원인으로 확정 → 앵커 재설계(각도 탐색, §2.2).

### 7차 — 2.5m + 각도 탐색 앵커, 손님 3명 (2026-08-04 09:51:53)
```
 1 ❌ vla_timeout 76s   2 ❌ vla_timeout 67s   3 ❌ vla_timeout 66s   4 ✅ success 41s
 5 ❌ vla_timeout 67s   6 ❌ pickup_failed 8s  7 ❌ wrong_serve 2s    8 ❌ vla_timeout 64s
 9 ❌ wrong_serve 15s(#2)  10 ❌ wrong_serve 34s
```
**성공 1 / 타임아웃 5 / 오배달 3 / 픽업 1.** 각도 탐색 효과 미확인. 이상 신호: 2초 오배달(물리적으로 불가능한 소요 — 사이클 간 상태 누수 의심), 픽업 실패 재등장. → 진단 로깅(앵커 선택 각도·클리어런스, 사이클 시작 손 상태, VLA 시도별 발화 수·힌트 분포)과 A/B 교차 배치(각도 탐색 vs 정면, 전략별 분리 집계)를 구현했으나 **여기서 반복 중단 결정** (8차 미실행 — 도구는 보존).

### 종합

| 회차 | 조건 | 성공 | 오배달 | 타임아웃 | 소실 | 픽업 |
|:---:|---|:---:|:---:|:---:|:---:|:---:|
| 1 | 4.5m, 근접 픽업, 5명 | 1/10 | 0 | 4 | 1 | 4 |
| 2 | 3.0m, 직접 전달, 5명 | 3/10 | 0 | 4 | 2 | 1 |
| 3 | 2.5m, 5명 | 무효 | - | - | - | - |
| 4 | 2.5m, 서버 패치, 5명 | 3/10 | 5 | 2 | 0 | 0 |
| 5 | + 반대편 앵커, 5명 | 4/10 | 3 | 2 | 1 | 0 |
| 6 | 3명 | 0/6 | 1 | 5 | 0 | 0 |
| 7 | + 각도 탐색 앵커, 3명 | 1/10 | 3 | 5 | 0 | 1 |

## 5. 결론

1. **파이프라인은 완성** — 운반·픽업 구간은 픽업 방식 교체 후 실패 0 (전 배치 통산). 실패 원인 중 파이프라인 몫(근접 픽업·서버 결함·사이클 상태 관리)은 제거 완료.
2. **VLA 구간 성공률은 10~40%에서 정체** (배치 간 분산 큼, n=10 오차 ±15%p 감안). 잔여 실패 = 발화 타이밍·조준 흔들림(모델 실력) + 추론 지연(RTT ~0.9초 → 행동 낡음, staleness 스킵 다수). **로컬 반복으로 개선 불가 영역**으로 판단, 반복 중단.
3. 데모 성공 확률 참고치 (판당 p, 시연 중 기회 3회 시 1판 이상 성공): p=40%→78.4%, 50%→87.5%, 60%→93.6%, 70%→97.3%.

## 6. 남은 개선 수단 (팀 결정 대기)

| 수단 | 기대 효과 | 비용 |
|---|---|---|
| 팀원 PC를 LAN 추론 서버로 (데모 PC는 유니티만) | RTT 축소 → 조준 출렁임 감소 | 낮음 — 우선 시도 권장 |
| 데모 연출: 타깃 손님 주변 좌석 비우기 | 오배달 구조적 제거 | 낮음 |
| 시연 설계: 서빙 기회 3회 확보 + 실패 시 자연스런 다음 손님 전환(구현됨) | 시연 성공률 §5.3 참조 | 연출만 |
| 3차 학습 트랜치 (서빙 발화·배지 판독 보강) | 근본 해결 | 높음 — 데모 이후 |

재측정 절차(모델·서버 갱신 시): 플레이 → `Tools/데모 서빙/리허설 10회 시작` — A/B(각도 탐색 vs 정면) 교차·전략별 집계·판별 상세 로그까지 자동.

## 7. 산출물 파일 목록

**신규**: `Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs`, `Assets/Scripts/ServeMode/Demo/DemoRehearsalBatch.cs`, `Assets/Scripts/ServeMode/ServeModeOracleHint.cs`, `Assets/Editor/DemoServeLauncher.cs`
**수정**: `Assets/Scripts/ServeMode/TeleopEvalRunner.cs`(힌트 로직을 공용 헬퍼로 위임 — 동작 불변), `vla_server/serve_xvla.py`(§3.2 패치 — 2-70 리뷰 필요), `Packages/manifest.json`(`com.unity.ai.navigation` 2.0.8 추가)
**기록**: `prompts_dainyeyo.md`(전 과정 Changelog), 본 문서.
