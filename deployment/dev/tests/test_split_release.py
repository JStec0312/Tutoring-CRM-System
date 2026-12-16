"""Failure-path tests for the real shell controller using fake Docker, never real DBs."""
import json
import hashlib
import copy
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
    model = json.loads(Path(args[args.index('-f') + 1]).read_text())
    if 'config' in args:
        if model.get('invalid'): sys.exit(1)
        if '--profile' not in args:
            model['services'] = {name: service for name, service in model['services'].items() if not service.get('profiles')}
        for name in ('api', 'migrations'):
            if name in model['services']:
                if model['services'][name]['image'] == '${DEV_API_IMAGE}':
                    model['services'][name]['image'] = release['DEV_API_IMAGE']
        if '--format' in args: print(json.dumps(model))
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
            if component not in ('api', 'web'): continue
            runtime[component] = {"revision": release["DEV_" + component.upper() + "_REVISION"], "image": release["DEV_" + component.upper() + "_IMAGE"]}
        (root / "runtime").write_text(json.dumps(runtime))
        if os.environ.get("FAIL_PHASE") == "up" and any(runtime[c]["revision"] == os.environ.get("FAIL_REVISION", "b" * 40) for c in services if c in runtime): sys.exit(1)
elif args[0] == "run":
    component = "api" if "tutoring-api-dev" in args[-1] else "web"
    runtime = json.loads((root / "runtime").read_text())
    if os.environ.get("UNAVAILABLE") == component: sys.exit(1)
    if runtime[component]["revision"] == os.environ.get("FAIL_REVISION", "b" * 40) and os.environ.get("FAIL_PHASE") == "health": sys.exit(1)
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
        for name in ("web-api", "web-client"):
            (self.dev / name).mkdir()
            (self.dev / name / ".env").write_text("MOCK=1\n")
        self.compose_model = {
            'services': {
                'api': {'image': '${DEV_API_IMAGE}', 'volumes': [{'source': 'storage', 'target': '/app/storage'}]},
                'migrations': {'image': '${DEV_API_IMAGE}', 'profiles': ['tools']},
                'sqlserver': {'image': 'sql:existing'},
                'rabbitmq': {'image': 'rabbit:existing'},
            },
            'volumes': {'storage': {'name': 'existing-storage', 'external': True}},
            'networks': {'default': {'name': 'existing-network', 'external': True}},
        }
        self.active_compose = self.dev / 'web-api' / 'compose.yaml'
        self.active_compose.write_text(json.dumps(self.compose_model))
        (self.dev / 'web-client' / 'compose.yaml').write_text(json.dumps({'services': {'web': {'image': 'web'}}}))
        (self.config / "dev-release.conf").write_text("IMAGE_PREFIX=ghcr.io/test/crm\nPROBE_IMAGE=mock-curl\n")

        self.current = {
            "DEV_API_REVISION": OLD, "DEV_WEB_REVISION": OLD,
            "DEV_API_IMAGE": "ghcr.io/test/crm-api@" + OLD_DIGEST,
            "DEV_WEB_IMAGE": "ghcr.io/test/crm-web@" + OLD_DIGEST,
        }
        self.save(self.state / "current.env", self.current)
        runtime = {name: {"revision": OLD, "image": self.current["DEV_" + name.upper() + "_IMAGE"]} for name in ("api", "web")}
        (self.root / "runtime").write_text(json.dumps(runtime))
        self.scripts = {}
        for component, filename in (("api", "release-api.sh"), ("web", "release-client.sh")):
            source = (SOURCE / filename).read_text()
            for key, path in (("DEV_DIR", self.dev), ("STATE_DIR", self.state), ("CONFIG_DIR", self.config), ("LOCK_FILE", self.root / "lock")):
                source = re.sub(r"^" + key + r"=.*$", key + "=" + str(path), source, flags=re.M)
            source = source.replace('[[ "$EUID" == 0 ]]', 'true')
            source = source.replace('install -o root -g root -m 600', 'install -m 600')
            script = self.root / filename
            script.write_text(source)
            self.scripts[component] = script
        (self.bin / "docker").write_text(MOCK_DOCKER)
        (self.bin / "sleep").write_text("#!/bin/sh\nexit 0\n")
        (self.bin / "sudo").write_text('#!/usr/bin/env python3\nimport json,os,sys\nfrom pathlib import Path\nPath(os.environ["MOCK_ROOT"],"sudo.json").write_text(json.dumps(sys.argv[1:]))\n')
        for path in self.bin.iterdir(): path.chmod(0o755)
        self.env = {**os.environ, "MOCK_ROOT": str(self.root), "PATH": str(self.bin) + ":" + os.environ["PATH"]}

    def save(self, path, values):
        path.write_text("".join(key + "=" + values[key] + "\n" for key in KEYS))

    def read(self, filename="current.env"):
        return dict(line.split("=", 1) for line in (self.state / filename).read_text().splitlines())

    def run_release(self, *args, failure="", unavailable="", compose_payload=None, checksum=None):
        component = args[1] if len(args) > 1 else "api"
        forwarded = args
        if component in self.scripts:
            if args[0] == "deploy" and len(args) == 5:
                forwarded = args[:1] + args[2:4]
                if args[4] != "skip":
                    forwarded += args[4:]
                if component == 'api':
                    if compose_payload is None:
                        compose_payload = self.active_compose.read_text()
                    if checksum is None:
                        checksum = 'sha256:' + hashlib.sha256(compose_payload.encode()).hexdigest()
                    forwarded += (checksum,)
            elif args[0] == "rollback" and len(args) == 2:
                forwarded = args[:1]
        return subprocess.run(["bash", str(self.scripts.get(component, self.scripts["api"])), *forwarded], input=compose_payload, env={**self.env, "FAIL_PHASE": failure, "UNAVAILABLE": unavailable}, capture_output=True, text=True, timeout=15)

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
        self.assertFalse((self.state / "previous-web.env").exists())
        for call in self.calls():
            if "up" in call or "pull" in call:
                self.assertEqual(call[-1], "api")
                self.assertEqual(call[call.index("--project-name") + 1], "tutoring-dev")
                if 'up' in call:
                    self.assertEqual(call[call.index("-f") + 1], str(self.active_compose))
        self.assertFalse(any("migrations" in call for call in self.calls()))

    def test_web_deploy_updates_only_web_even_when_api_is_unavailable(self):
        result = self.deploy("web", unavailable="api")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_current(web=NEW)
        self.assertFalse((self.state / "previous-api.env").exists())
        for call in self.calls():
            if "up" in call or "pull" in call:
                self.assertEqual(call[-1], "web")
                self.assertEqual(call[call.index("--project-name") + 1], "tutoring-web-dev")
                self.assertEqual(call[call.index("-f") + 1], str(self.dev / "web-client" / "compose.yaml"))
        self.assertFalse(any("exec" in call or "migrations" in call for call in self.calls()))

    def test_web_migrations_are_rejected_before_docker(self):
        result = self.deploy("web", migration="compatible")
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(self.calls(), [])
        self.assert_current()

    def test_pull_failure_keeps_running_release(self):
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

    def test_api_migrations_are_rejected_before_docker(self):
        self.assertNotEqual(self.deploy(migration="compatible").returncode, 0)
        self.assertEqual(self.calls(), [])
        self.assert_current()

    def test_deploy_older_api_build_preserves_newer_web(self):
        self.assertEqual(self.deploy("api").returncode, 0)
        self.assertEqual(self.deploy("web").returncode, 0)
        before = len(self.calls())
        result = self.run_release("deploy", "api", OLD, OLD_DIGEST, "skip")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_current(api=OLD, web=NEW)
        for call in self.calls()[before:]:
            if "up" in call:
                self.assertEqual(call[-1], "api")
            self.assertNotIn("migrations", call)
        self.assertEqual(self.deploy("api").returncode, 0)
        self.assert_current(api=NEW, web=NEW)

    def test_deploy_older_web_build_preserves_newer_api(self):
        self.assertEqual(self.deploy("web").returncode, 0)
        self.assertEqual(self.deploy("api").returncode, 0)
        result = self.run_release("deploy", "web", OLD, OLD_DIGEST, "skip")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_current(api=NEW, web=OLD)

    def test_failed_older_api_deploy_recovers_current_image_and_compose(self):
        candidate = copy.deepcopy(self.compose_model)
        candidate['services']['livekit'] = {'image': 'livekit:test'}
        self.assertEqual(self.deploy(compose_payload=json.dumps(candidate)).returncode, 0)
        self.env['FAIL_REVISION'] = OLD
        for phase in ('up', 'health'):
            with self.subTest(phase=phase):
                result = self.run_release("deploy", "api", OLD, OLD_DIGEST, "skip",
                                          compose_payload=json.dumps(self.compose_model), failure=phase)
                self.assertNotEqual(result.returncode, 0)
                self.assert_current(api=NEW)
                self.assertEqual(json.loads(self.active_compose.read_text()), candidate)
        self.assertTrue(any('up' in call and 'livekit' in call for call in self.calls()))

    def test_manual_rollback_is_rejected_before_docker(self):
        for component in ("api", "web"):
            with self.subTest(component=component):
                result = self.run_release("rollback", component)
                self.assertNotEqual(result.returncode, 0)
                self.assertEqual(self.calls(), [])
                self.assert_current()

    def test_redeploy_same_component_preserves_other_component(self):
        self.assertEqual(self.deploy("api").returncode, 0)
        self.assertEqual(self.deploy("web").returncode, 0)
        self.assertEqual(self.deploy("api").returncode, 0)
        self.assert_current(api=NEW, web=NEW)
        self.assertIn(DIGEST, (self.dev / "web-api" / ".env").read_text())

    def test_invalid_component_or_revision_is_rejected(self):
        for args in (("deploy", "both", NEW, DIGEST, "skip"), ("deploy", "api", "$(id)", DIGEST, "skip"), ("rollback", "../api")):
            with self.subTest(args=args):
                self.assertNotEqual(self.run_release(*args).returncode, 0)
                self.assertEqual(self.calls(), [])

    def test_dispatch_rejects_shell_extra_arguments_and_web_migrations(self):
        for command in ("bash", "deploy abc", "rollback; id", "rollback api extra", "rollback ../api", "rollback config", "rollback api", "rollback web", f"deploy api {NEW} {DIGEST} skip", f"deploy web {NEW} {DIGEST} skip {DIGEST}", f"deploy web {NEW} {DIGEST} compatible", f"deploy api {NEW} {DIGEST} skip {DIGEST} extra"):
            with self.subTest(command=command):
                result = subprocess.run(["bash", str(SOURCE / "dispatch.sh")], env={**self.env, "SSH_ORIGINAL_COMMAND": command}, capture_output=True, text=True)
                self.assertEqual(result.returncode, 2, result.stderr)
        self.assertFalse((self.root / "sudo.json").exists())

    def test_dispatch_passes_only_validated_component_command(self):
        for component in ("web", "api"):
            with self.subTest(component=component):
                command = f"deploy {component} {NEW} {DIGEST} skip"
                controller = "/usr/local/sbin/tutoring-dev-release-client"
                expected = ["-n", controller, "deploy", NEW, DIGEST]
                if component == 'api':
                    command += ' ' + DIGEST
                    expected[1] = "/usr/local/sbin/tutoring-dev-release-api"
                    expected.append(DIGEST)
                result = subprocess.run(["bash", str(SOURCE / "dispatch.sh")],
                                        env={**self.env, "SSH_ORIGINAL_COMMAND": command},
                                        capture_output=True, text=True)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(json.loads((self.root / "sudo.json").read_text()), expected)

    def test_api_release_preserves_client_env_and_api_settings(self):
        client_before = (self.dev / "web-client" / ".env").read_text()
        self.assertEqual(self.deploy("api").returncode, 0)
        self.assertEqual((self.dev / "web-client" / ".env").read_text(), client_before)
        self.assertIn("MOCK=1", (self.dev / "web-api" / ".env").read_text())

    def test_api_compose_change_starts_new_services_and_saves_recovery_backup(self):
        candidate = copy.deepcopy(self.compose_model)
        candidate['services']['livekit'] = {'image': 'livekit:test'}
        candidate['services']['cache'] = {'image': 'cache:test'}
        candidate['volumes']['cache'] = {'name': 'new-cache-volume'}
        original_compose = self.active_compose.read_bytes()
        result = self.deploy(compose_payload=json.dumps(candidate))
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_current(api=NEW)
        self.assertEqual(json.loads(self.active_compose.read_text()), candidate)
        backups = list(self.state.glob('api-backup.*'))
        self.assertEqual(len(backups), 1)
        self.assertEqual((backups[0] / 'compose.yaml').read_bytes(), original_compose)
        startup = [call for call in self.calls() if 'up' in call]
        self.assertIn('livekit', startup[-1])
        self.assertIn('cache', startup[-1])
        self.assertNotIn('migrations', startup[-1])
        self.assertIn('--no-deps', startup[-1])

    def test_older_api_build_restores_compose_and_image_without_changing_web(self):
        candidate = copy.deepcopy(self.compose_model)
        candidate['services']['livekit'] = {'image': 'livekit:test'}
        candidate['volumes']['cache'] = {'name': 'new-cache-volume'}
        candidate['networks']['extra'] = {'name': 'new-network'}
        self.assertEqual(self.deploy(compose_payload=json.dumps(candidate)).returncode, 0)
        self.assertEqual(self.deploy('web').returncode, 0)
        result = self.run_release('deploy', 'api', OLD, OLD_DIGEST, 'skip',
                                  compose_payload=json.dumps(self.compose_model))
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_current(api=OLD, web=NEW)
        self.assertEqual(json.loads(self.active_compose.read_text()), self.compose_model)
        self.assertTrue(any('stop' in call and call[-1] == 'livekit' for call in self.calls()))
        self.assertFalse(any('down' in call or 'rm' in call for call in self.calls()))
        self.assertEqual(self.deploy(compose_payload=json.dumps(candidate)).returncode, 0)
        self.assert_current(api=NEW, web=NEW)

    def test_failed_compose_deployment_restores_image_compose_and_settings(self):
        candidate = copy.deepcopy(self.compose_model)
        candidate['services']['livekit'] = {'image': 'livekit:test'}
        original_env = (self.dev / 'web-api' / '.env').read_bytes()
        for phase in ('pull', 'up', 'health'):
            with self.subTest(phase=phase):
                result = self.deploy(compose_payload=json.dumps(candidate), failure=phase)
                self.assertNotEqual(result.returncode, 0)
                self.assert_current()
                self.assertEqual(json.loads(self.active_compose.read_text()), self.compose_model)
                self.assertEqual((self.dev / 'web-api' / '.env').read_bytes(), original_env)
                self.assertFalse((self.state / 'previous-api-compose.yaml').exists())
                self.assertFalse((self.state / 'previous-api.env').exists())
        self.assertTrue(any('stop' in call and call[-1] == 'livekit' for call in self.calls()))

    def test_checksum_size_and_invalid_compose_are_rejected_before_startup(self):
        for payload, checksum in (('', None), ('x' * 262145, None), ('{}', 'sha256:' + '0' * 64), (json.dumps({'invalid': True}), None)):
            with self.subTest(length=len(payload)):
                self.assertNotEqual(self.deploy(compose_payload=payload, checksum=checksum).returncode, 0)
                self.assert_current()
        self.assertFalse(any('pull' in call or 'up' in call for call in self.calls()))

    def test_existing_storage_infrastructure_images_and_migration_profiles_are_protected(self):
        for change in ('volume', 'network', 'mount', 'image', 'api-image', 'migrations', 'remove', 'build'):
            with self.subTest(change=change):
                candidate = copy.deepcopy(self.compose_model)
                if change == 'volume':
                    candidate['volumes']['storage']['name'] = 'new-empty-volume'
                elif change == 'network':
                    candidate['networks']['default']['name'] = 'other-network'
                elif change == 'mount':
                    candidate['services']['api']['volumes'] = []
                elif change == 'image':
                    candidate['services']['sqlserver']['image'] = 'sql:new'
                elif change == 'api-image':
                    candidate['services']['api']['image'] = 'api:wrong'
                elif change == 'migrations':
                    candidate['services']['migrations']['profiles'] = []
                elif change == 'remove':
                    del candidate['services']['rabbitmq']
                else:
                    candidate['services']['api']['build'] = '.'
                self.assertNotEqual(self.deploy(compose_payload=json.dumps(candidate)).returncode, 0)
                self.assert_current()
        self.assertFalse(any('up' in call for call in self.calls()))

    def test_compose_only_change_can_be_reverted_by_deploying_saved_compose(self):
        self.assertEqual(self.deploy().returncode, 0)
        candidate = copy.deepcopy(self.compose_model)
        candidate['services']['api']['environment'] = {'UPDATED': 'yes'}
        self.assertEqual(self.deploy(compose_payload=json.dumps(candidate)).returncode, 0)
        self.assertEqual(self.deploy(compose_payload=json.dumps(self.compose_model)).returncode, 0)
        self.assert_current(api=NEW)
        self.assertEqual(json.loads(self.active_compose.read_text()), self.compose_model)

    def test_old_rollback_history_is_not_used_by_deploy(self):
        self.save(self.state / 'previous-api.env', self.current)
        (self.state / 'previous-api-compose.yaml').write_text('invalid history')
        result = self.deploy()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_current(api=NEW)

    def test_existing_additional_service_can_use_an_older_build_image(self):
        candidate = copy.deepcopy(self.compose_model)
        candidate['services']['livekit'] = {'image': 'livekit:first'}
        self.assertEqual(self.deploy(compose_payload=json.dumps(candidate)).returncode, 0)
        updated = copy.deepcopy(candidate)
        updated['services']['livekit']['image'] = 'livekit:second'
        self.assertEqual(self.deploy(compose_payload=json.dumps(updated)).returncode, 0)
        result = self.deploy(compose_payload=json.dumps(candidate))
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(json.loads(self.active_compose.read_text()), candidate)

    def test_shared_lock_rejects_both_controllers_before_docker(self):
        import fcntl
        with (self.root / "lock").open("w") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            for component in ("api", "web"):
                self.assertNotEqual(self.deploy(component).returncode, 0)
        self.assertEqual(self.calls(), [])

if __name__ == "__main__": unittest.main()
