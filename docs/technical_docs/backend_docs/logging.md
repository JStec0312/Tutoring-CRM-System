# Application logging

Related issue: #212. Central log collection is tracked in #195.

Use the existing `ILogger<T>` with explicit structured fields. Log the outcome
of a business operation in its handler. Controllers should not repeat the same
operation's start and completion messages. Routine reads use `Debug`.

Keep diagnostic identifiers such as `TraceId`, relevant entity IDs, message IDs,
event types and stable reason codes. These IDs still require restricted access
and bounded retention. Do not log passwords, tokens or their hashes, cookies,
authorization headers, connection strings, email addresses, usernames, recipient
addresses, request/response bodies, query strings, filenames or user content.
Do not pass full requests, responses or `RequestMetadata` to a logger. Explicitly
select `RequestMetadata.TraceId`. IP and User-Agent remain available to session
handling but are omitted from technical logs.

`GlobalExceptionHandler` owns logging for exceptions that reach the HTTP boundary:
one `Warning` for a rejected request, one `Error` for a server failure. Handlers
should throw the existing typed exceptions without logging the same failure first.
The common handler records the error code and TraceId, with exception type and
stack trace for server failures, but excludes exception objects and messages.
Unexpected errors return a generic detail and `traceId` to the client.

Background workers and failures handled without throwing to the HTTP boundary
log at their handling point. Include an event/message ID and exception type;
provider exception text and inner exceptions can contain sensitive data. Outbox
failure state stores the exception type rather than the provider message.

The HTTP log context adds TraceId to logs produced during a request. Serilog's
Microsoft category defaults to Warning to avoid routine framework request logs,
which can contain query strings. Focused integration tests inspect structured
Serilog output from registration, email confirmation, login and password reset.

This policy covers application logs. Collector-side masking, retention and review
of third-party container output remain separate deployment work. Removing a log
field from code does not erase existing Docker or Alloy output.
