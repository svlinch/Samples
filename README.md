# Technical Samples

### 1) UI Framework
*   **Start from:** `UIService`.
*   **Logic:** Asynchronous UI management using specialized controllers. Strict separation between different kinds of elements.
*   **Tech stack:** `UniTask`, `VContainer`.

### 2) Distributed State & Network Architecture (WIP)
*   **Start from:** `UserContext`.
*   **Logic:** Data synchronization system with **Offline-first** support.
*   **Key features:**
    *   **Hybrid Synchronization:** State merging using an *Event Sourcing* approach combined with snapshot-based merging (to handle long offline sessions and state recovery).
    *   **Conflict Resolution:** Sequence indexing (DSI/GSI) to handle multiple sessions and devices.
    *   **Network:** Request batching, per-entity network locking, and exponential backoff for retries.

> **Note:** Work in progress. May contain unoptimized segments (e.g., in projections).
