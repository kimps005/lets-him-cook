"""STT/TTS 서비스의 Modal 원격 배포 — RunPod 크레딧 부재로 인한 대체 (2026-08-13).

`modal_serve_smolvla.py`가 검증한 "FastAPI 앱을 asgi_app으로 감싸 wss로 접속"
패턴을 그대로 따른다. 로컬 서비스 파일(stt_service.py / tts_service.py)의
create_app을 재사용하므로 프로토콜·설정·숫자 정규화가 로컬 검증본과 완전히 같다.

    # 배포 (URL 고정, 한 번만)
    modal deploy vla_server/modal_serve_voice.py
    # → https://<workspace>--voice-serve-stt.modal.run
    # → https://<workspace>--voice-serve-tts.modal.run

    # Unity 쪽 접속 주소 (AiVoiceRig 인스펙터)
    SttStreamClient._serverUrl = wss://<workspace>--voice-serve-stt.modal.run/stt
    TtsStreamClient._serverUrl = wss://<workspace>--voice-serve-tts.modal.run/tts

주의: 콜드 스타트(컨테이너 기동 + 모델 로드) 수십 초 — 측정 전 /health로 워밍업.
scaledown_window(10분) 안에 요청이 이어지면 재기동 없이 유지된다 (과금 안전장치).
"""

import modal

# Whisper 모델 캐시 영속화 — 콜드 스타트마다 1.6GB 재다운로드 방지
hf_cache_volume = modal.Volume.from_name("voice-hf-cache", create_if_missing=True)

# STT 이미지: faster-whisper + 서빙 스택. 모델은 첫 기동 시 볼륨에 캐시된다.
# debian_slim은 CUDA 사용자 라이브러리가 없어 CTranslate2가 libcublas.so.12를
# 못 찾는다(실배포 실측) — pip의 NVIDIA 패키지로 넣고 LD_LIBRARY_PATH를 잡는다.
_NVIDIA_LIB_DIRS = (
    "/usr/local/lib/python3.12/site-packages/nvidia/cublas/lib:"
    "/usr/local/lib/python3.12/site-packages/nvidia/cudnn/lib"
)
stt_image = (
    modal.Image.debian_slim(python_version="3.12")
    .pip_install(
        "faster-whisper", "fastapi", "uvicorn[standard]", "websockets", "numpy",
        "nvidia-cublas-cu12", "nvidia-cudnn-cu12",
    )
    .env({"HF_HOME": "/cache/huggingface", "LD_LIBRARY_PATH": _NVIDIA_LIB_DIRS})
    .add_local_python_source("stt_service")
)

# TTS 이미지: Supertonic 코드(공개 GitHub) + 모델 에셋(공개 HF, LFS 395MB)을
# 이미지에 굽는다 — 런타임 다운로드 0, 콜드 스타트 최소화.
tts_image = (
    modal.Image.debian_slim(python_version="3.12")
    .apt_install("git", "git-lfs")
    .run_commands(
        "git lfs install",
        "git clone --depth 1 https://github.com/supertone-inc/supertonic /opt/supertonic",
        "git clone --depth 1 https://huggingface.co/Supertone/supertonic-3 /opt/supertonic/assets",
        "pip install -r /opt/supertonic/py/requirements.txt",
    )
    .pip_install("fastapi", "uvicorn[standard]", "websockets", "numpy")
    .add_local_python_source("tts_service")
)

app = modal.App("voice-serve")


@app.function(
    image=stt_image,
    gpu="L4",  # Whisper turbo int8_float16에 충분한 최소 GPU (A40 대비 근사 측정용)
    volumes={"/cache/huggingface": hf_cache_volume},
    scaledown_window=10 * 60,
    max_containers=1,  # 추론 직렬화 잠금이 프로세스 내부에 있으므로 인스턴스 1개 고정
    timeout=60 * 60,
)
@modal.asgi_app()
def stt():
    from faster_whisper import WhisperModel

    import stt_service as S

    # §4.2 확정 정밀도 그대로 — 로컬 CPU 검증과 달리 실전 규격
    model = WhisperModel("large-v3-turbo", device="cuda", compute_type="int8_float16")
    return S.create_app(model)


@app.function(
    image=tts_image,
    cpu=8,  # 4코어 실배포에서 문장당 ~2초 실측(로컬 데스크톱의 3배) — 8코어로 증설
    memory=8 * 1024,
    scaledown_window=10 * 60,
    max_containers=1,
    timeout=60 * 60,
)
@modal.asgi_app()
def tts():
    import sys

    sys.path.insert(0, "/opt/supertonic/py")
    from helper import load_text_to_speech, load_voice_style

    import tts_service as T

    engine = load_text_to_speech("/opt/supertonic/assets/onnx", False)
    # F1 전환 (2026-08-14 사용자 청음 비교) — 로컬 폴백 wav도 같은 날 F1로 재합성
    style = load_voice_style(["/opt/supertonic/assets/voice_styles/F1.json"], verbose=False)
    # total_step 8→6: 확산 스텝은 품질↔속도 선형 트레이드오프 (4단계 검토).
    # 짧은 대사 청감 차이가 미미한 구간이라 지연 단축 우선 — 품질 이슈 시 8로 복귀
    return T.create_app(engine, style, total_step=6, speed=1.05)
