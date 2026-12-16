"""Download release metadata from a successful build in this repository."""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys


def select_build(component):
    build_id = os.environ["BUILD_ID"]
    repository = os.environ["GH_REPO"]
    if not re.fullmatch(r"[1-9][0-9]*-[1-9][0-9]*", build_id):
        raise ValueError("Build ID must have the format run-id-attempt, for example 123456789-1.")
    run_id, selected_attempt = build_id.split("-")

    result = subprocess.run(
        ["gh", "api", f"repos/{repository}/actions/runs/{run_id}/attempts/{selected_attempt}"],
        check=True, capture_output=True, text=True,
    )
    build = json.loads(result.stdout)
    if (
        build["path"] != f".github/workflows/build-{component}.yaml"
        or build["event"] != "workflow_dispatch"
        or build["head_branch"] != "dev"
        or build["head_repository"]["full_name"] != repository
        or build["status"] != "completed"
        or build["conclusion"] != "success"
    ):
        raise ValueError("Select a successful DEV run of the matching Build workflow.")

    revision = build["head_sha"]
    attempt = build["run_attempt"]
    if not re.fullmatch(r"[0-9a-f]{40}", revision):
        raise ValueError("Invalid build revision.")
    if type(attempt) is not int or str(attempt) != selected_attempt:
        raise ValueError("Invalid build attempt.")

    subprocess.run(
        ["gh", "run", "download", run_id, "--repo", repository,
         "--name", f"{component}-release-{attempt}", "--dir", "release"],
        check=True,
    )
    metadata = json.loads(Path("release/build.json").read_text())
    digest = metadata["digest"]
    if metadata["revision"] != revision or not re.fullmatch(r"sha256:[0-9a-f]{64}", digest):
        raise ValueError("Build metadata does not match the selected run or image digest.")

    compose_checksum = metadata["compose_checksum"]
    compose = Path("release/compose.yaml").read_bytes()
    if not compose or len(compose) > 262144:
        raise ValueError("Invalid Compose size.")
    actual_checksum = "sha256:" + hashlib.sha256(compose).hexdigest()
    if compose_checksum != actual_checksum:
        raise ValueError("Compose checksum does not match the selected build.")

    with Path(os.environ["GITHUB_ENV"]).open("a") as output:
        output.write(f"REVISION={revision}\nIMAGE_DIGEST={digest}\n")
        output.write(f"COMPOSE_CHECKSUM={compose_checksum}\n")
    with Path(os.environ["GITHUB_STEP_SUMMARY"]).open("a") as summary:
        summary.write(f"Selected build: {build_id}\n\n")
        summary.write(f"Revision: {revision}\n\n")
        summary.write(f"Image: ghcr.io/jstec0312/tutoring-crm-system-{component}@{digest}\n\n")
        summary.write(f"Compose checksum: {compose_checksum}\n")


if __name__ == "__main__":
    try:
        select_build(sys.argv[1])
    except (ValueError, KeyError, TypeError, OSError, subprocess.CalledProcessError) as error:
        sys.exit(f"Cannot select build: {error}")
