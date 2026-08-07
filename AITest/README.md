# AIModelTest 전용 로컬 X-VLA 검증

이 폴더와 `Assets/AITest`만 파인튜닝 모델 검증에 사용한다. 원본 `ServeMode` 씬과
`Assets/Scripts`, `Assets/_Project/Scripts`, 기존 `vla_server` 파일은 수정하지 않는다.

## 로컬 서버

프로젝트 루트 CMD/PowerShell에서:

```powershell
powershell -ExecutionPolicy Bypass -File AITest\LocalModelServer\setup_local_xvla.ps1
powershell -ExecutionPolicy Bypass -File AITest\LocalModelServer\run_local_xvla.ps1
```

체크포인트는 비공개 `kimps005/xvla-unity-serve-v1`, 서버 주소는
`ws://127.0.0.1:8765/infer`다.

## Unity 평가

Unity 메뉴에서 다음 중 하나를 실행한다.

- `Tools > AI Model Test > 1회 서빙+수거 스모크`
- `Tools > AI Model Test > 10회 평가 (8회 성공까지)`
- `Tools > AI Model Test > 10회 방향 힌트 진단 (1묶음)`
- `Tools > AI Model Test > 30회 평가 (20회 성공까지)`

`AIModelTest`에서는 플레이어가 원래 요리사 외형·1인칭 카메라·입력을 유지한다.
자동 CookRig는 비활성화되고, 별도 `TeleopWorkerRig` 직원만 X-VLA가 조작한다.
AI의 1인칭 카메라는 모델 관측용으로만 수동 렌더되므로 게임 화면을 가져가지 않는다.

10회 평가는 8/10 미만이면 다음 시드 10개로 새 묶음을 자동 시작한다.
방향 힌트 진단은 서빙 구간에만 정답 방향 힌트를 주고 수거는 `unavailable`을 유지하며,
기본 출시 성능과 섞이지 않도록 리포트의 `evaluationMode`에 별도 표기한다.

1회 성공은 올바른 손님에게 서빙하고, 식사가 끝난 뒤 같은 빈 트레이를 집어
`TrayStation`에 반납하는 것까지 모두 성공한 경우다. 결과는
`Logs/VlaEvaluation/*.json`에 매 회 갱신된다.

## 리포트 읽는 법 — 주의 두 가지

**1. 성능을 주장할 때는 `cumulativeSuccessRate`를 쓴다.**

`successes`와 `gatePassed`는 **그 묶음 하나만의** 값이다. 기준 미달이면 다음 시드로 묶음을
자동 반복하므로, 통과한 묶음만 인용하면 성공률이 부풀려진다. 실력이 50%여도 10회 중
8회 이상 성공할 확률이 5.5%라 평균 18묶음이면 우연히 통과한다.

리포트에는 전체 시도를 분모로 한 `cumulativeRollouts` / `cumulativeSuccesses` /
`cumulativeSuccessRate`가 함께 기록된다. 포트폴리오·보고서에는 이 값을 쓴다.
단일 실행만으로 판단하려면 `maxBatches=1`로 고정한다.

**2. 같은 시드라도 결과가 재현되지 않는다.**

시드는 **손님 배치·좌석·주문 번호 등 시나리오만** 고정한다. 정책 실행은 추론 왕복 지연과
청크 도착 시점에 따라 매번 달라지므로, 같은 시드가 다른 결과를 낸다(실측: 동일 시드 10개로
서빙 0/10과 2/10이 모두 관측됨). 리포트의 `seedScope` 필드에도 같은 내용이 적힌다.

10회 규모에서는 성공률 오차가 ±25% 수준이라 개선 여부를 판정할 수 없다. 비교가 목적이면
30회 이상, 성능 주장이 목적이면 100회를 쓴다.

## 진단 필드

| 필드 | 의미 | 읽는 법 |
|---|---|---|
| `serveHintResponse` | 힌트별 yaw·forward 평균과 부호 일치 수 | 부호 일치율이 50%(무작위) 근처면 모델이 힌트를 무시한다 |
| `serveA4Stats` | 손님 거리 구간별 interact 확률 분포 | 중간값 없이 0/1만 나오면 출력이 포화된 것 |
| `serveStalenessSkippedTicks` | 낡아서 버린 틱 수 | 크면 정책이 과거 화면 기준으로 조작한다 |
| `serveUnderflowTicks` | 버퍼 언더플로 틱 수 | 서버가 제어 주기(10Hz)를 못 따라온 정도 |
