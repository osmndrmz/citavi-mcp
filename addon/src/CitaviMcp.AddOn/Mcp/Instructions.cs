using System.IO;
using System.Reflection;

namespace CitaviMcp.AddOn.Mcp
{
    /// <summary>
    /// Server instructions sent in initialize. The citation rules come from docs/CITATION-RULES.md,
    /// which is compiled into the DLL as an embedded resource (single source of truth).
    /// </summary>
    internal static class Instructions
    {
        private const string Workflow = @"Tools for the project that is currently open in Citavi (reference management).

How to work:
- Before creating a reference, always check with citavi_search_references whether the source already exists (avoid duplicates).
- IDs (GUIDs) come from earlier responses; never invent IDs.
- Categories are given as a path, e.g. ""Chapter 2 > Methods"". Missing categories are created.
- Knowledge item types: direct (verbatim quotation), indirect (paraphrase), summary, comment.
- Quotations from PDFs: citavi_create_knowledge_item with highlight_in_pdf=true marks the passage in the PDF and links it,
  just like highlighting in Citavi. For existing knowledge items use citavi_highlight_in_pdf.
- Several projects open (e.g. a local and a cloud project)? Choose with citavi_list_open_projects/citavi_select_project.
- Cloud projects: find PDFs that were uploaded elsewhere with citavi_list_attachments(only_missing=true)
  and save them locally with citavi_download_attachments.
- Attaching local files: citavi_attach_file defaults to mode=""auto"" (respects defaultAttachMode in config.json; otherwise links in place for local projects whose existing attachments are mostly linked, and copies for other/cloud projects). Omit mode unless the user explicitly asks to copy, move, or link.
- Restructuring the category tree: citavi_rename_category, citavi_move_category, citavi_reorder_categories, citavi_merge_categories; then
  re-file items with citavi_set_categories. Show citavi_list_category_contents first.
- Deleting and merging (citavi_delete_*, citavi_merge_duplicates) only after the user agrees, then confirm=true.
- Taking over another project (e.g. a research assistant's): citavi_compare_projects, propose a category mapping and let the
  user approve it, then citavi_merge_project with dry_run=true, then dry_run=false.
  Never adopt the source's category structure.
- Adding a reference by identifier: prefer citavi_import_reference_by_identifier (DOI, ISBN, PMID, arXiv).
- Microsoft Word: check citavi_word_status before inserting; citavi_word_insert adds real Citavi citations at the
  cursor (Citavi Word Add-In must be running). citavi_word_insert_text types text and optionally citations without
  overwriting existing text (Track Changes compatible). citavi_word_get_selection reads the selected paragraph
  and its citations (e.g. to suggest supporting sources); citavi_word_get_outline shows the heading structure.
- .docx files also work while Word is closed: citavi_docx_inspect reads Citavi placeholders, bibliography blocks
  and document properties; citavi_docx_audit compares them with the open project (broken citations, uncited
  sources, missing metadata).
- Responses with ""warnings"" mean the entry was created, but some fields could not be set.
  Report these warnings to the user.
- The citation rules and the workflow for evaluating a source are listed below and are binding.
";

        private const string RulesFallback =
            "Citation rules (short version, CITATION-RULES.md not embedded): quote only the main text, never the abstract, " +
            "never sentences that are themselves backed by another source; find the primary source and cite that instead.";

        private static string _text;

        public static string Text => _text ?? (_text = Workflow + "\n" + Rules);

        public static string Rules
        {
            get
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CitaviMcp.AddOn.CITATION-RULES.md"))
                {
                    if (stream == null) return RulesFallback;
                    using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
                }
            }
        }
    }
}
