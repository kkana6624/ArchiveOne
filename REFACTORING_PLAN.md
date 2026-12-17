# ArchiveOne Refactoring Plan (Non-UI)

This document outlines the step-by-step plan for refactoring the ArchiveOne project, focusing on the non-UI components (Domain, Application, Infrastructure). The goal is to improve code quality, maintainability, and testability based on static analysis findings.

## Phase 1: Domain Layer Refinement (Completed)

**Objective:** Strengthen the domain model and ensure foundational types are robust.

*   **Step 1.1:** Review and enhance `ArchiveOne.Domain` entities.
    *   *Action:* Updated `Track` entity to use a factory method (`Create`) for validation, ensuring that invalid track states (e.g., negative sector counts) cannot be represented in the domain. *(Note: `Track` still has public `init` properties, so the factory can be bypassed; see `docs/STATUS.md`.)*
    *   *Action:* Enhanced `Result` pattern in `ArchiveOne.Domain.Common` with implicit operators for better developer ergonomics.

## Phase 2: Infrastructure Layer - Hardware (Completed)

**Objective:** Decompose monolithic classes and improve native interop safety.

*   **Step 2.1:** Decompose `WindowsCdDriveAdapter`.
    *   *Action:* Created `WindowsCdRomInterop` class to encapsulate all P/Invoke and marshalling logic. This separates low-level Win32 API interactions from the high-level `ICdDrive` implementation.
    *   *Action:* Refactored `WindowsCdDriveAdapter` to delegate to `WindowsCdRomInterop`.
    *   *Benefit:* Improved testability (logic is separated from raw API calls) and safety (centralized `SafeHandle` usage).

## Phase 3: Infrastructure Layer - Encoders (Completed)

**Objective:** Reduce code duplication and standardize external process management.

*   **Step 3.1:** Abstract external process logic.
    *   *Action:* Created `ExternalProcessEncoder` abstract base class. This class handles finding the executable, managing the `Process` lifecycle, piping standard input/output, and error handling.
    *   *Action:* Refactored `FlacEncoder` to inherit from `ExternalProcessEncoder`.
    *   *Benefit:* Simplifies the implementation of future encoders (e.g., LAME MP3, FFmpeg) and fixes potential bugs in process handling in a single place.

## Phase 4: Application Layer - Ripping Strategy (Completed)

**Objective:** Decouple ripping logic from the service coordinator.

*   **Step 4.1:** Implement Strategy Pattern for `SecureRipperService`.
    *   *Action:* Defined `IRippingStrategy` interface.
    *   *Action:* Implemented `MultiReadRippingStrategy` (containing the existing bulk read + retry logic) and `C2RippingStrategy` (stub for future C2 support).
    *   *Update:* The `C2RippingStrategy` stub was later removed; `MultiReadRippingStrategy` now verifies each chunk by matching reads with cache defeat and is the only strategy. C2 support remains open (see `docs/STATUS.md`).
    *   *Action:* Updated `SecureRipperService` to act as a coordinator that selects the appropriate strategy based on drive capabilities.
    *   *Benefit:* Makes the ripping logic modular. We can add new strategies (e.g., "Burst Mode", "Paranoia Mode") without modifying the core service.

## Phase 5: Configuration Extraction (Completed)

**Objective:** Remove hardcoded constants and improve configurability.

*   **Step 5.1:** Extract configuration.
    *   *Action:* Created `RippingConfiguration` record to hold parameters like `BulkSectorCount`, `MaxRetries`, etc.
    *   *Action:* Updated `MultiReadRippingStrategy` and `SecureRipperService` to accept this configuration object.
    *   *Benefit:* Allows runtime configuration of ripping parameters (essential for users with different drive behaviors) and easier unit testing with custom settings.

## Future Recommendations (Phase 6+)

1.  **Dependency Injection:** Ensure all new services and strategies are properly registered in the DI container in the Composition Root.
2.  **Unit Testing:** Add dedicated unit tests for the new `MultiReadRippingStrategy` and `ExternalProcessEncoder` classes. *(Done: `MultiReadRippingStrategyTests`, `ExternalEncoderArgumentTests`, `ExternalEncoderProcessTests` and `ProcessOutputPumpTests`.)*
3.  **Logging:** Enhance logging in `WindowsCdRomInterop` to provide more detailed diagnostics for hardware errors.
