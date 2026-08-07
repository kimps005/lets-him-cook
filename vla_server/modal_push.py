"""체크포인트를 HuggingFace private repo로 올린다 (vla_spec §7.5).

`modal_train.py`와 **파일을 나눈 이유**: Modal은 앱을 로드할 때 그 앱에 속한 모든 함수의
시크릿을 해석한다. 업로드 함수를 학습 앱에 두면 `huggingface` 시크릿이 없는 사람은
`verify`·`train`까지 실행하지 못한다(실제로 겪었다). 업로드용 자격증명이 학습의 실행 조건이
되어서는 안 되므로 앱을 분리한다. 이미지·Volume 정의는 `modal_train`에서 가져와 공유한다.

    # 시크릿 이름은 modal_train.HF_SECRET_NAME을 따른다(현재 "huggingface-secret").
    # 키 이름은 반드시 HF_TOKEN이어야 하고, 업로드에는 write 권한이 필요하다.
    modal secret create <HF_SECRET_NAME> HF_TOKEN=<본인_토큰>
    modal run vla_server/modal_push.py --hf-repo <계정>/xvla-unity-serve-t1

    # 특정 스텝 / 리비전 태그로
    modal run vla_server/modal_push.py --hf-repo <계정>/xvla-unity-serve --step 30000 --revision t1

⚠️ 전처리기 없이 올라간 체크포인트는 **로드 자체가 실패한다**(§7.5 실측: ProcessorMigrationError).
   따라서 올리기 전에 파일 구성을 검사해 3.5GB를 헛되이 전송하지 않는다.
"""

import modal

from modal_train import HF_SECRET_NAME, base_image, checkpoint_volume

# `modal_train`을 로컬 소스에 포함한다 — 실행 파일은 Modal이 자동으로 올리지만 그 파일이
# import하는 형제 모듈은 올려주지 않는다(`modal_check`에서 ModuleNotFoundError로 확인).
image = base_image.add_local_python_source(
    "train_xvla", "unity_action_space", "convert_to_lerobot", "modal_train"
)

app = modal.App("vla-xvla-push", image=image)

# 로드에 필수인 파일들. 하나라도 없으면 올리지 않는다.
REQUIRED_PATTERNS = [
    "config.json",               # 정책 config (action_mode=unity_serve5 포함)
    "model.safetensors",         # 가중치
    "policy_preprocessor.json",  # 전처리 파이프라인 정의
    # 정규화 통계 safetensors — 이게 빠지면 눈금이 사라진다.
    # `preprocessor_step`으로 찾는다: 스텝 인덱스가 바뀌어도 걸리고,
    # 후처리기 파일(`policy_postprocessor_step_*`)과는 겹치지 않는다.
    "preprocessor_step",
]


@app.function(
    volumes={"/out": checkpoint_volume},
    timeout=2 * 60 * 60,
    secrets=[modal.Secret.from_name(HF_SECRET_NAME)],  # HF_TOKEN
)
def push(
    hf_repo: str,
    run_name: str = "t1",
    step: int | None = None,
    revision: str | None = None,
    private: bool = True,
):
    """체크포인트 디렉터리 전체를 HuggingFace repo로 올린다.

    `step`을 생략하면 해당 run의 **가장 큰 step**을 올린다.
    `revision`을 주면 그 브랜치/태그로 올린다 — §7.5의 "트랜치별 별도 repo 또는 리비전 태그"에서
    후자를 쓸 때의 경로다. 덮어쓰면 도달률 곡선의 앞 점이 사라지므로 둘 중 하나는 반드시 쓴다.
    """
    from pathlib import Path

    from huggingface_hub import HfApi

    run_dir = Path("/out") / run_name
    if not run_dir.is_dir():
        raise SystemExit(f"[중단] 실행 디렉터리가 없다: {run_dir}")

    if step is None:
        candidates = sorted(p for p in run_dir.iterdir() if p.name.startswith("step_"))
        if not candidates:
            raise SystemExit(f"[중단] {run_dir}에 체크포인트가 없다")
        ckpt = candidates[-1]
    else:
        ckpt = run_dir / f"step_{step:06d}"
        if not ckpt.is_dir():
            raise SystemExit(f"[중단] 체크포인트가 없다: {ckpt}")

    names = [p.name for p in ckpt.iterdir()]
    missing = [pattern for pattern in REQUIRED_PATTERNS if not any(pattern in n for n in names)]
    if missing:
        raise SystemExit(
            f"[중단] 체크포인트 구성이 불완전하다 — 누락: {missing}\n"
            f"        보유: {sorted(names)}\n"
            "        전처리기가 빠진 체크포인트는 로드가 실패한다(§7.5)."
        )

    size_gb = sum(p.stat().st_size for p in ckpt.rglob("*") if p.is_file()) / 1e9
    print(f"[push] {ckpt} ({size_gb:.2f}GB) → {hf_repo}"
          f"{f'@{revision}' if revision else ''} (private={private})", flush=True)

    api = HfApi()
    api.create_repo(repo_id=hf_repo, private=private, exist_ok=True)
    if revision:
        api.create_branch(repo_id=hf_repo, branch=revision, exist_ok=True)
    url = api.upload_folder(
        folder_path=str(ckpt),
        repo_id=hf_repo,
        revision=revision,
        commit_message=f"{run_name} {ckpt.name} (vla_spec §7.5)",
    )
    print(f"[push] 완료: {url}", flush=True)
    # **문자열로 변환해 반환한다.** upload_folder는 `CommitInfo` 객체를 돌려주는데,
    # Modal이 반환값을 피클로 실어 보내므로 로컬에 huggingface_hub가 없으면
    # 업로드가 끝난 뒤에 역직렬화 단계에서 죽는다(2026-07-30 실제로 겪었다).
    return str(url)


@app.function(secrets=[modal.Secret.from_name(HF_SECRET_NAME)], timeout=5 * 60)
def whoami():
    """시크릿 진단 — 401이 났을 때 "토큰 미전달"과 "토큰 무효"를 가른다.

    **토큰 값은 절대 출력하지 않는다.** 존재 여부·길이·접두사 형식만 본다.
    """
    import os

    from huggingface_hub import HfApi

    candidates = {k: len(v) for k, v in os.environ.items()
                  if "HF" in k.upper() or "HUGGING" in k.upper()}
    print(f"[whoami] HF 관련 환경변수: { {k: f'{v}자' for k, v in candidates.items()} or '(없음)' }")

    token = os.environ.get("HF_TOKEN")
    if not token:
        raise SystemExit(
            "[진단] HF_TOKEN이 컨테이너에 없다 — 시크릿의 **키 이름**이 HF_TOKEN인지 확인하라.\n"
            f"        현재 전달된 이름: {sorted(candidates) or '(없음)'}"
        )
    print(f"[whoami] HF_TOKEN 길이 {len(token)}자, 'hf_'로 시작: {token.startswith('hf_')}")

    info = HfApi().whoami(token=token)
    print(f"[whoami] 인증 성공 — 계정 {info.get('name')} / 유형 {info.get('type')}")
    scopes = (info.get("auth") or {}).get("accessToken", {})
    print(f"[whoami] 토큰 권한: {scopes.get('role') or scopes or '(정보 없음)'}")
    return info.get("name")


@app.function(secrets=[modal.Secret.from_name(HF_SECRET_NAME)], timeout=5 * 60)
def repo_files(hf_repo: str, revision: str | None = None):
    """업로드된 repo의 파일 구성을 확인한다 — 로드에 필수인 파일이 다 있는지."""
    from huggingface_hub import HfApi

    api = HfApi()
    info = api.repo_info(repo_id=hf_repo, revision=revision, files_metadata=True)
    rows = sorted(((s.rfilename, s.size or 0) for s in info.siblings), key=lambda r: -r[1])
    total = sum(size for _, size in rows) / 1e9
    print(f"[repo] {hf_repo}{f'@{revision}' if revision else ''} · private={info.private} · "
          f"파일 {len(rows)}개 · {total:.2f}GB")
    for name, size in rows:
        print(f"       {size / 1e6:>10.2f} MB  {name}")

    missing = [p for p in REQUIRED_PATTERNS if not any(p in name for name, _ in rows)]
    print(f"[repo] 로드 필수 파일 {'전부 존재' if not missing else f'누락: {missing}'}")
    return {"files": len(rows), "gb": round(total, 2), "missing": missing}


@app.local_entrypoint()
def main(
    hf_repo: str,
    run_name: str = "t1",
    step: int | None = None,
    revision: str | None = None,
    private: bool = True,
):
    push.remote(hf_repo=hf_repo, run_name=run_name, step=step, revision=revision, private=private)
