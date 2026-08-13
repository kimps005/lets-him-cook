"""Qwen3-VL-8B 자가 호스팅의 Modal 배포 — vLLM OpenAI 호환 서버 (2026-08-13).

DashScope(외부 API) 기본값이던 `QwenVlmFsmClient`를 자가 호스팅으로 전환하기 위한
엔드포인트. 클라이언트는 코드 수정 없이 환경 변수만 바꾸면 붙는다:

    QWEN_VLM_BASE_URL = https://<workspace>--qwen-vlm-serve-serve.modal.run/v1
    QWEN_VLM_MODEL    = Qwen/Qwen3-VL-8B-Instruct
    DASHSCOPE_API_KEY = dummy   (vLLM은 키를 검사하지 않지만 클라이언트가 빈 값을 거부)

    # 배포
    modal deploy vla_server/modal_serve_qwen.py

주의:
- 최초 기동은 가중치 17GB 다운로드(볼륨 캐시) + 로드로 10분 이상 — /v1/models 응답까지 대기.
- gpu_memory_utilization=0.90: 이 GPU는 Qwen 전용이라 §4.10의 0.60(동거용 상한)을
  적용하지 않는다. A40 3종 동거 스모크(§15-6) 때는 0.60으로 되돌려 측정할 것.
"""

import subprocess

import modal

MODEL_NAME = "Qwen/Qwen3-VL-8B-Instruct"  # §4.2 확정 (Apache 2.0), 검증은 비양자화 BF16

hf_cache_volume = modal.Volume.from_name("voice-hf-cache", create_if_missing=True)

# debian_slim은 nvcc가 없어 vLLM의 flashinfer JIT가 기동 불능(실배포 실측) —
# CUDA devel 베이스로 교체 (Modal vLLM 표준 패턴)
vllm_image = (
    modal.Image.from_registry("nvidia/cuda:12.8.1-devel-ubuntu22.04", add_python="3.12")
    .pip_install("vllm", "huggingface_hub")
    .env({"HF_HOME": "/cache/huggingface"})
)

app = modal.App("qwen-vlm-serve")


@app.function(
    image=vllm_image,
    gpu="L40S",  # 48GB — 8B BF16 + KV 캐시 여유. A40 부재로 인한 근사 (Modal에 A40 없음)
    volumes={"/cache/huggingface": hf_cache_volume},
    scaledown_window=10 * 60,
    max_containers=1,
    timeout=60 * 60,
)
@modal.web_server(port=8000, startup_timeout=30 * 60)
def serve():
    subprocess.Popen(
        [
            "vllm", "serve", MODEL_NAME,
            "--gpu-memory-utilization", "0.90",
            "--max-model-len", "8192",
            "--host", "0.0.0.0",
            "--port", "8000",
        ]
    )
