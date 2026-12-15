"""Failure-path tests for the real shell controller using fake Docker, never real DBs."""
import json
import os
import re
from pathlib import Path
import subprocess
import tempfile
import unittest

SOURCE = Path(__file__).resolve().parents[1]
OLD = "a" * 40
NEW = "b" * 40
OLD_DIGEST = "sha256:" + "a" * 64
DIGEST = "sha256:" + "c" * 64
KEYS = ("DEV_API_REVISION", "DEV_WEB_REVISION", "DEV_API_IMAGE", "DEV_WEB_IMAGE")
MOCK_DOCKER = r'''#!/usr/bin/env python3
import json, os, sys
from pathlib import Path
args = sys.argv[1:]
root = Path(os.environ["MOCK_ROOT"])
with (root / "calls.jsonl").open("a") as log:
    log.write(json.dumps(args) + "\n")
if args[0] == "compose":
    files = [args[i + 1] for i, value in enumerate(args) if value == "--env-file"]
    release = dict(line.split("=", 1) for line in Path(files[-1]).read_text().splitlines())
    if "pull" in args and os.environ.get("FAIL_PHASE") == "pull": sys.exit(1)
    if "exec" in args and os.environ.get("UNAVAILABLE") == "api": sys.exit(1)
    if "cp" in args:
        if os.environ.get("FAIL_PHASE") == "backup": sys.exit(1)
        Path(args[-1]).write_text("mock backup")
    if "run" in args and os.environ.get("FAIL_PHASE") == "migration": sys.exit(1)
    if "up" in args:
        services = args[args.index("--wait-timeout") + 2:]
        runtime = json.loads((root / "runtime").read_text())
        for component in services:
            runtime[component] = {"revision": release["DEV_" + component.upper() + "_REVISION"], "image": release["DEV_" + component.upper() + "_IMAGE"]}
        (root / "runtime").write_text(json.dumps(runtime))
        if os.environ.get("FAIL_PHASE") == "up" and any(runtime[c]["revision"] == "b" * 40 for c in services): sys.exit(1)
elif args[0] == "run":
    component = "api" if "tutoring-api-dev" in args[-1] else "web"
    runtime = json.loads((root / "runtime").read_text())
    if os.environ.get("UNAVAILABLE") == component: sys.exit(1)
    if runtime[component]["revision"] == "b" * 40 and os.environ.get("FAIL_PHASE") == "health": sys.exit(1)
    if "%{http_code}" in args: print("401", end="")
    elif args[-1].endswith("/release.json"): print(json.dumps({"revision": runtime["web"]["revision"]}, separators=(",", ":")), end="")
'''

class ReleaseTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.dev = self.root / "dev"
        self.state = self.root / "state"
        self.config = self.root / "config"
        self.bin = self.root / "bin"
        for path in (self.dev, self.state, self.config, self.bin): path.mkdir()
        (self.dev / ".env").write_text("MOCK=1\n")
        (self.dev / "compose.yaml").write_text("services: {}\n")
        (self.config / "dev-release.conf").write_text("IMAGE_PREFIX=ghcr.io/test/crm\nPROBE_IMAGE=mock-curl\n")
        (self.config / "compose.dev-release.yaml").write_text((SOURCE / "compose.release.yaml").read_text())
        self.current = {
            "DEV_API_REVISION": OLD, "DEV_WEB_REVISION": OLD,
            "DEV_API_IMAGE": "ghcr.io/test/crm-api@" + OLD_DIGEST,
            "DEV_WEB_IMAGE": "ghcr.io/test/crm-web@" + OLD_DIGEST,
        }
        self.save(self.state / "current.env", self.current)
        runtime = {name: {"revision": OLD, "image": self.current["DEV_" + name.upper() + "_IMAGE"]} for name in ("api", "web")}
        (self.root / "runtime").write_text(json.dumps(runtime))
        source = (SOURCE / "release.sh").read_text()
        for key, path in (("DEV_DIR", self.dev), ("STATE_DIR", self.state), ("CONFIG_DIR", self.config), ("LOCK_FILE", self.root / "lock")):
            source = re.sub(r"^" + key + r"=.*$", key + "=" + str(path), source, flags=re.M)
        source = source.replace('[[ "$EUID" == 0 ]]', 'true')
        self.script = self.root / "release.sh"
        self.script.write_text(source)
        (self.bin / "docker").write_text(MOCK_DOCKER)
        (self.bin / "sleep").write_text("#!/bin/sh\nexit 0\n")
        (self.bin / "sudo").write_text('#!/usr/bin/env python3\nimport json,os,sys\nfrom pathlib import Path\nPath(os.environ["MOCK_ROOT"],"sudo.json").write_text(json.dumps(sys.argv[1:]))\n')
        for path in self.bin.iterdir(): path.chmod(0o755)
        self.env = {**os.environ, "MOCK_ROOT": str(self.root), "PATH": str(self.bin) + ":" + os.environ["PATH"]}

    def save(self, path, values):
        path.write_text("".join(key + "=" + values[key] + "\n" for key in KEYS))

    def read(self, filename="current.env"):
        return dict(line.split("=", 1) for line in (self.state / filename).read_text().splitlines())

    def run_release(self, *args, failure="", unavailable=""):
        return subprocess.run(["bash", str(self.script), *args], env={**self.env, "FAIL_PHASE": failure, "UNAVAILABLE": unavailable}, capture_output=True, text=True, timeout=15)

    def deploy(self, component="api", migration="skip", **options):
        return self.run_release("deploy", component, NEW, DIGEST, migration, **options)

    def calls(self):
        path = self.root / "calls.jsonl"
        if not path.exists(): return []
        return [json.loads(line) for line in path.read_text().splitlines()]

    def assert_current(self, api=OLD, web=OLD):
        current = self.read()
        self.assertEqual(current["DEV_API_REVISION"], api)
        self.assertEqual(current["DEV_WEB_REVISION"], web)
        runtime = json.loads((self.root / "runtime").read_text())
        for component, revision in (("api", api), ("web", web)):
            self.assertEqual(runtime[component]["revision"], revision)
            self.assertEqual(runtime[component]["image"], current["DEV_" + component.upper() + "_IMAGE"])

    def test_api_deploy_updates_only_api(self):
        result = self.deploy("api")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_current(api=NEW)
        self.assertEqual(self.read("previous-api.env"), self.current)
        self.assertFalse((self.state / "previous-web.env").exists())
        for call in self.calls():
            if "up" in call or "pull" in call: self.assertEqual(call[-1], "api")
        self.assertFalse(any("migrations" in call for call in self.calls()))

    def test_web_deploy_updates_only_web_even_when_api_is_unavailable(self):
        result = self.deploy("web", unavailable="api")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_current(web=NEW)
        self.assertEqual(self.read("previous-web.env"), self.current)
        self.assertFalse((self.state / "previous-api.env").exists())
        for call in self.calls():
            if "up" in call or "pull" in call: self.assertEqual(call[-1], "web")
        self.assertFalse(any("exec" in call or "migrations" in call for call in self.calls()))

    def test_web_migrations_are_rejected_before_docker(self):
        result = self.deploy("web", migration="compatible")
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(self.calls(), [])
        self.assert_current()

    def test_pull_failure_keeps_running_release_and_history(self):
        self.assertNotEqual(self.deploy(failure="pull").returncode, 0)
        self.assert_current()
        self.assertFalse(any("up" in call for call in self.calls()))
        self.assertFalse((self.state / "previous-api.env").exists())

    def test_partial_api_startup_failure_restores_only_api(self):
        self.assertNotEqual(self.deploy(failure="up").returncode, 0)
        self.assert_current()
        for call in self.calls():
            if "up" in call: self.assertEqual(call[-1], "api")

    def test_web_health_failure_restores_only_web(self):
        self.assertNotEqual(self.deploy("web", failure="health").returncode, 0)
        self.assert_current()
        for call in self.calls():
            if "up" in call: self.assertEqual(call[-1], "web")

    def test_api_health_failure_restores_only_api(self):
        self.assertNotEqual(self.deploy("api", failure="health").returncode, 0)
        self.assert_current()

    def test_migrations_require_explicit_api_choice_and_backup_first(self):
        result = self.deploy(migration="compatible")
        self.assertEqual(result.returncode, 0, result.stderr)
        calls = self.calls()
        backup = next(i for i, call in enumerate(calls) if any("BACKUP DATABASE" in arg for arg in call))
        migrate = next(i for i, call in enumerate(calls) if "run" in call and "migrations" in call)
        update = next(i for i, call in enumerate(calls) if "up" in call)
        self.assertLess(backup, migrate)
        self.assertLess(migrate, update)
        self.assertEqual(len(list((self.state / "backups").glob("*.bak"))), 1)
        self.assert_current(api=NEW)

    def test_failed_migration_does_not_replace_containers(self):
        self.assertNotEqual(self.deploy(migration="compatible", failure="migration").returncode, 0)
        self.assertFalse(any("up" in call for call in self.calls()))
        self.assert_current()

    def test_backup_failure_prevents_migration_and_update(self):
        self.assertNotEqual(self.deploy(migration="compatible", failure="backup").returncode, 0)
        self.assertFalse(any("migrations" in call or "up" in call for call in self.calls()))
        self.assert_current()

    def test_api_rollback_preserves_newer_web_and_can_be_reversed(self):
        self.assertEqual(self.deploy("api").returncode, 0)
        self.assertEqual(self.deploy("web").returncode, 0)
        before = len(self.calls())
        result = self.run_release("rollback", "api")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_current(api=OLD, web=NEW)
        for call in self.calls()[before:]:
            if "up" in call: self.assertEqual(call[-1], "api")
            self.assertNotIn("migrations", call)
        self.assertEqual(self.run_release("rollback", "api").returncode, 0)
        self.assert_current(api=NEW, web=NEW)

    def test_web_rollback_preserves_newer_api(self):
        self.assertEqual(self.deploy("web").returncode, 0)
        self.assertEqual(self.deploy("api").returncode, 0)
        result = self.run_release("rollback", "web")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_current(api=NEW, web=OLD)

    def test_other_component_history_cannot_be_used_for_rollback(self):
        self.assertEqual(self.deploy("web").returncode, 0)
        before = len(self.calls())
        self.assertNotEqual(self.run_release("rollback", "api").returncode, 0)
        self.assertEqual(len(self.calls()), before)
        self.assert_current(web=NEW)

    def test_redeploy_same_component_keeps_its_previous_history(self):
        self.assertEqual(self.deploy("api").returncode, 0)
        previous = self.read("previous-api.env")
        self.assertEqual(self.deploy("web").returncode, 0)
        self.assertEqual(self.deploy("api").returncode, 0)
        self.assertEqual(self.read("previous-api.env"), previous)
        self.assert_current(api=NEW, web=NEW)
        self.assertIn(DIGEST, (self.dev / "compose.override.yaml").read_text())

    def test_invalid_component_or_revision_is_rejected(self):
        for args in (("deploy", "both", NEW, DIGEST, "skip"), ("deploy", "api", "$(id)", DIGEST, "skip"), ("rollback", "../api")):
            with self.subTest(args=args):
                self.assertNotEqual(self.run_release(*args).returncode, 0)
                self.assertEqual(self.calls(), [])

    def test_dispatch_rejects_shell_extra_arguments_and_web_migrations(self):
        for command in ("bash", "deploy abc", "rollback; id", "rollback api extra", "rollback ../api", f"deploy web {NEW} {DIGEST} compatible", f"deploy api {NEW} {DIGEST} skip extra"):
            with self.subTest(command=command):
                result = subprocess.run(["bash", str(SOURCE / "dispatch.sh")], env={**self.env, "SSH_ORIGINAL_COMMAND": command}, capture_output=True, text=True)
                self.assertEqual(result.returncode, 2, result.stderr)
        self.assertFalse((self.root / "sudo.json").exists())

    def test_dispatch_passes_only_validated_component_command(self):
        for component in ("web", "api"):
            for command in (f"deploy {component} {NEW} {DIGEST} skip", f"rollback {component}"):
                with self.subTest(command=command):
                    result = subprocess.run(["bash", str(SOURCE / "dispatch.sh")], env={**self.env, "SSH_ORIGINAL_COMMAND": command}, capture_output=True, text=True)
                    self.assertEqual(result.returncode, 0, result.stderr)
                    self.assertEqual(json.loads((self.root / "sudo.json").read_text()), ["-n", "/usr/local/sbin/tutoring-dev-release", *command.split()])

if __name__ == "__main__": unittest.main()
