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
- [ ] AI classification (`IDocumentClassifier`)
- [ ] Filing + `.md` write (`IDocumentStore`)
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
- **Git hooks**: [Husky.Net](https://alirezanet.github.io/Husky.Net/) (installed as a global `dotnet tool`). The `pre-commit` hook runs `dotnet format whitespace`/`style` on staged `*.cs` files, then `dotnet build` and `dotnet test` for the solution.

## Folder structure

- <root>
  - docs: Project and AI documentation
  - src: Source code for the CLI tool
  - tests: Unit / Integration tests
  - document-management: Root of the document management system
    - inbox: Input folder for new PDF files
    - categories: Root for category folders
      - <category_name>: Category folder
        - <timestamp>_<file_name>.pdf: Origin file
        - <timestamp>_<file_name>.md: Origin file
  - *.slnx: Solution file (new format)

## Contributor setup

```bash
dotnet tool install -g Husky   # one-time, machine-wide
husky install                  # one-time per clone, wires .husky/ as core.hooksPath
```

## Security

- No API keys in repository

## Definition of done

- Project builds with `dotnet build` without **any** errors / warnings
- All tests are green
- Formatter for changed Code is green
- CLI documentation is up to date
- Git precommit hooks are passing
