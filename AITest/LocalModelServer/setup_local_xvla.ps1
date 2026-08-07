param(
    [switch]$SkipLogin
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$venvRoot = Join-Path $projectRoot ".venv-vla"
$venvPython = Join-Path $venvRoot "Scripts\python.exe"
$basePython = Join-Path $env:USERPROFILE "miniforge3\envs\sdturbo\python.exe"

if (-not (Test-Path -LiteralPath $basePython)) {
    throw "CUDA 12.8 PyTorch가 설치된 sdturbo Python을 찾을 수 없습니다: $basePython"
}

if (-not (Test-Path -LiteralPath $venvPython)) {
    Write-Host "[1/3] 프로젝트 전용 VLA 가상환경 생성"
    & $basePython -m venv --system-site-packages $venvRoot
    if ($LASTEXITCODE -ne 0) {
        throw "가상환경 생성 실패"
    }
}

Write-Host "[2/3] X-VLA 로컬 추론 의존성 설치"
& $venvPython -m pip install `
    "lerobot==0.4.4" `
    "fastapi" `
    "uvicorn[standard]" `
    "websockets" `
    "pillow" `
    "numpy"
if ($LASTEXITCODE -ne 0) {
    throw "의존성 설치 실패"
}

& $venvPython -m pip install `
    "torch==2.10.0" `
    "torchvision==0.25.0" `
    --index-url "https://download.pytorch.org/whl/cu128"
if ($LASTEXITCODE -ne 0) {
    throw "CUDA 12.8 PyTorch 설치 실패"
}

& $venvPython -m pip install `
    "transformers==4.57.6" `
    "numpy==2.2.6" `
    "fsspec[http]==2026.2.0"
if ($LASTEXITCODE -ne 0) {
    throw "X-VLA 호환 버전 설치 실패"
}

& $venvPython -m pip install --no-deps `
    "huggingface-hub==0.35.3" `
    "packaging==25.0"
if ($LASTEXITCODE -ne 0) {
    throw "LeRobot 호환 버전 고정 실패"
}

& $venvPython -m pip check
if ($LASTEXITCODE -ne 0) {
    throw "Python 패키지 호환성 검사 실패"
}

& $venvPython -c @"
import torch
if not torch.cuda.is_available():
    raise SystemExit("CUDA GPU를 인식하지 못했습니다.")
print("[확인] torch", torch.__version__)
print("[확인] GPU", torch.cuda.get_device_name())
"@
if ($LASTEXITCODE -ne 0) {
    throw "CUDA 검증 실패"
}

if (-not $SkipLogin) {
    Write-Host "[3/3] 비공개 Hugging Face 모델 접근 확인"
    & $venvPython -c "from huggingface_hub import whoami; print('[확인] Hugging Face:', whoami()['name'])"
    if ($LASTEXITCODE -ne 0) {
        Write-Host ""
        Write-Host "Hugging Face 토큰을 입력하세요. 토큰은 프로젝트가 아닌 사용자 로그인 저장소에 보관됩니다."
        $hfCli = Join-Path $venvRoot "Scripts\hf.exe"
        & $hfCli auth login
        if ($LASTEXITCODE -ne 0) {
            throw "Hugging Face 로그인 실패"
        }
    }
}

Write-Host ""
Write-Host "로컬 X-VLA 환경 준비 완료"
Write-Host "실행: powershell -ExecutionPolicy Bypass -File AITest\LocalModelServer\run_local_xvla.ps1"

