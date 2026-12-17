# Changelog

## 0.1.3

- Blend neighboring directional shadow cascades in the outer part of each cascade sphere.
- Add Cascade Blend and Visualize Cascades controls for diagnosing camera-dependent spherical seams.
- Convert additional receiver bias to normalized shadow depth before comparison, avoiding inconsistent bias across differently scaled cascades.
- Upgrade an installer-managed 0.1.2 patch in place while preserving the original shader backup. Keep the existing blocker search and filter sample pattern unchanged.

Validation: C# source and installer filesystem tests passed with mock Unity APIs, including installation, cancellation, upgrade, idempotency, backup preservation and restore. The PCSS shader body compiled with the DirectX Shader Compiler (SM 6.0 harness, D3D11/D3D12 macros, both depth conventions). Orthogonal projection reconstruction and transition weights were checked numerically. Unity-specific integration, actual D3D11 bytecode and GPU rendering have not been tested.

## 0.1.2

- Accept any resolved URP 17.7.x package source.
- Patch an existing embedded URP directly with original and patched shader backups.
- Copy non-embedded URP into the project before patching; preserve the original source.
- Restore pre-existing embedded URP in place and preserve unrelated files.
- Keep a complete backup of installer-created package copies when restoring.
- Report source, resolved path, already installed state, and package conflicts.
- Refuse ambiguous shader hooks or restoration over subsequent changes to an existing embedded shader.

Validation: C# source compiled with mock Unity API definitions. Installer filesystem tests passed for the embedded, built-in, registry, Git, local and local tarball cases, plus cancellation, repeated installation, source mismatch, conflicting packages and rollback. Actual Unity import, shader compilation and GPU rendering have not been tested.
