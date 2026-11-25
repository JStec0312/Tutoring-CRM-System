namespace Tutoring.Infrastructure.LiveKit;

public sealed class LiveKitUnavailableException(Exception innerException)
    : Exception("The video call presence service is temporarily unavailable.", innerException);
