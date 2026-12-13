# Fulltext sidecar specification

Version 1 (draft). Design background: [ADR 0003](adr/0003-fulltext-search-index.md).

A **fulltext sidecar** is a UTF-8 text file holding the clean text of one PDF, page by page. It is produced outside Citavi (for example by an OCR tool) and read by citavi-mcp instead of the PDF's own text layer. It is intended for PDFs whose text layer is missing or unreliable (scans, broken encodings, tangled columns). For PDFs that extract cleanly it is not needed.

A sidecar changes **where text comes from**. It does not change the PDF. Highlights in the PDF still require either a usable text layer or a coordinate companion (see [Coordinate companion](#coordinate-companion-reserved)).

## 1. Files and locations

For a PDF `Author 2019 - Title.pdf` the files are:

| File | Content | Status |
|---|---|---|
| `Author 2019 - Title.txt` | Page text (this specification) | v1 |
| `Author 2019 - Title.coords.xml` | Word coordinates (hOCR or ALTO) | reserved, not implemented in the first phases |

Stem = the PDF's **original file name** without extension (for cloud attachments, the original name that Citavi stores, not the cached GUID name).

### Where the file is looked for

The intended layout is to keep sidecars next to the attachments they belong to, in the project's attachments folder (for local projects this is where Citavi keeps its copies; its exact layout is **not verified**). Lookup order, the first valid match wins:

1. The folder of the PDF's local file.
2. A `fulltext` subfolder of that folder.
3. The folder set in `config.json` as `fulltextFolder`, if any.
4. Locations of the same reference that are themselves attached `.txt` files whose name matches the rule below.

For cloud projects the PDF's local path is a GUID-named cache file, so options 1 and 2 are unreliable; use option 3 or attach the sidecar to the reference in Citavi.

### Matching a sidecar to a PDF

Evaluated in this order:

1. **Stem match:** `<stem>.txt` as above.
2. **Reference id:** `<referenceId>.txt` (the Citavi reference GUID), for names that collide or contain unusable characters. If a reference has several PDFs, add `.<locationId>` (`<referenceId>.<locationId>.txt`).
3. **Hash:** a sidecar whose header `pdf-sha256` equals the SHA-256 of a PDF in the project.

If several PDFs match one sidecar by stem, the sidecar is reported as `ambiguous` and ignored until it is disambiguated (use rule 2 or 3).

## 2. Encoding and general layout

- Encoding: **UTF-8**. A leading BOM is accepted and ignored. Invalid UTF-8 makes the sidecar invalid (`invalid_encoding`).
- Line endings: `\n` or `\r\n`; both are accepted.
- The file consists of an optional [header](#3-header) followed by the **pages**.

## 3. Header

Optional. If present it is the very first thing in the file.

```
%%fulltext-sidecar 1
lang: ar, en
pdf-sha256: 3f5a…c1
pdf-pages: 24
printed-page-offset: -2
generator: ocr-tool 1.2.3
created: 2026-12-13
%%end
```

- Starts with the line `%%fulltext-sidecar 1` and ends with the line `%%end`.
- Between them, one `key: value` per line. Unknown keys are ignored.

| Key | Meaning |
|---|---|
| `lang` | Comma-separated BCP 47 codes for the document, most prominent first. Used as a hint for language per chunk. |
| `pdf-sha256` | Lowercase hex SHA-256 of the PDF this text was made from. Enables hash matching and stale detection. |
| `pdf-pages` | Expected number of pages; checked against the page separators. |
| `page-separator` | How pages are separated. Version 1 defines only `ff` (form feed, the default when the key is absent). Any other value makes the sidecar invalid (`unsupported_page_separator`) until further separators are specified. |
| `printed-page-offset` | Integer added to the PDF page number to get the printed page (`printed = pdfPage + offset`). Used when the PDF defines no page labels. |
| `generator`, `created` | Informational. |

The header is removed before pages are split, so it never counts as page content.

## 4. Pages

- Pages are separated by one **form feed** character, U+000C (`\f`).
- Page *i* (counting from 1) is PDF page *i*. The number of pages must equal the PDF's page count. A trailing `\f` after the last page is allowed and does not create an empty page.
- A page without text (blank page, full-page figure) is an empty page: two consecutive `\f`.

This is the same convention that `pdftotext` uses, and, to be confirmed against the actual OCR tool in use, several OCR tools' plain-text sidecar output.

## 5. Paragraphs and lines

- A **blank line** (one or more empty lines) separates paragraphs.
- Single line breaks inside a paragraph are treated as spaces.
- A line ending in a hyphen (`-`) immediately followed by a line starting with a lowercase letter joins the two parts without the hyphen (Latin scripts only). This is the same rule `Citability.cs` applies to PDF text. Write the text already dehyphenated if the tool allows it; it is the safest.
- Paragraph boundaries are used as chunk boundaries and returned with search results. They are metadata for retrieval, not for display.
- A paragraph that continues across a page break stays split at the page break in v1 (chunks never cross pages).

## 6. Directive lines

A line that begins with `%%` and matches one of the following is a directive and is removed from the text. Any other line starting with `%%` is ordinary text.

| Directive | Where | Effect |
|---|---|---|
| `%%section <name>` | Start of a paragraph | Marks the section type from this paragraph on until the next `%%section`. Names: `front`, `abstract`, `main`, `references`, `appendix`. |
| `%%label <text>` | First line of a page | The printed page label of this page (for example `iv`, `12`). Overrides `printed-page-offset` and PDF page labels. |
| `%%skip` | Own line, applies to the next paragraph | Paragraph is kept in the file but excluded from the index (running headers, scanned stamps). |

If no `%%section` is given, sections are detected automatically from headings, as for PDF text.

## 7. Text content rules

- Text should be in **logical reading order**, as a person would read it (right to left for Arabic, with the characters stored in logical order). **Visual-order (reversed) text is invalid input** and will not match searches. `citavi_index_status` flags pages whose character order looks reversed.
- Arabic text should use ordinary Arabic letters, not presentation forms (U+FB50–FDFF, U+FE70–FEFF). If such forms occur they are folded at index time but still appear as-is in returned quotations, which can look wrong. Prefer base letters.
- Keep original diacritics (Arabic harakat, Turkish `ş ğ ı İ ö ü ç`). Matching ignores them; quotations keep them.
- Page headers, footers and running titles should be removed or marked with `%%skip`. Page numbers on their own lines should be removed.
- Footnotes may stay in place; mark them with `%%skip` only if they should not be searchable.
- Tables and figures: include their text if meaningful, otherwise leave out.

## 8. Validation

On every read the following are checked and reported in `citavi_index_status`. A sidecar with an **error** is ignored (the PDF text layer is used instead); a **warning** keeps it in use.

| Code | Severity | Condition |
|---|---|---|
| `ok` | – | Valid and in use. |
| `page_count_mismatch` | error | Page separators do not match the PDF's page count (or `pdf-pages`). |
| `invalid_encoding` | error | Not valid UTF-8. |
| `unsupported_page_separator` | error | `page-separator` names a separator this version does not define. |
| `hash_mismatch` | error | `pdf-sha256` is present and differs from the PDF. |
| `ambiguous` | error | More than one PDF matches by stem. |
| `stale` | warning | No hash in header, and the sidecar is older than the PDF file. |
| `reversed_text_suspected` | warning | Arabic pages whose letter order looks visual. |
| `mostly_empty` | warning | More than half of the pages are empty although the PDF has content. |
| `unmatched` | info | A sidecar that matches no PDF in the project. |

The result of a search always states the `textSource` of each hit (`sidecar` or `pdf`).

## 9. Coordinate companion (reserved)

Not implemented in the first phases. Reserved so the plain-text format never needs to change.

- File: `<stem>.coords.xml`, **hOCR** or **ALTO** (detected from the root element).
- Purpose: let `citavi_highlight_in_pdf` and `citavi_create_knowledge_item(highlight_in_pdf=true)` mark a passage on a PDF that has no usable text layer, through the existing explicit-quads path of `pdf.highlight`.
- Page *i* of the companion corresponds to PDF page *i*. Page size and units must be present so coordinates can be converted to PDF space (hOCR `bbox` values are in image pixels, ALTO uses the units declared in `MeasurementUnit` with page `WIDTH`/`HEIGHT`).
- The words of the companion must be consistent with the text file; a mismatch beyond a tolerance makes the companion `invalid`, and highlighting falls back to the text-layer search.
- Right-to-left lines need explicit tests; mapping logical-order text to visually ordered boxes is the main risk of this feature.

## 10. Minimal example

`<FF>` below stands for the form feed character U+000C, which is invisible in a text editor. It is **not** written literally in a real file.

```
%%fulltext-sidecar 1
lang: tr, en
pdf-pages: 3
printed-page-offset: -1
%%end
Kapak sayfası (metin yok).<FF>
%%label 1
%%section main
Giriş

Bu çalışma birinci paragrafı burada başlatır ve birkaç satıra
yayılır; satır sonları boşluk sayılır.

İkinci paragraf.<FF>
%%skip
Makale Başlığı – Dergi Adı 2019

Üçüncü sayfanın asıl metni burada.<FF>
```

The file has three pages (three form feeds, the last one after page 3 is allowed). Page 2 gets the printed label `1` through `%%label`; page 3 gets `2` from the offset rule (`3 + (-1)`).

## 11. Use outside citavi-mcp

Because a sidecar is plain UTF-8 text with page separators, the same files can be uploaded to other tools (for example NotebookLM) for reading and exploration. citavi-mcp does not integrate with them. The header and `%%` directive lines are specific to this format; remove them first if a tool should receive only the page text.

## 12. Decisions and open points

- **Header magic:** `%%fulltext-sidecar 1` (tool-neutral, decided).
- **Page separator:** version 1 fixes the form feed `\f` as the assumption. Other separators may be needed for some OCR tools; the header key `page-separator` is reserved so they can be added without breaking existing files. Which OCR tool produces the sidecars, and what its output looks like, is still to be checked before the format is frozen.
