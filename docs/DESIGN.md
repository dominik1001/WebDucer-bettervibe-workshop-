# Design for "PaperClaw" CLI tool

## Description

A small CLI document management tool driven by AI. The inbox folder contain new PDF files that are not classified / managed yet. Processed files are moved to the matching folders.

## Features

- Read new PDF files from input folder with the `classify` command (recursively scans `<root>/inbox` for `*.pdf`)
- Transcript the readed PDF file as "plain text" (PdfPig, `ContentOrderTextExtractor`)
- Use AI to classify the document content
- Move the PDF file to the category folder + `.md` file with the plain text version of the PDF
- Find the corresponding documents, by using `search` and asking questions to the document management tool

### Pipeline status

- [x] Inbox discovery (`IInboxReader`)
- [x] PDF → plain text (`IPdfTextExtractor`, PdfPig)
- [x] AI classification (`IDocumentClassifier`, Anthropic Haiku via `IAnthropicMessageClient` seam)
- [x] Filing + `.md` write (`IDocumentStore`, YAML frontmatter + plain text)
- [ ] Search (`ISearchHandler`)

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
  - *.slnx: Solution file (new format)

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
