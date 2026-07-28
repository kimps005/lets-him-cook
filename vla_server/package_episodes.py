"""녹화 에피소드를 전송용 zip으로 포장한다.

녹화분은 에피소드당 파일이 130개가 넘어(프레임 + 메타 4종) 200편이면 26,000개를 넘는다.
어떤 전송 수단이든 그대로 옮길 수 없으므로, 에피소드 하나를 zip 하나로 묶어 개수를 줄인다.
실측 압축률은 약 6.5:1이라 전송량도 함께 줄어든다(52MB -> 8MB).

    <녹화루트>/Serve/session_*/episode_*/          (파일 130여 개)
                          ↓
    <출력>/<작업자>/Serve/session_*/episode_*.zip  (파일 1개)

zip 내부에는 `<태스크>/<세션>/<에피소드>/...` 전체 상대 경로를 넣는다. 여러 사람의 결과를
한 폴더에 전부 풀면 원래 트리가 그대로 복원되므로, 병합 담당자는 압축만 풀고
convert_to_lerobot.py를 돌리면 된다.

작업자 폴더를 두는 이유: manifest에 **누가 녹화했는지 남는 필드가 없다.** 네 명의 결과를
한곳에 모으면 구분할 방법이 사라지므로 폴더 층으로 대신한다(레코더는 건드리지 않는다).

사용:
    python package_episodes.py --output D:/TeleopUpload
    python package_episodes.py --output D:/TeleopUpload --root <녹화루트> --dry-run
"""

import argparse
import json
import os
import subprocess
import sys
import zipfile
from collections import Counter
from pathlib import Path

# 레코더 기본 저장 위치(Application.persistentDataPath 기반). --root로 덮어쓸 수 있다.
DEFAULT_ROOT = (
    Path(os.environ.get("USERPROFILE", "~")).expanduser()
    / "AppData/LocalLow/DefaultCompany/mainproject/ServeModeTeleopDataset"
)

METADATA_FILES = ["manifest.json", "steps.jsonl", "capture_log.jsonl", "events.jsonl"]


def resolve_operator(explicit: str | None) -> str:
    """작업자 이름을 정한다 — CLAUDE.md 4.0의 prompts 파일 규칙과 같은 출처를 쓴다."""
    if explicit:
        name = explicit
    else:
        try:
            name = subprocess.run(
                ["git", "config", "user.name"],
                capture_output=True, text=True, timeout=5, check=True,
            ).stdout.strip()
        except Exception:
            name = ""
    if not name:
        print("[중단] 작업자 이름을 정할 수 없다. `git config user.name`을 설정하거나 --operator로 지정하라.")
        sys.exit(1)
    return name.replace(" ", "-")


def check_integrity(episode_dir: Path, manifest: dict) -> str | None:
    """포장하면 안 되는 에피소드를 걸러낸다. 문제가 없으면 None을 반환한다.

    실패(success=false) 에피소드는 **포장한다** — 복구 행동 분석에 쓸 여지가 있고,
    학습 제외 판정은 변환기(convert_to_lerobot.screen_episode)의 몫이다.
    여기서 거르는 것은 '녹화가 도중에 끊겨 파일이 반쪽인' 경우뿐이다.
    """
    if not manifest.get("isComplete", False):
        return "incomplete(녹화 중단)"

    step_count = int(manifest.get("stepCount", 0))
    if step_count <= 0:
        return "step_count=0"

    frames_dir = episode_dir / "frames"
    if not frames_dir.is_dir():
        return "frames 디렉토리 없음"

    frame_count = sum(1 for _ in frames_dir.glob("*.rgb"))
    if frame_count != step_count:
        return f"프레임 수 불일치({frame_count} != stepCount {step_count})"

    steps_path = episode_dir / "steps.jsonl"
    if not steps_path.is_file():
        return "steps.jsonl 없음"

    with steps_path.open(encoding="utf-8") as fp:
        line_count = sum(1 for line in fp if line.strip())
    if line_count != step_count:
        return f"steps 행 수 불일치({line_count} != stepCount {step_count})"

    return None


def pack_episode(episode_dir: Path, task: str, session: str, destination: Path) -> tuple[int, int]:
    """에피소드 하나를 zip으로 묶고 (원본 바이트, zip 바이트)를 반환한다.

    zip 내부 경로에 태스크·세션을 포함시켜, 여러 작업자의 결과를 한곳에 풀어도
    원래 디렉토리 트리가 그대로 복원되게 한다.
    """
    destination.parent.mkdir(parents=True, exist_ok=True)
    prefix = Path(task) / session / episode_dir.name

    # 중간에 끊긴 zip이 정상 파일로 남지 않도록 임시 이름으로 쓰고 마지막에 바꾼다.
    temporary = destination.with_suffix(".zip.part")
    raw_bytes = 0
    with zipfile.ZipFile(temporary, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
        for source in sorted(episode_dir.rglob("*")):
            if not source.is_file():
                continue
            raw_bytes += source.stat().st_size
            archive.write(source, prefix / source.relative_to(episode_dir))
    temporary.replace(destination)
    return raw_bytes, destination.stat().st_size


def summarize_coverage(manifests: list[dict]) -> None:
    """§7.2 커버리지 요건(두 자릿수 40% 이상, 좌석 분산)을 스스로 점검할 수 있게 집계한다."""
    # orderNumber는 문자열로 기록된다("1"). 숫자가 아닌 값(N/A 등)은 집계에서 뺀다.
    numbers = []
    for manifest in manifests:
        raw = str(manifest.get("orderNumber", "")).strip()
        if raw.isdigit() and int(raw) > 0:
            numbers.append(int(raw))
    if not numbers:
        return

    two_digit = sum(1 for n in numbers if n >= 10)
    ratio = two_digit / len(numbers) * 100
    flag = "" if ratio >= 40 else "   ⚠ §7.2 요건 40% 미달"
    print(f"[커버리지] 두 자릿수 타깃 {two_digit}/{len(numbers)} = {ratio:.0f}%{flag}")
    print(f"[커버리지] 번호 분포: {dict(sorted(Counter(numbers).items()))}")

    seats = Counter(m.get("seatId") for m in manifests if m.get("seatId"))
    if seats:
        print(f"[커버리지] 좌석 {len(seats)}종: {dict(sorted(seats.items()))}")


def package(root: Path, output: Path, operator: str, dry_run: bool) -> int:
    packed, skipped_existing = [], 0
    rejected = Counter()
    manifests = []
    total_raw, total_zip = 0, 0

    for task_dir in sorted(p for p in root.iterdir() if p.is_dir()):
        for session_dir in sorted(p for p in task_dir.iterdir() if p.is_dir()):
            for episode_dir in sorted(p for p in session_dir.iterdir() if p.is_dir()):
                manifest_path = episode_dir / "manifest.json"
                if not manifest_path.is_file():
                    rejected["manifest.json 없음"] += 1
                    continue

                try:
                    with manifest_path.open(encoding="utf-8") as fp:
                        manifest = json.load(fp)
                except Exception as exc:
                    rejected[f"manifest 파싱 실패({type(exc).__name__})"] += 1
                    continue

                reason = check_integrity(episode_dir, manifest)
                if reason:
                    rejected[reason] += 1
                    print(f"  제외 {episode_dir.name} — {reason}")
                    continue

                manifests.append(manifest)
                destination = output / operator / task_dir.name / session_dir.name / f"{episode_dir.name}.zip"

                # 이미 포장된 것은 건너뛴다 — 여러 번 실행해도 안전하다.
                if destination.exists():
                    skipped_existing += 1
                    continue
                if dry_run:
                    packed.append(episode_dir.name)
                    continue

                raw, compressed = pack_episode(episode_dir, task_dir.name, session_dir.name, destination)
                total_raw += raw
                total_zip += compressed
                packed.append(episode_dir.name)
                print(f"  포장 {episode_dir.name}  {raw / 1048576:.1f}MB -> {compressed / 1048576:.1f}MB")

    print()
    print(f"[작업자] {operator}")
    print(f"[결과]   포장 {len(packed)}편 / 이미 있음 {skipped_existing}편 / 제외 {sum(rejected.values())}편")
    for reason, count in rejected.most_common():
        print(f"           제외 {reason}: {count}편")
    if total_zip:
        print(f"[용량]   {total_raw / 1048576:.0f}MB -> {total_zip / 1048576:.0f}MB  ({total_raw / total_zip:.1f}:1)")

    summarize_coverage(manifests)

    if dry_run:
        print("\n[dry-run] 실제 포장은 하지 않았다.")
    elif packed:
        print(f"\n[완료] {output / operator} 를 통째로 전달하면 된다.")
    return 0


def main():
    parser = argparse.ArgumentParser(description="녹화 에피소드를 전송용 zip으로 포장")
    parser.add_argument("--output", required=True, type=Path, help="zip 출력 폴더")
    parser.add_argument("--root", type=Path, default=DEFAULT_ROOT, help=f"녹화 루트 (기본: {DEFAULT_ROOT})")
    parser.add_argument("--operator", default=None, help="작업자 이름 (기본: git config user.name)")
    parser.add_argument("--dry-run", action="store_true", help="점검·집계만 하고 포장은 하지 않음")
    args = parser.parse_args()

    print(f"[경로] 녹화 루트: {args.root}")
    if not args.root.is_dir():
        print("[중단] 녹화 루트가 없다. --root로 실제 경로를 지정하라.")
        return 1

    return package(args.root, args.output, resolve_operator(args.operator), args.dry_run)


if __name__ == "__main__":
    sys.exit(main())
