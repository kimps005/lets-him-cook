# FSM_TEST

`FSM_TEST.unity`는 `ServeMode.unity`의 독립 복사본이다. 기존 `ServeMode` 씬과
공용 스크립트는 수정하지 않고 `Assets/FSMTest` 아래의 전용 코드만 런타임에 추가한다.

이 평가는 Alibaba Cloud Model Studio의 `qwen3-vl-flash`에 1인칭 카메라 이미지를 보내고,
검증된 다음 세 값만 FSM에 전달한다.

```text
TARGET_CONFIRMED
TARGET_NOT_CONFIRMED
TARGET_UNCLEAR
```

Qwen VLM은 방향, 월드 좌표, NavMesh 경로를 VLA에 전달하지 않는다. 숫자 고객, 빈 트레이,
트레이 반납대를 화면 중앙 기준으로 판정하며 응답은 JSON 모드에서 위 세 문자열로 제한한다.

픽업은 학습과 같은 화면 중앙 조준 규칙을 사용한다. 기존 VLA 클라이언트에 없는 빈 트레이
반납 분기는 `FSM_TEST` 전용 라우터가 `RETURN_TRAY` 단계의 interact만 본편 반납 API에 연결한다.

## 실행

1. Unity에서 `Tools > FSM TEST > Qwen3-VL 연결 설정`을 열고 다음 값을 저장한다.

```text
DASHSCOPE API Key : Alibaba Cloud Model Studio API key
OpenAI Base URL   : 사용하는 리전의 compatible-mode/v1 주소
Model             : qwen3-vl-flash
```

Singapore Workspace 전용 주소 예시:

```text
https://{WorkspaceId}.ap-southeast-1.maas.aliyuncs.com/compatible-mode/v1
```

API 키는 프로젝트나 씬에 기록하지 않고 이 PC의 Unity `EditorPrefs`와 현재 프로세스에만
적용한다. 환경변수를 직접 쓸 때는 `DASHSCOPE_API_KEY`, `QWEN_VLM_BASE_URL`,
`QWEN_VLM_MODEL`을 설정할 수 있다.

2. 파인튜닝 체크포인트로 FSM 서버를 연다.

```powershell
powershell -ExecutionPolicy Bypass `
  -File AITest\LocalModelServer\run_local_xvla_FSM.ps1 `
  -Checkpoint "<account>/xvla-FSM-serve-tray"
```

3. Unity 메뉴에서 실행한다.

```text
Tools > FSM TEST > 서빙 1회 스모크
Tools > FSM TEST > 서빙 10회 스모크
Tools > FSM TEST > 서빙+수거 1회 스모크
Tools > FSM TEST > 서빙+수거 10회 스모크
```

결과는 `Logs/FSMTest`에 저장된다. 결합 평가 JSON에는 Qwen 모델명, confirmed/rejected/
unclear 횟수, API 요청·실패 횟수, 입력·출력·전체 토큰과 평균 지연시간이 포함된다. 화면 좌측 상단에서도 현재
FSM 단계, Qwen 판정과 연결 오류를 확인할 수 있다.
