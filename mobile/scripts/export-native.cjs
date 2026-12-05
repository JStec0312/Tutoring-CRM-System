const { spawnSync } = require('node:child_process');

const platform = process.argv[2];
if (platform !== 'android' && platform !== 'ios') {
  throw new Error('Expected android or ios.');
}

// Expo CLI 58 DOM export otherwise fails with "Asset not found: __common-…js".
const result = spawnSync(process.execPath, [
  require.resolve('expo/bin/cli'), 'export', '--platform', platform, ...process.argv.slice(3),
], {
  stdio: 'inherit',
  env: { ...process.env, EXPO_NO_BUNDLE_SPLITTING: '1' },
});

if (result.error) throw result.error;
process.exit(result.status ?? 1);
