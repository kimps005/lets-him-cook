"""FSM 학습 데이터의 VLM_RESULT 라벨 분포 집계기 — 특히 NOT_CONFIRMED(거부) 구간.

배경: 2026-08-12 판별 불일치 실험에서 VLA가 배지 숫자를 대조하지 않음이 확인됐다.
원인 후보는 라벨러의 정답 누수(거부 프레임에 NOT_CONFIRMED 토큰이 지시문으로 주입됨).
재라벨링 전략을 정하려면 "거부 시연이 실제로 몇 편·몇 구간·몇 프레임인지"가 필요하다.

변환기(convert_to_lerobot_FSM.py)와 **같은 선별 규칙 + 같은 재라벨(relabel_fsm_steps)**을
거친 뒤에 세므로, 결과는 "모델이 실제로 학습한 분포"와 일치한다. 원본(재라벨 전)
분포도 함께 출력해 재라벨이 무엇을 바꿨는지 비교할 수 있다.

읽기 전용이다 — 녹화 원본을 수정하지 않는다.

사용 예::

    python vla_server/count_fsm_labels.py \
      --root <.../FirstPersonVlmVlaDataset_MainGameParityV3> \
      [--since 2026-07-27T00:00:00Z]
"""

from __future__ import annotations

import argparse
import json
import sys
from collections import Counter
from pathlib import Path

from FSM_task_contract import relabel_fsm_steps

# Windows 콘솔 기본 코드페이지(cp949)는 한글·특수문자 출력에서 죽는다 — UTF-8로 강제.
sys.stdout.reconfigure(encoding="utf-8")

# convert_to_lerobot.SCHEMA_VERSION과 같은 값 — legacy 모듈은 numpy/PIL을 끌고 오므로
# 집계기는 상수만 복제해 의존성을 표준 라이브러리로 제한한다.
SCHEMA_VERSION = 3

NOT_CONFIRMED = "TARGET_NOT_CONFIRMED"


def iter_episode_dirs(roots: list[Path]):
    """변환기와 같은 순회 — 루트가 과제 폴더일 수도, 그 부모일 수도 있다."""
    observed: set[Path] = set()
    for root in roots:
        if any(root.glob("session_*")):
            task_dirs = [root]
        else:
            task_dirs = sorted(p for p in root.iterdir() if p.is_dir())
        for task_dir in task_dirs:
            for session_dir in sorted(task_dir.glob("session_*")):
                for episode_dir in sorted(
                    p for p in session_dir.glob("episode_*") if p.is_dir()
                ):
                    resolved = episode_dir.resolve()
                    if (episode_dir / "manifest.json").is_file() and resolved not in observed:
                        observed.add(resolved)
                        yield episode_dir


def screen_episode(manifest: dict, since: str | None) -> str | None:
    """변환기의 학습 선별 규칙 복제 — 통과하면 None, 아니면 제외 사유."""
    if manifest.get("schemaVersion") != SCHEMA_VERSION:
        return f"schema_version={manifest.get('schemaVersion')}"
    if not manifest.get("isComplete", False):
        return "incomplete"
    if not manifest.get("validForBc", False):
        return "not_valid_for_bc"
    if not manifest.get("success", False):
        return f"failed({manifest.get('terminationReason', 'unknown')})"
    integrity = manifest.get("integrity")
    if isinstance(integrity, dict) and integrity.get("isValid") is False:
        return "integrity_failed"
    if since:
        started = manifest.get("startedAtUtcIso8601", "")
        if started and started < since:
            return "before_cutoff"
    return None


def read_jsonl(path: Path) -> list[dict]:
    with path.open(encoding="utf-8") as fp:
        return [json.loads(line) for line in fp if line.strip()]


def count_steps(steps: list[dict]) -> tuple[Counter, Counter, int, int]:
    """행동 프레임 기준 (vlmResult 분포, 단계+결과 분포, NC 프레임, NC 구간 수)."""
    results: Counter = Counter()
    stage_pairs: Counter = Counter()
    nc_frames = 0
    nc_segments = 0
    prev_was_nc = False
    for step in steps:
        if not step.get("hasAction", False):
            continue
        result = step.get("vlmResult", "")
        stage = step.get("taskStage", "")
        results[result] += 1
        stage_pairs[f"{stage}+{result}"] += 1
        is_nc = result == NOT_CONFIRMED
        if is_nc:
            nc_frames += 1
            if not prev_was_nc:
                nc_segments += 1   # 연속 NC 프레임 묶음 하나 = 거부 사건 하나
        prev_was_nc = is_nc
    return results, stage_pairs, nc_frames, nc_segments


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", action="append", required=True, type=Path,
                        help="녹화 루트(복수 지정 가능) — 변환기와 같은 값을 줄 것")
    parser.add_argument("--since", default=None,
                        help="이 시각(ISO8601) 이전 녹화 제외 — 변환기와 같은 값을 줄 것")
    parser.add_argument("--serve-pixel", action="store_true",
                        help="픽셀 계약(A안) 재라벨로 집계 — 재변환 전 검증용. "
                             "서빙의 NOT_CONFIRMED/판정 조합이 0이어야 정상이다.")
    args = parser.parse_args()

    skipped: Counter = Counter()
    per_task_episodes: Counter = Counter()
    raw_results: Counter = Counter()
    fsm_results: Counter = Counter()
    fsm_stage_pairs: Counter = Counter()
    nc_frames_total = 0
    nc_segments_total = 0
    nc_episodes: list[tuple[str, int, int]] = []   # (에피소드, NC프레임, NC구간)

    total = 0
    for episode_dir in iter_episode_dirs([r for r in args.root]):
        total += 1
        manifest = json.loads((episode_dir / "manifest.json").read_text(encoding="utf-8"))
        reason = screen_episode(manifest, args.since)
        if reason:
            skipped[reason] += 1
            continue

        steps = read_jsonl(episode_dir / "steps.jsonl")
        events = read_jsonl(episode_dir / "events.jsonl")
        try:
            relabeled = relabel_fsm_steps(
                manifest, steps, events, serve_pixel=args.serve_pixel)
        except Exception as exc:
            skipped[f"relabel:{type(exc).__name__}"] += 1
            continue

        per_task_episodes[manifest.get("taskType", "unknown")] += 1

        raw_r, _, _, _ = count_steps(steps)
        fsm_r, fsm_pairs, nc_frames, nc_segments = count_steps(relabeled)
        raw_results.update(raw_r)
        fsm_results.update(fsm_r)
        fsm_stage_pairs.update(fsm_pairs)
        nc_frames_total += nc_frames
        nc_segments_total += nc_segments
        if nc_frames > 0:
            nc_episodes.append((str(episode_dir.name), nc_frames, nc_segments))

    kept = sum(per_task_episodes.values())
    print(f"\n총 에피소드 {total}개 중 선별 {kept}개 / 제외 {total - kept}개")
    for reason, n in skipped.most_common():
        print(f"  제외: {reason} × {n}")
    print(f"\n과제별 선별 에피소드: {dict(per_task_episodes)}")

    frames = sum(fsm_results.values())
    print(f"\n[재라벨 후 = 학습 실분포] 행동 프레임 {frames}개")
    for result, n in fsm_results.most_common():
        print(f"  {result or '(빈 값)'}: {n} ({n / max(frames, 1):.1%})")
    print("\n[재라벨 후] 단계+결과 조합 상위:")
    for pair, n in fsm_stage_pairs.most_common(12):
        print(f"  {pair}: {n}")

    raw_frames = sum(raw_results.values())
    print(f"\n[원본 = 재라벨 전] 행동 프레임 {raw_frames}개")
    for result, n in raw_results.most_common():
        print(f"  {result or '(빈 값)'}: {n} ({n / max(raw_frames, 1):.1%})")

    print(f"\n★ NOT_CONFIRMED(거부) — 에피소드 {len(nc_episodes)}개 / "
          f"구간 {nc_segments_total}개 / 프레임 {nc_frames_total}개 "
          f"(전체 프레임의 {nc_frames_total / max(frames, 1):.1%})")
    for name, f, s in sorted(nc_episodes, key=lambda t: -t[1])[:20]:
        print(f"  {name}: {f}프레임 / {s}구간")
    if len(nc_episodes) > 20:
        print(f"  … 외 {len(nc_episodes) - 20}개 에피소드")


if __name__ == "__main__":
    main()
