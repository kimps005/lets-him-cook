#!/usr/bin/env bash
# A40 Pod 음성+VLM 스모크 테스트 셋업 (prompts_dainyeyo.md 11단계 후속, ai_prd.md §15-6)
#
# 대상: RunPod PyTorch 템플릿 (CUDA 12.x, root, /workspace 볼륨)
# 사용:
#   git clone --depth 1 --branch ai-voice --filter=blob:none --sparse https://<PAT>@github.com/<팀계정>/mainproject.git
#   cd mainproject && git sparse-checkout set vla_server
#   bash vla_server/pod_voice_setup.sh
#
# 기동 순서는 §4.10 규정을 따른다: vLLM(메모리 상한 선설정) → Whisper.
# X-VLA는 이번 스모크에 미포함 — vLLM 상한 0.60은 X-VLA 동거 자리를 미리 비워두는 값.
set -euo pipefail

VOICE_DIR="$(cd "$(dirname "$0")" && pwd)"
cd /workspace

echo "=== [0/5] 기본 도구 ==="
apt-get update -qq && apt-get install -y -qq git git-lfs curl >/dev/null
git lfs install --skip-repo

echo "=== [1/5] Supertonic 코드 + 모델 에셋 (공개 저장소, 토큰 불요) ==="
if [ ! -d supertonic ]; then
    git clone --depth 1 https://github.com/supertone-inc/supertonic.git
fi
if [ ! -d supertonic/assets/onnx ]; then
    # HF 저장소가 곧 assets(onnx+voice_styles) — LFS 포함 클론
    git clone https://huggingface.co/Supertone/supertonic-3 supertonic/assets
fi

echo "=== [2/5] 파이썬 의존성 (vLLM 포함 — 수 분 소요) ==="
pip install -q -r supertonic/py/requirements.txt
pip install -q faster-whisper fastapi "uvicorn[standard]" websockets
pip install -q vllm

echo "=== [3/5] vLLM + Qwen3-VL-8B 기동 (최초 실행 시 가중치 ~17GB 다운로드, 10~20분) ==="
# gpu_memory_utilization 0.60: §4.10 — 기본값 0.9 방치 시 X-VLA·Whisper 자리가 없다
nohup vllm serve Qwen/Qwen3-VL-8B-Instruct \
    --gpu-memory-utilization 0.60 --max-model-len 8192 \
    --host 0.0.0.0 --port 8000 > /workspace/vllm.log 2>&1 &
until curl -sf http://127.0.0.1:8000/v1/models >/dev/null; do
    sleep 10; echo "  vLLM 대기 중... (tail /workspace/vllm.log 로 진행 확인)"
done
echo "  vLLM 준비 완료"

echo "=== [4/5] STT 기동 (Whisper large-v3-turbo, GPU int8_float16 — §4.2 확정 정밀도) ==="
nohup python "$VOICE_DIR/stt_service.py" \
    --device cuda --compute-type int8_float16 \
    --host 0.0.0.0 --port 8767 > /workspace/stt.log 2>&1 &
until curl -sf http://127.0.0.1:8767/health >/dev/null; do sleep 5; done
echo "  STT 준비 완료"

echo "=== [5/5] TTS 기동 (Supertonic F2, CPU — GPU는 vLLM·X-VLA 우선 원칙) ==="
nohup python "$VOICE_DIR/tts_service.py" \
    --supertonic-py /workspace/supertonic/py \
    --host 0.0.0.0 --port 8768 > /workspace/tts.log 2>&1 &
until curl -sf http://127.0.0.1:8768/health >/dev/null; do sleep 5; done
echo "  TTS 준비 완료"

echo ""
echo "=== 기동 완료 — 상태 요약 ==="
echo "--- vLLM /v1/models ---";  curl -s http://127.0.0.1:8000/v1/models; echo ""
echo "--- STT /health ---";      curl -s http://127.0.0.1:8767/health; echo ""
echo "--- TTS /health ---";      curl -s http://127.0.0.1:8768/health; echo ""
echo "--- GPU 메모리 ---";        nvidia-smi --query-gpu=memory.used,memory.total --format=csv,noheader
echo ""
echo "다음: RunPod Connect 탭의 TCP 매핑 3쌍(8000/8767/8768 → 외부 IP:포트)을 확인해 전달할 것"
