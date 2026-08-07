# X-VLA-FSM 별도 파이프라인

새 모델·데이터셋·체크포인트 이름에는 `FSM`을 포함한다. 학습 출발점은 항상
`lerobot/xvla-base`이며 V2 체크포인트는 이 경로에서 사용하지 않는다.

## 1. 원본 무수정 dry-run

```powershell
python vla_server/convert_to_lerobot_FSM.py `
  --root "<FirstPersonVlmVlaDataset_MainGameParityV3>" `
  --root "<FirstPersonVlmVlaDataset_TrayCollection_MainGameParityV1>" `
  --output "<tranche_FSM_lerobot>" `
  --repo-id "TeamMechu/serve-tray-FSM" `
  --dry-run
```

변환기는 원본 JSONL을 쓰지 않는다. 서빙 성공 이벤트 프레임을 `SERVE`로
보정하고, 기존 트레이 녹화는 저장된 `candidateOracle`, `targetVisible`, `hint`,
상호작용 결과만 사용해 메모리에서 FSM 라벨을 만든다.

## 2. 변환

`--dry-run`만 제거한다. 출력 경로는 존재하지 않아야 한다. 변환기는 Unity
추론과 같은 JPEG 품질 85 왕복을 적용한 뒤 256x256으로 줄이고, 마지막에
LeRobot 메타데이터를 명시적으로 `finalize()`한다. 원본 RGB24는 수정하지 않는다.

## 3. 학습

```powershell
python vla_server/train_xvla_FSM.py `
  --dataset-root "<tranche_FSM_lerobot>" `
  --repo-id "TeamMechu/serve-tray-FSM" `
  --output-dir "runs/xvla-FSM-t1" `
  --steps 30000 `
  --batch-size 16 `
  --hint-keep-prob 0
```

`train_xvla_FSM.py`는 `VISUAL_HINT`를 덧붙이지 않고 저장된 FSM task 문자열을
그대로 학습한다. 방향 힌트 사용, `FSM` 없는 이름, `lerobot/xvla-base`가 아닌
출발 체크포인트를 모두 거부한다.

기존 수거 녹화는 빈 트레이를 집는 행동 프레임에 이미 다음 단계인
`SEARCH_TRAY_STATION`을 저장했다. 학습기는 원본과 공유 데이터셋을 수정하지 않고,
`handOccupied=0`이면서 현재 `interact=1`인 해당 300프레임의 task만
`APPROACH_EMPTY_TRAY VLM_RESULT=TARGET_CONFIRMED`로 보정한 뒤 전처리한다.

### Modal GPU 학습

Modal에서도 기존 데이터셋·체크포인트 볼륨과 분리한다.

```powershell
modal volume create vla-fsm-dataset
modal volume put vla-fsm-dataset "<tranche_FSM_lerobot>" /tranche_FSM
modal run vla_server/modal_train_FSM.py::verify
modal run --detach vla_server/modal_train_FSM.py --steps 30000 --run-name FSM_t1
modal run vla_server/modal_push_FSM.py --hf-repo "<account>/xvla-FSM-serve-tray"
```

이 경로는 `vla-fsm-dataset`, `vla-fsm-checkpoints`만 사용하며 방향 힌트
보존율을 명령행에서 받지 않고 항상 0으로 전달한다.

## 4. 추론

```powershell
python vla_server/serve_xvla_FSM.py `
  --checkpoint "<xvla-FSM-checkpoint>" `
  --port 8766
```

Unity 요청 문자열 예시:

```text
serve customer 7 TASK_STAGE=APPROACH_CUSTOMER VLM_RESULT=TARGET_CONFIRMED
collect and return the tray TASK_STAGE=CHECK_TRAY_STATION VLM_RESULT=TARGET_UNCLEAR
```

Unity의 `VlaInferenceClient`는 시작할 때 같은 GameObject에
`VlaInferenceFSMInstructionBridge`가 없으면 자동으로 추가한다. 브리지가 FSM 서버
기본 주소 `ws://127.0.0.1:8766/infer`와 초기 서빙 FSM 문자열을 적용한다. 실제 VLM 또는
녹화용 oracle은 bridge의 `ApplyVlmResult`와 작업 전이 메서드를 호출한다.

`serve_xvla_FSM.py`는 두 접미사가 없는 관측을 오류로 반환한다.

## 5. 파인튜닝 종료 후 검증 순서

학습이 끝나면 체크포인트를 바로 Unity 게이트에 넣지 않고 아래 순서로 확인한다.

### 5.1 변환 데이터 계약 재확인

```powershell
.\.venv-vla\Scripts\python.exe vla_server\validate_FSM_dataset.py `
  --root datasets\tranche_FSM `
  --expected-serve 300 `
  --expected-collect 300
```

이 검사는 현재 변환 산출물의 600편·80,271프레임, 5D 상태/행동, FSM 문자열,
`visual_hint=unavailable`을 GPU 없이 확인한다.

### 5.2 Modal 체크포인트 추론 점검

```powershell
modal run vla_server/modal_check_FSM.py `
  --run-name FSM_t1 `
  --step 30000 `
  --samples 20
```

학습 데이터의 interact 양성·음성 프레임으로 모델 로드와 `(chunk, 5)` 출력 계약을
검사한다. 이것은 학습 재현 점검이며 일반화 성능은 아니다.

### 5.3 체크포인트 업로드와 로컬 서버

```powershell
modal run vla_server/modal_push_FSM.py `
  --hf-repo "<account>/xvla-FSM-serve-tray" `
  --run-name FSM_t1 `
  --step 30000

powershell -ExecutionPolicy Bypass `
  -File AITest\LocalModelServer\run_local_xvla_FSM.ps1 `
  -Checkpoint "<account>/xvla-FSM-serve-tray"
```

서버가 열린 뒤 별도 터미널에서 계약 스모크를 실행한다.

```powershell
.\.venv-vla\Scripts\python.exe vla_server\smoke_xvla_FSM.py
```

### 5.4 Unity 평가

1. 실제 VLM 연결 전에는 중앙 대상 oracle 확인으로 `VLA+FSM`만 분리 평가한다.
2. 서빙 10회와 수거 10회 스모크에서 배관·단계 전이·상호작용을 확인한다.
3. 이상이 없으면 작업별 30회 진단을 실행한다.
4. 실제 VLM을 연결한 뒤 작업별 100회 홀드아웃으로 최종 성공률을 측정한다.

현재 Unity 평가 러너에는 실제 VLM 호출부가 아직 없다. 트레이 획득 후
`SEARCH_CUSTOMER`에서 중앙 번호 확인으로 넘어가는 연결부를 구현하기 전의 롤아웃은
최종 VLM+FSM+VLA 성능으로 보고하지 않는다.

## 레거시 트레이 라벨의 한계

기존 수거 300편에는 실제 `vlmResult`가 없다. 변환기가 화면 중앙의 유효한 빈 트레이나
반납 장소라는 저장 근거가 있을 때만 `TARGET_CONFIRMED`를 만들며, 근거가 없으면
`TARGET_UNCLEAR`로 둔다. 잘못된 물체를 중앙에 둔 근거가 없으므로
`TARGET_NOT_CONFIRMED`는 합성하지 않는다. 현재 Unity 수거 FSM은 실제 VLM의
`TARGET_NOT_CONFIRMED`를 동일한 계속 탐색 의미인 `TARGET_UNCLEAR`로 정규화해
학습 문자열 분포를 벗어나지 않게 한다.
