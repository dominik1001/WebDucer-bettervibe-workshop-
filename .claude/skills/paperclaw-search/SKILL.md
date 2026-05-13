---
name: paperclaw-search
description: Search the user's classified PaperClaw document collection by asking a natural-language question. Use when the user asks things like "which document mentions X", "find the bill about Y", "what's the file from <vendor> about <topic>", "look up the letter from <sender>", or any other question that should be answered from previously-filed PDFs under `document-management/categories/`. Returns a synthesised answer plus ranked citations (path + excerpt) and can open the underlying markdown transcript for follow-up.
allowed-tools: Bash, Read, Glob
---

# PaperClaw — Search

Wraps the `paperclaw search` CLI verb so the user can ask natural-language questions about their already-classified document collection. The handler sends every filed `.md` transcript (optionally narrowed by category) together with the user's question to Claude, then returns:

- `answer`: a short synthesised answer in German based only on the corpus.
- `hits[]`: up to `--limit` citations, each `{ document_path, excerpt }`.

## How to run it

1. **Resolve the document-management root.** Default to `./document-management` unless the user specifies otherwise. If `<root>/categories/` does not exist or is empty, the CLI will return an answer telling the user to run classify first — surface that message verbatim and stop.

2. **Form the query.** Use the user's question verbatim where possible. Quote it for the shell so umlauts / punctuation survive. Do not pre-translate or rephrase German queries — the classifier and underlying corpus are German.

3. **Pick flags.**
   - `--category <slug>` if the user named a specific category in their question (use the folder slug as it appears in `categories/`).
   - `--limit <n>` (default 5, max 50) to bound the number of citations.
   - `--json` when you need machine-readable output (recommended for skill use — it suppresses log lines so the stream is parseable).

4. **Verify the API key.** Search calls Anthropic, so the same `ANTHROPIC_API_KEY` requirement from the classify skill applies. If missing, stop with a clear message; do not prompt for the key value.

5. **Run the search** from the repo root:
   ```bash
   dotnet run --project src/PaperClaw.Cli -- search "<query>" --root <root> --json
   ```
   Parse stdout as JSON: `{ "answer": "...", "hits": [{ "document_path": "...", "excerpt": "..." }] }`.

6. **Present the result.**
   - Show the `answer` paragraph verbatim — it's the user-facing reply.
   - Render the citations as a markdown list of `document_path` paths followed by their excerpt. Line numbers are not meaningful in `.md` transcripts; do not append `:line` suffixes.
   - If `hits` is empty, say so plainly and suggest rephrasing or removing `--category`.

## Follow-up reads

When the user asks a follow-up about a specific hit ("what does the second one say about the deadline?", "show me the full text"):

- Use `Read` on the `.md` transcript next to the PDF (same basename, `.md` extension) rather than re-parsing the PDF.
- Quote the relevant passage; do not paraphrase the document's content when the user asks for what it literally says.
- For "open the original PDF", just give the absolute path — do not try to render the PDF.

## Failure handling

- Non-zero exit: surface the CLI's stderr and stop.
- Empty corpus answer: forward the CLI's message ("Bitte zuerst `paperclaw classify` ausführen.") and suggest running the classify skill.
- The CLI may return an answer with `hits: []` when nothing in the corpus matches — that's a valid outcome, not an error.

## Things not to do

- Do not move, rename, or delete files in `categories/`. Search is read-only.
- Do not edit the markdown transcripts. They are the canonical text representation of the filed PDFs.
- Do not fabricate citations: only the paths the CLI returned are valid; if you need more context, `Read` the transcript.
