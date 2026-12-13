# Citation rules and workflow for Claude in Citavi

This file is the single source of the rules. The MCP server loads it into its instructions at start-up.
Other files only point here.

## What is citable

A knowledge item of the type direct quotation, indirect quotation or summary is only permitted
if all three conditions are met.

1. **Main text.** The passage is in the main text of the work. Not citable are the abstract, the summary,
   keywords, front matter before the introduction, the title page, the blurb and the bibliography.
2. **The source's own statement.** The passage is a finding, derivation, observation or result of the work
   itself. A sentence that is itself backed by another source ([12], (Miller 2019), Miller et al. (2019),
   cf., according to, superscript footnote number) is a secondary citation and is not permitted.
3. **Primary source.** For a secondary citation, the primary source is identified, obtained, and the passage
   is highlighted there. Until then, the primary source is noted in your reference register with the status
   `wanted` and the location in the secondary source, and linked to the secondary source with a cross-reference
   (`citavi_link_references`).

Comments and thoughts are your own notes and are exempt from these rules. They must not serve as evidence
for a statement of the source, though.

## Technical enforcement

- `citavi_create_knowledge_item` automatically checks quotations and summaries that have a PDF passage
  (`citavi_check_citability`) and creates nothing on a violation. The message names the reason and, for secondary
  citations, the citation that was found.
- The check is a heuristic. It is deliberately strict. If it reports a violation by mistake, check the passage
  yourself. An exception (`citability_override` with a reason) only with the user's explicit approval.
- Without a PDF passage (printed book) there is no automatic check. The rules still apply and the check
  happens while reading.
- The heuristics recognize English and German papers (for example the headings "Introduction"/"Einleitung" and
  "References"/"Literaturverzeichnis").

## Page numbers

- The page range in the knowledge item is the **printed page number** of the source, not the PDF page.
  `citavi_create_knowledge_item` takes it over automatically when it can be recognized. Otherwise read it from the
  running header or footer.
- If the passage spans two pages, give both (`12-13`).

## Workflow: evaluate a source completely, once

Goal: every source is read completely exactly once. Afterwards all relevant passages are recorded as
knowledge items in Citavi and in the index. A second reading is not necessary.

1. **Check first.** Read your reference register and the source note of the project. If the source has already
   been evaluated, do not read it again. In Citavi, find the reference with `citavi_search_references` or create it
   with `citavi_import_reference_by_identifier`, and attach the PDF with `citavi_attach_file`.
2. **Read it completely once** with `citavi_get_pdf_text`, page by page.
3. **Write an index.** The source note (for example one Markdown note per source in your notes folder) gets an
   overview of the contents: which section is on which printed page, what it says and what it is relevant for
   (motivation, chapter as a category path). Passages that are not highlighted are listed here too, with one
   sentence, so that the source can be found later without reading it again.
4. **Select, do not collect.** Only highlight passages that can support a statement of your work: central
   results, definitions, models, reliable figures, clear delimitations. No repetitions, no introductory
   phrases, no examples without a statement of their own. Rule of thumb: few passages per source, more for core
   sources. Better one passage too few than a weak one.
5. **Check every passage** with `citavi_check_citability`. Do not highlight secondary citations; note the primary
   source according to rule 3 instead.
6. **Create the knowledge item** with `citavi_create_knowledge_item(highlight_in_pdf=True)`. The type is usually
   `indirect` (paraphrase in your own words, core statement as a short sentence); verbatim only for definitions
   and concise formulations. Category as a path from the project's category system, with keywords and groups
   where needed.
7. **Complete the index.** In the source note, enter for each highlighted passage the core statement, the printed
   page, the category and the Citavi ID of the knowledge item. Set the register status to `processed`.

## Further rules for working in Citavi

- Always check for duplicates before creating a reference. Never invent IDs, only take them from responses.
- Deleting, merging duplicates and exceptions to the citation rules only with explicit approval, then
  `confirm=True`.
- Create new projects only after asking. Run experiments only in dedicated test projects, never in your real
  project.
- Other people's projects (for example a research assistant's or a thesis student's) are never taken over with
  their category structure. Procedure: `citavi_compare_projects`, propose a mapping to your own categories and let the
  user approve it, run `citavi_merge_project` first with `dry_run=True`, then for real. Taken-over knowledge items must
  satisfy the citation rules too; report violations in the report.
- If the outline changes, restructure the category tree with `citavi_move_category`, `citavi_rename_category` and
  `citavi_merge_categories`, then check with `citavi_list_uncategorized`.
