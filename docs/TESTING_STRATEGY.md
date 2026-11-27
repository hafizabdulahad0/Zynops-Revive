# Testing Strategy — ZynOps Revive

## 1. Test Stack
- **Framework:** `xUnit`
- **Assertions:** `FluentAssertions`
- **Mocking:** `NSubstitute`

## 2. Test Layers
1. **Unit Tests (`ZynOps.Revive.UnitTests`):**
   - Hardware tier classification logic (Low-End vs Balanced vs High-Performance).
   - Formatting helpers (byte sizes, uptime, OS build classification).
   - ViewModel state transitions, navigation, and command execution with mocked `IHardwareDetector` and `IAuditLogger`.
   - Security path validation and command allowlist tests.
2. **Integration Tests (`ZynOps.Revive.IntegrationTests`):**
   - Real SQLite database initialization, migrations, settings read/write, hardware snapshot persistence, and audit logging using isolated temporary DB files.
   - Non-destructive read-only WMI/Win32 `WindowsHardwareDetector` verification on the host Windows OS.

## 3. Safety Rules
- **Never** run destructive cleanup, service modification, or registry write tests against the developer's live Windows installation.
- All OS-mutating engines must depend on interfaces (`IFileSystem`, `IRegistryService`, `IServiceController`) so tests run against in-memory or temp-directory sandboxes.
- Simulated test data must be explicitly marked in test fixtures and never shipped as production fallback data.

## 4. Performance Budgets
- Idle CPU: `< 1%`
- Idle RAM: `< 60 MB`
- Hardware detection cold load: `< 3 seconds`
