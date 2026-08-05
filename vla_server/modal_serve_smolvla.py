"""SmolVLA 추론 서버의 Modal 원격 배포 — 로컬 GPU 경합(TDR) 우회 (2026-08-03 사고 대응).

로컬 RTX 5060에서 Unity 렌더와 추론이 GPU를 나눠 쓰면 긴 커널이 Windows TDR
워치독(2초)에 걸려 드라이버가 리셋되고 CUDA 컨텍스트가 영구 사망한다
(n=100 1~3차 시도 실측: nvlddmkm 153, 약 5~10 롤아웃마다 재발). 추론을 전용
클라우드 GPU로 옮기면 경합이 원천 소멸한다. 8/21 데모에서도 같은 방식을 쓰면
데모 PC 사양·경합 문제가 사라진다.

    # 배포 (URL이 고정되므로 한 번만)
    modal deploy vla_server/modal_serve_smolvla.py
    # → https://<workspace>--vla-smolvla-serve-serve.modal.run

    # Unity 쪽 접속 주소 (VlaInferenceClient._serverUrl)
    wss://<workspace>--vla-smolvla-serve-serve.modal.run/infer

체크포인트는 `vla-serve-checkpoints` 볼륨의 /smolvla_t2/step_030000을 그대로 읽는다
(로컬 다운로드본과 동일 파일). FastAPI 앱 정의는 `serve_smolvla`를 재사용하므로
프로토콜·관측 변환·클램프 로직이 로컬 서버와 완전히 같다.

주의: 콜드 스타트(컨테이너 기동 + 모델 로드)가 1~2분이다. 배치 시작 전에 헬스체크로
워밍업할 것. scaledown_window(10분) 안에 요청이 이어지면 재기동 없이 유지된다.
"""

import modal

from modal_train_smolvla import base_image, checkpoint_volume, hf_cache_volume

# 서빙 전용 의존성 추가. serve_smolvla가 모듈 최상단에서 uvicorn을 import하므로
# 실제 서버는 Modal이 돌려도 패키지는 있어야 한다.
# `modal_train_smolvla`도 소스에 포함해야 한다 — Modal은 실행 파일이 import하는
# 형제 모듈을 자동으로 올려주지 않는다 (modal_push.py에서 겪은 것과 동일).
serve_image = base_image.pip_install(
    "fastapi",
    "uvicorn",
    "websockets",
).add_local_python_source("serve_smolvla", "modal_train_smolvla")

app = modal.App("vla-smolvla-serve", image=serve_image)

# 서빙할 체크포인트 — 실험 라운드마다 바꾼다(볼륨 경로 그대로).
#   smolvla_t2      : pos_weight 51.5 (n=100 기준선)
#   smolvla-t2-pw25 : pos_weight 25   (2026-08-04 재학습)
CHECKPOINT_PATH = "/out/smolvla-t2-pw25/step_030000"


@app.function(
    gpu="L40S",
    cpu=4,
    memory=16 * 1024,
    volumes={
        "/out": checkpoint_volume,
        "/cache/huggingface": hf_cache_volume,
    },
    # 평가 중 롤아웃 간격(수 초~2분)에 컨테이너가 죽지 않도록 여유를 둔다.
    # 배치가 끝나고 10분 지나면 자동 종료 — 과금이 유휴로 새지 않는다.
    scaledown_window=10 * 60,
    # 정책은 스레드 안전하지 않다(serve_smolvla의 락 참조) — 컨테이너 1개로 고정해
    # 오토스케일이 정책 인스턴스를 늘리며 상태를 갈라놓지 않게 한다.
    max_containers=1,
    timeout=60 * 60,
)
@modal.asgi_app()
def serve():
    import serve_smolvla as S

    policy, preprocessor, postprocessor = S.load_policy(CHECKPOINT_PATH, "cuda")
    return S.create_app(policy, preprocessor, postprocessor, "cuda")
