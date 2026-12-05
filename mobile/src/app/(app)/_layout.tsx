import { Stack } from "expo-router";
import { View } from "react-native";
import { VideoCallProvider } from "@/shared/video-call/providers/video-call-provider";
import { ActiveCallBar } from "@/shared/video-call/components/active-call-bar.native";

import { useAuth } from "@/shared/session/AuthProvider";
import { getPortalRoute } from "@/shared/session/portal-route";

export default function AppLayout() {
  const { roles } = useAuth();
  const portal = getPortalRoute(roles);

  return (
    <VideoCallProvider>
      <View style={{ flex: 1 }}>
        <Stack screenOptions={{ headerShown: false }}>
          <Stack.Screen name="index" />
          <Stack.Protected guard={portal === '/tutor' || portal === '/student'} redirectTo={portal ?? '/'}>
            <Stack.Screen name="whiteboard" />
          </Stack.Protected>
          <Stack.Protected guard={portal === "/tutor"} redirectTo={portal ?? "/"}>
            <Stack.Screen name="(tutor)" />
          </Stack.Protected>
          <Stack.Protected guard={portal === "/student"} redirectTo={portal ?? "/"}>
            <Stack.Screen name="(student)" />
          </Stack.Protected>
          <Stack.Protected guard={false} redirectTo={portal ?? "/"}>
            <Stack.Screen name="(parent)/parent" />
          </Stack.Protected>
        </Stack>
        <ActiveCallBar />
      </View>
    </VideoCallProvider>
  );
}
