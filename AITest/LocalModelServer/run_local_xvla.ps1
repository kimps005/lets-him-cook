param(
    [string]$Checkpoint = "kimps005/xvla-unity-serve-v1",
    [int]$Port = 8765
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$venvPython = Join-Path $projectRoot ".venv-vla\Scripts\python.exe"
$serverScript = Join-Path $PSScriptRoot "serve_xvla_test.py"

if (-not (Test-Path -LiteralPath $venvPython)) {
    throw "로컬 VLA 환경이 없습니다. 먼저 AITest\LocalModelServer\setup_local_xvla.ps1을 실행하세요."
}

$env:PYTHONUTF8 = "1"
$env:PYTHONDONTWRITEBYTECODE = "1"
$env:PYTORCH_CUDA_ALLOC_CONF = "expandable_segments:True"
$env:HF_HUB_ENABLE_HF_TRANSFER = "0"

Write-Host "체크포인트: $Checkpoint"
Write-Host "GPU 서버: ws://127.0.0.1:$Port/infer"
Write-Host "Unity AIModelTest에서 준비된 트레이가 생긴 뒤 T를 누르세요."
Write-Host ""

& $venvPython -u $serverScript `
    --checkpoint $Checkpoint `
    --device cuda `
    --dtype bfloat16 `
    --host 127.0.0.1 `
    --port $Port

exit $LASTEXITCODE

