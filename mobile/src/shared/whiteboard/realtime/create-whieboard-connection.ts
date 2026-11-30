import {
  HubConnectionBuilder,
  HttpTransportType,
  LogLevel,
} from '@microsoft/signalr';

import type { SessionManager } from '@/shared/session/session-manager';
// Creates a SignalR connection for the lesson whiteboard using the current session.

export function createWhiteboardConnection(session: SessionManager) {
  const apiUrl = process.env.EXPO_PUBLIC_API_URL;

  if (!apiUrl) {
    throw new Error('Missing EXPO_PUBLIC_API_URL');
  }

  const generation = session.getGeneration();
  const hubUrl =
    `${apiUrl.replace(/\/+$/, '')}/api/hubs/lesson-whiteboard`;

  return new HubConnectionBuilder()
    .withUrl(hubUrl, {
      transport: HttpTransportType.WebSockets,

      accessTokenFactory: async () => {
        session.assertCurrent(generation);

        const token = await session.getValidAccessToken();

        session.assertCurrent(generation);

        if (!token) {
          throw new Error('Authentication required');
        }

        return token;
      },
    })
    .withAutomaticReconnect([0, 1000, 2000, 5000])
    .configureLogging(LogLevel.Warning)
    .build();
}