param(
    [Parameter(Mandatory = $true)]
    [string]$Checkpoint,
    [ValidateSet("cuda", "cpu")]
    [string]$Device = "cuda",
    [int]$Port = 8766
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$venvPython = Join-Path $projectRoot ".venv-vla\Scripts\python.exe"
$serverScript = Join-Path $projectRoot "vla_server\serve_xvla_FSM.py"
$smokeScript = Join-Path $projectRoot "vla_server\smoke_xvla_FSM.py"

if (-not (Test-Path -LiteralPath $venvPython)) {
    throw "로컬 VLA 환경이 없습니다. 먼저 AITest\LocalModelServer\setup_local_xvla.ps1을 실행하세요."
}
if ($Checkpoint -notmatch "(?i)fsm") {
    throw "FSM 체크포인트 이름에는 FSM이 포함되어야 합니다: $Checkpoint"
}
if ($Checkpoint -match "(?i)v2") {
    throw "V2 체크포인트는 FSM 추론 경로에서 사용할 수 없습니다: $Checkpoint"
}

$env:PYTHONUTF8 = "1"
$env:PYTHONDONTWRITEBYTECODE = "1"
$env:PYTORCH_CUDA_ALLOC_CONF = "expandable_segments:True"
$env:HF_HUB_ENABLE_HF_TRANSFER = "0"

Write-Host "FSM 체크포인트: $Checkpoint"
Write-Host "서버: ws://127.0.0.1:$Port/infer"
Write-Host "서버 로드 후 별도 터미널에서 다음 스모크를 실행하세요:"
Write-Host "  & '$venvPython' '$smokeScript' --url 'ws://127.0.0.1:$Port/infer'"
Write-Host ""

& $venvPython -u $serverScript `
    --checkpoint $Checkpoint `
    --device $Device `
    --host 127.0.0.1 `
    --port $Port

exit $LASTEXITCODE
