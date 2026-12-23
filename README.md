# Let's Him Cook — VLA 기반 AI 서빙 직원 시뮬레이션

> 4인 팀 프로젝트의 포트폴리오용 저장소입니다. 라이선스가 있는 에셋과 씬은 제외하고 코드·문서·커밋 기록만 옮겼기 때문에, 이 저장소만으로는 게임이 실행되지 않습니다.

Unity 위에서 손님이 자리에 앉아 **머리 위 배지 번호**로 주문하면, AI 캐릭터가 **카메라 영상만을 근거**로 배지 번호와 트레이 번호를 대조해 서빙을 수행하는 VLA(Vision-Language-Action) 파이프라인 검증 프로젝트입니다. 좌표·랜드마크 암기가 아니라 시각 정보만으로 판단하도록 설계된 것이 핵심 제약입니다.

## 아키텍처

```
[플레이어 마이크] ──Push-to-Talk──▶ [STT: Whisper]  음성 → 텍스트
                                        │
[System 2 — 두뇌]  Qwen3-VL (vLLM)      상황 판단 · 서브태스크 생성
                                        │  언어 지시문
[System 1 — 반사신경]  X-VLA (LeRobot)   카메라를 보고 행동 청크 생성 (~10Hz)
                                        │  액션 청크
[Unity]  Active/Next 이중 버퍼 소비 · 캐릭터 제어 · 안전 정지
```

- **VLA**: X-VLA 0.9B (`lerobot/xvla-base`) — 텔레옵 데이터로 파인튜닝, 저수준 이동/회전/상호작용 제어
- **VLM**: Qwen3-VL-8B-Instruct — 상황 판단 및 서브태스크 생성
- **STT**: Whisper large-v3-turbo (faster-whisper) — 음성 명령 인식
- **런타임**: RunPod A40 48GB 단일 Pod에 3개 모델 동거 배치

Unity ↔ 추론 서버는 WebSocket(`ws://.../infer`)으로 통신하며, 관측(카메라+5채널 상태) → 행동 청크(5채널×32스텝) 프로토콜을 사용합니다. 프로토콜 상세는 [vla_server/README.md](vla_server/README.md)를 참고하세요.

## 폴더 구조

| 경로 | 내용 |
|---|---|
| `Assets/_Project/Scripts/` | 역할별 게임플레이 스크립트 (`AI`, `Analytics`, `Data`, `Gameplay`) |
| `Assets/Scene/` | `MainMenu`, `Maps`, `ServeMode`, `AI_Maps` 등 씬 |
| `vla_server/` | Python 기반 X-VLA 추론/학습 서버 (WebSocket 어댑터, LeRobot 변환, Modal 학습 스크립트) |
| `Docs/` | 파이프라인 통합 계획, 평가 리포트 등 설계 문서 |
| `ai_prd.md` | VLA 서빙 직원 PRD (모델 스택, 관측/행동 스키마, 게이트 기준) |
| `vla_spec.md` | 상세 기술 스펙 |
| `prd.md` | 에디터 유틸리티(에셋 자동 배치) PRD |

## 로컬 셋업

1. **Unity**: Editor 버전 `6000.3.19f1`로 프로젝트를 엽니다.
2. **VLA 서버**: Python 3.11 가상환경에서 `vla_server/`의 셋업을 따릅니다. 자세한 실행/학습 명령은 [vla_server/README.md](vla_server/README.md) 참조.
3. Unity 클라이언트(`Assets/Scripts/VLA/`)가 기본적으로 `127.0.0.1:8765`의 추론 서버에 접속합니다.

## 관련 문서

- [ai_prd.md](ai_prd.md) — 제품 요구사항 정의서 (모델 스택, 아키텍처, 게이트 기준)
- [vla_spec.md](vla_spec.md) — 상세 기술 스펙
- [vla_server/README.md](vla_server/README.md) — VLA 추론/학습 서버 셋업 및 프로토콜
- [Docs/](Docs/) — 파이프라인 통합 계획, 평가 리포트 등
