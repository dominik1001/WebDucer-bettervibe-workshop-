# Design for "PaperClaw" CLI tool

## Description

A small CLI document management tool driven by AI. The inbox folder contain new PDF files that are not classified / managed yet. Processed files are moved to the matching folders.

## Features

- Read new PDF files from input folder with the `classify` command (recursively scans `<root>/inbox` for `*.pdf`)
- Transcript the readed PDF file as "plain text" (PdfPig, `ContentOrderTextExtractor`)
- Use AI to classify the document content
- Move the PDF file to the category folder + `.md` file with the plain text version of the PDF
- Find the corresponding documents, by using `search` and asking questions to the document management tool (`paperclaw search "<question>" [--category <slug>] [--limit <n>] [--json]`). Search loads every filed `.md` transcript under `<root>/categories/`, sends the corpus + question to Claude, and returns a synthesised answer plus citations (`{path, excerpt}` per hit)

### Pipeline status

- [x] Inbox discovery (`IInboxReader`)
- [x] PDF → plain text (`IPdfTextExtractor`, PdfPig)
- [x] AI classification (`IDocumentClassifier`, Anthropic Haiku via `IAnthropicMessageClient` seam)
- [x] Filing + `.md` write (`IDocumentStore`, YAML frontmatter + plain text)
- [x] Event log + duplicate detection (`IEventLog`, JSON Lines at `<root>/events.jsonl`)
- [x] Search (`ISearchHandler`, LLM over `<root>/categories/**/*.md` transcripts; returns synthesised answer + path/excerpt citations)

## Design decisions

- **Runtime**: .Net 10
- **Language**: C# 14
- **UI**: CLI (with commands / Subcommands) - System.CommandLine
- **Naming conventions**: Business wording instead of CRUD wording for 
- **Testing**: xUnit 3 (MTP - Microsoft Testing Platform)
- **Formatter**: `dotnet format` tool (same rules as EF Core project - https://github.com/dotnet/efcore/blob/main/.editorconfig)
- **AI Provider**: Anthropic, Model configurable
- **Architecture**: Commands and Handlers (CQRS)
- **Logging**: Structured logging with CLI flag configuration for verbosity
- **Event log**: Append-only JSON Lines ledger at `<root>/events.jsonl` (`IEventLog` → `JsonLinesEventLog`), recording every file operation. Independent of `ILogger` (which stays for human-readable console output). Events are keyed by SHA-256 of the PDF bytes (`file_id`), so the audit trail survives the inbox→category move. Re-importing a PDF whose `file_id` already has a prior `filed` event is detected up front: PaperClaw emits `file_skipped` (`reason: "already_filed"`) and does not re-extract, re-classify, or move the duplicate
- **Git hooks**: [Husky.Net](https://alirezanet.github.io/Husky.Net/) (installed as a global `dotnet tool`). The `pre-commit` hook runs, in order: a `secrets-scan` regex check (`sk-ant-…` keys), `dotnet format whitespace`/`style` on staged `*.cs` files, then `dotnet build` and `dotnet test` for the solution.
- **Configuration**: `Microsoft.Extensions.Configuration` + `IOptions<AnthropicOptions>`. `appsettings.json` for non-secret defaults, environment variables for overrides. `DotNetEnv` loads `.env` at startup so local secrets can live outside the repo without changing the config story.
- **AI Provider**: Anthropic SDK accessed through a thin `IAnthropicMessageClient` seam so tests can substitute a fake. Default model: `claude-haiku-4-5`. Classifier returns exactly one German category; the sanitizer normalises it to a folder-safe slug (umlauts → ae/oe/ue/ss, lowercase, non-alphanumeric → `-`).

## Folder structure

- <root>
  - docs: Project and AI documentation
  - src: Source code for the CLI tool
  - tests: Unit / Integration tests
  - document-management: Root of the document management system
    - inbox: Input folder for new PDF files
    - categories: Root for category folders
      - <category_name>: Category folder (sanitized slug)
        - <timestamp>_<file_name>.pdf: Origin file (timestamp is UTC `yyyyMMddHHmmss`)
        - <timestamp>_<file_name>.md: Plain text version with YAML frontmatter
    - events.jsonl: Append-only JSON Lines event log (one event per pipeline step, written by every `classify` and `search` run)
  - *.slnx: Solution file (new format)

### Event log (`events.jsonl`)

Each `classify` or `search` run appends one JSON object per line, all sharing
the envelope `schema_version`, `run_id` (GUID per `HandleAsync` invocation),
`timestamp` (ISO 8601 UTC) and `event_type`. Property names use `snake_case`.
Event types:

| `event_type`      | When                            | Extra fields                                                                                  |
|-------------------|---------------------------------|------------------------------------------------------------------------------------------------|
| `run_started`     | At the start of a classify run  | `root_path`                                                                                    |
| `file_discovered` | Each PDF found in the inbox     | `file_id` (sha256), `source_path`, `size_bytes`                                                |
| `text_extracted`  | After PdfPig extracts text      | `file_id`, `char_count`, `duration_ms`                                                         |
| `classified`      | After the AI returns a category | `file_id`, `category`, `category_folder`, `is_new_category`, `duration_ms`                     |
| `filed`           | After the PDF is moved + .md written | `file_id`, `target_pdf`, `target_md`                                                       |
| `file_skipped`    | Duplicate import detected       | `file_id`, `source_path`, `reason` (`already_filed`), `existing_target_pdf`                    |
| `file_failed`     | Any pipeline stage threw        | `file_id` (nullable), `source_path`, `stage` (`discover`/`extract`/`classify`/`file`), `error_type`, `error_message` |
| `run_completed`   | End of the run (also on cancel) | `processed`, `failed`, `skipped`, `duration_ms`                                                |
| `search_started`  | At the start of a search run    | `root_path`, `query`, `limit`, `category_folder` (nullable)                                    |
| `search_completed`| End of a search run (also on cancel / error) | `corpus_size`, `hit_count`, `was_truncated`, `duration_ms`                        |

The `file_id` is the lowercase hex SHA-256 of the PDF bytes, computed once at
discovery. It is the stable join key across all events for a logical file
even after the PDF has been moved and renamed.

### Markdown frontmatter

Each filed `.md` carries YAML frontmatter followed by the extracted plain text:

```yaml
---
category: Stromrechnung
category_folder: stromrechnung
source_file: stadtwerke-stromrechnung.pdf
classified_at: 2026-05-13T10:42:17.0000000+00:00
---

<plain text body>
```

## Contributor setup

```bash
dotnet tool install -g Husky   # one-time, machine-wide
husky install                  # one-time per clone, wires .husky/ as core.hooksPath
```

## Security

- No API keys in repository. `ANTHROPIC_API_KEY` lives in a local `.env` (gitignored); `.env.example` documents the contract.
- The `secrets-scan` pre-commit task greps staged files for `sk-ant-…` patterns and blocks the commit if any match.

## Definition of done

- Project builds with `dotnet build` without **any** errors / warnings
- All tests are green
- Formatter for changed Code is green
- CLI documentation is up to date
- Git precommit hooks are passing
