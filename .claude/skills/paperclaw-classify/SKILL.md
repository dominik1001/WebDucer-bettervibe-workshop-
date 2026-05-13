---
name: paperclaw-classify
description: Classify, sort, file, or organize PDF documents into category folders using the PaperClaw CLI. Use when the user asks to "classify these PDFs", "file this document", "sort my inbox", "organize my receipts/bills/letters", or otherwise wants AI to triage one or more PDF files into the PaperClaw document collection. Optionally stages user-referenced PDFs into the inbox first.
allowed-tools: Bash, Read, Glob, LS
---

# PaperClaw — Classify

Wraps the `paperclaw classify` CLI verb so the user can hand Claude one or more PDFs (or just point at the inbox) and get them filed into `<root>/categories/<slug>/` with a markdown transcript alongside.

## How to run it

1. **Resolve the document-management root.** Default to `./document-management` relative to the repo root unless the user specifies `--root` / a different path. The CLI will create `inbox/` and `categories/` on first run.

2. **Stage user-referenced PDFs (if any).** If the user mentions specific PDF files or directories in their request, copy every matching `*.pdf` into `<root>/inbox/` *before* invoking the CLI:
   - Use `Glob` to expand directory references.
   - Use `cp` (not `mv`) so the user's originals are untouched until they confirm.
   - Preserve the original filenames. If a name collides with an existing file in `inbox/`, prefix with a short timestamp (`yyyyMMddHHmmss_`) rather than overwriting.
   - If the user explicitly says "move" instead of "copy", use `mv`.
   - If the user references no files, skip this step — assume they already populated the inbox.

3. **Verify the API key.** PaperClaw needs `ANTHROPIC_API_KEY`. Check, in order: the current shell env, then `.env` at the repo root. If neither has it, stop and tell the user: *"PaperClaw needs `ANTHROPIC_API_KEY` set in `.env` or the environment before I can classify."* — do NOT prompt the user for the key value; do NOT write the key anywhere.

4. **Run the classifier** from the repo root:
   ```bash
   dotnet run --project src/PaperClaw.Cli -- classify --root <root>
   ```
   - Use `--verbosity detailed` only if the user asked for verbose output or the default run reports failures and you need to diagnose.
   - Stream the output to the user; do not summarize the run until it exits.

5. **Summarize the result.** After a successful run:
   - List the category folders that gained files (use `ls` / `LS` on `<root>/categories/`).
   - Report counts per category and, for each newly filed document, the original filename → category mapping. Read the YAML frontmatter of the new `.md` files if the mapping isn't obvious from filenames.
   - Mention any files that stayed in `inbox/` (the CLI leaves failures behind).

## Failure handling

- Non-zero exit from `dotnet run`: surface the last 10–20 lines of stderr to the user and stop. Do not retry blindly.
- Build failures: try `dotnet build src/PaperClaw.Cli` to get a cleaner error, then report it.
- Missing inbox files: tell the user the inbox is empty and ask whether they want to point at specific PDFs.

## Things not to do

- Do not edit `.cs` source, `appsettings.json`, or `.env` as part of this skill.
- Do not delete files from `inbox/` or `categories/`. The CLI manages that itself.
- Do not invent categories or rename folders manually — the classifier owns category naming.
