import { PermissionsAndroid, Platform, type Permission } from 'react-native';

export async function requestCallPermission(device: 'camera' | 'microphone') {
  // iOS permission prompts are handled by the native WebRTC capture API.
  if (Platform.OS !== 'android') return;

  let permission: Permission = PermissionsAndroid.PERMISSIONS.RECORD_AUDIO;
  let deviceName = 'Microphone';
  if (device === 'camera') {
    permission = PermissionsAndroid.PERMISSIONS.CAMERA;
    deviceName = 'Camera';
  }

  const result = await PermissionsAndroid.request(permission);
  if (result === PermissionsAndroid.RESULTS.GRANTED) return;
  if (result === PermissionsAndroid.RESULTS.NEVER_ASK_AGAIN) {
    throw new Error(`${deviceName} access is blocked. Allow access in the app system settings.`);
  }
  throw new Error(`${deviceName} access was denied. You can still participate with this device off.`);
}
