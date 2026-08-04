# X-VLA-FSM 별도 파이프라인

기존 `convert_to_lerobot.py`, `train_xvla.py`, `serve_xvla.py`는 그대로 둔다.
새 모델·데이터셋·체크포인트 이름에는 `FSM`을 포함해 기존 V2와 섞이지 않게 한다.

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

`--dry-run`만 제거한다. 출력 경로는 존재하지 않아야 한다.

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

`train_xvla_FSM.py`는 방향 힌트 사용과 `FSM` 없는 모델 이름을 거부한다.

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
collect and return the tray TASK_STAGE=CHECK_TRAY_STATION VLM_RESULT=TARGET_CONFIRMED
```

Unity에서는 기존 `VlaInferenceClient`를 바꾸지 않고 같은 GameObject에
`VlaInferenceFSMInstructionBridge`를 추가한다. 새 FSM 서버 기본 포트는 8766이므로
클라이언트 서버 주소를 `ws://127.0.0.1:8766/infer`로 설정한다. 실제 VLM 또는
녹화용 oracle은 bridge의 `ApplyVlmResult`와 작업 전이 메서드를 호출한다.

`serve_xvla_FSM.py`는 두 접미사가 없는 관측을 오류로 반환한다.

## 레거시 트레이 라벨의 한계

기존 44편에는 실제 `vlmResult`가 없다. 변환기가 화면 중앙의 유효한 빈 트레이나
반납 장소라는 저장 근거가 있을 때만 `TARGET_CONFIRMED`를 만들며, 근거가 없으면
`TARGET_UNCLEAR`로 둔다. 잘못된 물체를 중앙에 둔 근거가 없으므로
`TARGET_NOT_CONFIRMED`는 합성하지 않는다. 이 부정 사례는 향후 실제 VLM 또는
Unity 녹화용 oracle로 수집해야 한다.
