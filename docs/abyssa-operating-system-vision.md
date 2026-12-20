# Abyssa — Personal AI Operating Environment
Status: architectural north star, not a claim of implemented capabilities.

Abyssa is a character-driven, local-first operating environment for human-directed AI work, learning, creativity and automation. It sits above Windows/WSL and existing tools; it is not a replacement kernel or general-purpose OS. The familiar is the human interface, not the entire product.

## Product pillars
- Command Center: provider-neutral Claude Code/Codex sessions, worktrees, task dispatch, status, cancellation, human decisions.
- Academy / Grimoire: searchable Technology Atlas, research, contextual learning, experiment records and reusable knowledge.
- Workshop: scoped desktop automation, screenshots, clipboard, files, window context and consent-based tools.
- Creative Studio: project/character references, asset provenance, image/audio/video workflows, versioning.
- Watchtower: errors, diagnostics, usage limits, costs, performance and engineering impact.
- Project & Business: project context, client boundaries, deliverables, maintenance, contribution and capacity planning.
- Familiar: optional expressive character, focus rituals, visual manifestations and notifications; quiet accessible mode always available.

## Architecture
Shared local core: project registry, task/session registry, capability registry, event bus, permission broker, artifact index and audit log. Use stable IDs and versioned contracts. Provider adapters and tools expose capabilities rather than provider-specific assumptions. UI modules consume shared events and state. Prefer existing APIs/MCP, then scoped desktop automation. Keep credentials in OS-supported secure storage, not logs. Local-first SQLite/FTS where appropriate; avoid premature distributed infrastructure.

## Development constitution
1. Integrate rather than duplicate existing tools. Build reusable capabilities before project-specific UI.
2. Every new feature declares its pillar, shared capabilities, data ownership, permission boundary, fallback and measurable benefit.
3. Human controls consequential actions; visible automation, cancellation, scoped permissions, no hidden surveillance or limit bypass.
4. Isolate company, personal and client data. Share only approved generic knowledge; no automatic cross-project context transfer.
5. Keep personality and visual experimentation optional, never obstruct work. Preserve alternative experiments and document rejected ones.
6. Prefer small runnable vertical slices, tests, actual evidence, documented limitations and reversible migrations. Maintain roadmap and status after meaningful changes.
7. Do not equate feature count with value: measure reduced friction, human correction time, reliability and reuse.
8. No purchase, commercial launch or provider migration implied by this vision.

## Delivery sequence
First audit current implementation and map existing modules to pillars; preserve working features. Next unify project/session/capability contracts and provider adapters, then connect Academy and Workshop. Add creative asset registry and usage/impact monitoring; add client workflows only when justified. Keep independent experiments parallel where contracts permit. Avoid a big-bang rewrite.

## Agent instruction
Read this document before architectural changes, alongside the existing roadmap. Treat it as a decision filter, not authorization to implement everything at once. Flag conflicts and propose incremental integration. Update the roadmap with actual status and evidence.
