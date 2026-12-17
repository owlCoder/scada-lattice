# SC-06 command panel

Project navigation supplies the project ID to the command panel. The panel reads command targets from the [SC-06 HTTP API](../../contracts/openapi/sc06.openapi.json) and uses the selected instance's manifest commands and last confirmed state to build its controls. Each target includes a state version. The server remains responsible for permission checks, interlocks, and command execution.

1. The operator chooses a command and reviews the instance and version in the confirmation dialog.
2. Confirmation creates an idempotency key for that intent. The request sends the confirmed version, typed arguments, and the key.
3. The panel shows the API outcome and its correlation ID. Success and version conflict cause a fresh state read. The selected instance's history is refreshed after each attempt.
4. An uncertain outcome offers an explicit retry with the same request and key. After a version conflict, a new confirmation uses the refreshed version and a new key.

Browser practice mode uses an in-memory API with independent instances and operator and viewer scenarios. In backend demo mode the panel uses the actual SC-06 routes. The development server applies the selected local role's credentials on loopback, and the backend authorizes the command and records the audit event.

The HTTP client accepts a request function. In an authenticated build it uses the SC-12 client when present, and otherwise uses same-origin requests. SC-05 can mount the panel with the active project ID. The command targets endpoint remains the source of the command version when SC-03 supplies the live runtime.
