"""서빙 녹화의 주문 번호 × 좌석 상관 검사 — 재라벨링 전 지름길(shortcut) 점검.

배경: 배지 판독 재라벨링(정답 토큰 누수 제거)을 해도, 녹화에서 번호와 좌석이
강하게 상관돼 있으면 모델이 숫자 대신 "번호 N ≈ 그 자리"를 외울 수 있다.
manifest.json의 orderNumber / seatId / customerAppearanceId만 읽으므로 가볍다
(steps.jsonl을 열지 않는다). 읽기 전용.

판독 기준(경험칙): Cramér's V < 0.3 안전 / 0.3~0.5 주의(교차 실험으로 확인) /
> 0.5 위험(번호-좌석 재배치 녹화 또는 증강 필요).

사용 예::

    python vla_server/count_seat_number.py \
      --root <.../FirstPersonVlmVlaDataset_MainGameParityV3>
"""

from __future__ import annotations

import argparse
import json
import math
import sys
from collections import Counter, defaultdict
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")

# convert_to_lerobot.SCHEMA_VERSION과 같은 값 (count_fsm_labels.py와 동일한 사유로 복제).
SCHEMA_VERSION = 3


def iter_manifests(roots: list[Path]):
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
                    path = episode_dir / "manifest.json"
                    resolved = episode_dir.resolve()
                    if path.is_file() and resolved not in observed:
                        observed.add(resolved)
                        yield json.loads(path.read_text(encoding="utf-8"))


def screen(manifest: dict, since: str | None) -> str | None:
    """count_fsm_labels.py와 같은 학습 선별 규칙 — 학습에 든 에피소드만 센다."""
    if manifest.get("schemaVersion") != SCHEMA_VERSION:
        return "schema_version"
    if not manifest.get("isComplete", False):
        return "incomplete"
    if not manifest.get("validForBc", False):
        return "not_valid_for_bc"
    if not manifest.get("success", False):
        return "failed"
    integrity = manifest.get("integrity")
    if isinstance(integrity, dict) and integrity.get("isValid") is False:
        return "integrity_failed"
    if since:
        started = manifest.get("startedAtUtcIso8601", "")
        if started and started < since:
            return "before_cutoff"
    return None


def cramers_v(table: dict[tuple[str, str], int]) -> float:
    """분할표의 Cramér's V — scipy 없이 카이제곱을 직접 계산한다."""
    rows = sorted({k[0] for k in table})
    cols = sorted({k[1] for k in table})
    n = sum(table.values())
    if n == 0 or len(rows) < 2 or len(cols) < 2:
        return 0.0
    row_sum = {r: sum(table.get((r, c), 0) for c in cols) for r in rows}
    col_sum = {c: sum(table.get((r, c), 0) for r in rows) for c in cols}
    chi2 = 0.0
    for r in rows:
        for c in cols:
            expected = row_sum[r] * col_sum[c] / n
            if expected > 0:
                chi2 += (table.get((r, c), 0) - expected) ** 2 / expected
    return math.sqrt(chi2 / (n * (min(len(rows), len(cols)) - 1)))


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", action="append", required=True, type=Path)
    parser.add_argument("--since", default=None)
    args = parser.parse_args()

    number_seat: dict[tuple[str, str], int] = Counter()
    number_appearance: dict[tuple[str, str], int] = Counter()
    skipped: Counter = Counter()
    serve_total = 0

    for manifest in iter_manifests(args.root):
        if str(manifest.get("taskType", "")).lower() != "serve":
            continue
        reason = screen(manifest, args.since)
        if reason:
            skipped[reason] += 1
            continue
        serve_total += 1
        number = str(manifest.get("orderNumber", "?"))
        seat = str(manifest.get("seatId", "?"))
        appearance = str(manifest.get("customerAppearanceId", "?"))
        number_seat[(number, seat)] += 1
        number_appearance[(number, appearance)] += 1

    print(f"서빙 선별 에피소드 {serve_total}개 (제외: {dict(skipped)})")
    if serve_total == 0:
        return

    seats = sorted({k[1] for k in number_seat})
    numbers = sorted({k[0] for k in number_seat}, key=lambda s: (len(s), s))
    print(f"고유 번호 {len(numbers)}종 × 고유 좌석 {len(seats)}종, "
          f"관측된 조합 {len(number_seat)} / 가능 조합 {len(numbers) * len(seats)}")

    v_seat = cramers_v(number_seat)
    v_appear = cramers_v(number_appearance)
    print(f"\n★ 번호×좌석 Cramér's V = {v_seat:.3f} "
          f"(<0.3 안전 / 0.3~0.5 주의 / >0.5 위험)")
    print(f"★ 번호×외모 Cramér's V = {v_appear:.3f}")

    # 번호별 좌석 집중도 — V가 낮아도 특정 번호만 몰려 있으면 그 번호는 지름길이 된다.
    print("\n번호별 좌석 분포 (최빈 좌석 점유율):")
    by_number: dict[str, Counter] = defaultdict(Counter)
    for (number, seat), count in number_seat.items():
        by_number[number][seat] += count
    for number in numbers:
        dist = by_number[number]
        total = sum(dist.values())
        top_seat, top_n = dist.most_common(1)[0]
        flag = " ⚠" if top_n / total >= 0.5 and total >= 5 else ""
        print(f"  #{number}: {total}편, 좌석 {len(dist)}종, "
              f"최빈 {top_seat} {top_n}/{total} ({top_n / total:.0%}){flag}")


if __name__ == "__main__":
    main()
