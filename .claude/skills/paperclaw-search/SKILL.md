---
name: paperclaw-search
description: Search the user's classified PaperClaw document collection by asking a natural-language question. Use when the user asks things like "which document mentions X", "find the bill about Y", "what's the file from <vendor> about <topic>", "look up the letter from <sender>", or any other question that should be answered from previously-filed PDFs under `document-management/categories/`. Returns ranked hits with excerpts and can open the underlying markdown transcript for follow-up.
allowed-tools: Bash, Read, Glob
---

# PaperClaw — Search

Wraps the `paperclaw search` CLI verb so the user can ask natural-language questions about their already-classified document collection.

## Current status

The `search` verb is not implemented yet — invoking it throws `NotImplementedException` (see `src/PaperClaw.Core/Handlers/SearchHandler.cs`). Until that handler ships:

- Warn the user up-front that CLI search is unavailable.
- Offer the **fallback**: grep the `.md` transcripts directly under `<root>/categories/`. Use `Glob` to locate them and `Bash` with `grep -inR --include='*.md' "<keyword>" <root>/categories` for a keyword search. Then `Read` the matching transcripts to answer the question.
- Do not pretend a fallback grep is the same as the CLI's planned semantic search — be explicit that it's a keyword scan.

Once the handler is implemented, remove this section and use the CLI path below.

## How to run it (once the verb is implemented)

1. **Resolve the document-management root.** Default to `./document-management` unless the user specifies otherwise. If `<root>/categories/` does not exist or is empty, stop and tell the user there are no classified documents yet (suggest running classify first).

2. **Form the query.** Use the user's question verbatim where possible. Quote it for the shell so umlauts / punctuation survive. Do not pre-translate or rephrase German queries — the classifier and underlying corpus are German.

3. **Verify the API key.** Search calls Anthropic too, so the same `ANTHROPIC_API_KEY` requirement from the classify skill applies. If missing, stop with a clear message; do not prompt for the key value.

4. **Run the search** from the repo root:
   ```bash
   dotnet run --project src/PaperClaw.Cli -- search "<query>" --root <root>
   ```
   Use `--verbosity quiet` so log lines don't drown out the hits unless the user wants diagnostics.

5. **Present hits to the user.** The CLI prints one hit per block as `<path>\n  <excerpt>`. Re-format as a short markdown list:
   - Use the `file_path:line` pattern where a line number is meaningful so the user can click through.
   - Trim excerpts to a sentence or two.
   - If there are zero hits, say so plainly and suggest rephrasing.

## Follow-up reads

When the user asks a follow-up about a specific hit ("what does the second one say about the deadline?", "show me the full text"):

- Use `Read` on the `.md` transcript next to the PDF (same basename, `.md` extension) rather than re-parsing the PDF.
- Quote the relevant passage; do not paraphrase the document's content when the user asks for what it literally says.
- For "open the original PDF", just give the absolute path — do not try to render the PDF.

## Failure handling

- Non-zero exit: surface the CLI's stderr and stop.
- Empty `categories/`: tell the user the corpus is empty and recommend running the classify skill first.

## Things not to do

- Do not move, rename, or delete files in `categories/`. Search is read-only.
- Do not edit the markdown transcripts. They are the canonical text representation of the filed PDFs.
