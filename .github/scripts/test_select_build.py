import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from select_build import select_build


class SelectBuildTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        previous_directory = Path.cwd()
        os.chdir(self.temporary.name)
        self.addCleanup(os.chdir, previous_directory)
        self.environment = patch.dict(os.environ, {
            "BUILD_ID": "123-2", "GH_REPO": "owner/repo",
            "GITHUB_ENV": "github.env", "GITHUB_STEP_SUMMARY": "summary.md",
        })
        self.environment.start()
        self.addCleanup(self.environment.stop)
        self.build = {
            "path": ".github/workflows/build-api.yaml", "event": "workflow_dispatch",
            "head_branch": "dev", "head_repository": {"full_name": "owner/repo"},
            "status": "completed", "conclusion": "success",
            "head_sha": "a" * 40, "run_attempt": 2,
        }
        self.compose = b"services: {}\n"
        self.compose_checksum = "sha256:" + hashlib.sha256(self.compose).hexdigest()
        self.metadata = {
            "revision": "a" * 40, "digest": "sha256:" + "b" * 64,
            "compose_checksum": self.compose_checksum,
        }

    def run_gh(self, command, **options):
        if command[1] == "api":
            return subprocess.CompletedProcess(command, 0, json.dumps(self.build))
        self.assertIn("api-release-2", command)
        Path("release").mkdir()
        Path("release/build.json").write_text(json.dumps(self.metadata))
        Path("release/compose.yaml").write_bytes(self.compose)
        return subprocess.CompletedProcess(command, 0)

    def test_selects_digest_and_revision_from_the_requested_build_attempt(self):
        with patch("select_build.subprocess.run", side_effect=self.run_gh) as gh:
            select_build("api")
        self.assertEqual(gh.call_count, 2)
        self.assertIn("repos/owner/repo/actions/runs/123/attempts/2", gh.call_args_list[0].args[0])
        self.assertEqual(Path("github.env").read_text(),
                         "REVISION=" + "a" * 40 + "\nIMAGE_DIGEST=sha256:" + "b" * 64 + "\nCOMPOSE_CHECKSUM=" + self.compose_checksum + "\n")
        self.assertIn("Selected build: 123-2", Path("summary.md").read_text())

    def test_rejects_untrusted_or_unsuccessful_runs_before_download(self):
        for key, value in [
            ("path", ".github/workflows/build-web.yaml"), ("event", "pull_request"),
            ("head_branch", "main"), ("head_repository", {"full_name": "fork/repo"}),
            ("status", "in_progress"), ("conclusion", "failure"),
            ("head_sha", "invalid"), ("run_attempt", "2"), ("run_attempt", 3),
        ]:
            with self.subTest(key=key):
                original = self.build[key]
                self.build[key] = value
                with patch("select_build.subprocess.run", side_effect=self.run_gh) as gh:
                    with self.assertRaises(ValueError):
                        select_build("api")
                    self.assertEqual(gh.call_count, 1)
                self.assertFalse(Path("github.env").exists())
                self.build[key] = original

    def test_rejects_invalid_id_before_querying_github(self):
        os.environ["BUILD_ID"] = "123; echo bad"
        with patch("select_build.subprocess.run") as gh:
            with self.assertRaises(ValueError):
                select_build("api")
            gh.assert_not_called()

    def test_rejects_metadata_from_another_revision(self):
        self.metadata["revision"] = "c" * 40
        self.assert_invalid_metadata()

    def test_rejects_invalid_digest_without_writing_environment(self):
        self.metadata["digest"] += "\nINJECTED=value"
        self.assert_invalid_metadata()

    def assert_invalid_metadata(self):
        with patch("select_build.subprocess.run", side_effect=self.run_gh):
            with self.assertRaises(ValueError):
                select_build("api")
        self.assertFalse(Path("github.env").exists())

    def test_rejects_compose_from_another_build(self):
        self.compose = b"services: {unexpected: {}}\n"
        self.assert_invalid_metadata()

    def test_rejects_empty_compose(self):
        self.compose = b""
        self.metadata["compose_checksum"] = "sha256:" + hashlib.sha256(self.compose).hexdigest()
        self.assert_invalid_metadata()

    def test_rejects_oversized_compose(self):
        self.compose = b"x" * 262145
        self.metadata["compose_checksum"] = "sha256:" + hashlib.sha256(self.compose).hexdigest()
        self.assert_invalid_metadata()

    def test_missing_or_expired_artifact_stops_selection(self):
        with patch("select_build.subprocess.run", side_effect=[
            subprocess.CompletedProcess([], 0, json.dumps(self.build)),
            subprocess.CalledProcessError(1, "gh run download"),
        ]):
            with self.assertRaises(subprocess.CalledProcessError):
                select_build("api")
        self.assertFalse(Path("github.env").exists())


if __name__ == "__main__":
    unittest.main()
