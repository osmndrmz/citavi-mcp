# ADR 0003: Full-text search index with fulltext sidecars

- **Status:** proposed
- **Date:** 2026-12-13
- **Extends:** [ADR 0002](0002-native-csharp-mcp-and-stdio-shim.md) (does not supersede it)
- **Related:** [FULLTEXT-SIDECAR.md](../FULLTEXT-SIDECAR.md) (file format specification)

## Context

An AI client can currently reach the *content* of a source in only two ways:

- `citavi_get_pdf_text` returns a whole PDF, page by page, up to 300,000 characters. Fine for one article, too large for a corpus.
- `citavi_find_text_in_pdf` searches one PDF for an exact string.

`citavi_search_references` is a case-insensitive substring match over title, authors, DOI, ISBN, keywords and periodical. It never looks at the text of a source and does no ranking.

Target use: thesis and article projects, usually English, Turkish and Arabic, typically tens of PDFs and rarely about 1000. The goal is that an AI client can answer questions about the project's sources **with correct provenance** (which reference, which page), so that it handles the thesis topic accurately.

Constraints inherited from ADR 0002:

- No Python, Node.js or other runtime to install. Windows machines, sometimes IT-managed offline.
- The add-on runs inside Citavi.exe on .NET Framework 4.8. Citavi's object model is single-threaded.
- Text extraction from PDFs is available only through Citavi's PDFTron (`pdftron.PDF.*`, loaded by reflection, see `Handlers/MoreHandlers.cs` `ExtractText`).

Further constraints from the corpus:

- **Arabic** PDFs often have broken or visual-order text layers, and many sources are scans. Plain BM25 on whitespace tokens fails for Turkish (agglutinative) and Arabic (clitics, optional diacritics).
- **OCR is out of scope.** Scans and badly encoded PDFs are handled outside Citavi with external tools that produce a plain-text sidecar (optionally with coordinates).

## Decision

### 1. One page-text abstraction

All tools that need the text of a PDF obtain it from a single `PageTextProvider`:

1. A matching **fulltext sidecar** ([spec](../FULLTEXT-SIDECAR.md)) if one exists and validates.
2. Otherwise the PDF's own text layer through the existing `pdf.text` RPC (PDFTron).
3. Otherwise `no_text`.

`citavi_get_pdf_text`, `citavi_check_citability`, `citavi_find_text_in_pdf` and the new index all use it, so a corrupt PDF text layer is never trusted when a clean sidecar exists. Every result states its `textSource` (`sidecar` or `pdf`).

A sidecar is meant for **problem PDFs** (scans, broken encodings, tangled columns). It is not required for PDFs whose text layer extracts cleanly. Whether it helps those is to be measured in Phase 0, not assumed.

### 2. Separate index process (staged)

**Staging.** Phase 1a (page-text provider, sidecar reader, tool changes) is built **inside the existing add-on**, because it is small and needs the Citavi object model. The separate process below is introduced with the index itself (Phase 1b). See [Packaging, naming and size rules](#packaging-naming-and-size-rules) for how the code is laid out so that moving it out requires no rewrite.

A new executable **`citavi-index.exe`** (.NET Framework 4.8, x64, pure C#, no third-party DLLs) owns the index.

```
AI client ──MCP──▶ citavi-mcp.exe ──▶ CitaviMcp.AddOn.dll (in Citavi)
                                         │  RPC index.manifest, pdf.text
                                         ▼
                                  citavi-index.exe
                                   ├─ PageTextProvider (sidecar, else add-on pdf.text)
                                   ├─ Normalizer + Chunker
                                   ├─ Lexical index (character n-gram BM25)
                                   ├─ Vector index (optional, Phase 3)
                                   └─ Store: %APPDATA%\citavi-mcp\index\<project>\
```

Reasons for a separate process rather than code inside the add-on:

- Indexing is CPU- and memory-heavy; a fault must not take Citavi down.
- Citavi 6 is installed under `Program Files (x86)` and Citavi 7 under `ProgramW6432` (see `CitaviMcp.AddOn.csproj`). Citavi 6 may therefore be a 32-bit process with a hard memory ceiling. **Unverified.** A separate x64 process avoids the question.
- Native or additional managed DLLs (for example ONNX Runtime in Phase 3) never enter Citavi's assembly loading.
- Search over an existing index works while Citavi is closed. Follow-up tools that need the Citavi object model still require Citavi.

The add-on stays thin. It adds one RPC, `index.manifest`, returning for the active project every reference with its attachments (location id, original file name, local path, size, modified time), reference metadata (title, authors, year, categories, keywords) and knowledge items. It starts `citavi-index.exe` on demand and proxies the new MCP tools to it over a local channel authenticated with the same bearer token as `/mcp`. Users keep **one MCP server entry**.

No PDF parser DLL is added. PDF text comes from PDFTron through the add-on, or from sidecars. (A pure-managed parser such as PdfPig was considered; it is not needed for this design and stays an option if PDFTron extraction proves too slow or too poor.)

### 3. Indexing

**Units.** Chunks never cross a page boundary in v1, so every chunk has exact page provenance. Within a page, chunks follow paragraphs where the text source has them (sidecar: blank lines). For PDF-sourced text the paragraphs are reconstructed heuristically (line joining, dehyphenation reusing the logic in `Citability.cs`). Target chunk size is a few hundred words; the exact value is tuned on the gold set.

**Sources indexed per reference:** page text, knowledge items (text, core statement, comment), abstract, notes. Each chunk records `sourceType` (`page`, `knowledge`, `abstract`, `note`), `referenceId`, `locationId`, `pdfPage`, `printedPage`, `language`, `section` (`abstract`, `front`, `main`, `references`, `appendix`, `unknown`), `textSource`, and the paragraph index.

**Section detection** reuses the heading patterns of `Citability.cs` (abstract, introduction, references in English, German; Turkish and Arabic headings are added). Sidecars may state sections explicitly. Chunks in `references` are indexed but excluded from results unless requested.

**Normalization** (for matching only; original text is stored and returned):

- Unicode NFKC. This maps Arabic presentation forms (U+FB50–FDFF, U+FE70–FEFF) to base letters.
- Case folding with Turkish handling: `İ`, `I`, `ı`, `i` all fold to `i` for matching, because English text in the same corpus uses `I`/`i`.
- Latin diacritic folding (`ş→s`, `ğ→g`, `ü→u`, `ö→o`, `ç→c`, `é→e`, ...).
- Arabic: remove harakat (U+064B–U+065F, U+0670) and tatweel (U+0640); fold `أ إ آ ٱ → ا`, `ى → ي`, `ة → ه`; map Arabic-Indic and Persian digits to ASCII digits. These folds are lossy by design; matching only.
- Whitespace collapse, soft hyphen and zero-width characters removed.

**Tokens.** Word tokens plus character n-grams (n = 3..5) per word. BM25 is computed over n-grams with an extra weight for whole-word matches. This avoids per-language stemmers and copes with Turkish suffixes, German compounds and Arabic clitics. Parameters are placeholders until the gold set tunes them.

**Incremental updates.** A source is re-indexed when its size, modified time or (if present in a sidecar header) hash changes, or when a sidecar appears, disappears or changes. The build runs in the background, is throttled, cancellable and resumable. PDFTron extraction runs off the UI thread through the add-on, as `pdf.text` already does.

**Scale assumption.** 1000 PDFs × ~25 pages ≈ 100,000 chunks. The lexical index and (if added) a flat int8 vector file fit in memory; no ANN structure is needed. Actual build time is **not measured** yet.

### 4. Retrieval and answer accuracy

Search returns passages together with everything a client needs to cite them correctly, and states what it could *not* search.

New MCP tools (all `Read-only` with respect to the Citavi project; they only write the local index):

| Tool | Purpose |
|---|---|
| `citavi_search_fulltext` | Ranked passage search. Parameters: `query` or `queries[]` (the client is expected to supply translations of the query in the project's languages), `reference_ids`, `category`, `keywords`, `language`, `source_types`, `sections` (default `main`, `knowledge`, `abstract`), `limit`, `per_reference_limit`, `context` (neighbouring chunks). |
| `citavi_get_passage` | Returns one chunk by id plus `window` neighbouring chunks, with exact text. |
| `citavi_index_build` | Starts or resumes indexing for the active project (scope: all, category, reference ids); `force` rebuilds. |
| `citavi_index_status` | Per-project and per-reference state: text source, quality flags, unmatched sidecars, PDFs flagged as needing an external OCR/sidecar, progress. |
| `citavi_index_clear` | Deletes the local index of a project (`confirm=true`). |

Each hit contains: `chunkId`, `referenceId`, short citation, `pdfPage`, `printedPage`, `section`, `language`, `textSource`, `sourceType`, `score`, matched-by (`lexical`, `vector`), the exact text, and `secondaryClaim`.

Accuracy safeguards:

- **Coverage block in every response:** number of references in scope, number indexed, and which are missing text, stale, or flagged. This lets the client distinguish "no match" from "source not searchable", so it does not conclude that a source does not say something because it was never indexed.
- **`secondaryClaim`:** set when the sentence containing the match carries a citation to another work (patterns from `Citability.cs`). Prevents attributing a cited claim to the wrong source.
- **Per-reference cap** so one long source cannot fill the result list.
- **Exact text + page**, so claims can be verified with `citavi_find_text_in_pdf` and `citavi_check_citability` before a knowledge item is created.
- Tool descriptions instruct clients to quote Arabic and Turkish passages in the original language first and mark translations as such.
- Knowledge items and user highlights are indexed as their own source type and ranked above equal-scoring page chunks, because they are passages the user selected.

### 5. Changes to existing tools

- `citavi_get_pdf_text`, `citavi_check_citability`, `citavi_find_text_in_pdf` read through `PageTextProvider`.
- `citavi_create_knowledge_item` currently aborts with "nothing created" when `highlight_in_pdf=true` and the text is not found in the PDF text layer. With sidecars this will often happen on scans. A new parameter `if_highlight_fails` (`abort` default, as today; `create_without`) lets a client create the item with the page range taken from the sidecar and a warning instead. The default does not change.
- `citavi_highlight_in_pdf` keeps searching the PDF text layer. When a coordinate companion file exists (see below) it uses the existing `quads` path instead.

### 6. Highlighting scans: coordinate companions

Coordinates do not help the model; they let Citavi mark the passage in the PDF. They are therefore **optional and later**. The sidecar specification reserves a companion file (`<stem>.coords.xml`, hOCR or ALTO) so the plain-text format never has to change. Phases 1–2 do not implement it.

### 7. Optional vector layer (Phase 3)

Only if the Phase 2 measurements show lexical search is insufficient, mostly for cross-language queries. A multilingual embedding model covering English, Turkish and Arabic would run in `citavi-index.exe` (ONNX Runtime plus an int8 model, shipped as files; no runtime installation) and be fused with BM25 by reciprocal rank fusion. A static-embedding model (model2vec style, pure C#) is a lighter alternative; its Arabic quality is **unverified** and must be tested before it is considered. Remote embedding endpoints are never the default: licensed PDFs must not leave the machine without explicit opt-in. Configuration: `embeddings: off | local | endpoint`.

**Implemented (2026-12-24)**, with these deviations from the outline above:

- `citavi-index.exe` ships no model and no ONNX Runtime. It calls an OpenAI-compatible `/embeddings` API: a local service (`embeddings: local`, loopback addresses only, default Ollama) or a remote one (`embeddings: endpoint`, https only). One client covers both, and the installation stays free of native DLLs.
- Semantic search is switched on per project and per service (`citavi_index_build semantic=true`). Vectors are stored with the identity of the model and remote address, and nothing is embedded for a different one until the user asks again.
- Vectors are int8, keyed by a hash of the passage text, in the append-only file `vectors.bin` next to `chunks.bin`. Search is a full scan.
- Rankings are fused by rank, but the better rank decides and agreement adds only a small bonus. Plain reciprocal rank fusion would favour passages in the query's language, because a passage in another language appears in the semantic list only.
- The Phase 2 gate was skipped at the owner's request: retrieval quality and embedding speed have **not been measured** with a real model yet, and the default model is a placeholder until they are.

## Packaging, naming and size rules

### One DLL, separate layer

The add-on stays a **single `CitaviMcp.AddOn.dll`**. A second DLL is not added for now:

- Every install path (`install.ps1`, `it-install.ps1`, `deploy.ps1`, the macro installer) copies exactly two files, `CitaviMcp.AddOn.dll` and `citavi-mcp.exe`. A third file means changing all of them and the IT bundle, and weakens the "two self-contained files" property of ADR 0002.
- Citavi 6 scans the `AddOns` folder (`ScanPrivateAddOns()`, see the comment at the top of `Addon.cs`). How it treats an additional library DLL without a `Guid` attribute is **unverified**.
- The macro path loads the add-on with `Assembly.LoadFrom`; dependency resolution for a second DLL there is **unverified**.

Instead the new code lives in `addon/src/CitaviMcp.AddOn/Fulltext/` (namespace `CitaviMcp.AddOn.Fulltext`) with one hard rule: **no Citavi, `Cv`, `SwissAcademic.*` or WinForms types in that folder.** It contains pure logic only (normalizer, chunker, BM25, sidecar parser, `PageTextProvider` interface, result models). The Citavi-facing implementations (calls to `pdf.text`, `index.manifest`, tool registration) stay outside it. In Phase 1b `citavi-index.exe` compiles the same files via linked source (`<Compile Include="..\CitaviMcp.AddOn\Fulltext\**\*.cs" Link="..." />`), so nothing is copied or moved. The existing test project already sees the add-on's internals, so this logic is testable on Linux CI.

### Names

- Feature: **Fulltext Search** of `citavi-mcp`. It is not a separate product and has no separate MCP server entry.
- Executable: `citavi-index.exe`. Tools: `citavi_search_fulltext`, `citavi_get_passage`, `citavi_index_*` (same `citavi_` prefix as the other tools).
- File format: **fulltext sidecar**. Its header line is the tool-neutral `%%fulltext-sidecar 1` (decided), because the same text files are useful outside citavi-mcp.
- "Citavi" is a trademark of its owner. The repository already uses `citavi-mcp` as an unofficial tool for Citavi. New names should describe compatibility ("for Citavi") and must not read as an official product. The owner's trademark policy was **not checked**; check it before adding new public names.

### Size rules

The DLL grows by the pure logic only; an estimate of a few hundred KB at most (the existing add-on source is about 10,800 lines and its embedded assets 8 KB; not measured as built). The rules that keep it small and fast:

- No models, dictionaries or index data as `EmbeddedResource`. Embedded resources stay small text and icons. Models and indexes are separate files under `%APPDATA%\citavi-mcp\`.
- Static tables and regular expressions in `Fulltext/` are created lazily (`Lazy<T>`), not at add-on start. The add-on starts with Citavi (`Bootstrap.Start` in the `Addon` constructor), so start-up cost matters more than file size.
- CI prints the built DLL size so unexpected growth is visible.

## Token budget

Measured from the repository: the existing tool descriptions in `docs/TOOLS.md` are about 28,000 characters (more as JSON schema), and the citation rules plus server instructions about 9,500 characters. If a client loads all tool definitions at the start of a conversation, that is on the order of 10,000–12,000 tokens per conversation today (estimate at about 4 characters per token). Five new tools add roughly 1,000–1,500 tokens.

Indexing itself costs no tokens (it is local). Tokens are spent only on results that enter the conversation, and they are then re-read on every later turn. Design consequences:

- `citavi_search_fulltext` defaults to a small `limit` (initial value 10) and caps the text per hit (initial value about 1,000 characters), with the full text available through `citavi_get_passage`.
- Per-reference caps and the `context` parameter are opt-in, not default.
- Initial estimate, to be replaced by measurement: one search of 10 hits ≈ 4,000 tokens; a typical question (3 searches + 2 passages) ≈ 14,000 tokens; reading 30 articles in full ≈ 0.6–0.9 million tokens. Ratios of about 4 (English), 3 (Turkish) and 2.5–3 (Arabic) characters per token are **assumptions**.

## Remote services

- The index is never uploaded anywhere; it is derived data in a custom format and no hosted service can read it.
- Remote embedding is off by default and only available through the explicit `embeddings: endpoint` mode. Licensed PDFs and unpublished thesis drafts must not leave the machine without an opt-in.
- Hugging Face is a source to download a model from once; the model then runs locally.
- Sidecar text files can also be uploaded to tools such as NotebookLM for human exploration. That is a separate workflow and not integrated with citavi-mcp.

## Phases and gates

| Phase | Scope | Gate to continue |
|---|---|---|
| 0 | Finalize the sidecar format. Gold set of 30–40 queries across EN/TR/AR with expected pages. Compare PDF-sourced vs hand-made sidecar text on 3–5 good PDFs and on problem PDFs. Check PDFTron reading order on two-column articles. | Thresholds agreed with the user before Phase 1 ends. |
| 1a | Inside the add-on, single DLL: `PageTextProvider`, sidecar reader and validation in `Fulltext/`, tool changes of section 5. Test on 3–5 real documents, especially Arabic. | The model sees correct text and pages on those documents. |
| 1b | `citavi-index.exe` (linked `Fulltext/` sources), normalization, n-gram BM25, incremental index, the five tools. | – |
| 2 | Measure recall@10 and MRR per language on the gold set; run 5 real tasks (for example "find sources supporting claim X, with pages") with old tools versus new tools; count correct page citations, missed sources, wrong attributions. | Lexical result sufficient → stop. Otherwise Phase 3. |
| 3 | Vector layer and fusion. | Measured gain over Phase 2 on the same gold set. |
| Later | Coordinate companions for highlighting scans. | User need. |

Search logic (`Normalizer`, `Chunker`, `Bm25`, `Fusion`, sidecar parser) is pure C# with no Citavi dependency and is tested with the existing zero-dependency test runner, including on Linux CI.

## Consequences

### Positive
- Sources that currently yield empty or garbled text (scans, broken Arabic encodings) become usable once a sidecar exists, without any OCR in this project.
- Questions over many sources become possible, with page-level provenance and an explicit statement of coverage.
- Isolation: indexing faults and memory use stay out of Citavi.

### Costs and risks
- A second executable to build, ship (including the IT bundle) and start.
- Producing sidecars is manual work done outside this project; `citavi_index_status` only tells the user where it is worth it.
- Cloud projects: attachments are cached under GUID names, so matching sidecars to PDFs by file location is weaker there. Sidecars are not shared through the Citavi Cloud unless added as Citavi attachments.
- Indexed text of licensed PDFs is stored on disk (derived data under `%APPDATA%`). `citavi_index_clear` removes it; it must not be synced or shared.
- Retrieval errors can produce confident wrong answers. The coverage block, `secondaryClaim` and exact-text results mitigate this; they do not remove it.

## Unverified assumptions (to check in Phase 0)

- Citavi 6 process bitness.
- Throughput of `pdf.text` through the add-on for about 1000 PDFs, and PDFTron's reading order on two-column and Arabic PDFs.
- Layout of a local project's attachments folder, and whether Citavi tolerates extra files in it.
- Whether common OCR tools emit `\f`-separated page text as assumed in the sidecar spec (the specification must be matched to the user's actual tool).
- Arabic quality of any static-embedding model.
- Whether Windows PDFs from Citavi Cloud keep stable original file names across devices.
- How Citavi's `ScanPrivateAddOns()` and `Assembly.LoadFrom` treat an additional library DLL (relevant only if a second DLL is ever introduced).
- The trademark policy of Citavi's owner for names that contain "Citavi".
- The characters-per-token ratios used in the token budget, particularly for Arabic.
