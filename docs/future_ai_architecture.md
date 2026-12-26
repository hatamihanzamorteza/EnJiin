# Future AI architecture

EnJiin's current release builds the foundation only. No AI service,
model provider, retrieval stack or agent runtime is included. This
document describes how those capabilities will be added later **without
rewriting the foundation**, and which seams in the current design exist
specifically for that purpose.

## The planned pipeline

```
Project Files
     |
     v
Knowledge Index
     |
     v
Retrieval System
     |
     v
AI Agents
     |
     v
Development Tools
```

Stage by stage:

1. **Project files** - the generated workspaces under
   `generated_projects/<slug>/`: markdown documentation, the
   `project.json` manifest, character sheets, relationship records and
   asset briefs. Markdown is the source of truth and is authored to be
   machine-readable (stable headings, explicit TODO markers).
2. **Knowledge index** - an indexer that walks the project files and
   builds a structured index of what the project knows. The
   `DocumentationEntry` table and the manifest already provide the
   registry of files, their areas and generation timestamps, so indexing
   starts from the database rather than from scratch.
3. **Retrieval system** - query layer over the knowledge index that
   serves project context to consumers. It lives behind an application
   abstraction like every other capability, so the implementation
   (local index, hosted service, or hybrid) can change without touching
   the domain or the clients.
4. **AI agents** - assistants that use the retrieval system to act on
   the project: filling in documentation, reviewing consistency,
   proposing content. Agents are orchestrators of application use
   cases; they do not bypass the domain model or the file workspace.
5. **Development tools** - generation and automation features that turn
   a prepared project definition into development artifacts.

## Why the current foundation is ready

The design decisions that make the addition incremental:

- **Markdown is the source of truth.** AI systems consume and produce
  text; every piece of project knowledge is already stored as plain,
  structured, human-editable markdown.
- **`project.json` manifest.** Every workspace carries a typed,
  versioned manifest (`schemaVersion`) describing the project
  definition, so any future indexer can bootstrap without parsing
  prose.
- **The documentation registry.** `DocumentationEntry` records every
  generated file with its area and timestamp - a database-backed index
  of the file tree that an indexer can diff against disk state.
- **Directional, structured records.** Relationships and character
  sheets are deterministic in shape, which is a prerequisite for
  reliable retrieval quality.
- **Clean layer boundaries.** Application use cases work through
  abstractions (`IDocumentationGenerator`, `IFileStorage`,
  `ITemplateProvider`). AI features become new use cases and new
  implementations of new abstractions - existing layers and clients do
  not change shape.
- **Versioned contracts.** The API surface is already versioned under
  `/api/v1`, so AI tooling can be shipped against a stable contract
  while the product evolves.
- **Template engine.** Generated content quality is bounded by template
  quality; future AI-driven generation replaces only the *content*
  authoring step, not the file structure.

## What will NOT be done

- No LLM API integration in this release.
- No embeddings, vector store or retrieval code.
- No agent execution or autonomous workflow code.
- No connection between this application and any coding agent runtime.

When these features arrive they will be introduced as separate
modules behind interfaces, with their own configuration sections,
their own tests and no changes to the domain model.

## Component kinds (Phase 2 groundwork)

The component subsystem's `ComponentKind` today uses `service`
(PostgreSQL). The taxonomy for the AI extensions is already shaped:
`runtime` (a .NET or native runtime), `service` (a long-running server
the app owns, like PostgreSQL), `tool` (a CLI the app shells out to),
`model` (a large binary downloaded once and referenced by hash), and
`data` (versioned datasets). Every kind gets the same treatment:
declarative requirements in the embedded manifest, signed catalog
entries, hash-verified downloads, side-by-side versions under the
components root, and discovery/reuse of what the machine already has.
The location contract of ADR 0006 (install root + bin directory) is
what keeps future kinds honest about layout.
