@echo off
rem ============================================================
rem 새 서빙 FSM 체크포인트(TeamMechu/xvla-FSM-final-1110-30k) 추론 서버 런처.
rem
rem - conda `vla` 환경에서 serve_xvla_FSM.py를 포트 8765로 기동한다.
rem   (데모 리허설 배관이 Assemble(fsm=false)로 조립돼 Unity 클라이언트가
rem    기본 주소 ws://127.0.0.1:8765/infer 를 그대로 쓰기 때문 — 8/5 리허설과 동일)
rem - 체크포인트는 HF 캐시에서 자동 로드된다 (사전 다운로드 완료 가정).
rem - 서빙 지시문은 픽셀 계약(TASK_STAGE만), 수거는 기존 계약(+VLM_RESULT).
rem ============================================================
cd /d "%~dp0"
call conda activate vla
if errorlevel 1 (
    echo [오류] conda vla 환경 활성화에 실패했습니다. miniforge 설치를 확인하십시오.
    pause
    exit /b 1
)
rem run_serve_FSM_final.py: unity_serve5_final 액션 스페이스 별칭 등록 후 serve_xvla_FSM.main 위임
python run_serve_FSM_final.py --checkpoint "TeamMechu/xvla-FSM-final-1110-30k" --port 8765
pause
