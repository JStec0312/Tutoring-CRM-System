const { spawnSync } = require('node:child_process');
const path = require('node:path');

// A production bundle connected to cloud DEV, not to the local backend.
const apiUrl = 'https://dev.tutoringcrm.pl';
const result = spawnSync(process.execPath, [
  require.resolve('expo/bin/cli'), 'export', '--platform', 'web',
], {
  cwd: path.resolve(__dirname, '..'),
  stdio: 'inherit',
  env: {
    ...process.env,
    EXPO_PUBLIC_API_URL: apiUrl,
    EXPO_PUBLIC_WEB_API_URL: apiUrl,
    EXPO_PUBLIC_LESSONS_PAGE_SIZE: process.env.EXPO_PUBLIC_LESSONS_PAGE_SIZE || '4',
    EXPO_PUBLIC_WHITEBOARD_CURSOR_INTERVAL_MS: process.env.EXPO_PUBLIC_WHITEBOARD_CURSOR_INTERVAL_MS || '300',
    EXPO_NO_BUNDLE_SPLITTING: '1',
  },
});

if (result.error) {
  throw result.error;
}
process.exit(result.status ?? 1);
